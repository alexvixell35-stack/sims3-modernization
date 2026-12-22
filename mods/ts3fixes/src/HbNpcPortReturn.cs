using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hbnpcportreturn (docs/2651, tuning kHbNpcPortReturn, ON by default: restores EA's intent, water/boats rule 12-22).
    //
    // [verified, decompiled Houseboat / Helm] Houseboat.NpcMovePortCallback (the daily alarm of a houseboat whose household is
    // not the active one) rolls kNpcMovePortDailyChance; when the roll wins it pushes Helm.MoveToPort to a random free port
    // (Helm.GetRandomValidPortForHousehold, which leaves out the boat's own port), and only "else if" the boat is
    // StationaryAtSea it pushes Helm.ReturnToPort (PushSimToReturnHouseboatToPort). With the roll won and no free port (or the
    // push refused), a boat at sea gets neither: it stays at sea at least another day although EA's own at-sea branch would have
    // sent it home.
    // Fix: after EA's callback, when the boat was StationaryAtSea with a port, still is, its household is not the active one,
    // and none of the household's young-adult-or-older Sims aboard (EA's own pick list) has a Move To Port or Return To Port
    // queued, push EA's PushSimToReturnHouseboatToPort for one of them (EA's random pick). NPC households only by EA's own test
    // (household.IsActive returns early in EA's code); the push is EA's (NonCriticalNPCBehavior, cancellable).
    // The hook goes in only when the switch is on at load; flipped off at runtime it counts "would" and pushes nothing.
    // Counters: [28710] return pushed, [28711] would (switch off), [28712] errors, [28713] EA's push refused.
    // Check: HbNpcPortReturnChecks.cs.
    public static partial class Fixes
    {
        const int kHnpFixed = 28710, kHnpWould = 28711, kHnpErrors = 28712, kHnpRefused = 28713;

        static void ApplyHbNpcPortReturn()
        {
            if (!ShortcutOn("hbnpcportreturn")) return;
            Patch(typeof(Houseboat), "NpcMovePortCallback", Type.EmptyTypes, typeof(HnpHook), "CallbackHook", "CallbackOrig");
        }

        // Pure (also used by the check): 0 = EA's result stands, 1 = would (switch off), 2 = push the return.
        internal static int HnpDecide(bool atSeaBefore, bool hasPort, bool npc, bool atSeaAfter, int crew, bool orderQueued, bool on)
        {
            if (!atSeaBefore || !hasPort || !npc || !atSeaAfter || crew == 0 || orderQueued) return 0;
            return on ? 2 : 1;
        }

        // EA's pick list in NpcMovePortCallback: household Sims, young adult or older, on the houseboat lot.
        internal static List<Sim> HnpCrew(Household hh, Lot hbLot)
        {
            List<Sim> l = new List<Sim>();
            if (hh == null || hbLot == null) return l;
            foreach (Sim s in hh.Sims)
                if (s != null && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == hbLot) l.Add(s);
            return l;
        }

        internal static bool HnpOrderQueued(List<Sim> crew)
        {
            foreach (Sim s in crew)
                if (s.InteractionQueue != null && (s.InteractionQueue.HasInteractionOfType(typeof(Helm.MoveToPort)) || s.InteractionQueue.HasInteractionOfType(typeof(Helm.ReturnToPort))))
                    return true;
            return false;
        }

        public class HnpHook
        {
            public void CallbackHook()
            {
                Houseboat hb = (Houseboat)(object)this;
                bool atSea = false;
                try { atSea = hb.CurrentStatus == Houseboat.Status.StationaryAtSea && hb.GetPortGangway() != null; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHnpErrors]++; }
                CallbackOrig();
                if (!atSea) return;
                int[] c = PatchCounters();
                try
                {
                    Lot lot = hb.GetHouseboatLot();
                    Household hh = lot != null ? lot.Household : null;
                    bool npc = hh != null && !hh.IsActive;
                    List<Sim> crew = npc ? HnpCrew(hh, lot) : new List<Sim>();
                    switch (HnpDecide(true, hb.GetPortGangway() != null, npc, hb.CurrentStatus == Houseboat.Status.StationaryAtSea, crew.Count,
                        crew.Count > 0 && HnpOrderQueued(crew), ShortcutOn("hbnpcportreturn")))
                    {
                        case 1: c[kHnpWould]++; return;
                        case 2:
                            c[Houseboat.PushSimToReturnHouseboatToPort(RandomUtil.GetRandomObjectFromList(crew)) ? kHnpFixed : kHnpRefused]++;
                            return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHnpErrors]++; }
            }
            public void CallbackOrig() { } // the original
        }
    }
}
