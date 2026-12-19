using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.UI.Hud;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Fixes
{
    // spoccultremove (tuning kSpOccultRemove, default off; docs/2107). EA bug [verified, decompiled StoryProgression]:
    // story progression scores an action by cloning the demographics, applying the action's UpdateDemographics and
    // reading how much the total error drops (Demographics.ScoreAction: score = (TotalError - newError) * multipliers -
    // friction, 0 when not above 0). The five "Decrease <occult> Population" actions (RemoveVampires, RemoveWerewolves,
    // RemoveWitches, RemoveFairies, RemoveMermaids) predict with SimCreationSpec.MakeFromSimDescription(sim), which copies
    // the Sim's occult flag, and never clear it: Modify(sim, spec) removes the occult Sim and adds it back as an occult.
    // The occult population demographic predicts no change, so the score is 0 (or a friction-sized crumb that the
    // 20%-of-best cut drops): the live tuning lists these actions under Decrease, but they practically never run, and an
    // occult share above the tuned curve is never brought down. EA's own siblings show the intent: every Add* action sets
    // the flag (simCreationSpec.IsVampire = true ...) and RemoveRoommate clears its flag (IsRoommate = false).
    // Same actions: IsValid only tests that a Sim was picked. The Sim can die, move or be cured during the round's
    // Sleep(0) yields; UpdateDemographics then passes a null spec to Modify (NullReferenceException in the demographic's
    // Remove, the task catches only ResetException) and Execute dereferences the missing Sim.
    // Fix (switch on): UpdateDemographics predicts the Sim without the occult (a gone Sim predicts nothing, as
    // RemoveRoommate does); IsValid also requires the Sim to exist, to still have the occult and not to be a played Sim.
    // Execute stays EA's. simler90's core mod keeps EA's bodies of these methods (checked on UPDATE242); NRaas
    // StoryProgression turns EA's service off, so these hooks never run with it. Related: occultoffworld (docs/2094) cleans
    // up an off-world vampire cure, which this makes reachable.
    // Counters 10150-10153 (fixes-10150, block 10150-10199): [10150] fixed predictions (on), [10151] EA predictions
    // (switch off), [10152] actions refused by IsValid (on: Sim gone, cured or played), [10153] errors.
    public static partial class Fixes
    {
        const int kSorFixed = 10150, kSorWould = 10151, kSorRefused = 10152, kSorErrors = 10153;
        static readonly string[] sSorNames = { "RemoveVampires", "RemoveWerewolves", "RemoveWitches", "RemoveFairies", "RemoveMermaids" };
        static readonly OccultTypes[] sSorTypes = { OccultTypes.Vampire, OccultTypes.Werewolf, OccultTypes.Witch, OccultTypes.Fairy, OccultTypes.Mermaid };
        static readonly Type[] sSorHooks = { typeof(SorVampHook), typeof(SorWolfHook), typeof(SorWitchHook), typeof(SorFairyHook), typeof(SorMermaidHook) };
        static readonly Dictionary<Type, int> sSorIndex = new Dictionary<Type, int>();
        static readonly FieldInfo[] sSorId = new FieldInfo[5];
        static string sSorWhy = "";

        static void ApplySpOccultRemove()
        {
            for (int i = 0; i < sSorNames.Length; i++)
            {
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression." + sSorNames[i]);
                FieldInfo f = t == null ? null : t.GetField("mSimDescriptionId", kInstAll);
                if (f == null || f.FieldType != typeof(ulong)) { sSorWhy += sSorNames[i] + " "; continue; }
                sSorIndex[t] = i;
                sSorId[i] = f;
                Patch(t, "UpdateDemographics", sSorHooks[i], "UpdHook", "UpdOrig");
                Patch(t, "IsValid", sSorHooks[i], "ValidHook", "ValidOrig");
            }
            if (sSorWhy.Length > 0) AppliedLog().Add("spoccultremove: not found: " + sSorWhy.Trim());
        }

        public static string SpOccultRemoveCheck(string what)
        {
            int[] c = PatchCounters();
            int hooks = 0;
            foreach (Type h in sSorHooks) hooks += EpSwapCount(h);
            return "spoccultremove " + what + ": hooks=" + hooks + "/10 switch=" + (ShortcutOn("spoccultremove") ? 1 : 0)
                + " fixed=" + c[kSorFixed] + " would=" + c[kSorWould] + " refused=" + c[kSorRefused] + " errors=" + c[kSorErrors]
                + (sSorWhy.Length > 0 ? " missing=" + sSorWhy.Trim() : "");
        }

        static void SorSetFlag(SimUtils.SimCreationSpec spec, OccultTypes t, bool v)
        {
            switch (t)
            {
                case OccultTypes.Vampire: spec.IsVampire = v; break;
                case OccultTypes.Werewolf: spec.IsWerewolf = v; break;
                case OccultTypes.Witch: spec.IsWitch = v; break;
                case OccultTypes.Fairy: spec.IsFairy = v; break;
                case OccultTypes.Mermaid: spec.IsMermaid = v; break;
            }
        }

        // True when the fix handled the prediction; false = run EA's body.
        static bool SorUpdate(object action, IEnumerable<Demographics.Demographic> demographics)
        {
            int i;
            if (action == null || !sSorIndex.TryGetValue(action.GetType(), out i)) return false;
            int[] c = PatchCounters();
            try
            {
                SimDescription sd = SimDescription.Find((ulong)sSorId[i].GetValue(action));
                int act = SpOccultRemoveCore.Predict(ShortcutOn("spoccultremove"), sd != null);
                if (act == SpOccultRemoveCore.kWould) { c[kSorWould]++; return false; }
                if (act == SpOccultRemoveCore.kNone) return true;
                foreach (Demographics.Demographic d in demographics)
                {
                    SimUtils.SimCreationSpec spec = SimUtils.SimCreationSpec.MakeFromSimDescription(sd);  // per demographic, as EA's Add* do
                    if (spec == null) continue;
                    SorSetFlag(spec, sSorTypes[i], SpOccultRemoveCore.PredictedFlag(true, true));
                    d.Modify(sd, spec);
                }
                c[kSorFixed]++;
                return true;
            }
            catch (Exception) { c[kSorErrors]++; return false; }
        }

        // EA's verdict in, the fixed verdict out.
        static bool SorValid(object action, bool ea)
        {
            int i;
            if (!ea || action == null || !ShortcutOn("spoccultremove") || !sSorIndex.TryGetValue(action.GetType(), out i)) return ea;
            try
            {
                SimDescription sd = SimDescription.Find((ulong)sSorId[i].GetValue(action));
                bool has = sd != null && sd.OccultManager != null && sd.OccultManager.HasOccultType(sSorTypes[i]);
                bool ok = SpOccultRemoveCore.Valid(true, true, sd != null, has, sd != null && IsPlayerDesc(sd));
                if (!ok) PatchCounters()[kSorRefused]++;
                return ok;
            }
            catch (Exception) { PatchCounters()[kSorErrors]++; return ea; }
        }

        public class SorVampHook
        {
            public void UpdHook(IEnumerable<Demographics.Demographic> demographics) { if (!SorUpdate(this, demographics)) UpdOrig(demographics); }
            public void UpdOrig(IEnumerable<Demographics.Demographic> demographics) { } // receives RemoveVampires.UpdateDemographics
            public bool ValidHook() { return SorValid(this, ValidOrig()); }
            public bool ValidOrig() { return false; } // receives RemoveVampires.IsValid
        }

        public class SorWolfHook
        {
            public void UpdHook(IEnumerable<Demographics.Demographic> demographics) { if (!SorUpdate(this, demographics)) UpdOrig(demographics); }
            public void UpdOrig(IEnumerable<Demographics.Demographic> demographics) { } // receives RemoveWerewolves.UpdateDemographics
            public bool ValidHook() { return SorValid(this, ValidOrig()); }
            public bool ValidOrig() { return false; } // receives RemoveWerewolves.IsValid
        }

        public class SorWitchHook
        {
            public void UpdHook(IEnumerable<Demographics.Demographic> demographics) { if (!SorUpdate(this, demographics)) UpdOrig(demographics); }
            public void UpdOrig(IEnumerable<Demographics.Demographic> demographics) { } // receives RemoveWitches.UpdateDemographics
            public bool ValidHook() { return SorValid(this, ValidOrig()); }
            public bool ValidOrig() { return false; } // receives RemoveWitches.IsValid
        }

        public class SorFairyHook
        {
            public void UpdHook(IEnumerable<Demographics.Demographic> demographics) { if (!SorUpdate(this, demographics)) UpdOrig(demographics); }
            public void UpdOrig(IEnumerable<Demographics.Demographic> demographics) { } // receives RemoveFairies.UpdateDemographics
            public bool ValidHook() { return SorValid(this, ValidOrig()); }
            public bool ValidOrig() { return false; } // receives RemoveFairies.IsValid
        }

        public class SorMermaidHook
        {
            public void UpdHook(IEnumerable<Demographics.Demographic> demographics) { if (!SorUpdate(this, demographics)) UpdOrig(demographics); }
            public void UpdOrig(IEnumerable<Demographics.Demographic> demographics) { } // receives RemoveMermaids.UpdateDemographics
            public bool ValidHook() { return SorValid(this, ValidOrig()); }
            public bool ValidOrig() { return false; } // receives RemoveMermaids.IsValid
        }
    }
}
