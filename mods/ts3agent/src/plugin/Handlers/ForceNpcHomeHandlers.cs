using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Agent
{
    // Forced repros of docs/12408. SIMULATED: "trigger" prepares everything, calls EA's own method and takes everything back in one
    // call; nobody walks. "read" gives the verdict line again.
    public static partial class Handlers
    {
        static void RegisterForceNpcHome()
        {
            Dispatcher.Register("arcadewatch_force", ForceArcadeWatch);
        }

        static object ForceArcadeWatch(Args a) { RequireLive(); return NphRun(a, "arcadewatch", 119801, 119802, 119804, NphArcade); }

        const BindingFlags kNphAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Dictionary<string, string> sNphLines = new Dictionary<string, string>();

        // What was measured, whether the control held, whether the fault shows and whether it is gone.
        delegate string NphBody(out bool control, out bool good, out bool bad);

        static object NphRun(Args a, string name, int wouldAt, int fixedAt, int errorsAt, NphBody body)
        {
            string line;
            Dictionary<string, object> res = Util.Obj();
            if (a.Str("op", "read") == "read") { res["line"] = sNphLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119840) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[wouldAt], f0 = c[fixedAt], e0 = c[errorsAt];
            bool control, good, bad;
            string text = body(out control, out good, out bad);
            int errors = c[errorsAt] - e0;
            line = name + " force (switch " + (ModOn(name) == true ? "on" : "off") + "), simulated: " + text + "; control " + (control ? "ok" : "failed")
                + "; would " + (c[wouldAt] - w0) + ", fixed " + (c[fixedAt] - f0) + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && !good ? "BROKEN" : good && !bad ? "FIXED" : "UNCLEAR");
            sNphLines[name] = line;
            res["line"] = line;
            return res;
        }

        static string NphF(float f) { return f.ToString("0.00", CultureInfo.InvariantCulture); }

        // ---- arcadewatch ----
        // EA's Watch order on a machine that exists only in memory: never in the world, no script object, dropped after the call.
        static InteractionObjectPair NphWatch(GameObject machine, Type owner, string order, float passed, Sim player)
        {
            Type t = owner.GetNestedType(order, kNphAll);
            Type def = t == null ? null : t.GetNestedType("Definition", kNphAll);
            FieldInfo total = owner.GetField("mTotalGameTime", kNphAll), now = owner.GetField("mGameTimePassed", kNphAll);
            if (def == null || total == null || now == null) throw new McpException("setup: " + owner.Name + " has no " + order + " or no game time");
            total.SetValue(machine, 100f);
            now.SetValue(machine, passed);
            if (player != null) machine.ActorsUsingMe.Add(player);
            return new InteractionObjectPair((InteractionDefinition)Activator.CreateInstance(def, true), machine);
        }

        static string NphArcade(out bool control, out bool good, out bool bad)
        {
            Sim npc = null, played = Sim.ActiveActor;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && !s.IsSelectable && s != played && s.Household != null && !s.Household.IsActive) { npc = s; break; }
            if (npc == null || played == null) throw new McpException("setup: no townsperson or no active Sim");
            ScoringFunctionDelegate f = Autonomy.GetScoringFunction("WatchGameScoringFunction");
            if (f == null) throw new McpException("setup: EA's list has no WatchGameScoringFunction");
            string winner = f.Method.DeclaringType.Name;
            Type up = typeof(ArcadeMachineBase), table = typeof(CocktailTableArcadeMachine);
            InteractionObjectPair start = NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 0f, npc), end = NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 100f, npc);
            float us = f(npc, start), ue = f(npc, end), free = f(npc, NphWatch(new ArcadeMachineCowboy(), up, "WatchArcadeMachine", 100f, null));
            float ts = f(npc, NphWatch(new ArcadeTableVintage(), table, "Watch", 0f, npc)), te = f(npc, NphWatch(new ArcadeTableVintage(), table, "Watch", 100f, npc));
            float mine = f(played, end), own = ArcadeMachineBase.WatchGameScoringFunction(npc, end);
            bool raise = ModOn("arcadewatch") == true && ModOn("arcadewatchhh") == true;
            control = own > 0f && free == 0f && ts > 0f && te >= ts && mine == (raise ? own : 0f);
            good = us > 0f && ue == own; bad = us == 0f && ue == 0f;
            return "EA's list holds the function of " + winner + "; a townsperson's wish to watch, start / end of the game: upright machine " + NphF(us) + " / " + NphF(ue)
                + " (that machine's own function " + NphF(own) + "), arcade table " + NphF(ts) + " / " + NphF(te) + ", upright machine without a player " + NphF(free)
                + "; the played Sim, upright, end " + NphF(mine) + " (hh " + (raise ? "on" : "off") + ")";
        }
    }
}
