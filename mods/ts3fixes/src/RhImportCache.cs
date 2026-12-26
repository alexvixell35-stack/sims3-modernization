using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rhimportcache (docs/692 §7, game-start frame, switch ON since the 2026-12-03 import; same result as EA). [verified decompiled, measured]
    // A new game from a world file runs EA's CharacterImportOnGameLoad.PostWorldInitializerStartup in one call: every
    // student of the world's character table is enrolled (EnrollSimInAcademicCareer -> AcademicCareer.Initialize ->
    // CreateCoursesSchedule), and each course asks Occupation.InitializeBaseJobCreationSpec for a rabbit hole, which calls
    // RabbitHole.GetRabbitHolesOfType: a world query of every RabbitHole (Queries.GetObjects<RabbitHole>), copied and
    // filtered by Guid. Sims University: about 4-6 queries per student in the same frame (s940 base arm: the largest
    // leaf of the import frames, 10 of 51 stall samples). The import creates Sims, outfits and inventory objects, never a
    // rabbit hole, so every one of those queries returns the same objects in the same order.
    // With the switch on, while EA's own flag CharacterImportOnGameLoad.sbIsCharacterImportOnGameLoadInProgress is set,
    // the first GetRabbitHolesOfType takes the query once and the later calls copy that array and filter it with EA's
    // own loop (new list per call, so callers that remove or shuffle get their own list, as with EA). The array is
    // retaken when one of its rabbit holes was destroyed, and dropped by the first call after the import and at world
    // quit. Outside the import: rhtypeindex (RhTypeIndex.cs, docs/3903), EA's call when that is off. rhimportcacheverify (diagnostic) also runs EA's query on every
    // cached call and returns EA's list when they differ (counted).
    // Counters: [5220] calls served from the cached array, [5221] queries taken (cache fills), [5222] verify mismatches,
    // [5223] import calls with the switch off, [5224] errors, [5225] import calls (both arms), [5226] microseconds in
    // import calls (both arms: the off/on measure), [5227] largest single import call in microseconds.
    public static partial class Fixes
    {
        static readonly int kSwRhImportCache = SwSlot("rhimportcache");
        static readonly int kSwRhImportVerify = SwSlot("rhimportcacheverify");
        static RabbitHole[] sRhAll;
        static StopWatch sRhWatch;

        static void ApplyRhImportCache()
        {
            // the hook is callcensus's (CallCensus.cs CcStatic.Holes): one swap of RabbitHole.GetRabbitHolesOfType
            World.OnWorldQuitEventHandler += delegate { sRhAll = null; };
        }

        static bool RhImporting()
        {
            try { return sTnImporting != null && (bool)sTnImporting.GetValue(null); }
            catch (Exception) { return false; }
        }

        // From CcStatic.Holes in place of EA's body.
        internal static List<RabbitHole> RhHolesOfType(RabbitHoleType type)
        {
            if (!RhImporting()) { sRhAll = null; return RhtLive(type); } // rhtypeindex (RhTypeIndex.cs, docs/3903): live-play type index, EA's query when off
            int[] c = PatchCounters();
            if (sRhWatch == null) { sRhWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); if (sRhWatch != null) sRhWatch.Start(); }
            uint t0 = sRhWatch == null ? 0 : sRhWatch.GetElapsedTime();
            try
            {
                if (!SwOn(kSwRhImportCache)) { c[5223]++; return CcStatic.HolesOrig(type); }
                List<RabbitHole> list = RhFromCache(type, c);
                if (list == null) return CcStatic.HolesOrig(type);
                if (SwOn(kSwRhImportVerify))
                {
                    List<RabbitHole> ea = CcStatic.HolesOrig(type);
                    if (!RhSame(list, ea)) { c[5222]++; return ea; }
                }
                return list;
            }
            finally
            {
                c[5225]++;
                if (sRhWatch != null)
                {
                    uint us = unchecked(sRhWatch.GetElapsedTime() - t0);
                    c[5226] += (int)us;
                    if ((int)us > c[5227]) c[5227] = (int)us;
                }
            }
        }

        static List<RabbitHole> RhFromCache(RabbitHoleType type, int[] c)
        {
            try
            {
                if (sRhAll == null || RhAnyGone(sRhAll)) { sRhAll = Sims3.Gameplay.Queries.GetObjects<RabbitHole>(); c[5221]++; }
                else c[5220]++;
                // EA's body (RabbitHole.GetRabbitHolesOfType) on the cached array: same list, same order
                List<RabbitHole> list = new List<RabbitHole>(sRhAll);
                int i = 0;
                while (i < list.Count)
                {
                    if (list[i].Guid != type && type != RabbitHoleType.Any) list.RemoveAt(i);
                    else i++;
                }
                return list;
            }
            catch (Exception) { c[5224]++; sRhAll = null; return null; }
        }

        static bool RhAnyGone(RabbitHole[] all)
        {
            foreach (RabbitHole rh in all) if (rh == null || rh.HasBeenDestroyed) return true;
            return false;
        }

        static bool RhSame(List<RabbitHole> a, List<RabbitHole> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }
    }
}
