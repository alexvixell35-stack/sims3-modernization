// [RigBudget] (2026-12-22): a time budget for the light on objects. Included by ts3native.cpp after casortmemo.cpp (PatchCalls).
//
// Every object keeps the light that falls on it (EA: LightRig). What changes it, a move, a lamp, a lot that streams in, marks it:
// 0x6B7070 sets bit 8 of +0x224 and puts it in a hash set of the light grid (grid +0x10: buckets +4, bucket count +8, entries
// +0xC). Once a frame LightManager_FrameUpdate 0x6B0500 calls 0x6B5DA0, which works out every rig of the set again (0x6BBF90: the
// lamps of the cells around it) and empties the set, however many there are. [measured, Icopolis 1222m, camera moving: 909 of
// 2,763 frames of 30 ms and more had 15 ms and more of light update, 37 ms on average; stacks: 0x6B5DF7 > 0x6BBC96 > 0x6BB2B3]
// Fix: the call at 0x6B0566 stops after BudgetUs. The other rigs stay marked and in the set for the next frame, so nothing is
// lost: a mark finds bit 8 set, a destroyed rig takes itself out (0x6B60F0 / 0x6B5E30), and an object that is about to be drawn
// brings its own rig up to date first (0x70EACA > 0x6BBFE0, bit 8). A rig done that way is only taken out here (EA did it twice).
// The walk goes on at the bucket where the last frame stopped, so no rig waits forever.
// Runtime switch lrgMode (+0x4EF0, --ab rigbudget). Log "rig budget:" every 10 s with work.
//
static const DWORD LRG_SITE = TS3A(0x006B0566), LRG_FLUSH = TS3A(0x006B5DA0), LRG_ERASE = TS3A(0x007FABA0), LRG_UPDATE = TS3A(0x006BBF90), LRG_MARK = TS3A(0x006B7070);
static const u8 kLrgMark[6] = {0x53, 0x56, 0x8B, 0xF1, 0xB3, 0x08};  // push ebx; push esi; mov esi, ecx; mov bl, 8
typedef void(__fastcall* LrgFlushFn)(u8* grid);
typedef void(__fastcall* LrgRigFn)(u8* rig);
typedef DWORD(__fastcall* LrgEraseFn)(u8* set, void*, u8** rig);
static LrgFlushFn g_lrgFlush;
static LrgRigFn g_lrgUpdate, g_lrgMarkOrig;
static LrgEraseFn g_lrgErase;
static LONG g_lrgBudgetUs = 4000;
static DWORD g_lrgAt;  // bucket the walk goes on from
struct LrgSum { LONG frames, rigs, done, drawn, left, maxRigs, maxLeft, maxUs, over; LONGLONG us; };
static LrgSum g_lrgSum;
static DWORD g_lrgLogAt;
struct LrgSrc { DWORD ret; LONG n; };
static LrgSrc g_lrgSrc[20];

static void __fastcall LrgMarkCount(DWORD ret) {
    for (LrgSrc& s : g_lrgSrc)
        if (s.ret == ret || !s.ret) { s.ret = ret, s.n++; return; }
}
static __declspec(naked) void LrgMark() {  // ecx = the rig; counts the marks that take effect, by caller
    __asm {
        test byte ptr [ecx + 0x224], 8
        jne done
        push ecx
        mov ecx, dword ptr [esp + 4]
        call LrgMarkCount
        pop ecx
    done:
        jmp dword ptr [g_lrgMarkOrig]
    }
}

static void LrgLog() {
    const LrgSum s = g_lrgSum;
    char src[260];
    int at = 0;
    src[0] = 0;
    for (LrgSrc& x : g_lrgSrc)
        if (x.n && at < 220) at += sprintf_s(src + at, sizeof(src) - at, " %lX:%ld", x.ret, x.n), x.n = 0;
    Log("rig budget: mode %ld, %ld frames, rigs marked %ld (most %ld), worked out %ld, already done when drawn %ld, left for later %ld (most %ld), %ld ms, longest %ld.%ld ms, frames over 15 ms %ld; marks%s",
        ts3native_counters.lrgMode, s.frames, s.rigs, s.maxRigs, s.done, s.drawn, s.left, s.maxLeft, (LONG)(s.us / 1000), s.maxUs / 1000, s.maxUs / 100 % 10, s.over, src);
    memset(&g_lrgSum, 0, sizeof(g_lrgSum));
}

static LONG LrgWalk(u8* grid, LONG budgetUs, const LARGE_INTEGER& t0) {  // the rigs worked out
    u8* const set = grid + 0x10;
    const LONG n0 = *(LONG*)(set + 0xC);
    LONG done = 0;
    for (LONG i = 0; i < n0 && *(LONG*)(set + 0xC) > 0; i++) {
        u8*** const buckets = *(u8****)(set + 4);  // read again: an update may mark another rig
        const DWORD n = *(DWORD*)(set + 8);
        if (g_lrgAt >= n) g_lrgAt = 0;
        for (DWORD k = 0; k < n && !buckets[g_lrgAt]; k++) g_lrgAt = g_lrgAt + 1 < n ? g_lrgAt + 1 : 0;
        if (!buckets[g_lrgAt]) break;
        u8* rig = buckets[g_lrgAt][0];
        g_lrgErase(set, NULL, &rig);
        if (!(rig[0x224] & 8)) { g_lrgSum.drawn++; continue; }
        g_lrgUpdate(rig);
        if ((++done & 3) == 0 && UsSince(t0) >= budgetUs) break;
    }
    return done;
}

static void __fastcall LrgFlushHook(u8* grid) {
    const LONG n0 = *(LONG*)(grid + 0x1C);
    if (!n0) { g_lrgFlush(grid); return; }
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    LrgSum& s = g_lrgSum;
    if (ts3native_counters.lrgMode) {
        for (int o = 0x38; o <= 0x3C; o += 4) if (*(LONG*)(grid + o) > 0) --*(LONG*)(grid + o);  // EA's two countdowns, once a call
        s.done += LrgWalk(grid, g_lrgBudgetUs, t0);
        const LONG left = *(LONG*)(grid + 0x1C);
        s.left += left;
        if (left > s.maxLeft) s.maxLeft = left;
    } else {
        g_lrgFlush(grid);
        s.done += n0;
    }
    const LONG us = (LONG)UsSince(t0);
    s.frames++, s.rigs += n0, s.us += us, s.over += us >= 15000;
    if (n0 > s.maxRigs) s.maxRigs = n0;
    if (us > s.maxUs) s.maxUs = us;
    const DWORD now = GetTickCount();
    if (now - g_lrgLogAt >= 10000) g_lrgLogAt = now, LrgLog();
}

static void InstallRigBudget(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"RigBudget", L"Enabled", 1, ini)) return;
    g_lrgBudgetUs = Clamp(GetPrivateProfileIntW(L"RigBudget", L"BudgetUs", 4000, ini), 500, 100000);
    g_lrgFlush = (LrgFlushFn)(uintptr_t)LRG_FLUSH, g_lrgErase = (LrgEraseFn)(uintptr_t)LRG_ERASE, g_lrgUpdate = (LrgRigFn)(uintptr_t)LRG_UPDATE;
    const CallSite site = {LRG_SITE, LRG_FLUSH, (void*)LrgFlushHook};
    if (!LRG_SITE || !PatchCalls("rig budget", &site, 1)) return;
    ts3native_counters.lrgMode = 1;
    InstallDetour("rig budget marks", LRG_MARK, kLrgMark, sizeof(kLrgMark), (void*)LrgMark, &g_lrgMarkOrig);  // counts only
}
