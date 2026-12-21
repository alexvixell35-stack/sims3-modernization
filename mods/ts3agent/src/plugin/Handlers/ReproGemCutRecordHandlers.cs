using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // Forced repro step of gemcutrecord (ts3fixes GemCutRecord.cs, docs/2123; repro gemcutrecord-forced).
    public static partial class Handlers
    {
        static void RegisterReproGemCutRecord()
        {
            Dispatcher.Register("repro_gemcutrecord", ReproGemCutRecord);
        }

        // repro_gemcutrecord {sim?: "active", value?: 100}: the tail of EA's Gem+GetCut.MailedSuccesfully on the Sim, in EA's
        // order and in one sim tick: Collecting = SkillManager.AddElement(Collecting), Collecting.GemCut(), then
        // Collecting.UpdateGemRecords(guid, value * cut.Multiplier, cut.Name) (EA passes gem.Value, which CutGem already
        // multiplied, times the multiplier again). guid: a gem the Sim's journal already holds (mGemData), else the first
        // RockGemMetalBase.sData entry; cut: the first RockGemMetalBase.sCutData entry with a multiplier other than 1. Real
        // game state only; the gemcutrecord switches are flipped by the repro's patches steps.
        // Answer: "gemcutrecord: sim=<name> guid=<g> cut=<name> x<m> passed=<v> record <before> -> <after> (in journal: yes|no)".
        static object ReproGemCutRecord(Args a)
        {
            RequireLive();
            Sim s = Util.FindSim(a.Has("sim") ? a : new Args(new Dictionary<string, object> { { "sim", "active" } }), "sim");
            Collecting col = s.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
            if (col == null) throw new McpException("repro_gemcutrecord: " + s.FullName + " has no Collecting skill");
            RockGemMetalBase.CutData cut = null;
            if (RockGemMetalBase.sCutData != null)
                foreach (RockGemMetalBase.CutData c in RockGemMetalBase.sCutData)
                    if (c != null && c.Multiplier > 0f && Math.Abs(c.Multiplier - 1f) > 0.01f) { cut = c; break; }
            if (cut == null) throw new McpException("repro_gemcutrecord: no gem cut with a multiplier other than 1 (RockGemMetalBase.sCutData)");
            FieldInfo gf = typeof(Collecting).GetField("mGemData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            IDictionary gems = gf == null ? null : gf.GetValue(col) as IDictionary;
            RockGemMetal guid = default(RockGemMetal);
            bool inJournal = false;
            if (gems != null) foreach (object k in gems.Keys) { guid = (RockGemMetal)k; inJournal = true; break; }
            if (!inJournal)
            {
                if (RockGemMetalBase.sData == null) throw new McpException("repro_gemcutrecord: RockGemMetalBase.sData is empty");
                foreach (RockGemMetal k in RockGemMetalBase.sData.Keys) { guid = k; break; }
            }
            float value = (float)a.Double("value", 100.0);
            float passed = value * cut.Multiplier;
            string before = RgcRecord(gems, guid);
            col.GemCut();
            col.UpdateGemRecords(guid, passed, cut.Name);
            return "gemcutrecord: sim=" + s.FullName + " guid=" + guid + " cut=" + cut.Name + " x" + cut.Multiplier + " passed=" + passed
                + " record " + before + " -> " + RgcRecord(gems, guid) + " (in journal: " + (inJournal ? "yes" : "no") + ")";
        }

        static string RgcRecord(IDictionary gems, RockGemMetal guid)
        {
            if (gems == null || !gems.Contains(guid) || gems[guid] == null) return "none";
            object g = gems[guid];
            FieldInfo f = g.GetType().GetField("mostExpensiveCutValue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return f == null ? "?" : Convert.ToString(f.GetValue(g));
        }
    }
}
