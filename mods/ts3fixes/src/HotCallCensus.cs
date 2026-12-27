using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hotcallcensus (docs/960, docs/901 B4; tuning kHotCallCensus, off). Read-only: it never changes an answer.
    // The sim-CPU hitches of the route storms sit in two script-to-native calls, World_FindGoodLocation and Query_GetObjects
    // (docs/901 §1.2), but the stall watch's script stack ends at the call itself (1,770 of 1,859 FGL samples in 1,201 run
    // logs have no frame above it), so the reports name no managed caller. This census times every call of the two managed
    // bodies that hold the calls, ScriptCore.World.FindGoodLocation / FindGoodLocationOnWorld and ScriptCore.Queries.GetObjects
    // (Type), and names the caller: the first two frames above the wrappers (ScriptCore.*, Sims3.SimIFace.*,
    // Sims3.Gameplay.Queries.*, the GlobalFunctions.FindGoodLocation* helpers, which go into the key as "via", and our own
    // pass-through hook frames).
    // Cost: the stack walk runs for every call of kHccWalkUs or more and for one in kHccSample shorter calls (weighted by
    // kHccSample in the totals); its own time is counted (5725).
    // The swaps go in only with the tuning kHotCallCensus (a test package: build-fixes.ts --on kHotCallCensus); the
    // runtime switch hotcallcensus (default = the tuning) stops the counting.
    // Counters [5720] FGL calls / [5721] FGL ms / [5722] GetObjects calls / [5723] GetObjects ms / [5724] stack walks /
    // [5725] walk ms / [5726] caller rows overflow / [5727] errors / [5728] slow-call lines / [5729] spare.
    // Check: reflect_call Ts3Fixes.Fixes.HotCallCheck result | reset.
    public static partial class Fixes
    {
        sealed class HccRow { public int Calls, Walked, Slow, Fails; public long Us, WalkedUs; public uint MaxUs; }

        const int kHccMaxRows = 600, kHccSample = 8;
        const uint kHccWalkUs = 1000, kHccLineUs = 50000;
        static readonly Dictionary<string, HccRow> sHccRows = new Dictionary<string, HccRow>();
        static readonly LineCapCore sHccCap = new LineCapCore(30, 60000, 600);
        static readonly object sHccLock = new object();
        static int sHccShort;
        static bool sHccReady;

        static void ApplyHotCallCensus()
        {
            if (!Instantiator.kHotCallCensus) return;
            Type v3r = typeof(Vector3).MakeByRefType(), fr = typeof(float).MakeByRefType();
            bool a = Patch(typeof(ScriptCore.World), "FindGoodLocation", new Type[] { typeof(ulong), typeof(Vector3), typeof(int), typeof(int), typeof(uint), typeof(uint),
                typeof(int), typeof(int), typeof(ValidatePlacementDelegate), typeof(int), typeof(ulong[]), typeof(float), v3r, fr }, typeof(HccWorldHook), "FglHook", "FglOrig");
            bool b = Patch(typeof(ScriptCore.World), "FindGoodLocationOnWorld", new Type[] { typeof(ulong), typeof(Vector3), typeof(int), typeof(int), typeof(uint), typeof(uint),
                typeof(int), typeof(int), typeof(ValidatePlacementDelegate), typeof(int), typeof(float), v3r, fr }, typeof(HccWorldHook), "FglWorldHook", "FglWorldOrig");
            bool c = Patch(typeof(ScriptCore.Queries), "GetObjects", new Type[] { typeof(Type) }, typeof(HccQueryHook), "GetObjectsHook", "GetObjectsOrig");
            sHccReady = a || b || c;
        }

        public class HccWorldHook
        {
            public bool FglHook(ulong objId, Vector3 startPosition, int directionToSelect, int initialsearchDirection, uint facingMask, uint booleanConstraints, int requiredRoomID,
                int requiredPlatformRoomID, ValidatePlacementDelegate validate, int offsetScale, ulong[] objIdsToIgnore, float maxSearchRadius, ref Vector3 outPos, ref float outOrientation)
            {
                if (!ShortcutOn("hotcallcensus"))
                    return FglOrig(objId, startPosition, directionToSelect, initialsearchDirection, facingMask, booleanConstraints, requiredRoomID, requiredPlatformRoomID, validate,
                        offsetScale, objIdsToIgnore, maxSearchRadius, ref outPos, ref outOrientation);
                uint t0 = SrcNowUs();
                bool r = FglOrig(objId, startPosition, directionToSelect, initialsearchDirection, facingMask, booleanConstraints, requiredRoomID, requiredPlatformRoomID, validate,
                    offsetScale, objIdsToIgnore, maxSearchRadius, ref outPos, ref outOrientation);
                HccNote(0, unchecked(SrcNowUs() - t0), null, r);
                return r;
            }
            public bool FglOrig(ulong objId, Vector3 startPosition, int directionToSelect, int initialsearchDirection, uint facingMask, uint booleanConstraints, int requiredRoomID,
                int requiredPlatformRoomID, ValidatePlacementDelegate validate, int offsetScale, ulong[] objIdsToIgnore, float maxSearchRadius, ref Vector3 outPos, ref float outOrientation)
            { return false; } // receives ScriptCore.World.FindGoodLocation's original header

            public bool FglWorldHook(ulong objId, Vector3 startPosition, int directionToSelect, int initialsearchDirection, uint facingMask, uint booleanConstraints, int requiredRoomID,
                int requiredPlatformRoomID, ValidatePlacementDelegate validate, int offsetScale, float maxSearchRadius, ref Vector3 outPos, ref float outOrientation)
            {
                if (!ShortcutOn("hotcallcensus"))
                    return FglWorldOrig(objId, startPosition, directionToSelect, initialsearchDirection, facingMask, booleanConstraints, requiredRoomID, requiredPlatformRoomID, validate,
                        offsetScale, maxSearchRadius, ref outPos, ref outOrientation);
                uint t0 = SrcNowUs();
                bool r = FglWorldOrig(objId, startPosition, directionToSelect, initialsearchDirection, facingMask, booleanConstraints, requiredRoomID, requiredPlatformRoomID, validate,
                    offsetScale, maxSearchRadius, ref outPos, ref outOrientation);
                HccNote(0, unchecked(SrcNowUs() - t0), null, r);
                return r;
            }
            public bool FglWorldOrig(ulong objId, Vector3 startPosition, int directionToSelect, int initialsearchDirection, uint facingMask, uint booleanConstraints, int requiredRoomID,
                int requiredPlatformRoomID, ValidatePlacementDelegate validate, int offsetScale, float maxSearchRadius, ref Vector3 outPos, ref float outOrientation)
            { return false; } // receives ScriptCore.World.FindGoodLocationOnWorld's original header
        }

        public class HccQueryHook
        {
            public Array GetObjectsHook(Type type)
            {
                if (!ShortcutOn("hotcallcensus")) return GetObjectsOrig(type);
                uint t0 = SrcNowUs();
                Array r = GetObjectsOrig(type);
                HccNote(1, unchecked(SrcNowUs() - t0), type, true);
                return r;
            }
            public Array GetObjectsOrig(Type type) { return null; } // receives ScriptCore.Queries.GetObjects(Type)'s original header
        }

        // frames of no interest: the wrappers that only pass the call on, and our own pass-through hook frames
        internal static bool HccWrapper(string type, string method)
        {
            if (type == null) return true;
            if (type.StartsWith("ScriptCore.", StringComparison.Ordinal) || type.StartsWith("Sims3.SimIFace.", StringComparison.Ordinal)
                || type == "Sims3.Gameplay.Queries") return true;
            if (type.StartsWith("Ts3Fixes.", StringComparison.Ordinal) && (type.IndexOf("Hook", StringComparison.Ordinal) >= 0 || method.EndsWith("Orig", StringComparison.Ordinal)
                || method == "HccNote" || method == "HccCaller")) return true;
            if (method.EndsWith("Orig", StringComparison.Ordinal)) return true;  // a swapped EA body under our hook (e.g. GlobalFunctions.NearbyOrig)
            return false;
        }

        static string HccShort(MethodBase m)
        {
            Type t = m.DeclaringType;
            string n = t == null ? "?" : t.FullName ?? t.Name;
            int plus = n.LastIndexOf('+');
            if (plus >= 0) n = n.Substring(plus + 1);
            if (n.StartsWith("Sims3.Gameplay.", StringComparison.Ordinal)) n = n.Substring(15);
            return n + "." + m.Name;
        }

        // "via | caller < caller2": via = the GlobalFunctions FindGoodLocation* helper the call came through, if any
        static string HccCaller()
        {
            string via = null, c1 = null;
            for (int i = 1; i < 40; i++)
            {
                MethodBase m = new StackFrame(i, false).GetMethod();
                if (m == null) break;
                Type t = m.DeclaringType;
                string ft = t != null ? t.FullName : null;
                if (HccWrapper(ft, m.Name)) continue;
                if (ft == "Sims3.Gameplay.GlobalFunctions" && m.Name.StartsWith("FindGoodLocation", StringComparison.Ordinal) && via == null && c1 == null)
                { via = m.Name; continue; }
                if (c1 == null) { c1 = HccShort(m); if (m.Name == "SafeSpotBody") c1 += " [" + HccSpotWho() + "]"; continue; }
                return (via != null ? via + " | " : "") + c1 + " < " + HccShort(m);
            }
            return (via != null ? via + " | " : "") + (c1 ?? "(no managed caller)");
        }

        static void HccNote(int kind, uint us, Type qt, bool ok)
        {
            int[] c = PatchCounters();
            try
            {
                lock (sHccLock)
                {
                    c[kind == 0 ? 5720 : 5722]++;
                    c[kind == 0 ? 5721 : 5723] += (int)(us / 1000);
                    bool walk = us >= kHccWalkUs;
                    if (!walk && ++sHccShort >= kHccSample) { sHccShort = 0; walk = true; }
                    if (!walk) return;
                    uint w0 = SrcNowUs();
                    string key = (kind == 0 ? "FGL " : "QGO " + (qt != null ? qt.Name : "?") + " ") + HccCaller();
                    HccRow row;
                    if (!sHccRows.TryGetValue(key, out row))
                    {
                        if (sHccRows.Count >= kHccMaxRows) { c[5726]++; key = kind == 0 ? "FGL (other)" : "QGO (other)"; }
                        if (!sHccRows.TryGetValue(key, out row)) { row = new HccRow(); sHccRows[key] = row; }
                    }
                    int weight = us >= kHccWalkUs ? 1 : kHccSample;
                    if (!ok) row.Fails += weight;
                    row.Calls += weight; row.Us += (long)us * weight; row.Walked++; row.WalkedUs += us;
                    if (us > row.MaxUs) row.MaxUs = us;
                    if (us >= kHccLineUs)
                    {
                        row.Slow++;
                        if (sHccCap.Take(System.Environment.TickCount)) { c[5728]++; DiagLine("hotcall: " + (us / 1000) + " ms " + key); }
                    }
                    c[5724]++;
                    c[5725] += (int)(unchecked(SrcNowUs() - w0) / 1000);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[5727]++; }
        }

        // SafeSpot's caller tag (SpotCtx.Who without the lot name): which trip shortcut asked
        static string HccSpotWho()
        {
            SpotCtx x;
            if (!sSpotCtx.TryGetValue(Simulator.CurrentTask.Value, out x) || x.Who == null) return "?";
            int at = x.Who.IndexOf('@');
            return at >= 0 ? x.Who.Substring(0, at) : x.Who;
        }

        static string HccTotals()
        {
            int[] c = PatchCounters();
            return "hotcallcensus: FGL calls " + c[5720] + " (" + c[5721] + " ms), GetObjects calls " + c[5722] + " (" + c[5723] + " ms), stack walks " + c[5724]
                + " (" + c[5725] + " ms), rows " + sHccRows.Count + " (overflow " + c[5726] + "), slow lines " + c[5728] + ", errors " + c[5727]
                + (sHccReady ? "" : ", NOT PATCHED (tuning kHotCallCensus off or swaps refused)");
        }

        // two top lists: by total ms and by max ms; row: calls (estimated) | total ms | max ms | calls >= 50 ms | key
        static string HccTable(int max)
        {
            List<KeyValuePair<string, HccRow>> rows;
            lock (sHccLock) rows = new List<KeyValuePair<string, HccRow>>(sHccRows);
            StringBuilder sb = new StringBuilder(HccTotals());
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 0) rows.Sort(delegate (KeyValuePair<string, HccRow> a, KeyValuePair<string, HccRow> b) { return b.Value.Us.CompareTo(a.Value.Us); });
                else rows.Sort(delegate (KeyValuePair<string, HccRow> a, KeyValuePair<string, HccRow> b) { return b.Value.MaxUs.CompareTo(a.Value.MaxUs); });
                sb.Append(pass == 0 ? "\nhcc by total: calls | total ms | max ms | >=50ms | fails | key" : "\nhcc by max: calls | total ms | max ms | >=50ms | fails | key");
                for (int i = 0; i < rows.Count && i < max; i++)
                {
                    HccRow w = rows[i].Value;
                    sb.Append("\nhcc ").Append(w.Calls).Append(" | ").Append(w.Us / 1000).Append(" | ").Append(w.MaxUs / 1000).Append(" | ").Append(w.Slow).Append(" | ").Append(w.Fails).Append(" | ").Append(rows[i].Key);
                }
            }
            return sb.ToString();
        }

        // reflect_call Ts3Fixes.Fixes.HotCallCheck: result (totals + top 30 by total and by max) | fixes (docs/960 fix counters) | reset
        public static object HotCallCheck(string what)
        {
            if (what == "reset")
            {
                lock (sHccLock)
                {
                    sHccRows.Clear(); sHccShort = 0;
                    int[] c = PatchCounters();
                    for (int i = 5720; i <= 5728; i++) c[i] = 0;
                }
                return "hotcallcensus: reset";
            }
            if (what == "fixes")
            {
                int[] c = PatchCounters();
                return "docs/960 fixes: safespotnonestop " + (ShortcutOn("safespotnonestop") ? "on" : "off") + " stopped " + c[5730] + " / would " + c[5731]
                    + "; watchdogactors " + (ShortcutOn("watchdogactors") ? "on" : "off") + " passes " + c[5732]
                    + "; horseshoeactors " + (ShortcutOn("horseshoeactors") ? "on" : "off") + " passes " + c[5733] + " courts " + c[5734] + " errors " + c[5735]
                    + "; safespot FGL calls " + c[91] + ", fresh retry same " + c[1476] + " / other " + c[1477] + " / none " + c[1478] + " / spot after none " + c[1479]
                    + ", dedupe stopped " + c[1480] + "; safespotradius " + (ShortcutOn("safespotradius") ? "on, none within " : "off, found past ") + Instantiator.kSafeSpotRadius + " m: " + c[5729]
                    + "; carpetfailmemo " + (ShortcutOn("carpetfailmemo") ? "on" : "off") + " memo answers " + c[5736] + " stored " + c[5737] + " household exempt " + c[5738] + " errors " + c[5739] + "; " + PaparazziRadiusLine();
            }
            return "hotcallcensus (switch " + (ShortcutOn("hotcallcensus") ? "on" : "off") + "): " + HccTable(30);
        }
    }
}
