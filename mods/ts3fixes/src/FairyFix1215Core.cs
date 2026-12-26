namespace Ts3Fixes
{
    // Game-independent rules of FairyFix1215.cs (docs/2059). Self-check: tools/selftest/fryfix1215.
    public static class FairyFix1215Core
    {
        // fairygiftweights: true when the live weights differ from the load-time pristine ones (a zero written earlier this session)
        public static bool Differs(float[] live, float[] pristine)
        {
            if (live == null || pristine == null || live.Length != pristine.Length) return false;
            for (int i = 0; i < live.Length; i++) if (live[i] != pristine[i]) return true;
            return false;
        }

        // fairypartymood: a Sim leaving the house that was no guest gets no mood entry; one that had an entry keeps its old value.
        // Returns 0 leave the entry, 1 remove it, 2 put the old value back.
        public static int Undo(bool guest, bool hadEntry)
        {
            if (guest) return 0;
            return hadEntry ? 2 : 1;
        }
    }
}
