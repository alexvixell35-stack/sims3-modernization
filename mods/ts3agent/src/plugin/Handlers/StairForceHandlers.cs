using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Ts3Agent
{
    // stair_force: forced stair layouts for the stair fixes' off/on proofs (stacked-stairs follow-up; hot-reloadable). One step, ops:
    //   {op: "find", near: [x,y,z]}                the flight nearest the point (any lot) becomes "ref"; returns its ends,
    //                                               levels, lot tiles, facing (lot frame: 0 = +x, 90 = +z, 180, 270) and run length.
    //   {op: "place", level, facing | turn, tile: [lx,lz] | mode: "under" | "inline" | "switchback", label?}   async, build mode:
    //       the stair tool started as EA's catalog does (SfStairTool), press-and-drag (the drag direction turns the flight; there
    //       is no other rotate in the tool) on the displayed level, at the press tile or the nearest candidate round it that keeps
    //       the run in the lot (and the dug area below level 0); a mode's first press tile is estimated (StairForceCore.ModeTile).
    //       facing is checked on the placed flight and the drag is turned by the error and redone (2 tries);
    //       a mode is placed relative to ref and its anchor (under: run centre under ref's; inline: top end 1 m before ref's
    //       bottom end, same facing; switchback: top end 1 m to the side of ref's bottom end, facing reversed) is checked and the
    //       press tile moved by the error (2 tries). The new flight becomes "last". Poll {op: "result"}.
    //   {op: "rotate", id? | target: "last" | "ref", deg: 90 | 180 | 270}   stairs: taken out and placed again at the same press
    //       tile with the new facing (async, as place); any other object: turned in place (sync).
    //   {op: "dig", margin?: 3, ahead?: 0}          async: the basement tool (build item state 16, tool 26, mode 0) dragged on level
    //       0 over ref's run plus margin tiles, plus ahead tiles beyond its bottom end (room for inline / switchback), clamped to
    //       the lot; HasBasement checked. Basement placements keep their press tile and run inside this area.
    //   {op: "obj", name, cls?, where: "bottom" | "top" | "beside_bottom" | "beside_top", target?: "ref" | "last", label?, side?: 1,
    //       face?: "out" | "in"}   a catalog object (name part + class, as build_layout's legend) put on every lane end at that end
    //       of the flight (stairobjpass) or one beside it, side tiles off the run, facing away from the run (in: towards it, so
    //       its use slot is on the landing; stairadj); placed at the level's floor height (an error when it ended more than 1 m
    //       off or on another level). label: do_interaction target "@label:<label>".
    //   {op: "gone", sim, target?: "ref" | "last", mode: "delete" | "remove", timeout_s?: 120 (5-300), walk?: false}   async:
    //       walk: the step itself sends the Sim (Go Here) to 1.5 m past the flight's end farther from it; waits until the Sim is on
    //       the flight (within 0.8 m of the run, between its end heights) and then destroys it or takes it out of the world
    //       (stairreset). {op: "result"} then shows where the Sim ended 10 s later and whether it still stands on that run.
    //   {op: "door_trial", near, sims, pattern?: "updown" | "oneway", ...}   docs/737 doorstop: stair_trial legs through the door nearest
    //       `near` (see SfDoorTrial).
    //   {op: "trial", sims: [...], pattern: "updown" | "downdown" | "upup", target?: "ref" | "last", trials?: 4, timeout_min?: 4}
    //       stair_trial with legs made from the flight's ends (1.5 m beyond each lane end on its own level): updown splits the Sims
    //       between both ends, downdown / upup send all one way; landings = both ends. Read with stair_trial {result: true}.
    //       through: "ref" | "last": the high end is that other flight's (a chained pair walked end to end).
    //   {op: "result"}                              the last async op: state, its lines, and the fields it set.
    //   {op: "clear"}                               destroys every flight and object stair_force placed (a firing leaves the lot as it found it).
    //   {op: "restore"}                             async: after "gone", places a flight again where the destroyed one stood (same press
    //       tile, level and facing) and makes it ref; a no-op when nothing was taken out.
    //   place {shift: n}: mode "under" with the run centre n tiles along ref's ascent (docs/999: 1 = one tile further under).
    // Level plane (the "build tools act on level 0" finding of the stacked-stairs work): screen points are projected at LevelPlaneY, which
    // takes World.GetLevelHeight for levels above 0 when GetWorldPosition's height lies below it; r["plane"] shows both.
    public static partial class Handlers
    {
        static void RegisterStairForce() { Dispatcher.Register("stair_force", StairForce); }

        sealed class SfStair
        {
            public Stairs S;
            public Lot Lot;
            public Vector3 B, T;          // lane-0 ends
            public LotLocation LB, LT, At; // ends and the object's own tile
            public int Facing;            // lot frame, bottom -> top
            public float RunM;            // flat bottom -> top
        }

        static ulong sSfRef, sSfLast;
        static readonly List<ulong> sSfPlaced = new List<ulong>();  // flights and objects stair_force made (op clear)
        static SfStair sSfGone;                                     // the flight op gone took out (op restore)
        static int sSfShift;
        static bool sSfBusy;
        static string sSfState = "idle";
        static readonly List<string> sSfLines = new List<string>();
        static Dictionary<string, object> sSfOut = new Dictionary<string, object>();

        static object StairForce(Args a)
        {
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            if (op == "result")
            {
                r["state"] = sSfState;
                lock (sSfLines) r["lines"] = new List<string>(sSfLines);
                foreach (KeyValuePair<string, object> kv in sSfOut) r[kv.Key] = kv.Value;
                if (sSfState.StartsWith("error")) throw new McpException("stair_force " + sSfState + " | " + Json.Write(r));
                return r;
            }
            if (op == "find")
            {
                Vector3 p = StVec(a.List("near"));
                SfStair best = null;
                float bd = float.MaxValue;
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null) continue;
                    foreach (Stairs st in lot.GetObjects<Stairs>())
                    {
                        SfStair s = SfInfo(st);
                        float d = (float)Math.Min(SfDist(s.B, p), SfDist(s.T, p));
                        if (d < bd) { bd = d; best = s; }
                    }
                }
                if (best == null || bd > 30f) throw new McpException("no flight within 30 m of " + StP(p));
                sSfRef = best.S.ObjectId.Value;
                SfDescribe(best, r);
                return r;
            }
            if (sSfBusy) throw new McpException("a stair_force op is running: " + sSfState);
            if (op == "clear")
            {
                int n = 0;
                foreach (ulong id in sSfPlaced)
                {
                    GameObject o = GameObject.GetObject(new ObjectGuid(id));
                    if (o != null) { o.Destroy(); n++; }
                }
                sSfPlaced.Clear();
                r["destroyed"] = n;
                return r;
            }
            if (op == "restore")
            {
                SfStair g = sSfGone;
                if (g == null) { r["restored"] = false; return r; }
                sSfGone = null;
                SfStart("restore L" + g.LB.mLevel + " facing " + g.Facing, delegate
                {
                    SfBuild(g.Lot);
                    SfPlaceLoop(g.Lot, g.At.mX, g.At.mZ, g.LB.mLevel, g.Facing, null, null, null, g.RunM);
                    sSfRef = sSfLast;
                    sSfPlaced.Remove(sSfLast);  // the lot's own flight again, not cleared
                });
                r["started"] = sSfState;
                return r;
            }
            if (op == "obj") return SfObj(a);
            if (op == "trial") return SfTrial(a);
            if (op == "door_trial") return SfDoorTrial(a);
            if (op == "rotate")
            {
                GameObject o = SfTarget(a);
                int deg = (int)a.Long("deg", 90);
                if (!(o is Stairs))
                {
                    Vector3 f = o.ForwardVector;
                    double rad = deg * Math.PI / 180.0;
                    o.SetForward(new Vector3((float)(f.x * Math.Cos(rad) - f.z * Math.Sin(rad)), 0f, (float)(f.x * Math.Sin(rad) + f.z * Math.Cos(rad))));
                    r["id"] = o.ObjectId.Value.ToString();
                    r["facing"] = Facing(o.ForwardVector);
                    return r;
                }
                SfStair s = SfInfo((Stairs)o);
                int want = (s.Facing + deg) % 360;
                int level = s.LB.mLevel;
                int lx = s.At.mX, lz = s.At.mZ;
                double runM = s.RunM;
                Lot lot = s.Lot;
                SfStart("rotate " + s.S.ObjectId.Value + " by " + deg, delegate
                {
                    bool wasRef = s.S.ObjectId.Value == sSfRef;
                    ulong lastBefore = sSfLast;
                    SfBuild(lot);
                    s.S.Destroy();
                    Ticks(10);
                    try { SfPlaceLoop(lot, lx, lz, level, want, null, null, a.Has("label") ? a.Str("label") : null, runM); }
                    catch (McpException e)  // the lot keeps a flight: the old facing placed again, then the error
                    {
                        SfBuild(lot);
                        try { SfPlaceLoop(lot, lx, lz, level, s.Facing, null, null, null, runM); SfLine("rotate failed: the old facing placed again"); }
                        catch (McpException e2) { throw new McpException(e.Message + "; placing the old facing again failed too: " + e2.Message); }
                        throw;
                    }
                    finally
                    {
                        if (wasRef && sSfLast != lastBefore) { sSfRef = sSfLast; sSfPlaced.Remove(sSfLast); }  // the lot's own flight: ref, not cleared
                    }
                });
                r["started"] = "rotate to facing " + want;
                return r;
            }
            if (op == "place")
            {
                string mode = a.Has("mode") ? a.Str("mode") : null;
                SfStair rf = sSfRef != 0 ? SfInfoId(sSfRef) : null;
                if (mode != null && rf == null) throw new McpException("place mode " + mode + " needs a ref (op find)");
                Lot lot = rf != null ? rf.Lot : HomeLot();
                int level = a.Has("level") ? (int)a.Long("level") : (rf != null ? rf.LB.mLevel - 1 : 0);
                int facing = a.Has("facing") ? (int)a.Long("facing") : rf != null ? (rf.Facing + (int)a.Long("turn", mode == "switchback" ? 180 : 0)) % 360 : 0;
                int lx, lz;
                if (a.Has("tile")) { List<object> t = a.List("tile"); lx = Convert.ToInt32(t[0]); lz = Convert.ToInt32(t[1]); }
                else if (rf != null)
                {
                    int[] t0 = StairForceCore.ModeTile(mode, rf.At.mX, rf.At.mZ, rf.Facing, (int)Math.Round(rf.RunM), (int)a.Long("shift", 0));
                    lx = t0[0]; lz = t0[1];
                }
                else throw new McpException("tile or a ref needed");
                string label = a.Has("label") ? a.Str("label") : null;
                sSfShift = (int)a.Long("shift", 0);
                double runM = rf != null ? rf.RunM : 5.0;
                SfStart("place L" + level + " facing " + facing + (mode != null ? " " + mode : "") + (mode == "under" ? " shift " + sSfShift : ""), delegate
                {
                    SfBuild(lot);
                    SfPlaceLoop(lot, lx, lz, level, facing, mode, rf, label, runM);
                });
                r["started"] = sSfState;
                return r;
            }
            if (op == "dig")
            {
                SfStair rf = SfInfoId(sSfRef);
                if (rf == null) throw new McpException("dig needs a ref (op find)");
                Lot lot = rf.Lot;
                int[] size = SfLotTiles(lot);
                int[] rect = StairForceCore.DigRect(rf.LB.mX, rf.LB.mZ, rf.LT.mX, rf.LT.mZ, rf.Facing, (int)a.Long("margin", 3), (int)a.Long("ahead", 0), size[0], size[1]);
                int x0 = rect[0], z0 = rect[1], x1 = rect[2], z1 = rect[3];
                sSfDig = rect;
                SfStart("dig " + x0 + "," + z0 + " - " + x1 + "," + z1, delegate
                {
                    if (lot.HasBasement) { sSfOut["basement"] = true; SfLine("dig: basement already there"); return; }
                    SfBuild(lot);
                    lot.SetDisplayLevel(0);
                    Ticks(10);
                    SfAim(lot, (x0 + x1) / 2.0 + 0.5, (z0 + z1) / 2.0 + 0.5, 0, 22f);
                    object ctl = SfStatic(typeof(BuildController), "sController");
                    if (ctl != null) SfInvoke(ctl, "SetItemState", 16);
                    Tool(26, new ResourceKey(0uL, 0u, 0u), -1);
                    SfInvoke(null, typeof(UserToolUtils), "SetUserToolMode", 0);
                    Ticks(5);
                    Drag(SfPx(lot, x0, z0, 0), SfPx(lot, x1 + 1, z1 + 1, 0), 10);
                    Ticks(30);
                    sSfOut["basement"] = lot.HasBasement;
                    SfLine("dig: basement " + lot.HasBasement);
                    SfLive();
                    if (!lot.HasBasement) throw new McpException("no basement after the dig");
                });
                r["started"] = sSfState;
                return r;
            }
            if (op == "gone")
            {
                SfStair s = SfInfo(SfTarget(a) as Stairs);
                if (s == null) throw new McpException("target is not a flight");
                Sim sim = Util.FindSim(a, "sim");
                bool remove = a.Has("mode") && a.Str("mode") == "remove";
                int timeoutMs = (int)(Math.Min(300.0, Math.Max(5.0, a.Double("timeout_s", 120))) * 1000);
                string walked = null;
                if (a.Bool("walk", false))  // the step sends the Sim across the flight itself: to 1.5 m past the end farther from it
                {
                    Vector3 f = SfDir(s);
                    bool up = SfDist(sim.Position, s.B) <= SfDist(sim.Position, s.T);
                    Vector3 goal = up ? Plus(s.T, f, 1.5f) : Plus(s.B, f, -1.5f);
                    goal.y = up ? s.T.y : s.B.y;
                    Dictionary<string, object> ga = new Dictionary<string, object>();
                    ga["sim"] = sim.FullName; ga["x"] = (double)goal.x; ga["y"] = (double)goal.y; ga["z"] = (double)goal.z; ga["exact"] = true;
                    GoHere(new Args(ga));
                    walked = (up ? "up" : "down") + " to " + StP(goal);
                }
                SfStart("gone " + sim.FullName + (remove ? " remove" : " delete"), delegate
                {
                    if (walked != null) SfLine("gone: " + sim.FullName + " sent " + walked);
                    // bounded wait until the Sim is on the run (not only routing to it); the flight must stay in the world meanwhile
                    int t0 = System.Environment.TickCount;
                    double near = double.MaxValue;
                    while (!SfOnRun(s, sim.Position) && !SfInStairWalk(s, sim))
                    {
                        if (s.S.HasBeenDestroyed || !s.S.InWorld) throw new McpException("the flight left the world before " + sim.FullName + " stood on it");
                        near = Math.Min(near, SfRunDist(s, sim.Position));
                        if (System.Environment.TickCount - t0 > timeoutMs)
                            throw new McpException(sim.FullName + " never stood on the flight in " + timeoutMs / 1000 + " s (at " + StP(sim.Position) + ", nearest "
                                + Math.Round(near, 2) + " m from the run" + (walked != null ? ", sent " + walked : ", not sent: walk false") + ")");
                        Ticks(1);
                    }
                    SfLine("gone: " + sim.FullName + " on the flight at " + StP(sim.Position) + (SfInStairWalk(s, sim) ? " (in the stair walk)" : "") + ", " + (remove ? "removed" : "destroyed"));
                    sSfGone = s;
                    if (remove) s.S.RemoveFromWorld(); else s.S.Destroy();
                    int t1 = System.Environment.TickCount;
                    while (System.Environment.TickCount - t1 < 10000) Ticks(1);
                    bool still = SfOnRun(s, sim.Position) || SfInStairWalk(s, sim);
                    sSfOut["after"] = StP(sim.Position);
                    sSfOut["still_on_run"] = still;
                    SfLine("gone: 10 s later " + sim.FullName + " at " + StP(sim.Position) + (still ? " STILL ON THE RUN" : " off the run"));
                });
                r["started"] = sSfState;
                return r;
            }
            throw new McpException("op: find | place | rotate | dig | obj | gone | restore | clear | trial | result");
        }

        // ------------------------------------------------------------ async frame

        static void SfStart(string label, Work w)
        {
            sSfBusy = true;
            sSfState = "running " + label;
            sSfOut = new Dictionary<string, object>();
            lock (sSfLines) sSfLines.Clear();
            RunAsync("stair_force " + label, delegate
            {
                try { w(); sSfState = "done " + label; }
                catch (Exception e)
                {
                    sSfState = "error " + label + ": " + e.Message;
                    try { if (!LiveUp()) SfLive(); } catch (Exception) { }
                }
                finally { sSfBusy = false; }
            });
        }

        static void SfLine(string s) { lock (sSfLines) { sSfLines.Add(s); if (sSfLines.Count > 40) sSfLines.RemoveAt(0); } }

        static void SfBuild(Lot lot)
        {
            if (BuildUp()) return;
            GameStates.TransitionToBuildMode(lot, null);
            if (!WaitReady(BuildUp, 3000)) throw new McpException("build mode did not open (state " + SubState() + ")");
            Ticks(30);
        }

        static void SfLive()
        {
            GameStates.TransitionToLiveMode();
            if (!WaitReady(LiveUp, 3000)) throw new McpException("live mode did not come back (state " + SubState() + ")");
            Ticks(30);
        }

        // ------------------------------------------------------------ placement

        // The stair tool as EA's catalog starts it: BuildController.SetItemState(Stairs) runs SetupToolMode, which sends the
        // width slider (ToolInputID.StairsWidth) and the auto-railing choice to the native tool; then the product as
        // BuildBuyModel.SelectBuildProduct sends it. (Runs before 2026-12-05 sent only the product and the tool placed nothing.)
        static void SfStairTool(BuildBuyProduct prod)
        {
            object ctl = SfStatic(typeof(BuildController), "sController");
            if (ctl != null) SfInvoke(ctl, "SetItemState", (int)BuildController.ItemState.Stairs);
            Ticks(5);
            Tool(16, prod.ProductResourceKey, -1);
            Ticks(5);
        }

        static SfStair SfNewFlight(Lot lot, Dictionary<ulong, bool> before)
        {
            SfStair got = null;
            foreach (Stairs st in lot.GetObjects<Stairs>()) if (!before.ContainsKey(st.ObjectId.Value)) got = SfInfo(st);
            return got;
        }

        static Dictionary<ulong, bool> SfIds(Lot lot)
        {
            Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>();
            foreach (Stairs st in lot.GetObjects<Stairs>()) ids[st.ObjectId.Value] = true;
            return ids;
        }

        // one press-and-drag (click: a plain click, the tool's own facing) at a press tile; the new flight or null
        static SfStair SfPress(Lot lot, BuildBuyProduct prod, int lx, int lz, int level, int drag, bool click)
        {
            Dictionary<ulong, bool> before = SfIds(lot);
            SfAim(lot, lx + 0.5, lz + 0.5, level, 15f);
            SfStairTool(prod);
            double rad = drag * Math.PI / 180.0;
            double[] p0 = SfPx(lot, lx + 0.5, lz + 0.5, level);
            if (click) Click(p0, 2);
            else Drag(p0, SfPx(lot, lx + 0.5 + 2 * Math.Cos(rad), lz + 0.5 + 2 * Math.Sin(rad), level), 10);
            Ticks(20);
            return SfNewFlight(lot, before);
        }

        static int[] SfLotTiles(Lot lot)
        {
            Corners k = lot.Corners;
            Vector2 o = k.GetVector2Corner(Corner.Origin);
            return new int[] { (int)((k.GetVector2Corner(Corner.XAxis) - o).Length() + 0.5f), (int)((k.GetVector2Corner(Corner.YAxis) - o).Length() + 0.5f) };
        }

        static int[] sSfDig;  // x0, z0, x1, z1 of the last dig (basement placements stay inside it)

        // Places a flight on `level` with `facing`, its press tile at lx, lz or (none placed there) at the nearest candidate
        // tiles round it (StairForceCore.Candidates: the whole run inside the lot and, below level 0, inside the dug area).
        // EA's tool decides; nothing here relaxes its rules. After a placement the facing (drag turned by the error) and the
        // mode's anchor (press tile moved by the error) are checked and the flight is redone up to 2 times; a redo the tool
        // refuses falls back to the first placement found. Every try is a line in result.
        static void SfPlaceLoop(Lot lot, int lx, int lz, int level, int facing, string mode, SfStair rf, string label, double runM)
        {
            lot.SetDisplayLevel(level);
            Ticks(15);
            List<object> list = UserToolUtils.GetProductList(UserToolUtils.BuildBuyProductType.ModularStairs);
            BuildBuyProduct prod = list != null && list.Count > 0 ? list[0] as BuildBuyProduct : null;
            if (prod == null) throw new McpException("no stair product");
            int[] size = SfLotTiles(lot);
            int runTiles = Math.Max(1, (int)Math.Round(runM));
            List<int[]> cands = StairForceCore.Candidates(lx, lz, facing, runTiles, size[0], size[1], level < 0 ? sSfDig : null, 9);
            sSfOut["candidates"] = cands.Count;
            if (cands.Count == 0)
            {
                SfLive();
                throw new McpException("no press tile near " + lx + "," + lz + " keeps a " + runTiles + "-tile run facing " + facing + " inside the lot ("
                    + size[0] + "x" + size[1] + ")" + (level < 0 ? " and the dug area " + (sSfDig != null ? string.Join(",", Array.ConvertAll(sSfDig, i => i.ToString())) : "(none: op dig first)") : ""));
            }
            SfStair got = null;
            int px = 0, pz = 0, drag = facing, n = 0;
            foreach (int[] c in cands)
            {
                for (int k = 0; k < 2 && got == null; k++)  // drag, then a plain click on the first tile
                {
                    if (k == 1 && n > 0) break;
                    got = SfPress(lot, prod, c[0], c[1], level, facing, k == 1);
                    SfLine("place " + (k == 1 ? "click" : "drag " + facing) + " at " + c[0] + "," + c[1] + " L" + level + ": " + (got != null ? "flight " + got.S.ObjectId.Value + " facing " + got.Facing : "nothing placed"));
                }
                n++;
                if (got != null) { px = c[0]; pz = c[1]; break; }
            }
            if (got == null)
            {
                SfLive();
                throw new McpException("the stair tool placed no flight at " + n + " press tiles round " + lx + "," + lz + " (L" + level + ", facing " + facing + ", lot " + size[0] + "x" + size[1] + ")");
            }
            int gx = px, gz = pz, gdrag = drag;
            for (int redo = 0; redo < 2; redo++)
            {
                int[] move = SfAnchorError(got, mode, rf);
                bool faceOk = got.Facing == facing, anchorOk = move == null || (move[0] == 0 && move[1] == 0);
                SfLine("check: flight " + got.S.ObjectId.Value + " facing " + got.Facing + " (want " + facing + ", drag " + drag + ") bottom L" + got.LB.mLevel + " "
                    + got.LB.mX + "," + got.LB.mZ + " top L" + got.LT.mLevel + " " + got.LT.mX + "," + got.LT.mZ + (move != null ? ", anchor off by " + move[0] + "," + move[1] + " tiles" : ""));
                if (faceOk && anchorOk) break;
                if (!faceOk) drag = ((facing - (got.Facing - drag)) % 360 + 720) % 360;
                else { px += move[0]; pz += move[1]; }
                got.S.Destroy();
                Ticks(10);
                got = SfPress(lot, prod, px, pz, level, drag, false);
                if (got != null) { gx = px; gz = pz; gdrag = drag; continue; }
                SfLine("redo at " + px + "," + pz + " drag " + drag + ": nothing placed, back to " + gx + "," + gz + " drag " + gdrag);
                got = SfPress(lot, prod, gx, gz, level, gdrag, false);
                if (got == null) { SfLive(); throw new McpException("the flight placed at " + gx + "," + gz + " L" + level + " could not be placed again"); }
                break;
            }
            sSfLast = got.S.ObjectId.Value;
            sSfPlaced.Add(sSfLast);
            if (label != null) sBuyLabels[label.ToLowerInvariant()] = sSfLast;
            Dictionary<string, object> d = Util.Obj();
            SfDescribe(got, d);
            foreach (KeyValuePair<string, object> kv in d) sSfOut[kv.Key] = kv.Value;
            sSfOut["facing_ok"] = got.Facing == facing;
            if (rf != null)
            {
                int[] move = SfAnchorError(got, mode, rf);
                sSfOut["anchor_ok"] = move == null || (move[0] == 0 && move[1] == 0);
                sSfOut["under_overlap_m2"] = Math.Round(RunOverlap(got.B, got.T, rf.B, rf.T), 2);
                sSfOut["chain_gap_m"] = Math.Round(SfFlat(got.T, rf.B), 2);
                sSfOut["chain_ok"] = got.LT.mLevel == rf.LB.mLevel && SfFlat(got.T, rf.B) <= 3.0;
            }
            SfLive();
        }

        // tiles to move the press point so the mode's anchor lands on its target (null: no mode)
        static int[] SfAnchorError(SfStair got, string mode, SfStair rf)
        {
            if (mode == null || rf == null) return null;
            Vector3 have, want;
            Vector3 f = SfDir(rf), side = new Vector3(-f.z, 0f, f.x);
            if (mode == "under") { have = SfMid(got.B, got.T); want = Plus(SfMid(rf.B, rf.T), f, sSfShift); }
            else if (mode == "inline") { have = got.T; want = Plus(rf.B, f, -1f); }
            else if (mode == "switchback") { have = got.T; want = Plus(rf.B, side, 1f); }
            else throw new McpException("mode: under | inline | switchback");
            Vector3 ex = Minus(TileCorner(got.Lot, 1, 0), TileCorner(got.Lot, 0, 0)), ez = Minus(TileCorner(got.Lot, 0, 1), TileCorner(got.Lot, 0, 0));
            Vector3 d = Minus(want, have);
            return new int[] { (int)Math.Round(d.x * ex.x + d.z * ex.z), (int)Math.Round(d.x * ez.x + d.z * ez.z) };
        }

        // ------------------------------------------------------------ objects

        static object SfObj(Args a)
        {
            RequireLive();
            SfStair s = SfInfo(SfTarget(a) as Stairs);
            if (s == null) throw new McpException("target is not a flight");
            string where = a.Has("where") ? a.Str("where") : "bottom";
            bool top = where.EndsWith("top"), beside = where.StartsWith("beside");
            bool faceIn = a.Has("face") && a.Str("face") == "in";  // beside: facing the run (its use slot towards the landing)
            BuildBuyProduct prod = LayProduct(a.Str("name").ToLowerInvariant(), typeof(GameObject), null, a.Has("cls") ? a.Str("cls") : null);
            int level = top ? s.LT.mLevel : s.LB.mLevel;
            Vector3 f = SfDir(s), sd = new Vector3(-f.z, 0f, f.x);
            List<Vector3> spots = new List<Vector3>();
            if (beside) spots.Add(Plus(top ? s.T : s.B, sd, (float)a.Double("side", 1.0)));
            else
                foreach (Vector3 p in SfLaneEnds(s.S, top))
                {
                    bool near = false;
                    foreach (Vector3 q in spots) if (SfFlat(p, q) < 0.5) near = true;
                    if (!near) spots.Add(p);
                }
            List<object> ids = new List<object>();
            foreach (Vector3 p in spots)
            {
                GameObject go = GlobalFunctions.CreateObjectOutOfWorld(prod.ProductResourceKey) as GameObject;
                if (go == null) throw new McpException("the game could not create " + prod.CatalogName);
                // world point at the level's floor height, as CreateAt / buy mode place (World.ObjectSetPosition moved the object
                // to the lot-local coordinates with level 2147483647 in s2583 / s2584, so nothing stood at the landing)
                Vector3 at = new Vector3(p.x, (float)LevelPlaneY(s.Lot, p, level), p.z);
                go.SetPosition(at);
                go.SetForward(beside ? (faceIn ? Plus(Vector3.Zero, sd, -1f) : sd) : Plus(Vector3.Zero, f, top ? 1f : -1f));
                go.AddToWorld();
                BuyModePlaced(go);
                sSfPlaced.Add(go.ObjectId.Value);
                double off = SfFlat(go.Position, at);
                ids.Add(go.ObjectId.Value.ToString() + " L" + go.Level + " " + StP(go.Position) + (off > 0.3 ? " OFF BY " + Math.Round(off, 2) + " m" : ""));
                if (off > 1.0 || go.Level != level)
                    throw new McpException(prod.CatalogName + " ended at L" + go.Level + " " + StP(go.Position) + ", not L" + level + " " + StP(at) + " | " + string.Join("; ", ids.ConvertAll(o => o.ToString()).ToArray()));
                if (a.Has("label")) sBuyLabels[a.Str("label").ToLowerInvariant()] = go.ObjectId.Value;
            }
            Dictionary<string, object> r = Util.Obj();
            r["product"] = prod.CatalogName;
            r["placed"] = ids;
            r["count"] = ids.Count;
            return r;
        }

        // every lane end slot of the flight at one end (Stairs.RoutingSlots Stairs_Bottom<n> / Stairs_Top<n>)
        static List<Vector3> SfLaneEnds(Stairs st, bool top)
        {
            List<Vector3> res = new List<Vector3>();
            string pre = top ? "Stairs_Top" : "Stairs_Bottom";
            foreach (FieldInfo fi in typeof(Stairs.RoutingSlots).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!fi.Name.StartsWith(pre)) continue;
                try { res.Add(st.GetPositionOfSlot((Slot)Convert.ToUInt32(fi.GetValue(null)))); }
                catch (Exception) { }
            }
            if (res.Count == 0) res.Add(st.GetPositionOfSlot(top ? Stairs.RoutingSlots.Stairs_Top0 : Stairs.RoutingSlots.Stairs_Bottom0));
            return res;
        }

        // ------------------------------------------------------------ trial

        static object SfTrial(Args a)
        {
            SfStair s = SfInfo(SfTarget(a) as Stairs);
            if (s == null) throw new McpException("target is not a flight");
            Vector3 f = SfDir(s);
            Vector3 low = Plus(s.B, f, -1.5f), high = Plus(s.T, f, 1.5f);
            low.y = s.B.y; high.y = s.T.y;
            SfStair thr = a.Has("through") ? SfInfoId(a.Str("through") == "ref" ? sSfRef : sSfLast) : null;
            if (thr != null)  // two flights in a row: from this flight's low end to the other's high end (stairchain)
            {
                Vector3 f2 = SfDir(thr);
                high = Plus(thr.T, f2, 1.5f);
                high.y = thr.T.y;
            }
            string pat = a.Has("pattern") ? a.Str("pattern") : "updown";
            List<object> legs = new List<object>();
            List<object> sims = a.List("sims");
            for (int i = 0; i < sims.Count; i++)
            {
                bool up = pat == "upup" || (pat == "updown" && i % 2 == 0);
                Vector3 side = new Vector3(-f.z, 0f, f.x);
                float off = (i / 2) * 0.6f - 0.6f;
                Dictionary<string, object> leg = new Dictionary<string, object>();
                leg["sim"] = sims[i];
                leg["start"] = SfList(Plus(up ? low : high, side, off));
                leg["goal"] = SfList(Plus(up ? high : low, side, -off));
                leg["delay_ms"] = (double)(i * 150);
                legs.Add(leg);
            }
            Dictionary<string, object> ta = new Dictionary<string, object>();
            ta["legs"] = legs;
            ta["trials"] = (double)a.Long("trials", 4);
            ta["timeout_min"] = a.Double("timeout_min", 4);
            ta["landings"] = new List<object> { SfList(s.B), SfList(s.T) };
            ta["label"] = (a.Has("label") ? a.Str("label") : "sf") + "-" + pat;
            Dictionary<string, object> r = StairTrial(new Args(ta)) as Dictionary<string, object> ?? Util.Obj();
            r["flight"] = s.S.ObjectId.Value.ToString();
            r["pattern"] = pat;
            return r;
        }

        static List<object> SfList(Vector3 v) { return new List<object> { (double)v.x, (double)v.y, (double)v.z }; }

        // ------------------------------------------------------------ geometry

        static GameObject SfTarget(Args a)
        {
            ulong id = a.Has("id") ? ulong.Parse(a.Str("id")) : (a.Has("target") && a.Str("target") == "ref") ? sSfRef : sSfLast;
            if (id == 0) id = sSfRef;
            GameObject o = id != 0 ? GameObject.GetObject(new ObjectGuid(id)) : null;
            if (o == null) throw new McpException("no target object (id " + id + "; op find sets ref, place sets last)");
            return o;
        }

        static SfStair SfInfoId(ulong id)
        {
            Stairs st = id != 0 ? GameObject.GetObject(new ObjectGuid(id)) as Stairs : null;
            return st != null ? SfInfo(st) : null;
        }

        static SfStair SfInfo(Stairs st)
        {
            if (st == null) return null;
            SfStair s = new SfStair();
            s.S = st;
            s.Lot = st.LotCurrent ?? HomeLot();
            s.B = st.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Bottom0);
            s.T = st.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Top0);
            s.LB = LotLocation.Invalid; s.LT = LotLocation.Invalid; s.At = LotLocation.Invalid;
            World.GetLotLocation(s.B, ref s.LB);
            World.GetLotLocation(s.T, ref s.LT);
            World.GetLotLocation(st.Position, ref s.At);
            s.RunM = (float)SfFlat(s.B, s.T);
            Vector3 ex = Minus(TileCorner(s.Lot, 1, 0), TileCorner(s.Lot, 0, 0)), ez = Minus(TileCorner(s.Lot, 0, 1), TileCorner(s.Lot, 0, 0));
            float dx = s.T.x - s.B.x, dz = s.T.z - s.B.z;
            float px = dx * ex.x + dz * ex.z, pz = dx * ez.x + dz * ez.z;
            s.Facing = Math.Abs(px) >= Math.Abs(pz) ? (px > 0 ? 0 : 180) : (pz > 0 ? 90 : 270);
            return s;
        }

        static void SfDescribe(SfStair s, Dictionary<string, object> r)
        {
            r["id"] = s.S.ObjectId.Value.ToString();
            r["lot"] = s.Lot != null ? s.Lot.Name : "";
            r["bottom"] = "L" + s.LB.mLevel + " " + s.LB.mX + "," + s.LB.mZ + " " + StP(s.B);
            r["top"] = "L" + s.LT.mLevel + " " + s.LT.mX + "," + s.LT.mZ + " " + StP(s.T);
            r["tile"] = s.At.mX + "," + s.At.mZ;
            r["facing"] = s.Facing;
            r["run_m"] = Math.Round(s.RunM, 2);
        }

        static Vector3 SfDir(SfStair s)
        {
            float dx = s.T.x - s.B.x, dz = s.T.z - s.B.z, n = (float)Math.Sqrt(dx * dx + dz * dz);
            return n < 1e-3f ? new Vector3(1f, 0f, 0f) : new Vector3(dx / n, 0f, dz / n);
        }

        static Vector3 SfMid(Vector3 a, Vector3 b) { return new Vector3((a.x + b.x) / 2f, (a.y + b.y) / 2f, (a.z + b.z) / 2f); }
        static double SfFlat(Vector3 a, Vector3 b) { return Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z)); }
        static double SfDist(Vector3 a, Vector3 b) { return Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) + (a.z - b.z) * (a.z - b.z)); }

        // on the run: within 0.8 m (flat) of the segment between the lane ends and strictly between their heights
        // The Sim is in this flight's stair walk: its route action is the flight's PortalAnimateThroughAction with the
        // animation begun. s2677: during the native stair walk the script Position stays at the lane start (nearest 0.97 m
        // from the run), so SfOnRun alone never saw a Sim on the flight.
        static bool SfInStairWalk(SfStair s, Sim sim)
        {
            try
            {
                if (sim == null || sim.RoutingComponent == null) return false;
                Sims3.Gameplay.Routing.PortalAnimateThroughAction pa = sim.RoutingComponent.GetCurrentRouteAction() as Sims3.Gameplay.Routing.PortalAnimateThroughAction;
                return pa != null && pa.AnimationStarted && pa.PortalObject == s.S;
            }
            catch (Exception) { return false; }
        }

        // {op: "door_trial", near: [x,y,z], front?: false (true: that lot's front door), sims: [...], pattern?: "updown" | "oneway", trials?: 4, timeout_min?: 4, out?: 1.8, label?}
        // (docs/737 doorstop): the door nearest `near` (any lot); legs from its routing slots (front / back lane slot centres,
        // `out` metres beyond each on the outward normal): updown sends every other Sim the other way (a crowd at both lane
        // starts), oneway sends all front to back. Runs as stair_trial (read with stair_trial {result: true}); landings = the
        // two lane-slot centres.
        static object SfDoorTrial(Args a)
        {
            List<object> np = a.List("near");
            Vector3 near = new Vector3((float)Convert.ToDouble(np[0]), (float)Convert.ToDouble(np[1]), (float)Convert.ToDouble(np[2]));
            CommonDoor door = null;
            float best = float.MaxValue;
            if (a.Bool("front", false))  // the front door of the lot at `near` (open on both sides)
            {
                Lot lot = LotManager.GetLotAtPoint(near);
                if (lot != null && !lot.IsWorldLot) door = lot.FindFrontDoor();
            }
            if (door == null) foreach (CommonDoor d in Sims3.Gameplay.Queries.GetObjects<CommonDoor>(near, 12f))
            {
                if (d == null || !d.InWorld) continue;
                float dd = (float)SfDist(d.Position, near) + Math.Abs(d.Position.y - near.y) * 4f;
                if (dd < best) { best = dd; door = d; }
            }
            if (door == null) throw new McpException("no door within 12 m of near");
            List<Slot> fs = door.GetRoutingSlotsOnSide(CommonDoor.tSide.Front), bs = door.GetRoutingSlotsOnSide(CommonDoor.tSide.Back);
            if (fs == null || bs == null || fs.Count == 0 || bs.Count == 0) throw new McpException("door has no routing slots");
            Vector3 fp = door.GetPositionOfSlot(fs[0]), bp = door.GetPositionOfSlot(bs[0]);
            Vector3 n = new Vector3(bp.x - fp.x, 0f, bp.z - fp.z);
            float l = (float)Math.Sqrt(n.x * n.x + n.z * n.z);
            if (l < 0.05f) throw new McpException("door slots coincide");
            n = new Vector3(n.x / l, 0f, n.z / l);
            float outM = a.Has("out") ? (float)a.Double("out") : 1.8f;
            Vector3 front = Plus(fp, n, -outM), back = Plus(bp, n, outM);
            string pat = a.Has("pattern") ? a.Str("pattern") : "updown";
            Vector3 side = new Vector3(-n.z, 0f, n.x);
            List<object> legs = new List<object>();
            List<object> sims = a.List("sims");
            for (int i = 0; i < sims.Count; i++)
            {
                bool fwd = pat == "oneway" || i % 2 == 0;
                float off = (i / 2) * 0.6f - 0.3f;
                Dictionary<string, object> leg = new Dictionary<string, object>();
                leg["sim"] = sims[i];
                leg["start"] = SfList(Plus(fwd ? front : back, side, off));
                leg["goal"] = SfList(Plus(fwd ? back : front, side, -off));
                leg["delay_ms"] = (double)(i * 150);
                legs.Add(leg);
            }
            Dictionary<string, object> ta = new Dictionary<string, object>();
            ta["legs"] = legs;
            ta["trials"] = (double)a.Long("trials", 4);
            ta["timeout_min"] = a.Double("timeout_min", 4);
            ta["landings"] = new List<object> { SfList(fp), SfList(bp) };
            ta["label"] = (a.Has("label") ? a.Str("label") : "door") + "-" + pat;
            Dictionary<string, object> r = StairTrial(new Args(ta)) as Dictionary<string, object> ?? Util.Obj();
            r["door"] = door.GetType().Name + " 0x" + door.ObjectId.Value.ToString("X") + " at " + StP(door.Position) + ", lane slots " + StP(fp) + " / " + StP(bp);
            r["pattern"] = pat;
            return r;
        }

        static bool SfOnRun(SfStair s, Vector3 p)
        {
            float lo = Math.Min(s.B.y, s.T.y) + 0.2f, hi = Math.Max(s.B.y, s.T.y) - 0.2f;
            if (p.y < lo || p.y > hi) return false;
            float dx = s.T.x - s.B.x, dz = s.T.z - s.B.z, n2 = dx * dx + dz * dz;
            float t = n2 < 1e-4f ? 0f : Math.Max(0f, Math.Min(1f, ((p.x - s.B.x) * dx + (p.z - s.B.z) * dz) / n2));
            float cx = s.B.x + dx * t - p.x, cz = s.B.z + dz * t - p.z;
            return cx * cx + cz * cz < 0.64f;
        }

        // flat distance from the run's segment (the 0.8 m of SfOnRun without the height test)
        static double SfRunDist(SfStair s, Vector3 p)
        {
            float dx = s.T.x - s.B.x, dz = s.T.z - s.B.z, n2 = dx * dx + dz * dz;
            float t = n2 < 1e-4f ? 0f : Math.Max(0f, Math.Min(1f, ((p.x - s.B.x) * dx + (p.z - s.B.z) * dz) / n2));
            float cx = s.B.x + dx * t - p.x, cz = s.B.z + dz * t - p.z;
            return Math.Sqrt(cx * cx + cz * cz);
        }

        // the floor height of `level` at a world point: GetWorldPosition's height, or World.GetLevelHeight for an upper level
        // when GetWorldPosition's lies below it (stacked-stairs work: the drags of upper-level builds were projected onto level 0)
        internal static double LevelPlaneY(Lot lot, Vector3 at, int level)
        {
            LotLocation loc = LotLocation.Invalid;
            World.GetLotLocation(at, ref loc);
            Vector3 wp = Vector3.Zero;
            World.GetWorldPosition(lot.LotId, new LotLocation(loc.mX, loc.mZ, (sbyte)level, 0), ref wp);
            if (level <= 0) return wp.y;
            float h = World.GetLevelHeight(at.x, at.z, level);
            return h > wp.y + 0.5f ? h : wp.y;
        }

        static Vector3 SfTileWorld(Lot lot, double fx, double fz, int level)
        {
            Vector3 c00 = TileCorner(lot, 0, 0), ex = Minus(TileCorner(lot, 1, 0), c00), ez = Minus(TileCorner(lot, 0, 1), c00);
            Vector3 p = Plus(Plus(c00, ex, (float)fx), ez, (float)fz);
            p.y = (float)LevelPlaneY(lot, p, level);
            return p;
        }

        static double[] SfPx(Lot lot, double fx, double fz, int level)
        {
            Vector3 w = SfTileWorld(lot, fx, fz, level);
            Vector2 sp;
            if (!World.GetScreenSpacePos(w, out sp)) throw new McpException("no screen position for tile " + fx + "," + fz + " L" + level);
            return new double[] { sp.x, sp.y };
        }

        static void SfAim(Lot lot, double fx, double fz, int level, float up)
        {
            Vector3 t = SfTileWorld(lot, fx, fz, level);
            CameraController.SetPositionAndTarget(new Vector3(t.x, t.y + up, t.z - up * 0.8f), t);
            Ticks(15);
        }

        static object SfStatic(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (f != null) return f.GetValue(null);
            PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return p != null ? p.GetValue(null, null) : null;
        }

        static void SfInvoke(object target, string name, int arg) { SfInvoke(target, target.GetType(), name, arg); }

        static void SfInvoke(object target, Type t, string name, int arg)
        {
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name != name || m.GetParameters().Length != 1) continue;
                Type pt = m.GetParameters()[0].ParameterType;
                object v = pt.IsEnum ? Enum.ToObject(pt, arg) : Convert.ChangeType(arg, pt);
                m.Invoke(m.IsStatic ? null : target, new object[] { v });
                return;
            }
            throw new McpException("no " + t.Name + "." + name + "(1 arg)");
        }
    }
}
