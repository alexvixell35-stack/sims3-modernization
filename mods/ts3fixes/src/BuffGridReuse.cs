using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // buffgridreuse (tuning kBuffGridReuse, default OFF since 1218, was ON in v0.3.5; works inside the buffgrid hook, UiCaches.cs (26), which is on by
    // default). When the moodlet set changed, the game's SimDisplay.PopulateBuffGrid clears the grid and loads a new
    // HUDMoodletGridCell layout and icon for every moodlet (4-7 ms a rebuild, about 415 rebuilds per 10 min of ultra play,
    // bgrate-1212), though usually one moodlet came or went. ItemGrid.Clear() detaches its cell windows without disposing
    // them (DisposeOnDetach stays false), and a window is destroyed only by its finalizer once nothing holds it [verified,
    // UI.dll]. So this rebuild keeps the cells of moodlets that stay (same buff object, polarity and icon as when the cell
    // was built), clears the grid, adds the cells back in the new order with the tag and tooltip callback the game sets, and
    // loads a layout and icon only for a new moodlet. The time-left text of every cell is then set by the game's own
    // UpdateMoodletTimeouts. Cells of moodlets that left are dropped, as the game's Clear() drops them. Any surprise (a cell
    // the snapshot does not describe, no tooltip callback to copy, an exception) runs the game's rebuild instead.
    // Counters: [9286] rebuilds done here, [9287] cells kept, [9288] cells loaded, [9289] fell back to the game's rebuild
    // after the grid was cleared (an exception).
    public static partial class Fixes
    {
        const int kBgrRebuilds = 9286, kBgrKept = 9287, kBgrLoaded = 9288, kBgrFailed = 9289;
        const uint kBgrIcon = 116766768u;  // the cell's icon window (HUDMoodletGridCell)
        // timing (us, summed; read by BuffGridTickCheck): [0] Clear, [1] new cells' layout + icon, [2] AddItem, [3] whole reuse
        // rebuild incl. UpdateMoodletTimeouts, [4] the game's rebuild while buffgrid is on, [5] / [6] their counts
        internal static readonly long[] sBgrUs = new long[7];
        // ItemGrid.AddItem refreshes the grid and its scrollbar after every item unless the grid is populating; the reuse rebuild
        // sets that flag for all items but the last, so the last AddItem does the one refresh (as EA's own BeginPopulating does)
        static readonly FieldInfo sBgrPopulating = typeof(ItemGrid).GetField("mPopulating", BindingFlags.Instance | BindingFlags.NonPublic);
        // the tooltip callback a window holds lives in UIManager's registry (WindowBase's getter is private)
        static readonly FieldInfo sBgrTips = typeof(UIManager).GetField("mCreateTooltipCallbackRegistry", BindingFlags.Static | BindingFlags.NonPublic);

        internal static WindowBase.CreateTooltipCallback BgrTip(WindowBase w)
        {
            Dictionary<WindowBase, WindowBase.CreateTooltipCallback> d = sBgrTips == null ? null : sBgrTips.GetValue(null) as Dictionary<WindowBase, WindowBase.CreateTooltipCallback>;
            WindowBase.CreateTooltipCallback cb;
            return d != null && w != null && d.TryGetValue(w, out cb) ? cb : null;
        }

        // display: the SimDisplay running the hook (its CreateBuffTooltip is the only tooltip copied).
        // true = the grid now shows info's moodlets (the caller runs UpdateMoodletTimeouts); false = the caller runs the game's rebuild.
        static bool BuffGridReuse(ItemGrid grid, SimInfo info, List<BuffCell> snap, object display)
        {
            List<ItemGridCellItem> old = grid.Items;
            if (old.Count != snap.Count) return false;
            Dictionary<IBuff, WindowBase> keep = new Dictionary<IBuff, WindowBase>();
            WindowBase.CreateTooltipCallback tip = null;
            for (int i = 0; i < old.Count; i++)
            {
                BuffCell s = snap[i];
                WindowBase w = old[i].mWin;
                // a cell whose window no longer carries its moodlet and the display's tooltip (BgCellLive, UiCaches.cs) is not
                // kept, and its tooltip callback is not copied onto the new cells
                if (!ReferenceEquals(old[i].mTag, s.Buff) || !BgCellLive(w, s.Buff, display)) return false;
                if (tip == null) tip = BgrTip(w);
                if (s.Buff.UIBuffPolarity == s.Polarity && s.Buff.ThumbKey == s.Thumb && !keep.ContainsKey(s.Buff)) keep[s.Buff] = w;
            }
            if (tip == null) return false;
            int[] c = PatchCounters();
            try
            {
                uint t = SrcNowUs();
                grid.Clear();
                sBgrUs[0] += unchecked(SrcNowUs() - t);
                ResourceKey layout = ResourceKey.CreateUILayoutKey("HUDMoodletGridCell", 0u);
                List<ItemGridCellItem> cells = new List<ItemGridCellItem>(info.mBuffs.Count);
                foreach (IBuff b in new List<IBuff>(info.mBuffs))
                {
                    WindowBase w;
                    if (keep.TryGetValue(b, out w)) { keep.Remove(b); c[kBgrKept]++; }
                    else
                    {
                        // export id by polarity, as the game picks it: 1 positive (and any other), 2 negative, 3 neutral
                        int id = b.UIBuffPolarity == BuffPolarity.Negative ? 2 : b.UIBuffPolarity == BuffPolarity.Neutral ? 3 : 1;
                        t = SrcNowUs();
                        w = UIManager.LoadLayout(layout).GetWindowByExportID(id) as Window;
                        if (w == null) continue;  // the game skips such a moodlet too
                        Window icon = w.GetChildByID(kBgrIcon, true) as Window;
                        ImageDrawable img = icon == null ? null : icon.Drawable as ImageDrawable;
                        if (img != null) img.Image = UIManager.LoadUIImage(b.ThumbKey);
                        c[kBgrLoaded]++;
                        sBgrUs[1] += unchecked(SrcNowUs() - t);
                    }
                    w.Tag = b;
                    w.CreateTooltipCallbackFunction = tip;
                    cells.Add(new ItemGridCellItem(w, b));
                }
                t = SrcNowUs();
                try
                {
                    for (int i = 0; i < cells.Count; i++)
                    {
                        if (sBgrPopulating != null) sBgrPopulating.SetValue(grid, i < cells.Count - 1);
                        grid.AddItem(cells[i]);
                    }
                }
                finally { if (sBgrPopulating != null) sBgrPopulating.SetValue(grid, false); }
                sBgrUs[2] += unchecked(SrcNowUs() - t);
                c[kBgrRebuilds]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBgrFailed]++; return false; }
        }
    }
}
