using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // basecamprepush (tuning kBaseCampRepush, ON by default since 2026-12-22, proven in game; docs/2583). EA bug fix [verified, decompiled
    // FutureHobo / TimeTravelerRole / RoleExplorer .SimulateRole, RoleManagerTask, InteractionQueue.CancelAllInteractions]:
    // between kTimeToGoBackToBaseCamp (22) and kTimeToReleaseFromBaseCamp (6), a role Sim whose current lot is not the base
    // camp (kEP11_BaseCampFuture for the future hobo and time traveler, kEP1_BaseCamp for the World Adventures explorer) gets
    // CancelAllInteractions and a new VisitCommunityLot to the first base-camp lot, on every SimulateRole call.
    // RoleManagerTask calls SimulateRole about every 30 sim-minutes, and CancelAllInteractions cancels the running trip too, so
    // AddAfterCheckingForDuplicates never sees a duplicate: a trip longer than one tick is restarted each tick and the Sim
    // never reaches the camp. The body also reads LotCurrent.CommercialLotSubType without the null check it makes later.
    // Fix: a prefix. At night, when the Sim's queue already holds a VisitCommunityLot to EA's base-camp lot (EA's own pick,
    // the first lot of that subtype), EA's cancel and re-push are skipped for this tick and only EA's
    // UpdateFulfillingLot(camp) runs, as EA's branch does; with no current lot the tick is skipped (EA's body would throw and
    // has nothing else to do then). Otherwise EA's body runs. Every role Sim (all NPCs: tourist and NPC households). No
    // teleport, nothing faked or saved differently. The hooks go in only when the switch is on at load.
    // Counters [13630] re-pushes skipped (trip kept), [13631] ticks skipped with no current lot, [13632] errors; switch off
    // (hooks in from load, switch flipped off at runtime): [14520] trips EA restarts (would keep), [14521] no-lot ticks EA runs
    // (would skip). The detection is read-only and runs only on SimulateRole ticks of these three roles, so it also runs off.
    public static partial class Fixes
    {
        const int kBcrKept = 13630, kBcrNoLot = 13631, kBcrErrors = 13632, kBcrWouldKeep = 14520, kBcrWouldNoLot = 14521;

        static void ApplyBaseCampRepush()
        {
            if (!ShortcutOn("basecamprepush")) return;
            Patch(typeof(FutureHobo), "SimulateRole", typeof(BcrHoboHook), "SimHook", "SimOrig");
            Patch(typeof(TimeTravelerRole), "SimulateRole", typeof(BcrTravelerHook), "SimHook", "SimOrig");
            Patch(typeof(RoleExplorer), "SimulateRole", typeof(BcrExplorerHook), "SimHook", "SimOrig");
        }

        // EA's own night window of that role class (its private tunables, read at use).
        static bool BcrNight(Type role)
        {
            FieldInfo go = role.GetField("kTimeToGoBackToBaseCamp", kStaticAll), rel = role.GetField("kTimeToReleaseFromBaseCamp", kStaticAll);
            if (go == null || rel == null) return false;
            return SimClock.IsTimeBetweenTimes(SimClock.Hours24, (float)go.GetValue(null), (float)rel.GetValue(null));
        }

        // EA's pick: the first lot of that subtype in LotManager.AllLots.
        static Lot BcrCamp(CommercialLotSubType camp)
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.CommercialLotSubType == camp) return l;
            return null;
        }

        static bool BcrTripUnderway(Sim s, Lot camp)
        {
            if (camp == null || s.InteractionQueue == null) return false;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
            {
                VisitCommunityLot v = ii as VisitCommunityLot;
                if (v != null && v.Target == camp) return true;
            }
            return false;
        }

        // True: skip EA's body this tick.
        static bool BcrSkip(Role role, Type roleType, CommercialLotSubType campType)
        {
            try
            {
                Sim s = role.IsActive ? role.SimInRole : null;
                bool night = s != null && BcrNight(roleType);
                Lot cur = s == null ? null : s.LotCurrent;
                Lot camp = night && cur != null && cur.CommercialLotSubType != campType ? BcrCamp(campType) : null;
                int d = BaseCampRepushCore.Decide(true, role.IsActive, s != null, night, cur == null, cur != null && cur.CommercialLotSubType == campType,
                    camp != null && BcrTripUnderway(s, camp));
                if (d != BaseCampRepushCore.kEa && !ShortcutOn("basecamprepush"))
                {
                    PatchCounters()[d == BaseCampRepushCore.kKeepTrip ? kBcrWouldKeep : kBcrWouldNoLot]++;
                    return false;  // EA's body runs
                }
                if (d == BaseCampRepushCore.kKeepTrip)
                {
                    role.UpdateFulfillingLot(camp.LotId);  // what EA's branch does besides the cancel and push
                    PatchCounters()[kBcrKept]++;
                    return true;
                }
                if (d == BaseCampRepushCore.kNoLot) { PatchCounters()[kBcrNoLot]++; return true; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBcrErrors]++; }
            return false;
        }

        // Agent check: hooks, switch, role Sims now on a base-camp trip at night, counters.
        public static string BaseCampRepushCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "basecamprepush result (switch " + (ShortcutOn("basecamprepush") ? "on" : "off") + "): would " + kBcrWouldKeep + "="
                    + c[kBcrWouldKeep] + ", fixed " + kBcrKept + "=" + c[kBcrKept] + ", errors " + kBcrErrors + "=" + c[kBcrErrors]
                    + ", would-nolot " + kBcrWouldNoLot + "=" + c[kBcrWouldNoLot] + ", nolot " + kBcrNoLot + "=" + c[kBcrNoLot];
                DiagLine(line);
                return line;
            }
            return "basecamprepush " + what + ": hooks=" + (EpSwapCount(typeof(BcrHoboHook)) + EpSwapCount(typeof(BcrTravelerHook)) + EpSwapCount(typeof(BcrExplorerHook)))
                + "/3 switch=" + (ShortcutOn("basecamprepush") ? 1 : 0) + " camps=" + (BcrCamp(CommercialLotSubType.kEP11_BaseCampFuture) != null ? 1 : 0)
                + "+" + (BcrCamp(CommercialLotSubType.kEP1_BaseCamp) != null ? 1 : 0)
                + " kept=" + c[kBcrKept] + " nolot=" + c[kBcrNoLot] + " errors=" + c[kBcrErrors];
        }

        // Swapped onto FutureHobo.SimulateRole: `this` is EA's role.
        public class BcrHoboHook
        {
            public void SimHook(float minPassed)
            {
                if (BcrSkip((Role)(object)this, typeof(FutureHobo), CommercialLotSubType.kEP11_BaseCampFuture)) return;
                SimOrig(minPassed);
            }
            public void SimOrig(float minPassed) { } // receives FutureHobo.SimulateRole
        }

        // Swapped onto TimeTravelerRole.SimulateRole: `this` is EA's role.
        public class BcrTravelerHook
        {
            public void SimHook(float minPassed)
            {
                if (BcrSkip((Role)(object)this, typeof(TimeTravelerRole), CommercialLotSubType.kEP11_BaseCampFuture)) return;
                SimOrig(minPassed);
            }
            public void SimOrig(float minPassed) { } // receives TimeTravelerRole.SimulateRole
        }

        // Swapped onto RoleExplorer.SimulateRole: `this` is EA's role.
        public class BcrExplorerHook
        {
            public void SimHook(float minPassed)
            {
                if (BcrSkip((Role)(object)this, typeof(RoleExplorer), CommercialLotSubType.kEP1_BaseCamp)) return;
                SimOrig(minPassed);
            }
            public void SimOrig(float minPassed) { } // receives RoleExplorer.SimulateRole
        }
    }
}
