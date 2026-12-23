using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Instruments, song sheets and reading to sleep (docs/8204). Six switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   lasttip          [69100-69102] a watcher who decided to tip does it when the music stops
    //   harpcolorkeep    [69103-69105] the laser harp keeps the colours its owner picked
    //   jamstereofree    [69106-69108] community stereos play again when the player who silenced them is gone
    //   violinsoundstop  [69109-69111] the Store violin falls silent when its player is cut off
    //   readsleepgain    [69112-69114] a child stops learning when the reading at the bed is cut off
    //   sheetrelearn     [69115-69117] a song whose lesson was cut off at the very end can be learned from its sheet
    public static partial class Fixes
    {
        const int kHmuTip = 69100, kHmuHarp = 69103, kHmuStereo = 69106, kHmuViolin = 69109, kHmuSleep = 69112, kHmuSheet = 69115;
        const BindingFlags kHmuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HmuDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HmuTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HmuDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HmuHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sHmuJammers = typeof(StereoCommunity).GetField("mNumJammersInRoom", kHmuAll);
        static readonly Type sHmuPlay = typeof(Sims3.Store.Objects.Violin).GetNestedType("Play", kHmuAll), sHmuBedRead = typeof(Bed).GetNestedType("Bed_ReadToSleep", kHmuAll);
        static readonly FieldInfo sHmuViolinSound = typeof(Sims3.Store.Objects.Violin).GetField("mSoundHandle", kHmuAll);
        delegate bool HmuTipFn(Sim tipper, Sim player, int moneyPerLevel, int moneyPerComposition);

        static void ApplyHobbyMusic()
        {
            if (ShortcutOn("lasttip"))
                Patch(typeof(MusicalInstrument), "RemoveWatcher", Type.EmptyTypes, typeof(HmuTipHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("harpcolorkeep"))
                Patch(typeof(LaserHarp), "OnStartup", Type.EmptyTypes, typeof(HmuHarpHook), "StartHook", "StartOrig");
            if (ShortcutOn("jamstereofree") && HmuHave("jamstereofree", sHmuJammers, "StereoCommunity.mNumJammersInRoom"))
                Patch(typeof(StereoCommunity), "AutoTurnOnOffEnabled", Type.EmptyTypes, typeof(HmuStereoHook), "MayHook", "MayOrig");
            if (ShortcutOn("violinsoundstop") && HmuHave("violinsoundstop", sHmuPlay, "Violin+Play") && HmuHave("violinsoundstop", sHmuViolinSound, "Violin.mSoundHandle"))
                Patch(sHmuPlay, "Cleanup", Type.EmptyTypes, typeof(HmuViolinHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("readsleepgain") && HmuHave("readsleepgain", sHmuBedRead, "Bed+Bed_ReadToSleep"))
                Patch(sHmuBedRead, "Cleanup", Type.EmptyTypes, typeof(HmuSleepHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("sheetrelearn"))
                Patch(typeof(ReadBookData), "HasSimFinishedBook", new Type[] { typeof(Sim), typeof(string) }, typeof(HmuSheetHook), "DoneHook", "DoneOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this watcher owe a tip? status is EA's Tipping: 0 no tip, 1 will tip, 2 has tipped.
        internal static bool HmuOwes(int status, bool mayTip, bool playerThere) { return status == 1 && mayTip && playerThere; }

        // Is the stereo held silent by nobody?
        internal static bool HmuForgotten(int count, bool somebodyPlays, bool otherStereoOn) { return count > 0 && !somebodyPlays && !otherStereoOn; }

        // Was a song read to the end but never taught?
        internal static bool HmuUntaught(bool finished, bool knowsSong, bool learningNow) { return finished && !knowsSong && !learningNow; }

        // ---- lasttip ----------------------------------------------------------------------------------------------------

        static FieldInfo HmuField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kHmuAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        public class HmuTipHook
        {
            // EA calls this in the watcher's own task when the watching ends, just before the last reactions; the performer waits for
            // the watchers with the tip jar still out. ExitAndTip(false), written for this moment, is never called.
            public void LeaveHook()
            {
                LeaveOrig();
                try { HmuLastTip((MusicalInstrument)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuTip + 2]++; }
            }
            public void LeaveOrig() { }
        }

        static void HmuLastTip(MusicalInstrument m)
        {
            Sim a = GameObject.GetObject<Sim>(Simulator.CurrentTask);
            InteractionInstance i = a != null ? a.CurrentInteraction : null;
            if (!(i is IWatchTipInteraction) || i.Target != m || (a.ExitReason & ~ExitReason.Finished) != ExitReason.None) return;  // cancelled, or called to something else: he goes
            Type t = i.GetType();
            FieldInfo status = HmuField(t, "mTippingStatus"), may = HmuField(t, "mTryToTip"), from = HmuField(t, "mPlayer"), playing = HmuField(t, "mPlayInstance");
            if (status == null || may == null || from == null || playing == null) { PatchCounters()[kHmuTip + 2]++; return; }
            Sim player = from.GetValue(i) as Sim;
            if (!HmuOwes(Convert.ToInt32(status.GetValue(i)), (bool)may.GetValue(i), player != null && playing.GetValue(i) != null)) return;
            object tuning = t.GetProperty("Tuning", kHmuAll).GetValue(i, null);
            MethodInfo give = null;
            for (Type o = m.GetType(); o != null && give == null; o = o.BaseType) give = o.GetMethod("GiveTip", kHmuAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Sim), typeof(Sim), typeof(int), typeof(int) }, null);
            if (give == null || give.IsAbstract || !HmuTry("lasttip", kHmuTip)) return;
            // EA's ExitAndTip, with the watch pose taken up again for EA's own ending
            i.AnimateSim(a.HasTrait(TraitNames.Insane) ? "FinishSad" : "FinishHappy");
            i.AnimateSim("AfterWatch");
            ExitReason had = a.ExitReason;
            a.ClearExitReasons();  // else the walk to the jar ends at once
            bool tipped = ((HmuTipFn)Bind(typeof(HmuTipFn), m, give))(a, player, (int)tuning.GetType().GetField("MoneyPerLevel").GetValue(tuning), (int)tuning.GetType().GetField("MoneyPerCompositionPlayed").GetValue(tuning));
            a.AddExitReason(had);
            status.SetValue(i, Enum.ToObject(status.FieldType, tipped ? 2 : 0));
            i.AnimateSim("Watch");
            if (tipped) HmuDone(true, kHmuTip);  // no way to the jar: no tip, as in EA's code
        }

        // ---- harpcolorkeep ----------------------------------------------------------------------------------------------

        public class HmuHarpHook
        {
            public void StartHook()
            {
                LaserHarp h = (LaserHarp)(object)this;
                Vector3 beam = h.LaserColor, idle = h.LaserIdleColor;
                StartOrig();  // sets orange and green
                try
                {
                    bool any = beam.LengthSqr() > 0f || idle.LengthSqr() > 0f;  // a new harp has none yet
                    if (!any || (beam - h.LaserColor).LengthSqr() + (idle - h.LaserIdleColor).LengthSqr() < 0.0001f || !HmuTry("harpcolorkeep", kHmuHarp)) return;
                    h.LaserColor = beam;
                    h.LaserIdleColor = idle;
                    HmuDone((beam - h.LaserColor).LengthSqr() < 0.0001f, kHmuHarp);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuHarp + 2]++; }
            }
            public void StartOrig() { }
        }

        // ---- jamstereofree ----------------------------------------------------------------------------------------------

        public class HmuStereoHook
        {
            public bool MayHook()
            {
                try
                {
                    StereoCommunity s = (StereoCommunity)(object)this;
                    int n = (int)sHmuJammers.GetValue(s);
                    Lot l = s.LotCurrent;
                    if (n > 0 && l != null && !l.IsWorldLot)
                    {
                        bool plays = false, on = false;
                        foreach (Sim a in l.GetSims()) if (HmuPlays(a)) { plays = true; break; }
                        // a stereo of another kind silences them too (Stereo.ToggleCommunityStereos)
                        if (!plays) foreach (Stereo o in l.GetObjects<Stereo>()) if (!(o is StereoCommunity) && o.TurnedOn) { on = true; break; }
                        if (HmuForgotten(n, plays, on) && HmuTry("jamstereofree", kHmuStereo))
                        {
                            sHmuJammers.SetValue(s, 0);
                            HmuDone((int)sHmuJammers.GetValue(s) == 0, kHmuStereo);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuStereo + 2]++; }
                return MayOrig();
            }
            public bool MayOrig() { return false; }
        }

        // EA has two interfaces of this name
        static bool HmuIsPlay(InteractionInstance i) { return i is MusicalInstrument.IPlayInstrumentInteraction || i is Sims3.Gameplay.Interfaces.IPlayInstrumentInteraction; }

        static bool HmuPlays(Sim a)
        {
            if (a == null || a.InteractionQueue == null) return false;
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (HmuIsPlay(i)) return true;
            return HmuIsPlay(a.CurrentInteraction);
        }

        // ---- violinsoundstop --------------------------------------------------------------------------------------------

        // Pure: may this order's Cleanup stop the sound? EA starts it only after the order's StandardEntry. (Not mPlayingSim: EA's
        // Cleanup of a waiting order clears that field too.)
        internal static bool HmuViolinHeld(bool entered) { return entered; }

        public class HmuViolinHook
        {
            public void CleanupHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    // an order that waits in the queue and is cancelled holds nothing: the sound is the running player's
                    GameObject v = HmuViolinHeld(i.StandardEntryCalled) ? i.Target as GameObject : null;
                    ObjectSound s = v != null ? sHmuViolinSound.GetValue(v) as ObjectSound : null;  // null after a finished piece
                    if (s != null && HmuTry("violinsoundstop", kHmuViolin))
                    {
                        s.Stop();
                        sHmuViolinSound.SetValue(v, null);
                        HmuDone(sHmuViolinSound.GetValue(v) == null, kHmuViolin);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuViolin + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- readsleepgain ----------------------------------------------------------------------------------------------

        public class HmuSleepHook
        {
            public void CleanupHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                bool cut = i.StandardEntryCalled && !i.StandardExitCalled;  // reading had begun and did not end by itself
                Sim child = i.Target as Sim;
                CleanupOrig();
                if (!cut) return;
                try
                {
                    if (child == null || child.HasBeenDestroyed || child.SkillManager == null) return;
                    // in bed and read to: the only skill gain it can have is the book's
                    foreach (Skill s in new List<Skill>(child.SkillManager.List))
                    {
                        if (s == null || s.SkillGainRate <= 0f || !HmuTry("readsleepgain", kHmuSleep)) continue;
                        child.SkillManager.StopSkillGain(s.Guid);
                        HmuDone(s.SkillGainRate <= 0f, kHmuSleep);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuSleep + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- sheetrelearn -----------------------------------------------------------------------------------------------

        public class HmuSheetHook
        {
            public static bool DoneHook(Sim Actor, string bookID)
            {
                bool r = DoneOrig(Actor, bookID);
                if (!r) return false;
                try
                {
                    SheetMusicData d;
                    if (bookID == null || !BookData.SheetMusicDataList.TryGetValue(bookID, out d) || d.Composition == null) return r;
                    BandSkill k = Actor.SkillManager.GetElement(d.SkillName) as BandSkill;
                    if (k == null || !HmuUntaught(r, HmuKnows(k, d.Composition.AudioClip), HmuPlays(Actor)) || !HmuTry("sheetrelearn", kHmuSheet)) return r;
                    Actor.ReadBookDataList[bookID].TimesRead = 0;  // read again, learned this time
                    HmuDone(!DoneOrig(Actor, bookID), kHmuSheet);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHmuSheet + 2]++; }
                return r;
            }
            public static bool DoneOrig(Sim Actor, string bookID) { return false; }
        }

        static bool HmuKnows(BandSkill k, string clip)
        {
            if (k.KnownCompositions != null) foreach (Sims3.Gameplay.Skills.Guitar.Composition c in k.KnownCompositions) if (c != null && c.AudioClip == clip) return true;
            if (k.KnownMasterCompositions != null) foreach (Sims3.Gameplay.Skills.Guitar.Composition c in k.KnownMasterCompositions) if (c != null && c.AudioClip == clip) return true;
            return false;
        }
    }
}
