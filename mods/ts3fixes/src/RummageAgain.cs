using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Rummaging, homework help and instruments (docs/12286). ON by default, futurerummagecancel off. No shipped tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   recyclerummagereset [116193-116195] an outdoor recycling bin can be rummaged again the next day, as the trash can
    //   futurerummagecancel [116196-116198] a rummage in a future trash pile that is broken off finds nothing (off: EA's junk pile does the same)
    //   homeworkhelp        [116199-116201] (its second part, docs/565) a waiting homework order that is taken away leaves the running one alone
    //   playlistkeep        [116202-116204] a failed walk to an instrument takes only this Sim off its list of users
    //   nanitejarleak       [116205-116207] the emptied nanite terrarium is destroyed after use
    public static partial class Fixes
    {
        const int kRmgBin = 116193, kRmgPile = 116196, kRmgHelp = 116199, kRmgPlay = 116202, kRmgJar = 116205;
        const BindingFlags kRmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RmgDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RmgTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RmgDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RmgHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly FieldInfo sRmgChance = typeof(FutureTrashPile).GetField("kChanceOfObject", kRmgAll);
        static readonly Type sRmgNanites = typeof(FutureTrashPile).GetNestedType("CleanWithNanites", kRmgAll);
        static readonly Type sRmgCopy = typeof(Homework).GetNestedType("CopyHomework", kRmgAll);
        static AlarmHandle sRmgAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sRmgOwner;
        static int sRmgEaChance;
        static bool sRmgZeroed;

        static void ApplyRummageAgain()
        {
            if (ShortcutOn("recyclerummagereset"))
            {
                World.OnWorldLoadFinishedEventHandler -= RmgWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += RmgWorldLoaded;
                World.OnWorldQuitEventHandler -= RmgWorldQuit;
                World.OnWorldQuitEventHandler += RmgWorldQuit;
            }
            if (ShortcutOn("futurerummagecancel") && RmgHave("futurerummagecancel", sRmgChance, "FutureTrashPile.kChanceOfObject"))
                Patch(typeof(InteractionInstance), "EndCommodityUpdates", new Type[] { typeof(bool) }, typeof(RmgEndHook), "EndHook", "EndOrig");
            if (ShortcutOn("homeworkhelp"))
                Patch(typeof(Homework), "CommonCleanup", new Type[] { typeof(Sim), typeof(Homework) }, typeof(RmgHelpHook), "CleanHook", "CleanOrig");
            if (ShortcutOn("playlistkeep"))
                Patch(typeof(GameObject), "ClearUseList", Type.EmptyTypes, typeof(RmgListHook), "ClearHook", "ClearOrig");
            if (ShortcutOn("nanitejarleak") && RmgHave("nanitejarleak", sRmgNanites, "FutureTrashPile.CleanWithNanites"))
                Patch(sRmgNanites, "Run", Type.EmptyTypes, typeof(RmgJarHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The mark of a bin that EA's own daily reset does not reach.
        internal static bool RmgStale(bool marked, bool trashCan) { return marked && !trashCan; }

        // Does the roll for a find follow a rummage that was broken off?
        internal static bool RmgNoFind(bool running, bool played, bool finished) { return running && played && !finished; }

        // Is another homework order of this Sim at work? The running one is still on his list when a waiting one is cleaned up;
        // when it is cleaned up itself, it has left the list already.
        internal static bool RmgBusy(bool runsOnThis, bool onList) { return runsOnThis && onList; }

        internal static bool RmgOnlyHim(bool instrument, bool hisWalk, int users) { return instrument && hisWalk && users > 1; }

        internal static bool RmgSpent(bool cleaned, bool inPocket, bool inWorld, bool gone) { return cleaned && !inPocket && !inWorld && !gone; }

        // ---- recyclerummagereset ---------------------------------------------------------------------------------------------
        // EA's trash can takes its mark off with an alarm of its own at 0:00 every day; the bin has none. Same hour and days here, one
        // alarm for all bins. It is not written into the save.

        static void RmgWorldLoaded(object sender, EventArgs e)
        {
            if (AlarmManager.Global == null || sRmgAlarm != AlarmHandle.kInvalidHandle && sRmgOwner == AlarmManager.Global) return;
            sRmgOwner = AlarmManager.Global;
            sRmgAlarm = AlarmManager.Global.AddAlarmDay(0f, DaysOfTheWeek.All, RmgMidnight, "Ts3Fixes.RecycleRummage", AlarmType.NeverPersisted, null);
        }

        // Taken off by its own manager: the next world has other alarms, one of them maybe under the same number.
        static void RmgWorldQuit(object sender, EventArgs e)
        {
            if (sRmgAlarm != AlarmHandle.kInvalidHandle && sRmgOwner != null) sRmgOwner.RemoveAlarm(sRmgAlarm);
            sRmgAlarm = AlarmHandle.kInvalidHandle;
            sRmgOwner = null;
        }

        static void RmgMidnight()
        {
            foreach (IOutdoorAcceptsGarbage b in Sims3.Gameplay.Queries.GetObjects<IOutdoorAcceptsGarbage>())
                try
                {
                    if (b == null || b.HasBeenDestroyed || !RmgStale(b.HasBeenRummagedByPlayer, b is TrashcanOutside) || !RmgTry("recyclerummagereset", kRmgBin)) continue;
                    b.HasBeenRummagedByPlayer = false;
                    RmgDone(!b.HasBeenRummagedByPlayer, kRmgBin);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmgBin + 2]++; }
        }

        // ---- futurerummagecancel ---------------------------------------------------------------------------------------------
        // EA ends the need gains of the rummage, telling whether it was finished, and rolls for a find in the next lines. Nothing yields in
        // between, so the chance is set here for just this roll: 0 after a rummage that was broken off, EA's number otherwise.
        // Only this roll reads the number.

        public class RmgEndHook
        {
            public void EndHook(bool succeeded)
            {
                EndOrig(succeeded);
                FutureTrashPile.Rummage r = (object)this as FutureTrashPile.Rummage;
                if (r != null) RmgSetChance(r, succeeded);
            }
            public void EndOrig(bool succeeded) { }
        }

        static void RmgSetChance(FutureTrashPile.Rummage r, bool finished)
        {
            try
            {
                Sim a = r.Actor;
                // EA's clean-up comes through here a second time, without a roll: the order is no longer running then
                bool running = a != null && a.InteractionQueue != null && a.InteractionQueue.RunningInteraction == r;
                if (!running) return;
                bool none = RmgNoFind(running, a.IsSelectable, finished) && RmgTry("futurerummagecancel", kRmgPile);
                int now = (int)sRmgChance.GetValue(null);
                if (!sRmgZeroed || now != 0) sRmgEaChance = now;
                sRmgChance.SetValue(null, none ? 0 : sRmgEaChance);
                sRmgZeroed = none;
                if (none) RmgDone((int)sRmgChance.GetValue(null) == 0, kRmgPile);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRmgPile + 2]++; }
        }

        // ---- homeworkhelp, second part ---------------------------------------------------------------------------------------
        // Every homework order runs this at its clean-up, also one that has never started: homework off his use list and back into the
        // pocket, place holders gone. While another order of the same Sim works on this homework, they belong to that one.

        public class RmgHelpHook
        {
            public void CleanHook(Sim actor, Homework homework)
            {
                try
                {
                    InteractionQueue q = homework == null || actor == null ? null : actor.InteractionQueue;
                    InteractionInstance now = q == null ? null : q.RunningInteraction;
                    if (now != null && RmgBusy(RmgWorksOn(now, actor, homework), q.HasInteraction(now)) && RmgTry("homeworkhelp", kRmgHelp))
                    {
                        RmgDone(true, kRmgHelp);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmgHelp + 2]++; }
                CleanOrig(actor, homework);
            }
            public void CleanOrig(Sim actor, Homework homework) { }
        }

        // The order's own homework, or the Sim's own while he copies from another's (EA writes in both).
        static bool RmgWorksOn(InteractionInstance now, Sim actor, Homework homework)
        {
            if (now.InteractionObjectPair == null) return false;
            return (object)now.Target == (object)homework || now.GetType() == sRmgCopy && homework.IsSimsHomework(actor);
        }

        // ---- playlistkeep ----------------------------------------------------------------------------------------------------
        // For an instrument EA calls this at one place only: the walk of an order to play has failed. It runs in the task of the Sim who walked.
        // Only users who are at an order to play or at this instrument stay; everyone else goes as in EA's code, so nobody is left over.

        public class RmgListHook
        {
            public void ClearHook()
            {
                BandInstrument m = (object)this as BandInstrument;
                if (m == null || !RmgOffList(m)) ClearOrig();
            }
            public void ClearOrig() { }
        }

        static bool RmgOffList(BandInstrument m)
        {
            try
            {
                Sim a = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                bool his = a != null && a.InteractionQueue != null && a.InteractionQueue.RunningInteraction is MusicalInstrument.IPlayInstrumentInteraction && (object)a.InteractionQueue.RunningInteraction.Target == (object)m;
                List<Sim> stay = new List<Sim>();
                foreach (Sim s in m.ActorsUsingMe) if (s != a && !stay.Contains(s) && RmgPlays(s, m)) stay.Add(s);
                if (!RmgOnlyHim(true, his, stay.Count + 1) || !RmgTry("playlistkeep", kRmgPlay)) return false;
                m.ActorsUsingMe.RemoveAll(delegate(Sim s) { return !stay.Contains(s); });
                RmgDone(!m.IsActorUsingMe(a) && m.ActorsUsingMe.Count >= stay.Count, kRmgPlay);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRmgPlay + 2]++; }
            return false;
        }

        static bool RmgPlays(Sim s, BandInstrument m)
        {
            InteractionInstance now = s == null || s.HasBeenDestroyed || s.InteractionQueue == null ? null : s.InteractionQueue.RunningInteraction;
            return now != null && now.InteractionObjectPair != null && (now is MusicalInstrument.IPlayInstrumentInteraction || (object)now.Target == (object)m);
        }

        // ---- nanitejarleak ---------------------------------------------------------------------------------------------------
        // EA takes the terrarium out of the pocket and forgets it: it stays in the game, and in the save, in no place at all.

        public class RmgJarHook
        {
            public bool RunHook()
            {
                NaniteTerrarium jar = null;
                try { jar = ((InteractionInstance)(object)this).GetSelectedObject() as NaniteTerrarium; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmgJar + 2]++; }
                bool r = RunOrig();
                try
                {
                    if (jar != null && RmgSpent(r, jar.InInventory, jar.InWorld, jar.HasBeenDestroyed) && RmgTry("nanitejarleak", kRmgJar))
                    {
                        jar.Destroy();
                        RmgDone(true, kRmgJar);  // the engine marks it as gone only later, so HasBeenDestroyed still says no here
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRmgJar + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
