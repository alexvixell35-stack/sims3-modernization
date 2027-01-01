using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/7900 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each step builds the state of one switch and runs EA's own method on it; the note of the repro says what BROKEN means.
    // undo ends the test session and puts the celebrity level back; relationships changed by the test stay (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceCeleb()
        {
            Dispatcher.Register("autographload_force", delegate (Args a) { return WceRun(a, 0); });
            Dispatcher.Register("postloadeach_force", delegate (Args a) { return WceRun(a, 1); });
            Dispatcher.Register("paparazziretry_force", delegate (Args a) { return WceRun(a, 2); });
            Dispatcher.Register("paparazzicalled_force", delegate (Args a) { return WceRun(a, 3); });
            Dispatcher.Register("disgracesides_force", delegate (Args a) { return WceRun(a, 4); });
            Dispatcher.Register("autographrelease_force", delegate (Args a) { return WceRun(a, 5); });
            Dispatcher.Register("autographfansonly_force", delegate (Args a) { return WceRun(a, 6); });
            Dispatcher.Register("audiencehuman_force", delegate (Args a) { return WceRun(a, 7); });
            Dispatcher.Register("filmextracount_force", delegate (Args a) { return WceRun(a, 8); });
            Dispatcher.Register("starmapsell_force", delegate (Args a) { return WceRun(a, 9); });
            Dispatcher.Register("brollyield_force", delegate (Args a) { return WceRun(a, 10); });
            Dispatcher.Register("celebfriendreact_force", delegate (Args a) { return WceRun(a, 11); });
            Dispatcher.Register("freegifthome_force", delegate (Args a) { return WceRun(a, 12); });
            Dispatcher.Register("gossipnotrait_force", delegate (Args a) { return WceRun(a, 13); });
        }

        static readonly string[] kWceSwitch = { "autographload", "postloadeach", "paparazziretry", "paparazzicalled", "disgracesides", "autographrelease", "autographfansonly", "audiencehuman", "filmextracount", "starmapsell", "brollyield", "celebfriendreact", "freegifthome", "gossipnotrait" };
        static readonly int[] kWceWould = { 67000, 67003, 67006, 67009, 67012, 67015, 67018, 67021, 67024, 67027, 67030, 67033, 67036, 67039 };
        const BindingFlags kWceAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWceBase;
        static bool sWceSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WcePick(params Sim[] not)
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
        static T WceObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWceMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWceMade = new List<GameObject>();
        delegate void WceVoidFn();
        static object WceGet(object o, Type t, string f) { return t.GetField(f, kWceAll).GetValue(o); }
        static void WceSet(object o, Type t, string f, object v) { t.GetField(f, kWceAll).SetValue(o, v); }
        static Delegate WceFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWceAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WceMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWceAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate ListenerAction WceListenFn(Event e);
        delegate void WceFailFn(Sim s, float x);
        delegate float WceChanceFn(Sim s, out bool ep3);
        delegate bool WceLearnFn(Sim a, Sim b, Sim c, out ThumbnailKey k);
        static Sim sWceSim, sWceB;
        static Situation sWceSit;
        static bool sWceBug;
        static uint? sWceLevel;
        static string sWceWhat;

        static object WceNew(Type t) { return Activator.CreateInstance(t, true); }
        static bool WceThrows(WceVoidFn f)
        {
            try { f(); return false; }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }
        }
        static RabbitHole WceHole()
        {
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != null && h.InWorld && h.LotCurrent != null && h.RabbitHoleProxy == h) return h;
            throw new McpException("no rabbit hole");
        }
        // an autograph session that has not begun and has brought no fans
        static void WceSession()
        {
            AutographSessionSituation s = (AutographSessionSituation)WceNew(typeof(AutographSessionSituation));
            s.Autographer = sWceSim;
            s.RabbitHole = WceHole();
            WceSet(s, typeof(RootSituation), "mLot", s.RabbitHole.LotCurrent);
            sWceSim.AssignRole(s);
            sWceSit = s;
        }

        static object WceRun(Args a, int part)
        {
            RequireLive();
            string sw = kWceSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WceUndo(); sWceSet = true; WceSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWceSet; WceUndo(); return r; }
            if (sw == "audiencehuman" && op == "childsetup") { WceUndo(); WceChildSetup(); r["made"] = sWceCast.Count; return r; }
            if (sw == "audiencehuman" && op == "child") { r["line"] = WceChildCase(); return r; }
            if (!sWceSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 67041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWceBase = (int[])c.Clone(); WceTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWceBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWceWould[part];
            int would = c[ws] - sWceBase[ws], fixd = c[ws + 1] - sWceBase[ws + 1], err = c[ws + 2] - sWceBase[ws + 2];
            bool bug;
            string detail = WceRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WceSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWceSwitch[part];
            switch (sw)
            {
                case "paparazziretry":
                {
                    sWceSim = WcePick();
                    List<Sim> no = new List<Sim>(new Sim[] { sWceSim });
                    for (sWceB = WcePick(no.ToArray()); sWceB.SimDescription.IsCelebrity; sWceB = WcePick(no.ToArray())) no.Add(sWceB);
                    break;
                }
                case "paparazzicalled":
                {
                    sWceSim = WcePick();
                    List<Sim> no = new List<Sim>(new Sim[] { sWceSim });
                    for (sWceB = WcePick(no.ToArray()); sWceB.LotCurrent == sWceSim.LotCurrent; sWceB = WcePick(no.ToArray())) no.Add(sWceB);
                    break;
                }
                case "disgracesides":
                {
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.SimDescription.TeenOrAbove && s.CelebrityManager != null) { sWceSim = s; break; }
                    if (sWceSim == null) throw new McpException("disgracesides_force: no household human");
                    List<Sim> no = new List<Sim>();
                    for (int n = 0; n < 60 && sWceB == null; n++)
                    {
                        Sim o = WcePick(no.ToArray());
                        no.Add(o);
                        Relationship rel = Relationship.Get(o, sWceSim, true);
                        if (rel != null && rel.SimDescriptionB == sWceSim.SimDescription) sWceB = o;
                    }
                    if (sWceB == null) throw new McpException("disgracesides_force: no relationship with the household Sim on side B");
                    sWceLevel = (uint)WceGet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel");
                    if (sWceLevel == 0) WceSet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel", 1u);
                    break;
                }
                case "autographrelease":
                {
                    sWceSim = WcePick();
                    sWceB = WcePick(sWceSim);
                    WceSession();
                    break;
                }
                case "autographfansonly":
                {
                    sWceSim = WcePick();
                    sWceB = WcePick(sWceSim);
                    WceSession();
                    break;
                }
                case "audiencehuman":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.InteractionQueue != null && (!s.IsHuman || s.SimDescription.ToddlerOrBelow) && LotManager.Actors.Contains(s)) { sWceSim = s; break; }
                    if (sWceSim == null) throw new McpException("audiencehuman_force: no pet or toddler in town");
                    sWceSim.InteractionQueue.CancelAllInteractions();
                    break;
                }
                case "filmextracount":
                {
                    sWceSim = WcePick();
                    break;
                }
                case "brollyield":
                {
                    sWceSim = WcePick();
                    break;
                }
                case "celebfriendreact":
                {
                    sWceSim = WcePick();
                    sWceB = WcePick(sWceSim);
                    sWceLevel = (uint)WceGet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel");
                    WceSet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel", 3u);
                    Relationship rel = Relationship.Get(sWceSim, sWceB, true);
                    rel.LTR.UpdateLiking(200f);
                    rel.LTR.ForceChangeState(LongTermRelationshipTypes.BestFriend);
                    break;
                }
                case "freegifthome":
                {
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.CelebrityManager != null) { sWceSim = s; break; }
                    if (sWceSim == null) throw new McpException("freegifthome_force: no household human");
                    sWceLevel = (uint)WceGet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel");
                    break;
                }
            }
        }

        static void WceTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWceSwitch[part];
            switch (sw)
            {
                case "autographload":
                {
                    object o = WceNew(typeof(AutographSessionSituation));
                    sWceSit = (Situation)o;
                    sWceBug = WceThrows(delegate { ((AutographSessionSituation)o).PostLoad(); });
                    sWceWhat = "loading a session without interrupted fans throws " + sWceBug;
                    break;
                }
                case "postloadeach":
                {
                    // EA's handlers are set aside for the test: one that throws, one behind it
                    Type t = typeof(ScriptCore.LoadSaveManager);
                    object saver = t.GetField("sInstance", kWceAll).GetValue(null);
                    FieldInfo f = t.GetField("ObjectGroupsPostLoad", kWceAll);
                    object keep = f.GetValue(saver);
                    bool reached = false;
                    ObjectGroupsPostLoadHandler bad = delegate { throw new InvalidOperationException("postloadeach_force: test handler"); };
                    ObjectGroupsPostLoadHandler good = delegate { reached = true; };
                    try
                    {
                        f.SetValue(saver, Delegate.Combine(bad, good));
                        WceVoidFn call = (WceVoidFn)Delegate.CreateDelegate(typeof(WceVoidFn), t.GetMethod("OnObjectGroupsPostLoad", kWceAll));  // bind-ok: EA's static method
                        WceThrows(call);
                    }
                    finally { f.SetValue(saver, keep); }
                    sWceBug = !reached;
                    sWceWhat = "load step behind a handler that throws is skipped " + sWceBug;
                    break;
                }
                case "paparazziretry":
                {
                    RolePaparazzi role = (RolePaparazzi)WceNew(typeof(RolePaparazzi));
                    WceSet(role, typeof(Role), "mSim", sWceSim.SimDescription);
                    WceSet(role, typeof(Role), "mIsActive", true);
                    WceSet(role, typeof(RolePaparazzi), "mFollowingSimId", sWceB.SimDescription.SimDescriptionId);
                    WceSet(role, typeof(RolePaparazzi), "mTimePickedLot", SimClock.ElapsedTime(TimeUnit.Hours));
                    // SIMULATED: nobody else around him is famous for this one call, or EA lets him follow that Sim and the id changes
                    List<CelebrityManager> stars = new List<CelebrityManager>();
                    List<object> was = new List<object>();
                    foreach (Sim o in sWceSim.LotCurrent.GetSims()) if (o != sWceSim && o.SimDescription.IsCelebrity) { stars.Add(o.SimDescription.CelebrityManager); was.Add(WceGet(o.SimDescription.CelebrityManager, typeof(CelebrityManager), "mLevel")); }
                    try
                    {
                        foreach (CelebrityManager m in stars) WceSet(m, typeof(CelebrityManager), "mLevel", 0u);
                        role.SimulateRole(30f);
                    }
                    finally { for (int n = 0; n < stars.Count; n++) WceSet(stars[n], typeof(CelebrityManager), "mLevel", was[n]); }
                    sWceBug = (ulong)WceGet(role, typeof(RolePaparazzi), "mFollowingSimId") == sWceB.SimDescription.SimDescriptionId;
                    sWceWhat = "celebrity still barred with no follow queued " + sWceBug;
                    break;
                }
                case "paparazzicalled":
                {
                    RolePaparazzi.FollowCelebrity i = (RolePaparazzi.FollowCelebrity)WceMake(typeof(RolePaparazzi.FollowCelebrity), sWceB, sWceSim);
                    i.CalledToFollow = true;
                    WceSet(i, typeof(RolePaparazzi.FollowCelebrity), "mLoopTime", 1000f);
                    i.PaparazziLoopCallback(null, new InteractionInstance.LoopData());  // the two are on different lots: EA ends the follow at once
                    sWceSim.ClearExitReasons();
                    float t = (float)WceGet(i, typeof(RolePaparazzi.FollowCelebrity), "mLoopTime");
                    sWceBug = t > RolePaparazzi.FollowCelebrity.kFollowCelebrityTimeRangeIfCalled[1];
                    sWceWhat = "called paparazzo keeps the ordinary follow time " + sWceBug + " (" + t + ")";
                    break;
                }
                case "disgracesides":
                {
                    CelebrityManager m = sWceSim.CelebrityManager;
                    DisgracefulActionEvent e = new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, sWceSim, DisgracefulActionType.WooHooInPublic);
                    e.TargetId = sWceB.SimDescription.SimDescriptionId;
                    WceSet(m, typeof(CelebrityManager), "mDisgracefulActionQueue", new List<DisgracefulActionEvent>(new DisgracefulActionEvent[] { e }));
                    Relationship rel = Relationship.Get(sWceB, sWceSim, true);
                    float was = rel.LTR.Liking;
                    // the news costs him liking with everybody else as well: put back below
                    List<Relationship> all = new List<Relationship>(sWceSim.SocialComponent.Relationships);
                    List<float> liked = all.ConvertAll<float>(delegate (Relationship x) { return x.LTR.Liking; });
                    object count = WceGet(m, typeof(CelebrityManager), "mPubliclyDisgracedCount"), clear = WceGet(m, typeof(CelebrityManager), "mClearNameCooldown");
                    bool had = sWceSim.BuffManager.HasElement(BuffNames.PubliclyDisgraced);
                    WceSet(m, typeof(CelebrityManager), "mClearNameCooldown", 0f);
                    try
                    {
                        ((WceVoidFn)WceFn(typeof(WceVoidFn), m, typeof(CelebrityManager), "TriggerDisgrace"))();
                        sWceBug = rel.LTR.Liking < was;
                    }
                    finally
                    {
                        for (int n = 0; n < all.Count; n++) if (all[n].LTR.Liking != liked[n]) all[n].LTR.SetLiking(liked[n]);
                        WceSet(m, typeof(CelebrityManager), "mPubliclyDisgracedCount", count);
                        WceSet(m, typeof(CelebrityManager), "mClearNameCooldown", clear);
                        if (!had) sWceSim.BuffManager.RemoveElement(BuffNames.PubliclyDisgraced);
                    }
                    sWceWhat = "the partner of the scandal turns on the star " + sWceBug;
                    break;
                }
                case "autographrelease":
                {
                    AutographSessionSituation s = (AutographSessionSituation)sWceSit;
                    s.AddAutographSeeker(sWceB);
                    s.Exit();
                    bool order = false;
                    foreach (InteractionObjectPair p in sWceB.Interactions) if (p.InteractionDefinition == Sim.CancelAutographSession.Singleton) order = true;
                    sWceBug = order;
                    sWceWhat = "fan keeps the orders of the cancelled session " + order;
                    break;
                }
                case "autographfansonly":
                {
                    ((WceListenFn)WceFn(typeof(WceListenFn), sWceSit, typeof(AutographSessionSituation), "OnConversationLeft"))(new Event(EventTypeId.kLeftConversation, sWceSim, sWceB));
                    sWceBug = sWceB.InteractionQueue.Count > 0;
                    sWceWhat = "a Sim who only talked to the star is sent away " + sWceBug;
                    break;
                }
                case "audiencehuman":
                {
                    RabbitHole hole = WceHole();
                    // EA wants one Sim: is this one taken for the place, or does EA go on and ask others? Drawn last (EA asks 50 at most), it tells nothing.
                    int before = 0, after = 0, most = Math.Min(50, LotManager.Actors.Count) - 1;
                    bool asked = false;
                    for (int n = 0; n < 400 && !asked; n++)
                    {
                        before = 0;
                        hole.RouteRandomNPCSimsHere(1, false, delegate(Sim s, RabbitHole h)
                        {
                            if (asked) { after++; return false; }
                            if (s != sWceSim || before >= most) { before++; return false; }
                            asked = true;
                            return true;
                        });
                    }
                    if (!asked) throw new McpException("audiencehuman_force: the Sim was never drawn");
                    sWceSim.InteractionQueue.CancelAllInteractions();
                    sWceBug = after == 0;
                    sWceWhat = "pet or toddler takes the place of a fan " + sWceBug + " (others asked after it " + after + ")";
                    break;
                }
                case "filmextracount":
                {
                    object o = WceNew(typeof(HoldAuditionSituation));
                    sWceSit = (Situation)o;
                    WceSet(o, typeof(FilmCareerSituation), "mJobTargets", new List<Sim>(new Sim[] { sWceSim }));  // already there, so EA asks for nobody new
                    ((WceFailFn)WceFn(typeof(WceFailFn), o, typeof(FilmCareerSituation), "OnPromoteTargetRouteFail"))(sWceSim, 0f);
                    int way = (int)WceGet(o, typeof(FilmCareerSituation), "mSimsEnRoute");
                    WceSet(o, typeof(FilmCareerSituation), "mJobTargets", null);
                    sWceBug = way < 0;
                    sWceWhat = "extras on the way fewer than none " + sWceBug + " (" + way + ")";
                    break;
                }
                case "starmapsell":
                {
                    GameObject map = GlobalFunctions.CreateObjectOutOfWorld("mapToTheStarsReward", ProductVersion.EP3) as GameObject;
                    if (map == null) throw new McpException("starmapsell_force: no map (Late Night is not installed)");
                    if (!Household.ActiveHousehold.SharedFamilyInventory.Inventory.TryToAdd(map)) throw new McpException("starmapsell_force: the family inventory refused the map");
                    sWceBug = WceThrows(delegate { map.Dispose(); });
                    sWceWhat = "a map in the family inventory throws when it goes " + sWceBug;
                    if (sWceBug) Household.ActiveHousehold.SharedFamilyInventory.Inventory.RemoveByForce(map, true);
                    break;
                }
                case "brollyield":
                {
                    Type fx = null;
                    foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
                    MethodInfo arm = fx == null ? null : fx.GetMethod("BrollYieldArm");
                    if (arm == null) throw new McpException("brollyield_force: ts3fixes without BrollYieldArm");
                    Sim s = sWceSim;
                    sWceBug = true;
                    sWceWhat = "the test task did not run";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the loop of Shoot B-roll on a lot without a place: it asks and asks
                        arm.Invoke(null, new object[] { Simulator.CurrentTask, s });
                        long t = SimClock.CurrentTicks;
                        for (int n = 0; n < 5; n++) s.LotCurrent.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor, s.Position, 10f, null);
                        sWceBug = SimClock.CurrentTicks == t;
                        sWceWhat = "five empty passes take no time " + sWceBug;
                        arm.Invoke(null, new object[] { Simulator.CurrentTask, null });
                    }));
                    break;
                }
                case "celebfriendreact":
                {
                    object star = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Celebrity));
                    WceSet(star, typeof(Celebrity), "mOwner", sWceSim);
                    bool ep3;
                    float f = ((WceChanceFn)WceFn(typeof(WceChanceFn), star, typeof(Celebrity), "GetChanceOfSimReacting"))(sWceB, out ep3);
                    sWceBug = f > 0f;
                    sWceWhat = "a best friend cheers the celebrity like a stranger " + sWceBug + " (chance " + f + ")";
                    break;
                }
                case "freegifthome":
                {
                    Household h = sWceSim.Household;
                    object home = WceGet(h, typeof(Household), "mLotHome");
                    WceSet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel", 5u);
                    WceVoidFn give = (WceVoidFn)WceFn(typeof(WceVoidFn), sWceSim.CelebrityManager, typeof(CelebrityManager), "GiveFreeStuff");
                    try
                    {
                        WceSet(h, typeof(Household), "mLotHome", null);
                        for (int n = 0; n < 200 && !sWceBug; n++) sWceBug = WceThrows(give);
                    }
                    finally { WceSet(h, typeof(Household), "mLotHome", home); }
                    sWceWhat = "a gift for a celebrity without a home throws " + sWceBug;
                    break;
                }
                case "gossipnotrait":
                {
                    WceLearnFn learn = (WceLearnFn)Delegate.CreateDelegate(typeof(WceLearnFn), typeof(CelebrityManager).GetMethod("TryLearnTrait", kWceAll));  // bind-ok: EA's static method
                    List<Sim> all = new List<Sim>();
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.TeenOrAbove && s.Household != null) all.Add(s);
                    int tries = 0;
                    for (int a = 0; a + 2 < all.Count && !sWceBug; a++)
                    {
                        Sim x = all[a], y = all[a + 1], z = all[a + 2];
                        sWceBug = WceThrows(delegate { ThumbnailKey k; learn(x, y, z, out k); });
                        tries++;
                    }
                    sWceWhat = "gossip with nothing left to learn throws " + sWceBug + " (" + tries + " tries)";
                    break;
                }
            }
        }

        static string WceRead(int part, out bool bug)
        {
            bug = sWceBug;
            return sWceWhat;
        }

        // audiencehuman for the job "promote the new movie": a townie child and a grown townie, made for the test, stand on a community lot and
        // EA's own PromoteMovieSituation counts who can be given a flyer. Two steps, because EA's lot list knows them only in the next one.
        static readonly List<SimDescription> sWceCast = new List<SimDescription>();
        static Lot sWceLot;
        static void WceChildSetup()
        {
            foreach (Lot l in LotManager.AllLots) if (l != null && l.IsCommunityLot && !l.IsDivingLot && !string.IsNullOrEmpty(l.Name)) { sWceLot = l; break; }
            if (sWceLot == null) throw new McpException("setup: no community lot");
            foreach (CASAgeGenderFlags age in new CASAgeGenderFlags[] { CASAgeGenderFlags.Child, CASAgeGenderFlags.Adult })
            {
                SimDescription d = Genetics.MakeSim(age);
                if (d == null) throw new McpException("setup: the game made no Sim");
                sWceCast.Add(d);
                Household h = Household.Create(); h.Name = "Wce"; h.Add(d);
                Vector3 at = Vector3.Invalid;
                for (int i = 0; i < 40 && at == Vector3.Invalid; i++)
                {
                    Vector3 p = sWceLot.GetRandomPosition(false, true);
                    if (LotManager.GetLotAtPoint(p) == sWceLot) at = p;
                }
                if (at == Vector3.Invalid) throw new McpException("setup: no place on the lot");
                Sim s = d.Instantiate(at);
                if (s == null) throw new McpException("setup: the test Sim has no body");
                s.Autonomy.IncrementAutonomyDisabled();
            }
        }

        static string WceChildCase()
        {
            if (sWceCast.Count != 2) throw new McpException("audiencehuman_force: run op childsetup first");
            Sim child = sWceCast[0].CreatedSim, grown = sWceCast[1].CreatedSim, owner = WcePick(child, grown);
            List<Sim> here = new List<Sim>(sWceLot.GetSims());
            bool[] ok = { here.Contains(child), here.Contains(grown), child.SimDescription.Child, child.IsNPC && grown.IsNPC, !child.IsAtWork && !grown.IsAtWork };
            if (Array.IndexOf(ok, false) >= 0) throw new McpException("setup: child on the lot " + ok[0] + ", adult on the lot " + ok[1] + ", is a child " + ok[2] + ", both townies " + ok[3] + ", both free " + ok[4]);
            PromoteMovieSituation job = PromoteMovieSituation.Create(owner, sWceLot, 2, false);
            bool kid, adult;
            try { kid = job.IsInTargetsList(child); adult = job.IsInTargetsList(grown); }
            finally { job.Exit(); }
            bool? on = ModOn("audiencehuman");
            return "audiencehuman movie case (switch " + (on == false ? "off" : "on") + "): on the lot a child and an adult; the child counts for a flyer " + kid + ", the adult " + adult
                + "; verdict: " + (!adult ? "NOBUG" : kid ? "BROKEN" : "FIXED");
        }

        static void WceUndo()
        {
            foreach (SimDescription d in sWceCast)
            {
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
            sWceCast.Clear(); sWceLot = null;
            if (sWceSim != null && sWceLevel != null && sWceSim.CelebrityManager != null) WceSet(sWceSim.CelebrityManager, typeof(CelebrityManager), "mLevel", sWceLevel.Value);
            if (sWceSit != null)
            {
                LoadSaveManager.ObjectGroupsPostLoad -= sWceSit.PostLoad;
                if (sWceSim != null && !sWceSim.HasBeenDestroyed && sWceSim.Autonomy != null) sWceSim.RemoveRole(sWceSit);
                sWceSit.Dispose();
            }
            foreach (GameObject g in sWceMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWceMade.Clear();
            sWceSim = null; sWceB = null; sWceSit = null; sWceLevel = null; sWceBug = false; sWceWhat = null;
            sWceSet = false; sWceBase = null;
        }
    }
}
