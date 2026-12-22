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
            Dispatcher.Register("clubchoice_force", delegate (Args a) { return FclRun(a, 0); });
            Dispatcher.Register("stayout_force", delegate (Args a) { return FclRun(a, 1); });
            Dispatcher.Register("groupglasses_force", delegate (Args a) { return FclRun(a, 2); });
            Dispatcher.Register("brawlstaff_force", delegate (Args a) { return FclRun(a, 3); });
            Dispatcher.Register("jampicker_force", delegate (Args a) { return FclRun(a, 4); });
        }

        static readonly string[] kFclSwitch = { "clubchoice", "stayout", "groupglasses", "brawlstaff", "jampicker" };
        static readonly int[] kFclWould = { 96060, 96063, 96069, 96072, 96075 };
        const BindingFlags kFclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFclBase;
        static bool sFclSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FclPick(params Sim[] not)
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
        static T FclObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFclMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFclMade = new List<GameObject>();
        delegate void FclVoidFn();
        static object FclGet(object o, Type t, string f) { return t.GetField(f, kFclAll).GetValue(o); }
        static void FclSet(object o, Type t, string f, object v) { t.GetField(f, kFclAll).SetValue(o, v); }
        static Delegate FclFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFclAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FclMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFclAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFclSims = new Sim[2];
        static Lot sFclClub;
        static GroupingSituation sFclGroup;
        static int sFclLevel = -1;
        static Vector3 sFclBack;
        static bool sFclBug;
        static string sFclWhat;
        delegate bool FclVisitFn(Sim a, Lot target, bool isAutonomous);
        delegate void FclReactFn(Sim actor, ReactionBroadcaster broadcaster);
        delegate void FclPickFn(ref InteractionInstanceParameters p, out List<Sims3.UI.ObjectPicker.TabInfo> tabs, out List<Sims3.UI.ObjectPicker.HeaderInfo> heads, out int rows);

        static Type FclMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        // This NPC counts as a Sim of the player; null: none does.
        static void FclTest(Sim s)
        {
            List<Sim> l = (List<Sim>)FclMod().GetField("sClbTest", kFclAll).GetValue(null);
            if (s == null) l.Clear(); else l.Add(s);
        }

        static object FclRun(Args a, int part)
        {
            RequireLive();
            string sw = kFclSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FclUndo(); sFclSet = true; FclSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFclSet; FclUndo(); return r; }
            if (!sFclSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFclBase = (int[])c.Clone(); FclTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFclBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFclWould[part];
            int would = c[ws] - sFclBase[ws], fixd = c[ws + 1] - sFclBase[ws + 1], err = c[ws + 2] - sFclBase[ws + 2];
            bool bug;
            string detail = FclRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FclSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFclSwitch[part];
            switch (sw)
            {
                case "clubchoice":
                {
                    Lot club = null;
                    foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<VelvetRopes>().Length == 0 && l.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.SmallPark || l.IsCommunityLot && !l.IsWorldLot && l.GetObjects<VelvetRopes>().Length == 0 && l.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.BigPark) { club = l; break; }
                    if (club == null) throw new McpException("clubchoice_force: no park for the test club");
                    GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes1x1", null) as GameObject;  // any model will do
                    if (!(o is VelvetRopes)) throw new McpException("clubchoice_force: no velvet ropes (Late Night missing)");
                    sFclMade.Add(o);
                    o.SetPosition(club.GetCenterPosition());
                    o.AddToWorld();
                    FclSet(o, typeof(VelvetRopes), "mCurrentAccessLevel", Enum.ToObject(typeof(VelvetRopes).GetField("mCurrentAccessLevel", kFclAll).FieldType, 1));
                    FclSet(o, typeof(VelvetRopes), "mMinimumCelebLevel", 5u);
                    FclSet(o, typeof(VelvetRopes), "mAreRopesOutside", true);
                    FclSet(o, typeof(VelvetRopes), "mConnectsToVIPRoom", false);
                    sFclClub = club;
                    sFclSims[0] = FclPick();
                    for (List<Sim> no = new List<Sim>(); sFclSims[1] == null; )
                    {
                        no.Add(sFclSims[0]);
                        Sim s = FclPick(no.ToArray());
                        no.Add(s);
                        if (s.LotCurrent != club && s.LotHome != club && s.CelebrityManager.Level < 5 && !s.HasTrait(TraitNames.AlwaysOnTheList) && !s.IsNeighborOfPlayerWhoIsLastOneAtHome) sFclSims[1] = s;
                        else sFclSims[0] = s;
                    }
                    sFclLevel = (int)sFclSims[0].CelebrityManager.Level;
                    sFclSims[0].CelebrityManager.ForceSetLevel(5);  // somebody in town may enter, else EA's choice stays
                    FclTest(sFclSims[0]);
                    break;
                }
                case "stayout":
                {
                    sFclSims[0] = FclPick(); sFclSims[1] = FclPick(sFclSims);
                    sFclBack = sFclSims[1].Position;
                    Vector3 p = sFclSims[0].Position;
                    p.x += 2f;
                    sFclSims[1].SetPosition(p);
                    FclTest(sFclSims[0]); FclTest(sFclSims[1]);
                    sFclGroup = new GroupingSituation(sFclSims[0], sFclSims[1], false);
                    if (sFclSims[1].GetSituationOfType<GroupingSituation>() == null) throw new McpException("stayout_force: no group");
                    break;
                }
                case "groupglasses":
                {
                    sFclSims[0] = FclPick(); sFclSims[1] = FclPick(sFclSims);
                    GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.BarTray", null) as GameObject;  // any model will do; no glass on it
                    if (o == null || o.GetType().Name != "BarTray") throw new McpException("groupglasses_force: no tray");
                    sFclMade.Add(o);
                    break;
                }
                case "brawlstaff":
                {
                    sFclSims[0] = FclPick();
                    BarBrawlSituation.BarBrawlJig jig = BarBrawlSituation.BarBrawlJig.Create(sFclSims[0].Position, sFclSims[0].Level, sFclSims[0].ForwardVector);
                    if (jig == null) throw new McpException("brawlstaff_force: no fight (Late Night missing)");
                    sFclMade.Add(jig);
                    BarBrawlSituation fight = (BarBrawlSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BarBrawlSituation));
                    FclSet(fight, typeof(BarBrawlSituation), "mParticipants", new List<Sim>());
                    jig.Situation = fight;
                    break;
                }
                case "jampicker":
                {
                    sFclSims[0] = FclPick();
                    FclObj<BandInstrument>("musicalInstrumentGuitar", "pianoKeyboard");
                    break;
                }
            }
        }

        static void FclTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFclSwitch[part];
            switch (sw)
            {
                case "clubchoice":
                {
                    Sim s = sFclSims[1];
                    FclMod().GetMethod("ClbTable", kFclAll).Invoke(null, null);  // what the alarm does every hour
                    bool goes = ((FclVisitFn)Delegate.CreateDelegate(typeof(FclVisitFn), typeof(VisitCommunityLot).GetMethod("SharedVisitTests", kFclAll)))(s, sFclClub, true);  // bind-ok: static
                    if (!((FclVisitFn)Delegate.CreateDelegate(typeof(FclVisitFn), typeof(VisitCommunityLot).GetMethod("SharedVisitTests", kFclAll)))(s, sFclClub, false)) throw new McpException("clubchoice_force: the lot is refused for another reason");  // bind-ok: static
                    sFclBug = goes;
                    sFclWhat = "a club for stars of level 5, a townie of level " + s.CelebrityManager.Level + " may choose it " + goes;
                    break;
                }
                case "stayout":
                {
                    Sim leader = sFclSims[0], friend = sFclSims[1];
                    float now = SimClock.ElapsedTime(TimeUnit.Hours);
                    FclSet(leader, typeof(Sim), "mTimeOfLastUserDirectedAction", now);  // he has just had an order
                    FclSet(friend, typeof(Sim), "mTimeOfLastUserDirectedAction", now - 3f);
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Energy, CommodityKind.Bladder }) friend.Motives.SetMax(k);
                    if (friend.Motives.HasMotive(CommodityKind.Temperature)) friend.Motives.SetValue(CommodityKind.Temperature, 0f);
                    sFclBug = friend.LotCurrent.SelectableSimsCanGoHomeAutonomously(friend);
                    friend.Motives.SetValue(CommodityKind.Bladder, -80f);
                    bool need = friend.LotCurrent.SelectableSimsCanGoHomeAutonomously(friend);
                    friend.Motives.SetMax(CommodityKind.Bladder);
                    if (!need) throw new McpException("stayout_force: a Sim in need is kept here");
                    sFclWhat = "the leader of the group has just had an order, his friend may go home by himself " + sFclBug;
                    break;
                }
                case "groupglasses":
                {
                    Sim buyer = sFclSims[0], friend = sFclSims[1];
                    InteractionInstance tray = BarAdvanced.WaitWithOrderedDrink.Singleton.CreateInstance(sFclMade[0], buyer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    buyer.InteractionQueue.CancelAllInteractions();
                    if (!buyer.InteractionQueue.Add(tray)) throw new McpException("groupglasses_force: the tray was not taken");
                    FclSet(buyer.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", true);
                    try
                    {
                        if (buyer.CurrentInteraction != tray) throw new McpException("groupglasses_force: he does not hold the tray");
                        sFclBug = friend.InteractionQueue.AddNextIfPossible(BarAdvanced.WaitForOrderedDrink.Singleton.CreateInstance(buyer, friend, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                    }
                    finally { FclSet(buyer.InteractionQueue, typeof(InteractionQueue), "mIsHeadInteractionActive", false); buyer.InteractionQueue.CancelAllInteractions(); }
                    sFclWhat = "a tray without a glass for him, the member of the group is called " + sFclBug;
                    break;
                }
                case "brawlstaff":
                {
                    Sim keeper = sFclSims[0];
                    keeper.InteractionQueue.CancelAllInteractions();
                    keeper.CanIndividualSimReact = false;  // what tending the bar sets
                    try { ((FclReactFn)FclFn(typeof(FclReactFn), sFclMade[0], typeof(BarBrawlSituation.BarBrawlJig), "OnReact"))(keeper, null); }
                    finally { keeper.CanIndividualSimReact = true; }
                    bool runs = false;
                    foreach (InteractionInstance i in keeper.InteractionQueue.InteractionList) if (i.Target == sFclMade[0]) runs = true;
                    sFclBug = runs;
                    sFclWhat = "a fight breaks out, the barkeeper leaves the bar to watch " + runs;
                    break;
                }
                case "jampicker":
                {
                    Sim a = sFclSims[0];
                    IGameObject g = sFclMade.Count > 0 ? sFclMade[0] : FclObj<BandInstrument>("musicalInstrumentGuitar");
                    Type t = typeof(BandInstrument).GetNestedType("InviteToJoin", kFclAll);
                    InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFclAll | BindingFlags.DeclaredOnly).GetValue(null);
                    InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, g), a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    List<Sims3.UI.ObjectPicker.TabInfo> tabs; List<Sims3.UI.ObjectPicker.HeaderInfo> heads; int rows;
                    ((FclPickFn)FclFn(typeof(FclPickFn), d, d.GetType(), "PopulatePieMenuPicker"))(ref p, out tabs, out heads, out rows);
                    sFclBug = rows == 1;
                    sFclWhat = "invite to jam, so many Sims can be ticked at once: " + rows;
                    break;
                }
            }
        }

        static string FclRead(int part, out bool bug)
        {
            bug = sFclBug;
            return sFclWhat;
        }

        static void FclUndo()
        {
            FclTest(null);
            if (sFclGroup != null) sFclGroup.DisbandGroupingSituation();
            if (sFclLevel >= 0 && sFclSims[0] != null && !sFclSims[0].HasBeenDestroyed) sFclSims[0].CelebrityManager.ForceSetLevel((uint)sFclLevel);
            foreach (Sim s in sFclSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            if (sFclGroup != null && sFclSims[1] != null && !sFclSims[1].HasBeenDestroyed) sFclSims[1].SetPosition(sFclBack);
            foreach (GameObject g in sFclMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFclMade.Clear();
            if (sFclClub != null) FclMod().GetMethod("ClbTable", kFclAll).Invoke(null, null);
            sFclSims[0] = null; sFclSims[1] = null; sFclClub = null; sFclGroup = null; sFclLevel = -1; sFclWhat = null; sFclBug = false;
            sFclSet = false; sFclBase = null;
        }
    }
}
