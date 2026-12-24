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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9600 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot: grown Sims of the household (NPCs when there are too few) and a baby made for the test; undo takes it away.
    // babynight counts one night of the household for the soak queue.
    public static partial class Handlers
    {
        static void RegisterForceBabyNights()
        {
            Dispatcher.Register("babynight", FbnNight);
            Dispatcher.Register("babyclaim", FbnClaimOp);
            Dispatcher.Register("babyneedfirst_force", delegate (Args a) { return FbnRun(a, 0); });
            Dispatcher.Register("babyoneclaim_force", delegate (Args a) { return FbnRun(a, 1); });
            Dispatcher.Register("babywalkone_force", delegate (Args a) { return FbnRun(a, 2); });
            Dispatcher.Register("backtobed_force", delegate (Args a) { return FbnRun(a, 3); });
        }

        static readonly string[] kFbnSwitch = { "babyneedfirst", "babyoneclaim", "babywalkone", "backtobed" };
        static readonly int[] kFbnWould = { 83000, 83003, 83006, 83009 };
        const BindingFlags kFbnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbnBase;
        static bool sFbnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbnPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FbnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFbnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFbnMade = new List<GameObject>();
        delegate void FbnVoidFn();
        static object FbnGet(object o, Type t, string f) { return t.GetField(f, kFbnAll).GetValue(o); }
        static void FbnSet(object o, Type t, string f, object v) { t.GetField(f, kFbnAll).SetValue(o, v); }
        static Delegate FbnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FbnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFbnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFbnKids = new List<Sim>();
        static Sim FbnKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFbnKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FbnKidsAway()
        {
            foreach (Sim s in sFbnKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFbnKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFbnHeld = new List<Sim>();
        static Sim FbnGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFbnSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FbnTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFbnHeld.Add(s); }
                return s;
            }
            Sim n = FbnPick(sFbnSims);
            FbnTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFbnHeld.Add(n); }
            return n;
        }

        static void FbnTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        // A few metres from the child, where EA's own way to it (ReactToDisturbance.Run) can be planned
        static void FbnApart(Sim s, Sim child)
        {
            for (int i = 0; i < 48; i++)
            {
                double w = Math.PI * i / 8, m = 4 + i / 16 * 2;  // 4, 6 and 8 m, our numbers
                Vector3 at = child.Position + new Vector3((float)(m * Math.Cos(w)), 0f, (float)(m * Math.Sin(w))), to = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to) || (at - child.Position).Length() < 3f) continue;
                s.SetPosition(at); s.SetForward(to);
                if (s.LotCurrent != child.LotCurrent) continue;
                Route way = s.CreateRoute();
                way.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                way.PlanToPointRadius(child, child.Position, ReactToDisturbance.kRouteRadiusForReaction, RouteOrientationPreference.TowardsObject, s.LotCurrent.LotId, new int[] { child.RoomId });
                if (way.PlanResult.Succeeded()) return;
            }
            throw new McpException("setup: no place from which the second Sim can walk to the baby");
        }

        static void FbnLetGo()
        {
            foreach (Sim s in sFbnHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFbnHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FbnHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFbnSims = new Sim[2];
        static Vector3 sFbnFrom;
        static bool sFbnBug;
        static string sFbnWhat;
        static InteractionDefinition PutChildInCrib() { return (InteractionDefinition)typeof(PickUpChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutChildInCrib").GetField("Singleton", kFbnAll).GetValue(null); }

        // ---- babyclaim: the claim of babyoneclaim on the player's own switch setting ----------------------------------------
        //   op setup {child: baby|chair}  a hungry baby on the floor, or a hungry toddler sitting in the high chair (SIMULATED: nobody puts it there)
        //   op claim {how}                the first Sim gets an action for the child; answers with the line of op check, then does op break if how is given
        //   op break {how: cancel|reset|leave|noroute}  what ends it
        //   op check                      what the second Sim may do: "babyclaim (switch on): first Sim busy with the child True; the other
        //                                 one may go there False, stops his own activity for it False"
        static bool sFbnChair;
        static Vector3 sFbnChildAt, sFbnHomeAt;
        static object FbnClaimOp(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { if (sFbnKids.Count > 0 && !sFbnChair) sFbnKids[0].SetPosition(sFbnChildAt); FbnUndo(); return r; }
            if (op == "setup")
            {
                FbnUndo();
                sFbnSet = true;
                sFbnChair = a.Str("child", "baby") == "chair";
                GameObject at = sFbnChair ? (GameObject)FbnHome<HighChair>() : FbnHome<Crib>();
                Sim kid = FbnKid(sFbnChair ? CASAgeGenderFlags.Toddler : CASAgeGenderFlags.Baby, at.Position);
                kid.Motives.SetValue(CommodityKind.Hunger, -70f);
                sFbnSims[0] = FbnGrown(sFbnChair ? at.Position : Household.ActiveHousehold.LotHome.EntryPoint(), false);
                sFbnSims[1] = FbnGrown(at.Position, false);
                sFbnMade2 = at;
                sFbnChildAt = kid.Position;
                if (sFbnChair) FbnSit(kid, (HighChairBase)at);
                return r;
            }
            if (sFbnKids.Count == 0) throw new McpException("babyclaim: run op setup first");
            Sim one = sFbnSims[0], two = sFbnSims[1], child = sFbnKids[0];
            if (op == "claim")
            {
                if (sFbnChair && child.Posture.Container != sFbnMade2) throw new McpException("babyclaim: the toddler is not in the high chair yet");
                sFbnHomeAt = one.Position;
                child.Motives.SetValue(CommodityKind.Hunger, -70f);
                one.InteractionQueue.CancelAllInteractions();
                InteractionInstance claim = sFbnChair ? FbnMake(typeof(HighChairBase).GetNestedType("GiveBabyFood", kFbnAll), sFbnMade2, one) : FbnMake(typeof(PickUpChild), child, one);
                if (claim == null || !one.InteractionQueue.Add(claim) || one.InteractionQueue.GetHeadInteraction() != claim) throw new McpException("setup: the first Sim did not take the action");
                r["line"] = FbnClaimLine();  // in the same moment: nothing waits for the walk
                if (a.Str("how", "") == "") return r;
                op = "break";
            }
            if (op == "break")
            {
                string how = a.Str("how", "cancel");
                if (how == "cancel") one.InteractionQueue.CancelAllInteractions();
                else if (how == "reset") one.SetObjectToReset();
                else if (how == "leave")
                {
                    foreach (Lot l in LotManager.AllLots) if (l != one.LotCurrent && !l.IsWorldLot) { one.SetPosition(l.GetCenterPosition()); break; }
                    if (one.LotCurrent == child.LotCurrent) throw new McpException("babyclaim: the first Sim did not leave the lot");
                }
                else if (how == "noroute") child.SetPosition(sFbnChildAt + new Vector3(0f, 40f, 0f));  // hangs in the air, no way there
                else if (how == "back") { one.InteractionQueue.CancelAllInteractions(); one.SetPosition(Household.ActiveHousehold.LotHome.EntryPoint()); child.SetPosition(sFbnChildAt); }
                else throw new McpException("babyclaim: how cancel|reset|leave|noroute|back");
                return r;
            }
            if (op != "check") throw new McpException("babyclaim: op setup|claim|break|check|undo");
            r["line"] = FbnClaimLine();
            return r;
        }
        static GameObject sFbnMade2;  // the crib or high chair of the home lot

        // SIMULATED: what EA's order "put in the high chair" leaves behind, without the walk and the animations; undo takes the toddler away.
        static void FbnSit(Sim kid, HighChairBase chair)
        {
            StateMachineClient m = StateMachineClient.Acquire(kid, "ToddlerHighChair");
            m.SetActor("y", kid);
            m.SetActor("highchair", chair);
            chair.AddToUseList(kid);
            chair.Toddler = kid;
            kid.Posture = new HighChairBase.InChairPosture(kid, chair, m);
            if (kid.Posture.Container != chair) throw new McpException("setup: the toddler is not in the high chair");
        }

        static string FbnClaimLine()
        {
            Sim one = sFbnSims[0], two = sFbnSims[1], child = sFbnKids[0];
            if (child.IsSleeping) throw new McpException("babyclaim: the child sleeps");
            InteractionInstance head = one.InteractionQueue.GetHeadInteraction();
            bool busy = one.LotCurrent == child.LotCurrent && head != null && !head.Cancelled && (head.Target == child || head.Target == sFbnMade2);
            bool may = (sFbnChair ? sFbnMade2.GetInUseAutonomyMultiplier(two) : child.GetInUseAutonomyMultiplier(two)) > 0f;
            string line = "babyclaim (switch " + (ModOn("babyoneclaim") == true ? "on" : "off") + "): first Sim busy with the child " + busy + "; the other one may go there " + may + ", stops his own activity for it " + Motives.IsSimLeavingInfantUnattended(two, child);
            DiagLine(line);
            return line;
        }

        // ---- babynight: counts one night of the household (soak) -----------------------------------------------------------
        //   op prepare  a baby of the two oldest adults next to a free crib, hungry in an hour or two; everybody else is tired
        //   op start    counts from now, once a game minute
        //   op read     "babynight (arm X): ..." ; ready = the hour of the argument (default 7) has come
        sealed class FbnNightSim { public Sim Who; public bool Slept; public int Asleep, Ups; }
        static readonly List<FbnNightSim> sFbnNight = new List<FbnNightSim>();
        static Sim sFbnNightBaby;
        static bool sFbnInCrib, sFbnInArms;
        static int sFbnCrib, sFbnPicked, sFbnCrying, sFbnHungry, sFbnMinutes;
        static AlarmHandle sFbnNightAlarm = AlarmHandle.kInvalidHandle;

        static object FbnNight(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            Household h = Household.ActiveHousehold;
            if (op == "prepare")
            {
                Crib crib = FbnHome<Crib>();
                SimDescription dad = null, mom = null;
                foreach (SimDescription d in h.SimDescriptions)
                    if (d.YoungAdultOrAbove && d.IsHuman) { if (d.IsMale && dad == null) dad = d; else if (d.IsFemale && mom == null) mom = d; }
                if (dad == null || mom == null) throw new McpException("babynight: the household needs a man and a woman");
                SimDescription b = Genetics.MakeBaby(dad, mom, CASAgeGenderFlags.Female, 0f, new Random(1), false);
                b.FirstName = "Baby"; b.LastName = mom.LastName;
                h.Add(b);
                sFbnNightBaby = b.Instantiate(crib.Position);
                FbnTo(sFbnNightBaby, crib.Position);
                foreach (Sim s in h.Sims)
                {
                    if (s == sFbnNightBaby) continue;
                    FbnTo(s, h.LotHome.EntryPoint());
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Bladder, CommodityKind.Fun, CommodityKind.Social }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
                    s.Motives.SetValue(CommodityKind.Energy, -30f);
                }
                sFbnNightBaby.Motives.SetValue(CommodityKind.Hunger, 0f);
                sFbnNightBaby.Motives.SetValue(CommodityKind.Hygiene, 0f);
                r["baby"] = sFbnNightBaby.FullName; r["household"] = h.SimDescriptions.Count;
                return r;
            }
            if (op == "start")
            {
                if (sFbnNightBaby == null || sFbnNightBaby.HasBeenDestroyed) throw new McpException("babynight: run op prepare first");
                AlarmManager.Global.RemoveAlarm(sFbnNightAlarm);
                sFbnNight.Clear();
                foreach (Sim s in h.Sims) if (s != sFbnNightBaby) { FbnNightSim n = new FbnNightSim(); n.Who = s; n.Slept = s.IsSleeping; sFbnNight.Add(n); }
                sFbnInCrib = sFbnNightBaby.Parent is Crib; sFbnInArms = sFbnNightBaby.Parent is Sim;
                sFbnCrib = sFbnPicked = sFbnCrying = sFbnHungry = sFbnMinutes = 0;
                sFbnNightAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FbnNightTick, 1f, TimeUnit.Minutes, "Ts3Agent.babynight", AlarmType.NeverPersisted, null);
                r["sims"] = sFbnNight.Count;
                return r;
            }
            if (op != "read") throw new McpException("babynight: op prepare|start|read");
            int hour = (int)a.Long("hour", 7);
            bool ready = SimClock.Hours24 >= hour && SimClock.Hours24 < 20;
            int ups = 0, who = 0, all = 0;
            string each = "";
            foreach (FbnNightSim n in sFbnNight)
            {
                bool grown = n.Who.SimDescription.TeenOrAbove;
                if (grown) { ups += n.Ups; if (n.Ups > 0) who++; }
                all += n.Asleep;
                each += (each.Length > 0 ? ", " : "") + n.Who.FirstName + " " + (n.Asleep / 60f).ToString("0.0") + " h/" + n.Ups;
            }
            string line = "babynight (babyneedfirst " + (ModOn("babyneedfirst") == true ? "on" : "off") + ", backtobed " + (ModOn("backtobed") == true ? "on" : "off") + "): minutes " + sFbnMinutes + ", crib trips " + sFbnCrib + ", picked up " + sFbnPicked
                + ", grown Sims who got up " + who + " (" + ups + " times), hours slept " + (all / 60f).ToString("0.0") + ", baby cried " + sFbnCrying + " min, hungry " + sFbnHungry + " min; each: " + each;
            if (ready && sFbnNightAlarm != AlarmHandle.kInvalidHandle)
            {
                AlarmManager.Global.RemoveAlarm(sFbnNightAlarm);
                sFbnNightAlarm = AlarmHandle.kInvalidHandle;
                DiagLine(line);
            }
            r["line"] = line; r["ready"] = ready; r["minutes"] = sFbnMinutes;
            return r;
        }

        static void FbnNightTick()
        {
            sFbnMinutes++;
            foreach (FbnNightSim n in sFbnNight)
            {
                if (n.Who == null || n.Who.HasBeenDestroyed) continue;
                bool now = n.Who.IsSleeping;
                if (now) n.Asleep++;
                if (n.Slept && !now) n.Ups++;
                n.Slept = now;
            }
            Sim b = sFbnNightBaby;
            if (b == null || b.HasBeenDestroyed) return;
            bool crib = b.Parent is Crib, held = b.Parent is Sim;
            if (crib && !sFbnInCrib) sFbnCrib++;
            if (held && !sFbnInArms) sFbnPicked++;
            sFbnInCrib = crib; sFbnInArms = held;
            if (b.IdleManager.IsCrying) sFbnCrying++;
            if (b.Motives.GetValue(CommodityKind.Hunger) <= -36f) sFbnHungry++;
        }

        static object FbnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbnUndo(); sFbnSet = true; FbnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbnSet; FbnUndo(); return r; }
            if (!sFbnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 83011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbnBase = (int[])c.Clone(); FbnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbnWould[part];
            int would = c[ws] - sFbnBase[ws], fixd = c[ws + 1] - sFbnBase[ws + 1], err = c[ws + 2] - sFbnBase[ws + 2];
            bool bug;
            string detail = FbnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbnSwitch[part];
            switch (sw)
            {
                case "babyneedfirst":
                {
                    Crib crib = FbnHome<Crib>();
                    Sim baby = FbnKid(CASAgeGenderFlags.Baby, crib.Position);
                    baby.Motives.SetValue(CommodityKind.Hunger, -70f);  // very hungry
                    sFbnSims[0] = FbnGrown(crib.Position, false);
                    break;
                }
                case "babyoneclaim":
                {
                    Crib crib = FbnHome<Crib>();
                    FbnKid(CASAgeGenderFlags.Baby, crib.Position);
                    sFbnSims[0] = FbnGrown(crib.Position, false);
                    sFbnSims[1] = FbnGrown(crib.Position, false);
                    break;
                }
                case "babywalkone":
                {
                    FbnSet(null, typeof(Sim), "kTypicalNumHoursToSleep", 24f);  // it is bedtime for everybody during the test
                    sFbnBed = FbnHome<BedSingle>();
                    sFbnSims[0] = FbnGrown(sFbnBed.Position, false);
                    FbnKid(CASAgeGenderFlags.Baby, sFbnBed.Position);
                    sFbnSims[0].BuffManager.RemoveElement(BuffNames.CryingBaby);
                    break;
                }
                case "backtobed":
                {
                    FbnSet(null, typeof(Sim), "kTypicalNumHoursToSleep", 24f);  // it is bedtime for everybody during the test

                    BedSingle bed = FbnHome<BedSingle>();
                    sFbnSims[0] = FbnGrown(bed.Position, true);
                    FbnKid(CASAgeGenderFlags.Baby, bed.Position);
                    sFbnSims[0].Motives.SetValue(CommodityKind.Energy, 60f);
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Bladder }) if (sFbnSims[0].Motives.HasMotive(k)) sFbnSims[0].Motives.SetMax(k);
                    sFbnSims[0].InteractionQueue.Add(FbnMake(typeof(BedSleep), bed, sFbnSims[0]));
                    break;
                }
            }
        }

        static void FbnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbnSwitch[part];
            switch (sw)
            {
                case "babyneedfirst":
                {
                    Sim s = sFbnSims[0], baby = sFbnKids[0];
                    if (baby.Parent != null || baby.IsSleeping) throw new McpException("babyneedfirst_force: the baby does not lie awake on the floor");
                    float crib = Autonomy.GetScoringFunction("PutBabyOrToddlerInCrib")(s, new InteractionObjectPair(PutChildInCrib(), baby));
                    float bottle = Autonomy.GetScoringFunction("GiveBottleSimMultiplier")(s, new InteractionObjectPair(PutChildInCrib(), baby));
                    sFbnBug = crib > bottle;
                    sFbnWhat = "for a very hungry baby on the floor the crib comes before the bottle " + sFbnBug;
                    r["crib"] = crib; r["bottle"] = bottle;
                    break;
                }
                case "babyoneclaim":
                {
                    Sim a = sFbnSims[0], b = sFbnSims[1], baby = sFbnKids[0];
                    baby.Motives.SetValue(CommodityKind.Hunger, -70f);
                    a.InteractionQueue.Add(FbnMake(typeof(PickUpChild), baby, a));
                    if (a.InteractionQueue.GetHeadInteraction() == null) throw new McpException("babyoneclaim_force: the first Sim did not take the action");
                    float pull = baby.GetInUseAutonomyMultiplier(b);
                    bool stops = Motives.IsSimLeavingInfantUnattended(b, baby);
                    sFbnBug = pull > 0f && stops;
                    sFbnWhat = "a second Sim still wants to go to the same baby " + (pull > 0f) + " and stops his own activity for it " + stops;
                    if (!sFbnBug && (pull > 0f || stops)) throw new McpException("babyoneclaim_force: only one half works: " + sFbnWhat);
                    a.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "babywalkone":
                {
                    Sim a = sFbnSims[0], b = sFbnSims[1], baby = sFbnKids[0];
                    sFbnFrom = b.Position;
                    a.InteractionQueue.Add(FbnMake(typeof(PickUpChild), baby, a));
                    b.InteractionQueue.Add(ReactToDisturbance.Singleton.CreateInstance(baby, b, new InteractionPriority(InteractionPriorityLevel.High), false, true));  // as the noise does
                    sFbnWhat = "the second Sim has not started";
                    break;
                }
                case "backtobed":
                {
                    FbnBackToBed(sFbnSims[0]);
                    break;
                }
            }
        }

        delegate void FbnWakeFn(Sim s, InteractionInstance sleep);
        static BedSingle sFbnBed;

        // SIMULATED, all in one call, nobody walks or sleeps: the note our hook takes when a noise wakes a sleeper, the order to see to the
        // baby taken back, then EA's question whether he may go to bed without being tired and one of our minutes. For the last look he
        // only counts as asleep.
        static void FbnBackToBed(Sim s)
        {
            if (s.CurrentInteraction != null || s.InteractionQueue.Count > 0) throw new McpException("backtobed_force: the Sim is not free yet");
            Type fx = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if ((fx = a.GetType("Ts3Fixes.Fixes", false)) != null) break;
            if (fx == null) throw new McpException("backtobed_force: ts3fixes is not loaded");
            FbnWakeFn wake = (FbnWakeFn)Delegate.CreateDelegate(typeof(FbnWakeFn), fx.GetMethod("BbnWake", kFbnAll));  // bind-ok: our own static method
            FbnVoidFn minute = (FbnVoidFn)Delegate.CreateDelegate(typeof(FbnVoidFn), fx.GetMethod("BbnTick", kFbnAll));  // bind-ok: our own static method
            s.Motives.SetValue(CommodityKind.Energy, 60f);  // EA's limit at bedtime is 50
            s.BuffManager.RemoveElement(BuffNames.CryingBaby);
            bool asleep = false;
            s.Autonomy.DecrementAutonomyDisabled();
            try
            {
                if (!AutonomyRestrictions.IsAnyAutonomyEnabled(s)) throw new McpException("backtobed_force: Free Will is off, the fix needs it");
                if (!s.IsTimeForBed) throw new McpException("backtobed_force: it is not his bedtime");
                if (s.Autonomy.ConsiderSleepingEvenWhenNotSleepy()) throw new McpException("backtobed_force: he may go to bed before the test");
                InteractionInstance up = ReactToDisturbance.Singleton.CreateInstance(sFbnKids[0], s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                if (!s.InteractionQueue.Add(up)) throw new McpException("backtobed_force: the order to see to the baby was refused");
                wake(s, FbnMake(typeof(BedSleep), sFbnBed, s));
                s.InteractionQueue.RemoveInteractionByRef(up);
                s.ClearExitReasons();
                bool may = s.Autonomy.ConsiderSleepingEvenWhenNotSleepy();
                minute();
                bool ordered = false;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is BedSleep && i.Target == sFbnBed && i.Autonomous && !i.Cancelled) ordered = true;
                if (ordered)
                {
                    FbnSet(s, typeof(Sim), "mIsSleeping", true); asleep = true;
                    minute();
                }
                sFbnBug = !may && !ordered;
                sFbnWhat = "SIMULATED: a Sim woken at bedtime with Energy 60 may go back to bed " + may + ", has the order to sleep in the same bed " + ordered;
            }
            finally
            {
                if (asleep) FbnSet(s, typeof(Sim), "mIsSleeping", false);
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
            }
        }

        static string FbnRead(int part, out bool bug)
        {
            if (kFbnSwitch[part] == "babywalkone")
            {
                sFbnBug = (sFbnSims[1].Position - sFbnFrom).Length() > 1f;
                sFbnWhat = "the second Sim walked to the baby too " + sFbnBug;
            }
            else if (kFbnSwitch[part] == "backtobed")
            {
                // both set by FbnBackToBed
            }
            bug = sFbnBug;
            return sFbnWhat;
        }

        static void FbnUndo()
        {
            FbnSet(null, typeof(Sim), "kTypicalNumHoursToSleep", 8f);  // EA's value
            if (sFbnChair && sFbnMade2 is HighChairBase && !sFbnMade2.HasBeenDestroyed)
            {
                HighChairBase c = (HighChairBase)sFbnMade2;
                foreach (Sim k in sFbnKids) { if (k != null && !k.HasBeenDestroyed) c.RemoveFromUseList(k); if (c.Toddler == k) c.Toddler = null; }
                if (c.FoodBowl != null) { c.FoodBowl.Destroy(); c.FoodBowl = null; }
            }
            sFbnChair = false; sFbnMade2 = null;
            FbnLetGo();
            if (sFbnSims[0] != null && !sFbnSims[0].HasBeenDestroyed) sFbnSims[0].InteractionQueue.CancelAllInteractions();
            FbnKidsAway();
            foreach (GameObject o in sFbnMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFbnMade.Clear();
            sFbnSims[0] = sFbnSims[1] = null; sFbnBed = null; sFbnWhat = null; sFbnBug = false;
            sFbnSet = false; sFbnBase = null;
        }
    }
}
