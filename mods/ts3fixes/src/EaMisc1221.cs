using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three small EA leftover leads (docs/2368), each its own switch, off by default and swapped only when the switch is
    // True at load (ApplyTuned).
    //
    // wardrobewoohooshow (kWardrobeWooHooShow): Wardrobe+WooHooInWardrobeB.Run, when the partner abandons the woohoo after
    //   B is inside, calls Actor.SetOpacity(0f), moves to RoutingSlot_1, plays "Exit" and returns false. Wardrobe A and the
    //   caravan sibling call SetOpacity(1f) on the same branch; B relies on the Exit clip's event 103 (ShowY), and the
    //   persistent HideSim handler (101) can hide it again. Fix: after B's Run returns false with mIsInWardrobe still set
    //   (only that branch), the Sim is made visible. Counters [12810] shown, [12811] would show (off). NRaas Woohooer
    //   replaces these interactions with its own; there this hook never runs.
    // killroommatebot (kKillRoommateBot): StoryProgression KillRoommate.CanKillSim lacks KillSim.CanKillSim's
    //   !IsEP11Bot test, so story progression can kill a plumbot roommate. Fix: an EA yes for a plumbot becomes no.
    //   Counter [12812]; would refuse with the switch off [16353] (repro-1221); errors of the hook's own test [16042].
    // stipendfuturehh (kStipendFutureHh): SkillBasedCareer.WeeklyStipendAlarmCallback skips only vacation worlds;
    //   ActiveCareer's stipend also skips the future world unless the career is AvailableInFutureWorld. Fix: the same test.
    //   The stipend is paid only to the active household, so the switch is the household variant. Counters [12813]
    //   skipped, [12814] would skip (off). Errors [12815]. Check: tools/selftest/eamisc1221.
    public static partial class Fixes
    {
        static readonly Type sEmWardrobeB = typeof(Wardrobe).GetNestedType("WooHooInWardrobeB", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sEmInWardrobe = sEmWardrobeB == null ? null : sEmWardrobeB.GetField("mIsInWardrobe", kInstAll);
        static readonly Type sEmKillRoommate = typeof(SkillBasedCareer).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillRoommate");

        static void ApplyEaMisc1221()
        {
            if (Instantiator.kWardrobeWooHooShow && sEmInWardrobe != null)
                Patch(sEmWardrobeB, "Run", Type.EmptyTypes, typeof(EmWardrobeHook), "RunHook", "RunOrig");
            if (Instantiator.kKillRoommateBot && sEmKillRoommate != null)
                Patch(sEmKillRoommate, "CanKillSim", new Type[] { typeof(SimDescription) }, typeof(EmRoommateHook), "CanHook", "CanOrig");
            if (Instantiator.kStipendFutureHh)
                Patch(typeof(SkillBasedCareer), "WeeklyStipendAlarmCallback", Type.EmptyTypes, typeof(EmStipendHook), "StipendHook", "StipendOrig");
        }

        public class EmWardrobeHook
        {
            public bool RunHook()
            {
                bool result = RunOrig();
                object self = this;
                try
                {
                    int d = EaMisc1221Core.WardrobeShow(ShortcutOn("wardrobewoohooshow"), result, (bool)sEmInWardrobe.GetValue(self));
                    if (d == 1)
                    {
                        Sim actor = ((InteractionInstance)self).InstanceActor;
                        if (actor != null && !actor.HasBeenDestroyed) { actor.SetOpacity(1f, 0f); PatchCounters()[12810]++; }
                    }
                    else if (d == 2) PatchCounters()[12811]++;
                }
                catch (Exception) { PatchCounters()[12815]++; }
                return result;
            }
            public bool RunOrig() { return false; } // Wardrobe+WooHooInWardrobeB.Run
        }

        public static class EmRoommateHook
        {
            public static bool CanHook(SimDescription candidateSim)
            {
                bool ea = CanOrig(candidateSim);
                try
                {
                    bool bot = candidateSim != null && candidateSim.IsEP11Bot;
                    if (!EaMisc1221Core.RefuseBot(ea && ShortcutOn("killroommatebot"), ea, bot))
                    {
                        if (EaMisc1221Core.RefuseBot(ea, ea, bot)) PatchCounters()[16353]++;  // would-fix (switch off): EA lets the plumbot be killed
                        return ea;
                    }
                    PatchCounters()[12812]++;
                    return false;
                }
                catch (Exception) { PatchCounters()[16042]++; return ea; }  // errors of the hook's own test: EA's answer kept
            }
            public static bool CanOrig(SimDescription candidateSim) { return false; } // StoryProgression KillRoommate.CanKillSim
        }

        public class EmStipendHook
        {
            public void StipendHook()
            {
                int d = 0;
                try
                {
                    object self = this;
                    SkillBasedCareer career = self as SkillBasedCareer;
                    if (career != null) d = EaMisc1221Core.StipendFuture(ShortcutOn("stipendfuturehh"), GameUtils.IsFutureWorld(), career.AvailableInFutureWorld);
                }
                catch (Exception) { PatchCounters()[12815]++; }
                if (d == 1) { PatchCounters()[12813]++; return; }
                if (d == 2) PatchCounters()[12814]++;
                StipendOrig();
            }
            public void StipendOrig() { } // SkillBasedCareer.WeeklyStipendAlarmCallback
        }
    }
}
