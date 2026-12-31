using System;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // samplecollector (docs/12653), ON by default (EA bug). No tuning change.
    // A sample whose collector was not found on one trip has none any more, EA then leaves the collector's key out of the stream, and the next import counts
    // the missing key as a failure: the sample is destroyed. EA has a tooltip text for a sample without a collector, so the state is meant to be allowed.
    // Here the key is written as 0, which EA's import reads as "no collector".
    public static partial class Fixes
    {
        const int kSmpColWould = 121310;  // samples written without the key (off) / with it (on) / errors

        static void ApplySampleCollector()
        {
            Patch(typeof(ScientificSample), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SmpColHook), "ExportHook", "ExportOrig");
        }

        public class SmpColHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    if (((ScientificSample)(object)this).Creator != null) return r;
                    if (!ShortcutOn("samplecollector")) { PatchCounters()[kSmpColWould]++; return r; }
                    r &= writer.WriteUint64(245597086u, 0uL);  // EA's key of the collector's id
                    PatchCounters()[kSmpColWould + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmpColWould + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; } // receives ScientificSample.ExportContent
        }
    }
}
