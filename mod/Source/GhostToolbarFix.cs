using System;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace AgentTouchFix
{
    /// <summary>
    /// Fixes "after placing a building blueprint it feels like another finger keeps pressing
    /// the screen" - the contextual designation toolbar stays Active after a placement.
    ///
    /// Root cause (proven from decompiled 0.0.47 managed source, run 50605092624):
    ///   ContextualActionToolbar is the touch designation flow. ToolEnd() only sets
    ///   released=true (preview); only Apply() (guarded by Active && released) actually
    ///   designates the cell(s) via DesignateSingleCell/DesignateMultiCell + Finalize, then
    ///   Cancel(deselect:false) to tear the toolbar down. Two direct placement paths bypass
    ///   Apply and never call Cancel:
    ///     * LegacyMobileControls.Confirm()  (the "Place" button in the precision overlay)
    ///     * LegacyMobileControls pending map-tap path (tap on the map with a designator armed)
    ///   After such a direct place the toolbar stays Active with its DesignationDragger
    ///   EndDrag() never called, so a stale toolbar/drag box lingers - the ghost finger.
    ///
    /// This postfix re-applies Apply's own terminal cleanup (Cancel(deselect:false)) right after
    /// any successful single-/multi-cell designation, but ONLY while the toolbar is Active. It
    /// never auto-places, never changes the preview->Apply workflow, and is inert on desktop
    /// (Active is false there). LegacyMobileControls previewTool/stagedTool/cell are the
    /// persistent continuous-placement state and are intentionally left untouched here:
    /// clearing them while the designator stays selected makes LegacyMobileControls.Prefix
    /// re-arm the toolbar and auto-reopen Apply.
    /// </summary>
    internal static class GhostToolbarFix
    {
        private static bool _resolved;
        private static Type _toolbar;
        private static MethodInfo _mCancel;

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            try
            {
                _toolbar = Refl.TPrefer("PortUI", "PortUI.ContextualActionToolbar");
                if (_toolbar == null)
                {
                    Refl.Warn("GhostToolbarFix: PortUI.ContextualActionToolbar not found - ghost toolbar fix disabled");
                    return;
                }
                _mCancel = Refl.M(_toolbar, "Cancel");
            }
            catch (Exception e)
            {
                Refl.Warn("GhostToolbarFix resolve failed: " + e.Message);
            }
        }

        private static void Cleanup()
        {
            Resolve();
            if (_toolbar == null || _mCancel == null) return;
            try
            {
                if (!(bool)Refl.Prop(_toolbar, "Active").GetValue(null, null)) return;
                _mCancel.Invoke(null, new object[] { false });
                Refl.Info("ghost toolbar: cancelled after direct designation");
            }
            catch (Exception e)
            {
                Exception inner = e;
                TargetInvocationException tie = e as TargetInvocationException;
                if (tie != null && tie.InnerException != null) inner = tie.InnerException;
                Refl.Err("ghost toolbar cleanup failed: " + inner.Message);
            }
        }

        internal static void DesignateSingleCell_Postfix()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            Cleanup();
        }

        internal static void DesignateMultiCell_Postfix()
        {
            if (!TouchFixSettingsMod.TouchUiFixEnabled) return;
            Cleanup();
        }
    }
}
