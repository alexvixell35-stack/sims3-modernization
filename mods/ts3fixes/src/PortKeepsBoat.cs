using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // portkeepsboat (docs/2985): turning, moving, replacing or bulldozing a port in Edit Town no longer destroys houseboats and the homes on them. [verified, in game]
    // The engine keeps a list of objects per lot. A houseboat gets into the list of the port where it is made and stays there when it
    // sails to another port, because a docked boat never changes lists. World.BulldozeLot destroys all that is in the list, Edit Town
    // calls it for every one of these tools, and Houseboat.Dispose deletes the lot of the family that lives aboard: its Sims have
    // no home, wherever the boat was docked. The stored lot brings back a hull without a home.
    // Fix: a boat with a home moves to the list of the world before a lot is stored or emptied. The new gangway gets the boat back.
    //
    // placelottype (docs/2985): a port, beach, diving lot, horse ranch or equestrian center from the Library keeps its type. [verified, in game]
    // EditTownModel.EndPlaceLotContents asks for the types that are allowed on a houseboat, whatever lot it is. These types are not, so the
    // lot stays "No Visitors Allowed", and no boat can use a port that was placed.
    public static partial class Fixes
    {
        static readonly Type sPkbTown = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel"), sPkbBin = typeof(Lot).Assembly.GetType("Sims3.Gameplay.BinCommon");
        static readonly FieldInfo sPkbTarget = sPkbTown.GetField("mPlacementLot", kInstAll), sPkbInfo = sPkbTown.GetField("mPlacementInfo", kInstAll);
        static readonly Dictionary<ulong, ObjectGuid> sPkbBoats = new Dictionary<ulong, ObjectGuid>();  // lot -> the boat whose gangway went away with the contents

        static void ApplyPortKeepsBoat()
        {
            Patch(typeof(DownloadContent), "StoreLotContents", new Type[] { typeof(IExportableContent), typeof(ulong) }, typeof(PkbStoreHook), "StoreHook", "StoreOrig");
            Patch(typeof(Lot), "Bulldoze", new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(PkbEmptyHook), "EmptyHook", "EmptyOrig");
            Patch(sPkbBin, "PlaceLotContents", new Type[] { typeof(Lot), typeof(ulong), typeof(LotRotationAngle).MakeByRefType(), typeof(LotPosition).MakeByRefType(),
                typeof(bool), typeof(bool) }, typeof(PkbPlaceHook), "PlaceHook", "PlaceOrig");
            Patch(sPkbTown, "GetCommercialSubTypes", new Type[] { typeof(bool), typeof(bool) }, typeof(PkbTypesHook), "TypesHook", "TypesOrig");
            World.OnWorldQuitEventHandler += delegate { sPkbBoats.Clear(); };
        }

        // only an object that gets a parent changes lists while it is docked: the parent is a new object off all lots
        static void PkbFree(Lot lot)
        {
            foreach (Houseboat boat in lot.GetObjects<Houseboat>())
            {
                if (boat.GetHouseboatLot() == null || Array.IndexOf(LotManager.GetWorldLot().GetObjects<Houseboat>(), boat) >= 0) continue;
                GameObject peg = GlobalFunctions.CreateObjectOutOfWorld("DynamicSlot") as GameObject;
                if (peg == null) return;
                Slot[] slots = Slots.GetContainmentSlotNames(peg.ObjectId);
                Vector3 at = boat.Position, forward = boat.ForwardVector;
                if (slots != null && slots.Length != 0 && Slots.IsSuccess(Slots.AttachToSlot(boat.ObjectId, peg.ObjectId, (uint)slots[0], false)))
                {
                    Slots.DetachFromSlot(boat.ObjectId);
                    boat.SetPosition(at);
                    boat.SetForward(forward);
                    DiagLine("portkeepsboat: " + boat.GetHouseboatLot().Name + " is out of the list of " + lot.Name);
                }
                peg.Destroy();
            }
        }

        static Gangway PkbGangway(Lot lot)  // Lot.GetGangway answers null while the type of the lot is not set
        {
            Gangway[] all = lot.GetObjects<Gangway>();
            return all.Length == 0 ? null : all[0];
        }

        // the boat of the old contents of lot `from` gets the gangway of lot `to`
        static void PkbDock(Lot to, ulong from)
        {
            Gangway gangway = PkbGangway(to);
            if (gangway == null) return;
            Houseboat other = gangway.GetHouseboat();
            ObjectGuid id;
            if (other != null && other.GetPortGangway() == gangway || !sPkbBoats.TryGetValue(from, out id)) return;
            sPkbBoats.Remove(from);
            Houseboat boat = GameObject.GetObject<Houseboat>(id);
            if (boat == null || boat.GetPortGangway() != null) return;
            if (boat.CurrentStatus == Houseboat.Status.Docked)
            {
                Slot dock = HouseboatUtils.GetInfo(boat.Size).DockingSlot;
                boat.SetPosition(gangway.GetPositionOfSlot(dock));
                boat.SetForward(gangway.GetForwardOfSlot(dock));
            }
            boat.SetPortGangway(gangway);
            DiagLine("portkeepsboat: " + boat.GetHouseboatLot().Name + " has its port again");
        }

        public class PkbStoreHook
        {
            public static ulong StoreHook(IExportableContent lot, ulong lotId)
            {
                Lot l = lot as Lot;
                if (l != null && ShortcutOn("portkeepsboat")) PkbFree(l);
                return StoreOrig(lot, lotId);
            }
            public static ulong StoreOrig(IExportableContent lot, ulong lotId) { return 0uL; }  // receives DownloadContent.StoreLotContents' original body
        }

        public class PkbEmptyHook
        {
            public void EmptyHook(bool bAllowDestruction, bool bRestartLotRenderer, bool bForceIncludeSpawners, bool bAllowEnsureObjects)
            {
                Lot lot = (Lot)(object)this;
                bool on = ShortcutOn("portkeepsboat");
                if (on)
                {
                    PkbFree(lot);
                    Gangway gangway = PkbGangway(lot);
                    Houseboat boat = gangway == null ? null : gangway.GetHouseboat();
                    if (boat != null && boat.GetPortGangway() == gangway && boat.GetHouseboatLot() != null)
                    {
                        sPkbBoats[lot.LotId] = boat.ObjectId;
                        boat.UnsetPortGangway();
                    }
                }
                EmptyOrig(bAllowDestruction, bRestartLotRenderer, bForceIncludeSpawners, bAllowEnsureObjects);
                if (!on || !sPkbBoats.ContainsKey(lot.LotId)) return;
                // the move tool empties the old lot last, when the port stands on its new one
                object town = Sims3.UI.Responder.Instance.EditTownModel;
                Sims3.UI.GameEntry.UIBinInfo info = sPkbInfo.GetValue(town) as Sims3.UI.GameEntry.UIBinInfo;
                Lot to = sPkbTarget.GetValue(town) as Lot;
                if (info != null && to != null && to != lot && info.LotId == lot.LotId) PkbDock(to, lot.LotId);
            }
            public void EmptyOrig(bool bAllowDestruction, bool bRestartLotRenderer, bool bForceIncludeSpawners, bool bAllowEnsureObjects) { }  // receives Lot.Bulldoze's original body
        }

        public class PkbPlaceHook
        {
            public static bool PlaceHook(Lot lot, ulong lotContentsID, ref LotRotationAngle angle, ref LotPosition position, bool bShowProcessingDialog, bool forceBulldozeSpawners)
            {
                bool placed = PlaceOrig(lot, lotContentsID, ref angle, ref position, bShowProcessingDialog, forceBulldozeSpawners);
                if (lot != null && ShortcutOn("portkeepsboat")) PkbDock(lot, lot.LotId);
                return placed;
            }
            public static bool PlaceOrig(Lot lot, ulong lotContentsID, ref LotRotationAngle angle, ref LotPosition position, bool bShowProcessingDialog, bool forceBulldozeSpawners) { return false; }  // receives BinCommon.PlaceLotContents' original body
        }

        public class PkbTypesHook
        {
            public Dictionary<CommercialLotSubType, string> TypesHook(bool bIncludeAutoPlaceable, bool bFilterHouseboatLots)
            {
                if (bFilterHouseboatLots && ShortcutOn("placelottype"))
                {
                    Lot lot = sPkbTarget.GetValue(this) as Lot;  // set only while Edit Town places a lot
                    if (lot != null && !lot.IsHouseboatLot()) bFilterHouseboatLots = false;
                }
                return TypesOrig(bIncludeAutoPlaceable, bFilterHouseboatLots);
            }
            public Dictionary<CommercialLotSubType, string> TypesOrig(bool bIncludeAutoPlaceable, bool bFilterHouseboatLots) { return null; }  // receives EditTownModel.GetCommercialSubTypes' original body
        }
    }
}
