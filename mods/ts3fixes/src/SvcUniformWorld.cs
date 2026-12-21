using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // svcuniformworld (tuning kSvcUniformWorld, off by default; docs/2161). EA bug fix: in Egypt, China and France the
    // repairman, burglar, pizza delivery, social worker (child protection), resort staff and (France only) the maid keep
    // their everyday clothes instead of their uniform.
    //
    // [verified, decompiled] ServiceNPCSpecifications.SetLocaleSpecificOutfitMap stores uniforms[world] = {male, female}
    // for Egypt, China and France even when both outfit columns are empty (its XOR check only skips half-filled rows).
    // TryGetUniform then finds the world key, reads an empty name and returns false; it falls back to Uniforms[-1] (the
    // default outfits) only when the key is missing. Service.cs gives no uniform when TryGetUniform fails.
    //
    // Fix (no method swap, data only): at world load, after EA's GameplayInitializers parsed the specifications, the Egypt,
    // China and France entries with both names empty are removed from each spec's Uniforms (SuwCore.Drop), so EA's own
    // Uniforms[-1] fallback applies. The Bartender is skipped (EA special-cases its vacation product version). A spec
    // without both default outfits is left alone. Any surprise (field missing, other types, no data): nothing is changed
    // and it is logged once. The parse runs again at every world start (CollapseServices at shutdown), so this runs at every
    // world load; switch off: EA's data stays as parsed. Only the outfit picked at spawn changes: Sims already spawned keep
    // what they wear until they are dressed again. No Sim and no save data change.
    // Counters: [11050] world entries removed, [11051] specs changed, [11052] surprises (nothing changed), [11053] errors,
    // [16182] entries that would be removed (switch off, read-only, nothing changed).
    public static partial class Fixes
    {
        static bool sSuwLogged;

        internal static void SvcUniformWorldWorldLoad()
        {
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("svcuniformworld");
                string why = SuwRun(c, on);  // off: read-only, counts would-fix [16182], nothing removed
                if (why == null) return;
                c[11052]++;
                if (!sSuwLogged) { sSuwLogged = true; AppliedLog().Add("svcuniformworld: left alone: " + why); }
            }
            catch (Exception) { c[11053]++; }
        }

        // Returns null when done, else why nothing was changed. Every entry is checked before the first removal.
        static string SuwRun(int[] c, bool apply)
        {
            FieldInfo specsField = typeof(ServiceNPCSpecifications).GetField("sServiceSpecifications", BindingFlags.Static | BindingFlags.NonPublic);
            if (specsField == null) return "field sServiceSpecifications not found";
            IDictionary specs = specsField.GetValue(null) as IDictionary;
            if (specs == null || specs.Count == 0) return "specifications not parsed";
            FieldInfo uniField = null;
            List<string> npcs = new List<string>();
            List<Dictionary<int, string[]>> maps = new List<Dictionary<int, string[]>>();
            foreach (DictionaryEntry e in specs)
            {
                if (e.Value == null) return "null spec";
                if (uniField == null) uniField = e.Value.GetType().GetField("Uniforms", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (uniField == null) return "field Uniforms not found";
                Dictionary<int, string[]> map = uniField.GetValue(e.Value) as Dictionary<int, string[]>;
                if (map == null) return "Uniforms of " + e.Key + " not a Dictionary<int, string[]>";
                foreach (string[] names in map.Values)
                    if (names == null || names.Length != 2) return "Uniforms of " + e.Key + " not {male, female}";
                npcs.Add(e.Key as string);
                maps.Add(map);
            }
            int removed = 0, changed = 0;
            List<int> drop = new List<int>(3);
            for (int i = 0; i < maps.Count; i++)
            {
                Dictionary<int, string[]> map = maps[i];
                string[] def;
                bool present = map.TryGetValue(SuwCore.kDefault, out def);
                if (!SuwCore.HasDefault(present, present ? def.Length : 0, present ? def[0] : null, present ? def[1] : null)) continue;
                drop.Clear();
                foreach (KeyValuePair<int, string[]> kv in map)
                    if (SuwCore.Drop(npcs[i], kv.Key, kv.Value[0], kv.Value[1])) drop.Add(kv.Key);
                if (!apply) { removed += drop.Count; continue; }
                foreach (int w in drop) map.Remove(w);  // the spec is a struct, but Uniforms is the same Dictionary object TryGetUniform reads
                removed += drop.Count;
                if (drop.Count > 0) changed++;
            }
            if (!apply) { c[16182] += removed; return null; }
            c[11050] += removed;
            c[11051] += changed;
            return null;
        }
    }
}
