using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Five slips of small objects (docs/12673), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // mp3end: the end of a Sim's own MP3 time only clears a flag. No next song comes, the ear notes and the endless moodlet stay, and the menu says that he
    //   listens already. With Random on it does not end at all: the next song comes and sets the flag again. The alarm is never taken away
    //   either, so it also cuts music the player starts later. And Random pressed in the minute between two songs takes away the alarm for the next one.
    //   ObjectSound.IsPlaying stays true after a song is over, so EA's "not playing" test does not help there, and Stop or Skip in that minute waits for a "song is over" call that came already. After a load the song runs again without that call, so no next one comes.
    // mp3guest: listening puts the player into the listener's inventory. Picked up by autonomy it had no end time, and a guest took it home.
    // potionwalk: three potion actions do not look whether the walk succeeded; DrinkPotion in the same class does.
    // torchsound: the number of the running sound is saved, so after a load the torch thinks that it still sounds.
    // spiritload: map tags are not saved. The list is made anew when the Sim becomes playable, also on every load, without the tags of the Spirit Positioning Device.
    public static partial class Fixes
    {
        const int kMeEnd = 121770, kMeGuest = 121780, kMeWalk = 121790, kMeTorch = 121800, kMeSpirit = 121810;
        const BindingFlags kMeNest = BindingFlags.Public | BindingFlags.NonPublic;
        delegate void MeVoid();

        static readonly FieldInfo sMeSong = typeof(PortableMp3Player).GetField("mSongHandle", kInstAll), sMeOn = typeof(PortableMp3Player).GetField("mCurrentlyPlaying", kInstAll),
            sMeWaits = typeof(PortableMp3Player).GetField("mWaitingForCallback", kInstAll), sMeCustom = typeof(PortableMp3Player).GetField("mCustomMusic", kInstAll), sMeNumber = typeof(Sound).GetField("mHandle", kInstAll),
            sMeAlarms = typeof(AlarmManager).GetField("mTimers", kInstAll), sMeOwners = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
        static readonly Type sMeTimer = typeof(AlarmManager).GetNestedType("Timer", kMeNest);
        static readonly FieldInfo sMeCall = sMeTimer == null ? null : sMeTimer.GetField("CallBack", kInstAll);
        static readonly Type[] sMeTorch = { typeof(LightWallTorch), typeof(LightFloorTorch), typeof(LightCeilingTorch) };
        static readonly FieldInfo sMeActive = typeof(Spirit.SpiritPositioningDevice).GetField("mIsActive", kInstAll), sMeIds = typeof(Spirit.SpiritPositioningDevice).GetField("mSpiritIDs", kInstAll);

        static void ApplyMusicEnd()
        {
            if (sMeSong == null || sMeOn == null || sMeWaits == null || sMeCustom == null || sMeNumber == null || sMeAlarms == null || sMeOwners == null || sMeCall == null) AppliedLog().Add("mp3end, mp3guest: not found: a field of PortableMp3Player or AlarmManager");
            else
            {
                Type two = typeof(bool);
                Patch(typeof(PortableMp3Player), "EndAutonomyPlay", Type.EmptyTypes, typeof(MeEndHook), "EndHook", "EndOrig");
                Patch(typeof(PortableMp3Player), "SongComplete", new Type[] { typeof(uint), typeof(ulong), typeof(uint) }, typeof(MeEndHook), "OverHook", "OverOrig");
                Patch(typeof(PortableMp3Player), "StopMusic", Type.EmptyTypes, typeof(MeEndHook), "StopHook", "StopOrig");
                Patch(typeof(PortableMp3Player), "SelectSongAndPlayMusic", new Type[] { two, two }, typeof(MeEndHook), "SelectHook", "SelectOrig");
                Patch(typeof(PortableMp3Player).GetNestedType("SetRandom", kMeNest), "RunFromInventory", Type.EmptyTypes, typeof(MeRandomHook), "RandomHook", "RandomOrig");
                Patch(typeof(PortableMp3Player.ListenToMusic).GetNestedType("Definition", kMeNest), "Test", new Type[] { typeof(Sim), typeof(PortableMp3Player), two, typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(MeGuestHook), "TestHook", "TestOrig");
                Patch(typeof(PortableMp3Player), "PickupSelectSongAndPlay", new Type[] { typeof(Sim), two, two }, typeof(MePickHook), "PickHook", "PickOrig");
            }
            Patch(typeof(Potion).GetNestedType("ThrowPotion", kMeNest), "Run", Type.EmptyTypes, typeof(MePotionHook), "ThrowHook", "ThrowOrig");
            Patch(typeof(Potion).GetNestedType("MixPotionIntoDrink", kMeNest), "Run", Type.EmptyTypes, typeof(MePotionHook), "MixHook", "MixOrig");
            Patch(typeof(Potion).GetNestedType("DrinkMysteriousDrink", kMeNest), "Run", Type.EmptyTypes, typeof(MePotionHook), "DrinkHook", "DrinkOrig");
            if (sMeActive == null || sMeIds == null) AppliedLog().Add("spiritload: not found: a field of SpiritPositioningDevice");
            else
            {
                Patch(typeof(Sim), "SetupSelectableSimManagers", Type.EmptyTypes, typeof(MeTagHook), "SetupHook", "SetupOrig");
                Patch(typeof(Sim), "ResetMapTagManager", Type.EmptyTypes, typeof(MeTagHook), "ResetHook", "ResetOrig");
            }
            World.OnWorldLoadFinishedEventHandler -= MeLoaded;
            World.OnWorldLoadFinishedEventHandler += MeLoaded;
        }

        static void MeLoaded(object sender, EventArgs e)
        {
            try { MeTorches(); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kMeTorch + 2]++; }
            try
            {
                MeMusicLook();
                if (sMeLate.Count > 0 && AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, MeMusicLate, "Ts3Fixes.MusicEnd", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMeEnd + 2]++; }
        }

        // ---- mp3end

        // How many end alarms this player has; remove: takes them away. The alarm carries no number EA keeps, so it is known by what it calls.
        static int MeEndAlarms(PortableMp3Player p, bool remove)
        {
            int n = MeEndAlarms(AlarmManager.Global, p, remove);
            Lot lot = p.LotCurrent;
            if (lot != null && lot.AlarmManager != null && lot.AlarmManager != AlarmManager.Global) n += MeEndAlarms(lot.AlarmManager, p, remove);
            return n;
        }

        static int MeEndAlarms(AlarmManager m, PortableMp3Player p, bool remove)
        {
            List<AlarmHandle> all;
            if (!((Dictionary<IAlarmOwner, List<AlarmHandle>>)sMeOwners.GetValue(m)).TryGetValue(p, out all)) return 0;
            IDictionary timers = (IDictionary)sMeAlarms.GetValue(m);
            int n = 0;
            foreach (AlarmHandle h in all.ToArray())
            {
                IList list = timers.Contains(h) ? (IList)timers[h] : null;
                Delegate d = list == null || list.Count == 0 ? null : (Delegate)sMeCall.GetValue(list[0]);
                if (d == null || d.Method.Name != "EndAutonomyPlay") continue;
                n++;
                if (remove) m.RemoveAlarm(h);
            }
            return n;
        }

        // Before new music starts: the end alarm of an earlier time is of no use any more.
        static void MeFresh(PortableMp3Player p)
        {
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("mp3end");
                int n = MeEndAlarms(p, on);
                if (n > 0) c[on ? kMeEnd + 1 : kMeEnd]++;
                // a song that is over but still held would block the new one. Not while a stop is under way: that one clears it.
                MeGiveUp(p);
                ObjectSound song = (ObjectSound)sMeSong.GetValue(p);
                if (on && song != null && !song.IsPlaying() && !(bool)sMeWaits.GetValue(p)) p.StopMusic();
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMeEnd + 2]++; }
        }

        static bool MeEnd(PortableMp3Player p)
        {
            int[] c = PatchCounters();
            try
            {
                ObjectSound song = (ObjectSound)sMeSong.GetValue(p);
                if (song == null) return false;
                if (!ShortcutOn("mp3end")) { c[kMeEnd]++; return false; }
                if (p.mRepeatSongAlarm != AlarmHandle.kInvalidHandle)
                {
                    // between two songs: nothing sounds, and StopMusic would wait for a call that came already
                    song.Dispose();
                    p.StopMusic();
                }
                else Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(new Sims3.Gameplay.Function(p.StopMusic)));  // StopMusic sleeps until the song has stopped, this alarm may not
                c[kMeEnd + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMeEnd + 2]++; return false; }
        }

        // The song is over and the next one is ordered: its number goes, so IsPlaying says the truth for Stop, Skip, Random and TurnOfMP3.
        // Only the number: stopping the sound from inside its own call is not needed.
        static void MeOver(PortableMp3Player p, uint sound)
        {
            try
            {
                if (p.mRepeatSongAlarm == AlarmHandle.kInvalidHandle || !ShortcutOn("mp3end")) return;
                object song = sMeSong.GetValue(p);
                if (song != null && (uint)sMeNumber.GetValue(song) == sound) sMeNumber.SetValue(song, 0u);  // a late call of an earlier song changes nothing
            }
            catch (Exception) { PatchCounters()[kMeEnd + 2]++; }
        }

        static readonly List<PortableMp3Player> sMeLate = new List<PortableMp3Player>();
        static readonly List<object> sMeLateSong = new List<object>();

        // In the minute after a load the restarted song has no "song is over" call, and EA's StopMusic would wait for it. Let go of first, there is nothing to wait for.
        static void MeGiveUp(PortableMp3Player p)
        {
            if (sMeLate.Count == 0 || p == null) return;
            int[] c = PatchCounters();
            try
            {
                int i = sMeLate.IndexOf(p);
                if (i < 0 || (bool)sMeWaits.GetValue(p) || !object.ReferenceEquals(sMeSong.GetValue(p), sMeLateSong[i])) return;
                if (!ShortcutOn("mp3end")) { c[kMeEnd]++; return; }
                ((ObjectSound)sMeLateSong[i]).Dispose();
                c[kMeEnd + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMeEnd + 2]++; }
        }

        // After a load: the players whose song the game has started again, without its "song is over" call.
        static void MeMusicLook()
        {
            sMeLate.Clear();
            sMeLateSong.Clear();
            if (sMeSong == null || sMeOn == null || sMeWaits == null || sMeCustom == null) return;
            foreach (Sim s in Sims3.Gameplay.Queries.GetGlobalObjects<Sim>())
            {
                if (s == null || s.Inventory == null) continue;
                foreach (PortableMp3Player p in s.Inventory.FindAll<PortableMp3Player>(false))
                {
                    object song = sMeSong.GetValue(p);
                    if (song == null || (bool)sMeWaits.GetValue(p) || (bool)sMeOn.GetValue(p) && (bool)sMeCustom.GetValue(p)) continue;
                    sMeLate.Add(p);
                    sMeLateSong.Add(song);
                }
            }
        }

        // A minute later: the next song, which has the call. A player that is off but holds a song was saved before this fix: it is stopped.
        static void MeMusicLate()
        {
            int[] c = PatchCounters();
            for (int i = 0; i < sMeLate.Count; i++)
            {
                PortableMp3Player p = sMeLate[i];
                try
                {
                    // somebody pressed a button in between: that song has its call
                    if (p.HasBeenDestroyed || (bool)sMeWaits.GetValue(p) || !object.ReferenceEquals(sMeSong.GetValue(p), sMeLateSong[i])) continue;
                    if (!ShortcutOn("mp3end")) { c[kMeEnd]++; continue; }
                    if ((bool)sMeOn.GetValue(p))
                    {
                        Jukebox.SongData.ParseSongData();
                        if (Jukebox.SongData.sAllSongs.Count < 2) continue;  // with Random on EA would look for another song for ever
                        p.MP3RepeatSongAlarmCallback();
                    }
                    else
                    {
                        ((ObjectSound)sMeLateSong[i]).Dispose();
                        p.StopMusic();
                    }
                    c[kMeEnd + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMeEnd + 2]++; }
            }
            sMeLate.Clear();
            sMeLateSong.Clear();
        }

        // Random was pressed while the next song was waiting, and that alarm is gone now.
        static void MeRandomAfter(PortableMp3Player p)
        {
            int[] c = PatchCounters();
            try
            {
                if (p.mRepeatSongAlarm != AlarmHandle.kInvalidHandle || !(bool)sMeOn.GetValue(p)) return;
                if (!ShortcutOn("mp3end")) { c[kMeEnd]++; return; }
                p.MP3RepeatSongAlarmCallback();
                c[kMeEnd + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMeEnd + 2]++; }
        }

        public class MeEndHook
        {
            public void EndHook() { if (!MeEnd((PortableMp3Player)(object)this)) EndOrig(); }
            public void EndOrig() { } // receives PortableMp3Player.EndAutonomyPlay
            public void StopHook() { MeGiveUp((PortableMp3Player)(object)this); StopOrig(); }
            public void StopOrig() { } // receives PortableMp3Player.StopMusic
            public void OverHook(uint sound, ulong obj, uint reason) { OverOrig(sound, obj, reason); MeOver((PortableMp3Player)(object)this, sound); }
            public void OverOrig(uint sound, ulong obj, uint reason) { } // receives PortableMp3Player.SongComplete
            public bool SelectHook(bool custom, bool autonomous) { MeFresh((PortableMp3Player)(object)this); return SelectOrig(custom, autonomous); }
            public bool SelectOrig(bool custom, bool autonomous) { return false; } // receives PortableMp3Player.SelectSongAndPlayMusic
        }

        public class MeRandomHook
        {
            public bool RandomHook()
            {
                PortableMp3Player p = ((InteractionInstance)(object)this).Target as PortableMp3Player;
                bool gap = p != null && p.mRepeatSongAlarm != AlarmHandle.kInvalidHandle;
                if (p != null && !(bool)sMeOn.GetValue(p)) MeFresh(p);
                bool r = RandomOrig();
                if (gap) MeRandomAfter(p);
                return r;
            }
            public bool RandomOrig() { return false; } // receives PortableMp3Player.SetRandom.RunFromInventory
        }

        // ---- mp3guest

        // Only what a Sim decides by himself. An order is never refused.
        static bool MeForeign(Sim a, PortableMp3Player p)
        {
            if (a == null || p == null || a.LotHome != null && a.LotHome == p.LotCurrent) return false;
            bool on = ShortcutOn("mp3guest");
            PatchCounters()[on ? kMeGuest + 1 : kMeGuest]++;
            return on;
        }

        static void MePicked(PortableMp3Player p)
        {
            int[] c = PatchCounters();
            try
            {
                if (!(bool)sMeOn.GetValue(p) || MeEndAlarms(p, false) > 0) return;
                if (!ShortcutOn("mp3guest")) { c[kMeGuest]++; return; }
                p.StartAutonomyPlay();
                c[kMeGuest + 1]++;
            }
            catch (Exception) { c[kMeGuest + 2]++; }
        }

        public class MeGuestHook
        {
            public bool TestHook(Sim a, PortableMp3Player target, bool isAutonomous, ref GreyedOutTooltipCallback why)
            {
                return TestOrig(a, target, isAutonomous, ref why) && !(isAutonomous && MeForeign(a, target));
            }
            public bool TestOrig(Sim a, PortableMp3Player target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return false; } // receives ListenToMusic.Definition.Test
        }

        public class MePickHook
        {
            public bool PickHook(Sim actor, bool custom, bool autonomous)
            {
                bool r = PickOrig(actor, custom, autonomous);
                if (r && autonomous) MePicked((PortableMp3Player)(object)this);
                return r;
            }
            public bool PickOrig(Sim actor, bool custom, bool autonomous) { return false; } // receives PortableMp3Player.PickupSelectSongAndPlay
        }

        // ---- potionwalk

        // Walks to the potion and takes it. false: it is not in the Sim's inventory. Yields.
        static bool MeTake(Sim a, Potion p)
        {
            if (!a.RouteToObjectRadialRangeAndCheckInUse(p, 0.5f, 1f)) { PatchCounters()[kMeWalk + 1]++; return false; }
            a.PlaySoloAnimation("A_genericSwipe_pickUp_counter_x");
            return a.Inventory.TryToAddTemporary(p);  // TryToAdd destroys it in the hand of a Sim who is not played: a guest drank from nothing
        }

        // Switch off: the potion was used from afar. The Sim stands where his walk ended.
        static void MeFar(Sim a, Vector3 was)
        {
            Vector3 d = a.Position - was;
            d.y = 0f;
            if (d.Length() > 1.6f) PatchCounters()[kMeWalk]++;
        }

        // `this` is one of the three interactions; RunFromInventory is its own.
        public class MePotionHook : Interaction<Sim, Potion>
        {
            protected override bool Run() { return false; } // never used
            public bool ThrowHook()
            {
                if (!ShortcutOn("potionwalk")) { Vector3 at = Target.Position; bool r = ThrowOrig(); if (r) MeFar(Actor, at); return r; }
                if (!MeTake(Actor, Target)) return false;
                RunFromInventory();
                return true;
            }
            public bool ThrowOrig() { return false; } // receives Potion.ThrowPotion.Run
            public bool MixHook()
            {
                if (!ShortcutOn("potionwalk")) { Vector3 at = Target.Position; bool r = MixOrig(); if (r) MeFar(Actor, at); return r; }
                if (!MeTake(Actor, Target)) return false;
                RunFromInventory();
                return true;
            }
            public bool MixOrig() { return false; } // receives Potion.MixPotionIntoDrink.Run
            public bool DrinkHook()
            {
                if (!ShortcutOn("potionwalk")) { Vector3 at = Target.Position; bool r = DrinkOrig(); if (r) MeFar(Actor, at); return r; }
                if (!MeTake(Actor, Target)) return false;
                RunFromInventory();
                return true;
            }
            public bool DrinkOrig() { return false; } // receives Potion.DrinkMysteriousDrink.Run
        }

        // ---- torchsound

        // Once after a load. A number that is not 0 here comes from the save: in a new world EA starts its torch sounds later (LoadWorldBuilderData), and
        // finds ours running. The old number is only forgotten, never stopped: the game gives the numbers out anew, it may be another sound's by now.
        static void MeTorches()
        {
            int[] c = PatchCounters();
            foreach (Type t in sMeTorch)
            {
                FieldInfo loop = t.GetField("mTorchLoop", kInstAll);
                MethodInfo start = t.GetMethod("StartTorchLoop", kInstAll);
                Array all = Sims3.SimIFace.Queries.GetObjects(t);
                if (loop == null || start == null || all == null) continue;
                foreach (object o in all)
                {
                    LightGameObject l = o as LightGameObject;
                    uint old = l == null || !l.IsLightOn() ? 0u : (uint)loop.GetValue(o);
                    if (old == 0) continue;
                    if (!ShortcutOn("torchsound")) { c[kMeTorch]++; continue; }
                    loop.SetValue(o, 0u);
                    ((MeVoid)Bind(typeof(MeVoid), o, start))();
                    c[kMeTorch + 1]++;
                }
            }
        }

        // ---- spiritload

        // The same tags the device makes when it is switched on. Only those that are missing.
        static void MeSpirits(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.MapTagManager == null || s.Inventory == null) return;
                foreach (Spirit.SpiritPositioningDevice d in s.Inventory.FindAll<Spirit.SpiritPositioningDevice>(false))
                {
                    if (!(bool)sMeActive.GetValue(d)) continue;
                    List<ObjectGuid> ids = (List<ObjectGuid>)sMeIds.GetValue(d);
                    if (ids == null) sMeIds.SetValue(d, ids = new List<ObjectGuid>());
                    foreach (Spirit g in Sims3.Gameplay.Queries.GetObjects<Spirit>())
                    {
                        if (g.HasBeenDestroyed || s.MapTagManager.HasTag(g.ObjectId)) continue;
                        if (!ShortcutOn("spiritload")) { c[kMeSpirit]++; return; }
                        s.MapTagManager.AddTag(new SpiritMapTag(g, s, g.GetHiddenFlags() == HiddenFlags.Nothing ? MapTagType.SpiritRevealed : MapTagType.SpiritHidden));
                        if (!ids.Contains(g.ObjectId)) ids.Add(g.ObjectId);
                        c[kMeSpirit + 1]++;
                    }
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMeSpirit + 2]++; }
        }

        public class MeTagHook
        {
            // a family Sim gets a new list of tags when he becomes playable: on every load (Sim.PostWorldLoadInit), and later
            public void SetupHook()
            {
                Sim s = (Sim)(object)this;
                bool had = s.MapTagManager != null;
                SetupOrig();
                if (!had) MeSpirits(s);
            }
            public void SetupOrig() { } // receives Sim.SetupSelectableSimManagers
            public void ResetHook() { ResetOrig(); MeSpirits((Sim)(object)this); }
            public void ResetOrig() { } // receives Sim.ResetMapTagManager
        }
    }
}
