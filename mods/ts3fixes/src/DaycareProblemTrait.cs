using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // daycareproblemtrait (tuning kDaycareProblemTrait, ON by default, restores EA intent; docs/2912).
    //
    // [verified, decompiled DaycareChildManagerProblemChild / TraitManager.AddElement / Trait.Fixup; trait and social XML read] The
    // Daycare "problem child" event adds TraitNames.DaycareProblemChildHiddenTrait (ctor, AddHiddenElement) and removes it when solved
    // (RemoveProblemChildMotivesAndTraits, RemoveElement). The social data use it: Argue's AutonomousTraitsEncourage lists it, and
    // social rules test it (Trait y="DaycareProblemChildHiddenTrait"). The trait XML has no row for it, so GetTraitFromDictionary returns
    // null, AddElement returns false and the child never carries the trait: the tuned push to argue never happens.
    // Fix: at app startup (and each world load) a hidden entry for this guid is put into the TraitManager dictionary's own table (the
    // master; GetTraitFromDictionary only hands out clones), built with EA's public Trait ctor the way ParseTraitData builds a hidden row
    // with empty columns: no name text, no icon, no commodity, no listener, CasGroup None, AgeSpeciesVisible None, occults "All",
    // BaseGame. EA's own AddHiddenElement / RemoveElement then work. A switch turned off at runtime takes the entry out again (repro).
    // A saved trait without the entry (mod removed) is dropped by EA's Trait.Fixup -> RemoveElement, so the save stays loadable.
    // All Sims (an EA bug fix; no teleport, fake or save format change).
    //
    // Counters: [30690] entry registered, [30691] would (switch off: entry absent or taken out), [30692] errors.
    // Check: DaycareProblemTraitChecks.cs.
    public static partial class Fixes
    {
        const int kDptRegistered = 30690, kDptWould = 30691, kDptErrors = 30692;
        static readonly FieldInfo sDptDict = typeof(GenericManager<TraitNames, Trait, Trait>).GetField("sDictionary", BindingFlags.Static | BindingFlags.NonPublic);
        static Trait sDptOurs;
        static bool sDptInstalled;

        static void ApplyDaycareProblemTrait()
        {
            if (!ShortcutOn("daycareproblemtrait")) return;
            if (sDptDict == null) { AppliedLog().Add("daycareproblemtrait: trait dictionary not found, not applied"); return; }
            sDptInstalled = true;
            DaycareProblemTraitSync();
            World.OnWorldLoadFinishedEventHandler += delegate { try { DaycareProblemTraitSync(); } catch (Exception) { } };
        }

        // Pure (also used by the check): 1 = register, -1 = take ours out, 2 = would (off, none there), 0 = nothing.
        internal static int DptAction(bool on, bool present, bool ours)
        {
            if (on) return present ? 0 : 1;
            if (present && ours) return -1;
            return present ? 0 : 2;
        }

        internal static Trait DptBuild()
        {
            return new Trait(TraitNames.DaycareProblemChildHiddenTrait, "DaycareProblemChildHiddenTrait", "", "", ProductVersion.BaseGame, CASAGSAvailabilityFlags.None,
                (OccultTypes)uint.MaxValue, null, 0, 0f, TraitGroup.None, CommodityKind.None, null, null, null, null, null, "", false, 0, "", "", "", "", "", "",
                null, null, TraitTipsManager.TraitTipCounterIndex.Invalid, new string[4], false, LifetimeRewardCategories.Other, false,
                TraitReinforcementAxis.Undefined, 0f, TraitNames.Unknown, "", 0, 0f, false, false, TraitChipName.Undefined);
        }

        // The dictionary entry follows the runtime switch (also called by the forced repro). Returns 1 when it changed.
        public static int DaycareProblemTraitSync()
        {
            if (!sDptInstalled) return 0;
            int[] c = PatchCounters();
            try
            {
                IDictionary d = sDptDict.GetValue(null) as IDictionary;
                if (d == null) { c[kDptErrors]++; return 0; }
                object key = (ulong)TraitNames.DaycareProblemChildHiddenTrait; // GenericManager.sDictionary is Dictionary<ulong, Trait>
                object cur = d.Contains(key) ? d[key] : null;
                int act = DptAction(ShortcutOn("daycareproblemtrait"), cur != null, cur != null && object.ReferenceEquals(cur, sDptOurs));
                if (act == 1)
                {
                    Trait t = DptBuild();
                    d[key] = t;
                    sDptOurs = t;
                    c[kDptRegistered]++;
                    return 1;
                }
                if (act == -1) { d.Remove(key); sDptOurs = null; c[kDptWould]++; return 1; }
                if (act == 2) c[kDptWould]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDptErrors]++; }
            return 0;
        }
    }
}
