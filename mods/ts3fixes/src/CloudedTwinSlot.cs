using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTwinSlot.cs --check "node tools/selftest/cloudedtwinslot/run.ts"
// mutant: ["an attached object that never held its slot counts", "&& has == o.Value) ", ") "]
// mutant: ["a slot that still holds its object counts", "|| has == e.Key) continue;", ") continue;"]
// mutant: ["an object that moved to another parent counts", "par != e.Value.Key || ", ""]
// mutant: ["an object that moved to another slot counts", "slot != e.Value.Value || ", ""]
// mutant: ["a bone attachment counts as a slot", "if (bone) return false;", ""]
// mutant: ["what a Sim holds counts", "GameObject.GetObject<Sim>(p) != null", "false"]
// mutant: ["a Sim counts as an object", "GameObject.GetObject<Sim>(o) != null", "false"]
// mutant: ["a destroyed object is asked", "if (!Sims3.SimIFace.Objects.IsValid(o) || ", "if ("]
// mutant: ["the baseline is used twice", "sTsHeld.Remove(lot);   // used once", ""]
// mutant: ["an old baseline stays for an empty lot", "sTsHeld.Remove(lot);   // a refused", "// a refused"]
// mutant: ["a failed read is silent", "TsThrew(lot, \"before\", x);", ""]
// mutant: ["a failed check is silent", "TsThrew(lot, \"after\", x);", ""]
namespace Ts3Fixes
{
    // docs/370 §220.5d: an object that stands on a lot while its page loads must keep its parent's slot. EA's link resolver (0x95ABA0)
    // writes a loaded child into the slot with no occupied test, so a loaded copy, or a returning object, can push the standing one out:
    // it stays where it is, but the game reads the slot as free. Read only, every object on the lot, the household's included.
    public static partial class Fixes
    {
        // lot -> object -> (parent, slot), for the objects that really held their slot right before the page-in
        static readonly Dictionary<ulong, Dictionary<ulong, KeyValuePair<ulong, uint>>> sTsHeld = new Dictionary<ulong, Dictionary<ulong, KeyValuePair<ulong, uint>>>();

        // the containment slot an object names and what that slot holds. false: no parent, on a bone, or a Sim on either side (postures and
        // carried things change by themselves)
        static bool TsSlot(ObjectGuid o, out ulong par, out uint slot, out ulong has)
        {
            par = has = 0; slot = 0;
            if (!Sims3.SimIFace.Objects.IsValid(o) || GameObject.GetObject<Sim>(o) != null) return false;
            ObjectGuid p = Slots.GetParentId(o);
            if (!Sims3.SimIFace.Objects.IsValid(p) || GameObject.GetObject<Sim>(p) != null) return false;
            bool bone = false;
            slot = (uint)Slots.GetParentSlot(o, ref bone);
            if (bone) return false;
            par = p.Value; has = Slots.GetContainedObject(p, slot).Value;
            return true;
        }

        // before the native load. Slots.AttachToSlot has an occupySlot flag: an object attached without it names a slot it never held
        static void TsBefore(ulong lot)
        {
            sTsHeld.Remove(lot);   // a refused page-in left it
            try
            {
                Dictionary<ulong, KeyValuePair<ulong, uint>> held = new Dictionary<ulong, KeyValuePair<ulong, uint>>();
                foreach (ulong v in SpiVector(lot).Keys)
                {
                    ObjectGuid o = new ObjectGuid(v); ulong par, has; uint slot;
                    if (TsSlot(o, out par, out slot, out has) && has == o.Value) held[v] = new KeyValuePair<ulong, uint>(par, slot);
                }
                if (held.Count > 0) sTsHeld[lot] = held;
            }
            catch (Exception x) { TsThrew(lot, "before", x); }
        }

        // in CbFinish, when the page's copies are gone and the set pieces are back in their slots. A queue fails on this line (NEVER_LOG)
        static void TsAfter(ulong lot)
        {
            Dictionary<ulong, KeyValuePair<ulong, uint>> held;
            if (!sTsHeld.TryGetValue(lot, out held)) return;
            sTsHeld.Remove(lot);   // used once
            try
            {
                foreach (KeyValuePair<ulong, KeyValuePair<ulong, uint>> e in held)
                {
                    ObjectGuid o = new ObjectGuid(e.Key); ulong par, has; uint slot;
                    if (!TsSlot(o, out par, out slot, out has) || par != e.Value.Key || slot != e.Value.Value || has == e.Key) continue;
                    GameObject g = GameObject.GetObject<GameObject>(o);
                    CbLogBoth("clouded: ERROR slot-lost lot=0x" + lot.ToString("X16") + " object=0x" + e.Key.ToString("X16") + " class=" + (g != null ? g.GetType().Name : "none")
                        + " parent=0x" + par.ToString("X16") + " slot=0x" + slot.ToString("X8") + " has=0x" + has.ToString("X16"));
                }
            }
            catch (Exception x) { TsThrew(lot, "after", x); }
        }

        static void TsThrew(ulong lot, string when, Exception x) { CbLogBoth("clouded: slot-check lot=0x" + lot.ToString("X16") + " " + when + " threw " + x.GetType().Name + ": " + x.Message); }
    }
}
