// uiblock.cpp: commit and reset hooks against copies of the game's append, batch, span and reset code; block arena; least squares.
struct UbtPool { DWORD pad; UbkNode ring; };  // the free ring at +4
struct UbtRc { u8 pad[0x64]; UbkR2d* r; u8 pad2[0x2C]; u8 now; u8 pad3[3]; };
struct UbtMgr { u8 pad[0x14]; UbtPool main; u8 pad2[0x200]; };  // the other pool lies inside, at +24h
static UbkNode g_ubtHeap[9000];
static DWORD g_ubtUsed, g_ubtCommits;

static UbkNode* UbtRing(UbkR2d& r) { return (UbkNode*)&r.first; }
static void __fastcall UbtCommit(u8* rc) { ++g_ubtCommits, ((UbtRc*)rc)->r = NULL; }

static void __fastcall UbtReset(UbkR2d* r) {  // 0x508BC0
    UbkNode *const p = (UbkNode*)(r->pool + 4), *const h = UbtRing(*r);
    if (r->first != h) {
        assert(!UbkOurs(r->first) && !UbkOurs(r->last));  // no node of ours reaches the pool
        p->prev->next = r->first, r->first->prev = p->prev;
        r->last->next = p, p->prev = r->last;
        r->first = r->last = h;
    }
    r->count = 0, r->batchEnd = r->batch, r->spanEnd = r->span;  // tail stays as it is
}

static void UbtAppend(UbkR2d& r, DWORD v) {  // 0x507270
    UbkNode *const p = (UbkNode*)(r.pool + 4), *const h = UbtRing(r);
    UbkNode* n = p->next;
    if (n == p) {
        assert(g_ubtUsed < _countof(g_ubtHeap));
        n = &g_ubtHeap[g_ubtUsed++ * 7919 % _countof(g_ubtHeap)];
    } else {
        p->next = n->next, n->next->prev = p;
    }
    for (DWORD k = 0; k < 7; k++) n->v[k] = v * 16 + k;
    n->next = h, n->prev = r.last, r.last->next = n, r.last = n;
    r.tail = n;
    ++r.count;
}
static void UbtBatch(UbkR2d& r, DWORD vertices, DWORD& v) {  // 0x507460 and its callers
    UbkBatch* const b = r.batchEnd++;
    b->texture = b->mask = b->type = 0;
    b->before = r.first == UbtRing(r) ? r.first : r.tail;
    b->count = vertices;
    while (vertices--) UbtAppend(r, v++);
}
static void UbtSpan(UbkR2d& r) {  // 0x5092A0: takes the tail even when the ring is empty
    UbkSpan* const s = r.spanEnd++;
    s->font = 0, s->first = r.count, s->before = r.tail;
}

static void UbtCheck(UbkR2d& r, DWORD v0, bool ours) {
    UbkNode* const h = UbtRing(r);
    DWORD i = 0;
    for (UbkNode* p = r.first; p != h; p = p->next, ++i) {
        assert(p->v[0] == (v0 + i) * 16 && p->v[6] == (v0 + i) * 16 + 6 && UbkOurs(p) == ours);
        assert(p->next->prev == p && p->prev->next == p);
        if (ours && i) assert(p == p->prev + 1);
    }
    assert(i == r.count && (!i || r.tail == r.last));
    DWORD at = 0;
    for (UbkBatch* b = r.batch; b < r.batchEnd; at += b->count, ++b)
        if (b->count) assert(b->before->next->v[0] == (v0 + at) * 16);
    for (UbkSpan* s = r.span; s < r.spanEnd; ++s)
        if (s->first && s->first < r.count) assert(s->before->next->v[0] == (v0 + s->first) * 16);
}
static DWORD UbtPoolSize(u8* pool) {
    UbkNode* const h = (UbkNode*)(pool + 4);
    DWORD n = 0;
    for (UbkNode* p = h->next; p != h; p = p->next, ++n) assert(!UbkOurs(p) && p->next->prev == p && n < _countof(g_ubtHeap));
    return n;
}

static void TestUiBlock() {
    static UbkR2d r[24];
    static UbkBatch batch[24][16];
    static UbkSpan span[24][16];
    static DWORD start[24];
    static bool ours[24];
    static UbtMgr mgr;
    UbtRc rc;
    memset(&rc, 0, sizeof(rc));
    u8 *const mgrAt = (u8*)&mgr, *const pool = mgrAt + 0x24, *const mainPool = mgrAt + 0x14;
    ((UbkNode*)(pool + 4))->next = ((UbkNode*)(pool + 4))->prev = (UbkNode*)(pool + 4);
    ((UbkNode*)(mainPool + 4))->next = ((UbkNode*)(mainPool + 4))->prev = (UbkNode*)(mainPool + 4);
    const DWORD savedMain = g_mainTid;
    g_mainTid = 0;  // this thread plays the painter
    g_ubkMgr = &mgrAt;
    g_ubkCommitOrig = UbtCommit, g_ubkResetOrig = UbtReset;
    assert(UbkInit(1, 8, 1));

    // size classes: big enough, never smaller for more vertices, one size per class
    DWORD before = 0;
    static DWORD sizeOf[kUbkClasses];
    for (DWORD n = 1; n <= kUbkMaxNodes; n++) {
        DWORD lines;
        const DWORD c = UbkClass(n, &lines);
        assert(c < kUbkClasses && lines * 64 >= 16 + n * 0x24 && lines >= before && lines <= 1024 && (!sizeOf[c] || sizeOf[c] == lines));
        sizeOf[c] = before = lines;
    }

    for (int i = 0; i < 24; i++) {
        r[i].first = r[i].last = UbtRing(r[i]);
        r[i].pool = pool, r[i].batch = r[i].batchEnd = batch[i], r[i].span = r[i].spanEnd = span[i];
    }
    DWORD seed = 11, v = 1;
    for (int round = 0; round < 6000; round++) {
        seed = seed * 1103515245u + 12345u;
        const int i = (int)(seed >> 16) % 24;
        g_ubkMode = round % 5 == 4 ? 2 : 1;
        UbtCheck(r[i], start[i], ours[i]);
        UbkResetHook(&r[i]);
        assert(r[i].first == UbtRing(r[i]) && r[i].count == 0);
        start[i] = v;
        const DWORD batches = (seed >> 8) % 7;
        for (DWORD b = 0; b < batches; b++) {
            seed = seed * 1103515245u + 12345u;
            if (seed & 0x10000) UbtSpan(r[i]);  // the first one may carry a stale pointer
            UbtBatch(r[i], (seed >> 20) % 12, v);
        }
        const DWORD n = r[i].count;
        rc.r = &r[i], rc.now = round % 11 == 10;
        UbkCommitHook((u8*)&rc);
        ours[i] = n >= 8 && !rc.now && g_ubkMode == 1;
        UbtCheck(r[i], start[i], ours[i]);
        if (ours[i] && round % 7 == 0) r[i].first->v[4] = 5, assert(r[i].batch[0].before->next->v[4] == 5);  // a UV write lands in the drawn node
        if (round % 97 == 0) {  // nothing lost, nothing twice: every node is in the pool or in a renderable that has no block
            DWORD held = 0;
            for (int k = 0; k < 24; k++) held += ours[k] ? 0 : r[k].count;
            assert(UbtPoolSize(pool) + held == g_ubtUsed);
        }
    }
    assert(g_ubtCommits == 6000 && g_ubkWrong == 0 && g_ubkOdd == 0 && g_ubkNoMem == 0 && g_ubkLate == 0 && g_ubkMade > 1000 && g_ubkChecked > 300);

    // left alone: main's pool, main thread, a wrong count, a pointer that is in no node, a stopped module
    g_ubkMode = 1;
    UbkR2d& a = r[0];
    const auto Record = [&](u8* from) { UbkResetHook(&a); a.pool = from; start[0] = v; UbtBatch(a, 10, v); UbtBatch(a, 6, v); rc.r = &a; rc.now = 0; };
    Record(mainPool);
    UbkCommitHook((u8*)&rc);
    assert(!UbkOurs(a.first));
    Record(pool);
    g_mainTid = GetCurrentThreadId();
    UbkCommitHook((u8*)&rc);
    assert(!UbkOurs(a.first));
    g_mainTid = 0;
    a.count++, rc.r = &a;
    UbkCommitHook((u8*)&rc);
    a.count--;
    assert(!UbkOurs(a.first) && g_ubkOdd == 1);
    UbkNode* const right = a.batch[1].before;
    UbkNode stray;
    a.batch[1].before = &stray, rc.r = &a;
    UbkCommitHook((u8*)&rc);
    a.batch[1].before = right;
    assert(!UbkOurs(a.first) && g_ubkOdd == 2);
    UbtCheck(a, start[0], false);
    // vertices appended after the commit go back to the pool, the block to the arena
    rc.r = &a;
    UbkCommitHook((u8*)&rc);
    assert(UbkOurs(a.first));
    const DWORD free0 = UbtPoolSize(pool), blocks = g_ubkLive;
    UbtAppend(a, v++), UbtAppend(a, v++);
    UbkResetHook(&a);
    assert(g_ubkLate == 1 && g_ubkLive == blocks - 1 && UbtPoolSize(pool) == free0);
    // the check sees a wrong vertex
    Record(pool);
    g_ubkOld[0] = UbtRing(a), g_ubkOld[1] = a.batch[1].before;
    UbkNode* const f = a.first;
    rc.r = &a;
    UbkCommitHook((u8*)&rc);
    // (the old nodes are in the pool now, still linked f..l)
    assert(UbkCheck(&a, f));
    a.first->v[3] ^= 1;
    assert(!UbkCheck(&a, f));
    a.first->v[3] ^= 1;
    for (int i = 0; i < 24; i++) UbkResetHook(&r[i]);
    assert(g_ubkLive == 0 && g_ubkLiveBytes == 0);
    // a full arena
    const DWORD size = g_ubkSize;
    g_ubkUsed = g_ubkSize = g_ubkCommitted;
    UbkResetHook(&a), start[0] = v;
    for (int b = 0; b < 4; b++) UbtBatch(a, 400, v);
    rc.r = &a;
    UbkCommitHook((u8*)&rc);
    assert(g_ubkNoMem == 1 && !UbkOurs(a.first));
    UbtCheck(a, start[0], false);
    UbkResetHook(&a);
    g_ubkSize = size;

    // least squares finds the four costs again
    for (DWORD i = 0; i < 400; i++) {
        seed = seed * 1103515245u + 12345u;
        const DWORD n[3] = {(seed >> 8) % 300, (seed >> 16) % 300, (seed >> 22) % 90};
        UbkSample(n, 40 * n[0] + 110 * n[1] + 150 * n[2] + 2000);
    }
    double x[kUbkX];
    assert(UbkSolve(g_ubkM, x) && fabs(x[0] - 40) < 0.01 && fabs(x[1] - 110) < 0.01 && fabs(x[2] - 150) < 0.01 && fabs(x[3] - 2000) < 1);
    double none[kUbkX][kUbkX + 1] = {{0}};
    assert(!UbkSolve(none, x));

    VirtualFree(g_ubkArena, 0, MEM_RELEASE);
    g_ubkArena = NULL, g_ubkSize = g_ubkCommitted = g_ubkUsed = 0;
    memset(g_ubkFree, 0, sizeof(g_ubkFree)), memset(g_ubkM, 0, sizeof(g_ubkM)), memset(g_ubkVerts, 0, sizeof(g_ubkVerts));
    g_ubkFlushes = 0, g_ubkFillCyc = 0, g_ubkPainter = 0;
    g_ubkCommitOrig = NULL, g_ubkResetOrig = NULL;
    g_ubkMgr = (u8* const*)(uintptr_t)UBK_MGR;
    g_mainTid = savedMain;
}
