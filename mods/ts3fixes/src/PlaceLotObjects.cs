using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // placelotobjects (docs/2105): a community lot that is placed, turned or moved in Edit Town keeps its trash can and job board. [verified, decompiled]
    // Lot.Bulldoze sets the type of a community lot to kMisc_NoVisitors before the new contents come in. Lot.ImportContent ends with
    // EnsureLotObjects, which counts what the lot's type wants: that type wants no trash can and no job board, so it destroys those
    // that were saved with the lot. EndPlaceLotContents sets the right type afterwards, but asks for the missing objects only when
    // the Library entry was in memory before the placing began (the second placing of the same entry), and EndMoveRotateLotContents
    // never does. Resorts, dormitories, fraternities, sororities and base camps lose the objects until the save is loaded again.
    // Fix: no check while the type is not known; one check when the placing ends. The Library entry leaves memory there too, as it
    // does when the player cancels.
    public static partial class Fixes
    {
        static readonly Type sPloModel = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel");
        static readonly FieldInfo sPloLot = sPloModel.GetField("mPlacementLot", kInstAll), sPloInfo = sPloModel.GetField("mPlacementInfo", kInstAll),
            sPloLoaded = sPloModel.GetField("mPlaceContentsWereLoaded", kInstAll);
        static readonly MethodInfo sPloEntry = sPloModel.GetMethod("FindExportBinContents", kInstAll);

        static void ApplyPlaceLotObjects()
        {
            Patch(typeof(Lot), "EnsureLotObjects", new Type[] { typeof(bool), typeof(bool) }, typeof(PloImportHook), "ImportHook", "ImportOrig");
            Patch(sPloModel, "EndPlaceLotContents", Type.EmptyTypes, typeof(PloPlacedHook), "PlacedHook", "PlacedOrig");
            Patch(sPloModel, "EndMoveRotateLotContents", Type.EmptyTypes, typeof(PloMovedHook), "MovedHook", "MovedOrig");
        }

        // the community lot that Edit Town is placing, turning or moving right now
        static Lot PloLot(object model)
        {
            Lot lot = model != null && ShortcutOn("placelotobjects") ? sPloLot.GetValue(model) as Lot : null;
            return lot != null && lot.LotType == LotType.Commercial ? lot : null;
        }

        public class PloImportHook
        {
            public void ImportHook(bool bRecheckPlacement, bool duringLotImport)
            {
                Lot lot = (Lot)(object)this;
                if (duringLotImport && lot.CommercialLotSubType == CommercialLotSubType.kMisc_NoVisitors
                    && Sims3.UI.Responder.Instance != null && ReferenceEquals(PloLot(Sims3.UI.Responder.Instance.EditTownModel), lot)) return;
                ImportOrig(bRecheckPlacement, duringLotImport);
            }
            public void ImportOrig(bool bRecheckPlacement, bool duringLotImport) { }  // receives Lot.EnsureLotObjects' original body
        }

        public class PloPlacedHook
        {
            public void PlacedHook()
            {
                Lot lot = PloLot(this);
                if (lot != null)
                {
                    // EA flushes the entry when this is true
                    Sims3.UI.GameEntry.UIBinInfo info = (Sims3.UI.GameEntry.UIBinInfo)sPloInfo.GetValue(this);
                    Sims3.Gameplay.ExportBinContents entry = (Sims3.Gameplay.ExportBinContents)sPloEntry.Invoke(this, new object[] { info.ContentId });
                    sPloLoaded.SetValue(this, entry != null && entry.IsLoaded());
                }
                PlacedOrig();
                if (lot != null) lot.EnsureLotObjects();   // not (true): that crashed a new game in Lot.GetObjects
            }
            public void PlacedOrig() { }  // receives EditTownModel.EndPlaceLotContents' original body
        }

        public class PloMovedHook
        {
            public void MovedHook()
            {
                Lot lot = PloLot(this);
                MovedOrig();
                if (lot != null) lot.EnsureLotObjects();   // not (true): that crashed a new game in Lot.GetObjects
            }
            public void MovedOrig() { }  // receives EditTownModel.EndMoveRotateLotContents' original body
        }
    }
}
