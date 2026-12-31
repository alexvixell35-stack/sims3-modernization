// [UiWarm]: the vertices of a UI window are fetched ahead of the game's copy. Included by ts3native.cpp after simloop.cpp.
//
// UIRenderer_FillVB 0x723F50 copies the vertices of every visible window each frame. A vertex is its own heap block in a linked list
// (node: next +0, prev +4, 7 dwords +8), so the copy waits for memory once per vertex: 3.5 % of the main thread, nearly all of it
// on that one read. The list of a window (Renderable2D) is a ring with its head at +4 (first +4, last +8); its batches are records
// of 14h bytes at +1Ch..+20h: {texture, mask, type, count +0Ch, node BEFORE the batch +10h} [verified disassembly 0x5063A0, 0x506410].
//
// So each batch can be followed from both ends: forward from its first node, backward from the node before the next batch (the last
// batch from the ring's last node). Before UIRenderer_DrawRenderable 0x724540 runs, up to 8 such chains are stepped in turn: their
// cache misses overlap instead of queueing. It only reads; the game's own code then does its work unchanged.
// Enabled: 1 = on, 3 = on and off in turns of 256 windows, with the cycles of both kinds (ours included) in one log line a minute.
static const DWORD UW_DRAW = TS3A(0x00724540);
static const u8 kUwDraw[9] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x83, 0xEC, 0x64};  // push ebp; mov ebp,esp; and esp,-10h; sub esp,64h
struct UwNode { UwNode *next, *prev; DWORD v[7]; };
struct UwBatch { DWORD texture, mask, type, count; UwNode* before; };
typedef void(__fastcall* UwDrawFn)(u8* self, void* edx, const DWORD* xform, u8* r2d);
static UwDrawFn g_uwDrawOrig;
static bool g_uwTime;
static DWORD g_uwTick, g_uwCalls, g_uwN[2], g_uwNodes[2];
static unsigned __int64 g_uwCyc[2];
static volatile LONG g_uwFault;
enum { kUwChains = 8, kUwMaxNodes = 4096, kUwMinNodes = 12 };

struct UwChain { const UwNode* n; DWORD left; bool back; };

// Returns the number of vertices in the window's batches; steps through at most kUwMaxNodes of them.
static DWORD UwWalk(const u8* r2d) {
    const UwBatch *b = *(const UwBatch* const*)(r2d + 0x1C), *const e = *(const UwBatch* const*)(r2d + 0x20);
    DWORD all = 0;
    for (const UwBatch* q = b; q < e; q++) all += q->count;
    if (all < kUwMinNodes) return all;
    UwChain c[kUwChains];
    DWORD n = 0, budget = kUwMaxNodes;
    bool second = false;  // the batch's back half is next
    for (;;) {
        while (n < kUwChains && b < e) {
            const DWORD half = b->count / 2;
            UwChain& k = c[n];
            if (!second) k.n = b->before, k.left = b->count - half, k.back = false;  // the step below goes to its first node
            else k.n = b + 1 < e ? b[1].before : *(const UwNode* const*)(r2d + 8), k.left = half, k.back = true;
            if (second) b++;
            second = !second;
            if (!k.left || !k.n) continue;
            _mm_prefetch((const char*)k.n, _MM_HINT_T0);
            n++;
        }
        if (!n) return all;
        for (DWORD i = 0; i < n;) {
            UwChain& k = c[i];
            const UwNode* const to = k.back ? k.n->prev : k.n->next;
            _mm_prefetch((const char*)to, _MM_HINT_T0);
            _mm_prefetch((const char*)to + 0x23, _MM_HINT_T0);
            k.n = to;
            if (--budget == 0) return all;
            if (--k.left == 0 || !to) k = c[--n];
            else i++;
        }
    }
}

static DWORD UwWarm(const u8* r2d) {
    __try { return UwWalk(r2d); }
    __except (EXCEPTION_EXECUTE_HANDLER) {
        if (InterlockedIncrement(&g_uwFault) == 1) Log("uiwarm: a window's vertex list could not be read: switched off");
        return 0;
    }
}

static void UwLine() {
    const DWORD now = GetTickCount();
    if (now - g_uwTick < 60000u) return;
    g_uwTick = now;
    static LONG lines;
    if (++lines <= 400)
        Log("uiwarm: off %lu windows, %lu cycles per vertex; on %lu windows, %lu cycles per vertex; %lu vertices a window", g_uwN[0],
            (DWORD)(g_uwNodes[0] ? g_uwCyc[0] / g_uwNodes[0] : 0), g_uwN[1], (DWORD)(g_uwNodes[1] ? g_uwCyc[1] / g_uwNodes[1] : 0),
            g_uwN[0] + g_uwN[1] ? (g_uwNodes[0] + g_uwNodes[1]) / (g_uwN[0] + g_uwN[1]) : 0);
    memset(g_uwN, 0, sizeof(g_uwN)), memset(g_uwNodes, 0, sizeof(g_uwNodes)), memset(g_uwCyc, 0, sizeof(g_uwCyc));
}

static void __fastcall UwDraw(u8* self, void* edx, const DWORD* xform, u8* r2d) {
    if (!self[4] || !r2d || g_uwFault) { g_uwDrawOrig(self, edx, xform, r2d); return; }  // +4: the renderer draws at all
    if (!g_uwTime) { UwWarm(r2d); g_uwDrawOrig(self, edx, xform, r2d); return; }
    const DWORD on = ++g_uwCalls >> 8 & 1;
    DWORD all = 0;
    const UwBatch *b = *(const UwBatch* const*)(r2d + 0x1C), *const e = *(const UwBatch* const*)(r2d + 0x20);
    for (; b < e; b++) all += b->count;
    const unsigned __int64 t0 = __rdtsc();
    if (on) UwWarm(r2d);
    g_uwDrawOrig(self, edx, xform, r2d);  // most copies run inside; a rest is copied at the next flush, in both kinds alike
    g_uwCyc[on] += __rdtsc() - t0, g_uwN[on]++, g_uwNodes[on] += all;
    if (!(g_uwCalls & 1023)) UwLine();
}

static bool ApplyUiWarm(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"UiWarm", L"Enabled", 0, ini);
    if (!mode) return false;
    if (!Matches((const u8*)(uintptr_t)UW_DRAW, kUwDraw, sizeof(kUwDraw))) { Log("SKIP uiwarm: bytes at 0x%08lX differ", UW_DRAW); return false; }
    g_uwTime = mode == 3, g_uwTick = GetTickCount();
    g_uwDrawOrig = (UwDrawFn)InstallDetour("UI window draw (uiwarm)", UW_DRAW, kUwDraw, sizeof(kUwDraw), (void*)UwDraw, &g_uwDrawOrig);
    if (!g_uwDrawOrig) return false;
    Log("OK   uiwarm: window vertices are fetched ahead%s", g_uwTime ? " (on and off in turns, timed)" : "");
    return true;
}
