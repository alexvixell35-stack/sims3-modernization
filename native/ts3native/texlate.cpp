// [SimCompQueue] PackLate, LockLate, TileSize (2026-12-23): finished Sim and object textures without the waits. Included by ts3native.cpp
// before simcompq.cpp, whose hooks call in here.
//
// PackLate. A finished texture goes into a cache package (WorldCaches\<world>_sims.package, [CAS] *CompositorCacheSize), and the commit
// packed it with RefPack right there, on the thread that draws: 110 a minute, 6 ms each, up to 83 ms; 12 of the 13 ms a long frame has
// on top of an ordinary one [measured, 1222w/x]. Storing it unpacked is quick too, but a texture then takes 2.6 times the room. On a
// full town the cache is always full (335 outfits, 80 pushed out a minute), so the game soon builds the same textures again [measured,
// 1222y]. Here the commit call 0x4A8EAE only copies the bytes; a worker packs them, the main thread makes room in the package, and the
// worker writes the entry under the package's own lock (+0x270), in the order of EA's commit 0x4A8910.
// Room: the game asks for one hole of the UNPACKED size (0x5BBA29) and pushes entries out until it has one, so a third of the file
// was holes. Here the packed size counts. A new entry's key is picked by asking the package (0x5BCB50), which does not know the
// waiting ones: a waiting entry with the picked key is stored first.
//
// LockLate. A texture is drawn in tiles; each is copied from the GPU (0x5FBCE0) and locked at once (0x5FDCB2), so the thread waited for
// the GPU, 0.9 ms a tile, 5.8 % of the main thread [measured, 1222x]. Now the queue stops for this frame after the copy and locks the
// tile on the next one, when the GPU is done. The lock is due when a job is in state 3 and its context (+0xC) holds no lock.
//
// TileSize. EA's tiles are 256 wide, 16 for a Sim's body: [Config] RttSizeSmall, set by GraphicsRules.sgr. The four places that
// read it and RttSizeLarge (0x5FBB70, 0x6E1F90) get at least TileSize. Equal sizes are a case EA has (0x6E2041).
// Runtime switch scqLate (+0x4ED8, --ab texlate): PackLate and LockLate, as far as the ini has them on.
static const DWORD TXL_COMMITSITE = TS3A(0x004A8EAE), TXL_COMMIT = TS3A(0x004A8910), TXL_PACK = TS3A(0x004A82C0), TXL_ALLOC = TS3A(0x004A6910), TXL_FREE = TS3A(0x004A6950),
                   TXL_PUT = TS3A(0x004A7E70), TXL_LOCK = TS3A(0x004E16F0), TXL_UNLOCK = TS3A(0x004E17B0), TXL_LOCKNAME = TS3A(0x00FB24F8), TXL_ROOM = TS3A(0x004A6EE0),
                   TXL_EVICT = TS3A(0x005BB8B0), TXL_LIST = TS3A(0x005BB770), TXL_PKGVT = TS3A(0x00FB2600), TXL_PICK = TS3A(0x005BCB50), TXL_COPYSITE = TS3A(0x005FDC8A),
                   TXL_COPY = TS3A(0x005FBCE0), TXL_TILELOCK = TS3A(0x005FDBF0), TXL_UNDO = TS3A(0x005FC680), TXL_CONF = TS3A(0x0058ABA0), TXL_DEVICE = TS3A(0x011CECC8);
typedef DWORD(__fastcall* TxlFn0)(void*);
typedef DWORD(__fastcall* TxlFn1)(void*, void*, DWORD);
typedef DWORD(__fastcall* TxlFn2)(void*, void*, DWORD, DWORD);
typedef DWORD(__fastcall* TxlFn3)(void*, void*, DWORD, DWORD, DWORD);
typedef DWORD(__fastcall* TxlFn5)(void*, void*, DWORD, DWORD, DWORD, DWORD, DWORD);
typedef bool(__cdecl* TxlPickFn)(u8* pkg, DWORD lo, DWORD hi, DWORD group, DWORD* out);
typedef int(__cdecl* TxlConfFn)(DWORD section, const wchar_t* key, int def);
// the game's functions (the self-test puts its own in)
struct TxlGame { TxlFn2 commit; TxlFn5 pack; TxlFn3 alloc, free, put; TxlFn1 lock; TxlFn0 unlock, room; TxlFn1 evict, list; TxlPickFn pick; TxlFn1 copy, tileLock, undo; };
static TxlGame g_txlG;
static TxlConfFn g_txlConf;
static DWORD TxlVt(void* o, DWORD at) { return *(DWORD*)(*(u8**)o + at); }

struct TxlInfo { LONG at; DWORD size, mem; WORD packed; BYTE stored, pad; };  // an entry of the package's index
enum { TXJ_FREE, TXJ_PACKING, TXJ_PACKED, TXJ_STORING, TXJ_DONE };
struct TxlJob { volatile LONG state; u8 *cache, *pkg; DWORD key[4]; u8* buf; DWORD cap, len; u8* out; DWORD outLen; WORD flag; bool ok; };
static TxlJob g_txlJob[8];
static const DWORD TXL_MAXBYTES = 12u << 20;  // waiting copies together; the game is 32-bit
static DWORD g_txlBytes, g_txlIdleAt, g_txlMain, g_txlTile;
static LONG g_txlWant;       // ini: 1 = PackLate, 2 = LockLate
static HANDLE g_txlWake;
static const DWORD* g_txlKey;  // the entry a cache write (0x5BB970) on the main thread is storing
static u8* g_txlCache;
static bool g_txlDefer, g_txlSkip, g_txlDid;
static u8* const* g_txlDev;    // [0x11CECC8], the device: +0x44 its reset count, +0x8D lost
struct TxlStat { LONG taken, stored, lost, flushed, busy, tiles; volatile LONG packUs, inKb, outKb; };
static TxlStat g_txlS;
static bool TxlOn(LONG what) { return ts3native_counters.scqLate && (g_txlWant & what); }

static void TxlPackJob(TxlJob& j) {  // worker: no lock held
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    j.out = NULL, j.outLen = 0, j.flag = 0;
    if (!(BYTE)g_txlG.pack(j.pkg, NULL, (DWORD)(uintptr_t)j.buf, j.len, (DWORD)(uintptr_t)&j.out, (DWORD)(uintptr_t)&j.outLen, (DWORD)(uintptr_t)&j.flag)) j.out = NULL, j.outLen = 0;
    InterlockedExchangeAdd(&g_txlS.packUs, UsSince(t0));
    InterlockedExchangeAdd(&g_txlS.inKb, j.len >> 10);
    InterlockedExchangeAdd(&g_txlS.outKb, (j.out ? j.outLen : j.len) >> 10);
}
static bool TxlStoreJob(TxlJob& j) {  // EA's commit 0x4A8910 from the packed bytes on
    u8* const pkg = j.pkg;
    const DWORD src = (DWORD)(uintptr_t)(j.out ? j.out : j.buf), size = j.out ? j.outLen : j.len;
    bool ok = false;
    g_txlG.lock(pkg + 0x270, NULL, TXL_LOCKNAME);
    if (*(DWORD*)(pkg + 0x14) & 2) {  // still open for writing
        ((TxlFn0)(uintptr_t)TxlVt(pkg, 0x9C))(pkg);
        u8* const index = *(u8**)(pkg + 0x2D0);
        TxlInfo e = {};
        LONG at = -1;
        if ((BYTE)((TxlFn2)(uintptr_t)TxlVt(index, 0x30))(index, NULL, (DWORD)(uintptr_t)j.key, (DWORD)(uintptr_t)&e)) {
            g_txlG.free(pkg, NULL, e.at, e.size, !e.stored);
            pkg[0x2D8] = 1;
        }
        if ((BYTE)g_txlG.alloc(pkg, NULL, (DWORD)(uintptr_t)&at, size, 0)) {
            if ((BYTE)g_txlG.put(pkg, NULL, src, at, size)) {
                e.at = at, e.size = size, e.mem = j.len, e.packed = j.out ? j.flag : 0, e.stored = 1;
                ((TxlFn2)(uintptr_t)TxlVt(index, 0x2C))(index, NULL, (DWORD)(uintptr_t)j.key, (DWORD)(uintptr_t)&e);
                pkg[0x2D8] = 1;
                ok = true;
            } else g_txlG.free(pkg, NULL, at, size, 1);
        }
    }
    g_txlG.unlock(pkg + 0x270);
    if (j.out) {
        u8* const heap = *(u8**)(pkg + 0x10);
        ((TxlFn2)(uintptr_t)TxlVt(heap, 0xC))(heap, NULL, (DWORD)(uintptr_t)j.out, 0);
        j.out = NULL;
    }
    return ok;
}
static void TxlWork() {
    for (TxlJob& j : g_txlJob) {
        if (j.state == TXJ_PACKING) TxlPackJob(j), InterlockedExchange(&j.state, TXJ_PACKED);
        if (j.state == TXJ_STORING) j.ok = TxlStoreJob(j), InterlockedExchange(&j.state, TXJ_DONE);
    }
}
static DWORD WINAPI TxlThread(LPVOID) {
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
    for (;;) WaitForSingleObject(g_txlWake, INFINITE), TxlWork();
}

// main thread from here on
static bool TxlSlot() { for (const TxlJob& j : g_txlJob) if (j.state == TXJ_FREE) return true; return false; }
static bool TxlCacheOpen(const TxlJob& j) { return Readable(j.cache, 0x40) && *(u8**)(j.cache + 0x30) == j.pkg; }  // we hold the package, so a match is that cache
static void TxlRoomFor(const TxlJob& j) {  // the loop of 0x5BBA3F with the packed size
    const DWORD need = j.out ? j.outLen : j.len, quarter = *(DWORD*)(j.cache + 0x38) >> 2, some = need * 4 < quarter ? need * 4 : quarter;
    for (int i = 0; i < 16 && g_txlG.room(j.pkg) < need; i++) {
        if (!g_txlG.evict(j.cache, NULL, some) || g_txlG.room(j.pkg) >= need) break;
        g_txlG.list(j.cache + 0x10, NULL, (DWORD)(uintptr_t)j.pkg);
        ((TxlFn0)(uintptr_t)TxlVt(j.pkg, 0x24))(j.pkg);
    }
}
static void TxlEnd(TxlJob& j) {
    if (j.ok) g_txlS.stored++; else g_txlS.lost++;
    ((TxlFn0)(uintptr_t)TxlVt(j.pkg + 4, 4))(j.pkg + 4);  // release
    j.cache = j.pkg = NULL;
    InterlockedExchange(&j.state, TXJ_FREE);
}
static void TxlFlush(TxlJob& j) {  // its key is needed now
    for (int i = 0; j.state == TXJ_PACKING && i < 2000; i++) SwitchToThread();
    while (j.state == TXJ_PACKING) Sleep(1);
    if (j.state == TXJ_PACKED) {
        if (TxlCacheOpen(j)) TxlRoomFor(j);
        j.ok = TxlStoreJob(j), InterlockedExchange(&j.state, TXJ_DONE);
    }
    while (j.state == TXJ_STORING) SwitchToThread();
    g_txlS.flushed++;
    TxlEnd(j);
}
static void TxlFrame() {  // every frame
    g_txlMain = GetCurrentThreadId();
    const DWORD now = GetTickCount();
    bool any = false, wake = false;
    for (TxlJob& j : g_txlJob) {
        if (j.state != TXJ_FREE) any = true;
        if (j.state == TXJ_DONE) TxlEnd(j);
        else if (j.state == TXJ_PACKED && !wake) {  // one a frame
            if (TxlCacheOpen(j)) TxlRoomFor(j);
            InterlockedExchange(&j.state, TXJ_STORING), wake = true;
        }
    }
    if (wake) SetEvent(g_txlWake);
    if (any) g_txlIdleAt = now;
    else if (g_txlBytes && now - g_txlIdleAt > 10000)
        for (TxlJob& j : g_txlJob) if (j.buf) VirtualFree(j.buf, 0, MEM_RELEASE), g_txlBytes -= j.cap, j.buf = NULL, j.cap = 0;
}
static TxlJob* TxlTake(DWORD len) {  // a free job whose buffer fits, else one that gets a new buffer
    TxlJob* best = NULL;
    for (TxlJob& j : g_txlJob)
        if (j.state == TXJ_FREE && (!best || (j.cap >= len ? best->cap < len || j.cap < best->cap : best->cap < len && j.cap < best->cap))) best = &j;
    if (!best || best->cap >= len) return best;
    const DWORD cap = (len + 0xFFFF) & ~0xFFFFu;
    for (TxlJob& j : g_txlJob)  // idle buffers go first
        if (&j != best && j.state == TXJ_FREE && j.buf && g_txlBytes - best->cap + cap > TXL_MAXBYTES) VirtualFree(j.buf, 0, MEM_RELEASE), g_txlBytes -= j.cap, j.buf = NULL, j.cap = 0;
    if (g_txlBytes - best->cap + cap > TXL_MAXBYTES) return NULL;
    if (best->buf) VirtualFree(best->buf, 0, MEM_RELEASE), g_txlBytes -= best->cap;
    best->buf = (u8*)VirtualAlloc(NULL, cap, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    best->cap = best->buf ? cap : 0, g_txlBytes += best->cap;
    return best->buf ? best : NULL;
}
static DWORD __fastcall TxlCommit(u8* pkg, void*, u8* stream, const DWORD* key) {  // holds the package's lock
    if (g_txlKey && GetCurrentThreadId() == g_txlMain && !memcmp(key, g_txlKey, 16) && (*(DWORD*)(pkg + 0x14) & 2) && *(DWORD*)(pkg + 0x20)) {
        void* const st = stream + 0x28;
        const DWORD len = ((TxlFn0)(uintptr_t)TxlVt(st, 0x1C))(st);
        if (len >= 50 && len <= TXL_MAXBYTES / 2) {
            TxlJob* const j = TxlTake(len);
            if (j && (BYTE)((TxlFn2)(uintptr_t)TxlVt(st, 0x28))(st, NULL, 0, 0) && ((TxlFn2)(uintptr_t)TxlVt(st, 0x30))(st, NULL, (DWORD)(uintptr_t)j->buf, len) == len) {
                j->cache = g_txlCache, j->pkg = pkg, j->len = len, j->ok = false;
                memcpy(j->key, key, 16);
                ((TxlFn0)(uintptr_t)TxlVt(pkg + 4, 0))(pkg + 4);  // hold the package
                InterlockedExchange(&j->state, TXJ_PACKING);
                SetEvent(g_txlWake);
                g_txlS.taken++;
                return 1;
            }
            g_txlS.busy++;
        }
    }
    return g_txlG.commit(pkg, NULL, (DWORD)(uintptr_t)stream, (DWORD)(uintptr_t)key);
}
static DWORD __fastcall TxlRoom(u8* pkg) { return g_txlKey && GetCurrentThreadId() == g_txlMain ? 0x7FFFFFFF : g_txlG.room(pkg); }  // the entry waits; TxlRoomFor makes its room
struct TxlWrite {  // around a cache write 0x5BB970
    TxlWrite(u8* cache, DWORD key) {
        u8* const pkg = *(u8**)(cache + 0x30);
        if (!key || !pkg || *(DWORD*)pkg != TXL_PKGVT || !TxlOn(1) || GetCurrentThreadId() != g_txlMain || !TxlSlot()) return;
        g_txlKey = (const DWORD*)(uintptr_t)key, g_txlCache = cache;
    }
    ~TxlWrite() { if (GetCurrentThreadId() == g_txlMain) g_txlKey = NULL; }
};
static bool __cdecl TxlPick(u8* pkg, DWORD lo, DWORD hi, DWORD group, DWORD* out) {
    for (;;) {
        const bool r = g_txlG.pick(pkg, lo, hi, group, out);
        TxlJob* same = NULL;
        if (r && GetCurrentThreadId() == g_txlMain)
            for (TxlJob& j : g_txlJob) if (j.state != TXJ_FREE && j.pkg == pkg && !memcmp(j.key, out, 16)) same = &j;
        if (!same) return r;
        TxlFlush(*same);
    }
}

static DWORD __fastcall TxlCopy(u8* job, void*, DWORD target) {
    if (g_txlSkip) return 0;  // copied a frame ago
    const DWORD r = g_txlG.copy(job, NULL, target);
    if (r || !g_txlDefer) return r;
    g_txlDid = true, g_txlS.tiles++;
    return 2;  // = enough for this frame
}
typedef int(__fastcall* TxlStepFn)(u8* job, void*, void* ctx);
static int TxlStep(u8* job, void* ctx, TxlStepFn step, bool queue) {
    const DWORD s = *(DWORD*)(job + 0x74);
    DWORD* const lock = (DWORD*)((u8*)ctx + 0xC);
    if (s == 3 && !*lock) {
        const u8* const dev = g_txlDev ? *g_txlDev : NULL;
        if (dev && !dev[0x8D] && *(DWORD*)(dev + 0x44) == *(DWORD*)(job + 0x88)) {  // else the step gives up by itself (0x5FDF13)
            g_txlSkip = true;
            const int r = (int)g_txlG.tileLock(job, NULL, (DWORD)(uintptr_t)ctx);
            g_txlSkip = false;
            if (r == 3) { g_txlG.undo(job, NULL, (DWORD)(uintptr_t)ctx); return 3; }
            if (r) { job[0x95] = 0, job[0x94] = 1; return r; }  // as 0x5FE08F
        }
    }
    g_txlDid = false, g_txlDefer = queue && s == 2 && TxlOn(2);
    const int r = step(job, NULL, ctx);
    g_txlDefer = false;
    if (g_txlDid) *lock = 0;
    return r;
}
static int __fastcall TxlStepNow(u8* job, void*, void* ctx);  // simcompq.cpp

static int __cdecl TxlConf(DWORD section, const wchar_t* key, int def) {
    const int r = g_txlConf(section, key, def);
    return r > 0 && r < (int)g_txlTile ? (int)g_txlTile : r;
}
static int TxlLog(char* s, size_t n) {
    const TxlStat t = g_txlS;
    memset(&g_txlS, 0, sizeof(g_txlS));
    const int w = _snprintf_s(s, n, _TRUNCATE, "; late %ld: textures %ld packed in %ld ms (%ld to %ld KB), stored %ld lost %ld flushed %ld busy %ld, tiles %ld",
                              ts3native_counters.scqLate, t.taken, t.packUs / 1000, t.inKb, t.outKb, t.stored, t.lost, t.flushed, t.busy, t.tiles);
    return w < 0 ? 0 : w;
}

static void InstallTexLate(const wchar_t* ini, bool calls) {  // calls: simcompq.cpp's hooks of the cache writes are in
    const int tile = GetPrivateProfileIntW(L"SimCompQueue", L"TileSize", 512, ini);
    if (tile == 512 || tile == 1024) {
        g_txlTile = tile, g_txlConf = (TxlConfFn)(uintptr_t)TXL_CONF;
        const CallSite c[] = {{TS3A(0x005FBB83), TXL_CONF, (void*)TxlConf}, {TS3A(0x005FBB9B), TXL_CONF, (void*)TxlConf}, {TS3A(0x006E1FAF), TXL_CONF, (void*)TxlConf}, {TS3A(0x006E1FD7), TXL_CONF, (void*)TxlConf}};
        const bool ok = TXL_CONF && PatchCalls("tex late tiles", c, 4);
        Log("%s tex late: tiles of at least %d pixels", ok ? "OK  " : "SKIP", tile);
    }
    g_txlG = {(TxlFn2)(uintptr_t)TXL_COMMIT, (TxlFn5)(uintptr_t)TXL_PACK, (TxlFn3)(uintptr_t)TXL_ALLOC, (TxlFn3)(uintptr_t)TXL_FREE, (TxlFn3)(uintptr_t)TXL_PUT, (TxlFn1)(uintptr_t)TXL_LOCK,
              (TxlFn0)(uintptr_t)TXL_UNLOCK, (TxlFn0)(uintptr_t)TXL_ROOM, (TxlFn1)(uintptr_t)TXL_EVICT, (TxlFn1)(uintptr_t)TXL_LIST, (TxlPickFn)(uintptr_t)TXL_PICK, (TxlFn1)(uintptr_t)TXL_COPY,
              (TxlFn1)(uintptr_t)TXL_TILELOCK, (TxlFn1)(uintptr_t)TXL_UNDO};
    const int pack = GetPrivateProfileIntW(L"SimCompQueue", L"PackLate", 1, ini), lock = GetPrivateProfileIntW(L"SimCompQueue", L"LockLate", 1, ini);
    if (pack && calls && TXL_COMMITSITE) {
        const CallSite c[] = {{TXL_COMMITSITE, TXL_COMMIT, (void*)TxlCommit}, {TS3A(0x005BBA29), TXL_ROOM, (void*)TxlRoom}, {TS3A(0x005BBA6D), TXL_ROOM, (void*)TxlRoom}, {TS3A(0x005BBA8F), TXL_ROOM, (void*)TxlRoom},
                              {TS3A(0x005BD43C), TXL_PICK, (void*)TxlPick}, {TS3A(0x005BDA41), TXL_PICK, (void*)TxlPick}};
        g_txlWake = CreateEventW(NULL, FALSE, FALSE, NULL);
        const HANDLE h = g_txlWake ? CreateThread(NULL, 256 << 10, TxlThread, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL) : NULL;
        if (h) CloseHandle(h);
        if (h && PatchCalls("tex late store", c, 6)) g_txlWant |= 1;
    }
    if (lock && TXL_COPYSITE && TXL_DEVICE) {
        const CallSite c[] = {{TXL_COPYSITE, TXL_COPY, (void*)TxlCopy}, {TS3A(0x005FE0FB), TS3A(0x005FDEF0), (void*)TxlStepNow}};
        if (PatchCalls("tex late lock", c, 2)) g_txlWant |= 2, g_txlDev = (u8* const*)(uintptr_t)TXL_DEVICE;
    }
    ts3native_counters.scqLate = (pack == 1 || lock == 1) && g_txlWant ? 1 : 0;
    Log("tex late: pack %s, lock %s (switch %ld)", g_txlWant & 1 ? "on" : "off", g_txlWant & 2 ? "on" : "off", ts3native_counters.scqLate);
}
