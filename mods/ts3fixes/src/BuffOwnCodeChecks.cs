using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // Harness checks of BuffOwnCode.cs (docs/12567). "apply" puts EA's entry back and exchanges it again as the switch says now.
    public static partial class Fixes
    {
        static string BocCheck(string sw, BuffNames name, int slot, string what)
        {
            if (what == "apply")
            {
                BocBack((ulong)name);
                BocSwap(sw, name, slot);
                return sw + " applied: " + BuffManager.BuffDictionary[(ulong)name].mBuff.GetType().Name;
            }
            if (what != "result") return sw + " <apply|result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object SlobnotdisgustedCheck(string what) { return BocCheck("slobnotdisgusted", BuffNames.Disgusted, kSndSlot, what); }

        public static object NewlywedpiningCheck(string what) { return BocCheck("newlywedpining", BuffNames.MyLove, kNwpSlot, what); }
    }
}
