namespace Ts3Fixes
{
    // FO-12 (docs/358 §16): traffic and seasons lot effects, the pure part. No EA types: compiled into tools/selftest/farobj.
    // Nothing here is modelled: every case is live, wakes the lot or blocks its park (decision table in docs/358 §16.1).
    public static class FarTrafficCore
    {
        // FO-12 kind of the lot-manager timer that refused a park and has no named FO-6 model (FarObj.cs FmBlockClass): the
        // data for docs/358 §16.4 Q-T2 (model the snow angel, puddle and sculpture timers, or keep them ending the park).
        public const int KOther = 0, KPuddle = 1, KSnowAngel = 2, KSculpture = 3, KSeasonKick = 4, KVehicle = 5, kKinds = 6;
        public static readonly string[] KindNames = { "Other", "Puddle", "SnowAngel", "Sculpture", "SeasonKick", "Vehicle" };

        // type: the callback's declaring type (simple name, closures resolved); method: the callback's name.
        public static int KindOf(string type, string method)
        {
            if (type == null) return KOther;
            switch (type)
            {
                case "PuddleCallback": return KPuddle;          // PuddleManager.AddPuddle: evaporation, owner null [verified]
                case "SnowAngel": return KSnowAngel;            // OnFadeAlarmCallback: New -> Old -> puddle + destroy [verified]
                case "SculptureComponent": case "MeltedHeap": return KSculpture;  // ice sculpture melt stages [inferred from the names]
                case "Lot": return method == "ChangeSeason" ? KSeasonKick : KOther;  // MagicallyCleanUp's 1-min kick [verified]
            }
            return type.StartsWith("Car") || type.StartsWith("Boat") || type.EndsWith("Vehicle") || type.Contains("Bicycle") ? KVehicle : KOther;
        }

        // X5, vehicles (docs/350 §4.3). home: 0 = not known, 1 = the active household's home lot, 2 = another lot.
        // ownable: CarOwnable / BoatOwnable; npcGenerated: GeneratedOwnableForNpc. A vehicle homed at the household's home is
        // the household's; an ownable one that is not NPC-generated and has no home is of unknown scope, so household too.
        public static bool HouseholdVehicle(bool ownable, bool npcGenerated, int home)
        {
            return home == 1 || (ownable && !npcGenerated && home == 0);
        }
    }
}
