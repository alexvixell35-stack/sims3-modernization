using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12256 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. Nobody is taken away and nobody dies: a service call, a death order and a visit made for the test are taken back in the same tick.
    public static partial class Handlers
    {
        static void RegisterForceFeedingCare()
        {
            Dispatcher.Register("socialwarnwho_force", delegate (Args a) { return FfedRun(a, 0); });
            Dispatcher.Register("teenschoolstarve_force", delegate (Args a) { return FfedRun(a, 1); });
            Dispatcher.Register("socialsecondlook_force", delegate (Args a) { return FfedRun(a, 2); });
        }

        static readonly string[] kFfedSwitch = { "socialwarnwho", "teenschoolstarve", "socialsecondlook" };
        static readonly int[] kFfedWould = { 115370, 115373, 115376 };
        const BindingFlags kFfedAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfedBase;
        static bool sFfedSet, sFfedBad;
        static string sFfedLine;
        static Sim sFfedOne, sFfedTwo, sFfedAdult;
        static readonly List<KeyValuePair<Sim, float[]>> sFfedOld = new List<KeyValuePair<Sim, float[]>>();
        static readonly CommodityKind[] kFfedNeeds = { CommodityKind.Hunger, CommodityKind.Social, CommodityKind.Temperature };
        static readonly List<SimDescription> sFfedMade = new List<SimDescription>();
        delegate void FfedVoidFn();
        delegate bool FfedLookFn(SocialWorkerChildAbuseSituation v, Household h);

        // A new member of an NPC household, beside this Sim; undo takes him away again.
        static Sim FfedMake(CASAgeGenderFlags age, Sim beside)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no Sim was made (setup failure, no verdict)");
            sFfedMade.Add(d);
            beside.Household.Add(d);
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(beside.Position);
            Vector3 pos, dir;
            if (!GlobalFunctions.FindGoodLocation(beside, at, out pos, out dir)) pos = beside.Position;
            Sim s = d.Instantiate(pos);
            if (s == null) throw new McpException("the new Sim did not come into the world (setup failure, no verdict)");
            return s;
        }

        // An NPC family at its lot with an adult and two who depend on him (children or pets). Missing children are made.
        static void FfedFamily()
        {
            Sim home = null;
            foreach (Household h in Household.GetHouseholdsLivingInWorld())
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null) continue;
                sFfedOne = sFfedTwo = sFfedAdult = null;
                foreach (Sim s in h.AllActors)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription.IsGhost) continue;
                    if (s.IsHuman && s.SimDescription.YoungAdultOrAbove) sFfedAdult = s;
                    else if (s.IsPet || s.SimDescription.ChildOrBelow) { if (sFfedOne == null) sFfedOne = s; else sFfedTwo = s; }
                }
                if (sFfedAdult != null && sFfedTwo != null) return;
                if (sFfedAdult != null && home == null && h.AllSimDescriptions.Count < 7) home = sFfedAdult;
            }
            if (home == null) throw new McpException("no NPC family with an adult in the world (setup failure, no verdict)");
            sFfedAdult = home; sFfedOne = sFfedTwo = null;
            foreach (Sim s in home.Household.AllActors) if (s != null && !s.HasBeenDestroyed && !s.SimDescription.IsGhost && (s.IsPet || s.SimDescription.ChildOrBelow)) sFfedOne = s;
            if (sFfedOne == null) sFfedOne = FfedMake(CASAgeGenderFlags.Child, home);
            sFfedTwo = FfedMake(CASAgeGenderFlags.Child, home);
        }

        // A teen on a lot; none in the town: one is made at an NPC home.
        static void FfedTeen()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (FfedPupil(s)) { sFfedOne = s; return; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.Household != null && !s.Household.IsSpecialHousehold && s.Household.AllSimDescriptions.Count < 7 && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.LotCurrent == s.LotHome)
                { sFfedOne = FfedMake(CASAgeGenderFlags.Teen, s); return; }
            throw new McpException("no teen, and no family at home to make one in (setup failure, no verdict)");
        }

        static bool FfedPupil(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s.SimDescription.Teen && s.CareerManager != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.LotCurrent.IsDivingLot
                && !s.SimDescription.IsVampire && !s.SimDescription.IsFrankenstein && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsNeverSelectable && s.Household != null && !s.Household.IsSpecialHousehold
                && s.Service == null && (s.Occupation == null || !s.Occupation.IsAtWork) && !(s.CurrentInteraction is Sims3.Gameplay.Interfaces.IPreventsDeath);
        }

        static void FfedKeep(Sim s)
        {
            float[] v = new float[kFfedNeeds.Length];
            for (int k = 0; k < v.Length; k++) v[k] = s.Motives.HasMotive(kFfedNeeds[k]) ? s.Motives.GetValue(kFfedNeeds[k]) : float.NaN;
            sFfedOld.Add(new KeyValuePair<Sim, float[]>(s, v));
        }

        static void FfedCalm(Sim s) { foreach (CommodityKind k in kFfedNeeds) if (s.Motives.HasMotive(k)) s.Motives.SetValue(k, 0f); }

        static object FfedRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfedSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfedUndo(); sFfedSet = true; if (part == 1) FfedTeen(); else FfedFamily(); return r; }
            if (op == "undo") { r["undone"] = sFfedSet; FfedUndo(); return r; }
            if (!sFfedSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115378) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFfedBase = (int[])c.Clone(); sFfedLine = null; sFfedBad = false;
                if (part == 0) FfedWarn(); else if (part == 1) FfedStarve(); else FfedLook();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfedBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfedWould[part];
            int would = c[ws] - sFfedBase[ws], fixd = c[ws + 1] - sFfedBase[ws + 1], err = c[ws + 2] - sFfedBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFfedBad ? "BROKEN" : fixd > 0 && would == 0 && !sFfedBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFfedLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // A warning about the first one, who is fed again; the second one gets hungry; then EA's check. EA warns the played household
        // only, so this family counts as played for the length of this call (nothing yields).
        static void FfedWarn()
        {
            Household h = sFfedAdult.Household;
            Type st = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse");
            Service svc = st.GetProperty("Instance", kFfedAll).GetValue(null, null) as Service;
            if (svc == null) throw new McpException("no social worker service in this world");
            if (svc.IsServiceRequested(h.LotHome) || svc.IsAnySimAssignedToLot(h.LotHome)) throw new McpException("a social worker is called there already");
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFfedAll), watch = typeof(Household).GetField("mbHouseholdUnderSocialServiceWatch", kFfedAll);
            FfedVoidFn check = (FfedVoidFn)Delegate.CreateDelegate(typeof(FfedVoidFn), h, typeof(Household).GetMethod("TriggerSocialWorkerForChildAbuse", kFfedAll));  // bind-ok: EA's concrete method
            object was = sel.GetValue(PlumbBob.Singleton);
            foreach (Sim s in h.AllActors) if (s != null && (s.IsPet || s.SimDescription.ChildOrBelow)) { FfedKeep(s); FfedCalm(s); }
            try
            {
                sel.SetValue(PlumbBob.Singleton, sFfedAdult);
                h.ResetSocialWorkerTrigger();
                sFfedOne.Motives.SetValue(CommodityKind.Hunger, -95f);
                h.SetSocialWorkerTrigger(sFfedOne, CommodityKind.Hunger);  // does nothing when the motive has warned already
                if (!(bool)watch.GetValue(h)) throw new McpException("EA gave no warning (setup failure, no verdict)");
                sFfedOne.Motives.SetValue(CommodityKind.Hunger, 50f);
                sFfedTwo.Motives.SetValue(CommodityKind.Hunger, -95f);
                check();
                sFfedBad = svc.IsServiceRequested(h.LotHome);
                sFfedLine = "one warned about and fed, another hungry: social worker called " + sFfedBad + ", new warning " + watch.GetValue(h);
            }
            finally
            {
                svc.ClearServiceForLot(h.LotHome);
                h.ResetSocialWorkerTrigger();
                FfedNeedsBack();
                sel.SetValue(PlumbBob.Singleton, was);
            }
        }

        // SIMULATED: EA's own MotiveDistress for a teen with the marks of a lesson, all set for the length of this call (nothing yields):
        // inside a building, a school of his own that is on, and his family counts as played (EA lets an NPC die only beside a played Sim).
        // A death order is taken out of the queue at once.
        static void FfedStarve()
        {
            if (!FfedPupil(sFfedOne)) FfedTeen();
            Sim s = sFfedOne;
            if (!FfedPupil(s)) throw new McpException("the made teen is not on a lot yet (setup failure, no verdict)");
            RabbitHole hole = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) { hole = h; break; }
            if (hole == null) throw new McpException("no building for the lesson in this town (setup failure, no verdict)");
            FieldInfo pose = typeof(Sim).GetField("mPosture", kFfedAll), school = typeof(Sims3.Gameplay.Careers.CareerManager).GetField("mSchool", kFfedAll),
                work = typeof(Sims3.Gameplay.Careers.Occupation).GetField("mIsAtWork", kFfedAll), sel = typeof(PlumbBob).GetField("mSelectedActor", kFfedAll);
            object wasPose = pose.GetValue(s), wasSchool = school.GetValue(s.CareerManager), wasSel = sel.GetValue(PlumbBob.Singleton);
            Sims3.Gameplay.Careers.SchoolHigh lessons = new Sims3.Gameplay.Careers.SchoolHigh();
            lessons.OwnerDescription = s.SimDescription;
            work.SetValue(lessons, true);
            try
            {
                pose.SetValue(s, new Sims3.Gameplay.ActorSystems.InRabbitHolePosture(s, hole));
                school.SetValue(s.CareerManager, lessons);
                sel.SetValue(PlumbBob.Singleton, s);
                if (!s.SimInRabbitHolePosture || s.School != lessons || !lessons.IsAtWork) throw new McpException("the marks of a lesson are not taken (setup failure, no verdict)");
                if (!s.CanBeKilled()) throw new McpException("EA lets this teen not die at all (setup failure, no verdict)");
                s.Motives.GetMotive(CommodityKind.Hunger).MotiveDistress(s, CommodityKind.Hunger);
                IList queue = (IList)typeof(Sims3.Gameplay.ActorSystems.InteractionQueue).GetField("mInteractionList", kFfedAll).GetValue(s.InteractionQueue);
                for (int k = queue.Count - 1; k >= 0; k--) if (queue[k] is Urnstone.KillSim) { queue.RemoveAt(k); sFfedBad = true; }
                if (sFfedBad) s.RemoveExitReason(ExitReason.HigherPriorityNext);
            }
            finally
            {
                sel.SetValue(PlumbBob.Singleton, wasSel);
                school.SetValue(s.CareerManager, wasSchool);
                pose.SetValue(s, wasPose);
            }
            sFfedLine = "a teen in school (marks set) at the end of his hunger: death ordered " + sFfedBad;
        }

        // A visit that is only a list: one dependent on it, fed while the worker was on his way. EA's taking is not started.
        static void FfedLook()
        {
            Type vt = typeof(SocialWorkerChildAbuseSituation);
            FfedLookFn look = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = fx == null ? null : fx.GetMethod("FedLookForTest");
                if (m != null) look = (FfedLookFn)Delegate.CreateDelegate(typeof(FfedLookFn), m);
            }
            if (look == null) throw new McpException("ts3fixes not loaded, or an older package");
            SocialWorkerChildAbuseSituation v = (SocialWorkerChildAbuseSituation)Activator.CreateInstance(vt, true);
            LoadSaveManager.ObjectGroupsPostLoad -= v.PostLoad;
            ((IList)typeof(Situation).GetField("sAllSituations", kFfedAll).GetValue(null)).Remove(v);
            bool pet = sFfedOne.IsPet;
            ((List<Sim>)vt.GetField(pet ? "mPetSims" : "mChildAndBelowSims", kFfedAll).GetValue(v)).Add(sFfedOne);
            List<Sim> collect = (List<Sim>)vt.GetField("mSimsToCollect", kFfedAll).GetValue(v);
            collect.Add(sFfedOne);
            vt.GetField(pet ? "mTakeHouseholdPets" : "mTakeHousholdKids", kFfedAll).SetValue(v, true);
            FfedKeep(sFfedOne);
            FfedCalm(sFfedOne);
            try { look(v, sFfedAdult.Household); }
            finally { FfedNeedsBack(); }
            sFfedBad = collect.Contains(sFfedOne);
            sFfedLine = "fed before the social worker arrives: still on the list " + sFfedBad;
        }

        static void FfedNeedsBack()
        {
            foreach (KeyValuePair<Sim, float[]> p in sFfedOld)
                for (int k = 0; k < kFfedNeeds.Length; k++) if (!p.Key.HasBeenDestroyed && !float.IsNaN(p.Value[k])) p.Key.Motives.SetValue(kFfedNeeds[k], p.Value[k]);
            sFfedOld.Clear();
        }

        static void FfedUndo()
        {
            FfedNeedsBack();
            foreach (SimDescription d in sFfedMade)
            {
                if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, false);
            }
            sFfedMade.Clear();
            sFfedOne = sFfedTwo = sFfedAdult = null;
            sFfedSet = false; sFfedBase = null; sFfedLine = null;
        }
    }
}
