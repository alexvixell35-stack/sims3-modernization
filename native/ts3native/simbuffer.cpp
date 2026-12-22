// [SimBuffer] (2026-12-22, docs/908): the picture follows the sim through a short buffer. Included by ts3native.cpp after swarmstep.cpp.
//
// The sim publishes a frame per iteration into a ring of the FrameDatabase (0x5934C0); the main thread draws a blend of the two
// newest frames and holds its clock at the newest one (0x693660). A late iteration so shows as Sims that stop and then jump, at
// any frame rate. EA keeps 2 frames, so there is nothing to draw from while the sim is late.
// Fix: the ring keeps up to Frames - 1 frames and the render clock runs a little behind the newest one. The distance follows the
// gaps between recent frames (short while the sim is regular, at most MaxDelayMs). The clock runs at the sim's own pace, up to
// 8 % slower or faster to hold the distance, faster after a long stop. It never leaves the kept frames.
// Why an older pair is safe [verified, disassembly]: a frame's records point into the frame before it only, and the pair drawn is
// always two neighbours; objects are looked up by id (0x6FE3B0); the message list runs in order up to the older frame's marker
// (0x5937B0), however far behind that is. While the game is paused, in fixed-step mode (video capture) and with the switch off the
// newest pair is drawn, as by EA.
// Lock: the FrameDatabase's own section (+0x48), held as in the replaced functions: 0x593590 and 0x593600 enter it, 0x593440,
// 0x593480 and 0x693660 run inside 0x693780, which holds it.
static const DWORD JB_PAIR = TS3A(0x00593440), JB_NEXT = TS3A(0x00593480), JB_SYNC = TS3A(0x00593590), JB_PUB = TS3A(0x00593600),
                   JB_CLOCK = TS3A(0x00693660), JB_CHUNK = TS3A(0x00593400), JB_DT = TS3A(0x011CDDA0);
static const u8 kJbPair[] = {0x56, 0x57, 0x8B, 0x79, 0x68}, kJbNext[] = {0x57, 0x8B, 0x79, 0x70, 0x83, 0xFF, 0x02},
                kJbSync[] = {0x53, 0x56, 0x57, 0x8B, 0xF1}, kJbPub[] = {0x56, 0x57, 0x8B, 0xF1, 0x8D, 0x7E, 0x48},
                kJbClock[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0}, kJbChunk[] = {0x8B, 0x54, 0x24, 0x04, 0x56, 0x52, 0x8B, 0xF1};

struct JbSlot { void* alloc; u8* block; DWORD size; u8 ready, pad[3]; };  // EA's ring slot; block: {next, begin, end, base}, begin: {id, time, ...}
static_assert(sizeof(JbSlot) == 16, "FrameDatabase ring slot");
typedef u8*(__fastcall* JbChunkFn)(JbSlot*, void*, DWORD);
typedef float(__fastcall* JbClockFn)(u8*, void*, float, float, float, u8*);
static JbChunkFn g_jbChunk;
static JbClockFn g_jbClockOrig;
static const int JB_MAX = 24;
static int g_jbFrames = 14;          // [SimBuffer] Frames
static double g_jbMaxDelay = 0.080;  // [SimBuffer] MaxDelayMs, s
static const float* g_jbDt;          // the frame's dt (JB_DT)
static double g_jbTestNow = -1;      // selftest: the time JbNow answers

// under the FrameDatabase's lock
static u8* g_jbDb;                   // the FrameDatabase g_jbN belongs to
static int g_jbN = 3;                // slots in its ring: EA's 3, then g_jbMore
static JbSlot g_jbMore[JB_MAX - 3];
static double g_jbPubAt;             // s, the last publish
static float g_jbPubT;               // ... its frame time
static double g_jbSumW = 0.5, g_jbSumS = 0.5;  // recent wall time and sim time: their ratio is the sim's pace
static double g_jbGap = 0.016;       // the gap to cover, s: follows the longer recent gaps
// main thread
static bool g_jbLive, g_jbSel;       // the clock below runs; it chose this frame's pair
static double g_jbT, g_jbShown;      // render time; the time drawn last
static struct { double at, still, run, off; LONG frames, hold50, hold100; } g_jbStat;

static double JbNow() {
    if (g_jbTestNow >= 0) return g_jbTestNow;
    static LARGE_INTEGER f;
    LARGE_INTEGER n;
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&n);
    return (double)n.QuadPart / (double)f.QuadPart;
}
static LONG& JbInt(u8* db, int off) { return *(LONG*)(db + off); }  // +0x68 read, +0x6C write, +0x70 count
static JbSlot* JbAt(u8* db, int i) { return i < 3 ? (JbSlot*)(db + 0x14) + i : &g_jbMore[i - 3]; }
static bool JbFixed(const u8* db) { return db[0xFC] != 0; }
static float JbTime(u8* db, int k) {  // frame time of the k-th queued frame, oldest first
    const JbSlot* s = JbAt(db, (JbInt(db, 0x68) + k) % g_jbN);
    return *(const float*)(*(u8* const*)(s->block + 4) + 4);
}
static double JbPace() { const double r = g_jbSumS / g_jbSumW; return r < 0.1 ? 0.1 : r > 1.5 ? 1.5 : r; }

// a FrameDatabase seen for the first time: more slots, made as EA makes its three (0x5934D0). Only while the ring is empty.
static void JbAdopt(u8* db) {
    g_jbDb = db;
    g_jbN = 3;
    g_jbLive = false;
    if (JbInt(db, 0x70) || JbInt(db, 0x68) || JbInt(db, 0x6C)) { Log("sim buffer: the ring is in use already, 3 frames stay"); return; }
    const JbSlot* first = JbAt(db, 0);
    int n = 3;
    for (; n < g_jbFrames; n++) {
        JbSlot* s = &g_jbMore[n - 3];
        s->alloc = first->alloc, s->size = first->size, s->ready = 0;
        if (!(s->block = g_jbChunk(s, NULL, 1))) break;
    }
    g_jbN = n;
    Log("sim buffer: ring of %d frames at 0x%08lX", n, (DWORD)(uintptr_t)db);
}

// 0x593590: the slot the sim writes next, NULL = skip this frame (fixed step, ring full)
static JbSlot* __fastcall JbSync(u8* db) {
    EnterCriticalSection((CRITICAL_SECTION*)(db + 0x48));
    if (db != g_jbDb) JbAdopt(db);
    LONG& read = JbInt(db, 0x68);
    LONG& count = JbInt(db, 0x70);
    const bool full = count >= (JbFixed(db) ? 3 : g_jbN), skip = full && JbFixed(db);
    if (full && !skip) read = (read + 1) % g_jbN, count--;
    JbSlot* s = skip ? NULL : JbAt(db, JbInt(db, 0x6C));
    LeaveCriticalSection((CRITICAL_SECTION*)(db + 0x48));
    return s;
}

static void JbPublished(float t, double now) {
    const double w = now - g_jbPubAt, s = t - g_jbPubT;
    g_jbPubAt = now;
    g_jbPubT = t;
    if (w <= 0 || w > 1.0 || s < 0 || s > 2.0) return;  // a pause, a load
    const double keep = exp(-w / 1.5);
    g_jbSumW = g_jbSumW * keep + w;
    g_jbSumS = g_jbSumS * keep + s;
    if (w > g_jbGap) g_jbGap += 0.4 * ((w < g_jbMaxDelay ? w : g_jbMaxDelay) - g_jbGap);  // no more than the buffer can cover
    else g_jbGap += (w - g_jbGap) * (1 - exp(-w / 2.5));
}

// 0x593600
static void __fastcall JbPublish(u8* db) {
    EnterCriticalSection((CRITICAL_SECTION*)(db + 0x48));
    LONG& read = JbInt(db, 0x68);
    LONG& write = JbInt(db, 0x6C);
    LONG& count = JbInt(db, 0x70);
    const JbSlot* s = JbAt(db, write);
    if (s->ready && s->block) JbPublished(*(const float*)(*(u8* const*)(s->block + 4) + 4), JbNow());
    write = (write + 1) % g_jbN;
    const LONG cap = JbFixed(db) ? 3 : ts3native_counters.jbMode ? g_jbN - 1 : 2;
    if (++count > cap) count = cap, read = (write - cap + g_jbN) % g_jbN;
    LeaveCriticalSection((CRITICAL_SECTION*)(db + 0x48));
}

// 0x593480 (fixed step only): on to the next pair
static bool __fastcall JbNext(u8* db) {
    LONG& count = JbInt(db, 0x70);
    if (count <= 2) return false;
    JbInt(db, 0x68) = (JbInt(db, 0x68) + 1) % g_jbN;
    count--;
    return true;
}

// one step of the render clock over the queued frames; returns the older frame of the pair to draw
static int JbStep(u8* db, int n, double dt) {
    const double oldest = JbTime(db, 0), newest = JbTime(db, n - 1), pace = JbPace();
    if (!g_jbLive) g_jbT = g_jbShown, g_jbLive = true;
    if (g_jbT > newest + 1.0 || g_jbT < oldest - 1.0) g_jbT = newest;  // another world
    double want = g_jbGap * 1.15;
    if (want > g_jbMaxDelay) want = g_jbMaxDelay;
    want *= pace;
    const double lead = newest - g_jbT, over = lead - want;
    double adj = over / 0.4;
    const double fast = over > 0.06 ? 0.30 : 0.08;
    adj = adj > fast ? fast : adj < -0.08 ? -0.08 : adj;
    g_jbT += dt * pace * (1 + adj);
    if (g_jbT < oldest) g_jbT = oldest;
    if (g_jbT > newest) g_jbT = newest;
    int i = n - 2;
    while (i > 0 && JbTime(db, i) > g_jbT) i--;
    return i;
}

// 0x593440: the two frames to draw between
static void __fastcall JbPair(u8* db, void*, JbSlot** a, JbSlot** b) {
    const int n = (int)JbInt(db, 0x70), read = (int)JbInt(db, 0x68);
    int i = 0;
    g_jbSel = false;
    if (!JbFixed(db) && n >= 2) {
        const float dt = *g_jbDt;
        i = n - 2;
        if (ts3native_counters.jbMode && n > 2 && dt > 1.1920929e-7f) i = JbStep(db, n, dt), g_jbSel = true;
        else g_jbLive = false;  // paused or off: the newest pair, as EA
    }
    *a = JbAt(db, (read + i) % g_jbN);
    *b = JbAt(db, (read + i + 1) % g_jbN);
}

// how even the picture is, both with the buffer and without: a line every 10 s
static void JbStats(double dt, double shown) {
    const double adv = shown - g_jbShown, now = JbNow();
    g_jbShown = shown;
    if (dt <= 1.1920929e-7 || adv < -0.5 || adv > 3.0) return;
    g_jbStat.frames++;
    g_jbStat.off += fabs(adv - dt * JbPace());
    if (adv < 1e-5) g_jbStat.run += dt, g_jbStat.still += dt;
    else {
        if (g_jbStat.run >= 0.050) g_jbStat.hold50++;
        if (g_jbStat.run >= 0.100) g_jbStat.hold100++;
        g_jbStat.run = 0;
    }
    if (now - g_jbStat.at < 10.0) return;
    if (now - g_jbStat.at < 20.0)
        Log("sim buffer: mode %ld, %ld frames in %.1f s, still %.0f ms, holds >= 50 ms %ld, >= 100 ms %ld, uneven %.0f ms, behind %.0f ms, pace %.2f", ts3native_counters.jbMode,
            g_jbStat.frames, now - g_jbStat.at, g_jbStat.still * 1000, g_jbStat.hold50, g_jbStat.hold100, g_jbStat.off * 1000,
            (g_jbPubT - shown) * 1000, JbPace());
    memset(&g_jbStat, 0, sizeof(g_jbStat));
    g_jbStat.at = now;
}

// 0x693660: the blend factor for the pair (< 0 = the newer frame alone). clock: +4 render time, +8, +0x10 blending on.
static float __fastcall JbClock(u8* clock, void* edx, float dt, float ta, float tb, u8* past) {
    float r;
    if (!g_jbSel) r = g_jbClockOrig(clock, edx, dt, ta, tb, past);
    else {
        *past = 0;
        clock[8] = 1;
        *(float*)(clock + 4) = (float)g_jbT;
        const double f = (g_jbT - ta) / (tb > ta ? tb - ta : 1.0);
        r = !clock[0x10] || tb <= ta || f >= 1.0 ? -1.0f : f > 0 ? (float)f : 0.0f;
    }
    if (!(*(const float*)(clock + 0x14) > 0.0f)) JbStats(dt, g_jbSel ? g_jbT : *(const float*)(clock + 4));
    return r;
}

static void InstallSimBuffer(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SimBuffer", L"Enabled", 1, ini)) return;
    const struct { DWORD at; const u8* b; size_t n; } site[] = {{JB_PAIR, kJbPair, sizeof(kJbPair)}, {JB_NEXT, kJbNext, sizeof(kJbNext)},
        {JB_SYNC, kJbSync, sizeof(kJbSync)}, {JB_PUB, kJbPub, sizeof(kJbPub)}, {JB_CLOCK, kJbClock, sizeof(kJbClock)}, {JB_CHUNK, kJbChunk, sizeof(kJbChunk)}};
    for (const auto& s : site)
        if (!s.at || !Matches((const void*)(uintptr_t)s.at, s.b, s.n)) {
            Log("SKIP sim buffer: 0x%08lX differs (another build or mod), nothing written", s.at);
            return;
        }
    g_jbFrames = Clamp(GetPrivateProfileIntW(L"SimBuffer", L"Frames", 14, ini), 4, JB_MAX);
    g_jbMaxDelay = Clamp(GetPrivateProfileIntW(L"SimBuffer", L"MaxDelayMs", 80, ini), 20, 200) / 1000.0;
    g_jbChunk = (JbChunkFn)(uintptr_t)JB_CHUNK;
    g_jbDt = (const float*)(uintptr_t)JB_DT;
    const bool ok = InstallDetour("SimBuffer clock", JB_CLOCK, kJbClock, sizeof(kJbClock), (void*)JbClock, &g_jbClockOrig) &&
                    InstallDetour("SimBuffer sync", JB_SYNC, kJbSync, sizeof(kJbSync), (void*)JbSync) &&
                    InstallDetour("SimBuffer publish", JB_PUB, kJbPub, sizeof(kJbPub), (void*)JbPublish) &&
                    InstallDetour("SimBuffer next", JB_NEXT, kJbNext, sizeof(kJbNext), (void*)JbNext) &&
                    InstallDetour("SimBuffer pair", JB_PAIR, kJbPair, sizeof(kJbPair), (void*)JbPair);
    if (!ok) { Log("FAIL sim buffer: a detour was refused, the ring stays at EA's 3 slots (each replaced function then does what EA's does)"); g_jbFrames = 3; return; }
    ts3native_counters.jbMode = 1;
    Log("OK   sim buffer: up to %d frames kept, the picture at most %.0f ms behind the sim", g_jbFrames - 1, g_jbMaxDelay * 1000);
}
