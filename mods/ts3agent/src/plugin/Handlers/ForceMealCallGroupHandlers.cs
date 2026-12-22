using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // mealcallgroup_force (repro mealcallgroup-force, docs/5700): a group meal Call To Meal whose cook the player does not
    // control (the butler's / roommate's path: ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation ->
    // CallToMeal.GetCallToMealInteractionForEveryone) queues GrabAServing with AddNext ahead of the player's orders.
    //   {op: "setup"}   makes a group dish (first group recipe, CreateFinishedFood) next to the active Sim, brings a human NPC
    //                   (not in the active household) next to it as the cook, and queues an EA Chat from the active Sim to the
    //                   NPC at UserDirected, not autonomous, twice (the player's orders; judged against the second).
    //   {op: "trigger"} builds EA's list (GetCallToMealInteractionForEveryone(npc cook, dish)) and runs EA's CallToMeal on the
    //                   cook once (RunInteractionWithoutCleanup, the call the continuation makes), then reads where the active
    //                   Sim's GrabAServing landed against its Chat; every test GrabAServing is cancelled again.
    //   {op: "read"}    line "mealcallgroup force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the serving is ahead of the player's Chat (would up); FIXED = behind it (behind up).
    //   {op: "undo"}    cancels test entries and destroys the dish.
    public static partial class Handlers
    {
        static void RegisterForceMealCallGroup() { Dispatcher.Register("mealcallgroup_force", ForceMealCallGroup); }

        static ServingContainerGroup sMgfDish;
        static Sim sMgfCook, sMgfMe;
        static InteractionInstance sMgfChat;
        static bool sMgfRan, sMgfListed;
        static int sMgfGrabAt, sMgfChatAt;
        static int[] sMgfBase, sMgfAfter;
        const int kMgfWould = 47800, kMgfBehind = 47803, kMgfErr = 47804;

        static int[] MgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 47805) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool MgfNpcOk(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove
                && !s.IsSelectable && s.Household != null && s.Household != Household.ActiveHousehold && s.Service == null;
        }

        static void MgfCancelGrabs()
        {
            if (sMgfDish == null) return;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.InteractionQueue == null) continue;
                List<InteractionInstance> l = new List<InteractionInstance>();
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii is ServingContainerGroup.ServingContainerGroup_GrabAServing && ii.Target == sMgfDish) l.Add(ii);
                foreach (InteractionInstance g in l) s.InteractionQueue.CancelInteraction(g.Id, ExitReason.CanceledByScript);
            }
        }

        static object ForceMealCallGroup(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sMgfDish != null; MgfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                MgfUndo();
                Sim me = Util.ActiveSim();
                if (me == null || !me.InWorld || me.LotCurrent == null) throw new McpException("mealcallgroup_force: no active Sim on a lot");
                Recipe recipe = null;
                foreach (Recipe c in Recipe.Recipes)
                    if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && !Recipe.Snacks.Contains(c)) { recipe = c; break; }
                if (recipe == null) throw new McpException("mealcallgroup_force: no group recipe");
                ServingContainerGroup dish = recipe.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
                if (dish == null) throw new McpException("mealcallgroup_force: recipe " + recipe.Key + " made no group serving");
                dish.SetPosition(me.Position + me.ForwardVector);
                dish.SetForward(Vector3.UnitZ);
                dish.AddToWorld();
                Sim cook = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (MgfNpcOk(s) && (cook == null || s.LotCurrent == me.LotCurrent)) { cook = s; if (s.LotCurrent == me.LotCurrent) break; }
                if (cook == null) { dish.Destroy(); throw new McpException("mealcallgroup_force: no human NPC in the world"); }
                cook.InteractionQueue.CancelAllInteractions();
                Vector3 p = me.Position - me.ForwardVector * 1.5f;
                cook.SetPosition(p);
                cook.SetForward(me.Position - p);
                me.InteractionQueue.CancelAllInteractions();
                InteractionInstance chat = new SocialInteractionA.Definition("Chat", new string[0], null, false)
                    .CreateInstance(cook, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                me.InteractionQueue.Add(chat);
                // a second player order queued behind the first: the first may already run (AddNext then lands at 1), so the
                // serving is judged against the last player order
                chat = new SocialInteractionA.Definition("Chat", new string[0], null, false)
                    .CreateInstance(cook, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool queued = me.InteractionQueue.Add(chat);
                sMgfDish = dish; sMgfCook = cook; sMgfMe = me; sMgfChat = chat; sMgfBase = null; sMgfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["dish"] = recipe.Key; r["cook"] = cook.FullName; r["active"] = me.FullName; r["chat_queued"] = queued; r["lot"] = me.LotCurrent.Name;
                return r;
            }
            if (sMgfDish == null || sMgfCook == null || sMgfMe == null || sMgfDish.HasBeenDestroyed || sMgfCook.HasBeenDestroyed)
                throw new McpException("mealcallgroup_force: run op setup first");
            if (op == "trigger")
            {
                InteractionObjectPair iop = ServingContainerGroup.CallToMeal.GetCallToMealInteractionForEveryone(sMgfCook, sMgfDish);
                ServingContainerGroup.CallToMeal.Definition def = (ServingContainerGroup.CallToMeal.Definition)iop.InteractionDefinition;
                sMgfListed = def.SelectedSims != null && def.SelectedSims.Contains(sMgfMe);
                if (!sMgfListed) throw new McpException("mealcallgroup_force: EA's list for the NPC cook does not hold the active Sim (not on its home lot?)");
                InteractionInstance inst = def.CreateInstance(sMgfDish, sMgfCook, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), false, false);
                sMgfBase = (int[])MgfCounters().Clone();
                sMgfRan = inst.RunInteractionWithoutCleanup();
                sMgfAfter = (int[])MgfCounters().Clone();
                sMgfGrabAt = -1; sMgfChatAt = -1;
                int i = 0;
                foreach (InteractionInstance ii in sMgfMe.InteractionQueue.InteractionList)
                {
                    if (ii == sMgfChat && sMgfChatAt < 0) sMgfChatAt = i;
                    if (ii is ServingContainerGroup.ServingContainerGroup_GrabAServing && ii.Target == sMgfDish && sMgfGrabAt < 0) sMgfGrabAt = i;
                    i++;
                }
                MgfCancelGrabs();
                Dictionary<string, object> t = Util.Obj();
                t["ran"] = sMgfRan; t["grab_index"] = sMgfGrabAt; t["chat_index"] = sMgfChatAt;
                return t;
            }
            if (op != "read") throw new McpException("mealcallgroup_force: op setup|trigger|read|undo");
            if (sMgfAfter == null) throw new McpException("mealcallgroup_force: run op trigger before read");
            int would = sMgfAfter[kMgfWould] - sMgfBase[kMgfWould], behind = sMgfAfter[kMgfBehind] - sMgfBase[kMgfBehind], err = sMgfAfter[kMgfErr] - sMgfBase[kMgfErr];
            bool chatQueued = sMgfChatAt >= 0, ahead = sMgfGrabAt >= 0 && chatQueued && sMgfGrabAt < sMgfChatAt, after = sMgfGrabAt > sMgfChatAt && chatQueued;
            bool? on = ModOn("mealcallgroup");
            string verdict = err > 0 || !sMgfRan || !chatQueued ? "NOBUG" : ahead && would > 0 && behind == 0 ? "BROKEN" : after && behind > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "mealcallgroup force (switch " + (on == true ? "on" : "off") + "): NPC cook " + sMgfCook.FullName + ", active Sim with a player Chat queued: serving at "
                + sMgfGrabAt + ", Chat at " + sMgfChatAt + "; would " + would + ", behind " + behind + ", errors " + err + "; verdict: " + verdict;
            res["would_47800"] = would; res["behind_47803"] = behind; res["errors_47804"] = err;
            return res;
        }

        static void MgfUndo()
        {
            try
            {
                MgfCancelGrabs();
                if (sMgfChat != null && sMgfMe != null && !sMgfMe.HasBeenDestroyed) sMgfMe.InteractionQueue.CancelInteraction(sMgfChat.Id, ExitReason.CanceledByScript);
                if (sMgfDish != null && !sMgfDish.HasBeenDestroyed) sMgfDish.Destroy();
            }
            catch (Exception) { }
            sMgfDish = null; sMgfCook = null; sMgfMe = null; sMgfChat = null; sMgfBase = null; sMgfAfter = null;
        }
    }
}
