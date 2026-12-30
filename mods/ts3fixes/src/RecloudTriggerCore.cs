using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/416 (kCloudedRecloudAuto, default on in the clouding line, needs kCloudedRecloud): pure rules of the in-play re-cloud
    // trigger, no game types, so tools/selftest/recloudtrigger runs them offline. CloudedRecloudTrigger.cs applies them live and hands
    // the chosen lot to the existing re-cloud job ("recloud:<id>", the frozen sliced page-out of docs/399 + docs/370 §114), which
    // still applies every never-re-cloud rule (CloudedCore.RecloudDecide, RcObjectsRefusal, the unit / festival / pin refusals).
    //   Distance: a lot is a candidate only at kCloudedRecloudDistance (kOutM) or more from every household-scope anchor (Sim or
    //   planned route end) and at kCloudedRecloudCamDistance (kCamOutM) or more from the camera target and eye. DistM raises a setting
    //   to the live page-in ring + kRingGapM, so a lot that goes out never lies inside a ring that pages it straight back in.
    //   Seen: a lot in view (UfLotSeen) is busy.
    //   Idle: real seconds since the lot was last busy (near, seen, held by the ring or a page-in check). A lot first observed counts
    //   from that scan, so nothing re-clouds in the first kIdleS after a world load or a page-in.
    //   Memory tight (native op 7, HpTight): the idle time drops to kIdleTightS; distance and every other rule stay.
    //   Refused / failed: the lot waits kCooldownS before it is asked again (each ask walks the Sims' references on the sim thread).
    //   Stutter (docs/416 §5): one round = scan, household walks, pre-check, each sliced to kSliceUs of sim-thread time per step; the
    //   ready lots are pre-checked farthest first with the page-out's own refusal rules (read-only) before one is queued.
    public static class RecloudTriggerCore
    {
        public const double kScanS = 10;            // one scan, and at most one start, per 10 s real time
        public const double kIdleS = PreloadCore.kDwellS;   // 120 s: the preload ring's release hold
        public const double kIdleTightS = 30;       // memory tight: relief sooner [inferred, docs/51 §813; counters 6282 / 6283 measure it]
        public const long kSliceUs = 1000;          // sim-thread budget per step of a trigger round (target: under 2 ms per step)
        public const double kCooldownS = 600;       // a refused lot is asked again after 10 min
        public const double kHarnessQuietS = 120;   // a harness re-cloud op in the last 2 min: the trigger waits (repros own the job)
        public const double kMinLiveS = 300;        // a lot stays loaded this long after any page-in, memory tight or not [inferred, docs/51 §843]
        public const int kMaxOutsHour = 3;          // the trigger takes one lot out at most 3 times in a rolling real hour [inferred, docs/51 §843]
        public const int kSkip = 0, kBusy = 1, kWait = 2, kReady = 3;
        static readonly string[] sNames = { "skip", "busy", "wait", "ready" };
        public static string Name(int v) { return v >= 0 && v < sNames.Length ? sNames[v] : "verdict " + v; }

        // world gate: hhKnown false = no active household or no selected Sim (unknown scope counts as household: nothing re-clouds)
        public static bool Runs(bool on, bool live, bool paused, bool saving, bool jobBusy, bool damaged, bool hhKnown, double harnessAgoS)
        {
            return on && live && !paused && !saving && !jobBusy && !damaged && hhKnown && harnessAgoS >= kHarnessQuietS;
        }

        // the distance settings' defaults (the ring's release radii), and the gap kept between a page-in ring and the distance in use
        public const float kOutM = 370f, kCamOutM = 390f, kRingGapM = 20f;

        // the distance in use: the setting (missing / NaN / infinite / <= 0: def), never below the page-in ring in force now + the gap
        public static float DistM(float set, float def, float ringM)
        {
            if (float.IsNaN(set) || float.IsInfinity(set) || set <= 0) set = def;
            return Math.Max(set, ringM + kRingGapM);
        }
        // the page-in rings: household anchors = the preload ring; camera = the preload ring or the must-load ring of EA's live Lot LOD
        // distance (camNearM: Fixes.CldCamNearM, docs/1007: 456 m at Lot LOD 300), whichever is larger
        public static float RingM(float farM) { return PreloadCore.InM(farM, false); }
        public static float CamRingM(float farM, float camNearM) { return Math.Max(PreloadCore.InM(farM, true), camNearM); }

        // dAnchor: nearest household-scope anchor, dCam / dEye: camera target / eye, all to the lot rectangle; outM / camM from DistM
        public static bool Far(float dAnchor, float dCam, float dEye, float outM, float camM)
        {
            return dAnchor >= outM && dCam >= camM && dEye >= camM;
        }

        // exempt: FarLotExempt (household home, active lot, selected Sim's lot, a household-scope Sim on it, unknown scope);
        // npcHome: a non-active household lives there and kCloudedRecloudHomes is off; clouded: already out or born
        public static int Verdict(bool exempt, bool npcHome, bool clouded, bool held, bool seen, bool far, double idleS, bool tight, double cooldownLeftS)
        {
            if (exempt || npcHome || clouded) return kSkip;
            if (held || seen || !far) return kBusy;
            if (cooldownLeftS > 0) return kWait;
            return idleS >= (tight ? kIdleTightS : kIdleS) ? kReady : kWait;
        }

        // why the scan passed a lot over, in Verdict's order; null = ready, or out already. vacated: the verdict after the home gate
        public static string SkipCause(int v, bool exempt, bool npcHome, bool clouded, bool held, bool seen, bool far, bool occupied)
        {
            if (clouded || v == kReady) return null;
            if (exempt) return "household";
            if (npcHome) return "home-off";
            if (held) return "held";
            if (!far) return "near";
            if (seen) return "view";
            if (occupied) return "occupied";
            return v == kWait ? "wait" : "home-gate";
        }

        // distinct lots per cause with their mean object count (a size proxy), appended to the summary line
        public static string SkipLine(Dictionary<string, Dictionary<ulong, int>> by)
        {
            List<string> keys = new List<string>(by.Keys);
            keys.Sort(StringComparer.Ordinal);
            string r = "";
            foreach (string k in keys)
            {
                long sum = 0;
                foreach (int n in by[k].Values) sum += n;
                r += (r.Length > 0 ? "; " : "") + k + "=" + by[k].Count + "/" + sum / by[k].Count;
            }
            return " skipped lots/objects: " + (r.Length > 0 ? r : "none");
        }

        // after = SaveAllCore.After of the job's answer (1 stays in, 2 "(retry)"): how long the lot waits before it is asked again
        // docs/416 sec. 8. The planned route holds the lot: the Sim stands in the box grown by 5 m, or a segment (or the gap between two) meets it,
        // or the segments are shorter than the route says it is and the lot is within reach: len + 5 m of the Sim. A segment is a run of path
        // nodes and only its two ends are read, so most long routes are "short"; without the reach test one such Sim held every lot (run
        // sv-rcauto-visits, 2026-12-13). A household, selected or unknown-scope Sim holds there at any distance. seg = ax, az, bx, bz per segment.
        public const float kPathPadM = 5f;
        // a route that cannot be read (docs/416 sec. 8): a known NPC holds only the lots within nearM of it, the rule from before the crossing test;
        // a household, selected or unknown-scope Sim, or a position that is not a number, holds every lot
        public static bool BlindHolds(float px, float pz, float[] box, bool household, float nearM)
        {
            return household || !(CloudedHouseholdCore.BoxDist(px, pz, box[0], box[1], box[2], box[3]) >= nearM);
        }
        // answer: null = free, else the branch that holds (for the log)
        public static string PathHolds(float[] seg, float px, float pz, float len, float[] box, bool household)
        {
            if (seg.Length == 0) return "no-segments";
            if (!(len >= 0f)) return "length-unreadable";
            if (CloudedHouseholdCore.SegHitsBox(px, pz, px, pz, box[0], box[1], box[2], box[3], kPathPadM)) return "at-lot";
            double sum = 0;
            for (int i = 0; i < seg.Length; i += 4)
            {
                if (CloudedHouseholdCore.SegHitsBox(seg[i], seg[i + 1], seg[i + 2], seg[i + 3], box[0], box[1], box[2], box[3], kPathPadM)) return "segment";
                if (i > 0 && CloudedHouseholdCore.SegHitsBox(seg[i - 2], seg[i - 1], seg[i], seg[i + 1], box[0], box[1], box[2], box[3], kPathPadM)) return "gap";
                double dx = seg[i + 2] - seg[i], dz = seg[i + 3] - seg[i + 1];
                sum += Math.Sqrt(dx * dx + dz * dz);
            }
            if (!(sum < len * 0.95 - 1)) return null;
            return household || CloudedHouseholdCore.BoxDist(px, pz, box[0], box[1], box[2], box[3]) <= len + kPathPadM ? "longer-than-segments" : null;
        }

        // who hangs on whom: Sims and the things that carry them are nodes; one household, selected or unknown-scope member, or one link that
        // cannot be read, makes the whole group household (docs/416 sec. 8). Decided before any distance rule.
        public sealed class SimGroups
        {
            readonly List<int> up = new List<int>(); readonly List<bool> hh = new List<bool>();
            public int Add(bool household) { up.Add(up.Count); hh.Add(household); return up.Count - 1; }
            int Root(int i) { while (up[i] != i) i = up[i]; return i; }
            public void Link(int a, int b) { a = Root(a); b = Root(b); if (a == b) return; up[b] = a; if (hh[b]) hh[a] = true; }
            public void Unreadable(int i) { hh[Root(i)] = true; }
            public bool Household(int i) { return hh[Root(i)]; }
        }

        // one planned route, read once per scan: its points, the box around them and the Sim (or its vehicle) that drives it
        public sealed class RoutePath
        {
            public readonly float[] Seg; public readonly float X, Z, Len;
            readonly float x0, z0, x1, z1;
            public RoutePath(float[] seg, float x, float z, float len)
            {
                Seg = seg; X = x0 = x1 = x; Z = z0 = z1 = z; Len = len;
                for (int i = 0; i < seg.Length; i += 2)
                {
                    x0 = Math.Min(x0, seg[i]); x1 = Math.Max(x1, seg[i]);   // NaN stays NaN: Apart is then false and the segments decide
                    z0 = Math.Min(z0, seg[i + 1]); z1 = Math.Max(z1, seg[i + 1]);
                }
            }
            public bool Apart(float[] box) { return x1 + kPathPadM < box[0] || x0 - kPathPadM > box[2] || z1 + kPathPadM < box[1] || z0 - kPathPadM > box[3]; }
            double PathLen()
            {
                double sum = 0;
                for (int i = 0; i < Seg.Length; i += 4) { double dx = Seg[i + 2] - Seg[i], dz = Seg[i + 3] - Seg[i + 1]; sum += Math.Sqrt(dx * dx + dz * dz); }
                return sum;
            }
            // the box answers only for a route whose points are all there (else PathHolds' length rule decides)
            public bool BoxFrees(float[] box) { return Seg.Length > 0 && Len >= 0f && Apart(box) && !(PathLen() < Len * 0.95 - 1); }
        }

        public const int kByDistance = 0, kByBox = 1, kBySegments = 2;   // the stage that decided; counters kCtrRtDist + stage
        // the rest of the order for one route (the distance stage is BlindHolds, before the route is read). null = free, else the branch that holds
        public static string RouteHolds(RoutePath r, float[] box, bool household, out int stage)
        {
            stage = kByBox;
            if (r.BoxFrees(box)) return null;
            stage = kBySegments;
            return PathHolds(r.Seg, r.X, r.Z, r.Len, box, household);
        }

        // the passive summary: an answer without Sim names and ids (null = the lot went out), and the line itself (asks/different lots)
        public const double kSumS = 600;
        public static string Reason(string answer)
        {
            if (answer == null) return "out";
            int at = answer.IndexOf("recloud refused lot=0x");
            string s = at < 0 ? answer : answer.Substring(Math.Min(answer.Length, at + 40));
            if (s.StartsWith("recloud: ")) s = s.Substring(9);
            int end = s.IndexOfAny(new char[] { ':', '(' }), hex = s.IndexOf("0x");
            if (hex >= 0 && (end < 0 || hex < end)) end = hex;
            s = (end < 0 ? s : s.Substring(0, end)).Trim();
            return s.Length == 0 ? "other" : s;
        }
        public static string SumLine(Dictionary<string, List<ulong>> by, long minutes)
        {
            int outs = 0, refused = 0; string r = "";
            foreach (KeyValuePair<string, List<ulong>> e in by)
            {
                if (e.Key == "out") { outs = e.Value.Count; continue; }
                Dictionary<ulong, bool> lots = new Dictionary<ulong, bool>();
                foreach (ulong id in e.Value) lots[id] = true;
                refused += e.Value.Count; r += (r.Length > 0 ? "; " : "") + e.Key + "=" + e.Value.Count + "/" + lots.Count;
            }
            return "sum min=" + minutes + " out=" + outs + " refused=" + refused + " asks/lots: " + (r.Length > 0 ? r : "none");
        }

        public static double CooldownS(int after) { return after == 2 ? 3 * kScanS : kCooldownS; }

        // seconds of live time left after the last page-in (<= 0: none); force = the harness "now"
        public static double LiveLeftS(double sinceInS, bool force) { return force ? 0 : kMinLiveS - sinceInS; }

        // outs = this lot's triggered outs, oldest first (us): seconds until one more is allowed (<= 0: now); force keeps the cap
        public static double CapLeftS(IList<long> outs, long now)
        {
            return outs.Count < kMaxOutsHour ? 0 : 3600 - (now - outs[outs.Count - kMaxOutsHour]) / 1e6;
        }
        public static int InHour(IList<long> outs, long now) { int n = 0; foreach (long t in outs) if (now - t < 3600L * 1000000) n++; return n; }

        // the ready lots, farthest from every anchor first (least likely to be wanted back); ties: lower index first
        public static List<int> Rank(IList<int> verdicts, IList<float> dAnchor)
        {
            List<int> r = new List<int>();
            for (int i = 0; i < verdicts.Count; i++) if (verdicts[i] == kReady) r.Add(i);
            r.Sort(delegate(int a, int b) { int c = dAnchor[b].CompareTo(dAnchor[a]); return c != 0 ? c : a.CompareTo(b); });
            return r;
        }

        // docs/416 §5 generation stamp of a triggered job's sliced walk: FNV-1a over 64-bit words (Mix). It stamps the INPUTS of the
        // refusal rules for the job's lot, not raw positions (main 12-11): per household-scope Sim its distance band, route-end band,
        // on-lot / queued-target / posture-container flags (SimWord), the camera band, the lot's object ids and in-use set. A band flips
        // kStampMarginM inside the distance in use: the trigger picked the lot from at least that far away, so only a crossing toward the
        // lot flips it; walking about far away never aborts the walk. Equal stamps at the walk's start and at the commit = not stale.
        public const float kStampMarginM = 20;
        public static long Mix(long h, long v)
        {
            unchecked
            {
                ulong x = (ulong)h ^ 14695981039346656037UL;
                for (int i = 0; i < 8; i++) { x ^= (ulong)(v >> (8 * i)) & 0xFF; x *= 1099511628211UL; }
                return (long)x;
            }
        }
        public static bool Near(float d, float outM) { return d < outM - kStampMarginM; }
        public static bool CamNear(float dCam, float dEye, float camM)
        {
            float c = camM - kStampMarginM;
            return dCam < c || dEye < c;
        }
        public const int kEndNone = 0, kEndFar = 1, kEndNear = 2, kEndUnknown = 3;   // routeEnd: not routing / band / unreadable
        // test only (CloudedBornCheck "walk-hold"): a held walk goes on by itself after 60 s
        public static bool WalkHeld(bool hold, long heldUs) { return hold && heldUs < 60000000L; }
        // cloudedrecloudfarroute: a route that ends far from the lot stamps as no route. Near and unreadable ends stay.
        public static int StampEnd(int routeEnd, bool farAsNone) { return farAsNone && routeEnd == kEndFar ? kEndNone : routeEnd; }
        public static long SimWord(long simId, bool near, int routeEnd, bool onLot, bool targetsLot, bool postureOnLot)
        {
            long k = Mix(1, simId);
            k = Mix(k, (near ? 1 : 0) | (onLot ? 2 : 0) | (targetsLot ? 4 : 0) | (postureOnLot ? 8 : 0));
            return Mix(k, routeEnd);
        }

        // the stale-walk log: one Sim's stamp inputs as text, and the parts that differ between two stamps (at most 6)
        public static string SimText(bool near, int routeEnd, bool onLot, bool targetsLot, bool postureOnLot)
        {
            return "near=" + (near ? 1 : 0) + " on-lot=" + (onLot ? 1 : 0) + " target=" + (targetsLot ? 1 : 0) + " posture=" + (postureOnLot ? 1 : 0)
                + " route-end=" + (routeEnd == kEndNone ? "none" : routeEnd == kEndFar ? "far" : routeEnd == kEndNear ? "near" : "unknown");
        }
        public static string Changed(IDictionary<string, string> then, IDictionary<string, string> now)
        {
            List<string> keys = new List<string>(then.Keys), r = new List<string>();
            foreach (string k in now.Keys) if (!then.ContainsKey(k)) keys.Add(k);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                string a, b;
                if (!then.TryGetValue(k, out a)) a = "absent";
                if (!now.TryGetValue(k, out b)) b = "absent";
                if (a != b) r.Add(k + " [" + a + "] -> [" + b + "]");
            }
            if (r.Count == 0) return "nothing listed";
            return r.Count <= 6 ? string.Join("; ", r.ToArray()) : string.Join("; ", r.GetRange(0, 6).ToArray()) + "; +" + (r.Count - 6) + " more";
        }

        // a start that only the memory-tight idle made ready (counter 6282): how often the [inferred] 30 s rule acts
        public static bool TightEarly(bool tight, bool force, double idleS) { return tight && !force && idleS < kIdleS; }
    }
}
// mutant: ["gate saving","&& !saving ","&& true "]
// mutant: ["gate unknown scope","&& hhKnown ","&& true "]
// mutant: ["far anchor dropped","dAnchor >= outM && ",""]
// mutant: ["exempt","if (exempt || npcHome || clouded) return kSkip;","if (npcHome || clouded) return kSkip;"]
// mutant: ["seen","held || seen || !far","held || !far"]
// mutant: ["cap off by one","outs.Count < kMaxOutsHour ? 0","outs.Count <= kMaxOutsHour ? 0"]
// mutant: ["blind household","return household || !(CloudedHouseholdCore.BoxDist","return !(CloudedHouseholdCore.BoxDist"]
// mutant: ["blind NPC holds all","return household || !(CloudedHouseholdCore.BoxDist","return true || !(CloudedHouseholdCore.BoxDist"]
// mutant: ["blind edge",">= nearM","> nearM"]
// mutant: ["blind position unreadable","!(CloudedHouseholdCore.BoxDist(px, pz, box[0], box[1], box[2], box[3]) >= nearM)","CloudedHouseholdCore.BoxDist(px, pz, box[0], box[1], box[2], box[3]) < nearM"]
// mutant: ["group: scope not merged","if (hh[b]) hh[a] = true;",""]
// mutant: ["group: unreadable is an NPC","{ hh[Root(i)] = true; }","{ }"]
// mutant: ["group: asks the node, not the group","return hh[Root(i)];","return hh[i];"]
// mutant: ["box: pad dropped","x1 + kPathPadM < box[0]","x1 < box[0]"]
// mutant: ["box: short route freed"," && !(PathLen() < Len * 0.95 - 1)",""]
// mutant: ["box: route start left out","X = x0 = x1 = x;","X = x; x0 = x1 = seg.Length > 0 ? seg[0] : x;"]
// mutant: ["box frees all","if (r.BoxFrees(box)) return null;","return null;"]
// mutant: ["box never frees","if (r.BoxFrees(box)) return null;",""]
