using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Won and cancelled protests (docs/12369). Two switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   protestspawncount   [118581-118583] the prize "World resources too low": places for gems, metals and insects hold EA's
    //                       unused number more, and a second win runs its own full time
    //   protestcancelstart  [118584-118586] a protest cancelled on the way there also ends its child, which listens to every
    //                       lot change (sibling of protestexit, Batch590Logic.cs)
    //
    // SpawnFix.cs hooks TrySpawnObject, Add and Remove; this file hooks other methods of the spawner, so no method has two hooks.
    public static partial class Fixes
    {
        const int kPzpCount = 118581, kPzpCancel = 118584;
        const BindingFlags kPzpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PzpAct();
        static readonly FieldInfo sPzpSet = typeof(ObjectSpawner).GetField("mObjectSet", kPzpAll), sPzpTimers = typeof(AlarmManager).GetField("mTimers", kPzpAll);
        static readonly MethodInfo sPzpUpdate = typeof(ObjectSpawner).GetMethod("UpdateSpawnAlarm", kPzpAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sPzpClean = typeof(ImprovedProtestSituation.BaseProtest).GetMethod("CleanUp", kPzpAll, null, Type.EmptyTypes, null);

        static void ApplyProtestPrize()
        {
            if (sPzpSet != null && sPzpTimers != null && sPzpUpdate != null)
            {
                Patch(typeof(ObjectSpawner), "UpdateSpawnAlarm", Type.EmptyTypes, typeof(PzpSpawnHook), "UpdateHook", "UpdateOrig");
                Patch(typeof(ObjectSpawner), "SetProtestBoosts", new Type[] { typeof(float), typeof(int) }, typeof(PzpSpawnHook), "BoostHook", "BoostOrig");
            }
            else AppliedLog().Add("protestspawncount: EA members not found");
            if (sPzpClean != null) Patch(typeof(ImprovedProtestSituation.StartImprovedProtest), "Run", Type.EmptyTypes, typeof(PzpStartHook), "RunHook", "RunOrig");
            else AppliedLog().Add("protestcancelstart: EA members not found");
        }

        static bool PzpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        // Pure: the place is full by EA's number, but the prize leaves room.
        internal static bool PzpRoom(int count, int max, int boost) { return boost > 0 && count >= max && count < max + boost; }

        // Gems, metals and insects: the three that EA's message about this prize names.
        static bool PzpKind(ObjectSpawner s) { return s is RockGemMetalSpawner || s is InsectSpawner; }
        static int PzpHolds(ObjectSpawner s) { ICollection c = sPzpSet.GetValue(s) as ICollection; return c == null ? -1 : c.Count; }

        // The end alarms of prizes already running. They are EA's own, saved with the game, so nothing of ours has to be kept.
        static List<AlarmHandle> PzpEnds()
        {
            List<AlarmHandle> r = new List<AlarmHandle>();
            IDictionary timers = sPzpTimers.GetValue(AlarmManager.Global) as IDictionary;
            if (timers == null) return r;
            foreach (DictionaryEntry e in timers)
            {
                IList l = e.Value as IList;
                if (l == null || l.Count == 0 || l[0] == null) continue;
                FieldInfo f = l[0].GetType().GetField("CallBack", kPzpAll);
                Delegate cb = f == null ? null : f.GetValue(l[0]) as Delegate;
                if (cb != null && cb.Method != null && cb.Method.Name == "SpawnerAlarmCallback" && cb.Method.DeclaringType == typeof(ImprovedProtestSituation.ProtestOutcomeVictory)) r.Add((AlarmHandle)e.Key);
            }
            return r;
        }

        public class PzpSpawnHook
        {
            // EA sets here either "a new object later" or, when the place is full, "remove the oldest one later". While the prize
            // runs, a place that is full by EA's number and has room by the prize gets the first one. EA's code does it, with the
            // number raised for the length of this call (it doesn't yield). The place is really full at number + prize: EA's body.
            public void UpdateHook()
            {
                ObjectSpawner s = (ObjectSpawner)(object)this;
                ObjectSpawner.ObjectSpawnerTuning t = null;
                int add = 0;
                try
                {
                    if (s.CountBoost > 0 && PzpKind(s))
                    {
                        t = s.TuningObjectSpawner;
                        if (t != null && PzpRoom(PzpHolds(s), t.MaxSpawnCapacity, s.CountBoost) && PzpTry("protestspawncount", kPzpCount)) add = s.CountBoost;
                    }
                }
                catch (Exception) { PatchCounters()[kPzpCount + 2]++; add = 0; }
                if (add == 0) { UpdateOrig(); return; }
                t.MaxSpawnCapacity += add;
                try { UpdateOrig(); PatchCounters()[kPzpCount + 1]++; }
                finally { t.MaxSpawnCapacity -= add; }
            }
            public void UpdateOrig() { }

            // The prize starts (count > 0; EA adds its end alarm right after this call) or ends (0).
            public static void BoostHook(float pctChanceBoost, int numSpawnedBoost)
            {
                BoostOrig(pctChanceBoost, numSpawnedBoost);
                try
                {
                    if (numSpawnedBoost > 0)
                    {
                        List<AlarmHandle> old = PzpEnds();
                        if (old.Count > 0 && PzpTry("protestspawncount", kPzpCount))
                        {
                            foreach (AlarmHandle h in old) AlarmManager.Global.RemoveAlarm(h);
                            PatchCounters()[kPzpCount + (PzpEnds().Count == 0 ? 1 : 2)]++;
                        }
                    }
                    if (!ShortcutOn("protestspawncount")) return;
                    // Full places have no "new object" alarm at the start, and one too many at the end: EA's own step sets the
                    // right one. Nothing is removed here; at the end EA's rule for untaken objects goes on as always.
                    foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>())
                        if (s != null && PzpKind(s) && s.TuningObjectSpawner != null && PzpHolds(s) >= s.TuningObjectSpawner.MaxSpawnCapacity)
                            ((PzpAct)Bind(typeof(PzpAct), s, sPzpUpdate))();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPzpCount + 2]++; }
            }
            public static void BoostOrig(float pctChanceBoost, int numSpawnedBoost) { }
        }

        public class PzpStartHook
        {
            // When the walk to the protest fails or is cancelled, EA cleans and disposes the root only. Its CleanUp drops the
            // child without ending it. The child gets what Situation.Exit gives a leaf: CleanUp, then Dispose.
            public bool RunHook()
            {
                Situation child = null;
                ImprovedProtestSituation p = null;
                try
                {
                    p = ImprovedProtestSituation.FindProtestByOrganizer(((Sims3.Gameplay.Interactions.InteractionInstance)(object)this).InstanceActor);
                    child = p == null ? null : p.Child;
                }
                catch (Exception) { PatchCounters()[kPzpCancel + 2]++; }
                bool ok = RunOrig();
                if (ok || !(child is ImprovedProtestSituation.BaseProtest) || p.Child == child) return ok;
                try
                {
                    // EA's list holds only root situations, so it can't tell about a child. EA's CleanUp of the child takes its parent off:
                    // the root is off the list and the child still names it, so nobody ended the child.
                    if (Situation.sAllSituations.Contains(p) || child.GenericParent != p || !PzpTry("protestcancelstart", kPzpCancel)) return ok;
                    ((PzpAct)Bind(typeof(PzpAct), child, sPzpClean))();
                    child.Dispose();
                    PatchCounters()[kPzpCancel + (child.GenericParent != null ? 2 : 1)]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPzpCancel + 2]++; }
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // Harness checks: "run" the pure rows and the hooks' EA members, "result" the counters (also to ts3native.log).
        public static object ProtestspawncountCheck(string what)
        {
            return PzpCheck("protestspawncount", what, kPzpCount, PzpRoom(2, 2, 1) && !PzpRoom(3, 2, 1) && !PzpRoom(1, 2, 1) && !PzpRoom(2, 2, 0) && sPzpSet != null && sPzpTimers != null && sPzpUpdate != null);
        }
        public static object ProtestcancelstartCheck(string what) { return PzpCheck("protestcancelstart", what, kPzpCancel, sPzpClean != null); }

        static object PzpCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
