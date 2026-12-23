using System;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3901, switch worldnamecache (tuning kWorldNameCache, default ON; performance).
    // [verified, decompiled SimIFace GameUtils] GameUtils.GetCurrentWorldType() asks the native side
    // (gGameUtils.GetCurrentWorldType, an interface call into ScriptCore and an icall) on every call. 56 call sites, and
    // IsOnVacation (138 sites) and the other Is*World tests go through it. The hottest: Autonomy.CheckAvailability asks it
    // for every interaction with a world restriction on every autonomy pair.
    // GetCurrentWorld (the world name, 363 sites) is NOT cached: Patch refused its hook in two game loads, from ApplyTuned
    // and from the start of Apply (docs/3901 section 2), so it keeps EA's native read.
    // The answer cannot change between the end of a world load and the world quit: travel, a new game and Edit Town's
    // world switch all quit the world first. The hook keeps the first native answer of a world session and returns it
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
        static bool sWncReady, sWncHaveType;
        static bool sWncTypeIn;  // the hook went in
        static WorldType sWncType;

        // From Apply, not ApplyTuned: with other fixes in the build, something compiles the method before our place in
        // ApplyTuned, and Patch refuses it then (seen in game). Passes through until ApplyWorldNameCache arms it.
        static void ApplyWorldNameHook()
        {
            sWncTypeIn = Patch(typeof(GameUtils), "GetCurrentWorldType", Type.EmptyTypes, typeof(WncHook), "TypeHook", "TypeOrig");
        }

        static void ApplyWorldNameCache()
        {
            if (!ShortcutOn("worldnamecache")) return;
            AppliedLog().Add("tuned: kWorldNameCache on: GetCurrentWorldType " + (sWncTypeIn ? "hooked" : "not hooked"));
            if (!sWncTypeIn) return;
            World.OnWorldLoadFinishedEventHandler += WncLoaded;
            World.OnWorldQuitEventHandler += WncQuit;
            // ApplyTuned may run inside the first world load's own OnWorldLoadFinished (handlers added now miss it)
            try { if (GameStates.IsInWorld()) WncLoaded(null, null); } catch (Exception) { }
        }

        static void WncLoaded(object sender, EventArgs e)
        {
            sWncHaveType = false;
            sWncReady = true;
            PatchCounters()[kWncSessions]++;
        }

        static void WncQuit(object sender, EventArgs e) { sWncReady = false; sWncHaveType = false; }

        // Pure: may this call use the session cache? (the order of the hook's tests)
        internal static bool WncUse(bool cheatOverride, bool ready, bool on) { return !cheatOverride && ready && on; }

        public static class WncHook
        {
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
        //   force   GameUtils.GetCurrentWorldType + IsOnVacation, 3000 rounds, timed; the last answer is compared with EA's
        //           native side asked directly (WncNative), not through TypeOrig: the stub of a refused hook has no EA body.
        //           Line "worldname force (switch on|off): calls <n>, us <t>, world type <type>, would +<a>, fixed +<b>,
        //           errors +<e>, mismatches <m>, hooked type <b>; verdict: BROKEN|FIXED|NOBUG|NOTHOOKED"
        //   result  "worldname result (switch on|off): would 37008=, fixed 37009=, errors 37010=, fills 37011=,
        //           mismatches 37012=, sessions 37013=" (also to ts3native.log)
        static WorldType WncNative()
        {
            WorldName cheat = GameUtils.CheatOverrideCurrentWorld;
            if (cheat != WorldName.Undefined) return GameUtils.GetWorldType(cheat);
            return ((IGameUtils)AppDomain.CurrentDomain.GetData("GameUtils")).GetCurrentWorldType();  // GameUtils.gGameUtils' source
        }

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
                return "worldname check " + sw + ": rows=" + rows + ", ready " + sWncReady + ", cached "
                    + (sWncHaveType ? sWncType.ToString() : "-") + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "worldname <run|force|result>";
            const int rounds = 3000;
            int w0 = c[kWncWould], f0 = c[kWncFixed], e0 = c[kWncErrors];
            WorldType ty = WorldType.Undefined;
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            for (int i = 0; i < rounds; i++) { ty = GameUtils.GetCurrentWorldType(); GameUtils.IsOnVacation(); }
            t.Stop();
            int mm = WncNative() != ty ? 1 : 0;
            c[kWncMismatch] += mm;
            int calls = rounds * 2, dw = c[kWncWould] - w0, df = c[kWncFixed] - f0, de = c[kWncErrors] - e0;
            string v = !sWncTypeIn ? "NOTHOOKED" : de > 0 || mm > 0 ? "NOBUG" : !on && dw >= calls && df == 0 ? "BROKEN" : on && df >= calls - 1 && dw == 0 ? "FIXED" : "NOBUG";
            return "worldname force " + sw + ": calls " + calls + ", us " + t.GetElapsedTimeFloat().ToString("F0") + ", world type " + ty
                + ", would +" + dw + ", fixed +" + df + ", errors +" + de + ", mismatches " + mm + ", hooked type " + sWncTypeIn + "; verdict: " + v;
        }
    }
}
