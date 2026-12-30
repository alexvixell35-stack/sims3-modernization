using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Gameplay.Actors;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // RecordSkip player path (docs/handoff/recskip-player-path-gates-1224.md): before build / buy / blueprint mode or a bulldoze
    // the lot's skipped records page in; if they cannot, EA's method is not called and the player is told. All Sims' lots alike.
    // Inert while nothing is out (Stat 2 == 0), which is every game without a skip list.
    public static partial class Fixes
    {
        static bool sRsGates;   // every gate patched; no player list is written without them
        static bool sRsMoveInGate;   // the Lot.MoveIn hook (ApplyCloudedBorn, patched before this runs) pages in too
        const string kRsBlockText = "The lot is still loading its objects. Please try again in a moment.";
        const string kRsFailText = "This lot could not be loaded, so the action was not done.";

        static string sRsLast;   // the last gate answer, for the test op
        static readonly List<ulong> sRsOutLots = new List<ulong>();   // lots seen with records out, waiting for their value refresh
        static int sRsMoved = -1, sRsMovedEp = -1;
        // check for the mutants: --check "node tools/selftest/recskipensure/run.ts"
        // mutant: ["join count not advanced","sRsPgJoined = sRsPgSeen;\n","\n"]
        // mutant: ["frame total not taken","sRsPgSeen = RecSkipNative.Stat(3);",""]
        // mutant: ["gate yield does not join","Simulator.Sleep(0); sRsPgJoined = n;","Simulator.Sleep(0);"]
        // mutant: ["refresh ahead of the join","if (RecSkipNative.Stat(3) != sRsPgJoined) return;",""]
        // mutant: ["early return ignores unjoined"," && RecSkipNative.Stat(3) == sRsPgJoined) { RsRefreshGated",") { RsRefreshGated"]
        // mutant: ["gate core gets no join total",", delegate { return sRsPgJoined; });",");"]
        static int sRsPgSeen, sRsPgJoined;   // page-in totals: at the last CbStep's end; old enough that the objects have joined

        // once a tick from CbStep: what was paged in by the end of the last one has joined now. A count of ticks, not a signal from the lot
        static void RsFrame(long now)
        {
            if (!RsNative()) return;
            sRsPgJoined = sRsPgSeen;
            try { RsTick(now); }
            finally { sRsPgSeen = RecSkipNative.Stat(3); }
        }
        static bool sRsReported;  // ts3native has this session's gate state

        // viewer code 39: without it ts3native rejects every saved player list, so a session without the gates skips nothing
        static void RsReportGates()
        {
            if (sRsReported) return;
            try { sRsReported = ViewerSend(39, sRsGates ? Convert.ToUInt32(typeof(Fixes).Assembly.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 8), 16) | 1u : 0u); }
            catch (Exception) { }
            if (sRsReported) DiagLine("recskip: gates reported=" + (sRsGates ? "1" : "0"));
        }

        static void ApplyRecSkipPlayer()
        {
            Type editTown = typeof(GameStates).Assembly.GetType("Sims3.Gameplay.EditTownModel");   // internal
            Type binCommon = typeof(GameStates).Assembly.GetType("Sims3.Gameplay.BinCommon");   // internal
            bool ok = sRsMoveInGate;
            ok &= Patch(typeof(GameStates), "TransitionToBuildMode", new Type[0], typeof(RsGateHooks), "BuildHook", "BuildOrig");
            ok &= Patch(typeof(GameStates), "TransitionToBuildMode", new Type[] { typeof(Lot), typeof(EventArgs) }, typeof(RsGateHooks), "BuildLotHook", "BuildLotOrig");
            ok &= Patch(typeof(GameStates), "TransitionToBuyMode", new Type[0], typeof(RsGateHooks), "BuyHook", "BuyOrig");
            ok &= Patch(typeof(GameStates), "TransitionToBuyMode", new Type[] { typeof(Lot), typeof(EventArgs) }, typeof(RsGateHooks), "BuyLotHook", "BuyLotOrig");
            ok &= Patch(typeof(GameStates), "TransitionToBlueprintMode", new Type[] { typeof(Lot), typeof(bool) }, typeof(RsGateHooks), "BlueprintHook", "BlueprintOrig");
            ok &= Patch(editTown, "BeginPlaceLotContents", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(int).MakeByRefType() }, typeof(RsGateHooks), "PlaceHook", "PlaceOrig");
            ok &= Patch(typeof(PlayFlowModel), "BeginPlaceLotContents", new Type[] { typeof(IExportBinContents), typeof(ulong), typeof(int).MakeByRefType() }, typeof(RsGateHooks), "NewPlaceHook", "NewPlaceOrig");
            ok &= Patch(editTown, "BeginMoveRotateLotContents", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(int).MakeByRefType() }, typeof(RsGateHooks), "MoveRotateHook", "MoveRotateOrig");
            // save to library, export, move pickup: one native entry, every caller treats 0 as failed
            ok &= Patch(typeof(DownloadContent), "StoreLotContents", new Type[] { typeof(IExportableContent), typeof(ulong) }, typeof(RsGateHooks), "StoreHook", "StoreOrig");
            ok &= Patch(editTown, "PlaceFromGameBin", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(PlaceAction) }, typeof(RsGateHooks), "GameBinHook", "GameBinOrig");
            ok &= Patch(editTown, "PlaceFromExportBin", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(PlaceAction), typeof(bool) }, typeof(RsGateHooks), "ExportBinHook", "ExportBinOrig");
            // new game places a household past the model (PlayFlowModel)
            ok &= Patch(binCommon, "PlaceFromExportBin", new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(PlaceAction), typeof(bool), typeof(Sim).MakeByRefType() }, typeof(RsGateHooks), "BinPlaceHook", "BinPlaceOrig");
            // change lot type: gated at the UI task, EA reads a false from the model as "has invalid objects" and offers to delete them
            ok &= Patch(typeof(EditTownController), "ChangeLotTypeTask", new Type[] { typeof(object) }, typeof(RsGateHooks), "LotTypeHook", "LotTypeOrig");
            // forced EP venue placement ignores a failed Begin and places on a stale lot: gated before the task starts
            ok &= Patch(typeof(EditTownPlaceTool), "AutoPlaceLotTask", new Type[] { typeof(object) }, typeof(RsGateHooks), "VenueHook", "VenueOrig");
            ok &= Patch(typeof(Lot), "Bulldoze", new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(RsGateHooks), "BulldozeHook", "BulldozeOrig");
            // bulldoze callers that sell, evict, kick Sims or move objects before Lot.Bulldoze (the inner gate stays)
            ok &= Patch(editTown, "BulldozeLot", new Type[] { typeof(ulong) }, typeof(RsGateHooks), "EtBulldozeHook", "EtBulldozeOrig");
            ok &= Patch(typeof(GameStates).Assembly.GetType("Sims3.Gameplay.Core.BulldozeThisLot"), "Run", new Type[0], typeof(RsGateHooks), "ThisLotHook", "ThisLotOrig");
            // Edit Town "evict and bulldoze": EA evicts before it reaches BulldozeLot, so the gate is ahead of the whole task
            ok &= Patch(typeof(EditTownController), "EvictAndBulldozeTask", new Type[] { typeof(object) }, typeof(RsGateHooks), "EvictBulldozeHook", "EvictBulldozeOrig");
            // the price is read from the lot: gated before the payment
            ok &= Patch(typeof(RealEstateManager), "PurchaseVenue", new Type[] { typeof(Lot), typeof(bool) }, typeof(RsGateHooks), "VenueBuyHook", "VenueBuyOrig");
            // resort: a change of lot type deletes objects, then money is paid. The lots it can change page in before the picker;
            // one that cannot is refused at ChangeLotType and at PurchaseVenue
            ok &= Patch(typeof(RealEstateManager), "BecomeResortOwner", new Type[] { typeof(Sim) }, typeof(RsGateHooks), "ResortOwnerHook", "ResortOwnerOrig");
            ok &= Patch(editTown, "ChangeLotType", new Type[] { typeof(Lot), typeof(LotType), typeof(CommercialLotSubType), typeof(ResidentialLotSubType) }, typeof(RsGateHooks), "ResortTypeHook", "ResortTypeOrig");
            ok &= Patch(typeof(RealEstateManager), "ConvertToResort", new Type[] { typeof(Lot) }, typeof(RsGateHooks), "ResortConvertHook", "ResortConvertOrig");
            sRsGates = ok;
            if (!ok) DiagLine("recskip: gates NOT all patched: no player list is written or used");
            RsReportGates();   // now, ahead of the first lot load; RsTick retries
        }

        static int RsOutOf(ulong lot) { return RecSkipNative.Pick(18, Lo(lot), Hi(lot), 0, 0); }

        // a lot that became complete gets its cached values again (cost, venue flags, shells), as the born path does after page-in
        static void RsRefreshPaged()
        {
            try
            {
                if (RecSkipEnsureCore.Waiting(DateTime.UtcNow.Ticks / 10000)) return;   // the waiting gate's objects have not joined; it refreshes after
                if (sRsMovedEp != sCbEpoch) { sRsMovedEp = sCbEpoch; sRsMoved = -1; sRsOutLots.Clear(); }
                if (RecSkipNative.Stat(3) != sRsPgJoined) return;   // the last page-in's objects have not joined
                int moved = RecSkipNative.Stat(1) + RecSkipNative.Stat(3);   // skipped + paged in, both only grow
                if (moved == sRsMoved) return;
                sRsMoved = moved;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null) continue;
                    ulong id = l.LotId;
                    int n = RsOutOf(id);
                    if (n > 0) { if (!sRsOutLots.Contains(id)) sRsOutLots.Add(id); }
                    else if (n == 0 && sRsOutLots.Remove(id)) RsRefreshLot(l);
                }
            }
            catch (Exception x) { ShortcutLog("recskip: value refresh threw " + x.GetType().Name); }
        }

        static void RsRefreshLot(Lot l) { l.UpdateCachedValues(true); l.MakeLotMetricsDirty(); l.RefreshObjectCaches(); }

        // an allowed gate refreshes its own lot, past both of RsRefreshPaged's early returns (RecSkipEnsureCore.Gated)
        static void RsRefreshGated(ulong lot, int outBefore)
        {
            try
            {
                List<ulong> ids = RecSkipEnsureCore.Gated(lot, outBefore, sRsOutLots, RsOutOf);
                if (ids.Count == 0) return;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && ids.Contains(l.LotId)) RsRefreshLot(l);
            }
            catch (Exception x) { ShortcutLog("recskip: gate refresh threw " + x.GetType().Name); }
        }

        // the lot EA's build / buy / blueprint state takes when the caller names none; null = every lot pages in
        static Lot RsModeLot()
        {
            try { return LotManager.GetBuildBuyLot(PlumbBob.SelectedActor); }
            catch (Exception) { return null; }
        }

        // lot null = EA picks the lot: every lot pages in
        static bool RsGate(Lot lot, string what)
        {
            ulong id = 0;
            try { if (lot != null) id = lot.LotId; }
            catch (Exception) { }
            return RsGateId(id, what, false);
        }

        // quiet = no message, for a path that runs whatever the answer is (move-in)
        // targets (with id 0) = only these lots page in; one that cannot goes into unloaded and does not refuse the action
        // Sleeps on the caller's savable stack (move-in excepted). RULE (docs/1016 19.2): no closure, delegate, exception local or
        // other unsavable value in this method or in a hook that calls it; all of that lives in RsBegin / RsEnd and the core's table.
        static bool RsGateId(ulong id, string what, bool quiet, List<ulong> targets = null, List<ulong> unloaded = null)
        {
            if (RsNothingOut(id)) return true;
            int before = RsCount(id);
            long token = RsBegin(id, targets, unloaded, true);
            bool allow = false;
            try
            {
                while (RecSkipEnsureCore.Pending(token, id)) { int n = RecSkipNative.Stat(3); Simulator.Sleep(0); RsSlept(token, id, n); }
            }
            finally { allow = RsEnd(token, id, what, quiet, before); }
            return allow;
        }

        static bool RsNothingOut(ulong id)
        {
            try
            {
                if (!RsNative()) return true;
                if (RecSkipEnsureCore.Passed(id, sCbEpoch, RsOutOf)) { RsRefreshGated(id, 0); return true; }   // cleared before the eviction / resort purchase
                RsRefreshPaged();   // lots completed since the last look, ahead of the nothing-out answer
                if (RecSkipNative.Stat(2) == 0 && RecSkipNative.Stat(3) == sRsPgJoined) { RsRefreshGated(id, 0); return true; }
                return false;
            }
            catch (Exception) { return true; }   // no native: nothing was skipped
        }

        static int RsCount(ulong id)
        {
            try { return id != 0 ? RsOutOf(id) : RecSkipNative.Stat(2); }
            catch (Exception) { return 0; }
        }

        // 0 = could not even start
        static long RsBegin(ulong id, List<ulong> targets, List<ulong> unloaded, bool mayWait)
        {
            try
            {
                int epoch = sCbEpoch;
                RecSkipEnsureCore.LotFn page = delegate(ulong l) { return RecSkipNative.Pick(17, Lo(l), Hi(l), 0, 0); };
                return RecSkipEnsureCore.Begin(
                    delegate { return targets == null ? page(id) : RecSkipEnsureCore.Several(targets, page, unloaded); },
                    delegate { return RecSkipNative.Stat(3); },
                    delegate { return mayWait && CanYield(); },
                    delegate { return DateTime.UtcNow.Ticks / 10000; },
                    delegate { return sCbEpoch != epoch; },
                    id, delegate { return RsOutOf(id); }, delegate { return sRsPgJoined; });
            }
            catch (Exception x) { ShortcutLog("recskip: gate threw " + x.GetType().Name); return 0; }
        }

        static void RsSlept(long token, ulong id, int paged)
        {
            if (!RecSkipEnsureCore.Has(token, id)) return;   // a load: the number on the stack is from another run
            sRsPgJoined = paged;
            RecSkipEnsureCore.Slept(token, id);
        }

        static bool RsEnd(long token, ulong id, string what, bool quiet, int before)
        {
            bool allow = false, failed = true;
            try
            {
                allow = RecSkipEnsureCore.End(token, id);
                if (token != 0) failed = RecSkipEnsureCore.Failed;
                if (allow) { RsRefreshGated(id, before); RsRefreshPaged(); }   // the paged objects have joined
            }
            catch (Exception x) { failed = true; ShortcutLog("recskip: gate threw " + x.GetType().Name); }
            string s = "recskip: gate " + what + " lot=0x" + id.ToString("X16") + " out=" + before + (allow ? " allow" : " block");
            sRsLast = allow ? "allow" : "block";
            ShortcutLog(s);
            DiagLine(s);
            if (!allow && !quiet) RsTell(failed ? kRsFailText : kRsBlockText);
            return allow;
        }

        // listed lots get their cached values again once complete and joined (RsRefreshPaged)
        static void RsListOut(ulong id)
        {
            if (sRsMovedEp != sCbEpoch) { sRsMovedEp = sCbEpoch; sRsMoved = -1; sRsOutLots.Clear(); }
            if (!sRsOutLots.Contains(id)) sRsOutLots.Add(id);
        }

        // the lots a resort purchase can change: not this household's, and community lots, lots nobody lives in and the free resort
        // all = every lot it can change, targets = those of them with records out
        static void RsResortTargets(RealEstateManager rem, List<ulong> targets, List<ulong> all)
        {
            if (!RsNative()) return;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || !RecSkipEnsureCore.Target(rem.FindProperty(l) != null, l.IsCommunityLot, l.Household != null, l.LotId == ResortManager.kFreeLotId)) continue;
                ulong id = l.LotId;
                all.Add(id);
                if (RsOutOf(id) == 0) continue;
                targets.Add(id);
                if (!sRsOutLots.Contains(id)) sRsOutLots.Add(id);   // the gate refreshes it once it is complete
            }
        }

        static bool sRsFreeRefused;   // the free offer was accepted and the purchase of that lot refused
        static void RsRefusedPurchase(Lot lot) { if (lot != null && lot.LotId == ResortManager.kFreeLotId) sRsFreeRefused = true; }

        static FieldInfo RsFreePrompted() { return typeof(RealEstateManager).GetField("mHasBeenPromptedAboutFreeResort", BindingFlags.Instance | BindingFlags.NonPublic); }

        static void RsTell(string text)
        {
            try { StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kSystemMessage)); } catch (Exception) { }
        }

        // a hook could not even read which lot it is about: the action is refused
        static void RsHookThrew(string what, Exception x)
        {
            ShortcutLog("recskip: " + what + " hook threw " + x.GetType().Name);
            DiagLine("recskip: " + what + " hook threw " + x.GetType().Name + " block");
            sRsLast = "block";
            RsTell(kRsFailText);
        }

        // the blocked venue task: undo what AutoPlace() did and ask again, the wizard step stays
        static void RsVenueBlocked(object tool)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            try   // the UI first, on its own: a failure below must not leave it hidden
            {
                typeof(EditTownController).GetMethod("ShowUI", f, null, new Type[] { typeof(bool) }, null).Invoke(EditTownController.Instance, new object[] { true });
                UIManager.DarkenBackground(false);
                Responder.Instance.EnableQuit();
            }
            catch (Exception x) { ShortcutLog("recskip: venue UI restore threw " + x.GetType().Name); }
            try
            {
                typeof(EditTownPlaceTool).GetField("mPlacing", f).SetValue(tool, false);
                typeof(EditTownPlaceTool).GetMethod("GetWizardLotToPlace", f, null, new Type[0], null).Invoke(tool, null);
            }
            catch (Exception x) { ShortcutLog("recskip: venue restore threw " + x.GetType().Name); }
        }

        // move-in: page in, never block (the household would be stranded) and never sleep (MoveInHook's stack would be saved).
        // Records still out stay listed: the 1/s drain pages them in, and a save that still lacks them is refused once, then
        // written after a safety copy (RsSaveCheck)
        static void RsMoveIn(Lot lot)
        {
            ulong id = 0;
            try { if (lot != null) id = lot.LotId; }
            catch (Exception) { }
            if (RsNothingOut(id)) return;
            int before = RsCount(id);
            if (id != 0 && before > 0) RsListOut(id);
            RsEnd(RsBegin(id, null, null, false), id, "move-in", true, before);
        }

        public class RsGateHooks
        {
            public void EtBulldozeHook(ulong lotId) { if (RsGateId(lotId, "bulldoze", false)) EtBulldozeOrig(lotId); }
            public void EtBulldozeOrig(ulong lotId) { }
            public void EvictBulldozeHook(object o)
            {
                UIBinInfo info = o as UIBinInfo;
                if (info == null) { EvictBulldozeOrig(o); return; }   // EA does nothing with it
                ulong id = info.LotId;
                if (!RsGateId(id, "bulldoze", false)) return;   // as EA's own cancel: nothing opened, nobody evicted
                RecSkipEnsureCore.Pass(id, sCbEpoch);
                try { EvictBulldozeOrig(o); }
                finally { RecSkipEnsureCore.Unpass(id); }
            }
            public void EvictBulldozeOrig(object o) { }
            public bool ThisLotHook()   // `this` is EA's internal BulldozeThisLot
            {
                Lot lot;
                try { lot = typeof(GameStates).Assembly.GetType("Sims3.Gameplay.Core.BulldozeThisLot").GetField("mLot", BindingFlags.Instance | BindingFlags.NonPublic).GetValue((object)this) as Lot; }
                catch (Exception x) { RsHookThrew("bulldoze", x); return false; }
                return (lot == null || RsGate(lot, "bulldoze")) && ThisLotOrig();
            }
            public bool ThisLotOrig() { return false; }
            public IPropertyData VenueBuyHook(Lot lot, bool forFree)
            {
                if (forFree) { RsGateId(lot != null ? lot.LotId : 0, "purchase-free", true); return VenueBuyOrig(lot, forFree); }   // never blocks
                if (lot != null && RecSkipEnsureCore.Blocked(lot.LotId, sCbEpoch))
                {
                    DiagLine("recskip: purchase lot=0x" + lot.LotId.ToString("X16") + " not loaded, block");
                    RsTell(kRsFailText);
                    RsRefusedPurchase(lot);
                    return null;
                }
                if (RsGate(lot, "purchase")) return VenueBuyOrig(lot, forFree);
                RsRefusedPurchase(lot);
                return null;
            }
            public IPropertyData VenueBuyOrig(Lot lot, bool forFree) { return null; }
            public static void ResortOwnerHook(Sim sim)
            {
                List<ulong> targets = new List<ulong>(), unloaded = new List<ulong>(), all = new List<ulong>(), passed = new List<ulong>();
                RealEstateManager rem;
                bool prompted = true;
                try
                {
                    rem = sim.Household.RealEstateManager;
                    if (rem != null)
                    {
                        prompted = (bool)RsFreePrompted().GetValue(rem);
                        RsResortTargets(rem, targets, all);
                    }
                }
                catch (Exception x) { RsHookThrew("resort", x); return; }
                if (!RsGateId(0, "resort", false, targets, unloaded)) return;
                RecSkipEnsureCore.Block(unloaded, sCbEpoch);
                sRsFreeRefused = false;
                try
                {
                    // complete and joined right after the gate: EA converts, then buys, and the purchase gate must not refuse between
                    for (int i = 0; i < all.Count; i++) if (!unloaded.Contains(all[i]) && RsOutOf(all[i]) == 0) { RecSkipEnsureCore.Pass(all[i], sCbEpoch); passed.Add(all[i]); }   // no enumerator: the frame may be saved
                    ResortOwnerOrig(sim);
                }
                finally
                {
                    for (int i = 0; i < passed.Count; i++) RecSkipEnsureCore.Unpass(passed[i]);
                    RecSkipEnsureCore.Unblock(unloaded);
                    // EA marks the free offer as made before it buys: give it back when that lot could not have been bought
                    if (!prompted && sRsFreeRefused) RsFreePrompted().SetValue(rem, false);
                }
            }
            public static void ResortOwnerOrig(Sim sim) { }
            // false is EA's own "not changed"; BecomeResortOwner ignores it, so VenueBuyHook refuses the purchase that follows
            public static bool ResortTypeHook(Lot lot, LotType t, CommercialLotSubType c, ResidentialLotSubType r)
            {
                return (lot == null || !RecSkipEnsureCore.Blocked(lot.LotId, sCbEpoch)) && ResortTypeOrig(lot, t, c, r);
            }
            public static bool ResortTypeOrig(Lot lot, LotType t, CommercialLotSubType c, ResidentialLotSubType r) { return false; }
            public void ResortConvertHook(Lot lot) { if ((lot == null || !RecSkipEnsureCore.Blocked(lot.LotId, sCbEpoch)) && RsGate(lot, "resort")) ResortConvertOrig(lot); }
            public void ResortConvertOrig(Lot lot) { }
            public void LotTypeHook(object o)
            {
                UIBinInfo info = o as UIBinInfo;
                if (info == null || info.LotId == ulong.MaxValue || RsGateId(info.LotId, "lot-type", false)) LotTypeOrig(o);
            }
            public void LotTypeOrig(object o) { }
            public void VenueHook(object o)
            {
                ulong id;
                try { id = ((EditTownPlaceTool.ForcedPlaceLotInfo)o).TargetLot.LotId; }
                catch (Exception x) { RsHookThrew("venue", x); RsVenueBlocked(this); return; }
                if (RsGateId(id, "venue", false)) VenueOrig(o);
                else RsVenueBlocked(this);
            }
            public void VenueOrig(object o) { }
            public static ulong StoreHook(IExportableContent c, ulong lotId) { return RsGateId(lotId, "store", false) ? StoreOrig(c, lotId) : 0; }
            public static ulong StoreOrig(IExportableContent c, ulong lotId) { return 0; }
            public PlaceResult GameBinHook(UIBinInfo info, ulong lotId, PlaceAction a) { return RsGateId(lotId, "household", false) ? GameBinOrig(info, lotId, a) : PlaceResult.ContentFailure; }
            public PlaceResult GameBinOrig(UIBinInfo info, ulong lotId, PlaceAction a) { return PlaceResult.ContentFailure; }
            public PlaceResult ExportBinHook(UIBinInfo info, ulong lotId, PlaceAction a, bool confirm) { return RsGateId(lotId, "household", false) ? ExportBinOrig(info, lotId, a, confirm) : PlaceResult.ContentFailure; }
            public PlaceResult ExportBinOrig(UIBinInfo info, ulong lotId, PlaceAction a, bool confirm) { return PlaceResult.ContentFailure; }
            public static PlaceResult BinPlaceHook(ExportBinContents c, Lot lot, PlaceAction a, bool furnished, ref Sim active) { return RsGate(lot, "household") ? BinPlaceOrig(c, lot, a, furnished, ref active) : PlaceResult.ContentFailure; }
            public static PlaceResult BinPlaceOrig(ExportBinContents c, Lot lot, PlaceAction a, bool furnished, ref Sim active) { return PlaceResult.ContentFailure; }
            // false = EA's own "could not start" answer: nothing is imported, kicked or changed yet
            public bool PlaceHook(UIBinInfo info, ulong lotId, out int rot) { rot = 0; return RsGateId(lotId, "place", false) && PlaceOrig(info, lotId, out rot); }
            public bool PlaceOrig(UIBinInfo info, ulong lotId, out int rot) { rot = 0; return false; }
            public bool NewPlaceHook(IExportBinContents c, ulong lotId, out int rot) { rot = 0; return RsGateId(lotId, "place", false) && NewPlaceOrig(c, lotId, out rot); }
            public bool NewPlaceOrig(IExportBinContents c, ulong lotId, out int rot) { rot = 0; return false; }
            public bool MoveRotateHook(UIBinInfo info, ulong lotId, out int rot)   // source and target page in before EA kicks the Sims
            {
                rot = 0;
                return (info == null || RsGateId(info.LotId, "move", false)) && RsGateId(lotId, "move", false) && MoveRotateOrig(info, lotId, out rot);
            }
            public bool MoveRotateOrig(UIBinInfo info, ulong lotId, out int rot) { rot = 0; return false; }
            public static void BuildHook() { if (RsGate(RsModeLot(), "build")) BuildOrig(); }
            public static void BuildOrig() { }
            public static void BuildLotHook(Lot lot, EventArgs a) { if (RsGate(lot, "build")) BuildLotOrig(lot, a); }
            public static void BuildLotOrig(Lot lot, EventArgs a) { }
            public static void BuyHook() { if (RsGate(RsModeLot(), "buy")) BuyOrig(); }
            public static void BuyOrig() { }
            public static void BuyLotHook(Lot lot, EventArgs a) { if (RsGate(lot, "buy")) BuyLotOrig(lot, a); }
            public static void BuyLotOrig(Lot lot, EventArgs a) { }
            public static void BlueprintHook(Lot lot, bool buy) { if (RsGate(lot, "blueprint")) BlueprintOrig(lot, buy); }
            public static void BlueprintOrig(Lot lot, bool buy) { }
            public void BulldozeHook(bool destroy, bool restart, bool spawners, bool ensure)   // `this` is the Lot
            {
                if (RsGate((Lot)(object)this, "bulldoze")) BulldozeOrig(destroy, restart, spawners, ensure);
            }
            public void BulldozeOrig(bool destroy, bool restart, bool spawners, bool ensure) { }   // receives Lot.Bulldoze's original body
        }

        // test only (queue arm): the gate on the first listed community lot with records out, through EA's patched entry
        static string RsGateTest(bool bulldoze)
        {
            string op = bulldoze ? "gatebulldoze" : "gatebuy";
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RsLotOk(l) || RsHasPlayerSim(l)) continue;
                int before = RsOutOf(l.LotId);
                if (before <= 0) continue;
                sRsLast = "none";
                if (bulldoze) l.Bulldoze(true, true, false, true); else GameStates.TransitionToBuyMode(l, null);
                string r = "recskip: " + op + " lot=0x" + l.LotId.ToString("X16") + " outbefore=" + before + " outafter=" + RsOutOf(l.LotId) + " gate=" + sRsLast;
                DiagLine(r);
                return r;
            }
            DiagLine("recskip: " + op + " none");
            return "recskip: " + op + " none";
        }
    }
}
