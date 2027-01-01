using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of KeepWork.cs (docs/12675). "make" makes the test women one step earlier, "force" does everything else in one step, "clean" takes them away.
    //   prolevel        EA's own AcquireOccupation with the answer No (the question is answered here, no window). Forced: the jobs of a grown family Sim, put back.
    //   performerprops  EA's own job list for a magician made for this step; the window is answered here (first line picked), then No; then he really leaves.
    //                   "look", one step later: a singer of the town became a magician; what her old prop noted in the new job.
    //   bossquest       EA's search for "the boss", 40 times, with three women hired into politics at level 1, 5 and 9; then with one of them as the own boss.
    //   bakereason      EA's choice at a bought table with one chocolate plate. Forced: demand and prices.
    //   mindmeldname    EA's second half of a mind meld. Forced: what the Sims know of each other.
    public static partial class Fixes
    {
        delegate bool KwmLearn(Sim learner, Sim learnee);
        static readonly List<Sim> sKwSims = new List<Sim>();
        static readonly FieldInfo sKwJob = typeof(CareerManager).GetField("mJob", kInstAll), sKwRetired = typeof(CareerManager).GetField("mRetiredCareer", kInstAll),
            sKwKnown = typeof(InformationLearnedAboutSim).GetField("TraitsKnown", kInstAll);
        static int sKwAsked;
        static bool sKwWindow;
        static IOccupationEntry sKwPick;

        static bool KwNo() { sKwAsked++; return false; }

        // The job window, answered for the check only.
        public class KwWindowHook
        {
            public static IOccupationEntry ShowHook(bool isFemale, bool forActiveCareer)
            {
                IOccupationEntry pick = sKwPick;
                sKwPick = null;
                return pick != null ? pick : ShowOrig(isFemale, forActiveCareer);
            }
            public static IOccupationEntry ShowOrig(bool isFemale, bool forActiveCareer) { return null; }
        }

        static bool KwWoman(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) return false;
            sKwSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return true;
        }

        static string KwClean()
        {
            int bad = 0;
            foreach (Sim s in sKwSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sKwSims.Clear();
            sKwpNext = null; sKwpProp = null;
            sKwkSay = null; sKwPick = null; sKwmWatch = false; sKwmFirst = null; sKwmSecond = null;
            return "test Sims taken away, failed " + bad;
        }

        static Sim KwGrown(Sim me)
        {
            if (me.SimDescription.YoungAdultOrAbove) return me;
            foreach (Sim s in me.Household.Sims) if (s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable) return s;
            return null;
        }

        static XpBasedCareer KwJobOf(OccupationNames name, SimDescription d, int level)
        {
            Occupation o = CareerManager.GetStaticOccupation(name);
            XpBasedCareer x = o == null ? null : o.Clone() as XpBasedCareer;
            if (x == null) return null;
            x.OwnerDescription = d;
            sKwkLevel.SetValue(x, level);
            return x;
        }

        static void KwPutBack(Dictionary<OccupationNames, Occupation> quit, Dictionary<OccupationNames, Occupation> was)
        {
            quit.Clear();
            foreach (KeyValuePair<OccupationNames, Occupation> e in was) quit[e.Key] = e.Value;
        }

        // ---- prolevel --------------------------------------------------------------------------------------------------------

        static string KwkForce(Sim me)
        {
            Sim he = KwGrown(me);
            if (he == null || he.CareerManager == null) return "no grown family Sim; verdict: SETUP";
            CareerManager cm = he.CareerManager;
            XpBasedCareer old = KwJobOf(OccupationNames.Firefighter, he.SimDescription, 10), now = KwJobOf(OccupationNames.Stylist, he.SimDescription, 3);
            if (old == null || now == null) return "no firefighter or stylist in this game (Ambitions); verdict: SETUP";
            object job = sKwJob.GetValue(cm), retired = sKwRetired.GetValue(cm);
            Dictionary<OccupationNames, Occupation> was = new Dictionary<OccupationNames, Occupation>(cm.QuitCareers);
            string line;
            int a, b, p;
            bool stays;
            sKwAsked = 0;
            try
            {
                sKwkSay = KwNo;
                sKwJob.SetValue(cm, now);
                sKwRetired.SetValue(cm, null);
                cm.QuitCareers[OccupationNames.Firefighter] = old;
                AcquireOccupationParameters want = new AcquireOccupationParameters(OccupationNames.Firefighter, false, false);
                bool took = cm.AcquireOccupation(want);
                a = old.CareerLevel;
                took |= cm.AcquireOccupation(want);
                b = old.CareerLevel;
                stays = !took && cm.Occupation == now;
                sKwkLevel.SetValue(old, 10);
                sKwJob.SetValue(cm, null);
                sKwRetired.SetValue(cm, old);
                took = cm.AcquireOccupation(want);
                p = old.CareerLevel;
                stays &= !took && cm.Occupation == null;
            }
            finally
            {
                sKwkSay = null;
                sKwJob.SetValue(cm, job);
                sKwRetired.SetValue(cm, retired);
                KwPutBack(cm.QuitCareers, was);
            }
            line = "kept level 10; No to leaving the job: " + a + ", No again: " + b + ", No to losing the pension: " + p + "; questions " + sKwAsked + ", nothing else changed " + stays;
            // a Sim who takes it starts at half the level, as the game wants it
            Sim her = sKwSims[0];
            XpBasedCareer hers = KwJobOf(OccupationNames.GhostHunter, her.SimDescription, 10);  // a firefighter of the town gets random experience with the job
            if (hers == null) return line + "; no ghost hunter in this game; verdict: SETUP";
            her.CareerManager.QuitCareers[OccupationNames.GhostHunter] = hers;
            AcquireOccupationParameters yes = new AcquireOccupationParameters(OccupationNames.GhostHunter, false, false);
            yes.ForceAutomaticChange = true;
            bool got = her.CareerManager.AcquireOccupation(yes) && her.CareerManager.Occupation == hers;
            line += "; a Sim who takes the job " + got + " starts at " + hers.CareerLevel;
            return line + "; verdict: " + (sKwAsked != 3 || !stays || !got ? "SETUP" : hers.CareerLevel != 5 ? "WRONG" : a == 5 && b == 3 && p == 5 ? "BROKEN" : a == 10 && b == 10 && p == 10 ? "FIXED" : "WRONG");
        }

        // ---- performerprops --------------------------------------------------------------------------------------------------

        static int KwpCount(PerformanceCareer pc)
        {
            int n = 0;
            foreach (ObjectGuid id in (List<ObjectGuid>)sKwpProps.GetValue(pc))
            {
                GameObject o = GameObject.GetObject(id);
                if (o != null && !o.HasBeenDestroyed) n++;
            }
            return n;
        }

        static readonly FieldInfo sKwpNoted = typeof(PerformanceCareer).GetField("mDeletedPerformanceObjects", kInstAll);
        static string sKwpName;  // a prop of the magician
        static PerformanceCareer sKwpNext;
        static GameObject sKwpProp;
        static bool sKwpTaken;

        // From one performer's job to another in one step, as AcquireOccupation does it: LeaveJob, then the new job. What the prop notes is read one step later.
        static void KwpChange(Sim her)
        {
            sKwpNext = null; sKwpProp = null; sKwpTaken = false;
            PerformanceCareer old = KwJobOf(OccupationNames.SingerCareer, her.SimDescription, 5) as PerformanceCareer, next = KwJobOf(OccupationNames.MagicianCareer, her.SimDescription, 5) as PerformanceCareer;
            GenericPerformanceObject prop = string.IsNullOrEmpty(sKwpName) ? null : GlobalFunctions.CreateObjectOutOfWorld(sKwpName, ProductVersion.EP6) as GenericPerformanceObject;
            if (old == null || next == null || sKwpNoted == null || prop == null) return;
            List<ObjectGuid> has = new List<ObjectGuid>();
            has.Add(prop.ObjectId);
            sKwpProps.SetValue(old, has);
            sKwpProps.SetValue(next, new List<ObjectGuid>());
            sKwpNoted.SetValue(old, new List<string>());
            sKwpNoted.SetValue(next, new List<string>());
            prop.SimOwner = her.SimDescription;
            sKwpTaken = her.Inventory.TryToAddTemporary(prop) && prop.InInventory;
            sKwpProp = prop;
            sKwJob.SetValue(her.CareerManager, old);
            old.LeaveJob(false, Career.LeaveJobReason.kTransfered);
            sKwJob.SetValue(her.CareerManager, next);
            sKwpNext = next;
        }

        static string KwpLook()
        {
            if (sKwpNext == null) return "the change of jobs could not be made, prop name " + sKwpName + "; verdict: SETUP";
            CareerManager cm = sKwSims[0].CareerManager;
            bool gone = sKwpProp.HasBeenDestroyed, job = cm != null && cm.Occupation == sKwpNext;
            int noted = ((List<string>)sKwpNoted.GetValue(sKwpNext)).Count;
            if (job) sKwJob.SetValue(cm, null);
            sKwpNext = null; sKwpProp = null;
            return "a singer became a magician " + job + ", the prop was in the pockets " + sKwpTaken + " and is gone " + gone + "; the new job notes a prop of the old one " + (noted > 0)
                + "; verdict: " + (!job || !sKwpTaken || !gone ? "SETUP" : noted > 0 ? "BROKEN" : "FIXED");
        }

        static string KwpForce(Sim me)
        {
            Sim he = KwGrown(me);
            if (he == null || he.CareerManager == null) return "no grown family Sim; verdict: SETUP";
            if (sKwpSim.GetValue(CareerSelectionModel.Singleton) != null) return "a job window is open; verdict: SETUP";
            if (!sKwWindow) sKwWindow = Patch(typeof(CareerSelectionDialog), "Show", new Type[] { typeof(bool), typeof(bool) }, typeof(KwWindowHook), "ShowHook", "ShowOrig");
            if (!sKwWindow) return "the job window cannot be answered; verdict: SETUP";
            CareerManager cm = he.CareerManager;
            PerformanceCareer magic = KwJobOf(OccupationNames.MagicianCareer, he.SimDescription, 10) as PerformanceCareer;
            XpBasedCareer old = KwJobOf(OccupationNames.Stylist, he.SimDescription, 10);
            if (magic == null || old == null) return "no magician (Showtime) or stylist (Ambitions) in this game; verdict: SETUP";
            sKwpProps.SetValue(magic, new List<ObjectGuid>());
            object job = sKwJob.GetValue(cm), retired = sKwRetired.GetValue(cm);
            Dictionary<OccupationNames, Occupation> was = new Dictionary<OccupationNames, Occupation>(cm.QuitCareers);
            sKwAsked = 0;
            try
            {
                sKwJob.SetValue(cm, magic);
                sKwRetired.SetValue(cm, null);
                cm.QuitCareers[OccupationNames.Stylist] = old;
                magic.GiveAllCurrentCareerObjects(true);
                int before = KwpCount(magic);
                if (before == 0) return "the magician got no props; verdict: SETUP";
                sKwpName = null;
                foreach (ObjectGuid id in (List<ObjectGuid>)sKwpProps.GetValue(magic))
                {
                    GameObject g = GameObject.GetObject(id);
                    if (g != null && string.IsNullOrEmpty(sKwpName)) sKwpName = g.ObjectInstanceName;
                }
                KwpChange(sKwSims[0]);
                List<IOccupationEntry> offers = new List<IOccupationEntry>();
                offers.Add(CareerManager.GetStaticOccupation(OccupationNames.Stylist));
                sKwPick = offers[0];
                sKwkSay = KwNo;
                CareerSelectionModel.Singleton.ShowActiveCareerSelection(he, he.ObjectId, offers);
                sKwkSay = null;
                int after = KwpCount(magic);
                bool stays = cm.Occupation == magic;
                magic.LeaveJob(false, Career.LeaveJobReason.kTransfered);
                int left = KwpCount(magic);
                return "questions " + sKwAsked + ", still a magician " + stays + ", all props kept " + (after == before) + ", none left " + (after == 0) + "; after leaving the job for good none left " + (left == 0 && cm.Occupation == null)
                    + "; props " + before + "/" + after + "/" + left + "; verdict: " + (sKwAsked != 1 || !stays ? "SETUP" : left != 0 ? "WRONG" : after == 0 ? "BROKEN" : after == before ? "FIXED" : "WRONG");
            }
            finally
            {
                sKwkSay = null;
                sKwPick = null;
                sKwJob.SetValue(cm, null);
                try { magic.RemoveCareerItems(); }
                finally
                {
                    sKwJob.SetValue(cm, job);
                    sKwRetired.SetValue(cm, retired);
                    KwPutBack(cm.QuitCareers, was);
                }
            }
        }

        // ---- bossquest -------------------------------------------------------------------------------------------------------

        static bool KwbHire(Sim s, CareerLocation loc, int level)
        {
            AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
            p.ForceAutomaticChange = true;
            p.JumpStartJob = true;
            p.JumpStartLevel = loc.Career.CareerLevels["Base"][level];
            return s.CareerManager.AcquireOccupation(p) && s.Occupation != null && s.Occupation.CareerLevel == level;
        }

        static void KwbAsk(Sim sim, string word, Sim boss, out int top, out int own, out int other, out int levels)
        {
            int best = 0;
            top = 0; own = 0; other = 0;
            List<int> seen = new List<int>();
            foreach (SimDescription w in Career.FindClosestCareerLocation(sim, OccupationNames.Political).Workers)
                if (KwbFits(w, sim, null, LongTermRelationshipTypes.Undefined, null) && w.Occupation != null && w.Occupation.CareerLevel > best) best = w.Occupation.CareerLevel;
            for (int i = 0; i < 40; i++)
            {
                Sim r = OpportunityManager.FindSimInCareer(OccupationNames.Political, sim, null, LongTermRelationshipTypes.Undefined, null, word) as Sim;
                if (r == null || r.Occupation == null) { other++; continue; }
                if (r.Occupation.CareerLevel == best) top++;
                if (r == boss) own++;
                if (!seen.Contains(r.Occupation.CareerLevel)) seen.Add(r.Occupation.CareerLevel);
            }
            levels = seen.Count;
        }

        static string KwbForce(Sim me)
        {
            Sim he = KwGrown(me);
            CareerLocation loc = he == null ? null : Career.FindClosestCareerLocation(he, OccupationNames.Political);
            if (loc == null) return "no grown family Sim or no city hall with politics; verdict: SETUP";
            bool hired = KwbHire(sKwSims[0], loc, 1);
            hired &= KwbHire(sKwSims[1], loc, 5);
            hired &= KwbHire(sKwSims[2], loc, 9);
            if (!hired) return "women hired False; verdict: SETUP";
            CareerManager cm = he.CareerManager;
            object job = sKwJob.GetValue(cm);
            int top, own, none, levels, top2, own2, none2, levels2, top3, own3, none3, levels3;
            try
            {
                sKwJob.SetValue(cm, null);
                KwbAsk(he, null, null, out top3, out own3, out none3, out levels3);
                KwbAsk(he, "Boss", null, out top, out own, out none, out levels);
                Career mine = loc.Career.Clone() as Career;
                mine.OwnerDescription = he.SimDescription;
                mine.Boss = sKwSims[1].SimDescription;
                sKwJob.SetValue(cm, mine);
                KwbAsk(he, "Boss", sKwSims[1], out top2, out own2, out none2, out levels2);
            }
            finally { sKwJob.SetValue(cm, job); }
            bool right = top == 40, mineRight = own2 == 40, any = levels3 > 1 && top3 < 40 && none3 == 0;
            return "women hired True; any worker asked for: several levels " + any + "; the boss asked for: always the highest " + right + "; with an own boss: always the own " + mineRight
                + "; of 40: highest " + top + ", own " + own2 + ", nobody " + (none + none2) + "; verdict: " + (!any || none + none2 > 0 ? "SETUP" : right && mineRight ? "FIXED" : !right && !mineRight ? "BROKEN" : "WRONG");
        }

        // ---- bakereason ------------------------------------------------------------------------------------------------------

        static BakeSaleTable.Simulation.Reason KwrAsk(BakeSaleTable t, Sim a, out GameObject got)
        {
            BakeSaleTable.Simulation.Reason r = BakeSaleTable.Simulation.Reason.ShouldBuy;
            got = t.FindBestBakedGood(ref r, a);
            return r;
        }

        static string KwrForce(Sim me)
        {
            BakeSaleTable[] all = me.LotHome.GetObjects<BakeSaleTable>();
            if (all.Length == 0) return "no bake sale table at home; verdict: SETUP";
            BakeSaleTable t = all[all.Length - 1];
            int there = t.GetContainedObjectList<PreparedFood>(BakeSaleTable.kPlateContainmentSlots).Count;
            Recipe cake = null;
            foreach (Recipe r in Recipe.BakeSaleRecipes) if (r.GetDessertType() == Recipe.DessertType.Chocolate) { cake = r; break; }
            if (there > 0 || cake == null || me.FamilyFunds < 200) return "plates on the table " + there + ", chocolate recipe " + (cake != null) + ", money " + me.FamilyFunds + "; verdict: SETUP";
            Dictionary<Recipe.DessertType, BakeSaleTable.Simulation.Demand> demand = BakeSaleTable.Simulation.DemandTable,
                was = new Dictionary<Recipe.DessertType, BakeSaleTable.Simulation.Demand>(demand);
            int v = t.VanillaPrice, c = t.ChocolatePrice, o = t.OtherPrice;
            PlateChild plate = cake.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Great) as PlateChild;
            if (plate == null) return "no plate made of " + cake.Key + "; verdict: SETUP";
            try
            {
                bool set = plate.ParentToSlot(t, BakeSaleTable.kPlateContainmentSlots[0]);
                plate.AddToUseList(me);
                // the chocolate is asked for first, the vanilla last
                demand[Recipe.DessertType.Chocolate] = BakeSaleTable.Simulation.Demand.Ultra;
                demand[Recipe.DessertType.Other] = BakeSaleTable.Simulation.Demand.Medium;
                demand[Recipe.DessertType.Vanilla] = BakeSaleTable.Simulation.Demand.Low;
                List<Recipe.DessertType> order = BakeSaleTable.Simulation.GetTypesInOrderOfDemand();
                set &= order[0] == Recipe.DessertType.Chocolate && order[order.Count - 1] == Recipe.DessertType.Vanilla && t.GetContainedObjectList<PreparedFood>(BakeSaleTable.kPlateContainmentSlots).Count == 1;
                int high = BakeSaleTable.Simulation.kChocolateHighPricePoints[(int)BakeSaleTable.Simulation.Demand.Ultra];
                GameObject got1, got2, got3;
                t.OtherPrice = 0;
                t.VanillaPrice = 0;
                t.ChocolatePrice = high;  // the chance to buy is 0 here, and it is not "too expensive" yet
                BakeSaleTable.Simulation.Reason one = KwrAsk(t, me, out got1);
                t.VanillaPrice = BakeSaleTable.Simulation.kVanillaHighPricePoints[(int)BakeSaleTable.Simulation.Demand.Low];
                t.ChocolatePrice = high + 1;
                BakeSaleTable.Simulation.Reason two = KwrAsk(t, me, out got2);
                t.ChocolatePrice = 0;
                KwrAsk(t, me, out got3);
                bool ready = set && got1 == null && got2 == null && got3 == plate;
                return "one chocolate plate, ready " + ready + "; not wanted at this price: " + one + "; far too expensive: " + two + "; for nothing it is taken " + (got3 == plate) + "; verdict: "
                    + (!ready ? "SETUP" : one == BakeSaleTable.Simulation.Reason.DemandTooLow && two == BakeSaleTable.Simulation.Reason.PriceTooHigh ? "FIXED"
                    : one == BakeSaleTable.Simulation.Reason.ShouldBuy && two == BakeSaleTable.Simulation.Reason.DemandTooLow ? "BROKEN" : "WRONG");
            }
            finally
            {
                t.VanillaPrice = v; t.ChocolatePrice = c; t.OtherPrice = o;
                foreach (KeyValuePair<Recipe.DessertType, BakeSaleTable.Simulation.Demand> e in was) demand[e.Key] = e.Value;
                plate.RemoveFromUseList(me);
                plate.UnParent();
                plate.Destroy();
            }
        }

        // ---- mindmeldname ----------------------------------------------------------------------------------------------------

        static List<TraitNames> KwmSet(Sim a, Sim b, List<TraitNames> known)
        {
            InformationLearnedAboutSim info = Relationship.Get(a, b, true).InformationAbout(b);
            List<TraitNames> was = (List<TraitNames>)sKwKnown.GetValue(info);
            sKwKnown.SetValue(info, known);
            return was;
        }

        static List<TraitNames> KwmAll(Sim b)
        {
            List<TraitNames> l = new List<TraitNames>();
            foreach (Trait t in b.TraitManager.List) l.Add(t.Guid);
            return l;
        }

        // actor and target of the mind meld, and the half of it where learner learns about the other. Repeats until the game draws the traits.
        static string KwmAsk(Sim actor, Sim target, Sim learner, Sim learnee, out bool right, out bool wrong)
        {
            Sim.MindMeld mm = new Sim.MindMeld();
            mm.Actor = actor;
            mm.Target = target;
            KwmLearn learn = (KwmLearn)Bind(typeof(KwmLearn), mm, typeof(Sim.MindMeld).GetMethod("SimsLearnSomethingAboutEachOther", kInstAll));
            sKwmTold = 0;
            sKwmFirst = null;
            for (int i = 0; i < 60 && sKwmTold == 0; i++) learn(learner, learnee);
            right = sKwmTold > 0 && sKwmFirst == (object)learner && sKwmSecond == (object)learnee;
            wrong = sKwmTold > 0 && !right;
            return right ? "right names" : wrong ? "the names turned round" : "no notice";
        }

        static string KwmForce(Sim me)
        {
            Sim her = sKwSims[0], kin = null;
            foreach (Sim s in me.Household.Sims) if (s != me && s.SimDescription.IsHuman && s.IsSelectable) { kin = s; break; }
            if (kin == null || her.IsSelectable) return "second family Sim " + (kin != null) + ", the woman is an NPC " + !her.IsSelectable + "; verdict: SETUP";
            bool r1, w1, r2, w2, r3, w3;
            string a, b, c;
            List<TraitNames> w = null, x = null, y = null, z = null;
            try
            {
                sKwmWatch = true;
                w = KwmSet(me, her, KwmAll(her));
                x = KwmSet(her, me, KwmAll(me));
                y = KwmSet(kin, me, KwmAll(me));
                z = KwmSet(me, kin, new List<TraitNames>());  // a notice "me knows all of kin" would be false
                a = KwmAsk(me, her, me, her, out r1, out w1);
                b = KwmAsk(me, her, her, me, out r2, out w2);
                c = KwmAsk(me, kin, kin, me, out r3, out w3);
            }
            finally
            {
                sKwmWatch = false; sKwmFirst = null; sKwmSecond = null;
                if (w != null) KwmSet(me, her, w);
                if (x != null) KwmSet(her, me, x);
                if (y != null) KwmSet(kin, me, y);
                if (z != null) KwmSet(me, kin, z);
            }
            return "your Sim knows all of a townsperson: " + a + "; she knows all of your Sim: " + b + "; a second family Sim knows all of the first: " + c
                + "; verdict: " + (!r1 ? "SETUP" : w2 && w3 ? "BROKEN" : !r2 && !w2 && r3 ? "FIXED" : "WRONG");
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        // By hand: the generated map (CheckLiveMap.cs) has no line for a hook that two switches share, and takes a swap made under an "if" for optional.
        static string KwLive(int slot)
        {
            if (slot == kKwk) return EpLive(typeof(BSpAcquireHook), 2, "mLevel", sKwkLevel, null, "mXp", sKwkXp, null, "mOvermaxLevel", sKwkOver, null, "mPerformanceObjects", sKwpProps, null);
            if (slot == kKwp) return EpLive(typeof(PjmHook), 1, "mSim", sKwpSim, null, "mPerformanceObjects", sKwpProps, null, "mDeletedPerformanceObjects", sKwpNoted, null);
            return slot == kKwb ? EpLive(typeof(KwbHook), 1) : EpLive(slot == kKwr ? typeof(KwrHook) : typeof(KwmHook), 2);
        }

        static object KwCheck(string sw, string what, int slot, int sims)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = KwLive(slot);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += KwClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (sKwJob == null || sKwRetired == null || sKwKnown == null) line += "a field of the game is missing; verdict: SETUP";
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make")
                {
                    KwClean();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    bool ok = true;
                    for (int i = 0; i < sims; i++) ok &= KwWoman(me);
                    line += "test Sims ready " + ok + (ok ? "" : "; verdict: SETUP");
                }
                else if (sKwSims.Count < sims) line += "\"make\" comes first; verdict: SETUP";
                else if (sims > 0 && sKwSims[0].HasBeenDestroyed) line += "the test Sim is gone; verdict: SETUP";
                else if (what == "look" && slot == kKwp) line += KwpLook();
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else line += slot == kKwk ? KwkForce(me) : slot == kKwp ? KwpForce(me) : slot == kKwb ? KwbForce(me) : slot == kKwr ? KwrForce(me) : KwmForce(me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object ProLevelCheck(string what) { return KwCheck("prolevel", what, kKwk, 1); }
        public static object PerformerPropsCheck(string what) { return KwCheck("performerprops", what, kKwp, 1); }
        public static object BossQuestCheck(string what) { return KwCheck("bossquest", what, kKwb, 3); }
        public static object BakeReasonCheck(string what) { return KwCheck("bakereason", what, kKwr, 0); }
        public static object MindMeldNameCheck(string what) { return KwCheck("mindmeldname", what, kKwm, 1); }
    }
}
