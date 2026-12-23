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
        const int kWspqGhost = 115763, kWspqSparks = 115766, kWspqSilent = 115769, kWspqKeg = 115772, kWspqNoStereo = 115775;
        const BindingFlags kWspqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void WspqVoidFn();

        static readonly FieldInfo sWspqSparksOf = typeof(WallMountedSpeaker).GetField("mBrokenVfxHandle", kWspqAll);
        static readonly FieldInfo sWspqFile = typeof(WallMountedSpeaker).GetField("mAudioFilename", kWspqAll);
        static readonly FieldInfo sWspqStation = typeof(Stereo).GetField("mPlayingStationsData", kWspqAll);
        static readonly FieldInfo sWspqSound = typeof(Stereo).GetField("mSoundHandle", kWspqAll);
        static readonly FieldInfo sWspqSpeakers = typeof(Stereo).GetField("mAdditionalSpeakers", kWspqAll);
        static readonly FieldInfo sWspqToRank = typeof(Stereo).GetField("mLotsToRank", kWspqAll);
        static readonly MethodInfo sWspqGain = typeof(Stereo).GetMethod("SetGainOnSoundObject", kWspqAll);
        static readonly FieldInfo sWspqSaved = typeof(Lot).GetField("mSavedData", kWspqAll);
        static readonly FieldInfo sWspqReactions = sWspqSaved == null ? null : sWspqSaved.FieldType.GetField("mReactions", kWspqAll);

        static bool WspqTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WspqDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static void WspqError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplySpeakers()
        {
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            bool ghost = ShortcutOn("speakerghost"), sparks = ShortcutOn("speakersparks"), silent = ShortcutOn("speakersilent"), none = ShortcutOn("speakernostereo");
            Type[] speaker = { typeof(IPeripheralStereoSpeaker) };
            if (ghost)
                Patch(typeof(Stereo), "SetPeripheralBroadcaster", speaker, typeof(WspqCasterHook), "CasterHook", "CasterOrig");
            if (sparks || silent)
                Patch(typeof(WallMountedSpeaker), "StartMusic", new Type[] { typeof(string) }, typeof(WspqStartHook), "StartHook", "StartOrig");
            if (silent)
            {
                Patch(typeof(Stereo), "AddPeripheralStereoSpeaker", speaker, typeof(WspqAddHook), "AddHook", "AddOrig");
                Patch(typeof(WallMountedSpeaker), "DoReset", new Type[] { typeof(GameObject).GetNestedType("ResetInformation", nested) }, typeof(WspqResetHook), "ResetHook", "ResetOrig");
            }
            if (none)
            {
                Patch(typeof(Stereo), "RankStereosInLot", Type.EmptyTypes, typeof(WspqRankHook), "RankHook", "RankOrig");
                Patch(typeof(WallMountedSpeaker), "TurnOn", Type.EmptyTypes, typeof(WspqOnHook), "OnHook", "OnOrig");
            }
            if (ShortcutOn("kegvenuehome"))
            {
                Patch(typeof(JuiceKeggerParty), "NoKegReaction", Type.EmptyTypes, typeof(WspqNoKegHook), "NoKegHook", "NoKegOrig");
                Patch(typeof(JuiceKeggerParty), "EmptyKegSimsLeave", Type.EmptyTypes, typeof(WspqEmptyHook), "EmptyHook", "EmptyOrig");
                Patch(typeof(JuiceKeggerParty), "MakeEveryoneGoHome", new Type[] { typeof(Sim), typeof(Lot), typeof(List<Sim>) }, typeof(WspqHomeHook), "GoHook", "GoOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The broadcast a speaker has is kept when it runs, is this stereo's, and no lost one had to be ended beside it.
        internal static bool WspqKeep(bool runs, bool ours, bool plays, int lost) { return runs && ours && plays && lost == 0; }

        // Who goes home from a party in town: its guests, but nobody of the host's or the player's household.
        internal static bool WspqGoes(bool guest, bool host, bool player) { return guest && !host && !player; }

        // ---- speakerghost ------------------------------------------------------------------------------------------------

        // The music broadcasts of this speaker that it no longer knows. Only the lot's list still holds them, and the save with it. A broken
        // or a haunted speaker has broadcasts of another kind too (RepairableComponent, GhostHunter): only a stereo's callback is music.
        static List<ReactionBroadcaster> WspqLost(IPeripheralStereoSpeaker w)
        {
            List<ReactionBroadcaster> lost = new List<ReactionBroadcaster>();
            object saved = w.LotCurrent == null ? null : sWspqSaved.GetValue(w.LotCurrent);
            List<ReactionBroadcaster> all = saved == null ? null : (List<ReactionBroadcaster>)sWspqReactions.GetValue(saved);
            if (all != null)
                foreach (ReactionBroadcaster r in all)
                    if (r != null && object.ReferenceEquals(r.BroadcastingObject, w) && !object.ReferenceEquals(r, w.SoundBroadcaster) && r.OnEnterCallback != null && r.OnEnterCallback.Target is Stereo) lost.Add(r);
            return lost;
        }

        public class WspqCasterHook
        {
            // Every music broadcast of a speaker is made here. EA writes the new one over the old one without ending it, and does not ask
            // whether the speaker is on. A running one is kept, as Stereo.SetBroadcaster does with the stereo's own.
            public void CasterHook(IPeripheralStereoSpeaker speaker)
            {
                try
                {
                    ReactionBroadcaster own = speaker.SoundBroadcaster;
                    bool runs = own != null && object.ReferenceEquals(own.BroadcastingObject, speaker), plays = speaker.IsOn && !speaker.IsBroken;
                    List<ReactionBroadcaster> lost = WspqLost(speaker);
                    if ((runs || !plays || lost.Count > 0) && WspqTry("speakerghost", kWspqGhost))
                    {
                        foreach (ReactionBroadcaster r in lost) r.Dispose();
                        bool keep = WspqKeep(runs, runs && own.OnEnterCallback != null && object.ReferenceEquals(own.OnEnterCallback.Target, this), plays, lost.Count);
                        if (runs && !keep) { own.Dispose(); speaker.SoundBroadcaster = null; }
                        WspqDone(WspqLost(speaker).Count == 0, kWspqGhost);
                        if (keep || !plays) return;
                    }
                }
                catch (Exception e) { WspqError("speakerghost", kWspqGhost, e); }
                CasterOrig(speaker);
            }
            public void CasterOrig(IPeripheralStereoSpeaker speaker) { }
        }

        // ---- speakersparks, speakersilent --------------------------------------------------------------------------------

        static Stereo sWspqAdding;  // the stereo a speaker is being added to: EA sets the speaker's StereoMaster only afterwards

        static bool WspqPlays(Stereo s) { return s != null && !s.HasBeenDestroyed && s.IsTurnedOn() && !s.Repairable.Broken; }

        // The name ChangePlayingStation gives the speakers.
        static string WspqMusic(Stereo s)
        {
            StereoStationData d = WspqPlays(s) ? (StereoStationData)sWspqStation.GetValue(s) : null;
            return d == null ? null : s.IsWired ? d.PlaylistNameForVirtualWired : d.PlaylistNameForVirtual;
        }

        public class WspqStartHook
        {
            public void StartHook(string audioFilename)
            {
                WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                try
                {
                    // null = "what you played last": nothing for a new speaker, and the old station for one that comes from another stereo
                    if (audioFilename == null && w.IsOn && !w.IsBroken)
                    {
                        string now = WspqMusic(sWspqAdding != null ? sWspqAdding : w.StereoMaster as Stereo);
                        if (now != null && now != (string)sWspqFile.GetValue(w) && WspqTry("speakersilent", kWspqSilent)) { audioFilename = now; PatchCounters()[kWspqSilent + 1]++; }
                    }
                }
                catch (Exception e) { WspqError("speakersilent", kWspqSilent, e); }
                try
                {
                    // The broken branch makes a new spark effect without ending the last one.
                    VisualEffect old = w.IsOn && w.IsBroken ? (VisualEffect)sWspqSparksOf.GetValue(w) : null;
                    if (old != null && WspqTry("speakersparks", kWspqSparks))
                    {
                        old.Stop(VisualEffect.TransitionType.HardTransition);
                        old.Dispose();
                        sWspqSparksOf.SetValue(w, null);
                        PatchCounters()[kWspqSparks + 1]++;
                    }
                }
                catch (Exception e) { WspqError("speakersparks", kWspqSparks, e); }
                StartOrig(audioFilename);
            }
            public void StartOrig(string audioFilename) { }
        }

        public class WspqAddHook
        {
            public void AddHook(IPeripheralStereoSpeaker toAdd)
            {
                Stereo s = (Stereo)(object)this, before = sWspqAdding;
                int had = -1;
                try { had = ((List<IPeripheralStereoSpeaker>)sWspqSpeakers.GetValue(s)).Count; }
                catch (Exception e) { WspqError("speakersilent", kWspqSilent, e); }
                sWspqAdding = s;
                try { AddOrig(toAdd); }
                finally { sWspqAdding = before; }
                try
                {
                    // The first speaker: the stereo still plays its list for a stereo without speakers. EA gives both the shared list at the
                    // next station change; here at once, so that the two don't play different songs.
                    string now = had == 0 && !s.IsCommunityVariant ? WspqMusic(s) : null;
                    ObjectSound old = now == null ? null : (ObjectSound)sWspqSound.GetValue(s);
                    if (old == null || !WspqTry("speakersilent", kWspqSilent)) return;
                    old.Stop();
                    old.Dispose();
                    ObjectSound sound = new ObjectSound(s.ObjectId, now);
                    sWspqSound.SetValue(s, sound);
                    sound.StartLoop();
                    ((WspqVoidFn)Bind(typeof(WspqVoidFn), s, sWspqGain))();
                    PatchCounters()[kWspqSilent + 1]++;
                }
                catch (Exception e) { WspqError("speakersilent", kWspqSilent, e); }
            }
            public void AddOrig(IPeripheralStereoSpeaker toAdd) { }
        }

        public class WspqResetHook
        {
            // EA's reset ends the sound and the broadcast of the speaker and starts only its notes again.
            public void ResetHook(object resetInformation)
            {
                ResetOrig(resetInformation);
                try
                {
                    WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                    Stereo s = w.StereoMaster as Stereo;
                    if (w.HasBeenDestroyed || !w.IsOn || w.IsBroken || w.SoundBroadcaster != null || WspqMusic(s) == null || !WspqTry("speakersilent", kWspqSilent)) return;
                    s.SetPeripheralBroadcaster(w);
                    w.StartMusic(null);
                    WspqDone(w.SoundBroadcaster != null, kWspqSilent);
                }
                catch (Exception e) { WspqError("speakersilent", kWspqSilent, e); }
            }
            public void ResetOrig(object resetInformation) { }  // EA's type is protected
        }

        // ---- speakernostereo ---------------------------------------------------------------------------------------------

        public class WspqRankHook
        {
            // EA gives the speakers of the lot its best stereo, and does nothing when none is left: they keep the one that was sold.
            public static void RankHook()
            {
                List<Lot> lots = null;
                try { lots = new List<Lot>((List<Lot>)sWspqToRank.GetValue(null)); }
                catch (Exception e) { WspqError("speakernostereo", kWspqNoStereo, e); }
                RankOrig();
                if (lots == null) return;
                try
                {
                    foreach (Lot l in lots)
                    {
                        if (l == null || l.GetObjects<Stereo>().Length > 0) continue;
                        foreach (WallMountedSpeaker w in l.GetObjects<WallMountedSpeaker>())
                            if (w.StereoMaster != null && WspqTry("speakernostereo", kWspqNoStereo)) { w.StereoMaster = null; WspqDone(w.StereoMaster == null, kWspqNoStereo); }
                    }
                }
                catch (Exception e) { WspqError("speakernostereo", kWspqNoStereo, e); }
            }
            public static void RankOrig() { }
        }

        public class WspqOnHook
        {
            // For a speaker that lost its stereo before the switch was on.
            public void OnHook()
            {
                try
                {
                    WallMountedSpeaker w = (WallMountedSpeaker)(object)this;
                    if (w.StereoMaster != null && w.StereoMaster.HasBeenDestroyed && WspqTry("speakernostereo", kWspqNoStereo)) { w.StereoMaster = null; WspqDone(w.StereoMaster == null, kWspqNoStereo); }
                }
                catch (Exception e) { WspqError("speakernostereo", kWspqNoStereo, e); }
                OnOrig();
            }
            public void OnOrig() { }
        }

        // ---- kegvenuehome ------------------------------------------------------------------------------------------------

        static JuiceKeggerParty sWspqDry;  // the party whose keg is missing or empty, while its guests are sent home

        public class WspqNoKegHook
        {
            public void NoKegHook()
            {
                sWspqDry = (JuiceKeggerParty)(object)this;
                try { NoKegOrig(); }
                finally { sWspqDry = null; }
            }
            public void NoKegOrig() { }
        }

        public class WspqEmptyHook
        {
            public void EmptyHook()
            {
                sWspqDry = (JuiceKeggerParty)(object)this;
                try { EmptyOrig(); }
                finally { sWspqDry = null; }
            }
            public void EmptyOrig() { }
        }

        public class WspqHomeHook
        {
            // EA takes everybody on the lot who is not at home and no service Sim. At the host's home that leaves the visitors; in town it is
            // everybody. The others are given to EA's body as "not to be sent home".
            public static void GoHook(Sim actor, Lot lot, List<Sim> simsToNotSendHome)
            {
                List<Sim> stay = simsToNotSendHome;
                try
                {
                    JuiceKeggerParty p = sWspqDry;
                    if (p != null && lot != null && lot.IsCommunityLot && lot == p.Lot)
                    {
                        List<Sim> others = new List<Sim>();
                        foreach (Sim s in lot.GetSims())
                            if (s != null && !WspqGoes(p.Guests.Contains(s), s == p.Host || p.OtherHosts.Contains(s), s.IsSelectable || s.Household != null && s.Household == Household.ActiveHousehold)) others.Add(s);
                        if (others.Count > 0 && WspqTry("kegvenuehome", kWspqKeg))
                        {
                            if (simsToNotSendHome != null) others.AddRange(simsToNotSendHome);
                            stay = others;
                            PatchCounters()[kWspqKeg + 1]++;
                        }
                    }
                }
                catch (Exception e) { WspqError("kegvenuehome", kWspqKeg, e); stay = simsToNotSendHome; }
                GoOrig(actor, lot, stay);
            }
            public static void GoOrig(Sim actor, Lot lot, List<Sim> simsToNotSendHome) { }
        }
    }
}
