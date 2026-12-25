using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12400. SIMULATED: one command makes three Sims and a cake on an empty lot, sets the one state the switch is about,
    // calls EA's own method, reads the answer and takes everything away again. Nobody walks, nothing of the player's or the town's is touched.
    public static partial class Handlers
    {
        const BindingFlags kFwckAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FwckCallFn(Sim s);
        delegate void FwckWaitFn(StateMachineClient smc, InteractionInstance.LoopData loop);

        static void RegisterForceWeddingCake()
        {
            Dispatcher.Register("cakecutterfirst_force", delegate (Args a) { return FwckRun("cakecutterfirst", 119591); });
            Dispatcher.Register("cakeretry_force", delegate (Args a) { return FwckRun("cakeretry", 119594); });
            Dispatcher.Register("cakepartnerstays_force", delegate (Args a) { return FwckRun("cakepartnerstays", 119597); });
            Dispatcher.Register("cakeslicesafter_force", delegate (Args a) { return FwckRun("cakeslicesafter", 119600); });
        }

        static object FwckRun(string sw, int would)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119620) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Household home = null;
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.AllSimDescriptions.Count < 6) { home = h; break; }
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && new List<Sim>(l.GetSims()).Count == 0) { lot = l; break; }
            if (home == null || lot == null) throw new McpException("setup: no small family or no empty lot in town");
            List<SimDescription> made = new List<SimDescription>();
            WeddingCake cake = null;
            WeddingCeremony wedding = null;
            try
            {
                Sim[] s = new Sim[3];
                for (int i = 0; i < 3; i++)
                {
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, i == 1 ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                    if (d == null) throw new McpException("setup: the game made no Sim");
                    d.FirstName = "Cake" + i; d.LastName = "Test";
                    home.Add(d);
                    SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when the clean-up below fails
                    made.Add(d);
                    s[i] = d.Instantiate(lot.EntryPoint());
                    if (s[i] == null) throw new McpException("setup: a test Sim got no body");
                    s[i].Autonomy.IncrementAutonomyDisabled();
                    FwckField(typeof(GameObject), "mLotCurrent").SetValue(s[i], lot);
                }
                FieldInfo partner = FwckField(typeof(SimDescription), "mPartner");
                partner.SetValue(made[0], made[1]); partner.SetValue(made[1], made[0]);
                cake = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.WeddingCake", null) as WeddingCake;  // nobody sees it: any model will do
                if (cake == null) throw new McpException("setup: no wedding cake");
                cake.SetPosition(lot.EntryPoint()); cake.AddToWorld();
                FwckField(typeof(GameObject), "mLotCurrent").SetValue(cake, lot);
                for (int i = 0; i < 2; i++) s[i].BuffManager.AddElement(BuffNames.JustMarried, Origin.FromWedding);
                int[] was = (int[])c.Clone();
                bool bug;
                string what;
                switch (sw)
                {
                    case "cakecutterfirst": what = FwckFirst(s, cake, out bug); break;
                    case "cakeretry": wedding = FwckWedding(s, cake, lot); what = FwckRetry(s, cake, wedding, out bug); break;
                    case "cakepartnerstays": what = FwckStay(s, cake, out bug); break;
                    default: what = FwckSlice(s, cake, out bug); break;
                }
                int w = c[would] - was[would], f = c[would + 1] - was[would + 1], e = c[would + 2] - was[would + 2];
                bool on = ModOn(sw) == true;
                // cakecutterfirst counts "fixed" only after a real walk: here its proof is the partner's empty queue
                bool counted = on ? w == 0 && (f > 0 || sw == "cakecutterfirst") : w > 0 && f == 0;
                string verdict = e > 0 || !counted || bug == on ? "NOBUG" : on ? "FIXED" : "BROKEN";
                Dictionary<string, object> r = Util.Obj();
                r["line"] = sw + " force (switch " + (on ? "on" : "off") + "), SIMULATED: " + what + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
                return r;
            }
            finally
            {
                if (wedding != null && !wedding.SituationExited) wedding.Exit();
                if (cake != null && !cake.HasBeenDestroyed) cake.Destroy();
                foreach (SimDescription d in made)
                {
                    FwckField(typeof(SimDescription), "mPartner").SetValue(d, null);
                    SpawnedSims().Remove(d.SimDescriptionId);
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, true);
                }
            }
        }

        static FieldInfo FwckField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFwckAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static InteractionInstance FwckOrder(string type, WeddingCake cake, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)FwckField(typeof(WeddingCake).GetNestedType(type, kFwckAll), "Singleton").GetValue(null);
            return d.CreateInstance(cake, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // The Sim's current order, as the game keeps it, without starting it.
        static void FwckCurrent(Sim s, InteractionInstance order)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)FwckField(typeof(InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue);
            list.Clear();
            if (order != null) list.Add(order);
            FwckField(typeof(InteractionQueue), "mIsHeadInteractionActive").SetValue(s.InteractionQueue, order != null);
        }

        static int FwckCount(Sim s, string type)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.GetType().Name == type) n++;
            return n;
        }

        // The cutter's order has begun, she has not walked yet: is the partner called to the cake?
        static string FwckFirst(Sim[] s, WeddingCake cake, out bool bug)
        {
            FwckCurrent(s[0], FwckOrder("CutWeddingCake", cake, s[0]));
            try
            {
                ((FwckCallFn)Delegate.CreateDelegate(typeof(FwckCallFn), cake, typeof(WeddingCake).GetMethod("SetPreWeddingCakeSituation", kFwckAll)))(s[0]);  // bind-ok: EA's concrete method
                bug = FwckCount(s[1], "PartnerJoinInCake") > 0;
            }
            finally { FwckCurrent(s[0], null); FwckCurrent(s[1], null); FwckCurrent(s[2], null); }
            return "the partner is called to the cake before the cutter has a place there " + bug;
        }

        // The partner waited EA's time, the cutter is still at the cake; then the same after twice that time.
        static string FwckStay(Sim[] s, WeddingCake cake, out bool bug)
        {
            InteractionInstance join = FwckOrder("PartnerJoinInCake", cake, s[1]);
            FwckWaitFn wait = (FwckWaitFn)Delegate.CreateDelegate(typeof(FwckWaitFn), join, join.GetType().GetMethod("WaitForCutCakeDelegate", kFwckAll));  // bind-ok: EA's concrete method
            float time = (float)FwckField(typeof(WeddingCake), "kTimeToWaitForOthers").GetValue(null);
            bool ends;
            FwckCurrent(s[0], FwckOrder("CutWeddingCake", cake, s[0]));
            try
            {
                InteractionInstance.LoopData loop = new InteractionInstance.LoopData();
                loop.mLifeTime = time + 0.1f;
                s[1].ClearExitReasons();
                wait(null, loop);
                bug = s[1].HasExitReason(ExitReason.Finished);
                s[1].ClearExitReasons();
                loop.mLifeTime = 2f * time + 0.1f;
                wait(null, loop);
                ends = s[1].HasExitReason(ExitReason.Finished);
                s[1].ClearExitReasons();
            }
            finally { FwckCurrent(s[0], null); }
            if (!ends) throw new McpException("the partner's wait does not end after twice EA's time");
            return "the partner leaves before the cut " + bug + ", his wait ends after twice EA's time " + ends;
        }

        // The cutter stands at the cake, EA has marked it as served: may a guest take a slice?
        static string FwckSlice(Sim[] s, WeddingCake cake, out bool bug)
        {
            FwckField(typeof(WeddingCake), "mbIsServed").SetValue(cake, true);
            GreyedOutTooltipCallback tip = null;
            bool after;
            FwckCurrent(s[0], FwckOrder("CutWeddingCake", cake, s[0]));
            cake.AddToUseList(s[0]);
            try { bug = cake.ObjectSpecificTest(s[2], ref tip); }
            finally { cake.RemoveFromUseList(s[0]); FwckCurrent(s[0], null); }
            after = cake.ObjectSpecificTest(s[2], ref tip);
            if (!after) throw new McpException("nobody may take a slice after the cut either");
            return "a guest may take a slice before the cut " + bug + ", after it " + after;
        }

        static WeddingCeremony FwckWedding(Sim[] s, WeddingCake cake, Lot lot)
        {
            WeddingCeremony w = (WeddingCeremony)Activator.CreateInstance(typeof(WeddingCeremony), true);
            Type root = typeof(WeddingCeremony).BaseType;
            FwckField(root, "mLot").SetValue(w, lot);
            FieldInfo id = root.GetField("mLotId", kFwckAll);
            if (id != null) id.SetValue(w, lot.LotId);
            FwckField(typeof(WeddingCeremony), "RingGiver").SetValue(w, s[0].AssignRole(w));
            FwckField(typeof(WeddingCeremony), "RingReceiver").SetValue(w, s[1].AssignRole(w));
            FwckField(typeof(WeddingCeremony), "Audience").SetValue(w, new List<Sim>());
            w.WeddingCake = cake;
            return w;
        }

        // The cake step of a ceremony whose cutter found no way: is the cut ordered again, and does a second failure end it?
        static string FwckRetry(Sim[] s, WeddingCake cake, WeddingCeremony wedding, out bool bug)
        {
            WeddingCeremony.HaveWeddingCake step = new WeddingCeremony.HaveWeddingCake(wedding);
            FwckField(typeof(Situation), "mChild").SetValue(wedding, step);  // without EA's first order: this one stands for its failure
            Type mod = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { mod = a.GetType("Ts3Fixes.Fixes"); if (mod != null) break; }
            if (mod == null) throw new McpException("ts3fixes not loaded");
            WeakReference failed = (WeakReference)FwckField(mod, "sWckFailed").GetValue(null);
            Callback end = (Callback)Delegate.CreateDelegate(typeof(Callback), step, typeof(WeddingCeremony.HaveWeddingCake).GetMethod("EndOfCeremony", kFwckAll));  // bind-ok: EA's concrete method
            failed.Target = step;
            end(s[0], 0f);
            int again = FwckCount(s[0], "CutWeddingCake");
            bool over = wedding.SituationExited;
            bug = again == 0 && over;
            if (!over)
            {
                FwckCurrent(s[0], null);
                failed.Target = step;
                end(s[0], 0f);
            }
            failed.Target = null;
            int third = FwckCount(s[0], "CutWeddingCake");
            if (!wedding.SituationExited || third > 0) throw new McpException("the ceremony does not end after the second failure");
            return "the walk to the cake failed, the ceremony is over at once " + over + ", cuts ordered again " + again + ", over after a second failure True";
        }
    }
}
