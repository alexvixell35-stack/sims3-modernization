namespace Ts3Fixes
{
    // FO-11 fire model (docs/350 §6.2 row 11 and §6.8, docs/331 §4.8; build notes docs/358 §18). No EA types, no float, no
    // draw: compiled into tools/selftest/farobj and tools/selftest/farfire. The EA side is FarFire.cs.
    // EA, decompiled 2026-12-04 (not copied) [verified]:
    // - Every fire start that runs without a Sim acting goes through FireManager.AddFire(pos, allowOffHomeLot: false):
    //   Fireplace.CheckForObjectsToCatchOnFire (lit, not fireproof: repeating every MinsPerCatchOnFireCheck = 5 min, both of
    //   its chances), BonFire's check, DeepFryerVegas.FireStart, meteors. AddFire creates a fire only when Sim.ActiveActor
    //   has a home lot and the lot is in a fire emergency or Sim.HouseholdOwnsResidentialLot (the home lot, or a residential
    //   lot in the household's RealEstateManager). allowOffHomeLot = true only from Sim actions (too-spicy buff, unicorn,
    //   fire-blast wand). Fire.CreateFire's only caller is AddFire.
    // - Lightning strikes only LotManager.FocusLot (RainEvent.DoLightning) and burns tiles, no fire object. A fire spreads only
    //   on its own lot (SpreadFire(mLotId, ..)); smoulder 15 min, spread every 5 min, lifetime 180 min then 20 % per 5 min, and
    //   the firefighter service all act on a burning lot.
    // So on a lot where the gate is false (every lot this machine can park: X1, X6, X7 exclude the gate's lots) a fireplace
    // check draws RandomUtil and AddFire refuses: zero starts. That is the whole model, so no slot is drawn (0x40-0x42 stay
    // reserved). A burning lot never parks (X10, and its Fire timers end the park). A gate-true lot is a household lot:
    // never modelled, the check row ends the park as before (block). At promote the row is Left: EA fires the overdue check
    // once on the lot's next Simulate and re-arms it (late-repeat rule), the same zero-start outcome.
    public static class FarObjFire
    {
        // One lit fireplace's catch-fire timer as read at park. Gate: EA's AddFire would accept a fire on this lot.
        // HhNear: a household or selected Sim, or the home lot, is within the exposure distance of the lot (FarFire.cs).
        public sealed class FireRow { public ulong Obj; public long Due = FarObjClasses.NoDue, Period, Checks; public bool Gate, HhNear; }

        // Counters 5340-5359 (FarFire.cs): rows skipped at park, rows kept (block), kept for a household near, fireNearHousehold
        // (a row the model was asked to evaluate with its gate or a household near: must be 0), overdue rows left to EA at promote,
        // checks the parks covered.
        public static int Skips, Blocks, HhBlocks, NearHousehold, Left;
        public static long Checks;

        // The row may be skipped: a repeating check with zero starts by EA's gate and no household near.
        public static bool Skip(FireRow f)
        {
            bool gate = f != null && f.Gate && FarObjClasses.Mutate != FarObjClasses.CFire;  // selftests only: the mutation ignores the gate
            return f != null && f.Period > 0 && f.Due != FarObjClasses.NoDue && !gate && !f.HhNear;
        }

        // Advance the row over the checks on ticks (Due, to] (fire k on Due + k * Period + 1, as EA's manager); returns the starts
        // the model applies: 0. -1 = a row that must never be modelled (counted, nothing applied, EA fires it).
        public static int Eval(FireRow f, long to)
        {
            if (!Skip(f)) { NearHousehold++; return -1; }
            long n = FarObjModel.Fires(f.Due, f.Period, f.Due, to);
            f.Checks += n; Checks += n;
            f.Due += n * f.Period;
            return 0;
        }

        // FarObjApply.Run, an overdue skipped fire row: evaluated, then Left (no replay, no re-time).
        public static void Promote(object row, long now) { Eval(row as FireRow, now); Left++; }

        public static void Reset() { Skips = Blocks = HhBlocks = NearHousehold = Left = 0; Checks = 0; }
    }
}
