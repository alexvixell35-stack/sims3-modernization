using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // worldlotsplit (docs/358 §16; FO-15 Q-W1 / Q-W2), measurement only, switch worldlotsplit, default off. Splits the
    // world lot's Lot.Simulate pass, the docs/331 §2.1 `WorldLot` row (20-27 ms/s, global manager + world-lot pulses),
    // by owner: AlarmManager.Global timers by owner kind (Sim, none, non-object, object on a real lot, lot-less object:
    // spawners / fishing spots / props, roaming: a Vehicle or MarineLifeBase owner), the world-lot reaction pulses, and
    // rest = row - all of them (manager overhead and cleared heads, door privacy, detail priority, display level,
    // zombies, the probe's own owner reads). WorldLotSplitCore makes the buckets sum to the row; the selftest asserts it.
    // No new swap: the stamps ride on hooks that are already in (swap-stack-audit rows unchanged):
    //   FarHold.cs FhAlarmHook (AlarmManager.Simulate): opens the pass on the global manager and ends its last timer;
    //   GameSpeed78.cs AzTimerHook (Timer.get_YieldRequired, read once per fired timer just before its callback, EA
    //     1.67 verified): ends the timer before and starts this one, the HitchCause alarmtime method;
    //   FarObj.cs FoLotHook ReactHook / ZombieHook (Lot.UpdateReactions / UpdateNumZombiesOnLot on the world lot): times
    //     the pulses and moves the pass end. The world lot is never FarLight (X9), so its FarLight path is skipped.
    // A timer's time runs from its stamp to the next one: its re-queue, its callback, and the pop of cleared heads after
    // it. A yielding (AlarmOneShot) timer counts its dispatch only, its callback is the AlarmOneShot row. A pass that
    // sleeps is dropped and counted. Nothing here changes what runs. Line "worldlotsplit:" every wall minute.
    // Counters [6160-6179] (fixes-6160): 6160 passes timed, 6161 passes dropped (slept or left by an exception),
    // 6162 passes whose parts were over the row, 6163 lines, 6164 timer fires timed, 6165-6172 ms since game start by
    // bucket (sim, none, nonobj, object, lotless, roaming, pulses, rest), 6173 row ms since game start, 6174 minutes
    // whose buckets did not sum to the row (must be 0), 6175 errors (must be 0), 6176 minutes whose keyed `none` time did
    // not sum to the bucket (must be 0), 6177-6179 spare.
    // Run 2 (docs/358 §16.2): `none` was 78-89 % of the row, so each minute also prints "worldlotsplit none top:", the
    // no-owner timers split by callback (declaring type + method, the AlarmKillLog naming), the 10 largest.
    public static partial class Fixes
    {
        const int kWsp = 6160;
        static bool sWspOn, sWspAlarms, sWspMinSet;
        static WorldLotPass sWsp = new WorldLotPass();
        static uint sWspMin0;
        static ObjectGuid sWspTask;
        static readonly long[] sWspTot = new long[WorldLotSplitCore.kN];
        static long sWspRowTot;
        static int sWspPasses, sWspYielded, sWspOver, sWspLines, sWspFires, sWspSumBad, sWspErrors, sWspKeyBad;
        // `none` timers by callback: method handle -> key, key -> name; capped, the rest share one key
        const int kWspKeys = 400;
        static FieldInfo sWspCb;
        static readonly Dictionary<IntPtr, int> sWspKeyOf = new Dictionary<IntPtr, int>();
        static readonly List<string> sWspKeyNames = new List<string>();

        static int WspKey(object t)
        {
            if (sWspCb == null) sWspCb = t.GetType().GetField("CallBack");
            Delegate cb = sWspCb != null ? sWspCb.GetValue(t) as Delegate : null;
            MethodInfo m = cb != null ? cb.Method : null;
            IntPtr h = m != null ? m.MethodHandle.Value : IntPtr.Zero;
            int k;
            if (sWspKeyOf.TryGetValue(h, out k)) return k;
            if (sWspKeyNames.Count >= kWspKeys) return WspKeyNamed(new IntPtr(-1), "(more callbacks)");
            string name = m == null ? "(no callback)" : (m.DeclaringType != null ? m.DeclaringType.FullName + "." : "") + m.Name;
            int g = name.IndexOf('[');  // generic arguments hold spaces and assembly names
            return WspKeyNamed(h, (g > 0 ? name.Substring(0, g) : name).Replace(' ', '_'));
        }

        static int WspKeyNamed(IntPtr h, string name)
        {
            int k;
            if (sWspKeyOf.TryGetValue(h, out k)) return k;
            k = sWspKeyNames.Count;
            sWspKeyNames.Add(name);
            sWspKeyOf[h] = k;
            return k;
        }

        // from FhRefresh, on every switch generation: a fresh pass and minute only when the switch itself changed. The
        // agent bumps the generation on every `patches` read and the harness reads each 30 s, so a reset per generation
        // never filled a minute (2026-12-04: 30 min, 0 lines, counters 0). A minute over a world load keeps its window.
        static void WspRefresh()
        {
            bool on = ShortcutOn("worldlotsplit") && sAzDue != null && sFaObjRef != null;
            if (on == sWspOn) return;
            sWspOn = on;
            sWspAlarms = sWspMinSet = false;
            sWsp = new WorldLotPass();
        }

        // FhAlarmHook, before EA's Simulate: true when this is the global manager and the split is on
        static bool WspBegin(object am)
        {
            if (am != (object)AlarmManager.Global) return false;
            try
            {
                uint now = SrcNowUs();
                sWsp.Commit();
                if (!sWspMinSet) { sWspMin0 = now; sWspMinSet = true; }
                else if (unchecked(now - sWspMin0) >= 60000000u) { WspFlush(now); sWspMin0 = now; }
                sWspTask = Simulator.CurrentTask;
                sWspAlarms = true;
                sWsp.Begin(SrcNowUs(), SimClock.CurrentTicks);
                return true;
            }
            catch (Exception) { sWspErrors++; return false; }
        }

        static void WspAlarmsEnd() { sWspAlarms = false; sWsp.AlarmsEnd(SrcNowUs(), SimClock.CurrentTicks); }

        // AzTimerHook, t = a timer EA's Simulate is about to call back (or one a reset / dispose path reads: not due, skipped)
        static void WspFire(object t)
        {
            try
            {
                if (Simulator.CurrentTask != sWspTask) return;  // another lot's manager while the world lot sleeps in a callback
                uint now = SrcNowUs();
                long tick = SimClock.CurrentTicks;
                if (((DateAndTime)sAzDue.GetValue(t)).Ticks >= tick) return;
                GameObject go; Lot lot;
                int k = FwKind(FaGet(sFaObjRef, t), out go, out lot);
                int b = WorldLotSplitCore.Bucket(k, go is Vehicle || go is MarineLifeBase);
                int key = b == WorldLotSplitCore.None ? WspKey(t) : -1;  // read before the start stamp: its cost is rest
                sWsp.Fire(b, key, now, SrcNowUs(), tick);
            }
            catch (Exception) { sWspErrors++; }
        }

        // FoLotHook on the world lot: 1 pulse begins, 2 pulse ends, 3 a later stamp (zombies)
        static void WspStamp(int what)
        {
            uint now = SrcNowUs();
            long tick = SimClock.CurrentTicks;
            if (what == 1) sWsp.PulseBegin(now, tick);
            else if (what == 2) sWsp.PulseEnd(now, tick);
            else sWsp.Mark(now, tick);
        }

        static void WspFlush(uint now)
        {
            WorldLotPass p = sWsp;
            for (int b = 0; b < WorldLotSplitCore.kN; b++) { sWspTot[b] += p.Sum[b]; if (b < WorldLotSplitCore.Pulses) sWspFires += p.Fires[b]; }
            sWspRowTot += p.Row; sWspPasses += p.Passes; sWspYielded += p.Yielded; sWspOver += p.Over;
            if (WorldLotSplitCore.Sum(p.Sum) != p.Row) sWspSumBad++;
            sWspLines++;
            DiagLine("worldlotsplit: " + WorldLotSplitCore.Line(unchecked(now - sWspMin0), p));
            string top = WorldLotSplitCore.Top(p, WorldLotSplitCore.None, sWspKeyNames, 10);
            if (top.Contains("KEYFAIL")) sWspKeyBad++;
            DiagLine("worldlotsplit none top: " + top);
            p.Take();
            int[] c = PatchCounters();
            c[kWsp] = sWspPasses; c[kWsp + 1] = sWspYielded; c[kWsp + 2] = sWspOver; c[kWsp + 3] = sWspLines; c[kWsp + 4] = sWspFires;
            for (int b = 0; b < WorldLotSplitCore.kN; b++) c[kWsp + 5 + b] = (int)(sWspTot[b] / 1000);
            c[kWsp + 13] = (int)(sWspRowTot / 1000); c[kWsp + 14] = sWspSumBad; c[kWsp + 15] = sWspErrors; c[kWsp + 16] = sWspKeyBad;
        }
    }
}
