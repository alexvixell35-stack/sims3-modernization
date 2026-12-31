// [DxtBands]: the game's DXT1 / DXT5 encoders (0x6152F0 / 0x6154B0) run on bands of block rows by the caller and a few
// helper threads. The bands go through the game's OWN code, so a picture gets the same bytes. Included by ts3native.cpp
// after apex.cpp, savecompress.cpp (ScFnv) and GetX87 / SetX87.
//
// Entries [disassembly]: cdecl(dst, src), plain ret. dst = {bits, w, h, bytes per block row}, src = {bits, ?, ?, bytes per
// pixel row, format}. DXT5 does nothing unless format is 0x3D or 0x3E. Block row r reads src + 4*r*pitch, writes dst + r*pitch.
// Why bands are allowed [disassembly of 0x613F80-0x6157A0, Steam 1.67]: no global is written; 0x614000 and 0x615100 write every
// field of the block on the stack for a full 4x4 block, 0x614150 (alpha) and 0x614DD0 read only what they wrote. 0x6143F0 reads
// [esp+0x80..0xBC] unwritten only when called with flag 0 (DXT5) and an error sum > FLT_MAX: the sum stays below ~1e13
// (|hi-lo| <= 1e-5 gets +1, the axis has length ~1) and a NaN takes the other branch. Partial blocks (w or h not a multiple
// of 4) do copy old stack values (0x615591): those pictures stay on the game's path.
//
// Threads: one banded picture at a time (try-lock; busy = the game's path). Helpers are made once, at the first big picture,
// and sleep on an event each. A helper joins only while the job is active and is counted, so the caller waits only for helpers
// that are inside the game's encoder (it takes no lock there), and a late one never touches a finished job. No lock is held
// while the caller waits.
// Enabled: 0 off, 1 bands, 2 shadow (both ways into private buffers, compared, the game's bytes are used),
// 3 measure (big pictures in turns: bands, game's path).

#ifdef TS3A_TABLE  // EA 1.69 / retail: addresses not mapped; nothing else is compiled (no unused statics under /W4 /WX)
static bool DxtBandsReady() { return false; }
static bool ApplyDxtBands(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"DxtBands", L"Enabled", 0, ini)) Log("SKIP dxt bands: Steam 1.67 only");
    return false;
}
#else
struct DbDst { u8* bits; DWORD w, h, pitch; };
struct DbSrc { u8* bits; DWORD a, b, pitch, format; };  // DXT1 callers: format is not read
typedef void(__cdecl* DbEncodeFn)(const DbDst* dst, const DbSrc* src);

enum { DB_MAX_HELPERS = 7, DB_BANDS_PER_THREAD = 4 };
// Smallest picture worth a wake-up, in blocks. Fixed until enough serial blocks were timed, then DB_WORTH cycles of serial
// work (a guess: ~0.35 ms at 3.3 GHz, several times what waking a few threads costs).
static const DWORD DB_FIRST_LIMIT = 1024, DB_LIMIT_LO = 256, DB_LIMIT_HI = 4096;
static const LONG64 DB_WORTH = 1200000, DB_TIMED_ENOUGH = 4096;

static DbEncodeFn g_dbOrig[2];  // trampolines: 0 = DXT1, 1 = DXT5
static int g_dbMode;            // [DxtBands] Enabled
static int g_dbWant = 3;        // helpers wanted (Threads, at most processors - 1)
static DWORD g_dbMinBlocks;     // MinBlocks, 0 = from the measured cost
static bool g_dbReady;

struct DbJob {
    DbEncodeFn fn;
    DbDst dst;
    DbSrc src;
    DWORD rows, rowsPerBand;
    LONG bands;
    volatile LONG next;
    unsigned short x87;
    unsigned int csr;
};
static DbJob g_dbJob;               // written by the owner of g_dbBusy while no job is active
static volatile LONG g_dbBusy;      // the try-lock
static SRWLOCK g_dbMu = SRWLOCK_INIT;
static CONDITION_VARIABLE g_dbIdle = CONDITION_VARIABLE_INIT;
static bool g_dbActive;             // g_dbMu
static int g_dbRunning;             // g_dbMu: helpers inside the job
static HANDLE g_dbWake[DB_MAX_HELPERS];
static int g_dbHelpers;             // helpers that exist (owner of g_dbBusy)
static bool g_dbTried;

struct DbSide { LONG64 pics, blocks, cycles; };
struct DbStats { DbSide serial[2], banded[2]; LONG busy, shadowOk, shadowBad; };
static DbStats g_dbMin, g_dbAll;    // g_dbStatMu
static SRWLOCK g_dbStatMu = SRWLOCK_INIT;
static DWORD g_dbLogAt;
static volatile LONG g_dbTurn, g_dbBadLines;

static DWORD DbBlockBytes(int kind) { return kind ? 16 : 8; }

// Full blocks, sane pitches, at least two block rows, buffers apart. Anything else is the game's.
static bool DbFits(int kind, const DbDst& d, const DbSrc& s) {
    if (!d.bits || !s.bits || !d.w || (d.w & 3) || (d.h & 3) || d.h < 8 || d.w > 16384 || d.h > 16384) return false;
    if (kind && s.format != 0x3D && s.format != 0x3E) return false;
    if (d.pitch < d.w / 4 * DbBlockBytes(kind) || d.pitch >= (1u << 20) || s.pitch < d.w * 4 || s.pitch >= (1u << 20)) return false;
    const ULONG64 d0 = (ULONG_PTR)d.bits, d1 = d0 + (ULONG64)d.pitch * (d.h / 4);
    const ULONG64 s0 = (ULONG_PTR)s.bits, s1 = s0 + (ULONG64)s.pitch * d.h;
    return d1 <= s0 || s1 <= d0;
}

static DWORD DbLimit(int kind) {
    if (g_dbMinBlocks) return g_dbMinBlocks;
    AcquireSRWLockShared(&g_dbStatMu);
    const DbSide t = g_dbAll.serial[kind];
    ReleaseSRWLockShared(&g_dbStatMu);
    if (t.blocks < DB_TIMED_ENOUGH || t.cycles <= 0) return DB_FIRST_LIMIT;
    const LONG64 per = t.cycles / t.blocks;
    const LONG64 n = DB_WORTH / (per > 0 ? per : 1);
    return n < DB_LIMIT_LO ? DB_LIMIT_LO : n > DB_LIMIT_HI ? DB_LIMIT_HI : (DWORD)n;
}

// Takes bands until none is left. Every band has its own struct copies: the game's code only reads them.
static void DbTakeBands(DbJob& j) {
    for (;;) {
        const LONG k = InterlockedIncrement(&j.next) - 1;
        if (k >= j.bands) return;
        const DWORD r = (DWORD)k * j.rowsPerBand;
        const DWORD n = j.rows - r < j.rowsPerBand ? j.rows - r : j.rowsPerBand;
        DbDst d = j.dst;
        DbSrc s = j.src;
        d.bits += r * d.pitch;
        d.h = n * 4;
        s.bits += r * 4 * s.pitch;
        j.fn(&d, &s);
    }
}

static DWORD WINAPI DbHelper(LPVOID arg) {
    const HANDLE wake = g_dbWake[(int)(INT_PTR)arg];
    for (;;) {
        WaitForSingleObject(wake, INFINITE);
        AcquireSRWLockExclusive(&g_dbMu);
        const bool in = g_dbActive;
        if (in) g_dbRunning++;
        ReleaseSRWLockExclusive(&g_dbMu);
        if (!in) continue;  // the caller had finished the picture already
        const unsigned short cw = GetX87();
        const unsigned int csr = _mm_getcsr();
        SetX87(g_dbJob.x87);
        _mm_setcsr(g_dbJob.csr);
        DbTakeBands(g_dbJob);
        SetX87(cw);
        _mm_setcsr(csr);
        AcquireSRWLockExclusive(&g_dbMu);
        const bool last = --g_dbRunning == 0;
        ReleaseSRWLockExclusive(&g_dbMu);
        if (last) WakeAllConditionVariable(&g_dbIdle);
    }
}

// Owner of g_dbBusy. Once: a failed start is not tried again.
static int DbStartHelpers() {
    if (g_dbTried) return g_dbHelpers;
    g_dbTried = true;
    while (g_dbHelpers < g_dbWant && g_dbHelpers < DB_MAX_HELPERS) {
        const int i = g_dbHelpers;
        g_dbWake[i] = CreateEventW(NULL, FALSE, FALSE, NULL);
        if (!g_dbWake[i]) break;
        const HANDLE t = CreateThread(NULL, 256 * 1024, DbHelper, (LPVOID)(INT_PTR)i, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
        if (!t) { CloseHandle(g_dbWake[i]); g_dbWake[i] = NULL; break; }
        CloseHandle(t);
        g_dbHelpers++;
    }
    Log("dxt bands: %d helper threads started", g_dbHelpers);
    return g_dbHelpers;
}

// Owner of g_dbBusy, helpers > 0.
static void DbRunBands(DbEncodeFn fn, const DbDst& d, const DbSrc& s, int helpers) {
    DbJob& j = g_dbJob;
    j.fn = fn;
    j.dst = d;
    j.src = s;
    j.rows = d.h / 4;
    const DWORD most = (DWORD)(helpers + 1) * DB_BANDS_PER_THREAD;
    j.rowsPerBand = (j.rows + most - 1) / most;
    j.bands = (LONG)((j.rows + j.rowsPerBand - 1) / j.rowsPerBand);
    j.next = 0;
    j.x87 = GetX87();
    j.csr = _mm_getcsr();
    AcquireSRWLockExclusive(&g_dbMu);
    g_dbActive = true;
    ReleaseSRWLockExclusive(&g_dbMu);
    for (int i = 0; i < helpers && i < j.bands - 1; i++) SetEvent(g_dbWake[i]);
    DbTakeBands(j);
    AcquireSRWLockExclusive(&g_dbMu);
    g_dbActive = false;  // nobody joins from here on
    while (g_dbRunning) SleepConditionVariableSRW(&g_dbIdle, &g_dbMu, INFINITE, 0);
    ReleaseSRWLockExclusive(&g_dbMu);
}

static LONG64 DbPer(const DbSide& t) { return t.blocks ? t.cycles / t.blocks : 0; }

// Books one picture; once a minute (at a picture) one line with what the last minute did.
static void DbNote(int kind, bool banded, DWORD blocks, LONG64 cycles) {
    if (cycles < 0) cycles = 0;
    DbStats m;
    bool line = false;
    const DWORD now = GetTickCount();
    AcquireSRWLockExclusive(&g_dbStatMu);
    DbStats* const to[2] = {&g_dbMin, &g_dbAll};
    for (int i = 0; i < 2; i++) {
        DbSide& t = banded ? to[i]->banded[kind] : to[i]->serial[kind];
        t.pics++;
        t.blocks += blocks;
        t.cycles += cycles;
    }
    if (now - g_dbLogAt >= 60000) {
        m = g_dbMin;
        memset(&g_dbMin, 0, sizeof(g_dbMin));
        g_dbLogAt = now;
        line = true;
    }
    ReleaseSRWLockExclusive(&g_dbStatMu);
    if (!line) return;
    Log("dxt bands: DXT1 serial %lld pictures %lld blocks %lld cycles/block, banded %lld / %lld / %lld; "
        "DXT5 serial %lld / %lld / %lld, banded %lld / %lld / %lld; busy %ld, shadow same %ld different %ld",
        m.serial[0].pics, m.serial[0].blocks, DbPer(m.serial[0]), m.banded[0].pics, m.banded[0].blocks, DbPer(m.banded[0]),
        m.serial[1].pics, m.serial[1].blocks, DbPer(m.serial[1]), m.banded[1].pics, m.banded[1].blocks, DbPer(m.banded[1]),
        m.busy, m.shadowOk, m.shadowBad);
}
static void DbCount(LONG DbStats::*field) {
    AcquireSRWLockExclusive(&g_dbStatMu);
    (g_dbMin.*field)++;
    (g_dbAll.*field)++;
    ReleaseSRWLockExclusive(&g_dbStatMu);
}

// Shadow, owner of g_dbBusy: both ways into private buffers (dst may be slow to read), compare, the game's bytes go to dst.
// The buffers start with different fill bytes, so a byte only one way wrote shows up. false = no memory, nothing done.
static bool DbShadow(int kind, const DbDst& d, const DbSrc& s, int helpers) {
    const DWORD row = d.w / 4 * DbBlockBytes(kind), rows = d.h / 4;
    const SIZE_T size = (SIZE_T)row * rows;
    u8* const game = (u8*)HeapAlloc(GetProcessHeap(), 0, size);
    u8* const ours = (u8*)HeapAlloc(GetProcessHeap(), 0, size);
    const bool ok = game && ours;
    if (ok) {
        memset(game, 0xCD, size);
        memset(ours, 0x32, size);
        DbDst a = d, b = d;
        a.bits = game, a.pitch = row;
        b.bits = ours, b.pitch = row;
        const DWORD blocks = d.w / 4 * rows;
        const ULONG64 t0 = __rdtsc();
        g_dbOrig[kind](&a, &s);
        const ULONG64 t1 = __rdtsc();
        DbRunBands(g_dbOrig[kind], b, s, helpers);
        const ULONG64 t2 = __rdtsc();
        DWORD bad = 0, first = 0;
        for (DWORD i = 0; i < blocks; i++)
            if (memcmp(game + i * DbBlockBytes(kind), ours + i * DbBlockBytes(kind), DbBlockBytes(kind)) && !bad++) first = i;
        for (DWORD r = 0; r < rows; r++) memcpy(d.bits + r * d.pitch, game + r * row, row);
        DbCount(bad ? &DbStats::shadowBad : &DbStats::shadowOk);
        if (bad && InterlockedIncrement(&g_dbBadLines) <= 8)
            Log("dxt bands: DIFFERENT DXT%d %lux%lu: %lu of %lu blocks, first at block row %lu column %lu", kind ? 5 : 1, d.w, d.h, bad, blocks,
                first / (d.w / 4), first % (d.w / 4));
        DbNote(kind, false, blocks, (LONG64)(t1 - t0));
        DbNote(kind, true, blocks, (LONG64)(t2 - t1));
    }
    if (game) HeapFree(GetProcessHeap(), 0, game);
    if (ours) HeapFree(GetProcessHeap(), 0, ours);
    return ok;
}

static void DbEncode(int kind, const DbDst* dst, const DbSrc* src) {
    const bool fits = DbFits(kind, *dst, *src);
    const DWORD blocks = fits ? dst->w / 4 * (dst->h / 4) : 0;
    if (fits && blocks >= DbLimit(kind) && !(g_dbMode == 3 && (InterlockedIncrement(&g_dbTurn) & 1) == 0)) {
        if (InterlockedCompareExchange(&g_dbBusy, 1, 0) == 0) {
            const int helpers = DbStartHelpers();
            bool done = false;
            LONG64 cycles = 0;
            if (helpers > 0 && g_dbMode == 2) {
                done = DbShadow(kind, *dst, *src, helpers);
            } else if (helpers > 0) {
                const ULONG64 t0 = __rdtsc();
                DbRunBands(g_dbOrig[kind], *dst, *src, helpers);
                cycles = (LONG64)(__rdtsc() - t0);
                done = true;
            }
            InterlockedExchange(&g_dbBusy, 0);
            if (done) {
                if (g_dbMode != 2) DbNote(kind, true, blocks, cycles);
                return;
            }
        } else {
            DbCount(&DbStats::busy);
        }
    }
    const ULONG64 t0 = __rdtsc();
    g_dbOrig[kind](dst, src);
    if (fits) DbNote(kind, false, blocks, (LONG64)(__rdtsc() - t0));
}
static void __cdecl DbHook1(const DbDst* dst, const DbSrc* src) { DbEncode(0, dst, src); }
static void __cdecl DbHook5(const DbDst* dst, const DbSrc* src) { DbEncode(1, dst, src); }

static bool DxtBandsReady() { return g_dbReady; }  // apex.cpp, late check

static bool ApplyDxtBands(const wchar_t* ini) {
    g_dbMode = Clamp(GetPrivateProfileIntW(L"DxtBands", L"Enabled", 0, ini), 0, 3);
    if (!g_dbMode) return false;
    if (ApexStandsDown(AXF_FAST_TEXTURE, "[DxtBands]", "0x6152F0, 0x6154B0")) return false;
    const DWORD lo = TS3A(0x00613F80), hi = TS3A(0x006157A0), dxt1 = TS3A(0x006152F0), dxt5 = TS3A(0x006154B0);
    if (!Readable((const void*)(uintptr_t)lo, hi - lo)) { Log("SKIP dxt bands: code unreadable"); return false; }
    const DWORD fnv = ScFnv(0x811C9DC5, lo, hi);
    if (fnv != 0x4E944771) { Log("SKIP dxt bands: encoder code differs from Steam 1.67 (0x%08lX), nothing written", fnv); return false; }
    SYSTEM_INFO si;
    GetSystemInfo(&si);
    g_dbWant = Clamp(GetPrivateProfileIntW(L"DxtBands", L"Threads", 3, ini), 1, DB_MAX_HELPERS);
    if (g_dbWant > (int)si.dwNumberOfProcessors - 1) g_dbWant = (int)si.dwNumberOfProcessors - 1;
    if (g_dbWant < 1) { Log("SKIP dxt bands: one processor"); return false; }
    g_dbMinBlocks = (DWORD)Clamp(GetPrivateProfileIntW(L"DxtBands", L"MinBlocks", 0, ini), 0, 1 << 20);
    g_dbLogAt = GetTickCount();
    static const u8 prologue[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0};  // push ebp ; mov ebp,esp ; and esp,-16
    const bool a = InstallDetour("DXT1 encoder", dxt1, prologue, sizeof(prologue), (void*)DbHook1, &g_dbOrig[0]) != NULL;
    const bool b = InstallDetour("DXT5 encoder", dxt5, prologue, sizeof(prologue), (void*)DbHook5, &g_dbOrig[1]) != NULL;
    g_dbReady = a || b;
    if (g_dbReady) Log("OK   dxt bands: mode %d, %d helpers, MinBlocks %lu (0 = from the measured cost)", g_dbMode, g_dbWant, g_dbMinBlocks);
    return g_dbReady;
}
#endif  // TS3A_TABLE
