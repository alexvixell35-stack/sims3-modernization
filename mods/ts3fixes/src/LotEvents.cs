using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // Situations EA starts on lots (docs/12389). Five switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors, plus the extra ones named here.
    //
    //   tipsperformer  [119251-119253] the townie sent out to perform for tips keeps that order when he is indoors at home;
    //                  [119254] his trip failed, the order was dropped
    //   tipslot        [119255-119257] he goes to an open community lot with visitors, else to EA's parks; [119258] no lot fits, no trip
    //   protestnews    [119259-119261] EA's own message about a scheduled protest, also for a townie's
    //   protestwork    [119262-119264] organisers and helpers only from Sims not at work; [119265] helpers left at work;
    //                  [119266] every adult works at that hour, no protest
    //   icecreamlot    [119267-119269] the ice cream truck counts children who are on a community lot
    //
    // The simler90 core replaces CreateNPCTipsPerformer, the performance's Test, ScheduleTodaysprotest and CanProtest. All hooks
    // call the installed body and only answer its questions or look at what it left, so they work on both. simler90 mends the
    // performer's lost order itself (the trip first, and its Test accepts a waiting trip): there tipsperformer only drops failed trips.
    public static partial class Fixes
    {
        const int kLvtTips = 119251, kLvtLot = 119255, kLvtNews = 119259, kLvtWork = 119262, kLvtIce = 119267;
        const BindingFlags kLvtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // Set only while EA's (or simler90's) body runs, cleared in its finally and at world load. Both bodies can sleep on the way,
        // so the scope also belongs to one task: what other Sims' tasks ask meanwhile gets EA's answer.
        static bool sLvtTipsScope, sLvtProtestScope;
        static ulong sLvtTask;
        static Sim sLvtPerformer;

        static bool LvtMine(bool scope) { return scope && Simulator.CurrentTask.Value == sLvtTask; }
        static void LvtForget(object sender, EventArgs e) { sLvtTipsScope = sLvtProtestScope = false; sLvtPerformer = null; }

        static void ApplyLotEvents()
        {
            World.OnWorldLoadStartedEventHandler += LvtForget;
            Patch(typeof(NPCShowManager), "CreateNPCTipsPerformer", Type.EmptyTypes, typeof(LvtTipsHook), "CreateHook", "CreateOrig");
            Patch(typeof(PerformanceCareer.PerformerPerformForTips.Definition), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(LvtTestHook), "TestHook", "TestOrig");
            Patch(typeof(ImprovedProtestSituation), "ProtestTNSCallback", Type.EmptyTypes, typeof(LvtProtestHook), "NewsHook", "NewsOrig");
            Patch(typeof(ImprovedProtestSituation), "ScheduleTodaysprotest", Type.EmptyTypes, typeof(LvtProtestHook), "ScheduleHook", "ScheduleOrig");
            Patch(typeof(ImprovedProtestSituation), "GatherBroadcastCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(LvtProtestHook), "GatherHook", "GatherOrig");
            Patch(typeof(IceCreamTruckManager), "PopulateLotList", new Type[] { typeof(List<IceCreamTruckManager.LotData>) }, typeof(LvtIceHook), "ListHook", "ListOrig");
        }

        static bool LvtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        // ---- tipsperformer, tipslot -----------------------------------------------------------------------------------

        // Pure. Never: tombs, base camps, dive sites, ports and the kinds EA calls "no visitors".
        internal static bool LvtKindOk(CommercialLotSubType t)
        {
            switch (t)
            {
                case CommercialLotSubType.kEP1_LandmarkTomb:
                case CommercialLotSubType.kEP1_HiddenTomb:
                case CommercialLotSubType.kEP1_BaseCamp:
                case CommercialLotSubType.kEP11_BaseCampFuture:
                case CommercialLotSubType.kMisc_NoVisitors:
                case CommercialLotSubType.kEP2_JunkyardNoVisitors:
                case CommercialLotSubType.kEP10_Diving:
                case CommercialLotSubType.kEP10_Port:
                    return false;
            }
            return true;
        }

        static readonly FieldInfo sLvtKind = typeof(Lot).GetField("mCommercialSubType", kLvtAll);

        // Both kinds: the one EA shows outwards and the real one (a hidden tomb shows another).
        internal static bool LvtLotOk(Lot l)
        {
            return l != null && !l.IsWorldLot && l.IsCommunityLot && LvtKindOk(l.CommercialLotSubType) && (sLvtKind == null || LvtKindOk((CommercialLotSubType)sLvtKind.GetValue(l))) && l.IsOpenVenue();
        }

        // Somebody who can watch: no staff, nobody inside a building without rooms, not the performer.
        internal static bool LvtHasVisitors(Lot l, Sim performer)
        {
            foreach (Sim s in l.GetSims())
                if (s != null && s != performer && s.SimDescription != null && s.IsHuman && s.Service == null && !s.SimDescription.HasActiveRole && !s.SimInRabbitHolePosture && !s.IsAtWork) return true;
            return false;
        }

        // EA's lot kinds for a gig in the park (PerformanceCareer.VerifyUserHasLotForJobIdType, GigPark).
        static bool LvtPark(Lot l)
        {
            CommercialLotSubType t = l.CommercialLotSubType;
            return t == CommercialLotSubType.kBigPark || t == CommercialLotSubType.kSmallPark || t == CommercialLotSubType.kEP8_Festival;
        }

        // Lots with visitors, else parks, else any open lot; null: no lot fits.
        internal static Lot LvtChooseLot(Sim performer, Lot given)
        {
            List<Lot> open = new List<Lot>(), full = new List<Lot>(), parks = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (!LvtLotOk(l)) continue;
                open.Add(l);
                if (LvtPark(l)) parks.Add(l);
                if (LvtHasVisitors(l, performer)) full.Add(l);
            }
            List<Lot> best = full.Count > 0 ? full : parks.Count > 0 ? parks : open;
            if (best.Count == 0) return null;
            return best.Contains(given) ? given : RandomUtil.GetRandomObjectFromList(best);
        }

        static GoToLot LvtTrip(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                GoToLot g = i as GoToLot;
                if (g != null && !g.Autonomous && g.GetPriority().Level == InteractionPriorityLevel.CriticalNPCBehavior) return g;
            }
            return null;
        }

        static void LvtMoveTrip(Sim s)
        {
            GoToLot trip = LvtTrip(s);
            Lot given = trip == null ? s.LotCurrent : trip.Target, lot = LvtChooseLot(s, given);
            if (lot == given || !LvtTry("tipslot", kLvtLot)) return;
            if (trip != null) s.InteractionQueue.RemoveInteractionByRef(trip);
            if (lot == null)
            {
                List<InteractionInstance> all = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
                foreach (InteractionInstance i in all) if (i is PerformanceCareer.PerformerPerformForTips) s.InteractionQueue.RemoveInteractionByRef(i);
                PatchCounters()[kLvtLot + 3]++;
                return;
            }
            // EA's order, with EA's priority and flags; AddNext puts it before the performance as in EA's body.
            bool ok = lot == s.LotCurrent || s.InteractionQueue.AddNext(GoToLot.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false));
            PatchCounters()[kLvtLot + (ok ? 1 : 2)]++;
        }

        public static class LvtTipsHook
        {
            public static void CreateHook()
            {
                sLvtTask = Simulator.CurrentTask.Value; sLvtTipsScope = true; sLvtPerformer = null;
                Sim s = null;
                try { CreateOrig(); s = sLvtPerformer; }
                finally { sLvtTipsScope = false; sLvtPerformer = null; }
                if (s == null) return;
                try { if (!s.HasBeenDestroyed && s.InteractionQueue != null) LvtMoveTrip(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvtLot + 2]++; }
            }
            public static void CreateOrig() { }
        }

        public class LvtTestHook
        {
            // EA adds "perform" while the Sim is still where he was. The queue tests an order when it is added and again when
            // it starts. The question "is he outside or on a community lot" belongs to the second test: there he has arrived.
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (isAutonomous || a == null) return ok;
                try
                {
                    if (a.IsSelectable) return ok;
                    if (LvtMine(sLvtTipsScope))
                    {
                        sLvtPerformer = a;
                        if (ok) return true;
                        PerformanceCareer c = a.OccupationAsPerformanceCareer;
                        if (c == null || !c.CanPerformTips() || c.IsPerformingAShow || a.BuffManager.HasElement(BuffNames.Fatigued)) return false;  // EA's other reasons stay
                        if (!LvtTry("tipsperformer", kLvtTips)) return false;
                        PatchCounters()[kLvtTips + 1]++;
                        return true;
                    }
                    // Only NPCShowManager gives an NPC this order from outside. If the trip failed he doesn't perform in his street.
                    if (ok && ShortcutOn("tipsperformer") && (a.LotCurrent == null || !a.LotCurrent.IsCommunityLot)) { PatchCounters()[kLvtTips + 3]++; return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvtTips + 2]++; }
                return ok;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- protestwork ----------------------------------------------------------------------------------------------

        static bool LvtShift(SimDescription d, DateAndTime t)
        {
            CareerManager m = d.CareerManager;
            return m != null && (m.Occupation != null && m.Occupation.IsWorkHour(t) || m.School != null && m.School.IsWorkHour(t));
        }

        // At work or at school now, or on duty as role or service Sim (bartender, merchant, pianist).
        internal static bool LvtWorksNow(Sim s)
        {
            SimDescription d = s.SimDescription;
            return d.IsServicePerson || d.HasActiveRole || s.IsAtWork || LvtShift(d, SimClock.CurrentTime());
        }

        static bool LvtShiftWithin(SimDescription d, DateAndTime start, float before, float after)
        {
            for (float h = -before; h <= after; h += 0.5f) if (LvtShift(d, SimClock.Add(start, TimeUnit.Hours, h))) return true;
            return false;
        }

        // EA's conditions for an organiser, and simler90's further one (no other situation holds the Sim).
        static bool LvtCanOrganise(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            return s != null && d.IsHuman && !d.IsServicePerson && s.Service == null && d.YoungAdultOrAbove && !s.IsSelectable && !s.IsSimInSituationWhichRulesOutMetaAutonomy;
        }

        // EA sends the organiser off half an hour before the start (SetupAlarms) and the protest lasts EA's shipped hours.
        static float LvtHours()
        {
            FieldInfo f = typeof(ImprovedProtestSituation).GetField("kProtestDuration", kLvtAll);
            float[] v = f == null ? null : f.GetValue(null) as float[];
            return v == null || v.Length < 2 ? 0f : v[(int)ImprovedProtestSituationType.StandardProtest];
        }

        // 2: free for the whole protest and no role; 1: not at work when it starts; 0: at work.
        internal static int LvtFree(SimDescription d, DateAndTime start)
        {
            if (LvtShiftWithin(d, start, 0.5f, 0f)) return 0;
            return d.AssignedRole == null && !LvtShiftWithin(d, start, 0f, LvtHours()) ? 2 : 1;
        }

        // Called by ComboRabbitHole.cs' hook on Create. "skip" when every adult in town works at that hour.
        internal static Sim LvtOrganiser(Sim given, DateAndTime start, out bool skip)
        {
            skip = false;
            if (given == null || given.IsSelectable || !LvtMine(sLvtProtestScope)) return given;
            try
            {
                // EA draws by age only, so the given Sim can be a neighbour's dog, cat or horse. The lists below hold humans only.
                if (given.IsHuman && LvtFree(given.SimDescription, start) == 2) return given;
                List<SimDescription> free = new List<SimDescription>(), off = new List<SimDescription>();
                foreach (SimDescription d in Household.AllSimsLivingInWorld())
                {
                    if (!LvtCanOrganise(d)) continue;
                    int k = LvtFree(d, start);
                    if (k == 2) free.Add(d); else if (k == 1) off.Add(d);
                }
                if (free.Count == 0 && off.Contains(given.SimDescription)) return given;
                if (!LvtTry("protestwork", kLvtWork)) return given;
                List<SimDescription> best = free.Count > 0 ? free : off;
                if (best.Count == 0) { skip = true; PatchCounters()[kLvtWork + 4]++; return given; }
                Sim s = RandomUtil.GetRandomObjectFromList(best).CreatedSim;
                PatchCounters()[kLvtWork + 1]++;
                return s;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLvtWork + 2]++; return given; }
        }

        public class LvtProtestHook
        {
            public static void ScheduleHook()
            {
                sLvtTask = Simulator.CurrentTask.Value; sLvtProtestScope = true;
                try { ScheduleOrig(); }
                finally { sLvtProtestScope = false; }
            }
            public static void ScheduleOrig() { }

            public void GatherHook(Sim s, ReactionBroadcaster broadcaster)
            {
                try
                {
                    ImprovedProtestSituation p = (ImprovedProtestSituation)(object)this;
                    // The player's own protest calls whom EA wants; here only what the town does by itself.
                    Sim boss = p.OrganizerAsSim();
                    if (s != null && !s.IsSelectable && s.SimDescription != null && s != boss && (boss == null || !boss.IsSelectable)
                        && ImprovedProtestSituation.FindProtestByProtestor(s) == null && p.CanProtest(s, false) && LvtWorksNow(s) && LvtTry("protestwork", kLvtWork))
                    {
                        // As EA does with a Sim who can't come: its next call looks past him at others.
                        ulong id = s.SimDescription.SimDescriptionId;
                        if (!p.SimsThatFailToJoin.Contains(id)) p.SimsThatFailToJoin.Add(id);
                        PatchCounters()[kLvtWork + 3]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvtWork + 2]++; }
                GatherOrig(s, broadcaster);
            }
            public void GatherOrig(Sim s, ReactionBroadcaster broadcaster) { }

            // ---- protestnews: EA's alarm one hour (shipped) before the start; it runs once per protest.
            public void NewsHook()
            {
                NewsOrig();
                try
                {
                    ImprovedProtestSituation p = (ImprovedProtestSituation)(object)this;
                    Sim s = p.OrganizerAsSim();
                    if (s == null || s.IsSelectable || p.Lot == null || Household.ActiveHousehold == null) return;
                    string place = p.Lot.Name;
                    if (string.IsNullOrEmpty(place)) place = p.Lot.Address;
                    if (string.IsNullOrEmpty(place) || !LvtTry("protestnews", kLvtNews)) return;
                    // The text EA shows when a protest is scheduled: who, where, when. Same arguments as EA's Podium.
                    StyledNotification n = NotificationSystem.Show(TNSNames.ScheduledAnImprovedProtest, s, p.Lot, null, null, new bool[] { s.IsFemale, false }, false, null, s, place, p.ProtestTime);
                    PatchCounters()[kLvtNews + (n != null ? 1 : 2)]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvtNews + 2]++; }
            }
            public void NewsOrig() { }
        }

        // ---- icecreamlot ----------------------------------------------------------------------------------------------

        // Same ages as EA's Household.GetNumberOfKids; children inside a building without rooms (school) don't see the truck.
        internal static int LvtKids(Lot l)
        {
            int n = 0;
            foreach (Sim s in l.GetSims()) if (s != null && s.SimDescription != null && s.IsHuman && s.SimDescription.ChildOrBelow && !s.SimInRabbitHolePosture) n++;
            return n;
        }

        public class LvtIceHook
        {
            public void ListHook(List<IceCreamTruckManager.LotData> data)
            {
                ListOrig(data);
                try
                {
                    if (data == null) return;
                    bool any = false;
                    foreach (IceCreamTruckManager.LotData d in data)
                    {
                        if (d == null || d.mLot == null || !d.mLot.IsCommunityLot) continue;
                        int kids = LvtKids(d.mLot);
                        if (kids == 0) continue;
                        any = true;
                        if (ShortcutOn("icecreamlot")) d.mDistanceReduction += kids * IceCreamTruckManager.kKidsLotDistanceReduction;
                    }
                    if (any) PatchCounters()[kLvtIce + (ShortcutOn("icecreamlot") ? 1 : 0)]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLvtIce + 2]++; }
            }
            public void ListOrig(List<IceCreamTruckManager.LotData> data) { }
        }

        // Harness checks: "run" the pure rows and the hooks, "result" the counters (also to ts3native.log).
        public static object TipsperformerCheck(string what) { return LvtCheck("tipsperformer", what, kLvtTips, true); }
        public static object TipslotCheck(string what)
        {
            return LvtCheck("tipslot", what, kLvtLot, sLvtKind != null && LvtKindOk(CommercialLotSubType.kSmallPark) && LvtKindOk(CommercialLotSubType.kEP8_Festival) && !LvtKindOk(CommercialLotSubType.kEP1_HiddenTomb)
                && !LvtKindOk(CommercialLotSubType.kEP1_BaseCamp) && !LvtKindOk(CommercialLotSubType.kEP10_Diving) && !LvtKindOk(CommercialLotSubType.kEP10_Port) && !LvtKindOk(CommercialLotSubType.kMisc_NoVisitors));
        }
        public static object ProtestnewsCheck(string what) { return LvtCheck("protestnews", what, kLvtNews, true); }
        public static object ProtestworkCheck(string what) { return LvtCheck("protestwork", what, kLvtWork, LvtHours() > 0f); }
        public static object IcecreamlotCheck(string what) { return LvtCheck("icecreamlot", what, kLvtIce, IceCreamTruckManager.kKidsLotDistanceReduction > 0); }

        static object LvtCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result")
            {
                string live = CkLive(sw);
                bool ok = rows && string.IsNullOrEmpty(live);
                return sw + " check " + on + ": rows " + rows + ", hooks " + (string.IsNullOrEmpty(live) ? "in" : live) + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
            }
            DiagLine(line);
            return line;
        }
    }
}
