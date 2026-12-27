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

        // Calls f while the Sim counts as free: his real action queue and exit reasons are laid aside and put back in the same command, so
        // an action that is still ending does not matter.
        static readonly string[] kFbnQueue = { "mInteractionList", "mRunningInteractions", "mCurrentTransitionInteraction", "mBabyOrToddlerTransitionTargetInteraction", "mInteractionTimerRunning", "mIsHeadInteractionLocked", "mIsHeadInteractionActive" };
        static void FbnFree(Sim s, FbnVoidFn f)
        {
            InteractionQueue q = s.InteractionQueue;
            ExitReason why = s.ExitReason;
            object[] had = new object[kFbnQueue.Length];
            for (int i = 0; i < had.Length; i++) had[i] = FbnGet(q, typeof(InteractionQueue), kFbnQueue[i]);
            try
            {
                for (int i = 0; i < had.Length; i++) FbnSet(q, typeof(InteractionQueue), kFbnQueue[i], i < 2 ? Activator.CreateInstance(had[i].GetType()) : i < 4 ? null : (object)false);
                s.ClearExitReasons();
                f();
            }
            finally
            {
                try { q.CancelAllInteractions(); }
                finally
                {
                    for (int i = 0; i < had.Length; i++) FbnSet(q, typeof(InteractionQueue), kFbnQueue[i], had[i]);
                    FbnSet(s, typeof(Sim), "mExitReason", why);
                    q.FireQueueChanged();
                }
            }
        }
        // The action counts as the one the Sim has begun; only inside FbnFree.
        static void FbnHead(Sim s, InteractionInstance i)
        {
            if (i == null) throw new McpException("setup: the game made no action");
            ((List<InteractionInstance>)FbnGet(s.InteractionQueue, typeof(InteractionQueue), "mInteractionList")).Insert(0, i);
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
        static bool sFbnBug;
        static string sFbnWhat;
        static InteractionDefinition PutChildInCrib() { return (InteractionDefinition)typeof(PickUpChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutChildInCrib").GetField("Singleton", kFbnAll).GetValue(null); }

        // ---- babyclaim: the claim of babyoneclaim on the player's own switch setting ----------------------------------------
        //   op setup {child: baby|chair}  a hungry baby on the floor, or a hungry toddler sitting in the high chair (SIMULATED: nobody puts it there)
        //   op claim   the first Sim counts as busy with an action for the child (SIMULATED: put into his queue, nobody walks); answers in the
        //              same command what the second Sim may do: "babyclaim (switch on): first Sim busy with the child True; the other one
        //              may go there False, stops his own activity for it False"
        //   op ends    the same claim, ended five ways, each time read before and after in the same command
        static bool sFbnChair;
        static object FbnClaimOp(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FbnUndo(); return r; }
            if (op == "setup")
            {
                FbnUndo();
                sFbnSet = true;
                sFbnChair = a.Str("child", "baby") == "chair";
                GameObject at = sFbnChair ? (GameObject)FbnHome<HighChair>() : FbnHome<Crib>();
                Sim kid = FbnKid(sFbnChair ? CASAgeGenderFlags.Toddler : CASAgeGenderFlags.Baby, at.Position);
                kid.Motives.SetValue(CommodityKind.Hunger, -70f);
                sFbnSims[0] = FbnGrown(at.Position, false);
                sFbnSims[1] = FbnGrown(at.Position, false);
                sFbnMade2 = at;
                if (sFbnChair) FbnSit(kid, (HighChairBase)at);
                return r;
            }
            if (sFbnKids.Count == 0) throw new McpException("babyclaim: run op setup first");
            Sim one = sFbnSims[0], child = sFbnKids[0];
            if (sFbnChair && child.Posture.Container != sFbnMade2) throw new McpException("setup: the toddler is not in the high chair");
            if (one.LotCurrent != child.LotCurrent) throw new McpException("setup: the first Sim is not on the child's lot");
            child.Motives.SetValue(CommodityKind.Hunger, -70f);
            string head = "babyclaim (switch " + (ModOn("babyoneclaim") == true ? "on" : "off") + "): ", line = head;
            if (op == "claim") FbnFree(one, delegate { FbnClaim(); line += FbnClaimLine(); });
            else if (op == "ends")
            {
                foreach (string how in new string[] { "cancel", "reset", "noroute", "leave", "stuck" })
                {
                    bool held = false, free = false;
                    FbnFree(one, delegate
                    {
                        InteractionInstance claim = FbnClaim();
                        held = FbnClaimLine() == kFbnHeld;
                        free = FbnEnd(how, one, child, claim);
                    });
                    line += (line == head ? "" : ", ") + how + " held " + held + " then free " + free;
                }
            }
            else throw new McpException("babyclaim: op setup|claim|ends|undo");
            DiagLine(line);
            r["line"] = line;
            return r;
        }

        const string kFbnHeld = "first Sim busy with the child True; the other one may go there False, stops his own activity for it False";
        const string kFbnOpen = "; the other one may go there True, stops his own activity for it True";
        static InteractionInstance FbnClaim()
        {
            InteractionInstance i = sFbnChair ? FbnMake(typeof(HighChairBase).GetNestedType("GiveBabyFood", kFbnAll), sFbnMade2, sFbnSims[0]) : FbnMake(typeof(PickUpChild), sFbnKids[0], sFbnSims[0]);
            FbnHead(sFbnSims[0], i);
            return i;
        }

        // Ends the claim as EA's code does, or shows one that hangs. true = the other Sim may go and is called again
        static bool FbnEnd(string how, Sim one, Sim child, InteractionInstance claim)
        {
            InteractionQueue q = one.InteractionQueue;
            if (how == "cancel") q.CancelInteraction(claim.Id, ExitReason.UserCanceled);
            else if (how == "reset") q.OnReset();  // EA's call for the queue when a Sim is reset
            else if (how == "noroute") q.DeQueue(false);  // EA's call after an action that failed, as when there is no way
            else if (how == "leave")
            {
                // SIMULATED: only the lot's list of Sims and the Sim's lot, as after he has left; his claim stays in the queue
                Lot lot = one.LotCurrent;
                List<Sim> there = (List<Sim>)FbnGet(lot, typeof(Lot), "mSims");
                there.Remove(one);
                FbnSet(one, typeof(GameObject), "mLotCurrent", LotManager.GetWorldLot());
                try { return FbnClaimLine() == "first Sim busy with the child False" + kFbnOpen; }
                finally { FbnSet(one, typeof(GameObject), "mLotCurrent", lot); there.Add(one); }
            }
            else
            {
                // stuck: the claim began longer ago than the limit of the fix
                System.Collections.IDictionary since = (System.Collections.IDictionary)FbnGet(null, FbnFixes(), "sBbnSince");
                object c = since[child.ObjectId.Value];
                if (c == null) return false;
                float limit = (int)FbnGet(null, typeof(InteractionInstance), "kNumMinToWaitOnPreSync");
                FbnSet(c, c.GetType(), "Since", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Minutes, limit + 1f));
                return FbnClaimLine() == "first Sim busy with the child True" + kFbnOpen;
            }
            return FbnClaimLine() == "first Sim busy with the child False" + kFbnOpen;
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
            return "first Sim busy with the child " + busy + "; the other one may go there " + may + ", stops his own activity for it " + Motives.IsSimLeavingInfantUnattended(two, child);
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
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFbnBug ? "BROKEN" : fixd > 0 && would == 0 && !sFbnBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFbnWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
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
                    Crib crib = FbnHome<Crib>();
                    FbnKid(CASAgeGenderFlags.Baby, crib.Position);
                    sFbnSims[0] = FbnGrown(crib.Position, false);
                    sFbnSims[1] = FbnGrown(crib.Position, false);
                    break;
                }
                case "backtobed":
                {
                    FbnSet(null, typeof(Sim), "kTypicalNumHoursToSleep", 24f);  // it is bedtime for everybody during the test
                    sFbnBed = FbnFreeBed();
                    sFbnSims[0] = FbnGrown(sFbnBed.Position, false);
                    FbnKid(CASAgeGenderFlags.Baby, sFbnBed.Position);
                    sFbnSims[0].BuffManager.RemoveElement(BuffNames.CryingBaby);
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
                    if (a.InteractionQueue.Count != 0) { a.InteractionQueue.CancelAllInteractions(); throw new McpException("babyoneclaim_force: the first Sim is still busy"); }
                    baby.Motives.SetValue(CommodityKind.Hunger, -70f);
                    a.InteractionQueue.Add(FbnMake(typeof(PickUpChild), baby, a));
                    if (a.InteractionQueue.GetHeadInteraction() == null) throw new McpException("babyoneclaim_force: the first Sim did not take the action");
                    float pull = baby.GetInUseAutonomyMultiplier(b);
                    bool stops = Motives.IsSimLeavingInfantUnattended(b, baby);
                    sFbnBug = pull > 0f && stops;
                    sFbnWhat = "a second Sim still wants to go to the same baby " + (pull > 0f) + " and stops his own activity for it " + stops + " (lots " + (a.LotCurrent == baby.LotCurrent) + ", first in line " + a.InteractionQueue.GetHeadInteraction().GetType().Name + ")";
                    if (!sFbnBug && (pull > 0f || stops)) throw new McpException("babyoneclaim_force: only one half works: " + sFbnWhat);
                    a.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "babywalkone":
                {
                    FbnWalkOne(sFbnSims[0], sFbnSims[1], sFbnKids[0]);
                    break;
                }
                case "backtobed":
                {
                    FbnBackToBed(sFbnSims[0]);
                    break;
                }
            }
        }

        static Type FbnFixes()
        {
            Type fx = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if ((fx = a.GetType("Ts3Fixes.Fixes", false)) != null) return fx;
            throw new McpException("setup: ts3fixes is not loaded");
        }

        // SIMULATED, all in one call, nobody walks: the first Sim counts as on his way to pick up the baby, and our question at the start of
        // EA's walk (ReactToDisturbance.Run) is asked for the second one. No = EA's walk begins.
        delegate bool FbnStayFn(InteractionInstance i);
        static void FbnWalkOne(Sim first, Sim second, Sim baby)
        {
            FbnStayFn stay = (FbnStayFn)Delegate.CreateDelegate(typeof(FbnStayFn), FbnFixes().GetMethod("BbnStay", kFbnAll));  // bind-ok: our own static method
            if (!second.IsTimeForBed) throw new McpException("setup: it is not his bedtime");
            if (first.LotCurrent != baby.LotCurrent) throw new McpException("setup: the first Sim is not on the baby's lot");
            InteractionInstance noise = ReactToDisturbance.Singleton.CreateInstance(baby, second, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            FbnFree(first, delegate
            {
                FbnHead(first, FbnMake(typeof(PickUpChild), baby, first));
                sFbnBug = !stay(noise);
            });
            sFbnWhat = "SIMULATED: with one Sim on his way to the baby, a second one woken by it walks there too " + sFbnBug;
        }

        // EA never lets a Sim choose a bed that belongs to somebody else, so the test takes one without an owner.
        static BedSingle FbnFreeBed()
        {
            foreach (BedSingle b in Sims3.Gameplay.Queries.GetObjects<BedSingle>(Household.ActiveHousehold.LotHome)) if (b.InWorld && !b.InUse && !FbnOwned(b)) return b;
            throw new McpException("setup: no free single bed without an owner on the home lot (the repro's buy_object step buys one)");
        }

        static bool FbnOwned(BedSingle b)
        {
            foreach (BedData p in b.PartComponent.PartDataList.Values) if (p.Owner != null) return true;
            return false;
        }

        // Which of the conditions in EA's own test of the bed (BedSleep.Definition.BedSleepTest, his own choice) says no; "" = it says yes.
        // With one of them our minute waits for the next one, in the game too.
        static string FbnBedNo(Sim s)
        {
            InteractionInstance i = BedSleep.Singleton.CreateInstance(sFbnBed, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (i == null) return "no action was made";
            if (i.Test()) return "";
            string no = "";
            if (FbnOwned(sFbnBed)) no += ", the bed has an owner";
            if (!sFbnBed.CanBeUsedAsBed) no += ", it can't be used as a bed";
            if (!sFbnBed.CanShareBed(s, CommodityKind.Sleeping)) no += ", somebody is in it";
            if (LotManager.IsRoomBeingDisturbedByElectronics(sFbnBed.LotCurrent, sFbnBed.RoomId)) no += ", a loud device in the room";
            if (!sFbnBed.LotCurrent.CanSimTreatAsHome(s)) no += ", not his home";
            if (!BedSleep.CanSleep(s, true)) no += ", he can't sleep now (a buff such as coffee, a crying baby, or not tired)";
            InteractionTuning t = i.InteractionObjectPair.Tuning;
            no += ", EA's tuning says " + (t == null ? "nothing" : s.Autonomy.CheckAvailability(true, t.Availability, i.InteractionObjectPair).ToString());
            return no.Substring(2);
        }

        delegate void FbnWakeFn(Sim s, InteractionInstance sleep);
        static BedSingle sFbnBed;

        // SIMULATED, all in one call, nobody walks or sleeps: the note our hook takes when a noise wakes a sleeper, the order to see to the
        // baby taken back, then EA's question whether he may go to bed without being tired and one of our minutes. For the last look he
        // only counts as asleep.
        static void FbnBackToBed(Sim s)
        {
            Type fx = FbnFixes();
            FbnWakeFn wake = (FbnWakeFn)Delegate.CreateDelegate(typeof(FbnWakeFn), fx.GetMethod("BbnWake", kFbnAll));  // bind-ok: our own static method
            FbnVoidFn minute = (FbnVoidFn)Delegate.CreateDelegate(typeof(FbnVoidFn), fx.GetMethod("BbnTick", kFbnAll));  // bind-ok: our own static method
            s.Motives.SetValue(CommodityKind.Energy, 60f);  // EA's limit at bedtime is 50
            // what else keeps a Sim out of bed in EA's test (BedSleep.CanSleep)
            foreach (BuffNames b in new BuffNames[] { BuffNames.CryingBaby, BuffNames.Buzzed, BuffNames.OrganicCatCreationBuzz, BuffNames.OrganicKonaLiftBuzz, BuffNames.OrganicMidnightMudBuzz, BuffNames.OrganicOldJoeBuzz, BuffNames.OrganicSlappucinoBuzz, BuffNames.LiquidEnergy, BuffNames.MonstersUnderTheBed }) s.BuffManager.RemoveElement(b);
            bool asleep = false;
            // A TV or stereo that is on in the bed's room is another reason for EA to refuse the bed. For the call the bed then counts as in
            // no room, which EA's question about loud devices answers with no; the devices stay as they are.
            bool loud = LotManager.IsRoomBeingDisturbedByElectronics(sFbnBed.LotCurrent, sFbnBed.RoomId);
            int room = sFbnBed.RoomId;
            s.Autonomy.DecrementAutonomyDisabled();
            try
            {
                if (loud) FbnSet(sFbnBed, typeof(GameObject), "mRoomId", -1);
                FbnFree(s, delegate
                {
                    if (!AutonomyRestrictions.IsAnyAutonomyEnabled(s)) throw new McpException("backtobed_force: Free Will is off, the fix needs it");
                    if (!s.IsTimeForBed) throw new McpException("backtobed_force: it is not his bedtime");
                    if (s.Autonomy.ConsiderSleepingEvenWhenNotSleepy()) throw new McpException("backtobed_force: he may go to bed before the test");
                    InteractionInstance up = ReactToDisturbance.Singleton.CreateInstance(sFbnKids[0], s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    FbnHead(s, up);
                    wake(s, FbnMake(typeof(BedSleep), sFbnBed, s));
                    s.InteractionQueue.DeQueue(false);
                    bool may = s.Autonomy.ConsiderSleepingEvenWhenNotSleepy();
                    string no = may ? FbnBedNo(s) : "";
                    if (no.Length > 0) throw new McpException("setup: EA's own test refuses this bed for another reason: " + no);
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
                });
            }
            finally
            {
                if (loud) FbnSet(sFbnBed, typeof(GameObject), "mRoomId", room);
                if (asleep) FbnSet(s, typeof(Sim), "mIsSleeping", false);
                s.Autonomy.IncrementAutonomyDisabled();
            }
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
