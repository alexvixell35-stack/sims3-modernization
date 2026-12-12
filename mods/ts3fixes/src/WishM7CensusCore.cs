using System;
using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // docs/924 §5 M7 census (log only: no switch, no counters, changes nothing). How many of the live wish nodes each M7 item
    // would remove or share, so the first item is picked by measured size. WishM7Census.cs reads every manager's active and
    // sleeping nodes into Rows; Tally groups them. Offline self-check: tools/selftest/wishengine/WishM7CensusTest.cs.
    //   glue      M7.3: hidden "Satisfy on Next Heart Beat" nodes (trigger kDnPSynchronizeEvent), a node that only passes on
    //   timers    M7.5: timer nodes, one game alarm each
    //   start     M7.4: nodes made from a potential start node, one per subject up front
    //   identity  M7.1: visible active nodes of one Sim with the same (wish, subject, number): the extra copies
    //   shared    M7.2: hidden listening nodes of one Sim that repeat another's (trigger, wish, subject, number)
    //   pairs     M7.2: listening nodes against their (Sim, event) pairs, one subscription each
    //   twins     not M7: the same tree node (tree, instance) active more than once for one Sim and subject, a duplicate EA
    //             should not make (IsNodeAlreadyActive keys on the tree node); counted apart from the shareable repeats
    //   names     every node by name ("v " visible, "h " hidden) and by tree, so two arms' censuses show which nodes grew
    internal static class WishM7CensusCore
    {
        internal sealed class Row
        {
            public int Mgr;
            public bool Visible, Timer, Sleeping, PotentialStart;
            public ulong Trigger, Tree;
            public uint Prim, Inst;
            public string Subject = "", Name = "";
            public int Number;
        }

        internal sealed class Result
        {
            public int Managers, Nodes, Visible, Hidden, Timers, Sleeping, Glue, PotentialStart;
            public int IdentityNodes, IdentityExtra, IdentityExtraOtherTree;
            public int SharedExtra, Listening, Pairs, Twins;
            public readonly Dictionary<string, int> TopIdentity = new Dictionary<string, int>();
            public readonly Dictionary<string, int> TopShared = new Dictionary<string, int>();
            public readonly Dictionary<string, int> TopGlueAndTimers = new Dictionary<string, int>();
            public readonly Dictionary<string, int> TopTwins = new Dictionary<string, int>();
            public readonly Dictionary<string, int> TopNames = new Dictionary<string, int>();
            public readonly Dictionary<string, int> TopTrees = new Dictionary<string, int>();
        }

        internal static Result Tally(IList<Row> rows, ulong glueTrigger)
        {
            Result r = new Result();
            Dictionary<int, bool> mgrs = new Dictionary<int, bool>();
            Dictionary<string, List<ulong>> ident = new Dictionary<string, List<ulong>>();
            Dictionary<string, int> shared = new Dictionary<string, int>();
            Dictionary<string, bool> pairs = new Dictionary<string, bool>();
            Dictionary<string, bool> nodes = new Dictionary<string, bool>();
            foreach (Row w in rows)
            {
                mgrs[w.Mgr] = true;
                r.Nodes++;
                Add(r.TopNames, (w.Visible ? "v " : "h ") + w.Name, 1);
                Add(r.TopTrees, w.Tree.ToString("X"), 1);
                if (w.Visible) r.Visible++; else r.Hidden++;
                if (w.Sleeping) r.Sleeping++;
                if (w.PotentialStart) r.PotentialStart++;
                if (w.Timer) { r.Timers++; Add(r.TopGlueAndTimers, "timer " + w.Name, 1); continue; }
                if (!w.Visible && w.Trigger == glueTrigger) { r.Glue++; Add(r.TopGlueAndTimers, "glue " + w.Name, 1); }
                if (w.Sleeping) continue;  // a sleeping node has no listener and is not offered
                r.Listening++;
                string nk = w.Mgr + "|" + w.Tree + "|" + w.Inst + "|" + w.Subject;
                if (nodes.ContainsKey(nk)) { r.Twins++; Add(r.TopTwins, w.Name, 1); continue; }  // a twin is not also a repeat
                nodes[nk] = true;
                pairs[w.Mgr + "|" + w.Trigger] = true;
                string k = w.Mgr + "|" + w.Prim + "|" + w.Subject + "|" + w.Number;
                if (w.Visible)
                {
                    List<ulong> trees;
                    if (!ident.TryGetValue(k, out trees)) ident[k] = trees = new List<ulong>();
                    trees.Add(w.Tree);
                    continue;
                }
                k = w.Trigger + "|" + k;
                int c; shared.TryGetValue(k, out c); shared[k] = c + 1;
                if (c > 0) { r.SharedExtra++; Add(r.TopShared, w.Name, 1); }
            }
            r.Managers = mgrs.Count;
            r.Pairs = pairs.Count;
            foreach (List<ulong> trees in ident.Values)
            {
                if (trees.Count < 2) continue;
                r.IdentityNodes += trees.Count;
                r.IdentityExtra += trees.Count - 1;
                Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
                foreach (ulong t in trees) d[t] = true;
                r.IdentityExtraOtherTree += d.Count - 1;
            }
            foreach (Row w in rows)  // names of the wishes with copies, one per node in the group
            {
                if (!w.Visible || w.Timer || w.Sleeping) continue;
                List<ulong> trees;
                if (ident.TryGetValue(w.Mgr + "|" + w.Prim + "|" + w.Subject + "|" + w.Number, out trees) && trees.Count > 1)
                    Add(r.TopIdentity, w.Name, 1);
            }
            return r;
        }

        static void Add(Dictionary<string, int> d, string k, int n) { int c; d.TryGetValue(k, out c); d[k] = c + n; }

        internal static string Format(Result r, int top)
        {
            StringBuilder b = new StringBuilder("wishm7census: managers ").Append(r.Managers)
                .Append(", nodes ").Append(r.Nodes).Append(" (visible ").Append(r.Visible).Append(", hidden ").Append(r.Hidden)
                .Append(", sleeping ").Append(r.Sleeping).Append("); listening ").Append(r.Listening)
                .Append(" in ").Append(r.Pairs).Append(" (Sim, event) pairs; M7.3 glue ").Append(r.Glue)
                .Append("; M7.5 timers ").Append(r.Timers).Append("; M7.4 from a potential start node ").Append(r.PotentialStart)
                .Append("; M7.1 visible nodes sharing a wish ").Append(r.IdentityNodes).Append(", extra copies ").Append(r.IdentityExtra)
                .Append(" (from another tree ").Append(r.IdentityExtraOtherTree).Append("); M7.2 hidden nodes repeating another's check ")
                .Append(r.SharedExtra).Append("; the same tree node active twice for one Sim and subject ").Append(r.Twins);
            Top(b, "; top wishes with copies (nodes):", r.TopIdentity, top);
            Top(b, "; top repeated checks:", r.TopShared, top);
            Top(b, "; top glue and timers:", r.TopGlueAndTimers, top);
            Top(b, "; top twins:", r.TopTwins, top);
            Top(b, "; top nodes by name:", r.TopNames, top * 3);
            Top(b, "; nodes by tree:", r.TopTrees, top);
            return b.ToString();
        }

        static void Top(StringBuilder b, string head, Dictionary<string, int> d, int top)
        {
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(d);
            l.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { int c = y.Value.CompareTo(x.Value); return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key); });
            b.Append(head);
            for (int i = 0; i < l.Count && i < top; i++) b.Append(' ').Append(l[i].Key).Append(" x").Append(l[i].Value).Append(';');
        }
    }
}
