using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // computerwhizchess harness check (docs/2910). run and result only read; afterload puts the modifiers back, genius
    // uses a Sim of its own.
    public static partial class Fixes
    {
        // ChessBonusCheck run: decision rows (sign of EA's add / undo, what is left after Run) and the counters.
        //   result  one line "computerwhizchess result (leak on|off): undone 30660=, would 30661=, sibling undone 30662=,
        //           sibling would 30663=, errors 30666=" (also to ts3native.log for the queue's logRequire)
        //   afterload  SUMS ONLY, no save is made: EA's bonus added, the list of open watches emptied as a restart does, EA's undo,
        //           then the end of Run. The modifier must be what it was before. That the action itself comes through a save is
        //           not shown here: tools/waiting-hook-locals.ts must name no Chb method on the built dll.
        //   genius  a Genius who reaches Logic 1 during a computer chess game gets a lasting +0.5 from EA's own level-1 code, the
        //           same amount as the chess bonus: it must stay after a normal game and after a reset one.
        public static object ChessBonusCheck(string what)
        {
            int[] c = PatchCounters();
            bool leak = ShortcutOn("chessbonusleak");
            string counters = "undone 30660=" + c[kChbChessUndo] + ", would 30661=" + c[kChbChessWould] + ", sibling undone 30662=" + c[kChbSibUndo]
                + ", sibling would 30663=" + c[kChbSibWould] + ", errors 30666=" + c[kChbErrors];
            string head = "computerwhizchess result (leak " + (leak ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = head + counters;
                DiagLine(line);
                return line;
            }
            if (what == "afterload") return ChbAfterLoad(leak);
            if (what == "genius") return ChbGenius(leak);
            if (what != "run") return "computerwhizchess <run|result|afterload|genius>";
            bool rows = ChbSign(0.5f, 0.5f) == 1 && ChbSign(-0.5f, 0.5f) == -1 && ChbSign(0.25f, 0.5f) == 0 && ChbSign(1.5f, 1.5f) == 1
                && ChbLeft(1, 0.5f) == 0.5f && ChbLeft(0, 0.5f) == 0f && ChbLeft(2, 0.5f) == 1f && ChbLeft(-1, 0.5f) == -0.5f;
            return "computerwhizchess check (leak " + (leak ? "on" : "off") + "): rows=" + rows
                + ", watches open=" + sChbWatches.Count + "; " + counters;
        }

        static string ChbShow(float v) { return Math.Abs(v) < 0.001f ? "0" : v.ToString("0.###"); }  // no "-0"

        static object ChbAfterLoad(bool leak)
        {
            Sim sim = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.SkillManager != null) { sim = s; break; }
            string head = "computerwhizchess afterload (leak " + (leak ? "on" : "off") + "): sums only, no save made; ";
            if (sim == null) { head += "skipped, no human Sim in the world; result: would 4 done 0"; DiagLine(head); return head; }
            string[] names = { "chess", "abacus", "mirror", "walker" };
            SkillNames[] skills = { SkillNames.Logic, SkillNames.Logic, SkillNames.Charisma, SkillNames.LearnToWalk };
            string line = head + sim.FullName, skip = null;
            int good = 0;
            SkillManager sm = sim.SkillManager;
            List<ChbWatch> open = new List<ChbWatch>(sChbWatches);  // games that run now: put back at the end
            try
            {
                for (int i = 0; i < names.Length && skip == null; i++)
                {
                    float amount = i == 0 ? kChbChessAmount : kChbToddlerAmount, before = sm.GetSkillGainModifier(skills[i]), during, left;
                    int net;
                    sChbWatches.Clear();
                    try
                    {
                        SkillManager kept = ChbBegin(sim, skills[i], amount, i == 0);
                        ChbWatch w = ChbFind(sm, skills[i]);
                        if (kept == null || w == null) { skip = names[i] + ": no watch opened"; break; }
                        ChbEaChange(sm, skills[i], amount);      // EA's add
                        net = w.Net;
                        during = sm.GetSkillGainModifier(skills[i]) - before;
                        ChbWorldQuit(null, null);                // the restart
                        ChbEaChange(sm, skills[i], -amount);     // EA's undo in the resumed frame
                        ChbEnd(kept, skills[i]);                 // our finally in the resumed frame
                        left = sm.GetSkillGainModifier(skills[i]) - before;
                    }
                    finally
                    {
                        float d = sm.GetSkillGainModifier(skills[i]) - before;
                        sChbWatches.Clear();
                        if (d != 0f) sm.ChangeSkillGainModifier(skills[i], -d);
                    }
                    if (net != 1) { skip = names[i] + ": EA's add not counted, the hook is not in (net " + net + ")"; break; }
                    if (Math.Abs(during - amount) < 0.001f && Math.Abs(left) < 0.001f) good++;
                    line += "; " + names[i] + " during +" + during.ToString("0.###") + " left " + ChbShow(left);
                }
            }
            finally
            {
                sChbWatches.Clear();
                sChbWatches.AddRange(open);
            }
            if (skip != null) line += "; skipped, " + skip;
            else line += "; verdict: " + (good == names.Length ? "FIXED" : "BROKEN");
            line += "; result: would " + names.Length + " done " + good;
            DiagLine(line);
            return line;
        }

        static object ChbGenius(bool leak)
        {
            string line = "computerwhizchess genius (leak " + (leak ? "on" : "off") + "): ", skip = null;
            int good = 0;
            Sim near = null, s = null;
            // The game's data sets 1.3, so the share is +0.3 and cannot be taken for the chess bonus. The check sets 1.5, as a tuning mod could, and puts it back.
            FieldInfo tuned = typeof(TraitTuning).GetField("kGeniusTraitSimSkillMultiplier", BindingFlags.Static | BindingFlags.NonPublic);
            object was = tuned == null ? null : tuned.GetValue(null);
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman) { near = x; break; }
            try
            {
                if (!leak) skip = "the switch is off";
                else if (tuned == null) skip = "the Genius value was not found";
                else if (near == null) skip = "no human Sim in the world";
                else if (PizzaDelivery.Instance == null) skip = "no pizza service to make a Sim with";
                else
                {
                    SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                    s = d == null ? null : PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
                    if (s == null || s.SkillManager == null || s.TraitManager == null) skip = "no Sim made";
                }
                if (skip == null)
                {
                    SkillManager sm = s.SkillManager;
                    s.TraitManager.RemoveAllElements();  // a full list refuses the trait silently
                    s.TraitManager.AddElement(TraitNames.Genius);
                    if (!s.TraitManager.HasElement(TraitNames.Genius)) skip = "Genius was refused";
                    else if (sm.GetElement(SkillNames.Logic) != null) skip = "the new Sim knows Logic already";
                    else
                    {
                        float before = sm.GetSkillGainModifier(SkillNames.Logic);
                        SkillManager kept = ChbBegin(s, SkillNames.Logic, kChbChessAmount, true);
                        ChbWatch w = ChbFind(sm, SkillNames.Logic);
                        if (kept == null || w == null) skip = "no watch opened";
                        else
                        {
                            tuned.SetValue(null, 1f + kChbChessAmount);
                            Skill logic = sm.AddElement(SkillNames.Logic);  // PlayChess.Run's first line
                            if (logic != null && logic.SkillLevel < 1) logic.ForceSkillLevelUp(1);  // EA's UpdateProgress, SkillLeveledUp: the share
                            int level = logic == null ? -1 : logic.SkillLevel;
                            float share = sm.GetSkillGainModifier(SkillNames.Logic) - before;
                            int byShare = w.Net;
                            ChbEaChange(sm, SkillNames.Logic, kChbChessAmount);
                            int byGame = w.Net;
                            ChbEaChange(sm, SkillNames.Logic, -kChbChessAmount);
                            ChbEnd(kept, SkillNames.Logic);
                            float normal = sm.GetSkillGainModifier(SkillNames.Logic) - before;
                            kept = ChbBegin(s, SkillNames.Logic, kChbChessAmount, true);
                            ChbEaChange(sm, SkillNames.Logic, kChbChessAmount);
                            ChbEnd(kept, SkillNames.Logic);  // reset: no undo by EA
                            float reset = sm.GetSkillGainModifier(SkillNames.Logic) - before;
                            line += "Logic " + level + ", share +" + share.ToString("0.###") + " counted " + byShare + ", chess add counted " + (byGame - byShare)
                                + ", kept after a game +" + normal.ToString("0.###") + ", after a reset +" + reset.ToString("0.###");
                            if (level != 1) skip = "Logic did not come to level 1";
                            else if (ChbSign(share, kChbChessAmount) != 1) skip = "the share is not the chess amount, nothing to mix up";
                            else if (byGame - byShare != 1) skip = "the chess add was not counted, the hook is not in";
                            else
                            {
                                if (byShare == 0 && Math.Abs(normal - share) < 0.001f) good++;
                                if (Math.Abs(reset - share) < 0.001f) good++;
                                line += "; verdict: " + (good == 2 ? "FIXED" : "BROKEN");
                            }
                        }
                    }
                }
            }
            finally
            {
                if (tuned != null) tuned.SetValue(null, was);
                if (s != null)
                {
                    SkillManager sm = s.SkillManager;
                    for (int i = sChbWatches.Count - 1; i >= 0; i--) if (sChbWatches[i].Sm == sm) sChbWatches.RemoveAt(i);
                    SimDescription d = s.SimDescription;
                    s.Destroy();
                    if (d != null) d.Dispose();
                }
            }
            if (skip != null) line += (line.EndsWith(": ") ? "" : "; ") + "skipped, " + skip;
            line += "; result: would 2 done " + good;
            DiagLine(line);
            return line;
        }
    }
}
