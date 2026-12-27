using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // rakepick_force (repro rakepick-force, docs/2503): EA's AutonomousRake Test passes when ANY leaf tile on the Sim's lot can
    // be raked by it, but Run takes only Rake.GetClosestLeafPuddle from the Sim's own tile (same room and level); a Sim indoors
    // gets no tile, Run returns false with nothing done, and autonomy picks it again.
    //   {op: "setup", scope: "npc"|"hh"}  npc: an NPC Sim (not selectable, not in the active household) standing indoors on a
    //                   lot; hh: a Sim of the active household indoors on its home lot. Sets 3 outdoor ground tiles of that lot
    //                   to leaves with EA's World.SetLeaves (undone by "undo"). Remembers the counters.
    //   {op: "trigger", scope}  EA's own AutonomousRake Definition.Test(sim, sim, autonomous: true), and EA's Run tile pick
    //                   (Rake.GetClosestLeafPuddle from the Sim's tile).
    //   {op: "read", scope}  line "rakepick force <scope> (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas since setup.
    //                   BROKEN = Test true while Run's tile pick is empty (Run would do nothing); FIXED = Test refused.
    //   {op: "undo"}    clears the leaves setup set (both scopes).
    public static partial class Handlers
    {
        static void RegisterForceRakePick() { Dispatcher.Register("rakepick_force", ForceRakePick); }

        class RkfCase { public Sim Sim; public ulong LotId; public List<LotLocation> Leaves = new List<LotLocation>(); public int[] Base; public bool Tested; public bool TestResult; public bool RunTile; }
        static readonly Dictionary<string, RkfCase> sRkf = new Dictionary<string, RkfCase>();
        const int kRkfNpc = 13210, kRkfHh = 13211, kRkfErr = 13212, kRkfWouldNpc = 14040, kRkfWouldHh = 14041;

        static int[] RkfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRkfWouldHh) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RkfIndoors(Sim s, out ulong lotId, out LotLocation loc)
        {
            loc = LotLocation.Invalid;
            lotId = World.GetLotLocationAtFloor(s.Position, ref loc);
            Lot lot = s.LotCurrent;
            return lot != null && !lot.IsWorldLot && lotId == lot.LotId && loc != LotLocation.Invalid && loc.mRoom != 0;
        }

        delegate bool RkfTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static object ForceRakePick(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                int n = 0;
                foreach (RkfCase k in sRkf.Values) foreach (LotLocation l in k.Leaves) { World.SetLeaves(k.LotId, l, false); n++; }
                sRkf.Clear();
                Dictionary<string, object> u = Util.Obj(); u["leaves_cleared"] = n; return u;
            }
            string scope = a.Str("scope", "npc");
            if (scope != "npc" && scope != "hh") throw new McpException("rakepick_force: scope npc|hh");
            bool hh = scope == "hh";
            if (op == "setup")
            {
                RkfCase old;
                if (sRkf.TryGetValue(scope, out old)) { foreach (LotLocation l in old.Leaves) World.SetLeaves(old.LotId, l, false); sRkf.Remove(scope); }
                Household active = Household.ActiveHousehold;
                Sim pick = null;
                ulong lotId = 0;
                LotLocation at;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    bool mine = s.IsSelectable || (s.Household != null && s.Household == active);
                    if (mine != hh) continue;
                    if (hh && (active == null || s.LotCurrent != active.LotHome)) continue;
                    if (!RkfIndoors(s, out lotId, out at)) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("rakepick_force: no " + (hh ? "household Sim indoors on the home lot" : "NPC Sim standing indoors on a lot"));
                Lot lot = pick.LotCurrent;
                RkfCase k = new RkfCase();
                k.Sim = pick; k.LotId = lotId;
                for (int i = 0; i < 40 && k.Leaves.Count < 3; i++)
                {
                    Vector3 p = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                    LotLocation l = LotLocation.Invalid;
                    if (World.GetLotLocationAtFloor(p, ref l) != lotId || l == LotLocation.Invalid || l.mRoom != 0 || l.mLevel != 0 || World.HasLeaves(lotId, l)) continue;
                    World.SetLeaves(lotId, l, true);
                    k.Leaves.Add(l);
                }
                if (k.Leaves.Count == 0) throw new McpException("rakepick_force: no free outdoor ground tile on " + lot.Name);
                sRkf[scope] = k;
                k.Base = (int[])RkfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["lot"] = lot.Name; r["leaves"] = k.Leaves.Count;
                return r;
            }
            RkfCase c0;
            if (!sRkf.TryGetValue(scope, out c0) || c0.Base == null) throw new McpException("rakepick_force: run op setup (scope " + scope + ") first");
            if (op == "trigger")
            {
                ulong id; LotLocation at;
                if (!RkfIndoors(c0.Sim, out id, out at)) throw new McpException("rakepick_force: " + c0.Sim.FullName + " is no longer indoors");
                c0.RunTile = LeafPile.Rake.GetClosestLeafPuddle(id, at) != LotLocation.Invalid;  // EA's Run pick
                object def = LeafPile.AutonomousRake.Singleton;
                MethodInfo test = null;
                foreach (MethodInfo m in def.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (m.Name == "Test" && m.GetParameters().Length == 4 && m.GetParameters()[0].ParameterType == typeof(Sim)) { test = m; break; }
                if (test == null) throw new McpException("rakepick_force: AutonomousRake Definition.Test not found");
                GreyedOutTooltipCallback tip = null;
                c0.TestResult = ((RkfTestFn)Delegate.CreateDelegate(typeof(RkfTestFn), def, test))(c0.Sim, c0.Sim, true, ref tip);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                c0.Tested = true;
                Dictionary<string, object> t = Util.Obj();
                t["test"] = c0.TestResult; t["run_tile"] = c0.RunTile;
                return t;
            }
            if (op != "read") throw new McpException("rakepick_force: op setup|trigger|read|undo");
            if (!c0.Tested) throw new McpException("rakepick_force: run op trigger first");
            int[] cn = RkfCounters();
            int wSlot = hh ? kRkfWouldHh : kRkfWouldNpc, fSlot = hh ? kRkfHh : kRkfNpc;
            int would = cn[wSlot] - c0.Base[wSlot], fixedN = cn[fSlot] - c0.Base[fSlot], err = cn[kRkfErr] - c0.Base[kRkfErr];
            bool? on = hh ? (ModOn("rakepick") == true && ModOn("rakepickhh") == true) : ModOn("rakepick");
            string verdict = err > 0 || c0.RunTile ? "NOBUG"
                : c0.TestResult && would > 0 && fixedN == 0 ? "BROKEN"
                : !c0.TestResult && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "rakepick force " + scope + " (switch " + (on == true ? "on" : "off") + "): " + c0.Sim.FullName + " indoors, " + c0.Leaves.Count
                + " outdoor leaf tiles; EA's Run tile " + (c0.RunTile ? "found" : "none") + ", autonomous Test " + c0.TestResult + "; would " + would
                + ", refused " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_" + wSlot] = would; res["fixed_" + fSlot] = fixedN; res["errors_13212"] = err;
            return res;
        }
    }
}
