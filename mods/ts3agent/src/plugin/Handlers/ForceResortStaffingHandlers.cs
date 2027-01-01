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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.UI.Resort;
using Sims3.UI;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9801 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; the lists of the service are put back at once.
    public static partial class Handlers
    {
        static void RegisterForceResortStaffing()
        {
            Dispatcher.Register("resortuniformheir_force", delegate (Args a) { return FzbRun(a, 0); });
            Dispatcher.Register("resortuniformorder_force", delegate (Args a) { return FzbRun(a, 1); });
            Dispatcher.Register("resortfirstclerk_force", delegate (Args a) { return FzbRun(a, 2); });
            Dispatcher.Register("resortcrewleave_force", delegate (Args a) { return FzbRun(a, 3); });
            Dispatcher.Register("resortstandowner_force", delegate (Args a) { return FzbRun(a, 4); });
            Dispatcher.Register("resortstandfood_force", delegate (Args a) { return FzbRun(a, 5); });
        }

        static readonly string[] kFzbSwitch = { "resortuniformheir", "resortuniformorder", "resortfirstclerk", "resortcrewleave", "resortstandowner", "resortstandfood" };
        static readonly int[] kFzbWould = { 85030, 85033, 85036, 85039, 85042, 85045 };
        const BindingFlags kFzbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFzbBase;
        static bool sFzbSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FzbPick(params Sim[] not)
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
        static T FzbObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFzbMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFzbMade = new List<GameObject>();
        delegate void FzbVoidFn();
        static object FzbGet(object o, Type t, string f) { return t.GetField(f, kFzbAll).GetValue(o); }
        static void FzbSet(object o, Type t, string f, object v) { t.GetField(f, kFzbAll).SetValue(o, v); }
        // By the parameters of the delegate: a Definition has a second, inherited Test with other ones, and calling that one ends the game.
        static Delegate FzbFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFzbAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) f = t.GetMethod(m, kFzbAll, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }
        static InteractionInstance FzbMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFzbAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // An open resort with a tower (Isla Paradiso), as if the household of the player owned it: only the entry in its list, no event, no money.
        static Lot FzbResort(bool own)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.ResortManager == null || l.CommercialLotSubType != CommercialLotSubType.kEP10_Resort || l.GetObjects<IResortTower>().Length == 0 || l.ResortManager.Closed) continue;
                if (own && Household.ActiveHousehold.RealEstateManager.FindVenueProperty(l) == null)
                {
                    sFzbDeed = new Sims3.Gameplay.RealEstate.PropertyData.Venue(l, Household.ActiveHousehold.RealEstateManager);
                    FzbDeeds().Add(sFzbDeed);
                }
                return l;
            }
            throw new McpException("no open resort with a tower (Island Paradise world needed)");
        }

        static List<Sims3.Gameplay.RealEstate.PropertyData> FzbDeeds()
        {
            return (List<Sims3.Gameplay.RealEstate.PropertyData>)FzbGet(Household.ActiveHousehold.RealEstateManager, typeof(Sims3.Gameplay.RealEstate.RealEstateManager), "mAllProperties");
        }

        static void FzbGiveBack()
        {
            if (sFzbDeed != null) FzbDeeds().Remove(sFzbDeed);
            sFzbDeed = null;
        }

        static MethodInfo FzbFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFzbAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        static Sims3.Gameplay.RealEstate.PropertyData sFzbDeed;
        static Lot sFzbLot;
        static bool sFzbBug;
        static string sFzbWhat;
        static readonly Sim[] sFzbSims = new Sim[2];
        static ResortFoodStand sFzbStand;
        static object sFzbMenu;
        static Vector3 sFzbHome;
        delegate bool FzbRunFn();
        delegate bool FzbTestFn(Sim a, ResortFoodStand target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        // EA's own reaction to a strange Sim, as EA makes it (not autonomous, level High) or, for the other cases, with what a click in the
        // pie menu (flag and level) or the home button (level only) gives an order. Only the marks matter: it is taken back before it runs.
        static InteractionInstance FzbQueue(Sim s, Sim other, string kind)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(OccultFrankenstein.FrankensteinReaction.Singleton, other), s, new InteractionPriority(kind == "reaction" ? InteractionPriorityLevel.High : InteractionPriorityLevel.UserDirected),
                AutonomySearchType.None, kind == "click" ? InteractionFlags.UserDirected : InteractionFlags.None);
            InteractionInstance i = OccultFrankenstein.FrankensteinReaction.Singleton.CreateInstanceFromParameters(ref p);
            if (!s.InteractionQueue.Add(i) || !s.InteractionQueue.HasInteraction(i)) throw new McpException("EA's queue refused the " + kind);
            if (i.Autonomous || i.GetInteractionParameters().UserDirected != (kind == "click")) throw new McpException("the " + kind + " has the wrong marks");
            return i;
        }

        // The seller's household owns the resort of the stand for the test: only the entry in its list, no event, no money.
        static Sims3.Gameplay.RealEstate.PropertyData sFzbLent;
        static List<Sims3.Gameplay.RealEstate.PropertyData> sFzbLentIn;
        static void FzbLend()
        {
            Lot l = sFzbStand.LotCurrent;
            Sim s = sFzbSims[0];
            if (!l.IsCommunityLotOfType(CommercialLotSubType.kEP10_Resort)) throw new McpException("the food stand is not on a resort");
            if (s.LotCurrent != l) throw new McpException("the seller is not on the lot of the stand");
            Sims3.Gameplay.RealEstate.RealEstateManager m = s.Household.RealEstateManager;
            if (m == null) throw new McpException("the household of the seller has no list of properties");
            if (m.FindProperty(l) != null) return;
            sFzbLentIn = (List<Sims3.Gameplay.RealEstate.PropertyData>)FzbGet(m, typeof(Sims3.Gameplay.RealEstate.RealEstateManager), "mAllProperties");
            sFzbLent = new Sims3.Gameplay.RealEstate.PropertyData.Venue(l, m);
            sFzbLentIn.Add(sFzbLent);
            if (m.FindProperty(l) == null) throw new McpException("the household of the seller does not own the resort");
        }

        static void FzbUnlend()
        {
            if (sFzbLent != null) sFzbLentIn.Remove(sFzbLent);
            sFzbLent = null; sFzbLentIn = null;
        }

        static Type FzbNested(string name)
        {
            Type t = typeof(ResortFoodStand).GetNestedType(name, kFzbAll);
            if (t == null) throw new McpException("not found: ResortFoodStand." + name);
            return t;
        }

        // op marks, kind reaction|click|home|cancel (after op setup), one command: a sale ends "Do it yourself" of the owner while that is in
        // his queue. First the same without it: then it has to come back, or the rest proves nothing. It has to come back behind a
        // reaction, not behind an order, and not when the player has cancelled it.
        static string FzbMarks(string kind)
        {
            if (ModOn("resortstandowner") != true) throw new McpException("marks needs the switch on");
            ExitReason why;
            bool back;
            try
            {
                FzbLend();
                if (!FzbSale("nothing", out why)) throw new McpException("marks: without anything else \"Do it yourself\" does not come back after a sale (taken off for " + why + ")");
                back = FzbSale(kind, out why);
            }
            finally { FzbUnlend(); }
            return "resortstandowner marks (switch on): a sale has taken \"Do it yourself\" off for " + why + "; with nothing else it is queued again True; with a " + kind + " it is queued again " + back + "; verdict: " + (back == (kind == "reaction") ? "FIXED" : "BROKEN");
        }

        static bool FzbSale(string kind, out ExitReason why)
        {
            Sim s = sFzbSims[0], guest = sFzbSims[1];
            Type sale = FzbNested("BuyFoodWithResortFoodStand");
            MethodInfo step = FzbFixes("ZcsGoOn");
            ResortStaffedObjectComponent c = sFzbStand.ResortStaffedObjectComponent;
            FieldInfo working = typeof(ResortStaffedObjectComponent).GetField("mMoonlightingSim", kFzbAll);
            foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) s.InteractionQueue.RemoveInteractionByRef(i);
            List<InteractionInstance> before = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            foreach (InteractionInstance i in before) if (!i.Autonomous) throw new McpException("marks: the seller still has an order: " + i.GetType().Name);
            if (before.Count == 0) s.ClearExitReasons();  // of what ran before the test
            object had = working.GetValue(c);
            try
            {
                working.SetValue(c, s);  // as BeginMoonlightingUse does
                InteractionInstance own = FzbMake(FzbNested("DoItYourself"), sFzbStand, s);
                if (!s.InteractionQueue.Add(own) || !s.InteractionQueue.HasInteraction(own)) throw new McpException("marks: EA's queue refused \"Do it yourself\"");
                // The owner's half as BuyWithRegister.Run makes it. In one command nothing runs yet, so it is added behind; in the game AddNext
                // puts it behind the running "Do it yourself". EA's queue takes that off by the same method.
                InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(sale.GetNestedType("BuyFoodDefinition", kFzbAll), new object[] { sFzbStand });
                InteractionInstance sells = d.CreateInstance(guest, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true);
                if (!sale.IsInstanceOfType(sells) || !s.InteractionQueue.Add(sells) || !s.InteractionQueue.HasInteraction(sells)) throw new McpException("marks: EA's queue refused the sale");
                if (!own.Cancelled || own.CancelledReason != ExitReason.HigherPriorityNext || s.InteractionQueue.HasInteraction(own)) throw new McpException("marks: the sale did not take \"Do it yourself\" off: cancelled " + own.Cancelled + ", reason " + own.CancelledReason);
                if (kind == "cancel") own.CancelledReason = ExitReason.UserCanceled;  // what CancelInteraction writes when the player clicks it away
                else if (kind != "nothing") FzbQueue(s, guest, kind);
                if (!s.InteractionQueue.HasInteraction(sells)) throw new McpException("marks: the sale is no longer in the queue");
                why = own.CancelledReason;
                working.SetValue(c, s);  // the Cleanup of "Do it yourself" has cleared it
                step.Invoke(null, new object[] { own });
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != own && i.InteractionDefinition == own.InteractionDefinition && !i.Cancelled) return true;
                return false;
            }
            finally
            {
                foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList)) if (!before.Contains(i)) s.InteractionQueue.RemoveInteractionByRef(i);
                working.SetValue(c, had);
            }
        }

        // ops sale_setup and sale (after op setup): the real thing. The owner does "Do it yourself", a guest buys with EA's own action, and after
        // the sale the owner has to stand there again. One look a minute, by an alarm.
        static AlarmHandle sFzbSaleAlarm = AlarmHandle.kInvalidHandle;
        static InteractionInstance sFzbOwn;
        static int sFzbSaleStep, sFzbSaleLooks, sFzbSaleIdle;
        static string sFzbSaleEnd;
        static bool sFzbSold;  // his half of the sale has really run: it was his current action, past its start
        static object FzbSaleSetup(Dictionary<string, object> r)
        {
            if (ModOn("resortstandowner") != true) throw new McpException("sale needs the switch on");
            // The owner is one of the played family: EA gives the sale to a worker of the resort only, and the fix lets it through for an owner the player can select.
            Sim mine = null;
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && s.Parent == null && !s.IsSleeping) { mine = s; break; }
            if (mine == null) throw new McpException("sale: no grown Sim of the played family is free");
            FzbLetGo();
            sFzbSims[0].SetPosition(sFzbHome);
            sFzbSims[0] = mine;
            sFzbHome = mine.Position;
            mine.InteractionQueue.CancelAllInteractions();
            mine.Posture = mine.Standing;
            mine.SetPosition(sFzbStand.GetPositionOfSlot(Slot.RoutingSlot_1));
            foreach (Sim s in sFzbSims) s.Motives.MaxEverything();
            sFzbOwn = null; sFzbSaleEnd = null; sFzbSold = false;
            sFzbSaleStep = -1;  // his lot is the stand's only after this step
            sFzbSaleLooks = sFzbSaleIdle = 0;
            sFzbSaleAlarm = AlarmManager.Global.AddAlarmRepeating(0.25f, TimeUnit.Minutes, FzbSaleLook, 0.25f, TimeUnit.Minutes, "Ts3Agent.standsale", AlarmType.NeverPersisted, null);
            r["started"] = true;
            return r;
        }

        // A townsperson with a home, so that nobody sends him away in the middle of the purchase.
        static readonly List<Sim> sFzbHeld = new List<Sim>();
        static AlarmHandle sFzbHoldAlarm = AlarmHandle.kInvalidHandle;

        // The seller is put (back) beside the stand: EA sends a townsperson with nothing to do home.
        static void FzbHold()
        {
            Sim s = sFzbHeld.Count == 0 ? null : sFzbHeld[0];
            if (s == null || s.HasBeenDestroyed || sFzbStand == null || s.LotCurrent == sFzbStand.LotCurrent) return;
            s.InteractionQueue.CancelAllInteractions();
            s.Posture = s.Standing;
            s.SetPosition(sFzbStand.GetPositionOfSlot(Slot.RoutingSlot_1));
        }

        static void FzbLetGo()
        {
            if (sFzbHoldAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sFzbHoldAlarm);
            sFzbHoldAlarm = AlarmHandle.kInvalidHandle;
        }


        static Sim FzbGuest(Sim owner)
        {
            List<Sim> not = new List<Sim>();
            if (owner != null) not.Add(owner);
            while (true)
            {
                Sim g = FzbPick(not.ToArray());
                if (g.LotHome != null) return g;
                not.Add(g);
            }
        }

        static void FzbSaleLook()
        {
            if (sFzbSaleEnd != null) return;
            try
            {
                Sim s = sFzbSims[0], guest = sFzbSims[1];
                if (s == null || s.HasBeenDestroyed) { sFzbSaleEnd = "NOBUG (the owner is gone)"; return; }
                if (sFzbSaleStep > 0 && (guest == null || guest.HasBeenDestroyed)) { sFzbSaleEnd = "NOBUG (the guest is gone)"; return; }
                if (++sFzbSaleLooks > 720) { sFzbSaleEnd = "NOBUG (it took too long)"; return; }
                Type self = FzbNested("DoItYourself"), sale = FzbNested("BuyFoodWithResortFoodStand");
                InteractionInstance now = s.CurrentInteraction;
                bool works = self.IsInstanceOfType(now) && !now.Cancelled && sFzbStand.ResortStaffedObjectComponent.MoonlightingSim == s && sFzbStand.ActorsUsingMe.Contains(s), sells = false;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (sale.IsInstanceOfType(i)) sells = true;
                if (sale.IsInstanceOfType(now) && now.StandardEntryCalled) sFzbSold = true;
                if (sFzbSaleStep == -1)
                {
                    if (s.LotCurrent != sFzbStand.LotCurrent && sFzbSaleLooks < 20) return;
                    FzbLend();
                    if (!s.InteractionQueue.Add(FzbMake(self, sFzbStand, s))) { sFzbSaleEnd = "NOBUG (EA's queue refused \"Do it yourself\")"; return; }
                    sFzbSaleStep = 0;
                }
                else if (sFzbSaleStep == 0)
                {
                    if (!works) return;
                    sFzbOwn = now;
                    // Picked only now: the town takes an idle Sim away while the owner walks. He stands beside the stand.
                    sFzbSims[1] = guest = FzbGuest(s);
                    World.FindGoodLocationParams near = new World.FindGoodLocationParams(sFzbStand.Position);
                    near.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                    Vector3 at, fwd;
                    if (GlobalFunctions.FindGoodLocation(guest, near, out at, out fwd)) { guest.Posture = guest.Standing; guest.SetPosition(at); }
                    guest.Motives.MaxEverything();
                    if (!guest.InteractionQueue.Add(FzbMake(FzbNested("Buy_FoodFromResortFoodStand"), sFzbStand, guest))) { sFzbSaleEnd = "NOBUG (EA's queue refused the purchase)"; return; }
                    sFzbSaleStep = 1;
                }
                else if (sFzbSaleStep == 1) { if (sells || sFzbSold) sFzbSaleStep = 2; }
                else if (sells) sFzbSaleIdle = 0;
                else if (!sFzbOwn.Cancelled || sFzbOwn.CancelledReason != ExitReason.HigherPriorityNext) sFzbSaleEnd = "NOBUG (the sale did not end \"Do it yourself\": cancelled " + sFzbOwn.Cancelled + ", reason " + sFzbOwn.CancelledReason + ")";
                else if (works && now != sFzbOwn) sFzbSaleEnd = sFzbSold ? "FIXED" : "NOBUG (the sale was in his queue and never ran)";
                else if (++sFzbSaleIdle >= 60) sFzbSaleEnd = sFzbSold ? "BROKEN" : "NOBUG (the sale was in his queue and never ran)";
            }
            catch (Sims3.SimIFace.ResetException) { throw; }
            catch (Exception e) { sFzbSaleEnd = "NOBUG (" + e.GetType().Name + ": " + e.Message + ")"; }
        }

        static object FzbSaleRead(Dictionary<string, object> r)
        {
            string q = "";
            if (sFzbSims[0] != null && !sFzbSims[0].HasBeenDestroyed) foreach (InteractionInstance i in sFzbSims[0].InteractionQueue.InteractionList) q += " " + i.GetType().Name + (i.Cancelled ? " cancelled" : "");
            r["finished"] = sFzbSaleEnd != null;
            r["line"] = "resortstandowner sale (switch " + (ModOn("resortstandowner") == true ? "on" : "off") + "): looks " + sFzbSaleLooks + ", " + "the sale ran " + sFzbSold + ", " + (sFzbSaleStep <= 0 ? "the owner is not behind the stand yet" : sFzbSaleStep == 1 ? "the guest was sent, no sale yet" : "a sale was seen") + ", queue of the owner:" + q + (sFzbSaleEnd == null ? "; still looking" : "; verdict: " + sFzbSaleEnd);
            return r;
        }

        static void FzbSaleUndo()
        {
            if (sFzbSaleAlarm != AlarmHandle.kInvalidHandle)
            {
                AlarmManager.Global.RemoveAlarm(sFzbSaleAlarm);
                foreach (Sim s in sFzbSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            }
            sFzbSaleAlarm = AlarmHandle.kInvalidHandle;
            sFzbOwn = null;
            FzbUnlend();
        }

        static object FzbRun(Args a, int part)
        {
            RequireLive();
            string sw = kFzbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FzbUndo(); sFzbSet = true; FzbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFzbSet; FzbUndo(); return r; }
            if (part == 4 && op == "marks" && sFzbSet) { r["line"] = FzbMarks(a.Str("kind", "reaction")); return r; }
            if (part == 4 && op == "sale_setup" && sFzbSet) return FzbSaleSetup(r);
            if (part == 4 && op == "sale" && sFzbSet) return FzbSaleRead(r);
            if (!sFzbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 85047) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFzbBase = (int[])c.Clone(); FzbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFzbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFzbWould[part];
            int would = c[ws] - sFzbBase[ws], fixd = c[ws + 1] - sFzbBase[ws + 1], err = c[ws + 2] - sFzbBase[ws + 2];
            bool bug;
            string detail = FzbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FzbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFzbSwitch[part];
            switch (sw)
            {
                case "resortcrewleave":
                {
                    sFzbLot = FzbResort(false);
                    break;
                }
                case "resortstandowner":
                {
                    foreach (ResortFoodStand x in Sims3.Gameplay.Queries.GetObjects<ResortFoodStand>()) if (x.InWorld && x.ResortStaffedObjectComponent != null && x.ResortStaffedObjectComponent.MoonlightingSim == null) { sFzbStand = x; break; }
                    if (sFzbStand == null) throw new McpException("resortstandowner_force: no resort food stand in town (Island Paradise world needed)");
                    sFzbSims[0] = FzbGuest(null); sFzbSims[1] = FzbGuest(sFzbSims[0]);
                    foreach (Sim x in sFzbSims) { x.Autonomy.IncrementAutonomyDisabled(); sFzbHeld.Add(x); }  // the seller must not wander off before the look
                    sFzbHome = sFzbSims[0].Position;
                    FzbHold();
                    sFzbHoldAlarm = AlarmManager.Global.AddAlarmRepeating(0.25f, TimeUnit.Minutes, FzbHold, 0.25f, TimeUnit.Minutes, "Ts3Agent.standhold", AlarmType.NeverPersisted, null);
                    break;
                }
                case "resortstandfood":
                {
                    sFzbSims[0] = FzbPick();
                    ResortFoodStand[] all = Sims3.Gameplay.Queries.GetObjects<ResortFoodStand>();
                    int none = 0;
                    foreach (ResortFoodStand x in all) { if ((byte)(ResortFoodStand.FoodDrinkQuality)FzbGet(x, typeof(ResortFoodStand), "mFoodDrinkQuality") == 0) none++; if (sFzbStand == null) sFzbStand = x; }
                    r["stands"] = all.Length; r["without_menu"] = none;  // how many came out of the world file like this
                    if (sFzbStand == null) throw new McpException("resortstandfood_force: no resort food stand in town (Island Paradise world needed)");
                    sFzbMenu = FzbGet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality");
                    break;
                }
            }
        }

        static void FzbTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFzbSwitch[part];
            switch (sw)
            {
                case "resortuniformheir":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        w.DesiredSimDescriptionID = FzbPick().SimDescription.SimDescriptionId;  // the employee with a uniform of his own has left the service
                        w.IsUsingCustomUniform = true;
                        ResortWorker.Instance.ValidateWorkersInternal(false);
                        sFzbBug = w.IsUsingCustomUniform;
                        sFzbWhat = "the successor counts as one with a uniform of his own " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortuniformorder":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        if (wanted == 0UL) w.DesiredSimDescriptionID = ResortWorker.Instance.GetHireableSimDescriptions(1)[0].SimDescriptionId;
                        w.IsUsingCustomUniform = true;
                        Type t = typeof(ResortStaffedObjectComponent).GetNestedType("AssignResortUniform", kFzbAll);
                        ((FzbRunFn)FzbFn(typeof(FzbRunFn), FzbMake(t, job, Sim.ActiveActor), t, "Run"))();  // the order in the menu of the desk
                        sFzbBug = w.IsUsingCustomUniform;
                        sFzbWhat = "the order for one employee did nothing " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortfirstclerk":
                {
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    GameObject job = null;
                    foreach (ObjectGuid g in all.Keys) { job = GameObject.GetObject(g); if (job != null && job.InWorld) break; }
                    if (job == null) throw new McpException(sw + "_force: no desk or food stand with staff (Island Paradise world needed)");
                    ResortWorker.WorkerInfo w = all[job.ObjectId];
                    ulong wanted = w.DesiredSimDescriptionID, current = w.CurrentSimDescriptionID;
                    bool own = w.IsUsingCustomUniform;
                    ServiceSituation at = w.Situation;

                    try
                    {
                        ulong hired = ResortWorker.Instance.GetHireableSimDescriptions(4)[0].SimDescriptionId;
                        w.Situation = (ServiceSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ResortWorkerSituation));  // he is at work
                        int n = 0;
                        do
                        {
                            w.CurrentSimDescriptionID = hired;
                            w.DesiredSimDescriptionID = 0UL;  // a new desk: nobody has the job yet
                            ResortWorker.Instance.ValidateWorkersInternal(false);
                        }
                        while (w.DesiredSimDescriptionID == hired && ModOn(sw) != true && ++n < 20);  // EA draws one of at least four
                        sFzbBug = w.DesiredSimDescriptionID != hired;
                        sFzbWhat = "the job goes to somebody else right after he was hired " + sFzbBug;
                    }
                    finally { w.DesiredSimDescriptionID = wanted; w.CurrentSimDescriptionID = current; w.IsUsingCustomUniform = own; w.Situation = at; }
                    break;
                }
                case "resortcrewleave":
                {
                    ResortMaintenanceSituation m = (ResortMaintenanceSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ResortMaintenanceSituation));
                    Type root = typeof(ResortMaintenanceSituation), t = root;
                    while (root.Name != "RootSituation") root = root.BaseType;
                    FzbSet(m, root, "mLot", sFzbLot);
                    FzbSet(m, root, "mLotId", sFzbLot.LotId);
                    AlarmHandle a = sFzbLot.AlarmManager.AddAlarm(5f, TimeUnit.Hours, delegate { }, "resortcrewleave_force", AlarmType.NeverPersisted, null);
                    FzbSet(m, t, "mHandle", a);
                    FzbSet(m, t, "mTimeUpHandle", AlarmHandle.kInvalidHandle);
                    try { m.SetToLeave(); }
                    catch (Exception) { }  // this one has no worker who could walk away; the alarms are what counts
                    sFzbBug = (AlarmHandle)FzbGet(m, t, "mHandle") != AlarmHandle.kInvalidHandle;
                    sFzbLot.AlarmManager.RemoveAlarm(a);
                    sFzbWhat = "the alarm that puts him back to work still runs " + sFzbBug;
                    break;
                }
                case "resortstandowner":
                {
                    Type c = typeof(ResortStaffedObjectComponent), buy = typeof(ResortFoodStand).GetNestedType("Buy_FoodFromResortFoodStand", kFzbAll), def = buy.GetNestedType("Definition", kFzbAll);
                    if (sFzbSims[0].LotCurrent != sFzbStand.LotCurrent) throw new McpException("resortstandowner_force: the seller is not at the stand (on a lot " + (sFzbSims[0].LotCurrent != null && !sFzbSims[0].LotCurrent.IsWorldLot) + ", does " + (sFzbSims[0].CurrentInteraction == null ? "nothing" : sFzbSims[0].CurrentInteraction.GetType().Name) + ", " + (int)sFzbSims[0].GetDistanceToObject(sFzbStand) + " m away, the stand on a lot " + (sFzbStand.LotCurrent != null && !sFzbStand.LotCurrent.IsWorldLot) + ")");
                    Dictionary<ObjectGuid, ResortWorker.WorkerInfo> all = (Dictionary<ObjectGuid, ResortWorker.WorkerInfo>)FzbGet(ResortWorker.Instance, typeof(ResortWorker), "mWorkerInfo");
                    ResortWorker.WorkerInfo w = all[sFzbStand.ObjectId];
                    ulong current = w.CurrentSimDescriptionID;
                    FieldInfo self = c.GetField("mMoonlightingSim", kFzbAll);
                    try
                    {
                        w.CurrentSimDescriptionID = 0UL;  // "Do it yourself" has sent the clerk home
                        self.SetValue(sFzbStand.ResortStaffedObjectComponent, sFzbSims[0]);
                        GreyedOutTooltipCallback tip = null;
                        object d = buy.GetField("Singleton", kFzbAll).GetValue(null);
                        sFzbBug = !((FzbTestFn)FzbFn(typeof(FzbTestFn), d, def, "Test"))(sFzbSims[1], sFzbStand, true, ref tip);
                        sFzbWhat = "with the owner at the stand a guest cannot buy " + sFzbBug;
                    }
                    finally { w.CurrentSimDescriptionID = current; self.SetValue(sFzbStand.ResortStaffedObjectComponent, null); }
                    break;
                }
                case "resortstandfood":
                {
                    FzbSet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality", (ResortFoodStand.FoodDrinkQuality)0);  // as LoadWorldBuilderData leaves a stand of low quality
                    int n = sFzbStand.GetAvailibleFoodGuids(BaseFoodStand.FoodType.None, sFzbSims[0]).Count;
                    sFzbBug = n == 0;
                    sFzbWhat = "the stand has nothing to eat " + sFzbBug;
                    break;
                }
            }
        }

        static string FzbRead(int part, out bool bug)
        {
            bug = sFzbBug;
            return sFzbWhat;
        }

        static void FzbUndo()
        {
            FzbSaleUndo();
            FzbLetGo();
            foreach (Sim x in sFzbHeld) if (x != null && !x.HasBeenDestroyed) x.Autonomy.DecrementAutonomyDisabled();
            sFzbHeld.Clear();
            if (sFzbMenu != null && sFzbStand != null) FzbSet(sFzbStand, typeof(ResortFoodStand), "mFoodDrinkQuality", sFzbMenu);
            if (sFzbSims[1] != null && !sFzbSims[0].HasBeenDestroyed) sFzbSims[0].SetPosition(sFzbHome);
            foreach (GameObject g in sFzbMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFzbMade.Clear();
            FzbGiveBack();
            sFzbSims[0] = null; sFzbSims[1] = null; sFzbStand = null; sFzbMenu = null; sFzbLot = null; sFzbWhat = null; sFzbBug = false;
            sFzbSet = false; sFzbBase = null;
        }
    }
}
