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
            Dispatcher.Register("plantcurepays_force", delegate (Args a) { return PcfRun(a, 0); });
            Dispatcher.Register("plantcurehair_force", delegate (Args a) { return PcfRun(a, 1); });
            Dispatcher.Register("plantcureborn_force", delegate (Args a) { return PcfRun(a, 2); });
            Dispatcher.Register("cureplant_force", delegate (Args a) { return PcfRun(a, 3); });
        }

        static readonly string[] kPcfSwitch = { "plantcurepays", "plantcurehair", "plantcureborn", "cureplant" };
        static readonly int[] kPcfWould = { 60020, 60023, 60026, 60029 };
        const BindingFlags kPcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPcfBase;
        static bool sPcfSet;
        // An adult human NPC on a lot, without an occult; made a PlantSim for the test (no outfit is changed).
        static Sim PcfPick(bool plant, Dictionary<string, object> r, Sim not)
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

        static void PcfDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.OccultManager.HasOccultType(OccultTypes.PlantSim)) s.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
        }

        delegate bool PcfInside();
        static Sim sPcfSim;
        static RabbitHole sPcfPlace;
        static ResourceKey sPcfSkin, sPcfHair;
        static float sPcfIndex;
        static int sPcfFunds, sPcfAfter, sPcfLength, sPcfOther, sPcfOutfits;
        static bool sPcfDone, sPcfCured, sPcfSkinSet;
        static string sPcfError;

        static FieldInfo PcfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kPcfAll);
            if (f == null) throw new McpException("not found: " + t.Name + "." + name);
            return f;
        }

        // EA's naked key of the hair in an outfit
        static ResourceKey PcfHairOf(SimOutfit o)
        {
            foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.Hair) return OutfitUtils.GetNakedKey(p);
            return ResourceKey.kInvalidResourceKey;
        }

        static readonly OutfitCategories[] kPcfCats = { OutfitCategories.Everyday, OutfitCategories.Formalwear, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Athletic };

        static void PcfCure()
        {
            try { sPcfCured = ((PcfInside)Delegate.CreateDelegate(typeof(PcfInside), ScienceLab.CurePlantSim.Singleton.CreateInstance(sPcfPlace, sPcfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true),
                typeof(ScienceLab.CurePlantSim).GetMethod("InRabbitHole", kPcfAll)))(); }  // bind-ok: EA's concrete method
            catch (Exception e) { sPcfError = e.GetType().Name + ": " + e.Message; }
            sPcfAfter = sPcfSim.FamilyFunds;
            sPcfDone = true;
        }

        static object PcfRun(Args a, int part)
        {
            RequireLive();
            string sw = kPcfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PcfUndo(); sPcfSet = true; PcfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPcfSet; PcfUndo(); return r; }
            if (!sPcfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPcfBase = (int[])c.Clone(); PcfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPcfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPcfWould[part];
            int would = c[ws] - sPcfBase[ws], fixd = c[ws + 1] - sPcfBase[ws + 1], err = c[ws + 2] - sPcfBase[ws + 2];
            bool bug;
            string detail = PcfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PcfSetup(int part, Dictionary<string, object> r)
        {
            sPcfSim = PcfPick(part == 1, r, null);
            SimDescription d = sPcfSim.SimDescription;
            if (part == 0 || part == 3)
            {
                sPcfSim.BuffManager.AddElement(BuffNames.BotinitusMinorous, Origin.None);
                if (!sPcfSim.BuffManager.HasElement(BuffNames.BotinitusMinorous)) throw new McpException("the infection moodlet was refused");
            }
            if (part == 0)
            {
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != null && h.InWorld && (h is ScienceLab || h is CollegeOfScience)) { sPcfPlace = h; break; }
                if (sPcfPlace == null) throw new McpException("plantcurepays_force: no science lab in this world");
                sPcfFunds = sPcfSim.FamilyFunds;
                sPcfSim.ModifyFunds(10000);
            }
            if (part == 1)
            {
                sPcfHair = PcfHairOf(d.GetOutfit(OutfitCategories.Everyday, 0));
                if (sPcfHair == ResourceKey.kInvalidResourceKey) throw new McpException("plantcurehair_force: the NPC has no hair part");
                PcfField(typeof(OccultPlantSim), "mOldHairStyle").SetValue(d.OccultManager.GetOccultType(OccultTypes.PlantSim), sPcfHair);  // what EA stores when a Sim turns
            }
            if (part == 2)
            {
                sPcfSkin = d.SkinToneKey; sPcfIndex = d.SkinToneIndex; sPcfSkinSet = true;
                d.SetSkinToneForAllOutfits(d.Age, CASSkinTones.GreenSkinTone, 0.7f);
                if (!sPcfSim.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) throw new McpException("plantcureborn_force: could not make the NPC a PlantSim");
            }
        }

        static void PcfTrigger(int part, Dictionary<string, object> r)
        {
            SimDescription d = sPcfSim.SimDescription;
            if (part == 0)
            {
                FieldInfo len = PcfField(typeof(ScienceLab.CurePlantSim), "kInteractionLength");
                sPcfLength = (int)len.GetValue(null);
                len.SetValue(null, 1);
                Simulator.AddObject(new OneShotFunctionTask(PcfCure));
                return;
            }
            if (part == 3)
            {
                sPcfSim.BuffManager.AddElement(BuffNames.FeelingCured, Origin.None);
                sPcfCured = !sPcfSim.BuffManager.HasElement(BuffNames.BotinitusMinorous) && !sPcfSim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                return;
            }
            sPcfSim.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
            foreach (OutfitCategories c in kPcfCats)
                for (int i = 0; i < d.GetOutfitCount(c); i++) { sPcfOutfits++; if (PcfHairOf(d.GetOutfit(c, i)) != sPcfHair) sPcfOther++; }
        }

        static string PcfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (!sPcfDone) throw new McpException("plantcurepays_force: the cure is still running");
                if (sPcfError != null || !sPcfCured) throw new McpException("plantcurepays_force: the cure did not finish: " + sPcfError);
                bug = sPcfAfter == sPcfFunds + 10000;
                return "money before the cure " + (sPcfFunds + 10000) + ", after it " + sPcfAfter;
            }
            if (part == 1) { bug = sPcfOther > 0; return "outfits " + sPcfOutfits + ", with another hairstyle after the cure " + sPcfOther; }
            if (part == 3) { bug = !sPcfCured; return "infection left after the Cure moodlet " + bug; }
            SimDescription d = sPcfSim.SimDescription;
            bug = d.SkinToneKey.InstanceId == (ulong)CASSkinTones.HumanSkinTone && d.SkinToneIndex == 0f;
            return "skin after the cure " + d.SkinToneKey.InstanceId + " shade " + d.SkinToneIndex;
        }

        static void PcfUndo()
        {
            if (sPcfLength > 0) { PcfField(typeof(ScienceLab.CurePlantSim), "kInteractionLength").SetValue(null, sPcfLength); sPcfLength = 0; }
            PcfDrop(sPcfSim);
            if (sPcfSim != null && !sPcfSim.HasBeenDestroyed)
            {
                if (sPcfSim.BuffManager.HasElement(BuffNames.BotinitusMinorous)) sPcfSim.BuffManager.RemoveElement(BuffNames.BotinitusMinorous);
                sPcfSim.InteractionQueue.CancelAllInteractionsByType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                sPcfSim.BuffManager.RemoveElement(BuffNames.FeelingCured);
                if (sPcfPlace != null) sPcfSim.ModifyFunds(sPcfFunds - sPcfSim.FamilyFunds);
                if (sPcfSkinSet) sPcfSim.SimDescription.SetSkinAndHairForAllOutfits(sPcfSim.SimDescription.Age, sPcfSkin, sPcfIndex, ResourceKey.kInvalidResourceKey, false, null);
            }
            sPcfSim = null; sPcfPlace = null; sPcfDone = false; sPcfCured = false; sPcfSkinSet = false; sPcfError = null; sPcfOther = 0; sPcfOutfits = 0;
            sPcfSet = false; sPcfBase = null;
        }
    }
}
