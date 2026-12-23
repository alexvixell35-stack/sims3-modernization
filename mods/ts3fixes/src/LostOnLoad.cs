using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Things a player loses by saving, quitting and loading, because EA's alarm behind them is not saved (docs/12229). All ON (EA bug fix):
    //   storebuffload     [114500-114502] Store moodlets work again after a load; the SpellBook curse too, and for several Sims at a time
    //   resortweddingload [114503-114505] today's resort wedding is planned again after a load, as long as its hour has not come
    //   spawnerwaitload   [114506-114508] a collectable spawner goes on with the wait it had
    public static partial class Fixes
    {
        const int kLolBuff = 114500, kLolWed = 114503, kLolSpawn = 114506;
        const BindingFlags kLolAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LolDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LolTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LolDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LolHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // EA's own setup, StartRepeatingAlarm(true), of these moodlets is called in OnAddition only.
        static readonly string[] kLolBuffs = { "BuffInstanceAdrenaline", "BuffInstanceFrisky", "BuffInstanceComedy", "BuffInstanceDrama", "BuffInstanceBiggestFan", "BuffInstanceSportsStarWorkout",
            "BuffInstanceInnerPeace", "BuffInstanceLooseAndLimberStore", "BuffInstanceCurioslyCompulsive" };
        static readonly Type sLolCurse = B13StoreType("Sims3.Store.Objects.SpellBook+CursedBuffStore");  // null without the Store classes: nothing to do
        static readonly FieldInfo sLolWedAlarm = typeof(ResortManager).GetField("mWeddingArchAlarm", kLolAll);
        static readonly FieldInfo sLolSpawnAlarm = typeof(ObjectSpawner).GetField("mSpawnNewObjectAlarm", kLolAll);
        static readonly FieldInfo sLolDeleteAlarm = typeof(ObjectSpawner).GetField("mDeleteUntakenObjectAlarm", kLolAll);
        static readonly FieldInfo sLolIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kLolAll);
        static readonly FieldInfo sLolTimers = typeof(AlarmManager).GetField("mTimers", kLolAll);

        static void ApplyLostOnLoad()
        {
            // Not behind the switches: the pass asks for them at each load.
            World.OnWorldLoadFinishedEventHandler -= LolLoaded;
            World.OnWorldLoadFinishedEventHandler += LolLoaded;
            if (ShortcutOn("storebuffload") && sLolCurse != null)
            {
                Patch(sLolCurse, "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(LolCurseHook), "AddHook", "AddOrig");
                Patch(sLolCurse, "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(LolCurseHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("resortweddingload") && LolHave("resortweddingload", sLolWedAlarm, "ResortManager.mWeddingArchAlarm"))
                Patch(typeof(ResortManager), "SetNPCWedding", Type.EmptyTypes, typeof(LolWeddingHook), "SetHook", "SetOrig");
            if (ShortcutOn("spawnerwaitload") && LolHave("spawnerwaitload", sLolSpawnAlarm, "ObjectSpawner.mSpawnNewObjectAlarm") && LolHave("spawnerwaitload", sLolDeleteAlarm, "ObjectSpawner.mDeleteUntakenObjectAlarm")
                && LolHave("spawnerwaitload", sLolIndex, "AlarmManager.mGameObjectIndex") && LolHave("spawnerwaitload", sLolTimers, "AlarmManager.mTimers"))
                Patch(typeof(ObjectSpawner), "UpdateSpawnAlarm", Type.EmptyTypes, typeof(LolSpawnHook), "UpdateHook", "UpdateOrig");
        }

        static void LolLoaded(object sender, EventArgs e) { LostOnLoadPass(); }

        // After a load, and for the forced repros.
        public static void LostOnLoadPass()
        {
            LolBuffPass();
            LolWeddingPass();
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The hour of a day's wedding: the same before and after a load without being saved, and evenly spread over EA's hours.
        internal static int LolHour(ulong lot, int day, int earliest, int latest)
        {
            if (latest <= earliest) return earliest;
            uint h = (uint)(lot ^ (lot >> 32)) * 2654435761u + (uint)day * 2246822519u;
            h ^= h >> 15; h *= 3266489917u; h ^= h >> 13; h *= 668265263u; h ^= h >> 16;
            return earliest + (int)(h % (uint)(latest - earliest + 1));
        }

        // For the check: in a year of days every hour of EA's range comes up, and no other.
        internal static bool LolHoursOk()
        {
            int seen = 0;
            for (int d = 0; d < 365; d++)
            {
                int h = LolHour(0x0123456789abcdefUL, d, 9, 20);
                if (h < 9 || h > 20) return false;
                seen |= 1 << h;
            }
            return seen == 0x1FFE00;
        }

        // The day's planning has been and the wedding has not.
        internal static bool LolAhead(float now, float planned, int hour) { return now >= planned && now < hour; }

        // A wait is taken over only when it is a real rest of EA's longest one.
        internal static bool LolKeeps(float left, float longest) { return left > 0f && left < longest; }

        // ---- storebuffload -----------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, AlarmHandle> sLolCurses = new Dictionary<ulong, AlarmHandle>();  // the running curse of each Sim
        static AlarmManager sLolCursesOf;  // the loaded game they belong to

        // Alarm numbers start again from the saved count: one from the game played before can be a different alarm of this one.
        static Dictionary<ulong, AlarmHandle> LolCurses()
        {
            if (sLolCursesOf != AlarmManager.Global) { sLolCurses.Clear(); sLolCursesOf = AlarmManager.Global; }
            return sLolCurses;
        }

        // The handle is saved but the alarm is not. SetAlarmType says whether there is one.
        static bool LolRuns(AlarmHandle h) { return AlarmManager.Global.SetAlarmType(h, AlarmType.NeverPersisted); }

        static void LolBuffPass()
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                    foreach (BuffInstance b in new List<BuffInstance>(s.BuffManager.List))
                    {
                        try { LolBuff(s, b); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kLolBuff + 2]++; }
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLolBuff + 2]++; }
        }

        static void LolBuff(Sim s, BuffInstance b)
        {
            if (b == null) return;
            if (sLolCurse != null && b.mBuff != null && b.mBuff.GetType() == sLolCurse)
            {
                if (!LolCursed(s) && !LolRuns((AlarmHandle)LolCurseField("mUnleashAlarm").GetValue(b.mBuff)) && LolTry("storebuffload", kLolBuff)) LolDone(LolCurse(s, b.mBuff), kLolBuff);
                return;
            }
            Type t = b.GetType();
            if (t.Namespace != "Sims3.Store.Objects" || Array.IndexOf(kLolBuffs, t.Name) < 0) return;
            FieldInfo alarm = t.GetField("mRepeatingAlarm", kLolAll) ?? t.GetField("mPotionRepeatingAlarm", kLolAll);
            if (LolRuns((AlarmHandle)alarm.GetValue(b)) || !LolTry("storebuffload", kLolBuff)) return;
            FieldInfo who = t.GetField("mAffectedSim", kLolAll);
            if (who != null) who.SetValue(b, s);
            alarm.SetValue(b, AlarmHandle.kInvalidHandle);
            if (t.Name == "BuffInstanceBiggestFan")
            {
                // EA's setup also shows the message "... is a fan of itself" again, so only its alarm is made here.
                float every = Convert.ToSingle(LolStatic(t, "kBiggestFanRepeatTime").GetValue(null));
                alarm.SetValue(b, s.AddAlarmRepeating(0f, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), b, t.GetMethod("PotionCallback", kLolAll)), every, TimeUnit.Minutes, "Enchantment Alarm", AlarmType.NeverPersisted));
            }
            else ((LolStart)Bind(typeof(LolStart), b, t.GetMethod("StartRepeatingAlarm", kLolAll)))(true);
            LolDone(LolRuns((AlarmHandle)alarm.GetValue(b)), kLolBuff);
        }

        delegate void LolStart(bool start);

        // A tuning value of the class or of one it lies in.
        static FieldInfo LolStatic(Type t, string name)
        {
            for (; t != null; t = t.DeclaringType) { FieldInfo f = t.GetField(name, kLolAll); if (f != null) return f; }
            return null;
        }

        static FieldInfo LolCurseField(string name) { return sLolCurse.GetField(name, kLolAll); }

        static bool LolCursed(Sim s)
        {
            AlarmHandle h;
            return LolCurses().TryGetValue(s.SimDescription.SimDescriptionId, out h) && LolRuns(h);
        }

        // EA keeps the alarm and the Sim in the moodlet's one definition, so only one Sim can be cursed. Here each Sim has an alarm.
        static bool LolCurse(Sim s, Buff buff)
        {
            LolRing r = new LolRing();
            r.Who = s;
            r.Buff = buff;
            int every = (int)LolStatic(sLolCurse, "kEnchantSpellTimeInbetween").GetValue(null);
            LolCurses()[s.SimDescription.SimDescriptionId] = s.AddAlarmRepeating(0f, TimeUnit.Minutes, r.Ring, every, TimeUnit.Minutes, "Enchantment Alarm", AlarmType.NeverPersisted);
            return LolCursed(s);
        }

        class LolRing
        {
            public Sim Who;
            public Buff Buff;
            // EA's callback, for this Sim
            public void Ring()
            {
                try
                {
                    LolCurseField("mCurseSim").SetValue(Buff, Who);
                    ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), Buff, sLolCurse.GetMethod("UnleashedCallback", kLolAll)))();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolBuff + 2]++; }
            }
        }

        public class LolCurseHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                try
                {
                    Buff b = (Buff)(object)this;
                    if (ShortcutOn("storebuffload"))
                    {
                        if (!LolCursed(bm.Actor)) LolDone(LolCurse(bm.Actor, b), kLolBuff);
                        return;
                    }
                    if (LolRuns((AlarmHandle)LolCurseField("mUnleashAlarm").GetValue(b)) && LolCurseField("mCurseSim").GetValue(b) != bm.Actor) PatchCounters()[kLolBuff]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolBuff + 2]++; }
                AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }

            public void RemoveHook(BuffManager bm, BuffInstance bi)
            {
                try
                {
                    ulong id = bm.Actor.SimDescription.SimDescriptionId;
                    AlarmHandle h;
                    if (LolCurses().TryGetValue(id, out h))
                    {
                        LolCurses().Remove(id);
                        bm.Actor.RemoveAlarm(h);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolBuff + 2]++; }
                RemoveOrig(bm, bi);
            }
            public void RemoveOrig(BuffManager bm, BuffInstance bi) { }
        }

        // ---- resortweddingload -------------------------------------------------------------------------------------------

        static int LolWedHour(ResortManager r)
        {
            Type t = typeof(ResortManager);
            return LolHour(((Lot)t.GetField("mOwnerLot", kLolAll).GetValue(r)).LotId, SimClock.ElapsedCalendarDays(), (int)LolStatic(t, "kNPCWeddingEarliestHourOfDay").GetValue(null), (int)LolStatic(t, "kNPCWeddingLatestHourOfDay").GetValue(null));
        }

        static AlarmHandle LolWedHandle(ResortManager r) { return (AlarmHandle)sLolWedAlarm.GetValue(r); }

        static void LolWeddingPass()
        {
            if (sLolWedAlarm == null) return;
            try
            {
                Type t = typeof(ResortManager);
                float planned = (float)LolStatic(t, "kUpkeepTime").GetValue(null);
                foreach (Lot lot in LotManager.AllLots)
                {
                    ResortManager r = lot == null ? null : lot.ResortManager;
                    if (r == null || LolWedHandle(r) != AlarmHandle.kInvalidHandle) continue;
                    if ((bool)t.GetField("mClosed", kLolAll).GetValue(r) || (bool)t.GetField("mBankruptcy", kLolAll).GetValue(r) || lot.GetObjects<IWeddingArch>().Length == 0) continue;
                    if (!LolAhead(SimClock.HoursPassedOfDay, planned, LolWedHour(r)) || !LolTry("resortweddingload", kLolWed)) continue;
                    ((LolPlan)Bind(typeof(LolPlan), r, t.GetMethod("WeddingArchUpdate", kLolAll)))();  // EA's daily planning, with its chance
                    if (LolWedHandle(r) != AlarmHandle.kInvalidHandle) PatchCounters()[kLolWed + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLolWed + 2]++; }
        }

        delegate void LolPlan();

        public class LolWeddingHook
        {
            public void SetHook()
            {
                ResortManager r = (ResortManager)(object)this;
                AlarmHandle before = LolWedHandle(r);
                SetOrig();
                if (!ShortcutOn("resortweddingload")) return;
                try
                {
                    AlarmHandle now = LolWedHandle(r);
                    float wait = LolWedHour(r) - SimClock.HoursPassedOfDay;
                    if (now != before && wait > 0f) AlarmManager.Global.SetNewAlarmTime(now, wait, TimeUnit.Hours);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolWed + 2]++; }
            }
            public void SetOrig() { }
        }

        // ---- spawnerwaitload ---------------------------------------------------------------------------------------------

        // Alarms of this spawner that its two handles don't know: they came with the save. Returns the hours left (0: none).
        static float LolLeft(ObjectSpawner sp, AlarmManager am, bool take, out bool spawn)
        {
            float left = 0f;
            spawn = false;
            List<AlarmHandle> mine;
            if (!((Dictionary<IAlarmOwner, List<AlarmHandle>>)sLolIndex.GetValue(am)).TryGetValue(sp, out mine)) return left;
            IDictionary timers = (IDictionary)sLolTimers.GetValue(am);
            AlarmHandle own = (AlarmHandle)sLolSpawnAlarm.GetValue(sp), ownDelete = (AlarmHandle)sLolDeleteAlarm.GetValue(sp);
            foreach (AlarmHandle h in mine.ToArray())
            {
                if (h == own || h == ownDelete || !timers.Contains(h)) continue;
                IList list = (IList)timers[h];
                if (list.Count == 0) continue;
                AlarmTimerCallback cb = (AlarmTimerCallback)LolCallBack(list[0]);
                string name = cb == null ? "" : cb.Method.Name;
                if (name != "TriggerSpawn" && name != "DeleteOldestUntakenObject") continue;
                float l = am.GetTimeLeft(h, TimeUnit.Hours);
                if (l > 0f && (left <= 0f || l < left)) { left = l; spawn = name == "TriggerSpawn"; }
                if (take) am.RemoveAlarm(h);
            }
            return left;
        }

        static object LolCallBack(object timer) { return timer.GetType().GetField("CallBack", kLolAll).GetValue(timer); }

        public class LolSpawnHook
        {
            public void UpdateHook()
            {
                ObjectSpawner sp = (ObjectSpawner)(object)this;
                AlarmManager am = null;
                bool on = ShortcutOn("spawnerwaitload"), spawn = false;
                float left = 0f;
                try
                {
                    am = sp.LotCurrent == null ? null : sp.LotCurrent.AlarmManager;
                    if (am != null) left = LolLeft(sp, am, on, out spawn);
                    // A trip moves the clock: the rest of a wait says nothing then, and overdue ones would all come at once.
                    if (left > 0f && (GameStates.IsTravelling || !LolTry("spawnerwaitload", kLolSpawn))) left = 0f;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolSpawn + 2]++; }
                UpdateOrig();
                if (!on || am == null) return;
                try
                {
                    AlarmHandle h = (AlarmHandle)(spawn ? sLolSpawnAlarm : sLolDeleteAlarm).GetValue(sp);
                    am.SetAlarmType((AlarmHandle)sLolSpawnAlarm.GetValue(sp), AlarmType.AlwaysPersisted);
                    am.SetAlarmType((AlarmHandle)sLolDeleteAlarm.GetValue(sp), AlarmType.AlwaysPersisted);
                    ObjectSpawner.ObjectSpawnerTuning t = sp.TuningObjectSpawner;
                    if (h == AlarmHandle.kInvalidHandle || t == null || !LolKeeps(left, spawn ? Math.Max(t.SpawnFrequency[0], t.SpawnFrequency[1]) : t.DeleteUntakenObjectFrequency)) return;
                    am.SetNewAlarmTime(h, left, TimeUnit.Hours);
                    LolDone(Math.Abs(am.GetTimeLeft(h, TimeUnit.Hours) - left) < 0.1f, kLolSpawn);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLolSpawn + 2]++; }
            }
            public void UpdateOrig() { }
        }
    }
}
