using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;

namespace Ts3Agent
{
    // Forced repros for docs/12297 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // setup runs once: both arms use the same Sim, opportunity and items. trigger does the whole action at once and puts back what it changed,
    // so no game time passes inside it.
    public static partial class Handlers
    {
        static void RegisterForceOppItems()
        {
            Dispatcher.Register("oppphotocount_force", delegate (Args a) { return FoiRun(a, 0); });
            Dispatcher.Register("oppstaylateagain_force", delegate (Args a) { return FoiRun(a, 1); });
            Dispatcher.Register("oppdoubleall_force", delegate (Args a) { return FoiRun(a, 2); });
            Dispatcher.Register("oppcheapest_force", delegate (Args a) { return FoiRun(a, 3); });
        }

        static readonly string[] kFoiSwitch = { "oppphotocount", "oppstaylateagain", "oppdoubleall", "oppcheapest" };
        const int kFoiSlot = 116423;
        const BindingFlags kFoiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFoiBase;
        static int sFoiPart = -1;
        static Sim sFoiSim;
        static Opportunity sFoiOpp;
        static readonly List<GameObject> sFoiItems = new List<GameObject>();
        static bool sFoiJob, sFoiTrait, sFoiSkill, sFoiBug;
        static string sFoiDetail;

        static object FoiRun(Args a, int part)
        {
            RequireLive();
            string sw = kFoiSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FoiUndo();
                sFoiPart = part;
                try { FoiSetup(part, r); }
                catch (Exception) { FoiUndo(); throw; }
                return r;
            }
            if (op == "undo") { r["undone"] = sFoiPart == part; FoiUndo(); return r; }
            if (sFoiPart != part) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFoiSlot + 11) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFoiBase = (int[])c.Clone(); sFoiBug = false; sFoiDetail = null;
                switch (part) { case 0: FoiPhoto(); break; case 1: FoiStay(); break; case 2: FoiDouble(); break; default: FoiCheap(); break; }
                r["detail"] = sFoiDetail;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFoiBase == null || sFoiDetail == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFoiSlot + 3 * part;
            int would = c[ws] - sFoiBase[ws], fixd = c[ws + 1] - sFoiBase[ws + 1], err = c[ws + 2] - sFoiBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFoiBug ? "BROKEN" : fixd > 0 && would == 0 && !sFoiBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFoiDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static Dictionary<ulong, Opportunity> FoiAll()
        {
            return (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("sDictionary", kFoiAll).GetValue(null);
        }

        static Opportunity.OpportunitySharedData.RequiredItem FoiNeed(Opportunity o)
        {
            return o.SharedData == null || o.SharedData.mRequiredItems == null || o.SharedData.mRequiredItems.Count != 1 ? null : o.SharedData.mRequiredItems[0];
        }

        static GameObject FoiKeep(object made, string what)
        {
            GameObject g = made as GameObject;
            if (g == null || g is FailureObject) { if (g != null) g.Destroy(); throw new McpException("setup: the game could not make " + what); }
            sFoiItems.Add(g);
            return g;
        }

        // A played Sim's bag takes it for good; TryToAdd destroys the thing for a Sim nobody plays, so look that it is there.
        static void FoiPut(Inventory to, GameObject g)
        {
            if (to == null || !to.TryToAddTemporary(g) || !to.Contains(g)) throw new McpException("setup: the item did not go into the inventory");
        }

        static void FoiSetup(int part, Dictionary<string, object> r)
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null || me.Household == null) throw new McpException("setup: no played Sim with a home");
            sFoiSim = me;
            if (part == 0)
            {
                foreach (Opportunity o in FoiAll().Values)
                    if (sFoiOpp == null && FoiNeed(o) != null && o.DestinationInventoryType == Opportunity.OpportunitySharedData.DestinationInventoryType.CameraInventory) sFoiOpp = o;
                if (sFoiOpp == null) throw new McpException("setup: no photo opportunity in this game (needs World Adventures)");
                if (me.Inventory.FindAll<ICamera>(false, Inventory.ObjectHasInventory).Count > 0) r["note"] = "the Sim already has a camera or phone";
                GameObject camera = FoiKeep(GlobalFunctions.CreateObjectOutOfWorld("CameraMedium", ProductVersion.EP1, null, null), "a camera");
                GameObject phone = FoiKeep(GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null), "a smartphone");
                FoiPut(me.Inventory, camera); FoiPut(me.Inventory, phone);
                FoiPut(camera.Inventory, FoiKeep(GlobalFunctions.CreateObjectOutOfWorld("PhotographFrameB", ProductVersion.BaseGame, null, null), "a photo"));
                FoiPut(phone.Inventory, FoiKeep(GlobalFunctions.CreateObjectOutOfWorld("PhotographFrameB", ProductVersion.BaseGame, null, null), "a photo"));
            }
            else if (part == 1)
            {
                foreach (Opportunity o in FoiAll().Values) if (sFoiOpp == null && o is IStayLateOpportunity) sFoiOpp = o;
                if (sFoiOpp == null) throw new McpException("setup: no stay-late opportunity in this game");
                sFoiSim = null;
                foreach (Sim s in me.Household.Sims) if (sFoiSim == null && FoiWork(s) != null) sFoiSim = s;
                if (sFoiSim == null)
                {
                    foreach (Sim s in me.Household.Sims) if (sFoiSim == null && s.Occupation == null && s.SimDescription.YoungAdultOrAdult && s.IsHuman) sFoiSim = s;
                    if (sFoiSim == null) throw new McpException("setup: no adult without a job and nobody with a shift in a rabbit hole");
                    foreach (Occupation occ in CareerManager.OccupationList)
                    {
                        Career job = occ as Career;
                        CareerLocation loc = job == null || job is School ? null : Career.FindClosestCareerLocation(sFoiSim, job.Guid);
                        if (loc == null) continue;
                        AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                        p.CharacterImportRequest = false;
                        if (!sFoiSim.AcquireOccupation(p)) continue;
                        sFoiJob = true;
                        if (FoiWork(sFoiSim) != null) break;
                        sFoiSim.Occupation.LeaveJob(Career.LeaveJobReason.kQuit);
                        sFoiJob = false;
                    }
                    if (!sFoiJob) throw new McpException("setup: no job with a shift and overtime in this world");
                }
                Career c = sFoiSim.OccupationAsCareer;
                int want = ((int)c.CurLevel.FinishTime() + 22) % 24, n = 0;  // two hours before the end of the shift
                while (SimClock.Hours24 != want && n++ < 24) SimClock.AddOneHour();
                r["job"] = c.Guid.ToString(); r["hour"] = SimClock.Hours24; r["ends"] = c.CurLevel.FinishTime(); r["overtime"] = c.OvertimeHours;
            }
            else if (part == 2)
            {
                sFoiSim = null;
                foreach (Sim s in me.Household.Sims)
                    if (sFoiSim == null && s.IsHuman && s.SimDescription.TeenOrAbove && !s.TraitManager.HasElement(TraitNames.Opportunistic) && s.SkillManager.GetSkill<RockBand>(SkillNames.RockBand) == null && s.Motives.HasMotive(CommodityKind.Fun)) sFoiSim = s;
                if (sFoiSim == null) throw new McpException("setup: needs a Sim without the Opportunistic reward and without the band skill");
                foreach (Opportunity o in FoiAll().Values) if (sFoiOpp == null && !o.IsCareer && o.SharedData != null && FoiNeed(o) == null) sFoiOpp = o;
                if (sFoiOpp == null) throw new McpException("setup: no opportunity");
                sFoiSim.SkillManager.AddElement(SkillNames.RockBand);
                RockBand band = sFoiSim.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
                if (band == null) throw new McpException("setup: no band skill (needs Late Night)");
                sFoiSkill = true;
                RockBandInfo info = new RockBandInfo();
                info.AddBandMember(sFoiSim.SimDescription.SimDescriptionId);
                typeof(RockBand).GetField("mBandInfo", kFoiAll).SetValue(band, info);
                typeof(RockBand).GetField("mBandGigsStats", kFoiAll).SetValue(band, null);  // no name for the statistics
            }
            else
            {
                FishType type = FishType.None;
                foreach (Opportunity o in FoiAll().Values)
                {
                    Opportunity.OpportunitySharedData.RequiredItem q = FoiNeed(o);
                    if (sFoiOpp != null || q == null || q.mTargetInteractionItemRequiredType != OpportunityTargetInteractionItemTypes.Fish || q.mInventorySortFn != null || FoiVariable(o) || q.mTargetInteractionItemData == null) continue;
                    try { type = (FishType)Enum.Parse(typeof(FishType), q.mTargetInteractionItemData.Split(',')[0].Trim(), true); }
                    catch (ArgumentException) { continue; }
                    sFoiOpp = o;
                }
                if (sFoiOpp == null) throw new McpException("setup: no opportunity that asks for one kind of fish without a sort order (needs University Life or Into the Future)");
                if (me.Inventory.FindAll<Fish>(false).Count > 0) throw new McpException("setup: the Sim already has fish");
                FieldInfo weight = typeof(Fish).GetField("mWeight", kFoiAll);
                for (int i = 0; i < 2; i++)
                {
                    Fish f = FoiKeep(Fish.CreateFishOfRandomWeight(type, me.SimDescription), "a fish") as Fish;
                    if (i == 1) weight.SetValue(f, ((Fish)sFoiItems[0]).Weight * 3f);
                }
                if (sFoiItems[1].Value <= sFoiItems[0].Value) throw new McpException("setup: both fish have the same value");
                // the dear one has to come first in the bag, or EA takes the cheap one by luck
                FoiPut(me.Inventory, sFoiItems[1]); FoiPut(me.Inventory, sFoiItems[0]);
                if (!object.ReferenceEquals(me.Inventory.FindAll<Fish>(false)[0], sFoiItems[1])) { me.Inventory.RemoveByForce(sFoiItems[1]); FoiPut(me.Inventory, sFoiItems[1]); }
                if (!object.ReferenceEquals(me.Inventory.FindAll<Fish>(false)[0], sFoiItems[1])) throw new McpException("setup: the cheap fish always comes first in this bag: no verdict possible");
            }
            r["opportunity"] = sFoiOpp.Guid.ToString();
        }

        static bool FoiVariable(Opportunity o)
        {
            foreach (ArrayList l in new ArrayList[] { o.SharedData.mWinRewardsList, o.SharedData.mLossRewardsList })
                if (l != null) foreach (object x in l) { RewardInfo i = x as RewardInfo; if (i != null && i.mVariableDelegate != null) return true; }
            return false;
        }

        static Opportunity FoiClone(Opportunity of)
        {
            Opportunity o = of.Clone();
            o.Actor = sFoiSim;
            o.SetDestinationInventory();
            return o;
        }

        static void FoiForget(Opportunity o)
        {
            if (o != null) typeof(Opportunity).GetMethod("RemoveInventoryEventCallbacks", kFoiAll).Invoke(o, null);
        }

        delegate bool FoiAsk();

        // Two photos wanted, one in the camera and one in the phone. Asks twice, then takes the photo out of the phone and asks again.
        static void FoiPhoto()
        {
            Opportunity.OpportunitySharedData.RequiredItem q = FoiNeed(sFoiOpp);
            ItemTestFunction test = q.mTargetInteractionItemTestFn;
            int need = q.mTargetInteractionNumberItemsRequired, had = q.mNumItemsCollected;
            Inventory phone = sFoiItems[1].Inventory;
            GameObject photo = sFoiItems[3];
            Opportunity o = null;
            try
            {
                q.mTargetInteractionItemTestFn = null; q.mTargetInteractionNumberItemsRequired = 2; q.mNumItemsCollected = 0;  // any photo will do
                o = FoiClone(sFoiOpp);
                FoiAsk ask = (FoiAsk)Delegate.CreateDelegate(typeof(FoiAsk), o, typeof(Opportunity).GetMethod("HasRequiredTurnInItemsInInventory", kFoiAll, null, Type.EmptyTypes, null)); // bind-ok
                bool first = ask(), second = ask();
                phone.RemoveByForce(photo);
                bool gone = ask();
                sFoiBug = first && !second;
                sFoiDetail = "two photos wanted, one in the camera, one in the phone: first check " + first + ", second check " + second + "; one photo taken away: " + gone;
                if (!first || gone) throw new McpException("no verdict: " + sFoiDetail);
            }
            finally
            {
                FoiForget(o);
                q.mTargetInteractionItemTestFn = test; q.mTargetInteractionNumberItemsRequired = need; q.mNumItemsCollected = had;
                if (!phone.Contains(photo)) FoiPut(phone, photo);
            }
        }

        static WorkInRabbitHole FoiWork(Sim s)
        {
            Career c = s.OccupationAsCareer;
            if (c == null || c.CurLevel == null || c.CareerLoc == null || c.OvertimeHours <= 0f || c.IsSpecialWorkTime) return null;
            WorkInRabbitHole w = c.CreateWorkInteractionInstance() as WorkInRabbitHole;
            return w == null || w.GetType() != typeof(WorkInRabbitHole) ? null : w;
        }

        // A new shift (made as the game makes it, never queued) reaches the door; which end does it have?
        static float FoiShift(out bool late)
        {
            WorkInRabbitHole w = FoiWork(sFoiSim);
            if (w == null) throw new McpException("no shift");
            FoiAsk enter = (FoiAsk)Delegate.CreateDelegate(typeof(FoiAsk), w, typeof(WorkInRabbitHole).GetMethod("BeforeEnteringRabbitHole", kFoiAll, null, Type.EmptyTypes, null)); // bind-ok
            enter();
            TimeOfDayStage t = w.ActiveStage as TimeOfDayStage;
            late = t != null && t.GetType() == typeof(TimeOfDayStage);  // EA's normal stage is a class of its own
            return t == null ? sFoiSim.OccupationAsCareer.CurLevel.FinishTime() : t.TimeOfCompletion;
        }

        static void FoiStay()
        {
            Dictionary<ulong, Opportunity> has = (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("mValues", kFoiAll).GetValue(sFoiSim.OpportunityManager);
            Dictionary<ulong, Opportunity> before = new Dictionary<ulong, Opportunity>(has);
            bool open, closed;
            float end, plain;
            try
            {
                has.Clear();
                Opportunity o = sFoiOpp.Clone();
                o.Actor = sFoiSim;
                has[(ulong)o.OpportunityCategory] = o;
                end = FoiShift(out open);
                has.Clear();
                plain = FoiShift(out closed);  // done or cancelled: a normal shift
            }
            finally
            {
                has.Clear();
                foreach (KeyValuePair<ulong, Opportunity> k in before) has[k.Key] = k.Value;
            }
            sFoiBug = !open;
            sFoiDetail = "a new shift with the stay-late opportunity still open ends at " + end + (open ? " (overtime)" : " (normal end)") + "; without it at " + plain;
            if (closed) throw new McpException("the shift without the opportunity is longer too: " + sFoiDetail);
        }

        static void FoiGive(out int money, out float motive)
        {
            RewardInfo gig = new RewardInfo(), add = new RewardInfo();
            gig.mType = RewardType.RockBandGigPay; gig.mData = "100,100,100,100";
            add.mType = RewardType.AddToCommodity; add.mGuid = (ulong)CommodityKind.Fun; add.mAmount = 20;
            ArrayList list = new ArrayList(); list.Add(gig); list.Add(add);
            float fun = sFoiSim.Motives.GetValue(CommodityKind.Fun);
            int funds = sFoiSim.Household.FamilyFunds;
            string text = string.Empty;
            try
            {
                sFoiSim.Motives.SetValue(CommodityKind.Fun, -50f);
                float at = sFoiSim.Motives.GetValue(CommodityKind.Fun);
                RewardsManager.GiveRewards(list, sFoiSim, null, null, sFoiOpp, Origin.FromCompletingOpportunity, ref text);
                money = sFoiSim.Household.FamilyFunds - funds;
                motive = sFoiSim.Motives.GetValue(CommodityKind.Fun) - at;
                if (gig.mData != "100,100,100,100" || add.mAmount != 20) throw new McpException("the reward list itself was changed");
            }
            finally
            {
                sFoiSim.Motives.SetValue(CommodityKind.Fun, fun);
                sFoiSim.Household.SetFamilyFunds(funds);
            }
        }

        // The same two rewards without and with the Opportunistic reward.
        static void FoiDouble()
        {
            int pay, paid, f = TraitTuning.OpportunisticRewardMultiplier;
            float up, raised;
            FoiGive(out pay, out up);
            sFoiSim.TraitManager.AddElement(TraitNames.Opportunistic);
            if (!sFoiSim.TraitManager.HasElement(TraitNames.Opportunistic)) throw new McpException("the Sim did not get the Opportunistic reward");
            sFoiTrait = true;
            try { FoiGive(out paid, out raised); }
            finally { sFoiSim.TraitManager.RemoveElement(TraitNames.Opportunistic); sFoiTrait = false; }
            bool both = paid == pay * f && Math.Abs(raised - up * f) < 1f, none = paid == pay && Math.Abs(raised - up) < 1f;
            sFoiBug = !both;
            sFoiDetail = "gig pay " + pay + " and motive " + up + "; with the Opportunistic reward (times " + f + ") " + paid + " and " + raised;
            if (pay <= 0 || up <= 0f || (!both && !none)) throw new McpException("no verdict: " + sFoiDetail);
        }

        static GameObject FoiTaken()
        {
            Opportunity o = null;
            try
            {
                o = FoiClone(sFoiOpp);
                List<IGameObject> l = o.RemoveTurnInObjectsFromInventory();  // only names them, the caller destroys them
                if (l.Count != 1) throw new McpException("one fish wanted, the game took " + l.Count);
                return l[0] as GameObject;
            }
            finally { FoiForget(o); }
        }

        // One fish wanted, a dear one and a cheap one in the bag. Then the cheap one is in use: it has to be left alone.
        static void FoiCheap()
        {
            Opportunity.OpportunitySharedData.RequiredItem q = FoiNeed(sFoiOpp);
            int need = q.mTargetInteractionNumberItemsRequired;
            GameObject cheap = sFoiItems[0], dear = sFoiItems[1], got, busy;
            try
            {
                q.mTargetInteractionNumberItemsRequired = 1;
                got = FoiTaken();
                if (!sFoiSim.Inventory.SetInUse(cheap)) throw new McpException("the cheap fish could not be set in use");
                try { busy = FoiTaken(); }
                finally { sFoiSim.Inventory.SetNotInUse(cheap); }
            }
            finally { q.mTargetInteractionNumberItemsRequired = need; }
            sFoiBug = object.ReferenceEquals(got, dear);
            sFoiDetail = "a fish of value " + dear.Value + " and one of " + cheap.Value + ": the game takes the one of " + got.Value + "; cheap one in use: " + busy.Value;
            if (!object.ReferenceEquals(busy, dear)) throw new McpException("a fish in use was taken: " + sFoiDetail);
        }

        static void FoiUndo()
        {
            Sim s = sFoiSim;
            for (int i = sFoiItems.Count - 1; i >= 0; i--) if (!sFoiItems[i].HasBeenDestroyed) sFoiItems[i].Destroy();
            sFoiItems.Clear();
            if (s != null && !s.HasBeenDestroyed)
            {
                if (sFoiTrait) s.TraitManager.RemoveElement(TraitNames.Opportunistic);
                if (sFoiSkill) s.SkillManager.RemoveElement(SkillNames.RockBand);
                if (sFoiJob && s.Occupation != null) s.Occupation.LeaveJob(Career.LeaveJobReason.kQuit);
            }
            sFoiTrait = sFoiSkill = sFoiJob = false;
            sFoiSim = null; sFoiOpp = null; sFoiBase = null; sFoiDetail = null; sFoiPart = -1;
        }
    }
}
