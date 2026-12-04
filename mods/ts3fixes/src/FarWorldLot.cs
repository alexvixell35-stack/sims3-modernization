using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FO-15, world-lot and lot-less objects (docs/358 §15; decisions in §15.1). A park skips one lot's own alarm manager
    // (FO-4). The world lot is never far (docs/350 X9, docs/346 §3.6): its manager is AlarmManager.Global, which also runs
    // the Sims' (docs/345), the no-owner and the system timers. Holding single timers there needs Hook B take mode, which
    // is not built, and its write bracket is what keeps a held timer out of the .sims3. So every world-lot and lot-less
    // class stays live in this build, and this file only reads: a census of the global manager by owner kind (the data for
    // docs/346 Q2), the world-lot invariants, and lot-less vehicles that keep moving while lots are parked.
    // No switch, no hook, no timer, nothing written into EA state: everything runs only inside FarWorldLotCheck.
    // Counters [6110-6129] (fixes-6110): 6110 census calls; as of the last census: 6111 global timers, 6112-6116 by owner kind
    // (none, Sim, lot-less object, object on a real lot, other), 6117 lot-less owners beyond the park edge from every viewer,
    // 6118 fires per sim day of the lot-less repeating timers, 6119 timers past due by more than 10 sim minutes (must be 0),
    // 6120 object-owner timers whose lot is parked (docs/346 side-list rows, live), 6121 world-lot reaction broadcasters;
    // 6122 world-lot invariant breaks (must be 0), 6123 lot-less vehicles seen by the last roaming read, 6124 of them that
    // moved since the read before, 6125 errors (must be 0), 6126-6129 spare.
    public static partial class Fixes
    {
        const int kFw = 6110;
        static FieldInfo sFwWorld;
        static int sFwCensus, sFwTimers, sFwFar, sFwLate, sFwOnParked, sFwBcast, sFwWorldBad, sFwRoam, sFwMoved, sFwErrors;
        static long sFwPerDay;
        static readonly int[] sFwKind = new int[FarWorldLotCore.kKinds];
        static readonly Dictionary<ulong, Vector3> sFwPos = new Dictionary<ulong, Vector3>();

        static void FwCounters(int[] c)
        {
            c[kFw] = sFwCensus; c[kFw + 1] = sFwTimers;
            for (int i = 0; i < FarWorldLotCore.kKinds; i++) c[kFw + 2 + i] = sFwKind[i];
            c[kFw + 7] = sFwFar; c[kFw + 8] = (int)Math.Min(sFwPerDay, int.MaxValue); c[kFw + 9] = sFwLate; c[kFw + 10] = sFwOnParked;
            c[kFw + 11] = sFwBcast; c[kFw + 12] = sFwWorldBad; c[kFw + 13] = sFwRoam; c[kFw + 14] = sFwMoved; c[kFw + 15] = sFwErrors;
        }

        static Lot FwWorld()
        {
            if (sFwWorld == null) sFwWorld = typeof(LotManager).GetField("sWorldLot", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return sFwWorld == null ? null : sFwWorld.GetValue(null) as Lot;
        }

        // FarWorldLotCore owner kind of a timer's ObjectRef o; go = o when it is a live GameObject (else null), lot = its lot.
        // Also worldlotsplit's bucket rule (WorldLotSplit.cs).
        static int FwKind(object o, out GameObject go, out Lot lot)
        {
            go = o as GameObject;
            if (go != null && go.HasBeenDestroyed) go = null;
            lot = go != null ? go.LotCurrent : null;
            return FarWorldLotCore.KindOf(o == null ? 0 : o is Sim ? 1 : go != null ? 2 : 3, lot == null ? 0 : lot.IsWorldLot ? 1 : 2);
        }

        // AlarmManager.Global read once, owner by owner (FO-7's ObjectRef member). Read only.
        static string FwCensus()
        {
            System.Collections.IDictionary d = sFpTimers == null || sFaObjRef == null || AlarmManager.Global == null ? null : sFpTimers.GetValue(AlarmManager.Global) as System.Collections.IDictionary;
            if (d == null) return "global manager not readable";
            long now = SimClock.CurrentTicks, tol = SimClock.ConvertToTicks(10f, TimeUnit.Minutes), day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            Array.Clear(sFwKind, 0, sFwKind.Length);
            sFwTimers = sFwFar = sFwLate = sFwOnParked = 0; sFwPerDay = 0;
            Dictionary<string, int> types = new Dictionary<string, int>();
            foreach (System.Collections.DictionaryEntry e in d)
            {
                System.Collections.IList l = e.Value as System.Collections.IList;
                if (l == null) continue;
                foreach (object t in l)
                {
                    if (t == null) continue;
                    sFwTimers++;
                    GameObject go; Lot lot;
                    int k = FwKind(FaGet(sFaObjRef, t), out go, out lot);
                    sFwKind[k]++;
                    if (FarWorldLotCore.Late(((DateAndTime)sFpDue.GetValue(t)).Ticks, now, tol)) sFwLate++;
                    if (k == FarWorldLotCore.OnLot && FarHoldCore.IsModel(lot.LotId)) sFwOnParked++;
                    if (k != FarWorldLotCore.Lotless) continue;
                    long per = (bool)sFpRepeating.GetValue(t, null) ? SimClock.ConvertToTicks((float)sFpLen.GetValue(t), (TimeUnit)sFpUnit.GetValue(t, null)) : 0L;
                    sFwPerDay += FarWorldLotCore.PerDay(per, day);
                    Vector3 p = go.Position;
                    if (FoViewerDist(p.x, p.y, p.z) > FarObjModel.ParkEdgeM) sFwFar++;
                    string tn = go.GetType().Name;
                    int c; types.TryGetValue(tn, out c); types[tn] = c + 1;
                }
            }
            Lot wl = FwWorld();
            List<ReactionBroadcaster> br = wl == null || sFoReactions == null ? null : sFoReactions.GetValue(sFoSaved.GetValue(wl)) as List<ReactionBroadcaster>;
            sFwBcast = br == null ? -1 : br.Count;
            sFwCensus++;
            List<KeyValuePair<string, int>> top = new List<KeyValuePair<string, int>>(types);
            top.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });
            string r = "timers " + sFwTimers;
            for (int i = 0; i < FarWorldLotCore.kKinds; i++) r += ", " + FarWorldLotCore.KindNames[i] + " " + sFwKind[i];
            r += ", lotless far " + sFwFar + ", lotless repeats/day " + sFwPerDay + ", late " + sFwLate + ", onlot parked " + sFwOnParked + ", world broadcasters " + sFwBcast + ", lotless types";
            for (int i = 0; i < top.Count && i < 8; i++) r += " " + top[i].Key + " " + top[i].Value;
            return r;
        }

        // docs/350 X9: the world lot has no FarLight / FarParked record, no FarHold row, and a park request for it is refused.
        static string FwNever()
        {
            Lot wl = FwWorld();
            if (wl == null) return "no world lot";
            ulong id = wl.LotId;
            int st = FarObjModel.State(id);
            bool rowBefore = FarHoldCore.IsLotParked(id), parked = FarParkLot(id, FarHoldCore.OwnerFO), row = FarHoldCore.IsLotParked(id);
            if (row && !rowBefore) FarHoldCore.ReleaseLot(id);  // never leave a row this read made
            bool exempt = FarLotExempt(wl), never = FoNeverFar(wl);
            bool bad = st == FarObjModel.FarLight || st == FarObjModel.FarParked || rowBefore || parked || row || !exempt || !never;
            if (bad) sFwWorldBad++;
            return "world lot 0x" + id.ToString("X") + ", state " + st + ", row " + rowBefore + ", park answered " + parked + ", exempt " + exempt + ", never far " + never + ", bad " + sFwWorldBad;
        }

        // Lot-less vehicles (traffic cars, NPC cars on the road): positions against the previous read.
        // shortcut: vehicles only; marine life (EP10 worlds) and other roaming classes are not read, add them when a world has them.
        static string FwRoaming()
        {
            int seen = 0, moved = 0, gone = sFwPos.Count;
            Dictionary<ulong, Vector3> now = new Dictionary<ulong, Vector3>();
            foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>())
            {
                if (v == null || v.HasBeenDestroyed) continue;
                Lot lot = v.LotCurrent;
                if (lot != null && !lot.IsWorldLot) continue;
                seen++;
                ulong key = v.ObjectId.Value;
                Vector3 p = v.Position, q;
                now[key] = p;
                if (!sFwPos.TryGetValue(key, out q)) continue;
                gone--;
                float dx = p.x - q.x, dz = p.z - q.z;
                if (dx * dx + dz * dz > 1f) moved++;
            }
            sFwPos.Clear();
            foreach (KeyValuePair<ulong, Vector3> kv in now) sFwPos[kv.Key] = kv.Value;
            sFwRoam = seen; sFwMoved = moved;
            return "lotless vehicles " + seen + ", moved " + moved + ", gone " + gone + ", parked lots " + FtParked().Count;
        }

        // Harness entry (reflect_call), diagnostics only. "" / "counts": the read-back line. "census": AlarmManager.Global by
        // owner kind. "never": the world-lot invariants. "roaming": lot-less vehicles against the previous "roaming" call.
        public static string FarWorldLotCheck(string what)
        {
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                if (what == "census") r = FwCensus();
                else if (what == "never") r = FwNever();
                else if (what == "roaming") r = FwRoaming();
            }
            catch (Exception e) { sFwErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "farworldlot: " + what + (r.Length > 0 ? ": " + r : "") + "; censuses " + sFwCensus + ", late " + sFwLate + ", world bad " + sFwWorldBad + ", errors " + sFwErrors;
            DiagLine(r);
            return r;
        }
    }
}
