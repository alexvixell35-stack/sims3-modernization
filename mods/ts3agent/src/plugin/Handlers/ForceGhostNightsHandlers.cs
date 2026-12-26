using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12223 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The ghost, his grave and the gnome are made for the test and removed again. op do: steps for ghostnights-saveload and ghostsleep-watch.
    public static partial class Handlers
    {
        static void RegisterForceGhostNights()
        {
            Dispatcher.Register("ghosthomeagain_force", delegate (Args a) { return FgnqRun(a, 0); });
            Dispatcher.Register("protectedcoward_force", delegate (Args a) { return FgnqRun(a, 1); });
            Dispatcher.Register("gnomehauntload_force", delegate (Args a) { return FgnqRun(a, 2); });
        }

        static readonly string[] kFgnqSwitch = { "ghosthomeagain", "protectedcoward", "gnomehauntload" };
        static readonly int[] kFgnqWould = { 113500, 113503, 113506 };
        const BindingFlags kFgnqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgnqBase;
        static bool sFgnqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgnqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && !s.TraitManager.HasAnyElement(TraitNames.Brave, TraitNames.Daredevil, TraitNames.Childish, TraitNames.PartyAnimal) && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        const string kFgnqName = "Nightghost";  // the test ghost is found by it again after a load
        delegate bool FgnqRunFn();
        delegate void FgnqHours(float hours);
        static Urnstone sFgnqStone;
        static Sim sFgnqSim, sFgnqKeeper;
        static HauntedGnome sFgnqGnome;
        static bool sFgnqTrait, sFgnqBug;
        static readonly List<TraitNames> sFgnqOut = new List<TraitNames>();  // traits taken out for Coward, put back by undo
        static int sFgnqThrown, sFgnqGuarded;
        static string sFgnqWhat;
        static bool sFgnqSaved;  // the test gnome went into a save
        // ghostsleep: a second broadcaster like the ghost's own, which only counts
        static ReactionBroadcaster sFgnqEar;
        static int sFgnqAsleep, sFgnqAwake;
        static Sim sFgnqSleeper;

        static object FgnqGet(object o, Type t, string f) { return t.GetField(f, kFgnqAll).GetValue(o); }
        static Delegate FgnqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgnqAll)); }  // bind-ok: EA's concrete methods
        static AlarmHandle FgnqAlarm(Urnstone s) { return (AlarmHandle)FgnqGet(s, typeof(Urnstone), "mGhostAlarm"); }
        static float FgnqLeft(HauntedGnome g) { return g.GetTimeLeft((AlarmHandle)FgnqGet(g, typeof(HauntedGnome), "mGhostAlarm"), TimeUnit.Hours); }
        static void FgnqWait(HauntedGnome g, float hours) { ((FgnqHours)FgnqFn(typeof(FgnqHours), g, typeof(HauntedGnome), "CreateGhostSpawnAlarm"))(hours); }
        // EA's order at a load (GameObject.Init): OnLoad without a lot, then the lot, then OnStartup.
        static void FgnqReload(HauntedGnome g)
        {
            Lot lot = g.InternalLotCurrent;
            typeof(GameObject).GetField("mLotCurrent", kFgnqAll).SetValue(g, null);
            try { g.OnLoad(); }
            finally { g.InternalOnSetLotCurrent(lot); }
            g.OnStartup();
        }
        // How many calls for a ghost wait for this gnome. More than one: a saved one was left behind at a load.
        static int FgnqCalls(HauntedGnome g)
        {
            AlarmManager m = g.InternalLotCurrent == null ? AlarmManager.Global : g.InternalLotCurrent.AlarmManager;
            System.Collections.IDictionary timers = (System.Collections.IDictionary)FgnqGet(m, typeof(AlarmManager), "mTimers");
            int n = 0;
            foreach (object list in timers.Values)
                foreach (object t in (System.Collections.IEnumerable)list)
                {
                    Delegate call = t.GetType().GetField("CallBack", kFgnqAll).GetValue(t) as Delegate;
                    if (call != null && call.Target == (object)g && call.Method.Name == "SpawnGhost") n++;
                }
            return n;
        }
        static InteractionInstance FgnqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // protectedcoward: EA calls this in the Coward's own task right before Run. A queued reaction starts some time after the
        // trigger; in between the protector can leave the lot or a moodlet can go, and then nothing refuses Scared.
        static void FgnqGuard(Sim s, float x)
        {
            if (s != sFgnqSim || sFgnqKeeper == null || sFgnqKeeper.HasBeenDestroyed) return;
            try
            {
                if (sFgnqKeeper.LotCurrent != s.LotCurrent) TstgBeside(sFgnqKeeper, s, 6f);
                FgnqPromise();
                sFgnqGuarded++;
            }
            catch (McpException) { }  // the read line shows the missing start
        }

        static void FgnqPromise()
        {
            sFgnqSim.BuffManager.RemoveElement(BuffNames.Scared);
            sFgnqSim.BuffManager.AddElement(BuffNames.SomeoneToWatchOverMe, Origin.None);
            sFgnqKeeper.BuffManager.AddElement(BuffNames.PromiseToProtect, Origin.None);
            if (!sFgnqSim.BuffManager.HasElement(BuffNames.SomeoneToWatchOverMe) || !sFgnqKeeper.BuffManager.HasElement(BuffNames.PromiseToProtect)) throw new McpException("no promise of protection (moodlet refused)");
        }

        // A dead Sim made for the test, his grave and his ghost, called the way EA calls him.
        static void FgnqGhost(Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = kFgnqName;
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            sFgnqStone = Urnstone.CreateGrave(d, false, true);
            if (sFgnqStone == null || !GlobalFunctions.PlaceAtGoodLocation(sFgnqStone, new World.FindGoodLocationParams(at), false)) throw new McpException("no grave, or no place for it");
            if (!sFgnqStone.GhostSpawn(true) || sFgnqStone.MyGhost == null) throw new McpException("the ghost did not come out");
        }

        static void FgnqGnome(float hours)
        {
            foreach (string n in new string[] { "HauntedGnome", "magicGnomeHaunted" })
            {
                IGameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP7);
                sFgnqGnome = g as HauntedGnome;
                if (sFgnqGnome != null) break;
                if (g != null) g.Destroy();
            }
            if (sFgnqGnome == null) sFgnqGnome = GlobalFunctions.CreateObjectOutOfWorld("MagicGnome", "Sims3.Gameplay.Objects.Environment.HauntedGnome", null) as HauntedGnome;
            if (sFgnqGnome == null) throw new McpException("no haunted gnome (Supernatural is not installed)");
            if (!GlobalFunctions.PlaceAtGoodLocation(sFgnqGnome, new World.FindGoodLocationParams(Sim.ActiveActor.Position), false)) throw new McpException("no place for the gnome");
            FgnqWait(sFgnqGnome, hours);
        }

        // Steps around a real save and load, and the ghostsleep count.
        static object FgnqDo(string what, Dictionary<string, object> r)
        {
            if (what == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (what == "saveset")
            {
                FgnqUndo(); sFgnqSet = true;
                if (Sims3.Gameplay.Queries.GetObjects<HauntedGnome>().Length != 0) throw new McpException("setup: a haunted gnome is in this world already");
                sFgnqSaved = true;
                FgnqGhost(Sim.ActiveActor.Position);
                AlarmManager.Global.RemoveAlarm(FgnqAlarm(sFgnqStone));  // as after a call home that a reset swallowed
                FgnqGnome(3f);
                r["ghost_minutes"] = AlarmManager.Global.GetTimeLeft(FgnqAlarm(sFgnqStone), TimeUnit.Minutes);
                r["gnome_hours"] = FgnqLeft(sFgnqGnome);
                return r;
            }
            if (what == "saveread")
            {
                // The state that goes into the save, read before it.
                float left = AlarmManager.Global.GetTimeLeft(FgnqAlarm(sFgnqStone), TimeUnit.Hours), wait = FgnqLeft(sFgnqGnome);
                r["line"] = "ghostnights before the save: the ghost goes home in " + left.ToString("0.0") + " hours (0.0 = never), the gnome's ghost comes in " + wait.ToString("0.0")
                    + " hours; state " + (sFgnqStone.MyGhost != null && left <= 0f && wait > 0f && wait <= 3.1f ? "ready" : "WRONG");
                return r;
            }
            if (what == "census")
            {
                // The old references are dead after a load.
                Urnstone stone = FgnqFind();
                if (stone == null || stone.MyGhost == null) throw new McpException("the test ghost is not in the save");
                float home = AlarmManager.Global.GetTimeLeft(FgnqAlarm(stone), TimeUnit.Hours), wait = 0f;
                int calls = 0;
                foreach (HauntedGnome g in Sims3.Gameplay.Queries.GetObjects<HauntedGnome>()) { wait = FgnqLeft(g); calls += FgnqCalls(g); }  // saveset made the only one
                bool on = ModOn("ghosthomeagain") == true && ModOn("gnomehauntload") == true, kept = wait > 0f && wait <= 3.1f;
                r["line"] = "ghostnights census (switch " + (on ? "on" : "off") + "): the ghost goes home in " + home.ToString("0.0") + " hours (0.0 = never), ghost verdict: " + (home <= 0f ? "BROKEN" : on ? "FIXED" : "NOBUG")
                    + "; the gnome's ghost comes in " + wait.ToString("0.0") + " hours, calls waiting " + calls + ", gnome verdict: " + (!on ? kept ? "NOBUG" : "BROKEN" : kept && calls == 1 ? "FIXED" : "BROKEN");
                return r;
            }
            if (what == "sleepset")
            {
                FgnqUndo(); sFgnqSet = true;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.IsSleeping && s.IsHuman && s.SimDescription.ChildOrAbove && s.InWorld && !s.SimDescription.IsGhost && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && (sFgnqSleeper == null || s.IsSelectable && !sFgnqSleeper.IsSelectable)) sFgnqSleeper = s;
                r["ready"] = sFgnqSleeper != null;
                if (sFgnqSleeper == null) return r;
                FgnqGhost(sFgnqSleeper.Position);
                Sim ghost = sFgnqStone.MyGhost;
                ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(Urnstone).GetProperty("ReactToGhostBroadcastParams", kFgnqAll).GetValue(sFgnqStone, null);
                sFgnqEar = new ReactionBroadcaster(ghost, p, FgnqHeard);
                r["same_room"] = ghost.RoomId == sFgnqSleeper.RoomId && ghost.LotCurrent == sFgnqSleeper.LotCurrent;
                r["metres"] = (ghost.Position - sFgnqSleeper.Position).Length();
                return r;
            }
            if (what == "sleepread")
            {
                if (sFgnqSleeper == null || sFgnqStone == null || sFgnqStone.MyGhost == null) throw new McpException("no sleeper or no ghost (run sleepset first)");
                Sim g = sFgnqStone.MyGhost;
                r["line"] = "ghostsleep count: calls for sleeping Sims " + sFgnqAsleep + ", for Sims awake " + sFgnqAwake + "; the sleeper reacted " + (g.SimsReactedToGhost != null && g.SimsReactedToGhost.Contains(sFgnqSleeper))
                    + ", still asleep " + sFgnqSleeper.IsSleeping + ", same room as the ghost " + (g.RoomId == sFgnqSleeper.RoomId && g.LotCurrent == sFgnqSleeper.LotCurrent) + ", " + (g.Position - sFgnqSleeper.Position).Length().ToString("0.0") + " m";
                return r;
            }
            throw new McpException("op do: what = cansave|saveset|census|sleepset|sleepread");
        }

        static void FgnqHeard(Sim s, ReactionBroadcaster b)
        {
            if (s != null && s.IsSleeping) sFgnqAsleep++;
            else sFgnqAwake++;
        }

        static Urnstone FgnqFind()
        {
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>()) if (u.DeadSimsDescription != null && u.DeadSimsDescription.LastName == kFgnqName) return u;
            return null;
        }

        static object FgnqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgnqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgnqUndo(); sFgnqSet = true; FgnqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgnqSet; FgnqUndo(); return r; }
            if (!sFgnqSet && (op != "do" || a.Str("what") == "sleepread")) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113508) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgnqBase = (int[])c.Clone(); FgnqTrigger(part, r); return r; }
            if (op == "do") return FgnqDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFgnqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgnqWould[part];
            int would = c[ws] - sFgnqBase[ws], fixd = c[ws + 1] - sFgnqBase[ws + 1], err = c[ws + 2] - sFgnqBase[ws + 2];
            bool bug;
            string detail = FgnqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Makes room for Coward: traits that exclude it go, then one more when all places are taken.
        static void FgnqRoom(Sim s)
        {
            TraitManager t = s.TraitManager;
            Trait x;
            while (t.IsConflictingTrait(TraitNames.Coward, out x) && FgnqTake(t, x)) { }
            while (t.TraitsMaxed())
            {
                x = null;
                foreach (Trait y in t.List) if (y.IsVisible && !y.IsReward) x = y;
                if (x == null || !FgnqTake(t, x)) break;
            }
        }

        static bool FgnqTake(TraitManager t, Trait x)
        {
            if (!x.IsVisible || x.IsReward) return false;  // the game's own, not to be given back like the others
            TraitNames n = x.Guid;
            t.RemoveElement(n);
            if (t.HasElement(n)) return false;
            sFgnqOut.Add(n);
            return true;
        }

        static void FgnqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgnqSwitch[part];
            switch (sw)
            {
                case "ghosthomeagain":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    FgnqGhost(Sim.ActiveActor.Position);
                    break;
                }
                case "protectedcoward":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    sFgnqSim = FgnqPick();
                    sFgnqKeeper = FgnqPick(sFgnqSim);
                    // both stand still in the open until the undo: left alone, one of them walked off the lot before the trigger
                    Lot lot = sFgnqSim.LotCurrent;
                    TstgHold(sFgnqSim, true); TstgHold(sFgnqKeeper, true);
                    TstgPlace(sFgnqSim, lot);
                    TstgBeside(sFgnqKeeper, sFgnqSim, 6f);
                    FgnqGhost(sFgnqSim.Position);
                    sFgnqTrait = !sFgnqSim.HasTrait(TraitNames.Coward);
                    if (sFgnqTrait)
                    {
                        FgnqRoom(sFgnqSim);
                        if (!sFgnqSim.TraitManager.AddElement(TraitNames.Coward))
                        {
                            Trait x;
                            throw new McpException("the test Sim cannot be a Coward: excluded by another trait " + sFgnqSim.TraitManager.IsConflictingTrait(TraitNames.Coward, out x) + ", all places taken " + sFgnqSim.TraitManager.TraitsMaxed() + ", taken out " + sFgnqOut.Count);
                        }
                    }
                    FgnqPromise();
                    break;
                }
                case "gnomehauntload":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    FgnqGnome(3f);
                    r["left_hours"] = FgnqLeft(sFgnqGnome);
                    break;
                }
            }
        }

        static void FgnqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgnqSwitch[part];
            switch (sw)
            {
                case "ghosthomeagain":
                {
                    Sim g = sFgnqStone.MyGhost;
                    if (g == null) throw new McpException("the ghost is gone");
                    sFgnqStone.RemoveAlarm(FgnqAlarm(sFgnqStone));
                    AlarmManager.Global.RemoveAlarm(FgnqAlarm(sFgnqStone));
                    sFgnqStone.AlarmCallbackReturnToGrave();
                    bool asked = g.InteractionQueue.HasInteractionOfType(Urnstone.ReturnToGrave.Singleton);
                    g.SetObjectToReset();
                    if (!asked) throw new McpException("the call home did not reach the ghost's queue");
                    r["left_minutes"] = AlarmManager.Global.GetTimeLeft(FgnqAlarm(sFgnqStone), TimeUnit.Minutes);
                    break;
                }
                case "protectedcoward":
                {
                    if (sFgnqSim.LotCurrent != sFgnqKeeper.LotCurrent) TstgBeside(sFgnqKeeper, sFgnqSim, 6f);
                    if (sFgnqSim.LotCurrent != sFgnqKeeper.LotCurrent) throw new McpException("setup: the protector is on another lot, he does " + (sFgnqKeeper.CurrentInteraction == null ? "nothing" : sFgnqKeeper.CurrentInteraction.GetType().Name));
                    sFgnqSim.InteractionQueue.CancelAllInteractions();
                    System.Collections.IDictionary calm = FgnqGet(null, typeof(GhostHunter.ReactToAngryGhost), "sReactionsToAngryGhosts") as System.Collections.IDictionary;
                    if (calm != null) calm.Remove(sFgnqSim.SimDescription.SimDescriptionId);
                    sFgnqStone.MyGhost.SimsReactedToGhost.Remove(sFgnqSim);
                    FgnqPromise();
                    sFgnqThrown = 0; sFgnqGuarded = 0;
                    Type[] kinds = { typeof(Sim.GhostReaction), typeof(OccultMummy.MummyReaction), typeof(GhostHunter.ReactToAngryGhost) };
                    foreach (Type t in kinds)
                    {
                        if (ModOn("protectedcoward") == true)
                        {
                            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnqAll | BindingFlags.DeclaredOnly).GetValue(null);
                            sFgnqSim.InteractionQueue.Add(d.CreateInstanceWithCallbacks(sFgnqStone.MyGhost, sFgnqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, FgnqGuard, null, null));
                            continue;
                        }
                        InteractionInstance i = FgnqMake(t, sFgnqStone.MyGhost, sFgnqSim);
                        // The error comes before the first animation, so EA's method can be called from here.
                        try { ((FgnqRunFn)FgnqFn(typeof(FgnqRunFn), i, t, "Run"))(); } catch (NullReferenceException) { sFgnqThrown++; }
                        i.EndCommodityUpdates(false);
                    }
                    r["thrown"] = sFgnqThrown;
                    break;
                }
                case "gnomehauntload":
                {
                    FgnqReload(sFgnqGnome);
                    float load = FgnqLeft(sFgnqGnome);
                    FgnqWait(sFgnqGnome, 3f);
                    sFgnqGnome.SetObjectToReset();
                    float reset = FgnqLeft(sFgnqGnome);
                    bool one = load > 3.1f || load < 2.8f, two = reset > 3.1f || reset < 2.8f;
                    sFgnqBug = one && two;
                    sFgnqWhat = "a gnome with 3 hours of its wait left: after its load " + load.ToString("0.0") + " hours, after a reset " + reset.ToString("0.0") + " hours (0.0 = no wait at all)";
                    if (one != two) throw new McpException("only one of the two is right: " + sFgnqWhat);
                    break;
                }
            }
        }

        static string FgnqRead(int part, out bool bug)
        {
            string sw = kFgnqSwitch[part];
            if (sw == "ghosthomeagain")
            {
                bool still = sFgnqStone.MyGhost != null;
                float left = AlarmManager.Global.GetTimeLeft(FgnqAlarm(sFgnqStone), TimeUnit.Minutes);
                bug = still && left <= 0f;
                return "a ghost reset right after his call home, some time later: still out " + still + ", next call home in " + left.ToString("0") + " minutes (0 = never)";
            }
            if (sw == "protectedcoward")
            {
                bool reacted = sFgnqStone.MyGhost != null && sFgnqStone.MyGhost.SimsReactedToGhost.Contains(sFgnqSim), scared = sFgnqSim.BuffManager.HasElement(BuffNames.Scared);
                bug = sFgnqThrown == 3;
                return "a Coward under protection meets a ghost, a mummy and an angry ghost: script errors " + sFgnqThrown + ", noticed the ghost " + reacted + ", Scared " + scared + ", queued reactions started under protection " + sFgnqGuarded;
            }
            bug = sFgnqBug;
            return sFgnqWhat;
        }

        static void FgnqUndo()
        {
            TstgBack();
            if (sFgnqEar != null) sFgnqEar.Dispose();
            sFgnqEar = null; sFgnqAsleep = 0; sFgnqAwake = 0; sFgnqSleeper = null;
            if (sFgnqSim != null && !sFgnqSim.HasBeenDestroyed)
            {
                sFgnqSim.BuffManager.RemoveElement(BuffNames.SomeoneToWatchOverMe);
                if (sFgnqTrait) sFgnqSim.TraitManager.RemoveElement(TraitNames.Coward);
                foreach (TraitNames n in sFgnqOut) sFgnqSim.TraitManager.AddElement(n);
            }
            if (sFgnqKeeper != null && !sFgnqKeeper.HasBeenDestroyed) sFgnqKeeper.BuffManager.RemoveElement(BuffNames.PromiseToProtect);
            for (Urnstone u = FgnqFind(); u != null; u = FgnqFind())
            {
                SimDescription d = u.DeadSimsDescription;
                Sim g = d.CreatedSim;
                if (d.Household != null) d.Household.Remove(d);
                if (g != null) g.Destroy();
                u.Destroy();  // disposes the description too
                if (!u.HasBeenDestroyed) break;
            }
            if (sFgnqGnome != null && !sFgnqGnome.HasBeenDestroyed) sFgnqGnome.Destroy();
            // After a load the reference is dead; no other haunted gnome was here before the save.
            if (sFgnqSaved) foreach (HauntedGnome g in Sims3.Gameplay.Queries.GetObjects<HauntedGnome>()) g.Destroy();
            sFgnqSaved = false;
            sFgnqOut.Clear();
            sFgnqStone = null; sFgnqSim = null; sFgnqKeeper = null; sFgnqGnome = null; sFgnqTrait = false; sFgnqBug = false; sFgnqThrown = 0; sFgnqGuarded = 0; sFgnqWhat = null;
            sFgnqSet = false; sFgnqBase = null;
        }
    }
}
