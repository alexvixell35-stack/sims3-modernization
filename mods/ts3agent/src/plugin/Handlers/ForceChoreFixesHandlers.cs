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
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/9603 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // On the home lot, with grown Sims of the household (NPCs when there are too few); undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForceChoreFixes()
        {
            Dispatcher.Register("freshforall_force", delegate (Args a) { return FhxRun(a, 0); });
            Dispatcher.Register("binwait_force", delegate (Args a) { return FhxRun(a, 1); });
            Dispatcher.Register("secondtrip_force", delegate (Args a) { return FhxRun(a, 2); });
            Dispatcher.Register("laundryskip_force", delegate (Args a) { return FhxRun(a, 3); });
            Dispatcher.Register("toyskip_force", delegate (Args a) { return FhxRun(a, 4); });
            Dispatcher.Register("billaway_force", delegate (Args a) { return FhxRun(a, 5); });
        }

        static readonly string[] kFhxSwitch = { "freshforall", "binwait", "secondtrip", "laundryskip", "toyskip", "billaway" };
        static readonly int[] kFhxWould = { 83150, 83153, 83156, 83159, 83162, 83165 };
        const BindingFlags kFhxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhxBase;
        static bool sFhxSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhxPick(params Sim[] not)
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
        static T FhxObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhxMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhxMade = new List<GameObject>();
        delegate void FhxVoidFn();
        static object FhxGet(object o, Type t, string f) { return t.GetField(f, kFhxAll).GetValue(o); }
        static void FhxSet(object o, Type t, string f, object v) { t.GetField(f, kFhxAll).SetValue(o, v); }
        static Delegate FhxFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhxAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhxMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhxAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        // A baby of the player's household, awake, next to this place; undo takes it away.
        static readonly List<Sim> sFhxKids = new List<Sim>();
        static Sim FhxKid(CASAgeGenderFlags age, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("the game made no " + age);
            d.FirstName = "Test"; d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("the " + age + " did not appear"); }
            sFhxKids.Add(s);
            Vector3 at = near, to = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) { s.SetPosition(at); s.SetForward(to); }
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Hygiene, CommodityKind.Social, CommodityKind.Energy, CommodityKind.Fun, CommodityKind.Bladder }) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            return s;
        }

        static void FhxKidsAway()
        {
            foreach (Sim s in sFhxKids)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFhxKids.Clear();
        }

        // The washing is for those who live on the lot (EA's LaundryManager.IsAllowedToDoLaundryOnResidentialLot): a grown Sim of the
        // household made for the test, not neat; undo takes him away.
        static Sim FhxWasher(Vector3 near)
        {
            Sim s = FhxKid(CASAgeGenderFlags.Adult, near);
            s.TraitManager.RemoveElement(Sims3.Gameplay.ActorSystems.TraitNames.Neat);
            s.Autonomy.IncrementAutonomyDisabled(); sFhxHeld.Add(s);
            return s;
        }

        // Clothes that lie on the lot already wait on another lot until undo.
        static readonly Dictionary<GameObject, Vector3[]> sFhxAside = new Dictionary<GameObject, Vector3[]>();
        static void FhxNote(GameObject o) { if (!sFhxAside.ContainsKey(o)) sFhxAside[o] = new Vector3[] { o.Position, o.ForwardVector }; }

        // In the open until undo: EA takes no order for a thing in a room of the house that is still hidden (Common_InFoggedRoom).
        static void FhxInTheOpen(GameObject o) { FhxNote(o); TstgPlace(o, Household.ActiveHousehold.LotHome); }
        static void FhxPutAside(Lot lot)
        {
            ClothingPileDry[] piles = lot.GetObjects<ClothingPileDry>();
            if (piles.Length == 0) return;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
            {
                if (l == lot || !l.IsCommunityLot) continue;
                foreach (ClothingPileDry p in piles)
                    if (p.InWorld && p.Parent == null && !sFhxAside.ContainsKey(p)) { FhxNote(p); FhxTo(p, l.EntryPoint()); }
                return;
            }
            throw new McpException("setup: no community lot for the clothes that lie here");
        }

        // An order, with EA's own answer when it is refused.
        static void FhxOrder(Sim s, InteractionInstance i)
        {
            if (s.HasBeenDestroyed || s.InteractionQueue == null) throw new McpException("setup: the test Sim is gone");
            if (s.InteractionQueue.Add(i)) return;
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            string why = i.InteractionDefinition.Test(ref p, ref tip).ToString();
            throw new McpException("setup: the order was refused (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; lives on this lot " + (s.LotHome == i.Target.LotCurrent) + ")");
        }

        // Grown Sims for a test on the player's home lot: NPCs from town (npc), else members of the household. Their own choices are
        // off until undo, unless auto is given.
        static readonly List<Sim> sFhxHeld = new List<Sim>();
        static Sim FhxGrown(Vector3 near, bool auto)
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
            {
                if (s.HasBeenDestroyed || !s.InWorld || !s.SimDescription.YoungAdultOrAbove || !s.IsHuman || s.SimDescription.IsPregnant || s.SimDescription.IsRobot || Array.IndexOf(sFhxSims, s) >= 0) continue;
                s.InteractionQueue.CancelAllInteractions();
                FhxTo(s, near);
                if (!auto) { s.Autonomy.IncrementAutonomyDisabled(); sFhxHeld.Add(s); }
                return s;
            }
            Sim n = FhxPick(sFhxSims);
            FhxTo(n, near);
            if (!auto) { n.Autonomy.IncrementAutonomyDisabled(); sFhxHeld.Add(n); }
            return n;
        }

        static void FhxTo(GameObject s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("no room there for " + s.GetType().Name);
            s.SetPosition(at); s.SetForward(to);
        }

        static void FhxLetGo()
        {
            foreach (Sim s in sFhxHeld) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            sFhxHeld.Clear();
        }

        // An object of this class on the player's home lot (the repro's buy_object step buys one).
        static T FhxHome<T>() where T : class, IGameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>(Household.ActiveHousehold.LotHome)) if (t.InWorld && !t.InUse) return t;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }
        static readonly Sim[] sFhxSims = new Sim[2];
        static GameObject sFhxObj, sFhxCan, sFhxWasher;
        static object sFhxOld;
        static int sFhxNear;
        static Vector3 sFhxAt;
        static AlarmHandle sFhxAlarm = AlarmHandle.kInvalidHandle;
        static bool sFhxBug;
        static bool sFhxEnd;  // op setup, case "end": nothing can be fetched (laundryskip), or no hamper takes the clothes (secondtrip)
        static readonly Dictionary<Hamper, int> sFhxFull = new Dictionary<Hamper, int>();
        static readonly FieldInfo sFhxLoad = typeof(Hamper).GetField("mCount", kFhxAll);
        static string sFhxWhat;
        delegate void FhxToyFn(PetToy toy);
        delegate bool FhxPayFn(Sims3.Gameplay.Core.Mailbox box, bool fromInventory);

        // The moodlet off both Sims, and with it EA's note that it has worn off: with that note the switch freshclothingresume gives none until
        // the next wash (EA's OnDryerCycleFinished clears all notes).
        static void FhxUnfresh()
        {
            PairedListDictionary<ulong, float> notes = (PairedListDictionary<ulong, float>)FhxGet(Household.ActiveHousehold.LotHome.LaundryManager, typeof(LaundryManager), "mFreshClothingTimeouts");
            foreach (Sim s in sFhxSims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.BuffManager.RemoveElement(BuffNames.FreshClothing); s.BuffManager.RemoveElement(BuffNames.VeryFreshClothing);
                notes.Remove(s.SimDescription.SimDescriptionId);
            }
        }

        // The lot's own outdoor can (EA puts one on every home lot, it is not in the catalogue), else a new one of EA's kind.
        static TrashcanOutside FhxCan(Lot home)
        {
            foreach (TrashcanOutside t in Sims3.Gameplay.Queries.GetObjects<TrashcanOutside>(home)) if (t.InWorld && !t.InUse && !t.IsTippedOver) return t;
            TrashcanOutside n = FhxObj<TrashcanOutside>("TrashcanOutdoor", "trashcanOutdoorFuture");
            if (!sFhxMade.Contains(n)) throw new McpException("binwait_force: no outdoor can could be made");
            TstgPlace(n, home);
            n.AddToWorld();
            return n;
        }

        // The other Sim leaves the outdoor can when the one with the bag has stood still next to it for four minutes (picking the bag up takes less).
        static void FhxBinTick()
        {
            Sim s = sFhxSims[0];
            if (s == null || s.HasBeenDestroyed || sFhxCan == null) return;
            bool waits = s.GetObjectInRightHand() is TrashPile && (s.Position - sFhxCan.Position).Length() < 4f && (s.Position - sFhxAt).Length() < 0.05f;
            sFhxAt = s.Position;
            sFhxNear = waits ? sFhxNear + 1 : 0;
            if (sFhxNear == 4) sFhxCan.RemoveFromUseList(sFhxSims[1]);
        }

        static object FhxRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhxSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhxUndo(); sFhxSet = true; sFhxEnd = a.Str("case", "") == "end"; FhxSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhxSet; FhxUndo(); return r; }
            if (!sFhxSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 83167) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhxBase = (int[])c.Clone(); FhxTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhxBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhxWould[part];
            int would = c[ws] - sFhxBase[ws], fixd = c[ws + 1] - sFhxBase[ws + 1], err = c[ws + 2] - sFhxBase[ws + 2];
            bool bug;
            string detail = FhxRead(part, out bug);
            bool? on = ModOn(sw);
            if (sFhxEnd)
            {
                // The order has to come to its end: no load made of nothing, and the second pile fetched once at most.
                // laundryskip gives no order: there EA's loop is asked, not the Sim's queue, where anything may stand by now.
                bool over = part == 2 ? sFhxSims[0].InteractionQueue.Count == 0 : bug;
                bool ok = over && err == 0 && (part == 2 ? fixd == 1 : fixd == 0);
                r["line"] = sw + " end (switch " + (on == true ? "on" : "off") + "): " + (part == 2 ? "orders over " : "EA's loop over ") + over + (part == 2 ? "" : "; " + detail) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + (ok ? "ENDS" : "RUNSON");
                r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
                return r;
            }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhxSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhxSwitch[part];
            switch (sw)
            {
                case "freshforall":
                {
                    LaundryManager m = Household.ActiveHousehold.LotHome.LaundryManager;
                    if (m == null) throw new McpException("freshforall_force: the home lot has no laundry manager");
                    sFhxSims[0] = FhxGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                    sFhxSims[1] = FhxGrown(Household.ActiveHousehold.LotHome.EntryPoint(), false);
                    if (sFhxSims[0].LotHome != sFhxSims[1].LotHome) throw new McpException("freshforall_force: the household has only one grown Sim");
                    sFhxOld = FhxGet(m, typeof(LaundryManager), "mMoodMultiplier");
                    FhxSet(m, typeof(LaundryManager), "mMoodMultiplier", 1.3f);  // EA's value for a delicate wash
                    FhxSet(m, typeof(LaundryManager), "mIsMoodMultiplierApplied", false);
                    FhxUnfresh();
                    FhxSet(m, typeof(LaundryManager), "mIsMoodMultiplierApplied", false);
                    break;
                }
                case "binwait":
                {
                    // SIMULATED: the full bag lies next to the outdoor can already, so nothing depends on the way from an indoor bin
                    Lot home = Household.ActiveHousehold.LotHome;
                    sFhxCan = FhxCan(home);
                    TrashPile bag = FhxObj<TrashPile>("TrashPileIndoor");
                    if (!sFhxMade.Contains(bag)) throw new McpException("binwait_force: no bag could be made");
                    sFhxObj = bag;
                    bag.SwitchToBag();
                    bag.TrashUnits = 1;
                    if (!TstgTry(bag, sFhxCan.Position, home, 5f)) throw new McpException("binwait_force: no free place for the bag next to the can");
                    bag.AddToWorld();
                    sFhxSims[1] = FhxGrown(home.EntryPoint(), false);
                    sFhxSims[0] = FhxGrown(bag.Position, false);
                    break;
                }
                case "secondtrip":
                {
                    Hamper h = FhxHome<Hamper>();
                    FhxInTheOpen(h);
                    FhxPutAside(h.LotCurrent);
                    sFhxSims[0] = FhxWasher(h.Position);  // a neat Sim would keep the clothes in the inventory
                    if (sFhxEnd)
                    {
                        foreach (WashingMachine w in h.LotCurrent.GetObjects<WashingMachine>()) if (w.IsUsable) throw new McpException("secondtrip_force: case end needs a lot without a free washer");
                        foreach (Hamper o in Sims3.Gameplay.Queries.GetObjects<Hamper>()) { sFhxFull[o] = (int)sFhxLoad.GetValue(o); sFhxLoad.SetValue(o, 16); }  // EA's kCapacity
                    }
                    for (int n = 0; n < 2; n++)
                    {
                        ClothingPileDry p = GlobalFunctions.CreateObjectOutOfWorld("clothingPileDry") as ClothingPileDry;
                        if (p == null) throw new McpException("secondtrip_force: no clothes (Ambitions is not installed)");
                        sFhxMade.Add(p);
                        FhxTo(p, h.Position); p.AddToWorld();
                        FhxSet(p, typeof(ClothingPileDry), "mCount", n == 0 ? 5 : 4);  // together more than the six that fit into the hands
                        if (n == 0) sFhxObj = p; else sFhxCan = p;
                    }
                    break;
                }
                case "laundryskip":
                {
                    WashingMachine w = null;
                    foreach (WashingMachine o in Household.ActiveHousehold.LotHome.GetObjects<WashingMachine>()) if (o.InWorld && !o.InUse && o.IsUsable) { w = o; break; }
                    if (w == null) throw new McpException("setup: no free washer without a load on the home lot");
                    FhxInTheOpen(w);
                    FhxPutAside(w.LotCurrent);
                    sFhxSims[0] = FhxWasher(Household.ActiveHousehold.LotHome.EntryPoint());
                    // EA's search also takes hampers with clothes, and only the piles of this test shall be found.
                    foreach (Hamper o in w.LotCurrent.GetObjects<Hamper>()) if (o.HasClothingPiles()) { sFhxFull[o] = (int)sFhxLoad.GetValue(o); sFhxLoad.SetValue(o, 0); }
                    for (int n = 0; n < (sFhxEnd ? 1 : 2); n++)
                    {
                        ClothingPileDry p = GlobalFunctions.CreateObjectOutOfWorld("clothingPileDry") as ClothingPileDry;
                        if (p == null) throw new McpException("laundryskip_force: no clothes");
                        sFhxMade.Add(p);
                        p.AddToWorld(); TstgPlace(p, w.LotCurrent);
                        if (n == 0) sFhxObj = p; else sFhxCan = p;
                    }
                    sFhxWasher = w;
                    break;
                }
                case "toyskip":
                {
                    sFhxObj = FhxHome<PetToyCrate>();
                    sFhxSims[0] = FhxGrown(sFhxObj.Position, false);
                    sFhxSims[1] = FhxPick(sFhxSims[0]);
                    sFhxCan = GlobalFunctions.CreateObjectOutOfWorld("petToyBallYarn", ProductVersion.EP5) as GameObject;
                    if (!(sFhxCan is PetToy)) throw new McpException("toyskip_force: no pet toy (Pets is not installed)");
                    sFhxMade.Add(sFhxCan);
                    sFhxCan.AddToUseList(sFhxSims[1]);  // cannot be picked up now
                    break;
                }
                case "billaway":
                {
                    Sims3.Gameplay.Core.Mailbox box = Sims3.Gameplay.Core.Mailbox.GetMailboxOnHomeLot(Household.ActiveHousehold.Sims[0]);
                    if (box == null) throw new McpException("billaway_force: no mailbox");
                    sFhxCan = box;
                    sFhxSims[0] = FhxGrown(box.Position, false);
                    sFhxSims[1] = FhxPick(sFhxSims[0]);
                    sFhxObj = GlobalFunctions.CreateObjectOutOfWorld("Bill") as GameObject;
                    if (!(sFhxObj is Bill)) throw new McpException("billaway_force: no bill");
                    sFhxMade.Add(sFhxObj);
                    ((Bill)sFhxObj).Amount = 1;
                    ((Bill)sFhxObj).OriginatingHousehold = Household.ActiveHousehold;
                    break;
                }
            }
        }

        delegate bool FhxRunFn();
        delegate void FhxDo(List<InteractionInstance> list);

        // SIMULATED: this order stands on the Sim's empty list as the one at work, only while "what" runs. Nothing is walked, the queue never
        // gets to work, and the list is empty again before this step ends.
        static void FhxAtWork(Sim s, InteractionInstance i, FhxDo what)
        {
            InteractionQueue q = s.InteractionQueue;
            List<InteractionInstance> list = (List<InteractionInstance>)FhxGet(q, typeof(InteractionQueue), "mInteractionList");
            if (list.Count != 0) throw new McpException("setup: the test Sim is busy with " + list[0].GetType().Name);
            object locked = FhxGet(q, typeof(InteractionQueue), "mIsHeadInteractionLocked"), active = FhxGet(q, typeof(InteractionQueue), "mIsHeadInteractionActive");
            try
            {
                s.ClearExitReasons();
                list.Add(i);
                FhxSet(q, typeof(InteractionQueue), "mIsHeadInteractionLocked", true);
                FhxSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                i.ConfigureInteraction();  // EA's stages: this room, this lot
                what(list);
            }
            finally
            {
                list.Clear();
                FhxSet(q, typeof(InteractionQueue), "mIsHeadInteractionLocked", locked);
                FhxSet(q, typeof(InteractionQueue), "mIsHeadInteractionActive", active);
                s.PlayRouteFailFrequency = Sim.RouteFailFrequency.AlwaysPlayRouteFail;
                s.ClearExitReasons();
            }
        }

        // secondtrip: the first pile is in the Sim's hand already, so EA's "Clean Up" has no way to go; its Run is called and the orders it left are read.
        static void FhxCarried()
        {
            Sim s = sFhxSims[0];
            Type clean = typeof(ClothingPileDry).GetNestedType("CleanUp", kFhxAll);
            InteractionInstance i = FhxMake(clean, sFhxObj, s);
            sFhxObj.ParentToSlot(s, Sim.ContainmentSlots.RightHand);
            if (sFhxObj.Parent != s || sFhxObj.LotCurrent != sFhxCan.LotCurrent) throw new McpException("setup: the first pile is not in the Sim's hand on this lot");
            FhxAtWork(s, i, delegate (List<InteractionInstance> list)
            {
                bool r = ((FhxRunFn)FhxFn(typeof(FhxRunFn), i, clean, "Run"))(), away = false, next = false;
                foreach (InteractionInstance o in list)
                {
                    if (o is Hamper.DropClothes || o is WashingMachine.DoLaundry) away = true;
                    if (o != i && o.GetType() == clean && o.Target == sFhxCan) next = true;
                }
                if (!r || !away || !sFhxCan.InWorld || sFhxCan.Parent != null) throw new McpException("control: EA's order did not end as usual (result " + r + ", an order to put the clothes away " + away + ", second pile on the floor " + (sFhxCan.InWorld && sFhxCan.Parent == null) + ")");
                sFhxBug = !next;
            });
            sFhxWhat = "SIMULATED, EA's order run directly with the first pile in the hand: the second pile is left on the floor " + sFhxBug;
        }

        // laundryskip: nothing is walked or picked up. EA's order stands as the one at work, with a stage of our own that says whether anything is left
        // to fetch, the reason of a failed walk is set, and our hook's part after EA's PickUp or RouteToHamper is called with "false", EA's answer to
        // such a walk. EA's loop (WashingMachine.DoLaundry.Run) goes on only while the Sim has no reason to stop: that is what is read.
        static void FhxFirstPile()
        {
            Sim s = sFhxSims[0];
            InteractionInstance i = FhxMake(typeof(WashingMachine.DoLaundry), sFhxWasher, s);
            MethodInfo ours = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                if (t != null) ours = t.GetMethod("HfxFirst", kFhxAll);
            }
            if (ours == null) throw new McpException("setup: ts3fixes has no HfxFirst");
            FhxAtWork(s, i, delegate (List<InteractionInstance> list)
            {
                if (s.IsHoldingAnything()) throw new McpException("setup: the Sim holds something");
                if (s.CurrentInteraction != i) throw new McpException("setup: EA's order is not the one at work");
                float complete = sFhxEnd ? 1f : 0f;
                Stage left = new SimpleStage("test", 10f, delegate { return complete; }, false, true, false);
                i.Stages = new List<Stage>(new Stage[] { left });  // EA's ActiveStage takes only a stage of this list and says nothing about any other
                i.ActiveStage = left;
                if (i.ActiveStage != left || left.IsComplete(i) != sFhxEnd) throw new McpException("setup: EA's order did not take the test's stage");
                s.AddExitReason(ExitReason.RouteFailed);
                if (!s.HasExitReason(ExitReason.RouteFailed)) throw new McpException("setup: the Sim did not take the reason of a failed walk");
                ours.Invoke(null, new object[] { s, false });
                sFhxBug = s.HasExitReason();
            });
            sFhxWhat = "SIMULATED, failed walk to the first pile, " + (sFhxEnd ? "nothing" : "another pile") + " left to fetch: the reason stays and ends EA's search " + sFhxBug;
        }

        static void FhxTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhxSwitch[part];
            switch (sw)
            {
                case "freshforall":
                {
                    int[] mood = new int[2];
                    for (int n = 0; n < 2; n++)
                    {
                        LaundryManager.AddLaundryBuff(sFhxSims[n]);
                        BuffInstance b = sFhxSims[n].BuffManager.GetElement(BuffNames.FreshClothing) ?? sFhxSims[n].BuffManager.GetElement(BuffNames.VeryFreshClothing);
                        mood[n] = b == null ? -1 : b.mEffectValue;
                    }
                    sFhxBug = mood[0] != mood[1];
                    sFhxWhat = "the second family member gets less mood from the same wash " + sFhxBug;
                    r["first"] = mood[0]; r["second"] = mood[1];
                    break;
                }
                case "binwait":
                {
                    sFhxCan.AddToUseList(sFhxSims[1]);  // somebody is at the outdoor can
                    sFhxNear = 0;
                    sFhxAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, FhxBinTick, 1f, TimeUnit.Minutes, "Ts3Agent.binwait", AlarmType.NeverPersisted, null);
                    FhxOrder(sFhxSims[0], FhxMake(typeof(TrashPile.DisposeOutside), sFhxObj, sFhxSims[0]));
                    break;
                }
                case "secondtrip":
                {
                    if (!sFhxEnd) { FhxCarried(); break; }
                    FhxOrder(sFhxSims[0], FhxMake(typeof(ClothingPileDry).GetNestedType("CleanUp", kFhxAll), sFhxObj, sFhxSims[0]));
                    break;
                }
                case "laundryskip":
                {
                    int lie = sFhxWasher.LotCurrent.GetObjects<ClothingPileDry>().Length;
                    if (sFhxEnd && lie != 1) throw new McpException("setup: case end needs one pile on the lot, there are " + lie);
                    FhxFirstPile();
                    break;
                }
                case "toyskip":
                {
                    Sim s = sFhxSims[0];
                    InteractionInstance i = PetToyCrate.PutAwayToys.Singleton.CreateInstance(sFhxObj, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    s.ClearExitReasons();
                    ((FhxToyFn)FhxFn(typeof(FhxToyFn), i, typeof(PetToyCrate.PutAwayToys), "PutOneToyAway"))((PetToy)sFhxCan);
                    sFhxBug = s.HasExitReason(ExitReason.Finished);
                    sFhxWhat = "one toy that cannot be picked up ends the whole round " + sFhxBug;
                    s.ClearExitReasons();
                    break;
                }
                case "billaway":
                {
                    Sim s = sFhxSims[0];
                    sFhxCan.AddToUseList(sFhxSims[1]);  // somebody else is at the mailbox
                    CarrySystem.EnterWhileHolding(s, (ICarryable)sFhxObj);
                    Type pay = typeof(Bill).GetNestedType("PayBill", kFhxAll);
                    InteractionInstance i = FhxMake(pay, sFhxObj, s);
                    FhxPayFn f = (FhxPayFn)FhxFn(typeof(FhxPayFn), i, pay, "AnimatePayBillAndUpdateFamilyFunds");
                    s.ClearExitReasons();
                    sFhxWhat = "the payment has not ended";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        f((Sims3.Gameplay.Core.Mailbox)sFhxCan, false);
                        sFhxBug = sFhxObj.Parent == s;
                        sFhxWhat = "the bill stays in the hand at a busy mailbox " + sFhxBug;
                    }));
                    break;
                }
            }
        }

        static string FhxRead(int part, out bool bug)
        {
            switch (kFhxSwitch[part])
            {
                case "binwait":
                    // EA's order still at work counts for neither side
                    bool lies = !sFhxObj.HasBeenDestroyed && sFhxObj.InWorld && !(sFhxObj.Parent is Sim);
                    if (!lies && !sFhxObj.HasBeenDestroyed && sFhxObj.Parent is Sim) throw new McpException("binwait_force: the Sim still holds the bag");
                    sFhxBug = lies;
                    sFhxWhat = "SIMULATED, a bag that lies near the busy outdoor can: after EA's order it lies on the ground " + sFhxBug;
                    break;
            }
            bug = sFhxBug;
            return sFhxWhat;
        }

        static void FhxUndo()
        {
            AlarmManager.Global.RemoveAlarm(sFhxAlarm);
            sFhxAlarm = AlarmHandle.kInvalidHandle;
            if (sFhxCan != null && !sFhxCan.HasBeenDestroyed && sFhxSims[1] != null) sFhxCan.RemoveFromUseList(sFhxSims[1]);
            if (sFhxOld != null)
            {
                FhxUnfresh();
                FhxSet(Household.ActiveHousehold.LotHome.LaundryManager, typeof(LaundryManager), "mMoodMultiplier", sFhxOld);
            }
            foreach (KeyValuePair<Hamper, int> f in sFhxFull) if (f.Key != null && !f.Key.HasBeenDestroyed) sFhxLoad.SetValue(f.Key, f.Value);
            sFhxFull.Clear();
            foreach (KeyValuePair<GameObject, Vector3[]> p in sFhxAside) if (p.Key != null && !p.Key.HasBeenDestroyed) { p.Key.SetPosition(p.Value[0]); p.Key.SetForward(p.Value[1]); }
            sFhxAside.Clear();
            sFhxEnd = false;
            FhxLetGo();
            FhxKidsAway();
            foreach (GameObject o in sFhxMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFhxMade.Clear();
            sFhxSims[0] = sFhxSims[1] = null; sFhxObj = sFhxCan = sFhxWasher = null; sFhxOld = null; sFhxWhat = null; sFhxBug = false;
            sFhxSet = false; sFhxBase = null;
        }
    }
}
