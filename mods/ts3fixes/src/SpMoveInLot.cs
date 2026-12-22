using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spmoveinlot (tuning kSpMoveInLot, ON by default, logic fix; docs/4005).
    //
    // [verified, decompiled MoveInHousehold / LotManager.SelectRandomLotForNPCMoveIn / Lot.CanSupportPopulation] A homeless
    // NPC household gets a home through "Move In Household": EA takes a uniform random pick among every free residential
    // lot that passes CanSupportPopulation (a fridge, enough bed spots). Neither the household's money nor the size of the
    // home counts: a broke single moves into the town's most expensive 8-bed mansion as easily as into a starter home, and
    // a big family's best fit is as likely as any other lot. EA's own real-estate code prices a lot with Lot.Cost against
    // FamilyFunds (RealEstateManager.ChooseLot doFundsCheck, TravelUtil); story progression leaves both values unused.
    // Fix: after EA's factory has built the action and picked its lot, the pick is redone among the same candidates (EA's
    // own picker, EA's own LotHelper rule: free, not a community lot, CanSupportPopulation with the bot-bed fallback):
    // lots whose Lot.Cost is within the household's FamilyFunds first (all candidates when none is), then the lots among
    // those with the fewest bed spots, one of them at random. EA's lot is kept when it is already in that set. No new
    // numbers; no EA tuning value changes; nothing is charged (story move-ins stay free, as in EA).
    // Third-party: simler90's core mod replaces MoveInHousehold's ctor (its own lot picker); when its assembly is the
    // loaded one, nothing is swapped.
    //
    // Counters: [37650] would (a lot the fix would change, runtime switch off: EA's kept), [37651] lots changed,
    // [37652] errors (EA's lot). Check: SpMoveInLotChecks.cs.
    public static partial class Fixes
    {
        const int kMiWould = 37650, kMiFixed = 37651, kMiErrors = 37652;
        static readonly Type sMiType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveInHousehold");
        static readonly Type sMiFactory = sMiType == null ? null : sMiType.GetNestedType("Factory", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sMiLotId = sMiType == null ? null : sMiType.GetField("mLotId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static bool sMiSwapped;

        static bool MiSimler()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplySpMoveInLot()
        {
            if (!ShortcutOn("spmoveinlot")) return;
            if (sMiFactory == null || sMiLotId == null) { AppliedLog().Add("spmoveinlot: not found: MoveInHousehold+Factory / mLotId"); return; }
            if (MiSimler()) { AppliedLog().Add("spmoveinlot: simler90's core mod replaces MoveInHousehold's lot pick; left as the mod has it"); return; }
            Patch(sMiFactory, "CreateAction", null, typeof(MiHook), "CreateHook", "CreateOrig");
            sMiSwapped = true;
        }

        // EA's LotHelper.SupportsHousehold, on EA's own CanSupportPopulation.
        static bool MiSupports(Lot lot, int members, bool bot) { return lot.Household == null && !lot.IsCommunityLot && lot.CanSupportPopulation(members, bot); }

        // EA's candidate set for a household, through EA's own picker (its world, reserved, apartment and dorm filters).
        internal static List<Lot> MiCandidates(Household h)
        {
            List<Lot> found = new List<Lot>();
            int n = h.NumActorMembersCountingPregnancy;
            bool bot = h.HasServoBot();
            LotManager.SelectRandomLotForNPCMoveIn(delegate (Lot l) { if (MiSupports(l, n, bot)) found.Add(l); return false; });
            if (bot && found.Count == 0)
                LotManager.SelectRandomLotForNPCMoveIn(delegate (Lot l) { if (MiSupports(l, n, false)) found.Add(l); return false; });
            return found;
        }

        static int MiBeds(Lot l) { Lot.LotMetrics m = default(Lot.LotMetrics); l.GetLotMetrics(ref m); return m.BedCount; }

        // Pure on (cost, beds) rows: the preferred set (affordable first, then fewest bed spots). Returns indexes.
        internal static List<int> MiPreferred(int[] cost, int[] beds, int funds)
        {
            List<int> pool = new List<int>();
            for (int i = 0; i < cost.Length; i++) if (cost[i] <= funds) pool.Add(i);
            if (pool.Count == 0) for (int i = 0; i < cost.Length; i++) pool.Add(i);
            int min = int.MaxValue;
            foreach (int i in pool) if (beds[i] < min) min = beds[i];
            List<int> best = new List<int>();
            foreach (int i in pool) if (beds[i] == min) best.Add(i);
            return best;
        }

        // The lot the fix wants for this action; null = keep EA's (no household, no lot, or EA's lot already preferred).
        internal static Lot MiChoose(StoryAction action, out Household h, out Lot ea)
        {
            h = null; ea = null;
            MoveInHousehold mi = action as MoveInHousehold;
            if (mi == null || mi.HouseholdId == 0) return null;
            ulong lotId = (ulong)sMiLotId.GetValue(mi);
            if (lotId == 0) return null;
            h = Household.Find(mi.HouseholdId);
            ea = LotManager.GetLot(lotId);
            if (h == null || ea == null) return null;
            List<Lot> cands = MiCandidates(h);
            if (cands.Count == 0) return null;
            int[] cost = new int[cands.Count], beds = new int[cands.Count];
            for (int i = 0; i < cands.Count; i++) { cost[i] = cands[i].Cost; beds[i] = MiBeds(cands[i]); }
            List<int> best = MiPreferred(cost, beds, h.FamilyFunds);
            foreach (int i in best) if (cands[i] == ea) return null;
            return cands[RandomUtil.GetInt(best.Count - 1)];
        }

        // Applies the choice to an action EA's factory built; the hook and the force step both come here.
        internal static void MiAdjust(StoryAction action)
        {
            if (!sMiSwapped) return; // off at load, or simler90's core mod picks the lot
            try
            {
                Household h; Lot ea;
                Lot pick = MiChoose(action, out h, out ea);
                if (pick == null) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("spmoveinlot")) { c[kMiWould]++; return; } // switch flipped off after load: EA's lot
                sMiLotId.SetValue(action, pick.LotId);
                c[kMiFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMiErrors]++; }
        }

        public class MiHook
        {
            public StoryAction CreateHook(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning)
            {
                StoryAction a = CreateOrig(actionParams, tuning);
                if (a != null) MiAdjust(a);
                return a;
            }
            public StoryAction CreateOrig(StoryProgressionService.StoryActionCreationParams actionParams, ActionTuning tuning) { return null; } // the original
        }
    }
}
