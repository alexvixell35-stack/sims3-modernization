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
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/10902 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // NPCs only. Undo takes everything back. barline has no repro: it needs a line that lasts 90 sim-minutes.
    public static partial class Handlers
    {
        static void RegisterForceClubNights()
        {
            Dispatcher.Register("clubchoice_force", delegate (Args a) { return FclqRun(a, 0); });
            Dispatcher.Register("stayout_force", delegate (Args a) { return FclqRun(a, 1); });
            Dispatcher.Register("groupglasses_force", delegate (Args a) { return FclqRun(a, 2); });
            Dispatcher.Register("brawlstaff_force", delegate (Args a) { return FclqRun(a, 3); });
            Dispatcher.Register("jampicker_force", delegate (Args a) { return FclqRun(a, 4); });
        }

        static readonly string[] kFclqSwitch = { "clubchoice", "stayout", "groupglasses", "brawlstaff", "jampicker" };
        static readonly int[] kFclqWould = { 96060, 96063, 96069, 96072, 96075 };
        const BindingFlags kFclqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFclqBase;
        static bool sFclqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FclqPick(params Sim[] not)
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
        static T FclqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFclqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFclqMade = new List<GameObject>();
        delegate void FclqVoidFn();
        static object FclqGet(object o, Type t, string f) { return t.GetField(f, kFclqAll).GetValue(o); }
        static void FclqSet(object o, Type t, string f, object v) { t.GetField(f, kFclqAll).SetValue(o, v); }
        static Delegate FclqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFclqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FclqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFclqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFclqSims = new Sim[2];
        static Lot sFclqClub;
        static GroupingSituation sFclqGroup;
        static int sFclqLevel = -1;
        static bool sFclqBug;
        static string sFclqWhat;
        delegate bool FclqVisitFn(Sim a, Lot target, bool isAutonomous);
        delegate void FclqReactFn(Sim actor, ReactionBroadcaster broadcaster);
        delegate void FclqPickFn(ref InteractionInstanceParameters p, out List<Sims3.UI.ObjectPicker.TabInfo> tabs, out List<Sims3.UI.ObjectPicker.HeaderInfo> heads, out int rows);

        static Type FclqMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        // This NPC counts as a Sim of the player; null: none does.
        static void FclqTest(Sim s)
        {
            List<Sim> l = (List<Sim>)FclqMod().GetField("sClbTest", kFclqAll).GetValue(null);
            if (s == null) l.Clear(); else l.Add(s);
        }

        static object FclqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFclqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FclqUndo(); sFclqSet = true; FclqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFclqSet; FclqUndo(); return r; }
            if (!sFclqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFclqBase = (int[])c.Clone(); FclqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFclqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFclqWould[part];
            int would = c[ws] - sFclqBase[ws], fixd = c[ws + 1] - sFclqBase[ws + 1], err = c[ws + 2] - sFclqBase[ws + 2];
            bool bug;
            string detail = FclqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FclqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFclqSwitch[part];
            switch (sw)
            {
                case "clubchoice":
                {
                    Lot club = null;
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<VelvetRopes>().Length == 0 && l.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.SmallPark || l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<VelvetRopes>().Length == 0 && l.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.BigPark) { club = l; break; }
                    if (club == null) throw new McpException("clubchoice_force: no park for the test club");
                    GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes1x1", null) as GameObject;  // any model will do
                    if (!(o is VelvetRopes)) throw new McpException("clubchoice_force: no velvet ropes (Late Night missing)");
                    sFclqMade.Add(o);
                    o.SetPosition(club.GetCenterPosition());
                    o.AddToWorld();
                    FclqSet(o, typeof(VelvetRopes), "mCurrentAccessLevel", Enum.ToObject(typeof(VelvetRopes).GetField("mCurrentAccessLevel", kFclqAll).FieldType, 1));
                    FclqSet(o, typeof(VelvetRopes), "mMinimumCelebLevel", 5u);
                    FclqSet(o, typeof(VelvetRopes), "mAreRopesOutside", true);
                    FclqSet(o, typeof(VelvetRopes), "mConnectsToVIPRoom", false);
                    sFclqClub = club;
                    sFclqSims[0] = FclqPick();
                    for (List<Sim> no = new List<Sim>(); sFclqSims[1] == null; )
                    {
                        no.Add(sFclqSims[0]);
                        Sim s = FclqPick(no.ToArray());
                        no.Add(s);
                        if (s.LotCurrent != club && s.LotHome != club && s.CelebrityManager.Level < 5 && !s.HasTrait(TraitNames.AlwaysOnTheList) && !s.IsNeighborOfPlayerWhoIsLastOneAtHome) sFclqSims[1] = s;
                        else sFclqSims[0] = s;
                    }
                    sFclqLevel = (int)sFclqSims[0].CelebrityManager.Level;
                    sFclqSims[0].CelebrityManager.ForceSetLevel(5);  // somebody in town may enter, else EA's choice stays
                    FclqTest(sFclqSims[0]);
                    break;
                }
                case "stayout":
                    break;  // the trigger does all of it in one command
                case "groupglasses":
                {
                    sFclqSims[0] = FclqPick(); sFclqSims[1] = FclqPick(sFclqSims);
                    GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.BarTray", null) as GameObject;  // any model will do; no glass on it
                    if (o == null || o.GetType().Name != "BarTray") throw new McpException("groupglasses_force: no tray");
                    sFclqMade.Add(o);
                    break;
                }
                case "brawlstaff":
                {
                    sFclqSims[0] = FclqPick();
                    BarBrawlSituation.BarBrawlJig jig = BarBrawlSituation.BarBrawlJig.Create(sFclqSims[0].Position, sFclqSims[0].Level, sFclqSims[0].ForwardVector);
                    if (jig == null) throw new McpException("brawlstaff_force: no fight (Late Night missing)");
                    sFclqMade.Add(jig);
                    BarBrawlSituation fight = (BarBrawlSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BarBrawlSituation));
                    FclqSet(fight, typeof(BarBrawlSituation), "mParticipants", new List<Sim>());
                    jig.Situation = fight;
                    break;
                }
                case "jampicker":
                {
                    sFclqSims[0] = FclqPick();
                    FclqObj<BandInstrument>("musicalInstrumentGuitar", "pianoKeyboard");
                    break;
                }
            }
        }

        static void FclqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFclqSwitch[part];
            switch (sw)
            {
                case "clubchoice":
                {
                    Sim s = sFclqSims[1];
                    FclqMod().GetMethod("ClbTable", kFclqAll).Invoke(null, null);  // what the alarm does every hour
                    bool goes = ((FclqVisitFn)Delegate.CreateDelegate(typeof(FclqVisitFn), typeof(VisitCommunityLot).GetMethod("SharedVisitTests", kFclqAll)))(s, sFclqClub, true);  // bind-ok: static
                    if (!((FclqVisitFn)Delegate.CreateDelegate(typeof(FclqVisitFn), typeof(VisitCommunityLot).GetMethod("SharedVisitTests", kFclqAll)))(s, sFclqClub, false)) throw new McpException("clubchoice_force: the lot is refused for another reason");  // bind-ok: static
                    sFclqBug = goes;
                    sFclqWhat = "a club for stars of level 5, a townie of level " + s.CelebrityManager.Level + " may choose it " + goes;
                    break;
                }
                case "stayout":  // SIMULATED: the group, the time of the last orders and the lot of the friend are set; nobody walks
                {
                    Sim leader = sFclqSims[0] = FclqPick(), friend = sFclqSims[1] = FclqPick(sFclqSims);
                    FclqTest(leader); FclqTest(friend);
                    sFclqGroup = new GroupingSituation(leader, friend, false);
                    if (friend.GetSituationOfType<GroupingSituation>() != sFclqGroup) throw new McpException("stayout_force: the friend is in another group");
                    float now = SimClock.ElapsedTime(TimeUnit.Hours), leaderWas = leader.TimeOfLastUserDirectedAction, friendWas = friend.TimeOfLastUserDirectedAction;
                    object lotWas = FclqGet(friend, typeof(GameObject), "mLotCurrent");
                    try
                    {
                        FclqSet(friend, typeof(GameObject), "mLotCurrent", leader.LotCurrent);
                        FclqSet(leader, typeof(Sim), "mTimeOfLastUserDirectedAction", now);  // he has just had an order
                        FclqSet(friend, typeof(Sim), "mTimeOfLastUserDirectedAction", now - 3f);
                        foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.VampireThirst, CommodityKind.Energy, CommodityKind.BatteryPower, CommodityKind.Bladder }) friend.Motives.SetMax(k);
                        if (friend.Motives.HasMotive(CommodityKind.Temperature)) friend.Motives.SetValue(CommodityKind.Temperature, 0f);
                        bool need = (bool)FclqMod().GetMethod("ClbNeed", kFclqAll).Invoke(null, new object[] { friend }), group = (bool)FclqMod().GetMethod("ClbGroup", kFclqAll).Invoke(null, new object[] { friend });
                        if (need || !group) throw new McpException("stayout_force: the case is not there: a need " + need + ", a group with fresh orders " + group + ", members " + sFclqGroup.Count + ", same lot " + (leader.LotCurrent == friend.LotCurrent)
                            + ", hunger " + friend.Motives.GetValue(CommodityKind.Hunger) + ", energy " + friend.Motives.GetValue(CommodityKind.Energy) + ", temperature " + friend.Motives.GetValue(CommodityKind.Temperature));
                        sFclqBug = leader.LotCurrent.SelectableSimsCanGoHomeAutonomously(friend);
                        friend.Motives.SetValue(CommodityKind.Energy, -80f);
                        bool home = leader.LotCurrent.SelectableSimsCanGoHomeAutonomously(friend);
                        friend.Motives.SetMax(CommodityKind.Energy);
                        if (!home && friend.Motives.HasMotive(CommodityKind.Energy)) throw new McpException("stayout_force: a Sim in need is kept here");
                    }
                    finally
                    {
                        FclqSet(friend, typeof(GameObject), "mLotCurrent", lotWas);
                        FclqSet(leader, typeof(Sim), "mTimeOfLastUserDirectedAction", leaderWas);
                        FclqSet(friend, typeof(Sim), "mTimeOfLastUserDirectedAction", friendWas);
                    }
                    sFclqWhat = "SIMULATED: the leader of the group has just had an order, his friend may go home by himself " + sFclqBug;
                    break;
                }
                case "groupglasses":
                {
                    Sim buyer = sFclqSims[0], friend = sFclqSims[1];
                    InteractionInstance tray = BarAdvanced.WaitWithOrderedDrink.Singleton.CreateInstance(sFclqMade[0], buyer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    buyer.InteractionQueue.CancelAllInteractions();
                    if (!buyer.InteractionQueue.Add(tray)) throw new McpException("groupglasses_force: the tray was not taken");
                    FclqSet(buyer.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    try
                    {
                        if (buyer.CurrentInteraction != tray) throw new McpException("groupglasses_force: he does not hold the tray");
                        sFclqBug = friend.InteractionQueue.AddNextIfPossible(BarAdvanced.WaitForOrderedDrink.Singleton.CreateInstance(buyer, friend, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    }
                    finally { FclqSet(buyer.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", false); buyer.InteractionQueue.CancelAllInteractions(); }
                    sFclqWhat = "a tray without a glass for him, the member of the group is called " + sFclqBug;
                    break;
                }
                case "brawlstaff":
                {
                    Sim keeper = sFclqSims[0];
                    keeper.InteractionQueue.CancelAllInteractions();
                    keeper.CanIndividualSimReact = false;  // what tending the bar sets
                    try { ((FclqReactFn)FclqFn(typeof(FclqReactFn), sFclqMade[0], typeof(BarBrawlSituation.BarBrawlJig), "OnReact"))(keeper, null); }
                    finally { keeper.CanIndividualSimReact = true; }
                    bool runs = false;
                    foreach (InteractionInstance i in keeper.InteractionQueue.InteractionList) if (i.Target == sFclqMade[0]) runs = true;
                    sFclqBug = runs;
                    sFclqWhat = "a fight breaks out, the barkeeper leaves the bar to watch " + runs;
                    break;
                }
                case "jampicker":
                {
                    Sim a = sFclqSims[0];
                    IGameObject g = sFclqMade.Count > 0 ? sFclqMade[0] : FclqObj<BandInstrument>("musicalInstrumentGuitar");
                    Type t = typeof(BandInstrument).GetNestedType("InviteToJoin", kFclqAll);
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFclqAll | BindingFlags.DeclaredOnly).GetValue(null);
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, g), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<Sims3.UI.ObjectPicker.TabInfo> tabs; List<Sims3.UI.ObjectPicker.HeaderInfo> heads; int rows;
                    ((FclqPickFn)FclqFn(typeof(FclqPickFn), d, d.GetType(), "PopulatePieMenuPicker"))(ref p, out tabs, out heads, out rows);
                    sFclqBug = rows == 1;
                    sFclqWhat = "invite to jam, so many Sims can be ticked at once: " + rows;
                    break;
                }
            }
        }

        static string FclqRead(int part, out bool bug)
        {
            bug = sFclqBug;
            return sFclqWhat;
        }

        static void FclqUndo()
        {
            FclqTest(null);
            if (sFclqGroup != null) sFclqGroup.DisbandGroupingSituation();
            if (sFclqLevel >= 0 && sFclqSims[0] != null && !sFclqSims[0].HasBeenDestroyed) sFclqSims[0].CelebrityManager.ForceSetLevel((uint)sFclqLevel);
            foreach (Sim s in sFclqSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sFclqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFclqMade.Clear();
            if (sFclqClub != null) FclqMod().GetMethod("ClbTable", kFclqAll).Invoke(null, null);
            sFclqSims[0] = null; sFclqSims[1] = null; sFclqClub = null; sFclqGroup = null; sFclqLevel = -1; sFclqWhat = null; sFclqBug = false;
            sFclqSet = false; sFclqBase = null;
        }
    }
}
