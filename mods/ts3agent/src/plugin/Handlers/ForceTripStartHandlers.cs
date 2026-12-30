using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/10701 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The planner and the phone call are EA's; no step starts a real trip.
    public static partial class Handlers
    {
        static void RegisterForceTripStart()
        {
            Dispatcher.Register("tripwarnreal_force", delegate (Args a) { return FtscsiRun(a, 0); });
            Dispatcher.Register("tripnannytell_force", delegate (Args a) { return FtscsiRun(a, 1); });
            Dispatcher.Register("tripflagfree_force", delegate (Args a) { return FtscsiRun(a, 2); });
            Dispatcher.Register("tripplanlast_force", delegate (Args a) { return FtscsiRun(a, 3); });
            Dispatcher.Register("tripfundstell_force", delegate (Args a) { return FtscsiRun(a, 4); });
        }

        static readonly string[] kFtscsiSwitch = { "tripwarnreal", "tripnannytell", "tripflagfree", "tripplanlast", "tripfundstell" };
        static readonly int[] kFtscsiWould = { 94030, 94033, 94036, 94039, 94042 };
        const BindingFlags kFtscsiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtscsiBase;
        static bool sFtscsiSet;
        delegate void FtscsiClickFn(WindowBase w, UIButtonClickEventArgs e);
        delegate void FtscsiPlaceFn(TripPlannerDialog.IDestinationInfo d);
        delegate void FtscsiSlideFn(int at, bool warn);
        static bool sFtscsiBug;
        static string sFtscsiWhat;
        static List<Notification> sFtscsiNotes;

        static Sim FtscsiMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static List<Notification> FtscsiNotes()
        {
            List<Notification> r = new List<Notification>();
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFtscsiAll).GetValue(NotificationManager.Instance);
            foreach (List<Notification> l in all.Values) r.AddRange(l);
            return r;
        }

        static int FtscsiNew(List<Notification> before)
        {
            int n = 0;
            foreach (Notification x in FtscsiNotes()) if (!before.Contains(x)) n++;
            return n;
        }

        static void FtscsiPlan(Sim me)  // EA's own way from the phone to the planner, without the phone
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                TripPlannerDialog.Result x;
                TravelUtil.ShowTravelToVacationWorldDialog(me, out x);
                TravelUtil.PlayerMadeTravelRequest = false;
            }));
        }

        static TripPlannerDialog FtscsiOpen() { return typeof(TripPlannerDialog).GetField("sDialog", kFtscsiAll).GetValue(null) as TripPlannerDialog; }
        static object FtscsiPart(TripPlannerDialog w, string f) { return typeof(TripPlannerDialog).GetField(f, kFtscsiAll).GetValue(w); }
        static Delegate FtscsiFn(Type d, TripPlannerDialog w, string m) { return Delegate.CreateDelegate(d, w, typeof(TripPlannerDialog).GetMethod(m, kFtscsiAll)); }  // bind-ok: the window's own handlers

        static object FtscsiDo(string what, Dictionary<string, object> r)
        {
            if (what == "asked")  // is EA's question on the screen?
            {
                sFtscsiBug = UIManager.GetModalWindow() != null;
                sFtscsiWhat = "nobody has an opportunity that a trip cancels, the game asks about it " + sFtscsiBug;
                r["asked"] = sFtscsiBug;
                return r;
            }
            if (what == "reset")
            {
                Sim me = FtscsiMe();
                if (!TravelUtil.PlayerMadeTravelRequest) throw new McpException("the trip was not asked for");
                me.SetObjectToReset();
                return r;
            }
            TripPlannerDialog w = FtscsiOpen();
            r["open"] = w != null;
            if (what == "open") return r;
            if (w == null) throw new McpException("the planner is not open");
            List<TripPlannerDialog.ISimTravelInfo>[] lists = (List<TripPlannerDialog.ISimTravelInfo>[])FtscsiPart(w, "mSimTravelInfoList");
            ItemGrid places = (ItemGrid)FtscsiPart(w, "mDestinationGrid");
            if (what == "accept")
            {
                foreach (TripPlannerDialog.ISimTravelInfo i in lists[0].ToArray()) if (string.IsNullOrEmpty(i.InvalidReason)) { lists[0].Remove(i); lists[1].Add(i); }
                places.SelectedItem = 1;
                ((FtscsiPlaceFn)FtscsiFn(typeof(FtscsiPlaceFn), w, "UpdateDestination"))((TripPlannerDialog.IDestinationInfo)places.SelectedTag);
                ((FtscsiSlideFn)FtscsiFn(typeof(FtscsiSlideFn), w, "UpdateSlider"))(0, false);
                r["going"] = lists[1].Count;
                sFtscsiWhat = lists[1].Count + "";
                ((FtscsiClickFn)FtscsiFn(typeof(FtscsiClickFn), w, "OnOKClick"))(null, null);
                return r;
            }
            if (what != "look") throw new McpException("op do: what is asked, reset, open, accept or look");
            bool same = places.SelectedItem == 1 && lists[1].Count + "" == sFtscsiWhat;
            sFtscsiBug = !same;
            sFtscsiWhat = "the last trip went to place 1 with " + sFtscsiWhat + " companion(s); the planner opens empty " + sFtscsiBug + " (place " + places.SelectedItem + ", companions " + lists[1].Count + ", days " + FtscsiPart(w, "mCurrentDuration") + ")";
            ((FtscsiClickFn)FtscsiFn(typeof(FtscsiClickFn), w, "OnCancelClick"))(null, null);
            return r;
        }

        static object FtscsiRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtscsiSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtscsiUndo(); sFtscsiSet = true; FtscsiSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtscsiSet; FtscsiUndo(); return r; }
            if (!sFtscsiSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtscsiBase = (int[])c.Clone(); FtscsiTrigger(part, r); return r; }
            if (op == "do") return FtscsiDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtscsiBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtscsiWould[part];
            int would = c[ws] - sFtscsiBase[ws], fixd = c[ws + 1] - sFtscsiBase[ws + 1], err = c[ws + 2] - sFtscsiBase[ws + 2];
            bool bug;
            string detail = FtscsiRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtscsiSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtscsiSwitch[part];
            Sim me = FtscsiMe();
            switch (sw)
            {
                case "tripwarnreal":
                {
                    foreach (Sim s in me.Household.Sims) if (s.OpportunityManager != null) foreach (OpportunityNames n in (OpportunityNames[])typeof(Sims3.Gameplay.Objects.Miscellaneous.TimePortal).GetField("kBannedOpportunities", kFtscsiAll).GetValue(null)) if (s.OpportunityManager.HasOpportunity(n)) throw new McpException(s.FullName + " has an opportunity that really would be cancelled");
                    if (!GameUtils.IsInstalled(ProductVersion.EP11)) throw new McpException("Into the Future is not installed: EA asks nothing");
                    break;
                }
                case "tripnannytell":
                {
                    if (me.Household.AllActors.Count < 2) throw new McpException("the family needs two members");
                    break;
                }
                case "tripflagfree":
                {
                    TravelUtil.PlayerMadeTravelRequest = false;
                    Sims3.Gameplay.Objects.Electronics.Phone phone = me.Inventory.Find<Sims3.Gameplay.Objects.Electronics.Phone>();
                    if (phone == null) throw new McpException("the played Sim has no phone");
                    me.InteractionQueue.CancelAllInteractions();
                    me.InteractionQueue.Add(Sims3.Gameplay.Objects.Electronics.Phone.CallTravel.Singleton.CreateInstance(phone, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    break;
                }
                case "tripplanlast":
                {
                    TravelUtil.PlayerMadeTravelRequest = false;
                    FtscsiPlan(me);
                    break;
                }
            }
        }

        static void FtscsiTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtscsiSwitch[part];
            Sim me = FtscsiMe();
            switch (sw)
            {
                case "tripwarnreal":
                {
                    List<ISimDescription> going = new List<ISimDescription>();
                    going.Add(me.SimDescription);
                    TripPlannerDialog.Result trip = new TripPlannerDialog.Result(3, int.MaxValue, new TravelUtil.DestinationInfo("", "", "", "", "", 0, WorldName.France), going);  // no family can pay it: the car order ends at once
                    sFtscsiBug = false;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { TravelUtil.TriggerTravelToVacationWorld(me, trip); }));
                    break;
                }
                case "tripnannytell":
                {
                    FieldInfo age = typeof(SimDescription).GetField("mSimFlags", kFtscsiAll);
                    Sim small = null;
                    List<Sim> going = new List<Sim>();
                    foreach (Sim s in me.Household.AllActors) if (s != me) { if (small == null && s.IsHuman) small = s; else going.Add(s); }
                    if (small == null) throw new McpException("no second human in the family");
                    object was = age.GetValue(small.SimDescription);
                    List<Notification> before = FtscsiNotes();
                    try
                    {
                        age.SetValue(small.SimDescription, ((CASAgeGenderFlags)was & ~CASAgeGenderFlags.AgeMask) | CASAgeGenderFlags.Toddler);  // only while EA counts the family
                        TravelUtil.AssurePlayerThatBabiesAndToddlersAreFine(me, going, false);
                    }
                    finally { age.SetValue(small.SimDescription, was); }
                    sFtscsiBug = FtscsiNew(before) == 0;
                    sFtscsiWhat = "one parent leaves a toddler at home, no word about the nanny " + sFtscsiBug;
                    break;
                }
                case "tripflagfree":
                {
                    r["note"] = "the counters are taken, the planner comes next";
                    break;
                }
                case "tripplanlast":
                {
                    if (FtscsiOpen() == null) throw new McpException("the first planner did not open");
                    FtscsiDo("accept", r);
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { for (int i = 0; i < 200 && FtscsiOpen() != null; i++) Simulator.Sleep(0u); Simulator.Sleep(0u); FtscsiPlan(me); }));
                    break;
                }
                case "tripfundstell":
                {
                    // EA's own trip: NRaas Traveler puts its own version into Singleton, and the fix does not act on that one
                    InteractionDefinition ea = (InteractionDefinition)Activator.CreateInstance(typeof(TravelUtil.SitInCarToTriggerTravel).GetNestedType("Definition", kFtscsiAll), true);
                    TravelUtil.SitInCarToTriggerTravel car = (TravelUtil.SitInCarToTriggerTravel)ea.CreateInstance(LotManager.GetWorldLot(), me, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                    car.TravelCost = int.MaxValue;
                    car.Followers = new List<Sim>();
                    sFtscsiNotes = FtscsiNotes();
                    me.InteractionQueue.CancelAllInteractions();
                    me.InteractionQueue.Add(car);
                    break;
                }
            }
        }

        static string FtscsiRead(int part, out bool bug)
        {
            string sw = kFtscsiSwitch[part];
            if (sw == "tripflagfree")
            {
                sFtscsiBug = TravelUtil.PlayerMadeTravelRequest;
                sFtscsiWhat = "the caller was reset before the car came; travel, saving and birthdays are still blocked " + sFtscsiBug;
            }
            if (sw == "tripfundstell")
            {
                sFtscsiBug = FtscsiNew(sFtscsiNotes) == 0;
                sFtscsiWhat = "the car comes and the family cannot pay; no word about it " + sFtscsiBug;
            }
            bug = sFtscsiBug;
            return sFtscsiWhat;
        }

        static void FtscsiUndo()
        {
            TripPlannerDialog w = FtscsiOpen();
            if (w != null) ((FtscsiClickFn)FtscsiFn(typeof(FtscsiClickFn), w, "OnCancelClick"))(null, null);
            TravelUtil.PlayerMadeTravelRequest = false;
            sFtscsiNotes = null; sFtscsiWhat = null; sFtscsiBug = false;
            sFtscsiSet = false; sFtscsiBase = null;
        }
    }
}
