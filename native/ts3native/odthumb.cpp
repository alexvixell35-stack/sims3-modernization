// [ThumbDrainCap] (docs/12290, own block ts3native_odthumb), off by default. Included by ts3native.cpp (one translation unit).
// ObjectDesignerService_Update 0xB3A960 (main thread, under lock 0x106B874) calls ProcessThumbnailRequests 0xB373A0,
// which empties the whole thumbnail request map (+0x214, head +0x218, count +0x220) in one frame: no count cap, no
// deadline. Each pass erases the map's head first (0xB33670 at 0xB3744E), then builds that request's TextureBuilder.
// Opening a Buy/Build catalog page queues one request per swatch, so that frame pays for the whole page.
// The cap stops the loop after MaxPerFrame requests or BudgetUs microseconds; the rest stay in EA's map, in order, for
// the next frame's Update. At least one request runs per frame, so the queue always drains.
//
// Sites [verified, disassembly of the Steam TS3W.exe 1.67]:
//  1. 0xB3A9BF `call 0xB373A0` in Update (the only caller; no vtable or other reference): pointed at OdtBeginStub,
//     which counts the drain and starts its budget, then jumps to 0xB373A0 (an entry detour there still runs).
//  2. 0xB37730 back-edge `cmp dword [edi+220h],0 / jne 0xB373D2` (13 bytes; also the target of the two release paths
//     at 0xB374A8 / 0xB374D1): OdtBackStub. Empty map: EA's exit 0xB3773D. Otherwise OdtMore decides: next request
//     (0xB373D2) or the same exit. esp and edi are the loop's own at both targets.
//  3. 0xB3ABC8 end of Update `xor ecx,ecx / lea edx,[esi+5Ch] / xchg [edx],ecx` clears the "work pending" flag +0x5C
//     (set by every request insert, read by 0xB32950: the script icall 0x787740 and the BlueprintHelper wait loop
//     0xC9FB50, which yields until the flag clears). OdtClearStub keeps it 1 while requests are left, so those waiters
//     still wait for every request; without the cap the map is always empty here (lock held) and the flag clears as before.
// Not capped: presets 0xB34A50 (BlueprintHelper reads preset pattern data after that same wait; count first), hair
// swatches 0xB34750, large patterns 0xB37DA0 (one request per frame already).
static const DWORD ODT_CALL = TS3A(0x00B3A9BF), ODT_FN = TS3A(0x00B373A0), ODT_BACK = TS3A(0x00B37730), ODT_LOOP = TS3A(0x00B373D2),
                   ODT_EXIT = TS3A(0x00B3773D), ODT_CLEAR = TS3A(0x00B3ABC8), ODT_CLEAR_BACK = TS3A(0x00B3ABCF);
// own exported block, not versioned; read back with the "thumb drain cap:" counters line. Append at the end only.
struct OdtCounters {
    LONG odtOn;        // +0x00, 1 = the three sites are patched, -1 = their bytes differ (not installed)
    LONG odtDrains;    // +0x04, ProcessThumbnailRequests 0xB373A0 calls with a non-empty queue
    LONG odtReqs;      // +0x08, requests those calls handled
    LONG odtCut;       // +0x0C, calls stopped by MaxPerFrame or BudgetUs with requests left for the next frame
    LONG odtMaxQueue;  // +0x10, longest queue seen at a call's start
};
extern "C" __declspec(dllexport) OdtCounters ts3native_odthumb = {};
static const u8 kOdtCall[5] = {0xE8, 0xDC, 0xC9, 0xFF, 0xFF};
static const u8 kOdtBack[13] = {0x83, 0xBF, 0x20, 0x02, 0x00, 0x00, 0x00, 0x0F, 0x85, 0x95, 0xFC, 0xFF, 0xFF};
static const u8 kOdtClear[7] = {0x33, 0xC9, 0x8D, 0x56, 0x5C, 0x87, 0x0A};
static DWORD g_odtFn = ODT_FN, g_odtLoop = ODT_LOOP, g_odtExit = ODT_EXIT, g_odtClearBack = ODT_CLEAR_BACK;  // the stubs' jump targets
static LONG g_odtCap = 8, g_odtN;  // cap per drain (0 = no cap), requests done in this drain (main thread only)
static LONGLONG g_odtBudget, g_odtStart;  // QPC ticks (0 = no budget), drain start

// a drain starts: queue length at entry (EA's count +0x220)
static void __stdcall OdtBegin(DWORD queued) {
    OdtCounters& k = ts3native_odthumb;
    g_odtN = 0;
    if (!queued) return;
    InterlockedIncrement(&k.odtDrains);
    Max(&k.odtMaxQueue, (LONG)queued);
    if (g_odtBudget) {
        LARGE_INTEGER t;
        QueryPerformanceCounter(&t);
        g_odtStart = t.QuadPart;
    }
}

// one request done and more are queued: 1 = take the next one, 0 = leave the rest for the next frame
static int __stdcall OdtMore() {
    OdtCounters& k = ts3native_odthumb;
    InterlockedIncrement(&k.odtReqs);
    bool cut = g_odtCap && ++g_odtN >= g_odtCap;
    if (!cut && g_odtBudget) {
        LARGE_INTEGER t;
        QueryPerformanceCounter(&t);
        cut = t.QuadPart - g_odtStart >= g_odtBudget;
    }
    if (!cut) return 1;
    InterlockedIncrement(&k.odtCut);
    return 0;
}

static __declspec(naked) void OdtBeginStub() {
    __asm {
        pushad
        push dword ptr [ecx + 0x220]
        call OdtBegin
        popad
        jmp dword ptr [g_odtFn]
    }
}

// the last request of a drain is counted here too (map empty: straight to EA's exit)
static __declspec(naked) void OdtBackStub() {
    __asm {
        cmp dword ptr [edi + 0x220], 0
        je last
        pushad
        call OdtMore
        test eax, eax
        popad
        jz done
        jmp dword ptr [g_odtLoop]
    last:
        lock inc dword ptr [ts3native_odthumb.odtReqs]
    done:
        jmp dword ptr [g_odtExit]
    }
}

// EA's flag clear, with flag = (requests left) instead of 0
static __declspec(naked) void OdtClearStub() {
    __asm {
        xor ecx, ecx
        cmp dword ptr [esi + 0x220], ecx
        setne cl
        lea edx, [esi + 0x5C]
        xchg dword ptr [edx], ecx
        jmp dword ptr [g_odtClearBack]
    }
}

static void OdtRel(u8* b, u8 op, const u8* at, const void* to) {
    b[0] = op;
    *(LONG*)(b + 1) = (LONG)((uintptr_t)to - ((uintptr_t)at + 5));
}

// at[] = where the 3 sites live (the game, or dummies in the selftest). All three or none: a cap without the flag
// fix would let the BlueprintHelper wait end with requests left.
static bool OdtPatch(u8* const at[3]) {
    if (!Matches(at[0], kOdtCall, 5) || !Matches(at[1], kOdtBack, 13) || !Matches(at[2], kOdtClear, 7)) return false;
    u8 back[13], clear[7], call[5];
    memset(back, 0xCC, sizeof(back));
    OdtRel(back, 0xE9, at[1], &OdtBackStub);
    OdtRel(clear, 0xE9, at[2], &OdtClearStub);
    clear[5] = 0x66, clear[6] = 0x90;
    OdtRel(call, 0xE8, at[0], &OdtBeginStub);
    // a failed write puts back the sites already written, so a partial patch never stays live
    if (!Write(at[2], clear, 7)) return false;
    if (!Write(at[1], back, 13)) { Write(at[2], kOdtClear, 7); return false; }
    if (!Write(at[0], call, 5)) { Write(at[1], kOdtBack, 13); Write(at[2], kOdtClear, 7); return false; }
    return true;
}

static bool ApplyThumbDrainCap(const wchar_t* ini) {
    OdtCounters& k = ts3native_odthumb;
    if (!GetPrivateProfileIntW(L"ThumbDrainCap", L"Enabled", 0, ini)) { Log("thumb drain cap off (Enabled=0)"); return false; }
#ifdef TS3A_TABLE
    static const volatile DWORD site = ODT_CALL;  // 0 = no row on this build; volatile keeps the rest reachable for /W4 /WX
    if (ts3a_noaddr || !site) { Log("SKIP thumb drain cap: no address on this build, docs/12290"); return false; }
#endif
    g_odtCap = (LONG)GetPrivateProfileIntW(L"ThumbDrainCap", L"MaxPerFrame", 8, ini);
    const LONG us = (LONG)GetPrivateProfileIntW(L"ThumbDrainCap", L"BudgetUs", 2000, ini);
    if (g_odtCap < 0) g_odtCap = 0;
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    g_odtBudget = us > 0 ? f.QuadPart * us / 1000000 : 0;
    u8* const at[3] = {(u8*)(uintptr_t)ODT_CALL, (u8*)(uintptr_t)ODT_BACK, (u8*)(uintptr_t)ODT_CLEAR};
    if (!OdtPatch(at)) {
        k.odtOn = -1;
        Log("SKIP thumb drain cap: bytes at 0x%08X / 0x%08X / 0x%08X differ: not installed", ODT_CALL, ODT_BACK, ODT_CLEAR);
        return false;
    }
    k.odtOn = 1;
    Log("OK   thumb drain cap (docs/12290): ObjectDesigner thumbnail requests %ld per frame (0 = no cap), budget %ld us", g_odtCap, us);
    return false;
}

// docs/12290: one line with the counters, from the periodic counter log (ts3native.cpp)
static void OdtLogCounters() {
    const OdtCounters& k = ts3native_odthumb;
    if (k.odtOn != 1) return;
    Log("thumb drain cap: drains %ld, requests %ld, cut %ld, longest queue %ld", k.odtDrains, k.odtReqs, k.odtCut, k.odtMaxQueue);
}
