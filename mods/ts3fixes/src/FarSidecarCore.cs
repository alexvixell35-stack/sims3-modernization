using System;
using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // Far sidecar, the ts3fixes side (docs/343 §3, §8, §10; docs/350 §12; lane MS, created by FO-5; build notes docs/358 §10).
    // No EA types: compiled into tools/selftest/farsidecar.
    // Built: the world block of one world (W, K, H, E lines; field order, value rules and sort order of docs/343 §3), the
    // household refusal of §8 for lot lines, the world-history ring (docs/350 J6), CRC-32 and the Z line, and a reader for
    // the lines that are read back in game (W, K, H).
    // Not built: the file, the header line, the stamp check and the transport (ts3native, docs/343 §5, §6, §9), S / D / A / P
    // lines. Until then a block is built and counted at every save and goes nowhere: nothing is written to disk.
    public static class FarSidecarCore
    {
        public const int kLineMax = 4096, kHistMax = 512, kEventMax = 256;
        // HFrost (FO-7, docs/350 J6): SeasonsManager.FrostLevel x 100, the value Plant compares with kDormantFrostThreshold
        public const int HSeason = 0, HWeather = 1, HTemp = 2, HHoliday = 3, HFrost = 4, kKinds = 5;
        public static readonly string[] KindNames = { "season", "weather", "temp", "holiday", "frost" };

        // ---- world-history ring: an entry only when a kind's value changes; kHistMax entries, the oldest goes first ----
        static readonly long[] sHTick = new long[kHistMax];
        static readonly int[] sHKind = new int[kHistMax], sHVal = new int[kHistMax];
        static readonly string[] sHName = new string[kHistMax];
        static readonly int[] sLast = new int[kKinds];
        static readonly bool[] sHas = new bool[kKinds];
        static int sHStart, sHCount;
        public static int HistCount { get { return sHCount; } }
        public static int HistDropped, HouseholdRefused, LineTooLong, Blocks, LastLines;
        public static uint LastCrc;

        // name: the enum value's name (written instead of the number, docs/343 §3.1), or null for a plain integer.
        public static bool HistAdd(long ticks, int kind, int value, string name)
        {
            if (kind < 0 || kind >= kKinds || (sHas[kind] && sLast[kind] == value)) return false;
            sHas[kind] = true; sLast[kind] = value;
            int i;
            if (sHCount == kHistMax) { i = sHStart; sHStart = (sHStart + 1) % kHistMax; HistDropped++; }
            else i = (sHStart + sHCount++) % kHistMax;
            sHTick[i] = ticks; sHKind[i] = kind; sHVal[i] = value; sHName[i] = name;
            return true;
        }

        // What a model reads (J6): the value of a kind at a tick = the newest entry not after it. False = not in the ring.
        public static bool HistAt(int kind, long ticks, out int value)
        {
            for (int n = sHCount - 1; n >= 0; n--)
            {
                int i = (sHStart + n) % kHistMax;
                if (sHKind[i] == kind && sHTick[i] <= ticks) { value = sHVal[i]; return true; }
            }
            value = 0;
            return false;
        }

        public static void HistClear() { sHStart = sHCount = 0; Array.Clear(sHas, 0, kKinds); Array.Clear(sHName, 0, kHistMax); }

        // ---- lines ----
        static void Str(StringBuilder b, string s)
        {
            b.Append('"');
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < 0x20 || c > 0x7E) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            b.Append('"');
        }

        public sealed class Block
        {
            public string World = "";
            public long Ticks;
            public int Sims, MvFs, MvFo, MvLz;
            public ulong Seed;
            internal readonly List<string> K = new List<string>(), H = new List<string>(), E = new List<string>();
            internal readonly List<string> KKey = new List<string>();
            internal readonly List<long> HTick = new List<long>(), ETick = new List<long>();
            internal readonly List<ulong> EId = new List<ulong>();
            internal readonly List<int> ETi = new List<int>(), HKind = new List<int>();
        }

        static bool Keep(List<string> into, StringBuilder b) { if (b.Length > kLineMax) { LineTooLong++; return false; } into.Add(b.ToString()); return true; }

        public static bool Key(Block blk, string k, int v, string src)
        {
            StringBuilder b = new StringBuilder("{\"t\":\"K\",\"k\":");
            Str(b, k); b.Append(",\"v\":").Append(v).Append(",\"src\":"); Str(b, src); b.Append('}');
            if (!Keep(blk.K, b)) return false;
            blk.KKey.Add(k ?? "");
            return true;
        }

        // The ring as H lines.
        public static void History(Block blk)
        {
            for (int n = 0; n < sHCount; n++)
            {
                int i = (sHStart + n) % kHistMax;
                StringBuilder b = new StringBuilder("{\"t\":\"H\",\"ticks\":\"").Append(sHTick[i]).Append("\",\"k\":\"").Append(KindNames[sHKind[i]]).Append("\",\"v\":");
                if (sHName[i] != null) Str(b, sHName[i]); else b.Append(sHVal[i]);
                b.Append('}');
                if (Keep(blk.H, b)) { blk.HTick.Add(sHTick[i]); blk.HKind.Add(sHKind[i]); }
            }
        }

        // One lot transition. exempt: the writer's own household test of the lot (docs/343 §8: home lot, a lot a household
        // Sim is on, unknown scope). A refused line is a caller bug: counted, must stay 0.
        public static bool Event(Block blk, long ticks, ulong lot, int ti, string from, string to, bool exempt)
        {
            if (exempt) { HouseholdRefused++; return false; }
            StringBuilder b = new StringBuilder("{\"t\":\"E\",\"ticks\":\"").Append(ticks).Append("\",\"id\":\"").Append(lot).Append("\",\"ti\":").Append(ti).Append(",\"from\":");
            Str(b, from); b.Append(",\"to\":"); Str(b, to); b.Append(",\"lot\":\"").Append(lot).Append("\"}");
            if (!Keep(blk.E, b)) return false;
            blk.ETick.Add(ticks); blk.EId.Add(lot); blk.ETi.Add(ti);
            return true;
        }

        static void Sort(List<string> lines, Comparison<int> cmp)
        {
            int[] idx = new int[lines.Count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            Array.Sort(idx, cmp);
            string[] o = new string[idx.Length];
            for (int i = 0; i < idx.Length; i++) o[i] = lines[idx[i]];
            lines.Clear(); lines.AddRange(o);
        }

        // The block's lines: W, then K by key, H by (ticks, kind), E by (ticks, id, ti) (docs/343 §3.3). Ties keep the line
        // text order, so the same content gives the same bytes whatever order it was added in. At most kEventMax E lines, the newest.
        public static List<string> Lines(Block blk)
        {
            Sort(blk.K, delegate(int a, int b) { int c = string.CompareOrdinal(blk.KKey[a], blk.KKey[b]); return c != 0 ? c : string.CompareOrdinal(blk.K[a], blk.K[b]); });
            Sort(blk.H, delegate(int a, int b) { int c = blk.HTick[a].CompareTo(blk.HTick[b]); if (c == 0) c = blk.HKind[a].CompareTo(blk.HKind[b]); return c != 0 ? c : string.CompareOrdinal(blk.H[a], blk.H[b]); });
            Sort(blk.E, delegate(int a, int b) { int c = blk.ETick[a].CompareTo(blk.ETick[b]); if (c == 0) c = blk.EId[a].CompareTo(blk.EId[b]); if (c == 0) c = blk.ETi[a].CompareTo(blk.ETi[b]); return c != 0 ? c : string.CompareOrdinal(blk.E[a], blk.E[b]); });
            blk.KKey.Clear(); blk.HTick.Clear(); blk.HKind.Clear(); blk.ETick.Clear(); blk.EId.Clear(); blk.ETi.Clear();  // the lists are sorted now: the keys are spent
            if (blk.E.Count > kEventMax) blk.E.RemoveRange(0, blk.E.Count - kEventMax);
            List<string> o = new List<string>();
            StringBuilder w = new StringBuilder("{\"t\":\"W\",\"w\":");
            Str(w, blk.World);
            w.Append(",\"ticks\":\"").Append(blk.Ticks).Append("\",\"sims\":").Append(blk.Sims).Append(",\"seed\":\"").Append(blk.Seed.ToString("x16"))
                .Append("\",\"mv\":{\"fs\":").Append(blk.MvFs).Append(",\"fo\":").Append(blk.MvFo).Append(",\"lz\":").Append(blk.MvLz).Append("},\"n\":").Append(blk.K.Count + blk.H.Count + blk.E.Count).Append('}');
            o.Add(w.ToString());
            o.AddRange(blk.K); o.AddRange(blk.H); o.AddRange(blk.E);
            Blocks++; LastLines = o.Count; LastCrc = Crc(o);
            return o;
        }

        // CRC-32 (IEEE, reflected) over the lines, each followed by '\n': what the Z line of docs/343 carries.
        static uint[] sCrcTab;
        public static uint Crc(uint crc, string asciiLine)
        {
            if (sCrcTab == null)
            {
                uint[] t = new uint[256];
                for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[i] = c; }
                sCrcTab = t;
            }
            crc = ~crc;
            foreach (char ch in asciiLine) crc = sCrcTab[(crc ^ (byte)ch) & 0xFF] ^ (crc >> 8);
            return ~crc;
        }
        public static uint Crc(List<string> lines) { uint c = 0; foreach (string l in lines) { c = Crc(c, l); c = Crc(c, "\n"); } return c; }
        public static string ZLine(List<string> linesBefore) { return "{\"t\":\"Z\",\"lines\":" + linesBefore.Count + ",\"crc\":\"" + Crc(linesBefore).ToString("x8") + "\"}"; }

        // ---- reader for the lines read back in game (our own writer's exact form; anything else is refused) ----
        static string Field(string line, string key, bool quoted)
        {
            string k = "\"" + key + "\":" + (quoted ? "\"" : "");
            int a = line.IndexOf(k, StringComparison.Ordinal);
            if (a < 0) return null;
            a += k.Length;
            int e = quoted ? line.IndexOf('"', a) : line.IndexOfAny(new char[] { ',', '}' }, a);
            return e < 0 ? null : line.Substring(a, e - a);
        }

        // W line: seed and far-object model version. False = not a W line of this form.
        public static bool ReadW(string line, out string world, out long ticks, out int sims, out ulong seed, out int mvFo, out int n)
        {
            world = null; ticks = 0; sims = 0; seed = 0; mvFo = 0; n = 0;
            if (line == null || line.Length > kLineMax || !line.StartsWith("{\"t\":\"W\",", StringComparison.Ordinal)) return false;
            string t = Field(line, "ticks", true), s = Field(line, "sims", false), sd = Field(line, "seed", true), fo = Field(line, "fo", false), nn = Field(line, "n", false);
            world = Field(line, "w", true);
            return world != null && t != null && long.TryParse(t, out ticks) && s != null && int.TryParse(s, out sims) && sd != null && sd.Length == 16
                && ulong.TryParse(sd, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out seed)
                && fo != null && int.TryParse(fo, out mvFo) && nn != null && int.TryParse(nn, out n);
        }

        public static bool ReadK(string line, out string k, out int v)
        {
            k = null; v = 0;
            if (line == null || line.Length > kLineMax || !line.StartsWith("{\"t\":\"K\",", StringComparison.Ordinal)) return false;
            k = Field(line, "k", true);
            string s = Field(line, "v", false);
            return k != null && s != null && int.TryParse(s, out v);
        }

        // An H line back into the ring (integer values; an enum name is kept as the name with value = its index in names, -1 if unknown).
        public static bool ReadH(string line, string[][] namesByKind)
        {
            if (line == null || line.Length > kLineMax || !line.StartsWith("{\"t\":\"H\",", StringComparison.Ordinal)) return false;
            string t = Field(line, "ticks", true), k = Field(line, "k", true), vs = Field(line, "v", true), vn = vs == null ? Field(line, "v", false) : null;
            long ticks; int kind = Array.IndexOf(KindNames, k), v;
            if (t == null || !long.TryParse(t, out ticks) || kind < 0) return false;
            if (vs != null) { v = namesByKind == null || namesByKind[kind] == null ? -1 : Array.IndexOf(namesByKind[kind], vs); return HistAdd(ticks, kind, v, vs); }
            return vn != null && int.TryParse(vn, out v) && HistAdd(ticks, kind, v, null);
        }

        // Selftests and world quit.
        public static void Reset() { HistClear(); HistDropped = HouseholdRefused = LineTooLong = Blocks = LastLines = 0; LastCrc = 0; }
    }
}
