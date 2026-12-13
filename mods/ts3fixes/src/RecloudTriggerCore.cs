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

        // after = SaveAllCore.After of the job's answer (1 stays in, 2 "(retry)"): how long the lot waits before it is asked again
        // docs/416 sec. 8. The planned route holds the lot: the Sim stands in the box grown by 5 m, or a segment (or the gap between two) meets it,
        // or the straight segments are shorter than the route says it is (a curve they do not describe). seg = ax, az, bx, bz per segment.
        public const float kPathPadM = 5f;
        public static bool PathHolds(float[] seg, float px, float pz, float len, float[] box)
        {
            if (seg.Length == 0 || !(len >= 0f)) return true;
            if (CloudedHouseholdCore.SegHitsBox(px, pz, px, pz, box[0], box[1], box[2], box[3], kPathPadM)) return true;
            double sum = 0;
            for (int i = 0; i < seg.Length; i += 4)
            {
                if (CloudedHouseholdCore.SegHitsBox(seg[i], seg[i + 1], seg[i + 2], seg[i + 3], box[0], box[1], box[2], box[3], kPathPadM)) return true;
                if (i > 0 && CloudedHouseholdCore.SegHitsBox(seg[i - 2], seg[i - 1], seg[i], seg[i + 1], box[0], box[1], box[2], box[3], kPathPadM)) return true;
                double dx = seg[i + 2] - seg[i], dz = seg[i + 3] - seg[i + 1];
                sum += Math.Sqrt(dx * dx + dz * dz);
            }
            return sum < len * 0.95 - 1;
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
        public static long SimWord(long simId, bool near, int routeEnd, bool onLot, bool targetsLot, bool postureOnLot)
        {
            long k = Mix(1, simId);
            k = Mix(k, (near ? 1 : 0) | (onLot ? 2 : 0) | (targetsLot ? 4 : 0) | (postureOnLot ? 8 : 0));
            return Mix(k, routeEnd);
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
