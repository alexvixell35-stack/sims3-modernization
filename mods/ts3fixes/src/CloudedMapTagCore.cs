using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 sec. 62 kCloudedMapTags (default off; needs kCloudedRabbitHoleDeferredQuery): pure rules of CloudedMapTag.cs, offline
    // tested (tools/selftest/maptag). A clouded tag is an EA RabbitHoleMapTag whose rabbit hole is on an out lot: it holds the record
    // (lot, object id, type, position), not the object.
    public static class CloudedMapTagCore
    {
        public const int kOrig = 0, kServed = 1, kNeedsObject = 2;

        // what a getter of a clouded tag does: served from the record, or the object is needed (page-in first, then EA's body).
        // Anything not listed reads Target and pages in through the Target hook (unknown = needs the object).
        public static int Getter(string name)
        {
            switch (name)
            {
                case "get_ObjectGuid": case "get_LotId": case "get_UsesCustomPosition": case "get_Position":   // MapTag (draw, manager key)
                case "get_FilterType": case "get_AlwaysShow": case "get_ShouldShowActiveSimPlumbob":            // RabbitHoleMapTag (draw)
                case "get_ContainsNonActiveHouseholdSims": case "get_SimsInside": case "get_LotAddress":
                case "GetRabbitHoleIconKey": case "GetAdditionalRabbitHoleIconKeys":                             // MapTagsModel (icons)
                    return kServed;
                case "get_Target": case "get_HoverText": case "get_Hours": case "ClickedOn":                    // tooltip, click: the object
                    return kNeedsObject;
                default: return kOrig;
            }
        }

        // the map window attach (MapTagWin.Update) sees no object id for a clouded tag, so it attaches to the record position
        // instead of an object that is not in the world (EA would drop the tag: GetObjectWorldPosition = Invalid)
        public static bool GuidHidden(bool clouded, bool inMapWin) { return clouded && inMapWin; }

        // MapTagManager.Reset: a lot whose out rabbit hole replaces the lot tag (kReplaceLotMaptag) gets no lot tag, as EA's
        // list4.Remove(rh.LotCurrent) does for a loaded one; only inside Reset, only after its rabbit-hole query
        public static bool SuppressLotTag(bool inReset, bool afterRhQuery, bool isLot, bool lotReplaced)
        {
            return inReset && afterRhQuery && isLot && lotReplaced;
        }

        // a type can be served only when EA's own tag for it is a plain RabbitHoleMapTag (CreateMapTag not overridden) and its
        // per-type data reads back from a prototype; otherwise the Reset pages the rows in (sec. 69 narrowed page-in)
        public static bool Servable(bool createMapTagOverridden, bool tuningRead) { return !createMapTagOverridden && tuningRead; }

        // sec. 62.7 shells: EA's Shell.CreateMapTag tags a shell on a community lot, or any shell that is not a BuildableShell
        public static bool ShellTagged(bool communityLot, bool buildableShell) { return communityLot || !buildableShell; }

        // sec. 62.7: the marker record written after the shell records (no lot has this id): without it the list has no shell
        // records (marked by an older build) and out shells stay untagged (fail closed, as before)
        public const ulong kShellsMarkedLot = 0xFFFFFFFFFFFFFFFFuL;
        public const uint kShellsMarkedKey = 0x5E11A7EDu;

        // re-cloud page-out: only exact RabbitHoleMapTag / ShellMapTag tags become clouded; any other tag type with a target on the lot refuses
        public static string PageOutRefusal(int otherTags) { return otherTags > 0 ? "map tag on lot (" + otherTags + " not a rabbit-hole tag)" : null; }

        // bounded page-in for a read that needs the object: kPageInTries tries in a row (the backoff of the background fill does not apply)
        public const int kPageInTries = 3;
        public static bool RetryPageIn(int triesSoFar) { return triesSoFar < kPageInTries; }

        // any failed try pins the lot in for the session (no re-cloud), even when a later try brought it in
        public static bool PinAfter(int tries, bool ok) { return tries > 1 || !ok; }

        // log class of a caller that needed the object
        public static string SiteKind(string site)
        {
            if (string.IsNullOrEmpty(site) || site == "?") return "unknown";
            return site.StartsWith("Sims3.Gameplay.MapTags.") || site.StartsWith("Sims3.UI.") ? "known" : "unknown";
        }

        // first time per site only
        public static bool FirstSite(Dictionary<string, int> seen, string site)
        {
            int n;
            seen.TryGetValue(site ?? "?", out n);
            seen[site ?? "?"] = n + 1;
            return n == 0;
        }
    }
}
