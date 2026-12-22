using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Weather;

namespace Ts3Fixes
{
    // leafduecache (tuning kLeafDueCache, ON: performance, exact; docs/4704).
    //
    // [verified, decompiled 1.67 SeasonsManager.TreeManager.DropLeaves] Every Seasons update tick walks
    // LotManager.AllLots and compares each lot's NextLeavesUpdateTime with now, then the world's own
    // mNextWorldLeavesUpdateTime. A lot is due only every 2-3 sim-hours (kHoursLeavesGatherOnGround), so almost every
    // tick walks every lot for nothing (docs/129: about 3 ms per real second). Lot.NextLeavesUpdateTime has no other
    // writer than this loop; a new lot starts at DateAndTime.Invalid (0), which is always due.
    // Fix: the walk itself (same lots in the same order, the same RandomUtil draws in the same order, the same native
    // calls) also keeps the smallest next time over all lots and the world. While now is not past that time, no lot
    // and not the world can be due, so the tick returns at once: nothing EA would do is skipped. The kept time is
    // dropped (a full walk runs) when the TreeManager object changes (world load), the lot count changes, the game is
    // not in live mode, at build/buy exit, and at least once per sim-hour.
    // Counters: [41840] ticks skipped (on), [41841] ticks that would be skipped (switch off), [41842] errors,
    // [41843] full walks (on), [41844] due lots seen on a skipped tick by the check (must stay 0).
    public static partial class Fixes
    {
        delegate void LdcDropFn(DateAndTime now);

        const int kLdcSkipped = 41840, kLdcWould = 41841, kLdcErrors = 41842, kLdcWalks = 41843, kLdcMismatch = 41844;
        static readonly long kLdcFullTicks = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
        const BindingFlags kLdcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sLdcTree = typeof(SeasonsManager).GetNestedType("TreeManager", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sLdcWorldNext = sLdcTree != null ? sLdcTree.GetField("mNextWorldLeavesUpdateTime", kLdcAll) : null;
        static readonly FieldInfo sLdcWorldAmount = sLdcTree != null ? sLdcTree.GetField("mWorldLeavesAmount", kLdcAll) : null;
        static readonly FieldInfo sLdcHours = sLdcTree != null ? sLdcTree.GetField("kHoursLeavesGatherOnGround", kLdcAll) : null;
        static readonly FieldInfo sLdcGather = sLdcTree != null ? sLdcTree.GetField("kLeavesGatherAmount", kLdcAll) : null;
        static readonly FieldInfo sLdcLoss = sLdcTree != null ? sLdcTree.GetField("kLeavesLossAmount", kLdcAll) : null;
        static readonly PropertyInfo sLdcFalling = sLdcTree != null ? sLdcTree.GetProperty("IsLeavesFalling", kLdcAll) : null;

        static object sLdcOwner;     // the TreeManager the kept time belongs to
        static long sLdcMin;         // smallest next time (ticks) over all lots and the world after the last walk
        static int sLdcCount = -1;   // lot count at that walk
        static long sLdcWalkAt;      // sim ticks of that walk

        static bool LdcReady()
        {
            return sLdcTree != null && sLdcWorldNext != null && sLdcWorldAmount != null && sLdcHours != null && sLdcGather != null && sLdcLoss != null && sLdcFalling != null;
        }

        static void ApplyLeafDueCache()
        {
            if (!ShortcutOn("leafduecache")) return;
            if (!LdcReady()) { AppliedLog().Add("leafduecache: SeasonsManager.TreeManager members not found, not patched"); return; }
            if (Patch(sLdcTree, "DropLeaves", new Type[] { typeof(DateAndTime) }, typeof(LdcHook), "DropHook", "DropOrig"))
                LotManager.ExitingBuildBuyMode += LdcReset;
        }

        static void LdcReset() { sLdcOwner = null; sLdcCount = -1; }

        // Pure (also used by the check): may this tick return at once?
        internal static bool LdcSkip(bool sameOwner, bool sameCount, bool live, long now, long min, long walkAt, long fullTicks)
        {
            return sameOwner && sameCount && live && now >= walkAt && now - walkAt < fullTicks && now <= min;
        }

        static bool LdcCanSkip(object tm, long now)
        {
            return LdcSkip(ReferenceEquals(tm, sLdcOwner), LotManager.AllLots.Count == sLdcCount, GameStates.IsLiveState, now, sLdcMin, sLdcWalkAt, kLdcFullTicks);
        }

        // EA's DropLeaves step for step, plus the smallest next time.
        static long LdcWalk(object tm, DateAndTime now)
        {
            bool falling = (bool)sLdcFalling.GetValue(tm, null);
            float[] hours = (float[])sLdcHours.GetValue(null);
            float[] gather = (float[])sLdcGather.GetValue(null);
            float[] loss = (float[])sLdcLoss.GetValue(null);
            long min = long.MaxValue;
            foreach (Lot lot in LotManager.AllLots)
            {
                DateAndTime next = lot.NextLeavesUpdateTime;
                if (next < now)
                {
                    if (next != DateAndTime.Invalid && SimClock.ElapsedTime(TimeUnit.Hours, next, now) < hours[1])
                    {
                        if (falling) World.DropLeavesFromTrees(lot.LotId, RandomUtil.GetFloat(gather[0], gather[1]));
                        else World.DecayLeaves(lot.LotId, RandomUtil.GetFloat(loss[0], loss[1]));
                    }
                    next = SimClock.Add(now, TimeUnit.Hours, RandomUtil.GetFloat(hours[0], hours[1]));
                    lot.NextLeavesUpdateTime = next;
                }
                if (next.Ticks < min) min = next.Ticks;
            }
            DateAndTime w = (DateAndTime)sLdcWorldNext.GetValue(tm);
            if (w < now)
            {
                if (w != DateAndTime.Invalid && SimClock.ElapsedTime(TimeUnit.Hours, w, now) < hours[1])
                {
                    float amount = (float)sLdcWorldAmount.GetValue(tm);
                    if (falling) amount += RandomUtil.GetFloat(gather[0], gather[1]);
                    else amount -= RandomUtil.GetFloat(loss[0], loss[1]);
                    amount = MathUtils.Clamp(amount, 0f, 1f);
                    sLdcWorldAmount.SetValue(tm, amount);
                    WeatherControl.SetWorldLeavesAmount(amount);
                }
                w = SimClock.Add(now, TimeUnit.Hours, RandomUtil.GetFloat(hours[0], hours[1]));
                sLdcWorldNext.SetValue(tm, w);
            }
            if (w.Ticks < min) min = w.Ticks;
            return min;
        }

        // The smallest next time without changing anything (switch off, check).
        static long LdcScan(object tm)
        {
            long min = ((DateAndTime)sLdcWorldNext.GetValue(tm)).Ticks;
            foreach (Lot lot in LotManager.AllLots) { long t = lot.NextLeavesUpdateTime.Ticks; if (t < min) min = t; }
            return min;
        }

        static void LdcKeep(object tm, long min, long now)
        {
            sLdcOwner = tm; sLdcMin = min; sLdcCount = LotManager.AllLots.Count; sLdcWalkAt = now;
        }

        public class LdcHook
        {
            public void DropHook(DateAndTime now)
            {
                object tm = this;
                int[] c = PatchCounters();
                if (!ShortcutOn("leafduecache"))
                {
                    // off: EA's walk; the kept time is still followed so the would counter is real (one extra scan)
                    bool would = false;
                    try { would = LdcCanSkip(tm, now.Ticks); } catch (Exception) { c[kLdcErrors]++; }
                    if (would) c[kLdcWould]++;
                    DropOrig(now);
                    try { LdcKeep(tm, LdcScan(tm), now.Ticks); } catch (Exception) { c[kLdcErrors]++; LdcReset(); }
                    return;
                }
                bool skip = false;
                try { skip = LdcCanSkip(tm, now.Ticks); } catch (Exception) { c[kLdcErrors]++; }
                if (skip) { c[kLdcSkipped]++; return; }
                long min;
                try { min = LdcWalk(tm, now); }
                catch (ResetException) { LdcReset(); throw; }
                catch (Exception) { c[kLdcErrors]++; LdcReset(); return; }
                c[kLdcWalks]++;
                LdcKeep(tm, min, now.Ticks);
            }
            public void DropOrig(DateAndTime now) { } // receives SeasonsManager.TreeManager.DropLeaves' original header
        }

        // LeafDueCacheCheck run     rule rows, no world change
        //                   force   the live TreeManager's DropLeaves three times at the current sim time (the first walks
        //                           or skips, the next two have nothing due), then a scan: any lot due on a skipped tick
        //                           counts 41844. "leafduecache force (switch on|off): skipped +a, would +b, walks +w,
        //                           due on skip 0; verdict: FIXED|BROKEN|NOBUG"
        //                   result  "leafduecache result (switch on|off): would 41841=<n>, fixed 41840=<n>, walks 41843=<n>,
        //                           due on skip 41844=<n>, errors 41842=<n>", also to ts3native.log
        public static object LeafDueCacheCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("leafduecache");
            if (what == "result")
            {
                string line = "leafduecache result (switch " + (on ? "on" : "off") + "): would 41841=" + c[kLdcWould] + ", fixed 41840=" + c[kLdcSkipped]
                    + ", walks 41843=" + c[kLdcWalks] + ", due on skip 41844=" + c[kLdcMismatch] + ", errors 41842=" + c[kLdcErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                long h = kLdcFullTicks;
                bool rows = LdcSkip(true, true, true, 10, 10, 5, h) && !LdcSkip(true, true, true, 11, 10, 5, h) && !LdcSkip(false, true, true, 10, 10, 5, h)
                    && !LdcSkip(true, false, true, 10, 10, 5, h) && !LdcSkip(true, true, false, 10, 10, 5, h) && !LdcSkip(true, true, true, 4, 10, 5, h)
                    && !LdcSkip(true, true, true, 5 + h, long.MaxValue, 5, h);
                return "leafduecache check: rows=" + rows + ", members " + LdcReady() + "; verdict: " + (rows && LdcReady() ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "leafduecache <run|result|force>";
            if (!LdcReady()) return "leafduecache force: TreeManager members not found; verdict: NOBUG";
            FieldInfo inst = typeof(SeasonsManager).GetField("sInstance", kLdcAll), treeF = typeof(SeasonsManager).GetField("mTreeManager", kLdcAll);
            object sm = inst != null ? inst.GetValue(null) : null;
            object tm = sm != null && treeF != null ? treeF.GetValue(sm) : null;
            if (tm == null) return "leafduecache force: no live TreeManager (Seasons off?); verdict: NOBUG";
            MethodInfo drop = sLdcTree.GetMethod("DropLeaves", kLdcAll);
            int s0 = c[kLdcSkipped], w0 = c[kLdcWould], k0 = c[kLdcWalks], e0 = c[kLdcErrors];
            DateAndTime now = SimClock.CurrentTime();
            // bind-ok: EA's concrete TreeManager.DropLeaves (hooked: Invoke threw TargetException in the 12-22 load)
            LdcDropFn dropFn = (LdcDropFn)Delegate.CreateDelegate(typeof(LdcDropFn), tm, drop);
            for (int i = 0; i < 3; i++) dropFn(now);
            // nothing may be due after a walk at this time: a due lot here means a skipped tick missed work
            int due = 0;
            foreach (Lot lot in LotManager.AllLots) if (lot.NextLeavesUpdateTime < now) due++;
            if ((DateAndTime)sLdcWorldNext.GetValue(tm) < now) due++;
            c[kLdcMismatch] += due;
            int sk = c[kLdcSkipped] - s0, wo = c[kLdcWould] - w0, wa = c[kLdcWalks] - k0, er = c[kLdcErrors] - e0;
            string verdict = er > 0 || due > 0 ? "NOBUG" : on ? (sk >= 2 ? "FIXED" : "NOBUG") : (wo >= 2 && sk == 0 ? "BROKEN" : "NOBUG");
            string line2 = "leafduecache force (switch " + (on ? "on" : "off") + "): " + LotManager.AllLots.Count + " lots, 3 ticks at one sim time; skipped +" + sk + ", would +" + wo
                + ", walks +" + wa + ", due on skip " + due + ", errors +" + er + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
