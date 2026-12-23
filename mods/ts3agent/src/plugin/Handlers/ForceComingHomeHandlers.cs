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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12194 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // fridgekeepplayed runs EA's 3:00 cleaning of the whole town once per arm.
    public static partial class Handlers
    {
        static void RegisterForceComingHome()
        {
            Dispatcher.Register("broadcastcatchup_force", delegate (Args a) { return FchRun(a, 0); });
            Dispatcher.Register("sitterhalfhour_force", delegate (Args a) { return FchRun(a, 1); });
            Dispatcher.Register("sitternochild_force", delegate (Args a) { return FchRun(a, 2); });
            Dispatcher.Register("fridgekeepplayed_force", delegate (Args a) { return FchRun(a, 3); });
        }

        static readonly string[] kFchSwitch = { "broadcastcatchup", "sitterhalfhour", "sitternochild", "fridgekeepplayed" };
        static readonly int[] kFchWould = { 113700, 113703, 113706, 113709 };
        const BindingFlags kFchAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFchBase;
        static bool sFchSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FchPick(params Sim[] not)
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

        delegate void FchVoid();
        delegate void FchReact(float timePassed, bool full);
        delegate void FchMin(float minutes);
        static readonly List<GameObject> sFchMade = new List<GameObject>();
        static readonly List<Sim> sFchMoved = new List<Sim>();
        static readonly List<Vector3> sFchFrom = new List<Vector3>();
        static Lot sFchLot;
        static BabysitterSituationBase sFchSit;
        static object sFchState;
        static Sim sFchKid;
        static Dictionary<ulong, bool> sFchPlayed;
        static Household sFchA, sFchB;
        static Ingredient[] sFchFood;
        static bool sFchBug;
        static string sFchWhat;

        static object FchGet(object o, Type t, string f) { return t.GetField(f, kFchAll).GetValue(o); }
        static void FchSet(object o, Type t, string f, object v) { t.GetField(f, kFchAll).SetValue(o, v); }
        static Delegate FchFn(Type d, object o, Type t, string m) { return o == null ? Delegate.CreateDelegate(d, t.GetMethod(m, kFchAll)) : Delegate.CreateDelegate(d, o, t.GetMethod(m, kFchAll)); }  // bind-ok: EA's concrete methods

        static void FchTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static Type FchFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && t.GetMethod("ChmParentSince") != null) return t;
            }
            throw new McpException("Fixes.ChmParentSince not found (older ts3fixes package)");
        }

        // The parent has been at home for this many more minutes.
        static void FchSince(float minutes) { ((FchMin)Delegate.CreateDelegate(typeof(FchMin), FchFixes().GetMethod("ChmParentSince")))(minutes); }  // bind-ok: our own static method

        // An NPC as the sitter of this lot, waiting for the parents to come back. Costs nothing.
        static void FchSitter(Lot lot)
        {
            if (Babysitter.Instance == null) throw new McpException("no babysitter service in this world");
            Sim n = FchPick(sFchMoved.ToArray());
            sFchSit = new BabysitterSituation(Babysitter.Instance, lot, n, 0);
            sFchSit.SetState(new BabysitterSituationBase.BabysitUntilParentsReturn(sFchSit));
            sFchState = sFchSit.Child;
            if (!(sFchState is BabysitterSituationBase.BabysitUntilParentsReturn)) throw new McpException("the sitter is not waiting for the parents");
        }

        static Sim FchKid(Household h, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no toddler");
            d.FirstName = "Test"; d.LastName = h.Name;
            h.Add(d);
            sFchKid = d.Instantiate(near);
            if (sFchKid == null) { h.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the toddler did not appear"); }
            FchTo(sFchKid, near);
            return sFchKid;
        }

        static Ingredient FchFoodIn(Household h)
        {
            Ingredient g = null;
            foreach (IngredientData d in IngredientData.IngredientDataList) { g = Ingredient.Create(d); if (g != null) break; }
            if (g == null) throw new McpException("no ingredient");
            sFchMade.Add(g);
            if (!h.SharedFridgeInventory.Inventory.TryToAdd(g)) throw new McpException("a fridge did not take the ingredient");
            return g;
        }

        static bool FchIn(Household h, Ingredient g) { return !g.HasBeenDestroyed && h.SharedFridgeInventory != null && h.SharedFridgeInventory.Inventory.Contains(g); }

        static object FchRun(Args a, int part)
        {
            RequireLive();
            string sw = kFchSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FchUndo(); sFchSet = true; FchSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFchSet; FchUndo(); return r; }
            if (!sFchSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113711) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFchBase = (int[])c.Clone(); FchTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFchBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFchWould[part];
            int would = c[ws] - sFchBase[ws], fixd = c[ws + 1] - sFchBase[ws + 1], err = c[ws + 2] - sFchBase[ws + 2];
            bool bug;
            string detail = FchRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FchSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "broadcastcatchup":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null || a.LotCurrent != a.LotHome) throw new McpException("the active Sim is not at home");
                    sFchLot = a.LotHome;
                    Recipe dish = null;
                    foreach (Recipe d in Recipe.Recipes) if (d.CanMakeSingleServing && !d.IsSnack && !d.IsPetFood) { dish = d; break; }
                    for (int i = 0; i < 10; i++)
                    {
                        ServingContainerSingle plate = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Neutral) as ServingContainerSingle;
                        if (plate == null) throw new McpException("no plate");
                        sFchMade.Add(plate);
                        FchTo(plate, a.Position);
                        plate.AddToWorld();
                        FchSet(plate, typeof(ServingContainerSingle), "FoodUnitsLeft", 0);
                        plate.CreateDirtyReactionBroadcaster();
                        if (plate.LotCurrent != sFchLot) throw new McpException("a plate is not on the home lot");
                    }
                    r["plates"] = sFchMade.Count;
                    break;
                }
                case "sitterhalfhour":
                {
                    Sim p = Sim.ActiveActor;
                    if (p == null || p.LotHome == null || p.LotCurrent != p.LotHome || !p.SimDescription.TeenOrAbove) throw new McpException("the active Sim is not at home, or no teen or older");
                    FchSitter(p.LotHome);
                    if (!sFchSit.ParentsAreHome()) throw new McpException("EA sees no parent at home");
                    break;
                }
                case "sitternochild":
                {
                    Sim me = Sim.ActiveActor;
                    if (me == null || me.LotCurrent == null || me.LotCurrent.IsWorldLot) throw new McpException("the active Sim is not on a lot");
                    Household hh = null;
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold || h.LotHome == null || h.LotHome == me.LotCurrent) continue;
                        int grown = 0;
                        bool bad = false;
                        foreach (Sim s in h.Sims) if (s.SimDescription.ChildOrBelow || s.Service != null || !s.InWorld || s.RabbitHoleCurrent != null || s.IsSleeping) bad = true; else if (s.IsHuman) grown++;
                        if (!bad && grown > 0 && grown < 3) { hh = h; break; }
                    }
                    if (hh == null) throw new McpException("no family of one or two grown Sims in town");
                    Sim parent = null;
                    foreach (Sim s in hh.Sims)
                    {
                        if (s.LotCurrent != hh.LotHome && parent != null) continue;
                        s.InteractionQueue.CancelAllInteractions();
                        sFchMoved.Add(s); sFchFrom.Add(s.Position);
                        FchTo(s, me.Position);
                        if (s.IsHuman) parent = s;
                    }
                    Sim kid = FchKid(hh, me.Position);
                    FchSitter(hh.LotHome);
                    if (sFchSit.ParentsAreHome()) throw new McpException("a parent is still at home");
                    if (parent.LotCurrent != kid.LotCurrent || kid.LotCurrent == hh.LotHome) throw new McpException("parent and toddler are not together on another lot");
                    break;
                }
                case "fridgekeepplayed":
                {
                    sFchPlayed = (Dictionary<ulong, bool>)FchFixes().GetField("sPlayed", kFchAll).GetValue(null);
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold || h.LotHome == null || h.SharedFridgeInventory == null || h.SharedFridgeInventory.Inventory == null || sFchPlayed.ContainsKey(h.HouseholdId)) continue;
                        if (sFchA == null) sFchA = h; else { sFchB = h; break; }
                    }
                    if (sFchB == null) throw new McpException("no two families in town that were never played");
                    sFchPlayed[sFchA.HouseholdId] = true;
                    sFchFood = new Ingredient[] { FchFoodIn(sFchA), FchFoodIn(sFchB) };
                    break;
                }
            }
        }

        static void FchTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFchSwitch[part];
            switch (sw)
            {
                case "broadcastcatchup":
                {
                    List<ReactionBroadcaster> mine = new List<ReactionBroadcaster>();
                    foreach (GameObject g in sFchMade)
                        foreach (string f in new string[] { "mDirtyBroadcaster", "mDirtyPetBroadcaster" }) mine.Add((ReactionBroadcaster)FchGet(g, typeof(ServingContainer), f));
                    object data = FchGet(sFchLot, typeof(Lot), "mSavedData");
                    int all = ((System.Collections.ICollection)FchGet(data, data.GetType(), "mReactions")).Count;
                    FchReact step = (FchReact)FchFn(typeof(FchReact), sFchLot, typeof(Lot), "UpdateReactions");
                    StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    if (w == null) throw new McpException("no stop watch");
                    int searches = 0;
                    long us = 0, first = 0;
                    // 500 ticks: the first with 8 missed hours, the others a thirtieth of a minute each
                    for (int t = 0; t < 500; t++)
                    {
                        float dt = t == 0 ? 480f : 1f / 30f;
                        foreach (ReactionBroadcaster b in mine)
                        {
                            System.Collections.ICollection found = (System.Collections.ICollection)FchGet(b, typeof(ReactionBroadcaster), "mInRadiusSims");
                            if ((float)FchGet(b, typeof(ReactionBroadcaster), "mTimeSinceLastSimulate") + dt > 1f && (found == null || found.Count == 0)) searches++;
                        }
                        w.Restart();
                        step(dt, true);
                        long x = w.GetElapsedTime();
                        us += x;
                        if (t == 0) first = x;
                    }
                    w.Dispose();
                    r["searches"] = searches; r["us"] = us;
                    sFchBug = searches > mine.Count * 100;
                    sFchWhat = "ten dirty plates, 8 missed hours, first 500 ticks after waking: searches of the plates " + searches + ", ms for all " + all + " broadcasters of the lot " + (us / 1000f).ToString("0.0") + ", of that in the first tick " + (first / 1000f).ToString("0.0");
                    break;
                }
                case "sitterhalfhour":
                {
                    BabysitterSituationBase.BabysitUntilParentsReturn wait = (BabysitterSituationBase.BabysitUntilParentsReturn)sFchState;
                    wait.CheckForParentsReturn();
                    bool left = !ReferenceEquals(sFchSit.Child, sFchState), later = false;
                    if (!left)
                    {
                        FchSince(29f);
                        wait.CheckForParentsReturn();
                        if (!ReferenceEquals(sFchSit.Child, sFchState)) throw new McpException("the sitter left after 29 minutes, " + Babysitter.ParentsHomeWaitTime + " h expected");
                        FchSince(2f);
                        wait.CheckForParentsReturn();
                        later = !ReferenceEquals(sFchSit.Child, sFchState);
                        if (!later) throw new McpException("the sitter is still there after 31 minutes");
                    }
                    sFchBug = left;
                    sFchWhat = "a parent comes home: sitter leaves at the first look " + left + ", after 31 minutes " + later;
                    break;
                }
                case "sitternochild":
                {
                    bool gone = sFchSit.ServiceTerminated();
                    sFchBug = !gone;
                    sFchWhat = "the only toddler is out with its parent: sitter waits in the empty house " + !gone;
                    break;
                }
                case "fridgekeepplayed":
                {
                    ((FchVoid)FchFn(typeof(FchVoid), null, typeof(LotManager), "CleanUpLotsAndInventories"))();
                    r["inSteps"] = ModOn("easpreadlots");  // then the cleaning takes some seconds, and op read looks
                    break;
                }
            }
        }

        static string FchRead(int part, out bool bug)
        {
            if (kFchSwitch[part] == "fridgekeepplayed")
            {
                bool a = FchIn(sFchA, sFchFood[0]), b = FchIn(sFchB, sFchFood[1]);
                if (b) throw new McpException("the fridge of a family that was never played is not emptied (yet)");
                sFchBug = !a;
                sFchWhat = "after the 3:00 cleaning: food left in the fridge of a family the player has played " + a + ", of one he has not " + b;
            }
            bug = sFchBug;
            return sFchWhat;
        }

        static void FchUndo()
        {
            if (sFchSit != null && !sFchSit.SituationExited) sFchSit.EndService();
            if (sFchKid != null && !sFchKid.HasBeenDestroyed)
            {
                SimDescription d = sFchKid.SimDescription;
                sFchKid.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            for (int i = 0; i < sFchMoved.Count; i++) if (!sFchMoved[i].HasBeenDestroyed) sFchMoved[i].SetPosition(sFchFrom[i]);
            sFchMoved.Clear(); sFchFrom.Clear();
            foreach (GameObject g in sFchMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFchMade.Clear();
            if (sFchPlayed != null && sFchA != null) sFchPlayed.Remove(sFchA.HouseholdId);
            sFchLot = null; sFchSit = null; sFchState = null; sFchKid = null; sFchPlayed = null; sFchA = null; sFchB = null; sFchFood = null;
            sFchWhat = null; sFchBug = false;
            sFchSet = false; sFchBase = null;
        }
    }
}
