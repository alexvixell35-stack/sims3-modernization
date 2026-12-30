namespace Ts3Agent
{
    // Pure rule of pet_break (PetHandlers.cs), no game types: tools/selftest/petbreak.
    public static class PetBreakRules
    {
        // Test tooling refuses household Sims; the one exception is the pet this run adopted itself (pet_adopt active:true), so the repro has a pet to break.
        // seenThen/seenNow: the SimDescription object at adopt time and now; a reload or another world makes new objects. null = break it.
        public static string Refusal(ulong recorded, object seenThen, ulong asked, object seenNow, bool isPet, bool inActiveHousehold)
        {
            if (recorded == 0 || seenThen == null) return "no pet recorded: run pet_adopt {active: true} first";
            if (asked != recorded) return "not the pet this run adopted";
            if (seenNow == null) return "the recorded pet is not found (unknown scope)";
            if (!object.ReferenceEquals(seenThen, seenNow)) return "another world or a reloaded session";
            if (!isPet) return "not a pet";
            if (!inActiveHousehold) return "not in the active household (unknown scope)";
            return null;
        }
    }
}
