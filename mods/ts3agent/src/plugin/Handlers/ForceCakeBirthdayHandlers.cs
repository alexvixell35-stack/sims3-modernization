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
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/10401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot: grown Sims of the household (NPCs when there are too few) and a child made for the test; undo takes it away.
    public static partial class Handlers
    {
        static void RegisterForceCakeBirthday()
        {
            Dispatcher.Register("cakecarrierawake_force", delegate (Args a) { return FcbRun(a, 0); });
            Dispatcher.Register("birthdaykeepview_force", delegate (Args a) { return FcbRun(a, 1); });
        }

        static readonly string[] kFcbSwitch = { "cakecarrierawake", "birthdaykeepview" };
        static readonly int[] kFcbWould = { 91060, 91063 };
        const BindingFlags kFcbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcbBase;
        static bool sFcbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FcbPick(params Sim[] not)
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
        static T FcbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFcbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFcbMade = new List<GameObject>();
        delegate void FcbVoidFn();
        static object FcbGet(object o, Type t, string f) { return t.GetField(f, kFcbAll).GetValue(o); }
        static void FcbSet(object o, Type t, string f, object v) { t.GetField(f, kFcbAll).SetValue(o, v); }
        static Delegate FcbFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcbAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FcbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFcbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFcbKids = new List<Sim>();
        static Sim FcbKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFcbKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FcbKidsAway()
        {
            foreach (Sim s in sFcbKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFcbKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFcbHeld = new List<Sim>();
        static Sim FcbGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFcbSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FcbTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFcbHeld.Add(s); }
                return s;
            }
            Sim n = FcbPick(sFcbSims);
            FcbTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFcbHeld.Add(n); }
            return n;
        }

        static void FcbTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FcbLetGo()
        {
            foreach (Sim s in sFcbHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFcbHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FcbHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFcbSims = new Sim[2];
        static Cake sFcbCake;
        static Sim sFcbWas;
        static bool sFcbBug;
        static string sFcbWhat;
        delegate bool FcbRunFn();

        static object FcbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcbUndo(a); sFcbSet = true; FcbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcbSet; FcbUndo(a); return r; }
            if (!sFcbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 91065) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcbBase = (int[])c.Clone(); FcbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcbWould[part];
            int would = c[ws] - sFcbBase[ws], fixd = c[ws + 1] - sFcbBase[ws + 1], err = c[ws + 2] - sFcbBase[ws + 2];
            bool bug;
            string detail = FcbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcbSwitch[part];
            switch (sw)
            {
                case "cakecarrierawake":
                {
                    Vector3 at = Household.ActiveHousehold.LotHome.EntryPoint();
                    Sim kid = FcbKid(CASAgeGenderFlags.Baby, at);
                    sFcbSims[0] = FcbGrown(kid.Position, false);
                    sFcbSims[1] = FcbGrown(kid.Position, false);
                    sFcbCake = FcbObj<Cake>("FoodBirthdayCake");
                    sFcbCake.AddToWorld();
                    FcbTo(sFcbCake, kid.Position);
                    sFcbSims[1].SetIsSleeping(true);  // as the sleep actions do
                    break;
                }
                case "birthdaykeepview":
                {
                    Sim kid = FcbKid(CASAgeGenderFlags.Toddler, Household.ActiveHousehold.LotHome.EntryPoint());
                    if (kid.SimDescription.AgingState == null) AgingManager.Singleton.AddSimDescription(kid.SimDescription);
                    sFcbWas = PlumbBob.SelectedActor;
                    if (sFcbWas == null || sFcbWas == kid) throw new McpException("birthdaykeepview_force: no Sim is selected");
                    break;
                }
            }
        }

        static void FcbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcbSwitch[part];
            switch (sw)
            {
                case "cakecarrierawake":
                {
                    Sim a = sFcbSims[0], b = sFcbSims[1], kid = sFcbKids[0];
                    if (sFcbCake.LotCurrent != kid.LotCurrent || a.LotCurrent != kid.LotCurrent || b.LotCurrent != kid.LotCurrent) throw new McpException("cakecarrierawake_force: not everybody is on the lot of the cake");
                    Relationship.Get(a, kid, true).LTR.SetLiking(20f);
                    Relationship.Get(b, kid, true).LTR.SetLiking(100f);
                    Type t = typeof(Cake).GetNestedType("HaveBirthdayFor", kFcbAll);
                    InteractionInstance i = FcbMake(t, sFcbCake, a);
                    i.SelectedObjects = new List<object>(new object[] { kid });
                    ((FcbRunFn)FcbFn(typeof(FcbRunFn), i, t, "Run"))();  // gives the order to the carrier, nothing else
                    Sim who = null;
                    foreach (Sim s in kid.LotCurrent.GetSims()) if (s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(Cake.PickBabyOrToddlerForBirthday.Singleton)) who = s;
                    if (who == null) throw new McpException("cakecarrierawake_force: nobody got the action");
                    sFcbBug = who != a;
                    sFcbWhat = "somebody else than the Sim with the order has to fetch the baby, out of bed " + sFcbBug;
                    r["carrier"] = who.FullName; r["asleep"] = who.IsSleeping;
                    who.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "birthdaykeepview":
                {
                    Sim kid = sFcbKids[0];
                    Sims3.Gameplay.ActorSystems.AgeUp.Execute(kid.SimDescription, false, true, null);
                    if (!kid.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.ActorSystems.AgeUp.Singleton)) throw new McpException("birthdaykeepview_force: the birthday did not start");
                    sFcbWhat = "no birthday yet";
                    break;
                }
            }
        }

        static string FcbRead(int part, out bool bug)
        {
            if (kFcbSwitch[part] == "birthdaykeepview")
            {
                if (!sFcbKids[0].SimDescription.Child) throw new McpException("birthdaykeepview_force: the toddler has not grown up yet");
                sFcbBug = PlumbBob.SelectedActor != sFcbWas;
                sFcbWhat = "a birthday without a cake took selection and camera " + sFcbBug;
            }
            bug = sFcbBug;
            return sFcbWhat;
        }

        static void FcbUndo(Args a)
        {
            if (sFcbWas != null && !sFcbWas.HasBeenDestroyed && PlumbBob.SelectedActor != sFcbWas && sFcbWas.Household == Household.ActiveHousehold) { Util.SelectGuard(sFcbWas, a); PlumbBob.SelectActor(sFcbWas); }
            if (sFcbCake != null && sFcbSims[1] != null && !sFcbSims[1].HasBeenDestroyed) sFcbSims[1].SetIsSleeping(false);
            FcbLetGo();
            FcbKidsAway();
            foreach (GameObject o in sFcbMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFcbMade.Clear();
            sFcbSims[0] = sFcbSims[1] = null; sFcbCake = null; sFcbWas = null; sFcbWhat = null; sFcbBug = false;
            sFcbSet = false; sFcbBase = null;
        }
    }
}
