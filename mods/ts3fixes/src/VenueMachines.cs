using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Karaoke machine, photo booth and DJ booth (docs/8602). Seven switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   karaokepending   [73060-73062] a karaoke machine is free again when no partner for a duet was found
    //   karaokeother     [73063-73065] a karaoke order that never began does not silence the Sim who sings
    //   photoboothlock   [73066-73068] a photo booth nobody uses does not stay locked
    //   photoboothother  [73069-73071] a cancelled order for two does not unlock the booth others are in
    //   djgrooveodds     [73072-73074] "Make it Groove" follows its tuned odds, and locked results do not come up
    //   djlastgenre      [73075-73077] the last genre of the DJ booth plays its full loop
    //   djboothdance     [73078-73080] "You should dance!" works at a DJ booth
    public static partial class Fixes
    {
        const int kVmcPending = 73060, kVmcOther = 73063, kVmcLock = 73066, kVmcDoor = 73069, kVmcOdds = 73072, kVmcGenre = 73075, kVmcDance = 73078;
        const BindingFlags kVmcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). VmcDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool VmcTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void VmcDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool VmcHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sVmcWith = typeof(KaraokeMachine).GetNestedType("SingWith", kVmcAll), sVmcSing = typeof(KaraokeMachine).GetNestedType("Sing", kVmcAll), sVmcAlone = typeof(KaraokeMachine).GetNestedType("SingAlone", kVmcAll);
        static readonly FieldInfo sVmcSong = typeof(KaraokeMachine).GetField("mCurrentSongType", kVmcAll), sVmcSingers = typeof(KaraokeMachine).GetField("mSingers", kVmcAll);
        static readonly Type sVmcWoo = typeof(PhotoBooth).GetNestedType("WooHoo", kVmcAll), sVmcGroove = typeof(DJTurntable).GetNestedType("MakeItGroove", kVmcAll);
        static readonly FieldInfo sVmcNow = typeof(DJTurntable).GetField("mCurrentGenre", kVmcAll), sVmcGenres = typeof(DJTurntable).GetField("mGenres", kVmcAll);
        static readonly FieldInfo[] sVmcChance = new FieldInfo[5];

        static void ApplyVenueMachines()
        {
            if (ShortcutOn("karaokepending") && VmcHave("karaokepending", sVmcWith, "KaraokeMachine+SingWith") && VmcHave("karaokepending", sVmcSong, "KaraokeMachine.mCurrentSongType") && VmcHave("karaokepending", sVmcSingers, "KaraokeMachine.mSingers"))
                Patch(sVmcWith, "Run", Type.EmptyTypes, typeof(VmcWithHook), "RunHook", "RunOrig");
            if (ShortcutOn("karaokeother") && VmcHave("karaokeother", sVmcSing, "KaraokeMachine+Sing") && VmcHave("karaokeother", sVmcAlone, "KaraokeMachine+SingAlone") && VmcHave("karaokeother", sVmcSingers, "KaraokeMachine.mSingers"))
            {
                Patch(sVmcSing, "Cleanup", Type.EmptyTypes, typeof(VmcSingHook), "CleanupHook", "CleanupOrig");
                Patch(sVmcAlone, "Cleanup", Type.EmptyTypes, typeof(VmcAloneHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("photoboothlock"))
                Patch(typeof(PhotoBooth.TakePhoto), "Run", Type.EmptyTypes, typeof(VmcPhotoHook), "RunHook", "RunOrig");
            if (ShortcutOn("photoboothother"))
            {
                Patch(typeof(PhotoBooth.TakePhotoWith), "Cleanup", Type.EmptyTypes, typeof(VmcPairHook), "CleanupHook", "CleanupOrig");
                if (VmcHave("photoboothother", sVmcWoo, "PhotoBooth+WooHoo")) Patch(sVmcWoo, "Cleanup", Type.EmptyTypes, typeof(VmcWooHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("djgrooveodds") && VmcHave("djgrooveodds", sVmcGroove, "DJTurntable+MakeItGroove"))
            {
                string[] n = { "kMakeItGrooveFailChance", "kMakeItGrooveSuccessOneChance", "kMakeItGrooveSuccessTwoChance", "kMakeItGrooveCirticalSuccessOneChance", "kMakeItGrooveCirticalSuccessTwoChance" };
                bool all = true;
                for (int i = 0; i < n.Length; i++) { sVmcChance[i] = sVmcGroove.GetField(n[i], kVmcAll); all &= VmcHave("djgrooveodds", sVmcChance[i], "MakeItGroove." + n[i]); }
                if (all) Patch(sVmcGroove, "DetermineSuccessOrFailure", Type.EmptyTypes, typeof(VmcGrooveHook), "RollHook", "RollOrig");
            }
            if (ShortcutOn("djlastgenre") && VmcHave("djlastgenre", sVmcNow, "DJTurntable.mCurrentGenre") && VmcHave("djlastgenre", sVmcGenres, "DJTurntable.mGenres"))
                Patch(typeof(DJTurntable), "GetAlarmTimer", Type.EmptyTypes, typeof(VmcGenreHook), "TimeHook", "TimeOrig");
            if (ShortcutOn("djboothdance"))
                Patch(typeof(DJTurntable), "PushDanceSoloInteraction", new Type[] { typeof(Sim), typeof(IDanceable), typeof(InteractionPriority) }, typeof(VmcDanceHook), "PushHook", "PushOrig");
            if (ShortcutOn("karaokepending") || ShortcutOn("photoboothlock"))
            {
                World.OnWorldLoadFinishedEventHandler -= VmcWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += VmcWorldLoaded;
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Which result does this roll (0..1) give? The weights one after the other, as the comment of the tuning describes them.
        internal static int VmcPick(float[] weights, float roll)
        {
            float sum = 0f;
            foreach (float w in weights) sum += w;
            float at = roll * sum;
            int last = 0;
            for (int n = 0; n < weights.Length; n++)
            {
                if (weights[n] <= 0f) continue;
                last = n;
                if (at < weights[n]) return n;
                at -= weights[n];
            }
            return last;
        }

        // Does this order leave the shared state alone? It never sang, and somebody else does.
        internal static bool VmcForeign(int singers, bool amongThem) { return singers > 0 && !amongThem; }

        // ---- after a load --------------------------------------------------------------------------------------------------

        static void VmcWorldLoaded(object sender, EventArgs e)
        {
            // saved actions go on after a load; a machine that is still held by nobody some minutes later is stuck
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, VmcLoadPass, "Ts3Fixes.venuemachines", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVmcLock + 2]++; }
        }

        static bool VmcWanted(GameObject o)
        {
            if (o.InUse) return true;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null)
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == o) return true;
            return false;
        }

        // Once per load (also from the forced repro).
        public static void VmcLoadPass()
        {
            try
            {
                foreach (KaraokeMachine k in Sims3.Gameplay.Queries.GetObjects<KaraokeMachine>())
                {
                    if (Convert.ToInt32(sVmcSong.GetValue(k)) != kVmcSongPending || VmcWanted(k) || !VmcTry("karaokepending", kVmcPending)) continue;
                    VmcFree(k);
                }
                foreach (PhotoBooth b in Sims3.Gameplay.Queries.GetObjects<PhotoBooth>())
                {
                    if (!b.LockDoor || VmcWanted(b) || !VmcTry("photoboothlock", kVmcLock)) continue;
                    b.LockDoor = false;
                    VmcDone(!b.LockDoor, kVmcLock);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVmcLock + 2]++; }
        }

        // ---- karaokepending ------------------------------------------------------------------------------------------------

        const int kVmcSongPending = 3;  // KaraokeMachine.SongType.Pending (internal)

        static void VmcFree(KaraokeMachine k)
        {
            sVmcSong.SetValue(k, Enum.ToObject(sVmcSong.FieldType, 0));
            VmcDone(Convert.ToInt32(sVmcSong.GetValue(k)) == 0, kVmcPending);
        }

        public class VmcWithHook
        {
            public bool RunHook()
            {
                KaraokeMachine k = ((InteractionInstance)(object)this).Target as KaraokeMachine;
                bool mine = k != null && Convert.ToInt32(sVmcSong.GetValue(k)) != kVmcSongPending;
                bool r = RunOrig();
                try
                {
                    // EA marks the machine first and looks for the partner then; without one the mark stays
                    if (!r && mine && Convert.ToInt32(sVmcSong.GetValue(k)) == kVmcSongPending && VmcTry("karaokepending", kVmcPending)) VmcFree(k);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmcPending + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- karaokeother --------------------------------------------------------------------------------------------------

        delegate void VmcVoidFn();

        // Returns true when only the base class has cleaned up.
        static bool VmcSkip(object me, Type hooked)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                List<Sim> singers = i.Target is KaraokeMachine ? (List<Sim>)sVmcSingers.GetValue(i.Target) : null;
                if (singers == null || i.StandardEntryCalled || !VmcForeign(singers.Count, singers.Contains(i.InstanceActor)) || !VmcTry("karaokeother", kVmcOther)) return false;
                ((VmcVoidFn)Bind(typeof(VmcVoidFn), me, hooked.BaseType.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null)))();
                VmcDone(true, kVmcOther);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVmcOther + 2]++; }
            return false;
        }

        public class VmcSingHook
        {
            public void CleanupHook() { if (!VmcSkip(this, sVmcSing)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class VmcAloneHook
        {
            public void CleanupHook() { if (!VmcSkip(this, sVmcAlone)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        // ---- photoboothlock ------------------------------------------------------------------------------------------------

        public class VmcPhotoHook
        {
            public bool RunHook()
            {
                PhotoBooth b = ((InteractionInstance)(object)this).Target as PhotoBooth;
                bool was = b == null || b.LockDoor, done = false;
                try
                {
                    bool r = RunOrig();
                    done = true;
                    return r;
                }
                finally
                {
                    // cut off by a reset: the door this Sim locked before the walk stays locked
                    if (!done && !was && b.LockDoor && VmcTry("photoboothlock", kVmcLock)) { b.LockDoor = false; VmcDone(!b.LockDoor, kVmcLock); }
                }
            }
            public bool RunOrig() { return false; }
        }

        // ---- photoboothother -----------------------------------------------------------------------------------------------

        // Is somebody at work in this booth who has nothing to do with this order?
        static bool VmcInside(InteractionInstance me)
        {
            GameObject b = me.Target as GameObject;
            if (b == null || me.StandardEntryCalled) return false;
            foreach (Sim s in b.ActorsUsingMe)
            {
                InteractionInstance i = s != null && s != me.InstanceActor && !s.HasBeenDestroyed ? s.CurrentInteraction : null;
                if (i != null && i.Target == b && i != me.LinkedInteractionInstance && i.StandardEntryCalled && !i.StandardExitCalled) return true;
            }
            return false;
        }

        static bool VmcKeep(object me)
        {
            try { PhotoBooth b = ((InteractionInstance)me).Target as PhotoBooth; return b != null && b.LockDoor && VmcInside((InteractionInstance)me) && VmcTry("photoboothother", kVmcDoor); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVmcDoor + 2]++; }
            return false;
        }

        static void VmcRelock(object me)
        {
            PhotoBooth b = (PhotoBooth)((InteractionInstance)me).Target;
            b.LockDoor = true;
            VmcDone(b.LockDoor, kVmcDoor);
        }

        public class VmcPairHook
        {
            public void CleanupHook() { bool keep = VmcKeep(this); CleanupOrig(); if (keep) VmcRelock(this); }
            public void CleanupOrig() { }
        }
        public class VmcWooHook
        {
            public void CleanupHook() { bool keep = VmcKeep(this); CleanupOrig(); if (keep) VmcRelock(this); }
            public void CleanupOrig() { }
        }

        // ---- djgrooveodds --------------------------------------------------------------------------------------------------

        public class VmcGrooveHook
        {
            // The result is a private enum of EA's with the same numbers: failed, success one and two, critical one and two.
            public int RollHook()
            {
                try
                {
                    int level = ((InteractionInstance)(object)this).InstanceActor.SkillManager.GetSkillLevel(SkillNames.DJTurntable);
                    float[] w = new float[5];
                    bool known = level >= 0;
                    for (int n = 0; n < 5 && known; n++) { float[] c = (float[])sVmcChance[n].GetValue(null); known = c != null && level < c.Length; if (known) w[n] = c[level]; }
                    // EA compares the roll with each weight alone, so nearly all of it falls through to the best result
                    if (known && w[0] + w[1] + w[2] + w[3] + w[4] > 0f && VmcTry("djgrooveodds", kVmcOdds)) { int r = VmcPick(w, RandomUtil.GetFloat(0f, 1f)); VmcDone(w[r] > 0f, kVmcOdds); return r; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmcOdds + 2]++; }
                return RollOrig();
            }
            public int RollOrig() { return 0; }
        }

        // ---- djlastgenre ---------------------------------------------------------------------------------------------------

        public class VmcGenreHook
        {
            public float TimeHook()
            {
                float r = TimeOrig();
                try
                {
                    DJTurntable t = (DJTurntable)(object)this;
                    int now = (int)sVmcNow.GetValue(t), count = ((System.Collections.ICollection)sVmcGenres.GetValue(t)).Count;
                    if (now < 0 || now != count - 1 || now >= t.GenreTimers.Length || t.GenreTimers[now] == r || !VmcTry("djlastgenre", kVmcGenre)) return r;
                    VmcDone(true, kVmcGenre);
                    return t.GenreTimers[now];
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmcGenre + 2]++; }
                return r;
            }
            public float TimeOrig() { return 0f; }
        }

        // ---- djboothdance --------------------------------------------------------------------------------------------------

        public class VmcDanceHook
        {
            public void PushHook(Sim actor, IDanceable djturntable, InteractionPriority priority)
            {
                try
                {
                    DJTurntable t = djturntable as DJTurntable;  // EA asks for a dance floor here, which a booth is not
                    if (t != null && VmcTry("djboothdance", kVmcDance))
                    {
                        InteractionInstance i = DJTurntable.DanceSolo.Singleton.CreateInstance(t, actor, priority, false, true);
                        VmcDone(i != null && actor.InteractionQueue.Add(i), kVmcDance);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVmcDance + 2]++; }
                PushOrig(actor, djturntable, priority);
            }
            public void PushOrig(Sim actor, IDanceable djturntable, InteractionPriority priority) { }
        }
    }
}
