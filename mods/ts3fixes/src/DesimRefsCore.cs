using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // docs/handoff/desim-dead-refs-fix-1213.md: who still holds a Sim object our code removes. Pure rules and one reflection walk over
    // a holder's fields, no game types, so tools/selftest/desimrefs runs them offline. DesimRefs.cs applies them to EA's situations
    // and alarm timers.
    // check for the mutants: --check "node tools/selftest/desimrefs/run.ts"
    // mutant: ["fade clears a household Sim","return !same ? kLeave : player ? kHousehold : kClear;","return !same ? kLeave : kClear;"]
    // mutant: ["fade clears any Sim","return !same ? kLeave : player ? kHousehold : kClear;","return player ? kHousehold : kClear;"]
    // mutant: ["clean clears live Sims","return !destroyed ? kLeave : player ? kHousehold : kClear;","return player ? kHousehold : kClear;"]
    // mutant: ["clean clears household objects","return !destroyed ? kLeave : player ? kHousehold : kClear;","return !destroyed ? kLeave : kClear;"]
    // mutant: ["running counts as stored","return !rootOnEaList;","return true;"]
    // mutant: ["keep ignores the switch","return on && !player && running && !conversation && named;","return !player && running && !conversation && named;"]
    // mutant: ["keep counts conversations","return on && !player && running && !conversation && named;","return on && !player && running && named;"]
    // mutant: ["keep counts exited situations","return on && !player && running && !conversation && named;","return on && !player && !conversation && named;"]
    // mutant: ["keep scan has no cap","return read >= kKeepRootCap;","return false;"]
    // mutant: ["keep scan stops one early","return read >= kKeepRootCap;","return read >= kKeepRootCap - 1;"]
    // mutant: ["keep memo never expires","return kept && ageS >= 0 && ageS < kKeepMemoS;","return kept && ageS >= 0;"]
    // mutant: ["keep memo reuses a miss","return kept && ageS >= 0 && ageS < kKeepMemoS;","return ageS >= 0 && ageS < kKeepMemoS;"]
    // mutant: ["keep memo trusts a clock that went back","return kept && ageS >= 0 && ageS < kKeepMemoS;","return kept && ageS < kKeepMemoS;"]
    // mutant: ["save pass has no time budget","return done == 0 || (done < kSaveMaxSims && msUsed < kSaveBudgetMs);","return done == 0 || done < kSaveMaxSims;"]
    // mutant: ["save pass has no Sim cap","return done == 0 || (done < kSaveMaxSims && msUsed < kSaveBudgetMs);","return done == 0 || msUsed < kSaveBudgetMs;"]
    // mutant: ["save pass may do nothing","return done == 0 || (done < kSaveMaxSims && msUsed < kSaveBudgetMs);","return done < kSaveMaxSims && msUsed < kSaveBudgetMs;"]
    // mutant: ["gone pass before the dispose","if (destroyed && !descStillHasIt) return kGoneRun;","if (destroyed) return kGoneRun;"]
    // mutant: ["gone pass never drops","return ageS > kGoneMaxS ? kGoneDrop : kGoneWait;","return kGoneWait;"]
    // mutant: ["timer with an owner ended","return nodeCallback && !alarmHasOwner && nodeOwnerHit;","return nodeCallback && nodeOwnerHit;"]
    // mutant: ["timer of another Sim ended","return nodeCallback && !alarmHasOwner && nodeOwnerHit;","return nodeCallback && !alarmHasOwner;"]
    // mutant: ["count-only writes a field","if (a == kClear) { n++; if (write) f.SetValue(holder, null); }","if (a == kClear) { n++; f.SetValue(holder, null); }"]
    // mutant: ["count-only writes a list","if (!write) continue;",""]
    // mutant: ["household list item removed","if (a == kHousehold) { k++; continue; }\n                if (a != kClear) continue;\n                n++;\n                if (!write) continue;","if (a == kLeave) continue;\n                n++;\n                if (!write) continue;"]
    // mutant: ["array shrinks or throws","if (l.IsFixedSize) l[i] = null; else l.RemoveAt(i);","l.RemoveAt(i);"]
    // mutant: ["pair items skipped","if (!t.IsGenericType || !t.Name.StartsWith(\"Pair`\")) return kLeave;","return kLeave;"]
    // mutant: ["map values skipped","if (a == kLeave) a = WithOther(Item(e.Value, decide, other), e.Key, other);",""]
    // mutant: ["a household Sim on the other side of an entry is ignored","other(otherSide) == kHousehold ? kHousehold : a","other(otherSide) == kHousehold ? a : a"]
    // mutant: ["map entry with a household key dropped","if (a == kLeave) a = WithOther(Item(e.Value, decide, other), e.Key, other);","if (a == kLeave) a = Item(e.Value, decide, other);"]
    // mutant: ["pair with a household Sim on its other side dropped","return WithOther(a, side[1 - i], other);","return a;"]
    // mutant: ["map entries never removed","if (write && drop != null) foreach (object key in drop) d.Remove(key);",""]
    // mutant: ["detection line loses the fix flag","\"fix=\" + (fix ? 1 : 0)","\"fix=1\""]
    // mutant: ["detection line calls a household Sim an NPC","(player ? \"household\" : \"npc\")","\"npc\""]
    // mutant: ["detection line loses the field","key.Substring(dot + 1)) + \" n=\"","key.Substring(0, dot)) + \" n=\""]
    // mutant: ["base fields skipped","x != typeof(object); x = x.BaseType)","x != typeof(object); x = null)"]
    public static class DesimRefsCore
    {
        // One entry of a holder. same: it is the Sim being removed; destroyed: a destroyed Sim object; player: household, selected or
        // unknown scope (unknown counts as household). kLeave = not ours to touch, kClear = drop the entry, kHousehold = it would be
        // dropped but the scope forbids it (counted, never cleared).
        public const int kLeave = 0, kClear = 1, kHousehold = 2;
        // the fade: only the Sim we remove, and never a household Sim's entry
        public static int AtFade(bool same, bool player) { return !same ? kLeave : player ? kHousehold : kClear; }
        // the load clean and the pass after EA's Dispose: only entries that are destroyed Sim objects
        public static int AtClean(bool destroyed, bool player) { return !destroyed ? kLeave : player ? kHousehold : kClear; }

        // A stored situation = one EA's Sim.Dispose never tells: its root is not on EA's list of running situations. Only those are
        // scrubbed at the fade; a running one is EA's until the Sim is gone (Dispose removes the Sim or ends the situation).
        public static bool Stored(bool rootOnEaList) { return !rootOnEaList; }

        // desimsitkeep: an NPC that a running situation names keeps its body. A conversation group (EA's GroupInteractionSituation and
        // its subclasses) does not count: every chat is one, and EA's Dispose takes the Sim out of it.
        public static bool KeepsBody(bool on, bool player, bool running, bool conversation, bool named)
        {
            return on && !player && running && !conversation && named;
        }

        // K2 (docs/51 sec. 852): every path that removes an NPC body asks the keep rule, so one ask is bounded. A situation that can
        // keep nobody (exited, a conversation group) is not read; of the rest at most kKeepRootCap are read, and at the cap the Sim
        // keeps its body. A "keeps" answer is reused for kKeepMemoS real seconds, so a path that asks every frame reads once;
        // "not named" is never reused (a situation may name the Sim a moment later).
        public const int kKeepRootCap = 64;
        public const double kKeepMemoS = 5;
        public static bool KeepCapHit(int read) { return read >= kKeepRootCap; }
        public static bool KeepMemo(bool kept, double ageS) { return kept && ageS >= 0 && ageS < kKeepMemoS; }

        // The pass after the fade waits for EA's Dispose (it clears the description's Sim), at most kGoneMaxS real seconds.
        public const int kGoneWait = 0, kGoneRun = 1, kGoneDrop = 2;
        public const double kGoneMaxS = 180;
        public static int GoneStep(bool destroyed, bool descStillHasIt, double ageS)
        {
            if (destroyed && !descStillHasIt) return kGoneRun;
            return ageS > kGoneMaxS ? kGoneDrop : kGoneWait;
        }

        // S1 (docs/51 sec. 852): DsBeforeSave runs the pass after the dispose too, so a body a save ended is not written with its
        // dead references. A save must not get longer by more than this: the first Sim always runs (it pays the one walk of the
        // situations), the next ones only inside the budget and under the Sim cap; the rest wait for the frame after the save.
        public const double kSaveBudgetMs = 50;
        public const int kSaveMaxSims = 64;
        public static bool SaveStep(int done, double msUsed) { return done == 0 || (done < kSaveMaxSims && msUsed < kSaveBudgetMs); }

        // an alarm timer is ours to end only when EA's own clean-up cannot find it: its callback is a wish timer node, the alarm has
        // no owner object (EA's AlarmManager.OnDispose walks its owner index) and the node's Sim is the one asked about
        public static bool OrphanTimer(bool nodeCallback, bool alarmHasOwner, bool nodeOwnerHit) { return nodeCallback && !alarmHasOwner && nodeOwnerHit; }

        static readonly Dictionary<Type, FieldInfo[]> sFields = new Dictionary<Type, FieldInfo[]>();
        // every instance field of t and its bases (private ones too)
        public static FieldInfo[] FieldsOf(Type t)
        {
            FieldInfo[] r;
            if (sFields.TryGetValue(t, out r)) return r;
            List<FieldInfo> l = new List<FieldInfo>();
            for (Type x = t; x != null && x != typeof(object); x = x.BaseType)
                foreach (FieldInfo f in x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && f.FieldType != typeof(string)) l.Add(f);
            return sFields[t] = l.ToArray();
        }

        // decide: kLeave / kClear / kHousehold for one referenced object (null is never asked)
        public delegate int Decide(object o);
        // An entry has two sides (a dictionary's key and value, a pair's First and Second). When one side is to be cleared and the
        // other side is a household, selected or unknown-scope Sim (other answers kHousehold), the entry stays and is counted.
        public static int WithOther(int a, object otherSide, Decide other)
        {
            return a == kClear && other != null && otherSide != null && other(otherSide) == kHousehold ? kHousehold : a;
        }

        // Walks the fields of holder (its own type and every base) and applies decide to each object they name: a plain reference, the items of a list or an array, the keys and values of a dictionary, and the
        // First / Second of a pair item (EA's Pair<Sim, ulong>). write: kClear entries are removed (a field or array slot is set to
        // null, a list item or dictionary entry is taken out). found counts kClear, kept counts kHousehold; where tallies
        // "Type.field" for both. Never throws for one bad field.
        public static void Scrub(object holder, Decide decide, bool write, ref int found, ref int kept, Dictionary<string, int> where) { Scrub(holder, decide, null, write, ref found, ref kept, where); }
        public static void Scrub(object holder, Decide decide, Decide other, bool write, ref int found, ref int kept, Dictionary<string, int> where)
        {
            if (holder == null) return;
            Type t = holder.GetType();
            foreach (FieldInfo f in FieldsOf(t))
            {
                int n = 0, k = 0;
                try
                {
                    object v = f.GetValue(holder);
                    if (v == null || v is string || v is Delegate) continue;
                    IDictionary d = v as IDictionary;
                    IList l = v as IList;
                    if (d != null) ScrubMap(d, decide, other, write, ref n, ref k);
                    else if (l != null) ScrubList(l, decide, other, write, ref n, ref k);
                    else if (!f.FieldType.IsValueType)
                    {
                        int a = decide(v);
                        if (a == kClear) { n++; if (write) f.SetValue(holder, null); }
                        else if (a == kHousehold) k++;
                    }
                }
                catch (Exception) { }
                found += n; kept += k;
                if (where != null && n + k > 0) { string key = f.DeclaringType.Name + "." + f.Name; int had; where.TryGetValue(key, out had); where[key] = had + n + k; }
            }
        }

        // an item itself, or the First / Second of a pair-shaped item
        static int Item(object o, Decide decide, Decide other)
        {
            if (o == null) return kLeave;
            int a = decide(o);
            if (a != kLeave) return a;
            Type t = o.GetType();
            if (!t.IsGenericType || !t.Name.StartsWith("Pair`")) return kLeave;
            object[] side = new object[2];
            string[] names = { "First", "Second" };
            for (int i = 0; i < 2; i++) { FieldInfo f = t.GetField(names[i]); side[i] = f == null || f.FieldType.IsValueType ? null : f.GetValue(o); }
            for (int i = 0; i < 2; i++)
            {
                if (side[i] == null) continue;
                a = decide(side[i]);
                if (a != kLeave) return WithOther(a, side[1 - i], other);
            }
            return kLeave;
        }

        static void ScrubList(IList l, Decide decide, Decide other, bool write, ref int n, ref int k)
        {
            for (int i = l.Count - 1; i >= 0; i--)
            {
                int a = Item(l[i], decide, other);
                if (a == kHousehold) { k++; continue; }
                if (a != kClear) continue;
                n++;
                if (!write) continue;
                if (l.IsFixedSize) l[i] = null; else l.RemoveAt(i);   // an array keeps its length
            }
        }

        static void ScrubMap(IDictionary d, Decide decide, Decide other, bool write, ref int n, ref int k)
        {
            List<object> drop = null;
            foreach (DictionaryEntry e in d)
            {
                int a = WithOther(Item(e.Key, decide, other), e.Value, other);
                if (a == kLeave) a = WithOther(Item(e.Value, decide, other), e.Key, other);
                if (a == kHousehold) { k++; continue; }
                if (a != kClear) continue;
                n++;
                if (drop == null) drop = new List<object>();
                drop.Add(e.Key);
            }
            if (write && drop != null) foreach (object key in drop) d.Remove(key);
        }

        // The detection line (queue.ts NEVER_LOG rule "desimrefs: DEADREF "): a body our code removed is destroyed and disposed, and a
        // holder still names it. One line per holder field. fix: desimrefs was on; scope: npc, or household (household, selected or
        // unknown scope: never cleared); state: running (on EA's list, never written by us), stored (exited or off EA's list) or
        // timer (a wish timer alarm); key: "Type.field" of the walk (the type that declares the field).
        public const string kDeadRef = "desimrefs: DEADREF ";
        public static string DeadRefLine(bool fix, bool player, string state, string key, int n, string sim)
        {
            int dot = key == null ? -1 : key.LastIndexOf('.');
            return kDeadRef + "fix=" + (fix ? 1 : 0) + " scope=" + (player ? "household" : "npc") + " state=" + state
                + " type=" + (dot < 0 ? "?" : key.Substring(0, dot)) + " field=" + (dot < 0 ? (key ?? "?") : key.Substring(dot + 1)) + " n=" + n + " sim=" + sim;
        }

        // "Type.field:n,..." for the census line, largest first, at most max entries
        public static string Where(Dictionary<string, int> where, int max)
        {
            if (where == null || where.Count == 0) return "-";
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>(where);
            l.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { int c = b.Value.CompareTo(a.Value); return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key); });
            string r = "";
            for (int i = 0; i < l.Count && i < max; i++) r += (i > 0 ? "," : "") + l[i].Key + ":" + l[i].Value;
            return l.Count > max ? r + ",+" + (l.Count - max) : r;
        }
    }
}
