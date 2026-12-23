using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Census of born script state (docs/370 §64.5): a per-object hash of the persisted value fields of every object's logic.
    // "scriptref" (the mark game, every lot in, vanilla): hashes every object of every marked lot, kept for the process session
    // like sCiMark. "script" (the born game): compares each object whose logic the page-in bound from the held world-file record
    // (sBsBound) with its reference, by stable id. Read-only.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, uint> sBsRef = new Dictionary<ulong, uint>();
        static readonly Dictionary<ulong, string> sBsRefCls = new Dictionary<ulong, string>();

        static uint BsObjectHash(object logic)
        {
            List<string> pairs = new List<string>();
            for (Type t = logic.GetType(); t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo fi in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    bool off = false;
                    foreach (object a in fi.GetCustomAttributes(typeof(PersistableAttribute), false)) off |= !((PersistableAttribute)a).Persistable;
                    if (!CloudedIdentityCore.HashField(fi.IsStatic, off, fi.FieldType.IsValueType, fi.FieldType == typeof(string), fi.FieldType.Name)) continue;
                    object v;
                    try { v = fi.GetValue(logic); } catch (Exception) { v = "?"; }
                    string s = v is float ? BitConverter.ToInt32(BitConverter.GetBytes((float)v), 0).ToString("X8") : v is double ? BitConverter.DoubleToInt64Bits((double)v).ToString("X16") : v == null ? "null" : v.ToString();
                    pairs.Add(t.Name + "." + fi.Name + "=" + s);
                }
            return CloudedIdentityCore.FieldHash(pairs);
        }

        static string BsCensusOp(bool setRef)
        {
            if (setRef)
            {
                sBsRef.Clear(); sBsRefCls.Clear();
                foreach (List<ulong> ids in sCiMark.Values)
                    foreach (ulong id in ids)
                    {
                        GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(id));
                        if (g == null) continue;
                        sBsRef[id] = BsObjectHash(g); sBsRefCls[id] = g.GetType().Name;
                    }
                string r0 = "bornscript: scriptref objects " + sBsRef.Count + " lots " + sCiMark.Count;
                DiagLine(r0);
                return r0;
            }
            int eq = 0, diff = 0, noRef = 0, gone = 0;
            Dictionary<string, int> diffCls = new Dictionary<string, int>();
            foreach (ulong id in sBsBound)
            {
                uint want;
                if (!sBsRef.TryGetValue(id, out want)) { noRef++; continue; }
                GameObject g = GameObject.GetObject<GameObject>(new ObjectGuid(id));
                if (g == null) { gone++; continue; }
                if (BsObjectHash(g) == want) { eq++; continue; }
                diff++;
                string n = g.GetType().Name; int k; diffCls.TryGetValue(n, out k); diffCls[n] = k + 1;
            }
            string r = "bornscript: script ref " + (sBsRef.Count == 0 ? "none" : diff == 0 && gone == 0 && noRef == 0 ? "equal" : "differs")
                + " bound " + sBsBound.Count + " equal " + eq + " differs " + diff + " noref " + noRef + " gone " + gone
                + " held " + sBsHeld.Count + " parkedalarms " + BsParkedAlarms() + " reattached " + sBsAlarmBack + " captured " + sBsCaptured + " failed " + sBsFail;
            foreach (KeyValuePair<string, int> kv in diffCls) r += " " + kv.Key + "=" + kv.Value;
            DiagLine(r);
            return r;
        }
    }
}
