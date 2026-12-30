// docs/67 §51 (EIP 0, rc1219m sv-mbx-guid): Mono stores an icall it cannot resolve as address 0 and the first call jumps there
// (no MissingMethodException on the interpreter path, docs/51 I-1040-5). ts3native registered the 39 Ts3Fixes.AutShadowNative
// icalls only from AsSimEnter, which exists only with [AutShadow] Enabled=1 and [MonoThread]'s Simulate slot stub, so with
// Enabled=0 any unguarded ts3fixes call of one jumped to 0. IcGuardRegister() registers an inert stub (returns 0 / false / null)
// for every AutShadowNative name whenever the real registration will not happen. Same pattern as clouded-stubs.inl.
// Called at the first viewer-channel message (unseen.cpp UtViewerMsg, any code: Mono is up, ts3fixes asks before it calls) and at
// the first UtbPump. Never registered over the real set: a bound stub would stay bound (Mono caches the target at the first call).
// All icalls are cdecl: a stub with fewer arguments than the managed signature is safe (the caller cleans the stack) and a
// 64-bit return (edx:eax) covers int, bool, uint, ulong, void and object callers.
// Names: one row per extern of mods/ts3fixes/src/AutShadow.cs (tools/selftest/icguard checks both directions).
static unsigned __int64 __cdecl IcStubZero() { return 0; }
#define IC_AS(n) "Ts3Fixes.AutShadowNative::" #n
static const char* const kIcAsNames[] = {
    IC_AS(Version), IC_AS(ImageSha), IC_AS(ImageShaAsync), IC_AS(Config), IC_AS(IsWorker), IC_AS(IsSimThread), IC_AS(MainHeap),
    IC_AS(Abort), IC_AS(Aborted), IC_AS(ResetAbort), IC_AS(Stopped), IC_AS(Begin), IC_AS(AddRow), IC_AS(Post), IC_AS(LastRun),
    IC_AS(SetMethods), IC_AS(SetRefs), IC_AS(Log), IC_AS(RngUnit), IC_AS(RngPause), IC_AS(Redirect), IC_AS(Note),
    IC_AS(ListTypeNext), IC_AS(ListTypeSet), IC_AS(ListTypeCount), IC_AS(ListTypeAt), IC_AS(ObjClassTake), IC_AS(ObjClassSet),
    IC_AS(Fresh), IC_AS(Stat), IC_AS(PairT0), IC_AS(PairT1), IC_AS(LiveStat), IC_AS(LiveWatch), IC_AS(ObjStale), IC_AS(RainArm),
    IC_AS(SearchMark), IC_AS(ActorScope), IC_AS(DumpCut),
};
#undef IC_AS

// Detector (docs/67 §51.3): every other ts3fixes icall group ts3native registers only conditionally. When its registration will not
// happen, each name gets its own trap (template index N): the first call logs name, return address and thread once to ts3native.log
// (the return address is Mono's per-signature stub; the managed caller shows in the next dump's stack) and returns 0. CloudedNative
// has its kClStubs rows (clouded-stubs.inl); AutShadowNative the stubs above. Not covered by design: names of an extern group that
// does not appear here (tools/selftest/icguard fails when a ts3fixes extern is in no table) and any non-ts3fixes mod's icall.
static const char* const kIcTrapNames[] = {
    "Ts3Fixes.RecSkipNative::Pick", "Ts3Fixes.RecSkipNative::PageIn", "Ts3Fixes.RecSkipNative::Out", "Ts3Fixes.RecSkipNative::Stat",
    "Ts3Fixes.UnseenTableNative::Fetch", "Ts3Fixes.UnseenTableNative::PosUnseen", "Ts3Fixes.UnseenTableNative::Bits",
    "Ts3Fixes.EnvOrderNative::LotPrint", "Ts3Fixes.LevelPinNative::Refresh",
};
template <int N> static unsigned __int64 __cdecl IcTrap() {
    static volatile LONG once;
    if (!InterlockedExchange(&once, 1)) Log("icguard: unregistered icall %s called (ret 0x%08lX, thread %lu): stub returned 0, docs/67 §51.3", kIcTrapNames[N],
                                            (unsigned long)(uintptr_t)_ReturnAddress(), GetCurrentThreadId());
    return 0;
}
static const void* const kIcTraps[] = {(const void*)IcTrap<0>, (const void*)IcTrap<1>, (const void*)IcTrap<2>, (const void*)IcTrap<3>, (const void*)IcTrap<4>,
                                       (const void*)IcTrap<5>, (const void*)IcTrap<6>, (const void*)IcTrap<7>, (const void*)IcTrap<8>};
static bool IcClLive();  // clouded.cpp: RecSkipNative rides ClRegisterIcs (born live only)
static bool g_icGuardDone;
static void IcGuardRegister();
// Load-time hook: first end-of-iteration of the Simulate loop (sim thread, Mono up, ScriptHost_Init done), before any world load and so
// before the first Ts3Fixes call that needs no viewer message / UnseenTable pump. Idempotent with the UtViewerMsg and UtbPump sites.
static void __cdecl IcGuardTick() { IcGuardRegister(); }
static void ApplyIcGuard() { SimLoopAdd(IcGuardTick, "icguard: inert icall stubs (docs/67 §51.4)"); }  // game host only (caller); a refused site leaves the other two call sites
static void IcGuardRegister() {
    if (g_icGuardDone || !g_asAddIc) return;
    wchar_t exe[MAX_PATH];  // selftest and tool hosts have no game exe at the icall address: only TS3*.exe registers
    const DWORD en = GetModuleFileNameW(NULL, exe, MAX_PATH);
    const wchar_t* base = en ? wcsrchr(exe, L'\\') : NULL;
    // the EA app game runs as Sims3Launcher.exe (docs/228, host build 1.69): a TS3* only test never registered there (EIP 0 on the Lenovo, docs/67 §51.4)
    if (!base || (_wcsnicmp(base + 1, L"TS3", 3) != 0 && _wcsicmp(base + 1, L"Sims3Launcher.exe") != 0)) return;
    g_icGuardDone = true;
    if (!g_asIcWillRegister) {
        for (const char* n : kIcAsNames) g_asAddIc(n, (const void*)IcStubZero);
        Log("icguard: AutShadowNative stubs registered (%d icalls, [AutShadow] off or no Simulate slot stub: every call returns 0, docs/67 §51)",
            (int)(sizeof kIcAsNames / sizeof kIcAsNames[0]));
    }
    // trap rows: i 0-3 RecSkip, 4-6 UnseenTable + 7 EnvOrder (UtbPump, [UnseenTable] on), 8 LevelPin
    for (int i = 0; i < 9; i++) {
        const bool real = i < 4 ? IcClLive() : i < 8 ? g_utbOn : g_lpOn;
        if (!real) g_asAddIc(kIcTrapNames[i], kIcTraps[i]);
    }
}
