using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // What a load loses (docs/12676), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // On a load Sound.PersistPostLoad starts every saved Sound again by its flags only, without its "the sound is over" call, and the number of a sound
    //   that is over is never cleared. Alarms of the kind NeverPersisted are gone. VisualEffect.PersistPostLoad brings no colour back.
    // songend: that call is the only end of a performed composition and of a serenade, and it brings the next practice piece.
    // jukeboxload: that call orders the next song of a jukebox. Turning it off or skipping waits for that call, too.
    // gnomemusic: the alarm that stops the singing gnome's endless sound is gone.
    // washersound: a plain sound number is saved. It is not 0, so the machine thinks that it sounds.
    // bubblecolor: BubbleColumn.OnStartup makes new bubbles without the colour; DoReset does it right.
    // Only these objects are touched, not Sound.PersistPostLoad itself: whether the saved call comes back was not measured, and a call for every sound would reach
    //   owners that do not expect it. The calls are made new here, for what really goes on.
    public static partial class Fixes
    {
        const int kLsSong = 121910, kLsJuke = 121920, kLsGnome = 121930, kLsWash = 121940, kLsBubble = 121950;
        const BindingFlags kLsOwn = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sLsNumber = typeof(Sound).GetField("mHandle", kInstAll), sLsFlags = typeof(Sound).GetField("mStartFlags", kInstAll), sLsProps = typeof(Sound).GetField("mProperties", kInstAll);
        static readonly FieldInfo sLsJukeSong = typeof(Jukebox).GetField("mJukeBoxSongHandle", kInstAll), sLsJukeOn = typeof(Jukebox).GetField("mIsTurnedOn", kInstAll);
        static readonly MethodInfo sLsJukeOver = typeof(Jukebox).GetMethod("JukeboxSongComplete", kInstAll);
        static readonly FieldInfo sLsGnomeSong = typeof(MagicGnomeElvis).GetField("mElvisMusicHandle", kInstAll), sLsGnomeTime = typeof(MagicGnomeElvis).GetField("kMusicPlaysFor", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sLsWashSound = typeof(WashingMachine).GetField("mSoundId", kInstAll), sLsWashState = typeof(WashingMachine).GetField("mWashState", kInstAll);
        static readonly MethodInfo sLsWashName = typeof(WashingMachine).GetMethod("get_SoundSuffix", kInstAll);
        static readonly FieldInfo sLsBubbles = typeof(BubbleColumn).GetField("mBubbles", kInstAll);
        static readonly List<Sound> sLsGnomeSongs = new List<Sound>();

        static bool LsHave(string sw, bool all)
        {
            if (!all) AppliedLog().Add(sw + ": not found: a member of the game's class");
            return all;
        }

        static void ApplyLoadSounds()
        {
            if (LsHave("bubblecolor", sLsBubbles != null)) Patch(typeof(BubbleColumn), "OnStartup", Type.EmptyTypes, typeof(LsBubbleHook), "StartHook", "StartOrig");
            LsHave("songend, jukeboxload", sLsNumber != null && sLsFlags != null && sLsProps != null && sLsJukeSong != null && sLsJukeOn != null && sLsJukeOver != null);
            LsHave("gnomemusic", sLsGnomeSong != null && sLsGnomeTime != null);
            LsHave("washersound", sLsWashSound != null && sLsWashState != null && sLsWashName != null);
            World.OnWorldLoadFinishedEventHandler -= LsLoaded;
            World.OnWorldLoadFinishedEventHandler += LsLoaded;
        }

        static void LsLoaded(object sender, EventArgs e)
        {
            try { LsSongs(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLsSong + 2]++; }
            try { LsJukeboxes(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLsJuke + 2]++; }
            try { LsGnomes(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLsGnome + 2]++; }
            try { LsWashers(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kLsWash + 2]++; }
        }

        // The same song from its beginning, as the load has just done it, but with the call at its end.
        static bool LsAgain(Sound song, object owner, MethodInfo over)
        {
            Sound.SoundFinished call = (Sound.SoundFinished)Bind(typeof(Sound.SoundFinished), owner, over);
            uint flags = (uint)sLsFlags.GetValue(song);
            song.Stop();
            if (!(flags == 0 ? song.Start(call) : song.Start(flags, call))) return false;
            Dictionary<uint, float> props = (Dictionary<uint, float>)sLsProps.GetValue(song);
            if (props != null) foreach (KeyValuePair<uint, float> p in props) Audio.SetSoundProperty((uint)sLsNumber.GetValue(song), p.Key, p.Value);  // the volume
            return true;
        }

        // ---- songend

        // The song and the "song is over" method of a performed composition, a serenade or a practice piece. The plain play actions run a loop and have no such method.
        static bool LsSongOf(Type t, out FieldInfo song, out MethodInfo over)
        {
            song = null;
            over = null;
            for (; t != null && t != typeof(object); t = t.BaseType)
            {
                if (over == null) over = t.GetMethod("SongComplete", kLsOwn);
                if (song == null) song = t.GetField("mInstrumentSound", kLsOwn);
            }
            return song != null && over != null && song.FieldType == typeof(ObjectSound);
        }

        static void LsSongs()
        {
            if (sLsNumber == null || sLsFlags == null || sLsProps == null) return;
            int[] c = PatchCounters();
            foreach (Sim s in Sims3.Gameplay.Queries.GetGlobalObjects<Sim>())
            {
                try
                {
                    InteractionInstance i = s == null ? null : s.CurrentInteraction;
                    FieldInfo song;
                    MethodInfo over;
                    if (i == null || !LsSongOf(i.GetType(), out song, out over)) continue;
                    ObjectSound sound = (ObjectSound)song.GetValue(i);
                    if (sound == null || !sound.IsPlaying()) continue;
                    // the song is over and counted, and the Sim only waits for his listeners (up to two hours): a new one would be counted again
                    if (s.HasExitReason(ExitReason.StageComplete)) continue;
                    if (!ShortcutOn("songend")) { c[kLsSong]++; continue; }
                    if (LsAgain(sound, i, over)) c[kLsSong + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsSong + 2]++; }
            }
        }

        // ---- jukeboxload

        static void LsJukeboxes()
        {
            if (sLsNumber == null || sLsFlags == null || sLsProps == null || sLsJukeSong == null || sLsJukeOn == null || sLsJukeOver == null) return;
            int[] c = PatchCounters();
            foreach (Jukebox j in Sims3.Gameplay.Queries.GetObjects<Jukebox>())
            {
                try
                {
                    ObjectSound song = (ObjectSound)sLsJukeSong.GetValue(j);
                    if (!(bool)sLsJukeOn.GetValue(j) || song == null || !song.IsPlaying()) continue;
                    if (!ShortcutOn("jukeboxload")) { c[kLsJuke]++; continue; }
                    // saved in the minute between two songs: that alarm is gone, and with its number still there JukeboxSongComplete would set no new one
                    j.mRepeatSongAlarm = AlarmHandle.kInvalidHandle;
                    if (LsAgain(song, j, sLsJukeOver)) c[kLsJuke + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsJuke + 2]++; }
            }
        }

        // ---- gnomemusic

        // How much of the hour was left is not saved: it gets a whole one. The sounds are remembered, not the gnomes: when a gnome plays again meanwhile, it holds another sound.
        static void LsGnomes()
        {
            sLsGnomeSongs.Clear();
            if (sLsGnomeSong == null || sLsGnomeTime == null) return;
            int[] c = PatchCounters();
            foreach (MagicGnomeElvis g in Sims3.Gameplay.Queries.GetObjects<MagicGnomeElvis>())
            {
                Sound song = (Sound)sLsGnomeSong.GetValue(g);
                if (song == null || !song.IsPlaying()) continue;
                if (!ShortcutOn("gnomemusic")) { c[kLsGnome]++; continue; }
                sLsGnomeSongs.Add(song);
            }
            if (sLsGnomeSongs.Count > 0) AlarmManager.Global.AddAlarm((float)sLsGnomeTime.GetValue(null), TimeUnit.Minutes, LsGnomesStop, "Ts3Fixes.LoadSounds", AlarmType.NeverPersisted, null);
        }

        static void LsGnomesStop()
        {
            int[] c = PatchCounters();
            foreach (Sound song in sLsGnomeSongs)
            {
                try { if (song.IsPlaying()) { song.Stop(); c[kLsGnome + 1]++; } }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsGnome + 2]++; }
            }
            sLsGnomeSongs.Clear();
        }

        // ---- washersound

        // The old number is not stopped: after a start of the game it may belong to another sound.
        // The name stands in the class of each model; the one of WashingMachine itself is abstract and cannot be bound to a delegate.
        static string LsWashLabel(WashingMachine w) { return (string)sLsWashName.Invoke(w, null); }

        static void LsWashers()
        {
            if (sLsWashSound == null || sLsWashState == null || sLsWashName == null) return;
            int[] c = PatchCounters();
            foreach (WashingMachine w in Sims3.Gameplay.Queries.GetObjects<WashingMachine>())
            {
                try
                {
                    string state = sLsWashState.GetValue(w).ToString();
                    if (state != "Running" && state != "RunningViolently" || (uint)sLsWashSound.GetValue(w) == 0) continue;
                    if (!ShortcutOn("washersound")) { c[kLsWash]++; continue; }
                    uint now = Audio.StartObjectSound(w.ObjectId, "washer_running_loop_" + LsWashLabel(w), true);
                    sLsWashSound.SetValue(w, now);
                    if (now != 0) c[kLsWash + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsWash + 2]++; }
            }
        }

        // ---- bubblecolor

        public class LsBubbleHook
        {
            public void StartHook()
            {
                BubbleColumn b = (BubbleColumn)(object)this;
                VisualEffect old = (VisualEffect)sLsBubbles.GetValue(b);
                StartOrig();
                int[] c = PatchCounters();
                try
                {
                    bool coloured = b.Color != BubbleColumn.BubbleLightColor.Default;
                    if (!ShortcutOn("bubblecolor")) { if (coloured) c[kLsBubble]++; return; }
                    // the bubbles out of the save run, too; the game has just let go of them without stopping them
                    if (old != null && !object.ReferenceEquals(old, sLsBubbles.GetValue(b)))
                    {
                        old.Stop(VisualEffect.TransitionType.HardTransition);
                        old.Dispose();
                    }
                    if (!coloured) return;
                    b.SetColorLight(b.Color);
                    c[kLsBubble + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsBubble + 2]++; }
            }
            public void StartOrig() { } // receives BubbleColumn.OnStartup
        }
    }
}
