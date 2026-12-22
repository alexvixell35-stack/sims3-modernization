using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/12400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Op do is for the save test simbroadcastold-save.
    public static partial class Handlers
    {
        static void RegisterForceBroadcastReset()
        {
            Dispatcher.Register("simbroadcastreset_force", delegate (Args a) { return FsbRun(a, 0); });
            Dispatcher.Register("simbroadcastold_force", delegate (Args a) { return FsbRun(a, 1); });
        }

        static readonly string[] kFsbSwitch = { "simbroadcastreset", "simbroadcastold" };
        static readonly int[] kFsbWould = { 111000, 111003 };
        const BindingFlags kFsbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsbBase;
        static bool sFsbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FsbPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        static Sim sFsbSim, sFsbBusy;
        static readonly List<ReactionBroadcaster> sFsbLeft = new List<ReactionBroadcaster>();
        static ReactionBroadcaster sFsbBuff;
        static ulong sFsbId, sFsbBusyId;

        static List<ReactionBroadcaster> FsbOn(Lot lot)
        {
            object d = typeof(Lot).GetField("mSavedData", kFsbAll).GetValue(lot);
            return (List<ReactionBroadcaster>)d.GetType().GetField("mReactions", kFsbAll).GetValue(d);
        }
        static bool FsbLive(ReactionBroadcaster b) { return !(bool)typeof(ReactionBroadcaster).GetField("bReadyToDispose", kFsbAll).GetValue(b) && b.BroadcastingObject != null; }

        // What the vomit and streak actions leave when they are broken off: their broadcasters on the Sim, made as EA makes them.
        static void FsbLeave(Sim s)
        {
            sFsbLeft.Add(new ReactionBroadcaster(s, BuffNauseous.RepelBroadcasterParams, BuffNauseous.AddRepelReaction));
            Sim.Streak i = (Sim.Streak)Sim.Streak.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ReactionBroadcaster.BroadcastCallback cb = (ReactionBroadcaster.BroadcastCallback)Delegate.CreateDelegate(typeof(ReactionBroadcaster.BroadcastCallback), i, typeof(Sim.Streak).GetMethod("ReactToStreaker", kFsbAll));  // bind-ok: EA's concrete method
            sFsbLeft.Add(new ReactionBroadcaster(s, (ReactionBroadcasterParams)typeof(Sim.Streak).GetField("kStreakerBroadcastParams", kFsbAll).GetValue(null), cb));
        }

        static Sim FsbFind(ulong id)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) return s;
            throw new McpException("the Sim of the test is gone");
        }
        static int FsbRepel(Sim s)
        {
            int n = 0;
            foreach (ReactionBroadcaster b in FsbOn(s.LotCurrent)) if (b != null && b.BroadcastingObject == s && FsbLive(b) && b.OnEnterCallback != null && b.OnEnterCallback.Method.Name == "AddRepelReaction") n++;
            return n;
        }

        // The save test: "leave", "vomit", "vomits" before the save, "after" and the undo after the load.
        static object FsbDo(string what, Dictionary<string, object> r)
        {
            if (what == "leave") { sFsbSim = FsbPick(); sFsbId = sFsbSim.SimDescription.SimDescriptionId; FsbLeave(sFsbSim); }
            else if (what == "vomit")
            {
                sFsbBusy = FsbPick(sFsbSim); sFsbBusyId = sFsbBusy.SimDescription.SimDescriptionId;
                if (!sFsbBusy.InteractionQueue.AddNext(FsbMake(typeof(BuffNauseous.ThrowUpOutside), sFsbBusy, sFsbBusy))) throw new McpException("the action was not queued");
            }
            else if (what == "vomits") r["ready"] = FsbRepel(sFsbBusy) > 0;
            else if (what == "after")
            {
                r["leftover"] = FsbRepel(FsbFind(sFsbId)) > 0;
                r["running"] = FsbRepel(FsbFind(sFsbBusyId)) > 0;
            }
            else if (what == "clean") foreach (ReactionBroadcaster b in FsbOn(FsbFind(sFsbId).LotCurrent).ToArray()) { if (b != null && b.BroadcastingObject == FsbFind(sFsbId) && b.OnEnterCallback != null && (b.OnEnterCallback.Method.Name == "AddRepelReaction" || b.OnEnterCallback.Method.Name == "ReactToStreaker")) b.EndBroadcast(); }
            else throw new McpException("what leave|vomit|vomits|after|clean");
            return r;
        }
        static InteractionInstance FsbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFsbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static object FsbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsbUndo(); sFsbSet = true; FsbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsbSet; FsbUndo(); return r; }
            if (op == "do") return FsbDo(a.Str("what"), r);
            if (!sFsbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 111005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsbBase = (int[])c.Clone(); FsbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFsbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFsbWould[part];
            int would = c[ws] - sFsbBase[ws], fixd = c[ws + 1] - sFsbBase[ws + 1], err = c[ws + 2] - sFsbBase[ws + 2];
            bool bug;
            string detail = FsbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsbSetup(int part, Dictionary<string, object> r)
        {
            sFsbSim = FsbPick();
            BuffInstance i = sFsbSim.BuffManager.GetElement(BuffNames.Smelly);
            if (i == null) { sFsbSim.BuffManager.AddElement(BuffNames.Smelly, Origin.None); i = sFsbSim.BuffManager.GetElement(BuffNames.Smelly); }
            FieldInfo f = i != null ? i.GetType().GetField("Irb", kFsbAll) : null;
            sFsbBuff = f != null ? f.GetValue(i) as ReactionBroadcaster : null;
            r["moodlet"] = sFsbBuff != null;
        }

        static void FsbTrigger(int part, Dictionary<string, object> r)
        {
            FsbLeave(sFsbSim);
            if (kFsbSwitch[part] == "simbroadcastreset") sFsbSim.SetObjectToReset();
        }

        static string FsbRead(int part, out bool bug)
        {
            int left = 0;
            foreach (ReactionBroadcaster b in sFsbLeft) if (FsbLive(b)) left++;
            if (left == 1) throw new McpException("one of the two triggers ended, the other not");
            if (sFsbBuff != null && !FsbLive(sFsbBuff)) throw new McpException("the smell of the moodlet ended too");
            bug = left > 0;
            return "the action is over, the Sims near him still react to it " + bug + (sFsbBuff != null ? ", the smell of a moodlet stays" : ", no moodlet to compare");
        }

        static void FsbUndo()
        {
            foreach (ReactionBroadcaster b in sFsbLeft) if (FsbLive(b)) b.EndBroadcast();
            sFsbLeft.Clear();
            if (sFsbSim != null && !sFsbSim.HasBeenDestroyed && sFsbBuff != null) sFsbSim.BuffManager.RemoveElement(BuffNames.Smelly);
            sFsbSim = null; sFsbBusy = null; sFsbBuff = null;
            sFsbSet = false; sFsbBase = null;
        }
    }
}
