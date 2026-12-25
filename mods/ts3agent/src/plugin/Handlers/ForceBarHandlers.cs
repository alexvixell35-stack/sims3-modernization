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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // Forced repros for docs/7901 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step builds the state of one switch and runs EA's own method on it; the note of the repro says what BROKEN means.
    // undo removes the objects, the role and the tab; skills given to the NPCs for the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceBar()
        {
            Dispatcher.Register("snackbowlslot_force", delegate (Args a) { return WbaRun(a, 0); });
            Dispatcher.Register("uniquedrinkcooldown_force", delegate (Args a) { return WbaRun(a, 1); });
            Dispatcher.Register("drinkpractice_force", delegate (Args a) { return WbaRun(a, 2); });
            Dispatcher.Register("customdrinklook_force", delegate (Args a) { return WbaRun(a, 3); });
            Dispatcher.Register("bartakeover_force", delegate (Args a) { return WbaRun(a, 4); });
            Dispatcher.Register("barrefund_force", delegate (Args a) { return WbaRun(a, 5); });
            Dispatcher.Register("bribepaid_force", delegate (Args a) { return WbaRun(a, 6); });
            Dispatcher.Register("barstaffstay_force", delegate (Args a) { return WbaRun(a, 7); });
            Dispatcher.Register("ropesstaff_force", delegate (Args a) { return WbaRun(a, 8); });
            Dispatcher.Register("roundcount_force", delegate (Args a) { return WbaRun(a, 9); });
            Dispatcher.Register("ropeoppfast_force", delegate (Args a) { return WbaRun(a, 10); });
            Dispatcher.Register("bartableftover_force", delegate (Args a) { return WbaRun(a, 11); });
        }

        static readonly string[] kWbaSwitch = { "snackbowlslot", "uniquedrinkcooldown", "drinkpractice", "customdrinklook", "bartakeover", "barrefund", "bribepaid", "barstaffstay", "ropesstaff", "roundcount", "ropeoppfast", "bartableftover" };
        static readonly int[] kWbaWould = { 67050, 67053, 67056, 67059, 67062, 67065, 67068, 67071, 67074, 67077, 67080, 67083 };
        const BindingFlags kWbaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWbaBase;
        static bool sWbaSet;
        static bool WbaFit(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && !s.IsSleeping && s.Household != null && s.Household.RealEstateManager != null && s.Parent == null;
        }
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WbaPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (WbaFit(s) && Array.IndexOf(not, s) < 0)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }
        // Such an NPC who is indoors; his actions stay as they are.
        static Sim WbaPickIndoors()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (WbaFit(s) && !s.IsOutside) return s;
            throw new McpException("no adult NPC indoors, run it again");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WbaObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWbaMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // A new object of EA's class on the model of a book (no catalogue name needed), put at this place. The trigger removes it again
        // before the game goes on, so its own alarms never run.
        static T WbaMakeAt<T>(string cls, Vector3 at) where T : GameObject
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, cls, null) as GameObject;
            if (g != null) sWbaMade.Add(g);
            T t = g as T;
            if (t == null) throw new McpException("no object of class " + typeof(T).Name + " (the pack is not installed)");
            t.SetPosition(at);
            t.AddToWorld();
            if (t.LotCurrent == null) throw new McpException("the new " + typeof(T).Name + " stands on no lot");
            return t;
        }
        static VelvetRopes WbaRopes(Sim by) { return WbaMakeAt<VelvetRopes>("Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes1x1", by.Position); }
        // The pool bar shares EA's bar code (BarAdvanced) and has no side parts that need slots on the model.
        static BarAdvanced WbaBar(Sim by) { return WbaMakeAt<BarAdvanced>("Sims3.Gameplay.Objects.Counters.PoolBar", by.Position); }
        static void WbaDropMade()
        {
            foreach (GameObject g in sWbaMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWbaMade.Clear();
        }

        static readonly List<GameObject> sWbaMade = new List<GameObject>();
        delegate void WbaVoidFn();
        static object WbaGet(object o, Type t, string f) { return t.GetField(f, kWbaAll).GetValue(o); }
        static void WbaSet(object o, Type t, string f, object v) { t.GetField(f, kWbaAll).SetValue(o, v); }
        static Delegate WbaFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWbaAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WbaMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWbaAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate Slot WbaSlotFn(Slot s);
        delegate bool WbaBoolFn();
        delegate void WbaSimFn(Sim s);
        delegate bool WbaLeaveFn(Sim s, Lot l);
        delegate bool WbaOppFn(SimDescription d);
        static Sim sWbaSim, sWbaB;
        static Bartending sWbaSkill;
        static VelvetRopes sWbaRopes;
        static Party sWbaParty;
        static bool sWbaBug;
        static string sWbaWhat;

        static object WbaNew(Type t) { return Activator.CreateInstance(t, true); }
        static bool WbaThrows(WbaVoidFn f)
        {
            try { f(); return false; }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }
        static Type WbaFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes", false); if (t != null && t.GetField("sLnbReminding", kWbaAll) != null) return t; }
            throw new McpException("ts3fixes without the bar fixes");
        }

        static object WbaRun(Args a, int part)
        {
            RequireLive();
            string sw = kWbaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WbaUndo(); sWbaSet = true; WbaSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWbaSet; WbaUndo(); return r; }
            if (!sWbaSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 67085) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWbaBase = (int[])c.Clone(); try { WbaTrigger(part, r); } finally { WbaDropMade(); } return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWbaBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWbaWould[part];
            int would = c[ws] - sWbaBase[ws], fixd = c[ws + 1] - sWbaBase[ws + 1], err = c[ws + 2] - sWbaBase[ws + 2];
            bool bug;
            string detail = WbaRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WbaSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWbaSwitch[part];
            switch (sw)
            {
                case "drinkpractice":
                {
                    sWbaSim = WbaPick();
                    sWbaSkill = (Bartending)sWbaSim.SkillManager.AddElement(SkillNames.Bartending);
                    if (sWbaSkill == null) throw new McpException(sw + "_force: no Mixology skill (Late Night is not installed)");
                    break;
                }
                case "bartakeover":
                {
                    sWbaSim = WbaPick();
                    sWbaB = WbaPick(sWbaSim);
                    break;
                }
                case "barrefund":
                {
                    sWbaSim = WbaPick();
                    break;
                }
                case "bribepaid":
                {
                    sWbaSim = WbaPick();
                    sWbaB = WbaPick(sWbaSim);
                    break;
                }
                case "ropesstaff":
                {
                    sWbaSim = WbaPick();
                    break;
                }
                case "ropeoppfast":
                {
                    sWbaSim = WbaPick();
                    break;
                }
                case "bartableftover":
                {
                    sWbaSim = WbaPick();
                    sWbaParty = (Party)WbaNew(typeof(HouseParty));
                    WbaSet(sWbaParty, typeof(HostedSituation), "Host", sWbaSim);
                    WbaSet(sWbaParty, typeof(RootSituation), "mLot", sWbaSim.LotCurrent);
                    break;
                }
            }
        }

        // Orders a pizza at the bar at full price and lets the order fail, as when the bartender goes away.
        static void WbaPizza(BarAdvanced bar)
        {
            int price = Bartending.GetCostForPizza(bar.LotCurrent.GetMetaAutonomyType);
            if (price <= 0) throw new McpException("barrefund_force: a pizza costs nothing at this bar");
            Type pizza = typeof(BarAdvanced).GetNestedType("OrderPizza", kWbaAll);
            InteractionInstance i = WbaMake(pizza, bar, sWbaSim);
            int first = sWbaSim.FamilyFunds;
            sWbaSim.ModifyFunds(1000);
            int was = sWbaSim.FamilyFunds;
            if (was != first + 1000) throw new McpException("barrefund_force: the money of this household cannot be changed");
            // without EA's celebrity table there is no discount and no free pizza: the full price is taken
            FieldInfo stars = typeof(Sims3.Gameplay.CelebritySystem.CelebrityManager).Assembly.GetType("Sims3.Gameplay.CelebritySystem.CelebrityUtil", true).GetField("sCelebrityLevelData", kWbaAll);
            object table = stars.GetValue(null);
            bool ok;
            stars.SetValue(null, null);
            try { ok = ((WbaBoolFn)WbaFn(typeof(WbaBoolFn), i, pizza, "RunOrderBehavior"))(); }
            finally { stars.SetValue(null, table); }
            if (!ok || was - sWbaSim.FamilyFunds != price)
            {
                string got = "order " + (ok ? "taken" : "refused") + ", price " + price + ", paid " + (was - sWbaSim.FamilyFunds);
                sWbaSim.ModifyFunds(first - sWbaSim.FamilyFunds);
                throw new McpException("barrefund_force: the pizza was not paid in full (" + got + ")");
            }
            ((WbaSimFn)WbaFn(typeof(WbaSimFn), i, typeof(BarAdvanced.BarInteraction), "RunFailureBehaviorBase"))(null);
            int lost = was - sWbaSim.FamilyFunds;
            sWbaSim.ModifyFunds(first - sWbaSim.FamilyFunds);
            sWbaBug = lost > 0;
            sWbaWhat = "a pizza that is never made is paid for " + sWbaBug + " (" + lost + " of " + price + ")";
        }

        static void WbaTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWbaSwitch[part];
            switch (sw)
            {
                case "snackbowlslot":
                {
                    BarProfessional bar = WbaObj<BarProfessional>("barProfessional", "barProLounge");

                    GameObject bowl = GlobalFunctions.CreateObjectOutOfWorld("BowlSnack", ProductVersion.EP6, "Sims3.Gameplay.Objects.Miscellaneous.SnackBowl", new Sims3.Gameplay.Objects.Miscellaneous.SnackBowlInitParameters(default(Sims3.SimIFace.Enums.SnackBowlType))) as GameObject;
                    if (!(bowl is ISnackBowl)) throw new McpException("snackbowlslot_force: no snack bowl (Showtime is not installed)");
                    sWbaMade.Add(bowl);
                    if (bar.GetContainedObject(bar.SlotSnackBowl) != null) throw new McpException("snackbowlslot_force: the slot is taken");
                    bowl.ParentToSlot(bar, bar.SlotSnackBowl);
                    Slot s = ((WbaSlotFn)WbaFn(typeof(WbaSlotFn), bar, typeof(BarProfessional), "GetPlateSlot"))(Slot.RoutingSlot_1);
                    sWbaBug = s == bar.SlotSnackBowl;
                    sWbaWhat = "the first stool's drinks go where the snack bowl stands " + sWbaBug;
                    break;
                }
                case "uniquedrinkcooldown":
                {
                    Bartending.CustomDrinkData d = new Bartending.CustomDrinkData("test drink", Bartending.DrinkMood.None, Sims3.Gameplay.Objects.Quality.Nice);

                    WbaSet(d, typeof(Bartending.CustomDrinkData), "mTimeWhenAvailable", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, 240f));
                    d.Use();
                    sWbaBug = d.IsAvailable();
                    sWbaWhat = "a ten day old drink is ready again right after use " + sWbaBug;
                    break;
                }
                case "drinkpractice":
                {
                    Bartending.CustomDrinkData d = new Bartending.CustomDrinkData("test drink", Bartending.DrinkMood.None, Sims3.Gameplay.Objects.Quality.Nice);

                    Bartending.Drink.Create(sWbaSim, d, new List<Ingredient>());
                    sWbaBug = d.NumberOfTimesMixed == 0;
                    sWbaWhat = "mixing your own drink does not count " + sWbaBug;
                    break;
                }
                case "customdrinklook":
                {
                    Bartending.DrinkMood mood = Bartending.DrinkMood.None;
                    foreach (Bartending.DrinkMood m in Enum.GetValues(typeof(Bartending.DrinkMood))) if (Bartending.IsMood(m)) { mood = m; break; }
                    Bartending.CustomDrinkData d = new Bartending.CustomDrinkData("test drink", mood, Sims3.Gameplay.Objects.Quality.Nice);
                    d.Glass = Bartending.DrinkGlass.Round;
                    System.IO.MemoryStream mem = new System.IO.MemoryStream();
                    System.IO.BinaryWriter bw = new System.IO.BinaryWriter(mem);
                    PropertyStreamWriter w = new PropertyStreamWriter();
                    w.Open(bw);
                    d.ExportContent(w);
                    w.Close();
                    mem.Position = 0;
                    PropertyStreamReader rd = new PropertyStreamReader();
                    rd.Open(new System.IO.BinaryReader(mem));
                    Bartending.CustomDrinkData copy = new Bartending.CustomDrinkData(rd);
                    sWbaBug = copy.Glass != d.Glass;
                    sWbaWhat = "the drink comes back in another glass " + sWbaBug;
                    break;
                }
                case "bartakeover":
                {
                    BarProfessional bar = WbaObj<BarProfessional>("barProfessional", "barProLounge");

                    // a talk that has just ended with a bartender who has left the bar
                    Type talk = typeof(BarAdvanced).GetNestedType("OrderConversation", kWbaAll);
                    object social = null;
                    InteractionInstance i = WbaMake(talk, bar, sWbaSim);
                    WbaSet(i, talk, "mSocialDataKey", RandomUtil.GetRandomObjectFromList(new List<Bartending.SocialData>(Bartending.GetAvailableSocials(sWbaSim, Lot.MetaAutonomyType.CocktailLoungeVampire))).Key);
                    System.Collections.IDictionary talks = (System.Collections.IDictionary)WbaFixes().GetField("sLnbTalks", kWbaAll).GetValue(null);
                    talks[i] = sWbaB;  // as the start of the talk does
                    WbaSet(bar, typeof(BarAdvanced), "mBartender", null);
                    sWbaBug = WbaThrows(delegate { ((WbaBoolFn)WbaFn(typeof(WbaBoolFn), i, talk, "RunBehavior"))(); });
                    sWbaWhat = "a talk with a bartender who left ends in a script error " + sWbaBug;
                    break;
                }
                case "barrefund":
                {
                    BarAdvanced bar = WbaBar(sWbaSim);
                    // a home has no bar prices of its own: EA's price factors are 1 for the call
                    Bartending.BarData prices;
                    if (!Bartending.TryGetBarData(bar.LotCurrent.GetMetaAutonomyType, out prices)) throw new McpException("barrefund_force: EA has no bar data (Late Night is not installed)");
                    object usual = WbaGet(prices, typeof(Bartending.BarData), "mPriceMultiplier"), happy = WbaGet(prices, typeof(Bartending.BarData), "mHappyHourPriceMultiplier");
                    WbaSet(prices, typeof(Bartending.BarData), "mPriceMultiplier", 1f);
                    WbaSet(prices, typeof(Bartending.BarData), "mHappyHourPriceMultiplier", 1f);
                    try { WbaPizza(bar); }
                    finally
                    {
                        WbaSet(prices, typeof(Bartending.BarData), "mPriceMultiplier", usual);
                        WbaSet(prices, typeof(Bartending.BarData), "mHappyHourPriceMultiplier", happy);
                    }
                    break;
                }
                case "bribepaid":
                {
                    sWbaRopes = WbaRopes(sWbaSim);
                    // the bouncer role is set on the second NPC for the test
                    Bouncer role = (Bouncer)Activator.CreateInstance(typeof(Bouncer), true);
                    WbaSet(role, typeof(Role), "mSim", sWbaB.SimDescription);
                    WbaSet(role, typeof(Role), "mType", Role.RoleType.Bouncer);
                    WbaSet(role, typeof(Role), "mIsActive", true);
                    WbaSet(role, typeof(Role), "mRoleGivingObject", sWbaRopes);
                    WbaSet(sWbaRopes, typeof(VelvetRopes), "mBribeDictionary", Activator.CreateInstance(typeof(VelvetRopes).GetField("mBribeDictionary", kWbaAll).FieldType));  // no offer: EA does not charge
                    bool sent = false;
                    EventListener l = EventTracker.AddListener(EventTypeId.kBribeBouncerSuccess, delegate(Event e) { sent = true; return ListenerAction.Keep; });
                    sWbaB.SimDescription.AssignedRole = role;
                    try { SocialCallback.BouncerBribeSuccess(sWbaSim, sWbaB, "", null, null); }
                    finally { sWbaB.SimDescription.AssignedRole = null; EventTracker.RemoveListener(l); WbaSet(sWbaRopes, typeof(VelvetRopes), "mBribeDictionary", null); }
                    sWbaBug = sent;
                    sWbaWhat = "a bribe that was not paid counts " + sent;
                    break;
                }
                case "barstaffstay":
                {
                    // the flag of the hourly part is set through ts3fixes, EA's own method decides about the Sim and answers whether it sends him out
                    sWbaSim = WbaPickIndoors();
                    bool sent;
                    Role role = (Role)Activator.CreateInstance(typeof(Pianist), true);
                    WbaSet(role, typeof(Role), "mSim", sWbaSim.SimDescription);
                    WbaSet(role, typeof(Role), "mType", Role.RoleType.Pianist);
                    WbaSet(role, typeof(Role), "mIsActive", true);
                    FieldInfo f = WbaFixes().GetField("sLnbReminding", kWbaAll);
                    WbaLeaveFn leave = (WbaLeaveFn)Delegate.CreateDelegate(typeof(WbaLeaveFn), typeof(Bartending.BartendingVenueHelper).GetMethod("MakeSimLeaveVenueIfNecessary", kWbaAll));  // bind-ok: EA's static method
                    sWbaSim.SimDescription.AssignedRole = role;
                    f.SetValue(null, true);
                    try { sent = leave(sWbaSim, sWbaSim.LotCurrent); }
                    finally { f.SetValue(null, false); sWbaSim.SimDescription.AssignedRole = null; }
                    if (sent) sWbaSim.InteractionQueue.CancelAllInteractions();  // he may stay
                    sWbaBug = sent;
                    sWbaWhat = "staff on duty is sent out early " + sWbaBug;
                    break;
                }
                case "ropesstaff":
                {
                    VelvetRopes ropes = sWbaRopes = WbaRopes(sWbaSim);
                    // an empty party on this lot stands for the job there
                    sWbaParty = (Party)WbaNew(typeof(HouseParty));
                    WbaSet(sWbaParty, typeof(RootSituation), "mLot", ropes.LotCurrent);
                    List<Situation> jobs = sWbaSim.Autonomy.SituationComponent.Situations;
                    Service work = BartenderService.Instance, keep = sWbaSim.SimDescription.Service;
                    if (work == null) work = Police.Instance;
                    if (work == null) throw new McpException("ropesstaff_force: this world has no bartender and no police service");
                    WbaSet(ropes, typeof(VelvetRopes), "mCurrentAccessLevel", Enum.ToObject(typeof(VelvetRopes).GetField("mCurrentAccessLevel", kWbaAll).FieldType, 2));  // nobody
                    jobs.Add(sWbaParty);
                    sWbaSim.SimDescription.Service = work;
                    try { sWbaBug = !ropes.CanSimEnter(sWbaSim.SimDescription, false); }
                    finally { sWbaSim.SimDescription.Service = keep; jobs.Remove(sWbaParty); }
                    sWbaWhat = "the hired " + (work is Police ? "police officer" : "bartender") + " is stopped at the ropes " + sWbaBug;
                    break;
                }
                case "roundcount":
                {
                    // two Sims who are in one room already; the bar comes to them, one of them is its bartender for the call
                    Sim tender = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!WbaFit(s)) continue;
                        foreach (Sim o in s.LotCurrent.GetSims()) if (o != s && o.IsHuman && !o.SimDescription.ToddlerOrBelow && Lot.AreInSameRoom(s, o)) { tender = o; break; }
                        if (tender != null) { sWbaSim = s; break; }
                    }
                    if (tender == null) throw new McpException("roundcount_force: no two Sims in one room, run it again");
                    BarAdvanced bar = WbaBar(sWbaSim);
                    if (!Lot.AreInSameRoom(bar, tender)) throw new McpException("roundcount_force: the new bar is not in the room of the two Sims");
                    int none, with;
                    Bartending.GetCostForRoundOfDrinks(sWbaSim, bar, out none);
                    WbaSet(bar, typeof(BarAdvanced), "mBartender", tender);
                    try { Bartending.GetCostForRoundOfDrinks(sWbaSim, bar, out with); }
                    finally { WbaSet(bar, typeof(BarAdvanced), "mBartender", null); }
                    sWbaBug = with == none;
                    sWbaWhat = "the bartender is paid a drink too " + sWbaBug + " (" + with + " of " + none + ")";
                    break;
                }
                case "ropeoppfast":
                {
                    sWbaRopes = WbaRopes(sWbaSim);
                    bool a = ((WbaOppFn)WbaFn(typeof(WbaOppFn), sWbaRopes, typeof(VelvetRopes), "IsOpportunityActivatedOnLot"))(sWbaSim.SimDescription);
                    sWbaBug = ModOn("ropeoppfast") != true;  // same answer in both arms; the counters tell which code ran
                    sWbaWhat = "the rope check builds EA's list each time " + sWbaBug + " (answer " + a + ")";
                    break;
                }
                case "bartableftover":
                {
                    if (!Bartending.OwnsOpenTab(sWbaSim, sWbaSim.LotCurrent)) Bartending.OpenTab(sWbaParty);
                    Party p = sWbaParty;
                    sWbaBug = WbaThrows(delegate { Bartending.OpenTab(p); });
                    sWbaWhat = "a new tab on a lot with an old one throws " + sWbaBug;
                    break;
                }
            }
        }

        static string WbaRead(int part, out bool bug)
        {
            bug = sWbaBug;
            return sWbaWhat;
        }

        static void WbaUndo()
        {
            if (sWbaParty != null)
            {
                sWbaParty.Host = null;  // nobody pays the tab of the test
                Bartending.CloseTab(sWbaParty.Lot);
                LoadSaveManager.ObjectGroupsPostLoad -= sWbaParty.PostLoad;
                sWbaParty.Dispose();
            }
            WbaDropMade();
            sWbaSim = null; sWbaB = null; sWbaSkill = null; sWbaRopes = null; sWbaParty = null; sWbaBug = false; sWbaWhat = null;
            sWbaSet = false; sWbaBase = null;
        }
    }
}
