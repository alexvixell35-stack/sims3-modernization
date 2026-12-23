using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Metadata;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // cast_bench {where: cas|buy, cats: 4, clicks: 4, colors: 3, close: true}: times Create-a-Style (CASCompositorController)
    // the way a player drives it, in one game task (result in cas_state timings, action cast_bench). Entry is EA's own:
    // CAS = CASClothingCategory.SetTypeCategory(Tops, activateDesigner) (the second click on the selected type button), Buy =
    // CASCompositorController.SetTargetObject(ObjectGuid) on a designable object of the home lot (what BBCompositorManager
    // does for a pick in design mode). Category switch = what OnMaterialsComboBoxChanged does (filter, grid Clear,
    // PopulateMaterialsBinGrid(save button state)); pattern click = MaterialsWindowGridItemClicked with the tile's tag;
    // colour = ColorSelect(0) + OnColorChanged + OnColorFinalized (the picker's events; OnTick applies them);
    // close = OnMaterialsCloseClick. Each step: ms until the tool is idle again (Enabled, no fill task, design object and
    // ObjectDesigner not processing), sim frames in that time (one per Sleep(0)), tiles, ms of the first tile. The fill
    // adds one tile per sim frame (EA's Sleep(0) per tile), so frames ~= tiles tells whether the frame rate bounds it.
    // calls: per-call cost over the first category's patterns (thumbnail lookup without data, GetComplate, GetComplateName,
    // layout), cold (after the fill: names cached) is not separable, so "name_us" is reported for a category that was
    // not yet filled when it can be (the last combo entry). Nothing is saved: the CAS edit is left by the discard path,
    // the Buy edit is undone with the tool's own cancel steps (UndoAll) before close.
    public static partial class Handlers
    {
        static void RegisterCast()
        {
            Dispatcher.Register("cast_bench", CastBench);
            Dispatcher.Register("cast_thumbprobe", CastThumbProbe);
        }

        const BindingFlags kCastI = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static object CastF(string name)
        {
            FieldInfo f = typeof(CASCompositorController).GetField(name, kCastI);
            return f == null ? null : f.GetValue(CASCompositorController.Instance);
        }

        static object CastCall(string name, Type[] sig, params object[] args)
        {
            MethodInfo m = typeof(CASCompositorController).GetMethod(name, kCastI, null, sig, null);
            if (m == null) throw new McpException("CASCompositorController." + name + " not found");
            return m.Invoke(CASCompositorController.Instance, args);
        }

        static ItemGrid CastGrid() { return CastF("mMaterialsWindowGrid") as ItemGrid; }

        // Idle = the tool is enabled, no bin fill task runs and the design object is not processing. ObjectDesigner.IsProcessing
        // is not part of it (in CAS it can stay set while the Sim's textures rebuild); its end is reported separately.
        static bool CastIdle()
        {
            CASCompositorController c = CASCompositorController.Instance;
            if (c == null || !c.Enabled) return false;
            object d = CastF("mCurrentDesignObject");
            if (d != null)
            {
                PropertyInfo p = d.GetType().GetProperty("Processing", kCastI);
                if (p != null && (bool)p.GetValue(d, null)) return false;
            }
            return true;
        }

        // waits (game task) until idle holds for 3 frames in a row, or timeout; fills r with ms (idle), frames, tiles,
        // first_tile_ms, od_ms (first frame after idle with ObjectDesigner not processing; -1 = never within 3 s more)
        static void CastWait(Dictionary<string, object> r, int t0, int timeoutMs, bool needTiles)
        {
            // (EA never clears mPopulateItemGridTask when a fill ends; the fill's last step is Enabled = true, so that is the end.)
            // fill_ms: first frame with the tool enabled (and tiles when needTiles) = EA's fill end. ms: idle
            // (also the design object not processing) for 3 frames; the wait ends at most 3 s after the fill end, and on
            // timeout "blocked" names what was still busy.
            int frames = 0, first = -1, ok = 0, idleAt = -1, fillAt = -1;
            string blocked = null;
            while (System.Environment.TickCount - t0 < timeoutMs)
            {
                Simulator.Sleep(0);
                frames++;
                int now = System.Environment.TickCount - t0;
                ItemGrid g = CastGrid();
                int n = g == null ? 0 : g.Count;
                if (first < 0 && n > 0) first = now;
                CASCompositorController c = CASCompositorController.Instance;
                bool en = c != null && c.Enabled, fill = CastF("mPopulateItemGridTask") != null, proc = false;
                object d = CastF("mCurrentDesignObject");
                if (d != null) { PropertyInfo p = d.GetType().GetProperty("Processing", kCastI); proc = p != null && (bool)p.GetValue(d, null); }
                if (fillAt < 0 && en && (!needTiles || n > 0)) fillAt = now;
                if (en && !proc && (!needTiles || n > 0)) { if (ok++ == 0) idleAt = now; if (ok >= 3) break; } else ok = 0;
                blocked = (en ? "" : "disabled ") + (fill ? "fill " : "") + (proc ? "processing " : "") + (ObjectDesigner.IsProcessing ? "od" : "");
                if (fillAt >= 0 && now - fillAt > 3000) break;
            }
            r["fill_ms"] = fillAt;
            r["ms"] = ok >= 3 ? idleAt : -1;
            if (ok < 3) r["blocked"] = blocked;
            r["frames"] = frames;
            ItemGrid gg = CastGrid();
            r["tiles"] = gg == null ? 0 : gg.Count;
            r["first_tile_ms"] = first;
            if (frames > 0) r["ms_per_frame"] = Math.Round((System.Environment.TickCount - t0) / (double)frames, 2);
        }

        // After a pattern click or colour change: applied_ms = the change reached the model (colour: OnTick ran ApplyColor,
        // mColorFinalized cleared), done_ms = the Sim / object rebuild finished (CAS: CASModel not processing; Buy: the design
        // object and ObjectDesigner not processing) after at least one frame, max_frame_ms = longest sim frame in the window.
        static void CastApplyWait(Dictionary<string, object> r, int t0, string where, bool color)
        {
            int frames = 0, applied = color ? -1 : 0, done = -1, maxFrame = 0, last = t0;
            while (System.Environment.TickCount - t0 < 30000)
            {
                Simulator.Sleep(0);
                frames++;
                int tick = System.Environment.TickCount, now = tick - t0;
                if (tick - last > maxFrame) maxFrame = tick - last;
                last = tick;
                if (applied < 0) { object f = CastF("mColorFinalized"); if (f is bool && !(bool)f) applied = now; else continue; }
                bool busy;
                if (where == "cas") busy = Responder.Instance.CASModel.IsProcessing();
                else
                {
                    busy = ObjectDesigner.IsProcessing;
                    object d = CastF("mCurrentDesignObject");
                    if (d != null) { PropertyInfo p = d.GetType().GetProperty("Processing", kCastI); busy |= p != null && (bool)p.GetValue(d, null); }
                }
                if (!busy && frames >= 2) { done = now; break; }
            }
            r["applied_ms"] = applied; r["done_ms"] = done; r["max_frame_ms"] = maxFrame; r["frames"] = frames;
        }

        static GameObject CastBuyTarget()
        {
            Lot lot = HomeLot();
            if (lot == null) return null;
            GameObject best = null;
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                try
                {
                    if (o == null || o.InInventory || !CompositorUtil.CanObjectBeDesigned(o.ObjectId)) continue;
                    string n = o.GetType().Name;
                    if (n.Contains("Sofa") || n.Contains("Chair") || n.Contains("Bed")) return o;
                    if (best == null) best = o;
                }
                catch (Exception) { }
            }
            return best;
        }

        // cast_thumbprobe: how many CASt pattern thumbnails exist now, per shown category (lookup with no data: creates
        // nothing, CompositorUtil.GetPatternThumbnail answers 0 for a missing one). Tells whether a preload ran.
        static object CastThumbProbe(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["pattern_cache_built"] = Pattern.CacheBuilt;
            int have = 0, miss = 0;
            Dictionary<string, object> per = Util.Obj();
            foreach (string c in Pattern.GetPatternCategories())
            {
                if (c == "Old") continue;
                int h = 0, m = 0;
                foreach (ResourceKey k in Pattern.GetPatternsForCategory(c)) { if (CompositorUtil.GetPatternThumbnail(c, k.InstanceId, null) != 0) h++; else m++; }
                per[c] = h + "/" + (h + m); have += h; miss += m;
            }
            r["have"] = have; r["missing"] = miss; r["per_category"] = per;
            return r;
        }

        static object CastBench(Args a)
        {
            string where = a.Str("where", "cas").Trim().ToLowerInvariant();
            int cats = (int)a.Long("cats", 4), clicks = (int)a.Long("clicks", 4), colors = (int)a.Long("colors", 3);
            bool close = a.Bool("close", true);
            if (where == "cas" && !CasUp()) throw new McpException("CAS is not open (state " + SubState() + ")");
            if (where == "buy" && !BuyUp()) throw new McpException("Buy mode is not open (state " + SubState() + ")");
            if (sUiMeasuring) throw new McpException("previous CAS/Buy action is still being timed; wait and retry");
            sUiMeasuring = true;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                Dictionary<string, object> r = Util.Obj();
                r["action"] = "cast_bench";
                r["where"] = where;
                List<object> steps = new List<object>();
                r["steps"] = steps;
                try
                {
                    r["pattern_cache_built_before"] = Pattern.CacheBuilt;
                    // ---- open
                    Dictionary<string, object> s = Util.Obj(); s["step"] = "open"; steps.Add(s);
                    int t0 = System.Environment.TickCount;
                    if (where == "cas")
                    {
                        CASClothingCategory cc = Panel(typeof(CASClothingCategory)) as CASClothingCategory;
                        if (cc == null) throw new McpException("no clothing panel (cas_category everyday first)");
                        cc.SetTypeCategory(CASClothingCategory.Category.Tops, false);
                        for (int i = 0; i < 300 && Responder.Instance.CASModel.IsProcessing(); i++) Simulator.Sleep(0);
                        t0 = System.Environment.TickCount;
                        cc.SetTypeCategory(CASClothingCategory.Category.Tops, true);
                    }
                    else
                    {
                        if (CASCompositorController.Instance == null) throw new McpException("no CASCompositorController in Buy mode");
                        GameObject o = CastBuyTarget();
                        if (o == null) throw new McpException("no designable object on the home lot");
                        s["object"] = o.GetType().Name;
                        t0 = System.Environment.TickCount;
                        CASCompositorController.Instance.SetTargetObject(o.ObjectId);
                    }
                    CastWait(s, t0, 60000, true);
                    s["filter"] = CastF("mCurrentFilter");
                    r["pattern_cache_built_after_open"] = Pattern.CacheBuilt;
                    // pattern counts per category (cheap: the cache is built now)
                    int total = 0; Dictionary<string, object> per = Util.Obj();
                    foreach (string c in Pattern.GetPatternCategories()) { int n = Pattern.GetPatternsForCategory(c).Length; per[c] = n; total += n; }
                    r["patterns_total"] = total; r["patterns_per_category"] = per;
                    r["color_infos"] = ColorInfo.GetColorInfos(Sims3.ResourceTypes.kCASColorInfoResourceID).Count;
                    // ---- categories: the combo entries after the current one, then back to the first (warm revisit)
                    ComboBox combo = CastF("mMaterialComboBox") as ComboBox;
                    Button save = CastF("mMaterialsSaveButton") as Button;
                    List<string> tags = new List<string>();
                    if (combo != null) for (int i = 0; i < combo.ValueList.Count; i++) tags.Add(combo.EntryTags[i] as string);
                    r["combo"] = tags;
                    string startFilter = CastF("mCurrentFilter") as string;
                    List<string> visit = new List<string>();
                    foreach (string t in tags) if (t != startFilter && t != "Favorite" && visit.Count < cats) visit.Add(t);
                    if (startFilter != null) visit.Add(startFilter);
                    foreach (string t in visit)
                    {
                        Dictionary<string, object> cs = Util.Obj(); cs["step"] = "category"; cs["filter"] = t; steps.Add(cs);
                        int t1 = System.Environment.TickCount;
                        typeof(CASCompositorController).GetField("mCurrentFilter", kCastI).SetValue(CASCompositorController.Instance, t);
                        CastGrid().Clear();
                        CastCall("PopulateMaterialsBinGrid", new Type[] { typeof(bool) }, save != null && save.Enabled);
                        CastWait(cs, t1, 60000, false);
                        if (CASCompositorController.Instance == null) throw new McpException("tool closed during the category step");
                    }
                    // ---- per-call costs over the current category's patterns (warm: just filled)
                    r["calls_warm"] = CastCalls(startFilter);
                    // ---- pattern clicks
                    ItemGrid grid = CastGrid();
                    for (int k = 0; k < clicks && grid != null && grid.Count > 0; k++)
                    {
                        int idx = (k * 7 + 3) % grid.Count;
                        ItemGridCellItem it = grid.Items[idx];
                        Dictionary<string, object> ps = Util.Obj(); ps["step"] = "pattern"; ps["index"] = idx; steps.Add(ps);
                        int t2 = System.Environment.TickCount;
                        CastCall("MaterialsWindowGridItemClicked", new Type[] { typeof(WindowBase), typeof(ItemGridCellClickEvent) },
                            grid, new ItemGridCellClickEvent(it.mWin, it.mTag, MouseKeys.kMouseLeft, Modifiers.kModifierMaskNone, false));
                        CastApplyWait(ps, t2, where, false);
                    }
                    // ---- colour changes on channel 0
                    for (int k = 0; k < colors; k++)
                    {
                        Dictionary<string, object> co = Util.Obj(); co["step"] = "color"; steps.Add(co);
                        int t3 = System.Environment.TickCount;
                        CastCall("ColorSelect", new Type[] { typeof(int), typeof(bool) }, 0, false);
                        Vector3 v = new Vector3(0.2f + 0.25f * k, 0.6f, 0.9f - 0.25f * k);
                        CastCall("OnColorChanged", new Type[] { typeof(Vector3) }, v);
                        // through the picker's own delegate type, as ColorPicker raises it: reflection Invoke on a swapped
                        // method throws TargetException (docs/312), and ts3fixes castcolornow swaps this one
                        MethodInfo fin = typeof(CASCompositorController).GetMethod("OnColorFinalized", kCastI, null, Type.EmptyTypes, null);
                        ((ColorPicker.ColorChangeFinalized)Delegate.CreateDelegate(typeof(ColorPicker.ColorChangeFinalized), CASCompositorController.Instance, fin))();  // bind-ok: harness only, calls the swapped handler as the picker does
                        // the picker's timer applies it on a later OnTick: wait for the change to start, then for idle
                        CastApplyWait(co, t3, where, true);
                    }
                    // ---- close (Buy: undo every edit first, as the cancel path does, so the lot is unchanged)
                    if (close)
                    {
                        Dictionary<string, object> cl = Util.Obj(); cl["step"] = "close"; steps.Add(cl);
                        if (where == "buy")
                        {
                            System.Collections.IList q = CastF("mUndoRedoQueue") as System.Collections.IList;
                            if (q != null) for (int i = q.Count - 1; i >= 0; i--) { MethodInfo ua = q[i].GetType().GetMethod("UndoAll", kCastI); if (ua != null) ua.Invoke(q[i], null); }
                            for (int i = 0; i < 600 && !CastIdle(); i++) Simulator.Sleep(0);
                        }
                        int t4 = System.Environment.TickCount;
                        CastCall("OnMaterialsCloseClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, null, null);
                        int fr = 0;
                        while (System.Environment.TickCount - t4 < 30000)
                        {
                            Simulator.Sleep(0); fr++;
                            CASCompositorController c = CASCompositorController.Instance;
                            if (c == null || (!c.DesignModeToolActive && (ObjectGuid)CastF("mCloseTask") == ObjectGuid.InvalidObjectGuid)) break;
                        }
                        cl["ms"] = System.Environment.TickCount - t4; cl["frames"] = fr;
                    }
                }
                catch (Exception e)
                {
                    Exception x = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                    r["error"] = x.GetType().Name + ": " + x.Message;
                }
                finally
                {
                    r["state"] = SubState();
                    lock (sUiTimings) { sUiTimings.Add(r); if (sUiTimings.Count > 60) sUiTimings.RemoveAt(0); }
                    sUiMeasuring = false;
                }
            }));
            Dictionary<string, object> qd = Util.Obj();
            qd["queued"] = "cast_bench";
            return qd;
        }

        // per-call microseconds over one category's patterns, the calls PopulateMaterialsBinGridTimeslicedTask makes per tile
        static Dictionary<string, object> CastCalls(string category)
        {
            Dictionary<string, object> r = Util.Obj();
            if (category == null) return r;
            ResourceKey[] keys = Pattern.GetPatternsForCategory(category);
            r["category"] = category; r["patterns"] = keys.Length;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            ResourceKey layoutKey = ResourceKey.CreateUILayoutKey("MaterialsGridItem", 0u);
            List<Layout> layouts = new List<Layout>();
            float thumb = 0, complate = 0, name = 0, layout = 0, ctype = 0; int miss = 0;
            try
            {
                foreach (ResourceKey k in keys)
                {
                    sw.Restart(); UIUtils.GetCustomContentType(k); sw.Stop(); ctype += sw.GetElapsedTimeFloat();
                    sw.Restart(); uint h = CompositorUtil.GetPatternThumbnail(category, k.InstanceId, null); sw.Stop(); thumb += sw.GetElapsedTimeFloat();
                    if (h == 0) miss++;
                    sw.Restart(); Pattern.GetComplate(k); sw.Stop(); complate += sw.GetElapsedTimeFloat();
                    sw.Restart(); Pattern.GetComplateName(k); sw.Stop(); name += sw.GetElapsedTimeFloat();
                    if (layouts.Count < 40) { sw.Restart(); Layout l = UIManager.LoadLayout(layoutKey); l.GetWindowByExportID(1); sw.Stop(); layout += sw.GetElapsedTimeFloat(); layouts.Add(l); }
                }
                int n = Math.Max(1, keys.Length);
                r["thumb_lookup_us"] = Math.Round(thumb / n, 0);
                r["thumb_missing"] = miss;
                r["complate_us"] = Math.Round(complate / n, 0);
                r["name_us"] = Math.Round(name / n, 0);
                r["content_type_us"] = Math.Round(ctype / n, 0);
                r["layout_us"] = layouts.Count == 0 ? 0 : Math.Round(layout / layouts.Count, 0);
            }
            finally
            {
                foreach (Layout l in layouts) { try { l.Shutdown(); l.Dispose(); } catch (Exception) { } }
                sw.Dispose();
                Pattern.FlushPatternComplates();   // as the fill leaves it
            }
            return r;
        }
    }
}
