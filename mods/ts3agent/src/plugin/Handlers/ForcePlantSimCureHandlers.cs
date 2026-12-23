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
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // Forced repros for docs/7101 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   plantcurepays_force: an NPC with the PlantSim infection and money, and a science lab or college; trigger runs EA's cure inside the
    //                        building (one minute long for the test). BROKEN = cured for nothing.
    //   plantcurehair_force: an NPC PlantSim whose stored hairstyle is its own; trigger cures it. BROKEN = an outfit with other hair.
    //   plantcureborn_force: an NPC PlantSim with green skin and no stored look, as one born from a fruit; trigger cures it.
    //                        BROKEN = the palest skin.
    //   cureplant_force:     an NPC with the PlantSim infection; trigger gives it EA's Feeling Cured moodlet. BROKEN = still infected.
    // undo cures the NPC, puts its skin back, and gives its household the money it had.
    public static partial class Handlers
    {
        static void RegisterForcePlantSimCure()
        {
            Dispatcher.Register("plantcurepays_force", delegate (Args a) { return PcfqRun(a, 0); });
            Dispatcher.Register("plantcurehair_force", delegate (Args a) { return PcfqRun(a, 1); });
            Dispatcher.Register("plantcureborn_force", delegate (Args a) { return PcfqRun(a, 2); });
            Dispatcher.Register("cureplant_force", delegate (Args a) { return PcfqRun(a, 3); });
        }

        static readonly string[] kPcfqSwitch = { "plantcurepays", "plantcurehair", "plantcureborn", "cureplant" };
        static readonly int[] kPcfqWould = { 60020, 60023, 60026, 60029 };
        const BindingFlags kPcfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPcfqBase;
        static bool sPcfqSet;
        // An adult human NPC on a lot, without an occult; made a PlantSim for the test (no outfit is changed).
        static Sim PcfqPick(bool plant, Dictionary<string, object> r, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsAlien && s.Service == null && s.SimDescription.AssignedRole == null
                    && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.LotHome != null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (plant && !s.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) continue;
                    r["sim" + (not == null ? "" : "2")] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or University Life is not installed)");
        }

        static void PcfqDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.PlantSim)) s.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
        }

        delegate bool PcfqInside();
        static Sim sPcfqSim;
        static RabbitHole sPcfqPlace;
        static ResourceKey sPcfqSkin, sPcfqHair;
        static float sPcfqIndex;
        static int sPcfqFunds, sPcfqAfter, sPcfqLength, sPcfqOther, sPcfqOutfits;
        static bool sPcfqDone, sPcfqCured, sPcfqSkinSet;
        static string sPcfqError;

        static FieldInfo PcfqField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kPcfqAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            return f;
        }

        // EA's naked key of the hair in an outfit
        static ResourceKey PcfqHairOf(SimOutfit o)
        {
            foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.Hair) return OutfitUtils.GetNakedKey(p);
            return ResourceKey.kInvalidResourceKey;
        }

        static readonly OutfitCategories[] kPcfqCats = { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Athletic };

        static void PcfqCure()
        {
            try { sPcfqCured = ((PcfqInside)Delegate.CreateDelegate(typeof(PcfqInside), ScienceLab.CurePlantSim.Singleton.CreateInstance(sPcfqPlace, sPcfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true),
                typeof(ScienceLab.CurePlantSim).GetMethod("InRabbitHole", kPcfqAll)))(); }  // bind-ok: EA's concrete method
            catch (Exception e) { sPcfqError = e.GetType().Name + ": " + e.Message; }
            sPcfqAfter = sPcfqSim.FamilyFunds;
            sPcfqDone = true;
        }

        static object PcfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kPcfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PcfqUndo(); sPcfqSet = true; PcfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPcfqSet; PcfqUndo(); return r; }
            if (!sPcfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPcfqBase = (int[])c.Clone(); PcfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPcfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPcfqWould[part];
            int would = c[ws] - sPcfqBase[ws], fixd = c[ws + 1] - sPcfqBase[ws + 1], err = c[ws + 2] - sPcfqBase[ws + 2];
            bool bug;
            string detail = PcfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PcfqSetup(int part, Dictionary<string, object> r)
        {
            sPcfqSim = PcfqPick(part == 1, r, null);
            SimDescription d = sPcfqSim.SimDescription;
            if (part == 0 || part == 3)
            {
                sPcfqSim.BuffManager.AddElement(BuffNames.BotinitusMinorous, Origin.None);
                if (!sPcfqSim.BuffManager.HasElement(BuffNames.BotinitusMinorous)) throw new McpException("the infection moodlet was refused");
            }
            if (part == 0)
            {
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != null && h.InWorld && (h is ScienceLab || h is CollegeOfScience)) { sPcfqPlace = h; break; }
                if (sPcfqPlace == null) throw new McpException("plantcurepays_force: no science lab in this world");
                sPcfqFunds = sPcfqSim.FamilyFunds;
                sPcfqSim.ModifyFunds(10000);
            }
            if (part == 1)
            {
                sPcfqHair = PcfqHairOf(d.GetOutfit(OutfitCategories.Everyday, 0));
                if (sPcfqHair == ResourceKey.kInvalidResourceKey) throw new McpException("plantcurehair_force: the NPC has no hair part");
                PcfqField(typeof(OccultPlantSim), "mOldHairStyle").SetValue(d.OccultManager.GetOccultType(OccultTypes.PlantSim), sPcfqHair);  // what EA stores when a Sim turns
            }
            if (part == 2)
            {
                sPcfqSkin = d.SkinToneKey; sPcfqIndex = d.SkinToneIndex; sPcfqSkinSet = true;
                d.SetSkinToneForAllOutfits(d.Age, CASSkinTones.GreenSkinTone, 0.7f);
                if (!sPcfqSim.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) throw new McpException("plantcureborn_force: could not make the NPC a PlantSim");
            }
        }

        static void PcfqTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sPcfqSim.SimDescription;
            if (part == 0)
            {
                FieldInfo len = PcfqField(typeof(ScienceLab.CurePlantSim), "kInteractionLength");
                sPcfqLength = (int)len.GetValue(null);
                len.SetValue(null, 1);
                Simulator.AddObject(new OneShotFunctionTask(PcfqCure));
                return;
            }
            if (part == 3)
            {
                sPcfqSim.BuffManager.AddElement(BuffNames.FeelingCured, Origin.None);
                sPcfqCured = !sPcfqSim.BuffManager.HasElement(BuffNames.BotinitusMinorous) && !sPcfqSim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                return;
            }
            sPcfqSim.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
            foreach (OutfitCategories c in kPcfqCats)
                for (int i = 0; i < d.GetOutfitCount(c); i++) { sPcfqOutfits++; if (PcfqHairOf(d.GetOutfit(c, i)) != sPcfqHair) sPcfqOther++; }
        }

        static string PcfqRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (!sPcfqDone) throw new McpException("plantcurepays_force: the cure is still running");
                if (sPcfqError != null || !sPcfqCured) throw new McpException("plantcurepays_force: the cure did not finish: " + sPcfqError);
                bug = sPcfqAfter == sPcfqFunds + 10000;
                return "money before the cure " + (sPcfqFunds + 10000) + ", after it " + sPcfqAfter;
            }
            if (part == 1) { bug = sPcfqOther > 0; return "outfits " + sPcfqOutfits + ", with another hairstyle after the cure " + sPcfqOther; }
            if (part == 3) { bug = !sPcfqCured; return "infection left after the Cure moodlet " + bug; }
            SimDescription d = sPcfqSim.SimDescription;
            bug = d.SkinToneKey.InstanceId == (ulong)CASSkinTones.HumanSkinTone && d.SkinToneIndex == 0f;
            return "skin after the cure " + d.SkinToneKey.InstanceId + " shade " + d.SkinToneIndex;
        }

        static void PcfqUndo()
        {
            if (sPcfqLength > 0) { PcfqField(typeof(ScienceLab.CurePlantSim), "kInteractionLength").SetValue(null, sPcfqLength); sPcfqLength = 0; }
            PcfqDrop(sPcfqSim);
            if (sPcfqSim != null && !sPcfqSim.HasBeenDestroyed)
            {
                if (sPcfqSim.BuffManager.HasElement(BuffNames.BotinitusMinorous)) sPcfqSim.BuffManager.RemoveElement(BuffNames.BotinitusMinorous);
                sPcfqSim.InteractionQueue.CancelAllInteractionsByType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                sPcfqSim.BuffManager.RemoveElement(BuffNames.FeelingCured);
                if (sPcfqPlace != null) sPcfqSim.ModifyFunds(sPcfqFunds - sPcfqSim.FamilyFunds);
                if (sPcfqSkinSet) sPcfqSim.SimDescription.SetSkinAndHairForAllOutfits(sPcfqSim.SimDescription.Age, sPcfqSkin, sPcfqIndex, ResourceKey.kInvalidResourceKey, false, null);
            }
            sPcfqSim = null; sPcfqPlace = null; sPcfqDone = false; sPcfqCured = false; sPcfqSkinSet = false; sPcfqError = null; sPcfqOther = 0; sPcfqOutfits = 0;
            sPcfqSet = false; sPcfqBase = null;
        }
    }
}
