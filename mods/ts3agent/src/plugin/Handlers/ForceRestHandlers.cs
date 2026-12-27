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
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/7903 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   pinballreset_force:   a pinball game cleaned up while its music plays; BROKEN = the music is not stopped.
    //   panicswimyield_force: five searches for a swimming place in a row in one task; BROKEN = no time has passed.
    // undo removes the machine.
    public static partial class Handlers
    {
        static void RegisterForceRest()
        {
            Dispatcher.Register("pinballreset_force", delegate (Args a) { return WreRun(a, 0); });
            Dispatcher.Register("panicswimyield_force", delegate (Args a) { return WreRun(a, 1); });
        }

        static readonly string[] kWreSwitch = { "pinballreset", "panicswimyield" };
        static readonly int[] kWreWould = { 67150, 67153 };
        const BindingFlags kWreAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWreBase;
        static bool sWreSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WrePick(params Sim[] not)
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
        static T WreObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWreMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            foreach (Type c in typeof(T).Assembly.GetTypes())  // by its class, on the model of a book: any model will do
            {
                if (c.IsAbstract || !typeof(T).IsAssignableFrom(c)) continue;
                T t = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, c.FullName, null) as T;
                if (t != null) { sWreMade.Add(t); return t; }
            }
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWreMade = new List<GameObject>();
        delegate void WreVoidFn();
        static object WreGet(object o, Type t, string f) { return t.GetField(f, kWreAll).GetValue(o); }
        static void WreSet(object o, Type t, string f, object v) { t.GetField(f, kWreAll).SetValue(o, v); }
        static Delegate WreFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWreAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WreMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWreAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWreSim;
        static bool sWreBug;
        static string sWreWhat;

        static object WreRun(Args a, int part)
        {
            RequireLive();
            string sw = kWreSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WreUndo(); sWreSet = true; WreSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWreSet; WreUndo(); return r; }
            if (!sWreSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 67155) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWreBase = (int[])c.Clone(); WreTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWreBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWreWould[part];
            int would = c[ws] - sWreBase[ws], fixd = c[ws + 1] - sWreBase[ws + 1], err = c[ws + 2] - sWreBase[ws + 2];
            bool bug;
            string detail = WreRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WreSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWreSwitch[part];
            switch (sw)
            {
                case "pinballreset":
                {
                    sWreSim = WrePick();
                    break;
                }
                case "panicswimyield":
                {
                    sWreSim = WrePick();
                    break;
                }
            }
        }

        static void WreTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kWreSwitch[part];
            switch (sw)
            {
                case "pinballreset":
                {
                    PinballMachine m = WreObj<PinballMachine>("pinballMachine_store", "pinballMachine");
                    Type st = typeof(PinballMachine.Play);
                    InteractionInstance i = WreMake(st, m, sWreSim);
                    ObjectSound s = new ObjectSound(m.ObjectId, "pinball_atomic_music_lp");
                    s.StartLoop();
                    WreSet(i, st, "mSoundHandle", s);
                    i.Cleanup();  // reset in the middle of a game
                    sWreBug = WreGet(i, st, "mSoundHandle") != null;
                    s.Dispose();
                    sWreWhat = "the music of a reset pinball game plays on " + sWreBug;
                    break;
                }
                case "panicswimyield":
                {
                    Vector3 at = sWreSim.Position;
                    sWreBug = true;
                    sWreWhat = "the test task did not run";
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the loop of the swimmer when no plan to the water works: it asks and asks
                        long t = SimClock.CurrentTicks;
                        Vector3 to = at;
                        for (int n = 0; n < 5; n++) World.FindNearbyPointToSwimTo(at, 40f, 1f, ref to);
                        sWreBug = SimClock.CurrentTicks == t;
                        sWreWhat = "five empty passes take no time " + sWreBug;
                    }));
                    break;
                }
            }
        }

        static string WreRead(int part, out bool bug)
        {
            bug = sWreBug;
            return sWreWhat;
        }

        static void WreUndo()
        {
            foreach (GameObject g in sWreMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWreMade.Clear();
            sWreSim = null; sWreBug = false; sWreWhat = null;
            sWreSet = false; sWreBase = null;
        }
    }
}
