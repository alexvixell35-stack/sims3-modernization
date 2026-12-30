using System;
using System.Collections.Generic;
using System.Globalization;

namespace Ts3Fixes
{
    // Game-independent rules of clouded houseboat SAILING (docs/394 §15, switch kCloudedHbSail, default ON in the clouding line):
    // trip gate, recorded port-to-port paths, ETA and imposter position, the memory-only port reservation and arrival override
    // tables, the seen-save policy (Rodney 12-11 Q1), EA's double-booking guard (Q3) and the stand-in sail alarm odds (Q5).
    // Nothing here is ever saved. Self-check: tools/selftest/hbsail.
    public static class HbSailCore
    {
        // ---- gate (docs/394 §7): household first; unknown scope counts as household; HouseholdToo never lifts it ----
        public const int kOk = 0, kHousehold = 1, kHouseholdSim = 2, kSeen = 3, kOddSim = 4, kDesim = 5, kNoPath = 6, kNotLive = 7,
            kPortTaken = 8, kSwitches = 9;
        static readonly string[] sWhy = { "ok", "household boat", "household or selected Sim involved", "seen", "odd Sim on board",
            "de-sim in flight", "no recorded path", "game not live", "destination taken", "switch chain off" };
        public static string Why(int w) { return w >= 0 && w < sWhy.Length ? sWhy[w] : "why " + w; }

        // householdBoat: the boat's household is active, unknown, or has a selectable/selected member; hhSimInvolved: a household,
        // selected or unknown-scope Sim is on, targets or owns the boat lot / source dock / destination dock (unreadable = true)
        public static int Gate(bool switches, bool householdBoat, bool hhSimInvolved, bool live, bool unseen, bool oddSim, bool desim,
            bool havePath, bool destFree)
        {
            if (householdBoat) return kHousehold;
            if (hhSimInvolved) return kHouseholdSim;
            if (!switches) return kSwitches;
            if (!live) return kNotLive;
            if (!unseen) return kSeen;
            if (oddSim) return kOddSim;
            if (desim) return kDesim;
            if (!havePath) return kNoPath;
            if (!destFree) return kPortTaken;
            return kOk;
        }

        // H0: the deck renderer is linked to the hull (1, 4, 8), the hull model is drawn (32), both transforms match (16), after a real move
        public static bool H0Follows(int bits, int movedMetres) { return bits > 0 && (bits & 61) == 61 && movedMetres >= 20; }

        // ---- data-loss rules (docs/394 §15): EA's Houseboat.Dispose deletes the deck lot and Gangway.Dispose unpairs the boat ----
        // the port page-out may run: hull and gangway kept, no boat object among the dropped ids, native leaves every kept id out of the page
        public const int kPageOk = 0, kPageHull = 1, kPageGangway = 2, kPageDrop = 3, kPageOmit = 4;
        public static int PageOut(bool hullKept, bool gangwayKept, int boatObjectsDropped, int kept, int nativeOmits)
        {
            if (!hullKept) return kPageHull;
            if (!gangwayKept) return kPageGangway;
            if (boatObjectsDropped != 0) return kPageDrop;
            return nativeOmits == kept && kept > 0 ? kPageOk : kPageOmit;
        }

        // a record that goes in the page may be a boat's: the named hull / gangway id whatever its type, any hull or gangway, or a script
        // object that cannot be read or answers another id (unsure counts as a boat)
        public static bool DropUnsafe(ulong id, ulong hull, ulong gangway, bool hasProxy, bool resolved, bool boat, ulong objectId)
        {
            return id == hull || id == gangway || boat || (hasProxy && (!resolved || objectId != id));
        }

        // a destroyed hull keeps the deck lot alive when another live hull names the same lot (a twin, never the owner)
        public static bool TwinHull(ulong lot, ulong me, ulong other, ulong otherLot) { return lot != 0 && other != me && otherLot == lot; }

        // a destroyed gangway may clear the port of the hull it names only when that hull's port is this gangway
        public static bool MayUnpair(ulong hullPort, ulong me) { return hullPort == me; }

        // ---- recorded paths (T1): data/hbsail-routes-<world>.txt, one line per (from port lot, to port lot, size class) ----
        // "p <fromLotHex> <toLotHex> <size> <dockX> <dockZ> <dockHeadingRad> <x> <z> <x> <z> ..." ; '#' lines are comments
        public sealed class Path
        {
            public ulong From, To; public int Size;
            public float DockX, DockZ, DockHeading;
            public float[] X, Z, D;   // waypoints and cumulative distance (m)
            public float Length { get { return D.Length == 0 ? 0f : D[D.Length - 1]; } }
        }

        public static string Key(ulong from, ulong to, int size) { return from.ToString("X16") + ">" + to.ToString("X16") + "/" + size; }

        // returns null on any malformed line (the whole line is refused, never half a path)
        public static Path ParseLine(string line)
        {
            if (line == null) return null;
            string[] f = line.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 11 || f[0] != "p" || ((f.Length - 7) & 1) != 0) return null;
            Path p = new Path();
            CultureInfo ci = CultureInfo.InvariantCulture;
            try
            {
                p.From = ulong.Parse(f[1], NumberStyles.HexNumber, ci);
                p.To = ulong.Parse(f[2], NumberStyles.HexNumber, ci);
                p.Size = int.Parse(f[3], ci);
                p.DockX = float.Parse(f[4], ci); p.DockZ = float.Parse(f[5], ci); p.DockHeading = float.Parse(f[6], ci);
                int n = (f.Length - 7) / 2;
                p.X = new float[n]; p.Z = new float[n]; p.D = new float[n];
                for (int i = 0; i < n; i++)
                {
                    p.X[i] = float.Parse(f[7 + 2 * i], ci); p.Z[i] = float.Parse(f[8 + 2 * i], ci);
                    if (float.IsNaN(p.X[i]) || float.IsNaN(p.Z[i]) || float.IsInfinity(p.X[i]) || float.IsInfinity(p.Z[i])) return null;
                    p.D[i] = i == 0 ? 0f : p.D[i - 1] + (float)Math.Sqrt(Sq(p.X[i] - p.X[i - 1]) + Sq(p.Z[i] - p.Z[i - 1]));
                }
            }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
            if (p.From == 0 || p.To == 0 || p.From == p.To || p.Size < 0 || p.Size > 2) return null;
            return p;
        }

        public static Dictionary<string, Path> ParseFile(string text, out int bad)
        {
            Dictionary<string, Path> m = new Dictionary<string, Path>();
            bad = 0;
            if (text == null) return m;
            foreach (string raw in text.Split('\n'))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l[0] == '#') continue;
                Path p = ParseLine(l);
                if (p == null) { bad++; continue; }
                m[Key(p.From, p.To, p.Size)] = p;
            }
            return m;
        }

        static float Sq(float v) { return v * v; }

        // point and heading at distance d along the path (clamped to both ends; heading = atan2(dx, dz) of the current leg)
        public static void PointAt(Path p, float d, out float x, out float z, out float heading)
        {
            int n = p.X.Length;
            if (n == 1 || d <= 0f) { x = p.X[0]; z = p.Z[0]; heading = n > 1 ? Heading(p, 0) : p.DockHeading; return; }
            if (d >= p.Length) { x = p.DockX; z = p.DockZ; heading = p.DockHeading; return; }
            int i = Array.BinarySearch(p.D, d);
            if (i < 0) i = ~i;   // first index with D >= d
            if (i == 0) i = 1;
            float seg = p.D[i] - p.D[i - 1], t = seg > 0f ? (d - p.D[i - 1]) / seg : 0f;
            x = p.X[i - 1] + (p.X[i] - p.X[i - 1]) * t;
            z = p.Z[i - 1] + (p.Z[i] - p.Z[i - 1]) * t;
            heading = Heading(p, i - 1);
        }

        static float Heading(Path p, int leg) { return (float)Math.Atan2(p.X[leg + 1] - p.X[leg], p.Z[leg + 1] - p.Z[leg]); }

        // ---- ETA (docs/394 §4): leave + length / speed + dock, in sim minutes ----
        // speed comes from the recorder's timed real trip (I-749-6); kDefaultMetresPerMin is only used when the file has no speed
        public const float kDefaultMetresPerMin = 6f;
        public const double kLeaveMinutes = 10, kDockMinutes = 10;
        public static double EtaMinutes(float length, float mpm)
        {
            if (mpm <= 0f) mpm = kDefaultMetresPerMin;
            return kLeaveMinutes + length / mpm + kDockMinutes;
        }

        // distance sailed at elapsed sim minutes (0 while leaving, the full length once docking starts)
        public static float DistAt(double elapsedMin, float length, float mpm)
        {
            if (mpm <= 0f) mpm = kDefaultMetresPerMin;
            double sail = elapsedMin - kLeaveMinutes;
            if (sail <= 0) return 0f;
            double d = sail * mpm;
            return d >= length ? length : (float)d;
        }

        public static bool Arrived(double elapsedMin, float length, float mpm) { return elapsedMin >= EtaMinutes(length, mpm); }

        // ---- memory-only tables (cleared at world load and quit; never saved) ----
        // port lot -> hull id: a clouded destination reserved at departure (docs/394 §3.3)
        public sealed class Table
        {
            readonly Dictionary<ulong, ulong> m = new Dictionary<ulong, ulong>();
            public int Count { get { return m.Count; } }
            // false when another key holder already has it (the same holder again is fine)
            public bool Put(ulong key, ulong holder)
            {
                ulong cur;
                if (key == 0 || holder == 0) return false;
                if (m.TryGetValue(key, out cur) && cur != holder) return false;
                m[key] = holder; return true;
            }
            public ulong Get(ulong key) { ulong v; return m.TryGetValue(key, out v) ? v : 0UL; }
            public bool Drop(ulong key) { return m.Remove(key); }
            public int DropHolder(ulong holder)
            {
                List<ulong> k = new List<ulong>();
                foreach (KeyValuePair<ulong, ulong> e in m) if (e.Value == holder) k.Add(e.Key);
                foreach (ulong x in k) m.Remove(x);
                return k.Count;
            }
            public void Clear() { m.Clear(); }
        }

        // a port is free for a trip: no live claim (gangway back-reference or another hull's own port) and no reservation of ours
        public static bool PortFree(ulong gangwayHull, int liveClaims, ulong reservedBy, ulong me)
        {
            if (gangwayHull != 0 && gangwayHull != me) return false;
            if (liveClaims > 0) return false;
            return reservedBy == 0 || reservedBy == me;
        }

        // ---- EA double-booking guard (docs/394 §3.2, switch kHbDockDoubleBookFix, EA-bug fix, default ON) ----
        // MoveToPort.Run writes SetPortGangway after LeavePort yields; refuse the write when the gangway now names another hull
        public static bool MayClaimGangway(ulong gangwayHull, ulong me, bool otherHullClaimsPort)
        {
            return (gangwayHull == 0 || gangwayHull == me) && !otherHullClaimsPort;
        }

        // ---- seen save / household target mid-trip (Rodney 12-11 Q1): wait for the dock with a short cap, then snap ----
        public const int kSaveFinish = 0, kSaveWait = 1, kSaveSnap = 2;
        public const double kSeenWaitCapMinutes = 30;   // sim minutes the save waits for a seen trip to dock
        public static int SavePolicy(bool seen, double minutesToDock, double waitedMin)
        {
            if (!seen) return kSaveFinish;   // unseen: finish now, nobody sees it
            if (minutesToDock <= 0) return kSaveFinish;
            if (waitedMin < kSeenWaitCapMinutes && minutesToDock <= kSeenWaitCapMinutes - waitedMin) return kSaveWait;
            return kSaveSnap;
        }

        // ---- stand-in sail alarm (Rodney 12-11 Q5; far-sim T7 blocked): EA's NpcMovePortCallback odds for clouded NPC boats ----
        // Houseboat.kNpcMovePortDailyChance (0.15) per check, next check 8-20 h later on another day (docs/394 §1 [verified, decompiled])
        public const float kDailyChance = 0.15f;
        public const float kMinHours = 8f, kMaxHours = 20f;
        public static bool Fires(float roll01, float chance) { return roll01 < chance; }
        public static float NextCheckHours(float roll01)
        {
            if (roll01 < 0f) roll01 = 0f; else if (roll01 > 1f) roll01 = 1f;
            return kMinHours + (kMaxHours - kMinHours) * roll01;
        }
    }
}
