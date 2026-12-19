using System;
using System.Collections;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace AgentTouchFix
{
    /// <summary>
    /// Restores vanilla UI-before-map input priority for Waylith 0.0.47 without changing any
    /// window's <c>absorbInputAroundWindow</c> behavior. PortUI converts touch gestures into
    /// semantic <c>TouchSignal</c> commands, then routes them to map actions unless a window
    /// explicitly absorbs all input. Vanilla menus and main tabs deliberately keep that flag
    /// false, so a tap on a FloatMenu option, Architect/Animals panel, bottom-bar button or gizmo
    /// can also be replayed against the map behind it.
    ///
    /// Two source-level guards match vanilla input ordering:
    ///   1. The first absolute point of a queued touch batch is hit-tested against active Window
    ///      rectangles and PortUI's published UI regions on the Unity main thread.
    ///   2. A visible/recent FloatMenu owns the queued command stream, including a click just
    ///      outside the menu that closes it.
    ///   3. Touch-originated FloatMenus are positioned directly from the latest touch point, and
    ///      PortUI's auto-close of the Architect tab when selecting a place designator is undone.
    ///
    /// When either owns the gesture, PortUI's locked pending list is cleared before
    /// <c>MobileTouchInput.Process</c> runs. The original menu drawing, transparency, click
    /// outside and camera behavior remain untouched. Tap and QuickOrderWheel prefixes provide a
    /// fail-soft second layer if PortUI's private queue shape ever changes.
    /// </summary>
    internal static class TouchUiPatches
    {
        private static readonly ContextMenuPolicy MenuPolicy = new ContextMenuPolicy();
        private static readonly UiTouchPolicy BatchPolicy = new UiTouchPolicy();
        private static readonly object BatchLock = new object();

        private static bool _queueResolved;
        private static FieldInfo _fQueue;
        private static FieldInfo _fGate;
        private static bool _warned;
        private static bool _engagedLogged;
        private static bool _fallbackBlock;

        private static bool _regionsResolved;
        private static MethodInfo _mUiRegions;

        // Window rects painted recently. A vanilla button can close its own window during the
        // same GUI pass in which the finger lifts, before the queued TapSignal is processed on
        // the next repaint. Remembering the last painted bounds closes that timing gap.
        private const int RecentWindowCapacity = 32;
        private const long RecentWindowMs = 200L;
        private static readonly Rect[] RecentWindows = new Rect[RecentWindowCapacity];
        private static readonly long[] RecentWindowAt = new long[RecentWindowCapacity];
        private static int _recentWindowCount;

        // Long enough to browse several nested menu levels without a new signal arriving before
        // the next FloatMenu is opened from a UI click.
        private const long LatestTouchMs = 10000L;
        private const long NoTouch = long.MinValue / 4;
        private static long _latestTouchAt = NoTouch;
        private static float _latestTouchX;
        private static float _latestTouchY;
        private static bool _architectOpenBeforePortPrefix;

        internal static void ResetRuntime()
        {
            MenuPolicy.Reset();
            lock (BatchLock) BatchPolicy.Reset();
            _recentWindowCount = 0;
            _fallbackBlock = false;
            _latestTouchAt = NoTouch;
            _architectOpenBeforePortPrefix = false;
        }

        private static long Now()
        {
            try { return Environment.TickCount64; }
            catch { return 0L; }
        }

        internal static bool HasOpenFloatMenu()
        {
            try
            {
                WindowStack stack = Find.WindowStack;
                if (stack == null) return false;
                for (int i = 0; i < stack.Windows.Count; i++)
                {
                    if (stack.Windows[i] is FloatMenu) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>True while a FloatMenu is open or in its short click hand-off.</summary>
        internal static bool OwnsTouch()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return false;
            try { return MenuPolicy.OwnsTouch(Now(), HasOpenFloatMenu()); }
            catch { return false; }
        }

        /// <summary>
        /// Used by map-action prefixes. Normally the Process prefix has already cleared the queue
        /// and skipped the original method; this remains true as a defensive fallback when the
        /// private queue cannot be resolved.
        /// </summary>
        internal static bool ShouldBlockMapAction()
        {
            return OwnsTouch() || _fallbackBlock;
        }

        /// <summary>
        /// Harmony prefix on Verse.WindowStack.WindowStackOnGUI. Snapshot every live window before
        /// any of them can close during this GUI pass. This is independent of whether a specific
        /// Window subclass overrides WindowOnGUI and keeps a small allocation-free memory of
        /// rectangles that were interactive a moment ago.
        /// </summary>
        internal static void WindowStackDrawn_Prefix()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            WindowStack stack;
            try { stack = Find.WindowStack; }
            catch { return; }
            if (stack == null) return;

            long now = Now();
            for (int i = 0; i < stack.Windows.Count; i++)
            {
                Window window = stack.Windows[i];
                if (window != null) RememberWindow(window.windowRect, now);
            }
        }

        private static void RememberWindow(Rect rect, long now)
        {
            if (rect.width <= 0f || rect.height <= 0f) return;

            for (int i = 0; i < _recentWindowCount; i++)
            {
                if (RecentWindows[i] == rect)
                {
                    RecentWindowAt[i] = now;
                    return;
                }
            }

            int slot = _recentWindowCount < RecentWindowCapacity ? _recentWindowCount++ : 0;
            if (slot == 0 && _recentWindowCount == RecentWindowCapacity)
            {
                long oldest = RecentWindowAt[0];
                for (int i = 1; i < _recentWindowCount; i++)
                    if (RecentWindowAt[i] < oldest) { oldest = RecentWindowAt[i]; slot = i; }
            }
            RecentWindows[slot] = rect;
            RecentWindowAt[slot] = now;
        }

        /// <summary>
        /// Called from the MobileTouchInput.Enqueue prefix, which may run off the Unity main
        /// thread. It records only the first absolute point and performs no Unity queries here.
        /// </summary>
        internal static void ObserveQueuedTouch(int signal, float x, float y)
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            if (!TouchSignals.HasAbsolutePosition(signal)) return;
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y)) return;

            long now = Now();
            lock (BatchLock)
            {
                // Keep the latest finger point for vanilla FloatMenu placement even when this
                // signal is not the first command in the current map batch.
                _latestTouchAt = now;
                _latestTouchX = x;
                _latestTouchY = y;
                BatchPolicy.ObservePoint(x, y);
            }
        }

        internal static void FloatMenuDrawn_Postfix()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            MenuPolicy.ObserveMenu(Now());
        }

        /// <summary>
        /// Harmony postfix on Verse.FloatMenu.PreOptionChosen. FloatMenuMap overrides the method
        /// but calls this base implementation first, so both map and vanilla nested menus reach it.
        /// </summary>
        internal static void FloatMenuChosen_Postfix()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            MenuPolicy.NoteChoice(Now());
        }

        /// <summary>
        /// Harmony prefix on Verse.FloatMenu.SetInitialSizeAndPosition. Vanilla reads the virtual
        /// cursor, which Waylith's semantic touch path does not reliably update and which the mod
        /// parks at (-1,-1) after gestures. A touch-originated menu is therefore placed directly
        /// from the latest finger point using the same 4 px shift and screen clamp as vanilla.
        /// </summary>
        internal static bool FloatMenuPlacement_Prefix(FloatMenu __instance)
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled || __instance == null) return true;

            float rawX, rawY;
            if (!TryGetRecentTouch(out rawX, out rawY)) return true;

            Vector2 size = __instance.InitialSize;
            float x, y;
            if (!TouchMenuPlacement.TryCompute(rawX, rawY, Prefs.UIScale, UI.screenWidth, UI.screenHeight,
                size.x, size.y, out x, out y))
                return true;

            __instance.windowRect = new Rect(x, y, size.x, size.y);
            // On touch there is no persistent mouse cursor at the menu. Vanilla's distance fade
            // would otherwise close the menu as soon as the virtual cursor parks or stays stale.
            __instance.vanishIfMouseDistant = false;
            return false;
        }

        private static bool TryGetRecentTouch(out float x, out float y)
        {
            x = 0f;
            y = 0f;
            long now = Now();
            lock (BatchLock)
            {
                long delta = now - _latestTouchAt;
                if (_latestTouchAt == NoTouch || delta < 0L || delta > LatestTouchMs) return false;
                x = _latestTouchX;
                y = _latestTouchY;
                return true;
            }
        }

        /// <summary>
        /// PortUI's LegacyMobileControls.Prefix intentionally closes the Architect tab after a
        /// place designator becomes active. Vanilla leaves that tab open, so record its state
        /// around the original method and restore it only when PortUI closed it in this call.
        /// </summary>
        internal static void LegacyMobilePrefix_Prefix()
        {
            _architectOpenBeforePortPrefix = TouchFixSettingsMod.TouchUiFixEnabled
                && Find.MainTabsRoot != null
                && Find.MainTabsRoot.OpenTab == MainButtonDefOf.Architect;
        }

        internal static void LegacyMobilePrefix_Postfix()
        {
            bool restore = _architectOpenBeforePortPrefix;
            _architectOpenBeforePortPrefix = false;
            if (!restore || !TouchFixSettingsMod.TouchUiFixEnabled) return;

            if (Find.MainTabsRoot.OpenTab == null
                && Find.DesignatorManager.SelectedDesignator is Designator_Place)
            {
                Find.MainTabsRoot.SetCurrentTab(MainButtonDefOf.Architect, false);
            }
        }

        /// <summary>
        /// Harmony prefix on PortUI.MobileTouchInput.Process. The UI hit test runs here on the
        /// Unity main thread, after Enqueue has safely captured the raw finger coordinates.
        /// </summary>
        internal static bool MobileTouchProcess_Prefix()
        {
            bool menuOwns = OwnsTouch();

            float x = 0f, y = 0f;
            bool havePoint;
            lock (BatchLock)
            {
                havePoint = BatchPolicy.Consume(out x, out y);
            }
            bool uiOwns = havePoint && IsUiPoint(x, y);

            if (!menuOwns && !uiOwns)
            {
                _fallbackBlock = false;
                return true;
            }

            if (!TryDiscardQueuedTouches())
            {
                // Let the original method run, but make the map-action prefixes reject the
                // primary actions for this batch. A fresh Process clears the fallback flag.
                _fallbackBlock = true;
                return true;
            }

            _fallbackBlock = false;
            if (!_engagedLogged)
            {
                _engagedLogged = true;
                Refl.Info("touch UI owns gesture (menu=" + menuOwns + ", ui=" + uiOwns
                    + "); queued map commands discarded");
            }
            return false;
        }

        internal static void MobileTouchProcess_Postfix()
        {
            _fallbackBlock = false;
            CursorPark.ApplyPending();
        }

        private static bool IsUiPoint(float rawX, float rawY)
        {
            try
            {
                float scale = Prefs.UIScale;
                if (scale <= 0f) return false;

                // TouchSignal coordinates use physical pixels from the top-left. Window rects and
                // LegacyMobileControls.UiRegions use logical GUI coordinates from the top-left.
                float x = rawX / scale;
                float y = rawY / scale;
                if (x < 0f || y < 0f || x > UI.screenWidth || y > UI.screenHeight) return false;
                Vector2 point = new Vector2(x, y);

                WindowStack stack = Find.WindowStack;
                if (stack != null)
                {
                    for (int i = stack.Windows.Count - 1; i >= 0; i--)
                    {
                        Window window = stack.Windows[i];
                        if (window != null && window.windowRect.Contains(point)) return true;
                    }
                }

                if (IsInRecentWindow(point, Now())) return true;
                return IsInPortUiRegions(point);
            }
            catch { return false; } // fail open: the normal map path is safer than losing input
        }

        private static bool IsInRecentWindow(Vector2 point, long now)
        {
            for (int i = 0; i < _recentWindowCount; i++)
            {
                long delta = now - RecentWindowAt[i];
                if (delta >= 0L && delta <= RecentWindowMs && RecentWindows[i].Contains(point)) return true;
            }
            return false;
        }

        private static bool IsInPortUiRegions(Vector2 point)
        {
            if (!_regionsResolved)
            {
                _regionsResolved = true;
                Type controls = Refl.TPrefer("PortUI", "PortUI.LegacyMobileControls");
                _mUiRegions = Refl.M(controls, "UiRegions");
                if (_mUiRegions == null)
                    Refl.Warn("LegacyMobileControls.UiRegions not found; touch UI guard checks Window rects only");
            }
            if (_mUiRegions == null) return false;

            Rect[] regions = _mUiRegions.Invoke(null, null) as Rect[];
            if (regions == null) return false;
            for (int i = 0; i < regions.Length; i++)
            {
                if (regions[i].Contains(point)) return true;
            }
            return false;
        }

        private static bool TryDiscardQueuedTouches()
        {
            if (!_queueResolved)
            {
                _queueResolved = true;
                Type type = Refl.TPrefer("PortUI", "PortUI.MobileTouchInput");
                _fQueue = Refl.F(type, "queue");
                _fGate = Refl.F(type, "gate");
                if (_fQueue == null || _fGate == null)
                {
                    if (!_warned)
                    {
                        _warned = true;
                        Refl.Warn("MobileTouchInput queue/gate not resolved; touch UI guard uses map-action fallback");
                    }
                    return false;
                }
            }

            try
            {
                object gate = _fGate.GetValue(null);
                IList queue = _fQueue.GetValue(null) as IList;
                if (gate == null || queue == null) return false;
                lock (gate)
                {
                    queue.Clear();
                }
                return true;
            }
            catch (Exception e)
            {
                if (!_warned)
                {
                    _warned = true;
                    Refl.Warn("MobileTouchInput queue clear failed: " + e.Message);
                }
                return false;
            }
        }
    }
}
