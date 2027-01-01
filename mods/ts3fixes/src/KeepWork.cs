using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Five small bugs of the game around jobs and notices (docs/12675). All ON by default. No tuning change, nothing new in a save. Counters: would / fixed / errors.
    //   prolevel        [121860-121862] No to leaving the job or losing the pension leaves the level kept for an earlier profession as it was
    //   performerprops  [121870-121872] a performer who looks at the job list and says No keeps the stage props
    //   bossquest       [121880-121882] an opportunity that names the boss goes to the Sim's own boss, else to the worker with the highest level
    //   bakereason      [121890-121892] the notice after a bake sale without a purchase gives a reason that is true for something on the table
    //   mindmeldname    [121900-121902] "knows all of the traits" names the two Sims the right way round, and only for a Sim the player owns
    public static partial class Fixes
    {
        const int kKwk = 121860, kKwp = 121870, kKwb = 121880, kKwr = 121890, kKwm = 121900;

        static readonly FieldInfo sKwkLevel = typeof(XpBasedCareer).GetField("mLevel", kInstAll), sKwkXp = typeof(XpBasedCareer).GetField("mXp", kInstAll),
            sKwkOver = typeof(XpBasedCareer).GetField("mOvermaxLevel", kInstAll), sKwpSim = typeof(CareerSelectionModel).GetField("mSim", kInstAll),
            sKwpProps = typeof(PerformanceCareer).GetField("mPerformanceObjects", kInstAll);

        // prolevel and performerprops have no hook of their own: CareerManager.AcquireOccupation is BSpAcquireHook's (Batch588Logic.cs), PerformanceCareer.RemoveCareerItems is
        // PjmHook's (PerfJobMissedListener.cs).
        static void ApplyKeepWork()
        {
            if (sKwkLevel == null || sKwkXp == null || sKwkOver == null || sKwpProps == null) AppliedLog().Add("prolevel: not found: a field of XpBasedCareer or PerformanceCareer");
            if (sKwpSim == null) AppliedLog().Add("performerprops: not found: CareerSelectionModel.mSim");
            Patch(typeof(OpportunityManager), "FindSimInCareer", new Type[] { typeof(OccupationNames), typeof(Sim), typeof(OpportunityManager.InCareerDelegate), typeof(LongTermRelationshipTypes), typeof(Sim), typeof(string) },
                typeof(KwbHook), "FindHook", "FindOrig");
            if (Patch(typeof(BakeSaleTable.Simulation), "ShouldBuyAtPrice", new Type[] { typeof(Recipe.DessertType), typeof(int) }, typeof(KwrHook), "PriceHook", "PriceOrig"))
                Patch(typeof(BakeSaleTable), "FindBestBakedGood", null, typeof(KwrHook), "FindHook", "FindOrig");
            if (Patch(typeof(Sim.MindMeld), "LocalizeString", null, typeof(KwmHook), "TextHook", "TextOrig"))
                Patch(typeof(Sim.MindMeld), "SimsLearnSomethingAboutEachOther", new Type[] { typeof(Sim), typeof(Sim) }, typeof(KwmHook), "LearnHook", "LearnOrig");
        }

        // ---- prolevel --------------------------------------------------------------------------------------------------------
        // CareerManager.TryGetNewCareer halves the level (and clears the experience) of the profession kept in QuitCareers before the player is asked. Every way out without the
        // job, also an error while the question is open, comes back here.

        delegate bool KwkAnswer();
        static KwkAnswer sKwkSay;  // the check's answer to the yes/no question, else null

        // career, level, experience, level past the last, props, had a magnifying glass, had a dusting kit. A plain array: the question waits with this on the stack, and a class of ours has no place in a save.
        static object[] KwkBefore(CareerManager cm, AcquireOccupationParameters p)
        {
            try
            {
                Occupation o;
                if (sKwkLevel == null || sKwkXp == null || sKwkOver == null || sKwpProps == null || !cm.QuitCareers.TryGetValue(p.TargetJob, out o)) return null;
                XpBasedCareer x = o as XpBasedCareer;
                if (x == null || cm.Occupation == x) return null;
                return new object[] { x, sKwkLevel.GetValue(x), sKwkXp.GetValue(x), sKwkOver.GetValue(x), KwkProps(x), KwkTools(x, typeof(IMagnifyingGlass)).Count > 0, KwkTools(x, typeof(IDustingKit)).Count > 0 };
            }
            catch (Exception) { PatchCounters()[kKwk + 2]++; return null; }
        }

        static int KwkProps(Occupation o)
        {
            List<ObjectGuid> l = o is PerformanceCareer ? sKwpProps.GetValue(o) as List<ObjectGuid> : null;
            return l == null ? 0 : l.Count;
        }

        // The tools of a private eye in the Sim's pockets; for another profession none.
        static List<IGameObject> KwkTools(Occupation o, Type kind)
        {
            Sim s = o is PrivateEye ? o.OwnerSim : null;
            return s == null || s.Inventory == null ? new List<IGameObject>() : s.Inventory.FindAllOfType(kind);
        }

        // PrivateEye.OnRejoiningQuitCareer hands out a magnifying glass and a dusting kit to a Sim without one, also before the question.
        static void KwkTakeBack(Occupation o, Type kind, bool had)
        {
            if (had) return;
            foreach (IGameObject g in KwkTools(o, kind)) { o.OwnerSim.Inventory.RemoveByForce(g); g.Destroy(); }
        }

        static void KwkAfter(CareerManager cm, object[] kept)
        {
            int[] c = PatchCounters();
            try
            {
                XpBasedCareer x = (XpBasedCareer)kept[0];
                if (cm.Occupation == x) return;  // he took it: the lower level is the game's price for coming back
                bool lower = !kept[1].Equals(sKwkLevel.GetValue(x)) || !kept[2].Equals(sKwkXp.GetValue(x));
                bool props = (int)kept[4] == 0 && KwkProps(x) > 0;  // handed out for the job he did not take; EA takes them back after one of its two questions only
                if (!lower && !props) return;
                if (!ShortcutOn("prolevel")) { c[kKwk]++; return; }
                sKwkLevel.SetValue(x, kept[1]);
                sKwkXp.SetValue(x, kept[2]);
                sKwkOver.SetValue(x, kept[3]);
                if (props) ((PerformanceCareer)x).RemoveCareerItems();
                KwkTakeBack(x, typeof(IMagnifyingGlass), (bool)kept[5]);
                KwkTakeBack(x, typeof(IDustingKit), (bool)kept[6]);
                c[kKwk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKwk + 2]++; }
        }

        // ---- performerprops --------------------------------------------------------------------------------------------------
        // CareerSelectionModel.ShowActiveCareerSelection destroys the props of the current job before the question. When the Sim really leaves, LeaveJobNow destroys them itself, and
        // by then the career is no longer the current one.
        static bool KwpHold(PerformanceCareer pc)
        {
            int[] c = PatchCounters();
            try
            {
                if (sKwpSim == null) return false;
                SimDescription d = pc.OwnerDescription;
                if (d == null || d.CareerManager == null || d.CareerManager.Occupation != pc) return false;
                Sim looking = sKwpSim.GetValue(CareerSelectionModel.Singleton) as Sim;
                if (looking == null || looking.SimDescription != d) return false;
                if (!ShortcutOn("performerprops")) { c[kKwp]++; return false; }
                c[kKwp + 1]++;
                return true;
            }
            catch (Exception) { c[kKwp + 2]++; return false; }
        }

        // A prop notes its name in its owner's performer job when it is gone (GenericPerformanceObject.Dispose), so that the next load makes it again. That happens only after the
        // script yields. When a Sim goes from one performer's job to another in one step, or says No to another one, the note lands in the wrong job and the next load hands out
        // props of a job he does not have. So the props of a job that is not the current one lose their owner.
        static List<GenericPerformanceObject> KwpLeft(PerformanceCareer pc)
        {
            List<GenericPerformanceObject> l = new List<GenericPerformanceObject>();
            try
            {
                SimDescription d = pc.OwnerDescription;
                if (!ShortcutOn("performerprops") || sKwpProps == null || d == null || d.CareerManager == null || d.CareerManager.Occupation == pc) return l;
                foreach (ObjectGuid id in (List<ObjectGuid>)sKwpProps.GetValue(pc))
                {
                    GenericPerformanceObject g = GameObject.GetObject(id) as GenericPerformanceObject;
                    if (g != null) l.Add(g);
                }
            }
            catch (Exception) { PatchCounters()[kKwp + 2]++; }
            return l;
        }

        // After Destroy, not before: a prop without an owner gets one again when it is taken out of the pockets (OnRemoveFromInventory).
        static void KwpNoOwner(List<GenericPerformanceObject> left)
        {
            try
            {
                foreach (GenericPerformanceObject g in left)
                {
                    SimDescription d = g.SimOwner;
                    Inventory inv = d == null || d.CreatedSim == null ? null : d.CreatedSim.Inventory;
                    if (g is BalancingBall && inv != null && inv.EventCallback != null)  // the ball takes its handler back only while it has an owner
                        foreach (Delegate h in inv.EventCallback.GetInvocationList())
                            if (h.Target == (object)g) inv.EventCallback = (InventoryEventCallback)Delegate.Remove(inv.EventCallback, h);
                    g.SimOwner = null;
                }
            }
            catch (Exception) { PatchCounters()[kKwp + 2]++; }
        }

        // ---- bossquest -------------------------------------------------------------------------------------------------------
        // EA looks for the bosses of the workers, but only the played household's Sims have a boss, and those are left out. So it took any worker.

        static bool KwbFits(SimDescription w, Sim sim, OpportunityManager.InCareerDelegate test, LongTermRelationshipTypes ltr, Sim not)
        {
            Sim s = w == null ? null : w.CreatedSim;
            if (s == null || s == not || w.Household == sim.Household) return false;
            Relationship r = Relationship.Get(s, sim, false);
            return (r == null || !sim.SocialComponent.IsWrongLTR(r.LTR, ltr)) && (test == null || test(sim.SimDescription, w));
        }

        // The Sims who can count as the boss: the own boss alone, else all workers with the highest level.
        static List<Sim> KwbBosses(OccupationNames career, Sim sim, OpportunityManager.InCareerDelegate test, LongTermRelationshipTypes ltr, Sim not)
        {
            List<Sim> top = new List<Sim>();
            Occupation own = sim.CareerManager == null ? null : sim.CareerManager.Occupation;
            if (own != null && own.Guid == career && own.Boss != null && own.Boss.IsValidDescription && KwbFits(own.Boss, sim, test, ltr, not)) { top.Add(own.Boss.CreatedSim); return top; }
            CareerLocation loc = Career.FindClosestCareerLocation(sim, career);
            if (loc == null) return top;
            int best = int.MinValue;
            foreach (SimDescription w in loc.Workers)
            {
                if (!KwbFits(w, sim, test, ltr, not) || w.Occupation == null || w.Occupation.Guid != career) continue;
                int level = w.Occupation.CareerLevel;
                if (level < best) continue;
                if (level > best) { best = level; top.Clear(); }
                top.Add(w.CreatedSim);
            }
            return top;
        }

        public class KwbHook
        {
            public static GameObject FindHook(OccupationNames c, Sim sim, OpportunityManager.InCareerDelegate testFn, LongTermRelationshipTypes targetLTR, Sim disallowedSim, string extraData)
            {
                GameObject r = FindOrig(c, sim, testFn, targetLTR, disallowedSim, extraData);
                if (r == null || extraData != "Boss") return r;
                int[] n = PatchCounters();
                try
                {
                    List<Sim> top = KwbBosses(c, sim, testFn, targetLTR, disallowedSim);
                    if (top.Count == 0 || top.Contains(r as Sim)) return r;
                    if (!ShortcutOn("bossquest")) { n[kKwb]++; return r; }
                    r = RandomUtil.GetRandomObjectFromList(top);
                    n[kKwb + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { n[kKwb + 2]++; }
                return r;
            }
            public static GameObject FindOrig(OccupationNames c, Sim sim, OpportunityManager.InCareerDelegate testFn, LongTermRelationshipTypes targetLTR, Sim disallowedSim, string extraData) { return null; }
        }

        // ---- bakereason ------------------------------------------------------------------------------------------------------
        // EA goes through the three kinds of dessert and asks for each whether the customer would buy it, also for a kind that is not on the table, and leaves the answer for the last
        // kind as the reason. Here the answers are noted while EA asks, and the reason is taken from the kinds on the table, in EA's order. What is bought stays as it is.
        static Dictionary<int, BakeSaleTable.Simulation.Reason> sKwrSaid;

        static BakeSaleTable.Simulation.Reason KwrTrue(BakeSaleTable t, Sim a, Dictionary<int, BakeSaleTable.Simulation.Reason> said, BakeSaleTable.Simulation.Reason ea)
        {
            bool price = false, burnt = false, spoiled = false, demand = false;
            foreach (PreparedFood f in t.GetContainedObjectList<PreparedFood>(BakeSaleTable.kPlateContainmentSlots))
            {
                if (f == null || f.CookingProcess == null || f.CookingProcess.Recipe == null || !f.IsActorUsingMe(a)) continue;
                Recipe.DessertType kind = f.CookingProcess.Recipe.GetDessertType();
                BakeSaleTable.Simulation.Reason r;
                if (kind == Recipe.DessertType.Undefined) continue;
                if (a.FamilyFunds < t.GetPriceForType(kind)) price = true;
                else if (!said.TryGetValue((int)kind, out r)) continue;
                else if (r == BakeSaleTable.Simulation.Reason.PriceTooHigh) price = true;
                else if (r == BakeSaleTable.Simulation.Reason.DemandTooLow) demand = true;
                else if (f.CookingProcess.FoodState == FoodCookState.Burnt) burnt = true;
                else if (f.IsSpoiled) spoiled = true;
            }
            return price ? BakeSaleTable.Simulation.Reason.PriceTooHigh : burnt ? BakeSaleTable.Simulation.Reason.Burnt : spoiled ? BakeSaleTable.Simulation.Reason.Spoiled
                : demand ? BakeSaleTable.Simulation.Reason.DemandTooLow : ea;
        }

        // ShouldBuy is shown as "too expensive".
        static BakeSaleTable.Simulation.Reason KwrShown(BakeSaleTable.Simulation.Reason r)
        {
            return r == BakeSaleTable.Simulation.Reason.DemandTooLow || r == BakeSaleTable.Simulation.Reason.Burnt || r == BakeSaleTable.Simulation.Reason.Spoiled ? r : BakeSaleTable.Simulation.Reason.PriceTooHigh;
        }

        public class KwrHook
        {
            public GameObject FindHook(ref BakeSaleTable.Simulation.Reason reason, Sim a)
            {
                Dictionary<int, BakeSaleTable.Simulation.Reason> said = new Dictionary<int, BakeSaleTable.Simulation.Reason>();
                GameObject r;
                sKwrSaid = said;
                try { r = FindOrig(ref reason, a); }
                finally { sKwrSaid = null; }
                if (r != null) return r;
                int[] c = PatchCounters();
                try
                {
                    BakeSaleTable.Simulation.Reason right = KwrTrue((BakeSaleTable)(object)this, a, said, reason);
                    if (KwrShown(right) == KwrShown(reason)) return r;
                    if (!ShortcutOn("bakereason")) { c[kKwr]++; return r; }
                    reason = right;
                    c[kKwr + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kKwr + 2]++; }
                return r;
            }
            public GameObject FindOrig(ref BakeSaleTable.Simulation.Reason reason, Sim a) { return null; }

            public static BakeSaleTable.Simulation.Reason PriceHook(Recipe.DessertType type, int price)
            {
                BakeSaleTable.Simulation.Reason r = PriceOrig(type, price);
                Dictionary<int, BakeSaleTable.Simulation.Reason> said = sKwrSaid;
                if (said != null) said[(int)type] = r;
                return r;
            }
            public static BakeSaleTable.Simulation.Reason PriceOrig(Recipe.DessertType type, int price) { return BakeSaleTable.Simulation.Reason.Unknown; }
        }

        // ---- mindmeldname ----------------------------------------------------------------------------------------------------
        // "A knows all of the traits of B": EA tests learner and learnee, but writes actor and target. In the second of its two calls these are the other way round.
        static Sim sKwmLearner;  // during one call
        static bool sKwmTurned;
        static bool sKwmWatch;                // for the check: notices and the last pair
        static int sKwmTold;
        static object sKwmFirst, sKwmSecond;

        // EA's three results for a Sim who knows all traits but is not the player's: nobody is told. The notice has no other effect.
        static bool KwmQuiet(Sim learner, Sim learnee, InformationLearnedAboutSim info)
        {
            List<AcademicDegreeNames> degrees = new List<AcademicDegreeNames>();
            if (learnee.DegreeManager != null)
                foreach (IDegreeEntry e in learnee.DegreeManager.GetCompletedDegreeEntries())
                    if (!info.KnowsDegree((AcademicDegreeNames)e.DegreeGuid)) degrees.Add((AcademicDegreeNames)e.DegreeGuid);
            bool home = learner.Household == learnee.Household;
            int pick = RandomUtil.GetInt(0, (home ? 1 : 0) + (degrees.Count > 0 ? 1 : 0));
            if (pick == 0) { PatchCounters()[kKwm + 1]++; return true; }
            if (pick == 1 && home) info.LearnInfoAboutHouseholdMember(learner.SimDescription, learnee.SimDescription, false);
            else info.LearnAboutDegree(RandomUtil.GetRandomObjectFromList(degrees));
            return true;
        }

        public class KwmHook
        {
            public bool LearnHook(Sim learner, Sim learnee)
            {
                Sim.MindMeld mm = (Sim.MindMeld)(object)this;
                Sim actor = mm.Actor, target = mm.Target;
                bool turn = false;
                InformationLearnedAboutSim info = null;
                try
                {
                    if (ShortcutOn("mindmeldname"))
                    {
                        info = Relationship.Get(learner, learnee, true).InformationAbout(learnee);
                        if (info.NumTraitsKnown() != learnee.TraitManager.Count) info = null;
                        turn = info != null && learner != actor;
                    }
                }
                catch (Exception) { PatchCounters()[kKwm + 2]++; info = null; turn = false; }
                if (info != null && !learner.IsSelectable) return KwmQuiet(learner, learnee, info);
                sKwmLearner = learner;
                sKwmTurned = turn;
                if (turn) { mm.Actor = learner; mm.Target = learnee; }
                try { return LearnOrig(learner, learnee); }
                finally
                {
                    if (turn) { mm.Actor = actor; mm.Target = target; }
                    sKwmLearner = null;
                    sKwmTurned = false;
                }
            }
            public bool LearnOrig(Sim learner, Sim learnee) { return false; }

            public static string TextHook(string name, params object[] parameters)
            {
                if (sKwmLearner != null && name == "AllTraitsKnown" && parameters != null && parameters.Length == 2)
                {
                    if (sKwmWatch) { sKwmTold++; sKwmFirst = parameters[0]; sKwmSecond = parameters[1]; }
                    if (sKwmTurned) PatchCounters()[kKwm + 1]++;
                    else if (parameters[0] != (object)sKwmLearner || !sKwmLearner.IsSelectable) PatchCounters()[kKwm]++;
                }
                return TextOrig(name, parameters);
            }
            public static string TextOrig(string name, params object[] parameters) { return null; }
        }
    }
}
