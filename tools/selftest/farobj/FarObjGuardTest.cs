// FO-10 self-check (mods/ts3fixes/src/FarObjModel.cs, docs/350 §6.6 and §6.8, docs/358 §15): an own-thread object keeps a
// lot from parking (G-model ownThread); queued door privacy work wakes a far lot; a Sim (a zombie) on a parked lot wakes it.
// Each guard has a mutation (FarObjModel.Mutate) that the same check must catch.
using System;
using Ts3Fixes;

static class FarObjGuardTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }
    const ulong kLot = 93;
    const long kNow = 9000;
    static readonly long kMin = FarObjClasses.Min(30);

    static void Fresh(int mutate) { FarObjModel.Reset(); FarHoldCore.Reset(); FarObjModel.Mutate = mutate; FarObjModel.Judge(kLot, 1, 0, 0, 300f, 0, false, true, 0f, 0f, 0f, 10f); }
    static bool Park(int threads) { return FarObjModel.Park(kLot, kNow, kMin, new long[] { kNow + 10 * kMin }, new long[1], 1, true, true, false, null, null, null, null, null, threads); }

    // The own-thread guard: refused, counted, asks again after the minimum, no FarHold row.
    static bool ThreadGuard(int mutate)
    {
        Fresh(mutate);
        bool parked = Park(2);
        FarObjModel.Rec r = FarObjModel.Get(kLot);
        return !parked && r.Block == FarObjModel.BThread && FarObjModel.BlockThread == 1 && r.RetryAt == kNow + kMin && !FarHoldCore.IsModel(kLot)
            && !FarObjModel.WantsPark(kLot, kNow + kMin - 1, 0) && FarObjModel.WantsPark(kLot, kNow + kMin, 0);
    }

    // Door work on a parked lot: woken (record gone, FarHold row gone, promoted, counted); a Live lot is not woken.
    static bool DoorWake(int mutate)
    {
        Fresh(mutate);
        if (!Park(0)) return false;
        bool woke = FarObjModel.Wake(kLot, kNow + 5, FarObjModel.WhyDoor);
        return woke && FarObjModel.State(kLot) == FarObjModel.Live && !FarHoldCore.IsModel(kLot) && FarObjModel.DoorWake == 1 && FarObjModel.Promotes == 1
            && !FarObjModel.Wake(kLot, kNow + 6, FarObjModel.WhyDoor) && FarObjModel.DoorWake == 1;
    }

    // A zombie (any Sim) on a parked lot: the next pulse runs the body and the lot leaves FarParked.
    static bool SimWake(int mutate)
    {
        Fresh(mutate);
        if (!Park(0)) return false;
        int d = FarObjModel.Pulse(kLot, FarObjModel.Get(kLot), kNow + 5, false, true, false, 1, 300f, true);
        return d == FarObjModel.Run && FarObjModel.State(kLot) == FarObjModel.Live && FarObjModel.SimArrive == 1 && !FarHoldCore.IsModel(kLot);
    }

    public static int Run()
    {
        Check(FarObjModel.OwnThreadOf("BirdCage") > 0 && FarObjModel.OwnThreadOf("MinorPet") > 0 && FarObjModel.OwnThreadOf("TreeOfProsperity") > 0
            && FarObjModel.OwnThreadOf("CrowdMonster") > 0 && FarObjModel.OwnThreadOf("HoloDisc") > 0, "the five docs/348 own-thread classes are listed");
        Check(FarObjModel.OwnThreadOf("Door") == 0 && FarObjModel.OwnThreadOf("CrowdMonsterUpdate") == 0 && FarObjModel.OwnThreadOf("HoloDiscManager") == 0
            && FarObjModel.OwnThreadOf("birdcage") == 0, "tasks, managers, other classes and other spellings are not");
        Fresh(0);
        Check(Park(0) && FarObjModel.State(kLot) == FarObjModel.FarParked && FarObjModel.BlockThread == 0, "no own-thread object: the lot parks");

        Check(ThreadGuard(0), "an own-thread object refuses the park (BThread), RetryAt one minimum later");
        Check(!ThreadGuard(1), "mutation: own-thread guard off is caught");
        Check(DoorWake(0), "door privacy work wakes a parked lot once");
        Check(!DoorWake(2), "mutation: door wake off is caught");
        Check(SimWake(0), "a zombie on a parked lot wakes it on the next pulse");
        Check(!SimWake(4), "mutation: a Sim on the lot ignored is caught");

        FarObjModel.Reset(); FarHoldCore.Reset();
        Console.WriteLine(fails == 0 ? "farobj guards (FO-10): ok" : "farobj guards (FO-10): " + fails + " failed");
        return fails;
    }
}
