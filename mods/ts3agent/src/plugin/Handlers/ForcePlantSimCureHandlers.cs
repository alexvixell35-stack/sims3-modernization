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
    //   plantcureborn_force: op run only, all in one command and simulated: an NPC PlantSim with green skin and no stored look, as one born
    //                        from a fruit before the fix, is cured and put back. The skin is read from the outfits: EA's cure does not
    //                        touch the one in the SimDescription. BROKEN = an outfit without a parent's skin (no parent: human, shade 0).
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
                    && !PcfqPaleParent(s.SimDescription) && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.LotHome != null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (plant && !s.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) continue;
                    r["sim" + (not == null ? "" : "2")] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or University Life is not installed)");
        }

        // A parent of shade 0 or a PlantSim parent could give the palest skin rightly, and the test could not tell.
        static bool PcfqPaleParent(SimDescription d)
        {
            if (d.Genealogy == null || d.Genealogy.Parents == null) return false;
            foreach (Sims3.Gameplay.Socializing.Genealogy g in d.Genealogy.Parents)
                if (g != null && g.SimDescription != null && (g.SimDescription.SkinToneIndex == 0f || g.SimDescription.IsPlantSim)) return true;
            return false;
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
        static GeneticColor[] sPcfqHairColors, sPcfqBeardColors;
        static GeneticColor sPcfqBodyHair, sPcfqBrows;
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

        static GeneticColor PcfqCopy(GeneticColor g)
        {
            if (g == null) return null;
            GeneticColor n = new GeneticColor();
            n.BaseColor = g.BaseColor; n.ActiveColor = g.ActiveColor; n.DyeColor = g.DyeColor;
            return n;
        }

        static GeneticColor[] PcfqCopy(GeneticColor[] g)
        {
            GeneticColor[] n = new GeneticColor[g.Length];
            for (int i = 0; i < n.Length; i++) n[i] = PcfqCopy(g[i]);
            return n;
        }

        // The occult holds no old look, as after a birth without the fix, whatever an earlier change left in the Sim's saved copy.
        static void PcfqForget(SimDescription d)
        {
            object o = d.OccultManager.GetOccultType(OccultTypes.PlantSim);
            FieldInfo skin = PcfqField(typeof(OccultPlantSim), "mOldSkinToneKey"), index = PcfqField(typeof(OccultPlantSim), "mOldSkinIndex");
            skin.SetValue(o, ResourceKey.kInvalidResourceKey);
            index.SetValue(o, 0f);
            PcfqField(typeof(OccultPlantSim), "mOldHairStyle").SetValue(o, ResourceKey.kInvalidResourceKey);
            PcfqField(typeof(OccultPlantSim), "mOldHairColor").SetValue(o, new Color[4]);
            if ((ResourceKey)skin.GetValue(o) != ResourceKey.kInvalidResourceKey || (float)index.GetValue(o) != 0f) throw new McpException("plantcureborn_force: setup: the stored skin was not cleared");
            CASPlantSimData data = d.SupernaturalData as CASPlantSimData;
            if (data == null) return;
            data.OriginalSkinToneKey = ResourceKey.kInvalidResourceKey; data.OriginalSkinToneIndex = 0f; data.OriginalHairStyleKey = ResourceKey.kInvalidResourceKey;
            for (int i = 0; i < 4; i++) data.OriginalHairColor[i] = new Color(0u);
        }

        // Outfits with a skin the Sim cannot have by birth: not a parent's, or without a usable parent not human or of shade 0 (EA's fallback).
        // Shades are stored in steps of 1/256.
        static int PcfqWrongSkins(SimDescription d, out int outfits, out string first, out string right)
        {
            List<SimDescription> parents = new List<SimDescription>();
            if (d.Genealogy != null && d.Genealogy.Parents != null)
                foreach (Sims3.Gameplay.Socializing.Genealogy g in d.Genealogy.Parents)
                {
                    SimDescription p = g != null ? g.SimDescription : null;
                    if (p == null || p.OccultManager == null || p.IsPlantSim || p.IsGenie || p.IsAlien || p.IsMummy || p.IsFrankenstein || p.IsRobot || p.IsImaginaryFriend) continue;
                    if (p.SkinToneKey != ResourceKey.kInvalidResourceKey && p.SkinToneKey.InstanceId != (ulong)CASSkinTones.GreenSkinTone) parents.Add(p);
                }
            right = parents.Count == 0 ? "human, any shade but 0" : "";
            foreach (SimDescription p in parents) right += (right == "" ? "" : " or ") + p.SkinToneKey.InstanceId + " shade " + p.SkinToneIndex;
            int wrong = 0;
            outfits = 0; first = "none";
            foreach (OutfitCategories c in kPcfqCats)
                for (int i = 0; i < d.GetOutfitCount(c); i++)
                {
                    SimOutfit o = d.GetOutfit(c, i);
                    ResourceKey k = o.SkinToneKey;
                    float shade = o.SkinToneIndex;
                    bool ok = parents.Count == 0 && k.InstanceId == (ulong)CASSkinTones.HumanSkinTone && shade > 0f;
                    foreach (SimDescription p in parents) if (k == p.SkinToneKey && Math.Abs(shade - p.SkinToneIndex) < 0.01f) ok = true;
                    if (outfits++ == 0) first = k.InstanceId + " shade " + shade;
                    if (!ok) wrong++;
                }
            return wrong;
        }

        static object PcfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kPcfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (part == 2 && op == "setup" || part == 2 && op == "trigger" || part == 2 && op == "read") throw new McpException("plantcureborn_force: op run|undo");
            if (op == "setup") { PcfqUndo(); sPcfqSet = true; PcfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPcfqSet; PcfqUndo(); return r; }
            bool whole = part == 2 && op == "run";
            if (!whole && !sPcfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 60031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPcfqBase = (int[])c.Clone(); PcfqTrigger(part, r); return r; }
            if (whole)
            {
                PcfqUndo();
                sPcfqSet = true;
                sPcfqBase = (int[])c.Clone();
                string at = "set-up", error = null, undoError = null;
                object answer = null;
                // Undo runs after the catch, not in a finally: the game loses an exception on its way through a finally that handles others,
                // and all that is left is "ExecutionEngineException: Internal error occurred". A reset goes on; the next op puts the NPC back.
                try
                {
                    PcfqSetup(part, r);
                    at = "cure";
                    PcfqTrigger(part, r);
                    at = "reading";
                    answer = PcfqVerdict(sw, part, c, r);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { error = PcfqWhere(e); }
                try { PcfqUndo(); }
                catch (ResetException) { throw; }
                catch (Exception e) { undoError = PcfqWhere(e); }
                if (error != null) throw new McpException("setup: " + sw + "_force: " + at + ": " + error + (undoError == null ? "" : "; undo: " + undoError));
                r["undo"] = undoError == null ? "ok" : undoError;
                return answer;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sPcfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            return PcfqVerdict(sw, part, c, r);
        }

        // The exception with the first lines of its stack: method names only.
        static string PcfqWhere(Exception e)
        {
            string stack = e.StackTrace == null ? "" : e.StackTrace.Replace("\r", "").Replace("\n", " | ");
            return e.GetType().Name + ": " + e.Message + " at " + (stack.Length > 600 ? stack.Substring(0, 600) : stack);
        }

        static object PcfqVerdict(string sw, int part, int[] c, Dictionary<string, object> r)
        {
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
                sPcfqHair = PcfqHairOf(d.GetOutfit(OutfitCategories.Everyday, 0));
                sPcfqHairColors = PcfqCopy(d.HairColors); sPcfqBeardColors = PcfqCopy(d.FacialHairColors); sPcfqBodyHair = PcfqCopy(d.BodyHairColor); sPcfqBrows = PcfqCopy(d.EyebrowColor);
                d.SetSkinToneForAllOutfits(d.Age, CASSkinTones.GreenSkinTone, 0.7f);
                d.SkinToneKey = new ResourceKey((ulong)CASSkinTones.GreenSkinTone, 55867754u, 0u); d.SkinToneIndex = 0.7f;  // a born PlantSim is green here too
                if (d.GetOutfit(OutfitCategories.Everyday, 0).SkinToneKey != d.SkinToneKey) throw new McpException("plantcureborn_force: the NPC's outfit did not turn green");
                if (!sPcfqSim.OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false)) throw new McpException("plantcureborn_force: could not make the NPC a PlantSim");
                PcfqForget(d);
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
            int outfits;
            string first, right;
            int wrong = PcfqWrongSkins(d, out outfits, out first, out right);
            if (outfits == 0) throw new McpException("plantcureborn_force: the NPC has no outfit to read");
            bug = wrong > 0;
            return "simulated, no stored skin; outfits " + outfits + ", with a wrong skin after the cure " + wrong + ", first outfit " + first + ", right " + right;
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
                if (sPcfqSkinSet)
                {
                    SimDescription d = sPcfqSim.SimDescription;
                    Color[] hair = null;
                    if (sPcfqHairColors != null)
                    {
                        d.HairColors = sPcfqHairColors; d.FacialHairColors = sPcfqBeardColors; d.BodyHairColor = sPcfqBodyHair; d.EyebrowColor = sPcfqBrows;
                        hair = new Color[] { sPcfqHairColors[0].ActiveColor, sPcfqHairColors[1].ActiveColor, sPcfqHairColors[2].ActiveColor, sPcfqHairColors[3].ActiveColor };
                    }
                    d.SetSkinAndHairForAllOutfits(d.Age, sPcfqSkin, sPcfqIndex, sPcfqHair, false, hair);
                    d.SkinToneKey = sPcfqSkin; d.SkinToneIndex = sPcfqIndex;
                }
            }
            sPcfqSim = null; sPcfqPlace = null; sPcfqDone = false; sPcfqCured = false; sPcfqSkinSet = false; sPcfqHairColors = null; sPcfqError = null; sPcfqOther = 0; sPcfqOutfits = 0;
            sPcfqSet = false; sPcfqBase = null;
        }
    }
}
