using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Metadata;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Mermaid tails and dive outfits (docs/7001). Four switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   mermaidagedowntail [59020-59022] growing younger removes every special outfit, the tail too, and only a birthday makes a new one. The
    //     mermaid then swims on legs. A missing tail is made, by EA's own method, when she is about to put it on.
    //   mermaidtailfresh   [59023-59025] the tail outfit is a copy of her look at the time it was made. Only the tattoo chair makes it again
    //     after a CAS session. Now every CAS session that changes her does.
    //   diveoutfitfresh    [59026-59028] all Sims: the snorkel, scuba, beekeeping, ballet, scout and dress-up outfits are made once and reused,
    //     with the hair and face of that day. After a CAS session they are dropped, and EA makes them again at the next use.
    //   mermaidcolorcap    [59029-59031] the scale and top colouring has names for four colours and stops with an error on a fifth (custom
    //     content). The rest is ignored.
    // 59032-59039 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kSoTail = 59020, kSoFresh = 59023, kSoDive = 59026, kSoCap = 59029;
        const string kSoTailName = "MermaidTail";
        const int kSoColors = 4;  // OccultMermaid.kMaterialVariableNames
        static readonly FieldInfo sSoDesc = typeof(CASLogic).GetField("mSimDescEditExisting", BindingFlags.Instance | BindingFlags.NonPublic);
        static uint[] sSoKeys;

        static bool SoAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As SoAct, for a change that can fail: counts only "would". SoDone counts fixed, or errors when the changed state read back is not there.
        static bool SoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        // Pure: special outfits can be made again now. A pregnant look has its own outfit list, and a special outfit made then lands in the
        // wrong one; an outfit that is worn now stays.
        internal static bool SoFree(bool maternity, bool wearsSpecial) { return !maternity && !wearsSpecial; }

        static void ApplySpecialOutfits()
        {
            if (ShortcutOn("mermaidagedowntail"))
            {
                Patch(typeof(OccultMermaid), "PutOnTailWithSpin", new Type[] { typeof(SimDescription) }, typeof(SoSpinHook), "TailHook", "TailOrig");
                Patch(typeof(OccultMermaid), "PutOnTailWithoutSpin", new Type[] { typeof(Sim) }, typeof(SoNoSpinHook), "TailHook", "TailOrig");
                Patch(typeof(OccultMermaid), "AddSMCEventHandlerForPutOnTailWithoutSpin", new Type[] { typeof(StateMachineClient), typeof(SimDescription), typeof(uint) }, typeof(SoEventHook), "TailHook", "TailOrig");
            }
            if (ShortcutOn("mermaidtailfresh") || ShortcutOn("diveoutfitfresh"))
            {
                if (sSoDesc == null) AppliedLog().Add("mermaidtailfresh, diveoutfitfresh: not found: CASLogic.mSimDescEditExisting");
                else Patch(typeof(CASLogic), "SaveSimToWorld", Type.EmptyTypes, typeof(SoCasHook), "SaveHook", "SaveOrig");
            }
            if (ShortcutOn("mermaidcolorcap"))
                Patch(typeof(OccultMermaid), "UpdateOutfitColors", new Type[] { typeof(SimDescription), typeof(SimOutfit), typeof(BodyTypes), typeof(Color[]), typeof(SimBuilder) }, typeof(SoCapHook), "ColorHook", "ColorOrig");
        }

        static void SoTail(SimDescription d)
        {
            try
            {
                if (d == null || !d.IsMatureMermaid || d.HasSpecialOutfit(kSoTailName) || d.IsUsingMaternityOutfits || !SoTry("mermaidagedowntail", kSoTail)) return;
                SoDone(OccultMermaid.CreateTailOutfit(d) && d.HasSpecialOutfit(kSoTailName), kSoTail);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSoTail + 2]++; }
        }

        public class SoSpinHook
        {
            public static void TailHook(SimDescription mermDesc) { SoTail(mermDesc); TailOrig(mermDesc); }
            public static void TailOrig(SimDescription mermDesc) { }
        }

        public class SoNoSpinHook
        {
            public static void TailHook(Sim s) { if (s != null) SoTail(s.SimDescription); TailOrig(s); }
            public static void TailOrig(Sim s) { }
        }

        public class SoEventHook
        {
            public static void TailHook(StateMachineClient smc, SimDescription mermDesc, uint eventNumber) { SoTail(mermDesc); TailOrig(smc, mermDesc, eventNumber); }
            public static void TailOrig(StateMachineClient smc, SimDescription mermDesc, uint eventNumber) { }
        }

        // EA makes each of these again when it is missing: Sim.SwitchToOutfitWithSwimmingSpin, BeekeepingBox, AfterschoolActivity practice, CostumeChest.
        static uint[] SoKeys()
        {
            if (sSoKeys != null) return sSoKeys;
            List<uint> l = new List<uint>();
            foreach (string n in new string[] { "SnorkelOutfit", "ScubaDiveOutfit", "ScubaDiveOutfitretro", "tmBeekeeping", "tfBeekeeping", "amBeekeeping", "afBeekeeping", "emBeekeeping", "efBeekeeping",
                "cfBodyEP4BalletTutu", "cmBodyEP4Ballet", "cuBodyEP4Scout" }) l.Add(ResourceUtils.HashString32(n));
            foreach (object k in Enum.GetValues(typeof(Sim.PlayPretend.CostumeSpecialOutfitKey))) l.Add((uint)k);
            return sSoKeys = l.ToArray();
        }

        // After a CAS session has written this Sim back. Also called by the forced repro.
        public static void SoAfterCas(SimDescription d)
        {
            Sim s = d.CreatedSim;
            if (!SoFree(d.IsUsingMaternityOutfits, s != null && s.CurrentOutfitCategory == OutfitCategories.Special)) return;
            try
            {
                foreach (uint k in SoKeys())
                    if (d.HasSpecialOutfit(k) && SoTry("diveoutfitfresh", kSoDive)) { d.RemoveSpecialOutfit(k); SoDone(!d.HasSpecialOutfit(k), kSoDive); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSoDive + 2]++; }
            try
            {
                if (d.IsMatureMermaid && d.HasSpecialOutfit(kSoTailName) && SoTry("mermaidtailfresh", kSoFresh)) SoDone(OccultMermaid.CreateTailOutfit(d) && d.HasSpecialOutfit(kSoTailName), kSoFresh);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSoFresh + 2]++; }
        }

        public class SoCasHook
        {
            public void SaveHook()
            {
                SaveOrig();
                CASLogic c = (CASLogic)(object)this;
                SimDescription d = sSoDesc.GetValue(c) as SimDescription;
                if (d != null && c.CASMode != CASMode.Mermaid) SoAfterCas(d);  // EA's own mermaid mode makes the tail itself
            }
            public void SaveOrig() { }
        }

        public class SoCapHook
        {
            public static ResourceKey ColorHook(SimDescription simDesc, SimOutfit outfit, BodyTypes bodyType, Color[] colors, SimBuilder builder)
            {
                if (colors != null && colors.Length > kSoColors && SoAct("mermaidcolorcap", kSoCap))
                {
                    Color[] four = new Color[kSoColors];
                    Array.Copy(colors, four, kSoColors);
                    colors = four;
                }
                return ColorOrig(simDesc, outfit, bodyType, colors, builder);
            }
            public static ResourceKey ColorOrig(SimDescription simDesc, SimOutfit outfit, BodyTypes bodyType, Color[] colors, SimBuilder builder) { return ResourceKey.kInvalidResourceKey; }
        }
    }
}
