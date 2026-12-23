using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Neighbours who show who they are (docs/12383). Three switches, ON by default. No tuning value changes. Counters are would / fixed / errors.
    //
    //   oldenemies     [119031-119033] six places that ask for exactly "Enemy" count "Old Enemies" too, as EA's AreEnemies() does
    //   npcskills      [119034-119036] a grown-up EA makes for the town starts with the skills EA's birthdays would have given him
    //   npcbirthskill  [119037-119039] the skill EA gives an NPC at a birthday comes first from those his traits make him good at
    //
    // Whatever body is installed is called (simler90's core replaces none of the hooked methods). A skill that was given stays in the
    // save as EA's own skill; nothing of ours is saved.
    public static partial class Fixes
    {
        const int kNprFoe = 119031, kNprMade = 119034, kNprBirth = 119037;
        const BindingFlags kNprAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sNprState = typeof(LongTermRelationship).GetField("mCurrentLtr", kNprAll);

        static void ApplyNpcPerson()
        {
            Patch(typeof(TrashcanOutside.KnockOver).GetNestedType("Definition", kNprAll), "Test", typeof(NprCanHook), "TestHook", "TestOrig");
            Patch(typeof(Sim.WatchTippablePerformance).GetNestedType("WatchDefinition", kNprAll), "Test", typeof(NprTipHook), "TestHook", "TestOrig");
            Patch(typeof(PerformanceCareer.WatchPerformForTips).GetNestedType("Definition", kNprAll), "Test", typeof(NprStreetHook), "TestHook", "TestOrig");
            Patch(typeof(DJTurntable.WatchDJForTips).GetNestedType("Definition", kNprAll), "Test", typeof(NprDjHook), "TestHook", "TestOrig");
            Patch(typeof(CelebrityManager), "CanSocialize", new Type[] { typeof(Sim), typeof(Sim) }, typeof(NprMusicHook), "SocialHook", "SocialOrig");
            if (sNprState != null) Patch(typeof(Sim.DeathReaction), "Run", Type.EmptyTypes, typeof(NprDeathHook), "RunHook", "RunOrig");
            else AppliedLog().Add("oldenemies: not found: LongTermRelationship.mCurrentLtr");
            Patch(typeof(AgingState), "IncrementSkills", new Type[] { typeof(SkillManager), typeof(int[]), typeof(List<SkillNames>) }, typeof(NprStepHook), "StepHook", "StepOrig");
            Patch(typeof(SimUtils.SimCreationSpec), "Instantiate", new Type[] { typeof(WorldName), typeof(uint) }, typeof(NprMakeHook), "MakeHook", "MakeOrig");
            Patch(typeof(Service), "SetRandomTraits", new Type[] { typeof(SimDescription) }, typeof(NprServiceHook), "TraitsHook", "TraitsOrig");
        }

        // ---- oldenemies --------------------------------------------------------------------------------------------------

        // Enemies by EA's own question, but not in the one state these six places know.
        static bool NprOldFoes(Sim a, Sim b)
        {
            if (a == null || b == null || a == b) return false;
            Relationship r = Relationship.Get(a, b, false);
            return r != null && r.LTR.CurrentLTR != LongTermRelationshipTypes.Enemy && r.AreEnemies();
        }

        static bool NprFoeOn()
        {
            bool on = ShortcutOn("oldenemies");
            PatchCounters()[on ? kNprFoe + 1 : kNprFoe]++;
            return on;
        }

        // What EA would allow: false when the two are old enemies.
        static bool NprWatch(Sim a, Sim performer)
        {
            try { return !NprOldFoes(a, performer) || !NprFoeOn(); }
            catch (Exception) { PatchCounters()[kNprFoe + 2]++; return true; }
        }

        public class NprCanHook
        {
            public bool TestHook(Sim a, TrashcanOutside target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                try
                {
                    // EA's two refusals that come before it looks at the household: tipped over already, and the neat werewolf
                    if (target.IsTippedOver || a.TraitManager.HasElement(TraitNames.LycanthropyWerewolf)) return false;
                    if (target.LotCurrent == null || target.LotCurrent.Household == null) return false;
                    foreach (Sim s in target.LotCurrent.Household.AllActors)
                        if (NprOldFoes(s, a)) return NprFoeOn();
                }
                catch (Exception) { PatchCounters()[kNprFoe + 2]++; }
                return false;
            }
            public bool TestOrig(Sim a, TrashcanOutside target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class NprTipHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) && (target.ActorsUsingMe.Count == 0 || NprWatch(a, target.ActorsUsingMe[0]));
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class NprStreetHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) && NprWatch(a, target);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class NprDjHook
        {
            public bool TestHook(Sim a, DJTurntable target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) && NprWatch(a, target.DJOwnerSim);
            }
            public bool TestOrig(Sim a, DJTurntable target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // The instruments' test sits in a generic class, which our swap does not take. Its last question is this one. Only for a Sim at
        // an instrument and an old enemy the caller is looked up, so talking to him stays as it is.
        public class NprMusicHook
        {
            public static bool SocialHook(Sim a, Sim b)
            {
                if (!SocialOrig(a, b)) return false;
                try
                {
                    if (b == null || b.CurrentInteraction == null || !(b.CurrentInteraction.Target is MusicalInstrument)) return true;
                    if (!NprOldFoes(a, b) || !NprMusicCaller()) return true;
                    return !NprFoeOn();
                }
                catch (Exception) { PatchCounters()[kNprFoe + 2]++; return true; }
            }
            public static bool SocialOrig(Sim a, Sim b) { return true; }
        }

        static bool NprMusicCaller()
        {
            for (int i = 1; i < 7; i++)
            {
                MethodBase m = new StackFrame(i, false).GetMethod();
                Type t = m == null ? null : m.DeclaringType;
                if (t != null && m.Name == "Test" && t.DeclaringType == typeof(MusicalInstrument) && t.Name.StartsWith("WatchDefinition")) return true;
            }
            return false;
        }

        // The installed body decides in its middle and by the state alone. So the pair counts as "Enemy" while this one reaction runs and
        // is "Old Enemies" again afterwards, unless something else changed it meanwhile.
        public abstract class NprDeathHook : Interaction<Sim, Sim>
        {
            public bool RunHook()
            {
                LongTermRelationship l = null;
                object was = null;
                try
                {
                    if (Actor != null && Target != null && Actor.IsHuman && NprOldFoes(Actor, Target)
                        && !Actor.TraitManager.HasElement(TraitNames.Evil) && !Actor.Genealogy.IsBloodRelated(Target.Genealogy) && NprFoeOn())
                    {
                        l = Relationship.Get(Actor, Target, false).LTR;
                        was = sNprState.GetValue(l);
                        sNprState.SetValue(l, LongTermRelationshipTypes.Enemy);
                    }
                }
                catch (Exception) { PatchCounters()[kNprFoe + 2]++; }
                try { return RunOrig(); }
                finally { if (was != null && l.CurrentLTR == LongTermRelationshipTypes.Enemy) sNprState.SetValue(l, was); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- npcskills, npcbirthskill ------------------------------------------------------------------------------------

        static readonly FieldInfo sNprBonus = typeof(SkillManager).GetField("mSkillModifiers", kNprAll);

        // EA's own data: AddTraitSkillGainModifiers books the bonus a trait gives a skill. What the Sim has booked can't be asked: the traits
        // of everybody EA makes for the town come from AddElement, which books nothing. So EA's method books all his traits into an empty
        // table, as EA's own load does (SkillManager.OnLoadFixup), and his real table is put back. A horse that hates jumping is left out:
        // EA books that one with the wrong sign.
        static Dictionary<SkillNames, float> NprBonuses(SkillManager m, SimDescription d)
        {
            Dictionary<SkillNames, float> all = new Dictionary<SkillNames, float>();
            object was = sNprBonus.GetValue(m);
            try
            {
                sNprBonus.SetValue(m, all);
                foreach (Trait t in d.TraitManager.List)
                    if (t.Guid != TraitNames.HatesJumpingPet) d.TraitManager.AddTraitSkillGainModifiers(d, t.Guid);
            }
            finally { sNprBonus.SetValue(m, was); }
            return all;
        }

        // The one trait that has no bonus but a skill book from EA (Sim.AddSkillBookForTrait) is Natural Cook.
        static List<SkillNames> NprFitting(SkillManager m, List<SkillNames> all)
        {
            List<SkillNames> l = new List<SkillNames>();
            SimDescription d = m.ActorDescription;
            if (d == null || d.TraitManager == null || d.SkillManager != m) return l;
            Dictionary<SkillNames, float> bonus = NprBonuses(m, d);
            float b;
            foreach (SkillNames s in all)
                if ((bonus.TryGetValue(s, out b) && b > 0f) || (s == SkillNames.Cooking && d.TraitManager.HasElement(TraitNames.NaturalCook))) l.Add(s);
            return l;
        }

        // EA's method does every draw, one {min, max} pair at a time, and takes the drawn skill off the list it is given.
        static void NprDraw(SkillManager m, int[] steps, List<SkillNames> all)
        {
            for (int i = 0; i + 1 < steps.Length && all.Count > 0; i += 2)
            {
                int[] one = new int[] { steps[i], steps[i + 1] };
                List<SkillNames> fit = NprFitting(m, all);
                if (fit.Count == 0) { NprStepHook.StepOrig(m, one, all); continue; }
                List<SkillNames> left = new List<SkillNames>(fit);
                NprStepHook.StepOrig(m, one, left);
                foreach (SkillNames s in fit) if (!left.Contains(s)) all.Remove(s);
            }
        }

        public class NprStepHook
        {
            public static void StepHook(SkillManager m, int[] steps, List<SkillNames> all)
            {
                bool draw = false;
                try
                {
                    if (m != null && steps != null && steps.Length > 1 && all != null)
                    {
                        int fit = NprFitting(m, all).Count;
                        if (fit > 0 && fit < all.Count)
                        {
                            draw = ShortcutOn("npcbirthskill");
                            PatchCounters()[draw ? kNprBirth + 1 : kNprBirth]++;
                        }
                    }
                }
                catch (Exception) { draw = false; PatchCounters()[kNprBirth + 2]++; }
                if (draw) NprDraw(m, steps, all); else StepOrig(m, steps, all);
            }
            public static void StepOrig(SkillManager m, int[] steps, List<SkillNames> all) { }
        }

        // One birthday as EA does it: what he has grows first, then something new.
        static void NprBirthday(SkillManager m, int[] existing, int[] fresh)
        {
            List<SkillNames> has = new List<SkillNames>(), lacks = new List<SkillNames>();
            foreach (SkillNames s in AgingManager.kNPCGrantedSkills)
                if (SkillManager.GetStaticSkill(s) != null) (m.IsPlayerVisible(s) ? has : lacks).Add(s);
            NprDraw(m, existing, has);
            NprDraw(m, fresh, lacks);
        }

        // Only right after EA made him and gave him his traits, only when he has none of these skills yet.
        static void NprGrow(SimDescription d)
        {
            try
            {
                if (d == null || !d.IsHuman || d.IsEP11Bot || !d.YoungAdultOrAbove || d.SkillManager == null) return;
                if (d.Household != null && d.Household == Household.ActiveHousehold) return;
                foreach (SkillNames s in AgingManager.kNPCGrantedSkills) if (d.SkillManager.IsPlayerVisible(s)) return;
                if (!ShortcutOn("npcskills")) { PatchCounters()[kNprMade]++; return; }
                NprBirthday(d.SkillManager, AgingManager.kTeenExistingSkills, AgingManager.kTeenNewSkills);
                NprBirthday(d.SkillManager, AgingManager.kYoungAdultExistingSkills, AgingManager.kYoungAdultNewSkills);
                if (d.AdultOrAbove) NprBirthday(d.SkillManager, AgingManager.kAdultExistingSkills, AgingManager.kAdultNewSkills);
                if (d.Elder) NprBirthday(d.SkillManager, AgingManager.kElderExistingSkills, AgingManager.kElderNewSkills);
                PatchCounters()[kNprMade + 1]++;
            }
            catch (Exception) { PatchCounters()[kNprMade + 2]++; }
        }

        public class NprMakeHook
        {
            public SimDescription MakeHook(WorldName homeWorld, uint outfits)
            {
                SimDescription d = MakeOrig(homeWorld, outfits);
                NprGrow(d);
                return d;
            }
            public SimDescription MakeOrig(WorldName homeWorld, uint outfits) { return null; }
        }

        public class NprServiceHook
        {
            public void TraitsHook(SimDescription d)
            {
                TraitsOrig(d);
                object self = this;
                if (!(self is GrimReaper)) NprGrow(d);
            }
            public void TraitsOrig(SimDescription d) { }
        }

        // ---- harness checks: "run" the hooks, "result" the counters (also to ts3native.log) -------------------------------

        static bool NprIn(params Type[] hooks) { foreach (Type t in hooks) if (EpSwapCount(t) != 1) return false; return true; }
        public static object OldenemiesCheck(string what) { return NprCheck("oldenemies", what, kNprFoe, NprIn(typeof(NprCanHook), typeof(NprTipHook), typeof(NprStreetHook), typeof(NprDjHook), typeof(NprMusicHook), typeof(NprDeathHook))); }
        public static object NpcskillsCheck(string what) { return NprCheck("npcskills", what, kNprMade, NprIn(typeof(NprStepHook), typeof(NprMakeHook), typeof(NprServiceHook))); }
        public static object NpcbirthskillCheck(string what) { return NprCheck("npcbirthskill", what, kNprBirth, NprIn(typeof(NprStepHook))); }

        static object NprCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
