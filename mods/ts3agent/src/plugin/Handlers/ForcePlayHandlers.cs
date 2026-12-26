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
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/7902 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step builds the state of one switch and runs EA's own method on it; the note of the repro says what BROKEN means.
    // undo removes the objects and the test situation; skills given to the NPCs for the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForcePlay()
        {
            Dispatcher.Register("serenadepiano_force", delegate (Args a) { return WplRun(a, 0); });
            Dispatcher.Register("jamownkeep_force", delegate (Args a) { return WplRun(a, 1); });
            Dispatcher.Register("bandgone_force", delegate (Args a) { return WplRun(a, 2); });
            Dispatcher.Register("resetusers_force", delegate (Args a) { return WplRun(a, 3); });
            Dispatcher.Register("gamespectator_force", delegate (Args a) { return WplRun(a, 4); });
            Dispatcher.Register("pausedbuffreset_force", delegate (Args a) { return WplRun(a, 5); });
            Dispatcher.Register("arcadefreehome_force", delegate (Args a) { return WplRun(a, 6); });
            Dispatcher.Register("dancefloornear_force", delegate (Args a) { return WplRun(a, 7); });
            Dispatcher.Register("dancemusiconce_force", delegate (Args a) { return WplRun(a, 8); });
            Dispatcher.Register("bubblewatchend_force", delegate (Args a) { return WplRun(a, 9); });
            Dispatcher.Register("lightsafterreset_force", delegate (Args a) { return WplRun(a, 10); });
            Dispatcher.Register("foosballstuck_force", delegate (Args a) { return WplRun(a, 11); });
            Dispatcher.Register("kegstandself_force", delegate (Args a) { return WplRun(a, 12); });
            Dispatcher.Register("kegstandreset_force", delegate (Args a) { return WplRun(a, 13); });
        }

        static readonly string[] kWplSwitch = { "serenadepiano", "jamownkeep", "bandgone", "resetusers", "gamespectator", "pausedbuffreset", "arcadefreehome", "dancefloornear", "dancemusiconce", "bubblewatchend", "lightsafterreset", "foosballstuck", "kegstandself", "kegstandreset" };
        static readonly int[] kWplWould = { 67100, 67103, 67106, 67109, 67112, 67115, 67118, 67121, 67124, 67127, 67130, 67133, 67136, 67139 };
        const BindingFlags kWplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWplBase;
        static bool sWplSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WplPick(params Sim[] not)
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
        static T WplObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWplMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        // By its product key as shipped (OBJD "juiceKeg", University Life): the name alone finds nothing.
        static JuiceKeg WplKeg()
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DB0AuL, 0x319E4F1Du, 0x88000000u)) as GameObject;
            JuiceKeg k = g as JuiceKeg;
            if (k != null) { sWplMade.Add(k); return k; }
            if (g != null) g.Destroy();
            return WplObj<JuiceKeg>();
        }

        static readonly List<GameObject> sWplMade = new List<GameObject>();
        delegate void WplVoidFn();
        static object WplGet(object o, Type t, string f) { return t.GetField(f, kWplAll).GetValue(o); }
        static void WplSet(object o, Type t, string f, object v) { t.GetField(f, kWplAll).SetValue(o, v); }
        static Delegate WplFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWplAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WplMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWplAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate bool WplBoolFn();
        delegate void WplEventFn(StateMachineClient smc, IEvent e);
        delegate void WplLoopFn(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate List<DanceFloor> WplNearFn(IDanceable music);
        delegate void WplMusicFn(out bool a, out bool b, out bool c);
        delegate bool WplTestFn(Sim a, ArcadeMachineBase m, bool auto, ref GreyedOutTooltipCallback tip);
        delegate void WplTeamFn(Sim actor, object team, bool sting);
        class WplEvent : IEvent
        {
            readonly uint mId;
            public WplEvent(uint id) { mId = id; }
            public uint EventId { get { return mId; } }
            public uint EventType { get { return 0; } }
            public uint EventSubType { get { return 0; } }
            public string EventMessage { get { return ""; } }
        }
        static Sim sWplSim, sWplB;
        static Situation sWplSit;
        static HotTubBase sWplTub;
        static bool sWplBug;
        static string sWplWhat;

        static object WplNew(Type t) { return Activator.CreateInstance(t, true); }
        static bool WplThrows(WplVoidFn f)
        {
            try { f(); return false; }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }

        static object WplRun(Args a, int part)
        {
            RequireLive();
            string sw = kWplSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WplUndo(); sWplSet = true; WplSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWplSet; WplUndo(); return r; }
            if (!sWplSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 67141) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWplBase = (int[])c.Clone(); WplTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWplBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWplWould[part];
            int would = c[ws] - sWplBase[ws], fixd = c[ws + 1] - sWplBase[ws + 1], err = c[ws + 2] - sWplBase[ws + 2];
            bool bug;
            string detail = WplRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WplSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWplSwitch[part];
            switch (sw)
            {
                case "serenadepiano":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "bandgone":
                {
                    sWplSim = WplPick();
                    sWplB = WplPick(sWplSim);
                    break;
                }
                case "resetusers":
                {
                    sWplSim = WplPick();
                    sWplB = WplPick(sWplSim);
                    break;
                }
                case "gamespectator":
                {
                    sWplSim = WplPick();
                    sWplB = WplPick(sWplSim);
                    break;
                }
                case "pausedbuffreset":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "arcadefreehome":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "bubblewatchend":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "foosballstuck":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "kegstandself":
                {
                    sWplSim = WplPick();
                    break;
                }
                case "kegstandreset":
                {
                    sWplSim = WplPick();
                    break;
                }
            }
        }

        static void WplTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWplSwitch[part];
            switch (sw)
            {
                case "serenadepiano":
                {
                    Type st = typeof(BandInstrument).GetNestedType("Serenade", kWplAll);
                    Sims3.Gameplay.Objects.HobbiesSkills.Piano piano = WplObj<Sims3.Gameplay.Objects.HobbiesSkills.Piano>("pianoKeyboard", "pianoGrand", "piano");
                    InteractionInstance i = WplMake(st, sWplSim, sWplSim);
                    WplSet(i, st, "InstrumentToUse", piano);  // no jig, as with every piano
                    StateMachineClient none = null;
                    WplEventFn f = (WplEventFn)WplFn(typeof(WplEventFn), i, st, "SoundControl");
                    sWplBug = WplThrows(delegate { f(none, new WplEvent(101u)); });
                    sWplWhat = "the serenade at a piano throws at its sound event " + sWplBug;
                    break;
                }
                case "jamownkeep":
                {
                    throw new McpException("jamownkeep_force: no forced case, see docs/7902");
                    break;
                }
                case "bandgone":
                {
                    RockBand r1 = (RockBand)sWplSim.SkillManager.AddElement(SkillNames.RockBand);
                    r1.AddBandMember(sWplB.SimDescription);
                    RockBandInfo info = (RockBandInfo)WplGet(r1, typeof(RockBand), "mBandInfo");
                    info.AddBandMember(0x1234567890ul);  // a Sim the game has no record of
                    info.AddBandMember(0x1234567891ul);
                    sWplBug = r1.IsBandFull();
                    sWplWhat = "a band with two members who are gone is full " + sWplBug;
                    r1.RemoveOwnerFromBand();
                    break;
                }
                case "resetusers":
                {
                    Shuffleboard t = WplObj<Shuffleboard>("shuffleboard", "Shuffleboard", "tableShuffleboard");

                    t.ActorsUsingMe.Add(sWplSim);
                    t.ActorsUsingMe.Add(sWplB);
                    t.Quit(sWplSim);  // no team, as after a reset
                    sWplBug = t.ActorsUsingMe.Contains(sWplSim);
                    t.ActorsUsingMe.Clear();
                    sWplWhat = "a player who has left still counts as a user " + sWplBug;
                    break;
                }
                case "gamespectator":
                {
                    Shuffleboard t = WplObj<Shuffleboard>("shuffleboard", "Shuffleboard", "tableShuffleboard");

                    Type tt = typeof(Shuffleboard).GetNestedType("Team", kWplAll);
                    object team = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(tt);
                    WplSet(team, tt, "Sims", new List<Sim>(new Sim[] { sWplSim }));
                    System.Collections.IList teams = (System.Collections.IList)Activator.CreateInstance(typeof(Shuffleboard).GetField("mTeams", kWplAll).FieldType);
                    teams.Add(team);
                    WplSet(t, typeof(Shuffleboard), "mTeams", teams);
                    t.ReferenceList.Add(sWplSim);
                    t.ReferenceList.Add(sWplB);  // watches
                    bool lost = false;
                    Sim b = sWplB;
                    EventListener l = EventTracker.AddListener(EventTypeId.kGameLost, delegate(Event e) { if (e.Actor == b) lost = true; return ListenerAction.Keep; });
                    try { ((WplTeamFn)Delegate.CreateDelegate(typeof(WplTeamFn), t, typeof(Shuffleboard).GetMethod("SendGameEvents", kWplAll)))(sWplSim, team, false); }  // bind-ok: hooked, and DynamicInvoke is MethodInfo.Invoke (TargetException); this overload checks no argument types, so object stands for the private Team
                    finally { EventTracker.RemoveListener(l); t.ReferenceList.Clear(); WplSet(t, typeof(Shuffleboard), "mTeams", null); }
                    sWplBug = lost;
                    sWplWhat = "a watcher has lost the game " + lost;
                    break;
                }
                case "pausedbuffreset":
                {
                    Type st = typeof(BubbleBar).GetNestedType("BlowBubbles", kWplAll);
                    BubbleBar bar = WplObj<BubbleBar>("bubbleBar", "BubbleBar");
                    InteractionInstance i = WplMake(st, bar, sWplSim);
                    sWplSim.BuffManager.AddElementPaused(BuffNames.MintyBreath, Origin.FromBubbleBar);
                    WplSet(i, st, "mBuffName", BuffNames.MintyBreath);
                    i.Cleanup();
                    BuffInstance bi = sWplSim.BuffManager.GetElement(BuffNames.MintyBreath);
                    if (bi == null) throw new McpException("pausedbuffreset_force: no moodlet");
                    sWplBug = bi.mTimeoutPaused;
                    sWplSim.BuffManager.RemoveElement(BuffNames.MintyBreath);
                    sWplWhat = "the bubble moodlet never runs out " + sWplBug;
                    break;
                }
                case "arcadefreehome":
                {
                    ArcadeMachineBase m = WplObj<ArcadeMachineBase>("arcadeMachine", "arcadeMachineClassic", "ArcadeMachine");
                    Lot home = null;
                    foreach (Lot l in LotManager.AllLots) if (l.IsResidentialLot && l.Household != null) { home = l; break; }
                    WplSet(m, typeof(GameObject), "mLotCurrent", home);
                    int had = sWplSim.FamilyFunds;
                    sWplSim.Household.SetFamilyFunds(0);
                    InteractionInstance i = WplMake(typeof(ArcadeMachineBase).GetNestedType("PlayGame", kWplAll), m, sWplSim);
                    Type d = i.InteractionDefinition.GetType();
                    object[] a = { sWplSim, m, false, null };
                    WplTestFn test = (WplTestFn)WplFn(typeof(WplTestFn), i.InteractionDefinition, d, "Test");
                    GreyedOutTooltipCallback tip = null;
                    try { sWplBug = !test(sWplSim, m, false, ref tip); }
                    finally { sWplSim.Household.SetFamilyFunds(had); }
                    sWplWhat = "the free arcade machine at home is refused for want of money " + sWplBug;
                    break;
                }
                case "dancefloornear":
                {
                    // EA's comparison needs two floors in a room with music; the first room that has them
                    sWplWhat = null;
                    foreach (DanceFloor f in Sims3.Gameplay.Queries.GetObjects<DanceFloor>())
                        foreach (IDanceable music in f.LotCurrent.GetObjectsInRoom<IDanceable>(f.RoomId))
                        {
                            List<DanceFloor> l = ((WplNearFn)Delegate.CreateDelegate(typeof(WplNearFn), typeof(DanceFloor).GetMethod("GetDanceFloorsNearObject", kWplAll)))(music);  // bind-ok: EA's static method
                            if (l.Count < 2) continue;
                            float best = float.MaxValue, first = (l[0].Position - music.Position).LengthSqr();
                            foreach (DanceFloor x in l) best = Math.Min(best, (x.Position - music.Position).LengthSqr());
                            sWplBug = first > best;
                            sWplWhat = "the floor next to the music does not come first " + sWplBug;
                        }
                    if (sWplWhat == null) throw new McpException("dancefloornear_force: no room with music and two dance floors");
                    break;
                }
                case "dancemusiconce":
                {
                    DanceFloor floor = null;
                    WplMusicFn f = null;
                    bool d1 = false, c1, s1;
                    foreach (DanceFloor x in Sims3.Gameplay.Queries.GetObjects<DanceFloor>())
                    {
                        foreach (Stereo st in x.LotCurrent.GetObjectsInRoom<Stereo>(x.RoomId)) st.TurnOn();
                        f = (WplMusicFn)WplFn(typeof(WplMusicFn), x, typeof(DanceFloor), "GetCanDanceOnFloor");
                        f(out d1, out c1, out s1);
                        if (d1) { floor = x; break; }
                    }
                    if (floor == null) throw new McpException("dancemusiconce_force: no dance floor with music");
                    for (int n = 0; n < 5; n++) f(out d1, out c1, out s1);
                    sWplBug = ModOn("dancemusiconce") != true;  // same answer in both arms; the counters tell who gave it
                    sWplWhat = "five dancers search the room five times " + sWplBug;
                    break;
                }
                case "bubblewatchend":
                {
                    Type st = typeof(BubbleBar).GetNestedType("Watch", kWplAll);
                    BubbleBar bar = WplObj<BubbleBar>("bubbleBar", "BubbleBar");
                    InteractionInstance i = ((InteractionDefinition)st.GetField("Singleton", kWplAll).GetValue(null)).CreateInstance(bar, sWplSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    sWplSim.ClearExitReasons();
                    ((WplLoopFn)WplFn(typeof(WplLoopFn), i, st, "Loop"))(null, new InteractionInstance.LoopData());
                    sWplBug = !sWplSim.HasExitReason(ExitReason.Finished);
                    sWplSim.ClearExitReasons();
                    sWplWhat = "the Sim watches an empty bubble bar on " + sWplBug;
                    break;
                }
                case "lightsafterreset":
                {
                    HotTubBase tub = WplObj<HotTubBase>("hotTub4SeatedModern", "hotTubGrotto", "HotTub4Seated");
                    FieldInfo f = typeof(HotTubBase).GetField("mTurnOnLightsAlarm", kWplAll);
                    if ((AlarmHandle)f.GetValue(tub) == AlarmHandle.kInvalidHandle) throw new McpException("lightsafterreset_force: the hot tub has lost its alarms already");
                    tub.SetObjectToReset();
                    sWplTub = tub;
                    break;
                }
                case "foosballstuck":
                {
                    FoosballTable t = WplObj<FoosballTable>("foosballTable", "FoosballTable");
                    t.NumSimsRoutingToTable = 1;  // a Sim that was reset on its way
                    t.SwitchTeamIsInProgress = true;
                    t.StopPlaying(sWplSim);
                    sWplBug = t.NumSimsRoutingToTable != 0 || t.SwitchTeamIsInProgress;
                    t.NumSimsRoutingToTable = 0;
                    t.SwitchTeamIsInProgress = false;
                    sWplWhat = "an empty table still waits for a Sim " + sWplBug;
                    break;
                }
                case "kegstandself":
                {
                    JuiceKeg keg = WplKeg();
                    keg.SetPosition(sWplSim.Position);
                    keg.AddToWorld();
                    if (JuiceKeg.GetSims(sWplSim, sWplSim.LotCurrent).Count < 2) throw new McpException("kegstandself_force: the NPC is alone, run it again");
                    InteractionDefinition d = (InteractionDefinition)typeof(JuiceKeg).GetNestedType("KegStand", kWplAll).GetField("Singleton", kWplAll).GetValue(null);
                    int self = 0;
                    for (int n = 0; n < 200; n++)
                    {
                        d.CreateInstance(keg, sWplSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                        if ((ulong)WplGet(keg, typeof(JuiceKeg), "mSimDescId") == sWplSim.SimDescription.SimDescriptionId) self++;
                    }
                    sWplBug = self > 0;
                    sWplWhat = "the Sim is its own helper " + sWplBug + " (" + self + " of 200)";
                    break;
                }
                case "kegstandreset":
                {
                    JuiceKeg keg = WplKeg();
                    Type st = typeof(JuiceKeg).GetNestedType("KegStand", kWplAll);
                    InteractionInstance i = WplMake(st, keg, sWplSim);
                    WplSet(i, st, "mTimePassed", 2f);  // reset in the middle of the stand
                    WplSet(keg, typeof(JuiceKeg), "mIsKegStandActive", true);
                    i.Cleanup();
                    sWplBug = (bool)WplGet(keg, typeof(JuiceKeg), "mIsKegStandActive");
                    sWplWhat = "the keg is busy after a reset " + sWplBug;
                    break;
                }
            }
        }

        static string WplRead(int part, out bool bug)
        {
            if (part == Array.IndexOf(kWplSwitch, "lightsafterreset") && sWplTub != null)
            {
                sWplBug = (AlarmHandle)typeof(HotTubBase).GetField("mTurnOnLightsAlarm", kWplAll).GetValue(sWplTub) == AlarmHandle.kInvalidHandle;
                sWplWhat = "the reset hot tub has lost its light alarms " + sWplBug;
            }
            bug = sWplBug;
            return sWplWhat;
        }

        static void WplUndo()
        {
            if (sWplSit != null) { LoadSaveManager.ObjectGroupsPostLoad -= sWplSit.PostLoad; sWplSit.Dispose(); }
            foreach (GameObject g in sWplMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWplMade.Clear();
            sWplSim = null; sWplB = null; sWplSit = null; sWplTub = null; sWplBug = false; sWplWhat = null;
            sWplSet = false; sWplBase = null;
        }
    }
}
