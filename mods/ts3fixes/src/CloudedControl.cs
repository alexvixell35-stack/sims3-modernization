using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;

namespace Ts3Fixes
{
    // docs/2017 never-clouded control test (test only, no switch): one dump of each lot's time-driven state, so a clouded run (born
    // lots held out for sim days, then paged in with catch-up) can be compared with a vanilla run of the same steps ([Clouded] Born=0).
    // tools/harness/clouded-control.ts reads the lines of both job logs. Lines, per lot:
    //   clockstate: lot=0x.. out=1                                   (clouded at the dump: not compared)
    //   clockstate: lot=0x.. objs=N plants=N growth=State:n,.. water=x.xx
    //   clockstate: lot=0x.. classes[i]=Class:n,..                   (every class on the lot, Sims left out, 30 per line)
    // and one "clockstate: done lots=N out=N lines=N" line, also the call's answer. Reads only.
    public static partial class Fixes
    {
        public static string CloudedControlDump(string op)
        {
            if (op != "dump") return "clockstate: unknown op " + op;
            int lots = 0, outN = 0, lines = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                lots++;
                ulong id = lot.LotId;
                string at = "clockstate: lot=0x" + id.ToString("X16") + " ";
                if (CbNotDone(id) || RcIsOut(id)) { outN++; DiagLine(at + "out=1"); lines++; continue; }
                SortedDictionary<string, int> classes = new SortedDictionary<string, int>(StringComparer.Ordinal);
                SortedDictionary<string, int> growth = new SortedDictionary<string, int>(StringComparer.Ordinal);
                int objs = 0, plants = 0;
                double water = 0;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g is Sim || g.HasBeenDestroyed) continue;
                    objs++;
                    string c = g.GetType().Name;
                    int n;
                    classes.TryGetValue(c, out n);
                    classes[c] = n + 1;
                    Plant p = g as Plant;
                    if (p == null) continue;
                    plants++;
                    string s = p.GrowthState.ToString();
                    growth.TryGetValue(s, out n);
                    growth[s] = n + 1;
                    water += p.WaterLevel;
                }
                DiagLine(at + "objs=" + objs + " plants=" + plants + " growth=" + CcJoin(growth, 0, int.MaxValue) + " water=" + (plants > 0 ? water / plants : 0).ToString("F2"));
                lines++;
                for (int i = 0; i * 30 < classes.Count; i++) { DiagLine(at + "classes[" + i + "]=" + CcJoin(classes, i * 30, 30)); lines++; }
            }
            string done = "clockstate: done lots=" + lots + " out=" + outN + " lines=" + lines;
            DiagLine(done);
            return done;
        }

        static string CcJoin(SortedDictionary<string, int> d, int skip, int take)
        {
            StringBuilder b = new StringBuilder();
            int i = 0;
            foreach (KeyValuePair<string, int> kv in d)
            {
                if (i++ < skip) continue;
                if (take-- <= 0) break;
                if (b.Length > 0) b.Append(',');
                b.Append(kv.Key).Append(':').Append(kv.Value);
            }
            return b.Length > 0 ? b.ToString() : "-";
        }
    }
}
