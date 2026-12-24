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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Seating;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/10400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot: grown Sims of the household (NPCs when there are too few) and a child made for the test; undo takes it away.
    public static partial class Handlers
    {
        static void RegisterForceChildCare()
        {
            Dispatcher.Register("infantexitpair", FccqPair);
            Dispatcher.Register("cribnext", FccqNext);
            Dispatcher.Register("infantexitfair_force", delegate (Args a) { return FccqRun(a, 0); });
            Dispatcher.Register("letthemsleep_force", delegate (Args a) { return FccqRun(a, 1); });
            Dispatcher.Register("servefoodhungry_force", delegate (Args a) { return FccqRun(a, 2); });
            Dispatcher.Register("cribchoice_force", delegate (Args a) { return FccqRun(a, 3); });
            Dispatcher.Register("toddlerbookgone_force", delegate (Args a) { return FccqRun(a, 4); });
            Dispatcher.Register("nokidsfast_force", delegate (Args a) { return FccqRun(a, 5); });
        }

        static readonly string[] kFccqSwitch = { "infantexitfair", "letthemsleep", "servefoodhungry", "cribchoice", "toddlerbookgone", "nokidsfast" };
        static readonly int[] kFccqWould = { 91000, 91003, 91006, 91009, 91012, 91015 };
        const BindingFlags kFccqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFccqBase;
        static bool sFccqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FccqPick(params Sim[] not)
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
        static T FccqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFccqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFccqMade = new List<GameObject>();
        delegate void FccqVoidFn();
        static object FccqGet(object o, Type t, string f) { return t.GetField(f, kFccqAll).GetValue(o); }
        static void FccqSet(object o, Type t, string f, object v) { t.GetField(f, kFccqAll).SetValue(o, v); }
        static Delegate FccqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FccqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFccqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFccqKids = new List<Sim>();
        static Sim FccqKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFccqKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FccqKidsAway()
        {
            foreach (Sim s in sFccqKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFccqKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFccqHeld = new List<Sim>();
        static Sim FccqGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFccqSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FccqTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFccqHeld.Add(s); }
                return s;
            }
            Sim n = FccqPick(sFccqSims);
            FccqTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFccqHeld.Add(n); }
            return n;
        }

        static void FccqTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FccqLetGo()
        {
            foreach (Sim s in sFccqHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFccqHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FccqHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFccqSims = new Sim[2];
        static HighChair sFccqChair;
        static Bookshelf sFccqShelf;
        static BookToddler sFccqBook;
        static bool sFccqBug;
        static string sFccqWhat;
        delegate bool FccqRunFn();
        static InteractionDefinition FccqDef(string name) { return (InteractionDefinition)typeof(PickUpChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children." + name).GetField("Singleton", kFccqAll | BindingFlags.DeclaredOnly).GetValue(null); }

        // EA's full test of an action, as free will or as the player asks it.
        static bool FccqTest(string name, Sim s, Sim kid, bool freeWill)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(FccqDef(name), kid), s, new InteractionPriority(freeWill ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), freeWill, true);
            GreyedOutTooltipCallback why = null;
            return IUtil.IsPass(FccqDef(name).Test(ref p, ref why));
        }

        static Crib FccqNear(Sim kid, Crib not)
        {
            Crib best = null;
            foreach (Crib c in Sims3.Gameplay.Queries.GetObjects<Crib>(kid.LotCurrent))
                if (c != not && c.IsEmpty() && (best == null || (c.Position - kid.Position).LengthSqr() < (best.Position - kid.Position).LengthSqr())) best = c;
            return best;
        }

        static void FccqShadow(bool on)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t != null ? t.GetField("sChcShadow", BindingFlags.Static | BindingFlags.Public) : null;
                if (f != null) f.SetValue(null, on);
            }
        }

        // ---- infantexitpair: infantexitfair and babyoneclaim (docs/9600) on the same method -----------------------------------
        //   op setup   an awake toddler and two grown Sims
        //   op check   "infantexitpair (babyoneclaim off, infantexitfair on): a wash later False, hungry and somebody comes True, hungry and alone True"
        //              each answer: does EA's rule end what the second Sim does?
        static object FccqPair(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FccqUndo(); return r; }
            if (op == "setup")
            {
                FccqUndo();
                sFccqSet = true;
                Sim k = FccqKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                sFccqSims[0] = FccqGrown(k.Position, false);
                sFccqSims[1] = FccqGrown(k.Position, false);
                return r;
            }
            if (op != "check") throw new McpException("infantexitpair: op setup|check|undo");
            if (sFccqKids.Count == 0) throw new McpException("infantexitpair: run op setup first");
            Sim one = sFccqSims[0], two = sFccqSims[1], kid = sFccqKids[0];
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Social, CommodityKind.Fun }) kid.Motives.SetMax(k);
            kid.Motives.SetValue(CommodityKind.Hygiene, -75f);
            bool wash = Motives.IsSimLeavingInfantUnattended(two, kid);
            kid.Motives.SetMax(CommodityKind.Hygiene);
            kid.Motives.SetValue(CommodityKind.Hunger, -50f);
            bool alone = Motives.IsSimLeavingInfantUnattended(two, kid);
            one.InteractionQueue.Add(FccqMake(typeof(PickUpChild), kid, one));
            if (one.InteractionQueue.GetHeadInteraction() == null) throw new McpException("infantexitpair: the first Sim did not take the action");
            bool taken = Motives.IsSimLeavingInfantUnattended(two, kid);
            one.InteractionQueue.CancelAllInteractions();
            kid.Motives.SetMax(CommodityKind.Hunger);
            r["line"] = "infantexitpair (babyoneclaim " + (ModOn("babyoneclaim") == true ? "on" : "off") + ", infantexitfair " + (ModOn("infantexitfair") == true ? "on" : "off") + "): a wash later " + wash + ", hungry and somebody comes " + taken + ", hungry and alone " + alone;
            DiagLine((string)r["line"]);
            return r;
        }

        // ---- cribnext: the way to the picked crib failed, the other one is taken ------------------------------------------------
        //   op setup   a baby, a Sim, two free cribs
        //   op start   EA's "put in crib" picks a crib and queues the way there; then the hook's step after a failed way is called
        //   op check   "cribnext (switch on): the way to the crib failed True, the next crib is taken True"
        // SIMULATED: nobody walks. The Sim counts as carrying the baby for this one call; that EA's action ends after one failed way
        // (Crib.PutCarriedChildInCrib.Run: "return false") is read in EA's code.
        delegate void FccqAgainFn(InteractionInstance i);
        static Crib sFccqBlocked;
        static object FccqNext(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FccqUndo(); return r; }
            if (op == "setup")
            {
                FccqUndo();
                sFccqSet = true;
                Crib crib = FccqHome<Crib>();
                Sim k = FccqKid(CASAgeGenderFlags.Baby, crib.Position);
                sFccqSims[0] = FccqGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                sFccqSims[1] = FccqGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                return r;
            }
            if (sFccqKids.Count == 0) throw new McpException("cribnext: run op setup first");
            Sim kid = sFccqKids[0];
            if (op == "start")
            {
                if (FccqNear(kid, FccqNear(kid, null)) == null) throw new McpException("cribnext: the home lot needs two free cribs");
                MethodInfo again = null;
                foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies()) { Type t = m.GetType("Ts3Fixes.Fixes"); if (t != null && again == null) again = t.GetMethod("ChcAgain", kFccqAll); }
                if (again == null) throw new McpException("cribnext: ts3fixes without ChcAgain");
                Sim a1 = sFccqSims[0];
                InteractionInstance put = FccqDef("PutChildInCrib").CreateInstance(kid, a1, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true), way = null;
                FieldInfo at = typeof(Sim).GetField("mPosture", kFccqAll);
                object was = at.GetValue(a1);
                try
                {
                    ((FccqRunFn)FccqFn(typeof(FccqRunFn), put, put.GetType(), "Run"))();  // only picks the crib and queues the way there
                    foreach (InteractionInstance i in a1.InteractionQueue.InteractionList) if (i.Target is Crib) way = i;
                    if (way == null) throw new McpException("cribnext: no crib was picked");
                    sFccqBlocked = (Crib)way.Target;
                    sFccqBlocked.AddToUseList(sFccqSims[1]);
                    at.SetValue(a1, new CarryingChildPosture(a1, kid, null));
                    a1.ClearExitReasons();
                    ((FccqAgainFn)Delegate.CreateDelegate(typeof(FccqAgainFn), again))(way);  // bind-ok: a static method of ours
                    sFccqBug = true;
                    foreach (InteractionInstance i in a1.InteractionQueue.InteractionList) if (i.Target is Crib && i.Target != sFccqBlocked) sFccqBug = false;
                }
                finally
                {
                    at.SetValue(a1, was);
                    a1.InteractionQueue.CancelAllInteractions();
                }
                return r;
            }
            if (op != "check") throw new McpException("cribnext: op setup|start|check|undo");
            r["line"] = "cribnext (switch " + (ModOn("cribchoice") == true ? "on" : "off") + "): the way to the crib failed " + (sFccqBlocked != null) + ", the next crib is taken " + (sFccqBlocked != null && !sFccqBug);
            DiagLine((string)r["line"]);
            return r;
        }

        static object FccqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFccqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FccqUndo(); sFccqSet = true; FccqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFccqSet; FccqUndo(); return r; }
            if (!sFccqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 91019) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFccqBase = (int[])c.Clone(); FccqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFccqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFccqWould[part];
            int would = c[ws] - sFccqBase[ws], fixd = c[ws + 1] - sFccqBase[ws + 1], err = c[ws + 2] - sFccqBase[ws + 2];
            bool bug;
            string detail = FccqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FccqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFccqSwitch[part];
            switch (sw)
            {
                case "infantexitfair":
                {
                    Sim kid = FccqKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                    sFccqSims[0] = FccqGrown(kid.Position, false);
                    break;
                }
                case "letthemsleep":
                {
                    Sim kid = FccqKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                    kid.Motives.SetValue(CommodityKind.Energy, -90f);
                    kid.InteractionQueue.Add(FccqDef("Sleep").CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false));
                    sFccqSims[0] = FccqGrown(kid.Position, false);
                    break;
                }
                case "servefoodhungry":
                {
                    HighChair chair = FccqHome<HighChair>();
                    Sim kid = FccqKid(CASAgeGenderFlags.Toddler, chair.Position);
                    sFccqSims[0] = FccqGrown(chair.Position, false);
                    sFccqChair = chair;
                    chair.Toddler = kid;  // enough for the score, which is all that is asked
                    break;
                }
                case "cribchoice":
                {
                    Crib crib = FccqHome<Crib>();
                    Sim kid = FccqKid(CASAgeGenderFlags.Baby, crib.Position);
                    sFccqSims[0] = FccqGrown(kid.Position, false);
                    sFccqSims[1] = FccqGrown(kid.Position, false);
                    break;
                }
                case "toddlerbookgone":
                {
                    Bookshelf shelf = FccqHome<Bookshelf>();
                    Sim kid = FccqKid(CASAgeGenderFlags.Toddler, shelf.Position);
                    sFccqSims[0] = FccqGrown(shelf.Position, false);
                    sFccqShelf = shelf;
                    foreach (BookToddlerData d in BookData.BookToddlerDataList.Values) { sFccqBook = BookToddler.CreateOutOfWorld(d); break; }
                    if (sFccqBook == null) throw new McpException("the game made no toddler book");
                    break;
                }
            }
        }

        static void FccqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFccqSwitch[part];
            switch (sw)
            {
                case "infantexitfair":
                {
                    Sim s = sFccqSims[0], kid = sFccqKids[0];
                    if (kid.IsSleeping || kid.LotCurrent != s.LotCurrent) throw new McpException("infantexitfair_force: the toddler is not awake on the same lot");
                    kid.Motives.SetValue(CommodityKind.Hygiene, -75f);
                    float care = Autonomy.GetScoringFunction("ChangeDiaperMultiplier")(s, new InteractionObjectPair(FccqDef("PutChildInCrib"), kid));
                    if (care > 0f) throw new McpException("infantexitfair_force: a diaper change is offered at Hygiene -75 already");
                    // SIMULATED: nobody is busy with the toddler. EA's rule says no while another Sim is, and babyoneclaim (docs/9600, off
                    // in this repro) while one is on the way; the family may do either between two steps.
                    InteractionInstance now = kid.CurrentInteraction, with = now == null ? null : now.LinkedInteractionInstance;
                    if (with != null) now.LinkedInteractionInstance = null;
                    bool hungry;
                    try
                    {
                        sFccqBug = Motives.IsSimLeavingInfantUnattended(s, kid);
                        kid.Motives.SetMax(CommodityKind.Hygiene);
                        kid.Motives.SetValue(CommodityKind.Hunger, -50f);
                        hungry = Motives.IsSimLeavingInfantUnattended(s, kid);
                        kid.Motives.SetMax(CommodityKind.Hunger);
                    }
                    finally { if (with != null) now.LinkedInteractionInstance = with; }
                    if (!hungry) throw new McpException("infantexitfair_force: a hungry toddler does not call any more (babyoneclaim " + (ModOn("babyoneclaim") == true ? "on" : "off") + ")");
                    sFccqWhat = "a toddler who needs a wash later ends what the adult does, and nobody may wash it " + sFccqBug;
                    break;
                }
                case "letthemsleep":
                {
                    Sim s = sFccqSims[0], kid = sFccqKids[0];
                    if (!kid.IsSleeping) throw new McpException("letthemsleep_force: the toddler is not asleep yet");
                    if (!FccqTest("Snuggle", s, kid, false)) throw new McpException("letthemsleep_force: the player's order is refused");
                    // SIMULATED: the toddler fell asleep by itself, which EA queues with priority Zero (BuffSleepy, BuffExhausted). The
                    // order of the setup ranks higher, and EA refuses everybody's free will while a child carries out an order.
                    InteractionInstance sleep = kid.InteractionQueue.GetHeadInteraction();
                    if (sleep == null) throw new McpException("letthemsleep_force: the toddler sleeps without an action");
                    InteractionPriority was = sleep.GetPriority();
                    bool snuggle, teach;
                    sleep.SetPriority(InteractionPriorityLevel.Zero);
                    try { snuggle = FccqTest("Snuggle", s, kid, true); teach = FccqTest("TeachToTalk", s, kid, true); }
                    finally { sleep.SetPriority(was.Level, was.Value); }
                    sFccqBug = snuggle || teach;
                    sFccqWhat = "an adult may cuddle or teach a sleeping toddler by free will " + sFccqBug;
                    r["snuggle"] = snuggle; r["teach"] = teach;
                    break;
                }
                case "servefoodhungry":
                {
                    Sim s = sFccqSims[0], kid = sFccqKids[0];
                    InteractionObjectPair pair = new InteractionObjectPair(FccqDef("PutChildInCrib"), sFccqChair);
                    kid.Motives.SetMax(CommodityKind.Hunger);
                    float full = Autonomy.GetScoringFunction("ServeFoodMultiplier")(s, pair);
                    kid.Motives.SetValue(CommodityKind.Hunger, -70f);
                    float hungry = Autonomy.GetScoringFunction("ServeFoodMultiplier")(s, pair), food = Autonomy.GetScoringFunction("GiveBottleHighChairMultiplier")(s, pair);
                    sFccqBug = full > 0f || hungry != food;
                    sFccqWhat = "a full toddler in the high chair is served again " + (full > 0f);
                    r["full"] = full; r["hungry"] = hungry; r["babyfood"] = food;
                    break;
                }
                case "cribchoice":
                {
                    Sim a = sFccqSims[0], b = sFccqSims[1], kid = sFccqKids[0];
                    Crib near = FccqNear(kid, null);
                    if (FccqNear(kid, near) == null) throw new McpException("cribchoice_force: the home lot needs two free cribs");
                    b.InteractionQueue.Add(near.PutInCrib(b));  // somebody else is on the way to the nearest one
                    if (b.InteractionQueue.GetHeadInteraction() == null) throw new McpException("cribchoice_force: the other Sim did not take the action");
                    InteractionInstance put = FccqDef("PutChildInCrib").CreateInstance(kid, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    bool ok = ((FccqRunFn)FccqFn(typeof(FccqRunFn), put, put.GetType(), "Run"))();  // only picks the crib and queues the way there
                    IGameObject to = null;
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.Target is Crib) to = i.Target;
                    if (!ok || to == null) throw new McpException("cribchoice_force: no crib was picked");
                    sFccqBug = to == near;
                    sFccqWhat = "two Sims head for the same crib while another one is free " + sFccqBug;
                    a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "toddlerbookgone":
                {
                    Type t = typeof(Bookshelf).Assembly.GetType("Sims3.Gameplay.Objects.Bookshelf_ReadToToddler");
                    InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(t.GetNestedType("Definition", kFccqAll), kFccqAll, null, new object[] { sFccqKids[0], "Ts3Agent", new string[0] }, null);
                    InteractionInstance read = def.CreateInstance(sFccqShelf, sFccqSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    read.SelectedObjects = new List<object>(new object[] { sFccqBook });  // picked, but it is no longer in the bookcase
                    if (!sFccqSims[0].InteractionQueue.Add(read)) throw new McpException("toddlerbookgone_force: the Sim did not take the action");
                    sFccqWhat = "not read yet";
                    break;
                }
                case "nokidsfast":
                {
                    FccqShadow(true);
                    int asked = 0;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.Household != null) { if (s.BabiesAndToddlersIAmCurrentlyResponsibleFor != null) asked++; }
                    if (asked == 0) throw new McpException("no Sims in town");
                    sFccqWhat = "the town plays on";
                    r["asked"] = asked;
                    break;
                }
            }
        }

        static string FccqRead(int part, out bool bug)
        {
            if (kFccqSwitch[part] == "toddlerbookgone")
            {
                sFccqBug = sFccqBook.InWorld || sFccqBook.Parent != null || sFccqSims[0].Inventory.Contains(sFccqBook);
                sFccqWhat = "the Sim reads a book that is not in the bookcase any more " + sFccqBug;
            }
            else if (kFccqSwitch[part] == "nokidsfast")
            {
                int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                int same = c[91018] - sFccqBase[91018], other = c[91019] - sFccqBase[91019];
                if (other > 0) throw new McpException("nokidsfast_force: " + other + " quick answers differ from EA's (same: " + same + ")");
                sFccqBug = same == 0;
                sFccqWhat = "no quick answer was compared with EA's " + sFccqBug + ", compared and equal " + same + ", different " + other;
            }
            bug = sFccqBug;
            return sFccqWhat;
        }

        static void FccqUndo()
        {
            FccqShadow(false);
            if (sFccqBlocked != null && !sFccqBlocked.HasBeenDestroyed && sFccqSims[1] != null) sFccqBlocked.RemoveFromUseList(sFccqSims[1]);
            if (sFccqChair != null && !sFccqChair.HasBeenDestroyed) sFccqChair.Toddler = null;
            FccqLetGo();
            foreach (Sim s in sFccqSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (Sim k in sFccqKids) if (k != null && !k.HasBeenDestroyed && k.Posture != null && k.Posture.Container is Crib) ((Crib)k.Posture.Container).RemoveFromUseList(k);
            FccqKidsAway();
            if (sFccqBook != null && !sFccqBook.HasBeenDestroyed) sFccqBook.Destroy();
            foreach (GameObject o in sFccqMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFccqMade.Clear();
            sFccqSims[0] = sFccqSims[1] = null; sFccqBlocked = null; sFccqChair = null; sFccqShelf = null; sFccqBook = null; sFccqWhat = null; sFccqBug = false;
            sFccqSet = false; sFccqBase = null;
        }
    }
}
