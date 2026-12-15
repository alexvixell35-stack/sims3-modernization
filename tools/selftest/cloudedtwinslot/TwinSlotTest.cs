// Runs the real CloudedTwinSlot.cs on a model lot; everything else of Fixes is a stub.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public enum Slot : uint { None }
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public static class Objects { public static bool IsValid(ObjectGuid g) { return Ts3Fixes.Fixes.Obj.ContainsKey(g.Value); } }
    // the native side: a missing object throws, as a dead handle must never be asked
    public static class Slots
    {
        public static bool Throws;
        public static ObjectGuid GetParentId(ObjectGuid o) { if (Throws) throw new InvalidOperationException("slots"); return new ObjectGuid(Ts3Fixes.Fixes.Obj[o.Value].Par); }
        public static Slot GetParentSlot(ObjectGuid o, ref bool bone) { GameObject g = Ts3Fixes.Fixes.Obj[o.Value]; bone = g.Bone; return (Slot)g.In; }
        public static ObjectGuid GetContainedObject(ObjectGuid p, uint slot) { ulong v; Ts3Fixes.Fixes.Obj[p.Value].Has.TryGetValue(slot, out v); return new ObjectGuid(v); }
    }
}
namespace Sims3.Gameplay.Abstracts
{
    public class GameObject
    {
        public ulong Par; public uint In; public bool Bone, NoScript; public Dictionary<uint, ulong> Has = new Dictionary<uint, ulong>();
        public static T GetObject<T>(ObjectGuid g) where T : GameObject { GameObject o; Ts3Fixes.Fixes.Obj.TryGetValue(g.Value, out o); return o == null || o.NoScript ? null : o as T; }
    }
}
namespace Sims3.Gameplay.Actors { public class Sim : GameObject { } }

namespace Ts3Fixes
{
    class Counter : GameObject { }
    class Register : GameObject { }

    public static partial class Fixes
    {
        public static Dictionary<ulong, GameObject> Obj = new Dictionary<ulong, GameObject>();
        static List<string> Log = new List<string>();
        static bool VectorThrows;
        static void CbLogBoth(string s) { Log.Add(s); }
        static Dictionary<ulong, bool> SpiVector(ulong lot)
        {
            if (VectorThrows) throw new InvalidOperationException("vector");
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>(); d[0] = true;
            foreach (ulong v in Obj.Keys) d[v] = true;
            return d;
        }
        static T Put<T>(ulong id, ulong par, uint slot, bool occupy) where T : GameObject, new()
        {
            T g = new T(); g.Par = par; g.In = slot; Obj[id] = g;
            if (occupy) Obj[par].Has[slot] = id;
            return g;
        }
        static int sFail;
        static void Ok(bool b, string what) { if (!b) { sFail++; Console.WriteLine("FAIL " + what + (Log.Count > 0 ? ": " + string.Join(" | ", Log.ToArray()) : "")); } }
        // counter 1 with register 2 in slot 7, then a page-in of lot 5 whose load does `load`
        static void Case(string what, int lines, Action before, Action load)
        {
            Obj.Clear(); Log.Clear(); Slots.Throws = VectorThrows = false;
            Put<Counter>(1, 0, 0, false); Put<Register>(2, 1, 7, true);
            if (before != null) before();
            TsBefore(5);
            if (load != null) load();
            TsAfter(5);
            Ok(Log.Count == lines, what + " (want " + lines + " lines)");
        }

        static int Main()
        {
            Case("nothing happened", 0, null, null);
            Case("a twin took the slot and was destroyed", 1, null, () => Obj[1].Has.Remove(7));
            Ok(Log.Count == 1 && Log[0] == "clouded: ERROR slot-lost lot=0x0000000000000005 object=0x0000000000000002 class=Register parent=0x0000000000000001 slot=0x00000007 has=0x0000000000000000", "the line");
            Log.Clear(); TsAfter(5); Ok(Log.Count == 0, "reported once");
            Case("a returning object took the slot", 1, null, () => Put<Register>(3, 1, 7, true));
            Ok(Log.Count == 1 && Log[0].EndsWith(" has=0x0000000000000003"), "the line names what the slot holds now");
            Case("an object without a script", 1, () => Obj[2].NoScript = true, () => Obj[1].Has.Remove(7));
            Ok(Log.Count == 1 && Log[0].Contains(" class=none "), "class none");
            Case("attached without holding the slot", 0, () => Obj[1].Has.Remove(7), null);
            Case("the object was destroyed", 0, null, () => { Obj.Remove(2); Obj[1].Has.Remove(7); });
            Case("the parent was destroyed", 0, null, () => Obj.Remove(1));
            Case("a Sim took the object", 0, () => Put<Sim>(9, 0, 0, false), () => { Obj[1].Has.Remove(7); Obj[2].Par = 9; });
            Case("the object moved to another counter", 0, () => Put<Counter>(4, 0, 0, false), () => { Obj[1].Has.Remove(7); Obj[2].Par = 4; });
            Case("the object moved to another slot", 0, null, () => { Obj[1].Has.Remove(7); Obj[2].In = 8; });
            Case("on a bone", 0, () => Obj[2].Bone = true, () => Obj[1].Has.Remove(7));
            Case("in a Sim's hand", 0, () => { Put<Sim>(9, 0, 0, false); Put<Register>(2, 9, 7, true); }, () => Obj[9].Has.Remove(7));
            Case("a Sim in a seat", 0, () => Put<Sim>(9, 1, 6, true), () => Obj[1].Has.Remove(6));
            Case("a failed baseline", 1, () => VectorThrows = true, () => Obj[1].Has.Remove(7));
            Ok(Log.Count == 1 && Log[0] == "clouded: slot-check lot=0x0000000000000005 before threw InvalidOperationException: vector", "the before line");
            Case("a failed check", 1, null, () => Slots.Throws = true);
            Ok(Log.Count == 1 && Log[0].StartsWith("clouded: slot-check lot=0x0000000000000005 after threw "), "the after line");
            // a refused page-in left a baseline, the next one finds nothing in a slot
            Case("setup", 0, null, null); TsBefore(5); Obj[1].Has.Remove(7); TsBefore(5); TsAfter(5); Ok(Log.Count == 0, "an old baseline is dropped");
            TsAfter(6); Ok(Log.Count == 0, "a lot without a baseline");
            Console.WriteLine(sFail == 0 ? "twin slot check ok" : "twin slot check FAILED " + sFail);
            return sFail == 0 ? 0 : 1;
        }
    }
}
