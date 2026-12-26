using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Two slips in the hospital's face surgery (docs/12505). Each has its own switch, both ON. No tuning changed.
    //
    //   surgeryspecial   [120371-120373] A failed or a corrective face surgery gives every special outfit (tail, mascot, costume) the new face and keeps its look.
    //   surgeryrestore   [120374-120376] The corrective surgery brings back the whole old face, not one shape of it.
    // surgeryrestore writes EA's own saved field in EA's own form; a game without this mod reads and restores it the same way.
    // Counters each: found while off / done / errors.
    public static partial class Fixes
    {
        const int kFsgSpecial = 120371, kFsgRestore = 120374;
        // EA saves four numbers per shape from key 196858500 on, and the body values at 196861156: a 665th shape would take their place.
        const int kFsgMaxShapes = (196861156 - 196858500) / 4;

        static readonly List<SimDescriptionCore> sFsgBusy = new List<SimDescriptionCore>();  // Sims whose outfits get a new face right now
        static SimDescriptionCore sFsgOwner;  // whose keys sFsgKeys holds
        static uint[] sFsgKeys;  // the keys as they were before the first outfit was taken away

        static void ApplyFaceSurgery()
        {
            if (Patch(typeof(SimDescriptionCore), "GetSpecialOutfitKeyForIndex", null, typeof(FsgKeyHook), "KeyHook", "KeyOrig"))
                Patch(typeof(OutfitUtils), "InjectBlends", null, typeof(FsgFaceHook), "FaceHook", "FaceOrig");
            Patch(typeof(OutfitUtils), "SaveFacialBlends", null, typeof(FsgSaveHook), "SaveHook", "SaveOrig");
        }

        static void FsgError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        // Counts the case; true when the switch is on.
        static bool FsgCase(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // ---- surgeryspecial: EA asks for the key at place 0, 1, 2... and takes that outfit away before it asks for the next, so the places move -------
        public class FsgFaceHook
        {
            public static void FaceHook(Sim sim, List<CASLogic.BlendAmount> blends)
            {
                SimDescriptionCore desc = null;
                try
                {
                    SimDescription d = sim.SimDescription;
                    // A face stored in the teen years and brought back later: the teen height stays behind.
                    if (d.Age != CASAgeGenderFlags.Teen) blends.RemoveAll(FsgTeenHeight);
                    if (d.GetOutfitCount(OutfitCategories.Special) > 1 && FsgCase("surgeryspecial", kFsgSpecial)) desc = d;
                }
                catch (Exception e) { FsgError(kFsgSpecial, "surgeryspecial", e); }
                if (desc == null) { FaceOrig(sim, blends); return; }
                sFsgBusy.Add(desc);
                try { FaceOrig(sim, blends); }
                finally
                {
                    sFsgBusy.Remove(desc);
                    if (ReferenceEquals(sFsgOwner, desc)) { sFsgOwner = null; sFsgKeys = null; }
                }
            }
            public static void FaceOrig(Sim sim, List<CASLogic.BlendAmount> blends) { }
        }

        static bool FsgTeenHeight(CASLogic.BlendAmount b) { return b.blend.GetKey() == OutfitUtils.sTeenHeightModifierKey; }

        public class FsgKeyHook
        {
            // EA's loop does not yield: the keys noted at place 0 are the ones it means at every later place.
            public uint KeyHook(int index)
            {
                if (sFsgBusy.Count == 0) return KeyOrig(index);
                SimDescriptionCore me = (SimDescriptionCore)(object)this;
                if (!sFsgBusy.Contains(me)) return KeyOrig(index);
                if (index == 0)
                {
                    uint[] keys = new uint[me.GetOutfitCount(OutfitCategories.Special)];
                    for (int i = 0; i < keys.Length; i++) keys[i] = KeyOrig(i);
                    sFsgOwner = me;
                    sFsgKeys = keys;
                }
                if (!ReferenceEquals(sFsgOwner, me) || sFsgKeys == null || index < 0 || index >= sFsgKeys.Length) return KeyOrig(index);
                uint key = sFsgKeys[index];
                if (index == sFsgKeys.Length - 1) { sFsgOwner = null; sFsgKeys = null; }
                return key;
            }
            public uint KeyOrig(int index) { return 0u; }
        }

        // ---- surgeryrestore: EA makes room for every shape its presets use, then writes them all to the first place, so only the last one is left. With Pets it finds no preset at all: nothing is stored -------
        public class FsgSaveHook
        {
            public static void SaveHook(Sim sim)
            {
                SimOutfit.BlendInfo[] face = null;
                try { face = FsgFace(sim); }
                catch (Exception e) { FsgError(kFsgRestore, "surgeryrestore", e); }
                if (face == null || face.Length == 0 || !FsgCase("surgeryrestore", kFsgRestore)) { SaveOrig(sim); return; }
                sim.SimDescription.PreSurgeryFacialBlends = face;
            }
            public static void SaveOrig(Sim sim) { }
        }

        // Every shape the worn outfit has. A special outfit can have a face of its own (werewolf), then the first everyday outfit is read.
        // So it is when the body wears no outfit the game can load (a change of clothes still on its way): all everyday outfits have the Sim's face.
        static SimOutfit.BlendInfo[] FsgFace(Sim sim)
        {
            if (sim.CurrentOutfitCategory != OutfitCategories.Special)
            {
                SimOutfit.BlendInfo[] face = FsgShapesOf(sim.CurrentOutfit);
                if (face != null && face.Length > 0) return face;
            }
            return FsgShapesOf(sim.SimDescription.GetOutfit(OutfitCategories.Everyday, 0));
        }

        static SimOutfit.BlendInfo[] FsgShapesOf(SimOutfit worn)
        {
            if (worn == null || !worn.IsValid) return null;
            List<SimOutfit.BlendInfo> face = new List<SimOutfit.BlendInfo>();
            foreach (SimOutfit.BlendInfo b in worn.Blends)
                if (b.amount != 0f && face.Count < kFsgMaxShapes) face.Add(b);
            return face.ToArray();
        }
    }
}
