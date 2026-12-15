// [Interp] Depth128 (docs/873, default 0): the script interpreter holds 128 nested calls per activation instead of 63.
// Included by ts3native.cpp (one translation unit) after interpdepth.h, before monothread.cpp and mintcall.cpp.
//
// Why: #92. EA's interpreter throws StackOverflowException ("The maximum stack depth for the interpreter has been exceeded.")
// at 64 frames. Almost every natural hit is an idle run from deep inside a route (car get-out, push wait) whose chat
// balloon builds the topic list; our hooks add frames to those chains.
//
// What changes (Steam 1.67 and EA 1.69.47 at +0x50, retail not yet; kIdSites in interpdepth.h, all in place, same instruction lengths):
//   - ves_exec 0xE53EB0's C frame 0x4C74 -> 0x99A4 bytes, its record array ebp-0x4C74 -> ebp-0x99A4 (63 -> 128 records of
//     0x130; the locals above the array keep their offsets), the two stack restores at the exits, the limit 0x3F -> 0x7F.
//   - The pause check 0xE53550 (the only gate before a task saves its frames: sim_sleep, sim_chkyld, sim_chkyld2; the JIT
//     exits to those handlers) answers "can't pause here" above depth 63. EA's per-task table of saved frames
//     (state+0x3C) has 64 slots, and EA's save loader (TaskControl_SetTaskContext 0xD8445E) trusts the frame count, so
//     a task never pauses deeper than EA could: the table, the frame save and save files stay as EA's, and a save made
//     with the switch on loads in a game without it. A deep pause request gets EA's own answer for a non-pausing
//     context: sim_sleep throws NotSupportedException "Attempting to yield in a non-yielding context!", sim_chkyld2
//     returns false. Today the same chain had already thrown the depth error.
// Cost: 19.5 KB more C stack per nested interpreter activation (the sim thread reserves its own stack, docs/36); the
// stack watch below logs the sim thread's committed stack each time it grows by another 64 KB.
// Installs before any script runs (refused once the GC is up: a live activation would return through the new frame size).

#ifndef TS3A_RETAIL  // Steam 1.67 and EA 1.69.47 (rows since 2026-12-03, docs/873 §8): retail SKIPs before the detour, so it is not compiled there (C4505)
typedef int(__cdecl* IdPauseFn)(unsigned char* state, unsigned char* records);
static IdPauseFn g_idPauseOrig;
static volatile LONG g_idRefused;      // pause requests refused above depth 63
static volatile LONG g_idStkLogged = -1;  // StackLimit of the last stack line (lowest committed address), -1 = none yet

// Each line: the sim thread's committed stack (TEB StackBase - StackLimit, never shrinks) against its reservation.
static void IdStackWatch() {
    const DWORD lim = __readfsdword(8);
    if ((DWORD)g_idStkLogged != 0xFFFFFFFF && lim + 0x10000 > (DWORD)g_idStkLogged) return;
    g_idStkLogged = (LONG)lim;
    const DWORD base = __readfsdword(4), dealloc = __readfsdword(0xE0C);
    Log("interp depth: thread %lu stack committed %lu KB of %lu KB reserved", GetCurrentThreadId(), (base - lim) >> 10,
        (base - dealloc) >> 10);
}

static int __cdecl IdPauseOk(unsigned char* state, unsigned char* records) {
    IdStackWatch();
    const LONG d = *(const LONG*)(state + 0x140);
    if (d > 0x3F) {
        const LONG n = InterlockedIncrement(&g_idRefused);
        if (n <= 16 || !(n & (n - 1)))
            Log("interp depth: pause refused at depth %ld (EA's table holds 64 frames), %ld so far", d + 1, n);
        return 0;
    }
    return g_idPauseOrig(state, records);
}

static const DWORD ID_PAUSE = TS3A(0x00E53550);
static const u8 kIdPausePro[11] = {0x8B, 0x44, 0x24, 0x04, 0x80, 0xB8, 0x48, 0x01, 0x00, 0x00, 0x00};  // mov eax,[esp+4]; cmp byte [eax+148h],0

// [Interp] StackGuardKB (docs/873 §9, default 0 = off): C-stack headroom check before a fresh interpreter activation.
// Calls do not recurse in C inside one activation; a new activation starts only at a native->managed call, through EA's
// two callers of ves_exec: interp_mono_invoke_with_state 0xE5A489 and the n2m path 0xD8A956 [verified: every E8/E9 to
// 0xE53EB0 in the Steam exe]. Each one costs ves_exec's whole C frame at entry (_chkstk), 0x4C74 bytes, 0x99A4 with
// Depth128. When less than frame + StackGuardKB is left above the thread's reservation (TEB DeallocationStack), the call
// is answered as if the method had thrown EA's own depth error at once: a new StackOverflowException (EA's builder
// 0xE777E0) with EA's message string, left in the task state's exception out (+0x0C), which both callers read after
// ves_exec returns (0xE5A4E9, 0xD8A95B). Nothing else of the state is touched, so the caller cleans up as for any
// escaped exception. Without the guard the same call is a native stack overflow: the process dies.
// Resumes (state+0x140 != -1) pass through: they start at the scheduler with the stack nearly empty, and refusing one
// would drop its saved frames. Not covered: [MonoThread] M5's n2m worker (its own thread, its own depth cap of 32).
typedef void*(__cdecl* IdSoBuildFn)();
typedef void*(__cdecl* IdDomainFn)();
typedef void*(__cdecl* IdStrNewFn)(void* domain, const char* text);
typedef void(__cdecl* IdExecFn)(unsigned char* state, void* ctx);
static IdExecFn g_idExec = (IdExecFn)(uintptr_t)TS3A(0x00E53EB0);
static IdSoBuildFn g_idSoBuild;
static IdDomainFn g_idDomain;
static IdStrNewFn g_idStrNew;
static const char* g_idSoText;
static DWORD g_idGuardBytes;          // StackGuardKB * 1024 (0 = guard off)
static volatile LONG g_idGuardRefused;
// Set on a thread while it builds a refusal's exception. EA's builder 0xE777E0 runs the exception's .ctor through
// mono_runtime_object_init 0xEA1C30 -> runtime_invoke [0x1195B60] -> 0xE5A489: a fresh activation on the same short stack.
// Refused too, it built another exception, endlessly: a native stack overflow (review-fixes-1203, 2026-12-03, docs/873 §9).
// That one activation passes; the StackGuardKB margin is its room.
static DWORD g_idBuildTls = TLS_OUT_OF_INDEXES;

// True when a fresh activation with `frame` bytes of C frame would leave less than `margin` above the reservation.
static bool IdStackShort(DWORD sp, DWORD dealloc, DWORD frame, DWORD margin) { return sp - dealloc < frame + margin; }

static void __cdecl IdExecGuard(unsigned char* state, void* ctx) {
    if (*(const LONG*)(state + 0x140) == -1 &&
        IdStackShort((DWORD)(uintptr_t)&state, __readfsdword(0xE0C), g_idOn ? 0x99A4 : 0x4C74, g_idGuardBytes) &&
        !TlsGetValue(g_idBuildTls)) {
        TlsSetValue(g_idBuildTls, (void*)1);
        void* ex = g_idSoBuild();
        if (ex) *(void**)((unsigned char*)ex + 0xC) = g_idStrNew(g_idDomain(), g_idSoText);  // as EA at 0xE5942D-0xE59435
        TlsSetValue(g_idBuildTls, 0);
        if (ex) {
            *(void**)(state + 0x0C) = ex;
            const LONG n = InterlockedIncrement(&g_idGuardRefused);
            if (n <= 16 || !(n & (n - 1)))
                Log("interp depth: stack guard refused an activation, %lu KB left above the reservation, %ld so far",
                    ((DWORD)(uintptr_t)&state - __readfsdword(0xE0C)) >> 10, n);
            return;
        }
    }
    g_idExec(state, ctx);
}

// EA's depth-error block in ves_exec (0xE59414-0xE59437): the three callees and the message come from its own operands.
static const DWORD ID_SO_BLOCK = TS3A(0x00E59414);
static const u8 kIdSoBlock[] = {0x8B, 0x5D, 0xF8, 0x89, 0x7B, 0x1C, 0xE8, 0, 0, 0, 0, 0x68, 0, 0, 0, 0, 0x89, 0x43, 0x20,
                                0xE8, 0, 0, 0, 0, 0x50, 0xE8, 0, 0, 0, 0, 0x8B, 0x53, 0x20, 0x89, 0x42, 0x0C};
static const u8 kIdSoMask[] = {1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1};
static DWORD IdRel(DWORD at) { return at + 5 + *(const LONG*)(uintptr_t)(at + 1); }

static bool ApplyInterpStackGuard(const wchar_t* ini) {
    const int kb = GetPrivateProfileIntW(L"Interp", L"StackGuardKB", 0, ini);
    if (kb <= 0) return false;
    const u8* p = (const u8*)(uintptr_t)ID_SO_BLOCK;
    if (!Readable(p, sizeof(kIdSoBlock))) { Log("SKIP interp stack guard: depth-error block unreadable"); return false; }
    for (unsigned i = 0; i < sizeof(kIdSoBlock); i++)
        if (kIdSoMask[i] && p[i] != kIdSoBlock[i]) {
            Log("SKIP interp stack guard: depth-error block at 0x%08lX differs at +%u, nothing written", ID_SO_BLOCK, i);
            return false;
        }
    g_idSoText = *(const char* const*)(p + 12);
    if (!Readable(g_idSoText, 16)) { Log("SKIP interp stack guard: message string unreadable"); return false; }
    g_idSoBuild = (IdSoBuildFn)(uintptr_t)IdRel(ID_SO_BLOCK + 6);
    g_idDomain = (IdDomainFn)(uintptr_t)IdRel(ID_SO_BLOCK + 19);
    g_idStrNew = (IdStrNewFn)(uintptr_t)IdRel(ID_SO_BLOCK + 25);
    if (g_idBuildTls == TLS_OUT_OF_INDEXES && (g_idBuildTls = TlsAlloc()) == TLS_OUT_OF_INDEXES) {
        Log("SKIP interp stack guard: no TLS index");
        return false;
    }
    g_idGuardBytes = (DWORD)Clamp(kb, 16, 512) << 10;
    const CallSite sites[] = {{TS3A(0x00E5A489), TS3A(0x00E53EB0), (void*)&IdExecGuard},
                              {TS3A(0x00D8A956), TS3A(0x00E53EB0), (void*)&IdExecGuard}};
    if (!PatchCalls("interp stack guard ([Interp] StackGuardKB)", sites, 2)) return false;
    Log("OK   interp stack guard: a fresh activation needs %lu KB C frame + %lu KB headroom, else EA's StackOverflowException",
        (g_idOn ? 0x99A4UL : 0x4C74UL) >> 10, g_idGuardBytes >> 10);
    return true;
}

#endif

static bool ApplyInterpDepthOnly(const wchar_t* ini);
// Depth128 first (the guard reads its frame size at run time), then the stack guard; either one keeps the log open.
static bool ApplyInterpDepth(const wchar_t* ini) {
    const bool depth = ApplyInterpDepthOnly(ini);
#ifdef TS3A_RETAIL
    if (GetPrivateProfileIntW(L"Interp", L"StackGuardKB", 0, ini) > 0) Log("SKIP interp stack guard: no retail rows, docs/873 §9");
    return depth;
#else
    return ApplyInterpStackGuard(ini) || depth;
#endif
}

static bool ApplyInterpDepthOnly(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"Interp", L"Depth128", 0, ini)) return false;
#ifdef TS3A_RETAIL  // retail 1.67 rows are 0; EA 1.69.47 has its 22 rows (docs/873 §8)
    Log("SKIP interp depth ([Interp] Depth128): Steam 1.67 only so far, docs/873");
    return false;
#else
    if (*(const DWORD*)(uintptr_t)GC_IS_INITIALIZED) {
        Log("SKIP interp depth: the GC is up, a script may already run in the old frame size; nothing written");
        return false;
    }
    char hex[64];
    for (int i = 0; i < 22; i++) {
        const IdSite& s = kIdSites[i];
        if (!Matches((void*)(uintptr_t)s.addr, s.bytes, s.len)) {
            if (Readable((void*)(uintptr_t)s.addr, s.len)) Hex((const u8*)(uintptr_t)s.addr, s.len, hex, sizeof(hex)); else SCpy(hex, "<unreadable>");
            Log("SKIP interp depth: bytes at 0x%08lX differ (found %s), nothing written", s.addr, hex);
            return false;
        }
    }
    // the guard goes live first: no frame past 63 exists before the limit rises, so it never misses one
    if (!InstallDetour("interp pause check", ID_PAUSE, kIdPausePro, sizeof(kIdPausePro), (void*)&IdPauseOk, &g_idPauseOrig)) {
        Log("SKIP interp depth: pause check not detoured, nothing written");
        return false;
    }
    // one protection change over the whole span: all fields or none
    u8* const lo = (u8*)(uintptr_t)kIdSites[0].addr;
    u8* const hi = (u8*)(uintptr_t)(kIdSites[21].addr + kIdSites[21].len);
    DWORD old;
    if (!VirtualProtect(lo, hi - lo, PAGE_EXECUTE_READWRITE, &old)) {
        Log("FAIL interp depth: VirtualProtect (err %lu), nothing written; the pause check stays (it only refuses past 63)", GetLastError());
        return false;
    }
    for (int i = 0; i < 22; i++) {
        const IdSite& s = kIdSites[i];
        memcpy((u8*)(uintptr_t)(s.addr + s.off), &s.newv, s.size);
    }
    VirtualProtect(lo, hi - lo, old, &old);
    FlushInstructionCache(GetCurrentProcess(), lo, hi - lo);
    g_idRecBase = -0x99A4;
    g_idOn = 1;
    Log("OK   interp depth ([Interp] Depth128): 128 frames per activation (was 63), C frame 0x99A4 bytes (was 0x4C74), 22 fields "
        "0x%08lX-0x%08lX; pauses refused above depth 64", kIdSites[0].addr, kIdSites[21].addr);
    return true;
#endif
}
