using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FS-8 of docs/340 §6.3 (2026-12-04, under farhold, default off): the far-Sim hold, decisions in docs/355 §8.2.
    // Owner review (issue #841): no park may freeze a far Sim's timers. So there is no take mode (docs/346 §3.2 steps 3-4):
    //   - FarHoldSim accepts a Sim that is not household, selected or of unknown scope (IsPlayerSim; HouseholdToo is not
    //     read) while farhold is on, not in shadow, Hook A is patched and EA's queue members were found. Key: the Sim's
    //     ObjectId.Value (docs/346 §3.1: held Sim object ids; ObjectRef is the Sim object). The hold is the row only.
    //   - Hook A (FarHold.cs) calls FhsDue before EA's Simulate whenever a Sim is held or parked: a read-only walk of the
    //     due part of the queue (FarHoldSimCore.Due). A due timer whose owner is a held or parked Sim, or that Sim's
    //     description (career / school go-to-work, ageing: Occupation.CreateGoToWorkHandle owns its alarm by
    //     OwnerDescription [verified, decompiled]), makes the Sim leave the park right there: FS-7's restore (checks,
    //     unpark, row released, Simulator.Wake) runs before EA's loop fires anything. EA then fires the alarm on time, in
    //     its own order. Nothing is taken out of EA's queue, so a save (FS-7 flushes parks before it anyway) writes every
    //     alarm as EA would: persisted ones with their due times, NeverPersisted ones not at all, as in vanilla.
    //   - A career level change never runs on a held Sim: Career.PromoteIfShould, Career.DemoteSim and
    //     XpBasedCareer.LevelUp (every EA level-change entry; RX-6 docs/901 §3.2: four of them throw without a Sim) wake
    //     the owner first.
    //   - eaPush: an interaction EA adds to a parked Sim wakes its task (QueueWake.cs add hook -> FpPushed); FS-7's park
    //     loop sees a foreign wake and restores inline on the Sim's own task (docs/355 §3.2 step 6), then the Sim runs it.
    // FarWork / FarSchool (farsimwork): the computed shift is not built (docs/345 §6.2: its push guard is "not designed
    // here"; no level change may run held). Built: the guard, so EA runs every shift: the go-to-work alarm wakes the Sim
    // first, and every level change wakes it first. farsimwork stays a shadow-plan switch.
    // Counters [5200-5210]: holds accepted / refused: player Sim (household, selected, unknown scope, not found) / refused:
    // switch off, shadow, hook or reader missing, owner conflict / wakes before a Sim-owned alarm / before a
    // description-owned alarm (shift guard) / before a career level change / on an EA push / must be 0: an alarm still due
    // with its owner held after the wake passes (farholdLateFire) / must be 0: errors / walk nodes visited / held now.
    public static partial class Fixes
    {
        const int kFhs = 5200, kFhsLogCap = 20, kFhsLateTicks = 3;
        static FieldInfo sFhsQ, sFhsItems, sFhsCount, sFhsKey, sFhsVal, sFhsRef, sFhsCb, sFhsTimers;
        static PropertyInfo sFhsCleared;
        static bool sFhsRead;
        static int sFhsLines;

        static void ApplyFarHoldSims()
        {
            try
            {
                sFhsQ = typeof(AlarmManager).GetField("mTimerQueue", kInstAll);
                sFhsTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
                Type qt = sFhsQ == null ? null : sFhsQ.FieldType;
                sFhsItems = qt == null ? null : qt.GetField("mItems", kInstAll);
                sFhsCount = qt == null ? null : qt.GetField("mCount", kInstAll);
                Type it = sFhsItems == null ? null : sFhsItems.FieldType.GetElementType();
                sFhsKey = it == null ? null : it.GetField("mKey", kInstAll);
                sFhsVal = it == null ? null : it.GetField("mValue", kInstAll);
                Type tm = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
                sFhsRef = tm == null ? null : tm.GetField("ObjectRef");
                sFhsCb = tm == null ? null : tm.GetField("CallBack");
                sFhsCleared = tm == null ? null : tm.GetProperty("Cleared");
                sFhsRead = sFhsCount != null && sFhsKey != null && sFhsKey.FieldType == typeof(long) && sFhsVal != null && sFhsRef != null && sFhsCleared != null;
            }
            catch (Exception) { sFhsRead = false; }
            if (!sFhsRead) AppliedLog().Add("farhold: AlarmManager queue or Timer members not found, FarHoldSim refuses every Sim (no far Sim parks)");
            Patch(typeof(Career), "PromoteIfShould", Type.EmptyTypes, typeof(FhsLevelHook), "PromHook", "PromOrig");
            Patch(typeof(Career), "DemoteSim", Type.EmptyTypes, typeof(FhsLevelHook), "DemHook", "DemOrig");
            Patch(typeof(XpBasedCareer), "LevelUp", Type.EmptyTypes, typeof(FhsLevelHook), "XpHook", "XpOrig");
        }

        // A Sim is far for the hold when its row is in the set or FS-7 has it parked and not yet woken.
        static bool FhsAny() { sFhaCalls++; return FarHoldCore.Sims != 0 || (sFpCore != null && sFpCore.Count != 0) || sFt4.Count != 0 || ClwAny(); }  // + FS-16 placeholders (FarSimT4.cs)

        // docs/1056 step 1 (TK-T4, lane T3): Hook A cost counts, counting only. calls = FhsAny tests (every Hook A call that the frozen-lot
        // and parked-lot skips let through; the three career level hooks ask it too, a few times a sim day); walked = alarm-heap walk
        // passes of FhsDue (FhsLoad with no Target; a second or third pass follows only a wake). Names-only counters (CostLinesCore);
        // printed at world quit (FhaQuitLine, FarHub.cs) and on the farhold read-back line. Hook A's own IL (SimHook) is unchanged:
        // it can sleep on a saved lot-task stack.
        static long sFhaCalls, sFhaWalks;
        static void FhaQuitLine()
        {
            CostCounter(CostLinesCore.kSlotHookACalls, sFhaCalls, false); CostCounter(CostLinesCore.kSlotHookAWalks, sFhaWalks, false);
            if (sFhaCalls != 0) DiagLine("farhold: " + CostLinesCore.HookAText(sFhaCalls, sFhaWalks) + " (session, at world quit)");
        }
        static bool FhsAsleep(Sim s) { return s != null && (FarHoldCore.IsSimHeld(s.ObjectId.Value) || FpAsleep(s)); }

        static bool FhsHold(ulong simId, int owner)
        {
            if (sFhGen != FarSwGen()) FhRefresh();
            Sim s = null;
            try { s = GameObject.GetObject(new ObjectGuid(simId)) as Sim; } catch (Exception) { }
            // An alarm of the Sim already due: a global Simulate that slept inside a callback may still fire it, after
            // Hook A ran (EA's loop keeps the time it read at its start). Refused; the Sim tries again on a later idle pass.
            bool dueNow = sFhsRead && s != null && FhsDueFor(s);
            int a = FarHoldSimCore.Accept(sFhIn && sFhsRead && !dueNow, sFhOn, sFhShadow, IsPlayerSim(s), simId, owner);
            int[] c = PatchCounters();
            if (a == FarHoldSimCore.AOk) c[kFhs]++;
            else { FarHoldCore.Refused++; c[a == FarHoldSimCore.APlayer ? kFhs + 1 : kFhs + 2]++; }
            c[kFhs + 10] = FarHoldCore.Sims;
            return a == FarHoldSimCore.AOk;
        }

        // Leave the park now: FS-7's restore if it parked the Sim, and the row in any case, before EA's code reaches it.
        static void FhsWake(Sim s, int slot)
        {
            FpWakeNow(s);
            FarHoldCore.ReleaseSim(s.ObjectId.Value);
            int[] c = PatchCounters();
            c[slot]++;
            c[kFhs + 10] = FarHoldCore.Sims;
        }

        sealed class FhsHeap : FarHoldSimCore.IHeap
        {
            public Array Items;
            public int N;
            public Sim Target;  // FhsDueFor: due timers of this Sim (or its description), held or not
            public readonly Dictionary<ulong, Sim> Sims = new Dictionary<ulong, Sim>();
            public readonly Dictionary<ulong, object> First = new Dictionary<ulong, object>();  // the first due timer per Sim, for the log
            public int Count { get { return N; } }
            public long Key(int i) { return (long)sFhsKey.GetValue(Items.GetValue(i)); }
            public ulong Owner(int i)
            {
                object t = sFhsVal.GetValue(Items.GetValue(i));
                if (t == null) return 0;
                object o = sFhsRef.GetValue(t);
                Sim s = o as Sim;
                if (s == null) { SimDescription d = o as SimDescription; if (d != null) s = d.CreatedSim; }
                if (s == null && Target == null && (sFt4.Count != 0 || ClwAny())) Ft4DueNote(o, t);  // FS-16: a held placeholder's alarm, rebuilt after the walk
                if (s == null || (Target != null ? s != Target : !FhsAsleep(s)) || (bool)sFhsCleared.GetValue(t, null)) return 0;
                ulong id = s.ObjectId.Value;
                Sims[id] = s;
                if (!First.ContainsKey(id)) First[id] = t;
                return id;
            }
        }

        static readonly FhsHeap sFhsHeap = new FhsHeap();
        static readonly List<ulong> sFhsIds = new List<ulong>();

        static void FhsLoad(FhsHeap h, object am)
        {
            if (h.Target == null) sFhaWalks++;   // docs/1056 step 1: a Hook A walk pass (FhsDueFor sets its Target first)
            object q = sFhsQ.GetValue(am);
            h.Items = q == null ? null : sFhsItems.GetValue(q) as Array;
            h.N = h.Items == null ? 0 : (int)sFhsCount.GetValue(q);
            h.Sims.Clear(); h.First.Clear(); sFhsIds.Clear();
        }

        // Sim and description alarms sit on the global manager [verified, docs/346 §1]. shortcut: lot managers are not
        // read here; Hook A still wakes the Sim before any of them fires.
        static bool FhsDueFor(Sim s)
        {
            FhsHeap h = sFhsHeap;
            try
            {
                h.Target = s;   // before FhsLoad (it reads no Target; docs/1056 step 1: so its walk is not counted as Hook A's)
                FhsLoad(h, AlarmManager.Global);
                return FarHoldSimCore.Due(h, SimClock.CurrentTicks, sFhsIds) != 0;
            }
            catch (Exception) { PatchCounters()[kFhs + 8]++; return true; }
            finally { h.Target = null; }
        }

        // FhsDue's callees can sleep (the restore, a rebuild), and a local of our type on that saved stack drops the task:
        // no FhsHeap local here or in FhsDue.
        static int FhsWalk(object am, int[] c)
        {
            FhsLoad(sFhsHeap, am);
            int v0 = FarHoldSimCore.Visited, n = FarHoldSimCore.Due(sFhsHeap, SimClock.CurrentTicks, sFhsIds);
            c[kFhs + 9] += FarHoldSimCore.Visited - v0;
            return n;
        }

        static void FhsWakeDue()
        {
            foreach (ulong id in sFhsIds)
            {
                Sim s = sFhsHeap.Sims[id];
                object t = sFhsHeap.First[id];
                bool desc = sFhsRef.GetValue(t) is SimDescription;
                if (sFhsLines++ < kFhsLogCap) ShortcutLog("farhold: " + s.FullName + " leaves the park before its alarm " + FhsCbName(t) + (desc ? " (description owner)" : "") + " fires");
                FhsWake(s, desc ? kFhs + 4 : kFhs + 3);
            }
        }

        // Hook A, before EA's Simulate, for every manager it simulates. A restore can yield (the line-8 fallback), and EA
        // reads the clock after us, so the walk runs again until nothing due is held; a third find is a late fire.
        static void FhsDue(object am)
        {
            if (!sFhsRead) return;
            int[] c = PatchCounters();
            long fcb = FcbStart();   // farcost census timer (docs/1041); here, not in Hook A (its body is pinned)
            try
            {
                for (int pass = 0; pass < 3; pass++)
                {
                    int n = FhsWalk(am, c);
                    Ft4DueWake();  // FS-16 (FarSimT4.cs): placeholders with a due alarm rebuilt before EA fires it
                    if (n == 0) return;
                    if (pass == 2)
                    {
                        c[kFhs + 7] += n;
                        if (sFhsLines++ < kFhsLogCap) ShortcutLog("farhold: " + n + " Sim(s) still held with an alarm due after two wake passes (farholdLateFire, must be 0)");
                        return;
                    }
                    FhsWakeDue();
                }
            }
            catch (Exception) { c[kFhs + 8]++; }
            finally { FcbAdd(kFcbDueUs, fcb); }
        }

        static string FhsCbName(object t)
        {
            try
            {
                Delegate d = sFhsCb == null ? null : sFhsCb.GetValue(t) as Delegate;
                return d == null ? "(no callback)" : d.Method.DeclaringType.Name + "." + d.Method.Name;
            }
            catch (Exception) { return "?"; }
        }

        // Every EA career level-change entry: the owner leaves the park before the change runs (RX-6, docs/901 §3.2).
        static void FhsLevel(object occupation)
        {
            try
            {
                Occupation o = occupation as Occupation;
                SimDescription d = o == null ? null : o.OwnerDescription;
                Ft4Wake(d, FarSimT4Core.KLevel);  // FS-16: a placeholder is rebuilt first (docs/922 §4.3 rule 1)
                Sim s = d == null ? null : d.CreatedSim;
                if (FhsAsleep(s))
                {
                    if (sFhsLines++ < kFhsLogCap) ShortcutLog("farhold: " + s.FullName + " leaves the park before a career level change");
                    FhsWake(s, kFhs + 5);
                }
            }
            catch (Exception) { PatchCounters()[kFhs + 8]++; }
        }

        public class FhsLevelHook
        {
            public bool PromHook() { if (FhsAny()) FhsLevel(this); return PromOrig(); }
            public bool PromOrig() { return false; }  // receives Career.PromoteIfShould
            public void DemHook() { if (FhsAny()) FhsLevel(this); DemOrig(); }
            public void DemOrig() { }  // receives Career.DemoteSim
            public void XpHook() { if (FhsAny()) FhsLevel(this); XpOrig(); }
            public void XpOrig() { }  // receives XpBasedCareer.LevelUp
        }

        // ---- harness check -------------------------------------------------------------------------------------------
        // Repros farhold-sim-due, farhold-sim-retime, farhold-sim-save, farhold-sim-work, farhold-sim-level, farhold-sim-player:
        // reflect_call Ts3Fixes.Fixes.FarHoldSimCheck "<mode>-arm" (never throws), then "<mode> expect broken|fixed".
        // The checks hold an NPC through FarHoldSim without an FS-7 park (a parked Sim needs FS-10's forced go-far); the walk,
        // the wake and the release are the same. Off arm (farhold off): the hold is refused, EA fires the test alarms on time.
        // On arm: the hold is accepted and the row is gone before each test alarm fires; it fires within 3 ticks of its due
        // tick (or no later than the off arm did); [5207] and [5208] unchanged.
        // save: the Sim's timers are counted at the arm and after the save, so the clock must stand still in between (the
        // repro pauses the game); FarHoldSimCore.SaveWhy refuses the compare when it moved.

        static Sim sFhsTSim;
        static long sFhsTick0;
        static int sFhsFlush0;
        static readonly List<object> sFhsSnap = new List<object>();  // save: the Sim's queued timers at the arm
        static AlarmHandle sFhsTa = AlarmHandle.kInvalidHandle, sFhsTb = AlarmHandle.kInvalidHandle;
        static long sFhsDueA, sFhsDueB, sFhsFireA = -1, sFhsFireB = -1, sFhsOffLate;
        static bool sFhsHeldA, sFhsHeldB, sFhsHeld0, sFhsRehold;
        static int sFhsQ0, sFhsT0, sFhsLate0, sFhsErr0, sFhsWake0, sFhsGoOwner;

        static void FhsFireA()
        {
            sFhsFireA = SimClock.CurrentTicks; sFhsHeldA = FhsAsleep(sFhsTSim);
            if (sFhsRehold && sFhsTSim != null) FarHoldSim(sFhsTSim.ObjectId.Value, FarHoldCore.OwnerFS);
        }
        static void FhsFireB() { sFhsFireB = SimClock.CurrentTicks; sFhsHeldB = FhsAsleep(sFhsTSim); }

        static AlarmHandle FhsAdd(float min, AlarmTimerCallback cb, IAlarmOwner owner)
        {
            return AlarmManager.Global.AddAlarm(min, TimeUnit.Minutes, cb, "Ts3Fixes farhold check", AlarmType.NeverPersisted, owner);
        }

        // Non-player human NPC in the world; career: a Career (not XP based) with a level above 1, a next level and an armed
        // go-to-work alarm.
        static Sim FhsPick(bool career)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || IsPlayerSim(s) || !s.InWorld || FhsAsleep(s)) continue;
                if (!career) return s;
                Career k = s.SimDescription.Occupation as Career;
                if (k == null || k.CurLevel == null || k.CurLevel.Level < 2 || k.CurLevel.NextLevels == null || k.CurLevel.NextLevels.Count == 0) continue;
                if (FhsGoOwner(k) != null) return s;
            }
            return null;
        }

        // The owner of an occupation's go-to-work alarm (EA's mTimers entry for Occupation.mRegularWorkDayGoToWorkHandle).
        static object FhsGoOwner(Occupation o)
        {
            FieldInfo f = typeof(Occupation).GetField("mRegularWorkDayGoToWorkHandle", kInstAll);
            IDictionary d = sFhsTimers == null ? null : sFhsTimers.GetValue(AlarmManager.Global) as IDictionary;
            object h = f == null ? null : f.GetValue(o);
            IList l = d == null || h == null || !d.Contains(h) ? null : d[h] as IList;
            return l == null || l.Count == 0 ? null : sFhsRef.GetValue(l[0]);
        }

        // The Sim's live timers (not cleared) in EA's queue and in EA's handle table; equal = nothing was taken out.
        static void FhsCount(Sim s, out int inQueue, out int inTable, List<object> queued)
        {
            inQueue = inTable = 0;
            object q = sFhsQ.GetValue(AlarmManager.Global);
            Array items = sFhsItems.GetValue(q) as Array;
            int n = (int)sFhsCount.GetValue(q);
            for (int i = 0; i < n; i++)
            {
                object t = sFhsVal.GetValue(items.GetValue(i));
                if (t != null && sFhsRef.GetValue(t) == (object)s && !(bool)sFhsCleared.GetValue(t, null)) { inQueue++; queued.Add(t); }
            }
            IDictionary d = sFhsTimers.GetValue(AlarmManager.Global) as IDictionary;
            foreach (object l in d.Values)
                foreach (object t in (IList)l)
                    if (t != null && sFhsRef.GetValue(t) == (object)s && !(bool)sFhsCleared.GetValue(t, null)) inTable++;
        }

        public static string FarHoldSimCheck(string what)
        {
            string r;
            try { r = FhsCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farhold sim check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("farhold sim check: " + r);
            return r;
        }

        static string FhsCheck(string what)
        {
            int[] c = PatchCounters();
            if (!sFhsRead) return "WRONG: queue reader not found";
            string mode = what.Split(' ')[0];
            bool on = what.EndsWith("expect fixed");
            if (mode.EndsWith("-arm"))
            {
                mode = mode.Substring(0, mode.Length - 4);
                sFhsTSim = FhsPick(mode == "work");
                if (sFhsTSim == null) return "armed: no NPC" + (mode == "work" ? " with a career and an armed go-to-work alarm" : "");
                sFhsFireA = sFhsFireB = -1; sFhsHeldA = sFhsHeldB = sFhsRehold = false;
                sFhsLate0 = c[kFhs + 7]; sFhsErr0 = c[kFhs + 8];
                sFhsWake0 = c[kFhs + 3] + c[kFhs + 4];
                long now = SimClock.CurrentTicks, min = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
                IAlarmOwner owner = sFhsTSim;
                if (mode == "work") { object go = FhsGoOwner(sFhsTSim.SimDescription.Occupation); sFhsGoOwner = go == (object)sFhsTSim.SimDescription ? 1 : 0; owner = sFhsTSim.SimDescription; }
                sFhsHeld0 = FarHoldSim(sFhsTSim.ObjectId.Value, FarHoldCore.OwnerFS);
                if (mode == "due" || mode == "work") { sFhsTa = FhsAdd(1f, FhsFireA, owner); sFhsDueA = now + min; }
                else if (mode == "retime")
                {
                    sFhsRehold = true;
                    sFhsTa = FhsAdd(30f, FhsFireA, owner);
                    AlarmManager.Global.SetNewAlarmTime(sFhsTa, 1f, TimeUnit.Minutes); sFhsDueA = now + min;      // re-timed earlier
                    sFhsTb = FhsAdd(1f, FhsFireB, owner);
                    AlarmManager.Global.SetNewAlarmTime(sFhsTb, 3f, TimeUnit.Minutes); sFhsDueB = now + 3 * min;  // re-timed later
                }
                else if (mode == "save") { sFhsTa = FhsAdd(360f, FhsFireA, owner); sFhsSnap.Clear(); FhsCount(sFhsTSim, out sFhsQ0, out sFhsT0, sFhsSnap); sFhsTick0 = now; sFhsFlush0 = sFpFlushes; }
                return "armed: " + sFhsTSim.FullName + ", held " + sFhsHeld0;
            }
            Sim s = sFhsTSim;
            string res;
            bool ok;
            if (mode == "player")
            {
                Sim a = Sim.ActiveActor, sel = PlumbBob.SelectedActor;
                if (a == null) return "no active Sim";
                int p0 = c[kFhs + 1], o0 = c[kFhs + 2];
                bool held = FarHoldSim(a.ObjectId.Value, FarHoldCore.OwnerFS) | (sel != null && FarHoldSim(sel.ObjectId.Value, FarHoldCore.OwnerFS));
                ok = !held && !FhsAsleep(a) && (on ? c[kFhs + 1] > p0 : c[kFhs + 2] > o0);
                return (ok ? "as expected: " : "WRONG: ") + "household / selected Sim hold refused " + !held + ", counted as " + (on ? "player [5201] " + (c[kFhs + 1] - p0) : "off [5202] " + (c[kFhs + 2] - o0));
            }
            if (mode == "level")
            {
                Sim n = FhsPick(true);
                if (n == null) return "as expected: no NPC with a career above level 1 (N/A)";
                Career k = (Career)n.SimDescription.Occupation;
                int lv0 = k.CurLevel.Level, w0 = c[kFhs + 5];
                bool h1 = FarHoldSim(n.ObjectId.Value, FarHoldCore.OwnerFS);
                if (!on) { ok = !h1 && !FhsAsleep(n); return (ok ? "as expected: " : "WRONG: ") + "hold refused " + !h1 + " (farhold off), no level change made"; }
                k.PromoteSim();
                bool up = k.CurLevel.Level > lv0 && !FhsAsleep(n) && c[kFhs + 5] == w0 + 1;
                bool h2 = FarHoldSim(n.ObjectId.Value, FarHoldCore.OwnerFS);
                k.DemoteSim();
                bool down = k.CurLevel.Level == lv0 && !FhsAsleep(n) && c[kFhs + 5] == w0 + 2;
                ok = h1 && h2 && up && down && c[kFhs + 8] == 0;
                return (ok ? "as expected: " : "WRONG: ") + n.FullName + ": held " + h1 + "/" + h2 + ", promote woke first " + up + ", demote woke first " + down + " (level " + lv0 + " -> " + k.CurLevel.Level + "), wakes [5205] " + (c[kFhs + 5] - w0);
            }
            if (s == null) return "as expected: no NPC was armed (N/A)";
            bool clean = c[kFhs + 7] == sFhsLate0 && c[kFhs + 8] == sFhsErr0;
            long lateA = sFhsFireA - sFhsDueA, lateB = sFhsFireB - sFhsDueB, cap = Math.Max(kFhsLateTicks, sFhsOffLate);
            string fires = "A fired " + (sFhsFireA >= 0) + " late " + lateA + " held " + sFhsHeldA + (mode == "retime" ? ", B fired " + (sFhsFireB >= 0) + " late " + lateB + " held " + sFhsHeldB : "");
            if (mode == "due" || mode == "work" || mode == "retime")
            {
                // off arm = vanilla: its lateness is the baseline the on arm may not exceed (or 3 ticks)
                bool aOk = sFhsFireA >= 0 && lateA > 0 && (!on || lateA <= cap) && !sFhsHeldA;
                bool bOk = mode != "retime" || (sFhsFireB >= 0 && lateB > 0 && (!on || lateB <= cap) && !sFhsHeldB);
                if (!on) sFhsOffLate = Math.Max(sFhsOffLate, Math.Max(lateA, mode == "retime" ? lateB : 0));
                ok = aOk && bOk && clean && sFhsHeld0 == on && (!on || c[kFhs + 3] + c[kFhs + 4] > sFhsWake0) && (mode != "work" || sFhsGoOwner == 1);
                res = fires + (mode == "work" ? ", go-to-work alarm owned by the description " + (sFhsGoOwner == 1) : "");
            }
            else if (mode == "save")
            {
                int q1, t1;
                List<object> queued = new List<object>();
                FhsCount(s, out q1, out t1, queued);
                string added = "";  // named, so a failed compare shows whose alarm it was
                foreach (object t in queued) if (!sFhsSnap.Contains(t)) added += " " + FhsCbName(t);
                sFhsSnap.Clear();
                string why = FarHoldSimCore.SaveWhy(on, sFhsHeld0, sFhsQ0, sFhsT0, q1, t1, Fp.Count, SimClock.CurrentTicks - sFhsTick0, sFpFlushes - sFhsFlush0);
                ok = why == null && clean;
                res = "timers in EA's queue " + sFhsQ0 + " -> " + q1 + ", in its table " + sFhsT0 + " -> " + t1 + " (equal: nothing taken out), parked " + Fp.Count
                    + ", added since the arm:" + (added.Length == 0 ? " none" : added) + ", held now " + FarHoldCore.IsSimHeld(s.ObjectId.Value) + ", saves " + (sFpFlushes - sFhsFlush0) + (why == null ? "" : ", " + why);
            }
            else return "WRONG: unknown mode " + mode;
            if (sFhsTa != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sFhsTa);
            if (sFhsTb != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sFhsTb);
            sFhsTa = sFhsTb = AlarmHandle.kInvalidHandle;
            FarReleaseSim(s.ObjectId.Value);
            sFhsTSim = null;
            c[kFhs + 10] = FarHoldCore.Sims;
            return (ok ? "as expected: " : "WRONG: ") + s.FullName + ", held " + sFhsHeld0 + "; " + res + "; late fires [5207] +" + (c[kFhs + 7] - sFhsLate0) + ", errors [5208] +" + (c[kFhs + 8] - sFhsErr0);
        }
    }
}
