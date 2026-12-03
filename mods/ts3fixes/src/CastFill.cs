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
    public static partial class Fixes
    {
        static void ApplyCastFill()
        {
            Patch(typeof(CASCompositorController), "PopulateMaterialsBinGridTimeslicedTask", typeof(CastFillHook), "FillHook", "FillOrig");
        }

        const uint kCastBudgetUs = 15000;  // tile work per sim frame before the fill yields: under half of the 33 ms sim frame measured in CAS and Buy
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
                if (!ShortcutOn("castfill") || !CastFillBind()) { FillOrig(inArg); return; }
                CastFillRun(this, (bool)inArg);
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
        // the debug-only name lookup skipped when the debug tooltips are off.
        static void CastFillRun(CASCompositorController self, bool changeTemp)
        {
            if (CASCompositorController.Instance == null) return;
            int[] pc = PatchCounters();
            pc[5120]++;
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
                        if (sw.GetElapsedTimeFloat() >= kCastBudgetUs)
                        {
                            pc[5122]++;
                            Simulator.Sleep(0u);
                            if (CASCompositorController.Instance == null) return;
                            sw.Restart();
                        }
                    }
                }
                // The original's yield after the last pattern tile, so the saved-colour part starts on a new frame as before.
                Simulator.Sleep(0u);
                if (CASCompositorController.Instance == null) return;
                ItemGrid grid = (ItemGrid)sCfGrid.GetValue(self);
                // saved colours and favourites: EA's loop, unchanged
                foreach (ResourceKey item in ColorInfo.GetColorInfos(Sims3.ResourceTypes.kCASColorInfoResourceID))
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
                    Simulator.Sleep(0u);
                    if (CASCompositorController.Instance == null) return;
                }
                if ((int)sCfSkewerSel.GetValue(self) >= 0) sCfSelect.Invoke(self, new object[] { changeTemp });
                if (grid.Count == 0) ((WindowBase)sCfNoContent.GetValue(self)).Visible = true;
                self.Enabled = true;
                Pattern.FlushPatternComplates();
            }
            finally { sw.Dispose(); }
        }
    }
}
