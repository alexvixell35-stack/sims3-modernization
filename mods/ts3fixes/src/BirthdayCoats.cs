using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Birthdays and coats (docs/11300). One switch, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   ageupouterwear  [100000-100002] the coats of a Sim grow with him instead of being thrown away
    public static partial class Fixes
    {
        const int kBcoCoat = 100000;
        const BindingFlags kBcoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BcoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BcoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BcoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BcoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sBcoKinds = typeof(SimBuilderTask).GetField("kCategoriesToRebuildDuringAgeUp", kBcoAll), sBcoSim = typeof(SimBuilderTask).GetField("SimDescription", kBcoAll);

        static void ApplyBirthdayCoats()
        {
            if (ShortcutOn("ageupouterwear") && BcoHave("ageupouterwear", sBcoKinds, "SimBuilderTask.kCategoriesToRebuildDuringAgeUp") && BcoHave("ageupouterwear", sBcoSim, "SimBuilderTask.SimDescription"))
                Patch(typeof(AgingState), "StartSimBuilderTask", new Type[] { typeof(bool) }, typeof(BcoStartHook), "StartHook", "StartOrig");
        }

        // The kinds of clothes to rebuild, with the coats; null: they are in the list already. Also used by the check.
        internal static OutfitCategories[] BcoWith(OutfitCategories[] kinds)
        {
            if (kinds == null || Array.IndexOf(kinds, OutfitCategories.Outerwear) >= 0) return null;
            OutfitCategories[] r = new OutfitCategories[kinds.Length + 1];
            Array.Copy(kinds, r, kinds.Length);
            r[kinds.Length] = OutfitCategories.Outerwear;
            return r;
        }

        internal static bool BcoRows()
        {
            OutfitCategories[] r = BcoWith(new OutfitCategories[] { OutfitCategories.Naked, OutfitCategories.Everyday });
            return r != null && r.Length == 3 && r[1] == OutfitCategories.Everyday && r[2] == OutfitCategories.Outerwear && BcoWith(r) == null && BcoWith(null) == null;
        }

        public class BcoStartHook
        {
            // The list belongs to the task and is read in the task's own run, after its first pause, so it can be set here.
            public object StartHook(bool agingDown)
            {
                object task = StartOrig(agingDown);
                try
                {
                    SimDescription d = task != null ? sBcoSim.GetValue(task) as SimDescription : null;
                    if (d == null || !d.IsHuman || d.GetOutfitCount(OutfitCategories.Outerwear) == 0) return task;  // no coat yet: EA makes one when it gets cold
                    OutfitCategories[] kinds = BcoWith((OutfitCategories[])sBcoKinds.GetValue(task));
                    if (kinds == null || !BcoTry("ageupouterwear", kBcoCoat)) return task;
                    sBcoKinds.SetValue(task, kinds);
                    BcoDone(sBcoKinds.GetValue(task) == kinds, kBcoCoat);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBcoCoat + 2]++; }
                return task;
            }
            public object StartOrig(bool agingDown) { return null; }
        }
    }
}
