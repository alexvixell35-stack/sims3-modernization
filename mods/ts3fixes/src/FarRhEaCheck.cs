using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FC = Ts3Fixes.FarCareerCore;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // Test tooling only (docs/406 §9.9, docs/409 rows 9 / 15; Rodney 12-10 "approved test tooling"): two game repros of the far-career
    // holiday and the far-pass free-will stand-down. Never called by the game; reflect_call Ts3Fixes.Fixes.FarRhEaCheck.
    //   holiday          the picked far worker (FarCareerCheck pick / FarRhL1Check pick) gets a Seasons holiday on its last full work day
    //                    set through EA's own HolidayManager (ClearCurrentHoliday, then EA's private SetHoliday on a start date we choose);
    //                    its stretch is aged to that one day and settled by the real FcSettle: 1 holiday, 0 shifts, pay = EA's
    //                    Career.GetPayForPto, performance unchanged, line "farcareer: settle holiday days=1".
    //   holiday-restore  EA's own calendar again (ClearCurrentHoliday + EA's private SetUpHolidayManager(current season)).
    //   freewill off     the level EA's own debug path sets (Autonomy.SetAutonomy("off") -> AutonomyRestrictions.SetLevel); the player's level is kept
    //                    in memory first; OptionsModel is never written (no Options.ini save).
    //   freewill probe   reads FsExcl of every Sim of the last far pass: NPCs must be XSituation (off) / lifted again (on); household,
    //                    selected and unknown-scope Sims must keep their scope reason; waits for a pass after the toggle.
    //   freewill on      the kept level back; freewill restore = same, also the end-of-job safety.
    // Household, selectable and unknown-scope Sims: the holiday op refuses them (FcPlayer, same gate as the career step); the free-will
    // probe counts a scope Sim whose reason is not a scope reason as a leak (must be 0).
    public static partial class Fixes
    {
        static bool sRhHolSet;
        static bool sRhFwSaved;
        static AutonomyLevel sRhFwLevel;
        static int sRhFwPass0 = -1;
        static long sRhFwSit0;

        public static string FarRhEaCheck(string what)
        {
            string r;
            try { r = RhEaCheck(what ?? ""); }
            catch (Exception e) { r = "farrhea: error " + e.GetType().Name + ": " + e.Message; }
            DiagLine("farrhea check: " + r + " (" + what + ")");
            return r;
        }

        static void RhEaLog(string s) { string l = "farrhea: " + s; ShortcutLog(l); DiagLine(l); }

        static string RhEaCheck(string what)
        {
            string[] w = what.Split(' ');
            if (w[0] == "holiday") return RhHoliday();
            if (w[0] == "holiday-restore") return RhHolidayRestore();
            if (w[0] == "freewill" && w.Length > 1)
            {
                if (w[1] == "off") return RhFreeWillOff();
                if (w[1] == "on" || w[1] == "restore") return RhFreeWillBack(w[1]);
                if (w[1] == "probe" && w.Length > 2) return RhFreeWillProbe(w[2]);
            }
            return "farrhea: unknown mode";
        }

        // ---- holiday ----
        static string RhHoliday()
        {
            if (!FcReflect()) return "farrhea: holiday ok=False why=reflection failed";
            if (sFcPick == 0) return "farrhea: N/A, nothing picked (hollow)";
            FC.Rec rec; SimDescription d; Career c;
            if (!sFc.TryGetValue(sFcPick, out rec) || !sFcDesc.TryGetValue(sFcPick, out d) || !sFcJob.TryGetValue(sFcPick, out c)) return "farrhea: holiday ok=False why=picked Sim is no longer far";
            if (FcPlayer(d) || d.CreatedSim != null) return "farrhea: holiday ok=False why=refused household, selectable or unknown-scope Sim";
            HolidayManager hm = HolidayManager.Instance;
            if (hm == null || !SeasonsManager.Enabled) return "farrhea: holiday ok=False why=no Seasons holiday manager (Seasons not installed or not enabled)";
            FC.Job j = FcJob(c);
            double nowH = FcNowH();
            long day = -1;
            for (long x = (long)Math.Floor(nowH / 24.0); x >= 0 && x > (long)Math.Floor(nowH / 24.0) - 8; x--)
                if (FC.WorksOn(j.Days, x) && x * 24.0 + j.Start + j.Length <= nowH) { day = x; break; }
            if (day < 0 || j.Pay <= 0f) return "farrhea: holiday ok=False why=no full work day in the last 7 days or no pay (days mask " + j.Days + ")";
            const BindingFlags I = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo fStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", I), fSeason = typeof(HolidayManager).GetField("mCurrentSeason", I);
            MethodInfo mSet = typeof(HolidayManager).GetMethod("SetHoliday", I, null, Type.EmptyTypes, null);
            MethodInfo gp = typeof(Occupation).GetMethod("GetPayForPto", I | BindingFlags.Public);
            if (fStart == null || fSeason == null || mSet == null || gp == null) return "farrhea: holiday ok=False why=EA member missing";
            hm.ClearCurrentHoliday();
            DateAndTime t = SimClock.CurrentTime();
            t.Ticks += SimClock.ConvertToTicks((float)(day * 24.0 + 12.0 - nowH), TimeUnit.Hours);
            fStart.SetValue(hm, t);
            fSeason.SetValue(hm, SeasonsManager.CurrentSeason);
            mSet.Invoke(hm, null);
            sRhHolSet = true;
            if (!FcHoliday(day)) return "farrhea: holiday ok=False why=EA calendar does not report the day as a holiday";
            rec.FromH = day * 24.0 + j.Start - 1.0;   // only that day's shift is left in the stretch
            float perf0 = rec.Perf;
            int pto = (int)gp.Invoke(c, null);
            FC.Settle s = FcSettle(sFcPick, d, c, nowH, false);
            bool ok = s.Holidays == 1 && s.Shifts == 0 && !s.Partial && !s.Cut && s.Pay == pto && rec.Perf == perf0;
            return "farrhea: holiday ok=" + ok + " sim=" + d.FullName + " holidays=" + s.Holidays + " shifts=" + s.Shifts + " paid=" + s.Pay + " pto=" + pto + " perf=" + perf0.ToString("0.0") + "->" + rec.Perf.ToString("0.0");
        }

        static string RhHolidayRestore()
        {
            HolidayManager hm = HolidayManager.Instance;
            if (!sRhHolSet) return "farrhea: holiday restored=False why=nothing set (N/A)";
            if (hm == null) { sRhHolSet = false; return "farrhea: holiday restored=True why=manager gone with the world"; }
            hm.ClearCurrentHoliday();
            MethodInfo up = typeof(HolidayManager).GetMethod("SetUpHolidayManager", BindingFlags.Instance | BindingFlags.NonPublic);
            if (up == null) return "farrhea: holiday restored=False why=EA member missing";
            up.Invoke(hm, new object[] { SeasonsManager.CurrentSeason });
            sRhHolSet = false;
            return "farrhea: holiday restored=True today=" + hm.IsThisDayAHoliday(SimClock.CurrentTime()) + " daysUntil=" + hm.HowManyDaysUntilAHoliday();
        }

        // ---- free will ----
        static string RhFreeWillOff()
        {
            if (Household.ActiveHousehold == null) return "farrhea: freewill off ok=False why=no active household (refused)";
            if (!sRhFwSaved) { sRhFwLevel = AutonomyRestrictions.GetLevel(true); sRhFwSaved = true; }
            Sims3.Gameplay.Autonomy.Autonomy.SetAutonomy("off");   // EA's own path (Autonomy.cs SetAutonomy -> AutonomyRestrictions.SetLevel); OptionsModel is not touched, nothing is saved
            sRhFwPass0 = PatchCounters()[kFsPasses];
            sRhFwSit0 = sFs == null ? -1 : sFs.ExclN[FM.XSituation];
            return "farrhea: freewill off ok=" + AutonomyRestrictions.IsTotallyOffForAllSims + " kept=" + sRhFwLevel + " passes=" + sRhFwPass0;
        }

        static string RhFreeWillBack(string mode)
        {
            if (!sRhFwSaved) return "farrhea: freewill " + mode + " ok=True kept=none (nothing changed)";
            AutonomyRestrictions.SetLevel(sRhFwLevel);
            sRhFwSaved = false;
            sRhFwPass0 = PatchCounters()[kFsPasses];
            sRhFwSit0 = sFs == null ? -1 : sFs.ExclN[FM.XSituation];
            return "farrhea: freewill " + mode + " ok=" + (!AutonomyRestrictions.IsTotallyOffForAllSims && AutonomyRestrictions.GetLevel(true) == sRhFwLevel) + " level=" + AutonomyRestrictions.GetLevel(true) + " passes=" + sRhFwPass0;
        }

        static string RhFreeWillProbe(string phase)
        {
            if (sFs == null) return "farrhea: freewill probe N/A, far shadow not started (hollow)";
            if (sRhFwPass0 < 0) return "farrhea: freewill probe N/A, no toggle yet (hollow)";
            int passes = PatchCounters()[kFsPasses];
            if (passes <= sRhFwPass0) return "farrhea: freewill probe wait passes=" + passes;   // the until loop asks again: one whole pass after the toggle
            Household act = Household.ActiveHousehold;
            if (act == null) return "farrhea: freewill probe ok=False why=no active household (refused)";
            int[] by = new int[FM.kExcl];
            int npc = 0, npcNone = 0, npcSit = 0, npcSitFree = 0, scope = 0, leak = 0;
            foreach (Sim s in new List<Sim>(sFsSims.Values))
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                int x = FsExcl(s);
                if (x >= 0 && x < by.Length) by[x]++;
                bool scoped = IsPlayerSim(s) || s == PlumbBob.SelectedActor || s.IsSelectable || s.SimDescription.Household == null || s.SimDescription.Household == act || FxDescScope(s.SimDescription) != FarScope.Other;
                if (scoped)
                {
                    scope++;
                    if (x != FM.XHousehold && x != FM.XSelected && x != FM.XUnknownScope) leak++;   // a scope Sim must keep a scope reason, never free will, never none
                    continue;
                }
                npc++;
                if (x == FM.XNone) npcNone++;
                if (x == FM.XSituation)
                {
                    npcSit++;
                    if (s.Autonomy == null || s.Autonomy.SituationComponent == null || s.Autonomy.SituationComponent.Situations.Count == 0) npcSitFree++;   // excluded by free will alone
                }
            }
            bool off = phase == "off";
            long sitPass = sFs.ExclN[FM.XSituation] - sRhFwSit0;
            bool ok = leak == 0 && npc > 0 && (off ? (npcNone == 0 && npcSitFree >= 1) : (npcSitFree == 0 && npcNone >= 1));
            string reasons = "";
            for (int i = 0; i < by.Length; i++) if (by[i] > 0) reasons += (reasons.Length > 0 ? "," : "") + FM.kExclName[i] + ":" + by[i];
            string line = "freewill probe " + phase + " ok=" + ok + " npcs=" + npc + " none=" + npcNone + " situationFree=" + npcSitFree + " situation=" + npcSit + " passSituation=" + sitPass + " scope=" + scope + " leak=" + leak + " passes=" + passes + " reasons=" + reasons;
            RhEaLog(line);
            return "farrhea: " + line;
        }
    }
}
