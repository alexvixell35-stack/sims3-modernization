using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Performers and their crowd (docs/8603). Eight switches, all ON by default. No tuning value changes. [verified,
    // decompiled]. Counters are would / fixed / errors.
    //
    //   crowdsong        [73090-73092] the crowd is happy when a singer sings the song it asked for
    //   crowdmime        [73093-73095] the mime's human statue counts as that, not as the magician's box trick
    //   levitatemeter    [73096-73098] levitating a volunteer counts for the crowd like every other trick
    //   heckleonce       [73099-73101] a heckle stops counting when it is over, not at the end of the career
    //   singerguitar     [73102-73104] a singer who is cut off gets the guitar back and leaves the stage kit
    //   singagramkids    [73105-73107] children get the sing-a-gram gifts that are meant for children
    //   tipsjig          [73108-73110] a performance that did not find its place leaves no invisible blocker
    //   showidle         [73111-73113] a performer for whom no act was found is asked again
    public static partial class Fixes
    {
        const int kScrSong = 73090, kScrMime = 73093, kScrLift = 73096, kScrHeckle = 73099, kScrGuitar = 73102, kScrGift = 73105, kScrJig = 73108, kScrIdle = 73111;
        const BindingFlags kScrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ScrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ScrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ScrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ScrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sScrSongNow = typeof(SingerCareer).GetField("mCurrentSong", kScrAll), sScrGuitarNow = typeof(SingerCareer).GetField("mGuitar", kScrAll);
        static readonly MethodInfo sScrFits = typeof(ShowStage).GetMethod("TrickSatisifiesCategory", kScrAll);
        static readonly FieldInfo sScrTrick = typeof(MagicianCareer.MagicianSocialTricks).GetField("mTrickType", kScrAll);
        static readonly FieldInfo sScrHeld = typeof(SingerCareer.PerformSong).GetField("mGuitar", kScrAll);
        static readonly FieldInfo sScrGifts = typeof(SingerCareer).GetField("mGifts", kScrAll), sScrListener = typeof(SingerCareer.SingAGram).GetField("mListener", kScrAll);
        static readonly Type sScrShow = typeof(ShowStage).GetNestedType("PerformTheShow", kScrAll);
        static readonly FieldInfo sScrAlarm = typeof(ShowStage).GetField("mShowAutonomyAlarm", kScrAll), sScrIdling = sScrShow != null ? sScrShow.GetField("mIdling", kScrAll) : null;
        static readonly MethodInfo sScrQueue = sScrShow != null ? sScrShow.GetMethod("QueueAutonomousStageInteraction", kScrAll) : null;

        static void ApplyShowCrowd()
        {
            bool song = ShortcutOn("crowdsong") && ScrHave("crowdsong", sScrSongNow, "SingerCareer.mCurrentSong") && ScrHave("crowdsong", sScrGuitarNow, "SingerCareer.mGuitar") && ScrHave("crowdsong", sScrFits, "ShowStage.TrickSatisifiesCategory");
            bool mime = ShortcutOn("crowdmime") && ScrHave("crowdmime", sScrFits, "ShowStage.TrickSatisifiesCategory");
            if (song) Patch(typeof(ShowStage), "TrickSatisifiesCategory", new Type[] { typeof(PerformanceTricks) }, typeof(ScrFitsHook), "FitsHook", "FitsOrig");  // for crowdsong
            if (song || mime) Patch(typeof(ShowStage), "PerformanceTrickPerformed", new Type[] { typeof(PerformanceTricks) }, typeof(ScrDoneHook), "DoneHook", "DoneOrig");  // for crowdsong
            if (ShortcutOn("levitatemeter") && ScrHave("levitatemeter", sScrTrick, "MagicianSocialTricks.mTrickType"))
                Patch(typeof(MagicianCareer.MagicianSocialTricks), "Run", Type.EmptyTypes, typeof(ScrLiftHook), "RunHook", "RunOrig");
            if (ShortcutOn("heckleonce"))
                Patch(typeof(PerformanceCareer), "get_ChanceOfHeckleFail", Type.EmptyTypes, typeof(ScrHeckleHook), "ChanceHook", "ChanceOrig");
            if (ShortcutOn("singerguitar") && ScrHave("singerguitar", sScrHeld, "PerformSong.mGuitar"))
                Patch(typeof(SingerCareer.PerformSong), "Cleanup", Type.EmptyTypes, typeof(ScrGuitarHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("singagramkids") && ScrHave("singagramkids", sScrGifts, "SingerCareer.mGifts") && ScrHave("singagramkids", sScrListener, "SingAGram.mListener"))
                Patch(typeof(SingerCareer.SingAGram), "PutGiftInTargetInventory", Type.EmptyTypes, typeof(ScrGiftHook), "GiftHook", "GiftOrig");
            if (ShortcutOn("tipsjig"))
                Patch(typeof(PerformanceCareer), "CareerRouteToPerformanceJig", new Type[] { typeof(SocialJigOnePerson).MakeByRefType(), typeof(Sim), typeof(string), typeof(Slot) }, typeof(ScrJigHook), "RouteHook", "RouteOrig");
            if (ShortcutOn("showidle") && ScrHave("showidle", sScrQueue, "PerformTheShow.QueueAutonomousStageInteraction") && ScrHave("showidle", sScrAlarm, "ShowStage.mShowAutonomyAlarm") && ScrHave("showidle", sScrIdling, "PerformTheShow.mIdling"))
                Patch(sScrShow, "QueueAutonomousStageInteraction", Type.EmptyTypes, typeof(ScrIdleHook), "QueueHook", "QueueOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // What a song that begins counts as: the wish for a guitar if there is one, else its kind.
        internal static PerformanceTricks ScrSong(PerformanceTricks asked, PerformanceTricks song, bool guitar)
        {
            return asked == PerformanceTricks.PerformSongWithGuitar && guitar ? asked : song;
        }

        // Is a performer to be asked again? Nothing is queued, nothing is planned, and the show stands still.
        internal static bool ScrStill(bool performing, bool idling, bool planned, int queued) { return performing && idling && !planned && queued <= 1; }

        // ---- crowdsong, crowdmime ------------------------------------------------------------------------------------------

        delegate bool ScrFitsFn(PerformanceTricks trick);

        public class ScrFitsHook
        {
            public bool FitsHook(PerformanceTricks trick)
            {
                bool r = FitsOrig(trick);
                // two song kinds the crowd can ask for are in none of EA's groups
                PerformanceTricks asked = ((ShowStage)(object)this).TrickToPerformForReward;
                return r || (trick == asked && (asked == PerformanceTricks.Disco || asked == PerformanceTricks.Boonitz) && ShortcutOn("crowdsong"));
            }
            public bool FitsOrig(PerformanceTricks trick) { return false; }
        }

        public class ScrDoneHook
        {
            public void DoneHook(PerformanceTricks trick)
            {
                PerformanceTricks as_ = trick;
                try
                {
                    ShowStage s = (ShowStage)(object)this;
                    PerformanceTricks asked = s.TrickToPerformForReward;
                    Sim p = s.PerformingSim;
                    if (p != null && asked != PerformanceTricks.Invalid)
                    {
                        SingerCareer singer = p.Occupation as SingerCareer;
                        string sw = null;
                        int would = 0;
                        // the meter hears of the parts of a song, never of the song: its first part stands for it here
                        if (singer != null && trick == PerformanceTricks.Intro) { as_ = ScrSong(asked, SingerCareer.GetPerformanceTricksFromSongType((SingerSongType)sScrSongNow.GetValue(singer)), sScrGuitarNow.GetValue(singer) != null); sw = "crowdsong"; would = kScrSong; }
                        // the mime reports the name of the magician's trick with the box
                        else if (p.Occupation is PerformanceArtistCareer && trick == PerformanceTricks.TheHumanStatue) { as_ = PerformanceTricks.PerformMimeHumanStatue; sw = "crowdmime"; would = kScrMime; }
                        if (sw != null)
                        {
                            bool fits = as_ == asked || (p.IsSelectable && ((ScrFitsFn)Bind(typeof(ScrFitsFn), s, sScrFits))(as_));
                            if (!fits || !ScrTry(sw, would)) as_ = trick;
                            else { DoneOrig(as_); ScrDone(s.TrickToPerformForReward == PerformanceTricks.Invalid, would); return; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrSong + 2]++; }
                DoneOrig(as_);
            }
            public void DoneOrig(PerformanceTricks trick) { }
        }

        // ---- levitatemeter -------------------------------------------------------------------------------------------------

        public class ScrLiftHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    MagicianCareer.MagicianSocialTricks i = (MagicianCareer.MagicianSocialTricks)(object)this;
                    PerformanceCareer job = i.Actor.OccupationAsPerformanceCareer;
                    if (!i.StandardExitCalled || job == null || !job.IsPerformingAShow || i.Actor.PerformanceMeter == null || (MagicianCareer.MagicianSocialTrickTypes)sScrTrick.GetValue(i) != MagicianCareer.MagicianSocialTrickTypes.LevitateSim || !ScrTry("levitatemeter", kScrLift)) return r;
                    PerformanceMeter.AddPerformanceProgress(i.Actor, r ? PerformanceCareer.PerformanceTrick.kTrickBonus : 0f - PerformanceCareer.PerformanceTrick.kTrickPenalty, PerformanceTricks.LevitateOther, i.Autonomous);
                    ScrDone(true, kScrLift);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrLift + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- heckleonce ----------------------------------------------------------------------------------------------------

        public class ScrHeckleHook
        {
            public float ChanceHook()
            {
                try
                {
                    PerformanceCareer c = (PerformanceCareer)(object)this;
                    // EA sets both marks at the heckle and takes down only the one of the Sim, after the cooldown or the show
                    if (c.FeelingHeckled && c.OwnerSim != null && !c.OwnerSim.Heckled && ScrTry("heckleonce", kScrHeckle)) { c.FeelingHeckled = false; ScrDone(!c.FeelingHeckled, kScrHeckle); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrHeckle + 2]++; }
                return ChanceOrig();
            }
            public float ChanceOrig() { return 0f; }
        }

        // ---- singerguitar --------------------------------------------------------------------------------------------------

        public class ScrGuitarHook
        {
            public void CleanupHook()
            {
                try
                {
                    SingerCareer.PerformSong i = (SingerCareer.PerformSong)(object)this;
                    Sim a = i.InstanceActor;
                    SingerCareer job = a != null && !a.HasBeenDestroyed ? a.Occupation as SingerCareer : null;
                    if (job != null && i.StandardEntryCalled && !i.StandardExitCalled)
                    {
                        IGameObject g = sScrHeld.GetValue(i) as IGameObject;
                        bool lost = g != null && !g.HasBeenDestroyed && !g.InInventory;
                        if ((lost || g == null) && ScrTry("singerguitar", kScrGuitar)) { i.CleanupStageAndInstruments(job); ScrDone(g == null || g.InInventory, kScrGuitar); }  // EA's own, as at the end of a song
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrGuitar + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- singagramkids -------------------------------------------------------------------------------------------------

        public class ScrGiftHook
        {
            public void GiftHook()
            {
                try
                {
                    Sim to = sScrListener.GetValue(this) as Sim;
                    if (to != null && to.SimDescription.ChildOrBelow)
                    {
                        // EA asks the singer's age. One draw from the whole list: a gift for children is given here, for all others EA draws
                        XmlDbRow[] rows = ((XmlDbTable)sScrGifts.GetValue(null)).Rows.ToArray();
                        XmlDbRow row = rows[RandomUtil.GetInt(rows.Length - 1)];
                        if (row["Target"] == "Kids" && row["ObjectList"] != "BookSkill" && ScrTry("singagramkids", kScrGift))
                        {
                            IGameObject g = GlobalFunctions.CreateObjectOutOfWorld(row["ObjectList"], row["Game"] == "EP6" ? ProductVersion.EP6 : ProductVersion.BaseGame);
                            bool given = to.Inventory.TryToAdd(g);
                            if (!given && g != null) g.Destroy();
                            ScrDone(given, kScrGift);
                            if (given) return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrGift + 2]++; }
                GiftOrig();
            }
            public void GiftOrig() { }
        }

        // ---- tipsjig -------------------------------------------------------------------------------------------------------

        public class ScrJigHook
        {
            public static bool RouteHook(out SocialJigOnePerson jig, Sim actor, string jigName, Slot slotName)
            {
                jig = null;
                bool ok = false;
                try { ok = RouteOrig(out jig, actor, jigName, slotName); }
                finally
                {
                    // two of the callers forget the place when the walk to it fails; the others destroy it in their Cleanup
                    if (!ok && jig != null && !jig.HasBeenDestroyed && ScrTry("tipsjig", kScrJig)) { jig.Destroy(); ScrDone(true, kScrJig); jig = null; }  // the engine marks it as gone only later, so HasBeenDestroyed still says no here
                }
                return ok;
            }
            public static bool RouteOrig(out SocialJigOnePerson jig, Sim actor, string jigName, Slot slotName) { jig = null; return false; }
        }

        // ---- showidle ------------------------------------------------------------------------------------------------------

        public class ScrIdleHook
        {
            public void QueueHook()
            {
                QueueOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    ShowStage s = (ShowStage)i.Target;
                    Sim a = i.InstanceActor;
                    if (s == null || a == null || a.HasBeenDestroyed || !ScrStill(s.PerformingSim == a, (bool)sScrIdling.GetValue(this), (AlarmHandle)sScrAlarm.GetValue(s) != AlarmHandle.kInvalidHandle, a.InteractionQueue.Count) || a.HasExitReason(ExitReason.CanceledByScript)
                        || !ScrTry("showidle", kScrIdle)) return;
                    // EA plans the next look only when the idling begins, and it has begun already
                    sScrAlarm.SetValue(s, s.AddAlarm(ShowStage.AmountToWaitBeforePushingAutonomousAction, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), this, sScrQueue), "ShowStage:QueueAutonomousStageInteraction", AlarmType.AlwaysPersisted));
                    ScrDone((AlarmHandle)sScrAlarm.GetValue(s) != AlarmHandle.kInvalidHandle, kScrIdle);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kScrIdle + 2]++; }
            }
            public void QueueOrig() { }
        }
    }
}
