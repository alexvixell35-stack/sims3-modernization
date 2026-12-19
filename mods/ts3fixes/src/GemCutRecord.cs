using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2123: gemcutrecord (+ gemcutrecordhh), default off. Rules in GemCutRecordCore.cs.
    //  [verified, ilspycmd Gem] both gem cut paths, Gem+GetCut.MailedSuccesfully (mail) and Gem+CutWithMachine.RunFromInventory
    //  (the cutting machine), cut the gem first (Gem.CutGem stores Cost * multiplier, and GameObject.Value reads that cost),
    //  then call Collecting.GemCut() and Collecting.UpdateGemRecords(guid, gem.Value * multiplier, cut name): the multiplier is
    //  applied twice, so the Collection Journal's "most valuable cut" record of a gem type shows the cut gem's value times
    //  the cut multiplier again. EA's other records pass the value as it is (ArcadeClawMachine: UpdateGemRecords(guid,
    //  gem.Value, ...); Collected: mostExpensiveCutValue = item.Value).
    //  Fix: GemCut() arms the Sim's Collecting skill for this sim tick; the next UpdateGemRecords of that skill in the same tick
    //  (both cut paths, no yield between the two calls) gets EA's value divided by the cut's multiplier once (looked up by the
    //  cut name EA passes: RockGemMetalBase.sCutData and Gem.sToughestCut). The claw machine never calls GemCut, so it is
    //  untouched. The record lives in the Sim's Collecting skill (household data): household Sims need gemcutrecordhh too.
    //  Counters: [10403] records corrected, [10404] cut records left doubled (switch off or Sim out of scope), [10405] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sGcrToughest = typeof(Gem).GetField("sToughestCut", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static Collecting sGcrArmed;
        static long sGcrArmTicks = -1;

        static bool GcrOn(SimDescription d)
        {
            if (!ShortcutOn("gemcutrecord")) return false;
            return ShortcutOn("gemcutrecordhh") || d == null || !IsPlayerDesc(d);
        }

        static void ApplyGemCutRecord()
        {
            if (sGcrToughest == null) AppliedLog().Add("gemcutrecord: not found: Gem.sToughestCut (records of that cut stay EA's)");
            Patch(typeof(Collecting), "GemCut", Type.EmptyTypes, typeof(GcrCutHook), "CutHook", "CutOrig");
            Patch(typeof(Collecting), "UpdateGemRecords", new Type[] { typeof(RockGemMetal), typeof(float), typeof(string) }, typeof(GcrRecordHook), "RecordHook", "RecordOrig");
        }

        // the multiplier of the cut EA names (-1: unknown, EA's number stays)
        static float GcrMultiplier(string cutName)
        {
            List<string> names = new List<string>();
            List<float> mults = new List<float>();
            List<RockGemMetalBase.CutData> cuts = RockGemMetalBase.sCutData;
            if (cuts != null) foreach (RockGemMetalBase.CutData c in cuts) if (c != null) { names.Add(c.Name); mults.Add(c.Multiplier); }
            RockGemMetalBase.CutData tough = sGcrToughest == null ? null : sGcrToughest.GetValue(null) as RockGemMetalBase.CutData;
            if (tough != null) { names.Add(tough.Name); mults.Add(tough.Multiplier); }
            return GemCutRecordCore.Multiplier(names.ToArray(), mults.ToArray(), cutName);
        }

        static float GcrValue(Collecting skill, float value, string cutName)
        {
            bool armed = skill != null && sGcrArmed == skill && sGcrArmTicks == SimClock.CurrentTicks;
            sGcrArmed = null;
            sGcrArmTicks = -1;
            if (!armed) return value;
            try
            {
                if (!GcrOn(skill.SkillOwner)) { PatchCounters()[10404]++; return value; }
                float m = GcrMultiplier(cutName);
                if (!(m > 0f)) return value;
                PatchCounters()[10403]++;
                return GemCutRecordCore.Record(value, m);
            }
            catch (Exception) { PatchCounters()[10405]++; return value; }
        }

        public class GcrCutHook
        {
            public void CutHook()
            {
                CutOrig();
                sGcrArmed = (Collecting)(object)this;
                sGcrArmTicks = SimClock.CurrentTicks;
            }
            public void CutOrig() { } // receives Collecting.GemCut's original body
        }

        public class GcrRecordHook
        {
            public void RecordHook(RockGemMetal guid, float value, string cutName)
            {
                RecordOrig(guid, GcrValue((Collecting)(object)this, value, cutName), cutName);
            }
            public void RecordOrig(RockGemMetal guid, float value, string cutName) { } // receives Collecting.UpdateGemRecords' original body
        }
    }
}
