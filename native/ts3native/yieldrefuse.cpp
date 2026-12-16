// [YieldRefuseDiag] (docs/537 §40, default ON: light key logging, counters v229 yr*): names why EA refused a yield.
// EA's interpreter throws NotSupportedException "Attempting to yield in a non-yielding context!" at one block, 0xE593B7
// (reached from opcode 0x1A6 sim_sleep at 0xE593A7 and from 0x1A7 / CheckYieldingContext at 0xE5450C / 0xE5454C), after its
// may-yield test 0xE53550(state, records) said no [verified disassembly TS3W 1.67]:
//   - state+0x148 (yieldable) clear, or
//   - for any record i in 0..state+0x140 (stride 0x130, the frame records at ebp-0x4C74, ebp-0x99A4 with [Interp] Depth128:
//     g_idRecBase, interpdepth.h): +0x128 != 0 (a finally running) or the
//     record's method is ".ctor" / ".cctor" (name = [[[rec+0]+4]+8]+0x18, our JitMethodName of the RuntimeMethod [[rec+0]+4]).
// The detour at 0xE593B7 re-runs that test on the same state and records and logs, once per refusal, the condition that fired
// with its record index, the depth, and each record's +0x128 and method (first 16), plus the throwing frame's method ([ebp-8])
// and ip. Logging only: the stolen bytes (mov ebx,[ebp-8]; push 0x108E7CC) run unchanged, the exception is EA's.
// Lines: MaxLines (default 16) a session, then counted only (yrLinesDropped). Why: a once-seen quit / world-switch ScriptError
// (Services.Simulate sim_sleep from ScriptProxy.Simulate, 2026-11-26 sv-switch-warm-2 and 2026-11-29 jit-final-1129).
static const DWORD YR_THROW = TS3A(0x00E593B7);
static const u8 kYrThrow[8] = {0x8B, 0x5D, 0xF8, 0x68, 0xCC, 0xE7, 0x08, 0x01};  // mov ebx,[ebp-8]; push 0x108E7CC (the message)
static const int kYrRecStride = 0x130, kYrRecMax = 16;
static void* g_yrT;
static LONG g_yrMaxLines = 16;
static volatile LONG g_yrLines;
static volatile LONG g_yrLastCause = -1, g_yrLastAt = -1;  // the last refusal's cause and record (selftest reads them)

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
static void __cdecl YrOnRefuse(const u8* state, const u8* recs, const u8* frame, DWORD ip) {
    Ts3nCounters& k = ts3native_counters;
    const LONG nr = InterlockedIncrement(&k.yrRefusals);
    char line[2048];
    int at;
    const int cause = YrDescribe(state, recs, frame, ip, line, sizeof(line), &at);
    g_yrLastCause = cause, g_yrLastAt = at;
    if (cause == YR_FLAG) InterlockedIncrement(&k.yrFlagClear);
    if (InterlockedIncrement(&g_yrLines) > g_yrMaxLines) { InterlockedIncrement(&k.yrLinesDropped); return; }
    Log("yieldrefuse: EA yield refused #%ld (thread %lu): %s", nr, GetCurrentThreadId(), line);
}
static __declspec(naked) void YrThrowHook() {  // at 0xE593B7: ebp = the interpreter frame, edi = ip
    __asm {
        pushad
        push edi
        push dword ptr [ebp - 8]
        mov eax, g_idRecBase  // record 0: ebp-0x4C74, or ebp-0x99A4 with [Interp] Depth128 (docs/873); the literal read
        add eax, ebp          // garbage there and faulted inside YrDescribe's __try (player log 2026-12-12)
        push eax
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
