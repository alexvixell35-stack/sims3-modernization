using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Metadata;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // castfill (tuning kCastFill, default ON since the 2026-12-03 import; docs/875). Create-a-Style's pattern bin (CASCompositorController
    // PopulateMaterialsBinGridTimeslicedTask, from opening the tool, every pattern-category switch and every refill) has two
    // EA flaws [verified IL, UI.dll]:
    // 1. It yields (Simulator.Sleep(0)) after every tile, and the whole tool is disabled (Enabled = false) until the last
    //    tile: a category of N patterns locks the tool for N sim frames however cheap the tiles are.
    // 2. Every tile calls Pattern.GetComplateName(key) for the tile's tooltip, which builds the pattern's whole
    //    TextureCompositor and ExportData (Pattern.GetCompositorDataLazyInit) just to read the name. The tooltip is used
    //    only when mDebugTooltips is set, and nothing ever sets it. The compositor cache it fills (sBuiltCompositors) is
    //    cleared by CASCompositorController.Dispose (Pattern.FlushPatternCache) on every CAS / Buy / Build exit, so each
    //    new visit rebuilds it for every tile shown.
    // The hook runs the same loop with the same tiles, order, data, thumbnails and end steps, but yields only once
    // kCastBudgetUs of tile work has run in the current frame, and asks for the name only when mDebugTooltips is set
    // (identical result: AddMaterialBinGridItem ignores the tooltip otherwise; a pattern whose compositor is needed for a
    // missing thumbnail still builds it through Pattern.GetCompositor, as before). The saved-colour part (ColorInfo
    // presets) is unchanged, including its wait for ObjectDesigner per preset. Off: the original runs.
    // Counters: [5120] fills run by the hook, [5121] tiles added, [5122] yields, [5123] debug-only name builds skipped.
    //
    // castquick (tuning kCastQuick, default off; docs/930): with castfill on, a category switch still takes 0.45-0.7 s on a
    // 120-160 pattern category, about 130-140 ms of it tile work [measured s1240-s1242, counter 5362]: the rest is
    // frames. castfill yields once 15 ms of tile work ran in a frame; the sim frame in CAS / Buy is a fixed 33.3 ms with
    // slack. castquick (runs the hook above, castfill on or off): (1) a 25 ms budget per frame while the locked bin
    // fills (measured: frames stay 33.3 ms on average, like EA's and castfill's fills); (2) the yield after the last
    // pattern tile is skipped when there are no saved colours at all (it only starts the saved-colour part on a new
    // frame); (3) in the saved-colour part, the yield after each preset tile is taken once the same budget is used up
    // instead of after every preset (EA's wait for ObjectDesigner per preset stays). Same tiles, order, data,
    // thumbnails and end steps. Not done on purpose: a thumbnail preload of the categories (what the third-party
    // Faster CASt does at start-up; castquick stacks with it), keeping parsed patterns across fills (measured gain
    // under 10 %), enabling the tool before the last tile.
    // Counters: [5360] fills with castquick, [5361] saved-colour yields skipped, [5362] tile work of the last fill in
    // ms, [5363] yields of the last fill, [5364] post-tile yields skipped (no saved colours).
    public static partial class Fixes
    {
        static void ApplyCastFill()
        {
            Patch(typeof(CASCompositorController), "PopulateMaterialsBinGridTimeslicedTask", typeof(CastFillHook), "FillHook", "FillOrig");
            Patch(typeof(CASCompositorController), "OnColorFinalized", typeof(CastColorHook), "FinalHook", "FinalOrig");
        }

        const uint kCastBudgetUs = 15000;  // tile work per sim frame before the fill yields: under half of the 33 ms sim frame measured in CAS and Buy
        const uint kCastQuickBudgetUs = 25000;  // castquick: the same while the locked bin fills, still under the 33 ms frame
        const BindingFlags kCastAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static FieldInfo sCfFilterButton, sCfGrid, sCfFilter, sCfSkewerSel, sCfNoContent, sCfDebugTips;
        static MethodInfo sCfFits, sCfAdd, sCfSelect;

        static bool CastFillBind()
        {
            if (sCfAdd != null) return true;
            Type t = typeof(CASCompositorController);
            sCfFilterButton = t.GetField("mFilterButton", kCastAll);
            sCfGrid = t.GetField("mMaterialsWindowGrid", kCastAll);
            sCfFilter = t.GetField("mCurrentFilter", kCastAll);
            sCfSkewerSel = t.GetField("mMaterialSkewerSelectedPattern", kCastAll);
            sCfNoContent = t.GetField("mMaterialsNoContentText", kCastAll);
            sCfDebugTips = t.GetField("mDebugTooltips", kCastAll);
            sCfFits = t.GetMethod("PatternFitsFilter", kCastAll, null, new Type[] { typeof(string), typeof(bool) }, null);
            sCfSelect = t.GetMethod("SelectCurrentMaterialInBin", kCastAll, null, new Type[] { typeof(bool) }, null);
            MethodInfo add = t.GetMethod("AddMaterialBinGridItem", kCastAll, null,
                new Type[] { typeof(ResourceKey), typeof(object), typeof(UIImage), typeof(string), typeof(ResourceKeyContentCategory) }, null);
            if (sCfFilterButton == null || sCfGrid == null || sCfFilter == null || sCfSkewerSel == null || sCfNoContent == null
                || sCfDebugTips == null || sCfFits == null || sCfSelect == null || add == null) return false;
            sCfAdd = add;
            return true;
        }

        public class CastFillHook : CASCompositorController
        {
            public CastFillHook(uint h) : base(h) { }

            public void FillHook(object inArg)
            {
                bool quick = ShortcutOn("castquick");
                if ((!quick && !ShortcutOn("castfill")) || !CastFillBind()) { FillOrig(inArg); return; }
                CastFillRun(this, (bool)inArg, quick);
            }

            public void FillOrig(object inArg) { } // receives PopulateMaterialsBinGridTimeslicedTask's original header
        }

        static bool CastFits(CASCompositorController c, string category, bool fav)
        {
            return (bool)sCfFits.Invoke(c, new object[] { category, fav });
        }

        static void CastAdd(CASCompositorController c, ResourceKey layout, object data, uint thumb, string tip, ResourceKeyContentCategory cat)
        {
            sCfAdd.Invoke(c, new object[] { layout, data, new UIImage(thumb), tip, cat });
        }

        // The original task body (EA's order and calls), with the per-tile yield replaced by a per-frame time budget and
        // the debug-only name lookup skipped when the debug tooltips are off. quick = castquick (header).
        static void CastFillRun(CASCompositorController self, bool changeTemp, bool quick)
        {
            if (CASCompositorController.Instance == null) return;
            int[] pc = PatchCounters();
            pc[5120]++;
            uint budget = quick ? kCastQuickBudgetUs : kCastBudgetUs;
            if (quick) pc[5360]++;
            float work = 0f; int yields = 0;
            Button filterButton = (Button)sCfFilterButton.GetValue(self);
            bool debugTips = (bool)sCfDebugTips.GetValue(self);
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                sw.Start();
                ResourceKey layoutKey = ResourceKey.CreateUILayoutKey("MaterialsGridItem", 0u);
                foreach (string category in Pattern.GetPatternCategories())
                {
                    if (!CastFits(self, category, false)) continue;
                    foreach (ResourceKey key in Pattern.GetPatternsForCategory(category))
                    {
                        ResourceKeyContentCategory type = UIUtils.GetCustomContentType(key);
                        if (filterButton.Selected && !UIUtils.IsCustomFiltered(type)) continue;
                        uint thumb = CompositorUtil.GetPatternThumbnail(category, key.InstanceId, null);
                        if (thumb == 0) thumb = CompositorUtil.GetPatternThumbnail(category, key.InstanceId, Pattern.GetCompositor(key));
                        string tip = null;
                        if (debugTips) tip = Pattern.GetComplateName(key); else pc[5123]++;
                        CastAdd(self, layoutKey, Pattern.GetComplate(key), thumb, tip, type);
                        pc[5121]++;
                        if (sw.GetElapsedTimeFloat() >= budget)
                        {
                            pc[5122]++;
                            work += sw.GetElapsedTimeFloat(); yields++;
                            Simulator.Sleep(0u);
                            if (CASCompositorController.Instance == null) return;
                            sw.Restart();
                        }
                    }
                }
                work += sw.GetElapsedTimeFloat();
                pc[5362] = (int)(work / 1000f); pc[5363] = yields;
                // The original's yield after the last pattern tile, so the saved-colour part starts on a new frame as
                // before (castquick: only when there are saved colours to show).
                List<ResourceKey> infos = null;
                if (quick) infos = ColorInfo.GetColorInfos(Sims3.ResourceTypes.kCASColorInfoResourceID);
                if (infos != null && infos.Count == 0) pc[5364]++;
                else
                {
                    Simulator.Sleep(0u);
                    if (CASCompositorController.Instance == null) return;
                }
                if (infos == null) infos = ColorInfo.GetColorInfos(Sims3.ResourceTypes.kCASColorInfoResourceID);
                sw.Restart();
                ItemGrid grid = (ItemGrid)sCfGrid.GetValue(self);
                // saved colours and favourites: EA's loop (castquick: the per-preset yield by budget)
                foreach (ResourceKey item in infos)
                {
                    if (filterButton.Selected && !UIUtils.IsCustomFiltered(UIUtils.GetCustomContentType(item))) continue;
                    ColorInfo info = ColorInfo.FromResourceKey(item);
                    if (info == null || info.Fabrics.Length > 1) continue;
                    Complate complate = CompositorUtil.ColorInfoToComplate(info);
                    if (complate.Key == ResourceKey.kInvalidResourceKey) { ColorInfo.DeletePreset(item); continue; }
                    if (!CastFits(self, complate.Category, info.Favorite)) continue;
                    TextureCompositor tc = complate.CreateTextureCompositor(null, null, 0u);
                    uint num;
                    if (tc != null)
                    {
                        byte[] data = tc.ExportData(null, null, null);
                        ObjectDesigner.SetNewPattern(complate.Name, data);
                        ObjectDesigner.UpdateTextures();
                        while (ObjectDesigner.IsProcessing) Simulator.Sleep(0u);
                        if (CASCompositorController.Instance == null) return;
                        num = CompositorUtil.GetPatternThumbnail(complate.Category, item.InstanceId, data);
                    }
                    else num = CompositorUtil.GetPatternThumbnail(complate.Category, item.InstanceId, null);
                    if ((string)sCfFilter.GetValue(self) != "Favorite")
                        CastAdd(self, layoutKey, item, num, complate.Name, UIUtils.GetCustomContentType(item));
                    else
                        CastAdd(self, layoutKey, item, num, complate.Name, (ResourceKeyContentCategory)info.FavoriteContentType);
                    pc[5121]++;
                    if (quick && sw.GetElapsedTimeFloat() < budget) { pc[5361]++; continue; }
                    Simulator.Sleep(0u);
                    if (CASCompositorController.Instance == null) return;
                    sw.Restart();
                }
                if ((int)sCfSkewerSel.GetValue(self) >= 0) sCfSelect.Invoke(self, new object[] { changeTemp });
                if (grid.Count == 0) ((WindowBase)sCfNoContent.GetValue(self)).Visible = true;
                self.Enabled = true;
                Pattern.FlushPatternComplates();
            }
            finally { sw.Dispose(); }
        }
    }

    // castcolornow (tuning kCastColorNow, default off; docs/930 §6). EA's colour picker throttles live updates while the
    // player drags on the wheel: OnColorChanged / OnColorFinalized start mPatternUpdateTimer, and OnTick applies the colour
    // (ApplyColor) only once that timer passed 150 ms and the design object is not processing [verified IL]. The release
    // (OnColorFinalized) waits for the same timer, so every finished colour pick is shown 150-200 ms late (measured s1240:
    // applied_ms 187-203 in every arm). The hook runs EA's OnColorFinalized, then, when EA's own OnTick test would pass
    // except for the timer (tool active, design object not processing, colour accepted: mColorFinalized set), does what
    // OnTick does at the timer's end now: ApplyColor() and mPatternUpdateTimer.Reset(). Drag updates keep EA's throttle;
    // a busy design object leaves it to OnTick as before. Counters: [5366] finished picks applied at once, [5367] left to
    // OnTick (busy), [5365] errors caught (shared with the castquick spare slot).
    public static partial class Fixes
    {
        static FieldInfo sCcnTimer, sCcnActive, sCcnObject, sCcnFinal;
        static MethodInfo sCcnApply;
        static PropertyInfo sCcnProcessing;

        static bool CastColorBind()
        {
            if (sCcnApply != null) return true;
            Type t = typeof(CASCompositorController);
            sCcnTimer = t.GetField("mPatternUpdateTimer", kCastAll);
            sCcnActive = t.GetField("mDesignModeToolActive", kCastAll);
            sCcnObject = t.GetField("mCurrentDesignObject", kCastAll);
            sCcnFinal = t.GetField("mColorFinalized", kCastAll);
            MethodInfo apply = t.GetMethod("ApplyColor", kCastAll, null, Type.EmptyTypes, null);
            if (sCcnTimer == null || sCcnActive == null || sCcnObject == null || sCcnFinal == null || apply == null) return false;
            sCcnApply = apply;
            return true;
        }

        public class CastColorHook : CASCompositorController
        {
            public CastColorHook(uint h) : base(h) { }

            public void FinalHook()
            {
                FinalOrig();
                if (!ShortcutOn("castcolornow")) return;
                // an exception here (ApplyColor via reflection, a failed unbox, a destroyed controller) must not escape into EA's colour-picker event; [5365] counts it
                FixGateCore.Guard(delegate { if (CastColorBind()) CastColorNow(this); }, delegate { PatchCounters()[5365]++; });
            }

            public void FinalOrig() { } // receives OnColorFinalized's original header
        }

        static void CastColorNow(CASCompositorController self)
        {
            if (!(bool)sCcnFinal.GetValue(self) || !(bool)sCcnActive.GetValue(self)) return;  // EA did not accept it / tool closed
            object d = sCcnObject.GetValue(self);
            if (d == null) return;
            if (sCcnProcessing == null) sCcnProcessing = d.GetType().GetProperty("Processing", kCastAll);
            int[] pc = PatchCounters();
            if (sCcnProcessing == null || (bool)sCcnProcessing.GetValue(d, null)) { pc[5367]++; return; }  // OnTick applies it later, as EA
            StopWatch timer = sCcnTimer.GetValue(self) as StopWatch;
            if (timer == null || !timer.IsRunning()) return;
            sCcnApply.Invoke(self, null);
            timer.Reset();
            pc[5366]++;
        }
    }
}
