using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12574, script cost, same answers, on by default. [read in decompiled code]
    // absentquery: the engine's object searches walk every object of the world (or lot) whatever the kind asked for, about 3 ms a call in a big
    //   town (docs/960). Many of them ask for a kind the town does not have: a sphinx, a pyramid, a dance floor. Such a kind is remembered and
    //   answered with "none" until an object of it appears.
    //   A kind counts as absent only when (1) a real search of the whole world found none and (2) no object of it has passed GameObject.Init
    //   since the game was started. Every GameObject passes Init, at creation and at load, also one in an inventory; the note is taken before
    //   the object's own OnCreation runs. An object of a new class drops every remembered kind it belongs to.
    //   Nothing is answered during a world load or off the Sim thread. Every 64th answer is compared with the engine's; one that differs ends
    //   the shortcut for the session.
    // Counters [120618-120624]: would (off) / fixed (on) = searches not needed / errors / compared / differed / kinds absent now / world searches to learn.
    public static partial class Fixes
    {
        const int kAbqSlot = 120618;
        static readonly int kSwAbq = SwSlot("absentquery");
        static readonly Dictionary<Type, bool> sAbqSeen = new Dictionary<Type, bool>();     // classes that passed Init, never cleared
        static readonly Dictionary<Type, bool> sAbqAbsent = new Dictionary<Type, bool>();   // kinds asked for and not in the world
        static readonly Dictionary<Type, int> sAbqMiss = new Dictionary<Type, int>();       // empty lot searches of a kind not known to be absent
        static bool sAbqReady, sAbqHold = true, sAbqOff, sAbqLearning;
        static int sAbqAnswers, sAbqNullWorld = -1, sAbqNullLot = -1;                      // does the engine give null (1) or an empty array (0) for "none"? -1: not seen yet

        static string sAbqLate;  // the log line that is still to be written

        static void AbqLateLog() { if (sAbqLate != null && DiagLine(sAbqLate)) sAbqLate = null; }

        static void ApplyAbsentQuery()
        {
            if (Instantiator.kHotCallCensus) { AppliedLog().Add("absentquery: the caller census holds the search, not patched"); return; }
            bool a = Patch(typeof(ScriptCore.Queries), "CountObjects", new Type[] { typeof(Type) }, typeof(AbqHook), "CountHook", "CountOrig");
            bool b = Patch(typeof(ScriptCore.Queries), "CountObjects", new Type[] { typeof(Type), typeof(ulong), typeof(int) }, typeof(AbqHook), "CountLotHook", "CountLotOrig");
            bool c = Patch(typeof(ScriptCore.Queries), "GetObjects", new Type[] { typeof(Type) }, typeof(AbqHook), "GetHook", "GetOrig");
            bool d = Patch(typeof(ScriptCore.Queries), "GetObjects", new Type[] { typeof(Type), typeof(ulong), typeof(int) }, typeof(AbqHook), "GetLotHook", "GetLotOrig");
            sAbqReady = a && b && c && d;
            if (!sAbqReady)
            {
                sAbqLate = "absentquery: OFF for this session, something searched for objects before its hooks went in (searches hooked: " + a + "/" + b + "/" + c + "/" + d + ")";
                AppliedLog().Add(sAbqLate);
                World.OnWorldLoadFinishedEventHandler += delegate { AbqLateLog(); };  // at the start of the game the log file may not be open yet; ApplyTuned writes it itself when it runs inside this event
            }
            World.OnWorldLoadStartedEventHandler += delegate { sAbqHold = true; AbqForget(); };
            World.OnWorldLoadFinishedEventHandler += delegate { AbqForget(); sAbqHold = false; };
            World.OnWorldQuitEventHandler += delegate { sAbqHold = true; AbqForget(); };
        }

        static void AbqForget() { sAbqAbsent.Clear(); sAbqMiss.Clear(); }

        // GameObject.Init (DrInitHook), before EA's body
        static void AbqInit(GameObject o)
        {
            try
            {
                Type t = o.GetType();
                if (sAbqSeen.ContainsKey(t)) return;
                sAbqSeen[t] = true;
                if (sAbqAbsent.Count == 0) return;
                List<Type> gone = null;
                foreach (Type k in sAbqAbsent.Keys) if (k.IsAssignableFrom(t)) { if (gone == null) gone = new List<Type>(); gone.Add(k); }
                if (gone != null) foreach (Type k in gone) sAbqAbsent.Remove(k);
            }
            catch (Exception) { sAbqOff = true; PatchCounters()[kAbqSlot + 2]++; }
        }

        // may a search for this kind be answered or learned from now?
        static bool AbqLive(Type t) { return sAbqReady && !sAbqHold && !sAbqOff && !sAbqLearning && t != null && !OnWorker() && OnSimThread(); }

        // true: the kind is absent and the switch is on, the caller answers "none"
        static bool AbqSkip(Type t)
        {
            if (!sAbqAbsent.ContainsKey(t)) return false;
            if (!SwOn(kSwAbq)) { PatchCounters()[kAbqSlot]++; return false; }
            PatchCounters()[kAbqSlot + 1]++;
            return true;
        }

        static bool AbqCompareNow() { return (++sAbqAnswers & 63) == 0; }

        static void AbqCompared(uint found)
        {
            int[] c = PatchCounters();
            c[kAbqSlot + 3]++;
            if (found == 0) return;
            c[kAbqSlot + 4]++;
            sAbqOff = true;
            AbqForget();
        }

        // the whole world was searched and nothing found
        static void AbqLearn(Type t)
        {
            if (sAbqAbsent.ContainsKey(t)) return;
            foreach (Type s in sAbqSeen.Keys) if (t.IsAssignableFrom(s)) { sAbqMiss[t] = int.MinValue; return; } // it existed once: not remembered
            sAbqAbsent[t] = true;
            PatchCounters()[kAbqSlot + 5] = sAbqAbsent.Count;
        }

        // a lot has none: after four such answers the whole world is asked once
        static void AbqLotEmpty(Type t, AbqHook q)
        {
            int n;
            sAbqMiss.TryGetValue(t, out n);
            if (n < 0) return;
            sAbqMiss[t] = ++n;
            if (n != 4) return;
            sAbqMiss[t] = int.MinValue;
            sAbqLearning = true;
            try { PatchCounters()[kAbqSlot + 6]++; if (q.CountOrig(t) == 0) AbqLearn(t); }
            finally { sAbqLearning = false; }
        }

        static uint AbqLen(Array a) { return a == null ? 0u : (uint)a.Length; }

        // this = ScriptCore.Queries
        public class AbqHook
        {
            public uint CountHook(Type type)
            {
                if (!AbqLive(type)) return CountOrig(type);
                if (AbqSkip(type)) { if (!AbqCompareNow()) return 0; uint g = CountOrig(type); AbqCompared(g); return g; }
                uint n = CountOrig(type);
                if (n == 0) AbqLearn(type);
                return n;
            }
            public uint CountOrig(Type type) { return 0; } // ScriptCore.Queries.CountObjects(Type)

            public uint CountLotHook(Type type, ulong lotId, int roomId)
            {
                if (!AbqLive(type)) return CountLotOrig(type, lotId, roomId);
                List<Sims3.Gameplay.Actors.Sim> own = LlsSims(type, lotId, roomId); // LotLists.cs (docs/12575)
                if (own != null) { if (!LlsCompareNow()) return (uint)own.Count; uint w = CountLotOrig(type, lotId, roomId); LlsCompared(w == own.Count); return w; }
                if (AbqSkip(type)) { if (!AbqCompareNow()) return 0; uint g = CountLotOrig(type, lotId, roomId); AbqCompared(g); return g; }
                uint n = CountLotOrig(type, lotId, roomId);
                if (n == 0) AbqLotEmpty(type, this);
                return n;
            }
            public uint CountLotOrig(Type type, ulong lotId, int roomId) { return 0; } // ScriptCore.Queries.CountObjects(Type, ulong, int)

            public Array GetHook(Type type)
            {
                if (!AbqLive(type)) return GetOrig(type);
                if (sAbqNullWorld >= 0 && AbqSkip(type)) { if (!AbqCompareNow()) return sAbqNullWorld == 1 ? null : Array.CreateInstance(type, 0); Array g = GetOrig(type); AbqCompared(AbqLen(g)); return g; }
                Array a = GetOrig(type);
                if (AbqLen(a) == 0) { sAbqNullWorld = a == null ? 1 : 0; AbqLearn(type); }
                return a;
            }
            public Array GetOrig(Type type) { return null; } // ScriptCore.Queries.GetObjects(Type)

            public Array GetLotHook(Type type, ulong lotId, int roomId)
            {
                if (!AbqLive(type)) return GetLotOrig(type, lotId, roomId);
                List<Sims3.Gameplay.Actors.Sim> own = LlsSims(type, lotId, roomId); // LotLists.cs (docs/12575)
                if (own != null)
                {
                    if (!LlsCompareNow()) return own.ToArray();
                    Array w = GetLotOrig(type, lotId, roomId);
                    int same = LlsSame(own, w);
                    if (same == 1) PatchCounters()[kLlsSlot + 5]++;
                    LlsCompared(same != 2);
                    return w;
                }
                if (sAbqNullLot >= 0 && AbqSkip(type)) { if (!AbqCompareNow()) return sAbqNullLot == 1 ? null : Array.CreateInstance(type, 0); Array g = GetLotOrig(type, lotId, roomId); AbqCompared(AbqLen(g)); return g; }
                Array a = GetLotOrig(type, lotId, roomId);
                if (AbqLen(a) == 0) { sAbqNullLot = a == null ? 1 : 0; AbqLotEmpty(type, this); }
                return a;
            }
            public Array GetLotOrig(Type type, ulong lotId, int roomId) { return null; } // ScriptCore.Queries.GetObjects(Type, ulong, int)
        }
    }
}
