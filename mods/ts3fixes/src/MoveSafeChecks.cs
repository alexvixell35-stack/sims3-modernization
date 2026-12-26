namespace Ts3Fixes
{
    // Harness checks of MoveSafe.cs (docs/12485). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static object MsfReport(string name, string what, bool hooks, int would)
        {
            int[] c = PatchCounters();
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            string counters = "would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "hooks " + hooks + "; verdict: " + (hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object MoveBoardPocketsCheck(string what) { return MsfReport("moveboardpockets", what, sMbpSwaps == 1, kMbpWould); }
        public static object MoveRoommateCheck(string what) { return MsfReport("moveroommate", what, sMbpSwaps == 1 && sMrmSwaps == 1, kMrmWould); }
        public static object MoveGraveWarnCheck(string what) { return MsfReport("movegravewarn", what, sMrmSwaps == 1, kMgwWould); }
        public static object MoveSaveNameCheck(string what) { return MsfReport("movesavename", what, sMsnSwaps == 1, kMsnWould); }
        public static object MoveOwnedLotCheck(string what) { return MsfReport("moveownedlot", what, sMolSwaps == 1, kMolWould); }
        public static object EvictBulldozeCheckCheck(string what) { return MsfReport("evictbulldozecheck", what, sEbcSwaps == 1, kEbcWould); }
        public static object CancelPlaceTypeCheck(string what) { return MsfReport("cancelplacetype", what, sCptSwaps == 1, kCptWould); }
        public static object CancelDormMoveCheck(string what) { return MsfReport("canceldormmove", what, sCdmSwaps == 2, kCdmWould); }
    }
}
