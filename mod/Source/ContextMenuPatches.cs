using System;
using System.Collections;
using System.Reflection;
using Verse;

namespace AgentTouchFix
{
    /// <summary>
    /// Fixes Waylith 0.0.47's touch-only context-menu path without changing vanilla menu
    /// semantics. A <c>FloatMenu</c> deliberately leaves <c>absorbInputAroundWindow</c> false,
    /// while PortUI's <c>MobileTouchInput.Process</c> only checks that flag before turning queued
    /// touch signals into map actions. The result is a second map click behind a menu button.
    ///
    /// This guard treats an open/recently-used FloatMenu as owning the queued touch stream. It
    /// clears PortUI's pending command list before its processor runs, preserving the menu's
    /// normal transparency and click-inside/click-outside behavior. If the internal queue cannot
    /// be resolved, the Tap and QuickOrderWheel prefixes in ToolPatches still provide a fail-soft
    /// secondary guard.
    /// </summary>
    internal static class ContextMenuPatches
    {
        private static readonly ContextMenuPolicy Policy = new ContextMenuPolicy();

        private static bool _queueResolved;
        private static FieldInfo _fQueue;
        private static FieldInfo _fGate;
        private static bool _warned;
        private static bool _engagedLogged;

        internal static void ResetRuntime()
        {
            Policy.Reset();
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

        /// <summary>
        /// True while a touch context menu owns input. Used by the map-action prefixes as a
        /// defensive second layer if PortUI's private queue shape ever changes.
        /// </summary>
        internal static bool OwnsTouch()
        {
            if (!TouchFixSettingsMod.ContextMenuFixEnabled) return false;
            try { return Policy.OwnsTouch(Now(), HasOpenFloatMenu()); }
            catch { return false; }
        }

        /// <summary>Harmony postfix on Verse.FloatMenu.DoWindowContents.</summary>
        internal static void FloatMenuDrawn_Postfix()
        {
            if (!TouchFixSettingsMod.ContextMenuFixEnabled) return;
            Policy.ObserveMenu(Now());
        }

        /// <summary>
        /// Harmony postfix on Verse.FloatMenu.PreOptionChosen. FloatMenuMap overrides the method
        /// but calls this base implementation first, so both map and vanilla nested menus reach it.
        /// </summary>
        internal static void FloatMenuChosen_Postfix()
        {
            if (!TouchFixSettingsMod.ContextMenuFixEnabled) return;
            Policy.NoteChoice(Now());
        }

        /// <summary>
        /// Harmony prefix on PortUI.MobileTouchInput.Process. Returning false skips the original
        /// only after its pending command list has been safely drained.
        /// </summary>
        internal static bool MobileTouchProcess_Prefix()
        {
            if (!OwnsTouch()) return true;
            if (!TryDiscardQueuedTouches())
            {
                // Fail open here: ToolPatches.Tap_Prefix / QuickOrderWheel_Prefix still stop the
                // primary map actions, and the one-time warning records the contract drift.
                return true;
            }

            if (!_engagedLogged)
            {
                _engagedLogged = true;
                Refl.Info("context-menu touch ownership active; queued map commands discarded");
            }
            return false;
        }

        /// <summary>
        /// Harmony postfix on PortUI.MobileTouchInput.Process. Cursor parking is deferred until
        /// after PortUI has interpreted the gesture and no FloatMenu owns the input.
        /// </summary>
        internal static void MobileTouchProcess_Postfix()
        {
            CursorPark.ApplyPending();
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
                        Refl.Warn("MobileTouchInput queue/gate not resolved; context-menu guard uses map-action fallback");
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
