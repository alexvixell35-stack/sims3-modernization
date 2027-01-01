using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lotlists (docs/12575, on): two searches over every object of a lot are answered from what the game already knows.
    //   Sims on a lot (GetObjects / CountObjects of Sim, any room): the lot's own lists of people and animals (Lot.GetAllActors). They leave out
    //   Bonehilda, so a game that has seen her coffin searches as before. Rides AbqHook (AbsentQuery.cs).
    //   Lot.FindCallbox: the call box found last time, while it still stands on that lot.
    //   Every 64th answer is compared with the engine's; one that differs ends the shortcut for the session. The order may differ, that is counted.
    // Counters [120625-120632]: would (off) / fixed (on) / errors / compared / differed / same Sims in another order / call box answers / Sim answers.
    public static partial class Fixes
    {
        const int kLlsSlot = 120625;
        static readonly int kSwLls = SwSlot("lotlists");
        static readonly Dictionary<Lot, Callbox> sLlsBox = new Dictionary<Lot, Callbox>();
        static bool sLlsOff, sLlsBoxReady;
        static int sLlsAnswers;

        static void ApplyLotLists()
        {
            Patch(typeof(Lot), "FindCallbox", Type.EmptyTypes, typeof(LlsHook), "FindHook", "FindOrig");
            sLlsBoxReady = sSwapsByHook.ContainsKey(typeof(LlsHook));
            if (!sAbqReady || !sLlsBoxReady)
            {
                string off = "lotlists: OFF for this session:" + (sAbqReady ? "" : " the Sims of a lot (the object searches are not hooked)") + (sLlsBoxReady ? "" : " the call box (Lot.FindCallbox is not hooked)");
                AppliedLog().Add(off);
                sAbqLate = sAbqLate == null ? off : sAbqLate + "; " + off;  // written by AbqLateLog (AbsentQuery.cs)
                World.OnWorldLoadFinishedEventHandler += delegate { AbqLateLog(); };
            }
            World.OnWorldLoadStartedEventHandler += delegate { sLlsBox.Clear(); };
            World.OnWorldQuitEventHandler += delegate { sLlsBox.Clear(); };
        }

        static bool LlsCompareNow() { return (++sLlsAnswers & 63) == 0; }

        static void LlsCompared(bool same)
        {
            int[] c = PatchCounters();
            c[kLlsSlot + 3]++;
            if (same) return;
            c[kLlsSlot + 4]++;
            sLlsOff = true;
        }

        // the lot's own list, or null: search as before. The caller is on the Sim thread, outside a world load (AbqLive).
        static List<Sim> LlsSims(Type type, ulong lotId, int roomId)
        {
            if (sLlsOff || roomId != -1 || !ReferenceEquals(type, typeof(Sim))) return null;
            try
            {
                if (sAbqSeen.ContainsKey(typeof(BonehildaCoffin))) return null;
                if (!SwOn(kSwLls)) { PatchCounters()[kLlsSlot]++; return null; }
                Lot lot = LotManager.GetLot(lotId);
                if (lot == null || lot.IsWorldLot) return null; // the engine gives no Sims for the world lot (solo-2212a)
                List<Sim> l = lot.GetAllActors();
                int[] c = PatchCounters();
                c[kLlsSlot + 1]++;
                c[kLlsSlot + 7]++;
                return l;
            }
            catch (Exception) { PatchCounters()[kLlsSlot + 2]++; sLlsOff = true; return null; }
        }

        // 0 the same Sims in the same order, 1 another order, 2 other Sims
        static int LlsSame(List<Sim> l, Array a)
        {
            int n = a == null ? 0 : a.Length;
            if (n != l.Count) return 2;
            int r = 0;
            for (int i = 0; i < n; i++)
            {
                Sim s = a.GetValue(i) as Sim;
                if (ReferenceEquals(s, l[i])) continue;
                if (!l.Contains(s)) return 2;
                r = 1;
            }
            return r;
        }

        public class LlsHook
        {
            public Callbox FindHook()
            {
                Lot lot = (Lot)(object)this;
                if (sLlsOff || OnWorker() || !OnSimThread()) return FindOrig();
                Callbox k;
                if (sLlsBox.TryGetValue(lot, out k) && !k.HasBeenDestroyed && k.InWorld && ReferenceEquals(k.LotCurrent, lot))
                {
                    int[] c = PatchCounters();
                    if (!SwOn(kSwLls)) { c[kLlsSlot]++; return FindOrig(); }
                    c[kLlsSlot + 1]++;
                    c[kLlsSlot + 6]++;
                    if (!LlsCompareNow()) return k;
                    Callbox g = FindOrig();
                    LlsCompared(ReferenceEquals(g, k));
                    return g;
                }
                k = FindOrig();
                if (k != null) sLlsBox[lot] = k; else sLlsBox.Remove(lot);
                return k;
            }
            public Callbox FindOrig() { return null; } // Lot.FindCallbox
        }
    }
}
