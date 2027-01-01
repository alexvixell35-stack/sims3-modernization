using System;
using System.Reflection;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // botstationpack (docs/12647), ON by default (EA bug). No tuning change, nothing new in a save.
    // Two slips in EA's Bot Making Station: StopScreenVFX disposes mContextSensitiveEffect but clears mScreenEffect again, so the field stays set after
    // the first use; ExportContent then sees it set and reads the name of mDesignSchematicsVFX, which is null. The export throws and the station is lost
    // when a household is packed with its furniture.
    // Here: the field is empty while EA's export runs and gets its value back afterwards (a station at work still needs it). Also repairs old saves.
    public static partial class Fixes
    {
        const int kBspdmlWould = 121198;  // exports that fail (off) / exports with the field put aside (on) / errors / spare
        static readonly FieldInfo sBspdmlContext = typeof(BotMakingStation).GetField("mContextSensitiveEffect", kInstAll);
        static readonly FieldInfo sBspdmlDesign = typeof(BotMakingStation).GetField("mDesignSchematicsVFX", kInstAll);

        static void ApplyBotStationPack()
        {
            if (sBspdmlContext == null || sBspdmlDesign == null) { AppliedLog().Add("botstationpack: not found: a VisualEffect field of BotMakingStation"); return; }
            Patch(typeof(BotMakingStation), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) },
                typeof(BspdmlHook), "ExportHook", "ExportOrig");
        }

        // The effect that was put aside, or null: nothing to do.
        static object BspdmlTake(object station)
        {
            int[] c = PatchCounters();
            try
            {
                object effect = sBspdmlContext.GetValue(station);
                if (effect == null) return null;
                if (!ShortcutOn("botstationpack"))
                {
                    if (sBspdmlDesign.GetValue(station) == null) c[kBspdmlWould]++;
                    return null;
                }
                sBspdmlContext.SetValue(station, null);
                c[kBspdmlWould + 1]++;
                return effect;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBspdmlWould + 2]++; return null; }
        }

        public class BspdmlHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                object effect = BspdmlTake(this);
                try { return ExportOrig(keys, ids, writer); }
                finally { if (effect != null) sBspdmlContext.SetValue(this, effect); }
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; } // receives BotMakingStation.ExportContent
        }
    }
}
