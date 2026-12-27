using System;
using System.Collections.Generic;
using Ts3Fixes;

// docs/370 sec. 62: offline checks of CloudedMapTagCore (kCloudedMapTags rules)
static class MapTagTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // known draw readers are served (no page-in); Target, tooltip text and click need the object; others run EA's body
        foreach (string g in new string[] { "get_ObjectGuid", "get_LotId", "get_UsesCustomPosition", "get_Position", "get_FilterType", "get_AlwaysShow",
            "get_ShouldShowActiveSimPlumbob", "get_ContainsNonActiveHouseholdSims", "get_SimsInside", "get_LotAddress", "GetRabbitHoleIconKey", "GetAdditionalRabbitHoleIconKeys" })
            Check(CloudedMapTagCore.Getter(g) == CloudedMapTagCore.kServed, "known reader served: " + g);
        foreach (string g in new string[] { "get_Target", "get_HoverText", "get_Hours", "ClickedOn" })
            Check(CloudedMapTagCore.Getter(g) == CloudedMapTagCore.kNeedsObject, "needs object (page-in first): " + g);
        Check(CloudedMapTagCore.Getter("get_IsActive") == CloudedMapTagCore.kOrig && CloudedMapTagCore.Getter(null) == CloudedMapTagCore.kOrig, "others: EA's body");
        // the map window attach hides the id of a clouded tag only (a loaded tag keeps EA's object attach)
        Check(CloudedMapTagCore.GuidHidden(true, true) && !CloudedMapTagCore.GuidHidden(false, true) && !CloudedMapTagCore.GuidHidden(true, false), "id hidden only in the map window, only for clouded tags");
        // lot-tag suppression: only inside Reset, after its rabbit-hole query, for a lot, replaced by an out rabbit hole
        Check(CloudedMapTagCore.SuppressLotTag(true, true, true, true), "replaced lot: no lot tag (EA list4.Remove)");
        Check(!CloudedMapTagCore.SuppressLotTag(false, true, true, true), "outside Reset: never");
        Check(!CloudedMapTagCore.SuppressLotTag(true, false, true, true), "before the rabbit-hole query (home lot, private lots): never");
        Check(!CloudedMapTagCore.SuppressLotTag(true, true, false, true) && !CloudedMapTagCore.SuppressLotTag(true, true, true, false), "not a lot / not replaced: never");
        // servable: EA's own RabbitHoleMapTag and a readable tuning only
        Check(CloudedMapTagCore.Servable(false, true) && !CloudedMapTagCore.Servable(true, true) && !CloudedMapTagCore.Servable(false, false), "servable types");
        // page-out: any non-rabbit-hole tag on the lot refuses
        Check(CloudedMapTagCore.PageOutRefusal(0) == null && CloudedMapTagCore.PageOutRefusal(1) != null, "other tag types refuse the page-out");
        // caller kinds: EA map-tag and UI code = known; mods and the rest = unknown
        Check(CloudedMapTagCore.SiteKind("Sims3.Gameplay.MapTags.RabbitHoleMapTag.get_HoverText") == "known", "EA tooltip known");
        Check(CloudedMapTagCore.SiteKind("Sims3.UI.MapTagController.Foo") == "known", "UI known");
        Check(CloudedMapTagCore.SiteKind("NRaas.Something.Run") == "unknown" && CloudedMapTagCore.SiteKind("?") == "unknown" && CloudedMapTagCore.SiteKind(null) == "unknown", "mods / unreadable = unknown");
        // log once per site
        Dictionary<string, int> seen = new Dictionary<string, int>();
        Check(CloudedMapTagCore.FirstSite(seen, "A") && !CloudedMapTagCore.FirstSite(seen, "A") && CloudedMapTagCore.FirstSite(seen, "B") && seen["A"] == 2, "first site once, counted");
        Check(CloudedMapTagCore.FirstSite(seen, null) && !CloudedMapTagCore.FirstSite(seen, null), "null site counted as ?");
        // bounded page-in: 3 tries, then stop; any failed try pins the lot for the session
        Check(CloudedMapTagCore.RetryPageIn(0) && CloudedMapTagCore.RetryPageIn(2) && !CloudedMapTagCore.RetryPageIn(3), "3 tries, bounded");
        Check(!CloudedMapTagCore.PinAfter(1, true) && CloudedMapTagCore.PinAfter(2, true) && CloudedMapTagCore.PinAfter(3, false) && CloudedMapTagCore.PinAfter(1, false), "pin after any failed try");
        // sec. 62.7 shells: EA's CreateMapTag rule (community lot, or not a BuildableShell)
        Check(CloudedMapTagCore.ShellTagged(true, true) && CloudedMapTagCore.ShellTagged(false, false) && !CloudedMapTagCore.ShellTagged(false, true), "shell tag rule");
        Check(CloudedMapTagCore.kShellsMarkedLot != 0, "marker lot id nonzero (native skips lot 0)");
        Console.WriteLine(sFails == 0 ? "maptag core ok" : "maptag core FAIL " + sFails);
        return sFails == 0 ? 0 : 1;
    }
}
