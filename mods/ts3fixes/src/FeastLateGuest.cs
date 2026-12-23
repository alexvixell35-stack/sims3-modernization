using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // feastlateguest (tuning kFeastLateGuest, ON by default, restores EA intent; docs/2117).
    //
    // [verified, decompiled FeastParty / HouseParty] A feast party freezes each guest's hunger at full when the guest arrives
    // (FeastParty.OnGuestHasArrived -> DisableHungerMotive -> Motive.DisableMotive = FreezeDecay(setToIdeal) + disabled) and
    // releases it when the host calls everyone to eat (CallPartyToEat.Run) or, after kTimeBeforeForcingToEat, on its own
    // (CheckIfGuestsNeedToGoHome): both run EnableHungerMotive(guest, makeHungry: true) once, for the Sims in Guests at that
    // moment, and set mStartedEating. Guests are added to Guests before they travel (HouseParty.Prepare: Guests.Add, then
    // PushComeToParty), and OnGuestHasArrived runs when the travel ends (OnRouteToPartySucceeded), with no look at
    // mStartedEating. So a guest who arrives after the call is frozen at full again and stays so until going home or a reset:
    // that guest never eats the feast.
    // Fix: after EA's OnGuestHasArrived, when the party has already started eating, run EA's own
    // EnableHungerMotive(sim, makeHungry: true): the guest gets what the call gave everyone else. Nothing else changes; a
    // guest who arrives before the call is not touched. It applies to every guest, a household Sim at an NPC's feast included
    // (a motive fix through EA's own method; no teleport, fake or save change).
    // The hook goes in only when the switch is on at load.
    //
    // Counters: [27404] would (late arrival seen with the runtime switch off: EA's freeze kept), [27405] hunger released
    // (NPC guest), [27406] hunger released (household or selected Sim), [27407] errors.
    // Check: FeastLateGuestChecks.cs.
    public static partial class Fixes
    {
        delegate void FlgHungerFn(Sim s, bool makeHungry);
        const int kFlgWould = 27404, kFlgNpc = 27405, kFlgHh = 27406, kFlgErrors = 27407;
        static FieldInfo sFlgStarted;
        static MethodInfo sFlgEnable;

        static void ApplyFeastLateGuest()
        {
            if (!ShortcutOn("feastlateguest")) return;
            sFlgStarted = typeof(FeastParty).GetField("mStartedEating", kInstAll);
            sFlgEnable = typeof(FeastParty).GetMethod("EnableHungerMotive", kInstAll);
            if (sFlgStarted == null || sFlgEnable == null) { AppliedLog().Add("feastlateguest: FeastParty members not found, not patched"); return; }
            Patch(typeof(FeastParty), "OnGuestHasArrived", typeof(FlgHook), "ArrivedHook", "ArrivedOrig");
        }

        // Pure (also used by the check): 0 leave EA's result, 1 count a would, 2 release the guest's hunger.
        internal static int FlgAction(bool startedEating, bool guestAlive, bool on)
        {
            if (!startedEating || !guestAlive) return 0;
            return on ? 2 : 1;
        }

        public class FlgHook
        {
            public void ArrivedHook(Sim sim)
            {
                ArrivedOrig(sim);
                int[] c = PatchCounters();
                try
                {
                    FeastParty p = (object)this as FeastParty;
                    if (p == null) return;
                    int act = FlgAction((bool)sFlgStarted.GetValue(p), sim != null && !sim.HasBeenDestroyed, ShortcutOn("feastlateguest"));
                    if (act == 0) return;
                    if (act == 1) { c[kFlgWould]++; return; } // switch flipped off after load: EA's freeze kept
                    ((FlgHungerFn)Bind(typeof(FlgHungerFn), p, sFlgEnable))(sim, true);  // not Invoke: occultmotivelock (#1680) hooks it
                    c[IsPlayerSim(sim) ? kFlgHh : kFlgNpc]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFlgErrors]++; }
            }
            public void ArrivedOrig(Sim sim) { } // receives FeastParty.OnGuestHasArrived's original body
        }
    }
}
