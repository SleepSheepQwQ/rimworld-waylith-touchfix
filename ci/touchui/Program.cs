using System;
using AgentTouchFix;

// Pure decision tests for touch-UI ownership: the first absolute point of a queued batch and the
// short FloatMenu hand-off window. PortUI's map queue is separate from Unity's GUI event queue, so
// UI must consume both without replaying the same gesture on the map behind it.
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

        UiTouchPolicy batch = new UiTouchPolicy();
        Check("empty batch has no point", batch.Consume(out float x, out float y), false);

        Check("first absolute point is retained", batch.ObservePoint(120f, 240f), true);
        Check("later point does not replace the gesture start", batch.ObservePoint(900f, 900f), false);
        Check("batch coordinates survive until the main-thread decision", batch.Consume(out x, out y), true);
        Check("batch consumes start x", x, 120f);
        Check("batch consumes start y", y, 240f);
        Check("consumed batch starts fresh", batch.Consume(out x, out y), false);

        batch.ObservePoint(300f, 400f);
        batch.Reset();
        Check("reset drops an unconsumed point", batch.Consume(out x, out y), false);

        Check("touch menu placement uses physical to logical conversion and vanilla shift",
            TouchMenuPlacement.TryCompute(600f, 800f, 2f, 1280f, 720f, 200f, 300f, out x, out y), true);
        Check("touch menu x follows the finger", x, 304f);
        Check("touch menu y follows the finger", y, 400f);

        Check("touch menu clamps to screen edges",
            TouchMenuPlacement.TryCompute(3000f, 2000f, 2f, 1280f, 720f, 200f, 300f, out x, out y), true);
        Check("touch menu right edge", x, 1080f);
        Check("touch menu bottom edge", y, 420f);

        Check("negative touch clamps to the top-left",
            TouchMenuPlacement.TryCompute(-100f, -100f, 2f, 1280f, 720f, 200f, 300f, out x, out y), true);
        Check("touch menu top edge", x, 0f);
        Check("touch menu left edge", y, 0f);

        Check("invalid UI scale is rejected",
            TouchMenuPlacement.TryCompute(100f, 100f, 0f, 1280f, 720f, 200f, 300f, out x, out y), false);
        Check("menu larger than screen clamps to zero",
            TouchMenuPlacement.TryCompute(200f, 200f, 1f, 100f, 100f, 200f, 200f, out x, out y), true);
        Check("oversized menu x clamps to zero", x, 0f);
        Check("oversized menu y clamps to zero", y, 0f);

        if (_failed > 0)
        {
            Console.Error.WriteLine("TouchUiPolicyTest FAILED: " + _failed + " check(s)");
            return 1;
        }
        Console.WriteLine("TouchUiPolicyTest PASSED: all checks green");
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

    private static void Check(string label, float actual, float expected)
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
