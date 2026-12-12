using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // docs/924 M7.2 shadow (log only: no switch, no counters, changes nothing). M7.2 would run a wish check once per event for
    // all of one Sim's listening nodes with the same (wish primitive, subject, number) and give every node that answer. This
    // tally says whether that is safe and what it saves, from EA's own calls: within one event, a call whose key was already
    // checked is a repeat; its answer agrees or disagrees with the first one. A primitive whose check changed the node's own
    // progress (InternalCount, data list, MiscData) at any call is "stateful": sharing its answer would skip that progress,
    // so its repeats are not shareable. Shareable = repeats of primitives never seen stateful; their time is the saving.
    // Offline self-check: tools/selftest/wishengine/WishSharedShadowTest.cs. Game side: WishSharedShadow.cs.
    // shortcut: one event at a time (a nested event resets the table), so repeats across a nested event are not counted;
    // upgrade to a per-event table if the nested share turns out large.
    internal sealed class WishSharedShadowCore
    {
        internal sealed class Prim
        {
            public string Name = "";
            public long Calls, Repeats, Agree, Disagree, RepeatUs, Us;
            public bool Stateful;
        }

        object mEvent;
        readonly Dictionary<string, bool> mSeen = new Dictionary<string, bool>();
        internal readonly Dictionary<uint, Prim> Prims = new Dictionary<uint, Prim>();
        internal long Events;

        internal void Reset() { mEvent = null; mSeen.Clear(); Prims.Clear(); Events = 0; }

        // One EA feedback call: ev = the Event object, key = Sim + primitive + subject + number, done = the check said complete,
        // changed = the node's own progress changed in the call, us = its time.
        internal void Record(object ev, string key, uint prim, string name, bool done, bool changed, long us)
        {
            if (!ReferenceEquals(ev, mEvent)) { mEvent = ev; mSeen.Clear(); Events++; }
            Prim p;
            if (!Prims.TryGetValue(prim, out p)) { Prims[prim] = p = new Prim(); p.Name = name ?? ""; }
            p.Calls++; p.Us += us;
            if (changed) p.Stateful = true;
            bool first;
            if (mSeen.TryGetValue(key, out first))
            {
                p.Repeats++; p.RepeatUs += us;
                if (first == done) p.Agree++; else p.Disagree++;
            }
            else mSeen[key] = done;
        }

        internal string Format(int top)
        {
            long calls = 0, us = 0, rep = 0, shareRep = 0, shareUs = 0, shareDis = 0, statefulRep = 0;
            List<Prim> l = new List<Prim>(Prims.Values);
            foreach (Prim p in l)
            {
                calls += p.Calls; us += p.Us; rep += p.Repeats;
                if (p.Stateful) statefulRep += p.Repeats;
                else { shareRep += p.Repeats; shareUs += p.RepeatUs; shareDis += p.Disagree; }
            }
            StringBuilder b = new StringBuilder("wishsharedshadow: events ").Append(Events).Append(", calls ").Append(calls)
                .Append(", ms ").Append(us / 1000).Append(", repeats ").Append(rep).Append(" (stateful ").Append(statefulRep)
                .Append("), shareable ").Append(shareRep).Append(" (ms ").Append(shareUs / 1000).Append(", disagree ").Append(shareDis)
                .Append("), primitives ").Append(l.Count);
            l.Sort(delegate(Prim x, Prim y) { int c = (y.Stateful ? 0 : y.RepeatUs).CompareTo(x.Stateful ? 0 : x.RepeatUs); return c != 0 ? c : string.CompareOrdinal(x.Name, y.Name); });
            b.Append(" | top shareable:");
            for (int i = 0, n = 0; i < l.Count && n < top; i++)
                if (!l[i].Stateful && l[i].Repeats > 0) { n++; b.Append(' ').Append(l[i].Name).Append(" rep ").Append(l[i].Repeats).Append('/').Append(l[i].Calls).Append(" us ").Append(l[i].RepeatUs).Append(l[i].Disagree > 0 ? " DISAGREE " + l[i].Disagree : "").Append(';'); }
            b.Append(" | disagree:");
            foreach (Prim p in l) if (!p.Stateful && p.Disagree > 0) b.Append(' ').Append(p.Name).Append(' ').Append(p.Disagree).Append('/').Append(p.Repeats).Append(';');
            b.Append(" | stateful:");
            foreach (Prim p in l) if (p.Stateful) b.Append(' ').Append(p.Name).Append(" rep ").Append(p.Repeats).Append('/').Append(p.Calls).Append(';');
            return b.ToString();
        }
    }
}
