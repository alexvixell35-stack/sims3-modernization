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
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9601 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot, with grown Sims of the household (NPCs when there are too few); undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForceHouseChoices()
        {
            Dispatcher.Register("cleannext_force", delegate (Args a) { return FhcRun(a, 0); });
            Dispatcher.Register("partyplates_force", delegate (Args a) { return FhcRun(a, 1); });
            Dispatcher.Register("mealforawake_force", delegate (Args a) { return FhcRun(a, 2); });
            Dispatcher.Register("mealforall_force", delegate (Args a) { return FhcRun(a, 3); });
        }

        static readonly string[] kFhcSwitch = { "cleannext", "partyplates", "mealforawake", "mealforall" };
        static readonly int[] kFhcWould = { 83060, 83063, 83066, 83069 };
        const BindingFlags kFhcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhcBase;
        static bool sFhcSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhcPick(params Sim[] not)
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
        static T FhcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhcMade = new List<GameObject>();
        delegate void FhcVoidFn();
        static object FhcGet(object o, Type t, string f) { return t.GetField(f, kFhcAll).GetValue(o); }
        static void FhcSet(object o, Type t, string f, object v) { t.GetField(f, kFhcAll).SetValue(o, v); }
        static Delegate FhcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFhcKids = new List<Sim>();
        static Sim FhcKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFhcKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FhcKidsAway()
        {
            foreach (Sim s in sFhcKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFhcKids.Clear();
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFhcHeld = new List<Sim>();
        static Sim FhcGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFhcSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FhcTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFhcHeld.Add(s); }
                return s;
            }
            Sim n = FhcPick(sFhcSims);
            FhcTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFhcHeld.Add(n); }
            return n;
        }

        static void FhcTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FhcLetGo()
        {
            foreach (Sim s in sFhcHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFhcHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FhcHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFhcSims = new Sim[2];
        static Toilet sFhcToilet;
        static GameObject sFhcOther;
        static bool sFhcBug, sFhcHad, sFhcHad1;
        static string sFhcWhat;
        delegate bool FhcForFn(Sim s);
        delegate bool FhcTestFn(Sim a, Fridge target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static object FhcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhcUndo(); sFhcSet = true; FhcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhcSet; FhcUndo(); return r; }
            if (!sFhcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 83071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhcBase = (int[])c.Clone(); FhcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhcWould[part];
            int would = c[ws] - sFhcBase[ws], fixd = c[ws + 1] - sFhcBase[ws + 1], err = c[ws + 2] - sFhcBase[ws + 2];
            bool bug;
            string detail = FhcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhcSwitch[part];
            switch (sw)
            {
                case "cleannext":
                {
                    sFhcToilet = FhcHome<Toilet>();
                    foreach (Toilet t in sFhcToilet.LotCurrent.GetObjects<Toilet>())  // a portable toilet neither breaks nor gets dirty
                        if (t.InWorld && !t.InUse && t.Repairable != null && t.Cleanable != null) { sFhcToilet = t; break; }
                    if (sFhcToilet.Repairable == null || sFhcToilet.Cleanable == null) throw new McpException("cleannext_force: only portable toilets on the home lot");
                    sFhcSims[0] = FhcGrown(sFhcToilet.Position, false);
                    foreach (GameObject o in sFhcToilet.LotCurrent.GetObjects<GameObject>())
                        if (o != sFhcToilet && o.IsCleanable && !o.InUse && o.InWorld && (o.Repairable == null || !o.Repairable.Broken)) { sFhcOther = o; if (o is Sink) break; }
                    if (sFhcOther == null) throw new McpException("cleannext_force: nothing else on the lot can get dirty");
                    sFhcOther.Cleanable.ForceDirty();
                    sFhcToilet.Cleanable.ForceDirty();
                    sFhcToilet.Repairable.BreakObject();
                    break;
                }
                case "partyplates":
                {
                    Fridge f = FhcHome<Fridge>();
                    foreach (IPreparedFood e in f.LotCurrent.GetObjects<IPreparedFood>()) { PreparedFood p = e as PreparedFood; if (p != null && p.HasFoodLeft() && !p.IsSpoiled) throw new McpException("partyplates_force: there is still food on the lot"); }
                    sFhcSims[0] = FhcGrown(f.Position, false);
                    Recipe dish = null;
                    foreach (Recipe d in Recipe.Recipes) if (d.CanMakeSingleServing && !d.IsSnack && !d.IsPetFood) { dish = d; break; }
                    ServingContainerSingle plate = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Neutral) as ServingContainerSingle;
                    if (plate == null) throw new McpException("partyplates_force: no plate");
                    sFhcMade.Add(plate);
                    FhcTo(plate, f.Position);
                    plate.AddToWorld();
                    FhcSet(plate, typeof(ServingContainerSingle), "FoodUnitsLeft", 0);  // eaten up
                    if (plate.HasFoodLeft()) throw new McpException("partyplates_force: the plate is not empty");
                    break;
                }
                case "mealforawake":
                {
                    Fridge f = FhcHome<Fridge>();
                    sFhcSims[0] = FhcGrown(f.Position, false);
                    FhcKid(CASAgeGenderFlags.Toddler, f.Position);
                    break;
                }
                case "mealforall":
                {
                    Fridge f = FhcHome<Fridge>();
                    sFhcSims[0] = FhcGrown(f.Position, false);
                    sFhcSims[1] = FhcGrown(f.Position, false);
                    sFhcHad = sFhcSims[0].HasTrait(TraitNames.Vegetarian);
                    if (sFhcHad) sFhcSims[0].TraitManager.RemoveElement(TraitNames.Vegetarian);
                    sFhcHad1 = sFhcSims[1].HasTrait(TraitNames.Vegetarian);
                    if (!sFhcHad1) FhcGive(sFhcSims[1], TraitNames.Vegetarian);
                    if (!sFhcSims[1].HasTrait(TraitNames.Vegetarian) || sFhcSims[1].IsSleeping) throw new McpException("mealforall_force: no awake vegetarian");
                    break;
                }
            }
        }

        // Gives a Sim this trait in the place of one that he can do without (EA refuses a sixth one and one that does not fit the others).
        static readonly List<TraitNames> sFhcTaken = new List<TraitNames>();
        static bool FhcGive(Sim s, TraitNames t)
        {
            TraitManager tm = s.TraitManager;
            bool fits = tm.HasElement(t) || tm.AddElement(t);
            foreach (Trait x in new List<Trait>(tm.List))
            {
                if (fits) break;
                if (!x.IsVisible || x.IsReward) continue;
                tm.RemoveElement(x.Guid);
                sFhcTaken.Add(x.Guid);
                fits = tm.AddElement(t);
            }
            return fits;
        }

        static void FhcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhcSwitch[part];
            switch (sw)
            {
                case "cleannext":
                {
                    Sim s = sFhcSims[0];
                    Lot l = sFhcToilet.LotCurrent;
                    Dictionary<GameObject, int> left = new Dictionary<GameObject, int>();
                    foreach (GameObject o in l.FindAllObjectsToClean()) if (o != sFhcToilet && o != sFhcOther) left[o] = 5;  // only these two for the test
                    foreach (IBed b in l.GetObjects<IBed>()) left[(GameObject)b] = 5;
                    left[Terrain.Singleton] = 5;
                    InteractionInstance i = l.FindNearestObjectToClean(s, false, true, left);
                    sFhcBug = i == null;
                    sFhcWhat = "with a broken dirty toilet next to the Sim nothing else is found " + sFhcBug;
                    break;
                }
                case "partyplates":
                {
                    Sim s = sFhcSims[0];
                    Fridge f = FhcHome<Fridge>();
                    Sims3.Gameplay.Situations.HouseParty party = new Sims3.Gameplay.Situations.HouseParty();
                    party.Host = s;  // only for the length of this question
                    GreyedOutTooltipCallback tip = null;
                    s.Autonomy.SituationComponent.Situations.Add(party);
                    try
                    {
                        FhcTestFn test = (FhcTestFn)FhcFn(typeof(FhcTestFn), Fridge_Prepare.PrepareSingleton, typeof(Fridge_Prepare.PrepareDefinition), "Test");
                        sFhcBug = !test(s, f, true, ref tip);
                    }
                    finally { s.Autonomy.SituationComponent.Situations.Remove(party); }
                    sFhcWhat = "one empty plate keeps the host of a party from serving food " + sFhcBug;
                    break;
                }
                case "mealforawake":
                {
                    Sim cook = sFhcSims[0];
                    Fridge f = FhcHome<Fridge>();
                    Fridge_Have have = (Fridge_Have)Fridge_Have.Singleton.CreateInstance(f, cook, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    sFhcBug = ((FhcForFn)FhcFn(typeof(FhcForFn), have, typeof(Fridge_Have), "ShouldCookFor"))(sFhcKids[0]);
                    sFhcWhat = "a toddler counts for a meal for the family " + sFhcBug;
                    break;
                }
                case "mealforall":
                {
                    int meat = 0;
                    for (int n = 0; n < 60; n++)
                    {
                        Recipe d = Food.ChooseRecipeRandomly(Household.ActiveHousehold.LotHome, sFhcSims[0], true, null, Recipe.MealQuantity.Group);
                        if (d != null && !d.IsSnack && !d.IsVegetarian) meat++;
                    }
                    sFhcBug = meat > 0;
                    sFhcWhat = "a family meal that the vegetarian cannot eat was picked " + sFhcBug;
                    r["meat"] = meat;
                    break;
                }
            }
        }

        static string FhcRead(int part, out bool bug)
        {
            bug = sFhcBug;
            return sFhcWhat;
        }

        static void FhcUndo()
        {
            if (sFhcToilet != null && !sFhcToilet.HasBeenDestroyed) { sFhcToilet.Repairable.ForceRepaired(null); sFhcToilet.Cleanable.ForceClean(); }
            if (sFhcOther != null && !sFhcOther.HasBeenDestroyed) sFhcOther.Cleanable.ForceClean();
            if (sFhcHad && sFhcSims[0] != null) sFhcSims[0].TraitManager.AddElement(TraitNames.Vegetarian);
            if (!sFhcHad1 && sFhcSims[1] != null) { sFhcSims[1].TraitManager.RemoveElement(TraitNames.Vegetarian); foreach (TraitNames x in sFhcTaken) sFhcSims[1].TraitManager.AddElement(x); }
            sFhcTaken.Clear();
            FhcLetGo();
            FhcKidsAway();
            foreach (GameObject o in sFhcMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFhcMade.Clear();
            sFhcToilet = null; sFhcOther = null; sFhcHad = sFhcHad1 = false;
            sFhcSims[0] = sFhcSims[1] = null; sFhcWhat = null; sFhcBug = false;
            sFhcSet = false; sFhcBase = null;
        }
    }
}
