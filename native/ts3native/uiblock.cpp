// [UiBlock]: the vertices of a finished UI window lie side by side. Included by ts3native.cpp after uiwarm.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67]:
//   - Renderable2D: vertex ring head +4 (first +4, last +8), vertex count +10h, node pool +14h (its ring of free nodes at pool+4), last
//     appended node +18h, batches +1Ch..+20h (14h bytes, node BEFORE the batch at +10h), text spans +2Ch..+30h (18h bytes, first
//     vertex index +4, node before it +8; not set when the index is 0, and not read then: 0x5063E9). Node: 24h bytes, next, prev, 7 dwords.
//   - Vertices are appended by 0x507270 only, from the pool's free ring or as a new heap block each (0x50D5A0). The recorder hands a
//     renderable out in UTFWinRC_CommitRenderable 0x50E710 (recorder = RC + 60h, its renderable at +4, cleared by 0x505B80): with
//     RC+94h = 0 it is put on a list for later drawing, with 1 it is drawn on the spot.
//   - Renderable2D_Reset 0x508BC0 (callers: return to pool 0x5099C0, destructor 0x509890) is the only place that takes the nodes away.
//   - Renderable2D_Alloc 0x5065B0 gives pool manager+14h to the main thread and manager+24h to every other thread; manager = [0x11CC9B0].
//   - UIRenderer_FillVB 0x723F50 (main thread, inside the flush 0x7243B0) follows the links from the batches' first nodes every frame:
//     3 % of the main thread, about 3/4 of it waiting for the next node.
//
// Before a recorded renderable is published its nodes are copied, in order, into one block of our own arena; the ring and all pointers
// into it are moved over, and the old nodes go back to the front of the pool's free ring (the next window is recorded into warm memory).
// The format stays the game's, so everything that reads or writes vertices (glyph UVs, 0x505EF0) works on the nodes that are drawn.
// The reset hook takes a block out of the ring before the game sees it: no node of ours ever reaches the pool or the game's heap.
// Arena memory is never given back or unmapped, and a free block keeps its links: a late reader sees old vertices, as with the pool.
// Enabled: 1 = on, 2 = check (copied, compared vertex by vertex, then undone: the game's nodes are drawn), 3 = every second renderable,
// with FillVB timed: cycles per vertex for both kinds, by least squares over the flushes.

static const DWORD UBK_COMMIT = TS3A(0x0050E710), UBK_RESET = TS3A(0x00508BC0), UBK_FILL = TS3A(0x00723F50), UBK_MGR = TS3A(0x011CC9B0);
static const u8 kUbkCommit[7] = {0x55, 0x56, 0x8B, 0xF1, 0x8D, 0x4E, 0x60};  // push ebp; push esi; mov esi,ecx; lea ecx,[esi+60h]
static const u8 kUbkReset[5] = {0x83, 0xEC, 0x14, 0x53, 0x55};               // sub esp,14h; push ebx; push ebp
static const u8 kUbkFill[5] = {0x55, 0x8B, 0xEC, 0x6A, 0xFF};                // push ebp; mov ebp,esp; push -1

struct UbkNode { UbkNode *next, *prev; DWORD v[7]; };
struct UbkBatch { DWORD texture, mask, type, count; UbkNode* before; };
struct UbkSpan { DWORD font, first; UbkNode* before; DWORD rest[3]; };
struct UbkR2d {
    DWORD vtbl;
    UbkNode *first, *last;  // +4: the ring's head, laid out like a node's next and prev
    DWORD allocator, count;
    u8* pool;
    UbkNode* tail;
    UbkBatch *batch, *batchEnd, *batchCap;
    DWORD allocator2;
    UbkSpan *span, *spanEnd;
};
struct UbkBlock { UbkR2d* owner; UbkBlock* nextFree; DWORD n, cls; UbkNode node[1]; };  // owner NULL = free
static_assert(sizeof(UbkNode) == 0x24 && sizeof(UbkBatch) == 0x14 && sizeof(UbkSpan) == 0x18 && offsetof(UbkR2d, pool) == 0x14 &&
              offsetof(UbkR2d, batch) == 0x1C && offsetof(UbkR2d, span) == 0x2C && offsetof(UbkBlock, node) == 0x10, "game layout");

typedef void(__fastcall* UbkCommitFn)(u8* rc);
typedef void(__fastcall* UbkResetFn)(UbkR2d* r);
typedef void(__fastcall* UbkFillFn)(u8* self);
static UbkCommitFn g_ubkCommitOrig;
static UbkResetFn g_ubkResetOrig;
static UbkFillFn g_ubkFillOrig;

enum { kUbkMaxNodes = 1820, kUbkClasses = 65, kUbkCommitStep = 0x10000, kUbkSaved = 512 };  // 1820 nodes = 64 KB
static u8* const* g_ubkMgr = (u8* const*)(uintptr_t)UBK_MGR;
static u8* g_ubkArena;
static DWORD g_ubkSize, g_ubkCommitted, g_ubkUsed;  // bytes
static UbkBlock* g_ubkFree[kUbkClasses];
static SRWLOCK g_ubkLock = SRWLOCK_INIT;  // arena, free lists, the counters of the release side; innermost lock
static UINT g_ubkMode, g_ubkMin;
static volatile LONG g_ubkDead;  // 1 = no new blocks; blocks in use are still taken back
static DWORD g_ubkPainter;       // the one thread that makes blocks

// painter thread only
static DWORD g_ubkTick, g_ubkCalls, g_ubkMade, g_ubkMadeNodes, g_ubkSmall, g_ubkBig, g_ubkMain, g_ubkOther, g_ubkOdd, g_ubkNoMem, g_ubkSkipped;
static DWORD g_ubkChecked, g_ubkWrong;
static unsigned __int64 g_ubkCyc;
static UbkNode* g_ubkOld[kUbkSaved];
// under the lock
static DWORD g_ubkLive, g_ubkLiveBytes, g_ubkGoneMain, g_ubkGonePainter, g_ubkGoneOther, g_ubkLate;

static inline UbkNode* UbkHead(UbkR2d* r) { return (UbkNode*)&r->first; }
static inline bool UbkOurs(const void* p) { return (DWORD)((uintptr_t)p - (uintptr_t)g_ubkArena) < g_ubkSize; }

static void UbkOff(const char* why) {
    if (InterlockedExchange(&g_ubkDead, 1) == 0) Log("uiblock: switched off: %s", why);
}

// Size classes in lines of 64 bytes: 1..16, then eight steps per doubling. Returns the class, *lines = its size.
static DWORD UbkClass(DWORD n, DWORD* lines) {
    DWORD l = (DWORD)(offsetof(UbkBlock, node) + n * sizeof(UbkNode) + 63) / 64, s = 0;
    while (l > 16) l = (l + 1) / 2, ++s;
    *lines = l << s;
    return s * 8 + l;
}

static UbkBlock* UbkNew(UbkR2d* r, DWORD n) {
    DWORD lines;
    const DWORD cls = UbkClass(n, &lines), bytes = lines * 64;
    AcquireSRWLockExclusive(&g_ubkLock);
    UbkBlock* b = g_ubkFree[cls];
    if (b) {
        g_ubkFree[cls] = b->nextFree;
    } else if (g_ubkUsed + bytes <= g_ubkSize) {
        const DWORD need = (g_ubkUsed + bytes + kUbkCommitStep - 1) & ~(DWORD)(kUbkCommitStep - 1);
        if (need <= g_ubkCommitted || VirtualAlloc(g_ubkArena + g_ubkCommitted, need - g_ubkCommitted, MEM_COMMIT, PAGE_READWRITE)) {
            if (need > g_ubkCommitted) g_ubkCommitted = need;
            b = (UbkBlock*)(g_ubkArena + g_ubkUsed);
            g_ubkUsed += bytes;
        }
    }
    if (b) b->owner = r, b->nextFree = NULL, b->n = n, b->cls = cls, ++g_ubkLive, g_ubkLiveBytes += bytes;
    ReleaseSRWLockExclusive(&g_ubkLock);
    return b;
}

static void UbkFreeLocked(UbkBlock* b) {
    DWORD lines;
    UbkClass(b->n, &lines);
    b->owner = NULL;
    b->nextFree = g_ubkFree[b->cls];
    g_ubkFree[b->cls] = b;
    --g_ubkLive, g_ubkLiveBytes -= lines * 64;
}

// The ring in order, with the batches and spans that point at a node. apply = false: copies the vertices to `to` and checks that every
// pointer is met; apply = true (after a good check): moves the pointers over.
static bool UbkPass(UbkR2d* r, UbkNode* to, bool apply) {
    UbkNode *const head = UbkHead(r), *p = r->first, *last = head;
    UbkBatch* b = r->batch;
    UbkSpan* s = r->span;
    const DWORD n = r->count;
    while (b < r->batchEnd && b->before == head) ++b;
    for (DWORD i = 0; i < n; i++) {
        if (p == head || !p) return false;
        UbkNode* const q = to + i;
        if (!apply) {
            q->next = q + 1, q->prev = q - 1;
            for (int k = 0; k < 7; k++) q->v[k] = p->v[k];
        }
        for (; b < r->batchEnd && b->before == p; ++b)
            if (apply) b->before = q;
        for (; s < r->spanEnd && (s->first == 0 || s->before == p); ++s)
            if (apply && s->first) s->before = q;
        last = p;
        p = p->next;
    }
    while (s < r->spanEnd && s->first == 0) ++s;
    return p == head && r->last == last && r->tail == last && b == r->batchEnd && s == r->spanEnd;
}

static bool UbkSame(const UbkNode* a, const UbkNode* b, DWORD n) {
    for (; n; --n, a = a->next, b = b->next)
        if (memcmp(a->v, b->v, sizeof(a->v)) != 0) return false;
    return true;
}

// Mode 2: the renderable stands on the block, the old nodes f..l are still linked. g_ubkOld holds the old pointers (batches, then spans).
static bool UbkCheck(UbkR2d* r, UbkNode* f) {
    UbkNode* const head = UbkHead(r);
    bool ok = UbkSame(f, r->first, r->count);
    DWORD k = 0, back = 0;
    for (UbkBatch* b = r->batch; b < r->batchEnd; ++b, ++k)
        ok = UbkSame(g_ubkOld[k] == head ? f : g_ubkOld[k]->next, b->before->next, b->count) && ok;
    for (UbkSpan* s = r->span; s < r->spanEnd; ++s, ++k)
        if (s->first) ok = UbkOurs(s->before) && UbkSame(g_ubkOld[k], s->before, 1) && ok;
    for (UbkNode* p = r->last; p != head && back <= r->count; p = p->prev) ++back;
    return ok && back == r->count && r->last->next == head;
}

static void UbkCheckAndUndo(UbkR2d* r, UbkBlock* b, UbkNode* f, UbkNode* l) {
    ++g_ubkChecked;
    if (!UbkCheck(r, f) && ++g_ubkWrong <= 10)
        Log("uiblock MISMATCH renderable %p, %lu vertices, %lu batches", r, r->count, (DWORD)(r->batchEnd - r->batch));
    DWORD k = 0;
    for (UbkBatch* q = r->batch; q < r->batchEnd; ++q) q->before = g_ubkOld[k++];
    for (UbkSpan* s = r->span; s < r->spanEnd; ++s) s->before = g_ubkOld[k++];
    r->first = f, r->last = l, r->tail = l;  // f->prev and l->next were left alone
    AcquireSRWLockExclusive(&g_ubkLock);
    UbkFreeLocked(b);
    ReleaseSRWLockExclusive(&g_ubkLock);
}

static bool UbkCompact(UbkR2d* r) {
    if (g_ubkMode == 2) {
        const DWORD nb = (DWORD)(r->batchEnd - r->batch), ns = (DWORD)(r->spanEnd - r->span);
        if (nb + ns > kUbkSaved) { ++g_ubkBig; return false; }
        for (DWORD i = 0; i < nb; i++) g_ubkOld[i] = r->batch[i].before;
        for (DWORD i = 0; i < ns; i++) g_ubkOld[nb + i] = r->span[i].before;
    }
    UbkBlock* const b = UbkNew(r, r->count);
    if (!b) { ++g_ubkNoMem; return false; }
    if (!UbkPass(r, b->node, false)) {  // not the shape we know: the renderable was only read
        ++g_ubkOdd;
        AcquireSRWLockExclusive(&g_ubkLock);
        UbkFreeLocked(b);
        ReleaseSRWLockExclusive(&g_ubkLock);
        return false;
    }
    UbkPass(r, b->node, true);
    UbkNode *const head = UbkHead(r), *const f = r->first, *const l = r->last, *const e = b->node + b->n - 1;
    b->node[0].prev = head, e->next = head;
    r->first = b->node, r->last = e, r->tail = e;
    if (g_ubkMode == 2) { UbkCheckAndUndo(r, b, f, l); return true; }
    UbkNode *const pool = (UbkNode*)(r->pool + 4), *const h = pool->next;  // h = the pool's head itself when it is empty
    pool->next = f, f->prev = pool;
    l->next = h, h->prev = l;
    g_ubkMadeNodes += b->n;
    ++g_ubkMade;
    return true;
}

static void UbkLine() {
    const DWORD now = GetTickCount();
    if (now - g_ubkTick < 60000u) return;
    g_ubkTick = now;
    AcquireSRWLockShared(&g_ubkLock);
    const DWORD live = g_ubkLive, bytes = g_ubkLiveBytes, used = g_ubkUsed, gm = g_ubkGoneMain, gp = g_ubkGonePainter, go = g_ubkGoneOther, late = g_ubkLate;
    ReleaseSRWLockShared(&g_ubkLock);
    Log("uiblock: %s: %lu commits, %lu moved (%lu vertices, %lu cycles each), %lu blocks in use (%lu KB, arena %lu KB); left alone: %lu small, "
        "%lu too big, %lu main-thread, %lu other thread, %lu odd, %lu no room, %lu in turn; taken back by main %lu, painter %lu, other %lu; "
        "late appends %lu; checked %lu, wrong %lu",
        g_ubkDead ? "stopped" : g_ubkMode == 2 ? "check" : g_ubkMode == 3 ? "in turns" : "on", g_ubkCalls, g_ubkMade, g_ubkMadeNodes,
        (DWORD)(g_ubkMadeNodes ? g_ubkCyc / g_ubkMadeNodes : 0), live, bytes / 1024, used / 1024, g_ubkSmall, g_ubkBig, g_ubkMain, g_ubkOther,
        g_ubkOdd, g_ubkNoMem, g_ubkSkipped, gm, gp, go, late, g_ubkChecked, g_ubkWrong);
}

static void UbkBeforeCommit(u8* rc) {
    UbkR2d* const r = *(UbkR2d* const*)(rc + 0x64);
    if (g_ubkDead || !r || rc[0x94]) return;
    const DWORD tid = __readfsdword(0x24);
    const u8* const mgr = *g_ubkMgr;
    if (tid == g_mainTid || !mgr || r->pool != mgr + 0x24) return;  // main's pool: main's own drawing (and no counter races with it)
    if (!g_ubkPainter) g_ubkPainter = tid;
    if (tid != g_ubkPainter) { ++g_ubkOther; return; }  // an approximate count
    if ((++g_ubkCalls & 63) == 0) UbkLine();
    if (r->count < g_ubkMin) { ++g_ubkSmall; return; }
    if (r->count > kUbkMaxNodes) { ++g_ubkBig; return; }
    if (UbkOurs(r->first)) { ++g_ubkOdd; return; }  // moved already: not expected
    if (g_ubkMode == 3 && (g_ubkCalls * 0x9E3779B1u) >> 31) { ++g_ubkSkipped; return; }
    const unsigned __int64 t = __rdtsc();
    if (UbkCompact(r)) g_ubkCyc += __rdtsc() - t;
}

static void __fastcall UbkCommitHook(u8* rc) {
    UbkBeforeCommit(rc);
    g_ubkCommitOrig(rc);
}

// Takes our block out of the ring; what the game may have appended behind it stays for the game.
static void UbkTakeBack(UbkR2d* r) {
    UbkBlock* const b = (UbkBlock*)((u8*)r->first - offsetof(UbkBlock, node));
    UbkNode* const head = UbkHead(r);
    if (((uintptr_t)b & 63) || b->owner != r) {
        UbkOff("a renderable does not own the block it stands on");
        r->first = r->last = head;  // the block is lost, the pool stays clean
        return;
    }
    const DWORD tid = __readfsdword(0x24);
    AcquireSRWLockExclusive(&g_ubkLock);
    UbkNode* const rest = b->node[b->n - 1].next;
    r->first = rest;  // = head when nothing was appended
    rest->prev = head;
    if (rest == head) r->last = head;
    else ++g_ubkLate;
    if (tid == g_mainTid) ++g_ubkGoneMain;
    else if (tid == g_ubkPainter) ++g_ubkGonePainter;
    else ++g_ubkGoneOther;
    UbkFreeLocked(b);
    ReleaseSRWLockExclusive(&g_ubkLock);
}

static void __fastcall UbkResetHook(UbkR2d* r) {
    if (UbkOurs(r->first)) UbkTakeBack(r);
    g_ubkResetOrig(r);
}

// Mode 3. Every flush gives one equation: cycles = a * vertices in blocks + b * vertices in the game's nodes + c * vertices of small
// batches + d. Least squares over a minute; main thread only.
enum { kUbkX = 4 };
static double g_ubkM[kUbkX][kUbkX + 1];
static DWORD g_ubkFlushes, g_ubkFillTick, g_ubkVerts[3];
static unsigned __int64 g_ubkFillCyc;

static bool UbkSolve(double m[kUbkX][kUbkX + 1], double* x) {
    for (int c = 0; c < kUbkX; c++) {
        int p = c;
        for (int i = c + 1; i < kUbkX; i++)
            if (fabs(m[i][c]) > fabs(m[p][c])) p = i;
        if (fabs(m[p][c]) < 1e-6) return false;
        for (int k = 0; k <= kUbkX; k++) { const double t = m[c][k]; m[c][k] = m[p][k]; m[p][k] = t; }
        for (int i = 0; i < kUbkX; i++) {
            if (i == c) continue;
            const double q = m[i][c] / m[c][c];
            for (int k = c; k <= kUbkX; k++) m[i][k] -= q * m[c][k];
        }
    }
    for (int i = 0; i < kUbkX; i++) x[i] = m[i][kUbkX] / m[i][i];
    return true;
}

static void UbkSample(const DWORD* n, DWORD cycles) {
    const double x[kUbkX] = {(double)n[0], (double)n[1], (double)n[2], 1.0};
    for (int i = 0; i < kUbkX; i++) {
        for (int k = 0; k < kUbkX; k++) g_ubkM[i][k] += x[i] * x[k];
        g_ubkM[i][kUbkX] += x[i] * (double)cycles;
    }
    for (int i = 0; i < 3; i++) g_ubkVerts[i] += n[i];
    ++g_ubkFlushes;
    g_ubkFillCyc += cycles;
}

static void UbkFillLine() {
    const DWORD now = GetTickCount();
    if (now - g_ubkFillTick < 60000u) return;
    g_ubkFillTick = now;
    double x[kUbkX];
    const DWORD all = g_ubkVerts[0] + g_ubkVerts[1] + g_ubkVerts[2];
    if (all && UbkSolve(g_ubkM, x))
        Log("uiblock: FillVB cycles per vertex: %ld in blocks, %ld in the game's nodes, %ld in small batches, %ld per flush "
            "(%lu / %lu / %lu vertices, %lu flushes, %lu cycles per vertex over all)",
            (LONG)x[0], (LONG)x[1], (LONG)x[2], (LONG)x[3], g_ubkVerts[0], g_ubkVerts[1], g_ubkVerts[2], g_ubkFlushes, (DWORD)(g_ubkFillCyc / all));
    memset(g_ubkM, 0, sizeof(g_ubkM)), memset(g_ubkVerts, 0, sizeof(g_ubkVerts));
    g_ubkFlushes = 0, g_ubkFillCyc = 0;
}

static void __fastcall UbkFillHook(u8* self) {
    DWORD n[3] = {0, 0, 0};
    const DWORD draws = *(const DWORD*)(self + 8);  // draw i: vertices at +120h + 18h * i, first node at +128h + 18h * i
    for (DWORD i = 0; i < draws; i++) {
        const u8* const d = self + 0x120 + i * 0x18;
        const DWORD c = *(const DWORD*)d;
        n[c < g_ubkMin ? 2 : UbkOurs(*(const void* const*)(d + 8)) ? 0 : 1] += c;
    }
    const unsigned __int64 t0 = __rdtsc();
    g_ubkFillOrig(self);
    const unsigned __int64 t = __rdtsc() - t0;
    if (t < 3000000u) UbkSample(n, (DWORD)t);  // longer: the thread was switched out
    if ((g_ubkFlushes & 255) == 0) UbkFillLine();
}

static bool UbkInit(UINT mode, DWORD minVertices, DWORD mb) {
    g_ubkArena = (u8*)VirtualAlloc(NULL, mb << 20, MEM_RESERVE, PAGE_READWRITE);
    if (!g_ubkArena) return false;
    g_ubkSize = mb << 20;
    g_ubkMode = mode, g_ubkMin = minVertices;
    g_ubkTick = g_ubkFillTick = GetTickCount();
    return true;
}

static bool ApplyUiBlock(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"UiBlock", L"Enabled", 0, ini);
    if (!mode) return false;
    if (mode > 3) { Log("SKIP uiblock: Enabled=%u is not 0 to 3", mode); return false; }
    if (!Matches((const u8*)(uintptr_t)UBK_COMMIT, kUbkCommit, sizeof(kUbkCommit)) ||
        !Matches((const u8*)(uintptr_t)UBK_RESET, kUbkReset, sizeof(kUbkReset)) ||
        (mode == 3 && !Matches((const u8*)(uintptr_t)UBK_FILL, kUbkFill, sizeof(kUbkFill)))) {
        Log("SKIP uiblock: bytes at 0x%08lX, 0x%08lX or 0x%08lX differ (another mod?): not installed", UBK_COMMIT, UBK_RESET, UBK_FILL);
        return false;
    }
    const int least = Clamp((int)GetPrivateProfileIntW(L"UiBlock", L"MinVertices", 8, ini), 2, 64);
    const int mb = Clamp((int)GetPrivateProfileIntW(L"UiBlock", L"ArenaMB", 4, ini), 1, 16);
    if (!UbkInit(mode, (DWORD)least, (DWORD)mb)) { Log("SKIP uiblock: no address space for %d MB", mb); return false; }
    // the way back first: without blocks it only looks at one pointer
    if (!InstallDetour("UI renderable reset (uiblock)", UBK_RESET, kUbkReset, sizeof(kUbkReset), (void*)UbkResetHook, &g_ubkResetOrig)) return false;
    if (mode == 3 && !InstallDetour("UI vertex copy (uiblock)", UBK_FILL, kUbkFill, sizeof(kUbkFill), (void*)UbkFillHook, &g_ubkFillOrig)) return false;
    if (!InstallDetour("UI renderable commit (uiblock)", UBK_COMMIT, kUbkCommit, sizeof(kUbkCommit), (void*)UbkCommitHook, &g_ubkCommitOrig)) return false;
    Log("OK   uiblock: vertices of a finished UI window go into one block (%s, from %d vertices, arena %d MB)",
        mode == 2 ? "CHECK: the game's nodes are drawn" : mode == 3 ? "every second one, timed" : "on", least, mb);
    return true;
}
