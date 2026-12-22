namespace Ts3Fixes
{
    // Harness checks of WriterWork.cs (docs/10101). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NovelkeepcurrentCheck(string what) { return WwkCheck("novelkeepcurrent", what, kWwkKeep); }
        public static object ScreenplaynojobCheck(string what) { return WwkCheck("screenplaynojob", what, kWwkJob); }
        public static object GenrecountCheck(string what) { return WwkCheck("genrecount", what, kWwkGenre); }
        public static object NovelgoesonCheck(string what) { return WwkCheck("novelgoeson", what, kWwkOn); }

        // would / fixed / errors are three slots in a row
        static object WwkCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WwkOpen(Sims3.Gameplay.Objects.BookData.BookGenres.Comic, new Sims3.Gameplay.Objects.WrittenBookData(), null) == null && WwkOpen(Sims3.Gameplay.Objects.BookData.BookGenres.Fiction, null, new Sims3.Gameplay.Objects.WrittenBookData()) == null && WwkOpen(Sims3.Gameplay.Objects.BookData.BookGenres.Fiction, new Sims3.Gameplay.Objects.WrittenBookData(), null) != null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
