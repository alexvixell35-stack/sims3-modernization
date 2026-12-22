using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dreammap (tuning kDreamMap, ON by default: restores EA's intent; docs/4502). The Future skill's "Digital Dreamer"
    // record of unique dreams (FutureSkill.DreamsHadMap) is per Sim again.
    //
    // [verified, decompiled FutureSkill, BedDreamPod] DreamsHadMap = new bool[148] is a field initializer, so it lives on the
    // Future skill prototype; FutureSkill.Clone only calls base.Clone (MemberwiseClone), so every Sim's Future skill shares
    // the prototype's array. UpdateUniqueDreamsHad(key) (BedDreamPod) marks a dream/outcome pair and counts
    // mUniqueDigitialDreams only when the pair was not marked yet: a pair any Sim has had is marked for every Sim, so later
    // Sims never count it and may never reach the challenge's knumUniqueDigitalDreams (50 of 48 dreams x 3 outcomes).
    // MergeTravelData copies the count back from the travel copy but not the map, so the home copy's map stops matching
    // its count after a trip.
    // Fix: (a) after EA's FutureSkill.Clone, the copy gets its own new bool[148]; (b) before EA's FutureSkill.OnLoadFixup,
    // migrate: a Sim with 0 unique dreams gets a fresh map (any mark it holds came from another Sim); a Sim with progress gets
    // its own copy of the map it has (marks cannot be told apart, so none are removed and no progress is lost); (c) after
    // EA's MergeTravelData, the map is copied from the travel copy along with the count. Applies to all Sims.
    //
    // Counters: [40620] clone fixed (own map), [40621] clone would (switch off: map shared), [40622] load: own copy given,
    // [40623] load: stale map reset (0 dreams, marks from others), [40624] load would (switch off: 0 dreams with marks from
    // others), [40625] travel map merged, [40626] errors.
    public static partial class Fixes
    {
        const int kDmCloneFixed = 40620, kDmCloneWould = 40621, kDmLoadCopied = 40622, kDmLoadReset = 40623, kDmLoadWould = 40624, kDmTravel = 40625, kDmErrors = 40626;
        const int kDmSize = 148;  // EA's new bool[148] (48 dreams x 3 outcomes, keys up to 147)

        static void ApplyDreamMap()
        {
            if (!ShortcutOn("dreammap")) return;
            Patch(typeof(FutureSkill), "Clone", null, typeof(DmHook), "CloneHook", "CloneOrig");
            Patch(typeof(FutureSkill), "OnLoadFixup", null, typeof(DmHook), "OnLoadFixupHook", "OnLoadFixupOrig");
            Patch(typeof(FutureSkill), "MergeTravelData", null, typeof(DmHook), "MergeTravelDataHook", "MergeTravelDataOrig");
        }

        // Pure (also used by the check): the map a loaded Future skill keeps. Never shorter than EA's size; a Sim with no
        // unique dreams starts clean; otherwise its marks are kept in its own array.
        internal static bool[] DmMigrate(bool[] map, int unique)
        {
            bool[] r = new bool[map != null && map.Length > kDmSize ? map.Length : kDmSize];
            if (unique > 0 && map != null) Array.Copy(map, r, map.Length);
            return r;
        }

        internal static bool DmAnyMark(bool[] map)
        {
            if (map == null) return false;
            foreach (bool b in map) if (b) return true;
            return false;
        }

        public class DmHook
        {
            public Skill CloneHook(SimDescription owner)
            {
                Skill r = CloneOrig(owner);
                FutureSkill f = r as FutureSkill;
                if (f == null) return r;
                int[] c = PatchCounters();
                try
                {
                    if (!ShortcutOn("dreammap")) { c[kDmCloneWould]++; return r; }
                    f.DreamsHadMap = new bool[kDmSize];
                    c[kDmCloneFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDmErrors]++; }
                return r;
            }
            public Skill CloneOrig(SimDescription owner) { return null; }  // the original

            public bool OnLoadFixupHook()
            {
                int[] c = PatchCounters();
                try
                {
                    FutureSkill f = (FutureSkill)(object)this;
                    bool stale = f.UniqueDigitalDream <= 0 && DmAnyMark(f.DreamsHadMap);
                    if (!ShortcutOn("dreammap")) { if (stale) c[kDmLoadWould]++; }
                    else
                    {
                        f.DreamsHadMap = DmMigrate(f.DreamsHadMap, f.UniqueDigitalDream);
                        c[stale ? kDmLoadReset : kDmLoadCopied]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDmErrors]++; }
                return OnLoadFixupOrig();
            }
            public bool OnLoadFixupOrig() { return false; }  // the original

            public void MergeTravelDataHook(Skill skill)
            {
                MergeTravelDataOrig(skill);
                FutureSkill from = skill as FutureSkill;
                if (from == null || from.DreamsHadMap == null) return;
                int[] c = PatchCounters();
                try
                {
                    if (!ShortcutOn("dreammap")) return;
                    FutureSkill f = (FutureSkill)(object)this;
                    f.DreamsHadMap = DmMigrate(from.DreamsHadMap, 1);  // own copy of the travel copy's marks, with its count
                    c[kDmTravel]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDmErrors]++; }
            }
            public void MergeTravelDataOrig(Skill skill) { }  // the original
        }

        // dreammap harness check (docs/4502). Read-only.
        //   result  one line "dreammap result (switch on|off): would clone 40621=, would load 40624=, fixed clone 40620=,
        //           load copied 40622=, load reset 40623=, travel 40625=, errors 40626=" (also to ts3native.log)
        //   run     rows of DmMigrate + live: Future skills in the world and how many share one map with another Sim.
        public static object DreamMapCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("dreammap");
            string counters = "would clone 40621=" + c[kDmCloneWould] + ", would load 40624=" + c[kDmLoadWould] + ", fixed clone 40620=" + c[kDmCloneFixed]
                + ", load copied 40622=" + c[kDmLoadCopied] + ", load reset 40623=" + c[kDmLoadReset] + ", travel 40625=" + c[kDmTravel] + ", errors 40626=" + c[kDmErrors];
            if (what == "result")
            {
                string line = "dreammap result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "dreammap <run|result>";
            bool[] m = new bool[kDmSize]; m[5] = true;
            bool rows = !DmAnyMark(DmMigrate(m, 0)) && DmMigrate(m, 1)[5] && !ReferenceEquals(DmMigrate(m, 1), m) && DmMigrate(null, 3).Length == kDmSize;
            Dictionary<object, int> seen = new Dictionary<object, int>();
            int skills = 0, shared = 0;
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                FutureSkill f = s != null && s.SkillManager != null ? s.SkillManager.GetElement(SkillNames.Future) as FutureSkill : null;
                if (f == null || f.DreamsHadMap == null) continue;
                skills++;
                int n; seen.TryGetValue(f.DreamsHadMap, out n);
                if (n > 0) shared++;
                seen[f.DreamsHadMap] = n + 1;
            }
            return "dreammap check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + skills + " Future skills, " + shared + " share a map with another Sim; " + counters;
        }
    }
}
