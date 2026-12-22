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
            Dispatcher.Register("infantexitpair", FccPair);
            Dispatcher.Register("cribnext", FccNext);
            Dispatcher.Register("infantexitfair_force", delegate (Args a) { return FccRun(a, 0); });
            Dispatcher.Register("letthemsleep_force", delegate (Args a) { return FccRun(a, 1); });
            Dispatcher.Register("servefoodhungry_force", delegate (Args a) { return FccRun(a, 2); });
            Dispatcher.Register("cribchoice_force", delegate (Args a) { return FccRun(a, 3); });
            Dispatcher.Register("toddlerbookgone_force", delegate (Args a) { return FccRun(a, 4); });
            Dispatcher.Register("nokidsfast_force", delegate (Args a) { return FccRun(a, 5); });
        }

        static readonly string[] kFccSwitch = { "infantexitfair", "letthemsleep", "servefoodhungry", "cribchoice", "toddlerbookgone", "nokidsfast" };
        static readonly int[] kFccWould = { 91000, 91003, 91006, 91009, 91012, 91015 };
        const BindingFlags kFccAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFccBase;
        static bool sFccSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FccPick(params Sim[] not)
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
        static T FccObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFccMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFccMade = new List<GameObject>();
        delegate void FccVoidFn();
        static object FccGet(object o, Type t, string f) { return t.GetField(f, kFccAll).GetValue(o); }
        static void FccSet(object o, Type t, string f, object v) { t.GetField(f, kFccAll).SetValue(o, v); }
        static Delegate FccFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFccAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FccMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFccAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFccKids = new List<Sim>();
        static Sim FccKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFccKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FccKidsAway()
        {
            foreach (Sim s in sFccKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFccKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFccHeld = new List<Sim>();
        static Sim FccGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFccSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FccTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFccHeld.Add(s); }
                return s;
            }
            Sim n = FccPick(sFccSims);
            FccTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFccHeld.Add(n); }
            return n;
        }

        static void FccTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FccLetGo()
        {
            foreach (Sim s in sFccHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFccHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FccHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFccSims = new Sim[2];
        static HighChair sFccChair;
        static Bookshelf sFccShelf;
        static BookToddler sFccBook;
        static bool sFccBug;
        static string sFccWhat;
        delegate bool FccRunFn();
        static InteractionDefinition FccDef(string name) { return (InteractionDefinition)typeof(PickUpChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children." + name).GetField("Singleton", kFccAll | BindingFlags.DeclaredOnly).GetValue(null); }

        // EA's full test of an action, as free will or as the player asks it.
        static bool FccTest(string name, Sim s, Sim kid, bool freeWill)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(FccDef(name), kid), s, new InteractionPriority(freeWill ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), freeWill, true);
            GreyedOutTooltipCallback why = null;
            return IUtil.IsPass(FccDef(name).Test(ref p, ref why));
        }

        static Crib FccNear(Sim kid, Crib not)
        {
            Crib best = null;
            foreach (Crib c in Sims3.Gameplay.Queries.GetObjects<Crib>(kid.LotCurrent))
                if (c != not && c.IsEmpty() && (best == null || (c.Position - kid.Position).LengthSqr() < (best.Position - kid.Position).LengthSqr())) best = c;
            return best;
        }

        static void FccShadow(bool on)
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
        static object FccPair(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FccUndo(); return r; }
            if (op == "setup")
            {
                FccUndo();
                sFccSet = true;
                Sim k = FccKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                sFccSims[0] = FccGrown(k.Position, false);
                sFccSims[1] = FccGrown(k.Position, false);
                return r;
            }
            if (op != "check") throw new McpException("infantexitpair: op setup|check|undo");
            if (sFccKids.Count == 0) throw new McpException("infantexitpair: run op setup first");
            Sim one = sFccSims[0], two = sFccSims[1], kid = sFccKids[0];
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Social, CommodityKind.Fun }) kid.Motives.SetMax(k);
            kid.Motives.SetValue(CommodityKind.Hygiene, -75f);
            bool wash = Motives.IsSimLeavingInfantUnattended(two, kid);
            kid.Motives.SetMax(CommodityKind.Hygiene);
            kid.Motives.SetValue(CommodityKind.Hunger, -50f);
            bool alone = Motives.IsSimLeavingInfantUnattended(two, kid);
            one.InteractionQueue.Add(FccMake(typeof(PickUpChild), kid, one));
            if (one.InteractionQueue.GetHeadInteraction() == null) throw new McpException("infantexitpair: the first Sim did not take the action");
            bool taken = Motives.IsSimLeavingInfantUnattended(two, kid);
            one.InteractionQueue.CancelAllInteractions();
            kid.Motives.SetMax(CommodityKind.Hunger);
            r["line"] = "infantexitpair (babyoneclaim " + (ModOn("babyoneclaim") == true ? "on" : "off") + ", infantexitfair " + (ModOn("infantexitfair") == true ? "on" : "off") + "): a wash later " + wash + ", hungry and somebody comes " + taken + ", hungry and alone " + alone;
            DiagLine((string)r["line"]);
            return r;
        }

        // ---- cribnext: the nearest crib cannot be used when the Sim gets there, the other one is taken --------------------------
        //   op setup   a baby, a Sim, two free cribs
        //   op start   the order "put in crib"; as soon as the Sim has a crib in his queue somebody else uses that crib
        //   op check   "cribnext (switch on): the crib was blocked True, the baby lies in the other crib True"
        static Crib sFccBlocked;
        static AlarmHandle sFccAlarm = AlarmHandle.kInvalidHandle;
        static object FccNext(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FccUndo(); return r; }
            if (op == "setup")
            {
                FccUndo();
                sFccSet = true;
                Crib crib = FccHome<Crib>();
                Sim k = FccKid(CASAgeGenderFlags.Baby, crib.Position);
                sFccSims[0] = FccGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                sFccSims[1] = FccGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                return r;
            }
            if (sFccKids.Count == 0) throw new McpException("cribnext: run op setup first");
            Sim kid = sFccKids[0];
            if (op == "start")
            {
                if (FccNear(kid, FccNear(kid, null)) == null) throw new McpException("cribnext: the home lot needs two free cribs");
                sFccSims[0].InteractionQueue.Add(FccDef("PutChildInCrib").CreateInstance(kid, sFccSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                sFccAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Seconds, FccBlock, 1f, TimeUnit.Seconds, "Ts3Agent.cribnext", AlarmType.NeverPersisted, null);
                return r;
            }
            if (op != "check") throw new McpException("cribnext: op setup|start|check|undo");
            r["line"] = "cribnext (switch " + (ModOn("cribchoice") == true ? "on" : "off") + "): the crib was blocked " + (sFccBlocked != null) + ", the baby lies in the other crib " + (kid.Posture.Container is Crib && kid.Posture.Container != sFccBlocked);
            DiagLine((string)r["line"]);
            return r;
        }

        static void FccBlock()
        {
            if (sFccBlocked != null || sFccSims[0] == null) return;
            foreach (InteractionInstance i in sFccSims[0].InteractionQueue.InteractionList)
                if (i.Target is Crib) { sFccBlocked = (Crib)i.Target; sFccBlocked.AddToUseList(sFccSims[1]); return; }
        }

        static object FccRun(Args a, int part)
        {
            RequireLive();
            string sw = kFccSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FccUndo(); sFccSet = true; FccSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFccSet; FccUndo(); return r; }
            if (!sFccSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 91019) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFccBase = (int[])c.Clone(); FccTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFccBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFccWould[part];
            int would = c[ws] - sFccBase[ws], fixd = c[ws + 1] - sFccBase[ws + 1], err = c[ws + 2] - sFccBase[ws + 2];
            bool bug;
            string detail = FccRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FccSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFccSwitch[part];
            switch (sw)
            {
                case "infantexitfair":
                {
                    Sim kid = FccKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                    sFccSims[0] = FccGrown(kid.Position, false);
                    break;
                }
                case "letthemsleep":
                {
                    Sim kid = FccKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                    kid.Motives.SetValue(CommodityKind.Energy, -90f);
                    kid.InteractionQueue.Add(FccDef("Sleep").CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false));
                    sFccSims[0] = FccGrown(kid.Position, false);
                    break;
                }
                case "servefoodhungry":
                {
                    HighChair chair = FccHome<HighChair>();
                    Sim kid = FccKid(CASAgeGenderFlags.Toddler, chair.Position);
                    sFccSims[0] = FccGrown(chair.Position, false);
                    sFccChair = chair;
                    chair.Toddler = kid;  // enough for the score, which is all that is asked
                    break;
                }
                case "cribchoice":
                {
                    Crib crib = FccHome<Crib>();
                    Sim kid = FccKid(CASAgeGenderFlags.Baby, crib.Position);
                    sFccSims[0] = FccGrown(kid.Position, false);
                    sFccSims[1] = FccGrown(kid.Position, false);
                    break;
                }
                case "toddlerbookgone":
                {
                    Bookshelf shelf = FccHome<Bookshelf>();
                    Sim kid = FccKid(CASAgeGenderFlags.Toddler, shelf.Position);
                    sFccSims[0] = FccGrown(shelf.Position, false);
                    sFccShelf = shelf;
                    foreach (BookToddlerData d in BookData.BookToddlerDataList.Values) { sFccBook = BookToddler.CreateOutOfWorld(d); break; }
                    if (sFccBook == null) throw new McpException("the game made no toddler book");
                    break;
                }
            }
        }

        static void FccTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFccSwitch[part];
            switch (sw)
            {
                case "infantexitfair":
                {
                    Sim s = sFccSims[0], kid = sFccKids[0];
                    if (kid.IsSleeping || kid.LotCurrent != s.LotCurrent) throw new McpException("infantexitfair_force: the toddler is not awake on the same lot");
                    kid.Motives.SetValue(CommodityKind.Hygiene, -75f);
                    float care = Autonomy.GetScoringFunction("ChangeDiaperMultiplier")(s, new InteractionObjectPair(FccDef("PutChildInCrib"), kid));
                    if (care > 0f) throw new McpException("infantexitfair_force: a diaper change is offered at Hygiene -75 already");
                    sFccBug = Motives.IsSimLeavingInfantUnattended(s, kid);
                    kid.Motives.SetMax(CommodityKind.Hygiene);
                    kid.Motives.SetValue(CommodityKind.Hunger, -50f);
                    if (!Motives.IsSimLeavingInfantUnattended(s, kid)) throw new McpException("infantexitfair_force: a hungry toddler does not call any more");
                    kid.Motives.SetMax(CommodityKind.Hunger);
                    sFccWhat = "a toddler who needs a wash later ends what the adult does, and nobody may wash it " + sFccBug;
                    break;
                }
                case "letthemsleep":
                {
                    Sim s = sFccSims[0], kid = sFccKids[0];
                    if (!kid.IsSleeping) throw new McpException("letthemsleep_force: the toddler is not asleep yet");
                    if (!FccTest("Snuggle", s, kid, false)) throw new McpException("letthemsleep_force: the player's order is refused");
                    bool snuggle = FccTest("Snuggle", s, kid, true), teach = FccTest("TeachToTalk", s, kid, true);
                    sFccBug = snuggle || teach;
                    sFccWhat = "an adult may cuddle or teach a sleeping toddler by free will " + sFccBug;
                    r["snuggle"] = snuggle; r["teach"] = teach;
                    break;
                }
                case "servefoodhungry":
                {
                    Sim s = sFccSims[0], kid = sFccKids[0];
                    InteractionObjectPair pair = new InteractionObjectPair(FccDef("PutChildInCrib"), sFccChair);
                    kid.Motives.SetMax(CommodityKind.Hunger);
                    float full = Autonomy.GetScoringFunction("ServeFoodMultiplier")(s, pair);
                    kid.Motives.SetValue(CommodityKind.Hunger, -70f);
                    float hungry = Autonomy.GetScoringFunction("ServeFoodMultiplier")(s, pair), food = Autonomy.GetScoringFunction("GiveBottleHighChairMultiplier")(s, pair);
                    sFccBug = full > 0f || hungry != food;
                    sFccWhat = "a full toddler in the high chair is served again " + (full > 0f);
                    r["full"] = full; r["hungry"] = hungry; r["babyfood"] = food;
                    break;
                }
                case "cribchoice":
                {
                    Sim a = sFccSims[0], b = sFccSims[1], kid = sFccKids[0];
                    Crib near = FccNear(kid, null);
                    if (FccNear(kid, near) == null) throw new McpException("cribchoice_force: the home lot needs two free cribs");
                    b.InteractionQueue.Add(near.PutInCrib(b));  // somebody else is on the way to the nearest one
                    if (b.InteractionQueue.GetHeadInteraction() == null) throw new McpException("cribchoice_force: the other Sim did not take the action");
                    InteractionInstance put = FccDef("PutChildInCrib").CreateInstance(kid, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    bool ok = ((FccRunFn)FccFn(typeof(FccRunFn), put, put.GetType(), "Run"))();  // only picks the crib and queues the way there
                    IGameObject to = null;
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.Target is Crib) to = i.Target;
                    if (!ok || to == null) throw new McpException("cribchoice_force: no crib was picked");
                    sFccBug = to == near;
                    sFccWhat = "two Sims head for the same crib while another one is free " + sFccBug;
                    a.InteractionQueue.CancelAllInteractions(); b.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "toddlerbookgone":
                {
                    Type t = typeof(Bookshelf).Assembly.GetType("Sims3.Gameplay.Objects.Bookshelf_ReadToToddler");
                    InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(t.GetNestedType("Definition", kFccAll), kFccAll, null, new object[] { sFccKids[0], "Ts3Agent", new string[0] }, null);
                    InteractionInstance read = def.CreateInstance(sFccShelf, sFccSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    read.SelectedObjects = new List<object>(new object[] { sFccBook });  // picked, but it is no longer in the bookcase
                    if (!sFccSims[0].InteractionQueue.Add(read)) throw new McpException("toddlerbookgone_force: the Sim did not take the action");
                    sFccWhat = "not read yet";
                    break;
                }
                case "nokidsfast":
                {
                    FccShadow(true);
                    int asked = 0;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.Household != null) { if (s.BabiesAndToddlersIAmCurrentlyResponsibleFor != null) asked++; }
                    if (asked == 0) throw new McpException("no Sims in town");
                    sFccWhat = "the town plays on";
                    r["asked"] = asked;
                    break;
                }
            }
        }

        static string FccRead(int part, out bool bug)
        {
            if (kFccSwitch[part] == "toddlerbookgone")
            {
                sFccBug = sFccBook.InWorld || sFccBook.Parent != null || sFccSims[0].Inventory.Contains(sFccBook);
                sFccWhat = "the Sim reads a book that is not in the bookcase any more " + sFccBug;
            }
            else if (kFccSwitch[part] == "nokidsfast")
            {
                int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                int same = c[91018] - sFccBase[91018], other = c[91019] - sFccBase[91019];
                if (other > 0) throw new McpException("nokidsfast_force: " + other + " quick answers differ from EA's (same: " + same + ")");
                sFccBug = same == 0;
                sFccWhat = "no quick answer was compared with EA's " + sFccBug + ", compared and equal " + same + ", different " + other;
            }
            bug = sFccBug;
            return sFccWhat;
        }

        static void FccUndo()
        {
            FccShadow(false);
            AlarmManager.Global.RemoveAlarm(sFccAlarm);
            sFccAlarm = AlarmHandle.kInvalidHandle;
            if (sFccBlocked != null && !sFccBlocked.HasBeenDestroyed && sFccSims[1] != null) sFccBlocked.RemoveFromUseList(sFccSims[1]);
            if (sFccChair != null && !sFccChair.HasBeenDestroyed) sFccChair.Toddler = null;
            FccLetGo();
            foreach (Sim s in sFccSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (Sim k in sFccKids) if (k != null && !k.HasBeenDestroyed && k.Posture != null && k.Posture.Container is Crib) ((Crib)k.Posture.Container).RemoveFromUseList(k);
            FccKidsAway();
            if (sFccBook != null && !sFccBook.HasBeenDestroyed) sFccBook.Destroy();
            foreach (GameObject o in sFccMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFccMade.Clear();
            sFccSims[0] = sFccSims[1] = null; sFccBlocked = null; sFccChair = null; sFccShelf = null; sFccBook = null; sFccWhat = null; sFccBug = false;
            sFccSet = false; sFccBase = null;
        }
    }
}
