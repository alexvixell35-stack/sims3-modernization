using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.StoryProgression;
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
    // killroommatebot (kKillRoommateBot): StoryProgression KillRoommate.SelectTarget draws any Sim of a random apartment or
    //   dorm household. EA wrote KillRoommate.CanKillSim for the draw (no ghost, boss, coworker, pregnant Sim) but nothing calls
    //   it; KillSim and KillElderSim do ask KillSim.CanKillSim, which also leaves out plumbots. Fix: when the drawn Sim fails
    //   KillSim.CanKillSim, draw again among those of the same household who pass; nobody passes = nobody dies this time.
    //   (The first version hooked KillRoommate.CanKillSim, which never runs.) A widely used gameplay core mod (simler90's) has
    //   its own rule in SelectTarget: only EA's body is patched (BodyOwner.cs, docs/11900).
    //   Counter [12812]; would draw again with the switch off [16353]; errors of the hook's own test [16042].
    // stipendfuturehh (kStipendFutureHh): SkillBasedCareer.WeeklyStipendAlarmCallback skips only vacation worlds;
    //   ActiveCareer's stipend also skips the future world unless the career is AvailableInFutureWorld. Fix: the same test.
    //   The stipend is paid only to the active household, so the switch is the household variant. Counters [12813]
    //   skipped, [12814] would skip (off). Errors [12815]. Check: tools/selftest/eamisc1221.
    public static partial class Fixes
    {
        static readonly Type sEmWardrobeB = typeof(Wardrobe).GetNestedType("WooHooInWardrobeB", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sEmInWardrobe = sEmWardrobeB == null ? null : sEmWardrobeB.GetField("mIsInWardrobe", kInstAll);
        static readonly Type sEmKillRoommate = typeof(SkillBasedCareer).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillRoommate");

        delegate bool EmCanKillFn(SimDescription candidateSim);
        static EmCanKillFn sEmCanKill;  // EA's KillSim.CanKillSim

        static void ApplyEaMisc1221()
        {
            if (Instantiator.kWardrobeWooHooShow && sEmInWardrobe != null)
                Patch(sEmWardrobeB, "Run", Type.EmptyTypes, typeof(EmWardrobeHook), "RunHook", "RunOrig");
            if (Instantiator.kKillRoommateBot && sEmKillRoommate != null)
            {
                Type[] args = new Type[] { typeof(StoryProgressionService.StoryActionCreationParams) };
                MethodInfo can = typeof(SkillBasedCareer).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillSim").GetMethod("CanKillSim", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(SimDescription) }, null);
                sEmCanKill = can == null ? null : Bind(typeof(EmCanKillFn), null, can) as EmCanKillFn;
                BodyOf body = BodyOwner(sEmKillRoommate, "SelectTarget", args);
                if (body != BodyOf.Ea || sEmCanKill == null) AppliedLog().Add("killroommatebot: stood down: " + (sEmCanKill == null ? "KillSim.CanKillSim not found" : "KillRoommate.SelectTarget is not EA's (" + BodyWord(body) + ")"));
                else Patch(sEmKillRoommate, "SelectTarget", args, typeof(EmRoommateHook), "SelectHook", "SelectOrig");
            }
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

        public class EmRoommateHook
        {
            public SimDescription SelectHook(StoryProgressionService.StoryActionCreationParams actionParams)
            {
                SimDescription drawn = SelectOrig(actionParams);
                try
                {
                    int d = EaMisc1221Core.Redraw(ShortcutOn("killroommatebot"), drawn != null, drawn != null && sEmCanKill(drawn));
                    if (d == 2) PatchCounters()[16353]++;  // would (switch off): EA's draw stays
                    if (d != 1) return drawn;
                    List<SimDescription> ok = new List<SimDescription>();
                    if (drawn.Household != null) foreach (SimDescription s in drawn.Household.SimDescriptions) if (s != null && sEmCanKill(s)) ok.Add(s);
                    PatchCounters()[12812]++;
                    return ok.Count > 0 ? RandomUtil.GetRandomObjectFromList(ok) : null;
                }
                catch (Exception) { PatchCounters()[16042]++; return drawn; }  // errors of the hook's own test: EA's draw kept
            }
            public SimDescription SelectOrig(StoryProgressionService.StoryActionCreationParams actionParams) { return null; } // StoryProgression KillRoommate.SelectTarget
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
