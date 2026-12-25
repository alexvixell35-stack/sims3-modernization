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
        const BindingFlags kFwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FwkCallFn(Sim s);
        delegate void FwkWaitFn(StateMachineClient smc, InteractionInstance.LoopData loop);

        static void RegisterForceWeddingCake()
        {
            Dispatcher.Register("cakecutterfirst_force", delegate (Args a) { return FwkRun("cakecutterfirst", 119591); });
            Dispatcher.Register("cakeretry_force", delegate (Args a) { return FwkRun("cakeretry", 119594); });
            Dispatcher.Register("cakepartnerstays_force", delegate (Args a) { return FwkRun("cakepartnerstays", 119597); });
            Dispatcher.Register("cakeslicesafter_force", delegate (Args a) { return FwkRun("cakeslicesafter", 119600); });
        }

        static object FwkRun(string sw, int would)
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
                    FwkField(typeof(GameObject), "mLotCurrent").SetValue(s[i], lot);
                }
                FieldInfo partner = FwkField(typeof(SimDescription), "mPartner");
                partner.SetValue(made[0], made[1]); partner.SetValue(made[1], made[0]);
                cake = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.WeddingCake", null) as WeddingCake;  // nobody sees it: any model will do
                if (cake == null) throw new McpException("setup: no wedding cake");
                cake.SetPosition(lot.EntryPoint()); cake.AddToWorld();
                FwkField(typeof(GameObject), "mLotCurrent").SetValue(cake, lot);
                for (int i = 0; i < 2; i++) s[i].BuffManager.AddElement(BuffNames.JustMarried, Origin.FromWedding);
                int[] was = (int[])c.Clone();
                bool bug;
                string what;
                switch (sw)
                {
                    case "cakecutterfirst": what = FwkFirst(s, cake, out bug); break;
                    case "cakeretry": wedding = FwkWedding(s, cake, lot); what = FwkRetry(s, cake, wedding, out bug); break;
                    case "cakepartnerstays": what = FwkStay(s, cake, out bug); break;
                    default: what = FwkSlice(s, cake, out bug); break;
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
                    FwkField(typeof(SimDescription), "mPartner").SetValue(d, null);
                    SpawnedSims().Remove(d.SimDescriptionId);
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, true);
                }
            }
        }

        static FieldInfo FwkField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFwkAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static InteractionInstance FwkOrder(string type, WeddingCake cake, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)FwkField(typeof(WeddingCake).GetNestedType(type, kFwkAll), "Singleton").GetValue(null);
            return d.CreateInstance(cake, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // The Sim's current order, as the game keeps it, without starting it.
        static void FwkCurrent(Sim s, InteractionInstance order)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)FwkField(typeof(InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue);
            list.Clear();
            if (order != null) list.Add(order);
            FwkField(typeof(InteractionQueue), "mIsHeadInteractionActive").SetValue(s.InteractionQueue, order != null);
        }

        static int FwkCount(Sim s, string type)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.GetType().Name == type) n++;
            return n;
        }

        // The cutter's order has begun, she has not walked yet: is the partner called to the cake?
        static string FwkFirst(Sim[] s, WeddingCake cake, out bool bug)
        {
            FwkCurrent(s[0], FwkOrder("CutWeddingCake", cake, s[0]));
            try
            {
                ((FwkCallFn)Delegate.CreateDelegate(typeof(FwkCallFn), cake, typeof(WeddingCake).GetMethod("SetPreWeddingCakeSituation", kFwkAll)))(s[0]);  // bind-ok: EA's concrete method
                bug = FwkCount(s[1], "PartnerJoinInCake") > 0;
            }
            finally { FwkCurrent(s[0], null); FwkCurrent(s[1], null); FwkCurrent(s[2], null); }
            return "the partner is called to the cake before the cutter has a place there " + bug;
        }

        // The partner waited EA's time, the cutter is still at the cake; then the same after twice that time.
        static string FwkStay(Sim[] s, WeddingCake cake, out bool bug)
        {
            InteractionInstance join = FwkOrder("PartnerJoinInCake", cake, s[1]);
            FwkWaitFn wait = (FwkWaitFn)Delegate.CreateDelegate(typeof(FwkWaitFn), join, join.GetType().GetMethod("WaitForCutCakeDelegate", kFwkAll));  // bind-ok: EA's concrete method
            float time = (float)FwkField(typeof(WeddingCake), "kTimeToWaitForOthers").GetValue(null);
            bool ends;
            FwkCurrent(s[0], FwkOrder("CutWeddingCake", cake, s[0]));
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
            finally { FwkCurrent(s[0], null); }
            if (!ends) throw new McpException("the partner's wait does not end after twice EA's time");
            return "the partner leaves before the cut " + bug + ", his wait ends after twice EA's time " + ends;
        }

        // The cutter stands at the cake, EA has marked it as served: may a guest take a slice?
        static string FwkSlice(Sim[] s, WeddingCake cake, out bool bug)
        {
            FwkField(typeof(WeddingCake), "mbIsServed").SetValue(cake, true);
            GreyedOutTooltipCallback tip = null;
            bool after;
            FwkCurrent(s[0], FwkOrder("CutWeddingCake", cake, s[0]));
            cake.AddToUseList(s[0]);
            try { bug = cake.ObjectSpecificTest(s[2], ref tip); }
            finally { cake.RemoveFromUseList(s[0]); FwkCurrent(s[0], null); }
            after = cake.ObjectSpecificTest(s[2], ref tip);
            if (!after) throw new McpException("nobody may take a slice after the cut either");
            return "a guest may take a slice before the cut " + bug + ", after it " + after;
        }

        static WeddingCeremony FwkWedding(Sim[] s, WeddingCake cake, Lot lot)
        {
            WeddingCeremony w = (WeddingCeremony)Activator.CreateInstance(typeof(WeddingCeremony), true);
            Type root = typeof(WeddingCeremony).BaseType;
            FwkField(root, "mLot").SetValue(w, lot);
            FieldInfo id = root.GetField("mLotId", kFwkAll);
            if (id != null) id.SetValue(w, lot.LotId);
            FwkField(typeof(WeddingCeremony), "RingGiver").SetValue(w, s[0].AssignRole(w));
            FwkField(typeof(WeddingCeremony), "RingReceiver").SetValue(w, s[1].AssignRole(w));
            FwkField(typeof(WeddingCeremony), "Audience").SetValue(w, new List<Sim>());
            w.WeddingCake = cake;
            return w;
        }

        // The cake step of a ceremony whose cutter found no way: is the cut ordered again, and does a second failure end it?
        static string FwkRetry(Sim[] s, WeddingCake cake, WeddingCeremony wedding, out bool bug)
        {
            WeddingCeremony.HaveWeddingCake step = new WeddingCeremony.HaveWeddingCake(wedding);
            FwkField(typeof(Situation), "mChild").SetValue(wedding, step);  // without EA's first order: this one stands for its failure
            Type mod = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { mod = a.GetType("Ts3Fixes.Fixes"); if (mod != null) break; }
            if (mod == null) throw new McpException("ts3fixes not loaded");
            WeakReference failed = (WeakReference)FwkField(mod, "sWckFailed").GetValue(null);
            Callback end = (Callback)Delegate.CreateDelegate(typeof(Callback), step, typeof(WeddingCeremony.HaveWeddingCake).GetMethod("EndOfCeremony", kFwkAll));  // bind-ok: EA's concrete method
            failed.Target = step;
            end(s[0], 0f);
            int again = FwkCount(s[0], "CutWeddingCake");
            bool over = wedding.SituationExited;
            bug = again == 0 && over;
            if (!over)
            {
                FwkCurrent(s[0], null);
                failed.Target = step;
                end(s[0], 0f);
            }
            failed.Target = null;
            int third = FwkCount(s[0], "CutWeddingCake");
            if (!wedding.SituationExited || third > 0) throw new McpException("the ceremony does not end after the second failure");
            return "the walk to the cake failed, the ceremony is over at once " + over + ", cuts ordered again " + again + ", over after a second failure True";
        }
    }
}
