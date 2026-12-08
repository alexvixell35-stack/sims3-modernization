using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npccamera: every NPC carries a camera it never asked for. EA's Photography.OnSkillAddition gives an NPC a
    // "CameraMedium" when the skill is added (World Adventures installed), and PhoneSmart's inventory event adds the
    // Photography skill to every human Sim that gets a smartphone [verified in the decompiled game code], so each townie
    // gets a camera with its phone, at skill level 0. Cameras are INonPurgeableFromNPCInventory: they stay for good, one
    // object per townie in the save, and come along when the Sim joins a household. A Sim that receives a camera also gets
    // the skill (Camera's inventory event), so an NPC given or sold a camera gets a second one.
    // Fix: the camera comes with the first Photography level, not with the empty skill. With the switch on, a camera EA's
    // OnSkillAddition hands an NPC whose skill is still at level 0 is taken back and destroyed (counter [2100]); when an
    // NPC's Photography levels up (SkillLeveledUp, also reached by ForceSkillLevelUp: age-up skills, careers, imports) and it
    // has no camera, it gets EA's own "CameraMedium" (counter [2101]). Errors [2102]. EA's body runs unchanged in both hooks.
    // The instrument (BandSkill) and laptop (Writing) grants of the same kind are left alone: nothing adds those skills to
    // NPCs at level 0 the way the phone adds Photography. Cameras already in saves are not touched. Default off.
    public static partial class Fixes
    {
        public class NpcCameraHook
        {
            public void AddedHook(bool suppressTNS)
            {
                Photography sk = (object)this as Photography;
                Sim sim = null;
                List<ICamera> before = null;
                try
                {
                    if (sk != null && ShortcutOn("npccamera"))
                    {
                        SimDescription sd = sk.SkillOwner;
                        sim = sd != null ? sd.CreatedSim : null;
                        if (sim != null && sim.IsNPC && sim.Inventory != null) before = sim.Inventory.FindAll<ICamera>(false);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[2102]++; before = null; }
                AddedOrig(suppressTNS);
                if (before == null) return;
                try
                {
                    if (sk.SkillLevel > 0 || sim.Inventory == null) return;  // already a photographer: EA's camera stays
                    foreach (ICamera c in sim.Inventory.FindAll<ICamera>(false))
                        if (!before.Contains(c) && sim.Inventory.TryToRemove(c)) { c.Destroy(); PatchCounters()[2100]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[2102]++; }
            }
            public void AddedOrig(bool suppressTNS) { } // receives Photography.OnSkillAddition(bool)

            public void LevelHook()
            {
                LevelOrig();
                try
                {
                    Photography sk = (object)this as Photography;
                    if (sk == null || sk.SkillLevel < 1 || !ShortcutOn("npccamera") || !GameUtils.IsInstalled(ProductVersion.EP1)) return;
                    SimDescription sd = sk.SkillOwner;
                    Sim sim = sd != null ? sd.CreatedSim : null;
                    if (sim == null || !sim.IsNPC || sim.Inventory == null || sim.Inventory.FindAll<ICamera>(false).Count > 0) return;
                    IGameObject cam = GlobalFunctions.CreateObjectOutOfWorld("CameraMedium");
                    if (cam == null) return;
                    sim.Inventory.ForceAdd(cam);
                    PatchCounters()[2101]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[2102]++; }
            }
            public void LevelOrig() { } // receives Photography.SkillLeveledUp()
        }

        // Live check (repro npc-camera-check, reflect_call Ts3Fixes.Fixes.NpcCameraCheck): a census of the instantiated NPCs
        // (with the Photography skill, at level 0, holding a camera), then one human teen-or-older NPC with the skill at level
        // 0 (or without it) loses its cameras and the skill, gets the skill back (EA: a camera; switch on: none) and then level 1 (switch on:
        // a camera). The test save's NPC keeps the result.
        public static string NpcCameraCheck(string mode)
        {
            int npcs = 0, withSkill = 0, atZero = 0, zeroWithCamera = 0;
            Sim pick = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || !s.IsNPC || s.SimDescription == null || !s.SimDescription.IsHuman || s.Inventory == null) continue;
                npcs++;
                Skill k = s.SkillManager != null ? s.SkillManager.GetElement(SkillNames.Photography) : null;
                if (k != null && k.SkillLevel > 0) { withSkill++; continue; }
                if (pick == null && s.SkillManager != null && s.SimDescription.TeenOrAbove) pick = s;
                if (k == null) continue;
                withSkill++;
                atZero++;
                if (s.Inventory.FindAll<ICamera>(false).Count > 0) zeroWithCamera++;
            }
            string census = "census: NPCs " + npcs + ", with Photography " + withSkill + ", at level 0 " + atZero + ", at level 0 holding a camera " + zeroWithCamera;
            int[] c = PatchCounters();
            if (pick == null) throw new InvalidOperationException("npccamera " + mode + ": no teen-or-older NPC at Photography level 0 or without it; " + census + "; 2100=" + c[2100] + " 2101=" + c[2101] + " 2102=" + c[2102]);
            foreach (ICamera cam in pick.Inventory.FindAll<ICamera>(false))
                if (pick.Inventory.TryToRemove(cam)) cam.Destroy();
            pick.SkillManager.RemoveElement(SkillNames.Photography);
            pick.SkillManager.AddElement(SkillNames.Photography);
            int afterAdd = pick.Inventory.FindAll<ICamera>(false).Count;
            Skill sk = pick.SkillManager.GetElement(SkillNames.Photography);
            if (sk != null) sk.ForceSkillLevelUp(1);
            int afterLevel = pick.Inventory.FindAll<ICamera>(false).Count;
            bool on = ShortcutOn("npccamera");
            bool fixedOk = afterAdd == 0 && afterLevel == 1;
            bool brokenSeen = afterAdd == 1;
            string line = "npccamera " + mode + " (switch " + (on ? "on" : "off") + "): " + pick.SimDescription.FullName + ": cameras after the skill came "
                + afterAdd + ", after level 1 " + afterLevel + " -> " + (on ? (fixedOk ? "FIXED" : "NOT FIXED") : (brokenSeen ? "BROKEN (EA gives a camera with the empty skill)" : "not reproduced"))
                + "; " + census + " (before this Sim); 2100=" + c[2100] + " 2101=" + c[2101] + " 2102=" + c[2102];
            if ((mode == "expect broken" && (on || !brokenSeen)) || (mode == "expect fixed" && (!on || !fixedOk))) throw new InvalidOperationException("wrong outcome: " + line);
            return line;
        }
    }
}
