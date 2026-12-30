using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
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
        static void RegisterForceWitnessGrief() { Dispatcher.Register("witnessgrief_force", FwgcvwRun); Dispatcher.Register("widowgrave_force", FwvRun); }

        static Sim sFwgcvwSim, sFwgcvwFriend;
        static float sFwgcvwLiking;
        static object sFwgcvwDeath;
        static int[] sFwgcvwBase;
        static FieldInfo FwgcvwDeathField()
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f = typeof(SimDescription).GetField("mDeathStyle", all);
            if (f == null) f = typeof(SimDescriptionCore).GetField("mDeathStyle", all);
            if (f == null) throw new McpException("mDeathStyle not found");
            return f;
        }

        static void FwgcvwNoWay(ulong sim)
        {
            Type t = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            MethodInfo m = t == null ? null : t.GetMethod("WitnessgriefNoWay");
            if (m == null) throw new McpException("Fixes.WitnessgriefNoWay not found");
            m.Invoke(null, new object[] { sim });
        }

        static bool FwgcvwGrieves()
        {
            BuffMourning.BuffInstanceMourning m = sFwgcvwSim.BuffManager.GetElement(BuffNames.Mourning) as BuffMourning.BuffInstanceMourning;
            return m != null && m.MissedSim == sFwgcvwFriend.SimDescription;
        }

        static void FwgcvwEnd()
        {
            if (sFwgcvwFriend == null || sFwgcvwFriend.DeathReactionBroadcast == null) return;
            sFwgcvwFriend.DeathReactionBroadcast.Dispose();
            sFwgcvwFriend.DeathReactionBroadcast = null;
        }

        static void FwgcvwUndo()
        {
            FwgcvwNoWay(0);
            FwgcvwEnd();
            if (sFwgcvwFriend != null && sFwgcvwDeath != null) FwgcvwDeathField().SetValue(sFwgcvwFriend.SimDescription, sFwgcvwDeath);
            if (sFwgcvwSim != null && sFwgcvwFriend != null)
            {
                sFwgcvwSim.BuffManager.RemoveElement(BuffNames.Mourning);
                Relationship.Get(sFwgcvwSim, sFwgcvwFriend, true).LTR.SetLiking(sFwgcvwLiking);
            }
            sFwgcvwSim = sFwgcvwFriend = null; sFwgcvwDeath = null; sFwgcvwBase = null;
        }

        static object FwgcvwRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "read");
            if (op == "undo") { FwgcvwUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120452) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FwgcvwUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null) throw new McpException("no active Sim");
                Sim npc = FkmPick(sim);
                Relationship rel = Relationship.Get(sim, npc, true);
                sFwgcvwLiking = rel.LTR.Liking;
                sFwgcvwSim = sim; sFwgcvwFriend = npc;
                sim.InteractionQueue.CancelAllInteractions();
                sim.BuffManager.RemoveElement(BuffNames.Mourning);
                rel.LTR.SetLiking(100f);
                rel.LTR.ForceChangeState(LongTermRelationshipTypes.BestFriend);
                r["class"] = LTRData.Get(rel.LTR.CurrentLTR).RelationshipClass.ToString();
                // for the open lead "a widow does not go to the grave by herself": what EA's table says about an ex
                r["ex"] = "Ex friendly " + LTRData.Get(LongTermRelationshipTypes.Ex).IsFriendly + ", ExSpouse friendly " + LTRData.Get(LongTermRelationshipTypes.ExSpouse).IsFriendly
                    + ", BestFriend friendly " + LTRData.Get(LongTermRelationshipTypes.BestFriend).IsFriendly;
                return r;
            }
            if (sFwgcvwSim == null) throw new McpException("witnessgrief_force: run op setup first");
            if (op == "trigger")
            {
                // Both may have walked on since setup: stop them and put the friend in front of the witness in the same command.
                sFwgcvwSim.InteractionQueue.CancelAllInteractions();
                sFwgcvwFriend.InteractionQueue.CancelAllInteractions();
                sFwgcvwFriend.SetPosition(sFwgcvwSim.Position + sFwgcvwSim.ForwardVector * 0.8f);
                sFwgcvwBase = (int[])c.Clone();
                FieldInfo f = FwgcvwDeathField();
                sFwgcvwDeath = f.GetValue(sFwgcvwFriend.SimDescription);
                f.SetValue(sFwgcvwFriend.SimDescription, SimDescription.DeathType.Burn);
                FwgcvwNoWay(sFwgcvwSim.SimDescription.SimDescriptionId);
                Urnstone.CreateDeathReactionBroadcaster(sFwgcvwFriend);
                r["started"] = true;
                r["rooms"] = "same lot " + (sFwgcvwSim.LotCurrent == sFwgcvwFriend.LotCurrent) + ", witness in room " + sFwgcvwSim.RoomId + ", dead in room " + sFwgcvwFriend.RoomId;
                return r;
            }
            if (op == "end") { r["reacting"] = sFwgcvwSim.CurrentInteraction is Sim.DeathReaction; r["rooms"] = "witness in room " + sFwgcvwSim.RoomId + ", dead in room " + sFwgcvwFriend.RoomId; FwgcvwEnd(); return r; }
            if (op != "read" || sFwgcvwBase == null) throw new McpException("witnessgrief_force: op setup|trigger|end|read|undo, read after trigger");
            int would = c[120450] - sFwgcvwBase[120450], fixd = c[120451] - sFwgcvwBase[120451], err = c[120452] - sFwgcvwBase[120452];
            bool grieves = FwgcvwGrieves();
            string verdict = err > 0 ? "NOBUG" : would > 0 && !grieves ? "BROKEN" : fixd > 0 && grieves ? "FIXED" : "NOBUG";
            r["line"] = "witnessgrief force (switch " + (ModOn("witnessgrief") == true ? "on" : "off") + "), simulated: the best friend sees the death, his walk to the body fails, mourns "
                + grieves + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        // widowgrave: a made-up dead Sim was the partner of one townsperson and the best friend of another. EA's own step of a death ends the
        // couple and gives the grief, EA's own grave asks whether they may visit it by themselves. One command, nothing is left.
        static object FwvRun(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120455) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            List<Sim> no = new List<Sim>();
            Sim widow = null;
            while (widow == null) { Sim s = FkmPick(no.ToArray()); no.Add(s); if (s.SimDescription.Partner == null) widow = s; }
            Sim friend = FkmPick(no.ToArray());
            SimDescription dead = FsgqDead();
            Urnstone stone = null;
            int w0 = c[120453], f0 = c[120454], e0 = c[120455];
            try
            {
                LongTermRelationship love = Relationship.Get(dead, widow.SimDescription, true).LTR, like = Relationship.Get(dead, friend.SimDescription, true).LTR;
                love.SetLiking(90f);
                love.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
                love.AddInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);
                like.SetLiking(100f);
                like.ForceChangeState(LongTermRelationshipTypes.BestFriend);
                dead.SetPartner(widow.SimDescription);
                string before = love.CurrentLTR.ToString();
                Urnstone.FinalizeSimDeathRelationships(dead, 0f);
                stone = Urnstone.CreateGrave(dead, false, true);
                if (stone == null) throw new McpException("no grave");
                bool wid = FwvMay(widow, stone), fri = FwvMay(friend, stone), heart = widow.BuffManager.HasElement(BuffNames.HeartBroken);
                int would = c[120453] - w0, fixd = c[120454] - f0, err = c[120455] - e0;
                string verdict = err > 0 || !fri || !heart ? "NOBUG" : would > 0 && !wid ? "BROKEN" : fixd > 0 && wid ? "FIXED" : "NOBUG";
                r["line"] = "widowgrave force (switch " + (ModOn("widowgrave") == true ? "on" : "off") + "), simulated: a " + before + " dies, then " + love.CurrentLTR + ", heart broken " + heart
                    + "; goes to the grave by free will: the widowed Sim " + wid + ", a best friend " + fri + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                return r;
            }
            finally
            {
                widow.BuffManager.RemoveElement(BuffNames.HeartBroken);
                if (stone != null) { stone.SetDeadSimDescription(null); stone.Destroy(); }
                FsgqDrop(dead);
            }
        }

        static bool FwvMay(Sim s, Urnstone stone)
        {
            foreach (InteractionObjectPair p in stone.Interactions)
                if (p.InteractionDefinition.GetType().DeclaringType.Name == "Mourn")
                {
                    InteractionInstanceParameters q = new InteractionInstanceParameters(p, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult r1 = p.InteractionDefinition.Test(ref q, ref tip);
                    return r1 == InteractionTestResult.Pass;
                }
            throw new McpException("the grave has no Mourn");
        }
    }
}
