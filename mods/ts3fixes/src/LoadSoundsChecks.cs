using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Guitar = Sims3.Gameplay.Objects.HobbiesSkills.Guitar;

namespace Ts3Fixes
{
    // Harness checks of LoadSounds.cs (docs/12676). Real: EA's objects, EA's own step of a load for a sound (Sound.PersistPostLoad), EA's calls at the end of a song.
    // Forced: no real save and load. What a load leaves behind is set up, then our step after a load runs. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string LsStep(string what, Sim me);
        delegate void LsSimFn(Sim s);

        static readonly List<GameObject> sLsMade = new List<GameObject>();
        static InteractionInstance sLsPlay;
        static Guitar sLsGuitar;
        static bool sLsOverKept;
        static Sound sLsHeld;
        static bool sLsOnce;
        static object sLsWas;
        static int sLsCount, sLsLooks;
        static Jukebox sLsBox;
        static WashingMachine sLsWasher;

        static Sim sLsWho;
        static string sLsAt = "";  // how far the set-up came

        // The selected Sim, or a grown one of the household when a child is selected. The same one until "clean".
        static Sim LsWho()
        {
            if (sLsWho != null && !sLsWho.HasBeenDestroyed) return sLsWho;
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return a;
            sLsWho = a.IsHuman && a.SimDescription.TeenOrAbove ? a : null;
            if (sLsWho == null)
                foreach (Sim s in a.Household.Sims)
                    if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome) { sLsWho = s; break; }
            return sLsWho;
        }

        static object LsCheck(string sw, string what, int slot, LsStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = LsWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { line += LsClean(me); sLsWho = null; }
                else if (me == null || me.LotHome == null || !me.SimDescription.TeenOrAbove || !me.IsHuman) line += "no grown Sim of the family at home; verdict: SETUP";
                else
                {
                    if (what == "make") { LsClean(me); for (int i = 0; i < 3; i++) c[slot + i] = 0; }
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string at = ex.StackTrace ?? "";
                line += "failed: " + ex.GetType().Name + ", at " + sLsAt + "; verdict: SETUP; " + (at.Length > 900 ? at.Substring(0, 300) + " ... " + at.Substring(at.Length - 500) : at).Replace("\n", " ");
            }
            DiagLine(line);
            return line;
        }

        static string LsClean(Sim me)
        {
            int n = sLsMade.Count;
            foreach (MagicGnomeElvis g in Sims3.Gameplay.Queries.GetObjects<MagicGnomeElvis>())
                if (sLsMade.Contains(g) && sLsGnomeSong.GetValue(g) != null) ((Sound)sLsGnomeSong.GetValue(g)).Dispose();
            foreach (GameObject o in sLsMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sLsMade.Clear();
            if (sLsPlay != null && me != null && me.InteractionQueue != null && object.ReferenceEquals(me.CurrentInteraction, sLsPlay)) me.InteractionQueue.CancelAllInteractions();
            if (sLsHeld != null) sLsHeld.Dispose();
            if (sLsBox != null && !sLsBox.HasBeenDestroyed) sLsBox.TurnOff(false);
            if (sLsWasher != null && !sLsWasher.HasBeenDestroyed && (uint)sLsWashSound.GetValue(sLsWasher) != 0) Audio.StopObjectSound(sLsWasher.ObjectId, (uint)sLsWashSound.GetValue(sLsWasher));
            sLsPlay = null;
            sLsHeld = null;
            sLsWas = null;
            sLsBox = null;
            sLsWasher = null;
            return "objects taken away " + n;
        }

        // What a load leaves of a song: its sound is gone, its number is still there, and the game's own step starts it again. The saved song never had
        // a call here, so that none comes when the first sound is stopped.
        static ObjectSound LsLoadedSong(ObjectGuid id, string name, uint flags)
        {
            ObjectSound s = new ObjectSound(id, name);
            if (!s.Start(flags)) return null;
            Audio.StopObjectSound(id, (uint)sLsNumber.GetValue(s));
            s.PersistPostLoad();
            return s.IsPlaying() ? s : null;
        }

        static string LsSongStep(string what, Sim me)
        {
            if (what == "make")
            {
                // not the guitar of the last time: the Sim may still be putting it back
                Guitar guitar = null;
                foreach (Guitar g in Sims3.Gameplay.Queries.GetObjects<Guitar>()) if (g.LotCurrent == me.LotHome && !g.InUse && !object.ReferenceEquals(g, sLsGuitar)) { guitar = g; break; }
                if (guitar == null) return "no second free guitar on the home lot";
                sLsGuitar = guitar;
                BandSkill skill = me.SkillManager.AddElement(SkillNames.Guitar) as BandSkill;
                if (skill == null) return "the selected Sim can't learn the guitar";
                skill.ForceSkillLevelUp(5);
                if (skill.KnownCompositions.Count == 0) skill.GrantAllTracksAndMasterTracks();
                Type t = typeof(Guitar).GetNestedType("Perform", BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                me.InteractionQueue.CancelAllInteractions();
                sLsPlay = d.CreateInstance(guitar, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool test = sLsPlay.Test(), added = test && me.InteractionQueue.Add(sLsPlay);
                return "compositions known " + (skill.KnownCompositions.Count > 0) + ", allowed " + test + ", ready " + added;
            }
            if (sLsPlay == null) return "nothing was set up; verdict: SETUP";
            FieldInfo song;
            MethodInfo over;
            if (!LsSongOf(sLsPlay.GetType(), out song, out over)) return "no song found in the action; verdict: SETUP";
            BandSkill band = me.SkillManager.GetSkill<BandSkill>(SkillNames.Guitar);
            bool runs = object.ReferenceEquals(me.CurrentInteraction, sLsPlay);
            if (sLsHeld == null)
            {
                // asked every few seconds until the Sim plays
                ObjectSound real = (ObjectSound)song.GetValue(sLsPlay);
                if (!runs || real == null || !real.IsPlaying()) return "the song has not begun: action runs " + runs + ", song made " + (real != null) + "; verdict: SETUP";
                ObjectSound saved = LsLoadedSong(sLsPlay.Target.ObjectId, real.SoundName, 2u);
                if (saved == null) return "the game started no sound; verdict: SETUP";
                sLsLooks = 0;
                sLsOnce = false;
                sLsHeld = real;  // plays on, unheard by the action, until the end of the check: stopping it would make its call
                song.SetValue(sLsPlay, saved);
                sLsCount = band.NumberCompositionsPlayed();
                // first as if the song was over already and the Sim waited for his listeners: it must be left alone
                FieldInfo exit = typeof(Sim).GetField("mExitReason", kInstAll);
                object was = exit.GetValue(me);
                int[] c = PatchCounters();
                int before = c[kLsSong] + c[kLsSong + 1];
                try { exit.SetValue(me, (ExitReason)was | ExitReason.StageComplete); LsSongs(); } finally { exit.SetValue(me, was); }
                sLsOverKept = c[kLsSong] + c[kLsSong + 1] == before;
                LsSongs();
                // the song is over: the game makes the call at its end, if it has one
                Audio.StopObjectSound(sLsPlay.Target.ObjectId, (uint)sLsNumber.GetValue(saved));
                return "the song was ended just now; verdict: SETUP";
            }
            if (++sLsLooks < 2) return "time for the Sim to stop; verdict: SETUP";
            FieldInfo f;
            MethodInfo serenade, learn;
            Type b = typeof(BandInstrument);
            LsSongOf(b.GetNestedType("Serenade", BindingFlags.Public | BindingFlags.NonPublic), out f, out serenade);
            LsSongOf(typeof(Guitar).GetNestedType("Learn", BindingFlags.Public | BindingFlags.NonPublic), out f, out learn);
            int more = band.NumberCompositionsPlayed() - sLsCount;
            if (more == 1) sLsOnce = true;  // the first song plays on unheard: should it end while we ask, the game counts that one as well
            if (more > 1 && sLsOnce) more = 1;
            bool known = serenade != null && learn != null;
            return "after the song: still playing " + runs + ", compositions counted " + more + "; serenade and practice have such a call " + known + "; a song that was over was left alone " + sLsOverKept
                + "; verdict: " + (!known || !sLsOverKept ? "WRONG" : runs && more == 0 ? "BROKEN" : !runs && more == 1 ? "FIXED" : "SETUP");
        }

        static string LsJukeStep(string what, Sim me)
        {
            if (what == "make")
            {
                foreach (Jukebox j in Sims3.Gameplay.Queries.GetObjects<Jukebox>()) if (j.LotCurrent == me.LotHome) { sLsBox = j; break; }
                if (sLsBox == null) return "no jukebox on the home lot";
                if (sLsBox.Repairable != null && sLsBox.Repairable.Broken) return "the jukebox is broken";
                sLsBox.TurnOff(false);
                if (Jukebox.SongData.sAllSongs.Count == 0) Jukebox.SongData.ParseSongData();
                return "songs " + (Jukebox.SongData.sAllSongs.Count > 1) + ", off " + !(bool)sLsJukeOn.GetValue(sLsBox);
            }
            if (sLsBox == null) return "nothing was set up; verdict: SETUP";
            if (what == "force")
            {
                sLsBox.TurnOnNoPlayState();
                sLsBox.JukeboxState = Jukebox.JukeBoxStates.SongsRandom;
                string name = null;
                foreach (object o in Jukebox.SongData.sAllSongs) { Jukebox.SongData d = o as Jukebox.SongData; if (d != null) { name = d.SongFileName; break; } }
                ObjectSound saved = name == null ? null : LsLoadedSong(sLsBox.ObjectId, name + "_juke", 0u);
                if (saved == null) return "the game started no sound; verdict: SETUP";
                sLsJukeSong.SetValue(sLsBox, saved);
                // the number of an alarm that is gone, as when it was saved between two songs
                AlarmHandle gone = AlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, LsNothing, "Ts3Fixes.LoadSounds check", AlarmType.NeverPersisted, null);
                AlarmManager.Global.RemoveAlarm(gone);
                sLsBox.mRepeatSongAlarm = gone;
                sLsWas = saved;
                LsJukeboxes();
                bool on = sLsBox.IsPlayingMusic();
                Audio.StopObjectSound(sLsBox.ObjectId, (uint)sLsNumber.GetValue(saved));
                return "jukebox on " + on + ", song ended True";
            }
            if (sLsWas == null) return "no song ran; verdict: SETUP";
            object now = sLsJukeSong.GetValue(sLsBox);
            bool next = now != null && !object.ReferenceEquals(now, sLsWas) && ((Sound)now).IsPlaying(), says = sLsBox.IsPlayingMusic();
            return "after the song: next song " + next + ", the jukebox says that it plays " + says + "; verdict: " + (!says ? "SETUP" : next ? "FIXED" : "BROKEN");
        }

        static void LsNothing() { }

        static string LsGnomeStep(string what, Sim me)
        {
            if (what == "make")
            {
                MagicGnomeElvis g = GlobalFunctions.CreateObjectOutOfWorld("magicGnomeSinger", ProductVersion.EP6) as MagicGnomeElvis;
                if (g == null) return "no singing gnome could be made";
                sLsMade.Add(g);
                Vector3 pos = me.LotHome.GetRandomPosition(false, true), fwd = Vector3.UnitZ;
                GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd);
                g.SetPosition(pos);
                g.AddToWorld();
                return "ready True";
            }
            if (sLsMade.Count != 1) return "nothing was set up; verdict: SETUP";
            MagicGnomeElvis gnome = (MagicGnomeElvis)sLsMade[0];
            if (what == "force")
            {
                ObjectSound saved = LsLoadedSong(gnome.ObjectId, "lvis_gnome_music_lp", 1u);
                if (saved == null) return "the game started no sound";
                sLsGnomeSong.SetValue(gnome, saved);
                object hour = sLsGnomeTime.GetValue(null);
                // one minute in place of the hour, for this step only
                try { sLsGnomeTime.SetValue(null, 1f); LsGnomes(); } finally { sLsGnomeTime.SetValue(null, hour); }
                sLsWas = saved;
                return "music on " + saved.IsPlaying() + ", found in the world " + (Array.IndexOf(Sims3.Gameplay.Queries.GetObjects<MagicGnomeElvis>(), gnome) >= 0);
            }
            if (sLsWas == null) return "no music ran; verdict: SETUP";
            bool on = ((Sound)sLsWas).IsPlaying();
            return "after its time: music still on " + on + "; verdict: " + (on ? "BROKEN" : "FIXED");
        }

        static bool sLsWashLong;
        static Sim sLsWashBy;

        static void LsWashStart()
        {
            try { ((LsSimFn)Bind(typeof(LsSimFn), sLsWasher, typeof(WashingMachine).GetMethod("StartWashCycle", kInstAll)))(sLsWashBy); sLsAt = "started"; }
            catch (ResetException) { throw; }
            catch (Exception ex) { sLsAt = "start failed: " + ex.GetType().Name; }
        }

        static string LsWashStep(string what, Sim me)
        {
            if (what == "make")
            {
                sLsAt = "search";
                foreach (WashingMachine w in Sims3.Gameplay.Queries.GetObjects<WashingMachine>()) if (w.LotCurrent == me.LotHome && (w.IsUsable || sLsWashState.GetValue(w).ToString() == "Running")) { sLsWasher = w; break; }
                if (sLsWasher == null) return "no free washing machine on the home lot";
                // the second arm finds the wash of the first one still running
                sLsAt = "start of the wash, state " + sLsWashState.GetValue(sLsWasher);
                // started in a task of its own, as the game does: from here the chain of calls would be too deep for the script engine
                if (sLsWasher.IsUsable) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(new Sims3.Gameplay.Function(LsWashStart)));
                sLsWashLong = false;
                sLsWashBy = me;
                return "wash ordered True";
            }
            if (sLsWasher == null) return "nothing was set up; verdict: SETUP";
            string state = sLsWashState.GetValue(sLsWasher).ToString();
            if (state != "Running") return "the wash has not begun, state " + state + ", " + sLsAt + "; verdict: SETUP";
            if (!sLsWashLong)
            {
                sLsWashLong = true;
                // a wash takes half an hour, too short for both arms: its end comes a day later, and it does not begin to shake
                FieldInfo end = typeof(WashingMachine).GetField("mWashCycleAlarmHandle", kInstAll), shake = typeof(WashingMachine).GetField("mShakeViolentlyAlarmHandle", kInstAll);
                AlarmTimerCallback stop = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), sLsWasher, typeof(WashingMachine).GetMethod("StopWashCycle", kInstAll));
                sLsWasher.RemoveAlarm((AlarmHandle)end.GetValue(sLsWasher));
                sLsWasher.RemoveAlarm((AlarmHandle)shake.GetValue(sLsWasher));
                shake.SetValue(sLsWasher, AlarmHandle.kInvalidHandle);
                AlarmHandle later = sLsWasher.AddAlarm(1f, TimeUnit.Days, stop, "Ts3Fixes.LoadSounds check", AlarmType.AlwaysPersisted);
                sLsWasher.AlarmWillYield(later);
                end.SetValue(sLsWasher, later);
                sLsAt = "end";
                return "the wash runs, its end is put off; verdict: SETUP";
            }
            uint was = (uint)sLsWashSound.GetValue(sLsWasher);
            if (was == 0)
            {
                // the hum hangs on the animation of the machine; here it is started as WashingMachine.OnSoundEvent does
                was = Audio.StartObjectSound(sLsWasher.ObjectId, "washer_running_loop_" + ((LsTextFn)Bind(typeof(LsTextFn), sLsWasher, sLsWashName))(), true);
                sLsWashSound.SetValue(sLsWasher, was);
                if (was == 0) return "the game does not start the hum, state " + state + "; verdict: SETUP";
            }
            // a load: the sound is gone, its number is still there
            Audio.StopObjectSound(sLsWasher.ObjectId, was);
            LsWashers();
            uint now = (uint)sLsWashSound.GetValue(sLsWasher);
            return "after a load: state " + state + ", a new sound " + (now != was && now != 0) + "; verdict: " + (now == was ? "BROKEN" : now != 0 ? "FIXED" : "WRONG");
        }

        // Bubbles that only write down what is done with them: the game's effects do not tell their colour.
        public class LsPaper : VisualEffect
        {
            public string mName, mColour = "none";
            public bool mStarted, mGone;
            public LsPaper(string name) { mName = name; }
            public override ObjectGuid ObjectId { get { return ObjectGuid.InvalidObjectGuid; } }
            public override string EffectName { get { return mName; } }
            public override bool Start() { mStarted = true; return true; }
            public override bool Stop() { mStarted = false; return true; }
            public override bool Start(TransitionType t) { return Start(); }
            public override bool Start(TransitionType t, bool notify) { return Start(); }
            public override bool Stop(TransitionType t) { return Stop(); }
            public override void SetPosAndOrient(Vector3 pos, Vector3 fwd, Vector3 up) { }
            public override bool ParentTo(IHasScriptProxy o, Slot slot) { return true; }
            public override bool ParentTo(IHasScriptProxy o, Slot slot, ref Vector3 trans) { return true; }
            public override bool SetEffectColorScale(float r, float g, float b) { mColour = r + "/" + g + "/" + b; return true; }
            public override bool SetEffectColorScale(Vector3 c) { return SetEffectColorScale(c.x, c.y, c.z); }
            public override bool SetEffectModelOverride(int model, int other) { return true; }
            public override bool SetEffectTextureOverride(ulong hash, int texture, uint group) { return true; }
            public override bool SetEffectDoubleTextureOverride(ulong h1, int t1, uint g1, ulong h2, int t2, uint g2) { return true; }
            public override bool SetEffectThumbnailTextureOverride(ThumbnailKey key, int texture) { return true; }
            public override bool SetEffectHeadlineTextureOverride(string str) { return true; }
            public override bool SetEffectLifeScale(float scale) { return true; }
            public override void SetAutoDestroy(bool destroy) { }
            public override void SetNeverHide(bool never) { }
            public override bool SetFloatParams(int type, params float[] vars) { return true; }
            public override bool SetIntParams(int type, params int[] vars) { return true; }
            public override bool HasEffectStarted() { return mStarted; }
            public override void SetUseBoneParenting(bool bone) { }
            public override bool SetTargetObjectAndSlotOrBone(IHasScriptProxy o, Slot slot, bool bone) { return true; }
            public override bool SetTargetObjectAndSlotOrBone(IHasScriptProxy o, Slot slot, Vector3 trans, bool bone) { return true; }
            public override bool SetPickOverriderId(ObjectGuid id) { return true; }
            public override void Dispose() { mStarted = false; mGone = true; }
            protected override void RegisterCallbackMethod(SwarmEvent e, string type, string method) { }
        }

        static string LsBubbleStep(string what, Sim me)
        {
            if (what == "make")
            {
                LightGameObject like = null;
                foreach (LightGameObject l in Sims3.Gameplay.Queries.GetObjects<LightGameObject>()) { like = l; break; }
                if (like == null) return "no lamp in this world";
                // the looks of a lamp; the class is the game's own. It stays out of the world.
                BubbleColumn made = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey(), typeof(BubbleColumn).FullName, null) as BubbleColumn;
                if (made == null) return "no bubble column could be made";
                sLsMade.Add(made);
                return "ready True";
            }
            if (sLsMade.Count != 1) return "nothing was set up; verdict: SETUP";
            BubbleColumn b = (BubbleColumn)sLsMade[0];
            FieldInfo maker = typeof(VisualEffect).GetField("sCtorInfo", BindingFlags.Static | BindingFlags.NonPublic);
            if (maker == null) return "the game's effect maker was not found; verdict: SETUP";
            VisualEffect real = VisualEffect.Create("ep6bubblecolumn_main");
            if (real != null) real.Dispose();
            object ctor = maker.GetValue(null);
            VisualEffect first = (VisualEffect)sLsBubbles.GetValue(b);
            if (ctor == null || first == null) return "the game made no bubbles; verdict: SETUP";
            LsPaper saved, loaded, plain;
            try
            {
                maker.SetValue(null, typeof(LsPaper).GetConstructor(new Type[] { typeof(string) }));
                saved = VisualEffect.Create("ep6bubblecolumn_main") as LsPaper;
                saved.Start();
                sLsBubbles.SetValue(b, saved);
                b.SetColorLight(BubbleColumn.BubbleLightColor.Red);
                // a load: the object comes out of the save with its colour, and the game starts it
                b.OnStartup();
                loaded = (LsPaper)sLsBubbles.GetValue(b);
                sLsBubbles.SetValue(b, null);
                b.Color = BubbleColumn.BubbleLightColor.Default;
                b.OnStartup();
                plain = (LsPaper)sLsBubbles.GetValue(b);
            }
            finally
            {
                maker.SetValue(null, ctor);
                sLsBubbles.SetValue(b, first);
            }
            bool premise = saved.mColour == "1/0/0" && !object.ReferenceEquals(saved, loaded) && loaded.mStarted && plain.mStarted && plain.mColour == "none";
            bool red = loaded.mColour == "1/0/0", ended = !saved.mStarted && saved.mGone;
            return "red was chosen " + (saved.mColour == "1/0/0") + ", new bubbles run " + loaded.mStarted + ", without a choice no colour " + (plain.mColour == "none") + "; after a load: red " + red + ", old bubbles ended " + ended
                + "; verdict: " + (!premise ? "SETUP" : red && ended ? "FIXED" : !red && !ended ? "BROKEN" : "WRONG");
        }

        public static object SongEndCheck(string what) { return LsCheck("songend", what, kLsSong, LsSongStep); }
        public static object JukeboxLoadCheck(string what) { return LsCheck("jukeboxload", what, kLsJuke, LsJukeStep); }
        public static object GnomeMusicCheck(string what) { return LsCheck("gnomemusic", what, kLsGnome, LsGnomeStep); }
        public static object WasherSoundCheck(string what) { return LsCheck("washersound", what, kLsWash, LsWashStep); }
        public static object BubbleColorCheck(string what) { return LsCheck("bubblecolor", what, kLsBubble, LsBubbleStep); }
    }
}
