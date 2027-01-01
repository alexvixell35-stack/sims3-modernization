using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of CookQuest.cs (docs/12689). EA's own methods run: AddOpportunityNow without the window, SetupLocalization, AcceptOpportunity, Cleanup (what EA
    // does after "no"), AddOpportunityFromTravel, CancelOpportunity. Everything is put back in the same step; only questflagleft needs "make" before it, as a
    // body leaves the world after the step. A log line names each step before EA's call.
    public static partial class Fixes
    {
        delegate void CqOne(Opportunity o);
        delegate void CqThree(Opportunity o, OpportunityManager.OpportunityPropagateInfo a, OpportunityManager.OpportunityPropagateInfo b);
        static readonly MethodInfo sCqLocalize = typeof(OpportunityManager).GetMethod("SetupLocalization", kInstAll);
        static readonly MethodInfo sCqAccept = typeof(OpportunityManager).GetMethod("AcceptOpportunity", kInstAll, null, new Type[] { typeof(Opportunity), typeof(OpportunityManager.OpportunityPropagateInfo), typeof(OpportunityManager.OpportunityPropagateInfo) }, null);
        static readonly FieldInfo sCqMemoir = typeof(Writing).GetField("mbCanWritePoliticalMemoir", kInstAll);
        static Sim sCqWho;
        static SimDescription sCqTarget;
        static readonly List<OpportunityNames> sCqQuests = new List<OpportunityNames>();

        static bool CqFree(Sim s, OpportunityCategory cat) { return !s.OpportunityManager.HasOpportunity(cat) && !s.SimDescription.OpportunityHistory.HasCurrentOpportunity(cat); }

        // A played Sim, teen or older, with room for a career quest (and a skill quest).
        static Sim CqPick(bool two)
        {
            List<Sim> all = new List<Sim>();
            if (Sim.ActiveActor != null) all.Add(Sim.ActiveActor);
            if (Household.ActiveHousehold != null) all.AddRange(Household.ActiveHousehold.Sims);
            foreach (Sim s in all)
                if (s.IsHuman && s.SimDescription.TeenOrAbove && !s.SimDescription.IsEP11Bot && s.OpportunityManager != null && s.SkillManager != null && CqFree(s, OpportunityCategory.Career) && (!two || CqFree(s, OpportunityCategory.Skill))) return s;
            return null;
        }

        static Opportunity CqNew(Sim a, OpportunityNames guid)
        {
            Opportunity plan = OpportunityManager.GetStaticOpportunity(guid);
            if (plan == null) return null;
            Opportunity o = plan.Clone();
            o.Actor = a;
            o.WorldStartedIn = GameUtils.GetCurrentWorld();
            o.SourceType = plan.SharedData.mSourceType;
            o.TargetType = plan.SharedData.mTargetType;
            o.TargetData = plan.SharedData.mTargetData;
            return o;
        }

        static void CqLocalize(Sim a, Opportunity o) { ((CqOne)Bind(typeof(CqOne), a.OpportunityManager, sCqLocalize))(o); }
        static void CqAccept(Sim a, Opportunity o) { ((CqThree)Bind(typeof(CqThree), a.OpportunityManager, sCqAccept))(o, null, null); }
        static void CqSay(string what) { DiagLine("cookquest check, next: " + what); }

        // ---- groupservings ----

        static readonly FieldInfo sCqPanel = typeof(OpportunityTrackerModel).GetField("OpportunitiesChanged", kInstAll);

        // A finished group dish, made as the game makes one.
        static ServingContainerGroup CqDish()
        {
            foreach (Recipe r in Recipe.Recipes)
            {
                if (!r.CanMakeGroupServing || Recipe.Snacks.Contains(r)) continue;
                IFoodContainer made = r.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Neutral);
                ServingContainerGroup g = made as ServingContainerGroup;
                if (g != null && g.CookingProcess != null && g.CookingProcess.Recipe != null) return g;
                if (made != null) made.Destroy();
            }
            return null;
        }

        static string CqServings()
        {
            Sim a = CqPick(false);
            if (a == null) return "no played Sim with room for a career quest; verdict: SETUP";
            const OpportunityNames guid = OpportunityNames.CulinaryCareer_MakeGroupServings;
            OpportunityManager m = a.OpportunityManager;
            OpportunityHistory h = a.SimDescription.OpportunityHistory;
            Opportunity plan = OpportunityManager.GetStaticOpportunity(guid);
            if (plan == null || plan.SharedData.mTargetType != OpportunityTargetTypes.RandomKnownRecipe) return "quest " + (plan != null) + ", its target is a recipe False; verdict: SETUP";
            bool made = a.SkillManager.GetElement(SkillNames.Cooking) == null;
            Cooking cook = a.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
            OpportunityNames last = h.GetLastOpportunity(plan.OpportunityCategory);
            h.ClearLastOpportunity(plan.OpportunityCategory);
            int told = 0, first = 0;
            Sim chosen = Sim.ActiveActor;
            ServingContainerGroup dish = null;
            EventListener ear = EventTracker.AddListener(EventTypeId.kOpportunityTracked, delegate(Event e) { told++; return ListenerAction.Keep; });
            try
            {
                int recipes = cook == null || cook.KnownRecipes == null ? 0 : cook.KnownRecipes.Count;
                if (recipes == 0 || !plan.IsAvailable(a)) return "recipes " + recipes + ", offered False; verdict: SETUP";
                // the panel asks about the quest of the selected Sim while EA accepts it, and looks at each group dish she carries
                if (chosen != a) PlumbBob.SelectActor(a);
                dish = CqDish();
                bool carried = dish != null && a.Inventory.TryToAdd(dish) && a.Inventory.Contains(dish), panel = sCqPanel != null && sCqPanel.GetValue(OpportunityTrackerModel.Singleton) != null;
                string ready = "group dish carried " + carried + ", selected " + (Sim.ActiveActor == a) + ", panel listens " + panel;
                if (!carried || !panel || Sim.ActiveActor != a) return ready + "; verdict: SETUP";
                string stopped = "no error";
                bool yes = false;
                CqSay("accept");
                try { yes = m.AddOpportunityNow(guid, false, false); }
                catch (NullReferenceException) { stopped = "NullReferenceException"; }
                first = told;
                Opportunity o = m.GetActiveOpportunity(plan.OpportunityCategory);
                OpportunityHistory.OpportunityExportInfo e1 = h.GetCurrentOpportunity(plan.OpportunityCategory);
                string line = ready + "; accept: " + stopped + ", accepted " + yes + ", running " + (o != null) + ", in the history " + (e1 != null);
                if (o == null) return line + ", told " + first + " time(s); verdict: " + (stopped != "no error" && e1 == null ? "BROKEN" : "WRONG");
                bool asked = sCqAsk != null && !(bool)sCqAsk.GetValue(o);  // the panel has counted the dishes, with the recipe back
                Recipe r = o.CustomTarget as Recipe;
                string name = r == null ? "" : r.GenericName;
                bool texts = name.Length > 0 && (o.Name + o.Description).IndexOf(name) >= 0 && e1 != null && e1.LocalizedName == o.Name && e1.LocalizedDescription == o.Description && e1.TargetSimDescriptionId == 0;
                line += ", told " + first + " time(s), recipe in the text and history " + texts + ", dishes counted " + asked;
                // as after a trip: stored, the running one gone, imported again
                CqSay("store and import");
                h.StoreOpportunityForTravel(o);
                ((Dictionary<ulong, Opportunity>)sOaValues.GetValue(m)).Remove((ulong)plan.OpportunityCategory);
                o.Cleanup(true);
                bool back = m.AddOpportunityFromTravel(e1, guid, null, null, e1.Chain, false);
                Opportunity o2 = m.GetActiveOpportunity(plan.OpportunityCategory);
                bool same = r != null && o2 != null && o2 != o && o2.CustomTarget == r;
                line += "; imported " + back + ", the same recipe " + same;
                CqSay("cancel");
                bool off = m.CancelOpportunity(guid);
                bool gone = !m.HasOpportunity(guid) && !h.HasCurrentOpportunity(guid);
                line += "; cancelled " + off + ", nothing left " + gone;
                return line + "; verdict: " + (yes && stopped == "no error" && first == 1 && texts && asked && back && same && off && gone ? "FIXED" : "WRONG");
            }
            finally
            {
                EventTracker.RemoveListener(ear);
                m.CancelOpportunity(guid);
                if (dish != null) { a.Inventory.RemoveByForce(dish); dish.Destroy(); }
                if (chosen != null && chosen != Sim.ActiveActor) PlumbBob.SelectActor(chosen);
                h.SetLastOpportunityGiven(last, plan.OpportunityCategory);
                if (made) a.SkillManager.RemoveElement(SkillNames.Cooking);
            }
        }

        // ---- refusedgoods ----

        static List<Ingredient> CqFood(Sim a) { return new List<Ingredient>(a.Inventory.FindAll<Ingredient>(false)); }

        static string CqGoods()
        {
            Sim a = CqPick(false);
            if (a == null) return "no played Sim with room for a career quest; verdict: SETUP";
            const OpportunityNames food = OpportunityNames.CulinaryCareer_UseExcellentIng, book = OpportunityNames.PoliticalCareer_Memoirs;
            Opportunity f1 = CqNew(a, food), b1 = CqNew(a, book), f2 = CqNew(a, food);
            if (f1 == null || b1 == null || !CqLoose(f1) || !CqLoose(b1) || sCqLocalize == null || sCqAccept == null || sCqMemoir == null) return "quests " + (f1 != null) + " " + (b1 != null) + ", methods " + (sCqLocalize != null && sCqAccept != null && sCqMemoir != null) + "; verdict: SETUP";
            OpportunityManager m = a.OpportunityManager;
            OpportunityHistory h = a.SimDescription.OpportunityHistory;
            OpportunityNames last = h.GetLastOpportunity(OpportunityCategory.Career);
            bool made = a.SkillManager.GetElement(SkillNames.Writing) == null;
            Writing w = a.SkillManager.AddElement(SkillNames.Writing) as Writing;
            if (w == null) return "writing skill False; verdict: SETUP";
            bool could = (bool)sCqMemoir.GetValue(w);
            int level = w.SkillLevel;
            List<Ingredient> had = CqFood(a);
            try
            {
                sCqMemoir.SetValue(w, false);
                CqSay("refuse the food quest");
                CqLocalize(a, f1);
                string before = f1.Name + "|" + f1.Description + "|" + f1.Hint;
                f1.Cleanup(false);
                int kept = CqFood(a).Count - had.Count;
                CqSay("refuse the book quest");
                CqLocalize(a, b1);
                b1.Cleanup(false);
                bool open = (bool)sCqMemoir.GetValue(w);
                int start = CqFood(a).Count;
                CqSay("accept the food quest");
                CqLocalize(a, f2);
                f2.SetLocalizationIndex(f1.GetLocalizationIndex());
                CqAccept(a, f2);
                int got = CqFood(a).Count - start;
                bool runs = m.GetActiveOpportunity(f2.OpportunityCategory) == f2, text = before == f2.Name + "|" + f2.Description + "|" + f2.Hint;
                m.CancelOpportunity(food);
                sCqMemoir.SetValue(w, false);
                h.ClearLastOpportunity(OpportunityCategory.Career);
                if (level < 1) w.SkillLevel = 1;  // the number only, put back below: no level-up, nothing told
                CqSay("book quest without the window");
                bool quiet = m.AddOpportunityNow(book, false, false), may = (bool)sCqMemoir.GetValue(w);
                m.CancelOpportunity(book);
                string line = "refused: food kept " + kept + ", book open " + open + "; accepted: runs " + runs + ", food given " + got + ", same text " + text + "; without the window: accepted " + quiet + ", book open " + may;
                bool well = runs && got == 3 && text && quiet && may;
                return line + "; verdict: " + (!well ? "WRONG" : kept == 3 && open ? "BROKEN" : kept == 0 && !open ? "FIXED" : "WRONG");
            }
            finally
            {
                foreach (Ingredient i in CqFood(a)) if (!had.Contains(i)) { a.Inventory.RemoveByForce(i); i.Destroy(); }
                h.SetLastOpportunityGiven(last, OpportunityCategory.Career);
                sCqMemoir.SetValue(w, could);
                w.SkillLevel = level;
                if (made) a.SkillManager.RemoveElement(SkillNames.Writing);
            }
        }

        // ---- questflagleft ----

        // The reader of EA's table can leave empty entries (kEventNone) behind for steps a quest does not have.
        static bool CqSteps(Opportunity p) { foreach (Opportunity.OpportunitySharedData.EventInfo e in p.EventList) if (e != null && e.mEventId != EventTypeId.kEventNone) return true; return false; }

        // How many quests are left after each condition of CqPlain, for a set-up that finds none.
        static string CqCensus(OpportunityCategory cat)
        {
            int[] n = new int[7];
            foreach (Opportunity p in ((Dictionary<ulong, Opportunity>)sOaShared.GetValue(null)).Values)
            {
                Opportunity.OpportunitySharedData d = p.SharedData;
                bool[] ok = { p.GetType() == typeof(Opportunity) && p.OpportunityCategory == cat, d.mTargetType == OpportunityTargetTypes.Sim && d.mTargetData != null, d.mSourceType == OpportunityTargetTypes.Undefined, p.SetupObjectType == OpportunityObjectTypes.Undefined,
                    p.Timeout == Opportunity.OpportunitySharedData.TimeoutCondition.None, p.CompletionEvent != null && (p.CompletionEvent.mEventId == EventTypeId.kDeliveredToSim || p.CompletionEvent.mEventId == EventTypeId.kWentToWork), !CqSteps(p) };
                for (int i = 0; i < 7 && ok[i]; i++) n[i]++;
            }
            string s = "";
            foreach (int i in n) s += (s.Length == 0 ? "" : "/") + i;
            return s;
        }

        // A plain "bring or do something for this Sim" quest of the category: no thing of its own, no giver, no time limit.
        static Opportunity CqPlain(Sim a, OpportunityCategory cat)
        {
            foreach (Opportunity p in ((Dictionary<ulong, Opportunity>)sOaShared.GetValue(null)).Values)
            {
                Opportunity.OpportunitySharedData d = p.SharedData;
                if (p.GetType() == typeof(Opportunity) && p.OpportunityCategory == cat && d.mTargetType == OpportunityTargetTypes.Sim && d.mTargetData != null && d.mSourceType == OpportunityTargetTypes.Undefined && p.SetupObjectType == OpportunityObjectTypes.Undefined
                    && p.Timeout == Opportunity.OpportunitySharedData.TimeoutCondition.None && p.CompletionEvent != null && (p.CompletionEvent.mEventId == EventTypeId.kDeliveredToSim || p.CompletionEvent.mEventId == EventTypeId.kWentToWork) && !CqSteps(p)) return CqNew(a, p.Guid);
            }
            return null;
        }

        static string CqMake()
        {
            CqClean();
            Sim a = CqPick(true);
            if (a == null || sCqAccept == null) return "a played Sim with room for a career and a skill quest " + (a != null) + "; verdict: SETUP";
            Opportunity one = CqPlain(a, OpportunityCategory.Career), two = CqPlain(a, OpportunityCategory.Skill);
            if (one == null || two == null) return "career quest " + (one != null) + ", skill quest " + (two != null) + "; left after category, target, giver, thing, time, end, steps: career " + CqCensus(OpportunityCategory.Career) + ", skill " + CqCensus(OpportunityCategory.Skill) + "; verdict: SETUP";
            Service service = PizzaDelivery.Instance;
            SimDescription d = service == null ? null : Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = d == null ? null : service.CreateNpcSim(d, a.Position);
            if (s == null) return "test Sim False; verdict: SETUP";
            sCqWho = a; sCqTarget = d;
            foreach (Opportunity o in new Opportunity[] { one, two })
            {
                CqSay("accept " + o.Guid);
                o.SetLocalizationIndex(0);
                o.TargetObject = s;
                CqAccept(a, o);
                if (a.OpportunityManager.GetActiveOpportunity(o.OpportunityCategory) == o) sCqQuests.Add(o.Guid);
            }
            string line = "test Sim True, quests for her " + sCqQuests.Count + ", flags on her " + CqFlagCount(MiniSimDescription.Find(d.SimDescriptionId));
            s.Destroy();
            return line;
        }

        // together: the target dies and EA's update ends both quests in one go. Otherwise one is cancelled after the other.
        static string CqFlagForce(bool together)
        {
            if (sCqTarget == null || sCqWho == null || sCqQuests.Count != 2) return "quests " + sCqQuests.Count + "; verdict: SETUP";
            bool away = sCqTarget.CreatedSim == null, hold = true;
            foreach (OpportunityNames g in sCqQuests)
            {
                bool found = false;
                foreach (Opportunity o in sCqWho.OpportunityManager.List) if (o.Guid == g) found = o.TargetObject == null && o.TargetSimDescription == sCqTarget;
                hold &= found;
            }
            MiniSimDescription mini = MiniSimDescription.Find(sCqTarget.SimDescriptionId);
            int f0 = CqFlagCount(mini);
            if (!away || !hold || f0 != 2) return "out of the world " + away + ", both quests on hold " + hold + ", flags " + f0 + "; verdict: SETUP";
            if (together)
            {
                int told = 0;
                foreach (OpportunityNames g in sCqQuests) foreach (Opportunity o in sCqWho.OpportunityManager.List) if (o.Guid == g) { o.SimDiedDelegate(new SimDescriptionEvent(EventTypeId.kSimDied, sCqTarget)); if (o.IsTargetDeleted()) told++; }
                CqSay("update, both quests end");
                sCqWho.OpportunityManager.UpdateOpportunities();
                int over = 0;
                foreach (OpportunityNames g in sCqQuests) if (!sCqWho.OpportunityManager.HasOpportunity(g) && !sCqWho.SimDescription.OpportunityHistory.HasCurrentOpportunity(g)) over++;
                int left = CqFlagCount(mini);
                return "out of the world True, both quests on hold True, flags 2; told of her death " + told + ", ended in one update " + over + ", flags " + left + "; verdict: " + (told != 2 || over != 2 ? "WRONG" : left == 2 ? "BROKEN" : left == 0 ? "FIXED" : "WRONG");
            }
            CqSay("cancel the first");
            bool c1 = sCqWho.OpportunityManager.CancelOpportunity(sCqQuests[0]);
            int f1 = CqFlagCount(mini);
            CqSay("cancel the second");
            bool c2 = sCqWho.OpportunityManager.CancelOpportunity(sCqQuests[1]);
            int f2 = CqFlagCount(mini);
            return "out of the world True, both quests on hold True, flags 2; first quest ended " + c1 + ", flags " + f1 + "; second ended " + c2 + ", flags " + f2 + "; verdict: " + (!c1 || !c2 ? "WRONG" : f1 == 2 && f2 == 2 ? "BROKEN" : f1 == 1 && f2 == 0 ? "FIXED" : "WRONG");
        }

        static string CqClean()
        {
            int left = 0;
            if (sCqWho != null && sCqWho.OpportunityManager != null) foreach (OpportunityNames g in sCqQuests) { sCqWho.OpportunityManager.CancelOpportunity(g); if (sCqWho.OpportunityManager.HasOpportunity(g)) left++; }
            sCqQuests.Clear();
            bool had = sCqTarget != null;
            if (had)
            {
                if (sCqTarget.CreatedSim != null) sCqTarget.CreatedSim.Destroy();
                sCqTarget.Dispose();
            }
            sCqTarget = null; sCqWho = null;
            return "test Sim taken away " + had + ", quests left " + left;
        }

        static object CqCheck(string sw, string what, int slot)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean" && slot == kCqf) line += CqClean();
                else
                {
                    if ((what != "force" && what != "both") || slot != kCqf) for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    if (what == "make" && slot == kCqf) line += CqMake();
                    else if (what == "force") line += slot == kCqs ? CqServings() : slot == kCqg ? CqGoods() : CqFlagForce(false);
                    else if (what == "both" && slot == kCqf) line += CqFlagForce(true);
                    else line += "force or result" + (slot == kCqf ? ", make, both, clean" : "");
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        public static object GroupServingsCheck(string what) { return CqCheck("groupservings", what, kCqs); }
        public static object QuestFlagLeftCheck(string what) { return CqCheck("questflagleft", what, kCqf); }
        public static object RefusedGoodsCheck(string what) { return CqCheck("refusedgoods", what, kCqg); }
    }
}
