using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // invitemeetall / invitemeetallhh (tunings kInviteMeetAll / kInviteMeetAllHh, default off; docs/2128). EA bug fix.
    //
    // [verified, ilspycmd] Phone.CallInviteToLot.OnCallFinished ("Meet at") makes one InviteToLotSituation per invitee.
    // InviteToLotSituation.BothGoToLot.Init pushes the caller's (SimA's) GoToLot with the situation's arrival callbacks
    // only when SimA has no GoToLot to that lot yet (HasInteractionOfTypeAndTarget), so only the first situation hears the
    // caller arrive. A situation moves to MeetUp (the Chat, then HangingOut: the desire to socialize and the Late Night
    // group) only from OnRouteToLotSucceeded when both Sims are on the lot. An invitee of situation 2..n who gets there
    // before the caller finds the caller missing, and nothing checks again when the caller arrives: Pulse acts only after
    // both arrived, and BothGoToLot.TimeOut (2 h, 3.5 h downtown) just exits. That invitee never meets up or joins.
    //
    // Fix: after EA's OnRouteToLotSucceeded for the caller, every other InviteToLotSituation of the same caller and lot
    // that still waits in BothGoToLot with both Sims on the lot gets EA's own step, SetState(new MeetUp(...)), at the same
    // moment EA advances the first one. No other path changes; nothing runs later than the caller's arrival, so no order the
    // player gives after arriving is touched. The caller is a player Sim in practice, so invitemeetallhh is needed too.
    // Swaps only when invitemeetall is on at load.
    // Counters: [10500] siblings moved to MeetUp, [10501] would (switch or household switch off), [10502] errors,
    // [10503] of 10500 with a player Sim. Check: InviteMeetAllCheck; self-check tools/selftest/invitemeetall.
    public static partial class Fixes
    {
        static void ApplyInviteMeetAll()
        {
            if (!Instantiator.kInviteMeetAll) return;
            Patch(typeof(InviteToLotSituation.BothGoToLot), "OnRouteToLotSucceeded", typeof(ImaHook), "SucceededHook", "SucceededOrig");
        }

        // The caller just arrived for `parent`: advance its stuck siblings. Returns how many were advanced.
        static int ImaAdvanceSiblings(InviteToLotSituation parent, Sim caller)
        {
            Lot lot = parent.Lot;
            if (lot == null || caller.Autonomy == null || caller.Autonomy.SituationComponent == null) return 0;
            List<Situation> all = caller.Autonomy.SituationComponent.Situations;
            if (all == null || all.Count < 2) return 0;
            bool on = ShortcutOn("invitemeetall"), hhOn = ShortcutOn("invitemeetallhh");
            List<InviteToLotSituation> todo = null;
            for (int i = 0; i < all.Count; i++)
            {
                InviteToLotSituation o = all[i] as InviteToLotSituation;
                if (o == null || object.ReferenceEquals(o, parent)) continue;
                Sim b = o.SimB;
                bool household = IsPlayerSim(caller) || IsPlayerSim(b);
                int d = InviteMeetAllCore.Decide(on, hhOn, household, o.SimA == caller, o.Lot == lot, o.SituationExited,
                                                 o.Child is InviteToLotSituation.BothGoToLot, caller.LotCurrent == lot,
                                                 b != null && !b.HasBeenDestroyed && b.LotCurrent == lot);
                if (d == InviteMeetAllCore.kWould) { PatchCounters()[10501]++; continue; }
                if (d != InviteMeetAllCore.kAdvance) continue;
                if (todo == null) todo = new List<InviteToLotSituation>();
                todo.Add(o);
            }
            if (todo == null) return 0;
            int n = 0;
            foreach (InviteToLotSituation o in todo)  // copy: SetState may touch the Sim's situation list
            {
                try
                {
                    if (o.SituationExited || !(o.Child is InviteToLotSituation.BothGoToLot)) continue;
                    o.SetState(new InviteToLotSituation.MeetUp(o));
                    n++;
                    PatchCounters()[10500]++;
                    if (IsPlayerSim(caller) || IsPlayerSim(o.SimB)) PatchCounters()[10503]++;
                }
                catch (Exception) { PatchCounters()[10502]++; }
            }
            return n;
        }

        // Harness check (repro invitemeetall-check): the pure decision for a stuck sibling (household and NPC caller) and
        // for a sibling whose invitee is not there yet.
        public static object InviteMeetAllCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "invitemeetall: advanced 10500=" + c[10500] + ", would 10501=" + c[10501] + ", errors 10502=" + c[10502] + ", household 10503=" + c[10503];
            if (what == "result") return counters;
            if (what != "run") return "invitemeetall <run|result>";
            bool on = ShortcutOn("invitemeetall"), hhOn = ShortcutOn("invitemeetallhh");
            int npc = InviteMeetAllCore.Decide(on, hhOn, false, true, true, false, true, true, true);
            int hh = InviteMeetAllCore.Decide(on, hhOn, true, true, true, false, true, true, true);
            int away = InviteMeetAllCore.Decide(on, hhOn, true, true, true, false, true, true, false);
            bool fixedOk = npc == InviteMeetAllCore.kAdvance && hh == InviteMeetAllCore.kAdvance && away == InviteMeetAllCore.kNone;
            return "invitemeetall check (switch " + (on ? "on" : "off") + ", hh " + (hhOn ? "on" : "off") + "): stuck sibling, NPC caller -> "
                + (npc == InviteMeetAllCore.kAdvance ? "meet-up" : "left waiting") + ", household caller -> " + (hh == InviteMeetAllCore.kAdvance ? "meet-up" : "left waiting")
                + ", invitee not there -> " + (away == InviteMeetAllCore.kNone ? "EA" : "changed") + "; verdict: " + (fixedOk ? "FIXED" : "BROKEN") + "; " + counters;
        }

        public class ImaHook
        {
            public void SucceededHook(Sim actor, float x)
            {
                SucceededOrig(actor, x);
                try
                {
                    object st = this;
                    InviteToLotSituation parent = ((ChildSituation<InviteToLotSituation>)st).Parent;
                    if (parent == null || actor == null || actor != parent.SimA || actor.HasBeenDestroyed) return;
                    ImaAdvanceSiblings(parent, actor);
                }
                catch (Exception) { PatchCounters()[10502]++; }
            }
            public void SucceededOrig(Sim actor, float x) { } // receives InviteToLotSituation.BothGoToLot.OnRouteToLotSucceeded's original body
        }
    }
}
