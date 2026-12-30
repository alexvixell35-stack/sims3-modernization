using System.Collections.Generic;

namespace Ts3Fixes
{
    // Lot retry references, the part without the game (tools/selftest/cloudedretryrefs): the object table of a short lot's load is kept and
    // handed back to the retry's reader, so a skipped live object and a newly created one point at each other.
    public static class CloudedRetryRefsCore
    {
        public delegate object ProxyOf(object o);       // the object's script proxy, null = not bound
        public delegate bool Destroyed(object o);

        public sealed class Kept
        {
            public int Count, Bytes, Objects;           // the load it came from; entries held
            public bool Tasks;                          // that load had a TaskStateCollection
            public bool Lost;                           // EA disposed one of its scripts: not in the table, maybe referenced
            public object[][] Tables;
            public object[][] Proxies;                  // as captured
        }

        // keep == false: never held (TaskStateCollection: EndLoadObjects disposes it, the retry reads its own)
        public delegate bool Keep(object o);

        public static Kept Capture(object[][] tables, int count, int bytes, ProxyOf proxy, Keep keep)
        {
            Kept k = new Kept(); k.Count = count; k.Bytes = bytes;
            k.Tables = new object[tables.Length][]; k.Proxies = new object[tables.Length][];
            for (int i = 0; i < count; i++)
            {
                object o = tables[i >> 8][i & 255];
                if (o == null) continue;
                if (!keep(o)) { k.Tasks = true; continue; }
                if (k.Tables[i >> 8] == null) { k.Tables[i >> 8] = new object[256]; k.Proxies[i >> 8] = new object[256]; }
                k.Tables[i >> 8][i & 255] = o; k.Proxies[i >> 8][i & 255] = proxy(o); k.Objects++;
            }
            return k;
        }

        // null = the table may be seeded, else why not. All entries are checked before any is seeded.
        // shortcut: an entry never bound and then disposed by script code looks like any never bound one; needs a per-type disposed mark.
        public static string Check(Kept k, int count, int bytes, ProxyOf proxy, Destroyed destroyed)
        {
            if (k == null || k.Tables == null) return "no table of the first load";
            if (k.Lost) return "EA dropped a script in the first load";
            if (count != k.Count || bytes != k.Bytes) return "the table is from another load";
            for (int i = 0; i < count; i++)
            {
                object[] t = k.Tables[i >> 8];
                object o = t == null ? null : t[i & 255];
                if (o == null) continue;
                object was = k.Proxies[i >> 8][i & 255];
                if (!ReferenceEquals(proxy(o), was)) return was == null ? "an entry was bound since" : "an entry was disposed";
                if (was != null && destroyed(o)) return "an entry was disposed";
            }
            return null;
        }

        // offset < 0: EA's LoadObject returns the table entry. index -> was bound when captured
        public static Dictionary<int, bool> Seed(Kept k, object[][] tables, int[][] offsets)
        {
            Dictionary<int, bool> seeded = new Dictionary<int, bool>();
            for (int i = 0; i < k.Count; i++)
            {
                object[] t = k.Tables[i >> 8];
                object o = t == null ? null : t[i & 255];
                if (o == null) continue;
                tables[i >> 8][i & 255] = o; offsets[i >> 8][i & 255] = -1;
                seeded[i] = k.Proxies[i >> 8][i & 255] != null;
            }
            return seeded;
        }

        // before EndLoadObjects: ExecutePostLoads passes over null, so no seeded object is post-loaded twice
        public static void Unseed(Dictionary<int, bool> seeded, object[][] tables)
        {
            foreach (int i in seeded.Keys) tables[i >> 8][i & 255] = null;
        }
    }
}
// mutant: ["offset left in place","offsets[i >> 8][i & 255] = -1;",""]
// mutant: ["task states kept","if (!keep(o)) { k.Tasks = true; continue; }","if (!keep(o)) k.Tasks = true;"]
// mutant: ["no count / length check","if (count != k.Count || bytes != k.Bytes)","if (false)"]
// mutant: ["no bound check","if (!ReferenceEquals(proxy(o), was))","if (false)"]
// mutant: ["no destroyed check","if (was != null && destroyed(o))","if (false)"]
// mutant: ["lost table accepted","if (k.Lost)","if (false)"]
// mutant: ["post-loaded twice","foreach (int i in seeded.Keys) tables[i >> 8][i & 255] = null;",""]
