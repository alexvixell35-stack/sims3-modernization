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
            Dispatcher.Register("tripwarnreal_force", delegate (Args a) { return FtsRun(a, 0); });
            Dispatcher.Register("tripnannytell_force", delegate (Args a) { return FtsRun(a, 1); });
            Dispatcher.Register("tripflagfree_force", delegate (Args a) { return FtsRun(a, 2); });
            Dispatcher.Register("tripplanlast_force", delegate (Args a) { return FtsRun(a, 3); });
            Dispatcher.Register("tripfundstell_force", delegate (Args a) { return FtsRun(a, 4); });
        }

        static readonly string[] kFtsSwitch = { "tripwarnreal", "tripnannytell", "tripflagfree", "tripplanlast", "tripfundstell" };
        static readonly int[] kFtsWould = { 94030, 94033, 94036, 94039, 94042 };
        const BindingFlags kFtsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtsBase;
        static bool sFtsSet;
        delegate void FtsClickFn(WindowBase w, UIButtonClickEventArgs e);
        delegate void FtsPlaceFn(TripPlannerDialog.IDestinationInfo d);
        delegate void FtsSlideFn(int at, bool warn);
        static bool sFtsBug;
        static string sFtsWhat;
        static List<Notification> sFtsNotes;

        static Sim FtsMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static List<Notification> FtsNotes()
        {
            List<Notification> r = new List<Notification>();
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFtsAll).GetValue(NotificationManager.Instance);
            foreach (List<Notification> l in all.Values) r.AddRange(l);
            return r;
        }

        static int FtsNew(List<Notification> before)
        {
            int n = 0;
            foreach (Notification x in FtsNotes()) if (!before.Contains(x)) n++;
            return n;
        }

        static void FtsPlan(Sim me)  // EA's own way from the phone to the planner, without the phone
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                TripPlannerDialog.Result x;
                TravelUtil.ShowTravelToVacationWorldDialog(me, out x);
                TravelUtil.PlayerMadeTravelRequest = false;
            }));
        }

        static TripPlannerDialog FtsOpen() { return typeof(TripPlannerDialog).GetField("sDialog", kFtsAll).GetValue(null) as TripPlannerDialog; }
        static object FtsPart(TripPlannerDialog w, string f) { return typeof(TripPlannerDialog).GetField(f, kFtsAll).GetValue(w); }
        static Delegate FtsFn(Type d, TripPlannerDialog w, string m) { return Delegate.CreateDelegate(d, w, typeof(TripPlannerDialog).GetMethod(m, kFtsAll)); }  // bind-ok: the window's own handlers

        static object FtsDo(string what, Dictionary<string, object> r)
        {
            if (what == "asked")  // is EA's question on the screen?
            {
                sFtsBug = UIManager.GetModalWindow() != null;
                sFtsWhat = "nobody has an opportunity that a trip cancels, the game asks about it " + sFtsBug;
                r["asked"] = sFtsBug;
                return r;
            }
            if (what == "reset")
            {
                Sim me = FtsMe();
                if (!TravelUtil.PlayerMadeTravelRequest) throw new McpException("the trip was not asked for");
                me.SetObjectToReset();
                return r;
            }
            TripPlannerDialog w = FtsOpen();
            r["open"] = w != null;
            if (what == "open") return r;
            if (w == null) throw new McpException("the planner is not open");
            List<TripPlannerDialog.ISimTravelInfo>[] lists = (List<TripPlannerDialog.ISimTravelInfo>[])FtsPart(w, "mSimTravelInfoList");
            ItemGrid places = (ItemGrid)FtsPart(w, "mDestinationGrid");
            if (what == "accept")
            {
                foreach (TripPlannerDialog.ISimTravelInfo i in lists[0].ToArray()) if (string.IsNullOrEmpty(i.InvalidReason)) { lists[0].Remove(i); lists[1].Add(i); }
                places.SelectedItem = 1;
                ((FtsPlaceFn)FtsFn(typeof(FtsPlaceFn), w, "UpdateDestination"))((TripPlannerDialog.IDestinationInfo)places.SelectedTag);
                ((FtsSlideFn)FtsFn(typeof(FtsSlideFn), w, "UpdateSlider"))(0, false);
                r["going"] = lists[1].Count;
                sFtsWhat = lists[1].Count + "";
                ((FtsClickFn)FtsFn(typeof(FtsClickFn), w, "OnOKClick"))(null, null);
                return r;
            }
            if (what != "look") throw new McpException("op do: what is asked, reset, open, accept or look");
            bool same = places.SelectedItem == 1 && lists[1].Count + "" == sFtsWhat;
            sFtsBug = !same;
            sFtsWhat = "the last trip went to place 1 with " + sFtsWhat + " companion(s); the planner opens empty " + sFtsBug + " (place " + places.SelectedItem + ", companions " + lists[1].Count + ", days " + FtsPart(w, "mCurrentDuration") + ")";
            ((FtsClickFn)FtsFn(typeof(FtsClickFn), w, "OnCancelClick"))(null, null);
            return r;
        }

        static object FtsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtsUndo(); sFtsSet = true; FtsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtsSet; FtsUndo(); return r; }
            if (!sFtsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94044) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtsBase = (int[])c.Clone(); FtsTrigger(part, r); return r; }
            if (op == "do") return FtsDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFtsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtsWould[part];
            int would = c[ws] - sFtsBase[ws], fixd = c[ws + 1] - sFtsBase[ws + 1], err = c[ws + 2] - sFtsBase[ws + 2];
            bool bug;
            string detail = FtsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtsSwitch[part];
            Sim me = FtsMe();
            switch (sw)
            {
                case "tripwarnreal":
                {
                    foreach (Sim s in me.Household.Sims) if (s.OpportunityManager != null) foreach (OpportunityNames n in (OpportunityNames[])typeof(Sims3.Gameplay.Objects.Miscellaneous.TimePortal).GetField("kBannedOpportunities", kFtsAll).GetValue(null)) if (s.OpportunityManager.HasOpportunity(n)) throw new McpException(s.FullName + " has an opportunity that really would be cancelled");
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
                    FtsPlan(me);
                    break;
                }
            }
        }

        static void FtsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtsSwitch[part];
            Sim me = FtsMe();
            switch (sw)
            {
                case "tripwarnreal":
                {
                    List<ISimDescription> going = new List<ISimDescription>();
                    going.Add(me.SimDescription);
                    TripPlannerDialog.Result trip = new TripPlannerDialog.Result(3, int.MaxValue, new TravelUtil.DestinationInfo("", "", "", "", "", 0, WorldName.France), going);  // no family can pay it: the car order ends at once
                    sFtsBug = false;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { TravelUtil.TriggerTravelToVacationWorld(me, trip); }));
                    break;
                }
                case "tripnannytell":
                {
                    FieldInfo age = typeof(SimDescription).GetField("mSimFlags", kFtsAll);
                    Sim small = null;
                    List<Sim> going = new List<Sim>();
                    foreach (Sim s in me.Household.AllActors) if (s != me) { if (small == null && s.IsHuman) small = s; else going.Add(s); }
                    if (small == null) throw new McpException("no second human in the family");
                    object was = age.GetValue(small.SimDescription);
                    List<Notification> before = FtsNotes();
                    try
                    {
                        age.SetValue(small.SimDescription, ((CASAgeGenderFlags)was & ~CASAgeGenderFlags.AgeMask) | CASAgeGenderFlags.Toddler);  // only while EA counts the family
                        TravelUtil.AssurePlayerThatBabiesAndToddlersAreFine(me, going, false);
                    }
                    finally { age.SetValue(small.SimDescription, was); }
                    sFtsBug = FtsNew(before) == 0;
                    sFtsWhat = "one parent leaves a toddler at home, no word about the nanny " + sFtsBug;
                    break;
                }
                case "tripflagfree":
                {
                    r["note"] = "the counters are taken, the planner comes next";
                    break;
                }
                case "tripplanlast":
                {
                    if (FtsOpen() == null) throw new McpException("the first planner did not open");
                    FtsDo("accept", r);
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { for (int i = 0; i < 200 && FtsOpen() != null; i++) Simulator.Sleep(0u); Simulator.Sleep(0u); FtsPlan(me); }));
                    break;
                }
                case "tripfundstell":
                {
                    // EA's own trip: NRaas Traveler puts its own version into Singleton, and the fix does not act on that one
                    InteractionDefinition ea = (InteractionDefinition)Activator.CreateInstance(typeof(TravelUtil.SitInCarToTriggerTravel).GetNestedType("Definition", kFtsAll), true);
                    TravelUtil.SitInCarToTriggerTravel car = (TravelUtil.SitInCarToTriggerTravel)ea.CreateInstance(LotManager.GetWorldLot(), me, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                    car.TravelCost = int.MaxValue;
                    car.Followers = new List<Sim>();
                    sFtsNotes = FtsNotes();
                    me.InteractionQueue.CancelAllInteractions();
                    me.InteractionQueue.Add(car);
                    break;
                }
            }
        }

        static string FtsRead(int part, out bool bug)
        {
            string sw = kFtsSwitch[part];
            if (sw == "tripflagfree")
            {
                sFtsBug = TravelUtil.PlayerMadeTravelRequest;
                sFtsWhat = "the caller was reset before the car came; travel, saving and birthdays are still blocked " + sFtsBug;
            }
            if (sw == "tripfundstell")
            {
                sFtsBug = FtsNew(sFtsNotes) == 0;
                sFtsWhat = "the car comes and the family cannot pay; no word about it " + sFtsBug;
            }
            bug = sFtsBug;
            return sFtsWhat;
        }

        static void FtsUndo()
        {
            TripPlannerDialog w = FtsOpen();
            if (w != null) ((FtsClickFn)FtsFn(typeof(FtsClickFn), w, "OnCancelClick"))(null, null);
            TravelUtil.PlayerMadeTravelRequest = false;
            sFtsNotes = null; sFtsWhat = null; sFtsBug = false;
            sFtsSet = false; sFtsBase = null;
        }
    }
}
