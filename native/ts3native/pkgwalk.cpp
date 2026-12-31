// [PkgWalk]: memo in front of the package walk 0x4AFFC0 (which package holds this key). Included by ts3native.cpp before clouded.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67; notes: overhaul/pkgwalk]:
//   - 0x4AFFC0 (thiscall, ecx = resource manager M; key, priority out; ret 8, eax = database or NULL): M's list of {database, priority}
//     at +0x30 / +0x34, walked in order under the EA lock M+0x48, which is dropped around each question (database slot +0x34 with
//     key,0,1,6,1,0). First yes wins. No yes: the priority is not written.
//   - The list changes in Register 0x4B2D00, SetDatabasePriority 0x4B2EC0, shutdown 0x4B2770 (0x4B29B2 empties it) and the destructor.
//   - Only the class "ShadowedDBPF" (vtable 0xFFE078) in two states answers from data whose every change is hooked:
//       closed: key set at +0xB0; filled by 0x72DC00 / 0x72DC60, ended at 0x72DB9F (last reference gone). The other holder of a set,
//               0x734D10 (through 0x7351E0), only writes it to a file and lets go of it;
//       open big: +0xFC == 0, readable (+0x14 bit 0), open (+0xD8 bit 0), index +0x70 of vtable 0xFB2840; loaded by 0x4AD020,
//               emptied by 0x4AAFF0 (its destructor). All other index slots only read.
//     An open SMALL package restarts its idle timer when asked, and other classes may change at any time: both are always asked.
//
// Memo: key -> how many positions from the top said no (the next one said yes, or the list ended there). Such a position is skipped when
// the package there is in one of the two states and neither it nor its data changed since before the walk that filled the entry. All
// others are asked, the last winner too. (The count matters when nobody had the key: packages added at the end later were never asked.)
// Threads: main and simulation walk, any thread may change a package. g_pwCs guards everything here and is a leaf: no game call under it.
// It is taken with M's lock held (walk) or with a package's lock held (change hooks), never the other way round.
// Enabled: 1 = on (1 lookup in 1024 is checked against the game's walk), 2 = shadow (the game's answer is returned, both are compared and
// timed).

static const DWORD PW_WALK = TS3A(0x004AFFC0), PW_REGISTER = TS3A(0x004B2D00), PW_REPOS = TS3A(0x004B2EC0), PW_SHUTDOWN = TS3A(0x004B2770);
static const DWORD PW_SETFILL = TS3A(0x0072DC00), PW_SETLOAD = TS3A(0x0072DC60), PW_IDXLOAD = TS3A(0x004AD020), PW_IDXFREE = TS3A(0x004AAFF0);
static const DWORD PW_SETEND_SITE = TS3A(0x0072DB9F), PW_SETCLEAR = TS3A(0x006258F0);
static const u8 kPwWalk[7] = {0x51, 0x53, 0x55, 0x56, 0x57, 0x8B, 0xF9};                    // push ecx/ebx/ebp/esi/edi; mov edi,ecx
static const u8 kPwRegister[9] = {0x83, 0xEC, 0x10, 0x53, 0x55, 0x56, 0x57, 0x8B, 0xF9};    // sub esp,10h; push x4; mov edi,ecx
static const u8 kPwRepos[8] = {0x83, 0xEC, 0x0C, 0x55, 0x56, 0x8B, 0xE9, 0x57};             // sub esp,0Ch; push x2; mov ebp,ecx; push edi
static const u8 kPwShutdown[6] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF8};                      // push ebp; mov ebp,esp; and esp,-8
static const u8 kPwSetFill[8] = {0x83, 0xEC, 0x0C, 0x55, 0x56, 0x57, 0x8B, 0xF9};           // sub esp,0Ch; push x3; mov edi,ecx
static const u8 kPwSetLoad[5] = {0xB8, 0x2C, 0x10, 0x00, 0x00};                             // mov eax,102Ch (then the stack probe)
static const u8 kPwIdxLoad[6] = {0x81, 0xEC, 0xA4, 0x00, 0x00, 0x00};                       // sub esp,0A4h
static const u8 kPwIdxFree[6] = {0x56, 0x8B, 0xF1, 0x8B, 0x46, 0x38};                       // push esi; mov esi,ecx; mov eax,[esi+38h]

typedef u8*(__fastcall* PwWalkFn)(u8* mgr, void* edx, const DWORD* key, DWORD* prio);
typedef u8(__fastcall* PwAskFn)(u8* db, void* edx, const DWORD* key, DWORD, DWORD, DWORD, DWORD, DWORD);
typedef DWORD(__fastcall* PwRegisterFn)(u8* mgr, void* edx, DWORD add, u8* db, LONG prio);
typedef DWORD(__fastcall* PwReposFn)(u8* mgr, void* edx, u8* db, LONG prio);
typedef DWORD(__fastcall* PwArg0Fn)(u8* self, void* edx);
typedef DWORD(__fastcall* PwArg1Fn)(u8* self, void* edx, DWORD a);
typedef DWORD(__fastcall* PwArg2Fn)(u8* self, void* edx, DWORD a, DWORD b);
typedef DWORD(__fastcall* PwArg3Fn)(u8* self, void* edx, DWORD a, DWORD b, DWORD c);
static PwWalkFn g_pwWalkOrig;
static PwRegisterFn g_pwRegisterOrig;
static PwReposFn g_pwReposOrig;
static PwArg0Fn g_pwShutdownOrig, g_pwIdxFreeOrig;
static PwArg1Fn g_pwSetFillOrig;
static PwArg2Fn g_pwSetLoadOrig;
static PwArg3Fn g_pwIdxLoadOrig;
// game entries and class marks; the selftest swaps them
static PwArg2Fn g_pwSetClear = (PwArg2Fn)(uintptr_t)PW_SETCLEAR;
static LONG(__fastcall* g_pwLock)(void* lock, void* edx, const DWORD* deadline) = (LONG(__fastcall*)(void*, void*, const DWORD*))(uintptr_t)TS3A(0x004E16F0);
static LONG(__fastcall* g_pwUnlock)(void* lock, void* edx) = (LONG(__fastcall*)(void*, void*))(uintptr_t)TS3A(0x004E17B0);
static const DWORD* g_pwForever = (const DWORD*)(uintptr_t)TS3A(0x00FB2CD0);  // the deadline the game passes
static DWORD g_pwShadowVt = TS3A(0x00FFE078), g_pwIndexVt = TS3A(0x00FB2840);

enum { kPwMaxDb = 4096, kPwSlots = 16384, kPwNone = 0x7FFFFFFF, kPwCheckEvery = 1024, kPwMaxCycles = 2000000 };
enum { PWK_ASK = 0, PWK_CLOSED = 1, PWK_OPEN = 2 };
struct PwPair { u8* db; DWORD prio; };
struct PwRec { u8* db; u8* data; LONG changedAt; LONG list; u8 kind, shadowed; };  // what was last seen at a list position
struct PwEntry { DWORD key[4]; LONG gen, noes; LONG used; };                       // noes: the first so many positions said no
struct PwStat {
    DWORD calls, repeats, stale, asked, gameAsked, skipClosed, skipOpen, misses, handed, events, listEvents, raced, moved, checks, over;
    DWORD timedMine, timedGame;
    unsigned __int64 cycMine, cycGame;
};
struct PwRun {
    LONG list, startGen, entryGen, noes, n;
    bool known, handed;  // key was in the memo; the game's walk answered (list changed under the walk, or not our manager)
    DWORD skipped[kPwMaxDb / 32];
};

static CRITICAL_SECTION g_pwCs;
static PwRec g_pwRec[kPwMaxDb];
static LONG g_pwRecN;   // positions ever used
static PwEntry* g_pwT;  // kPwSlots, pairs
static LONG g_pwGen, g_pwList;
static u8* g_pwMgr;
static PwStat g_pwS;  // since the last line
static LONG g_pwWrong;
static volatile LONG g_pwDead, g_pwCalls, g_pwTick;
static bool g_pwShadow, g_pwReady;

// ---- under g_pwCs ----
static inline bool PwSince(LONG gen, LONG changedAt) { return (LONG)((DWORD)gen - (DWORD)changedAt) >= 0; }

static PwEntry* PwFind(const DWORD* key, bool make) {
    DWORD h = (key[2] ^ key[3] * 0x9E3779B1u) * 0x85EBCA6Bu ^ (key[0] * 0xC2B2AE35u + key[1]);
    h = (h ^ h >> 15) * 0x9E3779B1u >> 18;  // 14 bits
    PwEntry* const a = g_pwT + (h & ~1u);
    for (int i = 0; i < 2; i++)
        if (a[i].used && a[i].key[0] == key[0] && a[i].key[1] == key[1] && a[i].key[2] == key[2] && a[i].key[3] == key[3]) return a + i;
    if (!make) return NULL;
    if (!a[0].used) return a;
    if (a[1].used) a[0] = a[1];  // the older one goes
    return a + 1;
}
static void PwLearn(const DWORD* key, LONG gen, LONG noes) {
    PwEntry* const e = PwFind(key, true);
    memcpy(e->key, key, 16);
    e->gen = gen, e->noes = noes, e->used = 1;
}
static bool PwIsIndex(const u8* idx) {  // another thread may delete it at this moment
    __try {
        return *(const DWORD*)idx == g_pwIndexVt;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
// Brings the record of list position i up to date and returns its kind; any difference counts as a change.
static int PwSync(LONG i, u8* db) {
    PwRec& r = g_pwRec[i];
    if (i >= g_pwRecN) g_pwRecN = i + 1;
    if (r.db != db || r.list != g_pwList) {  // the class cannot change while the list stays as it is
        r.shadowed = *(const DWORD*)db == g_pwShadowVt;
        r.list = g_pwList;
        if (r.db != db) r.db = db, r.data = NULL, r.kind = PWK_ASK, r.changedAt = ++g_pwGen;
    }
    if (!r.shadowed) {
        if (r.kind != PWK_ASK) r.kind = PWK_ASK, r.data = NULL, r.changedAt = ++g_pwGen;
        return PWK_ASK;
    }
    int kind = PWK_ASK;
    u8* data = *(u8* volatile*)(db + 0xB0);
    if (data) kind = PWK_CLOSED;
    else if (*(volatile const DWORD*)(db + 0xFC) == 0 && (*(volatile const DWORD*)(db + 0xD8) & 1) && (*(volatile const DWORD*)(db + 0x14) & 1)) {
        data = *(u8* volatile*)(db + 0x70);
        if (data && ((r.kind == PWK_OPEN && r.data == data) || PwIsIndex(data))) kind = PWK_OPEN;
        else data = NULL;
    }
    if (r.kind != kind || r.data != data) r.kind = (u8)kind, r.data = data, r.changedAt = ++g_pwGen;
    return kind;
}
static void PwStart(PwRun* r, const DWORD* key, LONG n) {
    r->list = g_pwList;
    r->startGen = g_pwGen;
    r->n = n;
    const PwEntry* const e = PwFind(key, false);
    r->known = e != NULL;
    r->entryGen = e ? e->gen : 0;
    r->noes = e ? e->noes : 0;
    memset(r->skipped, 0, ((DWORD)n + 31) / 32 * 4);
    ++g_pwS.calls;
    if (e) ++g_pwS.repeats;
}
// May position i be passed over? *stale: it could have been if the entry were fresh.
static bool PwMaySkip(PwRun* r, LONG i, u8* db, bool* stale) {
    const int kind = PwSync(i, db);
    if (kind == PWK_ASK || (r->known && i >= r->noes)) return false;
    if (!r->known || !PwSince(r->entryGen, g_pwRec[i].changedAt)) { *stale = true; return false; }
    r->skipped[i / 32] |= 1u << (i & 31);
    if (kind == PWK_CLOSED) ++g_pwS.skipClosed; else ++g_pwS.skipOpen;
    return true;
}

// ---- hooks on everything that changes a package's data or the list ----
static void PwData(const u8* data, bool gone) {
    if (g_pwDead) return;
    EnterCriticalSection(&g_pwCs);
    ++g_pwS.events;
    ++g_pwGen;
    for (LONG i = 0; i < g_pwRecN; i++)
        if (g_pwRec[i].data == data) {
            g_pwRec[i].changedAt = g_pwGen;
            if (gone) g_pwRec[i].data = NULL, g_pwRec[i].kind = PWK_ASK;
        }
    LeaveCriticalSection(&g_pwCs);
}
static void PwListEvent() {
    if (g_pwDead) return;
    EnterCriticalSection(&g_pwCs);
    ++g_pwS.listEvents;
    ++g_pwList;
    LeaveCriticalSection(&g_pwCs);
}
static DWORD __fastcall PwSetFillHook(u8* set, void* edx, DWORD a) {
    PwData(set, false);
    const DWORD r = g_pwSetFillOrig(set, edx, a);
    PwData(set, false);
    return r;
}
static DWORD __fastcall PwSetLoadHook(u8* set, void* edx, DWORD a, DWORD b) {
    PwData(set, false);
    const DWORD r = g_pwSetLoadOrig(set, edx, a, b);
    PwData(set, false);
    return r;
}
static DWORD __fastcall PwSetEndHook(u8* set, void* edx, DWORD a, DWORD b) {  // the clear call at 0x72DB9F: the last reference is gone
    PwData(set, true);
    const DWORD r = g_pwSetClear(set, edx, a, b);
    PwData(set, true);
    return r;
}
static DWORD __fastcall PwIdxLoadHook(u8* idx, void* edx, DWORD a, DWORD b, DWORD c) {
    PwData(idx, false);
    const DWORD r = g_pwIdxLoadOrig(idx, edx, a, b, c);
    PwData(idx, false);
    return r;
}
static DWORD __fastcall PwIdxFreeHook(u8* idx, void* edx) {
    PwData(idx, true);
    const DWORD r = g_pwIdxFreeOrig(idx, edx);
    PwData(idx, true);
    return r;
}
static DWORD __fastcall PwRegisterHook(u8* mgr, void* edx, DWORD add, u8* db, LONG prio) {
    PwListEvent();
    const DWORD r = g_pwRegisterOrig(mgr, edx, add, db, prio);
    PwListEvent();
    return r;
}
static DWORD __fastcall PwReposHook(u8* mgr, void* edx, u8* db, LONG prio) {
    PwListEvent();
    const DWORD r = g_pwReposOrig(mgr, edx, db, prio);
    PwListEvent();
    return r;
}
static DWORD __fastcall PwShutdownHook(u8* mgr, void* edx) {
    PwListEvent();
    const DWORD r = g_pwShutdownOrig(mgr, edx);
    PwListEvent();
    return r;
}

// ---- lookups ----
static inline u8 PwAsk(u8* db, const DWORD* key) {
    const PwAskFn ask = *(const PwAskFn*)(*(const u8* const*)db + 0x34);
    return ask(db, NULL, key, 0, 1, 6, 1, 0);
}
// Takes M's lock, then g_pwCs, and starts the run. False: nothing is held and the game's walk must answer.
static bool PwBegin(u8* mgr, const DWORD* key, PwRun* r, PwPair** list) {
    g_pwLock(mgr + 0x48, NULL, g_pwForever);
    PwPair* const b = *(PwPair**)(mgr + 0x30);
    const LONG n = (LONG)(*(PwPair**)(mgr + 0x34) - b);
    EnterCriticalSection(&g_pwCs);
    if (!g_pwMgr) g_pwMgr = mgr;
    if (mgr != g_pwMgr || n < 0 || n > kPwMaxDb) {
        ++g_pwS.handed;
        LeaveCriticalSection(&g_pwCs);
        g_pwUnlock(mgr + 0x48, NULL);
        r->handed = true;
        return false;
    }
    r->handed = false;
    PwStart(r, key, n);
    *list = b;
    return true;
}

// The walk with skipping. Same order, same questions for every package that is not skipped.
static u8* PwWalk(u8* mgr, void* edx, const DWORD* key, DWORD* prio, PwRun* r) {
    PwPair* b;
    if (!PwBegin(mgr, key, r, &b)) return g_pwWalkOrig(mgr, edx, key, prio);
    bool stale = !r->known;
    for (LONG i = 0; i < r->n; i++) {
        u8* const db = b[i].db;
        if (PwMaySkip(r, i, db, &stale)) continue;
        ++g_pwS.asked;
        LeaveCriticalSection(&g_pwCs);
        g_pwUnlock(mgr + 0x48, NULL);
        if (PwAsk(db, key)) {
            *prio = b[i].prio;  // read after the question, without the lock, as the game does
            if (stale || i != r->noes) {
                EnterCriticalSection(&g_pwCs);
                PwLearn(key, r->startGen, i);
                LeaveCriticalSection(&g_pwCs);
            }
            return db;
        }
        g_pwLock(mgr + 0x48, NULL, g_pwForever);
        EnterCriticalSection(&g_pwCs);
        if (g_pwList != r->list || *(PwPair**)(mgr + 0x30) != b || *(PwPair**)(mgr + 0x34) != b + r->n || b[i].db != db) {
            ++g_pwS.handed;  // the list changed meanwhile: the game's walk from the top (its own one would go on with old pointers)
            LeaveCriticalSection(&g_pwCs);
            g_pwUnlock(mgr + 0x48, NULL);
            r->handed = true;
            return g_pwWalkOrig(mgr, edx, key, prio);
        }
    }
    ++g_pwS.misses;
    if (stale || r->noes != r->n) PwLearn(key, r->startGen, r->n);
    LeaveCriticalSection(&g_pwCs);
    g_pwUnlock(mgr + 0x48, NULL);
    return NULL;
}

// Compares a run with the game's answer. Wrong = the game's winner is a package the run passed over although nothing about it changed.
// learn: the run asked nobody (shadow), the memo learns from the game's answer.
static void PwJudge(u8* mgr, const DWORD* key, PwRun* r, u8* game, const u8* mine, bool learn) {
    if (r->handed) return;
    bool wrong = false;
    LONG pos = kPwNone;
    g_pwLock(mgr + 0x48, NULL, g_pwForever);
    EnterCriticalSection(&g_pwCs);
    ++g_pwS.checks;
    PwPair* const b = *(PwPair**)(mgr + 0x30);
    if (g_pwList != r->list || *(PwPair**)(mgr + 0x34) != b + r->n) ++g_pwS.raced;
    else {
        if (game)
            for (LONG i = 0; i < r->n; i++)
                if (b[i].db == game) { pos = i; break; }
        if (game && pos == kPwNone) ++g_pwS.raced;
        else {
            g_pwS.gameAsked += (DWORD)(pos == kPwNone ? r->n : pos + 1);
            if (pos != kPwNone && (r->skipped[pos / 32] >> (pos & 31) & 1)) {
                PwSync(pos, game);
                if (PwSince(r->entryGen, g_pwRec[pos].changedAt)) wrong = true, ++g_pwWrong;
                else ++g_pwS.raced;
            } else if (!learn && game != mine) ++g_pwS.moved;  // a package that was asked changed in between
            if (learn) PwLearn(key, r->startGen, pos == kPwNone ? r->n : pos);
        }
    }
    const LONG n = g_pwWrong;
    LeaveCriticalSection(&g_pwCs);
    g_pwUnlock(mgr + 0x48, NULL);
    if (!wrong) return;
    if (n <= 10) Log("pkgwalk MISMATCH key %08lX %08lX %08lX %08lX: game's package %p at position %ld was passed over", key[0], key[1], key[2], key[3], game, pos);
    if ((!g_pwShadow || n >= 1000) && !InterlockedExchange(&g_pwDead, 1)) Log("pkgwalk: switched off after %ld wrong answers", n);
}

static void PwTime(bool mine, unsigned __int64 cyc) {
    EnterCriticalSection(&g_pwCs);
    if (cyc > kPwMaxCycles) ++g_pwS.over;  // opened a file or waited
    else if (mine) g_pwS.cycMine += cyc, ++g_pwS.timedMine;
    else g_pwS.cycGame += cyc, ++g_pwS.timedGame;
    LeaveCriticalSection(&g_pwCs);
}

static u8* PwShadow(u8* mgr, void* edx, const DWORD* key, DWORD* prio, DWORD turn) {
    PwRun r;
    if (turn == 0) {  // ours runs first and is timed
        DWORD mp = 0;
        const unsigned __int64 t = __rdtsc();
        const u8* const mine = PwWalk(mgr, edx, key, &mp, &r);
        PwTime(true, __rdtsc() - t);
        u8* const game = g_pwWalkOrig(mgr, edx, key, prio);
        PwJudge(mgr, key, &r, game, mine, false);
        return game;
    }
    if (turn == 64) {  // the game's walk alone: ours would warm the cache for it
        const unsigned __int64 t = __rdtsc();
        u8* const game = g_pwWalkOrig(mgr, edx, key, prio);
        PwTime(false, __rdtsc() - t);
        return game;
    }
    PwPair* b;
    if (PwBegin(mgr, key, &r, &b)) {  // which ones would be passed over
        bool stale = false;
        for (LONG i = 0; i < r.n; i++) PwMaySkip(&r, i, b[i].db, &stale);
        if (stale && r.known) ++g_pwS.stale;
        LeaveCriticalSection(&g_pwCs);
        g_pwUnlock(mgr + 0x48, NULL);
    }
    u8* const game = g_pwWalkOrig(mgr, edx, key, prio);
    PwJudge(mgr, key, &r, game, NULL, true);
    return game;
}

static void PwLine() {
    const LONG due = g_pwTick, now = (LONG)GetTickCount();
    if (now - due < 60000 || InterlockedCompareExchange(&g_pwTick, now, due) != due) return;
    EnterCriticalSection(&g_pwCs);
    const PwStat s = g_pwS;
    memset(&g_pwS, 0, sizeof(g_pwS));
    const LONG wrong = g_pwWrong, dbs = g_pwRecN;
    LeaveCriticalSection(&g_pwCs);
    const DWORD calls = s.calls ? s.calls : 1, checks = s.checks ? s.checks : 1;
    Log("pkgwalk: %s, %ld s: %lu lookups (%lu%% keys seen before, %lu%% of all with changed packages, %lu nowhere), %ld packages; per 100 lookups: "
        "passed over %lu closed + %lu open, asked by us %lu, by the game %lu; changes: packages %lu, list %lu; wrong %ld in all, raced %lu, "
        "moved %lu, handed over %lu",
        g_pwDead ? "OFF" : g_pwShadow ? "shadow" : "on", (now - due) / 1000, s.calls, (DWORD)((unsigned __int64)s.repeats * 100 / calls),
        (DWORD)((unsigned __int64)s.stale * 100 / calls), s.misses, dbs, (DWORD)((unsigned __int64)s.skipClosed * 100 / calls),
        (DWORD)((unsigned __int64)s.skipOpen * 100 / calls), (DWORD)((unsigned __int64)s.asked * 100 / calls),
        (DWORD)((unsigned __int64)s.gameAsked * 100 / checks), s.events, s.listEvents, wrong, s.raced, s.moved, s.handed);
    if (s.timedMine && s.timedGame)
        Log("pkgwalk: cycles per lookup, each side timed when it runs first: ours %lu (%lu samples), game %lu (%lu samples), %lu slow ones left out",
            (DWORD)(s.cycMine / s.timedMine), s.timedMine, (DWORD)(s.cycGame / s.timedGame), s.timedGame, s.over);
}

static u8* __fastcall PwWalkHook(u8* mgr, void* edx, const DWORD* key, DWORD* prio) {
    if (g_pwDead) return g_pwWalkOrig(mgr, edx, key, prio);
    const DWORD turn = (DWORD)InterlockedIncrement(&g_pwCalls);
    if ((turn & 255) == 0) PwLine();
    if (g_pwShadow) return PwShadow(mgr, edx, key, prio, turn & 127);
    PwRun r;
    if (turn % kPwCheckEvery) return PwWalk(mgr, edx, key, prio, &r);
    DWORD mp = 0;
    const u8* const mine = PwWalk(mgr, edx, key, &mp, &r);
    u8* const game = g_pwWalkOrig(mgr, edx, key, prio);
    PwJudge(mgr, key, &r, game, mine, false);
    return game;
}

// ---- install ----
static DWORD __fastcall PpRegisterHook(u8* m, void* edx, DWORD add, u8* db, LONG prio);  // pkgprobe.cpp
static DWORD __fastcall PpReposHook(u8* m, void* edx, u8* db, LONG prio);

// A detour, or, where pkgprobe.cpp's detour already stands, our jump in its place with its hook as our "original".
template <class F> static bool PwDetour(const char* name, DWORD at, const u8* pro, size_t len, void* hook, F* slot, void* before = NULL) {
    u8* const t = (u8*)(uintptr_t)at;
    if (before && Readable(t, 5) && t[0] == 0xE9 && (DWORD)(at + 5 + *(const LONG*)(t + 1)) == (DWORD)(uintptr_t)before) {
        *slot = (F)(uintptr_t)before;
        MemoryBarrier();
        u8 jmp[5] = {0xE9};
        *(LONG*)(jmp + 1) = (LONG)((u8*)hook - (t + 5));
        if (!Write5(t, jmp)) { *slot = NULL; return false; }
        Log("OK   detour %s at 0x%08X, in front of pkgprobe's", name, at);
        return true;
    }
    return InstallDetour(name, at, pro, len, hook, slot) != NULL;
}

static bool PwSetup() {
    if (!g_pwT) {
        g_pwT = (PwEntry*)VirtualAlloc(NULL, kPwSlots * sizeof(PwEntry), MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
        if (!g_pwT) return false;
        InitializeCriticalSectionAndSpinCount(&g_pwCs, 1000);
    }
    g_pwTick = (LONG)GetTickCount();
    return true;
}

static bool ApplyPkgWalk(const wchar_t* ini) {  // after ApplyPkgProbe
    const UINT mode = GetPrivateProfileIntW(L"PkgWalk", L"Enabled", 0, ini);
    if (!mode) return false;
    if (ApexStandsDown(AXF_RES_LOOKUP, "[PkgWalk]", "entries 0x4AFFC0, 0x4B2D00")) return false;
    if (!Matches((const void*)(uintptr_t)PW_WALK, kPwWalk, sizeof(kPwWalk))) {
        Log("SKIP pkgwalk: bytes at 0x%08lX differ: not installed", PW_WALK);
        return false;
    }
    if (!PwSetup()) { Log("SKIP pkgwalk: no memory"); return false; }
    g_pwShadow = mode == 2;
    // the writers first; the walk goes in only when all of them stand. Writer hooks alone change nothing.
    static const CallSite kEnd[] = {{PW_SETEND_SITE, PW_SETCLEAR, (void*)PwSetEndHook}};
    const bool all =
        PwDetour("RegisterDatabase (pkgwalk)", PW_REGISTER, kPwRegister, sizeof(kPwRegister), (void*)PwRegisterHook, &g_pwRegisterOrig, (void*)PpRegisterHook) &&
        PwDetour("SetDatabasePriority (pkgwalk)", PW_REPOS, kPwRepos, sizeof(kPwRepos), (void*)PwReposHook, &g_pwReposOrig, (void*)PpReposHook) &&
        PwDetour("resource manager shutdown (pkgwalk)", PW_SHUTDOWN, kPwShutdown, sizeof(kPwShutdown), (void*)PwShutdownHook, &g_pwShutdownOrig) &&
        PwDetour("package key set fill (pkgwalk)", PW_SETFILL, kPwSetFill, sizeof(kPwSetFill), (void*)PwSetFillHook, &g_pwSetFillOrig) &&
        PwDetour("package key set load (pkgwalk)", PW_SETLOAD, kPwSetLoad, sizeof(kPwSetLoad), (void*)PwSetLoadHook, &g_pwSetLoadOrig) &&
        PwDetour("package index load (pkgwalk)", PW_IDXLOAD, kPwIdxLoad, sizeof(kPwIdxLoad), (void*)PwIdxLoadHook, &g_pwIdxLoadOrig) &&
        PwDetour("package index free (pkgwalk)", PW_IDXFREE, kPwIdxFree, sizeof(kPwIdxFree), (void*)PwIdxFreeHook, &g_pwIdxFreeOrig) &&
        PatchCalls("package key set end (pkgwalk)", kEnd, 1) &&
        PwDetour("package walk (pkgwalk)", PW_WALK, kPwWalk, sizeof(kPwWalk), (void*)PwWalkHook, &g_pwWalkOrig);
    if (!all) {
        InterlockedExchange(&g_pwDead, 1);
        Log("SKIP pkgwalk: a hook did not go in; the game's walk stays");
        return false;
    }
    g_pwReady = true;
    Log("OK   pkgwalk: memo in front of the package walk 0x%08lX (%s)", PW_WALK, g_pwShadow ? "SHADOW: the game's answers are used" : "on");
    return true;
}
