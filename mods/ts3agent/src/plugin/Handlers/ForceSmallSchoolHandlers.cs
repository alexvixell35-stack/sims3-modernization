using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Controller;
using Sims3.UI.CAS;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Autonomy;

namespace Ts3Agent
{
    // Forced repros for docs/12192 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The clock, the term and the romance are changed for one call each and put back at once. The trip that EA makes is ended by undo.
    public static partial class Handlers
    {
        static void RegisterForceSmallSchool()
        {
            Dispatcher.Register("finalsdaysunday_force", delegate (Args a) { return FmpRun(a, 0); });
            Dispatcher.Register("fieldtripempty_force", delegate (Args a) { return FmpRun(a, 1); });
            Dispatcher.Register("phonewitness_force", delegate (Args a) { return FmpRun(a, 2); });
        }

        static readonly string[] kFmpSwitch = { "finalsdaysunday", "fieldtripempty", "phonewitness" };
        static readonly int[] kFmpWould = { 112950, 112953, 112956 };
        const BindingFlags kFmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmpBase;
        static bool sFmpSet;
        delegate void FmpVoid();
        static object FmpGet(object o, Type t, string f) { return t.GetField(f, kFmpAll).GetValue(o); }
        static void FmpSet(object o, Type t, string f, object v) { t.GetField(f, kFmpAll).SetValue(o, v); }
        static Type sFmpTripType;
        static Sim sFmpSim, sFmpOther;
        static RabbitHole sFmpHole;
        static FieldTripSituation sFmpTrip;
        static bool sFmpBug;
        static string sFmpWhat;

        static object FmpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmpUndo(); sFmpSet = true; FmpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmpSet; FmpUndo(); return r; }
            if (!sFmpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112958) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmpBase = (int[])c.Clone(); FmpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmpWould[part];
            int would = c[ws] - sFmpBase[ws], fixd = c[ws + 1] - sFmpBase[ws + 1], err = c[ws + 2] - sFmpBase[ws + 2];
            bool bug;
            string detail = FmpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmpSwitch[part];
            switch (sw)
            {
                case "finalsdaysunday":
                {
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        sFmpTripType = asm.GetType("Sims3.Gameplay.GameStates+TravelData", false);
                        if (sFmpTripType != null) break;
                    }
                    if (sFmpTripType == null) throw new McpException("GameStates.TravelData not found");
                    break;
                }
                case "fieldtripempty":
                {
                    if (FmpGet(null, typeof(School), "sFieldTripSimDescription") != null) throw new McpException("a real field trip is planned, take another day");
                    for (int i = 0; i < 24 && SimClock.Hours24 != 20; i++) SimClock.AddOneHour();
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.Child && s.School != null && s.School.CareerLoc != null && !s.School.IsAtWork && !s.School.IsSimGoingToWork()
                            && FieldTripSituation.GetFieldTripSituation(s) == null) { sFmpSim = s; break; }
                    if (sFmpSim == null) throw new McpException("no child with a school who is not there");
                    foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                        if (h is IFieldTrippable && h.RabbitHoleProxy != null && h.RabbitHoleProxy.LotCurrent != null && !h.RabbitHoleProxy.LotCurrent.IsWorldLot) { sFmpHole = h; break; }
                    if (sFmpHole == null) throw new McpException("no place for a field trip in this town");
                    break;
                }
                case "phonewitness":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Household == null || s.LotHome == null || s.LotCurrent != s.LotHome) continue;
                        int deaf = 0, near = 0;
                        foreach (Sim m in s.Household.Sims)
                            if (m != s && m.LotCurrent == s.LotCurrent) { if (m.IsSleeping || m.RoomId != s.RoomId || m.SimDescription.ToddlerOrBelow) deaf++; else near++; }
                        if (deaf > 0 && near == 0) { sFmpSim = s; break; }
                    }
                    if (sFmpSim == null) throw new McpException("nobody at home with a house mate who sleeps or is in another room");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Household == null || s.Household == sFmpSim.Household) continue;
                        bool alone = true;
                        foreach (Sim m in s.Household.Sims) if (m != s && m.LotCurrent == s.LotCurrent) alone = false;
                        if (alone) { sFmpOther = s; break; }
                    }
                    if (sFmpOther == null) throw new McpException("nobody of another household who is alone where he is");
                    if (Relationship.Get(sFmpSim, sFmpOther, true) == null) throw new McpException("no relationship between the two");
                    break;
                }
            }
        }

        static void FmpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmpSwitch[part];
            switch (sw)
            {
                case "finalsdaysunday":
                {
                    FieldInfo trip = typeof(GameStates).GetField("sTravelData", kFmpAll), term = typeof(AcademicCareer).GetField("sTermLengthEx", kFmpAll);
                    object oldTrip = trip.GetValue(null), oldTerm = term.GetValue(null);
                    long ticks = SimClock.TicksAdvanced;
                    AcademicCareer c = new AcademicCareer();
                    int sat, sun, mon;
                    try
                    {
                        // no wait in here: the clock, the trip and the term are put back before the game runs on
                        trip.SetValue(null, Activator.CreateInstance(sFmpTripType, true));
                        term.SetValue(null, AcademicCareer.TermLength.kTwoWeeks);
                        for (int i = 0; i < 7 && SimClock.CurrentDayOfWeek != DaysOfTheWeek.Saturday; i++) SimClock.AddOneDay();
                        GameStates.CurrentDayOfTrip = 6;
                        sat = c.DaysUntilFinals;
                        SimClock.AddOneDay();
                        GameStates.CurrentDayOfTrip = 7;
                        sun = c.DaysUntilFinals;
                        SimClock.AddOneDay();
                        GameStates.CurrentDayOfTrip = 8;
                        mon = c.DaysUntilFinals;
                    }
                    finally
                    {
                        SimClock.TicksAdvanced = ticks;
                        term.SetValue(null, oldTerm);
                        trip.SetValue(null, oldTrip);
                    }
                    if (sat != 6 || mon != 4) throw new McpException("Saturday 6 and Monday 4 expected, got " + sat + " and " + mon);
                    sFmpBug = sun != 5;
                    sFmpWhat = "days until finals in a two-week term: Saturday " + sat + ", Sunday " + sun + ", Monday " + mon;
                    break;
                }
                case "fieldtripempty":
                {
                    List<SimDescription> pupils = new List<SimDescription>();
                    pupils.Add(sFmpSim.SimDescription);
                    FmpSet(null, typeof(School), "sFieldTripSimDescription", pupils);
                    FmpSet(null, typeof(School), "sAge", CASAgeGenderFlags.Child);
                    FmpSet(null, typeof(School), "sFieldTripSchool", sFmpSim.School);
                    FmpSet(null, typeof(School), "sFieldTripRabbitHole", sFmpHole);
                    List<FieldTripSituation> before = new List<FieldTripSituation>(Situation.GetSituations<FieldTripSituation>());
                    ((FmpVoid)Delegate.CreateDelegate(typeof(FmpVoid), typeof(School).GetMethod("BeginFieldTrip", kFmpAll)))();  // bind-ok: EA's static method
                    foreach (FieldTripSituation t in Situation.GetSituations<FieldTripSituation>()) if (!before.Contains(t) && !t.SituationExited) sFmpTrip = t;
                    bool cleared = FmpGet(null, typeof(School), "sFieldTripSimDescription") == null;
                    if (!cleared) throw new McpException("the plan of the trip was not cleared");
                    sFmpBug = sFmpTrip != null;
                    sFmpWhat = "the only child with permission is not at school: a trip was made " + sFmpBug + ", an adult is on it " + (sFmpTrip != null && sFmpTrip.Adult != null);
                    break;
                }
                case "phonewitness":
                {
                    Relationship rel = Relationship.Get(sFmpSim, sFmpOther, true);
                    FieldInfo state = typeof(Relationship).GetField("RomanceVisibilityState", kFmpAll);
                    object oldState = state.GetValue(rel), oldLtr = FmpGet(rel.LTR, typeof(LongTermRelationship), "mCurrentLtr");
                    object romance = Activator.CreateInstance(typeof(RomanceVisibilityState), true);
                    FmpSet(romance, typeof(RomanceVisibilityState), "mParent", rel);
                    float points;
                    try
                    {
                        // a romance for this call only
                        FmpSet(rel.LTR, typeof(LongTermRelationship), "mCurrentLtr", LongTermRelationshipTypes.RomanticInterest);
                        state.SetValue(rel, romance);
                        rel.UpdateRomanceVisibilityForPhoneCallIfNecessary(sFmpSim, sFmpOther);
                        points = (float)FmpGet(romance, typeof(RomanceVisibilityState), "mVisibilityPoints");
                    }
                    finally
                    {
                        state.SetValue(rel, oldState);
                        FmpSet(rel.LTR, typeof(LongTermRelationship), "mCurrentLtr", oldLtr);
                    }
                    sFmpBug = points > 0f;
                    sFmpWhat = "a call to a lover from home, the others there sleep or are in another room: romance more visible " + sFmpBug;
                    r["points"] = points;
                    break;
                }
            }
        }

        static string FmpRead(int part, out bool bug)
        {
            bug = sFmpBug;
            return sFmpWhat;
        }

        static void FmpUndo()
        {
            if (sFmpTrip != null && !sFmpTrip.SituationExited)
            {
                Sim adult = sFmpTrip.Adult;
                sFmpTrip.Exit();
                if (adult != null && adult.InteractionQueue != null) adult.InteractionQueue.CancelAllInteractions();
            }
            sFmpSim = null; sFmpOther = null; sFmpHole = null; sFmpTrip = null; sFmpWhat = null; sFmpBug = false;
            sFmpSet = false; sFmpBase = null;
        }
    }
}
