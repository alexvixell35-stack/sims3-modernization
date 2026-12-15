// [YieldRefuseDiag] (docs/537 §40, default ON: light key logging, counters v229 yr*): names why EA refused a yield.
// EA's interpreter throws NotSupportedException "Attempting to yield in a non-yielding context!" at one block, 0xE593B7
// (reached from opcode 0x1A6 sim_sleep at 0xE593A7 and from 0x1A7 / CheckYieldingContext at 0xE5450C / 0xE5454C), after its
// may-yield test 0xE53550(state, records) said no [verified disassembly TS3W 1.67]:
//   - state+0x148 (yieldable) clear, or
//   - for any record i in 0..state+0x140 (stride 0x130, the frame records at ebp-0x4C74): +0x128 != 0 (a finally running) or the
//     record's method is ".ctor" / ".cctor" (name = [[[rec+0]+4]+8]+0x18, our JitMethodName of the RuntimeMethod [[rec+0]+4]).
// The detour at 0xE593B7 re-runs that test on the same state and records and logs, once per refusal, the condition that fired
// with its record index, the depth, and each record's +0x128 and method (first 16), plus the throwing frame's method ([ebp-8])
// and ip. Logging only: the stolen bytes (mov ebx,[ebp-8]; push 0x108E7CC) run unchanged, the exception is EA's.
// Lines: MaxLines (default 16) a session, then counted only (yrLinesDropped). Why: a once-seen quit / world-switch ScriptError
// (Services.Simulate sim_sleep from ScriptProxy.Simulate, 2026-11-26 sv-switch-warm-2 and 2026-11-29 jit-final-1129).
// The records start at ebp + g_idRecBase (interpdepth.h): ebp-0x4C74, or ebp-0x99A4 with [Interp] Depth128 on (before
// 2026-12-04 the hook read the EA offset there and every line said "records: (unreadable)").
// §40.2 (2026-12-04): which EA run cleared +0x148. Only these write it 0 on a task state [verified disassembly TS3W 1.67]:
// RunTask 0xD7F000's reset path 0xD7F059 (the entry's reset byte, set by SetObjectToReset / DestroyObject: the run gets a
// ResetException in state+0xC), teardown 0xD7F210 at 0xD7F23A (the same, run at once) and the state 0xD800BC makes for a new
// or restored object's first run (yieldable only after that run). Each clears and then runs the state at once, and a state
// with the flag clear cannot pause, so the writer belongs to this slice. The line adds the return addresses of the calls
// that start a slice found on the C stack (innermost first) and state+0xC's class: a RunTask with a ResetException there =
// 0xD7F059, a teardown 0xD7F210 = 0xD7F23A, the call at 0xD800FC = 0xD800BC.
static const DWORD YR_THROW = TS3A(0x00E593B7);
static const u8 kYrThrow[8] = {0x8B, 0x5D, 0xF8, 0x68, 0xCC, 0xE7, 0x08, 0x01};  // mov ebx,[ebp-8]; push 0x108E7CC (the message)
static const int kYrRecStride = 0x130, kYrRecMax = 16;
static void* g_yrT;
static LONG g_yrMaxLines = 16;
static volatile LONG g_yrLines;

enum { YR_NONE = 0, YR_FLAG = 1, YR_FINALLY = 2, YR_CTOR = 3, YR_BAD = 4 };
static const char* YrCauseName(int c) {
    return c == YR_FLAG ? "state+0x148 clear (not a yieldable state)" : c == YR_FINALLY ? "record +0x128 set (a finally running)"
         : c == YR_CTOR ? "record method .ctor/.cctor" : c == YR_BAD ? "unreadable state" : "none (the test passes now)";
}
static const u8* YrRecRm(const u8* rec) {  // the record's RuntimeMethod: [[rec+0]+4]
    const u8* p = *(const u8* const*)rec;
    return p ? *(const u8* const*)(p + 4) : NULL;
}
static bool YrIsCtor(const u8* rm) {  // EA's test: name ".cctor" or ".ctor" (repe cmpsb 6 / 7 bytes with the NUL)
    const u8* mm = rm ? *(const u8* const*)(rm + 8) : NULL;
    const char* n = mm ? *(const char* const*)(mm + 0x18) : NULL;
    return n && (!strcmp(n, ".ctor") || !strcmp(n, ".cctor"));
}
// The decoder (selftested): fills `out` with one line, returns the cause; *at = the record index that fired (-1 none).
static int YrDescribe(const u8* state, const u8* recs, const u8* frame, DWORD ip, char* out, size_t n, int* at) {
    *at = -1;
    int cause = YR_NONE, depth = -1, flag = 0;
    size_t w = 0;
    auto put = [&](const char* f, ...) {
        if (w >= n) return;
        va_list a;
        va_start(a, f);
        const int r = _vsnprintf_s(out + w, n - w, _TRUNCATE, f, a);
        va_end(a);
        w = r < 0 ? n : w + (size_t)r;
    };
    char nm[160];
    __try {
        flag = state[0x148], depth = *(const int*)(state + 0x140);
        if (!flag) cause = YR_FLAG;
        for (int i = 0; cause == YR_NONE && i <= depth; i++) {
            const u8* rec = recs + i * kYrRecStride;
            if (*(const DWORD*)(rec + 0x128)) cause = YR_FINALLY, *at = i;
            else if (YrIsCtor(YrRecRm(rec))) cause = YR_CTOR, *at = i;
        }
        put("cause %s", YrCauseName(cause));
        if (*at >= 0) put(" at record %d", *at);
        put("; depth (state+0x140) %d, state+0x148 %d; in %s ip 0x%X; records:", depth, flag,
            frame && *(const u8* const*)(frame + 4) ? JitMethodName(*(const u8* const*)(frame + 4), nm, sizeof(nm)) : "?", ip);
        for (int i = 0; i <= depth && i < kYrRecMax; i++) {
            const u8* rec = recs + i * kYrRecStride;
            const u8* rm = YrRecRm(rec);
            put(" [%d] fin=%lu %s", i, *(const DWORD*)(rec + 0x128), rm ? JitMethodName(rm, nm, sizeof(nm)) : "?");
        }
        if (depth >= kYrRecMax) put(" (+%d more)", depth + 1 - kYrRecMax);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        put(" (unreadable)");
        if (cause == YR_NONE) cause = YR_BAD;
    }
    return cause;
}
// §40.2 runs: return addresses of the calls that start a script slice (0 = no row on this build, never matched)
static const DWORD kYrRunRet[7] = {TS3A(0x00D7FA74) ? TS3A(0x00D7FA74) + 5 : 0, TS3A(0x00D7FB53) ? TS3A(0x00D7FB53) + 5 : 0,
                                   TS3A(0x00D7FE01) ? TS3A(0x00D7FE01) + 5 : 0, TS3A(0x00D800FC) ? TS3A(0x00D800FC) + 5 : 0,
                                   TS3A(0x00D80449), TS3A(0x00D804E3), TS3A(0x00D8069C)};
static const char* const kYrRunName[7] = {"RunTask (call 0xD7FA74)", "RunTask (call 0xD7FB53)", "RunTask (call 0xD7FE01)",
                                          "first run of a new or restored object (call 0xD800FC, state 0xD800BC)",
                                          "teardown 0xD7F210 (call 0xD80444 in 0xD803B0)", "teardown 0xD7F210 (call 0xD804DE)",
                                          "teardown 0xD7F210 (call 0xD80697, host loop 0xD80620)"};
// The decoder (selftested): the slice starts found in [lo, hi), innermost first (up to 4, each with its offset from lo), and
// state+0xC's class; returns the innermost's kYrRunRet index or -1.
// shortcut: a match is a stack word, not a walked frame: a stale one in an unset local can show before the live one; the
// offsets tell them apart (the live caller sits above the interpreter's whole frame); walk ebp frames if that misleads.
static int YrRun(const DWORD* lo, const DWORD* hi, const u8* state, char* out, size_t n) {
    int run = -1, found = 0;
    size_t w = 0;
    out[0] = 0;
    auto put = [&](const char* f, ...) {
        if (w >= n) return;
        va_list a;
        va_start(a, f);
        const int r = _vsnprintf_s(out + w, n - w, _TRUNCATE, f, a);
        va_end(a);
        w = r < 0 ? n : w + (size_t)r;
    };
    put("; run");
    __try {
        for (const DWORD* p = lo; found < 4 && p < hi; p++)
            for (int i = 0; i < 7; i++)
                if (kYrRunRet[i] && *p == kYrRunRet[i]) {
                    if (run < 0) run = i;
                    put("%s %s at +0x%X", found++ ? "," : "", kYrRunName[i], (unsigned)((p - lo) * 4));
                    break;
                }
        if (!found) put(" not found on the stack");
        const u8* const exc = *(const u8* const*)(state + 0xC);
        const u8* const kl = exc ? **(const u8* const* const*)exc : NULL;  // MonoObject -> vtable -> klass
        const char* const ns = kl ? *(const char* const*)(kl + 0x38) : NULL;
        const char* const cn = kl ? *(const char* const*)(kl + 0x34) : NULL;
        if (!exc) put("; state+0xC empty");
        else put("; state+0xC %s%s%s", ns && *ns ? ns : "", ns && *ns ? "." : "", cn ? cn : "?");
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        put("%s; state+0xC unreadable", found ? "" : " (stack unreadable)");
    }
    return run;
}
static int g_yrLastCause = -1, g_yrLastRun = -2;  // the last refusal's decode (selftest)
static void __cdecl YrOnRefuse(const u8* state, const u8* ebp, const u8* frame, DWORD ip) {
    Ts3nCounters& k = ts3native_counters;
    const LONG nr = InterlockedIncrement(&k.yrRefusals);
    char line[2048], run[512];
    int at;
    const int cause = YrDescribe(state, ebp + g_idRecBase, frame, ip, line, sizeof(line), &at);
    const DWORD* const lo = (const DWORD*)&nr;  // this frame up to the stack base: every live caller
    g_yrLastCause = cause, g_yrLastRun = YrRun(lo, (const DWORD*)__readfsdword(4), state, run, sizeof(run));
    if (cause == YR_FLAG) InterlockedIncrement(&k.yrFlagClear);
    if (InterlockedIncrement(&g_yrLines) > g_yrMaxLines) { InterlockedIncrement(&k.yrLinesDropped); return; }
    Log("yieldrefuse: EA yield refused #%ld (thread %lu): %s%s", nr, GetCurrentThreadId(), line, run);
}
static __declspec(naked) void YrThrowHook() {  // at 0xE593B7: ebp = the interpreter frame, edi = ip
    __asm {
        pushad
        push edi
        push dword ptr [ebp - 8]
        push ebp                        // records at ebp + g_idRecBase (YrOnRefuse)
        push dword ptr [ebp + 8]
        call YrOnRefuse
        add esp, 16
        popad
        jmp dword ptr [g_yrT]
    }
}

#pragma warning(push)
#pragma warning(disable : 4702)  // the TS3A_RETAIL early return makes the detour install unreachable by design
static bool ApplyYieldRefuseDiag(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"YieldRefuseDiag", L"Enabled", 1, ini) <= 0) return false;
    // EA 1.69 runs it (row 0xE59407 + its bytes in ts3bytes-ea169.h, docs/537 §40.1); retail's row is 0. tools/ea-ini.ts
    // eaSkipKeys ignores SKIP lines in retail-only blocks.
#if defined(TS3A_TABLE) && defined(TS3A_RETAIL)
    Log("SKIP yield refusal diag ([YieldRefuseDiag]): the throw block's bytes are checked on TS3W 1.67 only, docs/537 §40");
    return false;
#endif
    g_yrMaxLines = Clamp(GetPrivateProfileIntW(L"YieldRefuseDiag", L"MaxLines", 16, ini), 0, 10000);
    if (!InstallDetour("yield refusal throw (yieldrefusediag)", YR_THROW, kYrThrow, sizeof(kYrThrow), (void*)&YrThrowHook, &g_yrT)) {
        Log("SKIP yield refusal diag ([YieldRefuseDiag]): bytes at 0x%08X differ", YR_THROW);
        return false;
    }
    ts3native_counters.yrOn = 1;
    Log("OK   yield refusal diag (docs/537 §40): EA yield refusals logged with cause, depth and records (MaxLines %ld), logging only", g_yrMaxLines);
    return true;
}
#pragma warning(pop)
