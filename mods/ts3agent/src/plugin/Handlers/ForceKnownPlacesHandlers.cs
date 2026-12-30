using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;
using FoodRecipe = Sims3.Gameplay.Objects.FoodObjects.Recipe;

namespace Ts3Agent
{
    // Forced repros for docs/12406 (ops run | undo; run prints "<switch> force (switch off|on): ...; control ...; would N, fixed N,
    // errors N; verdict: BROKEN|FIXED|NOBUG"). SIMULATED: the step before a Sim's search for a place, the pull of a place or EA's score of a
    // dish is asked directly; nobody is sent anywhere. Every run takes its changes back itself.
    public static partial class Handlers
    {
        static bool sFkpddeBug, sFkpddeGood, sFkpddeCtl;
        static string sFkpddeWhat;
        static Dictionary<ulong, ulong[]> sFkpddeLists;  // knownhomes_save: the lists before the save
        delegate void FkpddeBody();

        static void RegisterForceKnownPlaces()
        {
            Dispatcher.Register("knownhomes_force", delegate (Args a) { return FkpddeRun(a, "knownhomes", 119741, FkpddeHomes); });
            Dispatcher.Register("newneighbours_force", delegate (Args a) { return FkpddeRun(a, "newneighbours", 119746, FkpddeNext); });
            Dispatcher.Register("regularplace_force", delegate (Args a) { return FkpddeRun(a, "regularplace", 119749, FkpddeRegular); });
            Dispatcher.Register("friendsthere_force", delegate (Args a) { return FkpddeRun(a, "friendsthere", 119752, FkpddeFriends); });
            Dispatcher.Register("favfoodpick_force", delegate (Args a) { return FkpddeRun(a, "favfoodpick", 119755, FkpddeFood); });
            Dispatcher.Register("knownhomes_save", FkpddeSave);
        }

        static object FkpddeRun(Args a, string sw, int w, FkpddeBody body)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { r["undone"] = true; return r; }  // run takes everything back itself
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            sFkpddeBug = sFkpddeGood = sFkpddeCtl = false; sFkpddeWhat = null;
            body();
            would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err;
            string verdict = err > 0 || !sFkpddeCtl ? "NOBUG" : sFkpddeGood && fix > 0 ? "FIXED" : sFkpddeBug && fix == 0 ? "BROKEN" : "NOBUG";
            r["line"] = sw + " force (switch " + (FkpddeOn(sw) ? "on" : "off") + "): " + sFkpddeWhat + "; control " + (sFkpddeCtl ? "ok" : "FAILED") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static Dictionary<string, bool> FkpddeSwitches()
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) throw new McpException("setup: no switch table (set the switch with patches first)");
            return sw;
        }

        static bool FkpddeOn(string sw) { bool v; return !FkpddeSwitches().TryGetValue(sw, out v) || v; }

        // Another switch of the same method off for the length of a call; returns what was there (null: nothing).
        static object FkpddeSet(string sw, object v)
        {
            Dictionary<string, bool> t = FkpddeSwitches();
            bool old;
            object was = t.TryGetValue(sw, out old) ? (object)old : null;
            if (v == null) t.Remove(sw); else t[sw] = (bool)v;
            Util.SwitchesChanged();
            return was;
        }

        static MethodInfo FkpddeFixes(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, BindingFlags.Static | BindingFlags.Public);
                if (m != null) return m;
            }
            throw new McpException("setup: ts3fixes has no " + name + " (older package)");
        }

        static void FkpddeAgain(Sim s) { FkpddeFixes("KnownPlacesAgain").Invoke(null, new object[] { s }); }  // our own method, not a hooked one

        static bool FkpddeNear(float a, float b) { return Math.Abs(a - b) <= 0.001f * Math.Max(1f, Math.Abs(b)); }

        static List<Sim> FkpddeTownies(bool adults)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && (!adults || s.SimDescription.YoungAdultOrAbove) && s.SimDescription.TeenOrAbove && !s.IsSelectable
                    && s.Household != Household.ActiveHousehold && s.Service == null && s.SimDescription.AssignedRole == null && s.Autonomy != null && s.TraitManager != null) l.Add(s);
            if (l.Count == 0) throw new McpException("setup: no townies in the world");
            return l;
        }

        static List<IMetaObject> FkpddeLots(Sim s) { return (List<IMetaObject>)typeof(Autonomy).GetField("mLotsKnownAbout", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s.Autonomy); }
        static List<ulong> FkpddeIds(Sim s) { return (List<ulong>)typeof(Autonomy).GetField("mLotIDsKnownAbout", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s.Autonomy); }
        static void FkpddeBack<T>(List<T> l, List<T> was) { l.Clear(); l.AddRange(was); }

        // Does he know anybody of this home? host = a grown-up there whom he doesn't know.
        static bool FkpddeKnows(Sim s, Lot l, out Sim host)
        {
            host = null;
            foreach (Relationship rel in Relationship.Get(s.SimDescription))
            {
                SimDescription o = rel == null ? null : rel.GetOtherSimDescription(s.SimDescription);
                if (o != null && o.Household != null && (o.Household == l.Household || o.Household.LotHome == l || o.Household.VirtualLotHome == l)) return true;
            }
            foreach (Sim h in l.Household.AllActors)
                if (h != null && h != s && h.IsHuman && h.SimDescription.YoungAdultOrAbove && host == null && Relationship.Get(s, h, false) == null) host = h;
            return false;
        }

        // Three homes where a townie knows nobody. A friendship in the first one stands for a friend who has just moved there, the second one is put
        // on his list like the home a friend has moved out of, the third one is the control: a stranger's home stays off.
        static void FkpddeHomes()
        {
            foreach (Sim s in FkpddeTownies(true))
            {
                List<ulong> ids = FkpddeIds(s), idsWas = new List<ulong>(ids);
                List<IMetaObject> lots = FkpddeLots(s), lotsWas = new List<IMetaObject>(lots);
                List<Lot> homes = new List<Lot>();
                Sim friend = null, host;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (homes.Count == 3) break;
                    if (l == null || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || l == s.LotHome || ids.Contains(l.LotId) || lots.Contains(l) || Lot.PlayerNeighbors.Contains(l.LotId) || FkpddeKnows(s, l, out host)) continue;
                    if (friend == null) { if (host == null) continue; friend = host; }
                    homes.Add(l);
                }
                if (homes.Count < 3) continue;
                Relationship rel = null;
                bool now, old, stranger, own;
                try
                {
                    s.Autonomy.AddLotKnownAbout(homes[1]);
                    rel = Relationship.Get(s, friend, true);
                    if (rel == null) continue;
                    rel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.HasMet);
                    rel.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
                    rel.LTR.SetLiking(60f);
                    FkpddeAgain(s);
                    now = ids.Contains(homes[0].LotId) && lots.Contains(homes[0]);
                    old = ids.Contains(homes[1].LotId) || lots.Contains(homes[1]);
                    stranger = ids.Contains(homes[2].LotId) || lots.Contains(homes[2]);
                    own = s.LotHome == null || !idsWas.Contains(s.LotHome.LotId) || ids.Contains(s.LotHome.LotId);
                }
                finally
                {
                    FkpddeBack(ids, idsWas); FkpddeBack(lots, lotsWas);
                    if (rel != null) Relationship.RemoveRelationship(rel);
                }
                sFkpddeBug = !now && old;
                sFkpddeGood = now && !old;
                sFkpddeCtl = !stranger && own;
                sFkpddeWhat = "SIMULATED: the friend's present home on the list " + now + ", the home where he knows nobody any more " + old + "; a stranger's home " + stranger + ", his own home kept " + own;
                return;
            }
            throw new McpException("setup: no townie with three homes in town where he knows nobody");
        }

        // EA's own UpdatePlayerNeighbors, then the step before a townie's search. He knows nobody at the neighbours', and they are taken off his list first.
        static void FkpddeNext()
        {
            if (Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) throw new McpException("setup: the played Sim has no home");
            Lot.UpdatePlayerNeighbors();
            List<Lot> next = new List<Lot>();
            foreach (ulong id in Lot.PlayerNeighbors) { Lot l = LotManager.GetLot(id); if (l != null) next.Add(l); }
            if (next.Count == 0) throw new McpException("setup: the played home has no neighbours");
            foreach (Sim s in FkpddeTownies(false))
            {
                List<ulong> ids = FkpddeIds(s);
                List<IMetaObject> lots = FkpddeLots(s);
                bool fits = true;
                Sim host;
                foreach (Lot l in next) if (l == s.LotHome || ids.Contains(l.LotId) || l.Household == null || FkpddeKnows(s, l, out host)) fits = false;
                if (!fits) continue;
                List<ulong> idsWas = new List<ulong>(ids);
                List<IMetaObject> lotsWas = new List<IMetaObject>(lots);
                int before = 0, after = 0, twice = 0;
                bool saved = false;
                try
                {
                    foreach (Lot l in next) while (lots.Remove(l)) before++;
                    FkpddeAgain(s);
                    FkpddeAgain(s);
                    foreach (Lot l in next)
                    {
                        int n = 0;
                        foreach (IMetaObject m in lots) if (m == l) n++;
                        if (n > 0) after++;
                        if (n > 1) twice++;
                        saved |= ids.Contains(l.LotId);
                    }
                }
                finally { FkpddeBack(ids, idsWas); FkpddeBack(lots, lotsWas); }
                sFkpddeBug = after == 0;
                sFkpddeGood = after == next.Count;
                sFkpddeCtl = twice == 0 && !saved;
                sFkpddeWhat = "SIMULATED: of " + next.Count + " neighbours of the played home " + after + " on the list of a townie who knows nobody there (" + before + " when the test began), twice " + twice + ", in the saved list " + saved;
                return;
            }
            throw new McpException("setup: no townie who knows nobody at the neighbours'");
        }

        static bool FkpddePlace(IMetaObject m)
        {
            return m != null && !m.HasBeenDestroyed && (Sim.ActiveActor == null || !m.IsActorHereOrComingHere(Sim.ActiveActor)) && MetaAutonomyManager.GetTuning(m.GetMetaAutonomyVenueType()) != null;
        }

        static float FkpddePull(IMetaObject m, Sim s) { return MetaAutonomyManager.GetTuning(m.GetMetaAutonomyVenueType()).GetIntensity(m, s); }

        // The pull of every public place for the townies, with the switch as set and with it off; friendsthere off for the call.
        static void FkpddeRegular()
        {
            bool on = FkpddeOn("regularplace");
            object friends = FkpddeSet("friendsthere", false), was = FkpddeSet("regularplace", on);
            int sims = 0, places = 0, same = 0, raised = 0, others = 0, moved = 0, changed = 0;
            Dictionary<string, bool> sets = new Dictionary<string, bool>();
            try
            {
                MethodInfo pick = FkpddeFixes("RegularPlace");
                foreach (Sim s in FkpddeTownies(false))
                {
                    if (sims == 30) break;
                    FkpddeAgain(s);  // what was worked out before the test may be from before he learned a skill today
                    IMetaObject[] his = new IMetaObject[3];
                    string set = "";
                    int count = 0;
                    for (int i = 0; i < 3; i++) { his[i] = (IMetaObject)pick.Invoke(null, new object[] { s, i }); if (his[i] != null) { count++; set += his[i].ObjectId.Value + " "; } }
                    if (count == 0) continue;
                    sims++;
                    sets[set] = true;
                    // asked again on a day on which his places are EA's dead zones, and with EA's list of preferred places out of date
                    PairedListDictionary<IMetaObject, HotSpotNotification> dead = MetaAutonomyManager.sDeadZones;
                    Dictionary<IMetaObject, bool> liked = s.Autonomy.PreferredVenues;
                    try
                    {
                        MetaAutonomyManager.sDeadZones = new PairedListDictionary<IMetaObject, HotSpotNotification>();
                        for (int i = 0; i < 3; i++) if (his[i] != null && !MetaAutonomyManager.sDeadZones.ContainsKey(his[i])) MetaAutonomyManager.sDeadZones.Add(his[i], HotSpotNotification.None);
                        s.Autonomy.PreferredVenues = new Dictionary<IMetaObject, bool>();
                        FkpddeAgain(s);
                        for (int i = 0; i < 3; i++) if ((IMetaObject)pick.Invoke(null, new object[] { s, i }) != his[i]) changed++;
                    }
                    finally { MetaAutonomyManager.sDeadZones = dead; s.Autonomy.PreferredVenues = liked; }
                    foreach (IMetaObject m in Autonomy.PublicMetaObjects)
                    {
                        if (!FkpddePlace(m)) continue;
                        FkpddeSet("regularplace", on);
                        float x = FkpddePull(m, s);
                        FkpddeSet("regularplace", false);
                        float plain = FkpddePull(m, s);
                        if (!(plain > 0f) || plain >= 950f) continue;  // from 950 on the limit of 1900 counts
                        if (m == his[0] || m == his[1] || m == his[2]) { places++; if (FkpddeNear(x, plain)) same++; else if (FkpddeNear(x, plain * 2f)) raised++; }
                        else { others++; if (!FkpddeNear(x, plain)) moved++; }
                    }
                }
            }
            finally { FkpddeSet("regularplace", was); FkpddeSet("friendsthere", friends); }
            if (places == 0) throw new McpException("setup: no townie with a place of his own that pulls now");
            sFkpddeBug = same == places;
            sFkpddeGood = raised == places;
            sFkpddeCtl = moved == 0 && others > 0 && changed == 0 && (sims < 5 || sets.Count > sims / 2);
            sFkpddeWhat = "SIMULATED: " + sims + " townies, " + places + " places of their own: " + same + " pull like before, " + raised + " twice as hard; " + moved + " of " + others + " other places changed; "
                + sets.Count + " different choices, " + changed + " changed when asked again with his places as dead zones";
        }

        // Somebody at a public place is a stranger, a friend, disliked: the pull of that place for a townie. regularplace off for the call.
        static void FkpddeFriends()
        {
            object regular = FkpddeSet("regularplace", false);
            try
            {
                List<Sim> all = FkpddeTownies(true);
                foreach (IMetaObject m in Autonomy.PublicMetaObjects)
                {
                    Lot l = m as Lot;
                    if (l == null || !l.IsCommunityLot || !FkpddePlace(m) || !FkpddeKind(m)) continue;
                    foreach (Sim f in LotManager.Actors)
                    {
                        if (f == null || f.HasBeenDestroyed || f.LotCurrent != l || !f.IsHuman || f.SimDescription == null || !f.SimDescription.YoungAdultOrAbove || f.IsSelectable) continue;
                        foreach (Sim s in all)
                        {
                            if (s == f || s.LotCurrent == l || Relationship.Get(s, f, false) != null) continue;
                            bool other = false;
                            foreach (Sim o in LotManager.Actors) if (o != null && o != s && o.LotCurrent == l && Relationship.Get(s, o, false) != null) { other = true; break; }
                            if (other) continue;
                            Relationship rel = null;
                            float stranger, friend, disliked;
                            try
                            {
                                FkpddeAgain(s);  // a fresh look at who is where
                                stranger = FkpddePull(m, s);
                                if (!(stranger > 0f) || stranger > 1200f) continue;
                                rel = Relationship.Get(s, f, true);
                                if (rel == null) continue;
                                rel.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
                                rel.LTR.SetLiking(60f);
                                friend = FkpddePull(m, s);
                                rel.LTR.ForceChangeState(LongTermRelationshipTypes.Disliked);
                                rel.LTR.SetLiking(-30f);
                                disliked = FkpddePull(m, s);
                            }
                            finally { if (rel != null) Relationship.RemoveRelationship(rel); }
                            sFkpddeBug = FkpddeNear(friend, stranger);
                            sFkpddeGood = FkpddeNear(friend, stranger * 1.5f);
                            sFkpddeCtl = FkpddeNear(disliked, stranger) && FkpddeNear(Autonomy.ScoreMetaObject(0f, 4f, 4f, friend), 0f);
                            sFkpddeWhat = "SIMULATED: pull of " + m.GetMetaAutonomyVenueType() + " with a stranger there " + stranger + ", a friend " + friend + ", somebody he dislikes " + disliked + "; full place scores "
                                + Autonomy.ScoreMetaObject(0f, 4f, 4f, friend);
                            return;
                        }
                    }
                }
                throw new McpException("setup: nobody at a public place whom some townie doesn't know (try by day)");
            }
            finally { FkpddeSet("regularplace", regular); }
        }

        // Is this a kind of place the two pulls are for? Asked in our own table.
        static bool FkpddeKind(IMetaObject m)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo k = t == null ? null : t.GetMethod("KnpKind", BindingFlags.Static | BindingFlags.NonPublic);
                if (k != null) return (int)k.Invoke(null, new object[] { m.GetMetaAutonomyVenueType() }) != 0;
            }
            return true;
        }

        // One finished dish that never enters the world, scored by EA's method for a townie whose favourite it is not, is, and is but spoiled.
        static void FkpddeFood()
        {
            Sim s = null;
            foreach (Sim x in FkpddeTownies(true))
                if (!x.SimDescription.IsGhost && !x.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Vegetarian) && !x.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Slob)
                    && !x.Motives.HasMotive(CommodityKind.DaredevilOnDare)) { s = x; break; }
            if (s == null) throw new McpException("setup: no townie who eats everything");
            FavoriteFoodType was = s.SimDescription.FavoriteFood, another = FavoriteFoodType.None;
            ServingContainerGroup dish = null;
            FoodRecipe recipe = null;
            foreach (FoodRecipe r in FoodRecipe.Recipes)
            {
                if (r == null || r.Favorite == FavoriteFoodType.None) continue;
                if (recipe != null) { if (r.Favorite != recipe.Favorite) { another = r.Favorite; break; } continue; }
                if (string.IsNullOrEmpty(r.GroupServingContainer) || r.SingleServingContainer == "PlateChild" || FoodRecipe.Snacks.Contains(r)) continue;
                dish = r.CreateFinishedFood(FoodRecipe.MealQuantity.Group, Sims3.Gameplay.Objects.Quality.Nice) as ServingContainerGroup;
                if (dish != null) recipe = r;
            }
            if (dish == null || another == FavoriteFoodType.None) { if (dish != null) dish.Destroy(); throw new McpException("setup: no dish that is somebody's favourite"); }
            float plain, favourite, spoiled;
            try
            {
                InteractionObjectPair iop = new InteractionObjectPair(ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton, dish);
                s.SimDescription.FavoriteFood = another;
                plain = Food.GetInterestInPreparedFood(s, iop);
                s.SimDescription.FavoriteFood = recipe.Favorite;
                favourite = Food.GetInterestInPreparedFood(s, iop);
                dish.CookingProcess.IsSpoiled = true;
                spoiled = Food.GetInterestInPreparedFood(s, iop);
            }
            finally { s.SimDescription.FavoriteFood = was; dish.Destroy(); }
            if (!(plain > 0f)) throw new McpException("setup: EA gives the test dish " + plain);
            sFkpddeBug = FkpddeNear(favourite, plain);
            sFkpddeGood = FkpddeNear(favourite, plain * 1.5f);
            sFkpddeCtl = FkpddeNear(spoiled, 0f);
            sFkpddeWhat = "SIMULATED: " + recipe.Key + ": interest " + plain + ", as his favourite " + favourite + ", the favourite spoiled " + spoiled;
        }

        // A home on his list that the daily step puts back when it is missing (a friend, partner or relative lives there); any other home goes back as it was.
        static bool FkpddeHomeAgain(Sim s)
        {
            List<ulong> ids = FkpddeIds(s);
            List<IMetaObject> lots = FkpddeLots(s);
            foreach (ulong id in ids.ToArray())
            {
                Lot l = LotManager.GetLot(id);
                if (l == null || l == s.LotHome || !l.IsResidentialLot) continue;
                List<ulong> idsWas = new List<ulong>(ids);
                List<IMetaObject> lotsWas = new List<IMetaObject>(lots);
                ids.Remove(id); lots.Remove(l);
                FkpddeAgain(s);
                if (ids.Contains(id) && lots.Contains(l)) return true;
                FkpddeBack(ids, idsWas); FkpddeBack(lots, lotsWas);
            }
            return false;
        }

        // op prepare: every townie's list brought up to date, then remembered; op compare (after save and load): are EA's saved lists the same and usable?
        static object FkpddeSave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "prepare") == "prepare")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 119745) throw new McpException("setup: ts3fixes counters missing or too short");
                int added = c[119744], taken = c[119745], err = c[119743];
                sFkpddeLists = new Dictionary<ulong, ulong[]>();
                int back = 0;
                foreach (Sim s in FkpddeTownies(false))
                {
                    FkpddeAgain(s);
                    if (back < 5 && FkpddeHomeAgain(s)) back++;  // the lists may be right already: the daily step has run since the load, or the save was made with it
                    sFkpddeLists[s.SimDescription.SimDescriptionId] = FkpddeIds(s).ToArray();
                }
                r["line"] = "knownhomes save prepare: " + sFkpddeLists.Count + " townies, SIMULATED: a friend's home taken off the list of " + back + " of them and put back by the step; homes added " + (c[119744] - added) + ", taken off " + (c[119745] - taken) + ", errors " + (c[119743] - err) + "; verdict: "
                    + (c[119743] == err && back > 0 && c[119744] - added >= back ? "READY" : "NOTHING CHANGED");
                return r;
            }
            if (sFkpddeLists == null) throw new McpException("setup: op prepare first, in the same session");
            int same = 0, other = 0, noLot = 0;
            foreach (Sim s in FkpddeTownies(false))
            {
                ulong[] was;
                if (!sFkpddeLists.TryGetValue(s.SimDescription.SimDescriptionId, out was)) continue;
                List<ulong> ids = FkpddeIds(s);
                List<IMetaObject> lots = FkpddeLots(s);
                bool eq = ids.Count == was.Length;
                for (int i = 0; eq && i < was.Length; i++) eq = ids[i] == was[i];
                if (eq) same++; else other++;
                foreach (ulong id in ids) { Lot l = LotManager.GetLot(id); if (l != null && !lots.Contains(l)) noLot++; }
            }
            r["line"] = "knownhomes save compare: " + same + " townies with the same list, " + other + " with another one, homes missing on the list of the session " + noLot + "; verdict: " + (same > 0 && other == 0 && noLot == 0 ? "KEPT" : "LOST");
            return r;
        }
    }
}
