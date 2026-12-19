using System;
using AgentTouchFix;

// Pure decision test for the touch context-menu ownership window. PortUI's touch queue is
// separate from Unity's GUI event queue, so a menu must own both while visible and for the short
// hand-off immediately after its click closes it.
internal static class Program
{
    private static int _failed;

    private static int Main()
    {
        ContextMenuPolicy policy = new ContextMenuPolicy();

        Check("fresh instance does not own input", policy.OwnsTouch(1000L, menuOpen: false), false);

        Check("open menu owns input", policy.OwnsTouch(1100L, menuOpen: true), true);
        Check("open menu tail includes the boundary", policy.OwnsTouch(1250L, menuOpen: false), true);
        Check("open menu tail expires after the boundary", policy.OwnsTouch(1251L, menuOpen: false), false);

        policy.Reset();
        policy.ObserveMenu(2000L);
        Check("drawn menu owns the hand-off frame", policy.OwnsTouch(2150L, menuOpen: false), true);
        Check("drawn menu hand-off expires", policy.OwnsTouch(2151L, menuOpen: false), false);

        policy.Reset();
        policy.NoteChoice(3000L);
        Check("chosen option owns the matching queued signal", policy.OwnsTouch(3150L, menuOpen: false), true);
        Check("chosen option hand-off expires", policy.OwnsTouch(3151L, menuOpen: false), false);

        policy.Reset();
        policy.NoteChoice(4000L);
        policy.ObserveMenu(4100L);
        Check("latest menu activity extends ownership", policy.OwnsTouch(4250L, menuOpen: false), true);
        Check("extended ownership still expires", policy.OwnsTouch(4251L, menuOpen: false), false);

        policy.Reset();
        Check("reset clears both timestamps", policy.OwnsTouch(5000L, menuOpen: false), false);

        if (_failed > 0)
        {
            Console.Error.WriteLine("ContextMenuPolicyTest FAILED: " + _failed + " check(s)");
            return 1;
        }
        Console.WriteLine("ContextMenuPolicyTest PASSED: all checks green");
        return 0;
    }

    private static void Check(string label, bool actual, bool expected)
    {
        if (actual == expected)
        {
            Console.WriteLine("ok   " + label);
            return;
        }
        _failed++;
        Console.Error.WriteLine("FAIL " + label + ": expected " + expected + " got " + actual);
    }
}
