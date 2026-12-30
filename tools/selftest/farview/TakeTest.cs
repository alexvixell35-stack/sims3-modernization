using System;
using System.Collections.Generic;
using Ts3Fixes;

// The take far's repair (FarSceneCore.Take, PR #3 7949041439 item 1, 2026-12-22): a throw between the destroy and the far record
// must leave the Sim held or claimed for the save, never neither; a throw before the destroy gives back the car, the moodlet
// record and the items. The fake world below stands for ScnTake's tables (sFt4Car, sFbHeld, the family stash, sFt4.Held).
static partial class FarViewTest
{
    sealed class ResetLike : Exception { }

    sealed class Fake
    {
        public bool Destroyed, Held, Claimed, CarOnSim = true, CarInTable, BuffsInTable, ItemsOnSim = true, ModelForgot;
        public string ThrowIn = "";       // step that throws: give-mid (after the car), destroy (before it acts), destroy-after (after it acts), hold, after, gone, undo, claim
        public int HoldThrows = 1, AfterThrows = 1;   // how many times hold / after throw when named
        public bool Reset;                // throw EA's reset (rethrown)
        public readonly List<string> Trace = new List<string>();
        Exception Boom() { return Reset ? (Exception)new ResetLike() : new InvalidOperationException("injected"); }

        public void Give()
        {
            Trace.Add("give");
            CarOnSim = false; CarInTable = true; BuffsInTable = true;
            if (ThrowIn == "give-mid") throw Boom();
            ItemsOnSim = false;
        }
        public void Destroy()
        {
            Trace.Add("destroy");
            if (ThrowIn == "destroy") throw Boom();
            Destroyed = true;
            if (ThrowIn == "destroy-after") throw Boom();
        }
        public void Hold()
        {
            Trace.Add("hold");
            if (ThrowIn == "hold" && HoldThrows-- > 0) throw Boom();
            Held = true;
        }
        public void After()
        {
            Trace.Add("after");
            if (ThrowIn == "after" && AfterThrows-- > 0) throw Boom();
            ModelForgot = true;
        }
        public bool Gone() { if (ThrowIn == "gone") throw new InvalidOperationException("gone"); return Destroyed; }
        public void Undo()
        {
            if (ThrowIn == "undo") throw new InvalidOperationException("undo");
            if (Held) Held = false;
            if (CarInTable) { CarInTable = false; CarOnSim = true; }
            BuffsInTable = false; ItemsOnSim = true;
        }
        public void Claim() { if (ThrowIn == "claim") throw new InvalidOperationException("claim"); Claimed = true; }
        // the finding's rule: a Sim destroyed by us is held or claimed, never neither
        public bool Lost { get { return Destroyed && !Held && !Claimed; } }
    }

    static int Run(FarSceneCore c, Fake f, out bool threw)
    {
        threw = false;
        try
        {
            return c.Take(f.Give, f.Destroy, f.Hold, f.After, f.Gone, f.Undo, f.Claim, delegate(Exception e) { return e is ResetLike; });
        }
        catch (Exception e) { threw = true; if (!(e is ResetLike)) Console.WriteLine("take threw out: " + e.GetType().Name); return -1; }
    }

    static void Take()
    {
        bool threw;
        // 1. no throw: FS-16's order, the record right after the destroy
        FarSceneCore c = new FarSceneCore(); Fake f = new Fake();
        Eq("take: taken", FarSceneCore.TkTaken, Run(c, f, out threw));
        Eq("take: order give, destroy, hold, after", "give,destroy,hold,after", string.Join(",", f.Trace.ToArray()));
        Eq("take: held", true, f.Held && f.Destroyed && f.ModelForgot && !f.Claimed);
        Eq("take: no error", 0L, c.K[FarSceneCore.Errors]);

        // 2. the finding: a throw between the destroy and Held. Held late, never lost
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "hold";
        Eq("throw at the record: held late", FarSceneCore.TkHeldLate, Run(c, f, out threw));
        Eq("throw at the record: not lost", false, f.Lost);
        Eq("throw at the record: held", true, f.Held && f.ModelForgot);
        Eq("throw at the record: counted", 1L, c.K[FarSceneCore.TakeHeldLate]);
        Eq("throw at the record: error counted", 1L, c.K[FarSceneCore.Errors]);

        // 3. the model's steps throw (sFs.Gone), twice: the record stands, the repair never throws out
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "after"; f.AfterThrows = 2;
        Eq("model throws: held late", FarSceneCore.TkHeldLate, Run(c, f, out threw));
        Eq("model throws: not thrown out", false, threw);
        Eq("model throws: held", true, f.Held && !f.Lost);

        // 4. the record cannot be written at all: claimed for the save
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "hold"; f.HoldThrows = 2;
        Eq("no record: claimed", FarSceneCore.TkClaimed, Run(c, f, out threw));
        Eq("no record: not lost", false, f.Lost);
        Eq("no record: counted", 1L, c.K[FarSceneCore.TakeClaimed]);

        // 5. neither record nor claim: counted lost (must be 0 in a log)
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "hold"; f.HoldThrows = 2;
        Fake g = f;
        int r = -1;
        try { r = c.Take(g.Give, g.Destroy, g.Hold, g.After, g.Gone, g.Undo, delegate { throw new InvalidOperationException("claim"); }, null); } catch (Exception) { threw = true; }
        Eq("nothing works: lost", FarSceneCore.TkLost, r);
        Eq("nothing works: counted", 1L, c.K[FarSceneCore.TakeLost]);

        // 6. a throw before the destroy: the Sim stays, car, moodlet record and items back
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "give-mid";
        Eq("throw in give: undone", FarSceneCore.TkUndone, Run(c, f, out threw));
        Eq("throw in give: car back", true, f.CarOnSim && !f.CarInTable);
        Eq("throw in give: moodlet record gone", false, f.BuffsInTable);
        Eq("throw in give: items back", true, f.ItemsOnSim);
        Eq("throw in give: not destroyed, not held", false, f.Destroyed || f.Held || f.Claimed);
        Eq("throw in give: counted", 1L, c.K[FarSceneCore.TakeUndone]);

        // 7. the destroy throws before it acts: undone
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "destroy";
        Eq("destroy refused: undone", FarSceneCore.TkUndone, Run(c, f, out threw));
        Eq("destroy refused: car back", true, f.CarOnSim);

        // 8. the destroy throws after it acted: held late
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "destroy-after";
        Eq("destroy threw after: held late", FarSceneCore.TkHeldLate, Run(c, f, out threw));
        Eq("destroy threw after: not lost", false, f.Lost);

        // 9. EA's reset between the destroy and Held: repaired, then rethrown
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "hold"; f.Reset = true;
        Run(c, f, out threw);
        Eq("reset: rethrown", true, threw);
        Eq("reset: repaired first", true, f.Held && !f.Lost);

        // 10. gone() itself throws: the safe side, the Sim gets its name
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "gone";
        Fake h = f;
        r = c.Take(h.Give, delegate { h.Destroyed = true; throw new InvalidOperationException("x"); }, h.Hold, h.After, h.Gone, h.Undo, h.Claim, null);
        Eq("gone unknown: held", FarSceneCore.TkHeldLate, r);
        Eq("gone unknown: held", true, h.Held);

        // 11. the undo throws: the Sim stays, nothing thrown out
        c = new FarSceneCore(); f = new Fake(); f.ThrowIn = "give-mid";
        Fake u = f;
        r = c.Take(u.Give, u.Destroy, u.Hold, u.After, u.Gone, delegate { throw new InvalidOperationException("undo"); }, u.Claim, null);
        Eq("undo throws: undone", FarSceneCore.TkUndone, r);

        // counters: the first 22 are mirrored to slots 119131-119152, the repair's four are in the line
        Eq("slots: 22", 22, FarSceneCore.kSlots);
        Eq("repair named", "takeLost", FarSceneCore.kName[FarSceneCore.TakeLost]);
        Eq("repair in the line", true, new FarSceneCore().Line("sum", 0).EndsWith(" takeUndone=0 takeHeldLate=0 takeClaimed=0 takeLost=0"));
    }
}
