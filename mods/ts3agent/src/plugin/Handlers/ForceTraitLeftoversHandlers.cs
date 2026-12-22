using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6802 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   traitmoodletend_force: an NPC gets Night Owl and Past Bed Time, then loses the trait through EA's RemoveTrait. BROKEN = the
    //                          moodlet stays.
    //   skepticskill_force:    an NPC with Spellcraft gains Supernatural Skeptic and loses it again. BROKEN = the skill's gain
    //                          modifier never changed.
    // An NPC with all its traits gives one up for the test. undo takes everything back.
    public static partial class Handlers
    {
        static readonly string[] kTlfSwitch = { "traitmoodletend", "skepticskill" };
        const int kTlfFirst = 57040;  // would / fixed / errors, three slots a switch

        static void RegisterForceTraitLeftovers()
        {
            Dispatcher.Register("traitmoodletend_force", delegate (Args a) { return ForceTlf(a, 0); });
            Dispatcher.Register("skepticskill_force", delegate (Args a) { return ForceTlf(a, 1); });
        }

        static Sim sTlfSim;
        static Trait sTlfGiven, sTlfRemoved;
        static bool sTlfSkill, sTlfBroken, sTlfOk;
        static string sTlfDetail;
        static int[] sTlfBase;

        static int[] TlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57045) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim TlfPick(TraitNames without)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsEP11Bot && s.Service == null && s.SimDescription.AssignedRole == null && s.BuffManager != null
                    && s.TraitManager != null && !s.TraitManager.HasElement(without) && !s.SkillManager.HasElement(SkillNames.Spellcraft)
                    && s.SkillManager.GetSkillGainModifier(SkillNames.Spellcraft) == 0f && !s.BuffManager.HasElement(BuffNames.PastBedTime)) return s;
            return null;
        }

        // Makes room for the trait if needed: one visible trait is given up until undo.
        static void TlfRoom(SimDescription d, TraitNames t)
        {
            if (d.TraitManager.CanAddTrait((ulong)t)) return;
            foreach (Trait x in new List<Trait>(d.TraitManager.List))
            {
                if (!x.IsVisible || x.IsReward || x.Guid == TraitNames.Ambitious) continue;
                d.RemoveTrait(x);
                if (d.TraitManager.CanAddTrait((ulong)t)) { sTlfRemoved = x; return; }
                d.AddTrait(x);
            }
            throw new McpException("force: " + d.FullName + " cannot take " + t);
        }

        static void TlfTrigger(int part)
        {
            SimDescription d = sTlfSim.SimDescription;
            sTlfGiven = TraitManager.GetTraitFromDictionary(part == 0 ? TraitNames.NightOwlTrait : TraitNames.SupernaturalSkeptic);
            if (sTlfGiven == null || !d.AddTrait(sTlfGiven)) throw new McpException("force: " + d.FullName + " did not get the trait");
            if (part == 0)
            {
                sTlfSim.BuffManager.AddElement(BuffNames.PastBedTime, Origin.FromNightOwlTrait);
                if (!sTlfSim.BuffManager.HasElement(BuffNames.PastBedTime)) throw new McpException("traitmoodletend_force: no Past Bed Time moodlet");
                d.RemoveTrait(sTlfGiven);
                bool stays = sTlfSim.BuffManager.HasElement(BuffNames.PastBedTime);
                sTlfBroken = stays; sTlfOk = !stays;
                sTlfDetail = "Night Owl lost, Past Bed Time still there " + stays;
                return;
            }
            float share = TraitTuning.SupernaturalSkepticTraitSpellcraftingSkillMultiplier - 1f;
            float with = d.SkillManager.GetSkillGainModifier(SkillNames.Spellcraft);
            d.RemoveTrait(sTlfGiven);
            float after = d.SkillManager.GetSkillGainModifier(SkillNames.Spellcraft);
            sTlfBroken = with == 0f && after == 0f; sTlfOk = Math.Abs(with - share) < 1e-4f && Math.Abs(after) < 1e-4f;
            sTlfDetail = "Spellcraft gain modifier in percent: with the trait " + (int)Math.Round(with * 100f) + ", after losing it " + (int)Math.Round(after * 100f);
        }

        static object ForceTlf(Args args, int part)
        {
            RequireLive();
            string sw = kTlfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sTlfSim != null; TlfUndo(); return r; }
            if (op == "setup")
            {
                TlfUndo();
                TraitNames t = part == 0 ? TraitNames.NightOwlTrait : TraitNames.SupernaturalSkeptic;
                Sim s = TlfPick(t);
                if (s == null) throw new McpException(sw + "_force: no adult NPC without the trait and Spellcraft in the world");
                sTlfSim = s;
                try
                {
                    TlfRoom(s.SimDescription, t);
                    if (part == 1) { sTlfSkill = true; if (s.SkillManager.AddElement(SkillNames.Spellcraft) == null) throw new McpException(sw + "_force: no Spellcraft skill"); }
                }
                catch (Exception) { TlfUndo(); throw; }
                r["sim"] = s.FullName;
                return r;
            }
            if (sTlfSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sTlfBase = (int[])TlfCounters().Clone();
                TlfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sTlfBase == null) throw new McpException(sw + "_force: run op trigger first");
            int[] c = TlfCounters();
            int ws = kTlfFirst + part * 3;
            int would = c[ws] - sTlfBase[ws], fixd = c[ws + 1] - sTlfBase[ws + 1], err = c[ws + 2] - sTlfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sTlfBroken ? "BROKEN" : fixd > 0 && would == 0 && sTlfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sTlfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void TlfUndo()
        {
            Sim s = sTlfSim;
            if (s != null && !s.HasBeenDestroyed)
            {
                SimDescription d = s.SimDescription;
                s.BuffManager.RemoveElement(BuffNames.PastBedTime);  // the picked Sim had none
                if (sTlfGiven != null && d.TraitManager.HasElement(sTlfGiven.Guid)) d.RemoveTrait(sTlfGiven);
                if (sTlfSkill) { d.SkillManager.RemoveElement(SkillNames.Spellcraft); d.SkillManager.ChangeSkillGainModifier(SkillNames.Spellcraft, -d.SkillManager.GetSkillGainModifier(SkillNames.Spellcraft)); }
                if (sTlfRemoved != null) d.AddTrait(sTlfRemoved);
            }
            sTlfSim = null; sTlfGiven = null; sTlfRemoved = null; sTlfSkill = false; sTlfBroken = false; sTlfOk = false; sTlfDetail = null; sTlfBase = null;
        }
    }
}
