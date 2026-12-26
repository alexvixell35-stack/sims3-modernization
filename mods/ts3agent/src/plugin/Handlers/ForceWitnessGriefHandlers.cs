using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repro for witnessgrief (docs/12224), ops setup|trigger|end|read|undo. A townsperson becomes the active Sim's best friend, stands
    // next to him and counts as dead for EA's own broadcaster, which sends EA's reaction. SIMULATED: nobody dies, and the walk to the
    // body counts as failed (Fixes.WitnessgriefNoWay). undo puts the friendship and the death mark back.
    public static partial class Handlers
    {
        static void RegisterForceWitnessGrief() { Dispatcher.Register("witnessgrief_force", FwgRun); }

        static Sim sFwgSim, sFwgFriend;
        static float sFwgLiking;
        static object sFwgDeath;
        static int[] sFwgBase;
        static FieldInfo FwgDeathField()
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f = typeof(SimDescription).GetField("mDeathStyle", all);
            if (f == null) f = typeof(SimDescriptionCore).GetField("mDeathStyle", all);
            if (f == null) throw new McpException("mDeathStyle not found");
            return f;
        }

        static void FwgNoWay(ulong sim)
        {
            Type t = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            MethodInfo m = t == null ? null : t.GetMethod("WitnessgriefNoWay");
            if (m == null) throw new McpException("Fixes.WitnessgriefNoWay not found");
            m.Invoke(null, new object[] { sim });
        }

        static bool FwgGrieves()
        {
            BuffMourning.BuffInstanceMourning m = sFwgSim.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            return m != null && m.MissedSim == sFwgFriend.SimDescription;
        }

        static void FwgEnd()
        {
            if (sFwgFriend == null || sFwgFriend.DeathReactionBroadcast == null) return;
            sFwgFriend.DeathReactionBroadcast.Dispose();
            sFwgFriend.DeathReactionBroadcast = null;
        }

        static void FwgUndo()
        {
            FwgNoWay(0);
            FwgEnd();
            if (sFwgFriend != null && sFwgDeath != null) FwgDeathField().SetValue(sFwgFriend.SimDescription, sFwgDeath);
            if (sFwgSim != null && sFwgFriend != null)
            {
                sFwgSim.BuffManager.RemoveElement(BuffNames.Mourning);
                Relationship.Get(sFwgSim, sFwgFriend, true).LTR.SetLiking(sFwgLiking);
            }
            sFwgSim = sFwgFriend = null; sFwgDeath = null; sFwgBase = null;
        }

        static object FwgRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "read");
            if (op == "undo") { FwgUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120452) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FwgUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null) throw new McpException("no active Sim");
                Sim npc = FkmPick(sim);
                Relationship rel = Relationship.Get(sim, npc, true);
                sFwgLiking = rel.LTR.Liking;
                sFwgSim = sim; sFwgFriend = npc;
                sim.InteractionQueue.CancelAllInteractions();
                sim.BuffManager.RemoveElement(BuffNames.Mourning);
                if (!GlobalFunctions.PlaceAtGoodLocation(npc, new World.FindGoodLocationParams(sim.Position), false)) throw new McpException("no place next to the active Sim");
                rel.LTR.SetLiking(100f);
                rel.LTR.ForceChangeState(LongTermRelationshipTypes.BestFriend);
                r["class"] = LTRData.Get(rel.LTR.CurrentLTR).RelationshipClass.ToString();
                // for the open lead "a widow does not go to the grave by herself": what EA's table says about an ex
                r["ex"] = "Ex friendly " + LTRData.Get(LongTermRelationshipTypes.Ex).IsFriendly + ", ExSpouse friendly " + LTRData.Get(LongTermRelationshipTypes.ExSpouse).IsFriendly
                    + ", BestFriend friendly " + LTRData.Get(LongTermRelationshipTypes.BestFriend).IsFriendly;
                return r;
            }
            if (sFwgSim == null) throw new McpException("witnessgrief_force: run op setup first");
            if (op == "trigger")
            {
                if (sFwgSim.LotCurrent != sFwgFriend.LotCurrent || sFwgSim.RoomId != sFwgFriend.RoomId) throw new McpException("the two are not in the same room");
                sFwgBase = (int[])c.Clone();
                FieldInfo f = FwgDeathField();
                sFwgDeath = f.GetValue(sFwgFriend.SimDescription);
                f.SetValue(sFwgFriend.SimDescription, SimDescription.DeathType.Burn);
                FwgNoWay(sFwgSim.SimDescription.SimDescriptionId);
                Urnstone.CreateDeathReactionBroadcaster(sFwgFriend);
                r["started"] = true;
                return r;
            }
            if (op == "end") { r["reacting"] = sFwgSim.CurrentInteraction is Sim.DeathReaction; FwgEnd(); return r; }
            if (op != "read" || sFwgBase == null) throw new McpException("witnessgrief_force: op setup|trigger|end|read|undo, read after trigger");
            int would = c[120450] - sFwgBase[120450], fixd = c[120451] - sFwgBase[120451], err = c[120452] - sFwgBase[120452];
            bool grieves = FwgGrieves();
            string verdict = err > 0 ? "NOBUG" : would > 0 && !grieves ? "BROKEN" : fixd > 0 && grieves ? "FIXED" : "NOBUG";
            r["line"] = "witnessgrief force (switch " + (ModOn("witnessgrief") == true ? "on" : "off") + "), simulated: the best friend sees the death, his walk to the body fails, mourns "
                + grieves + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }
    }
}
