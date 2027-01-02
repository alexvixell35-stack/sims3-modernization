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
            Dispatcher.Register("broadcastcatchup_force", delegate (Args a) { return FchqRun(a, 0); });
            Dispatcher.Register("sitterhalfhour_force", delegate (Args a) { return FchqRun(a, 1); });
            Dispatcher.Register("sitternochild_force", delegate (Args a) { return FchqRun(a, 2); });
            Dispatcher.Register("fridgekeepplayed_force", delegate (Args a) { return FchqRun(a, 3); });
        }

        static readonly string[] kFchqSwitch = { "broadcastcatchup", "sitterhalfhour", "sitternochild", "fridgekeepplayed" };
        static readonly int[] kFchqWould = { 113700, 113703, 113706, 113709 };
        const BindingFlags kFchqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFchqBase;
        static bool sFchqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FchqPick(params Sim[] not)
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

        delegate void FchqVoid();
        delegate void FchqReact(float timePassed, bool full);
        delegate void FchqMin(float minutes);
        static readonly List<GameObject> sFchqMade = new List<GameObject>();
        static readonly List<Sim> sFchqMoved = new List<Sim>();
        static readonly List<Vector3> sFchqFrom = new List<Vector3>();
        static Lot sFchqLot;
        static BabysitterSituationBase sFchqSit;
        static object sFchqState;
        static Sim sFchqKid, sFchqParent;
        static Household sFchqFamily;  // sitternochild: the family that is out
        static Dictionary<ulong, bool> sFchqPlayed;
        static Household sFchqA, sFchqB;
        static Ingredient[] sFchqFood;
        static bool sFchqBug;
        static string sFchqWhat;

        static object FchqGet(object o, Type t, string f) { return t.GetField(f, kFchqAll).GetValue(o); }
        static void FchqSet(object o, Type t, string f, object v) { t.GetField(f, kFchqAll).SetValue(o, v); }
        static Delegate FchqFn(Type d, object o, Type t, string m) { return o == null ? Delegate.CreateDelegate(d, t.GetMethod(m, kFchqAll)) : Delegate.CreateDelegate(d, o, t.GetMethod(m, kFchqAll)); }  // bind-ok: EA's concrete methods

        static void FchqTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        // A free place on this lot itself, not on the street beside it: near the Sim first, then around the middle of the lot.
        static void FchqToLot(Sim s, Lot lot, Vector3 near)
        {
            for (int i = 0; i < 13; i++)
            {
                double a = i * Math.PI / 3.0;
                float d = i == 0 ? 0f : i < 7 ? 3f : 7f;
                Vector3 mid = i == 0 ? near : lot.Position, at = new Vector3(mid.x + d * (float)Math.Cos(a), mid.y, mid.z + d * (float)Math.Sin(a)), to = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to) || LotManager.GetLotAtPoint(at) != lot) continue;
                s.SetPosition(at); s.SetForward(to);
                return;
            }
            throw new McpException("setup: no free place on the lot of the active Sim");
        }

        static Type FchqFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && t.GetMethod("ChmParentSince") != null) return t;
            }
            throw new McpException("Fixes.ChmParentSince not found (older ts3fixes package)");
        }

        // The parent has been at home for this many more minutes.
        static void FchqSince(float minutes) { ((FchqMin)Delegate.CreateDelegate(typeof(FchqMin), FchqFixes().GetMethod("ChmParentSince")))(minutes); }  // bind-ok: our own static method

        // An NPC as the sitter of this lot, waiting for the parents to come back. Costs nothing.
        static void FchqSitter(Lot lot)
        {
            if (Babysitter.Instance == null) throw new McpException("no babysitter service in this world");
            Sim n = FchqPick(sFchqMoved.ToArray());
            sFchqSit = new BabysitterSituation(Babysitter.Instance, lot, n, 0);
            sFchqSit.SetState(new BabysitterSituationBase.BabysitUntilParentsReturn(sFchqSit));
            sFchqState = sFchqSit.Child;
            if (!(sFchqState is BabysitterSituationBase.BabysitUntilParentsReturn)) throw new McpException("the sitter is not waiting for the parents");
        }

        static Sim FchqKid(Household h, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no toddler");
            d.FirstName = "Test"; d.LastName = h.Name;
            h.Add(d);
            sFchqKid = d.Instantiate(near);
            if (sFchqKid == null) { h.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the toddler did not appear"); }
            FchqTo(sFchqKid, near);
            return sFchqKid;
        }

        static Ingredient FchqFoodIn(Household h)
        {
            Ingredient g = null;
            foreach (IngredientData d in IngredientData.IngredientDataList) { g = Ingredient.Create(d); if (g != null) break; }
            if (g == null) throw new McpException("no ingredient");
            sFchqMade.Add(g);
            if (!h.SharedFridgeInventory.Inventory.TryToAdd(g)) throw new McpException("a fridge did not take the ingredient");
            return g;
        }

        static bool FchqIn(Household h, Ingredient g) { return !g.HasBeenDestroyed && h.SharedFridgeInventory != null && h.SharedFridgeInventory.Inventory.Contains(g); }

        static object FchqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFchqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FchqUndo(); sFchqSet = true; FchqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFchqSet; FchqUndo(); return r; }
            if (!sFchqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113711) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFchqBase = (int[])c.Clone(); FchqTrigger(part, r); return r; }
            if (op == "held") { FchqHeld(a.Str("arm", "new"), c, r); return r; }
            if (op == "heldread") { r["line"] = sFchqHeldLine ?? "broadcastcatchup held: still running"; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo (broadcastcatchup also held|heldread)");
            if (sFchqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFchqWould[part];
            int would = c[ws] - sFchqBase[ws], fixd = c[ws + 1] - sFchqBase[ws + 1], err = c[ws + 2] - sFchqBase[ws + 2];
            bool bug;
            string detail = FchqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FchqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFchqSwitch[part];
            switch (sw)
            {
                case "broadcastcatchup":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null || a.LotCurrent != a.LotHome) throw new McpException("the active Sim is not at home");
                    sFchqLot = a.LotHome;
                    Recipe dish = null;
                    foreach (Recipe d in Recipe.Recipes) if (d.CanMakeSingleServing && !d.IsSnack && !d.IsPetFood) { dish = d; break; }
                    for (int i = 0; i < 10; i++)
                    {
                        ServingContainerSingle plate = dish == null ? null : dish.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Neutral) as ServingContainerSingle;
                        if (plate == null) throw new McpException("no plate");
                        sFchqMade.Add(plate);
                        FchqTo(plate, a.Position);
                        plate.AddToWorld();
                        FchqSet(plate, typeof(ServingContainerSingle), "FoodUnitsLeft", 0);
                        plate.CreateDirtyReactionBroadcaster();
                        if (plate.LotCurrent != sFchqLot) throw new McpException("a plate is not on the home lot");
                    }
                    r["plates"] = sFchqMade.Count;
                    break;
                }
                case "sitterhalfhour":
                {
                    Sim p = Sim.ActiveActor;
                    if (p == null || p.LotHome == null || p.LotCurrent != p.LotHome || !p.SimDescription.TeenOrAbove) throw new McpException("the active Sim is not at home, or no teen or older");
                    break;  // the sitter comes with the trigger: his own look every 3 minutes would start the half hour before it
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
                        sFchqMoved.Add(s); sFchqFrom.Add(s.Position);
                        FchqToLot(s, me.LotCurrent, me.Position);
                        if (s.IsHuman) parent = s;
                    }
                    FchqToLot(FchqKid(hh, me.Position), me.LotCurrent, me.Position);
                    sFchqParent = parent; sFchqFamily = hh;
                    break;  // where they are is known to the game a moment later: the trigger looks
                }
                case "fridgekeepplayed":
                {
                    sFchqPlayed = (Dictionary<ulong, bool>)FchqFixes().GetField("sPlayed", kFchqAll).GetValue(null);
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h == Household.ActiveHousehold || h.IsSpecialHousehold || h.LotHome == null || h.SharedFridgeInventory == null || h.SharedFridgeInventory.Inventory == null || sFchqPlayed.ContainsKey(h.HouseholdId)) continue;
                        if (sFchqA == null) sFchqA = h; else { sFchqB = h; break; }
                    }
                    if (sFchqB == null) throw new McpException("no two families in town that were never played");
                    sFchqPlayed[sFchqA.HouseholdId] = true;
                    sFchqFood = new Ingredient[] { FchqFoodIn(sFchqA), FchqFoodIn(sFchqB) };
                    break;
                }
            }
        }

        static void FchqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFchqSwitch[part];
            switch (sw)
            {
                case "broadcastcatchup":
                {
                    List<ReactionBroadcaster> mine = new List<ReactionBroadcaster>();
                    foreach (GameObject g in sFchqMade)
                        foreach (string f in new string[] { "mDirtyBroadcaster", "mDirtyPetBroadcaster" }) mine.Add((ReactionBroadcaster)FchqGet(g, typeof(ServingContainer), f));
                    object data = FchqGet(sFchqLot, typeof(Lot), "mSavedData");
                    int all = ((System.Collections.ICollection)FchqGet(data, data.GetType(), "mReactions")).Count;
                    FchqReact step = (FchqReact)FchqFn(typeof(FchqReact), sFchqLot, typeof(Lot), "UpdateReactions");
                    FieldInfo pass = FchqFixes().GetField("sLpCur", kFchqAll);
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
                            System.Collections.ICollection found = (System.Collections.ICollection)FchqGet(b, typeof(ReactionBroadcaster), "mInRadiusSims");
                            if ((float)FchqGet(b, typeof(ReactionBroadcaster), "mTimeSinceLastSimulate") + dt > 1f && (found == null || found.Count == 0)) searches++;
                        }
                        if (pass != null) pass.SetValue(null, null);  // lotpasslite: these looks do not wait
                        w.Restart();
                        step(dt, true);
                        long x = w.GetElapsedTime();
                        us += x;
                        if (t == 0) first = x;
                    }
                    w.Dispose();
                    r["searches"] = searches; r["us"] = us;
                    sFchqBug = searches > mine.Count * 100;
                    sFchqWhat = "ten dirty plates, 8 missed hours, first 500 ticks after waking: searches of the plates " + searches + ", ms for all " + all + " broadcasters of the lot " + (us / 1000f).ToString("0.0") + ", of that in the first tick " + (first / 1000f).ToString("0.0");
                    break;
                }
                case "sitterhalfhour":
                {
                    Sim p = Sim.ActiveActor;
                    if (p == null || p.LotHome == null || p.LotCurrent != p.LotHome) throw new McpException("setup: the active Sim has left home");
                    FchqSitter(p.LotHome);
                    if (!sFchqSit.ParentsAreHome()) throw new McpException("setup: EA sees no parent at home");
                    BabysitterSituationBase.BabysitUntilParentsReturn wait = (BabysitterSituationBase.BabysitUntilParentsReturn)sFchqState;
                    wait.CheckForParentsReturn();
                    bool left = !ReferenceEquals(sFchqSit.Child, sFchqState), later = false;
                    if (!left)
                    {
                        FchqSince(29f);
                        wait.CheckForParentsReturn();
                        if (!ReferenceEquals(sFchqSit.Child, sFchqState)) throw new McpException("the sitter left after 29 minutes, " + Babysitter.ParentsHomeWaitTime + " h expected");
                        FchqSince(2f);
                        wait.CheckForParentsReturn();
                        later = !ReferenceEquals(sFchqSit.Child, sFchqState);
                        if (!later) throw new McpException("the sitter is still there after 31 minutes");
                    }
                    sFchqBug = left;
                    sFchqWhat = "a parent comes home: sitter leaves at the first look " + left + ", after 31 minutes " + later;
                    break;
                }
                case "sitternochild":
                {
                    Lot at = sFchqKid.LotCurrent;
                    if (at == null || at.IsWorldLot || at == sFchqFamily.LotHome || sFchqParent.LotCurrent != at)
                        throw new McpException("setup: parent and toddler are not together on another lot: toddler on a lot " + (at != null && !at.IsWorldLot) + ", at home " + (at == sFchqFamily.LotHome) + "; parent on a lot " + (sFchqParent.LotCurrent != null && !sFchqParent.LotCurrent.IsWorldLot) + ", at home " + (sFchqParent.LotCurrent == sFchqFamily.LotHome));
                    FchqSitter(sFchqFamily.LotHome);
                    if (sFchqSit.ParentsAreHome()) throw new McpException("setup: a parent is still at home");
                    bool gone = sFchqSit.ServiceTerminated();
                    sFchqBug = !gone;
                    sFchqWhat = "the only toddler is out with its parent: sitter waits in the empty house " + !gone;
                    break;
                }
                case "fridgekeepplayed":
                {
                    ((FchqVoid)FchqFn(typeof(FchqVoid), null, typeof(LotManager), "CleanUpLotsAndInventories"))();
                    r["inSteps"] = ModOn("easpreadlots");  // then the cleaning takes some seconds, and op read looks
                    break;
                }
            }
        }

        sealed class FchqTask : Task
        {
            readonly Sims3.Gameplay.Function mRun;
            public FchqTask(Sims3.Gameplay.Function run) { mRun = run; }
            public override void Simulate()
            {
                try { mRun(); }
                catch (Exception e) { sFchqHeldLine = "broadcastcatchup held: stopped by " + e.GetType().Name + " " + e.Message + "; verdict: ERROR"; }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        static string sFchqHeldLine;

        // The waking pass while lotpasslite (LotIdlePass.cs) holds it back. Arm old: broadcastcatchup without its look at lotpasslite.
        static void FchqHeld(string arm, int[] c, Dictionary<string, object> r)
        {
            if (arm != "old" && arm != "new") throw new McpException("broadcastcatchup_force held: arm old|new");
            if (sFchqMade.Count == 0) throw new McpException("broadcastcatchup_force held: run op setup of this step first");
            sFchqHeldLine = null;
            Simulator.AddObject(new FchqTask(delegate { FchqHeldRun(arm == "old", c); }));
            r["started"] = arm;
        }

        static void FchqHeldRun(bool old, int[] c)
        {
            string head = "broadcastcatchup held (arm " + (old ? "old" : "new") + "): ";
            Type fx = FchqFixes();
            FieldInfo cur = fx.GetField("sLpCur", kFchqAll), link = fx.GetField("sChmPassF", kFchqAll);
            if (cur == null) { sFchqHeldLine = head + "no lotpasslite in this build; verdict: NOTHERE"; return; }
            if (link == null || link.GetValue(null) == null || ModOn("broadcastcatchup") != true) { sFchqHeldLine = head + "broadcastcatchup is not installed or off; verdict: ERROR"; return; }
            List<ReactionBroadcaster> mine = new List<ReactionBroadcaster>();
            foreach (GameObject g in sFchqMade)
                foreach (string f in new string[] { "mDirtyBroadcaster", "mDirtyPetBroadcaster" })
                {
                    ReactionBroadcaster b = (ReactionBroadcaster)FchqGet(g, typeof(ServingContainer), f);
                    if (b != null) mine.Add(b);
                }
            if (mine.Count == 0) { sFchqHeldLine = head + "no broadcasters; verdict: ERROR"; return; }
            FchqReact step = (FchqReact)FchqFn(typeof(FchqReact), sFchqLot, typeof(Lot), "UpdateReactions");
            object l = Activator.CreateInstance(cur.FieldType, true);  // our own record, so the lot's real one is not touched
            FchqSet(l, cur.FieldType, "Lot", sFchqLot);
            float life = (float)FchqGet(mine[0], typeof(ReactionBroadcaster), "mLifetime"), held = 0f;
            int fixedAt = c[113701], errAt = c[113702], searches = 0;
            object was = link.GetValue(null);
            try
            {
                if (old) link.SetValue(null, null);
                // pass 1 is the waking one with 8 missed hours and an odd number, so it is held; then normal passes of a thirtieth of a minute
                for (int p = 1; p <= 60; p++)
                {
                    float[] before = new float[mine.Count];
                    for (int i = 0; i < mine.Count; i++) before[i] = (float)FchqGet(mine[i], typeof(ReactionBroadcaster), "mTimeSinceLastSimulate");
                    FchqSet(l, cur.FieldType, "Pass", p);
                    cur.SetValue(null, l);
                    step(p == 1 ? 480f : 1f / 30f, true);
                    if (p == 1) held = (float)FchqGet(l, cur.FieldType, "React");
                    for (int i = 0; i < mine.Count; i++) if ((float)FchqGet(mine[i], typeof(ReactionBroadcaster), "mTimeSinceLastSimulate") < before[i] - 0.5f) searches++;
                }
            }
            finally { cur.SetValue(null, null); link.SetValue(null, was); }
            float left = 0f;
            foreach (ReactionBroadcaster b in mine) left = Math.Max(left, (float)FchqGet(b, typeof(ReactionBroadcaster), "mTimeSinceLastSimulate"));
            life = (float)FchqGet(mine[0], typeof(ReactionBroadcaster), "mLifetime") - life;
            int fixd = c[113701] - fixedAt, err = c[113702] - errAt;
            string verdict = err > 0 || life < 480f ? "NOBUG" : held > 400f && left > 300f && fixd == 0 ? "BROKEN" : held == 0f && left < 60f && fixd > 0 ? "FIXED" : "NOBUG";
            sFchqHeldLine = head + "held " + held.ToString("0") + ", left " + left.ToString("0.0") + " min, rounds " + searches + " of " + mine.Count + ", life +" + life.ToString("0") + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
        }

        static string FchqRead(int part, out bool bug)
        {
            if (kFchqSwitch[part] == "fridgekeepplayed")
            {
                bool a = FchqIn(sFchqA, sFchqFood[0]), b = FchqIn(sFchqB, sFchqFood[1]);
                if (b) throw new McpException("the fridge of a family that was never played is not emptied (yet)");
                sFchqBug = !a;
                sFchqWhat = "after the 3:00 cleaning: food left in the fridge of a family the player has played " + a + ", of one he has not " + b;
            }
            bug = sFchqBug;
            return sFchqWhat;
        }

        static void FchqUndo()
        {
            if (sFchqSit != null && !sFchqSit.SituationExited) sFchqSit.EndService();
            if (sFchqKid != null && !sFchqKid.HasBeenDestroyed)
            {
                SimDescription d = sFchqKid.SimDescription;
                sFchqKid.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            for (int i = 0; i < sFchqMoved.Count; i++) if (!sFchqMoved[i].HasBeenDestroyed) sFchqMoved[i].SetPosition(sFchqFrom[i]);
            sFchqMoved.Clear(); sFchqFrom.Clear();
            foreach (GameObject g in sFchqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFchqMade.Clear();
            if (sFchqPlayed != null && sFchqA != null) sFchqPlayed.Remove(sFchqA.HouseholdId);
            sFchqLot = null; sFchqSit = null; sFchqState = null; sFchqKid = null; sFchqParent = null; sFchqFamily = null; sFchqPlayed = null; sFchqA = null; sFchqB = null; sFchqFood = null;
            sFchqWhat = null; sFchqBug = false; sFchqHeldLine = null;
            sFchqSet = false; sFchqBase = null;
        }
    }
}
