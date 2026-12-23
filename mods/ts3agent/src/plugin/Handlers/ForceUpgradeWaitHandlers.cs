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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12234 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The jukebox is made for the test and destroyed again; its user is only entered in its list. Handiness of the active Sim stays at 10.
    public static partial class Handlers
    {
        static void RegisterForceUpgradeWait()
        {
            Dispatcher.Register("upgradewait_force", delegate (Args a) { return FuwRun(a, 0); });
        }

        static readonly string[] kFuwSwitch = { "upgradewait" };
        static readonly int[] kFuwWould = { 114730 };
        const BindingFlags kFuwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFuwBase;
        static bool sFuwSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FuwPick(params Sim[] not)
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

        static Sim sFuwSim, sFuwUser;
        static Jukebox sFuwBox;
        static InteractionInstance sFuwOrder;
        static bool sFuwTaken, sFuwWaited;

        static InteractionInstance FuwOrder()
        {
            InteractionDefinition d = (InteractionDefinition)typeof(Jukebox).GetNestedType("UpgradeMakeUnbreakable", kFuwAll).GetField("Singleton", kFuwAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(sFuwBox, sFuwSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // Is the Sim waiting beside the jukebox now? Then its user leaves.
        static object FuwDo(string what, Dictionary<string, object> r)
        {
            if (what != "free") throw new McpException("what: free");
            sFuwWaited = sFuwOrder != null && sFuwSim.CurrentInteraction == sFuwOrder && !sFuwBox.IsActorUsingMe(sFuwSim) && sFuwBox.IsActorUsingMe(sFuwUser);
            r["waiting"] = sFuwWaited;
            r["distance"] = (sFuwSim.Position - sFuwBox.Position).Length();
            sFuwBox.RemoveFromUseList(sFuwUser);
            return r;
        }

        static object FuwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFuwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FuwUndo(); sFuwSet = true; FuwSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFuwSet; FuwUndo(); return r; }
            if (!sFuwSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114732) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFuwBase = (int[])c.Clone(); FuwTrigger(part, r); return r; }
            if (op == "do") return FuwDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFuwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFuwWould[part];
            int would = c[ws] - sFuwBase[ws], fixd = c[ws + 1] - sFuwBase[ws + 1], err = c[ws + 2] - sFuwBase[ws + 2];
            bool bug;
            string detail = FuwRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FuwSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFuwSwitch[part];
            switch (sw)
            {
                case "upgradewait":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.InteractionQueue == null) throw new McpException("the active Sim is not on a lot");
                    sFuwSim = a;
                    sFuwUser = FuwPick(a);
                    foreach (BuildBuyProduct p in Catalog())
                    {
                        if (sFuwBox != null) break;
                        if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("jukebox") < 0) continue;
                        GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                        sFuwBox = g as Jukebox;
                        if (sFuwBox == null && g != null) g.Destroy();
                    }
                    if (sFuwBox == null) throw new McpException("no jukebox could be made (the pack is not installed)");
                    Vector3 pos, fwd;
                    World.FindGoodLocationParams fp = new World.FindGoodLocationParams(a.Position);
                    if (!GlobalFunctions.FindGoodLocation(sFuwBox, fp, out pos, out fwd)) throw new McpException("no place for the test jukebox: move the active Sim to an open spot");
                    sFuwBox.SetPosition(pos);
                    sFuwBox.SetForward(fwd);
                    sFuwBox.AddToWorld();
                    Skill k = a.SkillManager.AddElement(SkillNames.Handiness);
                    if (k != null) k.ForceSkillLevelUp(10);
                    a.InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static void FuwTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFuwSwitch[part];
            switch (sw)
            {
                case "upgradewait":
                {
                    InteractionInstance i = FuwOrder();
                    if (!i.Test()) throw new McpException("EA refuses the upgrade of a free jukebox: the test Sim cannot do it");
                    sFuwBox.AddToUseList(sFuwUser);
                    i = FuwOrder();
                    sFuwTaken = i.Test();
                    if (sFuwTaken)
                    {
                        if (!sFuwSim.InteractionQueue.Add(i)) throw new McpException("the test order was not accepted by the queue");
                        sFuwOrder = i;
                    }
                    break;
                }
            }
        }

        static string FuwRead(int part, out bool bug)
        {
            bool started = sFuwBox.IsActorUsingMe(sFuwSim);
            bug = !(sFuwTaken && sFuwWaited && started);
            return "upgrade of a jukebox in use: offered " + sFuwTaken + ", waited beside it " + sFuwWaited + ", started when it was free " + started;
        }

        static void FuwUndo()
        {
            if (sFuwSim != null && sFuwSim.InteractionQueue != null) sFuwSim.InteractionQueue.CancelAllInteractions();
            if (sFuwBox != null && !sFuwBox.HasBeenDestroyed)
            {
                if (sFuwUser != null && sFuwBox.IsActorUsingMe(sFuwUser)) sFuwBox.RemoveFromUseList(sFuwUser);
                sFuwBox.Destroy();
            }
            sFuwSim = null; sFuwUser = null; sFuwBox = null; sFuwOrder = null; sFuwTaken = false; sFuwWaited = false;
            sFuwSet = false; sFuwBase = null;
        }
    }
}
