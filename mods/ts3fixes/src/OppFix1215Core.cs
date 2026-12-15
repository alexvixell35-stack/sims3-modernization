using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of OppFix1215.cs (docs/2060). Self-check: tools/selftest/oppfix1215.
    public static class OppFix1215Core
    {
        // oppshareditems: a private copy of a required-items list (each item copied by `clone`), or null when there is nothing to copy.
        public static List<T> OwnList<T>(List<T> shared, Converter<T, T> clone)
        {
            if (shared == null) return null;
            List<T> own = new List<T>(shared.Count);
            foreach (T t in shared) own.Add(t == null ? t : clone(t));
            return own;
        }
    }
}
