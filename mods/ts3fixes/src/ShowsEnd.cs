using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Gameplay.Interfaces;
using Sims3.UI;

namespace Ts3Fixes
{
    // showends, filmseen, contestbuzzer, showlamps, firebystander, deathwaits (docs/12711), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // showends: a player's concert or convention ends only in the performer's own order, after its loop. Is the performer reset or gone, the theatre or the stadium
    //   stays in that mode: no shows, no new concert. Here it is ended with EA's own call when somebody asks for a concert or convention, or when the next
    //   film, show or concert of the town is due, if nobody inside runs one of the three orders. The performer's job also stays "holds a convention" then, and he
    //   is never missing at work; that ends with it.
    // filmseen: the moodlet of a film comes also when the order was broken off inside. EA's later holo theatre asks for the end, as here.
    // contestbuzzer: who eats until the buzzer gets no tickets: the eating time is counted from a moment after the start, so it never reaches the full length.
    // showlamps: a show switches every lamp off "by hand", and EA's switching on afterwards does not take that back.
    // firebystander: during a firefighter emergency Death is held back for everybody on the lot, but called at the end only for Sims the job had trapped.
    // deathwaits: under water only drowning and sharks make the dead Sim a ghost; any other death is reaped again and again. And a stranger's grave is thrown away
    //   five minutes after the reaping, also while somebody still plays chess for him or a pet pleads for him.
    public static partial class Fixes
    {
        const int kShw = 123340, kFls = 123350, kCbz = 123360, kSlp = 123370, kFby = 123380, kDwt = 123390;  // each: would (off) / done (on) / errors

        static readonly FieldInfo sShwTheatre = typeof(Theatre).GetField("mCurShowType", kInstAll), sShwStadium = typeof(Stadium).GetField("mShowType", kInstAll);
        static readonly MethodInfo sShwEndT = typeof(Theatre).GetMethod("EndPlayerConcert", kInstAll), sShwEndC = typeof(Theatre).GetMethod("EndPlayerConvention", kInstAll),
            sShwEndS = typeof(Stadium).GetMethod("EndPlayerConcert", kInstAll);
        static readonly Type sCbzStand = CbzStandType(),
            sCbzEat = sCbzStand == null ? null : sCbzStand.GetNestedType("ParticipateInContest", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCbzEaters = sCbzStand == null ? null : sCbzStand.GetField("mEaters", kInstAll), sCbzState = CbzField("ContestFinishState"), sCbzFor = CbzField("TimeForAction"),
            sCbzPassed = CbzField("mTimeSinceContestStarted");
        static readonly FieldInfo sDwtGrave = typeof(GrimReaperSituation.ReapSoul).GetField("mGrave", kInstAll), sDwtSit = typeof(GrimReaperSituation.ReapSoul).GetField("mSituation", kInstAll);
        static readonly MethodInfo sDwtHandle = typeof(GrimReaperSituation.ReapSoul).GetMethod("HandleNPCGrave", kInstAll);

        static Type CbzStandType() { return typeof(Theatre).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand", false); }  // EA's class is internal
        static FieldInfo CbzField(string name) { return sCbzEat == null ? null : sCbzEat.GetField(name, kInstAll); }

        delegate void ShwVoid();

        static void ApplyShowsEnd()
        {
            World.OnWorldQuitEventHandler -= ShwWorldQuit;
            World.OnWorldQuitEventHandler += ShwWorldQuit;
            if (ShwHave("showends", sShwTheatre != null && sShwStadium != null && sShwEndT != null && sShwEndC != null && sShwEndS != null, "Theatre.mCurShowType, Stadium.mShowType or EndPlayerConcert"))
            {
                Type[] tip = new Type[] { typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(typeof(Theatre), "PerformConcertAllowed", tip, typeof(ShwTheatreHook), "ConcertHook", "ConcertOrig");
                Patch(typeof(Theatre), "PsychicConventionAllowed", tip, typeof(ShwTheatreHook), "PsychicHook", "PsychicOrig");
                Patch(typeof(Theatre), "GameConventionAllowed", tip, typeof(ShwTheatreHook), "GameHook", "GameOrig");
                Patch(typeof(Theatre), "StartMatinee", Type.EmptyTypes, typeof(ShwTheatreHook), "MatineeHook", "MatineeOrig");
                Patch(typeof(Theatre), "StartMoveORShow", Type.EmptyTypes, typeof(ShwTheatreHook), "EveningHook", "EveningOrig");
                Patch(typeof(Stadium), "PerformConcertAllowed", tip, typeof(ShwStadiumHook), "ConcertHook", "ConcertOrig");
                Patch(typeof(Stadium), "RollForConcert", Type.EmptyTypes, typeof(ShwStadiumHook), "RollHook", "RollOrig");
            }
            Patch(typeof(ShowVenue), "ApplyMovieBuff", new Type[] { typeof(ShowVenue.MovieGenres), typeof(Sim) }, typeof(FlsHook), "BuffHook", "BuffOrig");
            if (ShwHave("contestbuzzer", sCbzEaters != null && sCbzState != null && sCbzFor != null && sCbzPassed != null, "EatingContestStand.mEaters or a field of ParticipateInContest"))
                Patch(sCbzStand, "EndContest", Type.EmptyTypes, typeof(CbzHook), "EndHook", "EndOrig");
            Patch(typeof(ShowStage), "PostEvent", new Type[] { typeof(ShowEventType) }, typeof(SlpHook), "EventHook", "EventOrig");
            if (ShwHave("firebystander", sFgJobLot != null, "Job.Lot"))
                Patch(typeof(FireFightingJob), "CleanUpJob", Type.EmptyTypes, typeof(FbyHook), "CleanHook", "CleanOrig");
            if (ShwHave("deathwaits", sDwtGrave != null && sDwtSit != null && sDwtHandle != null, "ReapSoul.mGrave, mSituation or HandleNPCGrave"))
            {
                Patch(typeof(GrimReaperSituation.ReapSoul), "HandleNPCGrave", Type.EmptyTypes, typeof(DwtHook), "GraveHook", "GraveOrig");
                Patch(typeof(GrimReaperSituation.ReapSoul), "FinalizeDeath", Type.EmptyTypes, typeof(DwtHook), "FinalHook", "FinalOrig");
            }
        }

        static bool ShwHave(string sw, bool there, string what)
        {
            if (!there) AppliedLog().Add(sw + ": not found: " + what);
            return there;
        }

        static void ShwWorldQuit(object sender, EventArgs e) { sSlpLamps.Clear(); sDwtHeld.Clear(); }

        // ---- showends ------------------------------------------------------------------------------------------------

        static ShowVenue.ShowTypes ShwType(ShowVenue v) { return (ShowVenue.ShowTypes)(v is Theatre ? sShwTheatre : sShwStadium).GetValue(v); }

        static bool ShwPlayers(ShowVenue.ShowTypes t) { return t == ShowVenue.ShowTypes.kPlayerConcert || t == ShowVenue.ShowTypes.kPsychicConvention || t == ShowVenue.ShowTypes.kGameConvention; }

        // A performer who is in the building with one of the three orders. One who is still on the way has not begun (EA's StandardEntry comes inside, right
        // before the show starts); he must not stand for the show that hangs. The order and its state come back with a save.
        static bool ShwRuns(ShowVenue v)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                Interaction<Sim, ShowVenue> i = s.CurrentInteraction as Interaction<Sim, ShowVenue>;
                if (i == null || i.Target == null || !(i is ShowVenue.PerformConcert || i is ShowVenue.HoldPsychicConvention || i is ShowVenue.HoldGameConvention)) continue;
                // the parts of a combined building all stand on the world lot (docs/551): there only the part itself counts
                bool same = ReferenceEquals(i.Target, v) || (v.LotCurrent != null && !v.LotCurrent.IsWorldLot && i.Target.LotCurrent == v.LotCurrent);
                if (same && i.StandardEntryCalled) return true;
            }
            return false;
        }

        // EA clears this mark after the loop too. With it a Sim is never missing at work.
        static void ShwBackToWork()
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.CurrentInteraction is ShowVenue.HoldPsychicConvention || s.CurrentInteraction is ShowVenue.HoldGameConvention) continue;
                FortuneTellerCareer f = s.OccupationAsCareer as FortuneTellerCareer;
                if (f != null) f.IsHostingConvention = false;
                GameDeveloperCareer g = s.OccupationAsCareer as GameDeveloperCareer;
                if (g != null) g.IsHostingConvention = false;
            }
        }

        static void ShwFree(ShowVenue v)
        {
            int[] c = PatchCounters();
            try
            {
                ShowVenue.ShowTypes t = ShwType(v);
                if (!ShwPlayers(t) || ShwRuns(v)) return;
                if (!ShortcutOn("showends")) { c[kShw]++; return; }
                ((ShwVoid)Bind(typeof(ShwVoid), v, v is Stadium ? sShwEndS : t == ShowVenue.ShowTypes.kPlayerConcert ? sShwEndT : sShwEndC))();
                if (t != ShowVenue.ShowTypes.kPlayerConcert) ShwBackToWork();
                c[ShwPlayers(ShwType(v)) ? kShw + 2 : kShw + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kShw + 2]++; }
        }

        public class ShwTheatreHook
        {
            public bool ConcertHook(ref GreyedOutTooltipCallback tip) { ShwFree((ShowVenue)(object)this); return ConcertOrig(ref tip); }
            public bool ConcertOrig(ref GreyedOutTooltipCallback tip) { return false; }
            public bool PsychicHook(ref GreyedOutTooltipCallback tip) { ShwFree((ShowVenue)(object)this); return PsychicOrig(ref tip); }
            public bool PsychicOrig(ref GreyedOutTooltipCallback tip) { return false; }
            public bool GameHook(ref GreyedOutTooltipCallback tip) { ShwFree((ShowVenue)(object)this); return GameOrig(ref tip); }
            public bool GameOrig(ref GreyedOutTooltipCallback tip) { return false; }
            public void MatineeHook() { ShwFree((ShowVenue)(object)this); MatineeOrig(); }
            public void MatineeOrig() { }
            public void EveningHook() { ShwFree((ShowVenue)(object)this); EveningOrig(); }
            public void EveningOrig() { }
        }

        public class ShwStadiumHook
        {
            public bool ConcertHook(ref GreyedOutTooltipCallback tip) { ShwFree((ShowVenue)(object)this); return ConcertOrig(ref tip); }
            public bool ConcertOrig(ref GreyedOutTooltipCallback tip) { return false; }
            public void RollHook() { ShwFree((ShowVenue)(object)this); RollOrig(); }
            public void RollOrig() { }
        }

        // ---- filmseen ------------------------------------------------------------------------------------------------

        public class FlsHook
        {
            public static void BuffHook(ShowVenue.MovieGenres genre, Sim actor)
            {
                // EA's loop answers "seen" for exactly these two; its next lines in AttendShow have used that answer already
                if (genre != ShowVenue.MovieGenres.None && actor != null && actor.CurrentInteraction is ShowVenue.AttendShow && !actor.HasExitReason(ExitReason.Finished | ExitReason.StageComplete))
                {
                    bool on = ShortcutOn("filmseen");
                    PatchCounters()[on ? kFls + 1 : kFls]++;
                    if (on) return;
                }
                BuffOrig(genre, actor);
            }
            public static void BuffOrig(ShowVenue.MovieGenres genre, Sim actor) { }
        }

        // ---- contestbuzzer ------------------------------------------------------------------------------------------

        // At the buzzer, before EA empties the table: who is still eating has eaten the whole time. EA's own end of the order then gives the tickets.
        static void CbzBuzzer(object stand)
        {
            int[] c = PatchCounters();
            try
            {
                Sim[] eaters = (Sim[])sCbzEaters.GetValue(stand);
                if (eaters == null) return;
                foreach (Sim s in eaters)
                {
                    InteractionInstance i = s == null || s.HasBeenDestroyed ? null : s.CurrentInteraction;
                    if (i == null || i.GetType() != sCbzEat || sCbzState.GetValue(i).ToString() != "NotFinishByTimer" || s.HasExitReason(ExitReason.Default)) continue;
                    float whole = (float)sCbzFor.GetValue(i);
                    if ((float)sCbzPassed.GetValue(i) >= whole) continue;
                    if (!ShortcutOn("contestbuzzer")) { c[kCbz]++; continue; }
                    sCbzPassed.SetValue(i, whole);
                    s.SimDescription.NumberOfEatingContestsParticpatedIn++;  // in the same place that EA never reaches for him
                    c[kCbz + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCbz + 2]++; }
        }

        public class CbzHook
        {
            public void EndHook() { CbzBuzzer(this); EndOrig(); }
            public void EndOrig() { }
        }

        // ---- showlamps ----------------------------------------------------------------------------------------------

        // The automatic lamps of the lot, per stage, as they were before the first performer. Not saved: a show that goes on after a load ends as in EA's game.
        // houselights (docs/8604, another fix) keeps the lamps that were NOT automatic; the two never touch the same lamp.
        static readonly Dictionary<ObjectGuid, List<LightGameObject>> sSlpLamps = new Dictionary<ObjectGuid, List<LightGameObject>>();

        static void SlpNote(ShowStage s)
        {
            try
            {
                if (sSlpLamps.ContainsKey(s.ObjectId) || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return;
                List<LightGameObject> m = new List<LightGameObject>();
                foreach (LightGameObject l in s.LotCurrent.GetObjects<LightGameObject>()) if (!l.CurrentlyBeingControlled()) m.Add(l);
                sSlpLamps[s.ObjectId] = m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlp + 2]++; }
        }

        // brokenOff: EA leaves the lot dark then. The lamps come on as at the end of a show, and the automatic takes over.
        static void SlpBack(ShowStage s, bool brokenOff)
        {
            int[] c = PatchCounters();
            try
            {
                List<LightGameObject> m;
                if (!sSlpLamps.TryGetValue(s.ObjectId, out m)) return;
                sSlpLamps.Remove(s.ObjectId);
                bool on = ShortcutOn("showlamps");
                foreach (LightGameObject l in m)
                {
                    if (l.HasBeenDestroyed || !l.CurrentlyBeingControlled()) continue;
                    if (!on) { c[kSlp]++; continue; }
                    l.UserControlled = false;
                    if (brokenOff && !l.IsLightOn()) l.SwitchLight(true, false);
                    c[l.CurrentlyBeingControlled() ? kSlp + 2 : kSlp + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSlp + 2]++; }
        }

        public class SlpHook
        {
            public void EventHook(ShowEventType eventType)
            {
                if (eventType == ShowEventType.kShowStart) SlpNote((ShowStage)(object)this);
                EventOrig(eventType);
                if (eventType == ShowEventType.kShowCleanup || eventType == ShowEventType.kShowErrorReset) SlpBack((ShowStage)(object)this, eventType == ShowEventType.kShowErrorReset);
            }
            public void EventOrig(ShowEventType eventType) { }
        }

        // ---- firebystander ------------------------------------------------------------------------------------------

        // EA holds Death back so that he does not put out the fire; that stays. The job is over now. Who lies dead on the lot and is no ghost yet is waiting.
        static void FbyCall(FireFightingJob job)
        {
            int[] c = PatchCounters();
            try
            {
                Lot lot = sFgJobLot.GetValue(job, null) as Lot;
                GrimReaper death = GrimReaper.Instance;
                if (lot == null || death == null || death.IsServiceRequested(lot) || death.IsAnySimAssignedToLot(lot)) return;
                bool waits = false;
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.LotCurrent == lot && s.SimDescription.DeathStyle != SimDescription.DeathType.None && !s.SimDescription.IsGhost) { waits = true; break; }
                if (!waits) return;
                if (!ShortcutOn("firebystander")) { c[kFby]++; return; }
                death.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid);
                c[death.IsServiceRequested(lot) ? kFby + 1 : kFby + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFby + 2]++; }
        }

        public class FbyHook
        {
            public void CleanHook() { CleanOrig(); FbyCall((FireFightingJob)(object)this); }
            public void CleanOrig() { }
        }

        // ---- deathwaits ---------------------------------------------------------------------------------------------

        static readonly List<Urnstone> sDwtHeld = new List<Urnstone>();
        const float kDwtMinutes = 5f;  // EA's own time for this grave

        static bool DwtThere(Sim s) { return s != null && !s.HasBeenDestroyed; }

        // Is his life still being decided? The match or the pet, and after it the order that brings the ghost back to life.
        static bool DwtOpen(Urnstone grave, GrimReaperSituation s)
        {
            if (s != null && !s.SituationExited && DwtThere(s.Worker) && ReferenceEquals(s.LastGraveCreated, grave) && (DwtThere(s.ChessOpponent) || DwtThere(s.PetSavior))) return true;
            Sim ghost = grave.DeadSimsDescription == null ? null : grave.DeadSimsDescription.CreatedSim;
            return DwtThere(ghost) && ghost.InteractionQueue != null && ghost.InteractionQueue.HasInteractionOfType(Urnstone.ResurrectSim.Singleton);
        }

        // true: EA's "throw the grave away" does not run now.
        static bool DwtKeep(GrimReaperSituation.ReapSoul r)
        {
            int[] c = PatchCounters();
            try
            {
                Urnstone grave = (Urnstone)sDwtGrave.GetValue(r);
                if (grave == null || grave.InInventory) return false;
                bool on = ShortcutOn("deathwaits"), held = sDwtHeld.Contains(grave);
                if (grave.HasBeenDestroyed) { sDwtHeld.Remove(grave); return on; }  // he lives again: EA has taken the grave away
                if (grave.DeadSimsDescription != null && grave.DeadSimsDescription.DeathStyle == SimDescription.DeathType.None) { sDwtHeld.Remove(grave); return on; }  // the same, EA takes it in two minutes
                bool open = DwtOpen(grave, (GrimReaperSituation)sDwtSit.GetValue(r));
                if (!on) { if (open) c[kDwt]++; return false; }
                if (!open && !held) return false;
                AlarmTimerCallback again = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), r, sDwtHandle);
                if (open)
                {
                    // the same alarm as EA's FadeOut, without the fading
                    AlarmManager.Global.AddAlarm(kDwtMinutes, TimeUnit.Minutes, again, "Fade Out Callback", AlarmType.AlwaysPersisted, grave);
                    grave.SetOpacity(1f, 0f);
                    if (!held) { sDwtHeld.Add(grave); c[kDwt + 1]++; }
                    return true;
                }
                sDwtHeld.Remove(grave);
                grave.FadeOut(false, kDwtMinutes, again);  // lost: now it goes as EA lets it go
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDwt + 2]++; return false; }
        }

        // EA's scene under water is over and the dead Sim is no ghost: Death would take him for the next one. What ReapSoul does for a death without a scene of its own.
        static void DwtGhost(GrimReaperSituation.ReapSoul r)
        {
            int[] c = PatchCounters();
            try
            {
                if (!(r is GrimReaperSituation.ReapSoulDiving) || r.Target == null || r.Target.SimDescription == null) return;
                Urnstone grave = (Urnstone)sDwtGrave.GetValue(r);
                SimDescription d = r.Target.SimDescription;
                if (grave == null || d.IsGhost || d.DeathStyle == SimDescription.DeathType.None) return;
                if (!ShortcutOn("deathwaits")) { c[kDwt]++; return; }
                grave.GhostSetup(r.Target, false);
                c[d.IsGhost ? kDwt + 1 : kDwt + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDwt + 2]++; }
        }

        public class DwtHook
        {
            public void GraveHook() { if (!DwtKeep((GrimReaperSituation.ReapSoul)(object)this)) GraveOrig(); }
            public void GraveOrig() { }
            public void FinalHook() { DwtGhost((GrimReaperSituation.ReapSoul)(object)this); FinalOrig(); }
            public void FinalOrig() { }
        }
    }
}
