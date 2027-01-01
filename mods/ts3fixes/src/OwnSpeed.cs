using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12707: meant to take less time in our own fixes; the gain is not measured in game yet. One switch, detailpriotick (ON), because only there an answer can come late.
    // EA asks each lot on each of its passes whether somebody of the played household is on it (Lot.CalculateDetailPriority).
    // detailprioexact (DetailPrio603.cs) answers that by going through the household for every single lot: 3.3 us per ask with six
    // members, measured in game. With detailpriotick the household is gone through once per tick and every other lot asked in
    // that tick looks at the short list of lots found then.
    // The list is made again when: the tick is another one, it is older than 100 ms (the pause has no ticks), the household is
    // another one or has another number of members. So the list can be one tick old (100 ms in the pause). A lot that simulates asks again in
    // the next tick. A lot that does not simulate asks only about every 30 ticks (kInactiveLotSleepTicks): when a member enters or leaves it in the
    // tick of its question, after the list was made, its level follows about 30 ticks later. The answer only sets how much detail a lot is drawn with. A null list or description still means EA's own body.
    // The older switch detailprio (off) has the same idea, but it builds EA's two lists each time and stands aside in the pause.
    // The slots below are for hooks that asked their switch by name on their usual path (4 times the cost of a slot, docs/12707).
    public static partial class Fixes
    {
        const int kOspWould = 123190, kOspDone = 123191, kOspErrors = 123192, kOspWalks = 123193, kOspBwPass = 123194, kOspBwQuick = 123195, kOspBwAsked = 123196;

        static readonly int kSwDpTick = SwSlot("detailpriotick"), kSwPermaMemo = SwSlot("permamemo"), kSwPermaVerify = SwSlot("permamemoverify"),
            kSwBridgeGuard = SwSlot("bridgeguard"), kSwVenueIntensity = SwSlot("venueintensity"), kSwAlarmZero = SwSlot("alarmzeroperiod"),
            kSwHbView = SwSlot("unseenhouseboatview"), kSwBathroomWait = SwSlot("bathroomwait"), kSwFacPlan = SwSlot("facilityplan"), kSwFacPlanHh = SwSlot("facilityplanhh");

        static readonly TickStamp sOspStamp = new TickStamp(), sOspOffStamp = new TickStamp();
        static readonly RefSet sOspLots = new RefSet();
        static int sOspHumans, sOspPets;

        // (int)LotDetailPriority from this tick's list, or -1 for "run EA's body" (a null description).
        static int DpTick(Household hh, List<SimDescription> humans, List<SimDescription> pets, Lot lot)
        {
            if (sOspStamp.Renew(Simulator.TicksElapsed(), hh, System.Environment.TickCount) || sOspHumans != humans.Count || sOspPets != pets.Count)
            {
                PatchCounters()[kOspWalks]++;
                bool ok = false;
                try
                {
                    sOspLots.Clear();
                    sOspHumans = humans.Count; sOspPets = pets.Count;
                    ok = DpGather(humans) && DpGather(pets);
                }
                finally { if (!ok) { sOspStamp.Reset(); PatchCounters()[kOspErrors]++; } }  // nothing kept: the next lot tries again
                if (!ok) return -1;
            }
            else PatchCounters()[kOspDone]++;
            return (int)(sOspLots.Contains(lot) ? LotDetailPriority.PlayerSim : LotDetailPriority.None);
        }

        // The lots of these members, each once; a member in a rabbit hole counts nowhere (EA's rule). False on a null description.
        static bool DpGather(List<SimDescription> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                SimDescription d = list[i];
                if (d == null) return false;
                if (!d.HasSameCASAGSFlags(kDpMask)) continue;
                Sim s = d.CreatedSim;
                if (s != null && s.RabbitHoleCurrent == null) sOspLots.Add(s.LotCurrent);
            }
            return true;
        }

        // Switch off: counts the asks that went through the household again within one tick.
        static void DpTickOff(Household hh)
        {
            if (!sOspOffStamp.Renew(Simulator.TicksElapsed(), hh, System.Environment.TickCount)) PatchCounters()[kOspWould]++;
        }

        // World load: the household and the lots of the world just left.
        static void DpTickWorldLoad() { sOspStamp.Reset(); sOspOffStamp.Reset(); sOspLots.Clear(); }

        // bathroomwait: this Sim's bladder is low, or soon will be (the planner's rule). For a Sim who is not waiting yet nothing else matters when it is not.
        static bool BwNeeds(Sim s, bool plan)
        {
            return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.Motives != null
                && !(s.Motives.GetMotiveValue(CommodityKind.Bladder) > kBwNeed && !(plan && FpBwSoon(s)));
        }

        // Somebody of this household waits or has to go. An entry of a Sim who died, moved out or belongs to another household does not count:
        // the loop never looks at it, and it must not keep every later pass from ending early.
        static bool BwAnyOpen(List<Sim> sims, Dictionary<ulong, BwWait> wait, bool plan)
        {
            for (int i = 0; i < sims.Count; i++)
                if (BwNeeds(sims[i], plan) || (wait.Count != 0 && sims[i] != null && wait.ContainsKey(sims[i].ObjectId.Value))) return true;
            return false;
        }
    }
}
