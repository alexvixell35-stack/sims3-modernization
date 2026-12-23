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
            Dispatcher.Register("ghosthomeagain_force", delegate (Args a) { return FgnRun(a, 0); });
            Dispatcher.Register("protectedcoward_force", delegate (Args a) { return FgnRun(a, 1); });
            Dispatcher.Register("gnomehauntload_force", delegate (Args a) { return FgnRun(a, 2); });
        }

        static readonly string[] kFgnSwitch = { "ghosthomeagain", "protectedcoward", "gnomehauntload" };
        static readonly int[] kFgnWould = { 113500, 113503, 113506 };
        const BindingFlags kFgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFgnBase;
        static bool sFgnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FgnPick(params Sim[] not)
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

        const string kFgnName = "Nightghost";  // the test ghost is found by it again after a load
        delegate bool FgnRunFn();
        delegate void FgnHours(float hours);
        static Urnstone sFgnStone;
        static Sim sFgnSim, sFgnKeeper;
        static HauntedGnome sFgnGnome;
        static bool sFgnTrait, sFgnBug;
        static int sFgnThrown;
        static string sFgnWhat;
        // ghostsleep: a second broadcaster like the ghost's own, which only counts
        static ReactionBroadcaster sFgnEar;
        static int sFgnAsleep, sFgnAwake;
        static Sim sFgnSleeper;

        static object FgnGet(object o, Type t, string f) { return t.GetField(f, kFgnAll).GetValue(o); }
        static Delegate FgnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFgnAll)); }  // bind-ok: EA's concrete methods
        static AlarmHandle FgnAlarm(Urnstone s) { return (AlarmHandle)FgnGet(s, typeof(Urnstone), "mGhostAlarm"); }
        static float FgnLeft(HauntedGnome g) { return g.GetTimeLeft((AlarmHandle)FgnGet(g, typeof(HauntedGnome), "mGhostAlarm"), TimeUnit.Hours); }
        static void FgnWait(HauntedGnome g, float hours) { ((FgnHours)FgnFn(typeof(FgnHours), g, typeof(HauntedGnome), "CreateGhostSpawnAlarm"))(hours); }
        static InteractionInstance FgnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFgnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // A dead Sim made for the test, his grave and his ghost, called the way EA calls him.
        static void FgnGhost(Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test"; d.LastName = kFgnName;
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            sFgnStone = Urnstone.CreateGrave(d, false, true);
            if (sFgnStone == null || !GlobalFunctions.PlaceAtGoodLocation(sFgnStone, new World.FindGoodLocationParams(at), false)) throw new McpException("no grave, or no place for it");
            if (!sFgnStone.GhostSpawn(true) || sFgnStone.MyGhost == null) throw new McpException("the ghost did not come out");
        }

        static void FgnGnome(float hours)
        {
            foreach (string n in new string[] { "HauntedGnome", "magicGnomeHaunted" })
            {
                IGameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP7);
                sFgnGnome = g as HauntedGnome;
                if (sFgnGnome != null) break;
                if (g != null) g.Destroy();
            }
            if (sFgnGnome == null) sFgnGnome = GlobalFunctions.CreateObjectOutOfWorld("MagicGnome", "Sims3.Gameplay.Objects.Environment.HauntedGnome", null) as HauntedGnome;
            if (sFgnGnome == null) throw new McpException("no haunted gnome (Supernatural is not installed)");
            if (!GlobalFunctions.PlaceAtGoodLocation(sFgnGnome, new World.FindGoodLocationParams(Sim.ActiveActor.Position), false)) throw new McpException("no place for the gnome");
            FgnWait(sFgnGnome, hours);
        }

        // Steps around a real save and load, and the ghostsleep count.
        static object FgnDo(string what, Dictionary<string, object> r)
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
                FgnGhost(Sim.ActiveActor.Position);
                AlarmManager.Global.RemoveAlarm(FgnAlarm(sFgnStone));  // as after a call home that a reset swallowed
                FgnGnome(3f);
                r["ghost_minutes"] = AlarmManager.Global.GetTimeLeft(FgnAlarm(sFgnStone), TimeUnit.Minutes);
                r["gnome_hours"] = FgnLeft(sFgnGnome);
                return r;
            }
            if (what == "census")
            {
                // The old references are dead after a load.
                Urnstone stone = FgnFind();
                if (stone == null || stone.MyGhost == null) throw new McpException("the test ghost is not in the save");
                float home = AlarmManager.Global.GetTimeLeft(FgnAlarm(stone), TimeUnit.Hours), best = float.MaxValue;
                foreach (HauntedGnome g in Sims3.Gameplay.Queries.GetObjects<HauntedGnome>()) { float l = FgnLeft(g); if (l > 0f && l < best) best = l; }
                bool gnome = best <= 3.1f;
                r["line"] = "ghostnights census (switch " + (ModOn("ghosthomeagain") == true && ModOn("gnomehauntload") == true ? "on" : "off") + "): the ghost goes home in " + home.ToString("0.0")
                    + " hours (0.0 = never), the gnome's ghost comes in " + (best == float.MaxValue ? "no" : best.ToString("0.0")) + " hours; verdict: " + (home <= 0f && !gnome ? "BROKEN" : home > 0f && gnome ? "FIXED" : "NOBUG");
                return r;
            }
            if (what == "sleepset")
            {
                FgnUndo(); sFgnSet = true;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.IsSleeping && s.IsHuman && s.SimDescription.ChildOrAbove && s.InWorld && !s.SimDescription.IsGhost && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && (sFgnSleeper == null || s.IsSelectable && !sFgnSleeper.IsSelectable)) sFgnSleeper = s;
                r["ready"] = sFgnSleeper != null;
                if (sFgnSleeper == null) return r;
                FgnGhost(sFgnSleeper.Position);
                Sim ghost = sFgnStone.MyGhost;
                ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(Urnstone).GetProperty("ReactToGhostBroadcastParams", kFgnAll).GetValue(sFgnStone, null);
                sFgnEar = new ReactionBroadcaster(ghost, p, FgnHeard);
                r["same_room"] = ghost.RoomId == sFgnSleeper.RoomId && ghost.LotCurrent == sFgnSleeper.LotCurrent;
                r["metres"] = (ghost.Position - sFgnSleeper.Position).Length();
                return r;
            }
            if (what == "sleepread")
            {
                if (sFgnSleeper == null || sFgnStone == null || sFgnStone.MyGhost == null) throw new McpException("no sleeper or no ghost (run sleepset first)");
                Sim g = sFgnStone.MyGhost;
                r["line"] = "ghostsleep count: calls for sleeping Sims " + sFgnAsleep + ", for Sims awake " + sFgnAwake + "; the sleeper reacted " + (g.SimsReactedToGhost != null && g.SimsReactedToGhost.Contains(sFgnSleeper))
                    + ", still asleep " + sFgnSleeper.IsSleeping + ", same room as the ghost " + (g.RoomId == sFgnSleeper.RoomId && g.LotCurrent == sFgnSleeper.LotCurrent) + ", " + (g.Position - sFgnSleeper.Position).Length().ToString("0.0") + " m";
                return r;
            }
            throw new McpException("op do: what = cansave|saveset|census|sleepset|sleepread");
        }

        static void FgnHeard(Sim s, ReactionBroadcaster b)
        {
            if (s != null && s.IsSleeping) sFgnAsleep++;
            else sFgnAwake++;
        }

        static Urnstone FgnFind()
        {
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>()) if (u.DeadSimsDescription != null && u.DeadSimsDescription.LastName == kFgnName) return u;
            return null;
        }

        static object FgnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFgnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FgnUndo(); sFgnSet = true; FgnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFgnSet; FgnUndo(); return r; }
            if (!sFgnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113508) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFgnBase = (int[])c.Clone(); FgnTrigger(part, r); return r; }
            if (op == "do") return FgnDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFgnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFgnWould[part];
            int would = c[ws] - sFgnBase[ws], fixd = c[ws + 1] - sFgnBase[ws + 1], err = c[ws + 2] - sFgnBase[ws + 2];
            bool bug;
            string detail = FgnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FgnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "ghosthomeagain":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    FgnGhost(Sim.ActiveActor.Position);
                    break;
                }
                case "protectedcoward":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    sFgnSim = FgnPick();
                    sFgnKeeper = FgnPick(sFgnSim);
                    FgnGhost(sFgnSim.Position);
                    if (!GlobalFunctions.PlaceAtGoodLocation(sFgnKeeper, new World.FindGoodLocationParams(sFgnSim.Position), false)) throw new McpException("no place for the protector");
                    sFgnTrait = !sFgnSim.HasTrait(TraitNames.Coward);
                    if (sFgnTrait && !sFgnSim.TraitManager.AddElement(TraitNames.Coward)) throw new McpException("the test Sim cannot be a Coward");
                    sFgnSim.BuffManager.RemoveElement(BuffNames.Scared);
                    sFgnSim.BuffManager.AddElement(BuffNames.SomeoneToWatchOverMe, Origin.None);
                    sFgnKeeper.BuffManager.AddElement(BuffNames.PromiseToProtect, Origin.None);
                    if (!sFgnSim.BuffManager.HasElement(BuffNames.SomeoneToWatchOverMe) || !sFgnKeeper.BuffManager.HasElement(BuffNames.PromiseToProtect)) throw new McpException("no promise of protection (moodlet refused)");
                    break;
                }
                case "gnomehauntload":
                {
                    if (Sim.ActiveActor == null) throw new McpException("no active Sim");
                    FgnGnome(3f);
                    r["left_hours"] = FgnLeft(sFgnGnome);
                    break;
                }
            }
        }

        static void FgnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFgnSwitch[part];
            switch (sw)
            {
                case "ghosthomeagain":
                {
                    Sim g = sFgnStone.MyGhost;
                    if (g == null) throw new McpException("the ghost is gone");
                    sFgnStone.RemoveAlarm(FgnAlarm(sFgnStone));
                    AlarmManager.Global.RemoveAlarm(FgnAlarm(sFgnStone));
                    sFgnStone.AlarmCallbackReturnToGrave();
                    bool asked = g.InteractionQueue.HasInteractionOfType(Urnstone.ReturnToGrave.Singleton);
                    g.SetObjectToReset();
                    if (!asked) throw new McpException("the call home did not reach the ghost's queue");
                    r["left_minutes"] = AlarmManager.Global.GetTimeLeft(FgnAlarm(sFgnStone), TimeUnit.Minutes);
                    break;
                }
                case "protectedcoward":
                {
                    if (sFgnSim.LotCurrent != sFgnKeeper.LotCurrent) throw new McpException("the protector is on another lot");
                    sFgnSim.InteractionQueue.CancelAllInteractions();
                    System.Collections.IDictionary calm = FgnGet(null, typeof(GhostHunter.ReactToAngryGhost), "sReactionsToAngryGhosts") as System.Collections.IDictionary;
                    if (calm != null) calm.Remove(sFgnSim.SimDescription.SimDescriptionId);
                    sFgnStone.MyGhost.SimsReactedToGhost.Remove(sFgnSim);
                    sFgnThrown = 0;
                    Type[] kinds = { typeof(Sim.GhostReaction), typeof(OccultMummy.MummyReaction), typeof(GhostHunter.ReactToAngryGhost) };
                    foreach (Type t in kinds)
                    {
                        InteractionInstance i = FgnMake(t, sFgnStone.MyGhost, sFgnSim);
                        if (ModOn("protectedcoward") == true) { sFgnSim.InteractionQueue.Add(i); continue; }
                        // The error comes before the first animation, so EA's method can be called from here.
                        try { ((FgnRunFn)FgnFn(typeof(FgnRunFn), i, t, "Run"))(); } catch (NullReferenceException) { sFgnThrown++; }
                        i.EndCommodityUpdates(false);
                    }
                    r["thrown"] = sFgnThrown;
                    break;
                }
                case "gnomehauntload":
                {
                    sFgnGnome.OnLoad();
                    float load = FgnLeft(sFgnGnome);
                    FgnWait(sFgnGnome, 3f);
                    sFgnGnome.SetObjectToReset();
                    float reset = FgnLeft(sFgnGnome);
                    bool one = load > 3.1f || load < 2.8f, two = reset > 3.1f || reset < 2.8f;
                    sFgnBug = one && two;
                    sFgnWhat = "a gnome with 3 hours of its wait left: after its load " + load.ToString("0.0") + " hours, after a reset " + reset.ToString("0.0") + " hours (0.0 = no wait at all)";
                    if (one != two) throw new McpException("only one of the two is right: " + sFgnWhat);
                    break;
                }
            }
        }

        static string FgnRead(int part, out bool bug)
        {
            string sw = kFgnSwitch[part];
            if (sw == "ghosthomeagain")
            {
                bool still = sFgnStone.MyGhost != null;
                float left = AlarmManager.Global.GetTimeLeft(FgnAlarm(sFgnStone), TimeUnit.Minutes);
                bug = still && left <= 0f;
                return "a ghost reset right after his call home, some time later: still out " + still + ", next call home in " + left.ToString("0") + " minutes (0 = never)";
            }
            if (sw == "protectedcoward")
            {
                bool reacted = sFgnStone.MyGhost != null && sFgnStone.MyGhost.SimsReactedToGhost.Contains(sFgnSim), scared = sFgnSim.BuffManager.HasElement(BuffNames.Scared);
                bug = sFgnThrown == 3;
                return "a Coward under protection meets a ghost, a mummy and an angry ghost: script errors " + sFgnThrown + ", noticed the ghost " + reacted + ", Scared " + scared;
            }
            bug = sFgnBug;
            return sFgnWhat;
        }

        static void FgnUndo()
        {
            if (sFgnEar != null) sFgnEar.Dispose();
            sFgnEar = null; sFgnAsleep = 0; sFgnAwake = 0; sFgnSleeper = null;
            if (sFgnSim != null && !sFgnSim.HasBeenDestroyed)
            {
                sFgnSim.BuffManager.RemoveElement(BuffNames.SomeoneToWatchOverMe);
                if (sFgnTrait) sFgnSim.TraitManager.RemoveElement(TraitNames.Coward);
            }
            if (sFgnKeeper != null && !sFgnKeeper.HasBeenDestroyed) sFgnKeeper.BuffManager.RemoveElement(BuffNames.PromiseToProtect);
            for (Urnstone u = FgnFind(); u != null; u = FgnFind())
            {
                SimDescription d = u.DeadSimsDescription;
                Sim g = d.CreatedSim;
                if (d.Household != null) d.Household.Remove(d);
                if (g != null) g.Destroy();
                u.Destroy();  // disposes the description too
                if (!u.HasBeenDestroyed) break;
            }
            if (sFgnGnome != null && !sFgnGnome.HasBeenDestroyed) sFgnGnome.Destroy();
            sFgnStone = null; sFgnSim = null; sFgnKeeper = null; sFgnGnome = null; sFgnTrait = false; sFgnBug = false; sFgnThrown = 0; sFgnWhat = null;
            sFgnSet = false; sFgnBase = null;
        }
    }
}
