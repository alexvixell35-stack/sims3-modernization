// docs/12387: pure rules of the visitor counter (CloudedVisitorCount.cs). Offline check: tools/selftest/visitorcount/run.ts
using System;
using System.Globalization;
using System.Text;

namespace Ts3Fixes
{
    public static class CloudedVisitorCountCore
    {
        // holder categories; kOther = any NPC that is not a visitor
        public const int kDeer = 0, kRaccoon = 1, kUnicorn = 2, kHorse = 3, kStray = 4, kRole = 5, kService = 6, kOther = 7;
        // deer and raccoons are roles too, so they come first
        public static int Class(bool deer, bool raccoon, bool unicorn, bool wildHorse, bool stray, bool role, bool service)
        {
            return deer ? kDeer : raccoon ? kRaccoon : unicorn ? kUnicorn : wildHorse ? kHorse : stray ? kStray : role ? kRole : service ? kService : kOther;
        }

        public const int kNone = 0, kHh = 1, kTied = 2, kNotVisitor = 3, kVisitors = 4;
        // mask: bit per holder category; hh: a household, selected or unknown-scope holder; tied: a holder with a household relationship
        public static int Verdict(int mask, bool hh, bool tied)
        {
            return hh ? kHh : tied ? kTied : (mask & (1 << kOther)) != 0 ? kNotVisitor : mask != 0 ? kVisitors : kNone;
        }

        // one value per sample: lots per column; the first seven are the categories kDeer..kService
        public const int kHeld = 7, kOnLot = 8, kPassing = 9, kHhLots = 10, kTiedLots = 11, kOtherLots = 12, kScripted = 13, kReason = 14, kCols = 15;
        static readonly string[] sNames = { "deer", "raccoon", "unicorn", "horse", "stray", "role", "service", "held", "onlot", "passing", "hh", "tied", "other", "scripted", "reason" };

        // one lot with holders into a sample. free: no other reason keeps it loaded; freeNoScript: none but a script reason
        public static void Add(int[] s, int verdict, int mask, bool free, bool freeNoScript, bool onLot, bool crossOnly)
        {
            if (verdict == kHh) s[kHhLots]++;
            else if (verdict == kTied) s[kTiedLots]++;
            else if (verdict == kNotVisitor) s[kOtherLots]++;
            else if (verdict == kVisitors)
            {
                if (free)
                {
                    s[kHeld]++;
                    for (int i = 0; i < kOther; i++) if ((mask & (1 << i)) != 0) s[i]++;
                    if (onLot) s[kOnLot]++;
                    if (crossOnly) s[kPassing]++;
                }
                else if (freeNoScript && (mask & (1 << kService)) != 0) s[kScripted]++;
                else s[kReason]++;
            }
        }

        // lots from next until the deadline, at least one per step; returns where the next step starts
        public delegate long Clock();   // the game build has no Func<T>
        public static int Slice(int next, int count, Clock now, long until, Action<int> visit)
        {
            while (next < count) { visit(next++); if (now() >= until) break; }
            return next;
        }

        public sealed class Sum
        {
            public int Samples; readonly long[] total = new long[kCols]; readonly int[] peak = new int[kCols];
            // adds a finished sample; " name=now/average/peak" per column
            public string Take(int[] s)
            {
                Samples++;
                StringBuilder b = new StringBuilder();
                for (int i = 0; i < kCols; i++)
                {
                    total[i] += s[i]; if (s[i] > peak[i]) peak[i] = s[i];
                    b.Append(' ').Append(sNames[i]).Append('=').Append(s[i]).Append('/').Append(((double)total[i] / Samples).ToString("0.00", CultureInfo.InvariantCulture)).Append('/').Append(peak[i]);
                }
                return b.ToString();
            }
        }
    }
}
