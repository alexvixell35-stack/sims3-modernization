using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Household-move fixes (docs/2042). Seven EA defects in GameplayMovingModel, MovingSituation and RealEstateManager, each
    // behind a base switch (never a household, selected or unknown-scope Sim, nor the active household's move) and an `...hh`
    // switch that widens it (automovelotpickhh since docs/2048). simler90's core has the same
    // code in every place [verified, decompiled]. Rules: MoveFixCore.cs, tools/selftest/movefix. Nothing saved.
    // Counters (block 23080-23119): per fix a would slot (the bug case seen while the runtime switch is off: EA's behaviour
    // kept; the detection is read-only and runs the same way on and off) and a fixed slot: [23080/23081] marrymovehomevalue,
    // [23082/23083] marrymoveinventory, [23084/23085] boardingmovein, [23086/23087] automovelotpick, [23088/23089]
    // privatelotcarpool, [23090/23091] automoveinventory, [23092/23093] kickoutofflot, [23094/23095] movebiokeep; [23096]
    // automoveinventory hand-overs given back (no lot found), [23097] errors of all eight. MoveFixCheck "status" /
    // "result [<switch>]" read them.
    //
    // 1. marrymovehomevalue: the player's whole household moves into the NPC spouse's home; EA credits the vacated home's
    //    value for an apartment only, and charges the furniture's worth when it is packed. The hook in FamilyFix's
    //    GetHouseholdFunds (FfmFundsHook) adds the home lot's Cost there (not EA's GetTargetLotCost: the marriage model leaves mHouseboatSize at 0 = Small, so that gives a houseboat price). Not clamped: EA's clamp caps what an NPC
    //    family gives; this is the player's own home, and EA's own household funds in the same branch are not clamped.
    // 2. marrymoveinventory: DoMarriageMove and the merges of Apply empty a household and call HandleLastSimsDeath, which
    //    disposes its family and fridge inventory. Before that EA's BinCommon.MoveInventoryInto(emptied, other) runs, as
    //    Edit Town's GameEntryMovingModel.Apply does (:684-691).
    // 3. boardingmovein: Apply pulls every boarding-school pupil of the target list out of school, the receiving
    //    household's own pupils included; DoMarriageMove instantiates them. A pupil that stays in its household is skipped.
    // 4. automovelotpick: the automatic move picks a random free residential lot without EA's NPC move-in exclusions
    //    (private / player-ownable, apartment, dormitory). The pick runs with them; with no lot left it ends as EA's does
    //    when it finds none.
    // 5. privatelotcarpool: RealEstateManager.MoveHomeLot (Move To This Lot, vacation-home moves) reschedules the carpool of
    //    the situation's leader only, and of nobody when no one is on the old lot. After EA's method every Sim of the
    //    household gets EA's per-Sim reschedule (GameplayMovingModel.UpdateAttributesForNewSims :505-509).
    // 6. automoveinventory: an automatic move hands each moving Sim's inventory to a staying Sim as the bin move does;
    //    MoveInventoryItemsToSim destroys phones, beepers and the other INotTransferableOnDeath items on the way.
    // 7. kickoutofflot (default OFF): with no moving Sim on the home lot Apply starts no situation, so the new household
    //    is never moved in or faded out. After Apply EA's MoveActiveSimsToNPCLot runs with every Sim of the new household.
    // 8. movebiokeep: the sell-home branch writes the target description, null unless typed in the dialog, into the moving
    //    household. An empty one is replaced with the household's own description before Apply. The name is left alone.
    public static partial class Fixes
    {
        static readonly FieldInfo sMvfPre = typeof(GameplayMovingModel).GetField("mPreselectedHousehold", kInstAll);
        static MvfCtx sMvfCtx;
        const int kMvfHomeWould = 23080, kMvfHome = 23081, kMvfInvWould = 23082, kMvfInv = 23083, kMvfBoardWould = 23084, kMvfBoard = 23085,
            kMvfLotWould = 23086, kMvfLot = 23087, kMvfCarpoolWould = 23088, kMvfCarpool = 23089, kMvfKeepInvWould = 23090, kMvfKeepInv = 23091,
            kMvfKickWould = 23092, kMvfKick = 23093, kMvfBioWould = 23094, kMvfBio = 23095, kMvfKeepBack = 23096, kMvfErrors = 23097;
        static int sMvfErrors;  // errors of the released v0.3.6 bodies kept as *_v036 below (never run by live code)

        // What one GameplayMovingModel.Apply needs; read before EA's body runs (Apply clears the lists and households at its end).
        class MvfCtx
        {
            public Household Src, Pre, Recv;
            public Dictionary<ISimDescription, bool> SrcList, TgtList;
            public bool AutoMove, HasTargetLot, KickOut, NpcLot;
            public List<SimDescription> Movers;
            public List<KeyValuePair<Sim, Sim>> Kept;  // automoveinventory: hand-overs skipped, given back if no lot is found
            public bool GiveBack;
        }

        static string MvfMissing()
        {
            return (sMvfPre == null ? " GameplayMovingModel.mPreselectedHousehold" : "") + FfmMissing();
        }

        static void ApplyMoveFix()
        {
            string missing = MvfMissing();
            if (missing.Length == 0) Patch(typeof(GameplayMovingModel), "Apply", Type.EmptyTypes, typeof(MvfModelHook), "ApplyHook", "MvfApplyOrig");
            else AppliedLog().Add("marrymoveinventory, boardingmovein, automoveinventory, kickoutofflot, movebiokeep: not found:" + missing);
            Patch(typeof(GameplayMovingModel), "TryInstantiateSim", new Type[] { typeof(SimDescription) }, typeof(MvfModelHook), "InstHook", "InstOrig");
            Patch(typeof(Household), "HandleLastSimsDeath", Type.EmptyTypes, typeof(MvfObjHook), "LastHook", "LastOrig");
            Patch(typeof(Sim), "MoveInventoryItemsToSim", new Type[] { typeof(Sim) }, typeof(MvfObjHook), "GiveHook", "GiveOrig");
            Patch(typeof(RealEstateManager), "MoveHomeLot", new Type[] { typeof(Sim), typeof(Lot), typeof(Lot), typeof(bool) }, typeof(MvfObjHook), "HomeHook", "HomeOrig");
            Patch(typeof(BoardingSchool), "Remove", new Type[] { typeof(Sim), typeof(SimDescription), typeof(BoardingSchool.RemovalReasons), typeof(bool) }, typeof(MvfStaticHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(MovingSituation), "MoveActiveSimsToNPCLot", new Type[] { typeof(Lot), typeof(List<Sim>), typeof(List<Sim>), typeof(bool) }, typeof(MvfStaticHook), "LotHook", "LotOrig");
        }

        // ---- 1. marrymovehomevalue (called from FfmFundsHook, FamilyFix.cs) ------------------------------------------
        static bool MvfHomeValueOn(object m, Household src, Dictionary<ISimDescription, bool> srcList, Dictionary<ISimDescription, bool> tgtList, Lot tgtLot)
        {
            if (src == null || srcList == null || tgtList == null || tgtLot == null) return false;  // read-only detection runs with the switch off too
            bool marriage = FamilyFixCore.MarryTargetReal((bool)sFfmMarriage.GetValue(m), (bool)sFfmForeign.GetValue(m), src == Household.NpcHousehold)
                && !GameUtils.IsAnyTravelBasedWorld();  // the moves DoMarriageMove applies
            if (!MoveFixCore.HomeValueCredit(marriage, srcList.Count, tgtList.Count, true, tgtLot.IsApartmentLot)) return false;
            if (!ShortcutOn("marrymovehomevalue")) { PatchCounters()[kMvfHomeWould]++; return false; }  // runtime switch off: EA's funds kept
            // the player's household is the target of every marriage and here it moves out of its own home: the hh switch acts
            return FamilyFixCore.Applies(true, ShortcutOn("marrymovehomevaluehh"), true);
        }

        // The dialog shows the returned value and DoMarriageMove applies mNewSourceFunds (:717): both get the credited sum.
        static int MvfHomeValueSet(object m, int r)
        {
            sFfmNewSource.SetValue(m, r);
            PatchCounters()[kMvfHome]++;
            return r;
        }

        // ---- Apply context ---------------------------------------------------------------------------------------------
        static MvfCtx MvfBegin(object m, Household src, Dictionary<ISimDescription, bool> srcList, Dictionary<ISimDescription, bool> tgtList, Lot tgtLot,
            bool autoMove, bool sourceSideActive, bool sellHomeBranch)
        {
            MvfCtx c = new MvfCtx();
            c.Src = src;
            c.Pre = (Household)sMvfPre.GetValue(m);
            c.Recv = tgtLot != null && tgtLot.Household != null ? tgtLot.Household : c.Pre;  // Apply's `household` (:1021-1041)
            c.SrcList = srcList; c.TgtList = tgtList;
            c.AutoMove = autoMove; c.HasTargetLot = tgtLot != null;
            bool marriage = (bool)sFfmMarriage.GetValue(m) && !(bool)sFfmForeign.GetValue(m) && !GameUtils.IsAnyTravelBasedWorld();
            c.KickOut = MoveFixCore.KickOutBranch(sellHomeBranch, marriage, src != null && src == Household.ActiveHousehold, c.Pre != null, sourceSideActive,
                tgtList == null ? 0 : tgtList.Count, c.HasTargetLot);
            if (c.KickOut && ShortcutOn("kickoutofflot"))
            {
                c.Movers = new List<SimDescription>();
                foreach (ISimDescription d in tgtList.Keys) { SimDescription sd = d as SimDescription; if (sd != null) c.Movers.Add(sd); }
            }
            return c;
        }

        // ---- 2. marrymoveinventory -------------------------------------------------------------------------------------
        static void MvfInventory(Household emptied)
        {
            MvfCtx c = sMvfCtx;
            if (c == null || emptied == null) return;  // read-only detection runs with the switch off too
            Household other = MoveFixCore.OtherHousehold(emptied, c.Src, c.Pre, c.Recv);
            if (other == null || emptied.IsSpecialHousehold || other.IsSpecialHousehold) return;
            if (emptied.SharedFamilyInventory == null || emptied.SharedFamilyInventory.Inventory == null || emptied.SharedFridgeInventory == null
                || emptied.SharedFridgeInventory.Inventory == null || other.SharedFamilyInventory == null || other.SharedFamilyInventory.Inventory == null
                || other.SharedFridgeInventory == null || other.SharedFridgeInventory.Inventory == null) return;
            if (!ShortcutOn("marrymoveinventory")) { PatchCounters()[kMvfInvWould]++; return; }  // runtime switch off: EA disposes the inventories
            Household act = Household.ActiveHousehold;
            if (!FamilyFixCore.Applies(true, ShortcutOn("marrymoveinventoryhh"), act == null || emptied == act || other == act)) return;
            // EA's BinCommon.MoveInventoryInto(emptied, other) (:1257-1261), its two lines: the class is internal
            emptied.SharedFamilyInventory.Inventory.MoveObjectsTo(other.SharedFamilyInventory.Inventory);
            emptied.SharedFridgeInventory.Inventory.MoveObjectsTo(other.SharedFridgeInventory.Inventory);
            PatchCounters()[kMvfInv]++;
        }

        // ---- 3. boardingmovein -----------------------------------------------------------------------------------------
        static bool MvfPupilStays(SimDescription sd)
        {
            MvfCtx c = sMvfCtx;
            if (c == null || sd == null || !sd.IsEnrolledInBoardingSchool()) return false;  // read-only detection runs with the switch off too
            Household h = sd.Household;
            if (!MoveFixCore.PupilStays(c.SrcList != null && c.SrcList.ContainsKey(sd), c.TgtList != null && c.TgtList.ContainsKey(sd),
                h != null && h == c.Src, h != null && h == c.Recv)) return false;
            if (!ShortcutOn("boardingmovein")) { PatchCounters()[kMvfBoardWould]++; return false; }  // runtime switch off: EA pulls the pupil out
            if (!FamilyFixCore.Applies(true, ShortcutOn("boardingmoveinhh"), IsPlayerDesc(sd))) return false;
            PatchCounters()[kMvfBoard]++;
            return true;
        }

        // ---- 4. automovelotpick ----------------------------------------------------------------------------------------
        // EA's loop of MoveActiveSimsToNPCLot (:391-405) with EA's NPC move-in exclusions; no lot left: EA's no-lot outcome.
        static void MvfPickLot(List<Sim> moving, ref Lot lot, ref bool toBin)
        {
            if (moving == null || moving.Count == 0) return;  // the lot scan runs with the switch off too (EA's own loop marks the same metrics dirty)
            bool player = false;
            foreach (Sim s in moving) if (IsPlayerSim(s)) { player = true; break; }
            if (!FamilyFixCore.Applies(true, ShortcutOn("automovelotpickhh"), player)) return;  // household movers: automovelotpickhh (docs/2048)
            List<Lot> list = new List<Lot>();
            int ea = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                l.MakeLotMetricsDirty();
                bool eaOk = l.LotType == LotType.Residential && l.Household == null && l.CanSupportPopulation(moving.Count);
                if (!eaOk) continue;
                ea++;
                if (MoveFixCore.AutoMoveLot(true, false, true, l.IsReservedForPlayer, l.IsApartmentLot, l.IsDormitoryLot)) list.Add(l);
            }
            if (list.Count == ea) return;  // nothing excluded: EA's own pick
            if (!ShortcutOn("automovelotpick")) { PatchCounters()[kMvfLotWould]++; return; }  // runtime switch off: EA's pick over every free lot
            PatchCounters()[kMvfLot]++;
            if (list.Count > 0) lot = RandomUtil.GetRandomObjectFromList(list);
            else toBin = true;  // EA with an empty list: no lot, the Sims leave off-screen
        }

        // automovelotpick for these movers; automovelotpickhh when one is a household, selected or unknown-scope Sim (docs/2048)
        static bool MvfLotPickOn(List<Sim> moving)
        {
            bool player = false;
            if (moving != null) foreach (Sim s in moving) if (IsPlayerSim(s)) { player = true; break; }
            return FamilyFixCore.Applies(ShortcutOn("automovelotpick"), ShortcutOn("automovelotpickhh"), player);
        }

        // ---- 5. privatelotcarpool --------------------------------------------------------------------------------------
        static void MvfCarpools(Sim sim)
        {
            if (sim == null) return;  // read-only detection runs with the switch off too
            Household h = sim.Household;
            if (h == null) return;
            if (!ShortcutOn("privatelotcarpool"))
            {
                // runtime switch off: EA rescheduled the leader's only; would = another Sim of the household has a school or job
                foreach (Sim s in h.AllActors)
                    if (s != null && s != sim && !s.HasBeenDestroyed && (s.School != null || s.Occupation != null)) { PatchCounters()[kMvfCarpoolWould]++; break; }
                return;
            }
            if (!FamilyFixCore.Applies(true, ShortcutOn("privatelotcarpoolhh"), IsPlayerSim(sim) || h == Household.ActiveHousehold)) return;
            bool any = false;
            foreach (Sim s in h.AllActors)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                School school = s.School;  // EA's per-Sim reschedule, UpdateAttributesForNewSims (:505-509)
                Occupation occupation = s.Occupation;
                if (school != null) { school.RescheduleCarpool(); any = true; }
                if (occupation != null) { occupation.RescheduleCarpool(); any = true; }
            }
            if (any) PatchCounters()[kMvfCarpool]++;
        }

        // No lot for the movers (EA leaves them off-screen and fades them out): EA's hand-over runs after all.
        static bool MvfAnyLot(List<Sim> moving)
        {
            bool excl = MvfLotPickOn(moving);
            int n = moving == null ? 0 : moving.Count;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.LotType != LotType.Residential || l.Household != null || !l.CanSupportPopulation(n)) continue;
                if (excl && !MoveFixCore.AutoMoveLot(true, false, true, l.IsReservedForPlayer, l.IsApartmentLot, l.IsDormitoryLot)) continue;
                return true;
            }
            return false;
        }
        static void MvfGiveBack(MvfCtx c)
        {
            List<KeyValuePair<Sim, Sim>> kept = c.Kept;
            c.Kept = null;
            c.GiveBack = true;
            try
            {
                foreach (KeyValuePair<Sim, Sim> p in kept)
                    if (p.Key != null && p.Value != null && p.Key.Inventory != null) { p.Key.MoveInventoryItemsToSim(p.Value); PatchCounters()[kMvfKeepBack]++; }
            }
            finally { c.GiveBack = false; }
        }

        // ---- 6. automoveinventory --------------------------------------------------------------------------------------
        static bool MvfKeepInventory(Sim moving, Sim toGiveTo)
        {
            MvfCtx c = sMvfCtx;
            if (c == null || c.GiveBack || moving == null || toGiveTo == null) return false;  // read-only detection runs with the switch off too
            SimDescription md = moving.SimDescription, gd = toGiveTo.SimDescription;
            if (md == null || gd == null) return false;
            if (!MoveFixCore.KeepInventory(c.AutoMove, c.HasTargetLot, c.TgtList != null && c.TgtList.ContainsKey(md), c.SrcList != null && c.SrcList.ContainsKey(gd))) return false;
            if (!ShortcutOn("automoveinventory")) { PatchCounters()[kMvfKeepInvWould]++; return false; }  // runtime switch off: EA's hand-over
            if (!FamilyFixCore.Applies(true, ShortcutOn("automoveinventoryhh"), IsPlayerSim(moving) || IsPlayerSim(toGiveTo))) return false;
            PatchCounters()[kMvfKeepInv]++;
            if (c.Kept == null) c.Kept = new List<KeyValuePair<Sim, Sim>>();
            c.Kept.Add(new KeyValuePair<Sim, Sim>(moving, toGiveTo));
            return true;
        }

        // ---- 7. kickoutofflot ------------------------------------------------------------------------------------------
        // Returns the Sims EA's hand-over is called with (null: nothing to do); never sleeps, so the sleeping call is made by the caller
        // with no object of ours on its frame (SaveHold, docs/1016 §20: MoveActiveSimsToNPCLot reaches SetState, a possible sleep).
        static List<Sim> MvfKickPrep(MvfCtx c, out bool toBin)
        {
            toBin = false;
            if (!c.KickOut || c.NpcLot) return null;
            if (!ShortcutOn("kickoutofflot")) { PatchCounters()[kMvfKickWould]++; return null; }  // runtime switch off: EA starts no situation
            if (c.Movers == null) return null;  // switch turned on during this Apply: MvfBegin collected no movers
            if (!FamilyFixCore.Applies(true, ShortcutOn("kickoutofflothh"), true)) return null;  // the active household's own move
            Household h = null;
            foreach (SimDescription sd in c.Movers) if (sd.Household != null && sd.Household != c.Src) { h = sd.Household; break; }
            if (h == null) return null;
            List<Sim> actors = new List<Sim>(h.AllActors);
            if (actors.Count == 0) return null;
            PatchCounters()[kMvfKick]++;
            toBin = !c.AutoMove;
            return actors;
        }

        // ---- 8. movebiokeep --------------------------------------------------------------------------------------------
        static bool MvfKeepBio(string target, string source)
        {
            if (!MoveFixCore.KeepBio(target, source)) return false;  // read-only detection runs with the switch off too
            if (!ShortcutOn("movebiokeep")) { PatchCounters()[kMvfBioWould]++; return false; }  // runtime switch off: EA's null written
            if (!FamilyFixCore.Applies(true, ShortcutOn("movebiokeephh"), true)) return false;  // the active household
            PatchCounters()[kMvfBio]++;
            return true;
        }

        // ---- save-safe frame of MvfModelHook.ApplyHook (SaveHold, docs/1016 §20): Apply sleeps, so the frame keeps a token, not the MvfCtx.
        sealed class MvfSlot { public MvfCtx C, Prev; }

        static long MvfApplyStart(object self, Household src, Dictionary<ISimDescription, bool> srcList, Dictionary<ISimDescription, bool> tgtList, Lot tgtLot,
            bool autoMove, bool srcActive, bool sell)
        {
            MvfSlot k = new MvfSlot();
            try { k.C = MvfBegin(self, src, srcList, tgtList, tgtLot, autoMove, srcActive, sell); }
            catch (Exception) { PatchCounters()[kMvfErrors]++; k.C = null; }
            return SaveHold.Put(k);
        }
        static bool MvfApplyHas(long h) { MvfSlot k = SaveHold.Get<MvfSlot>(h); return k != null && k.C != null; }
        static void MvfApplyEnter(long h)
        {
            MvfSlot k = SaveHold.Get<MvfSlot>(h);
            if (k == null) return;
            k.Prev = sMvfCtx;
            if (k.C != null) sMvfCtx = k.C;
        }
        // finally path: restores the context (a token lost to a load: the context is gone with the old process state, clear it); a failed Apply drops the token
        static void MvfApplyLeave(long h, bool ok)
        {
            MvfSlot k = SaveHold.Get<MvfSlot>(h);
            sMvfCtx = k != null ? k.Prev : null;
            if (!ok) SaveHold.Drop(h);
        }
        static List<Sim> MvfKickFromToken(long h, out bool toBin)
        {
            toBin = false;
            MvfSlot k = SaveHold.Get<MvfSlot>(h);
            return k != null && k.C != null ? MvfKickPrep(k.C, out toBin) : null;
        }
        // The token and MvfCtx stay in the helpers above: this frame holds only EA objects while EA's hand-over (it may sleep) runs.
        static void MvfApplyKick(long h)
        {
            List<Sim> actors = null;
            bool toBin = false;
            try { actors = MvfKickFromToken(h, out toBin); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMvfErrors]++; actors = null; }
            finally { SaveHold.Drop(h); }
            if (actors == null) return;
            try { MovingSituation.MoveActiveSimsToNPCLot(null, actors, actors, toBin); }  // EA's call (:1252) with every Sim
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMvfErrors]++; }
        }

        // ---- hooks -----------------------------------------------------------------------------------------------------
        // Derives from EA's base class for its protected fields; `this` is the GameplayMovingModel.
        public class MvfModelHook : GameEntryMovingModel
        {
            public void ApplyHook()
            {
                object self = this;
                long h = MvfApplyStart(self, mSourceHousehold, mSourceSimList, mTargetSimList, mTargetLot, mAutoMove, mSourceHouseholdActive, mSellHome && SourceIsActiveHousehold());
                bool ok = false;
                try
                {
                    try { if (MvfApplyHas(h) && mSellHome && SourceIsActiveHousehold() && MvfKeepBio(mTargetHouseholdDescription, mSourceHouseholdDescription)) mTargetHouseholdDescription = mSourceHouseholdDescription; }
                    catch (Exception) { PatchCounters()[kMvfErrors]++; }
                    MvfApplyEnter(h);
                    MvfApplyOrig();
                    ok = true;
                }
                finally { MvfApplyLeave(h, ok); }
                MvfApplyKick(h);
            }

            // ApplyHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void ApplyHook_v036()
            {
                object self = this;
                long h = MvfApplyStart(self, mSourceHousehold, mSourceSimList, mTargetSimList, mTargetLot, mAutoMove, mSourceHouseholdActive, mSellHome && SourceIsActiveHousehold());
                bool ok = false;
                try
                {
                    try { if (MvfApplyHas(h) && mSellHome && SourceIsActiveHousehold() && MvfKeepBio(mTargetHouseholdDescription, mSourceHouseholdDescription)) mTargetHouseholdDescription = mSourceHouseholdDescription; }
                    catch (Exception) { sMvfErrors++; }
                    MvfApplyEnter(h);
                    MvfApplyOrig();
                    ok = true;
                }
                finally { MvfApplyLeave(h, ok); }
                MvfApplyKick(h);
            }
            public void MvfApplyOrig() { } // receives GameplayMovingModel.Apply's original header

            public void InstHook(SimDescription simDesc)
            {
                bool skip = false;
                try { skip = MvfPupilStays(simDesc); } catch (Exception) { PatchCounters()[kMvfErrors]++; skip = false; }
                if (!skip) InstOrig(simDesc);
            }

            // InstHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void InstHook_v036(SimDescription simDesc)
            {
                bool skip = false;
                try { skip = MvfPupilStays(simDesc); } catch (Exception) { sMvfErrors++; skip = false; }
                if (!skip) InstOrig(simDesc);
            }
            public void InstOrig(SimDescription simDesc) { } // receives GameplayMovingModel.TryInstantiateSim's original header
        }

        // Instance hooks of three EA classes; `this` is the Household, the Sim, the RealEstateManager.
        public class MvfObjHook
        {
            public void LastHook()
            {
                try { MvfInventory((Household)(object)this); } catch (Exception) { PatchCounters()[kMvfErrors]++; }
                LastOrig();
            }

            // LastHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void LastHook_v036()
            {
                try { MvfInventory((Household)(object)this); } catch (Exception) { sMvfErrors++; }
                LastOrig();
            }
            public void LastOrig() { } // receives Household.HandleLastSimsDeath's original header

            public void GiveHook(Sim toGiveTo)
            {
                bool keep = false;
                try { keep = MvfKeepInventory((Sim)(object)this, toGiveTo); } catch (Exception) { PatchCounters()[kMvfErrors]++; keep = false; }
                if (!keep) GiveOrig(toGiveTo);
            }

            // GiveHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void GiveHook_v036(Sim toGiveTo)
            {
                bool keep = false;
                try { keep = MvfKeepInventory((Sim)(object)this, toGiveTo); } catch (Exception) { sMvfErrors++; keep = false; }
                if (!keep) GiveOrig(toGiveTo);
            }
            public void GiveOrig(Sim toGiveTo) { } // receives Sim.MoveInventoryItemsToSim's original header

            public void HomeHook(Sim sim, Lot oldLotHome, Lot newLotHome, bool bShowTNS)
            {
                HomeOrig(sim, oldLotHome, newLotHome, bShowTNS);
                try { MvfCarpools(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMvfErrors]++; }
            }

            // HomeHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public void HomeHook_v036(Sim sim, Lot oldLotHome, Lot newLotHome, bool bShowTNS)
            {
                HomeOrig(sim, oldLotHome, newLotHome, bShowTNS);
                try { MvfCarpools(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { sMvfErrors++; }
            }
            public void HomeOrig(Sim sim, Lot oldLotHome, Lot newLotHome, bool bShowTNS) { } // receives RealEstateManager.MoveHomeLot's original header
        }

        public static class MvfStaticHook
        {
            public static bool RemoveHook(Sim removingSim, SimDescription student, BoardingSchool.RemovalReasons removalReason, bool showConfirmation)
            {
                bool keep = false;
                try { keep = removingSim == null && !showConfirmation && removalReason == BoardingSchool.RemovalReasons.Removed && MvfPupilStays(student); }
                catch (Exception) { PatchCounters()[kMvfErrors]++; keep = false; }
                if (keep) return false;  // stays enrolled; Apply (:1061), the only caller that can match, ignores the result
                return RemoveOrig(removingSim, student, removalReason, showConfirmation);
            }

            // RemoveHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public static bool RemoveHook_v036(Sim removingSim, SimDescription student, BoardingSchool.RemovalReasons removalReason, bool showConfirmation)
            {
                bool keep = false;
                try { keep = removingSim == null && !showConfirmation && removalReason == BoardingSchool.RemovalReasons.Removed && MvfPupilStays(student); }
                catch (Exception) { sMvfErrors++; keep = false; }
                if (keep) return false;  // stays enrolled; Apply (:1061), the only caller that can match, ignores the result
                return RemoveOrig(removingSim, student, removalReason, showConfirmation);
            }
            public static bool RemoveOrig(Sim removingSim, SimDescription student, BoardingSchool.RemovalReasons removalReason, bool showConfirmation) { return false; } // receives BoardingSchool.Remove's original header

            public static void LotHook(Lot targetLot, List<Sim> movingSims, List<Sim> newSims, bool bToBin)
            {
                Lot lot = targetLot;
                bool toBin = bToBin;
                MvfCtx c = sMvfCtx;
                if (c != null) c.NpcLot = true;
                try { if (targetLot == null && !bToBin) MvfPickLot(movingSims, ref lot, ref toBin); }
                catch (Exception) { PatchCounters()[kMvfErrors]++; lot = targetLot; toBin = bToBin; }
                try { if (c != null && c.Kept != null && c.Kept.Count > 0 && (toBin || (lot == null && !MvfAnyLot(movingSims)))) MvfGiveBack(c); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMvfErrors]++; }
                LotOrig(lot, movingSims, newSims, toBin);
            }

            // LotHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public static void LotHook_v036(Lot targetLot, List<Sim> movingSims, List<Sim> newSims, bool bToBin)
            {
                Lot lot = targetLot;
                bool toBin = bToBin;
                MvfCtx c = sMvfCtx;
                if (c != null) c.NpcLot = true;
                try { if (targetLot == null && !bToBin) MvfPickLot(movingSims, ref lot, ref toBin); }
                catch (Exception) { sMvfErrors++; lot = targetLot; toBin = bToBin; }
                try { if (c != null && c.Kept != null && c.Kept.Count > 0 && (toBin || (lot == null && !MvfAnyLot(movingSims)))) MvfGiveBack(c); }
                catch (ResetException) { throw; }
                catch (Exception) { sMvfErrors++; }
                LotOrig(lot, movingSims, newSims, toBin);
            }
            public static void LotOrig(Lot targetLot, List<Sim> movingSims, List<Sim> newSims, bool bToBin) { } // receives MovingSituation.MoveActiveSimsToNPCLot's original header
        }

        // ---- check -----------------------------------------------------------------------------------------------------
        // In counter-slot order: slot kMvfHomeWould + 2 * i is the would slot of kMvfNames[i], the next one its fixed slot.
        static readonly string[] kMvfNames = { "marrymovehomevalue", "marrymoveinventory", "boardingmovein", "automovelotpick", "privatelotcarpool",
            "automoveinventory", "kickoutofflot", "movebiokeep" };

        static string MvfSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install: 7 here plus FamilyFix's GetHouseholdFunds hook, which carries
        // marrymovehomevalue) and, per fix, how often it acted this session (the move dialog asks the funds more than once).
        // 'result [<switch>]': per fix "<switch> result (switch on|off): would <slot>=n, fixed <slot>=n, errors 23097=n" (and
        // ", givenback 23096=n" for automoveinventory), also written to ts3native.log (the queue's logRequire reads it there).
        public static string MoveFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result "))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "", all = "";
                for (int i = 0; i < kMvfNames.Length; i++)
                {
                    if (only.Length > 0 && only != kMvfNames[i]) continue;
                    int w = kMvfHomeWould + 2 * i, f = w + 1;
                    string line = kMvfNames[i] + " result (switch " + (ShortcutOn(kMvfNames[i]) ? "on" : "off") + "): would " + w + "=" + c[w]
                        + ", fixed " + f + "=" + c[f] + ", errors " + kMvfErrors + "=" + c[kMvfErrors]
                        + (kMvfNames[i] == "automoveinventory" ? ", givenback " + kMvfKeepBack + "=" + c[kMvfKeepBack] : "");
                    DiagLine(line);
                    all += (all.Length > 0 ? "\n" : "") + line;
                }
                return all.Length > 0 ? all : "movefix result [" + string.Join("|", kMvfNames) + "]";
            }
            if (op != "status") return "movefix <status|result [<switch>]>";
            int hooks = EpSwapCount(typeof(FfmFundsHook)) + EpSwapCount(typeof(MvfModelHook)) + EpSwapCount(typeof(MvfObjHook)) + EpSwapCount(typeof(MvfStaticHook));
            string missing = MvfMissing();
            return "movefix: status hooks=" + hooks + "/8 marrymovehomevalue=" + c[kMvfHome] + " marrymoveinventory=" + c[kMvfInv] + " boardingmovein=" + c[kMvfBoard]
                + " automovelotpick=" + c[kMvfLot] + " privatelotcarpool=" + c[kMvfCarpool] + " automoveinventory=" + c[kMvfKeepInv] + " keepinv-givenback=" + c[kMvfKeepBack] + " kickoutofflot=" + c[kMvfKick]
                + " movebiokeep=" + c[kMvfBio] + " errors=" + c[kMvfErrors] + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + MvfSw("marrymovehomevalue") + MvfSw("marrymoveinventory") + MvfSw("boardingmovein") + MvfSw("automovelotpick")
                + MvfSw("privatelotcarpool") + MvfSw("automoveinventory") + MvfSw("kickoutofflot") + MvfSw("movebiokeep");
        }
    }
}
