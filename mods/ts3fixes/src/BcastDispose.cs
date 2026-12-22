using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bcastdispose (tuning kBcastDispose, off by default; docs/2470). EA bug fix, all households (objects, no Sim scope).
    // Sibling of dishbcastend (docs/2450): an object whose Dispose never ends a reaction broadcaster it keeps in a field.
    //
    // [verified, decompiled Sink / Urnstone / MoodLamp / ReactionBroadcaster / Lot]
    // - Sink.mDisgustedEffectBroadcast: started by the sponge bath (StartDisgustEffect) and ended only by StopDisgustEffect
    //   at the end of its Run; a bath cut short (reset, exception) leaves it, and Sink.Dispose does not end it.
    // - Urnstone.mHeartBrokenBroadcaster: started by CreateGrave and never disposed anywhere.
    // - MoodLamp.mMoodLampBroadcaster / mMoodLampZombieBroadcaster: started by TurnOn, ended by TurnOff or a reset
    //   (CleanupBroadcasters); MoodLamp has no Dispose of its own, so a lit lamp that is deleted keeps both.
    // - Dishwasher.mDishwasherNoiseBroadcast (added 2026-12-22): StartDishwasher / DebugForceRunDishwasher start it; only the
    //   run-cycle alarm (DishwasherFinishedCallback) or StopDishwasher end it (RemoveNoiseBroadcaster). Dishwasher.Dispose
    //   disposes the FX and sound only, and GameObject.Dispose removes the object's alarms (AlarmManager.OnDispose), so a running
    //   dishwasher that is sold or deleted keeps it. WashingMachine.Dispose does end its own broadcaster: an EA miss in one class.
    // Each one stays on its lot's reaction list with a destroyed broadcasting object; Lot.UpdateReactions drops it only on a
    // full-lot update (a partial update walks only broadcasters with Sims in range), so it is a leak, not a visible reaction.
    // Fix: one hook at the top of GameObject.Dispose (installed only when the switch is on at load) ends these fields while
    // the object still has its lot, with EA's own StopDisgustEffect / CleanupBroadcasters / RemoveNoiseBroadcaster where one exists.
    //
    // Counters: [13080] objects whose broadcasters were ended at Dispose, [13081] errors, [16350] would-fix (switch off at runtime,
    // hook installed because it was on at load).
    // Check: BcastDisposeCheck (below).
    public static partial class Fixes
    {
        const int kBcdEnded = 13080, kBcdErrors = 13081, kBcdWould = 16350;

        sealed class BcdEntry { public Type T; public FieldInfo[] F; public MethodInfo End; }
        static BcdEntry[] sBcd;

        static void ApplyBcastDispose()
        {
            if (!ShortcutOn("bcastdispose")) return;  // hooks GameObject.Dispose: installed only when on at load
            List<BcdEntry> l = new List<BcdEntry>();
            BcdAdd(l, typeof(Sink), "StopDisgustEffect", "mDisgustedEffectBroadcast");
            BcdAdd(l, typeof(Urnstone), null, "mHeartBrokenBroadcaster");
            BcdAdd(l, typeof(Sink).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp"), "CleanupBroadcasters", "mMoodLampBroadcaster", "mMoodLampZombieBroadcaster");
            BcdAdd(l, typeof(Sink).Assembly.GetType("Sims3.Gameplay.Objects.Appliances.Dishwasher"), "RemoveNoiseBroadcaster", "mDishwasherNoiseBroadcast");
            if (l.Count == 0) { AppliedLog().Add("bcastdispose: not found: Sink / Urnstone / MoodLamp / Dishwasher broadcaster fields"); return; }
            sBcd = l.ToArray();
            Patch(typeof(GameObject), "Dispose", Type.EmptyTypes, typeof(BcdHook), "DisposeHook", "DisposeOrig");
        }

        static void BcdAdd(List<BcdEntry> l, Type t, string end, params string[] fields)
        {
            if (t == null) { AppliedLog().Add("bcastdispose: type not found"); return; }
            FieldInfo[] f = new FieldInfo[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                f[i] = t.GetField(fields[i], kInstAll);
                if (f[i] == null || f[i].FieldType != typeof(ReactionBroadcaster)) { AppliedLog().Add("bcastdispose: not found: " + t.Name + "." + fields[i]); return; }
            }
            BcdEntry e = new BcdEntry();
            e.T = t;
            e.F = f;
            e.End = end != null ? t.GetMethod(end, kInstAll, null, Type.EmptyTypes, null) : null;
            l.Add(e);
        }

        // Pure (also used by the check): end the object's broadcasters at Dispose?
        internal static bool BcdEnds(bool hasBroadcaster, bool on)
        {
            return on && hasBroadcaster;
        }

        static BcdEntry BcdFind(object o)
        {
            BcdEntry[] es = sBcd;
            if (o == null || es == null) return null;
            for (int i = 0; i < es.Length; i++) if (es[i].T.IsInstanceOfType(o)) return es[i];
            return null;
        }

        static bool BcdHas(BcdEntry e, object o)
        {
            foreach (FieldInfo f in e.F) if (f.GetValue(o) != null) return true;
            return false;
        }

        static void BcdEnd(GameObject o)
        {
            BcdEntry e = BcdFind(o);
            if (e == null) return;
            int[] c = PatchCounters();
            try
            {
                bool has = BcdHas(e, o), on = ShortcutOn("bcastdispose");
                if (has && !on) c[kBcdWould]++;  // would-fix: EA disposes the object and leaves its broadcasters
                if (!BcdEnds(has, on)) return;
                if (e.End != null) e.End.Invoke(o, null);
                foreach (FieldInfo f in e.F)
                {
                    ReactionBroadcaster rb = f.GetValue(o) as ReactionBroadcaster;
                    if (rb == null) continue;
                    rb.Dispose();  // a second Dispose after EA's is a no-op (its lot and lists are already cleared)
                    f.SetValue(o, null);
                }
                c[kBcdEnded]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBcdErrors]++; }
        }

        public class BcdHook
        {
            public void DisposeHook()
            {
                BcdEnd((GameObject)(object)this);
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives GameObject.Dispose
        }

        // BcastDisposeCheck run: decision rows, then live: objects with one of these broadcasters, and lot reactions whose
        //   broadcasting object is one of these types and has been destroyed (the leak this fixes). Read-only.
        //   result  counters 13080-13081
        public static object BcastDisposeCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "bcastdispose: ended 13080=" + c[kBcdEnded] + ", errors 13081=" + c[kBcdErrors] + ", would-fix (off) 16350=" + c[kBcdWould];
            if (what == "result") return counters;
            if (what != "run") return "bcastdispose <run|result>";
            bool on = ShortcutOn("bcastdispose");
            bool rows = BcdEnds(true, true) && !BcdEnds(false, true) && !BcdEnds(true, false) && !BcdEnds(false, false);
            int live = 0, leaked = 0;
            if (sBcd != null)
            {
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                {
                    BcdEntry e = g != null && !g.HasBeenDestroyed ? BcdFind(g) : null;
                    if (e != null && BcdHas(e, g)) live++;
                }
                FieldInfo saved = typeof(Sims3.Gameplay.Core.Lot).GetField("mSavedData", kInstAll);
                foreach (Sims3.Gameplay.Core.Lot lot in Sims3.Gameplay.Core.LotManager.AllLots)
                {
                    object sd = saved != null && lot != null ? saved.GetValue(lot) : null;
                    FieldInfo rf = sd != null ? sd.GetType().GetField("mReactions", kInstAll) : null;
                    List<ReactionBroadcaster> list = rf != null ? rf.GetValue(sd) as List<ReactionBroadcaster> : null;
                    if (list == null) continue;
                    foreach (ReactionBroadcaster rb in list)
                    {
                        IGameObject b = rb != null ? rb.BroadcastingObject : null;
                        if (b != null && b.HasBeenDestroyed && BcdFind(b) != null) leaked++;
                    }
                }
            }
            string verdict = !rows ? "UNEXPECTED" : sBcd == null ? (on ? "NOT FOUND" : "BROKEN (hook not installed)") : on ? "FIXED" : "BROKEN";
            return "bcastdispose check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + live + " objects with a broadcaster, "
                + leaked + " lot reactions of destroyed objects; verdict: " + verdict + "; " + counters;
        }
    }
}
