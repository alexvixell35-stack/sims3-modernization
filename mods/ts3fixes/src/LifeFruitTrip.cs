using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // lifefruittrip (docs/12649), ON by default (EA bug). No tuning change.
    // The extra days an elder got from Life Fruit are never written when a Sim is exported (trip, move, library copy), and coming home copies the empty value
    // over the good one. Here: the days go into the Sim's stream under a key of our own (only when above 0) and are set again after the import.
    // Nothing in EA's code takes days away, so a stream without the key (made without this fix) leaves the days at home as they are.
    // Without this mod the key is harmless: EA's reader looks entries up by the key it asks for and leaves the stream by its stored end position.
    public static partial class Fixes
    {
        const int kLftWould = 121218;  // days lost (off) / set after an import (on) / errors / written to a stream / kept at home, no key in the stream
        const uint kLftKey = 0x5EA1F2D7u;
        static readonly FieldInfo sLftDays = typeof(AgingState).GetField("ElderLifeSpanExtensionInSimDays", kInstAll);

        static void ApplyLifeFruitTrip()
        {
            if (sLftDays == null) { AppliedLog().Add("lifefruittrip: not found: AgingState.ElderLifeSpanExtensionInSimDays"); return; }
            // import and merge first: days are only written when they can be read again
            bool read = Patch(typeof(SimDescription), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(LftDescHook), "ImportHook", "ImportOrig");
            if (!read) return;
            Patch(typeof(AgingState), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(LftMergeHook), "MergeHook", "MergeOrig");
            Patch(typeof(SimDescription), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(LftDescHook), "ExportHook", "ExportOrig");
        }

        static float LftDays(SimDescription d) { return d == null || d.AgingState == null ? 0f : (float)sLftDays.GetValue(d.AgingState); }

        static void LftExported(SimDescription d, IPropertyStreamWriter writer)
        {
            try
            {
                float days = LftDays(d);
                if (!(days > 0f) || writer == null) return;
                if (!ShortcutOn("lifefruittrip")) { PatchCounters()[kLftWould]++; return; }
                writer.WriteFloat(kLftKey, days);
                PatchCounters()[kLftWould + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLftWould + 2]++; }
        }

        static void LftImported(SimDescription d, IPropertyStreamReader reader)
        {
            try
            {
                float days;
                if (d.AgingState == null || reader == null || !ShortcutOn("lifefruittrip") || !reader.ReadFloat(kLftKey, out days, 0f)) return;
                if (!(days > 0f) || float.IsInfinity(days)) return;
                sLftDays.SetValue(d.AgingState, days);
                PatchCounters()[kLftWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLftWould + 2]++; }
        }

        static void LftMerged(AgingState home, float had)
        {
            try
            {
                if (!(had > 0f) || (float)sLftDays.GetValue(home) > 0f) return;
                if (!ShortcutOn("lifefruittrip")) { PatchCounters()[kLftWould]++; return; }
                sLftDays.SetValue(home, had);
                PatchCounters()[kLftWould + 4]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLftWould + 2]++; }
        }

        public class LftDescHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                LftExported((SimDescription)(object)this, writer);
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; } // receives SimDescription.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                LftImported((SimDescription)(object)this, reader);
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; } // receives SimDescription.ImportContent
        }

        public class LftMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                float had = (float)sLftDays.GetValue(this);
                MergeOrig(importedDescription);
                LftMerged((AgingState)(object)this, had);
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives AgingState.MergeTravelInformation(SimDescription)
        }
    }
}
