using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // moveboardpockets, moveroommate, moveownedlot, evictbulldozecheck, cancelplacetype, canceldormmove (EA bug fixes), movegravewarn (a
    // question EA does not ask): tunings kMoveGraveWarn, kMoveBoardPockets, kMoveRoommate, kMoveOwnedLot, kEvictBulldozeCheck, kCancelPlaceType, kCancelDormMove, all ON by default; docs/12485.
    // [verified, decompiled]: the EA lines are quoted in the doc.
    //
    // moveboardpockets: a pupil at boarding school has no body, his things are in BoardingSchoolInfo, and the export for a move to
    // another town stores the pockets of bodies only. Fix: GameStates.MoveToNewWorld first brings the pupils home with EA's own
    // RemoveAllSimsFromBoardingSchool. EA calls it only after FinalBoardingCall, so a cancelled move never gets here.
    //
    // moveroommate: NPC roommates are members of the household, so the export takes them along; their ids are new after the import and
    // the roommate list knows them no more: members for good whom EA's IsNeverSelectable flag still keeps from being played. EA's move
    // in town asks and lets them go first. Fix: the same question at the end of VerifyWorldMove ("No" starts no move), EA's own
    // dismissal in MoveToNewWorld. Not from an apartment, as in EA's move in town.
    //
    // movegravewarn: "Pack" of a move to another town leaves the graves on the home lot behind (their catalogue flags fail
    // CanObjBePackedOrSold), and with them the dead Sims, without a word. A grave in a Sim's inventory is exported with its Sim
    // (HouseholdContents, Urnstone.ExportContent). Fix: a question of ours in VerifyWorldMove, before the one about roommates, only if
    // a grave stands on the home lot. "No" starts no move. Nothing is packed or moved by us.
    //
    // moveownedlot: Edit Town's Move tool lets the player pick a lot that a household owns; the end of the move bulldozes the old
    // lot and that sells the property. Fix: such a lot is refused with the message EA's Build tool shows.
    //
    // evictbulldozecheck: "Evict and bulldoze" goes past CanModifyHousehold (Reaper or social worker on the lot, a dying Sim), which
    // Evict asks. Fix: it asks too.
    //
    // cancelplacetype, canceldormmove: a cancelled placement or move bulldozes the target after its type was put back (or, for a
    // move, without putting it back). Fix: type and subtype are set again after EA's method.
    //
    // movesavename (kMoveSaveName): after a move to another town EA makes the player name a save, but LiveModeState.SaveWhenModalExits calls SaveGame
    // without forceUseSaveName, and SaveGameSynchronous then writes over the save that was loaded: the old town is lost. Fix: a name other
    // than the loaded save's is saved with forceUseSaveName, as Save As does. The same name goes through EA's method.
    //
    // Counters (would = switch off): [120231-120233] moveboardpockets would, pupils home with their things, errors; [120241-120243]
    // moveownedlot would, refused, errors; [120251-120253] evictbulldozecheck would, stopped, errors; [120261-120263]
    // cancelplacetype would, lots put back, errors; [120271-120273] canceldormmove the same; [120281-120283] moveroommate would,
    // roommates let go, errors; [120284-120286] movegravewarn would, questions asked, errors; [120441-120443] movesavename would, saved
    // under the new name, errors.
    public static partial class Fixes
    {
        const int kMbpWould = 120231, kMbpFixed = 120232, kMbpErrors = 120233, kMolWould = 120241, kMolFixed = 120242, kMolErrors = 120243,
            kEbcWould = 120251, kEbcFixed = 120252, kEbcErrors = 120253, kCptWould = 120261, kCptFixed = 120262, kCptErrors = 120263,
            kCdmWould = 120271, kCdmFixed = 120272, kCdmErrors = 120273, kMrmWould = 120281, kMrmFixed = 120282, kMrmErrors = 120283,
            kMgwWould = 120284, kMgwFixed = 120285, kMgwErrors = 120286,
            kMsnWould = 120441, kMsnFixed = 120442, kMsnErrors = 120443;
        const BindingFlags kMsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sMsfTown = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel");  // not public
        static readonly Type sMsfMoveTool = typeof(UIBinInfo).Assembly.GetType("Sims3.UI.GameEntry.EditTownMoveRotateTool");  // not public
        static readonly FieldInfo sMsfLot = MsfField("mPlacementLot"), sMsfType = MsfField("mPrePlacementLotType"),
            sMsfCom = MsfField("mPrePlacementCommercialLotType"), sMsfRes = MsfField("mPrePlacementResidentialLotType");
        static readonly FieldInfo[] sMsfLists = { MsfField("mInWorldHouseholdBin"), MsfField("mInWorldCommunityLotBin"), MsfField("mInWorldLotBin") };
        static int sMbpSwaps, sMrmSwaps, sMolSwaps, sEbcSwaps, sCptSwaps, sCdmSwaps, sMsnSwaps;

        static FieldInfo MsfField(string name) { return sMsfTown == null ? null : sMsfTown.GetField(name, kMsfAll); }

        static void ApplyMoveSafe()
        {
            if (Patch(typeof(GameStates), "MoveToNewWorld", new Type[] { typeof(string), typeof(List<ulong>), typeof(bool), typeof(bool) }, typeof(MbpHook), "LeaveHook", "LeaveOrig")) sMbpSwaps++;
            if (Patch(typeof(MovingWorldUtil), "VerifyWorldMove", Type.EmptyTypes, typeof(MrmHook), "AskHook", "AskOrig")) sMrmSwaps++;
            if (Patch(typeof(LiveModeState), "SaveWhenModalExits", Type.EmptyTypes, typeof(MsnHook), "SaveHook", "SaveOrig")) sMsnSwaps++;
            if (sMsfMoveTool == null) AppliedLog().Add("moveownedlot: EditTownMoveRotateTool not found");
            else if (Patch(sMsfMoveTool, "OnSelection", new Type[] { typeof(UIBinInfo) }, typeof(MolHook), "PickHook", "PickOrig")) sMolSwaps++;
            if (Patch(typeof(EditTownController), "EvictAndBulldozeTask", new Type[] { typeof(object) }, typeof(EbcHook), "TaskHook", "TaskOrig")) sEbcSwaps++;
            if (sMsfLot == null || sMsfType == null || sMsfCom == null || sMsfRes == null || Array.IndexOf(sMsfLists, null) >= 0) { AppliedLog().Add("cancelplacetype, canceldormmove: fields not found"); return; }
            if (Patch(sMsfTown, "CancelPlaceLotContents", Type.EmptyTypes, typeof(CptHook), "CancelHook", "CancelOrig")) sCptSwaps++;
            if (Patch(sMsfTown, "BeginMoveRotateLotContents", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(int).MakeByRefType() }, typeof(CdmBeginHook), "BeginHook", "BeginOrig")) sCdmSwaps++;
            if (Patch(sMsfTown, "CancelMoveRotateLotContents", Type.EmptyTypes, typeof(CdmCancelHook), "CancelHook", "CancelOrig")) sCdmSwaps++;
        }

        // ---- moveboardpockets ----

        static readonly FieldInfo sMbpItems = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", kMsfAll);

        // The pupil's things in the school record.
        static int MbpStored(SimDescription d)
        {
            List<InventoryItem> items = sMbpItems == null || d.BoardingSchool == null ? null : sMbpItems.GetValue(d.BoardingSchool) as List<InventoryItem>;
            return items == null ? 0 : items.Count;
        }

        // Fixed: the pupil is at home and all things of the school record are in his pocket. Anything else is an error.
        static void MbpCount(SimDescription d, int stored)
        {
            Inventory pocket = d.CreatedSim == null ? null : d.CreatedSim.Inventory;
            int now = pocket == null ? 0 : pocket.NumItemsStored, guitars = 0;
            if (pocket != null)
                foreach (GameObject o in pocket.FindAll<GameObject>(false)) if (o.GetType().Name.IndexOf("Guitar", StringComparison.Ordinal) >= 0) guitars++;
            bool enrolled = d.IsEnrolledInBoardingSchool();
            PatchCounters()[!enrolled && pocket != null && now >= stored ? kMbpFixed : kMbpErrors]++;
            DiagLine("moveboardpockets: pupil brought home, body " + (d.CreatedSim != null) + ", still enrolled " + enrolled + ", things in the school record before " + stored
                + ", in the pocket now " + now + ", guitars " + guitars);
        }

        // The step before the export; also called by the forced repro, which must not really move.
        internal static void MbpFetch(Household h)
        {
            try
            {
                if (h == null) return;
                List<SimDescription> away = BoardingSchool.GetAvailableSimsForRemoval(h);  // enrolled and without a body
                if (away.Count == 0) return;
                if (!ShortcutOn("moveboardpockets")) { PatchCounters()[kMbpWould] += away.Count; return; }
                int[] stored = new int[away.Count];
                for (int i = 0; i < stored.Length; i++) stored[i] = MbpStored(away[i]);
                BoardingSchool.RemoveAllSimsFromBoardingSchool(h);
                for (int i = 0; i < stored.Length; i++) MbpCount(away[i], stored[i]);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMbpErrors]++; }  // the move goes on as in EA
        }

        // ---- moveroommate ----

        // The NPC roommates EA's move in town would let go; null: none.
        static List<SimDescription> MrmMates(Household h)
        {
            if (h == null || h.LotHome != null && h.LotHome.IsApartmentLot) return null;
            List<SimDescription> mates = null;
            foreach (SimDescription d in h.SimDescriptions)
                if (Household.RoommateManager.IsNPCRoommate(d)) { if (mates == null) mates = new List<SimDescription>(); mates.Add(d); }
            return mates;
        }

        // EA's question of the move in town. False: the player keeps the roommates, so the move does not start.
        static bool MrmAsk()
        {
            try
            {
                if (!ShortcutOn("moveroommate") || MrmMates(Household.ActiveHousehold) == null) return true;
                return TwoButtonDialog.Show(Localization.LocalizeString("Ui/Caption/Roommates:MovingDismissConfirmation"), LocalizationHelper.Yes, LocalizationHelper.No);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMrmErrors]++; return true; }
        }

        // The dismissal itself, before the export; also called by the forced repro. EA's KickExistingRoommates in our own loop: EA's
        // never ends when the list holds a Sim who is gone.
        internal static void MrmLetGo(Household h)
        {
            try
            {
                List<SimDescription> mates = MrmMates(h);
                if (mates == null) return;
                if (!ShortcutOn("moveroommate")) { PatchCounters()[kMrmWould] += mates.Count; return; }
                foreach (SimDescription d in mates)
                {
                    if (!Household.RoommateManager.KickRoommate(d)) { PatchCounters()[kMrmErrors]++; continue; }
                    if (d.CreatedSim != null) Sim.MakeSimGoHome(d.CreatedSim, false);
                    PatchCounters()[kMrmFixed]++;
                }
                Household.RoommateManager.StopAcceptingRoommates(false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMrmErrors]++; }  // the move goes on as in EA
        }

        // ---- movegravewarn ----

        internal static int sMgwAnswer = -1;  // forced repro only: 0 = No, 1 = Yes, without the dialog

        // Graves that stand on the lot with a Sim in them. A ghost the player plays is a member of the family and comes along.
        static int MgwGraves(Lot home)
        {
            int n = 0;
            if (home != null)
                foreach (Urnstone u in home.GetObjects<Urnstone>())
                    if (u.InWorld && !u.InInventory && u.DeadSimsDescription != null && !u.DeadSimsDescription.IsPlayableGhost) n++;
            return n;
        }

        // After EA's "yes": may the move start?
        internal static bool MgwAllow(Lot home)
        {
            try
            {
                int n = MgwGraves(home);
                if (n == 0) return true;
                if (!ShortcutOn("movegravewarn")) { PatchCounters()[kMgwWould]++; return true; }
                PatchCounters()[kMgwFixed]++;
                if (sMgwAnswer >= 0) return sMgwAnswer == 1;
                return TwoButtonDialog.Show((n == 1 ? "There is a grave" : "There are " + n + " graves") + " on your home lot. Graves are not packed: they stay behind, and the Sims buried here are lost to your family. "
                    + "To take a grave along, first put it into the inventory of a Sim who moves.\n\nMove anyway?", LocalizationHelper.Yes, LocalizationHelper.No);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMgwErrors]++; return true; }  // the move goes on as in EA
        }

        static bool MgwAsk() { Household h = Household.ActiveHousehold; return h == null || MgwAllow(h.LotHome); }

        public static class MrmHook
        {
            public static bool AskHook() { return AskOrig() && MgwAsk() && MrmAsk(); }
            public static bool AskOrig() { return false; }
        }

        public static class MbpHook
        {
            public static void LeaveHook(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture)
            {
                Household h = Household.ActiveHousehold;  // the household EA exports
                MbpFetch(h);
                MrmLetGo(h);
                LeaveOrig(newWorldName, travelerIds, wasGameSaved, packFurniture);
            }
            public static void LeaveOrig(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture) { }
        }

        // ---- movesavename ----

        static string MsnBare(string save)
        {
            string s = save.Substring(save.LastIndexOfAny(new char[] { '\\', '/', ':' }) + 1);
            return s.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 6) : s;
        }

        // Would EA write over another save than the one the player named?
        static bool MsnOther(string typed)
        {
            try
            {
                if (string.IsNullOrEmpty(typed)) return false;
                string loaded;
                using (LoadSaveFileInfo info = LoadSaveManager.GetCurrentSaveGameInfo()) loaded = info.ID;
                if (string.IsNullOrEmpty(loaded) || string.Equals(MsnBare(loaded), MsnBare(typed), StringComparison.OrdinalIgnoreCase)) return false;
                bool on = ShortcutOn("movesavename");
                PatchCounters()[on ? kMsnFixed : kMsnWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMsnErrors]++; return false; }  // saved as in EA
        }

        public class MsnHook
        {
            public void SaveHook()
            {
                LiveModeState live = (LiveModeState)(object)this;
                // EA waits while a dialog is open: its own method does that and comes back here
                if (UIManager.GetModalWindow() != null || Simulator.YieldingDisabled || !MsnOther(live.mForcedSaveFilename)) { SaveOrig(); return; }
                Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveName = live.mForcedSaveFilename;
                Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGame(true, true, false);
                live.mForcedSaveFilename = null;
            }
            public void SaveOrig() { }
        }

        // ---- moveownedlot ----

        // Does any household own this lot? The test of EA's move targets (GameEntryMaptagManager, DontShowOwnedEver), this world only.
        static bool MolOwned(ulong lotId)
        {
            if (LotManager.GetLot(lotId) == null) return false;
            foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds())
                if (p.LotId == lotId && p.World == GameUtils.GetCurrentWorld()) return true;
            return false;
        }

        internal static bool MolRefuse(ulong lotId)
        {
            try
            {
                if (!MolOwned(lotId)) return false;
                bool on = ShortcutOn("moveownedlot");
                PatchCounters()[on ? kMolFixed : kMolWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMolErrors]++; return false; }
        }

        static void MolTell()
        {
            SimpleMessageDialog.Show(null, Responder.Instance.LocalizationModel.LocalizeString("Ui/Tooltip/GameEntry/EditTown:LotOwned"), ModalDialog.PauseMode.PauseTask);
        }

        public class MolHook
        {
            public void PickHook(UIBinInfo lotInfo)
            {
                if (lotInfo != null && MolRefuse(lotInfo.LotId)) { Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(MolTell)); return; }
                PickOrig(lotInfo);
            }
            public void PickOrig(UIBinInfo lotInfo) { }
        }

        // ---- evictbulldozecheck ----

        // EA's check shows its message itself. Off: asked without the message, only to count.
        internal static bool EbcStop(UIBinInfo info)
        {
            try
            {
                IEditTownModel town = Responder.Instance.EditTownModel;
                if (ShortcutOn("evictbulldozecheck"))
                {
                    if (town.CanModifyHousehold(info)) return false;
                    PatchCounters()[kEbcFixed]++;
                    return true;
                }
                bool dialogs = ModalDialog.EnableModalDialogs;
                ModalDialog.EnableModalDialogs = false;
                try { if (!town.CanModifyHousehold(info)) PatchCounters()[kEbcWould]++; }
                finally { ModalDialog.EnableModalDialogs = dialogs; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEbcErrors]++; }
            return false;
        }

        public class EbcHook
        {
            public void TaskHook(object obj)
            {
                UIBinInfo info = obj as UIBinInfo;
                if (info == null || !EbcStop(info)) TaskOrig(obj);
            }
            public void TaskOrig(object obj) { }
        }

        // ---- cancelplacetype, canceldormmove ----

        // The type of a lot as it was before the placement or move began.
        internal class MsfWas
        {
            public Lot Lot; public LotType Type; public CommercialLotSubType Com; public ResidentialLotSubType Res;
            public static MsfWas Of(Lot lot)
            {
                MsfWas w = new MsfWas();
                w.Lot = lot; w.Type = lot.LotType; w.Com = lot.CommercialLotSubType; w.Res = lot.ResidentialLotSubType;
                return w;
            }
            public bool Same()
            {
                return Lot.LotType == Type && (Type != LotType.Commercial || Lot.CommercialLotSubType == Com) && (Type != LotType.Residential || Lot.ResidentialLotSubType == Res);
            }
        }

        static MsfWas sCdmWas;  // the target of the move that is under way

        // Puts the type back. The setters drop values that don't belong to the lot type, as in EA. True: something was changed.
        internal static bool MsfPutBack(MsfWas was, string name, int would)
        {
            try
            {
                if (was == null || was.Same()) return false;
                if (!ShortcutOn(name)) { PatchCounters()[would]++; return false; }
                if (was.Lot.LotType != was.Type) was.Lot.LotType = was.Type;
                was.Lot.CommercialLotSubType = was.Com;
                was.Lot.ResidentialLotSubType = was.Res;
                PatchCounters()[was.Same() ? would + 1 : would + 2]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; return false; }
        }

        // EA's lists of the lots in town may have been made between EA's bulldoze and our repair: made again when next asked for.
        static void MsfForgetLists(object town) { foreach (FieldInfo f in sMsfLists) f.SetValue(town, null); }

        // The game can save while EA's call waits, and it can't write an object of ours: the hooks hold only its number (SaveHold). After a
        // load the number is unknown, and nothing is put back.
        static bool MsfPutBackHeld(long held, string name, int would) { return MsfPutBack(SaveHold.Get<MsfWas>(held), name, would); }

        static long CptNote(object placer)
        {
            try
            {
                Lot lot = sMsfLot.GetValue(placer) as Lot;
                if (lot == null) return 0;
                MsfWas was = new MsfWas();
                was.Lot = lot; was.Type = (LotType)sMsfType.GetValue(placer);
                was.Com = (CommercialLotSubType)sMsfCom.GetValue(placer); was.Res = (ResidentialLotSubType)sMsfRes.GetValue(placer);
                return SaveHold.Put(was);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCptErrors]++; return 0; }
        }

        public class CptHook
        {
            public void CancelHook()
            {
                long held = CptNote(this);
                try
                {
                    CancelOrig();
                    if (MsfPutBackHeld(held, "cancelplacetype", kCptWould)) MsfForgetLists(this);
                }
                finally { SaveHold.Drop(held); }
            }
            public void CancelOrig() { }
        }

        static long CdmNote(UIBinInfo info, ulong lotId)
        {
            sCdmWas = null;
            Lot target = info == null || info.LotId == lotId ? null : LotManager.GetLot(lotId);  // turned in place: nothing to put back
            return target == null ? 0 : SaveHold.Put(MsfWas.Of(target));
        }

        static long CdmTake(object placer)
        {
            MsfWas was = sCdmWas;
            sCdmWas = null;
            return was == null || was.Lot != sMsfLot.GetValue(placer) ? 0 : SaveHold.Put(was);
        }

        static void CdmUnderWay(long held) { sCdmWas = SaveHold.Get<MsfWas>(held); }

        public class CdmBeginHook
        {
            public bool BeginHook(UIBinInfo info, ulong lotId, out int rotationCount)
            {
                long held = CdmNote(info, lotId);
                try
                {
                    bool begun = BeginOrig(info, lotId, out rotationCount);
                    if (begun) CdmUnderWay(held);
                    else if (MsfPutBackHeld(held, "canceldormmove", kCdmWould)) MsfForgetLists(this);  // EA gives up and leaves the type changed
                    return begun;
                }
                finally { SaveHold.Drop(held); }
            }
            public bool BeginOrig(UIBinInfo info, ulong lotId, out int rotationCount) { rotationCount = 0; return false; }
        }

        public class CdmCancelHook
        {
            public void CancelHook()
            {
                long held = CdmTake(this);
                try
                {
                    CancelOrig();
                    if (MsfPutBackHeld(held, "canceldormmove", kCdmWould)) MsfForgetLists(this);
                }
                finally { SaveHold.Drop(held); }
            }
            public void CancelOrig() { }
        }
    }
}
