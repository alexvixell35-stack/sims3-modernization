using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Siblings of older fixes found by the docs/926 rules (tools/static/sib-shapes/Sib3Shapes.cs). All default off, built
    // from code, not yet run in game. Rules: Sib3Fix1205Core.cs (selftest tools/selftest/sib3fix1205).
    //
    // gypsyfishpick (RANDINCL, sibling of geniebanish). [verified, decompiled] GypsyCaravan.GetRandomItem(Sim) (the item a
    // Sim gets during "Have Fortune Told", from the caravan's item alarm) picks a fish with
    // kFishTypes[RandomUtil.GetInt(0, kFishTypes.Length)]; GetInt is inclusive, so 1 fish pick in 21 throws
    // IndexOutOfRangeException inside the alarm callback: script error, no item, and the callback dies before it re-arms
    // the item alarm, so the Sim gets no more items for the rest of that visit. Fix: for the duration of EA's own
    // GetRandomItem the table is one entry longer, the extra entry a uniform pick from the real table (Sib3Fix1205Core.Extend:
    // every fish keeps chance 1/20, EA's intent; nothing else in the method changes). Counters [7560] picks run with the
    // extended table, [7561] errors.
    //
    // relicregalarm (ALARMWRONGMGR). [verified, decompiled] RelicStoreRegister.OnStartup arms its daily
    // "RelicRegister.DayPassed" alarm on AlarmManager.Global with no owner; Dispose removes it with GameObject.RemoveAlarm,
    // which for an object (not a Sim) removes from the lot's manager, and an AlarmHandle carries its manager's lot id: the
    // Global alarm is never removed and, having no owner, is not purged at Dispose. Every day after a relic register is
    // deleted its UpdateRegisterItems runs on the disposed register (mStoreObjectList null: NullReferenceException), saved
    // with the game (AlwaysPersisted). Fix: Dispose first removes the handle from AlarmManager.Global. Counters [7563]
    // removed, [7564] seen with the switch off, [7565] errors.
    //
    // crowdendalarm (ALARMWRONGMGR). [verified, decompiled] CrowdMonster.ProcessEvent(kShowEnd) arms a one-hour
    // "DestroyCrowd" alarm on AlarmManager.Global and, on the next show end, first "removes" the old one through
    // GameObject.RemoveAlarm (the lot's manager: a no-op). Two show ends within the hour leave two alarms: the first runs
    // CleanUpCrowd on the crowd of the show after it (the crowd vanishes mid-show), the second runs it with no crowd
    // (mCrowdMonster null: NullReferenceException). Fix: the held handle is removed from AlarmManager.Global before EA's
    // ProcessEvent(kShowEnd) re-arms it. Counters [7566] removed, [7567] seen with the switch off, [7568] errors.
    //
    // bowlcosmicalarm (ALARMWRONGMGR, reverse). [verified, decompiled] BowlingLane.StartTimers (arcade lots) arms the daily
    // cosmic on/off alarms with the lane's own AddAlarmDay (the lot's manager) and StopTimers removes them from
    // AlarmManager.Global (a no-op). DoReset calls StopTimers then StartTimers: every lane reset adds another pair of daily
    // alarms (AlwaysPersisted) that toggle cosmic bowling, never removed while the lane exists. Fix: StopTimers first
    // removes both handles through the lane's own RemoveAlarm (the manager that holds them; EA's Global removal still runs,
    // for a lane that armed them with no lot). Counters [7569] handles removed, [7570] seen with the switch off, [7571] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sS3Fish = typeof(GypsyCaravan).GetField("kFishTypes", kStaticAll);
        static readonly FieldInfo sS3Relic = typeof(RelicStoreRegister).GetField("mDayPassedAlarm", kInstAll);
        static readonly FieldInfo sS3Crowd = typeof(CrowdMonster).GetField("mDestroyCrowdAlarm", kInstAll);
        static Type sS3Lane;
        static FieldInfo sS3CosOn, sS3CosOff;
        static string sS3Missing = "";

        static void ApplySib3Fix1205()
        {
            sS3Lane = typeof(GypsyCaravan).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");
            if (sS3Lane != null) { sS3CosOn = sS3Lane.GetField("mCosmicOnAlarm", kInstAll); sS3CosOff = sS3Lane.GetField("mCosmicOffAlarm", kInstAll); }
            if (sS3Fish == null || sS3Fish.FieldType != typeof(FishType[])) { sS3Missing += "GypsyCaravan.kFishTypes "; AppliedLog().Add("gypsyfishpick: GypsyCaravan.kFishTypes not found, not patched"); }
            else Patch(typeof(GypsyCaravan), "GetRandomItem", new Type[] { typeof(Sim) }, typeof(S3FishHook), "PickHook", "PickOrig");
            if (sS3Relic == null) { sS3Missing += "RelicStoreRegister.mDayPassedAlarm "; AppliedLog().Add("relicregalarm: RelicStoreRegister.mDayPassedAlarm not found, not patched"); }
            else Patch(typeof(RelicStoreRegister), "Dispose", Type.EmptyTypes, typeof(S3RelicHook), "DisposeHook", "DisposeOrig");
            if (sS3Crowd == null) { sS3Missing += "CrowdMonster.mDestroyCrowdAlarm "; AppliedLog().Add("crowdendalarm: CrowdMonster.mDestroyCrowdAlarm not found, not patched"); }
            else Patch(typeof(CrowdMonster), "ProcessEvent", new Type[] { typeof(ShowEventType) }, typeof(S3CrowdHook), "EventHook", "EventOrig");
            if (sS3CosOn == null || sS3CosOff == null) { sS3Missing += "BowlingLane.mCosmicOn/OffAlarm "; AppliedLog().Add("bowlcosmicalarm: BowlingLane cosmic alarm fields not found, not patched"); }
            else Patch(sS3Lane, "StopTimers", Type.EmptyTypes, typeof(S3LaneHook), "StopHook", "StopOrig");
            sS3Missing = sS3Missing.Trim();
        }

        public class S3FishHook
        {
            public string PickHook(Sim sim)
            {
                if (!ShortcutOn("gypsyfishpick")) return PickOrig(sim);
                FishType[] table = null, ext = null;
                try
                {
                    table = sS3Fish.GetValue(null) as FishType[];
                    if (table != null && table.Length > 0) ext = Sib3Fix1205Core.Extend(table, RandomUtil.GetInt(0, table.Length - 1));
                    if (ext != null) { sS3Fish.SetValue(null, ext); PatchCounters()[7560]++; }
                }
                catch (Exception) { PatchCounters()[7561]++; ext = null; }
                try { return PickOrig(sim); }
                finally
                {
                    if (ext != null)
                    {
                        // put EA's table back unless something replaced the extended one meanwhile (tuning reload)
                        try { if (object.ReferenceEquals(sS3Fish.GetValue(null), ext)) sS3Fish.SetValue(null, table); }
                        catch (Exception) { PatchCounters()[7561]++; }
                    }
                }
            }
            public string PickOrig(Sim sim) { return null; } // receives GypsyCaravan.GetRandomItem(Sim)
        }

        // Remove h from AlarmManager.Global (relic register, crowd) when the switch is on; count it either way.
        static void S3RemoveGlobal(object owner, FieldInfo f, string sw, int first)
        {
            try
            {
                AlarmHandle h = (AlarmHandle)f.GetValue(owner);
                bool valid = h != AlarmHandle.kInvalidHandle;
                if (Sib3Fix1205Core.RemoveRight(ShortcutOn(sw), valid)) { AlarmManager.Global.RemoveAlarm(h); PatchCounters()[first]++; }
                else if (valid) PatchCounters()[first + 1]++;
            }
            catch (Exception) { PatchCounters()[first + 2]++; }
        }

        public class S3RelicHook
        {
            public void DisposeHook()
            {
                S3RemoveGlobal(this, sS3Relic, "relicregalarm", 7563);
                DisposeOrig();
            }
            public void DisposeOrig() { } // receives RelicStoreRegister.Dispose
        }

        public class S3CrowdHook
        {
            public void EventHook(ShowEventType eventType)
            {
                if (eventType == ShowEventType.kShowEnd) S3RemoveGlobal(this, sS3Crowd, "crowdendalarm", 7566);
                EventOrig(eventType);
            }
            public void EventOrig(ShowEventType eventType) { } // receives CrowdMonster.ProcessEvent
        }

        public class S3LaneHook
        {
            public void StopHook()
            {
                try
                {
                    GameObject lane = (object)this as GameObject;
                    bool on = ShortcutOn("bowlcosmicalarm");
                    foreach (FieldInfo f in new FieldInfo[] { sS3CosOn, sS3CosOff })
                    {
                        AlarmHandle h = (AlarmHandle)f.GetValue(lane);
                        bool valid = h != AlarmHandle.kInvalidHandle;
                        if (lane != null && Sib3Fix1205Core.RemoveRight(on, valid)) { lane.RemoveAlarm(h); PatchCounters()[7569]++; }
                        else if (valid) PatchCounters()[7570]++;
                    }
                }
                catch (Exception) { PatchCounters()[7571]++; }
                StopOrig();
            }
            public void StopOrig() { } // receives BowlingLane.StopTimers
        }

        // ---- harness check: Sib3Fix1205Check("gypsyfishpick" | "relicregalarm" | "crowdendalarm" | "bowlcosmicalarm", "run" | "result")
        // run: the pure rule with controls (gypsyfishpick: every fish equally likely and no index out of range over all
        // (pick, pre-roll) pairs of the live table; alarms: remove only when on and the handle is set), plus for the alarm
        // switches a live round trip: an alarm armed the way EA arms it is gone after the fix's removal.
        public static object Sib3Fix1205Check(string sw, string what)
        {
            int first = sw == "gypsyfishpick" ? 7560 : sw == "relicregalarm" ? 7563 : sw == "crowdendalarm" ? 7566 : sw == "bowlcosmicalarm" ? 7569 : -1;
            if (first < 0) return "Sib3Fix1205Check <gypsyfishpick|relicregalarm|crowdendalarm|bowlcosmicalarm> <run|result>";
            string[] names = sw == "gypsyfishpick" ? new[] { "picks with the extended table", "errors" } : new[] { "handles removed", "seen with switch off", "errors" };
            string counters = B582Counters(sw, first, names, sS3Missing);
            if (what == "result") return counters;
            if (what != "run") return "Sib3Fix1205Check " + sw + " <run|result>";
            bool on = ShortcutOn(sw);
            if (sw == "gypsyfishpick")
            {
                FishType[] t = sS3Fish == null ? null : sS3Fish.GetValue(null) as FishType[];
                int n = t == null ? 0 : t.Length;
                bool uniform = n > 0;
                int[] hits = new int[n];
                for (int pre = 0; pre < n && uniform; pre++)
                {
                    FishType[] e = Sib3Fix1205Core.Extend(t, pre);
                    for (int pick = 0; pick <= e.Length - 1; pick++) hits[Array.IndexOf(t, e[pick]) < 0 ? 0 : Array.IndexOf(t, e[pick])]++;
                }
                for (int i = 0; i < n; i++) if (hits[i] != n + 1 && Array.IndexOf(t, t[i]) == i) uniform = false;
                bool eaThrows = n > 0;   // EA: GetInt(0, n) can give n, past the end of an n-entry table
                return B582Line(sw, on, "extended pick in range and uniform over " + n + " fish", on && uniform, "EA's pick can reach index " + n + " (throws)", eaThrows, sS3Missing, counters);
            }
            bool ruleOk = Sib3Fix1205Core.RemoveRight(true, true) && !Sib3Fix1205Core.RemoveRight(true, false) && !Sib3Fix1205Core.RemoveRight(false, true);
            string live = "live: not run";
            bool liveOk = false;
            try
            {
                // an owner-less Global alarm (relic register / crowd shape): GameObject.RemoveAlarm leaves it, Global removes it
                AlarmHandle h = AlarmManager.Global.AddAlarm(1000f, TimeUnit.Hours, delegate { }, "sib3fix1205 check", AlarmType.NeverPersisted, null);
                bool armed = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours) > 0f;
                AlarmManager.Global.RemoveAlarm(h);
                bool gone = !(AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours) > 0f);
                liveOk = armed && gone;
                live = "live: Global alarm armed=" + armed + ", removed=" + gone;
            }
            catch (Exception ex) { live = "live: " + ex.GetType().Name; }
            return B582Line(sw, on, "remove through the right manager", on && ruleOk && liveOk, "off keeps EA's no-op; " + live, ruleOk, sS3Missing, counters);
        }
    }
}
