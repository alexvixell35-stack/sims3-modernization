using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/12534, one command per switch: it picks the NPCs, plays the case and the controls, reads and puts
    // everything back. It prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing
    // about the fix, "control failed" ends the run. The helpers (Ftmq*) are those of ForceTalkMemoryHandlers.cs. Never save afterwards.
    public static partial class Handlers
    {
        delegate string FteFn(int slot, out bool bug, out bool good);

        static void RegisterForceTalkEnd()
        {
            Dispatcher.Register("leftbadtalk_force", Gate(kLiveOnly, delegate (Args a) { return FteRun("leftbadtalk", 120459, FteLeft); }));
            Dispatcher.Register("dramaticslap_force", Gate(kLiveOnly, delegate (Args a) { return FteRun("dramaticslap", 120463, FteSlap); }));
            Dispatcher.Register("mergetopics_force", Gate(kLiveOnly, delegate (Args a) { return FteRun("mergetopics", 120466, FteTopics); }));
        }

        static int FteCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }

        static object FteRun(string sw, int slot, FteFn play)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120468) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            FtmqUndo();  // what a talk-memory repro left behind
            int errors = FteCount(slot + 2);
            try
            {
                bool bug, good;
                string what = play(slot, out bug, out good);
                errors = FteCount(slot + 2) - errors;
                Dictionary<string, object> r = Util.Obj();
                r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; control ok; errors " + errors
                    + "; verdict: " + (errors != 0 ? "NOBUG" : bug ? "BROKEN" : good ? "FIXED" : "NOBUG");
                return r;
            }
            finally { FtmqUndo(); }
        }

        // ---- leftbadtalk ---------------------------------------------------------------------------------------------------

        // The other one walks off from a talk of two in this mood. asked: how often EA's reaction was asked for (the leaver too).
        static string sFteState;  // why he shows nothing: said when a control fails
        static bool FteLeave(Sim leaves, Sim stays, CommodityTypes mood, float value, out int asked, out int would)
        {
            FtmqTalk(leaves, stays);
            stays.EnterSocializingPosture(leaves);
            ShortTermContext stc = Relationship.Get(leaves, stays, true).STC;
            stc.Set(leaves, stays, mood, value);
            if (stc.InNegativeContext != (mood == CommodityTypes.Insulting) || stc.CurrentCommodityValue != value)
                throw new McpException("setup: the talk is " + stc.CurrentCommodity + " " + stc.CurrentCommodityValue + ", wanted " + mood + " " + value);
            stays.InteractionQueue.CancelAllInteractions();
            if (stays.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton)) throw new McpException("setup: a reaction is there already");
            asked = FteCount(120462); would = FteCount(120459);
            leaves.SocialComponent.LeaveConversation();
            if (stays.Conversation != null) throw new McpException("setup: the talk goes on");
            asked = FteCount(120462) - asked; would = FteCount(120459) - would;
            bool reacts = stays.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton);
            sFteState = "posture " + (stays.Posture == null ? "none" : stays.Posture.GetType().Name) + ", asleep " + stays.IsSleeping + ", doing " + (stays.CurrentInteraction == null ? "nothing" : stays.CurrentInteraction.GetType().Name) + ", waiting " + stays.InteractionQueue.Count + ", badtalkreact " + FteCount(87135) + "/" + FteCount(87135 + 1) + "/" + FteCount(87135 + 2);
            stays.InteractionQueue.CancelAllInteractions();
            return reacts;
        }

        static string FteLeft(int slot, out bool bug, out bool good)
        {
            if (ModOn("badtalkreact") != true) throw new McpException("setup: badtalkreact is off, EA refuses the reaction then");
            FtmqPeople(2, TraitNames.HotHeaded);
            Sim stays = sFtmqSims[0], leaves = sFtmqSims[1];
            FtmqTrait(stays, TraitNames.HotHeaded);
            FtmqBeside(leaves, stays);
            int asked, would;
            bool reacts = FteLeave(leaves, stays, CommodityTypes.Friendly, 150f, out asked, out would);
            if (reacts || asked != 0 || would != 0) throw new McpException("control failed: after a friendly talk asked " + asked + ", would " + would + ", reacts " + reacts);
            reacts = FteLeave(leaves, stays, CommodityTypes.Insulting, 250f, out asked, out would);
            if (!reacts || asked != 2 || would != 0) throw new McpException("control failed: after a very bad talk asked " + asked + ", would " + would + ", reacts " + reacts + "; " + sFteState);
            int done = FteCount(slot + 1);
            reacts = FteLeave(leaves, stays, CommodityTypes.Insulting, 150f, out asked, out would);
            done = FteCount(slot + 1) - done;
            bug = !reacts && asked == 1 && would == 1 && done == 0;
            good = reacts && asked == 2 && would == 1 && done == 1;
            return "a hot-headed Sim left standing after a bad talk " + (reacts ? "is angry" : "shows nothing") + ", asked " + asked + ", would " + would + ", fixed " + done;
        }

        // ---- dramaticslap --------------------------------------------------------------------------------------------------

        // A social of the game's data that is meant as an insult and is taken well (or badly).
        static SocialRule FteInsult(bool takenWell)
        {
            foreach (string key in new string[] { "Make Fun Of", "Mock Misfortune", "Patronize", "Insult", "Mock" })
            {
                SocialRuleLHS lhs;
                for (int i = 0; (lhs = SocialRuleLHS.Get(key, i)) != null; i++)
                {
                    if (lhs.IntendedCommodity != CommodityTypes.Insulting) continue;
                    SocialRule rule = new SocialRule(key, lhs);
                    if (rule.RHS != null && (takenWell ? CommodityData.IsPositive(rule.RHS.STEffectCommodity) : rule.RHS.STEffectCommodity == CommodityTypes.Insulting)) return rule;
                }
            }
            throw new McpException("setup: no social meant as an insult and taken " + (takenWell ? "well" : "badly"));
        }

        static bool FteSlaps(Sim insults, Sim dramatic, SocialRule rule)
        {
            Relationship r = Relationship.Get(insults, dramatic, true);
            r.LTR.SetLiking(-50f);  // EA's test of the slap wants bad feelings
            if (r.LTR.Liking > -40f) throw new McpException("setup: the liking stays at " + r.LTR.Liking);
            dramatic.InteractionQueue.CancelAllInteractions();
            Conversation.UpdateSimAfterInteraction(insults, dramatic, rule);
            bool slaps = false;
            foreach (InteractionInstance i in dramatic.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i == null || i.Cancelled ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                slaps |= d != null && d.ActionKey == "Slap" && i.Target == insults;
            }
            dramatic.InteractionQueue.CancelAllInteractions();
            return slaps;
        }

        static string FteSlap(int slot, out bool bug, out bool good)
        {
            SocialRule well = FteInsult(true), badly = FteInsult(false);
            FtmqPeople(2, TraitNames.Dramatic);
            Sim dramatic = sFtmqSims[0], insults = sFtmqSims[1];
            FtmqTrait(dramatic, TraitNames.Dramatic);
            FtmqBeside(insults, dramatic);
            int would = FteCount(slot), done = FteCount(slot + 1);
            if (!FteSlaps(insults, dramatic, badly) || FteCount(slot) != would) throw new McpException("control failed: no slap for an insult that was taken badly, would " + (FteCount(slot) - would));
            bool slaps = FteSlaps(insults, dramatic, well);
            would = FteCount(slot) - would; done = FteCount(slot + 1) - done;
            bug = slaps && would == 1 && done == 0;
            good = !slaps && would == 1 && done == 1;
            return "mocked (result " + well.RHS.STEffectCommodity + "), the Dramatic Sim " + (slaps ? "slaps" : "does not slap") + ", would " + would + ", fixed " + done;
        }

        // ---- mergetopics ---------------------------------------------------------------------------------------------------

        static string FteTopics(int slot, out bool bug, out bool good)
        {
            const string first = "Gossip", second = "Make Fun Of", never = "Patronize";
            FtmqPeople(4);
            Sim a = sFtmqSims[0], b = sFtmqSims[1], c = sFtmqSims[2], d = sFtmqSims[3];
            for (int i = 1; i < 4; i++) FtmqBeside(sFtmqSims[i], a);
            FtmqTalk(a, b);
            FtmqTalk(c, d);
            Conversation one = a.Conversation, two = c.Conversation;
            if (one == null || two == null || one == two) throw new McpException("setup: not two talks");
            System.Reflection.MethodInfo use = typeof(Conversation).GetMethod("AddUsedTopicalSocial", kFtmqAll);
            use.Invoke(one, new object[] { a, b, first });
            use.Invoke(two, new object[] { c, d, second });
            if (!one.HasTopicalSocialAlreadyBeenUsed(a, b, first) || !two.HasTopicalSocialAlreadyBeenUsed(c, d, second)) throw new McpException("setup: the topics do not count as used");
            int would = FteCount(slot), done = FteCount(slot + 1);
            FtmqTalk(a, c);
            Conversation merged = a.Conversation;
            if (merged == null || merged == one || merged == two || merged != d.Conversation || merged != b.Conversation) throw new McpException("setup: the two talks did not become one");
            would = FteCount(slot) - would; done = FteCount(slot + 1) - done;
            if (merged.HasTopicalSocialAlreadyBeenUsed(a, b, never) || merged.HasTopicalSocialAlreadyBeenUsed(b, a, first)) throw new McpException("control failed: a topic nobody used counts as used");
            bool x = merged.HasTopicalSocialAlreadyBeenUsed(a, b, first), y = merged.HasTopicalSocialAlreadyBeenUsed(c, d, second);
            bug = !x && !y && would == 2 && done == 0;
            good = x && y && would == 2 && done == 2;
            return "after two talks became one, the used topics are " + (x && y ? "known" : x || y ? "half known" : "forgotten") + ", would " + would + ", fixed " + done;
        }
    }
}
