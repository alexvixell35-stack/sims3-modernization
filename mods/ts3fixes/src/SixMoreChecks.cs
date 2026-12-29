using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of SixMore.cs (docs/12603), one per switch. "place" and "order" prepare the one that plays out over time.
    public static partial class Fixes
    {
        delegate string SmForce(Sim a, Sim b, bool on);

        public static object PetInvestigateCheck(string what) { return SmCheck("petinvestigate", kSmPet, what, SmPetForce); }
        public static object WildTraitsCheck(string what) { return SmCheck("wildtraits", kSmWild, what, SmWildForce); }
        public static object TattooTimeCheck(string what) { return SmCheck("tattootime", kSmInk, what, SmInkForce); }
        public static object StreakTimeCheck(string what) { return SmCheck("streaktime", kSmStreak, what, SmStreakForce); }
        public static object GemRecordCheck(string what) { return SmCheck("gemrecord", kSmGem, what, SmGemForce); }
        public static object BuildCaseCheck(string what) { return SmCheck("buildcase", kSmCase, what, SmCaseForce); }

        static object SmCheck(string sw, int slot, string what, SmForce force)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                Sim a = PlumbBob.SelectedActor, b = null;
                if (a != null) foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman) { b = s; break; }
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (b == null) line += "two Sims needed; verdict: UNKNOWN";
                else if (what == "place") line += SmPlace(a);
                else if (what == "order") line += SmPetOrder();
                else line += force(a, b, on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string SmVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        static Sim sSmCat;

        static string SmPlace(Sim a)
        {
            sSmCat = Sim.MakePet(a.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            return sSmCat == null ? "no cat" : "a cat came";
        }

        static string sSmWhy = "";

        static bool SmOrder(Sim s, InteractionDefinition d)
        {
            InteractionInstance i = d.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), s.IsPet, true);  // pets do this only on their own
            if (s.InteractionQueue.Add(i)) return true;
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            InteractionTestResult r = d.Test(ref p, ref why);
            string young = "";
            foreach (Sim o in s.LotCurrent.GetSims()) if (o.SimDescription.TeenOrBelow) young += " " + o.SimDescription.Species + "/" + o.SimDescription.Age;
            sSmWhy = " [" + d.GetType().Name + " " + r + (why == null ? "" : " (" + why() + ")") + ", world lot " + s.LotCurrent.IsWorldLot + ", young there" + young + ", police " + s.LotCurrent.IsPoliceOnLot() + ", dead " + s.SimDescription.IsDead + "]";
            return false;
        }

        static string SmPetOrder()
        {
            sSmPlayed = 0; sSmWalked = 0;
            if (sSmCat == null) return "no cat";
            sSmCat.InteractionQueue.CancelAllInteractions();
            InteractionDefinition d = (InteractionDefinition)sSmLook.GetField("Singleton", kSmStat).GetValue(null);
            for (int i = 0; i < 4; i++) SmOrder(sSmCat, d);
            return "four things to look at, " + sSmCat.InteractionQueue.Count + " in the queue" + sSmWhy;
        }

        static string SmPetForce(Sim a, Sim b, bool on)
        {
            bool look = sSmPlayed > 0, walk = sSmPlayed == 0 && sSmWalked > 0;
            string how = look ? "went there and looked" : walk ? "went there and turned away" : "did nothing";
            return "a cat " + how + SmVerdict(look, walk, on);
        }

        static string SmHidden(TraitManager tm)
        {
            int n = 0;
            foreach (Trait t in tm.List) if (!t.IsVisible) n++;
            return n.ToString();
        }

        static string SmWildForce(Sim a, Sim b, bool on)
        {
            TraitManager tm = b.TraitManager;
            tm.RemoveAllElements();
            foreach (TraitNames t in new TraitNames[] { TraitNames.Artistic, TraitNames.Athletic, TraitNames.BookWorm, TraitNames.Neat, TraitNames.Good }) tm.AddElement(t);
            foreach (TraitNames t in new TraitNames[] { TraitNames.ImmuneToFire, TraitNames.CanSalute, TraitNames.MakesNoMesses, TraitNames.PizzaAppreciator, TraitNames.AntiTV }) tm.AddHiddenElement(t);
            string before = SmHidden(tm);
            int visible = tm.CountVisibleTraits(), rounds = 0;
            if (before == "0" || visible != 5) return "traits " + visible + ", hidden " + before + "; verdict: UNKNOWN";
            while (rounds++ < 12 && SmHidden(tm) == before)
            {
                b.BuffManager.AddElement(BuffNames.GoingWild, Origin.None);
                if (!b.BuffManager.HasElement(BuffNames.GoingWild)) return "no moodlet; verdict: UNKNOWN";
                b.BuffManager.RemoveElement(BuffNames.GoingWild);
            }
            bool same = SmHidden(tm) == before && tm.CountVisibleTraits() == 5;
            return "going wild up to 12 times: hidden traits " + (same ? "all kept" : "lost") + SmVerdict(same, SmHidden(tm) != before, on);
        }

        static string SmInkForce(Sim a, Sim b, bool on)
        {
            Skill s = b.SkillManager.AddElement(SkillNames.Tattooing);
            while (s.SkillLevel < s.MaxSkillLevel) s.ForceSkillLevelUp(s.SkillLevel + 1);
            float most = 0f, limit = (float)SmNum(typeof(Tattooing), "kTimeMaxTattooAtMaxSkill");
            for (int i = 0; i < 400; i++) most = Math.Max(most, Tattooing.GetTimeToTattoo(b));
            return "400 tattoos by a master, the longest " + (most <= limit ? "within" : "over") + " the tuned limit" + SmVerdict(most <= limit, most > limit, on);
        }

        // one round of the loop at a given minute: is it told to end? The run that follows needs a yielding task and is cut off here
        static bool SmRound(Sim b, InteractionInstance i, InteractionInstance.InsideLoopFunction loop, float minute)
        {
            sSmChecked.SetValue(i, minute);  // no police check
            b.ClearExitReasons();
            InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
            ld.mLifeTime = minute;
            try { loop(null, ld); } catch (NotSupportedException) { }
            bool end = b.HasExitReason(ExitReason.Finished);
            b.ClearExitReasons();
            return end;
        }

        static string SmStreakForce(Sim a, Sim b, bool on)
        {
            // an empty house: nobody young and no police there, or EA ends it at once
            foreach (Lot l in LotManager.AllLots)
                if (b.LotCurrent.IsTeenOrYoungerOnLot() && l.IsResidentialLot && !l.IsWorldLot && l.Household == null && !l.HasVirtualResidentialSlots && l.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault) != null && !l.IsTeenOrYoungerOnLot() && !l.IsPoliceOnLot())
                {
                    b.SetPosition(l.EntryPoint());
                    b.Posture = b.Standing;
                    break;
                }
            if (b.LotCurrent.IsTeenOrYoungerOnLot() || b.LotCurrent.IsPoliceOnLot()) return "no quiet lot; verdict: UNKNOWN";
            FieldInfo dance = typeof(Sim.Streak).GetField("kChanceToTryToDance", kSmStat);
            object kept = dance.GetValue(null);
            float full = (float)SmNum(typeof(Sim.Streak), "kTimeToStreak"), half = (int)SmNum(typeof(Sim.Streak), "kTimeToDance");
            InteractionInstance i = Sim.Streak.Singleton.CreateInstance(b, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionInstance.InsideLoopFunction loop = (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), i, typeof(Sim.Streak).GetMethod("StreakLoop", kSmInst));
            bool early, mid, late;
            try
            {
                dance.SetValue(null, 0f);
                early = SmRound(b, i, loop, half - 1f);
                mid = SmRound(b, i, loop, (half + full) / 2f);
                late = SmRound(b, i, loop, full + 1f);
            }
            finally { dance.SetValue(null, kept); b.SetObjectToReset(); }
            return "streaking is over before the dance time " + early + ", between dance and streaking time " + mid + ", after the streaking time " + late + SmVerdict(!early && !mid && late, !early && mid && late, on);
        }

        static string SmGemForce(Sim a, Sim b, bool on)
        {
            Collecting c = b.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
            RockGemMetalBase one = (RockGemMetalBase)RockGemMetalBase.Make(RockGemMetal.Emerald, true), two = (RockGemMetalBase)RockGemMetalBase.Make(RockGemMetal.Emerald, true);
            if (c == null || one == null || two == null) return "no gem; verdict: UNKNOWN";
            IDictionary all = (IDictionary)sSmGems.GetValue(c);
            all.Remove(one.Guid);
            bool x;
            c.Collected(one, out x);
            c.UpdateGemRecords(one.Guid, 5000f, "Gameplay/Objects/RockGemMetal:Emerald");
            c.Collected(two, out x);
            float best = (float)sSmCut.GetValue(all[one.Guid]);
            all.Remove(one.Guid);
            one.Destroy(); two.Destroy();
            return "a cut worth 5000, then a raw one found; the journal says " + (best == 5000f ? "5000" : "less") + SmVerdict(best == 5000f, best < 5000f, on);
        }

        static string SmCaseForce(Sim a, Sim b, bool on)
        {
            float mid = Skill.GetSuccessChance(0, 7, 4), low = Skill.GetSuccessChance(0, 7, 1), top = Skill.GetSuccessChance(0, 7, 7), none = Skill.GetSuccessChance(0, 7, 0);
            string line = "chance at Logic 0, 1, 4, 7 of 7: " + (int)none + " " + (int)low + " " + (int)mid + " " + (int)top;
            if (!on) return line + SmVerdict(false, mid == 100f, on);
            Career police = null;
            foreach (Career k in CareerManager.CareerList) if (k is LawEnforcement) { police = k; break; }
            if (police == null || police.Locations.Count == 0) return line + ", no police station; verdict: UNKNOWN";
            AcquireOccupationParameters ask = new AcquireOccupationParameters(police.Guid, police.Locations[0], false, false);
            ask.ForceAutomaticChange = true;  // no question window in a check
            b.AcquireOccupation(ask);
            LawEnforcement job = b.Occupation as LawEnforcement;
            if (job == null) return line + ", no police job; verdict: UNKNOWN";
            Skill logic = b.SkillManager.AddElement(SkillNames.Logic);
            while (logic.SkillLevel < logic.MaxSkillLevel) logic.ForceSkillLevelUp(logic.SkillLevel + 1);
            LawEnforcement.BuildCaseTone tone = new LawEnforcement.BuildCaseTone();
            tone.Career = job;
            float before = job.Performance;
            sSmText = null;
            tone.OnTimePassed(Sim.Streak.Singleton.CreateInstance(b, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true), 5f, 5f);
            bool praise = sSmText != null && sSmText.Length > 20 && !sSmText.Contains("laughing"), more = job.Performance > before || job.CareerLevel > 1;
            return line + ", a case won: praise " + praise + ", better at work " + more + SmVerdict((int)low == 14 && (int)mid == 57 && top == 100f && none == 0f && praise && more, false, on);
        }
    }
}
