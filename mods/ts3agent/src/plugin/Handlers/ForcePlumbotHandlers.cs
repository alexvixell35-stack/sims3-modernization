using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // botmovechip_force / brokeemotionmode_force (repros botmovechip-force, brokeemotionmode-force, docs/2058). Both make one
    // NPC plumbot the way EA's makeRobot cheat and the Bot Workbench do (OccultRobot.MakeRobot + Genetics.InstantiateRobotAndGrantPhone),
    // in a fresh household of its own (not the active one, so the plain switch decides), next to the selected Sim.
    //   botmovechip_force {op: "setup"}   makes the bot; if no Ability To Learn chip is installed yet, runs EA's
    //                     Household.AddServobotToHouseholdFixup once (no chip installed: EA's add is the first one, no bug yet).
    //                     Remembers the counters.
    //   {op: "trigger"}   EA's Household.AddServobotToHouseholdFixup on the bot again (what every move runs).
    //   {op: "read"}      line "botmovechip force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = a ghost chip holds a
    //                     slot (a slot chip that is not the chip installed under its name) and would 24280 counted; FIXED = no
    //                     ghost and the duplicate add skipped (24282 counted).
    //   brokeemotionmode_force {op: "setup"}   makes the bot and gives it Bot Happy Mode Hidden Trait (as Sim.cs's mode interaction does).
    //   {op: "trigger"}   EA's BuffServobotBrokeEmotion.OnAddition on the bot (what adding the Broke Emotion buff runs).
    //   {op: "read"}      BROKEN = the Happy mode trait is still set after OnAddition and would 24284 counted; FIXED = it was
    //                     removed and 24285 counted.
    //   {op: "undo"}      (either step) destroys the bot and its household.
    public static partial class Handlers
    {
        static void RegisterForcePlumbot()
        {
            Dispatcher.Register("botmovechip_force", ForceBotMoveChip);
            Dispatcher.Register("brokeemotionmode_force", ForceBrokeEmotionMode);
        }

        static Sim sFpbBot;
        static Household sFpbHome;
        static int[] sFpbBase, sFpbAfter;
        static string sFpbFor;
        const int kFpbChipWould = 24280, kFpbGhost = 24281, kFpbSkipped = 24282, kFpbChipErr = 24283;
        const int kFpbModeWould = 24284, kFpbMode = 24285, kFpbModeErr = 24286;

        static int[] FpbCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFpbModeErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim FpbMakeBot(string who)
        {
            FpbUndo();
            Sim near = PlumbBob.SelectedActor;
            if (near == null || !near.InWorld) throw new McpException(who + ": no selected Sim in the world to place the bot next to");
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot || d.TraitChipManager == null) throw new McpException(who + ": OccultRobot.MakeRobot made no plumbot (Into the Future not loaded?)");
            Household h = Household.Create();
            h.SetName("Force Plumbot");
            h.Add(d);
            sFpbHome = h;
            Sim bot = Genetics.InstantiateRobotAndGrantPhone(d, near.Position);
            if (bot == null || bot.TraitManager == null || bot.BuffManager == null)
            {
                FpbUndo();
                throw new McpException(who + ": Genetics.InstantiateRobotAndGrantPhone did not place the bot");
            }
            Vector3 pos = bot.Position, fwd = bot.ForwardVector;
            GlobalFunctions.FindGoodLocationNearby(bot, ref pos, ref fwd);
            bot.SetPosition(pos);
            bot.SetForward(fwd);
            sFpbBot = bot;
            return bot;
        }

        static void FpbUndo()
        {
            try
            {
                if (sFpbBot != null && !sFpbBot.HasBeenDestroyed) sFpbBot.Destroy();
                if (sFpbHome != null)
                {
                    foreach (SimDescription d in new List<SimDescription>(sFpbHome.AllSimDescriptions)) { sFpbHome.Remove(d); d.Dispose(); }
                    sFpbHome.Dispose();
                }
            }
            finally { sFpbBot = null; sFpbHome = null; sFpbBase = null; sFpbAfter = null; sFpbFor = null; }
        }

        // filled slots and ghost slots (a slot chip that is not the chip installed under its name)
        static void FpbSlots(TraitChipManager m, out int filled, out int ghosts)
        {
            filled = 0; ghosts = 0;
            TraitChip[] slots = m.GetAllTraitChips();
            if (slots == null) return;
            foreach (TraitChip c in slots)
            {
                if (c == null) continue;
                filled++;
                if (!object.ReferenceEquals(c, m.GetElement(c.TraitChipName))) ghosts++;
            }
        }

        static object ForceBotMoveChip(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpbBot != null; FpbUndo(); return r; }
            if (op == "setup")
            {
                Sim bot = FpbMakeBot("botmovechip_force");
                TraitChipManager m = bot.SimDescription.TraitChipManager;
                bool first = m.GetElement(TraitChipName.AbilityToLearn) == null;
                if (first) Household.AddServobotToHouseholdFixup(bot);
                if (m.GetElement(TraitChipName.AbilityToLearn) == null) { FpbUndo(); throw new McpException("botmovechip_force: the bot has no Ability To Learn chip after EA's fix-up (no open slot?)"); }
                int filled, ghosts;
                FpbSlots(m, out filled, out ghosts);
                if (ghosts != 0) { FpbUndo(); throw new McpException("botmovechip_force: the fresh bot already has a ghost chip"); }
                sFpbFor = "botmovechip";
                sFpbBase = (int[])FpbCounters().Clone();
                sFpbAfter = null;
                r["bot"] = bot.FullName; r["first_fixup"] = first; r["filled"] = filled; r["open_slot"] = m.GetOpenTraitChipSlot();
                return r;
            }
            if (sFpbBot == null || sFpbBase == null || sFpbFor != "botmovechip") throw new McpException("botmovechip_force: run op setup first");
            TraitChipManager tm = sFpbBot.SimDescription.TraitChipManager;
            if (op == "trigger")
            {
                if (tm.GetOpenTraitChipSlot() == -1) throw new McpException("botmovechip_force: no open chip slot, EA's fix-up would add nothing");
                sFpbBase = (int[])FpbCounters().Clone();
                Household.AddServobotToHouseholdFixup(sFpbBot);
                sFpbAfter = (int[])FpbCounters().Clone();
                r["ok"] = true;
                return r;
            }
            if (op != "read") throw new McpException("botmovechip_force: op setup|trigger|read|undo");
            if (sFpbAfter == null) throw new McpException("botmovechip_force: run op trigger before read");
            int f, g;
            FpbSlots(tm, out f, out g);
            int[] c = sFpbAfter;
            int would = c[kFpbChipWould] - sFpbBase[kFpbChipWould], gh = c[kFpbGhost] - sFpbBase[kFpbGhost], fixd = c[kFpbSkipped] - sFpbBase[kFpbSkipped], err = c[kFpbChipErr] - sFpbBase[kFpbChipErr];
            bool? on = ModOn("botmovechip");
            string verdict = err > 0 ? "NOBUG" : g > 0 && would > 0 && fixd == 0 ? "BROKEN" : g == 0 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "botmovechip force (switch " + (on == true ? "on" : "off") + "): " + sFpbBot.FullName + " after EA's AddServobotToHouseholdFixup: slots filled "
                + f + ", ghost chips " + g + "; would " + would + ", duplicate add skipped " + fixd + ", ghosts emptied " + gh + ", errors " + err + "; verdict: " + verdict;
            r["would_24280"] = would; r["ghosts_24281"] = gh; r["fixed_24282"] = fixd; r["errors_24283"] = err;
            return r;
        }

        static object ForceBrokeEmotionMode(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpbBot != null; FpbUndo(); return r; }
            if (op == "setup")
            {
                Sim bot = FpbMakeBot("brokeemotionmode_force");
                bot.TraitManager.AddHiddenElement(TraitNames.BotHappyModeHiddenTrait);
                if (!bot.TraitManager.HasElement(TraitNames.BotHappyModeHiddenTrait)) { FpbUndo(); throw new McpException("brokeemotionmode_force: EA refused Bot Happy Mode Hidden Trait on the bot"); }
                sFpbFor = "brokeemotionmode";
                sFpbBase = (int[])FpbCounters().Clone();
                sFpbAfter = null;
                r["bot"] = bot.FullName; r["happy_trait"] = true;
                return r;
            }
            if (sFpbBot == null || sFpbBase == null || sFpbFor != "brokeemotionmode") throw new McpException("brokeemotionmode_force: run op setup first");
            if (op == "trigger")
            {
                BuffInstance proto;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.ServobotBrokeEmotion, out proto) || proto == null || !(proto.mBuff is BuffServobotBrokeEmotion))
                    throw new McpException("brokeemotionmode_force: no ServobotBrokeEmotion buff in this game (Into the Future not loaded?)");
                sFpbBase = (int[])FpbCounters().Clone();
                proto.mBuff.OnAddition(sFpbBot.BuffManager, proto.mBuff.CreateBuffInstance(), false);
                sFpbAfter = (int[])FpbCounters().Clone();
                r["ok"] = true;
                return r;
            }
            if (op != "read") throw new McpException("brokeemotionmode_force: op setup|trigger|read|undo");
            if (sFpbAfter == null) throw new McpException("brokeemotionmode_force: run op trigger before read");
            TraitManager t = sFpbBot.TraitManager;
            bool happy = t.HasElement(TraitNames.BotHappyModeHiddenTrait);
            int[] c = sFpbAfter;
            int would = c[kFpbModeWould] - sFpbBase[kFpbModeWould], fixd = c[kFpbMode] - sFpbBase[kFpbMode], err = c[kFpbModeErr] - sFpbBase[kFpbModeErr];
            bool? on = ModOn("brokeemotionmode");
            string verdict = err > 0 ? "NOBUG" : happy && would > 0 && fixd == 0 ? "BROKEN" : !happy && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            r["line"] = "brokeemotionmode force (switch " + (on == true ? "on" : "off") + "): " + sFpbBot.FullName + " after EA's BuffServobotBrokeEmotion.OnAddition: Happy mode buff "
                + (sFpbBot.BuffManager.HasElement(BuffNames.ServobotHappyMode) ? "set" : "gone") + ", Bot Happy Mode trait " + (happy ? "still set" : "removed")
                + "; would " + would + ", mode traits changed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_24284"] = would; r["fixed_24285"] = fixd; r["errors_24286"] = err;
            return r;
        }
    }
}
