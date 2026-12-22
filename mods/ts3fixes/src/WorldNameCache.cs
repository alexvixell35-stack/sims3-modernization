using System;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3901, switch worldnamecache (tuning kWorldNameCache, default ON; performance).
    // [verified, decompiled SimIFace GameUtils] GameUtils.GetCurrentWorld() and GetCurrentWorldType() ask the native side
    // (gGameUtils.GetCurrentWorldName / GetCurrentWorldType, an interface call into ScriptCore and an icall) on every call.
    // 363 + 56 call sites; IsOnVacation goes through GetCurrentWorldType. The hottest: Autonomy.CheckAvailability asks both
    // for every interaction with a world restriction on every autonomy pair, plus Occupation.IsWorkHour,
    // MetaAutonomyManager.GetTuning, RoleData.GetDataForCurrentWorld and the map tag icons.
    // The answer cannot change between the end of a world load and the world quit: travel, a new game and Edit Town's
    // world switch all quit the world first. The hooks keep the first native answer of a world session and return it
    // until World.OnWorldQuit; before the first OnWorldLoadFinished of a session (load, main menu, CAS from the menu) EA's
    // call runs. EA's cheat CheatOverrideCurrentWorld is still read first on every call, so the debug override works.
    // Shared lifecycle with WorldContentFlags (docs/3201): the same world load / quit events; world facts that never change
    // inside a session need no build-mode invalidation.
    // Counters: [37008] calls given to EA's method in a session (runtime switch off: would), [37009] answers from the
    // cache (fixed), [37010] errors (EA's method ran), [37011] native reads that filled the cache, [37012] check
    // mismatches (cache against a fresh native read), [37013] sessions started. 37014-37015 spare.
    public static partial class Fixes
    {
        const int kWncWould = 37008, kWncFixed = 37009, kWncErrors = 37010, kWncFills = 37011, kWncMismatch = 37012, kWncSessions = 37013;
        static readonly int kSwWnc = SwSlot("worldnamecache");
        static bool sWncReady, sWncHaveName, sWncHaveType;
        static WorldName sWncName;
        static WorldType sWncType;

        static void ApplyWorldNameCache()
        {
            if (!ShortcutOn("worldnamecache")) return;
            bool a = Patch(typeof(GameUtils), "GetCurrentWorld", Type.EmptyTypes, typeof(WncHook), "NameHook", "NameOrig");
            bool b = Patch(typeof(GameUtils), "GetCurrentWorldType", Type.EmptyTypes, typeof(WncHook), "TypeHook", "TypeOrig");
            if (!a && !b) return;
            World.OnWorldLoadFinishedEventHandler += WncLoaded;
            World.OnWorldQuitEventHandler += WncQuit;
            // ApplyTuned may run inside the first world load's own OnWorldLoadFinished (handlers added now miss it)
            try { if (GameStates.IsInWorld()) WncLoaded(null, null); } catch (Exception) { }
        }

        static void WncLoaded(object sender, EventArgs e)
        {
            sWncHaveName = false; sWncHaveType = false;
            sWncReady = true;
            PatchCounters()[kWncSessions]++;
        }

        static void WncQuit(object sender, EventArgs e) { sWncReady = false; sWncHaveName = false; sWncHaveType = false; }

        // Pure: may this call use the session cache? (the order of the hook's tests)
        internal static bool WncUse(bool cheatOverride, bool ready, bool on) { return !cheatOverride && ready && on; }

        public static class WncHook
        {
            public static WorldName NameHook()
            {
                bool cheat = GameUtils.CheatOverrideCurrentWorld != WorldName.Undefined;
                if (cheat || !sWncReady) return NameOrig();
                int[] c = PatchCounters();
                if (!SwOn(kSwWnc)) { c[kWncWould]++; return NameOrig(); }
                if (sWncHaveName) { c[kWncFixed]++; return sWncName; }
                try
                {
                    WorldName n = NameOrig();
                    sWncName = n; sWncHaveName = true;
                    c[kWncFills]++;
                    return n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWncErrors]++; return NameOrig(); }
            }
            public static WorldName NameOrig() { return WorldName.Undefined; } // receives GameUtils.GetCurrentWorld's body

            public static WorldType TypeHook()
            {
                bool cheat = GameUtils.CheatOverrideCurrentWorld != WorldName.Undefined;
                if (cheat || !sWncReady) return TypeOrig();
                int[] c = PatchCounters();
                if (!SwOn(kSwWnc)) { c[kWncWould]++; return TypeOrig(); }
                if (sWncHaveType) { c[kWncFixed]++; return sWncType; }
                try
                {
                    WorldType t = TypeOrig();
                    sWncType = t; sWncHaveType = true;
                    c[kWncFills]++;
                    return t;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWncErrors]++; return TypeOrig(); }
            }
            public static WorldType TypeOrig() { return WorldType.Undefined; } // receives GameUtils.GetCurrentWorldType's body
        }

        // WorldNameCheck (repro worldnamecache-force, docs/3901):
        //   run     the use rule (cheat override first, then session, then switch) and the state
        //   force   GameUtils.GetCurrentWorld + GetCurrentWorldType + IsOnVacation, 3000 rounds, timed; every answer is
        //           compared with the native answer read through the original body (same in both arms = sane). Line
        //           "worldname force (switch on|off): calls <n>, us <t>, world <name>/<type>, would +<a>, fixed +<b>,
        //           errors +<e>, mismatches <m>; verdict: BROKEN|FIXED|NOBUG"
        //   result  "worldname result (switch on|off): would 37008=, fixed 37009=, errors 37010=, fills 37011=,
        //           mismatches 37012=, sessions 37013=" (also to ts3native.log)
        public static object WorldNameCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("worldnamecache");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37008=" + c[kWncWould] + ", fixed 37009=" + c[kWncFixed] + ", errors 37010=" + c[kWncErrors] + ", fills 37011=" + c[kWncFills]
                + ", mismatches 37012=" + c[kWncMismatch] + ", sessions 37013=" + c[kWncSessions];
            if (what == "result") { string line = "worldname result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = WncUse(false, true, true) && !WncUse(true, true, true) && !WncUse(false, false, true) && !WncUse(false, true, false);
                return "worldname check " + sw + ": rows=" + rows + ", ready " + sWncReady + ", cached " + (sWncHaveName ? sWncName.ToString() : "-") + "/"
                    + (sWncHaveType ? sWncType.ToString() : "-") + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "worldname <run|force|result>";
            const int rounds = 3000;
            int w0 = c[kWncWould], f0 = c[kWncFixed], e0 = c[kWncErrors];
            WorldName n = WorldName.Undefined; WorldType ty = WorldType.Undefined;
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            for (int i = 0; i < rounds; i++) { n = GameUtils.GetCurrentWorld(); ty = GameUtils.GetCurrentWorldType(); GameUtils.IsOnVacation(); }
            t.Stop();
            // the native answer, read through the original body (bypasses the cache in both arms)
            int mm = 0;
            if (WncHook.NameOrig() != n) mm++;
            if (WncHook.TypeOrig() != ty) mm++;
            c[kWncMismatch] += mm;
            int calls = rounds * 3, dw = c[kWncWould] - w0, df = c[kWncFixed] - f0, de = c[kWncErrors] - e0;
            string v = de > 0 || mm > 0 ? "NOBUG" : !on && dw >= calls && df == 0 ? "BROKEN" : on && df >= calls - 2 && dw == 0 ? "FIXED" : "NOBUG";
            return "worldname force " + sw + ": calls " + calls + ", us " + t.GetElapsedTimeFloat().ToString("F0") + ", world " + n + "/" + ty
                + ", would +" + dw + ", fixed +" + df + ", errors +" + de + ", mismatches " + mm + "; verdict: " + v;
        }
    }
}
