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

        // Grown Sims for a test on the player's home lot: members of the household, else NPCs from town. They stand on the shared stage
        // (TestStage.cs) until undo; a running order ends by a reset that comes a moment later, so the trigger is a later step.
        static Sim FcbGrown()
        {
            Sim g = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (g == null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription.YoungAdultOrAbove && s.IsHuman && !s.SimDescription.IsPregnant && !s.SimDescription.IsRobot && Array.IndexOf(sFcbSims, s) < 0) g = s;
            if (g == null) g = FcbPick(sFcbSims);
            TstgHold(g, true);
            TstgPlace(g, Household.ActiveHousehold.LotHome);
            return g;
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
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug && !sFcbHalf ? "FIXED" : "NOBUG";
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
                    Lot lot = Household.ActiveHousehold.LotHome;
                    TstgPlace(FcbKid(CASAgeGenderFlags.Baby, lot.EntryPoint()), lot);
                    sFcbSims[0] = FcbGrown();
                    sFcbSims[1] = FcbGrown();
                    sFcbCake = FcbObj<Cake>("FoodBirthdayCake");
                    sFcbCake.SetPosition(sFcbKids[0].Position);  // EA asks only for the lot of the cake; nobody walks to it
                    sFcbCake.AddToWorld();
                    break;
                }
                case "birthdaykeepview":
                {
                    Lot lot = Household.ActiveHousehold.LotHome;
                    sFcbWas = PlumbBob.SelectedActor;
                    if (sFcbWas == null) throw new McpException("birthdaykeepview_force: no Sim is selected");
                    Sim kid = FcbKid(CASAgeGenderFlags.Toddler, lot.EntryPoint());
                    TstgPlace(kid, lot);
                    sFcbCamPos = CameraController.GetPosition(); sFcbCamTo = CameraController.GetTarget(); sFcbCam = true;
                    // the player looks at a place well away from the kid
                    Vector3 far = kid.Position + new Vector3(2f * kFcbFar, 0f, 0f);
                    CameraController.SetPositionAndTarget(far + new Vector3(0f, 12f, -12f), far);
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
                    b.SetIsSleeping(true);  // as the sleep actions do; nobody lies down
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
                    r["asleep"] = who.IsSleeping;
                    who.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "birthdaykeepview":
                {
                    Sim kid = sFcbKids[0];
                    if (PlumbBob.SelectedActor == null || PlumbBob.SelectedActor == kid) throw new McpException("birthdaykeepview_force: no other Sim is selected");
                    if (FcbCamAway(kid) < kFcbFar) throw new McpException("birthdaykeepview_force: the camera is not away from the kid (" + FcbCamAway(kid).ToString("0") + " m)");
                    sFcbShown = false; sFcbError = null;
                    kid.InteractionQueue.CancelAllInteractions();
                    InteractionInstance i = FcbBirthday.Singleton.CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    if (!kid.InteractionQueue.Add(i)) throw new McpException("birthdaykeepview_force: the game refused the test action");
                    break;
                }
            }
        }

        // birthdaykeepview: how far the camera looks from the kid
        const float kFcbFar = 8f;  // our number, metres
        static bool sFcbShown, sFcbTook, sFcbHalf, sFcbCam;
        static string sFcbError;
        static Vector3 sFcbCamPos, sFcbCamTo;
        static float FcbCamAway(Sim kid) { Vector3 d = CameraController.GetTarget() - kid.Position; d.y = 0f; return d.Length(); }

        // EA's lines of AgeUp.RunNonPersistable that take selection and camera, on the kid's own task with an AgeUp as its current action:
        // the fix looks at both. The AgeUp itself never runs: no growing up, no notice, no ban on saving.
        static void FcbShow(Sim kid)
        {
            List<InteractionInstance> q = (List<InteractionInstance>)FcbGet(kid.InteractionQueue, typeof(InteractionQueue), "mInteractionList");
            InteractionInstance mine = q[0];
            InteractionInstance age = Sims3.Gameplay.ActorSystems.AgeUp.Singleton.CreateInstance(kid, kid, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            Sim before = PlumbBob.SelectedActor;
            q[0] = age;
            try
            {
                Util.SelectGuard(kid, new Args(new Dictionary<string, object>()));
                PlumbBob.SelectActor(kid);
                Camera.LerpParams p = AgingManager.AgeUpCameraLerp;
                Camera.FocusOnSim(kid, p.Zoom, p.Pitch, p.Time, false, false);
            }
            finally { int at = q.IndexOf(age); if (at >= 0) q[at] = mine; }
            sFcbTook = before != kid && PlumbBob.SelectedActor == kid;
            sFcbShown = true;
        }

        public sealed class FcbBirthday : Interaction<Sim, Sim>
        {
            public sealed class Definition : InteractionDefinition<Sim, Sim, FcbBirthday>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "birthdaykeepview test"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            public static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                try { FcbShow(Actor); return true; }
                catch (ResetException) { throw; }
                catch (Exception e) { sFcbError = e.GetType().Name; return false; }
            }
        }

        static string FcbRead(int part, out bool bug)
        {
            if (kFcbSwitch[part] == "birthdaykeepview")
            {
                if (sFcbError != null) throw new McpException("birthdaykeepview_force: the test action threw " + sFcbError);
                if (!sFcbShown) throw new McpException("birthdaykeepview_force: the test action has not run yet");
                bool camera = FcbCamAway(sFcbKids[0]) < kFcbFar / 2;
                sFcbBug = sFcbTook && camera;
                sFcbHalf = sFcbTook != camera;
                sFcbWhat = "SIMULATED birthday without a cake: selection taken " + sFcbTook + ", camera taken " + camera;
            }
            bug = sFcbBug;
            return sFcbWhat;
        }

        static void FcbUndo(Args a)
        {
            if (sFcbWas != null && !sFcbWas.HasBeenDestroyed && PlumbBob.SelectedActor != sFcbWas && sFcbWas.Household == Household.ActiveHousehold) { Util.SelectGuard(sFcbWas, a); PlumbBob.SelectActor(sFcbWas); }
            if (sFcbCam) { CameraController.SetPositionAndTarget(sFcbCamPos, sFcbCamTo); sFcbCam = false; }
            sFcbHalf = false;
            if (sFcbCake != null && sFcbSims[1] != null && !sFcbSims[1].HasBeenDestroyed) sFcbSims[1].SetIsSleeping(false);
            TstgBack();
            FcbKidsAway();
            foreach (GameObject o in sFcbMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFcbMade.Clear();
            sFcbSims[0] = sFcbSims[1] = null; sFcbCake = null; sFcbWas = null; sFcbWhat = null; sFcbBug = false;
            sFcbSet = false; sFcbBase = null;
        }
    }
}
