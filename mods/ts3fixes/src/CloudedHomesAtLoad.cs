using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §216 homes at load (kCloudedHomesAtLoad, default off; core CloudedHomesCore). With it on, the mark may bear an
    // empty home-capable lot while the household is unknown (CbHomeGate), and every EA path that puts a household on a lot
    // pages the lot in whole first:
    // - Lot.MoveIn (player, NPC, travel, SU, roommate): CbLotHook.MoveInHook -> HlPageSync (retries, unfinished line);
    // - WA / future arrival: TravelUtil.ProcessDeedsAndMoveInHousehold (ChooseHomeLot picker reads the lots) -> DeedsHook;
    // - SU arrival: TravelUtil.MoveIntoUniversityHousehold (its IsLotEmptyFromObjects filter reads the lots) -> UniHook;
    // - any travel arrival at world start (before PostTravelingFixUp and the arrival placement): HlArrivalWorldStart.
    // Edit Town (every lot), Play Flow (every vacant lot), NPC pick, real estate and the move dialog keep their own pre-hooks.
    public static partial class Fixes
    {
        const int kHlTries = 3;   // whole synchronous page-ins per lot before the orig runs (a lag / flush defer answers next try)

        static bool HlOn() { return Instantiator.kCloudedHomesAtLoad && ShortcutOn("cloudedborn") && CbLive(); }

        static void ApplyCloudedHomesAtLoad()
        {
            Patch(typeof(TravelUtil), "ProcessDeedsAndMoveInHousehold", typeof(CbHomesHooks), "DeedsHook", "DeedsOrig");
            Patch(typeof(TravelUtil), "MoveIntoUniversityHousehold", typeof(CbHomesHooks), "UniHook", "UniOrig");
        }

        static bool HlBorn(ulong id) { return CbCount() > 0 && CbIndex(id) >= 0; }
        static bool HlPage(ulong id, string why) { CbFirst(LotManager.GetLot(id), why); return true; }

        // household scope of the Sims EA is about to place (CloudedHomesCore.Required): unknown counts as household
        static bool HlRequired(Household hh)
        {
            int n = 0, ex = 0, pl = 0;
            try
            {
                if (hh != null)
                    foreach (Sim s in hh.AllActors) { n++; if (HouseholdExempt(s)) ex++; if (IsPlayerSim(s)) pl++; }
            }
            catch (Exception) { n = 0; }
            return CloudedHomesCore.Required(n, ex, pl);
        }

        // the born lots this arrival may put the household on (CloudedHomesCore.ArrivalCandidate)
        static List<ulong> HlArrivalCandidates(Household hh)
        {
            List<ulong> l = new List<ulong>();
            if (CbCount() <= 0) return l;
            Dictionary<ulong, bool> owned = new Dictionary<ulong, bool>();
            ulong home = 0;
            try
            {
                if (hh != null && hh.LotHome != null) home = hh.LotHome.LotId;
                if (hh != null) foreach (PropertyData p in hh.RealEstateManager.GetAllVacationHomesInWorld(GameUtils.GetCurrentWorld())) owned[p.LotId] = true;
            }
            catch (Exception) { }
            bool uni = GameUtils.GetCurrentWorld() == WorldName.University;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                Lot lot = LotManager.GetLot(id);
                if (lot == null) continue;
                try
                {
                    if (CloudedHomesCore.ArrivalCandidate(uni, lot.IsWorldLot, id == home, lot.IsBaseCampLotType,
                        lot.ResidentialLotSubType == ResidentialLotSubType.kEP1_PlayerOwnable, owned.ContainsKey(id),
                        lot.IsDormitoryLot || lot.IsCoedDormitoryLot, lot.IsApartmentLot, lot.IsResidentialLot, lot.Household != null)) l.Add(id);
                }
                catch (Exception) { l.Add(id); }   // unknown: page it in
            }
            return l;
        }

        // page the candidates in before EA's body; returns how many were born. The hook calls EA between this and HlAfter: its
        // frame can sleep, so no delegate of ours may sit in it (waitinglocals)
        static int HlPageAll(string why, List<ulong> cands, List<ulong> left)
        {
            int born = 0;
            foreach (ulong id in cands) if (HlBorn(id)) born++;
            CloudedHomesCore.PageBefore(true, cands, HlBorn, delegate (ulong id) { return HlPage(id, why); }, kHlTries, delegate { }, left);
            return born;
        }

        // log the ones still born (queues forbid the household-scope line)
        static void HlAfter(string why, int cands, int born, List<ulong> left, bool required)
        {
            CbDiag(CloudedHomesCore.ArrivalLine(why, cands, born, left.Count));
            foreach (ulong id in left) CbDiag(CloudedHomesCore.UnfinishedLine(id, why, required));
        }

        // Lot.MoveIn pre-hook with the switch on: the lot pages in whole before EA moves anyone in (retries, logged if it stays born)
        static void HlPageSync(Lot lot, string why, Household hh)
        {
            if (lot == null) return;
            ulong id = lot.LotId;
            bool was = HlBorn(id);
            CloudedHomesCore.PageBefore(true, new List<ulong>(new ulong[] { id }), HlBorn, delegate (ulong x) { return HlPage(x, why); }, kHlTries, delegate { }, null);
            if (was && HlBorn(id)) CbDiag(CloudedHomesCore.UnfinishedLine(id, why, HlRequired(hh)));
        }

        // world start of a travel arrival (WbCompleteHook): the travelling household is imported, nothing placed yet
        static void HlArrivalWorldStart()
        {
            if (!HlOn() || !GameStates.IsTravelling) return;
            Household hh = GameStates.TravelHousehold;
            List<ulong> c = HlArrivalCandidates(hh), left = new List<ulong>();
            bool required = HlRequired(hh);
            HlAfter("arrival world-start", c.Count, HlPageAll("arrival world-start", c, left), left, required);
        }

        public class CbHomesHooks
        {
            // WA / future arrival: ChooseHomeLot (base camp or an owned vacation home, picker reads the lots), then Lot.MoveIn
            public static void DeedsHook(Household household)
            {
                if (!HlOn()) { DeedsOrig(household); return; }
                List<ulong> c;
                try { c = HlArrivalCandidates(household); } catch (Exception x) { ShortcutLog("cloudedborn: homes-at-load deeds threw " + x.GetType().Name); c = new List<ulong>(); }
                List<ulong> left = new List<ulong>();
                bool required = HlRequired(household);
                int born = HlPageAll("arrival home pick", c, left);
                DeedsOrig(household);
                HlAfter("arrival home pick", c.Count, born, left, required);
            }
            public static void DeedsOrig(Household household) { } // receives TravelUtil.ProcessDeedsAndMoveInHousehold's original body

            // SU arrival: EA's own pick (coed dorm or a residential lot without a household that is not empty), then MoveIn
            public static void UniHook(Household household)
            {
                if (!HlOn()) { UniOrig(household); return; }
                List<ulong> c;
                try { c = HlArrivalCandidates(household); } catch (Exception x) { ShortcutLog("cloudedborn: homes-at-load university threw " + x.GetType().Name); c = new List<ulong>(); }
                List<ulong> left = new List<ulong>();
                bool required = HlRequired(household);
                int born = HlPageAll("arrival university pick", c, left);
                UniOrig(household);
                HlAfter("arrival university pick", c.Count, born, left, required);
            }
            public static void UniOrig(Household household) { } // receives TravelUtil.MoveIntoUniversityHousehold's original body
        }
    }
}
