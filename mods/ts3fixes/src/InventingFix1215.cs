using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2061, three EA inventing bugs, default on, each with a ...hh twin on (EA bugs: household Sims too).
    // Rules in InventingFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  sculptsimcost     SculptingStation's Sculpt Sim checks SculptingSkill.CanAfford and the menu shows the material's Cost, but nothing
    //                    charges it (CreateSculpture charges ModifyFunds(-Cost), or the scrap for metal, both skipped for a Prolific
    //                    Sculptor). A post-hook on the private AddSculptureAndMediumToStation charges the same way when it was called for a
    //                    Sim sculpture (target Sim given, no sculpture data) with a non-empty result and no exit reason, the two tests
    //                    EA's Sculpt Sim itself makes right after. Sculpt Sim has no scrap list, so metal is charged nothing.
    //  timemachinepast   TimeMachine.ExecutePastEvent runs the outcome's handler into a local that it never reads and returns the
    //                    outcome, so TimeTravelCallback counts a time-altering event that did not happen. A replacement does EA's roll
    //                    and switch through EA's own private handlers (reflection, they are not swapped) and returns None when the
    //                    handler said false.
    //  sculptscraporphan CreateSculpture's metal path takes the scrap out with Inventory.RemoveByForce (which adds the object to the
    //                    scene) and never destroys it; nothing else holds or destroys mListOfScrapInUse (only SetNotInUse in Cleanup).
    //                    A post-hook on CreateSculpture.Cleanup destroys the listed scraps that left the inventory, as EA's other
    //                    RemoveByForce users do.
    // Counters (PatchCounters, block 24440-24479; each "would" is the same read-only test as the on path, counted when the
    // runtime switch, or its hh twin for a household Sim, is off and EA's result is kept):
    //   [24440] sculptsimcost would  [24441] charged npc  [24442] charged hh  [24443] errors
    //   [24444] timemachinepast would [24445] dropped npc  [24446] dropped hh  [24447] errors
    //   [24448] sculptscraporphan would (scraps left) [24449] destroyed npc [24450] destroyed hh [24451] errors
    // InventingFix1215Check("status") and ("result", one ts3native.log line per switch) read them.
    public static partial class Fixes
    {
        delegate bool Inv15Handler(Sim s);
        const int kInv15NoPast = 6;  // TimeMachine.TravelOutcomesPast.None (private enum: LoseGhost, LoseMummy, MoveInFamily, AddChild, ChangeCareer, NumEvents, None)

        static readonly Type sInv15Create = typeof(SculptingStation).GetNestedType("CreateSculpture", BindingFlags.NonPublic);
        static readonly FieldInfo sInv15Scraps = sInv15Create == null ? null : sInv15Create.GetField("mListOfScrapInUse", kInstAll);
        static int sInv15LogFrom = -1, sInv15LogTo = -1;
        const int kInv15CostWould = 24440, kInv15CostNpc = 24441, kInv15CostHh = 24442, kInv15CostErr = 24443;
        const int kInv15PastWould = 24444, kInv15PastNpc = 24445, kInv15PastHh = 24446, kInv15PastErr = 24447;
        const int kInv15ScrapWould = 24448, kInv15ScrapNpc = 24449, kInv15ScrapHh = 24450, kInv15ScrapErr = 24451;
        // Test seam for the forced repro timemachinepast-force (agent step timemachinepast_force): when 0-4, the next
        // ExecutePastEvent uses it instead of EA's RandomUtil.GetInt(4) roll, once, then it goes back to -1.
        public static int Inv15PastRollForTest = -1;

        static bool Inv15On(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }
        static int Inv15Slot(int npc, int hh, SimDescription who) { return IsPlayerDesc(who) ? hh : npc; }

        static void ApplyInventingFix1215()
        {
            sInv15LogFrom = AppliedLog().Count;
            Patch(typeof(SculptingStation), "AddSculptureAndMediumToStation",
                new Type[] { typeof(Sim), typeof(Sim), typeof(SculptingSkill.SkillSculptureData), typeof(SculptureComponent.SculptureMaterial), typeof(SculptingSkill) }, typeof(Inv15SculptHook), "AddHook", "AddOrig");
            Patch(typeof(TimeMachine), "ExecutePastEvent", new Type[] { typeof(Sim) }, typeof(Inv15PastHook), "PastHook", "PastOrig");
            if (sInv15Create == null || sInv15Scraps == null) AppliedLog().Add("sculptscraporphan: not found: SculptingStation.CreateSculpture.mListOfScrapInUse");
            else Patch(sInv15Create, "Cleanup", Type.EmptyTypes, typeof(Inv15ScrapHook), "CleanHook", "CleanOrig");
            sInv15LogTo = AppliedLog().Count;
        }

        public class Inv15SculptHook
        {
            public string AddHook(Sim actor, Sim target, SculptingSkill.SkillSculptureData sculpture, SculptureComponent.SculptureMaterial material, SculptingSkill skill)
            {
                string r = AddOrig(actor, target, sculpture, material, skill);
                try
                {
                    if (actor != null && target != null)
                    {
                        int amount = InventingFix1215Core.SculptCharge(SculptingSkill.IsSculptorAProlificSculptor(actor), material == SculptureComponent.SculptureMaterial.Metal,
                            SculptingSkill.sMaterialData[material].Cost, sculpture == null, !string.IsNullOrEmpty(r), actor.HasExitReason(ExitReason.Default));
                        if (amount > 0)
                        {
                            int[] c = PatchCounters();
                            if (!Inv15On("sculptsimcost", "sculptsimcosthh", actor.SimDescription)) c[kInv15CostWould]++; // EA's free sculpture kept
                            else { actor.ModifyFunds(-amount); c[Inv15Slot(kInv15CostNpc, kInv15CostHh, actor.SimDescription)]++; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kInv15CostErr]++; }
                return r;
            }
            public string AddOrig(Sim actor, Sim target, SculptingSkill.SkillSculptureData sculpture, SculptureComponent.SculptureMaterial material, SculptingSkill skill) { return null; } // receives AddSculptureAndMediumToStation's original body
        }

        public class Inv15PastHook
        {
            // returns TimeMachine.TravelOutcomesPast (a private enum: int here)
            public int PastHook(Sim timeTraveler)
            {
                // Off (runtime switch or hh twin) the same EA roll and handler run once and EA's rolled outcome is returned, so a
                // failed event shows as "would" while EA's result stands (this is EA's own method body, not extra work).
                if (timeTraveler == null) return PastOrig(timeTraveler);
                bool on = Inv15On("timemachinepast", "timemachinepasthh", timeTraveler.SimDescription);
                int forced = Inv15PastRollForTest;
                Inv15PastRollForTest = -1;
                if (GameUtils.IsOnVacation()) return kInv15NoPast;
                int rolled = forced >= 0 && forced <= 4 ? forced : RandomUtil.GetInt(4);
                string name = null;
                switch (rolled)
                {
                    case 0: name = "RemoveGhost"; break;
                    case 1: name = "RemoveMummy"; break;
                    case 2: name = "MoveInHousehold"; break;
                    case 3: name = "CreateChild"; break;
                    case 4: name = "ChangeHouseholdMemberCareer"; break;
                }
                bool handled = false;
                if (name != null)
                {
                    MethodInfo m = typeof(TimeMachine).GetMethod(name, kInstAll, null, new Type[] { typeof(Sim) }, null);
                    if (m == null) { PatchCounters()[kInv15PastErr]++; return PastOrig(timeTraveler); }  // EA's whole method, rolled anew
                    handled = ((Inv15Handler)Bind(typeof(Inv15Handler), this, m))(timeTraveler);
                }
                int outcome = InventingFix1215Core.PastOutcome(rolled, handled, kInv15NoPast);
                if (outcome == rolled) return rolled;
                int[] c = PatchCounters();
                if (!on) { c[kInv15PastWould]++; return rolled; } // EA's outcome kept: a failed event still counts
                c[Inv15Slot(kInv15PastNpc, kInv15PastHh, timeTraveler.SimDescription)]++;
                return outcome;
            }
            public int PastOrig(Sim timeTraveler) { return 0; } // receives TimeMachine.ExecutePastEvent's original body
        }

        public class Inv15ScrapHook
        {
            public void CleanHook()
            {
                CleanOrig();
                try
                {
                    InteractionInstance self = (InteractionInstance)(object)this;
                    Sim actor = self.InstanceActor as Sim;
                    List<Scrap> list = actor == null ? null : sInv15Scraps.GetValue(this) as List<Scrap>;
                    if (list == null || list.Count == 0) return;
                    bool on = Inv15On("sculptscraporphan", "sculptscraporphanhh", actor.SimDescription);
                    int[] c = PatchCounters();
                    foreach (Scrap s in list)
                    {
                        if (s == null || !InventingFix1215Core.OrphanScrap(s.HasBeenDestroyed, actor.Inventory != null && actor.Inventory.Contains(s))) continue;
                        if (!on) { c[kInv15ScrapWould]++; continue; } // EA leaves it in the scene
                        s.Destroy();
                        c[Inv15Slot(kInv15ScrapNpc, kInv15ScrapHh, actor.SimDescription)]++;
                    }
                    if (on) list.Clear();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kInv15ScrapErr]++; }
            }
            public void CleanOrig() { } // receives CreateSculpture.Cleanup's original body
        }

        static string Inv15Missed()
        {
            if (sInv15LogFrom < 0 || sInv15LogTo < sInv15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sInv15LogFrom; i < sInv15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        static string Inv15Result(int[] c, string sw, int would, int npc, int hh, int err)
        {
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + npc + "=" + c[npc]
                + ", fixed hh " + hh + "=" + c[hh] + ", errors " + err + "=" + c[err];
            DiagLine(line);
            return line;
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often each fix changed EA's result this session
        // 'result': one line per switch "<sw> result (switch on|off): would N=, fixed N=, fixed hh N=, errors N=" (also to
        //   ts3native.log for the queue's logRequire), joined with " | ".
        public static string InventingFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
                return Inv15Result(c, "sculptsimcost", kInv15CostWould, kInv15CostNpc, kInv15CostHh, kInv15CostErr) + " | "
                    + Inv15Result(c, "timemachinepast", kInv15PastWould, kInv15PastNpc, kInv15PastHh, kInv15PastErr) + " | "
                    + Inv15Result(c, "sculptscraporphan", kInv15ScrapWould, kInv15ScrapNpc, kInv15ScrapHh, kInv15ScrapErr);
            if (op != "status") return "inventingfix1215 <status|result>";
            return "inventingfix1215: status hooks=" + (EpSwapCount(typeof(Inv15SculptHook)) + EpSwapCount(typeof(Inv15PastHook)) + EpSwapCount(typeof(Inv15ScrapHook))) + "/3 missed=" + Inv15Missed()
                + " charged=" + (c[kInv15CostNpc] + c[kInv15CostHh]) + " pastdropped=" + (c[kInv15PastNpc] + c[kInv15PastHh]) + " scrapdestroyed=" + (c[kInv15ScrapNpc] + c[kInv15ScrapHh])
                + " errors=" + (c[kInv15CostErr] + c[kInv15PastErr] + c[kInv15ScrapErr])
                + " switches=" + (ShortcutOn("sculptsimcost") ? "1" : "0") + (ShortcutOn("timemachinepast") ? "1" : "0") + (ShortcutOn("sculptscraporphan") ? "1" : "0");
        }
    }
}
