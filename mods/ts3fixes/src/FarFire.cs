using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FO-11 fire model, EA side (docs/350 §6.2 row 11, docs/331 §4.8; build notes docs/358 §14; the model and the EA facts it
    // rests on: FarObjFire.cs). Switch farobjfire, default off; needs farobjapply (and so farobjlot, farobjlight, farobj,
    // farhold). A parked lot's lit fireplace keeps a repeating catch-fire check every 5 min, so without this no lot with a lit
    // fireplace can park (block: the row ends the park, FO-4). With it the row is skipped when EA's AddFire gate is false on
    // the lot and no household Sim, selected Sim or home lot is within kFfExposureM; at promote the row is Left (EA fires the
    // overdue check once: zero starts, as the model). A burning lot never parks (X10, FarObj.cs) and the gate-true lots are
    // household lots: neither is ever modelled. Nothing here starts a fire, except the test-only "burn" of FarFireCheck.
    // Counters [6020-6039]: rows skipped at park, rows kept (block), kept for a household near, fireNearHousehold (a gate-true
    // lot that reached a park, or a row modelled with its gate or a household near: must be 0), rows left to EA at promote,
    // checks covered (capped), forced seeds, seeded lots whose EA state differs from the model (must be 0), test fires, errors;
    // 6030-6039 spare.
    public static partial class Fixes
    {
        const int kFf = 6020;
        const float kFfExposureM = 30f;  // [inferred] a fire's reach for a household Sim (docs/331 E2); a far fire never starts, so this only widens the guard
        static bool sFoFire;
        static int sFfGateHh, sFfSeeded, sFfSeedBad, sFfBurns, sFfErrors;
        static Fireplace sFfSeed;
        static bool sFfBurned;

        // FaRowOf (FarApply.cs), before its one-shot filter: true = the timer is a lit fireplace's catch-fire check and this
        // decided the row (skipped or not). rows: read the model row (park only); false = a resnap, the stored class is used.
        static bool FfRowOf(int i, object t, bool rows)
        {
            Delegate cb = sFmCallBack.GetValue(t) as Delegate;
            Fireplace fp = cb == null ? null : cb.Target as Fireplace;
            if (fp == null || cb.Method.Name != "CheckForObjectsToCatchOnFire" || fp.HasBeenDestroyed || !ReferenceEquals(FaGet(sFaObjRef, t), fp)) return false;
            if (!(bool)sFpRepeating.GetValue(t, null) || Convert.ToBoolean(FaGet(sFaYield, t))) return true;  // not EA's 5 min check: ends the park
            sFaObj[i] = fp.ObjectId.Value;
            if (!rows) return true;
            Lot lot = fp.LotCurrent;
            FarObjFire.FireRow f = new FarObjFire.FireRow();
            f.Obj = sFaObj[i];
            f.Due = ((DateAndTime)sFpDue.GetValue(t)).Ticks;
            f.Period = Math.Max(1L, SimClock.ConvertToTicks((float)sFpLen.GetValue(t), (TimeUnit)sFpUnit.GetValue(t, null)));
            f.Gate = lot == null || FfGate(lot);
            f.HhNear = lot == null || FfHhNear(lot);
            if (lot != null && f.Gate) sFfGateHh++;  // the pass rows (X1, X6, X7, X8) should have kept this lot out
            if (FarObjFire.Skip(f)) { sFaCls[i] = FarObjClasses.CFire; sFaRow[i] = f; FarObjFire.Skips++; }
            else { FarObjFire.Blocks++; if (f.HhNear && !f.Gate) FarObjFire.HhBlocks++; }
            return true;
        }

        // EA's FireManager.AddFire(pos, false) gate [verified decompiled]: a fire is created only when the active actor has a home
        // lot and the lot is in a fire emergency or the household owns it as a residential lot (home or real estate).
        static bool FfGate(Lot lot)
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) return false;
            return lot.FireManager == null || lot.FireManager.EmergencyFireSituation.ToString() != "None" || a.HouseholdOwnsResidentialLot(lot);
        }

        // A household or selected Sim (IsPlayerSim) within kFfExposureM of the lot's circle, or the home lot's circle that near.
        // Scope not known = near (docs/350 X8).
        static bool FfHhNear(Lot lot)
        {
            Household hh = Household.ActiveHousehold;
            if (hh == null || PlumbBob.SelectedActor == null) return true;
            Vector3 c; float r;
            long now = SimClock.CurrentTicks;
            UfLotShape(lot, now, out c, out r);
            if (hh.LotHome != null)
            {
                Vector3 hc; float hr;
                UfLotShape(hh.LotHome, now, out hc, out hr);
                if (FfWithin(hc, c, r + hr + kFfExposureM)) return true;
            }
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && IsPlayerSim(s) && FfWithin(s.Position, c, r + kFfExposureM)) return true;
            return false;
        }
        static bool FfWithin(Vector3 a, Vector3 b, float d) { float dx = a.x - b.x, dz = a.z - b.z; return dx * dx + dz * dz < d * d; }

        static void FfCounters(int[] c)
        {
            c[kFf] = FarObjFire.Skips; c[kFf + 1] = FarObjFire.Blocks; c[kFf + 2] = FarObjFire.HhBlocks; c[kFf + 3] = FarObjFire.NearHousehold + sFfGateHh;
            c[kFf + 4] = FarObjFire.Left; c[kFf + 5] = (int)Math.Min(int.MaxValue, FarObjFire.Checks);
            c[kFf + 6] = sFfSeeded; c[kFf + 7] = sFfSeedBad; c[kFf + 8] = sFfBurns; c[kFf + 9] = sFfErrors;
        }

        // ---- forced repros (farfire-block, farfire-model-promote, farfire-household-never) --------------------------------
        // seed: lights (EA's own StartFire) the first unlit, unburnt fireplace on the first FarLight / FarParked lot (lot id
        // order) that is not exempt, has no actor, no household near and a false gate. EA arms the 5 min check unless fireproof.
        static string FfSeed()
        {
            if (!sFarWorld) return "no world";
            sFfSeed = null; sFfBurned = false;
            MethodInfo start = typeof(Fireplace).GetMethod("StartFire", kInstAll, null, Type.EmptyTypes, null);
            if (start == null) return "Fireplace.StartFire not found";
            Lot pick = null; Fireplace pf = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l.HasBeenDestroyed || (pick != null && l.LotId > pick.LotId)) continue;
                int st = FarObjModel.State(l.LotId);
                if (st < FarObjModel.FarLight || st > FarObjModel.FarParked || l.GetAllActorsCount() != 0 || FarLotExempt(l) || FfGate(l) || FfHhNear(l)) continue;
                foreach (Fireplace f in l.GetObjects<Fireplace>()) if (f != null && !f.HasBeenDestroyed && !f.IsLit) { pick = l; pf = f; break; }
            }
            if (pf == null) return "no unlit fireplace on a far lot";
            start.Invoke(pf, null);
            sFfSeed = pf;
            sFfSeeded++;
            return "lot 0x" + pick.LotId.ToString("X") + ", state " + FarObjModel.State(pick.LotId) + ", fireplace " + pf.ObjectId.Value + ", lit " + pf.IsLit + ", check armed " + FfArmed(pf);
        }
        static bool FfArmed(Fireplace f)
        {
            FieldInfo h = typeof(Fireplace).GetField("mCatchOnFireHandle", kInstAll);
            return h != null && h.GetValue(f) is AlarmHandle && (AlarmHandle)h.GetValue(f) != AlarmHandle.kInvalidHandle;
        }

        // seeded: EA's state of the seeded lot against the model. Not burned: the model starts no fire, so EA's fire count must be 0.
        // Burned: the lot must be out of the machine (X10: Excluded, no FarHold row).
        static string FfSeeded()
        {
            if (sFfSeed == null || sFfSeed.HasBeenDestroyed || sFfSeed.LotCurrent == null) return "not seeded";
            Lot lot = sFfSeed.LotCurrent;
            int st = FarObjModel.State(lot.LotId), fires = lot.FireManager == null ? -1 : lot.FireManager.FireCount;
            bool held = FarHoldCore.IsModel(lot.LotId);
            bool bad = sFfBurned ? st != FarObjModel.Excluded || held : fires != 0;
            if (bad) sFfSeedBad++;
            return "lot 0x" + lot.LotId.ToString("X") + ", state " + st + ", held " + held + ", lit " + sFfSeed.IsLit + ", check armed " + FfArmed(sFfSeed)
                + ", gate " + FfGate(lot) + ", hh near " + FfHhNear(lot) + ", burned " + sFfBurned + ", ea fires " + fires + ", model starts 0, equal " + !bad;
        }

        // burn (test only): a fire in front of the seeded fireplace through EA's Fire.CreateFire (AddFire's household gate is
        // skipped: an NPC lot never takes a fire otherwise). Refused on a lot that is exempt, gate-true or has a household near.
        static string FfBurn()
        {
            if (sFfSeed == null || sFfSeed.HasBeenDestroyed || sFfSeed.LotCurrent == null) return "not seeded";
            Lot lot = sFfSeed.LotCurrent;
            if (FarLotExempt(lot) || FfGate(lot) || FfHhNear(lot)) return "refused (household lot or near)";
            LotLocation loc = LotLocation.Invalid;
            ulong id = World.GetLotLocation(sFfSeed.Position + sFfSeed.ForwardVector, ref loc);
            if (id != lot.LotId) return "front tile not on the lot";
            if (Sims3.Gameplay.Objects.Fire.CreateFire(id, loc) == null) return "EA made no fire";
            sFfBurned = true; sFfBurns++;
            return "fire on lot 0x" + id.ToString("X") + ", fires " + lot.FireManager.FireCount;
        }

        // home: the active household's home lot is gate-true (EA would burn it), never parked or held, never modelled.
        static string FfHome()
        {
            Household hh = Household.ActiveHousehold;
            Lot home = hh == null ? null : hh.LotHome;
            if (home == null) return "no home lot";
            int st = FarObjModel.State(home.LotId);
            bool held = FarHoldCore.IsModel(home.LotId);
            if (st == FarObjModel.FarParked || held) sFpParkedHh++;
            return "home 0x" + home.LotId.ToString("X") + ", gate " + FfGate(home) + ", state " + st + ", held " + held;
        }

        // Harness entry (reflect_call), diagnostics only: "" / "counts", "seed", "seeded", "burn", "home".
        public static string FarFireCheck(string what)
        {
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                if (what == "seed") r = FfSeed();
                else if (what == "seeded") r = FfSeeded();
                else if (what == "burn") r = FfBurn();
                else if (what == "home") r = FfHome();
            }
            catch (Exception e) { sFfErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "farfire: " + what + (r.Length > 0 ? ": " + r : "") + "; fire " + sFoFire + ", apply " + FaOn() + ", skip " + FarObjFire.Skips + ", block " + FarObjFire.Blocks
                + ", hh block " + FarObjFire.HhBlocks + ", fireNearHousehold " + (FarObjFire.NearHousehold + sFfGateHh) + ", left " + FarObjFire.Left + ", checks " + FarObjFire.Checks
                + ", seeded " + sFfSeeded + ", seedBad " + sFfSeedBad + ", burns " + sFfBurns + ", parked " + FarObjModel.ParkedLots + ", parkedHousehold " + sFpParkedHh + ", errors " + sFfErrors;
            DiagLine(r);
            return r;
        }
    }
}
