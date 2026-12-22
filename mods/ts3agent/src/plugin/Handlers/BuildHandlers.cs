using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Ts3Agent
{
    // Build mode through the game's own tools: the native wall/floor/object tools are driven with the same
    // calls the build UI makes (UserToolGeneric + forwarded mouse events at window pixels). World points are
    // turned into pixels with a ground-plane homography fitted from PickFloorAtWindowPoint samples.
    public static partial class Handlers
    {
        static void RegisterBuild()
        {
            Dispatcher.Register("build_mode", BuildMode);
            Dispatcher.Register("pick", Pick);
            Dispatcher.Register("calibrate", Calibrate);
            Dispatcher.Register("tile_info", TileInfo);
            Dispatcher.Register("tool_select", ToolSelect);
            Dispatcher.Register("tool_drag", ToolDrag);
            Dispatcher.Register("build_level", BuildLevel);
            Dispatcher.Register("floor_grid", FloorGrid);
            Dispatcher.Register("stair_lots", StairLots);
            Dispatcher.Register("destroy_object", DestroyObject);
            Dispatcher.Register("stair_stacks", StairStacks);
            Dispatcher.Register("build_presets", BuildPresets);
            Dispatcher.Register("auto_roof", AutoRoof);
        }

        static Lot HomeLot()
        {
            Household hh = Household.ActiveHousehold;
            if (hh != null && hh.LotHome != null) return hh.LotHome;
            return Util.ActiveSim().LotCurrent;
        }

        static object BuildMode(Args a)
        {
            bool on = a.Bool("on", true);
            Lot lot = HomeLot();
            RunAsync(on ? "enter build mode" : "enter live mode", delegate
            {
                if (on) GameStates.TransitionToBuildMode(lot, null);
                else GameStates.TransitionToLiveMode();
            });
            ResetCalib();
            Dictionary<string, object> r = Util.Obj();
            r["requested"] = on ? "build" : "live";
            return r;
        }

        static object Pick(Args a)
        {
            Vector3 hit = Vector3.Zero;
            Dictionary<string, object> r = Util.Obj();
            r["hit"] = World.PickFloorAtWindowPoint((int)a.Long("x"), (int)a.Long("y"), ref hit);
            r["world"] = Pos(hit);
            return r;
        }

        // ------------------------------------------------------------ world <-> window pixels

        // Homography for one world plane (ScreenFit), fitted from floor picks on that plane.
        static double[] sHomography;
        static double sCalibPlane = double.NaN; // height the fit is for; NaN = all picks
        static Dictionary<string, object> sCalibInfo;
        static Vector3 sCalibCamPos, sCalibCamTarget;

        static bool CameraMoved()
        {
            Vector3 p = CameraController.GetPosition(), t = CameraController.GetTarget();
            return (p - sCalibCamPos).Length() > 0.01f || (t - sCalibCamTarget).Length() > 0.01f;
        }

        // calibrate {y?}: y keeps only the picks within 1.25 m of that height (less than half a floor).
        static object Calibrate(Args a)
        {
            return CalibrateAt(a.Double("y", double.NaN));
        }

        static Dictionary<string, object> CalibrateAt(double plane)
        {
            ResetCalib();
            sCalibCamPos = CameraController.GetPosition();
            sCalibCamTarget = CameraController.GetTarget();
            Rect area = UIManager.GetMainWindow().Area;
            int w = (int)area.Width, h = (int)area.Height;
            List<double[]> picks = new List<double[]>(); // wx, wy, wz, px, py
            double ymin = double.MaxValue, ymax = double.MinValue;
            for (int i = 1; i < 20; i++)
                for (int j = 1; j < 16; j++)
                {
                    int px = w * i / 20, py = h * j / 16;
                    Vector3 hit = Vector3.Zero;
                    if (!World.PickFloorAtWindowPoint(px, py, ref hit)) continue;
                    picks.Add(new double[] { hit.x, hit.y, hit.z, px, py });
                    ymin = Math.Min(ymin, hit.y);
                    ymax = Math.Max(ymax, hit.y);
                }
            if (CameraMoved()) throw new McpException("camera moved while calibrating; wait for it to settle");
            List<double[]> pts = ScreenFit.OnPlane(picks, plane, 1.25);
            if (pts.Count < 6)
                throw new McpException("only " + pts.Count + " of " + picks.Count + " floor picks hit"
                    + (double.IsNaN(plane) ? "" : " the plane at y=" + Math.Round(plane, 2))
                    + (picks.Count > 0 ? " (pick heights " + Math.Round(ymin, 2) + ".." + Math.Round(ymax, 2) + ")" : "")
                    + "; 285 points tried on the " + w + "x" + h + " window, " + (285 - picks.Count) + " found no floor tile (bare ground is no floor): point the camera at a floored lot");
            double[] H = ScreenFit.FitHomography(pts);
            Dictionary<string, object> r = Util.Obj();
            r["samples"] = pts.Count;
            r["picks"] = picks.Count;
            if (!double.IsNaN(plane)) r["plane_y"] = Math.Round(plane, 2);
            r["max_error_px"] = Math.Round(ScreenFit.MaxError(H, pts), 2);
            r["window"] = w + "x" + h;
            sHomography = H;
            sCalibPlane = plane;
            sCalibInfo = r;
            return r;
        }

        static double[] ToPixels(double x, double z, double plane)
        {
            bool samePlane = double.IsNaN(plane) ? double.IsNaN(sCalibPlane) : Math.Abs(plane - sCalibPlane) < 0.01;
            if ((sHomography == null && !sCalibGame) || !samePlane || CameraMoved())
            {
                try { CalibrateAt(plane); }
                catch (McpException e)
                {
                    // no floor to pick (a bare lot before its first floor): the game's own projection, as build_layout's
                    // pixels (LayPx, docs/200), at the plane's height, else the terrain's. Kept until the camera or plane moves.
                    if (CameraMoved()) throw;
                    sCalibGame = true;
                    sCalibPlane = plane;
                    sCalibInfo = Util.Obj();
                    sCalibInfo["projection"] = "game (World.GetScreenSpacePos)";
                    sCalibInfo["picks_error"] = e.Message;
                }
            }
            if (!sCalibGame) return ScreenFit.Project(sHomography, x, z);
            float y = double.IsNaN(plane) ? World.GetTerrainHeight((float)x, (float)z) : (float)plane;
            Vector2 sp;
            if (!World.GetScreenSpacePos(new Vector3((float)x, y, (float)z), out sp))
                throw new McpException("no screen position for " + Math.Round(x, 2) + "," + Math.Round(y, 2) + "," + Math.Round(z, 2) + ": behind the camera?");
            return new double[] { sp.x, sp.y };
        }

        // ToPixels runs on the game's projection: the floor picks found too few tiles for a fit
        static bool sCalibGame;

        // next ToPixels fits again (camera, level or mode changed)
        static void ResetCalib() { sHomography = null; sCalibGame = false; }

        // ------------------------------------------------------------ tiles

        // floor_grid {level, x0, z0, x1, z1}: one string per row z of the home lot, '#' = World.HasSolidFloor, '.' = none,
        // 'S' = a Stairs object's tile on that level (object level), so a repro can see where a level has floor.
        static object FloorGrid(Args a)
        {
            Lot lot = HomeLot();
            int L = (int)a.Long("level", 0), x0 = (int)a.Long("x0", 0), z0 = (int)a.Long("z0", 0), x1 = (int)a.Long("x1", 20), z1 = (int)a.Long("z1", 20);
            List<object> rows = new List<object>();
            for (int z = z0; z <= z1; z++)
            {
                char[] row = new char[x1 - x0 + 1];
                for (int x = x0; x <= x1; x++)
                {
                    LotLocation h = new LotLocation(x, z, (sbyte)L, 0);
                    bool f = World.HasSolidFloor(lot.LotId, h);
                    bool w = World.WallExistsBetween(lot.LotId, h, new LotLocation(x + 1, z, (sbyte)L, 0))
                        || World.WallExistsBetween(lot.LotId, h, new LotLocation(x, z + 1, (sbyte)L, 0));
                    row[x - x0] = f ? (w ? 'W' : '#') : (w ? 'w' : '.');
                }
                rows.Add(z.ToString("00") + " " + new string(row));
            }
            Dictionary<string, object> r = Util.Obj();
            r["level"] = L;
            r["rows"] = rows;
            return r;
        }

        // stair_lots: residential lots without a household whose Stairs run from level 0 (no foundation under the bottom end)
        // to level 1: lot id, name, value and each such flight's bottom / top lot tiles (a basement can go under it).
        static object StairLots(Args a)
        {
            List<object> res = new List<object>();
            bool home = a.Bool("home", false);
            foreach (Lot lot in LotManager.AllLots)
            {
                if (home)
                {
                    if (lot != HomeLot()) continue;
                    foreach (Sims3.Gameplay.Core.Stairs st in lot.GetObjects<Sims3.Gameplay.Core.Stairs>())
                    {
                        Vector3 b0 = st.GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Bottom0);
                        Vector3 t0 = st.GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Top0);
                        LotLocation lb = LotLocation.Invalid, lt = LotLocation.Invalid;
                        World.GetLotLocation(b0, ref lb);
                        World.GetLotLocation(t0, ref lt);
                        res.Add(st.ObjectId.Value.ToString() + " L" + lb.mLevel + " " + lb.mX + "," + lb.mZ + " -> L" + lt.mLevel + " " + lt.mX + "," + lt.mZ);
                    }
                    continue;
                }
                if (lot == null || !lot.IsResidentialLot || lot.Household != null) continue;
                List<object> fl = new List<object>();
                foreach (Sims3.Gameplay.Core.Stairs st in lot.GetObjects<Sims3.Gameplay.Core.Stairs>())
                {
                    Vector3 b = st.GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Bottom0);
                    Vector3 t = st.GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Top0);
                    LotLocation lb = LotLocation.Invalid, lt = LotLocation.Invalid;
                    World.GetLotLocation(b, ref lb);
                    World.GetLotLocation(t, ref lt);
                    if (lb.mLevel != 0 || lt.mLevel != 1) continue;
                    if (World.IsDeckFoundationAtLotLoc(lot.LotId, b.x, b.z, 0)) continue;
                    fl.Add(lb.mX + "," + lb.mZ + " -> " + lt.mX + "," + lt.mZ);
                }
                if (fl.Count == 0) continue;
                Dictionary<string, object> e = Util.Obj();
                e["id"] = lot.LotId.ToString();
                e["name"] = lot.Name;
                e["flights"] = fl;
                res.Add(e);
            }
            return res;
        }

        // destroy_object {id}: GameObject.Destroy on any object (a repro taking out a lot's own stairs: the sledgehammer
        // needs a pick on the object, as build_cc_cycle's fallback does)
        static object DestroyObject(Args a)
        {
            GameObject o = GameObject.GetObject(new ObjectGuid(ulong.Parse(a.Str("id"))));
            if (o == null) throw new McpException("no object " + a.Str("id"));
            string t = o.GetType().Name;
            o.Destroy();
            Dictionary<string, object> r = Util.Obj();
            r["destroyed"] = t;
            return r;
        }

        // stair_stacks {}: every lot's pairs of stair flights stacked one level apart (stacked-stairs work): the lower flight's top level
        // is the upper flight's bottom level and their runs overlap in plan (each run = the flat rect between its two lane-0
        // ends, kRunHalfWidth wide). relation: same / opposite / cross by the two ascent directions. Lot id, name, household.
        const float kRunHalfWidth = 0.45f;
        static object StairStacks(Args a)
        {
            List<object> res = new List<object>();
            bool basements = a.Bool("basements", false);  // {basements: true}: every flight whose bottom end is below level 0 instead
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null) continue;
                Sims3.Gameplay.Core.Stairs[] st = lot.GetObjects<Sims3.Gameplay.Core.Stairs>();
                if (st.Length < (basements ? 1 : 2)) continue;
                int n = st.Length;
                Vector3[] b = new Vector3[n], t = new Vector3[n];
                int[] lb = new int[n], lt = new int[n];
                for (int i = 0; i < n; i++)
                {
                    b[i] = st[i].GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Bottom0);
                    t[i] = st[i].GetPositionOfSlot(Sims3.Gameplay.Core.Stairs.RoutingSlots.Stairs_Top0);
                    LotLocation x = LotLocation.Invalid, y = LotLocation.Invalid;
                    World.GetLotLocation(b[i], ref x);
                    World.GetLotLocation(t[i], ref y);
                    lb[i] = x.mLevel; lt[i] = y.mLevel;
                    if (basements && lb[i] < 0)
                        res.Add(lot.Name + " | " + (lot.Household != null ? lot.Household.Name : "") + " | lot " + lot.LotId + " | " + st[i].ObjectId.Value
                            + " L" + lb[i] + "->L" + lt[i] + " bottom " + StP(b[i]) + " top " + StP(t[i]));
                }
                if (basements) continue;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        if (i == j || lt[i] != lb[j] || lt[i] != lb[i] + 1 || lt[j] != lb[j] + 1) continue;
                        float ov = RunOverlap(b[i], t[i], b[j], t[j]);
                        if (ov <= 0f) continue;
                        float ax = t[i].x - b[i].x, az = t[i].z - b[i].z, bx = t[j].x - b[j].x, bz = t[j].z - b[j].z;
                        float dot = (ax * bx + az * bz) / (float)Math.Max(1e-3, Math.Sqrt((ax * ax + az * az) * (bx * bx + bz * bz)));
                        Dictionary<string, object> e = Util.Obj();
                        e["lot"] = lot.LotId.ToString();
                        e["name"] = lot.Name;
                        e["household"] = lot.Household != null ? lot.Household.Name : "";
                        e["lower"] = st[i].ObjectId.Value.ToString() + " L" + lb[i] + "->L" + lt[i];
                        e["upper"] = st[j].ObjectId.Value.ToString() + " L" + lb[j] + "->L" + lt[j];
                        e["relation"] = dot > 0.7f ? "same" : dot < -0.7f ? "opposite" : "cross";
                        e["overlap_m2"] = Math.Round(ov, 2);
                        e["lower_top_to_upper_bottom_m"] = Math.Round(Math.Sqrt((t[i].x - b[j].x) * (t[i].x - b[j].x) + (t[i].z - b[j].z) * (t[i].z - b[j].z)), 2);
                        res.Add(e);
                    }
            }
            return res;
        }

        // area where two flat runs (axis-aligned bounding rects of bottom..top widened by kRunHalfWidth) overlap
        static float RunOverlap(Vector3 b0, Vector3 t0, Vector3 b1, Vector3 t1)
        {
            float x0 = Math.Min(b0.x, t0.x) - kRunHalfWidth, x1 = Math.Max(b0.x, t0.x) + kRunHalfWidth;
            float z0 = Math.Min(b0.z, t0.z) - kRunHalfWidth, z1 = Math.Max(b0.z, t0.z) + kRunHalfWidth;
            float u0 = Math.Min(b1.x, t1.x) - kRunHalfWidth, u1 = Math.Max(b1.x, t1.x) + kRunHalfWidth;
            float w0 = Math.Min(b1.z, t1.z) - kRunHalfWidth, w1 = Math.Max(b1.z, t1.z) + kRunHalfWidth;
            float dx = Math.Min(x1, u1) - Math.Max(x0, u0), dz = Math.Min(z1, w1) - Math.Max(z0, w0);
            return dx > 0f && dz > 0f ? dx * dz : 0f;
        }

        static object TileInfo(Args a)
        {
            Lot lot = HomeLot();
            Dictionary<string, object> r = Util.Obj();
            if (a.Has("lx"))
            {
                LotLocation loc = new LotLocation((int)a.Long("lx"), (int)a.Long("lz"), (sbyte)a.Long("level", 0), 0);
                Vector3 wp = Vector3.Zero;
                World.GetWorldPosition(lot.LotId, loc, ref wp);
                r["world"] = Pos(wp);
                r["room"] = World.GetRoomId(lot.LotId, loc);
                r["solid_floor"] = World.HasSolidFloor(lot.LotId, loc);
                if (a.Has("lx2"))
                {
                    LotLocation b = new LotLocation((int)a.Long("lx2"), (int)a.Long("lz2"), loc.mLevel, 0);
                    r["wall_between"] = World.WallExistsBetween(lot.LotId, loc, b);
                }
            }
            else
            {
                Vector3 p = new Vector3((float)a.Double("x"), (float)a.Double("y", 0), (float)a.Double("z"));
                if (!a.Has("y")) p.y = World.GetTerrainHeight(p.x, p.z);
                LotLocation loc = new LotLocation();
                r["lot_id"] = Util.Id(World.GetLotLocation(p, ref loc));
                r["lx"] = loc.mX;
                r["lz"] = loc.mZ;
                r["level"] = loc.mLevel;
                r["room"] = World.GetRoomId(p);
            }
            return r;
        }

        // ------------------------------------------------------------ tools

        static ResourceKey ParseKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return new ResourceKey(0uL, 0u, 0u);
            string[] k = s.Split(':');
            return new ResourceKey(ulong.Parse(k[2], NumberStyles.HexNumber), uint.Parse(k[0], NumberStyles.HexNumber),
                                   uint.Parse(k[1], NumberStyles.HexNumber));
        }

        // tool: 0 wall, 1 wallpaper, 2 floor, 3 foundation, 4 object, 8 fence, 12 sledgehammer, 16 stairs, 17 railings,
        // 20 column, 25 wall drag (room), 30 half wall (Sims3.UI.ToolMessageID in UI.dll). product "first": the first
        // catalog entry for that tool, as the build catalog fills it: the first wall/floor pattern preset for 1/2, else the
        // first UserToolUtils.GetProductList entry of the same number (the BuildBuyProductType values equal the tool ids for
        // 0, 2, 3, 8, 16, 17, 20); no entry leaves the empty key.
        static object ToolSelect(Args a)
        {
            uint tool = (uint)a.Long("tool");
            string prod = a.Has("product") ? a.Str("product") : null;
            bool hasPreset = a.Has("preset");
            uint preset = hasPreset ? (uint)a.Long("preset") : 0u;
            ResourceKey key = ParseKey(prod == "first" ? null : prod);
            if (prod == "first" && (tool == 1 || tool == 2))
            {
                List<object> ps = tool == 1 ? UserToolUtils.GetWallPatternPresetListByType(0xFFFFFFFF)
                                            : UserToolUtils.GetFloorPatternPresetListByType(0xFFFFFFFF);
                BuildBuyPreset first = null;
                if (ps != null)
                    foreach (object o in ps)
                    {
                        first = o as BuildBuyPreset;
                        if (first != null && first.Product != null) break;
                        first = null;
                    }
                if (first == null) throw new McpException("no pattern preset for tool " + tool);
                key = first.Product.ProductResourceKey;
                preset = (uint)first.ID;
                hasPreset = true;
            }
            else if (prod == "first")
            {
                List<object> list = UserToolUtils.GetProductList((UserToolUtils.BuildBuyProductType)tool);
                BuildBuyProduct first = list != null && list.Count > 0 ? list[0] as BuildBuyProduct : null;
                if (first != null) key = first.ProductResourceKey;
            }
            if (hasPreset) UserToolUtils.UserToolGeneric(tool, key, preset);
            else UserToolUtils.UserToolGeneric(tool, key);
            UIManager.GetSceneWindow().StartForwardingEventsToUserTools();
            Dictionary<string, object> r = Util.Obj();
            r["tool"] = tool;
            r["product"] = KeyString(key);
            if (hasPreset) r["preset"] = preset;
            return r;
        }

        // build_level {up?: true} or {level: n}: the build UI's floor up/down buttons (ZoomPuck -> Lot.ChangeDisplayLevel) on
        // the home lot. Walls, floors and stairs are drawn on the displayed level. aim: [lx, lz] also points the camera at
        // that home-lot tile (from 15 m up and 12 m back), so a later tool_drag with "tiles" can calibrate on screen.
        // Returns the level after the change.
        static object BuildLevel(Args a)
        {
            Lot lot = HomeLot();
            bool changed = a.Has("level") ? lot.SetDisplayLevel((int)a.Long("level"))
                                          : lot.ChangeDisplayLevel(a.Bool("up", true) ? 1 : -1);
            ResetCalib();  // floor picks move with the displayed level
            List<object> aim = a.List("aim");
            if (aim != null && aim.Count == 2)
            {
                Vector3 t = Vector3.Zero;
                World.GetWorldPosition(lot.LotId, new LotLocation(Convert.ToInt32(aim[0], CultureInfo.InvariantCulture),
                    Convert.ToInt32(aim[1], CultureInfo.InvariantCulture), (sbyte)lot.CurrentLotDisplayLevel, 0), ref t);
                CameraController.SetPositionAndTarget(new Vector3(t.x, t.y + 15f, t.z - 12f), t);
            }
            Dictionary<string, object> r = Util.Obj();
            r["changed"] = changed;
            r["level"] = lot.CurrentLotDisplayLevel;
            r["top"] = lot.RoofLevel;
            return r;
        }

        // Press at the first point, move through the rest, release at the last (world x,z pairs, or pixels with
        // "pixels": true, or home-lot vertex coordinates [lx,lz] on the displayed level with "tiles": true, so a repro needs
        // no world coordinates: integers are grid vertices for wall runs, [lx + 0.5, lz + 0.5] the tile centre for floors and
        // clicks). One drag draws a wall run, paints a floor rectangle, or clicks (single point).
        // Fails before any mouse event when points at least 0.5 m apart project closer than min_px (default 8), and
        // for tiles when a floor pick at a projected pixel lands more than 1 m from its tile. Returns pixels, calib
        // (the fit used) and, for tiles, check_m (largest pick-back distance).
        static object ToolDrag(Args a)
        {
            List<object> raw = a.List("points");
            if (raw == null || raw.Count == 0) throw new McpException("points: [[x,z], ...] required");
            bool pixels = a.Bool("pixels", false);
            bool tiles = a.Bool("tiles", false);
            Lot tileLot = tiles ? HomeLot() : null;
            int frames = (int)a.Long("frames", 3);
            List<double[]> raw2px = new List<double[]>();
            List<double[]> world = new List<double[]>();
            double plane = double.NaN; // tiles: the displayed level's floor height, so the fit ignores other planes
            // screen: true (with tiles): pixels from World.GetScreenSpacePos, the game's own projection (as build_layout), at
            // the tile corner [lx, lz] plus [dx, dz] metres along the lot axes (default 0.5, 0.5 = the tile centre), height = the
            // displayed level's floor (+ dy). Needs no floor picks, so it works on bare ground and in build mode.
            if (tiles && a.Bool("screen", false))
            {
                double ox = a.Double("dx", 0.5), oz = a.Double("dz", 0.5), oy = a.Double("dy", 0);
                foreach (object o in raw)
                {
                    IList p = (IList)o;
                    double x = Convert.ToDouble(p[0], CultureInfo.InvariantCulture), z = Convert.ToDouble(p[1], CultureInfo.InvariantCulture);
                    int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
                    sbyte lv = (sbyte)tileLot.CurrentLotDisplayLevel;
                    Vector3 c0 = Vector3.Zero, cx = Vector3.Zero, cz = Vector3.Zero;
                    World.GetWorldPosition(tileLot.LotId, new LotLocation(ix, iz, lv, 0), ref c0);
                    World.GetWorldPosition(tileLot.LotId, new LotLocation(ix + 1, iz, lv, 0), ref cx);
                    World.GetWorldPosition(tileLot.LotId, new LotLocation(ix, iz + 1, lv, 0), ref cz);
                    double fx = x - ix + ox, fz = z - iz + oz;
                    Vector3 w = new Vector3((float)(c0.x + (cx.x - c0.x) * fx + (cz.x - c0.x) * fz), 0f,
                                            (float)(c0.z + (cx.z - c0.z) * fx + (cz.z - c0.z) * fz));
                    w.y = (float)(LevelPlaneY(tileLot, w, lv) + oy);  // upper levels: GetLevelHeight (StairForceHandlers.cs)
                    Vector2 sp;
                    if (!World.GetScreenSpacePos(w, out sp)) throw new McpException("no screen position for tile " + x + "," + z);
                    raw2px.Add(new double[] { sp.x, sp.y });
                }
                pixels = true;
            }
            // tiles: lot vertex coordinates in build_layout's frame (TileCorner, as LayAt), so [x + 0.5, z + 0.5] is the tile
            // centre; GetWorldPosition of an integer LotLocation alone dropped the half and may answer a centre, not a corner
            Vector3 c00 = Vector3.Zero, ex = Vector3.Zero, ez = Vector3.Zero;
            if (tiles)
            {
                c00 = TileCorner(tileLot, 0, 0);
                ex = Minus(TileCorner(tileLot, 1, 0), c00);
                ez = Minus(TileCorner(tileLot, 0, 1), c00);
            }
            foreach (object o in raw)
            {
                IList p = (IList)o;
                double x = Convert.ToDouble(p[0], CultureInfo.InvariantCulture), z = Convert.ToDouble(p[1], CultureInfo.InvariantCulture);
                if (tiles)
                {
                    Vector3 tp = Plus(Plus(c00, ex, (float)x), ez, (float)z);
                    if (double.IsNaN(plane))
                    {
                        Vector3 wp = Vector3.Zero;
                        World.GetWorldPosition(tileLot.LotId, new LotLocation((int)Math.Floor(x), (int)Math.Floor(z), (sbyte)tileLot.CurrentLotDisplayLevel, 0), ref wp);
                        plane = wp.y;
                    }
                    x = tp.x;
                    z = tp.z;
                }
                world.Add(new double[] { x, z });
            }
            List<double[]> px = new List<double[]>();
            if (raw2px.Count > 0) { px = raw2px; world = raw2px; }
            else foreach (double[] p in world) px.Add(pixels ? p : ToPixels(p[0], p[1], plane));
            double checkM = 0;
            if (!pixels)
            {
                string bad = ScreenFit.Degenerate(world, px, a.Double("min_px", 8));
                if (bad != null) throw new McpException("degenerate drag: " + bad);
                if (tiles && !sCalibGame)
                    // Pick back through each pixel: the floor there must be the tile asked for (tiles are 1 m). On the game's
                    // projection (no floor yet) a bare tile has nothing to pick: the pixels are the game's own, no second check.
                    for (int i = 0; i < px.Count; i++)
                    {
                        Vector3 hit = Vector3.Zero;
                        double d = World.PickFloorAtWindowPoint((int)px[i][0], (int)px[i][1], ref hit)
                            ? Math.Sqrt((hit.x - world[i][0]) * (hit.x - world[i][0]) + (hit.z - world[i][1]) * (hit.z - world[i][1]))
                            : double.PositiveInfinity;
                        checkM = Math.Max(checkM, d);
                        if (d > 1.0)
                            throw new McpException("tile point " + i + " projects to a pixel whose floor pick is "
                                + (double.IsInfinity(d) ? "empty" : Math.Round(d, 2) + " m away") + "; calibration "
                                + Json.Write(sCalibInfo));
                    }
            }
            uint button = (uint)a.Long("button", 1000);
            uint mods = (uint)a.Long("modifiers", 0);
            if (raw2px.Count > 0)
            {
                // screen mode: build_layout's drag (a hover first, then down, 8 moves, up, each a game tick apart)
                uint dwell = (uint)a.Long("dwell", 10);
                List<double[]> sp = raw2px;
                RunAsync("tool drag screen " + sp.Count + " pts", delegate
                {
                    UIManager.GetSceneWindow().StartForwardingEventsToUserTools();
                    Drag(sp[0], sp[sp.Count - 1], dwell, mods);
                });
                Dictionary<string, object> rs = Util.Obj();
                List<object> o2 = new List<object>();
                foreach (double[] p in sp) o2.Add(new double[] { Math.Round(p[0], 1), Math.Round(p[1], 1) });
                rs["pixels"] = o2;
                return rs;
            }
            RunAsync("tool drag " + px.Count + " pts", delegate
            {
                UIManager.GetSceneWindow().StartForwardingEventsToUserTools();
                Move(px[0], mods, frames);
                UserToolUtils.ForwardUserToolMouseEvent(UserToolUtils.UserToolMouseEventType.kUserToolMouseDown,
                                                        (float)px[0][0], (float)px[0][1], button, mods);
                Simulator.Sleep((uint)frames);
                for (int i = 1; i < px.Count; i++)
                {
                    // Interpolate so the tool sees a continuous drag.
                    for (int s = 1; s <= 8; s++)
                    {
                        double t = s / 8.0;
                        Move(new double[] { px[i - 1][0] + (px[i][0] - px[i - 1][0]) * t, px[i - 1][1] + (px[i][1] - px[i - 1][1]) * t },
                             mods, 1);
                    }
                }
                double[] last = px[px.Count - 1];
                Simulator.Sleep((uint)frames);
                UserToolUtils.ForwardUserToolMouseEvent(UserToolUtils.UserToolMouseEventType.kUserToolMouseUp,
                                                        (float)last[0], (float)last[1], button, mods);
                Simulator.Sleep((uint)frames);
            });
            List<object> outPx = new List<object>();
            foreach (double[] p in px) outPx.Add(new double[] { Math.Round(p[0], 1), Math.Round(p[1], 1) });
            Dictionary<string, object> r = Util.Obj();
            r["pixels"] = outPx;
            if (!pixels) r["calib"] = sCalibInfo;
            if (tiles) r["check_m"] = Math.Round(checkM, 2);
            return r;
        }

        static void Move(double[] p, uint mods, int frames)
        {
            UserToolUtils.ForwardUserToolMouseEvent(UserToolUtils.UserToolMouseEventType.kUserToolMouseMove,
                                                    (float)p[0], (float)p[1], 0u, mods);
            Simulator.Sleep((uint)Math.Max(1, frames));
        }

        static object BuildPresets(Args a)
        {
            string kind = a.Str("kind", "floor");
            uint cat = (uint)a.Long("category", 0xFFFFFFFF);
            List<object> src = kind == "wall" ? UserToolUtils.GetWallPatternPresetListByType(cat)
                                              : UserToolUtils.GetFloorPatternPresetListByType(cat);
            string q = a.Has("query") ? a.Str("query").ToLowerInvariant() : null;
            List<object> list = new List<object>();
            if (src != null)
                foreach (object o in src)
                {
                    BuildBuyPreset p = o as BuildBuyPreset;
                    if (p == null || p.Product == null) continue;
                    string name = p.Product.CatalogName ?? "";
                    if (q != null && name.ToLowerInvariant().IndexOf(q) < 0) continue;
                    Dictionary<string, object> d = Util.Obj();
                    d["name"] = name;
                    d["product"] = KeyString(p.Product.ProductResourceKey);
                    d["preset"] = p.ID;
                    d["price"] = (int)p.Product.Price;
                    list.Add(d);
                    if (list.Count >= (int)a.Long("limit", 40)) break;
                }
            return list;
        }

        static object AutoRoof(Args a)
        {
            Lot lot = HomeLot();
            World.LotDoAutoRoof(lot.LotId);
            Dictionary<string, object> r = Util.Obj();
            r["roofed"] = lot.Name;
            return r;
        }
    }
}
