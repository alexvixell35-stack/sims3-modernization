using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;
using Sims3.UI.View;

namespace Ts3Fixes
{
    // Jukebox, stereo and DJ booth (docs/12264). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   jukestay        [115553-115555] on a community lot the jukebox plays on while a Sim of the player's household is still there
    //   playlistcancel  [115556-115558] Cancel in "Set Playlist" keeps the list and its place; the Enter key takes the list as shown
    //   playlistfirst   [115559-115561] a playlist starts with its first song
    //   jukecouples     [115562-115564] couples stop dancing when the jukebox goes off, as they do at a stereo
    //   jukesilent      [115565-115567] a jukebox or stereo that plays nothing does not count as music
    //   djsilent        [115568-115570] a DJ booth that was reset does not count as music
    public static partial class Fixes
    {
        const int kJbxStay = 115553, kJbxCancel = 115556, kJbxFirst = 115559, kJbxCouple = 115562, kJbxSilent = 115565, kJbxDj = 115568;
        const BindingFlags kJbxAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void JbxVoidFn();

        static readonly FieldInfo sJbxAlarm = typeof(Jukebox).GetField("mRepeatSongAlarm", kJbxAll);
        static readonly FieldInfo sJbxQueued = typeof(Jukebox).GetField("mSongQueued", kJbxAll);
        static readonly MethodInfo sJbxNoCaster = typeof(Jukebox).GetMethod("ResetBroadcaster", kJbxAll);
        static readonly MethodInfo sJbxDjNoCaster = typeof(DJTurntable).GetMethod("ResetBroadcaster", kJbxAll);

        static bool JbxTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void JbxDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void JbxError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyJukebox()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sJbxNext.Clear(); };  // places in a playlist of the game played before
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            bool cancel = ShortcutOn("playlistcancel"), first = ShortcutOn("playlistfirst"), couples = ShortcutOn("jukecouples"), silent = ShortcutOn("jukesilent");
            if (ShortcutOn("jukestay"))
                Patch(typeof(Jukebox), "OnLotChanged", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot) }, typeof(JbxLotHook), "LotHook", "LotOrig");
            if (cancel || first)
            {
                Patch(typeof(SetPlayListDialog), "OnEnd", new Type[] { typeof(uint) }, typeof(JbxEndHook), "EndHook", "EndOrig");
                Patch(typeof(SetPlayListDialog), "Show", new Type[] { typeof(ObjectGuid), typeof(List<ISongData>), typeof(List<ISongData>) }, typeof(JbxShowHook), "ShowHook", "ShowOrig");
                Patch(typeof(Jukebox), "Play_PlayList", Type.EmptyTypes, typeof(JbxPlayHook), "PlayHook", "PlayOrig");
            }
            if (couples)
                Patch(typeof(Jukebox), "DismissDancers", Type.EmptyTypes, typeof(JbxDancersHook), "DancersHook", "DancersOrig");
            if (couples || silent)
                Patch(typeof(Jukebox), "DoReset", new Type[] { typeof(GameObject).GetNestedType("ResetInformation", nested) }, typeof(JbxResetHook), "ResetHook", "ResetOrig");
            if (silent)
            {
                Patch(typeof(Jukebox).GetNestedType("ChangeSong", nested), "ShowChangeSongDialog", Type.EmptyTypes, typeof(JbxSongHook), "SongHook", "SongOrig");
                Patch(typeof(Jukebox), "JukeboxSongComplete", new Type[] { typeof(uint), typeof(ulong), typeof(uint) }, typeof(JbxCompleteHook), "CompleteHook", "CompleteOrig");
                Patch(typeof(Stereo), "UpgradeChangedCallback", new Type[] { typeof(Upgrade), typeof(Upgrade) }, typeof(JbxUpgradeHook), "UpgradeHook", "UpgradeOrig");
            }
            if (ShortcutOn("djsilent"))
                Patch(typeof(DJTurntable), "DoReset", new Type[] { typeof(GameObject).GetNestedType("ResetInformation", nested) }, typeof(JbxDjHook), "DjResetHook", "DjResetOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // On and nothing to hear now or later: no song, none queued, no alarm for the next one.
        internal static bool JbxMute(bool on, bool playing, bool queued, bool alarm) { return on && !playing && !queued && !alarm; }

        // The place after which the next song of the list is taken. EA adds one before it plays.
        internal static int JbxPlace(bool start, bool kept, int keptPlace, int place) { return place != 0 ? place : start ? -1 : kept ? keptPlace : place; }

        // ---- jukestay ----------------------------------------------------------------------------------------------------

        // Is somebody of the player's household on this lot, apart from the one who is leaving? Pets count, they are of the household.
        static bool JbxHousehold(Lot lot, Sim leaving)
        {
            Household h = Household.ActiveHousehold;
            if (h == null) return false;
            foreach (Sim s in lot.GetAllActors()) if (s != null && s != leaving && !s.HasBeenDestroyed && s.Household == h) return true;
            return false;
        }

        public class JbxLotHook
        {
            // EA's body turns the jukeboxes of the new lot on and those of the old lot off. Without an old lot it does only the first.
            public void LotHook(Sim sim, Lot oldLot, Lot newLot)
            {
                bool stay = false;
                try
                {
                    if (oldLot != null && oldLot.IsCommunityLot && JbxHousehold(oldLot, sim))
                        foreach (Jukebox j in oldLot.GetObjects<Jukebox>())
                            if (j.IsTurnedOn()) { stay = JbxTry("jukestay", kJbxStay); if (stay) JbxDone(true, kJbxStay); break; }
                }
                catch (Exception e) { JbxError("jukestay", kJbxStay, e); stay = false; }
                LotOrig(sim, stay ? null : oldLot, newLot);
            }
            public void LotOrig(Sim sim, Lot oldLot, Lot newLot) { }
        }

        // ---- playlistcancel, playlistfirst -------------------------------------------------------------------------------

        static int sJbxEnd;  // how the dialog ended: 0 not at all, 1 OK, 2 anything else
        static readonly Dictionary<ulong, int> sJbxNext = new Dictionary<ulong, int>();  // jukebox: place to go on from, when "Set Playlist" has put it to 0

        public class JbxEndHook
        {
            public bool EndHook(uint endID)
            {
                try
                {
                    SetPlayListDialog d = (SetPlayListDialog)(object)this;
                    sJbxEnd = endID == d.OkayID ? 1 : 2;
                    // The Enter key ends the dialog with OK, but only the button's handler copies the list: EA stores an empty one.
                    if (sJbxEnd == 1 && d.Result != null && d.Result.Count == 0)
                    {
                        List<ISongData> shown = d.GetPlayList();
                        shown.RemoveAll(delegate(ISongData s) { return s == null; });
                        if (shown.Count > 0 && JbxTry("playlistcancel", kJbxCancel)) { d.Result.AddRange(shown); JbxDone(d.Result.Count == shown.Count, kJbxCancel); }
                    }
                }
                catch (Exception e) { JbxError("playlistcancel", kJbxCancel, e); }
                return EndOrig(endID);
            }
            public bool EndOrig(uint endID) { return true; }
        }

        public class JbxShowHook
        {
            public static List<ISongData> ShowHook(ObjectGuid objGuid, List<ISongData> songList, List<ISongData> currentPlayList)
            {
                sJbxEnd = 0;
                List<ISongData> r = ShowOrig(objGuid, songList, currentPlayList);
                try
                {
                    Jukebox j = GameObject.GetObject<Jukebox>(objGuid);
                    if (j == null) return r;
                    bool playing = j.JukeboxState == Jukebox.JukeBoxStates.SongsPlaylistRepeat || j.JukeboxState == Jukebox.JukeBoxStates.SongsPlaylistStart;
                    if (sJbxEnd == 1)
                    {
                        sJbxNext.Remove(objGuid.Value);
                        if (playing && r != null && r.Count > 1) sJbxNext[objGuid.Value] = -1;
                        return r;
                    }
                    if (currentPlayList == null || currentPlayList.Count == 0 || !JbxTry("playlistcancel", kJbxCancel)) return r;
                    // At 0 with a place already kept, the 0 comes from an earlier "Set Playlist" during the same song: that place still counts.
                    if (playing && !(j.PlayListPointer == 0 && sJbxNext.ContainsKey(objGuid.Value))) sJbxNext[objGuid.Value] = j.PlayListPointer;
                    PatchCounters()[kJbxCancel + 1]++;
                    return currentPlayList;
                }
                catch (Exception e) { JbxError("playlistcancel", kJbxCancel, e); return r; }
            }
            public static List<ISongData> ShowOrig(ObjectGuid objGuid, List<ISongData> songList, List<ISongData> currentPlayList) { return null; }
        }

        public class JbxPlayHook
        {
            public void PlayHook()
            {
                try
                {
                    Jukebox j = (Jukebox)(object)this;
                    int kept;
                    bool has = sJbxNext.TryGetValue(j.ObjectId.Value, out kept), start = j.JukeboxState == Jukebox.JukeBoxStates.SongsPlaylistStart;
                    if (has) sJbxNext.Remove(j.ObjectId.Value);
                    int place = JbxPlace(start, has, kept, j.PlayListPointer);
                    if (place != j.PlayListPointer && j.JukeBoxPlayList != null && j.JukeBoxPlayList.Count > 1)
                    {
                        // -1 = the first song (playlistfirst); a kept place comes from a Cancel, which was counted there
                        if (place >= 0) j.PlayListPointer = place;
                        else if (JbxTry("playlistfirst", kJbxFirst)) { j.PlayListPointer = place; JbxDone(j.PlayListPointer == place, kJbxFirst); }
                    }
                }
                catch (Exception e) { JbxError("playlistfirst", kJbxFirst, e); }
                PlayOrig();
            }
            public void PlayOrig() { }
        }

        // ---- jukecouples -------------------------------------------------------------------------------------------------

        // The couples whose dance belongs to this jukebox, ended the way EA ends the single dancers.
        static void JbxCouples(Jukebox j)
        {
            try
            {
                if (j.LotCurrent == null) return;
                foreach (Sim s in j.LotCurrent.GetAllActors())
                {
                    if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                    Stereo.DanceTogetherA d = s.CurrentInteraction as Stereo.DanceTogetherA;
                    Stereo.DanceTogetherA.Definition of = d == null ? null : d.InteractionDefinition as Stereo.DanceTogetherA.Definition;
                    if (of == null || !object.ReferenceEquals(of.DanceObject, j) || !JbxTry("jukecouples", kJbxCouple)) continue;
                    s.InteractionQueue.CancelInteraction(d, true);
                    PatchCounters()[kJbxCouple + 1]++;
                }
            }
            catch (Exception e) { JbxError("jukecouples", kJbxCouple, e); }
        }

        public class JbxDancersHook
        {
            // EA calls this from TurnOff only.
            public void DancersHook()
            {
                JbxCouples((Jukebox)(object)this);
                DancersOrig();
            }
            public void DancersOrig() { }
        }

        // ---- jukesilent --------------------------------------------------------------------------------------------------

        static bool JbxIsMute(Jukebox j)
        {
            return JbxMute(j.IsTurnedOn(), j.IsPlayingMusic(), j.IsSongQueued(), (AlarmHandle)sJbxAlarm.GetValue(j) != AlarmHandle.kInvalidHandle);
        }

        public class JbxResetHook
        {
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                Jukebox j = (Jukebox)(object)this;
                JbxCouples(j);
                try
                {
                    if (j.IsTurnedOn() || j.SoundBroadcaster == null && !j.IsSongQueued() || !JbxTry("jukesilent", kJbxSilent)) return;
                    ((JbxVoidFn)Bind(typeof(JbxVoidFn), j, sJbxNoCaster))();
                    sJbxQueued.SetValue(j, false);  // a reset during the 10 ticks after a song starts left it set, and no song could start again
                    JbxDone(j.SoundBroadcaster == null && !j.IsSongQueued(), kJbxSilent);
                }
                catch (Exception e) { JbxError("jukesilent", kJbxSilent, e); }
            }
            public void ResetOrig(object resetInformation) { }  // EA's type is protected
        }

        public class JbxSongHook
        {
            // EA turns the jukebox on before it asks for the song. Cancel, or a song the household cannot pay, leaves it on in silence.
            public Jukebox.SongData SongHook()
            {
                Jukebox.SongData r = SongOrig();
                try
                {
                    Interaction<Sim, Jukebox> i = (Interaction<Sim, Jukebox>)(object)this;
                    Jukebox j = i.Target;
                    if (j == null || r != null && !(j.LotCurrent.IsCommunityLot && i.Actor.FamilyFunds < r.Cost)) return r;
                    if (!JbxIsMute(j) || !JbxTry("jukesilent", kJbxSilent)) return r;
                    j.TurnOff(false);
                    JbxDone(!j.IsTurnedOn() && j.SoundBroadcaster == null, kJbxSilent);
                }
                catch (Exception e) { JbxError("jukesilent", kJbxSilent, e); }
                return r;
            }
            public Jukebox.SongData SongOrig() { return null; }
        }

        public class JbxCompleteHook
        {
            // On, a song has ended, and the state says "no songs": it was never told what comes after a chosen song. EA's normal state
            // for a jukebox that is on is random; with it EA's own body sets the alarm for the next song.
            public void CompleteHook(uint soundHandle, ulong objId, uint stopReason)
            {
                try
                {
                    Jukebox j = (Jukebox)(object)this;
                    if (j.IsTurnedOn() && j.JukeboxState == Jukebox.JukeBoxStates.SongsNone && JbxTry("jukesilent", kJbxSilent))
                    {
                        j.JukeboxState = Jukebox.JukeBoxStates.SongsRandom;
                        PatchCounters()[kJbxSilent + 1]++;
                    }
                }
                catch (Exception e) { JbxError("jukesilent", kJbxSilent, e); }
                CompleteOrig(soundHandle, objId, stopReason);
            }
            public void CompleteOrig(uint soundHandle, ulong objId, uint stopReason) { }
        }

        public class JbxUpgradeHook
        {
            // "Wire house with speakers" restarts the music broadcast without asking whether the stereo is on.
            public void UpgradeHook(Upgrade oldUpgrade, Upgrade newUpgrade)
            {
                UpgradeOrig(oldUpgrade, newUpgrade);
                try
                {
                    Stereo s = (Stereo)(object)this;
                    if (s.SoundBroadcaster == null || s.IsTurnedOn() && !s.Repairable.Broken || !JbxTry("jukesilent", kJbxSilent)) return;
                    s.TurnOffMusicBroadcaster();
                    JbxDone(s.SoundBroadcaster == null, kJbxSilent);
                }
                catch (Exception e) { JbxError("jukesilent", kJbxSilent, e); }
            }
            public void UpgradeOrig(Upgrade oldUpgrade, Upgrade newUpgrade) { }
        }

        // ---- djsilent ----------------------------------------------------------------------------------------------------

        public class JbxDjHook
        {
            // EA's reset turns the booth off, ends its two broadcasts (music, watching the DJ) and starts both again. StartMusic starts them anyway.
            public void DjResetHook(object resetInformation)
            {
                DjResetOrig(resetInformation);
                try
                {
                    DJTurntable t = (DJTurntable)(object)this;
                    if (t.TurnedOn || t.SoundBroadcaster == null || !JbxTry("djsilent", kJbxDj)) return;
                    ((JbxVoidFn)Bind(typeof(JbxVoidFn), t, sJbxDjNoCaster))();
                    JbxDone(t.SoundBroadcaster == null, kJbxDj);
                }
                catch (Exception e) { JbxError("djsilent", kJbxDj, e); }
            }
            public void DjResetOrig(object resetInformation) { }  // EA's type is protected
        }
    }
}
