// Item id check (docs/12392 section 14): do items in a shared family inventory keep their object id over a load. Pure part.
using System.Collections.Generic;

namespace Ts3Fixes
{
    public static class ItemIdCore
    {
        public const int kMinItems = 3, kControl = 3;

        // kept = same id and same class; fresh = an id that was not there, of a class that was
        public static void Compare(List<ulong> was, List<string> wasClass, List<ulong> now, List<string> nowClass, out int kept, out int fresh)
        {
            kept = 0; fresh = 0;
            for (int i = 0; i < now.Count; i++)
            {
                int at = was.IndexOf(now[i]);
                if (at >= 0) { if (wasClass[at] == nowClass[i]) kept++; }
                else if (wasClass.Contains(nowClass[i])) fresh++;
            }
        }

        // both "ids" answers are valid measurements; everything else is no answer and fails the job
        public static string Verdict(int items, int kept, int fresh, int control, bool reloaded)
        {
            if (items < kMinItems) return "no answer (no list)";
            if (!reloaded) return "no answer (world was not loaded again)";
            if (control != kControl) return "no answer (control ids changed)";
            if (kept == items) return "ids stable";
            if (kept + fresh >= items) return "ids changed";
            return "no answer (items gone)";
        }
    }
}
