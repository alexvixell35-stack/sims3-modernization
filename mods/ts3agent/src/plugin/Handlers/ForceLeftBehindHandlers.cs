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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12355, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceLeftBehind()
        {
            Dispatcher.Register("duelcar_force", LbhfCar);
            Dispatcher.Register("boatfishcount_force", LbhfBoat);
            Dispatcher.Register("daycarechildreset_force", LbhfKid);
            Dispatcher.Register("singagramleft_force", LbhfSinger);
        }

        const BindingFlags kLbhfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool LbhfCond();
        delegate bool LbhfWant(Sim s);
        delegate void LbhfBack();

        static IEnumerator<string> sLbhfRun;
        static string sLbhfSwitch, sLbhfState, sLbhfError, sLbhfWhat;
        static bool sLbhfDone, sLbhfBug, sLbhfGood;
        static int[] sLbhfBase;
        static int sLbhfWould, sLbhfFixed;
        static readonly List<LbhfBack> sLbhfBack = new List<LbhfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sLbhfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object LbhfCar(Args a)
        {
            RequireLive();
            return LbhfOp(a, "duelcar");
        }

        static object LbhfBoat(Args a)
        {
            RequireLive();
            return LbhfOp(a, "boatfishcount");
        }

        static object LbhfKid(Args a)
        {
            RequireLive();
            return LbhfOp(a, "daycarechildreset");
        }

        static object LbhfSinger(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            return op == "old" || op == "keep" || op == "loaded" ? LbhfSaved(op) : LbhfOp(a, "singagramleft");
        }

        static object LbhfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = LbhfUndo(); return r; }
            if (op == "start")
            {
                LbhfUndo();
                sLbhfSwitch = sw;
                sLbhfRun = LbhfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sLbhfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sLbhfRun != null)
                {
                    try
                    {
                        if (sLbhfRun.MoveNext()) sLbhfState = sLbhfRun.Current;
                        else { sLbhfRun = null; sLbhfDone = true; sLbhfState = "done"; }
                    }
                    catch (Exception e) { sLbhfRun = null; sLbhfError = sLbhfState + ": " + e.Message; }
                }
                r["done"] = sLbhfDone; r["state"] = sLbhfState;
                if (sLbhfError != null) r["error"] = sLbhfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sLbhfDone) throw new McpException(sw + "_force: the run is not finished: " + (sLbhfError ?? sLbhfState));
            string verdict = sLbhfBug && !sLbhfGood && sLbhfWould > 0 && sLbhfFixed == 0 ? "BROKEN" : sLbhfGood && !sLbhfBug && sLbhfFixed > 0 && sLbhfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sLbhfWhat + "; controls ok; would " + sLbhfWould + ", fixed " + sLbhfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> LbhfRunOf(string sw)
        {
            return sw == "duelcar" ? LbhfCarRun() : sw == "boatfishcount" ? LbhfBoatRun() : sw == "daycarechildreset" ? LbhfKidRun() : LbhfSingerRun();
        }

        static int LbhfUndo()
        {
            int n = sLbhfBack.Count;
            sLbhfRun = null; sLbhfSwitch = null; sLbhfState = null; sLbhfError = null; sLbhfWhat = null; sLbhfBase = null;
            sLbhfDone = sLbhfBug = sLbhfGood = false; sLbhfWould = sLbhfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sLbhfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("left behind undo: " + e.Message); }
            sLbhfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] LbhfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 118155) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void LbhfMark() { sLbhfBase = (int[])LbhfCounters().Clone(); }

        static int LbhfMoved(int which)
        {
            string sw = sLbhfSwitch;
            int slot = (sw == "duelcar" ? 118141 : sw == "boatfishcount" ? 118144 : sw == "daycarechildreset" ? 118148 : 118151) + which;
            return LbhfCounters()[slot] - sLbhfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void LbhfTake()
        {
            sLbhfWould = LbhfMoved(0); sLbhfFixed = LbhfMoved(1);
            if (LbhfMoved(2) != 0) throw new McpException("errors counted: " + LbhfMoved(2));
        }

        static void LbhfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (LbhfMoved(0) != 0 || LbhfMoved(1) != 0 || LbhfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> LbhfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object LbhfGet(object o, Type t, string f) { return t.GetField(f, kLbhfAll).GetValue(o); }

        static IEnumerable<string> LbhfUntil(string what, float minutes, LbhfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance LbhfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim LbhfPick(LbhfWant want)
        {
            if (sLbhfPicked.Count == 0) sLbhfBack.Add(delegate { sLbhfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sLbhfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sLbhfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sLbhfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        static void LbhfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static bool LbhfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }
        // A grown-up of the played household, awake and in the world. Undo gives him his free will back.
        static Sim LbhfPlayed(LbhfWant want)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.LotHome == null || s.Parent != null || s.IsSleeping || s.SimDescription.IsPregnant || want != null && !want(s)) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
                sLbhfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); } });
                return s;
            }
            throw new McpException("setup: no fitting grown-up of the played household is in the world");
        }

        // EA's own phone call, from the moment somebody answers.
        delegate Phone.Call.ConversationBehavior LbhfConnectedFn();
        static void LbhfCall(string call, InteractionDefinition def, Sim caller, Sim other)
        {
            Phone p = null;
            foreach (Phone x in caller.Inventory.FindAll<Phone>(false)) p = x;
            if (p == null) throw new McpException("setup: the caller has no phone");
            Type t = typeof(Phone).GetNestedType(call, kLbhfAll);
            if (def == null) def = (InteractionDefinition)t.GetField("Singleton", kLbhfAll).GetValue(null);
            InteractionInstance i = def.CreateInstance(p, caller, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.SelectedObjects = new List<object>(new object[] { other });
            ((LbhfConnectedFn)Delegate.CreateDelegate(typeof(LbhfConnectedFn), i, t.GetMethod("OnCallConnected", kLbhfAll)))();  // bind-ok: a plain method with a body; a fix hooks it, Invoke would refuse the target
        }

        static List<CarService> LbhfCars() { return new List<CarService>(Sims3.Gameplay.Queries.GetObjects<CarService>()); }

        static T LbhfFind<T>(Sim s) where T : class
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is T) return (T)(object)i;
            return null;
        }

        static bool LbhfThere(CarService c) { return c != null && !c.HasBeenDestroyed; }

        // ---- duelcar: one sound call, then one whose rival is reset while he drives

        static IEnumerable<string> LbhfCarRun()
        {
            Sim me = LbhfPlayed(delegate (Sim s) { return s.LotCurrent == s.LotHome; }), rival = LbhfPick(null);
            CarService[] car = new CarService[3];
            sLbhfBack.Add(delegate { foreach (CarService c in car) LbhfDestroy(c); });

            // control: the same drive without EA's sign-up order behind it. Its car belongs to nobody we know and must stay
            LbhfMark();
            car[0] = CarNpcManager.Singleton.CreateServiceCar(Sims3.Gameplay.Services.ServiceType.None);
            LbhfOrder(new DriveToLotInServiceCar.Definition(car[0], true, false), me.LotHome, rival);
            foreach (string w in LbhfUntil("control: he drives here", 240f, delegate { return LbhfFind<DriveToLotInServiceCar>(rival) == null; })) yield return w;
            foreach (string w in LbhfRest("control", 3)) yield return w;
            LbhfControl("a drive without a duel keeps its car", LbhfThere(car[0]));
            LbhfDestroy(car[0]);

            LbhfMark();
            for (int k = 1; k < 3; k++)
            {
                LbhfCall("CallChallengePerformanceDuel", null, me, rival);
                DriveToLotInServiceCar go = LbhfFind<DriveToLotInServiceCar>(rival);
                if (go == null) throw new McpException("setup: the call sent nobody");
                car[k] = ((DriveToLotInServiceCar.Definition)go.InteractionDefinition).Car;
                if (k == 2)
                {
                    foreach (string w in LbhfUntil("he is on his way", 120f, delegate { return car[2].Driver == rival; })) yield return w;
                    rival.SetObjectToReset();
                }
                foreach (string w in LbhfUntil("the rival comes", 240f, delegate { return LbhfFind<SignUpForSimFest>(rival) == null; })) yield return w;
                DateAndTime from = SimClock.CurrentTime();
                foreach (string w in LbhfUntil("after the sign-up", 30f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) > 10f; })) yield return w;
                if (rival.HasBeenDestroyed) throw new McpException("control failed: the rival is gone");
            }
            LbhfTake();
            sLbhfBug = LbhfThere(car[1]) && LbhfThere(car[2]);
            sLbhfGood = !LbhfThere(car[1]) && !LbhfThere(car[2]);
            sLbhfWhat = "car still there after the rival came " + LbhfThere(car[1]) + ", after he was reset on the way " + LbhfThere(car[2]);
        }

        // ---- boatfishcount: EA's fishing order and its boat, put together by hand; nobody sails

        static FishHere LbhfFish(Boat b, Sim s)
        {
            FishHere f = (FishHere)FishHere.Singleton.CreateInstance(Sims3.Gameplay.Core.Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            typeof(FishHere).GetField("mSittingInBoatPosture", kLbhfAll).SetValue(f, new SittingInBoat(b, s, Slot.ContainmentSlot_1, ""));  // the first thing its Run does
            return f;
        }

        static void LbhfBegin(Boat b, FishHere f, Sim s)  // the count and the line, as its Run does them
        {
            b.SimStartedFishing(s);
            typeof(FishHere).GetField("mFishingLineVfx", kLbhfAll).SetValue(f, VisualEffect.Create("fishingLine"));
        }

        static IEnumerable<string> LbhfBoatRun()
        {
            Sim s = LbhfPick(null);
            Boat b = null;
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("boat") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                b = o as BoatRowBoat;
                if (b != null) break;
                LbhfDestroy(o);
            }
            if (b == null) throw new McpException("setup: no rowing boat (Island Paradise missing?)");
            sLbhfBack.Add(delegate { LbhfDestroy(b); });
            yield return "the boat is there";

            // control: he fishes and stops
            LbhfMark();
            FishHere f = LbhfFish(b, s);
            LbhfBegin(b, f, s);
            int during = b.NumSimsFishing;
            f.Cleanup();
            LbhfControl("one angler counts " + during + ", after him " + b.NumSimsFishing, during == 1 && b.NumSimsFishing == 0);

            // the case: the order gives up before it began, then another one really fishes
            LbhfMark();
            LbhfFish(b, s).Cleanup();
            int left = b.NumSimsFishing;
            f = LbhfFish(b, s);
            LbhfBegin(b, f, s);
            during = b.NumSimsFishing;
            f.Cleanup();
            // a count below zero from an old save
            typeof(Boat).GetField("mNumSimsFishing", kLbhfAll).SetValue(b, -2);
            f = LbhfFish(b, s);
            LbhfBegin(b, f, s);
            int old = b.NumSimsFishing;
            f.Cleanup();
            LbhfTake();
            sLbhfBug = left == -1 && during == 0 && old == -1;
            sLbhfGood = left == 0 && during == 1 && old == 1 && b.NumSimsFishing == 0;
            sLbhfWhat = "after an order that never began the boat counts " + left + ", with one angler " + during + ", with one angler in an old save " + old;
        }

        // ---- daycarechildreset: a played grown-up runs the daycare for the test

        static Sim LbhfSchoolChild(Sim not)
        {
            foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (c == null || c.HasBeenDestroyed || !c.InWorld || !c.IsHuman || !c.SimDescription.Child || c.IsSelectable || c.Household == null || c.Household.IsSpecialHousehold || c.LotHome == null || c.LotHome == not.LotHome || c.Parent != null || c.IsSleeping || c.SimDescription.IsGhost) continue;
                return c;
            }
            throw new McpException("setup: no school-age child nobody plays is in the world");
        }

        static bool LbhfAlarm(DaycareTransportSituation t) { return (AlarmHandle)typeof(DaycareTransportSituation).GetField("mRetryFailAlarmHandle", kLbhfAll).GetValue(t) != AlarmHandle.kInvalidHandle; }

        static IEnumerable<string> LbhfKidRun()
        {
            Sim me = LbhfPlayed(null), child = LbhfSchoolChild(me);
            Vector3 was = child.Position;
            Vector3 gate = me.LotHome.EntryPoint();
            sLbhfBack.Add(delegate { if (!child.HasBeenDestroyed) child.SetPosition(was); });
            // his own job waits outside for the test, untouched, and comes back after the daycare is gone (undo runs the newest first)
            FieldInfo job = typeof(CareerManager).GetField("mJob", kLbhfAll);
            Occupation own = me.Occupation;
            if (own != null)
            {
                if (job == null) throw new McpException("setup: the career manager has no field for the job");
                job.SetValue(me.CareerManager, null);
                sLbhfBack.Add(delegate { if (!me.HasBeenDestroyed) job.SetValue(me.CareerManager, own); });
            }
            if (!me.SimDescription.AcquireOccupation(new AcquireOccupationParameters(OccupationNames.Daycare, false, false))) throw new McpException("setup: no Daycare career (Generations missing?)");
            Daycare d = me.Occupation as Daycare;
            sLbhfBack.Add(delegate { if (me.Occupation is Daycare) me.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug); });
            if (d == null) throw new McpException("setup: the career is not the daycare");
            System.Collections.IDictionary kids = (System.Collections.IDictionary)typeof(Daycare).GetField("mDaycareChildManagers", kLbhfAll).GetValue(d);
            ulong id = child.SimDescription.SimDescriptionId;
            if (!kids.Contains(id)) kids.Add(id, new DaycareChildManager(child.SimDescription, d));
            int stuck = 0, sent = 0;
            string what = "";
            for (int home = 0; home < 2; home++)
            {
                child.InteractionQueue.CancelAllInteractions();
                if (home == 1) child.SetPosition(gate);
                yield return "the child is ready";
                DaycareTransportSituation t = home == 0 ? (DaycareTransportSituation)DaycareChildArriveSituation.CreateSituation(d, child.SimDescription) : DaycareChildLeaveSituation.CreateSituation(d, child.SimDescription);
                sLbhfBack.Add(delegate { if (!t.SituationExited) t.TerminateSituation(); });
                foreach (string w in LbhfUntil("the child sets off", 20f, delegate { return child.InteractionQueue.GetCurrentInteraction() != null; })) yield return w;

                // control: the order fails without a reset; EA sets its retry itself
                LbhfMark();
                child.InteractionQueue.CancelAllInteractions();
                foreach (string w in LbhfUntil("control: the order fails", 20f, delegate { return LbhfAlarm(t) || t.SituationExited; })) yield return w;
                LbhfControl("a failed order is tried again by EA", !t.SituationExited);
                foreach (string w in LbhfUntil("control: EA sends the child again", 15f, delegate { return child.InteractionQueue.GetCurrentInteraction() != null; })) yield return w;

                child.SetObjectToReset();
                foreach (string w in LbhfRest("after the reset", 2)) yield return w;
                if (t.SituationExited) throw new McpException("setup: the reset ended the trip");
                DateAndTime from = SimClock.CurrentTime();
                bool again = false;
                foreach (string w in LbhfUntil("does anybody send the child on?", 30f, delegate { again |= child.InteractionQueue.Count > 0; return again || SimClock.ElapsedTime(TimeUnit.Minutes, from) > 15f; })) yield return w;
                if (again) sent++; else stuck++;
                what += (home == 0 ? "reset on the way in: sent on " : ", on the way home: sent on ") + again;
                LbhfTakeMore();
                if (!t.SituationExited) t.TerminateSituation();
            }
            sLbhfBug = stuck == 2;
            sLbhfGood = sent == 2;
            sLbhfWhat = what;
        }

        // As LbhfTake, for a run whose controls stand between its cases.
        static void LbhfTakeMore()
        {
            int would = sLbhfWould, good = sLbhfFixed;
            LbhfTake();
            sLbhfWould += would; sLbhfFixed += good;
        }

        // ---- singagramleft: EA's order by phone, twice; the second singer becomes a friend and must stay

        static readonly FieldInfo sLbhfFlag = typeof(Sim).GetField("mSingAGramSim", kLbhfAll);

        static List<SimDescription> LbhfSingers()
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (SimDescription d in Household.NpcHousehold.AllSimDescriptions)
                if (d.CreatedSim != null && (bool)sLbhfFlag.GetValue(d.CreatedSim)) l.Add(d);
            return l;
        }

        static SimDescription LbhfGram(Sim me, Sim other)
        {
            List<SimDescription> before = LbhfSingers();
            Type t = typeof(Phone).GetNestedType("CallForSingAGram", kLbhfAll).GetNestedType("Definition", kLbhfAll);
            int had = me.FamilyFunds;
            LbhfCall("CallForSingAGram", (InteractionDefinition)Activator.CreateInstance(t, new object[] { "Celebration", SingerCareer.SingAGrams.Celebration }), me, other);
            me.ModifyFunds(had - me.FamilyFunds);
            foreach (SimDescription d in LbhfSingers()) if (!before.Contains(d)) return d;
            throw new McpException("setup: the call sent no singer");
        }

        // Who gets the song. Never the caller: EA's picker does not offer him, and after the song EA reads the relationship between
        // the two, which is null for one and the same Sim. That error got the singer reset, and an error catcher deletes him then.
        static Sim LbhfListener(Sim me)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != me && s.IsSelectable && s.IsHuman && s.InWorld && s.LotCurrent == me.LotHome && s.SimDescription.YoungAdultOrAbove && s.Parent == null && !s.IsSleeping && !s.SimDescription.IsPregnant)
                    return LbhfPlayed(delegate (Sim x) { return x == s; });
            return LbhfPick(delegate (Sim x) { return x.SimDescription.YoungAdultOrAbove && x.LotCurrent == x.LotHome; });
        }

        static bool LbhfLeaves(Sim s) { return !s.HasBeenDestroyed && s.InteractionQueue.GetCurrentInteraction() is Sims3.Gameplay.Core.DriveAwayInServiceCar; }

        // The caller's relationship with a singer, "none" without one; by id, so that it can be asked after a load.
        static string LbhfTie(ulong id)
        {
            SimDescription a = SimDescription.Find(sLbhfCaller), b = SimDescription.Find(id);
            Relationship r = a == null || b == null ? null : Relationship.Get(a, b, false);
            return r == null ? "none" : r.CurrentLTR.ToString();
        }

        static string LbhfLookById(string who, ulong id)
        {
            SimDescription a = SimDescription.Find(sLbhfCaller), d = SimDescription.Find(id);
            return "; " + who + " " + (d == null ? "[no record]" : a == null ? "[the caller has no record]" : d.CreatedSim == null ? "[record without a Sim, in the save's service household " + LbhfListed(d) + ", relationship " + LbhfTie(id) + "]" : LbhfLook(d.CreatedSim, d, a));
        }

        static ulong sLbhfCaller;
        static string sLbhfFriendTie;  // before the save
        static ulong sLbhfOld;  // left behind with the switch off, before the save
        static ulong[] sLbhfIds;  // the removed singer and the friend; read again after this test's own load

        static object LbhfSaved(string op)
        {
            if (sLbhfIds == null) throw new McpException("setup: the two singers have not come yet");
            if (op == "old")  // after a run with the switch off: its second singer is the one an older save holds
            {
                if (!sLbhfDone || !sLbhfBug) throw new McpException("setup: no hidden singer was left behind");
                sLbhfOld = sLbhfIds[0];
                sLbhfBack.Clear();
                return new Dictionary<string, object> { { "line", "off: a hidden singer is left behind, as an older save has them" } };
            }
            bool gone = SimDescription.Find(sLbhfIds[0]) == null, friend = LbhfSimThere(sLbhfIds[1]), old = LbhfSimThere(sLbhfOld);
            string tie = LbhfTie(sLbhfIds[1]), look = LbhfLookById("removed one", sLbhfIds[0]) + LbhfLookById("friend", sLbhfIds[1]) + LbhfLookById("older one", sLbhfOld);
            Dictionary<string, object> r = Util.Obj();
            if (op == "keep")
            {
                if (!sLbhfDone || !sLbhfGood) throw new McpException("control failed: the second singer was not removed");
                sLbhfBack.Clear();  // nothing of this session may be undone in the loaded one
                sLbhfFriendTie = tie;
                bool tied = tie != "none" && tie != "Stranger" && tie != "Undefined";
                r["line"] = (gone && friend && tied && old ? "on: removed, the friend and the older singer stay; ready to save" : "on: WRONG: removed " + gone + ", friend there " + friend + ", older singer there " + old) + ", the friend is " + tie + look;
                return r;
            }
            r["line"] = "after the load: removed singer there " + !gone + ", friend there " + friend + ", older singer there " + old + ", the friend was " + sLbhfFriendTie + " and is " + tie + "; verdict: " + (gone && friend && old && tie == sLbhfFriendTie ? "HEALED" : "NOT HEALED") + look;
            sLbhfIds = null; sLbhfOld = 0; sLbhfCaller = 0; sLbhfFriendTie = null;
            return r;
        }

        static bool LbhfSimThere(ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            return d != null && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed && LbhfListed(d);
        }

        static bool LbhfListed(SimDescription d) { return Household.NpcHousehold.Contains(d); }

        // Everything a verdict on a singer rests on, so that a failed control names its reason.
        static string LbhfLook(Sim s, SimDescription d, SimDescription me)
        {
            InteractionInstance head = s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction();
            Relationship r = Relationship.Get(me, d, false);
            return "[Sim object there " + (Simulator.GetProxy(s.ObjectId) != null) + ", record names " + (d.CreatedSim == s ? "him" : d.CreatedSim == null ? "no Sim" : "another Sim")
                + ", in the save's service household " + LbhfListed(d) + ", in the world " + s.InWorld + ", order " + (head == null ? "none" : head.GetType().Name)
                + ", relationship " + (r == null ? "none" : r.CurrentLTR + " " + r.LTR.Liking) + ", switch " + (ModOn("singagramleft") == true ? "on" : "off")
                + ", would " + LbhfMoved(0) + ", removed by the fix " + LbhfMoved(1) + ", errors " + LbhfMoved(2) + ", kept " + LbhfMoved(3) + "]";
        }

        // Why the fix keeps him, in its own words; "nothing" when it would take him.
        static string LbhfWhy(Sim s, SimDescription d)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod("LbhPart", kLbhfAll);
                if (m != null) return (string)m.Invoke(null, new object[] { d, s }) ?? "nothing";
            }
            throw new McpException("setup: ts3fixes has no LbhPart (an older package)");
        }

        static IEnumerable<string> LbhfSingerRun()
        {
            Sim me = LbhfPlayed(delegate (Sim s) { return s.LotCurrent == s.LotHome; });
            Sim to = LbhfListener(me);
            Lot where = to.LotCurrent;
            sLbhfCaller = me.SimDescription.SimDescriptionId;
            // control: a singer who made friends with the household stays
            LbhfMark();
            SimDescription friend = LbhfGram(me, to);
            Sim fs = friend.CreatedSim;
            sLbhfBack.Add(delegate { if (LbhfListed(friend)) { LbhfDestroy(friend.CreatedSim); friend.Dispose(); } });
            Sims3.Gameplay.Socializing.Relationship.Get(me, fs, true).LTR.SetLiking(80f);
            string first = LbhfLook(fs, friend, me.SimDescription), last = first, gone = null;
            bool left = false;
            if (LbhfWhy(fs, friend) != "relationship") throw new McpException("setup: the first singer is no friend for the fix: " + LbhfWhy(fs, friend) + " " + first);
            foreach (string w in LbhfUntil("control: the first singer does his job", 600f, delegate { left |= LbhfLeaves(fs); if (!fs.HasBeenDestroyed && LbhfListed(friend)) last = LbhfLook(fs, friend, me.SimDescription); return fs.HasBeenDestroyed || LbhfFind<Sims3.Gameplay.Core.DriveAwayInServiceCar>(fs) == null; })) yield return w;
            foreach (string w in LbhfRest("control", 3))
            {
                if (fs.HasBeenDestroyed || !LbhfListed(friend)) { if (gone == null) gone = LbhfLook(fs, friend, me.SimDescription); }
                else last = LbhfLook(fs, friend, me.SimDescription);
                yield return w;
            }
            string found = "at the start " + first + "; last seen " + last + (gone == null ? "" : "; first seen gone " + gone) + "; now " + LbhfLook(fs, friend, me.SimDescription);
            if (!left) throw new McpException("setup: the first singer never began to drive away, his song ended in an error: " + found);
            LbhfControl("a singer who is a friend stays: " + found, !fs.HasBeenDestroyed && LbhfListed(friend));
            string why = LbhfWhy(fs, friend);
            LbhfControl("the fix keeps him because he is a friend: " + why + ", " + found, why == "relationship" && LbhfMoved(3) == 1);

            LbhfMark();
            SimDescription d = LbhfGram(me, to);
            Sim singer = d.CreatedSim;
            sLbhfBack.Add(delegate { if (LbhfListed(d)) { LbhfDestroy(d.CreatedSim); d.Dispose(); } });
            bool sang = false, went = false;
            foreach (string w in LbhfUntil("the second singer does his job", 600f, delegate { went |= LbhfLeaves(singer); sang |= !singer.HasBeenDestroyed && singer.LotCurrent == where; return singer.HasBeenDestroyed || LbhfFind<Sims3.Gameplay.Core.DriveAwayInServiceCar>(singer) == null; })) yield return w;
            foreach (string w in LbhfRest("after the job", 5)) yield return w;
            if (!sang) throw new McpException("setup: the singer never came to the lot");
            if (!went) throw new McpException("setup: the second singer never began to drive away, his song ended in an error: " + LbhfLook(singer, d, me.SimDescription));
            LbhfTake();
            sLbhfIds = new ulong[] { d.SimDescriptionId, friend.SimDescriptionId };
            sLbhfBug = LbhfListed(d) && !singer.HasBeenDestroyed && !singer.InWorld;
            sLbhfGood = !LbhfListed(d) && singer.HasBeenDestroyed && SimDescription.Find(d.SimDescriptionId) == null;
            sLbhfWhat = "after the job the singer is still in the service household " + LbhfListed(d) + ", his Sim still exists " + !singer.HasBeenDestroyed + " " + LbhfLook(singer, d, me.SimDescription) + "; the friend stays because of: " + why + " " + LbhfLook(fs, friend, me.SimDescription);
        }
    }
}
