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
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // An NPC (or a toddler) of the town is dressed for the case; op undo gives the clothes, the place and the tuned value back.
    public static partial class Handlers
    {
        static void RegisterForceWinterCoat()
        {
            Dispatcher.Register("coatinside_force", delegate (Args a) { return FwcRun(a, 0); });
            Dispatcher.Register("coatback_force", delegate (Args a) { return FwcRun(a, 1); });
            Dispatcher.Register("costumecoat_force", delegate (Args a) { return FwcRun(a, 2); });
            Dispatcher.Register("toddlercoat_force", delegate (Args a) { return FwcRun(a, 3); });
            Dispatcher.Register("touristcoat_force", delegate (Args a) { return FwcRun(a, 4); });
        }

        static readonly string[] kFwcSwitch = { "coatinside", "coatback", "costumecoat", "toddlercoat", "touristcoat" };
        static readonly int[] kFwcWould = { 99000, 99003, 99006, 99009, 99012 };
        const BindingFlags kFwcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwcBase;
        static bool sFwcSet;
        static SimDescription sFwcKid;
        static Sim sFwcSim;
        static Vector3 sFwcAt, sFwcFrom, sFwcTo;
        static bool sFwcMoved, sFwcDressed, sFwcColdOn;
        static OutfitCategories sFwcCat;
        static int sFwcIndex;
        static uint sFwcKey;
        static float sFwcWas;
        static FieldInfo sFwcHoliday;
        static object sFwcHolidayWas;
        static readonly List<uint> sFwcAdded = new List<uint>();

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwcPick(params Sim[] not)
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
        static T FwcObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwcMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwcMade = new List<GameObject>();
        delegate void FwcVoidFn();
        static object FwcGet(object o, Type t, string f) { return t.GetField(f, kFwcAll).GetValue(o); }
        static void FwcSet(object o, Type t, string f, object v) { t.GetField(f, kFwcAll).SetValue(o, v); }
        static Delegate FwcFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwcAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwcMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwcAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static void FwcTake(Sim s) { sFwcSim = s; sFwcCat = s.CurrentOutfitCategory; sFwcIndex = s.CurrentOutfitIndex; sFwcDressed = true; }

        // An NPC at home with two pieces of furniture in rooms; he walks from one to the other
        static void FwcRoom()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.AssignedRole != null || s.Parent != null || s.IsSleeping
                    || s.LotHome == null || s.LotCurrent != s.LotHome || s.LotHome.IsHouseboatLot() || s.HasTrait(TraitNames.Insane) || s.OccultManager.DisallowClothesChange() || s.BuffManager.DisallowClothesChange()) continue;
                Vector3 first = Vector3.Invalid;
                foreach (GameObject o in s.LotHome.GetObjects<GameObject>())
                {
                    if (o is Sim || o.IsOutside || o.Level != 0 || o.RoomId == 0 || s.LotHome.IsRoomPublic(o.RoomId) || !(o is Sims3.Gameplay.Objects.Seating.ChairDining || o is Sims3.Gameplay.Objects.Beds.Bed)) continue;
                    Vector3 at = o.PositionOnFloor + o.ForwardVector * 1.5f;
                    if (World.IsPositionOutside(at)) continue;
                    if (first == Vector3.Invalid) { first = at; continue; }
                    if ((at - first).LengthSqr() < 4f) continue;
                    FwcTake(s); sFwcFrom = first; sFwcTo = at;
                    return;
                }
            }
            throw new McpException("no ordinary NPC at home with two furnished places");
        }

        static Sim FwcToddler()
        {
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                if (d == null || !d.Toddler || !d.IsHuman || d.LotHome == null || d.LotHome.IsHouseboatLot()) continue;
                Sim s = d.CreatedSim ?? d.Instantiate(d.LotHome);
                if (s == null || s.HasBeenDestroyed || s.RoutingComponent == null || s.Parent != null) continue;
                if (s.IsOutside || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.LotCurrent.IsRoomPublic(s.RoomId))
                {
                    foreach (Sims3.Gameplay.Objects.Beds.Bed b in d.LotHome.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>())
                        if (!b.IsOutside && !d.LotHome.IsRoomPublic(b.RoomId)) { sFwcAt = s.Position; sFwcMoved = true; s.SetPosition(b.PositionOnFloor + b.ForwardVector * 1.5f); break; }
                    if (s.IsOutside) continue;
                }
                return s;
            }
            if (sFwcKid == null)  // the town has none: one is lent to an NPC family for the test
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h.IsSpecialHousehold || h == Household.ActiveHousehold || h.LotHome == null || h.LotHome.IsHouseboatLot() || h.AllSimDescriptions.Count > 7) continue;
                    bool bed = false;
                    foreach (Sims3.Gameplay.Objects.Beds.Bed b in h.LotHome.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>()) if (!b.IsOutside && !h.LotHome.IsRoomPublic(b.RoomId)) bed = true;
                    if (!bed) continue;
                    sFwcKid = Genetics.MakeSim(CASAgeGenderFlags.Toddler);
                    sFwcKid.FirstName = "Snow"; sFwcKid.LastName = "Test";
                    h.Add(sFwcKid);
                    return FwcToddler();
                }
            throw new McpException("no toddler in this town with a home, and no NPC family with a bed to lend one to; lent " + (sFwcKid != null));
        }

        static void FwcForget(Sim s)  // the arm before counts as another day, and his clothes were not the player's choice
        {
            foreach (string n in new string[] { "sWcoAsked", "sWcoOther" })
            {
                FieldInfo f = FindType("Ts3Fixes.Fixes").GetField(n, kFwcAll);
                ((System.Collections.IDictionary)f.GetValue(null)).Remove(s.SimDescription.SimDescriptionId);
            }
            ((Dictionary<ulong, DateAndTime>)FindType("Ts3Fixes.Fixes").GetField("sWcoOther", kFwcAll).GetValue(null))[s.SimDescription.SimDescriptionId] = SimClock.CurrentTime();
        }

        static uint FwcSpecial(SimDescription d, OutfitCategories like, string name)
        {
            SimOutfit o = d.GetOutfit(like, 0) ?? d.GetOutfit(OutfitCategories.Everyday, 0);
            uint key = ResourceUtils.HashString32(name);
            if (!d.HasSpecialOutfit(key)) { d.AddSpecialOutfit(new SimOutfit(o.Key), key); sFwcAdded.Add(key); }
            return key;
        }

        static void FwcCold() { sFwcWas = Sim.kTemperatureToSwitchToOuterwear; sFwcColdOn = true; Sim.kTemperatureToSwitchToOuterwear = 1000f; }  // any weather is cold enough, only for the test

        static void FwcRole(Sim s)
        {
            Sims3.Gameplay.Roles.Role r = (Sims3.Gameplay.Roles.Role)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Sims3.Gameplay.Roles.RoleTourist));
            FwcSet(r, typeof(Sims3.Gameplay.Roles.Role), "mType", Sims3.Gameplay.Roles.Role.RoleType.Tourist);
            FwcSet(r, typeof(Sims3.Gameplay.Roles.Role), "mIsActive", true);
            FwcSet(r, typeof(Sims3.Gameplay.Roles.Role), "mSim", s.SimDescription);
            s.SimDescription.AssignedRole = r;
        }

        static object FwcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwcUndo(); sFwcSet = true; FwcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwcSet; FwcUndo(); return r; }
            if (!sFwcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 99014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwcBase = (int[])c.Clone(); FwcTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwcWould[part];
            int would = c[ws] - sFwcBase[ws], fixd = c[ws + 1] - sFwcBase[ws + 1], err = c[ws + 2] - sFwcBase[ws + 2];
            bool bug;
            string detail = FwcRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwcSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwcSwitch[part];
            switch (sw)
            {
                case "coatinside":
                {
                    FwcRoom();
                    sFwcSim.InteractionQueue.CancelAllInteractions();
                    sFwcAt = sFwcSim.Position; sFwcMoved = true;
                    sFwcSim.SetPosition(sFwcFrom);
                    FwcForget(sFwcSim);
                    break;
                }
                case "coatback":
                {
                    FwcTake(FwcPick());
                    SimDescription d = sFwcSim.SimDescription;
                    if (d.GetOutfitCount(OutfitCategories.Special) == 0) FwcSpecial(d, OutfitCategories.Sleepwear, "ts3agentCoatFirst");
                    sFwcKey = FwcSpecial(d, OutfitCategories.Formalwear, "ts3agentCoatSecond");
                    FwcCold();
                    break;
                }
                case "costumecoat":
                {
                    FwcTake(FwcPick());
                    sFwcKey = FwcSpecial(sFwcSim.SimDescription, OutfitCategories.Formalwear, Sims3.Gameplay.Situations.TrickOrTreatSituation.kTrickOrTreatOutfitName);
                    FwcCold();
                    sFwcHoliday = typeof(Sims3.Gameplay.Situations.TrickOrTreatSituation).GetField("kTrickOrTreatUseHolidayCheck", kFwcAll);
                    sFwcHolidayWas = sFwcHoliday.GetValue(null);
                    sFwcHoliday.SetValue(null, false);  // EA's own test switch: trick or treat all year
                    break;
                }
                case "toddlercoat":
                {
                    FwcTake(FwcToddler());
                    FwcForget(sFwcSim);
                    break;
                }
                case "touristcoat":
                {
                    // Somebody who gets a coat from EA without the role (no occult, moodlet, costume or show forbids it): then only the role is in the way.
                    FwcCold();
                    List<Sim> not = new List<Sim>();
                    OutfitCategories coat;
                    Sim s;
                    while (true)
                    {
                        try { s = FwcPick(not.ToArray()); }
                        catch (McpException)
                        {
                            Sim n = not.Count > 0 ? not[not.Count - 1] : null;
                            FwcUndo();
                            throw new McpException("touristcoat_force: EA gives none of " + not.Count + " idle NPCs a coat, Seasons on " + Sims3.Gameplay.Seasons.SeasonsManager.Enabled + (n == null ? "" : ", the last wears " + n.CurrentOutfitCategory + ", occult forbids " + n.OccultManager.DisallowClothesChange() + ", moodlet forbids " + n.BuffManager.DisallowClothesChange()));
                        }
                        if (s.GetOutfitForClothingChange(Sim.ClothesChangeReason.GoingOutside, out coat) && coat == OutfitCategories.Outerwear) break;
                        not.Add(s);
                    }
                    FwcTake(s);
                    FwcRole(sFwcSim);
                    if (s.BuffManager.DisallowClothesChange()) throw new McpException("touristcoat_force: a mod lets no Sim on duty change clothes (WorkUniforms does): take it out for this test");
                    break;
                }
            }
        }

        static void FwcTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwcSwitch[part];
            switch (sw)
            {
                case "coatinside":
                {
                    if (sFwcSim.IsOutside) throw new McpException("coatinside_force: he does not stand inside; run setup again");
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.Force, OutfitCategories.Outerwear);
                    if (sFwcSim.CurrentOutfitCategory != OutfitCategories.Outerwear) throw new McpException("coatinside_force: he has no coat");
                    InteractionInstance ii = Terrain.GoHere.GetSingleton(sFwcSim, sFwcTo).CreateInstance(Terrain.Singleton, sFwcSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((Terrain.GoHere)ii).SetDestination(sFwcTo, false);
                    SetClickHit(ii, sFwcTo);
                    sFwcSim.InteractionQueue.Add(ii);
                    break;
                }
                case "coatback":
                {
                    SimDescription d = sFwcSim.SimDescription;
                    sFwcSim.SwitchToOutfitWithoutSpin(OutfitCategories.Special, d.GetSpecialOutfitIndexFromKey(sFwcKey));
                    if (!sFwcSim.IsWearingSpecialOutfit(sFwcKey)) throw new McpException("coatback_force: he does not wear the second special outfit");
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GoingOutside);
                    if (sFwcSim.CurrentOutfitCategory != OutfitCategories.Outerwear) throw new McpException("coatback_force: the coat did not go on");
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.RemovingOuterwear);
                    break;
                }
                case "costumecoat":
                {
                    sFwcSim.SwitchToOutfitWithoutSpin(OutfitCategories.Special, sFwcSim.SimDescription.GetSpecialOutfitIndexFromKey(sFwcKey));
                    if (!sFwcSim.IsWearingSpecialOutfit(sFwcKey)) throw new McpException("costumecoat_force: he does not wear the costume");
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.TemperatureTooCold);
                    break;
                }
                case "toddlercoat":
                {
                    if (sFwcSim.HasBeenDestroyed || sFwcSim.RoutingComponent == null)  // EA took the toddler out of the world since setup
                    {
                        sFwcMoved = false;
                        FwcTake(FwcToddler());
                        FwcForget(sFwcSim);
                    }
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.Force, OutfitCategories.Outerwear);
                    if (sFwcSim.CurrentOutfitCategory != OutfitCategories.Outerwear) throw new McpException("toddlercoat_force: the toddler has no snowsuit");
                    if (sFwcSim.RoutingComponent == null) throw new McpException("toddlercoat_force: the toddler " + sFwcSim.FullName + " cannot walk, destroyed " + sFwcSim.HasBeenDestroyed + ", in the world " + sFwcSim.InWorld);
                    sFwcSim.RoutingComponent.UpdateDynamicFootprint(sFwcSim, true);  // what EA's DoRoute does at the end of every walk
                    break;
                }
                case "touristcoat":
                {
                    sFwcSim.SwitchToOutfitWithoutSpin(Sim.ClothesChangeReason.GoingOutside);
                    break;
                }
            }
        }

        static string FwcRead(int part, out bool bug)
        {
            string sw = kFwcSwitch[part];
            OutfitCategories now = sFwcSim.CurrentOutfitCategory;
            if (sw == "coatinside") { bug = now == OutfitCategories.Outerwear; return "a Sim in a coat walked from one room to another: he wears " + now + ", inside " + !sFwcSim.IsOutside; }
            if (sw == "coatback") { bug = !sFwcSim.IsWearingSpecialOutfit(sFwcKey); return "coat on over the second special outfit and off again: he wears " + now + " " + sFwcSim.CurrentOutfitIndex + ", the right one " + !bug; }
            if (sw == "costumecoat") { bug = !sFwcSim.IsWearingSpecialOutfit(sFwcKey); return "a Sim in a trick-or-treat costume got cold: he wears " + now + ", costume " + !bug; }
            if (sw == "toddlercoat") { bug = now == OutfitCategories.Outerwear; return "a toddler in a snowsuit ends a walk inside: he wears " + now + ", inside " + !sFwcSim.IsOutside; }
            bug = now != OutfitCategories.Outerwear;
            return "a tourist on duty goes out into the cold: he wears " + now;
        }

        static void FwcUndo()
        {
            if (sFwcColdOn) { Sim.kTemperatureToSwitchToOuterwear = sFwcWas; sFwcColdOn = false; }
            if (sFwcHoliday != null) { sFwcHoliday.SetValue(null, sFwcHolidayWas); sFwcHoliday = null; }
            if (sFwcSim != null && !sFwcSim.HasBeenDestroyed)
            {
                if (sFwcSim.SimDescription.AssignedRole is Sims3.Gameplay.Roles.RoleTourist && sFwcSim.SimDescription.AssignedRole.SimInRole == sFwcSim && sFwcSim.SimDescription.AssignedRole.RoleGivingObject == null) sFwcSim.SimDescription.AssignedRole = null;
                if (sFwcMoved) sFwcSim.InteractionQueue.CancelAllInteractions();
                if (sFwcDressed) sFwcSim.SwitchToOutfitWithoutSpin(sFwcCat, sFwcIndex);
                foreach (uint k in sFwcAdded) sFwcSim.SimDescription.RemoveSpecialOutfit(k);
                if (sFwcMoved) sFwcSim.SetPosition(sFwcAt);
            }
            if (sFwcKid != null)
            {
                if (sFwcKid.CreatedSim != null) sFwcKid.CreatedSim.Destroy();
                if (sFwcKid.Household != null) sFwcKid.Household.Remove(sFwcKid);
                sFwcKid.Dispose(); sFwcKid = null;
            }
            sFwcAdded.Clear();
            sFwcMoved = sFwcDressed = false; sFwcSim = null;
            sFwcSet = false; sFwcBase = null;
        }
    }
}
