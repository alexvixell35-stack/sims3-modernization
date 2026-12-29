using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Visa;

namespace Ts3Agent
{
    // Forced repros for docs/10702 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // dropoutclean and tripclockstamp make real trips; the others call the step of the trip they are about.
    public static partial class Handlers
    {
        static void RegisterForceTripHome()
        {
            Dispatcher.Register("earlybuffkeep_force", delegate (Args a) { return FthRun(a, 0); });
            Dispatcher.Register("dropoutclean_force", delegate (Args a) { return FthRun(a, 1); });
            Dispatcher.Register("earlyonlyhome_force", delegate (Args a) { return FthRun(a, 2); });
            Dispatcher.Register("tripclockstamp_force", delegate (Args a) { return FthRun(a, 3); });
            Dispatcher.Register("earlycutoff_force", delegate (Args a) { return FthRun(a, 4); });
        }

        static readonly string[] kFthSwitch = { "earlybuffkeep", "dropoutclean", "earlyonlyhome", "tripclockstamp", "earlycutoff" };
        static readonly int[] kFthWould = { 94060, 94063, 94066, 94069, 94072 };
        const BindingFlags kFthAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFthBase;
        static bool sFthSet;
        delegate void FthStoreFn(Household h);
        static bool sFthBug;
        static string sFthWhat;
        static SimDescription sFthWho;
        static ulong sFthFirst;  // the other one of the two: the game may select somebody else on arrival

        static Sim FthMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static Relationship FthRel(Sim me)
        {
            SimDescription other = sFthWho != null ? SimDescription.Find(sFthWho.SimDescriptionId) : null;  // another object in every world
            SimDescription first = sFthFirst != 0 ? SimDescription.Find(sFthFirst) : me.SimDescription;
            if (other == null || first == null) throw new McpException("one of the two travellers is not here");
            return Relationship.Get(first, other, true);
        }

        static FieldInfo FthDate(Sim me) { return typeof(LongTermRelationship).GetField("mWhenStateStarted", kFthAll); }
        static float FthAge(Sim me) { return SimClock.ElapsedTime(TimeUnit.Days, FthRel(me).LTR.WhenStateStarted); }

        static object FthDo(string what, Dictionary<string, object> r)
        {
            Sim me = FthMe();
            if (what == "change")  // the two become something else to each other during the trip
            {
                if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
                r["days_before"] = FthAge(me);
                FthDate(me).SetValue(FthRel(me).LTR, SimClock.CurrentTime());
                r["days_after"] = FthAge(me);
                return r;
            }
            SimDescription who = SimDescription.Find(sFthWho.SimDescriptionId);
            Sim s = who != null ? who.CreatedSim : null;
            if (what == "leave")
            {
                if (!GameUtils.IsUniversityWorld() || s == null) throw new McpException("the two are not at university");
                List<Sim> one = new List<Sim>(), rest = new List<Sim>();
                one.Add(s);
                foreach (Sim o in s.Household.Sims) if (o != s) rest.Add(o);
                r["wishes"] = s.DreamsAndPromisesManager != null;
                TravelUtil.TriggerTravelHomeFromUniversity(one, rest);
                return r;
            }
            if (what != "left") throw new McpException("op do: what is change, leave or left");
            bool left = GameStates.IsEarlyDepartureSim(sFthWho.SimDescriptionId);
            r["left"] = left;
            if (left)
            {
                SimDescription d = GameStates.GetEarlyDepatureSim(sFthWho.SimDescriptionId);
                bool here = d.CreatedSim != null && d.CreatedSim.InWorld, wishes = d.DnPExportData != null;
                sFthBug = here || !wishes;
                sFthWhat = "a student left university early; the wishes are saved " + wishes + ", the unseen body still stands on the lot " + here;
            }
            return r;
        }

        static object FthRun(Args a, int part)
        {
            RequireLive();
            string sw = kFthSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FthUndo(); sFthSet = true; FthSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFthSet; FthUndo(); return r; }
            if (!sFthSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 94074) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFthBase = (int[])c.Clone(); FthTrigger(part, r); return r; }
            if (op == "do") return FthDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFthBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFthWould[part];
            int would = c[ws] - sFthBase[ws], fixd = c[ws + 1] - sFthBase[ws + 1], err = c[ws + 2] - sFthBase[ws + 2];
            bool bug;
            string detail = FthRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FthSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFthSwitch[part];
            Sim me = FthMe();
            switch (sw)
            {
                case "dropoutclean":
                {
                    // two who can study; one of them is selected, for the trip takes the selected Sim
                    sFthWho = null; sFthFirst = 0;
                    Sim one = null;
                    string family = "";
                    foreach (Sim s in me.Household.Sims)
                    {
                        family += " " + s.SimDescription.Age;
                        if (!s.IsHuman || !s.SimDescription.YoungAdultOrAdult || s.SimDescription.CareerManager == null || s.SimDescription.CareerManager.DegreeManager == null) continue;
                        if (one == null) one = s; else sFthWho = s.SimDescription;
                    }
                    if (sFthWho == null) throw new McpException("the family needs two young adults or adults who can study; it has" + family);
                    Util.SelectGuard(one, new Args(new Dictionary<string, object>()));
                    if (one != me && !PlumbBob.SelectActor(one)) throw new McpException("the adult could not be selected");
                    break;
                }
                case "tripclockstamp":
                {
                    sFthWho = null;
                    foreach (Sim s in me.Household.Sims) if (s != me && !s.SimDescription.ToddlerOrBelow) sFthWho = s.SimDescription;
                    if (sFthWho == null) throw new McpException("the family needs a second traveller");
                    sFthFirst = me.SimDescription.SimDescriptionId;
                    FthDate(me).SetValue(FthRel(me).LTR, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 10f));
                    break;
                }
            }
        }

        static void FthTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFthSwitch[part];
            Sim me = FthMe();
            switch (sw)
            {
                case "earlybuffkeep":
                {
                    Type t = typeof(GameStates).GetNestedType("TravelData", kFthAll);
                    FieldInfo data = typeof(GameStates).GetField("sTravelData", kFthAll), going = typeof(GameStates).GetField("sIsChangingWorlds", kFthAll);
                    if (data.GetValue(null) != null) throw new McpException("a trip is under way");
                    List<ulong> ids = new List<ulong>();
                    ids.Add(me.SimDescription.SimDescriptionId);
                    object trip = Activator.CreateInstance(t, true);
                    FieldInfo state = t.GetField("mState", kFthAll);
                    state.SetValue(trip, Enum.Parse(state.FieldType, "EndVacation"));
                    t.GetField("mTravelerIds", kFthAll).SetValue(trip, ids);
                    t.GetField("mEarlyDepartureIds", kFthAll).SetValue(trip, ids);
                    me.BuffManager.AddElement(BuffNames.HeartBroken, Origin.FromSocialization);
                    if (!me.BuffManager.HasElement(BuffNames.HeartBroken)) throw new McpException("the moodlet was refused");
                    me.BuffManager.StoreBuffsForTravel(me.SimDescription);  // the Sim leaves early
                    try
                    {
                        data.SetValue(null, trip);
                        going.SetValue(null, true);
                        ((FthStoreFn)Delegate.CreateDelegate(typeof(FthStoreFn), typeof(GameStates).GetMethod("StoreHouseholdBuffsForTravel", kFthAll)))(me.Household);  // bind-ok: static. The trip ends for everybody
                    }
                    finally { going.SetValue(null, false); data.SetValue(null, null); }
                    int kept = 0;
                    foreach (BuffInstance b in me.SimDescription.TravelBuffs) if (b.Guid == BuffNames.HeartBroken) kept++;
                    me.BuffManager.LoadBuffsFromTravel(me.SimDescription);
                    sFthBug = kept == 0;
                    sFthWhat = "the Sim left the trip early with a broken heart; at the end of the trip it is lost " + sFthBug;
                    break;
                }
                case "dropoutclean":
                {
                    List<object> names = new List<object>();
                    names.Add(me.FullName);
                    names.Add(sFthWho.FullName);
                    Dictionary<string, object> go = new Dictionary<string, object>();
                    go["sims"] = names;
                    r["trip"] = TravelUniversity(new Args(go));
                    break;
                }
                case "earlyonlyhome":
                {
                    FieldInfo alarm = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mRideInCarAlarm", kFthAll);
                    if ((AlarmHandle)alarm.GetValue(null) != AlarmHandle.kInvalidHandle) throw new McpException("a return home is under way");
                    List<SimDescription> early = new List<SimDescription>();
                    early.Add(me.SimDescription);
                    ReturnHomeBehaviorInHomeWorld.SetupReturnHomeBehavior(new List<SimDescription>(), early);
                    sFthBug = (AlarmHandle)alarm.GetValue(null) == AlarmHandle.kInvalidHandle;
                    sFthWhat = "only a Sim who had left early comes home; nobody places the Sim " + sFthBug;
                    break;
                }
                case "tripclockstamp":
                {
                    r["days"] = FthAge(me);
                    break;
                }
                case "earlycutoff":
                {
                    InteractionInstance i = ((InteractionDefinition)typeof(GameStates).GetNestedType("PerformEarlyDepartureToHomeWorld", kFthAll).GetField("Singleton", kFthAll).GetValue(null)).CreateInstance(me, me, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false);
                    i.Cleanup();  // as after a reset while the Sim still waves goodbye
                    sFthBug = !me.InWorld;
                    sFthWhat = "the way home was cut off before the Sim left the family; the Sim is gone from the world " + sFthBug;
                    if (sFthBug) { me.AddToWorld(); me.SetOpacity(1f, 0f); }
                    break;
                }
            }
        }

        static string FthRead(int part, out bool bug)
        {
            if (kFthSwitch[part] == "tripclockstamp")
            {
                float days = FthAge(FthMe());
                sFthBug = days > 5f;
                sFthWhat = "a couple that married during the trip counts at home as together for the old time " + sFthBug + " (" + days + " days)";
            }
            bug = sFthBug;
            return sFthWhat;
        }

        static void FthUndo()
        {
            Sim me = Sim.ActiveActor;
            if (me != null) me.BuffManager.RemoveElement(BuffNames.HeartBroken);
            sFthWhat = null; sFthBug = false;
            sFthSet = false; sFthBase = null;
        }
    }
}
