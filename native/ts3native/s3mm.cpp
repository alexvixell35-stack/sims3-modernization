// [Compat] S3mmStandDown (docs/291 §6): detects Sims3MonoModder (S3MM, sims3fiend, GPL-3.0; nothing of it is copied) and keeps
// [MonoJit], [MonoFast] CallPath and [AutShadow] off. Why [inferred, docs/51 §528]: compiled callers keep the old body after
// S3MM overwrites a RuntimeMethod in place (4.4), our callvirt handler faults where S3MM recovers EA's (4.3), and the AutShadow
// worker runs hooked game methods on a second interpreter thread (4.5). Included by ts3native.cpp after apex.cpp, before the
// modules that ask (mintcall, monojit, autshadow).
// Detection: the ASI loader loads plugins in file-name order, so Sims3MonoModder.asi ("S" < "t") is loaded at our DllMain; the
// file in Bin, scripts\ or plugins\ also counts (a load order we did not expect). A renamed file is not found (shortcut: name
// only, no byte probe of its detours; add the 0xE525C0 / 0xE59FD0 jump check if a renamed S3MM shows up in a report).
// [Compat] S3mmNarrow=1 (default 0, docs/291 §12) stands down only what overlaps S3MM's patches: [MonoJit] keeps its per-word
// compile and stands down its call-site pieces one by one (monojit.cpp JitSiteSwitch); the rest stands down as before.

static const wchar_t* g_s3mmModule = L"Sims3MonoModder.asi";  // selftest swaps it
static bool g_s3mmStandDown = true;                            // [Compat] S3mmStandDown
static bool g_s3mmNarrow;                                      // [Compat] S3mmNarrow
static int g_s3mmFound;                                        // bits: 1 module loaded, 2 file in Bin / scripts / plugins
static int g_s3mmStood;                                        // modules that stood down

// bits as g_s3mmFound; `bin` = the exe's folder with a trailing backslash (NULL: GetModuleFileName(NULL))
static int S3mmProbe(const wchar_t* bin = NULL) {
    int f = GetModuleHandleW(g_s3mmModule) ? 1 : 0;
    wchar_t dir[MAX_PATH], p[MAX_PATH];
    if (bin) WCpy(dir, bin);
    else {
        if (!GetModuleFileNameW(NULL, dir, MAX_PATH)) return f;
        if (wchar_t* s = wcsrchr(dir, L'\\')) s[1] = 0;
    }
    static const wchar_t* const kSub[3] = {L"", L"scripts\\", L"plugins\\"};
    for (const wchar_t* sub : kSub) {
        PathFmt(p, L"%s%s%s", dir, sub, g_s3mmModule);
        if (GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES) f |= 2;
    }
    return f;
}

// Per-feature decisions of [Compat] S3mmNarrow=1, logged at detection (docs/291 §12 has the sites and S3MM's lines).
static const struct { const char* what; const char* why; } kS3mmNarrow[] = {
    {"[MonoJit] per-word compile: kept", "no overlap: jump-table entry 0x1A9 and mint words S3MM never reads; with the call-site pieces off every call "
                                         "exits to EA's handler, which reads the callee's RuntimeMethod live"},
    {"[MonoJit] Direct, Inline, YbInline, BoundCall, CallExit, FastCopy: stand down",
     "true overlap: a compiled call site keeps the callee's RuntimeMethod or body, which S3MM overwrites in place"},
    {"[MonoFast] CallPath: stands down", "true overlap: our callvirt replaces EA's handler 0xE549EB, the home of S3MM's fault recovery at 0xE54AEA"},
    {"[AutShadow] (worker, Satb): stands down",
     "true overlap: Satb detours 0xE525C0 as S3MM's profiler does, and the worker runs its own callvirt tail from 0xE54ABF"},
    {"[Verify] invokeState probe: stands down", "true overlap: 0xE59FD0 is S3MM's profiler invoke detour"},
};

// DllMain, after ApexDetect, before every install
static void S3mmDetect(const wchar_t* ini) {
    g_s3mmStandDown = GetPrivateProfileIntW(L"Compat", L"S3mmStandDown", 1, ini) != 0;
    g_s3mmNarrow = GetPrivateProfileIntW(L"Compat", L"S3mmNarrow", 0, ini) != 0;
    g_s3mmFound = S3mmProbe();
    if (!g_s3mmFound) return;
    const bool narrow = g_s3mmStandDown && g_s3mmNarrow;
    Log("compat: S3MM detected, %s (%s%s%s; [Compat] S3mmStandDown=%d%s, docs/291)",
        !g_s3mmStandDown ? "not standing down"
        : narrow         ? "standing down the overlapping parts only: [MonoJit] call-site pieces, [MonoFast] CallPath, [AutShadow], [Verify] 0xE59FD0"
                         : "standing down [MonoJit], [MonoFast] CallPath, [AutShadow], [Verify] 0xE59FD0",
        (g_s3mmFound & 1) ? "module loaded" : "", g_s3mmFound == 3 ? ", " : "", (g_s3mmFound & 2) ? "file found" : "", g_s3mmStandDown ? 1 : 0,
        g_s3mmNarrow ? " S3mmNarrow=1" : "");
    if (narrow)
        for (const auto& d : kS3mmNarrow) Log("compat: S3MM narrow: %s (%s)", d.what, d.why);
}

// True (and one log line) when `what` must not install: S3MM found and [Compat] S3mmStandDown=1.
static bool S3mmStandsDown(const char* what) {
    if (!g_s3mmFound || !g_s3mmStandDown) return false;
    g_s3mmStood++;
    Log("compat: stood down for S3MM: %s not installed (docs/291 §6)", what);
    return true;
}

// S3mmStandsDown for a module as a whole; false under [Compat] S3mmNarrow=1, where the module stands down its overlapping parts
// itself (S3mmStandsDown per part).
static bool S3mmStandsDownWhole(const char* what) { return !g_s3mmNarrow && S3mmStandsDown(what); }
