using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;
using Sims3.UI.GameEntry;

namespace Ts3Agent
{
    // Forced repros for docs/12384. EA's own export writes a small test household into the library, EA's own placing or merging brings it
    // back, the library file is deleted in the same call. Family: one living child, one dead parent whose grave lies in the family
    // inventory ("Chest"), one dead parent whose grave is in the child's pocket ("Pocket").
    //   urnfamilylink_force, mergeurnlink_force  op run | undo
    //   urnfamily_save                           op plant | check | undo (plant leaves the placed household for the save)
    public static partial class Handlers
    {
        const string kFfuLast = "Ffuurn";
        const BindingFlags kFfuAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate PlaceResult FfuPlace(ExportBinContents b, Lot lot, PlaceAction action, bool buyFurnished, ref Sim active);
        delegate PlaceResult FfuMerge(ExportBinContents b, Lot lot, bool showConfirmDialog);
        delegate ExportBinContents FfuOpen(string info);
        static string sFfuFile;  // the library file of the running test

        static void RegisterForceUrnFamily()
        {
            Dispatcher.Register("urnfamilylink_force", delegate (Args a) { return FfuRun(a, "urnfamilylink", 119061, false); });
            Dispatcher.Register("mergeurnlink_force", delegate (Args a) { return FfuRun(a, "mergeurnlink", 119064, true); });
            Dispatcher.Register("urnfamily_save", delegate (Args a) { return FfuSave(a); });
        }

        static object FfuRun(Args a, string sw, int w, bool merge)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("op", "run") == "undo") { FfuUndo(); r["undone"] = true; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= w + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            FfuUndo();
            int would = c[w], fix = c[w + 1], err = c[w + 2];
            int chest, pocket;
            bool kid;
            string what;
            try { FfuBuild(merge); would = c[w] - would; fix = c[w + 1] - fix; err = c[w + 2] - err; what = FfuRead(out chest, out pocket, out kid); }
            finally { FfuUndo(); }
            // Placing: EA links the dead from the pocket, though the child can still miss him (then it is linked on one side only), and the dead
            // from the family inventory not at all. Merging: both are lost, the control is that both graves arrive once.
            bool ctl = kid && (merge || pocket > 0), bug = chest == 0 && (!merge || pocket == 0), good = chest == 2 && pocket == 2;
            string v = err > 0 || !ctl ? "NOBUG" : would > 0 && fix == 0 && bug ? "BROKEN" : fix > 0 && would == 0 && good ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; control " + (ctl ? "ok" : "failed") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
            return r;
        }

        static object FfuSave(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "check");
            if (op == "undo") { FfuUndo(); r["undone"] = true; return r; }
            if (op == "plant") { FfuUndo(); FfuBuild(false); }
            int chest, pocket;
            bool kid;
            string what = FfuRead(out chest, out pocket, out kid);
            r["line"] = "urnfamily save (" + op + "): " + what + "; verdict: " + (chest == 2 && pocket == 2 && kid ? "OK" : "BAD");
            return r;
        }

        static SimDescription FfuSim(string first, Household h)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult);
            if (d == null) throw new McpException("setup: the game made no Sim");
            d.FirstName = first;
            d.LastName = kFfuLast;
            if (h != null) h.Add(d);
            return d;
        }

        static Household FfuHome()
        {
            Household h = Household.Create();
            h.SetName(kFfuLast);
            return h;
        }

        static Urnstone FfuGrave(string first, SimDescription kid)
        {
            SimDescription d = FfuSim(first, null);
            d.Genealogy.AddChild(kid.Genealogy);
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            Urnstone u = Urnstone.CreateGrave(d, false, true);
            if (u == null) throw new McpException("setup: the game made no grave");
            return u;
        }

        static void FfuBuild(bool merge)
        {
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && l.IsResidentialLot && l.Household == null && !l.IsWorldLot && !l.IsApartmentLot && !l.IsHouseboatLot()) { lot = l; break; }
            if (lot == null) throw new McpException("setup: no empty home in this town");
            Household h = FfuHome();
            SimDescription kid = FfuSim("Kid", h);
            Sim body = kid.InstantiateOffScreen(lot);
            if (body == null || body.Inventory == null) throw new McpException("setup: the test Sim has no body");
            Urnstone chest = FfuGrave("Chest", kid), pocket = FfuGrave("Pocket", kid);
            if (h.SharedFamilyInventory == null || !h.SharedFamilyInventory.Inventory.TryToAddTemporary(chest) || !h.SharedFamilyInventory.Inventory.Contains(chest)) throw new McpException("setup: the grave does not go into the family inventory");
            if (!body.Inventory.TryToAddTemporary(pocket) || !body.Inventory.Contains(pocket)) throw new McpException("setup: the grave does not go into the pocket");
            try
            {
                string file = Bin.Singleton.ExportHousehold(h, false, false);
                if (file == null) throw new McpException("setup: the game exported nothing");
                sFfuFile = file;
                Type bin = typeof(ExportBinContents).Assembly.GetType("Sims3.Gameplay.BinCommon");
                FfuOpen read = (FfuOpen)Delegate.CreateDelegate(typeof(FfuOpen), null, bin.GetMethod("GetPackage", kFfuAll, null, new Type[] { typeof(string) }, null)); // bind-ok
                ExportBinContents b = read(ExportBin.GetPackageInfo(file));
                if (b == null) throw new McpException("setup: the exported household is not in the library");
                h.SetName(kFfuLast + "Old");  // the original stays in town, so EA gives the copy new ids
                PlaceResult res;
                if (merge)
                {
                    Household home = FfuHome();
                    home.SetName(kFfuLast + "Home");
                    SimDescription host = FfuSim("Host", home);
                    if (host.InstantiateOffScreen(lot) == null) throw new McpException("setup: the host has no body");
                    lot.MoveIn(home);
                    FfuMerge m = (FfuMerge)Delegate.CreateDelegate(typeof(FfuMerge), null, bin.GetMethod("MergeHouseholdFromExportBin", kFfuAll, null, new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(bool) }, null)); // bind-ok
                    res = m(b, lot, false);
                    if (res != PlaceResult.HouseholdPresent) throw new McpException("setup: the merge was refused: " + res);
                }
                else
                {
                    Sim active = null;
                    FfuPlace p = (FfuPlace)Delegate.CreateDelegate(typeof(FfuPlace), null, bin.GetMethod("PlaceFromExportBin", kFfuAll, null, new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(PlaceAction), typeof(bool), typeof(Sim).MakeByRefType() }, null)); // bind-ok
                    res = p(b, lot, PlaceAction.MoveIn, true, ref active);
                    if (res != PlaceResult.Success) throw new McpException("setup: the household was not placed: " + res);
                }
            }
            finally { FfuFileGone(); }
        }

        static void FfuFileGone()
        {
            if (sFfuFile == null) return;
            if (!ExportBin.DeleteExportBinPackage(sFfuFile)) throw new McpException("setup: the test household is still in the library, name " + kFfuLast);
            sFfuFile = null;
        }

        // The household that came back: the child called Kid who does not live in the original household.
        // chest, pocket: on how many sides child and dead know each other (2 = as it should be).
        static string FfuRead(out int chest, out int pocket, out bool kid)
        {
            chest = pocket = 0;
            kid = false;
            SimDescription k = null;
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d.LastName == kFfuLast && d.FirstName == "Kid" && h.Name != kFfuLast + "Old") k = d;
            if (k == null || k.CreatedSim == null) return "the test household did not come back";
            int nc, np;
            string c = FfuLinks(k, k.Household.SharedFamilyInventory.Inventory, "Chest", out chest, out nc), p = FfuLinks(k, k.CreatedSim.Inventory, "Pocket", out pocket, out np);
            kid = nc == 1 && np == 1;
            return "family inventory: " + c + "; pocket: " + p;
        }

        static string FfuLinks(SimDescription k, Inventory inv, string first, out int sides, out int n)
        {
            sides = 0; n = 0;
            bool up = false, down = false;
            string who = "";
            foreach (Urnstone u in inv.FindAll<Urnstone>(false))
            {
                SimDescription d = u.DeadSimsDescription;
                if (d == null || d.LastName != kFfuLast || d.FirstName != first) continue;
                n++;
                up = k.Genealogy.Parents.Contains(d.Genealogy);
                down = d.Genealogy.Children.Contains(k.Genealogy);
                if (up) continue;
                who = " (ids of the dead: new " + d.SimDescriptionId.ToString("X") + ", old " + d.OldSimDescriptionId.ToString("X") + "; the child, old id " + k.OldSimDescriptionId.ToString("X") + ", has as parents:";
                foreach (Genealogy g in k.Genealogy.Parents) who += " " + (g == null || g.IMiniSimDescription == null ? "nobody" : g.IMiniSimDescription.SimDescriptionId.ToString("X"));
                who += ")";
            }
            sides = n != 1 ? 0 : (up ? 1 : 0) + (down ? 1 : 0);
            return "graves " + n + ", child knows parent " + up + ", parent knows child " + down + who;
        }

        // By name, so that it also works after a load. The names are used by nobody else.
        static void FfuUndo()
        {
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                SimDescription d = u == null ? null : u.DeadSimsDescription;
                if (d == null || d.LastName != kFfuLast) continue;
                ulong id = d.SimDescriptionId;
                try { u.Destroy(); } catch (Exception) { }
                try { MiniSimDescription.RemoveMSD(id); } catch (Exception) { }
            }
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                if (h == null || h.Name == null || !h.Name.StartsWith(kFfuLast)) continue;
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    if (d.LastName != kFfuLast) continue;
                    ulong id = d.SimDescriptionId;
                    try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                    try { h.Remove(d); } catch (Exception) { }
                    try { d.Dispose(); } catch (Exception) { }
                    try { MiniSimDescription.RemoveMSD(id); } catch (Exception) { }
                }
                try { if (h.LotHome != null) h.LotHome.MoveOut(h); } catch (Exception) { }
                try { if (Household.sHouseholdList.Contains(h)) h.Destroy(); } catch (Exception) { }
            }
            FfuFileGone();
        }
    }
}
