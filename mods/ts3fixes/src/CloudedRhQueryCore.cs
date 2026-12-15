using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 sec. 69 kCloudedRabbitHoleDeferredQuery (default off, needs kCloudedRabbitHoleLive): a rabbit-hole query pages in only
    // what its caller uses. Pure rules (offline self-test tools/selftest/rhquery). Game code: CloudedRhQuery.cs.
    public static class CloudedRhQueryCore
    {
        // what a reader site uses from a rabbit-hole query result (docs/370 sec. 69.1)
        public const int kUnknown = 0;   // not classified: page in every out row (rh-live behaviour, fail closed)
        public const int kCount = 1;     // count / exists only: answered from the records, or one lot when nothing loaded matches
        public const int kServe = 2;     // type / position / lot only: not built as a stand-in yet (fails closed like kUnknown)
        public const int kPick = 3;      // picks one, then uses it: the pick runs on loaded objects + records, only the winner pages in
        public const int kAll = 4;       // iterates all and touches each: every out row (exact needs it)
        public const int kPad = 5;       // sec. 69.4 picks one at random, no filter: padded answer, only the winner's lot pages in
        public const int kPadDraw = 6;   // sec. 69.4 one draw whose result is unused: padded with nulls, no page-in
        public const int kStation = 7;   // sec. 69.4 route station lookup (its own caller hook)
        public const int kAway = 8;      // docs/376 sec. 11.1 (kCloudedRhAway): a reader with no household plan; clouded = not there, no page-in
        public const int kClasses = 9;

        // kCloudedRhAway verdict: a site registered away, or an unclassified caller outside the game's own code (a mod's broad walk,
        // docs/376 sec. 11.1 item 4). An unreadable caller ("?") or an EA site not registered keeps the page-in (fail closed).
        public static bool Away(int cls, string site)
        {
            if (cls == kAway) return true;
            return cls == kUnknown && IsModSite(site);
        }
        // rerun-open-1209 (sv-clouded-rhhh 1209 hollow: "rhquery: class=0 site=...RabbitHole.InitAmbientSounds pagein=9" paged in
        // every household job lot at load): EA sites whose not-there answer is exact without kCloudedRhAway. InitAmbientSounds starts
        // the sounds only of a rabbit hole with a selectable Sim inside [verified, decompiled RabbitHole.cs InitAmbientSounds]; an out lot
        // holds no Sim. hhOnOut (an active-household Sim whose current lot is out, or unreadable) keeps the page-in.
        public static bool ExactNotThere(string site) { return site == "Sims3.Gameplay.Abstracts.RabbitHole.InitAmbientSounds"; }
        public static bool NotThere(int cls, string site, bool awayOn, bool hhOnOut)
        {
            if (cls == kAway && ExactNotThere(site)) return !hhOnOut;
            return awayOn && Away(cls, site);
        }
        public static bool IsModSite(string site)
        {
            if (site == null || site.Length == 0 || site[0] == '?') return false;
            return !(site.StartsWith("Sims3.") || site.StartsWith("ScriptCore.") || site.StartsWith("System.") || site.StartsWith("Ts3Fixes."));
        }

        // stable type key of a record (FNV-1a of the full type name; the record survives across sessions in the skip list)
        public static uint TypeHash(string fullName)
        {
            uint h = 2166136261u;
            if (fullName != null) foreach (char c in fullName) { h ^= c; h *= 16777619u; }
            return h == 0 ? 1u : h;   // 0 = no record
        }

        // closest pick (EA keeps the first strictly closer candidate): the out record to page in, or -1 when a loaded candidate is
        // strictly closer than every out one (or there is none). A tie pages in (the caller then sees both: as vanilla).
        public static int PickClosest(float loadedBestSq, float[] outSq)
        {
            int best = -1;
            float b = loadedBestSq;
            if (outSq == null) return -1;
            for (int i = 0; i < outSq.Length; i++)
                if (outSq[i] <= b && (best < 0 || outSq[i] < outSq[best])) { best = i; b = outSq[i]; }
            return best;
        }

        // uniform pick over loaded + out candidates (one draw, as EA's one RandomUtil call): index < loaded = a loaded one,
        // else out record (index - loaded) pages in
        public static int PickRandom(int loaded, int outCount, int draw)
        {
            int n = loaded + outCount;
            if (n <= 0) return -1;
            return draw < 0 ? 0 : draw >= n ? n - 1 : draw;
        }

        // sec. 69.4 pick order: the candidates sorted by rank (record index = the mark's global query order); null = a duplicate
        // rank (cannot order: fall back)
        public static int[] OrderByRank(int[] ranks)
        {
            if (ranks == null) return null;
            int[] idx = new int[ranks.Length];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            Array.Sort((int[])ranks.Clone(), idx);
            for (int i = 1; i < idx.Length; i++) if (ranks[idx[i]] == ranks[idx[i - 1]]) return null;
            return idx;
        }

        // RandomUtil.GetRandomObjectFromList / Coupon: no draw for a single candidate (slot 0), else one GetInt(0, n - 1)
        public static bool Draws(int n) { return n > 1; }

        // route station lookup (EA keeps the first strictly closer station, distances as Vector3.Length): -1 = a loaded station is
        // strictly closer than every out one (the out ones lose the loop, no page-in), k = out record k is the unique closest,
        // -2 = a tie at the minimum with an out record (the winner depends on query order: fall back to the narrowed page-in)
        public static int StationWin(float loadedBest, float[] outD)
        {
            if (outD == null || outD.Length == 0) return -1;
            int k = 0;
            for (int i = 1; i < outD.Length; i++) if (outD[i] < outD[k]) k = i;
            if (outD[k] > loadedBest) return -1;
            if (outD[k] == loadedBest) return -2;
            for (int i = 0; i < outD.Length; i++) if (i != k && outD[i] == outD[k]) return -2;
            return k;
        }

        // the body after the loop (both ends known): true = it builds the station route (the Sim boards), false = it returns
        public static bool StationProceeds(bool found, bool same, float dStart, float dDest, float remaining, float mustSave, bool hoverInteraction)
        {
            return found && !same && !(dStart + dDest > remaining + mustSave && !hoverInteraction);
        }

        // exists: a loaded match answers it; else one out record pages in (0), else none (-1)
        public static int ExistsPick(int loadedMatches, int outMatches)
        {
            return loadedMatches > 0 || outMatches <= 0 ? -1 : 0;
        }

        // the records are complete for the out rows: every out rabbit-hole row has at least one record (old lists have none)
        public static bool Complete(int outRows, int outRowsWithRecords)
        {
            return outRows == outRowsWithRecords;
        }

        // site -> class: "<declaring type full name>.<method>"; anything else is kUnknown (fail closed)
        static readonly Dictionary<string, int> sSites = new Dictionary<string, int>();
        public static void Site(string key, int cls) { sSites[key] = cls; }
        public static int Classify(string key)
        {
            int c;
            return key != null && sSites.TryGetValue(key, out c) ? c : kUnknown;
        }

        public static uint FloatBits(float f) { return BitConverter.ToUInt32(BitConverter.GetBytes(f), 0); }
        public static float BitsFloat(uint u) { return BitConverter.ToSingle(BitConverter.GetBytes(u), 0); }
    }
}
