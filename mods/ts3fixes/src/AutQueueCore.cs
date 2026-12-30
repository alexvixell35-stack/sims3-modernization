using System.Collections.Generic;

namespace Ts3Fixes
{
    // autqueuehh (docs/983): the game-independent rules. Offline self-check: tools/selftest/autqueue.
    public delegate int AutQueueKind<T>(T entry);  // AutQueueCore.kKindNpc / kKindHousehold

    public static class AutQueueCore
    {
        public const int kKindNpc = 0, kKindHousehold = 1;
        public const int kEa = 0, kHousehold = 1, kNpc = 2;  // the pick: EA's head / the first household entry / the first NPC entry
        public const int kMaxRunDefault = 2, kMaxRunCap = 16;

        public static int MaxRun(int tuned) { return tuned < 1 ? 1 : tuned > kMaxRunCap ? kMaxRunCap : tuned; }

        // Which entry is searched next. EA's order stays unless both kinds wait: then household entries go first, at most
        // maxRun in a row, then one NPC entry.
        public static int Decide(bool householdWaiting, bool npcWaiting, int run, int maxRun)
        {
            if (!householdWaiting || !npcWaiting) return kEa;
            return run >= maxRun ? kNpc : kHousehold;
        }

        // household picks in a row while an NPC waited
        public static int NextRun(int run, bool pickedHousehold, bool npcWaiting) { return pickedHousehold && npcWaiting ? run + 1 : 0; }

        static LinkedListNode<T> FirstOf<T>(LinkedList<T> list, AutQueueKind<T> kind, int want)
        {
            if (list == null) return null;
            for (LinkedListNode<T> n = list.First; n != null; n = n.Next) if (kind(n.Value) == want) return n;
            return null;
        }

        // ea: the queue EA's GetNextAutonomyQueue chose (it searches ea.First next); other: its second queue.
        // Returns the list whose First is searched next. act: move the pick to the front of its list (else compare mode:
        // nothing moves, ea is returned). No entry is added, dropped or changed; only one entry's place in its own list.
        // what: Decide's answer; moved: the pick is not EA's head.
        public static LinkedList<T> Pick<T>(LinkedList<T> ea, LinkedList<T> other, AutQueueKind<T> kind, bool act, int maxRun, ref int run, out int what, out bool moved)
        {
            what = kEa; moved = false;
            if (ea == null || ea.Count == 0) return ea;
            if (other == ea) other = null;
            LinkedListNode<T> head = ea.First, hh, npc;
            LinkedList<T> hhList = ea, npcList = ea;
            if (kind(head.Value) == kKindHousehold)
            {
                hh = head;
                npc = FirstOf(ea, kind, kKindNpc);
                if (npc == null) { npc = FirstOf(other, kind, kKindNpc); npcList = other; }
            }
            else
            {
                npc = head;
                hh = FirstOf(ea, kind, kKindHousehold);
                if (hh == null) { hh = FirstOf(other, kind, kKindHousehold); hhList = other; }
            }
            what = Decide(hh != null, npc != null, run, maxRun);
            LinkedListNode<T> pick = what == kHousehold ? hh : what == kNpc ? npc : head;
            LinkedList<T> list = what == kHousehold ? hhList : what == kNpc ? npcList : ea;
            moved = pick != head;
            run = NextRun(run, pick == hh, npc != null);
            if (!act || !moved) return ea;
            if (pick != list.First) { list.Remove(pick); list.AddFirst(pick); }
            return list;
        }

        public const int kFresh = 2, kRepeat = 3;  // freshfirst (docs/12617): an NPC with something new / one whose last search found nothing
        public const int kFreshRun = 4;            // fresh picks in a row while a repeat waits, then one repeat

        // The last search (minutes ago) came after the queue ran empty: it found nothing.
        public static bool FoundNothing(float sinceSearch, float sinceEmpty, bool searched) { return searched && sinceSearch >= 0f && sinceSearch < sinceEmpty; }

        // list: searched next, its head is an NPC entry. A fresh NPC entry goes before the repeats, at most maxRun in a row while a
        // repeat waits. Within a class EA's order stays. act false: nothing moves, moved tells what would.
        public static void FreshFirst<T>(LinkedList<T> list, AutQueueKind<T> kind, bool act, int maxRun, ref int run, out bool moved)
        {
            moved = false;
            if (list == null || list.Count < 2) { run = 0; return; }
            LinkedListNode<T> fresh = FirstOf(list, kind, kFresh), again = FirstOf(list, kind, kRepeat);
            if (fresh == null || again == null) { run = 0; return; }
            LinkedListNode<T> pick = run >= maxRun ? again : fresh;
            run = pick == fresh ? run + 1 : 0;
            moved = pick != list.First;
            if (act && moved) { list.Remove(pick); list.AddFirst(pick); }
        }

        // a + b without wrapping (counter slots are ints)
        public static int SatAdd(int a, long b) { long s = a + b; return s > int.MaxValue ? int.MaxValue : s < 0 ? 0 : (int)s; }
    }
}
