using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // householdpickeep (docs/2981, on): every save takes the picture of the played household again. The script builds the model of each Sim, one
    // after another, and the save waits for it. The game already throws the picture away when it is out of date (members, age, body shape:
    // Household.InvalidateThumbnail), but the save does not ask. Now a save keeps the picture when this session made it, nothing threw it away,
    // every Sim of the household looks the same and the picture is still in the game's store. The first save of a session and every other
    // caller (Create a Sim, the bin, moving) take it as before.
    public static partial class Fixes
    {
        static readonly int kSwHouseholdPicKeep = SwSlot("householdpickeep");
        static ulong sHpkId;
        static bool sHpkFailed;
        static string sHpkLook;  // null = no picture of this session

        static void ApplyHouseholdPicKeep()
        {
            Type t = typeof(Sims3.SimIFace.ThumbnailManager);
            Patch(t, "GenerateHouseholdThumbnail", new Type[] { typeof(ulong), typeof(ulong), typeof(ThumbnailSizeMask) }, typeof(HouseholdPicHook), "TakeHook", "TakeOrig");
            Patch(t, "InvalidateHouseholdThumbnail", new Type[] { typeof(ulong), typeof(ulong), typeof(ThumbnailSizeMask) }, typeof(HouseholdPicHook), "DropHook", "DropOrig");
            World.OnWorldQuitEventHandler += delegate { sHpkLook = null; };
        }

        // what the picture is made of (ThumbnailHelper.PrepareCASHouseholdForThumbnail); null = do not keep
        static string HpkLook(ulong id)
        {
            Household h = Household.Find(id);
            List<SimDescription> sims = h != null ? h.AllSimDescriptions : null;
            if (sims == null || sims.Count == 0) return null;
            StringBuilder s = new StringBuilder(96 * sims.Count);
            foreach (SimDescription d in sims)
            {
                if (d == null) return null;
                SimOutfit o = d.GetOutfit(OutfitCategories.Everyday, 0);
                s.Append(d.SimDescriptionId).Append(' ').Append(o != null ? o.Key.ToString() : "-").Append(' ').Append((uint)d.Age).Append(' ').Append((uint)d.DeathStyle);
                s.Append(' ').Append(d.Partner != null ? d.Partner.SimDescriptionId : 0).Append(' ').Append(d.IsVampire ? 1 : 0).Append(d.IsGenie ? 1 : 0).Append(d.IsAlien ? 1 : 0);
                s.Append(' ').Append(d.SupernaturalData != null ? (int)d.SupernaturalData.OccultType : 0).Append(';');
            }
            return s.ToString();
        }

        public static class HouseholdPicHook
        {
            public static bool TakeOrig(ulong householdId, ulong cacheId, ThumbnailSizeMask sizeMask) { return false; } // receives ThumbnailManager.GenerateHouseholdThumbnail

            public static bool TakeHook(ulong householdId, ulong cacheId, ThumbnailSizeMask sizeMask)
            {
                if (!SwOn(kSwHouseholdPicKeep) || householdId != cacheId || (sizeMask & ThumbnailSizeMask.Large) == 0) return TakeOrig(householdId, cacheId, sizeMask);
                string look = null;
                try
                {
                    look = HpkLook(householdId);
                    if (look != null && sHpkLook != null && householdId == sHpkId && sizeMask == ThumbnailSizeMask.Large && Responder.Instance.OptionsModel.SaveGameInProgress)
                    {
                        if (look == sHpkLook && Sims3.SimIFace.ThumbnailManager.KeyExistsInDB(new ThumbnailKey(new ResourceKey(householdId, 0x0B3A415E, 0), ThumbnailSize.Large))) return true;
                    }
                }
                catch (Exception e) { look = null; if (!sHpkFailed) { sHpkFailed = true; AppliedLog().Add("householdpickeep: " + e.GetType().Name + " " + e.Message); } }
                sHpkLook = null;
                bool ok = TakeOrig(householdId, cacheId, sizeMask);
                if (ok) { sHpkId = householdId; sHpkLook = look; }
                return ok;
            }

            public static void DropOrig(ulong householdId, ulong cacheId, ThumbnailSizeMask sizeMask) { } // receives ThumbnailManager.InvalidateHouseholdThumbnail

            public static void DropHook(ulong householdId, ulong cacheId, ThumbnailSizeMask sizeMask)
            {
                if (householdId == sHpkId) sHpkLook = null;
                DropOrig(householdId, cacheId, sizeMask);
            }
        }
    }
}
