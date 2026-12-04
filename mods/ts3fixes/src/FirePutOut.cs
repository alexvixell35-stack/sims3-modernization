using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fireputout (NPC helper and NPC burning Sim) / fireputouthh (either one in the household), tuning kFirePutOut /
    // kFirePutOutHh, both off by default; docs/982. EA bug fixes in one Sim putting out another (Sim.ExtinguishSim with the
    // burning Sim's Sim.BeExtinguished). Used by the fire department, the firefighter career and brave household Sims.
    //
    // (1) [verified, decompiled] ExtinguishSim.Run pauses the timeout of the burning Sim's OnFire and Torched buffs before
    // its timed loop. No code in the game unpauses them (of the 9 buffs the game pauses, 6 have an UnpauseBuff call;
    // OnFire, Torched and MalePregnancy have none; tools/static/semgrep-fire2/pause-buff-no-unpause.yml).
    // A put-out that completes removes the buffs. One that stops after the pause (the helper catches fire, is pushed, gets
    // a higher order, is reset) leaves the burning Sim on fire with a frozen timer: flames and panic for good, in saves too.
    // Fix: when the put-out is over and nobody is putting that Sim out, the timers run again (EA's burn time and its
    // outcome are EA's). The same test runs once per Sim at world load for saves that already hold a frozen buff.
    //
    // (2) [verified, decompiled] After the timed loop the helper sleeps until BeExtinguished.OutfitReady, with no exit
    // test. Only the burning Sim's outfit task sets the flag. The two sides read "may this Sim change clothes" 15
    // sim-minutes apart, and the outfit task can die; then the helper sleeps for good and the burning Sim waits for the
    // helper's Finished. Neither can be cancelled by the player. Fix: a sim-minute alarm, alive only while a put-out runs,
    // sets the flag when the burning Sim is gone, its BeExtinguished is over, or the flag is overdue (EA's extinguish time
    // + 10 sim-minutes after BeingPutOut). EA's own loop then leaves and finishes as written.
    //
    // Counters: [7160] put-outs seen, [7161] frozen buffs released after a put-out, [7162] waits released, [7163] frozen
    // buffs released at world load, [7164] would release a buff (switch off for that pair), [7165] would release a wait
    // (off), [7166] errors.
    public static partial class Fixes
    {
        const int kFpo = 7160;
        const BindingFlags kFpoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFpoTime = typeof(Sim.ExtinguishSim).GetField("kTimeToExtinguishSim", kFpoAll);
        static readonly List<FpoRow> sFpoRows = new List<FpoRow>();
        static AlarmHandle sFpoAlarm = AlarmHandle.kInvalidHandle;

        sealed class FpoRow
        {
            public Sim.ExtinguishSim Helper;
            public Sim Burning;
            public Sim.BeExtinguished Partner;  // the burning Sim's side, once seen
            public long PutOutAt = -1;          // sim ticks when BeingPutOut was first seen
            public bool Ended;                  // the helper's Run has returned or thrown
            public int EndedTicks;              // sim-minutes since then
            public bool Household;
        }

        static void ApplyFirePutOut()
        {
            if (!Instantiator.kFirePutOut && !Instantiator.kFirePutOutHh) return;  // default off: no hook, no alarm
            Patch(typeof(Sim.ExtinguishSim), "Run", Type.EmptyTypes, typeof(FpoRunHook), "RunHook", "RunOrig");
            World.OnWorldQuitEventHandler += delegate { sFpoRows.Clear(); sFpoAlarm = AlarmHandle.kInvalidHandle; };
            World.OnWorldLoadFinishedEventHandler += delegate { try { FpoWorldLoad(); } catch (Exception) { PatchCounters()[kFpo + 6]++; } };
        }

        static bool FpoOn(bool household) { return ShortcutOn(household ? "fireputouthh" : "fireputout"); }

        public class FpoRunHook
        {
            public bool RunHook()
            {
                FpoRow row = null;
                try { row = FpoEnter((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpo + 6]++; }
                try { return RunOrig(); }
                finally { if (row != null) row.Ended = true; }  // the alarm does the rest; nothing here yields
            }
            public bool RunOrig() { return false; } // receives Sim.ExtinguishSim.Run()'s original body
        }

        static FpoRow FpoEnter(InteractionInstance ii)
        {
            Sim.ExtinguishSim helper = ii as Sim.ExtinguishSim;
            Sim burning = helper != null ? helper.Target as Sim : null;
            Sim actor = helper != null ? helper.InstanceActor : null;
            if (burning == null || actor == null || AlarmManager.Global == null) return null;
            FpoRow row = new FpoRow();
            row.Helper = helper;
            row.Burning = burning;
            row.Household = FirePutOutCore.Household(IsPlayerSim(actor), IsPlayerSim(burning));
            if (sFpoRows.Count >= 64) sFpoRows.RemoveAt(0);
            sFpoRows.Add(row);
            PatchCounters()[kFpo]++;
            if (sFpoAlarm == AlarmHandle.kInvalidHandle)
                sFpoAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { FpoTick(); }, 1f, TimeUnit.Minutes, "Ts3Fixes.FirePutOut", AlarmType.NeverPersisted, null);
            return row;
        }

        static void FpoTick()
        {
            try
            {
                for (int i = sFpoRows.Count - 1; i >= 0; i--)
                {
                    bool keep = false;
                    try { keep = FpoRowTick(sFpoRows[i]); }
                    catch (Exception) { PatchCounters()[kFpo + 6]++; }
                    if (!keep) sFpoRows.RemoveAt(i);
                }
                if (sFpoRows.Count == 0 && sFpoAlarm != AlarmHandle.kInvalidHandle)
                {
                    AlarmHandle h = sFpoAlarm;
                    sFpoAlarm = AlarmHandle.kInvalidHandle;
                    if (AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(h);
                }
            }
            catch (Exception) { PatchCounters()[kFpo + 6]++; }
        }

        // The burning Sim's BeExtinguished that belongs to this helper, running or queued.
        static Sim.BeExtinguished FpoPartner(Sim burning, Sim.ExtinguishSim helper)
        {
            if (burning == null || burning.HasBeenDestroyed || burning.InteractionQueue == null) return null;
            foreach (InteractionInstance q in burning.InteractionQueue.InteractionList)
            {
                Sim.BeExtinguished be = q as Sim.BeExtinguished;
                if (be != null && be.ExtinguishInst == helper) return be;
            }
            return null;
        }

        // One row, once a sim-minute. False = done with the row.
        static bool FpoRowTick(FpoRow row)
        {
            int[] c = PatchCounters();
            Sim burning = row.Burning;
            bool gone = burning == null || burning.HasBeenDestroyed;
            bool on = FpoOn(row.Household);
            Sim.BeExtinguished live = gone ? null : FpoPartner(burning, row.Helper);
            if (row.Partner == null) row.Partner = live;
            Sim.BeExtinguished be = row.Partner;
            if (!row.Ended)
            {
                if (be == null) return !gone;  // not pushed yet; a helper whose target is gone leaves EA's first loop itself
                long now = SimClock.CurrentTicks;
                if (be.BeingPutOut && row.PutOutAt < 0) row.PutOutAt = now;
                float since = row.PutOutAt < 0 ? 0f : SimClock.ConvertFromTicks(now - row.PutOutAt, TimeUnit.Minutes);
                float limit = FirePutOutCore.WaitLimitMin(sFpoTime != null ? (float)sFpoTime.GetValue(null) : 0f);
                if (FirePutOutCore.ReleaseWait(true, true, be.OutfitReady, be.BeingPutOut, gone, live == null, since, limit))
                {
                    if (on) { be.OutfitReady = true; c[kFpo + 2]++; }
                    else { c[kFpo + 5]++; return false; }
                }
                return true;
            }
            if (gone) return false;
            if (live != null && ++row.EndedTicks <= 60) return true;  // the burning Sim's side is still ending (EA cancels it through the link)
            FpoUnpause(burning, on, kFpo + 1);
            return false;
        }

        // Timers of a Sim's OnFire / Torched buffs run again unless that Sim is being put out right now.
        static void FpoUnpause(Sim burning, bool on, int slot)
        {
            int[] c = PatchCounters();
            Sim.BeExtinguished cur = burning.CurrentInteraction as Sim.BeExtinguished;
            bool busy = cur != null && cur.BeingPutOut;
            BuffManager bm = burning.BuffManager;
            if (bm == null) return;
            BuffNames[] names = { BuffNames.OnFire, BuffNames.Torched };
            foreach (BuffNames n in names)
            {
                BuffInstance bi = bm.GetElement(n);
                if (!FirePutOutCore.Unpause(true, true, bi != null && bi.mTimeoutPaused, busy)) continue;
                if (on) { bm.UnpauseBuff(n); c[slot]++; }
                else c[kFpo + 4]++;
            }
        }

        // Saves made with a frozen buff (or made mid put-out: the rows are not saved).
        static void FpoWorldLoad()
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                if (!s.BuffManager.HasAnyElement(BuffNames.OnFire, BuffNames.Torched)) continue;
                FpoUnpause(s, FpoOn(IsPlayerSim(s)), kFpo + 3);
            }
        }

        public static object FirePutOutCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FirePutOutCore.Unpause(true, true, true, false)
                    && !FirePutOutCore.Unpause(true, true, true, true)     // control: being put out now keeps EA's pause
                    && !FirePutOutCore.Unpause(true, true, false, false)   // control: nothing frozen
                    && !FirePutOutCore.Unpause(false, true, true, false)   // control: switch off
                    && FirePutOutCore.ReleaseWait(true, true, false, true, false, true, 0f, 25f)
                    && FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 25f, 25f)
                    && !FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 24f, 25f)  // control: EA's own wait
                    && !FirePutOutCore.ReleaseWait(true, true, true, true, true, true, 99f, 25f)     // control: flag already set
                    && FirePutOutCore.Household(false, true) && !FirePutOutCore.Household(false, false);
                return "FirePutOutCheck run: rules " + (ok ? "ok" : "WRONG") + ", extinguish time " + (sFpoTime != null ? "ok" : "MISSING (15 used)")
                    + ", live " + CkLive("fireputout");
            }
            return "FirePutOutCheck result: put-outs " + c[kFpo] + ", buffs released " + c[kFpo + 1] + ", waits released " + c[kFpo + 2]
                + ", released at load " + c[kFpo + 3] + ", would release buff " + c[kFpo + 4] + " / wait " + c[kFpo + 5] + " (off), errors " + c[kFpo + 6]
                + ", rows " + sFpoRows.Count + ", switches fireputout " + (ShortcutOn("fireputout") ? "on" : "off") + " fireputouthh " + (ShortcutOn("fireputouthh") ? "on" : "off");
        }
    }
}
