using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;
using Sims3.UI.View;

namespace Ts3Fixes
{
    // From the travel call to the car (docs/10701). Five switches, all ON by default. No tuning value, no price and nothing in the
    // save changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   tripwarnreal  [94030-94032] "your opportunities will be cancelled" is asked only when a traveller has such an opportunity
    //   tripnannytell [94033-94035] the notice that a nanny looks after the ones left at home appears again
    //   tripflagfree  [94036-94038] a travel call that dies before the car leaves no longer blocks travel, saving and birthdays
    //   tripplanlast  [94039-94041] the planner opens with the place, length and travellers of the family's last trip
    //   tripfundstell [94042-94044] a trip the family cannot pay any more when the car comes says so
    public static partial class Fixes
    {
        const int kTstWarn = 94030, kTstNanny = 94033, kTstFlag = 94036, kTstPlan = 94039, kTstFunds = 94042;

        const BindingFlags kTstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTstBanned = typeof(TimePortal).GetField("kBannedOpportunities", kTstAll), sTstTable = typeof(EnrollmentDialog).GetField("mSelectedTable", kTstAll),
            sTstDialog = typeof(TripPlannerDialog).GetField("sDialog", kTstAll), sTstResult = typeof(TripPlannerDialog).GetField("mResult", kTstAll), sTstGrid = typeof(TripPlannerDialog).GetField("mDestinationGrid", kTstAll),
            sTstLists = typeof(TripPlannerDialog).GetField("mSimTravelInfoList", kTstAll), sTstSlider = typeof(TripPlannerDialog).GetField("mDurationSlider", kTstAll);
        static readonly MethodInfo sTstModal = typeof(ModalDialog).GetMethod("StartModal", kTstAll, null, Type.EmptyTypes, null), sTstPlace = typeof(TripPlannerDialog).GetMethod("UpdateDestination", kTstAll),
            sTstSlide = typeof(TripPlannerDialog).GetMethod("UpdateSlider", kTstAll);

        static void ApplyTripStart()
        {
            if (ShortcutOn("tripwarnreal") && TstHave("tripwarnreal", sTstBanned, "TimePortal.kBannedOpportunities") && TstHave("tripwarnreal", sTstTable, "EnrollmentDialog.mSelectedTable"))
            {
                Patch(typeof(TravelUtil), "TriggerTravelToVacationWorld", new Type[] { typeof(Sim), typeof(TripPlannerDialog.Result) }, typeof(TstTripHook), "TripHook", "TripOrig");
                Patch(typeof(EnrollmentDialog), "ConfirmAccept", Type.EmptyTypes, typeof(TstEnrollHook), "AcceptHook", "AcceptOrig");
                Patch(typeof(AcceptCancelDialog), "Show", new Type[] { typeof(string) }, typeof(TstAskHook), "ShowHook", "ShowOrig");
            }
            if (ShortcutOn("tripnannytell"))
                Patch(typeof(TravelUtil), "AssurePlayerThatBabiesAndToddlersAreFine", new Type[] { typeof(Sim), typeof(List<Sim>), typeof(bool) }, typeof(TstNannyHook), "TellHook", "TellOrig");
            if (ShortcutOn("tripflagfree"))
            {
                Patch(typeof(TravelUtil), "ShowTravelToVacationWorldDialog", new Type[] { typeof(Sim), typeof(TripPlannerDialog.Result).MakeByRefType() }, typeof(TstPlanHook), "AskHook", "AskOrig");
                Patch(typeof(AcademicCareer), "EnrollInAcademicCareer", new Type[] { typeof(Sim), typeof(List<SimDescription>).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(TstTermHook), "EnrollHook", "EnrollOrig");
                World.OnWorldQuitEventHandler += delegate { sTstOrders.Clear(); sTstMissed = 0; };
            }
            if (ShortcutOn("tripplanlast") && TstHave("tripplanlast", sTstDialog, "TripPlannerDialog.sDialog") && TstHave("tripplanlast", sTstResult, "TripPlannerDialog.mResult") && TstHave("tripplanlast", sTstGrid, "TripPlannerDialog.mDestinationGrid")
                && TstHave("tripplanlast", sTstLists, "TripPlannerDialog.mSimTravelInfoList") && TstHave("tripplanlast", sTstSlider, "TripPlannerDialog.mDurationSlider") && TstHave("tripplanlast", sTstModal, "ModalDialog.StartModal")
                && TstHave("tripplanlast", sTstPlace, "TripPlannerDialog.UpdateDestination") && TstHave("tripplanlast", sTstSlide, "TripPlannerDialog.UpdateSlider"))
                Patch(typeof(TripPlannerDialog), "Show", new Type[] { typeof(List<TripPlannerDialog.IDestinationInfo>), typeof(List<int>), typeof(List<TripPlannerDialog.ISimTravelInfo>), typeof(TripPlannerDialog.ISimTravelInfo) },
                    typeof(TstDialogHook), "ShowHook", "ShowOrig");
            if (ShortcutOn("tripfundstell"))
                Patch(typeof(TravelUtil.SitInCarToTriggerTravel), "Run", Type.EmptyTypes, typeof(TstCarHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Needs the family the nanny's notice? As EA's own test, for the ones that really stay.
        internal static bool TstNannyNeeded(int grown, int small, int pets) { return grown == 0 && small + pets > 0; }

        // Is the travel mark left over? Two looks in a row, a minute apart, with no order that could still use it.
        internal static bool TstLeftOver(bool marked, bool underWay, int missed) { return marked && !underWay && missed >= 1; }

        // The place on the slider for a remembered length: the longest one that is not longer.
        internal static int TstSlot(IList<int> days, int want)
        {
            int at = 0;
            for (int i = 0; i < days.Count; i++) if (days[i] <= want) at = i;
            return at;
        }

        // ---- tripwarnreal -----------------------------------------------------------------------------------------------

        static List<Sim> sTstGoing;                                          // who travels, while EA asks its question
        static ObjectGuid sTstAsking = ObjectGuid.InvalidObjectGuid;         // the task that asks

        static bool TstLosesOne(List<Sim> going)
        {
            if (CauseEffectService.OpportunityPortal == null) return false;  // EA cancels them through the portal; without one nothing is lost
            foreach (Sim s in going)
                if (s != null && s.OpportunityManager != null)
                    foreach (OpportunityNames n in (OpportunityNames[])sTstBanned.GetValue(null)) if (s.OpportunityManager.HasOpportunity(n)) return true;
            return false;
        }

        public class TstTripHook
        {
            public static void TripHook(Sim travelInitiator, TripPlannerDialog.Result travelInfo)
            {
                List<Sim> going = new List<Sim>();
                if (travelInitiator != null) going.Add(travelInitiator);
                if (travelInfo != null && travelInfo.Sims != null) foreach (ISimDescription d in travelInfo.Sims) if (d is SimDescription && ((SimDescription)d).CreatedSim != null) going.Add(((SimDescription)d).CreatedSim);
                sTstGoing = going;
                sTstAsking = Simulator.CurrentTask;
                try { TripOrig(travelInitiator, travelInfo); }
                finally { sTstGoing = null; sTstAsking = ObjectGuid.InvalidObjectGuid; }
            }
            public static void TripOrig(Sim travelInitiator, TripPlannerDialog.Result travelInfo) { }
        }

        public class TstEnrollHook
        {
            public void AcceptHook()
            {
                try
                {
                    List<Sim> going = new List<Sim>();
                    TableContainer t = sTstTable.GetValue(this) as TableContainer;
                    for (int i = 0; t != null && i < t.NumberRows; i++)
                    {
                        TableRow row = t.GetRow(i);
                        EnrollmentDialog.EnrollmentDialogRowController c = row != null ? row.RowController as EnrollmentDialog.EnrollmentDialogRowController : null;
                        SimDescription d = c != null && c.EnrollmentData != null ? c.EnrollmentData.EnrollingSimDesc as SimDescription : null;
                        if (d != null && d.CreatedSim != null) going.Add(d.CreatedSim);
                    }
                    if (going.Count > 0) { sTstGoing = going; sTstAsking = Simulator.CurrentTask; }  // nobody read: EA's text stands
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTstWarn + 2]++; }
                try { AcceptOrig(); }
                finally { sTstGoing = null; sTstAsking = ObjectGuid.InvalidObjectGuid; }
            }
            public void AcceptOrig() { }
        }

        public class TstAskHook
        {
            public static bool ShowHook(string promptText)
            {
                try
                {
                    if (sTstGoing != null && sTstAsking == Simulator.CurrentTask && promptText != null)
                    {
                        string warn = Sims3.UI.Responder.Instance.LocalizationModel.LocalizeString("Gameplay/Objects/Miscellaneous/TimePortal:ConfirmWarningTravelWith");
                        if (!string.IsNullOrEmpty(warn) && promptText.EndsWith(warn) && !TstLosesOne(sTstGoing) && TstTry("tripwarnreal", kTstWarn))
                        {
                            TstDone(true, kTstWarn);
                            if (promptText.Length == warn.Length) return true;  // the trip: the question was only this
                            promptText = promptText.Substring(0, promptText.Length - warn.Length);  // the term: "are you sure" stays
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTstWarn + 2]++; }
                return ShowOrig(promptText);
            }
            public static bool ShowOrig(string promptText) { return false; }
        }

        // ---- tripnannytell ----------------------------------------------------------------------------------------------

        public class TstNannyHook
        {
            public static void TellHook(Sim actor, List<Sim> travelingSims, bool ignorePets)
            {
                try
                {
                    if (actor != null && (travelingSims == null || !travelingSims.Contains(actor)))
                    {
                        List<Sim> all = travelingSims != null ? new List<Sim>(travelingSims) : new List<Sim>();
                        all.Add(actor);
                        int grown = 0, small = 0, pets = 0;
                        foreach (Sim s in Household.ActiveHousehold.AllActors)
                        {
                            if (all.Contains(s)) continue;
                            if (!s.IsHuman) pets++;
                            else if (!s.SimDescription.ChildOrBelow) grown++;
                            else if (s.SimDescription.ToddlerOrBelow) small++;
                        }
                        if (TstNannyNeeded(grown, small, ignorePets ? 0 : pets) && TstTry("tripnannytell", kTstNanny))
                        {
                            travelingSims = all;  // EA's body and EA's three texts, with the full list
                            TstDone(true, kTstNanny);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTstNanny + 2]++; }
                TellOrig(actor, travelingSims, ignorePets);
            }
            public static void TellOrig(Sim actor, List<Sim> travelingSims, bool ignorePets) { }
        }

        // ---- tripflagfree -----------------------------------------------------------------------------------------------

        static readonly List<InteractionInstance> sTstOrders = new List<InteractionInstance>();  // the calls that set the mark
        static int sTstMissed;

        public class TstPlanHook
        {
            public static bool AskHook(Sim travelInitiator, out TripPlannerDialog.Result tripPlannerResult)
            {
                bool go = AskOrig(travelInitiator, out tripPlannerResult);
                if (go) TstWatch(travelInitiator);
                return go;
            }
            public static bool AskOrig(Sim travelInitiator, out TripPlannerDialog.Result tripPlannerResult) { tripPlannerResult = null; return false; }
        }

        public class TstTermHook
        {
            public static bool EnrollHook(Sim actor, out List<SimDescription> others, out int tuitionCost)
            {
                bool go = EnrollOrig(actor, out others, out tuitionCost);
                if (go) TstWatch(actor);
                return go;
            }
            public static bool EnrollOrig(Sim actor, out List<SimDescription> others, out int tuitionCost) { others = null; tuitionCost = 0; return false; }
        }

        // The mark was set for this Sim's order: look at it every minute until the trip starts or nothing is left of it.
        static void TstWatch(Sim s)
        {
            try
            {
                InteractionInstance order = s != null ? s.CurrentInteraction : null;
                if (order == null || !TravelUtil.PlayerMadeTravelRequest) return;
                bool idle = sTstOrders.Count == 0;
                sTstOrders.Add(order);
                sTstMissed = 0;
                if (idle) TstNext();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTstFlag + 2]++; }
        }

        // Never written into a save, and a save cannot start while the mark is set.
        static void TstNext() { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, TstLook, "Ts3Fixes tripflagfree", AlarmType.NeverPersisted, null); }

        static bool TstUnderWay()
        {
            if (GameStates.IsTravelling || GameStates.WorldMoveRequested || GameUtils.IsAnyTravelBasedWorld()) return true;
            Household h = Household.ActiveHousehold;
            if (h == null) return true;  // cannot tell
            foreach (Sim s in h.AllActors)
                if (s.InteractionQueue != null)
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i != null && (sTstOrders.Contains(i) || i is TravelUtil.SitInCarToTriggerTravel || i is TravelUtil.SitInMovingVanToTriggerTravelToUniversity || i.InteractionDefinition is IFutureTravelInteraction)) return true;
            return false;
        }

        static void TstLook()
        {
            try
            {
                if (!TravelUtil.PlayerMadeTravelRequest) { sTstOrders.Clear(); return; }
                bool way = TstUnderWay();
                if (TstLeftOver(true, way, sTstMissed))
                {
                    sTstOrders.Clear();
                    if (!TstTry("tripflagfree", kTstFlag)) return;
                    TravelUtil.PlayerMadeTravelRequest = false;
                    TstDone(!TravelUtil.PlayerMadeTravelRequest, kTstFlag);
                    return;
                }
                sTstMissed = way ? 0 : sTstMissed + 1;
                TstNext();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTstFlag + 2]++; }
        }

        // ---- tripplanlast -----------------------------------------------------------------------------------------------

        sealed class TstPlan { public int Place, Days; public readonly List<ulong> Sims = new List<ulong>(); }
        static readonly Dictionary<ulong, TstPlan> sTstPlans = new Dictionary<ulong, TstPlan>();  // by household; gone when the game is closed
        delegate void TstVoidFn();
        delegate void TstPlaceFn(TripPlannerDialog.IDestinationInfo d);
        delegate void TstSlideFn(int at, bool warn);

        static ulong TstFamily(TripPlannerDialog.ISimTravelInfo me)
        {
            SimDescription d = me != null ? me.SimDescription as SimDescription : null;
            return d != null && d.Household != null ? d.Household.HouseholdId : 0;
        }

        static void TstRemember(TripPlannerDialog.Result r, List<TripPlannerDialog.ISimTravelInfo> all, TripPlannerDialog.ISimTravelInfo me)
        {
            try
            {
                ulong family = TstFamily(me);
                if (r == null || r.Destination == null || family == 0) return;
                TstPlan p = new TstPlan();
                p.Place = r.Destination.Index;
                p.Days = r.Duration;  // with the extra days of the travellers; the slider holds the days without them
                all.Add(me);
                foreach (TripPlannerDialog.ISimTravelInfo i in all)
                    if (r.Sims.Contains(i.SimDescription)) { p.Sims.Add(i.SimDescription.SimDescriptionId); p.Days -= Math.Max(0, i.DurationModifier(p.Place)); }
                sTstPlans[family] = p;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTstPlan + 2]++; }
        }

        // Moves the remembered travellers over, picks place and length, each through the window's own methods. Who may not travel now
        // stays on the left with EA's reason.
        static void TstFill(TripPlannerDialog w, TstPlan p, List<TripPlannerDialog.IDestinationInfo> places, List<int> days)
        {
            int at = places.FindIndex(delegate(TripPlannerDialog.IDestinationInfo d) { return d.Index == p.Place; });
            List<TripPlannerDialog.ISimTravelInfo>[] lists = (List<TripPlannerDialog.ISimTravelInfo>[])sTstLists.GetValue(w);
            foreach (TripPlannerDialog.ISimTravelInfo i in lists[0].ToArray())
                if (string.IsNullOrEmpty(i.InvalidReason) && p.Sims.Contains(i.SimDescription.SimDescriptionId)) { lists[0].Remove(i); lists[1].Add(i); }
            if (at < 0) at = 0;
            ((ItemGrid)sTstGrid.GetValue(w)).SelectedItem = at;
            ((TstPlaceFn)Fixes.Bind(typeof(TstPlaceFn), w, sTstPlace))(places[at]);
            int slot = TstSlot(days, p.Days);
            ((Slider)sTstSlider.GetValue(w)).Value = slot;
            ((TstSlideFn)Fixes.Bind(typeof(TstSlideFn), w, sTstSlide))(slot, false);  // cuts it to what the visas allow
        }

        public class TstDialogHook
        {
            public static TripPlannerDialog.Result ShowHook(List<TripPlannerDialog.IDestinationInfo> destinations, List<int> durations, List<TripPlannerDialog.ISimTravelInfo> simTravelInfoList, TripPlannerDialog.ISimTravelInfo defaultTraveler)
            {
                List<TripPlannerDialog.ISimTravelInfo> all = new List<TripPlannerDialog.ISimTravelInfo>(simTravelInfoList);  // the window moves entries out of EA's list
                TstPlan p;
                TripPlannerDialog.Result r;
                if (!sTstPlans.TryGetValue(TstFamily(defaultTraveler), out p) || destinations.Count == 0 || !ModalDialog.EnableModalDialogs || sTstDialog.GetValue(null) != null || !TstTry("tripplanlast", kTstPlan))
                    r = ShowOrig(destinations, durations, simTravelInfoList, defaultTraveler);
                else
                {
                    // EA's body with one step more between the making and the showing of the window
                    TripPlannerDialog w = new TripPlannerDialog(destinations, durations, simTravelInfoList, defaultTraveler, ModalDialog.PauseMode.PauseSimulator);
                    sTstDialog.SetValue(null, w);
                    try { TstFill(w, p, destinations, durations); TstDone(true, kTstPlan); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTstPlan + 2]++; }
                    try { ((TstVoidFn)Fixes.Bind(typeof(TstVoidFn), w, sTstModal))(); }
                    finally { sTstDialog.SetValue(null, null); }
                    r = (TripPlannerDialog.Result)sTstResult.GetValue(w);
                }
                TstRemember(r, all, defaultTraveler);
                return r;
            }
            public static TripPlannerDialog.Result ShowOrig(List<TripPlannerDialog.IDestinationInfo> destinations, List<int> durations, List<TripPlannerDialog.ISimTravelInfo> simTravelInfoList, TripPlannerDialog.ISimTravelInfo defaultTraveler) { return null; }
        }

        // ---- tripfundstell ----------------------------------------------------------------------------------------------

        public class TstCarHook
        {
            public bool RunHook()
            {
                Sim s = null;
                try
                {
                    TravelUtil.SitInCarToTriggerTravel car = (TravelUtil.SitInCarToTriggerTravel)(object)this;
                    if (car.Actor != null && car.Actor.FamilyFunds < car.TravelCost) s = car.Actor;  // EA ends the order here, without a word
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTstFunds + 2]++; }
                bool ran = RunOrig();
                try
                {
                    if (s != null && !ran && TstTry("tripfundstell", kTstFunds))
                    {
                        s.ShowTNSIfSelectable(Sims3.UI.Responder.Instance.LocalizationModel.LocalizeString("Ui/Caption/TripPlanner:CantAfford"), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid);
                        TstDone(true, kTstFunds);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTstFunds + 2]++; }
                return ran;
            }
            public bool RunOrig() { return false; }
        }
    }
}
