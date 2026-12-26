using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // memorywait_play {step}: real memories of the selected Sim for repro memorywait-play (docs/12538). Only the skill level is
    // given; the memory, its drop outside live mode, its wait and the once-a-minute alarm are the game's own.
    // begin: memories on (the harness turns them off). build (build mode only): a skill the Sim lacks goes to level 1, "Learn"
    // can come once per skill. again (live): the same skill is learned once more. once: verdict of memoryonceback.
    // raise (live): level 5, that memory waits 3 minutes. wait: verdict of memorywaitflush after 8 minutes. end: put back.
    public static partial class Handlers
    {
        const uint kMwpLearn = 2707355146u, kMwpLevel5 = 2993787796u;  // DreamsAndPromisesNodes: Learn $skill; Reach level 5 of $skill
        static readonly SkillNames[] sMwpSkills = { SkillNames.Painting, SkillNames.Logic, SkillNames.Cooking, SkillNames.Guitar, SkillNames.Gardening, SkillNames.Writing, SkillNames.Charisma, SkillNames.Handiness };
        static readonly List<SkillNames> sMwpUsed = new List<SkillNames>();
        static Sim sMwpSim;
        static uint? sMwpOption;
        static DateAndTime sMwpAt;
        static int sMwpWould, sMwpFixed;

        static void RegisterMemoryWaitPlay() { Dispatcher.Register("memorywait_play", MemoryWaitPlay); }

        static object MemoryWaitPlay(Args a)
        {
            string step = a.Str("step");
            if (step == "begin") return MwpBegin();
            if (step == "end") return MwpEnd();
            if (sMwpSim == null || sMwpSim.HasBeenDestroyed) throw new McpException("memorywait_play: no Sim, begin first");
            if (step == "build")
            {
                if (SubState() != "BuildModeState") throw new McpException("memorywait_play build: not in build mode but " + SubState());
                sMwpUsed.Add(MwpFreeSkill());
                MwpMark(kMwfOnce);
                MwpLevel(1);
                return MwpLine("memorywait play: learned a skill in build mode, " + MwpCount(kMwpLearn));
            }
            RequireLive();
            if (sMwpUsed.Count == 0) throw new McpException("memorywait_play: build first");
            float min = SimClock.ElapsedTime(TimeUnit.Minutes, sMwpAt);
            switch (step)
            {
                case "again":
                    if (min < 2f) return MwpLine("memorywait play: too early, " + (int)min + " min since the build mode", min);
                    MwpSkill().ResetStats();
                    MwpLevel(1);
                    return MwpLine("memorywait play: learned the skill again in live mode", min);
                case "once": return MwpVerdict("memoryonceback", kMwfOnce, kMwpLearn, min, true);
                case "raise":
                    MwpMark(kMwfFlush);
                    MwpLevel(5);
                    return MwpLine("memorywait play: skill at level " + MwpSkill().SkillLevel);
                case "wait": return MwpVerdict("memorywaitflush", kMwfFlush, kMwpLevel5, min, min >= 8f);
            }
            throw new McpException("memorywait_play: step begin, build, again, once, raise, wait or end");
        }

        static object MwpBegin()
        {
            RequireLive();
            Sim s = PlumbBob.SelectedActor;
            if (s == null || s.LifeEventManager == null || s.LifeEventManager.HasReachedMaximumLimit()) throw new McpException("memorywait_play: no selected Sim with room for memories");
            sMwpSim = s;
            sMwpUsed.Clear();
            uint was;
            if (!sMwpOption.HasValue && OptionsModel.GetOptionSetting("EnableMemories", out was)) sMwpOption = was;
            MwpOption(1u);
            return MwpLine("memorywait play: memories " + OptionsModel.GetMemoryMode());
        }

        static object MwpEnd()
        {
            if (sMwpSim != null && !sMwpSim.HasBeenDestroyed)
                foreach (SkillNames n in sMwpUsed) { Skill k = sMwpSim.SkillManager.GetElement(n); if (k != null) k.ResetStats(); }
            if (sMwpOption.HasValue) MwpOption(sMwpOption.Value);
            sMwpOption = null; sMwpSim = null; sMwpUsed.Clear();
            return MwpLine("memorywait play: put back");
        }

        // The option alone is read at start-up and at a change in the options window only: EA's own reader is called.
        static void MwpOption(uint value)
        {
            OptionsModel.SetOptionSetting("EnableMemories", value);
            sMwfT.GetMethod("CheckOptions", kMwfAll).Invoke(null, null);
        }

        static SkillNames MwpFreeSkill()
        {
            foreach (SkillNames n in sMwpSkills)
            {
                int hidden, shown;
                MwpRecords(kMwpLearn, n, out hidden, out shown);
                if (hidden + shown > 0) continue;
                MwpRecords(kMwpLevel5, n, out hidden, out shown);
                if (hidden + shown == 0 && sMwpSim.SkillManager.GetSkillLevel(n) <= 0 && sMwpSim.SkillManager.AddElement(n) != null) return n;
            }
            throw new McpException("memorywait_play: the Sim has every skill of the list");
        }

        static SkillNames MwpName() { return sMwpUsed[sMwpUsed.Count - 1]; }
        static Skill MwpSkill() { return sMwpSim.SkillManager.GetElement(MwpName()); }
        static void MwpLevel(int level)
        {
            if (!MwpSkill().ForceSkillLevelUp(level)) throw new McpException("memorywait_play: the skill does not reach level " + level);
        }

        static int[] MwpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMwfOnce + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void MwpMark(int would)
        {
            int[] c = MwpCounters();
            sMwpAt = SimClock.CurrentTime();
            sMwpWould = c[would]; sMwpFixed = c[would + 1];
        }

        static void MwpRecords(uint id, SkillNames skill, out int hidden, out int shown)
        {
            hidden = 0; shown = 0;
            IDictionary all = (IDictionary)MwfGet(sMwpSim.LifeEventManager, "mLifeEvents");
            if (!all.Contains(id)) return;  // the game's Mono throws for a missing key
            IList list = all[id] as IList;
            if (list == null) return;
            foreach (object e in list)
            {
                ActiveNodeBase.NodeSubject about = sMwfE.GetProperty("Subject", kMwfAll).GetValue(e, null) as ActiveNodeBase.NodeSubject;
                if (about == null || (SkillNames)about.EnumValue != skill) continue;
                if (MwfShown(e)) shown++; else hidden++;
            }
        }

        static string MwpCount(uint id)
        {
            int hidden, shown;
            MwpRecords(id, MwpName(), out hidden, out shown);
            return "records hidden " + hidden + ", shown " + shown;
        }

        // The counters show that the alarm's own pass ran (nothing here calls it).
        static object MwpVerdict(string sw, int would, uint id, float min, bool ready)
        {
            int hidden, shown;
            MwpRecords(id, MwpName(), out hidden, out shown);
            int[] c = MwpCounters();
            int w = c[would] - sMwpWould, f = c[would + 1] - sMwpFixed;
            bool on = ModOn(sw) == true;
            string verdict = !ready ? "WAITING" : !on && hidden == 1 && shown == 0 && w > 0 && f == 0 ? "BROKEN" : on && shown == 1 && hidden == 0 && f > 0 ? "FIXED" : "NOBUG";
            return MwpLine(sw + " play (switch " + (on ? "on" : "off") + "): after " + (int)min + " min records hidden " + hidden + ", shown " + shown
                + "; would " + w + ", fixed " + f + "; verdict: " + verdict, min);
        }

        static object MwpLine(string line) { return MwpLine(line, 0f); }
        static object MwpLine(string line, float minutes)
        {
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            r["minutes"] = (int)minutes;
            return r;
        }
    }
}
