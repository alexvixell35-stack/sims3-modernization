using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // mealcallbusy_force (repro mealcallbusy-force, docs/2810): the resort meal call (ResortManager.SendNPCsToFeed ->
    // ResortBuffetTable.PushSimToEat) queues DineHere at UserDirected with AddNext on an NPC that is talking with the
    // player's Sim, which drops the talk.
    //   {op: "setup"}   picks a resort buffet table in the world (a lot's own; serves "lunch" on it for the test when it is
    //                   empty: EA's DineHere test needs a served table) and a hungry human NPC (not resort staff, not in the
    //                   active household), puts the NPC next to the active Sim and queues an EA Chat from it to the active
    //                   Sim. Both get an empty queue first.
    //   {op: "ready"}   {ready: the NPC talks with a selectable Sim}, plus what both are doing; a chat that was dropped is
    //                   queued again. Poll it after setup (the talk needs the Chat to start on both Sims).
    //   {op: "trigger"} checks the NPC talks with a selectable Sim, then calls EA's table.PushSimToEat(npc) once (the call
    //                   SendNPCsToFeed makes) and looks for the DineHere it queued; a queued DineHere is taken out again.
    //   {op: "read"}    line "mealcallbusy force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = DineHere queued on the talking NPC (would up); FIXED = none queued (social skip up).
    //   {op: "undo"}    puts the table's food type back and drops a leftover test DineHere.
    public static partial class Handlers
    {
        static void RegisterForceMealCallBusy() { Dispatcher.Register("mealcallbusy_force", ForceMealCallBusy); }

        static ResortBuffetTable sMcfTable;
        static Sim sMcfNpc;
        static object sMcfOldFood;
        static bool sMcfBusy, sMcfQueued, sMcfTriggered;
        static int[] sMcfBase, sMcfAfter;
        const int kMcfWould = 30200, kMcfSocial = 30203, kMcfErr = 30204;

        static FieldInfo McfFoodField() { return typeof(ResortBuffetTable).GetField("mFoodType", BindingFlags.Instance | BindingFlags.NonPublic); }

        static int[] McfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool McfNpcOk(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.ChildOrAbove
                && !s.IsSelectable && s.Household != null && s.Household != Household.ActiveHousehold && !(s.Service is ResortWorker)
                && !(s.Service is ResortMaintenance) && s.Motives.HasMotive(CommodityKind.Hunger);
        }

        static bool McfTalksWithPlayer(Sim s)
        {
            Conversation c = s.Conversation;
            if (c != null && c.Members != null)
                foreach (Sim m in c.Members) if (m != null && m != s && m.IsSelectable) return true;
            SocialInteraction si = s.CurrentInteraction as SocialInteraction;
            Sim t = si == null ? null : si.Target as Sim;
            return si != null && ((si.Actor != null && si.Actor != s && si.Actor.IsSelectable) || (t != null && t != s && t.IsSelectable));
        }

        static InteractionInstance McfDine()
        {
            if (sMcfNpc == null || sMcfNpc.InteractionQueue == null) return null;
            foreach (InteractionInstance i in sMcfNpc.InteractionQueue.InteractionList)
                if (i != null && i.GetType().Name == "DineHere" && i.Target == sMcfTable) return i;
            return null;
        }

        static bool McfChat(Sim me)
        {
            return sMcfNpc.InteractionQueue.Add(new SocialInteractionA.Definition("Chat", new string[0], null, false)
                .CreateInstance(me, sMcfNpc, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        static string McfDoing(Sim s)
        {
            InteractionInstance h = s == null || s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
            return h == null ? "none" : h.GetType().Name;
        }

        static object ForceMealCallBusy(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { McfUndo(); return Util.Obj(); }
            if (op == "setup")
            {
                Sim me = Util.ActiveSim();
                if (me == null) throw new McpException("mealcallbusy_force: no active Sim");
                if (sMcfTable == null || sMcfTable.HasBeenDestroyed)
                {
                    sMcfTable = null;
                    foreach (ResortBuffetTable t in Sims3.Gameplay.Queries.GetObjects<ResortBuffetTable>())
                        if (t != null && t.InWorld) { sMcfTable = t; if (t.LotCurrent != null && t.LotCurrent.ResortManager != null) break; }
                }
                if (sMcfTable == null) throw new McpException("mealcallbusy_force: no resort buffet table in the world (needs Island Paradise and a resort lot with one)");
                FieldInfo f = McfFoodField();
                if (f == null) throw new McpException("mealcallbusy_force: ResortBuffetTable.mFoodType not found");
                if (!sMcfTable.IsServed) { if (sMcfOldFood == null) sMcfOldFood = f.GetValue(sMcfTable); f.SetValue(sMcfTable, ResortBuffetTable.FoodType.Lunch); }
                if (!McfNpcOk(sMcfNpc))
                {
                    sMcfNpc = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (McfNpcOk(s) && (sMcfNpc == null || s.LotCurrent == sMcfTable.LotCurrent)) { sMcfNpc = s; if (s.LotCurrent == sMcfTable.LotCurrent) break; }
                }
                if (sMcfNpc == null) throw new McpException("mealcallbusy_force: no hungry human NPC in the world");
                sMcfNpc.InteractionQueue.CancelAllInteractions();
                me.InteractionQueue.CancelAllInteractions();  // a busy active Sim never answers the chat
                Vector3 p = me.Position + me.ForwardVector * 1.5f;
                sMcfNpc.SetPosition(p);
                sMcfNpc.SetForward(me.Position - p);
                bool queued = McfChat(me);
                sMcfTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["table"] = sMcfTable.ObjectId.Value; r["table_lot"] = sMcfTable.LotCurrent == null ? "" : sMcfTable.LotCurrent.Name;
                r["npc"] = sMcfNpc.FullName; r["active"] = me.FullName; r["chat_queued"] = queued; r["served_for_test"] = sMcfOldFood != null;
                return r;
            }
            if (sMcfTable == null || sMcfNpc == null) throw new McpException("mealcallbusy_force: run op setup first");
            if (op == "ready")
            {
                Sim me = Util.ActiveSim();
                bool talks = McfTalksWithPlayer(sMcfNpc), again = false;
                if (!talks && sMcfNpc.InteractionQueue.IsInteractionQueueEmpty() && me != null) again = McfChat(me);
                Dictionary<string, object> q = Util.Obj();
                q["ready"] = talks; q["npc"] = sMcfNpc.FullName; q["npc_doing"] = McfDoing(sMcfNpc); q["active_doing"] = McfDoing(me); q["chat_again"] = again;
                return q;
            }
            if (op == "trigger")
            {
                sMcfBusy = McfTalksWithPlayer(sMcfNpc);
                if (!sMcfBusy) throw new McpException("mealcallbusy_force: " + sMcfNpc.FullName + " is not talking with a selectable Sim yet (poll op ready after setup)");
                InteractionInstance old = McfDine();
                if (old != null) sMcfNpc.InteractionQueue.RemoveInteractionByRef(old);
                sMcfBase = (int[])McfCounters().Clone();
                sMcfTable.PushSimToEat(sMcfNpc);  // EA's meal call for one Sim, as SendNPCsToFeed makes it
                sMcfAfter = (int[])McfCounters().Clone();
                InteractionInstance d = McfDine();
                sMcfQueued = d != null;
                if (d != null) sMcfNpc.InteractionQueue.RemoveInteractionByRef(d);  // the test does not send the Sim to eat
                sMcfTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["npc_was_talking"] = sMcfBusy; t["dine_queued"] = sMcfQueued;
                return t;
            }
            if (op != "read") throw new McpException("mealcallbusy_force: op setup|ready|trigger|read|undo");
            if (!sMcfTriggered) throw new McpException("mealcallbusy_force: run op trigger before read");
            int would = sMcfAfter[kMcfWould] - sMcfBase[kMcfWould], fix = sMcfAfter[kMcfSocial] - sMcfBase[kMcfSocial], err = sMcfAfter[kMcfErr] - sMcfBase[kMcfErr];
            bool? on = ModOn("mealcallbusy");
            string verdict = err > 0 ? "NOBUG" : sMcfQueued && would > 0 && fix == 0 ? "BROKEN" : !sMcfQueued && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "mealcallbusy force (switch " + (on == true ? "on" : "off") + "): meal call for " + sMcfNpc.FullName + " talking with the active Sim: DineHere queued "
                + sMcfQueued + "; would " + would + ", skipped (social) " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30200"] = would; res["social_30203"] = fix; res["errors_30204"] = err;
            return res;
        }

        static void McfUndo()
        {
            try
            {
                InteractionInstance d = McfDine();
                if (d != null) sMcfNpc.InteractionQueue.RemoveInteractionByRef(d);
                if (sMcfOldFood != null && sMcfTable != null && !sMcfTable.HasBeenDestroyed) McfFoodField().SetValue(sMcfTable, sMcfOldFood);
            }
            catch (Exception) { }
            sMcfOldFood = null;
            sMcfTriggered = false;
        }
    }
}
