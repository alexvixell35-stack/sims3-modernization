using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Wall speakers, and a kegger in town whose keg runs dry (docs/12271). Five switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   speakerghost    [115763-115765] a wall speaker has one music broadcast at most, and none while it is off or broken
    //   speakersparks   [115766-115768] a broken speaker has one spark effect at most
    //   speakersilent   [115769-115771] a speaker added during music, or reset, plays what the stereo plays
    //   kegvenuehome    [115772-115774] when the keg of a party in town runs dry, only the guests of the party go home
    //   speakernostereo [115775-115777] the speakers let go of a stereo that is gone
    public static partial class Fixes
    {
        const int kWspGhost = 115763, kWspSparks = 115766, kWspSilent = 115769, kWspKeg = 115772, kWspNoStereo = 115775;
        const BindingFlags kWspAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void WspVoidFn();

        static readonly FieldInfo sWspSparksOf = typeof(WallMountedSpeaker).GetField("mBrokenVfxHandle", kWspAll);
        static readonly FieldInfo sWspFile = typeof(WallMountedSpeaker).GetField("mAudioFilename", kWspAll);
        static readonly FieldInfo sWspStation = typeof(Stereo).GetField("mPlayingStationsData", kWspAll);
        static readonly FieldInfo sWspSound = typeof(Stereo).GetField("mSoundHandle", kWspAll);
        static readonly FieldInfo sWspSpeakers = typeof(Stereo).GetField("mAdditionalSpeakers", kWspAll);
        static readonly FieldInfo sWspToRank = typeof(Stereo).GetField("mLotsToRank", kWspAll);
        static readonly MethodInfo sWspGain = typeof(Stereo).GetMethod("SetGainOnSoundObject", kWspAll);
        static readonly FieldInfo sWspSaved = typeof(Lot).GetField("mSavedData", kWspAll);
        static readonly FieldInfo sWspReactions = sWspSaved == null ? null : sWspSaved.FieldType.GetField("mReactions", kWspAll);

        static bool WspTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WspDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void WspError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplySpeakers()
        {
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            bool ghost = ShortcutOn("speakerghost"), sparks = ShortcutOn("speakersparks"), silent = ShortcutOn("speakersilent"), none = ShortcutOn("speakernostereo");
            Type[] speaker = { typeof(IPeripheralStereoSpeaker) };
            if (ghost)
                Patch(typeof(Stereo), "SetPeripheralBroadcaster", speaker, typeof(WspCasterHook), "CasterHook", "CasterOrig");
            if (sparks || silent)
                Patch(typeof(WallMountedSpeaker), "StartMusic", new Type[] { typeof(string) }, typeof(WspStartHook), "StartHook", "StartOrig");
            if (silent)
            {
                Patch(typeof(Stereo), "AddPeripheralStereoSpeaker", speaker, typeof(WspAddHook), "AddHook", "AddOrig");
                Patch(typeof(WallMountedSpeaker), "DoReset", new Type[] { typeof(GameObject).GetNestedType("ResetInformation", nested) }, typeof(WspResetHook), "ResetHook", "ResetOrig");
            }
            if (none)
            {
                Patch(typeof(Stereo), "RankStereosInLot", Type.EmptyTypes, typeof(WspRankHook), "RankHook", "RankOrig");
                Patch(typeof(WallMountedSpeaker), "TurnOn", Type.EmptyTypes, typeof(WspOnHook), "OnHook", "OnOrig");
            }
            if (ShortcutOn("kegvenuehome"))
            {
                Patch(typeof(JuiceKeggerParty), "NoKegReaction", Type.EmptyTypes, typeof(WspNoKegHook), "NoKegHook", "NoKegOrig");
                Patch(typeof(JuiceKeggerParty), "EmptyKegSimsLeave", Type.EmptyTypes, typeof(WspEmptyHook), "EmptyHook", "EmptyOrig");
                Patch(typeof(JuiceKeggerParty), "MakeEveryoneGoHome", new Type[] { typeof(Sim), typeof(Lot), typeof(List<Sim>) }, typeof(WspHomeHook), "GoHook", "GoOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The broadcast a speaker has is kept when it runs, is this stereo's, and no lost one had to be ended beside it.
        internal static bool WspKeep(bool runs, bool ours, bool plays, int lost) { return runs && ours && plays && lost == 0; }

        // Who goes home from a party in town: its guests, but nobody of the host's or the player's household.
        internal static bool WspGoes(bool guest, bool host, bool player) { return guest && !host && !player; }

        // ---- speakerghost ------------------------------------------------------------------------------------------------

        // The music broadcasts of this speaker that it no longer knows. Only the lot's list still holds them, and the save with it. A broken
        // or a haunted speaker has broadcasts of another kind too (RepairableComponent, GhostHunter): only a stereo's callback is music.
        static List<ReactionBroadcaster> WspLost(IPeripheralStereoSpeaker w)
        {
            List<ReactionBroadcaster> lost = new List<ReactionBroadcaster>();
            object saved = w.LotCurrent == null ? null : sWspSaved.GetValue(w.LotCurrent);
            List<ReactionBroadcaster> all = saved == null ? null : (List<ReactionBroadcaster>)sWspReactions.GetValue(saved);
            if (all != null)
                foreach (ReactionBroadcaster r in all)
                    if (r != null && object.ReferenceEquals(r.BroadcastingObject, w) && !object.ReferenceEquals(r, w.SoundBroadcaster) && r.OnEnterCallback != null && r.OnEnterCallback.Target is Stereo) lost.Add(r);
            return lost;
        }

        public class WspCasterHook
        {
            // Every music broadcast of a speaker is made here. EA writes the new one over the old one without ending it, and does not ask
            // whether the speaker is on. A running one is kept, as Stereo.SetBroadcaster does with the stereo's own.
            public void CasterHook(IPeripheralStereoSpeaker speaker)
            {
                try
                {
                    ReactionBroadcaster own = speaker.SoundBroadcaster;
                    bool runs = own != null && object.ReferenceEquals(own.BroadcastingObject, speaker), plays = speaker.IsOn && !speaker.IsBroken;
                    List<ReactionBroadcaster> lost = WspLost(speaker);
                    if ((runs || !plays || lost.Count > 0) && WspTry("speakerghost", kWspGhost))
                    {
                        foreach (ReactionBroadcaster r in lost) r.Dispose();
                        bool keep = WspKeep(runs, runs && own.OnEnterCallback != null && object.ReferenceEquals(own.OnEnterCallback.Target, this), plays, lost.Count);
                        if (runs && !keep) { own.Dispose(); speaker.SoundBroadcaster = null; }
                        WspDone(WspLost(speaker).Count == 0, kWspGhost);
                        if (keep || !plays) return;
                    }
                }
                catch (Exception e) { WspError("speakerghost", kWspGhost, e); }
                CasterOrig(speaker);
            }
            public void CasterOrig(IPeripheralStereoSpeaker speaker) { }
        }

        // ---- speakersparks, speakersilent --------------------------------------------------------------------------------

        static Stereo sWspAdding;  // the stereo a speaker is being added to: EA sets the speaker's StereoMaster only afterwards

        static bool WspPlays(Stereo s) { return s != null && !s.HasBeenDestroyed && s.IsTurnedOn() && !s.Repairable.Broken; }

        // The name ChangePlayingStation gives the speakers.
        static string WspMusic(Stereo s)
        {
            StereoStationData d = WspPlays(s) ? (StereoStationData)sWspStation.GetValue(s) : null;
            return d == null ? null : s.IsWired ? d.PlaylistNameForVirtualWired : d.PlaylistNameForVirtual;
        }

        public class WspStartHook
        {
            public void StartHook(string audioFilename)
            {
                WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                try
                {
                    // null = "what you played last": nothing for a new speaker, and the old station for one that comes from another stereo
                    if (audioFilename == null && w.IsOn && !w.IsBroken)
                    {
                        string now = WspMusic(sWspAdding != null ? sWspAdding : w.StereoMaster as Stereo);
                        if (now != null && now != (string)sWspFile.GetValue(w) && WspTry("speakersilent", kWspSilent)) { audioFilename = now; PatchCounters()[kWspSilent + 1]++; }
                    }
                }
                catch (Exception e) { WspError("speakersilent", kWspSilent, e); }
                try
                {
                    // The broken branch makes a new spark effect without ending the last one.
                    VisualEffect old = w.IsOn && w.IsBroken ? (VisualEffect)sWspSparksOf.GetValue(w) : null;
                    if (old != null && WspTry("speakersparks", kWspSparks))
                    {
                        old.Stop(VisualEffect.TransitionType.HardTransition);
                        old.Dispose();
                        sWspSparksOf.SetValue(w, null);
                        PatchCounters()[kWspSparks + 1]++;
                    }
                }
                catch (Exception e) { WspError("speakersparks", kWspSparks, e); }
                StartOrig(audioFilename);
            }
            public void StartOrig(string audioFilename) { }
        }

        public class WspAddHook
        {
            public void AddHook(IPeripheralStereoSpeaker toAdd)
            {
                Stereo s = (Stereo)(object)this, before = sWspAdding;
                int had = -1;
                try { had = ((List<IPeripheralStereoSpeaker>)sWspSpeakers.GetValue(s)).Count; }
                catch (Exception e) { WspError("speakersilent", kWspSilent, e); }
                sWspAdding = s;
                try { AddOrig(toAdd); }
                finally { sWspAdding = before; }
                try
                {
                    // The first speaker: the stereo still plays its list for a stereo without speakers. EA gives both the shared list at the
                    // next station change; here at once, so that the two don't play different songs.
                    string now = had == 0 && !s.IsCommunityVariant ? WspMusic(s) : null;
                    ObjectSound old = now == null ? null : (ObjectSound)sWspSound.GetValue(s);
                    if (old == null || !WspTry("speakersilent", kWspSilent)) return;
                    old.Stop();
                    old.Dispose();
                    ObjectSound sound = new ObjectSound(s.ObjectId, now);
                    sWspSound.SetValue(s, sound);
                    sound.StartLoop();
                    ((WspVoidFn)Bind(typeof(WspVoidFn), s, sWspGain))();
                    PatchCounters()[kWspSilent + 1]++;
                }
                catch (Exception e) { WspError("speakersilent", kWspSilent, e); }
            }
            public void AddOrig(IPeripheralStereoSpeaker toAdd) { }
        }

        public class WspResetHook
        {
            // EA's reset ends the sound and the broadcast of the speaker and starts only its notes again.
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                try
                {
                    WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                    Stereo s = w.StereoMaster as Stereo;
                    if (w.HasBeenDestroyed || !w.IsOn || w.IsBroken || w.SoundBroadcaster != null || WspMusic(s) == null || !WspTry("speakersilent", kWspSilent)) return;
                    s.SetPeripheralBroadcaster(w);
                    w.StartMusic(null);
                    WspDone(w.SoundBroadcaster != null, kWspSilent);
                }
                catch (Exception e) { WspError("speakersilent", kWspSilent, e); }
            }
            public void ResetOrig(object resetInformation) { }  // EA's type is protected
        }

        // ---- speakernostereo ---------------------------------------------------------------------------------------------

        public class WspRankHook
        {
            // EA gives the speakers of the lot its best stereo, and does nothing when none is left: they keep the one that was sold.
            public static void RankHook()
            {
                List<Lot> lots = null;
                try { lots = new List<Lot>((List<Lot>)sWspToRank.GetValue(null)); }
                catch (Exception e) { WspError("speakernostereo", kWspNoStereo, e); }
                RankOrig();
                if (lots == null) return;
                try
                {
                    foreach (Lot l in lots)
                    {
                        if (l == null || l.GetObjects<Stereo>().Length > 0) continue;
                        foreach (WallMountedSpeaker w in l.GetObjects<WallMountedSpeaker>())
                            if (w.StereoMaster != null && WspTry("speakernostereo", kWspNoStereo)) { w.StereoMaster = null; WspDone(w.StereoMaster == null, kWspNoStereo); }
                    }
                }
                catch (Exception e) { WspError("speakernostereo", kWspNoStereo, e); }
            }
            public static void RankOrig() { }
        }

        public class WspOnHook
        {
            // For a speaker that lost its stereo before the switch was on.
            public void OnHook()
            {
                try
                {
                    WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                    if (w.StereoMaster != null && w.StereoMaster.HasBeenDestroyed && WspTry("speakernostereo", kWspNoStereo)) { w.StereoMaster = null; WspDone(w.StereoMaster == null, kWspNoStereo); }
                }
                catch (Exception e) { WspError("speakernostereo", kWspNoStereo, e); }
                OnOrig();
            }
            public void OnOrig() { }
        }

        // ---- kegvenuehome ------------------------------------------------------------------------------------------------

        static JuiceKeggerParty sWspDry;  // the party whose keg is missing or empty, while its guests are sent home

        public class WspNoKegHook
        {
            public void NoKegHook()
            {
                sWspDry = (JuiceKeggerParty)(object)this;
                try { NoKegOrig(); }
                finally { sWspDry = null; }
            }
            public void NoKegOrig() { }
        }

        public class WspEmptyHook
        {
            public void EmptyHook()
            {
                sWspDry = (JuiceKeggerParty)(object)this;
                try { EmptyOrig(); }
                finally { sWspDry = null; }
            }
            public void EmptyOrig() { }
        }

        public class WspHomeHook
        {
            // EA takes everybody on the lot who is not at home and no service Sim. At the host's home that leaves the visitors; in town it is
            // everybody. The others are given to EA's body as "not to be sent home".
            public static void GoHook(Sim actor, Lot lot, List<Sim> simsToNotSendHome)
            {
                List<Sim> stay = simsToNotSendHome;
                try
                {
                    JuiceKeggerParty p = sWspDry;
                    if (p != null && lot != null && lot.IsCommunityLot && lot == p.Lot)
                    {
                        List<Sim> others = new List<Sim>();
                        foreach (Sim s in lot.GetSims())
                            if (s != null && !WspGoes(p.Guests.Contains(s), s == p.Host || p.OtherHosts.Contains(s), s.IsSelectable || s.Household != null && s.Household == Household.ActiveHousehold)) others.Add(s);
                        if (others.Count > 0 && WspTry("kegvenuehome", kWspKeg))
                        {
                            if (simsToNotSendHome != null) others.AddRange(simsToNotSendHome);
                            stay = others;
                            PatchCounters()[kWspKeg + 1]++;
                        }
                    }
                }
                catch (Exception e) { WspError("kegvenuehome", kWspKeg, e); stay = simsToNotSendHome; }
                GoOrig(actor, lot, stay);
            }
            public static void GoOrig(Sim actor, Lot lot, List<Sim> simsToNotSendHome) { }
        }
    }
}
