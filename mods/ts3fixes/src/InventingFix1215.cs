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
    // Numbers are statics read by InventingFix1215Check.
    public static partial class Fixes
    {
        delegate bool Inv15Handler(Sim s);
        const int kInv15NoPast = 6;  // TimeMachine.TravelOutcomesPast.None (private enum: LoseGhost, LoseMummy, MoveInFamily, AddChild, ChangeCareer, NumEvents, None)

        static readonly Type sInv15Create = typeof(SculptingStation).GetNestedType("CreateSculpture", BindingFlags.NonPublic);
        static readonly FieldInfo sInv15Scraps = sInv15Create == null ? null : sInv15Create.GetField("mListOfScrapInUse", kInstAll);
        static int sInv15LogFrom = -1, sInv15LogTo = -1;
        static int sInv15Charged, sInv15Past, sInv15Scrap, sInv15Errors;

        static bool Inv15On(string sw, string hh, SimDescription who) { return ShortcutOn(sw) && (ShortcutOn(hh) || !IsPlayerDesc(who)); }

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
                    if (actor != null && target != null && Inv15On("sculptsimcost", "sculptsimcosthh", actor.SimDescription))
                    {
                        int amount = InventingFix1215Core.SculptCharge(SculptingSkill.IsSculptorAProlificSculptor(actor), material == SculptureComponent.SculptureMaterial.Metal,
                            SculptingSkill.sMaterialData[material].Cost, sculpture == null, !string.IsNullOrEmpty(r), actor.HasExitReason(ExitReason.Default));
                        if (amount > 0) { actor.ModifyFunds(-amount); sInv15Charged++; }
                    }
                }
                catch (Exception) { sInv15Errors++; }
                return r;
            }
            public string AddOrig(Sim actor, Sim target, SculptingSkill.SkillSculptureData sculpture, SculptureComponent.SculptureMaterial material, SculptingSkill skill) { return null; } // receives AddSculptureAndMediumToStation's original body
        }

        public class Inv15PastHook
        {
            // returns TimeMachine.TravelOutcomesPast (a private enum: int here)
            public int PastHook(Sim timeTraveler)
            {
                if (timeTraveler == null || !Inv15On("timemachinepast", "timemachinepasthh", timeTraveler.SimDescription)) return PastOrig(timeTraveler);
                if (GameUtils.IsOnVacation()) return kInv15NoPast;
                int rolled = RandomUtil.GetInt(4);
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
                    if (m == null) { sInv15Errors++; return PastOrig(timeTraveler); }  // EA's whole method, rolled anew
                    handled = ((Inv15Handler)Bind(typeof(Inv15Handler), this, m))(timeTraveler);
                }
                int outcome = InventingFix1215Core.PastOutcome(rolled, handled, kInv15NoPast);
                if (outcome != rolled) sInv15Past++;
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
                    if (list == null || list.Count == 0 || !Inv15On("sculptscraporphan", "sculptscraporphanhh", actor.SimDescription)) return;
                    foreach (Scrap s in list)
                    {
                        if (s == null || !InventingFix1215Core.OrphanScrap(s.HasBeenDestroyed, actor.Inventory != null && actor.Inventory.Contains(s))) continue;
                        s.Destroy();
                        sInv15Scrap++;
                    }
                    list.Clear();
                }
                catch (Exception) { sInv15Errors++; }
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

        // 'status': swaps in place (3 on a full install), refused ones, how often each fix changed EA's result this session
        public static string InventingFix1215Check(string op)
        {
            if (op != "status") return "inventingfix1215 <status>";
            return "inventingfix1215: status hooks=" + (EpSwapCount(typeof(Inv15SculptHook)) + EpSwapCount(typeof(Inv15PastHook)) + EpSwapCount(typeof(Inv15ScrapHook))) + "/3 missed=" + Inv15Missed()
                + " charged=" + sInv15Charged + " pastdropped=" + sInv15Past + " scrapdestroyed=" + sInv15Scrap + " errors=" + sInv15Errors
                + " switches=" + (ShortcutOn("sculptsimcost") ? "1" : "0") + (ShortcutOn("timemachinepast") ? "1" : "0") + (ShortcutOn("sculptscraporphan") ? "1" : "0");
        }
    }
}
