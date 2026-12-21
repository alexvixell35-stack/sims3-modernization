using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // burglarfightspot (docs/2162, default off, EA bug fix, built from code, not yet run in game).
    // [verified, decompiled + ilspycmd] PoliceSituation+FightBurglar.Init puts the burglar in WaitToBeFought (it stands
    // still), pushes the other Sims within 8 m away and forces the cop's SituationSocial "Fight!" on the burglar with
    // OnFightFailed. SocialJigTwoPerson.PlaceJig places the fight jig with FindGoodLocationNearby around the burglar only.
    // OnFightFailed re-arms DoAssessment after 1 minute up to Police.kMaxNumFightFailures, then the burglar leaves with the
    // loot (SetToLeave: LeaveSuccessful, not defeated). Nothing moves the burglar between tries, so a burglar standing where
    // the jig does not fit (tight room or hall) makes every retry fail the same way, with the cop's route-fail balloon.
    // Fix, at EA's retry point (DoAssessment, which only OnFightFailed's retry alarm calls): when EA's own jig test fails
    // where the burglar stands, find the nearest spot on the same lot and level within 8 m where the jig fits
    // (World.FindGoodLocation with PlaceJig's constraints, then EA's test again at the burglar's slot), and walk the burglar
    // there (EA's Terrain.GoHere: a normal route, never a teleport; no end on a Sim or near a crib). EA's retry alarm is
    // re-armed, same delay and name, while the walk runs (at most BfsCore.kMaxWaitTicks times); then EA's DoAssessment
    // runs unchanged. EA's retry count and values are untouched. Any surprise (no spot, jig already fits, walk refused,
    // state moved on, a household burglar) runs EA's DoAssessment at once. Session-only state; no save data, no hh variant
    // (only the NPC burglar is moved). Swapped only when kBurglarFightSpot is True at load (ApplyTuned).
    // Counters [11100] cases (EA's jig test looked at), [11101] walks pushed, [11102] retry alarms re-armed while walking,
    // [11103] walks ended (EA's retry ran), [11104] wait cap reached (EA's retry ran), [11105] jig fits where the burglar
    // stands (EA untouched), [11106] no spot found (EA untouched), [11107] walk not pushed (EA untouched), [11108] errors,
    // [16231] would-fix: switch off at runtime (hook swapped at load), the burglar would walk (spot found where EA's jig fails).
    public static partial class Fixes
    {
        const FindGoodLocationBooleans kBfsFgl = FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement;  // SocialJigTwoPerson.PlaceJig's
        static readonly FieldInfo sBfsBurglar = typeof(PoliceSituation).GetField("mBurglar", kInstAll);
        static readonly FieldInfo sBfsDelay = typeof(PoliceSituation.FightBurglar).GetField("mDelayAlarm", kInstAll);
        static readonly Dictionary<PoliceSituation.FightBurglar, BfsRec> sBfs = new Dictionary<PoliceSituation.FightBurglar, BfsRec>();
        static int sBfsLogged;

        sealed class BfsRec { public InteractionInstance Walk; public int Ticks; }

        static void ApplyBurglarFightSpot()
        {
            if (!Instantiator.kBurglarFightSpot) return;
            if (sBfsBurglar == null || sBfsBurglar.FieldType != typeof(Sim) || sBfsDelay == null || sBfsDelay.FieldType != typeof(AlarmHandle))
            {
                TunedLog("kBurglarFightSpot", false, "burglarfightspot: PoliceSituation.mBurglar / FightBurglar.mDelayAlarm not found");
                return;
            }
            bool ok = Patch(typeof(PoliceSituation.FightBurglar), "DoAssessment", Type.EmptyTypes, typeof(BfsHook), "AssessHook", "AssessOrig");
            TunedLog("kBurglarFightSpot", ok, "burglarfightspot: PoliceSituation+FightBurglar.DoAssessment");
        }

        static void BfsLog(string s)
        {
            if (sBfsLogged++ < 40) DiagLine("burglarfightspot: " + s);
        }

        static bool BfsAlive(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null; }

        // EA's jig test (SocialJigTwoPerson.PlaceJig): FindGoodLocationNearby around the burglar, offset by its slot.
        static bool BfsEaFits(GameObject jig, Vector3 at, Vector3 forward, float offset)
        {
            Vector3 p = World.SnapToFloor(at), f = forward;
            return GlobalFunctions.FindGoodLocationNearby(jig, ref p, ref f, 0f - offset, GlobalFunctions.FindGoodLocationStrategies.All, kBfsFgl);
        }

        // 0 = the jig fits where the burglar stands, 1 = dest set, 2 = no spot
        static int BfsFindSpot(Sim cop, Sim burglar, out Vector3 dest)
        {
            dest = burglar.Position;
            SocialJigTwoPerson jig = SocialJigTwoPerson.CreateJigForTwoPersonSocial(cop, burglar) as SocialJigTwoPerson;
            if (jig == null) return 2;
            try
            {
                Slot slotB = jig.GetSlotForActor(burglar, false);
                float offset = (jig.GetPositionOfSlot(slotB) - jig.Position).Length();
                if (BfsEaFits(jig, burglar.Position, -burglar.ForwardVector, offset)) return 0;
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(burglar.Position, kBfsFgl);
                fgl.MaximumSearchRadius = BfsCore.kMaxSpotDistance;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(jig, fgl, out pos, out fwd)) return 2;
                jig.SetPosition(pos);
                jig.SetForward(fwd);
                Vector3 end = jig.GetPositionOfSlot(slotB);
                Lot lot = burglar.LotCurrent;
                LotLocation loc = LotLocation.Invalid;
                ulong lotId = World.GetLotLocation(end, ref loc);
                bool ok = BfsCore.SpotOk(lot != null && lotId == lot.LotId, loc.mLevel == burglar.Level, BuFlat(end, burglar.Position),
                    BuSimAt(end, burglar, lot), CcCrib(lot, end), BfsEaFits(jig, end, fwd, offset));
                if (!ok) return 2;
                dest = end;
                return 1;
            }
            finally { jig.Destroy(); }
        }

        // EA's own retry alarm again (OnFightFailed's delay, name and type), kept in EA's field
        static bool BfsRearm(PoliceSituation.FightBurglar fb, Sim cop)
        {
            AlarmHandle h = cop.AddAlarm(1f, TimeUnit.Minutes, fb.DoAssessment, "Police delay alrm", AlarmType.DeleteOnReset);
            if (h == AlarmHandle.kInvalidHandle) return false;
            sBfsDelay.SetValue(fb, h);
            return true;
        }

        // True: EA's retry was put off by one re-armed alarm (the burglar walks); false: EA's DoAssessment runs now.
        static bool BfsBeforeRetry(PoliceSituation.FightBurglar fb)
        {
            int[] c = PatchCounters();
            PoliceSituation p = fb.Parent;
            Sim cop = p == null ? null : p.Worker;
            Sim burglar = p == null ? null : sBfsBurglar.GetValue(p) as Sim;
            bool current = p != null && p.Child == fb && BfsAlive(cop) && BfsAlive(burglar) && burglar.LotCurrent == p.Lot;
            BurglarSituation bs = current ? ServiceSituation.FindServiceSituationInvolving(burglar) as BurglarSituation : null;
            BfsRec r;
            sBfs.TryGetValue(fb, out r);
            bool live = r != null && r.Walk != null && current && burglar.InteractionQueue.HasInteraction(r.Walk);
            bool on = ShortcutOn("burglarfightspot"), waiting = bs != null && bs.Child is BurglarSituation.WaitToBeFought, player = current && IsPlayerSim(burglar);
            int d = BfsCore.Decide(on, current, waiting, player, r == null ? 0 : 1, live, r == null ? 0 : r.Ticks);
            if (!on && r == null && BfsCore.Decide(true, current, waiting, player, 0, false, 0) == BfsCore.Walk)
            {
                // off path (repro-1221): the same spot search, read only (its temporary jig is destroyed); EA's retry runs as before
                Vector3 wd;
                if (BfsFindSpot(cop, burglar, out wd) == 1) c[16231]++;
            }
            if (d == BfsCore.Wait)
            {
                r.Ticks++;
                if (BfsRearm(fb, cop)) { c[11102]++; return true; }
                d = BfsCore.Pass;
            }
            if (d == BfsCore.Pass)
            {
                if (r != null) { sBfs.Remove(fb); c[live ? 11104 : 11103]++; }
                return false;
            }
            // Walk
            c[11100]++;
            Vector3 dest;
            int spot = BfsFindSpot(cop, burglar, out dest);
            if (spot != 1) { c[spot == 0 ? 11105 : 11106]++; return false; }
            Terrain.GoHere go = Terrain.GoHere.GetSingleton(burglar, dest).CreateInstance(Terrain.Singleton, burglar, new InteractionPriority(InteractionPriorityLevel.High), false, false) as Terrain.GoHere;
            if (go == null) { c[11107]++; return false; }
            go.SetDestination(dest, false);
            if (!burglar.InteractionQueue.Add(go)) { c[11107]++; return false; }
            if (!BfsRearm(fb, cop)) { c[11107]++; return false; }  // EA's retry runs now; its Init cancels the walk
            if (sBfs.Count > 16) sBfs.Clear();  // entries of situations that ended mid-walk
            sBfs[fb] = new BfsRec { Walk = go };
            c[11101]++;
            BfsLog("burglar " + burglar.ObjectId.Value + " walks " + BuFlat(dest, burglar.Position).ToString("0.0") + " m to a spot where the fight fits (try " + p.NumFightsAttempted + "/" + Police.kMaxNumFightFailures + ")");
            return true;
        }

        public class BfsHook
        {
            public void AssessHook()
            {
                bool wait = false;
                try { wait = BfsBeforeRetry((PoliceSituation.FightBurglar)(object)this); } catch (Exception) { PatchCounters()[11108]++; wait = false; }
                if (!wait) AssessOrig();
            }
            public void AssessOrig() { } // receives PoliceSituation+FightBurglar.DoAssessment's original body
        }
    }
}
