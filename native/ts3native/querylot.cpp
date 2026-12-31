// [QueryLot]: Queries.GetObjects / CountObjects without the serial cache misses. Included by ts3native.cpp after
// savewrite.cpp (CallSite, PatchCalls) and simloop.cpp (SimPumpAdd).
//
// Three loops of one call chain (IC_Query_GetObjectsOnLot 0x749D30, IC_Query_CountObjectsOnLot 0x749BC0, host +0xC0
// 0xD798F0) read one far object after the other, each read waits for the one before [verified disassembly, Steam 1.67]:
//  1. 0x7499B0(idLo, idHi, room, vec): the lot's own objects, then EVERY object of the world lot ([mgr+0xB0]), reading its
//     world component (+8/+0xC lot id, +0x20 room). QlLot does the same reads 16 objects at a time, prefetching.
//  2. 0xD798F0's id loop: one 0xD726F0 lookup per id. QlFind prefetches the lookups of the ids that follow, then calls it.
//  3. 0xD79800(map, class, vec): every script object of the host map against one class. QlWalk prefetches nodes and objects
//     and remembers the answer per vtable for the length of one walk.
// Same entries in the same order. Nothing is kept between calls, so no invalidation. Only call sites are patched; the game's
// functions stay whole for the shadow mode. Room quirk kept: for world-lot objects EA tests (comp.room == room) == room.
// Enabled: 1 = on, 2 = shadow (the game's answer is returned, ours is compared), 3 = on and off in turns of 60 s with cycles.
static const DWORD QL_LOT = TS3A(0x007499B0), QL_FIND = TS3A(0x00D726F0), QL_WALK = TS3A(0x00D79800);
static const DWORD QL_PROXY = TS3A(0x01220EC0);  // mono transparent proxy class: 0xEA3220 looks past the vtable for it
struct QlVec { u8 *b, *e, *cap; };
typedef u8*(__fastcall* QlLotByIdFn)(void* mgr, void* edx, DWORD lo, DWORD hi, DWORD zero);
typedef void(__fastcall* QlReserveFn)(QlVec* v, void* edx, DWORD n);
typedef void(__fastcall* QlGrowFn)(QlVec* v, void* edx, u8* pos, const void* val);
typedef u8*(__cdecl* QlIsInstFn)(u8* obj, u8* klass);
typedef int(__cdecl* QlLotFn)(DWORD lo, DWORD hi, DWORD room, QlVec* v);
typedef void*(__fastcall* QlFindFn)(u8* map, void* edx, void* out, const DWORD* id);
typedef void(__fastcall* QlWalkFn)(u8* self, void* edx, u8* map, u8* klass, QlVec* v);
static QlLotByIdFn g_qylLotById = (QlLotByIdFn)(uintptr_t)TS3A(0x00C62D40);
static QlReserveFn g_qylReserve = (QlReserveFn)(uintptr_t)TS3A(0x00749950);
static QlGrowFn g_qylGrow8 = (QlGrowFn)(uintptr_t)TS3A(0x00D53FA0), g_qylGrow4 = (QlGrowFn)(uintptr_t)TS3A(0x00B7B1E0);
static QlIsInstFn g_qylIsInst = (QlIsInstFn)(uintptr_t)TS3A(0x00EA3820);  // through the entry: a detour there still runs
static QlLotFn g_qylLotOrig = (QlLotFn)(uintptr_t)QL_LOT;
static QlFindFn g_qylFindOrig = (QlFindFn)(uintptr_t)QL_FIND;
static QlWalkFn g_qylWalkOrig = (QlWalkFn)(uintptr_t)QL_WALK;
static u8* const* g_qylMgr = (u8* const*)(uintptr_t)TS3A(0x011ECBC4);
static const DWORD* g_qylBit = (const DWORD*)(uintptr_t)TS3A(0x011ECF08);
static const DWORD* g_qylProxy = (const DWORD*)(uintptr_t)QL_PROXY;
static volatile LONG g_qylOn, g_qylShadow, g_qylTime;
static volatile LONG g_qylLots, g_qylWalks, g_qylBad;
struct QlClock { unsigned __int64 cyc; DWORD calls, items; };
static QlClock g_qylClk[2][2];  // [off / on][lot, class walk]; sim thread only

#define QL_PF(p) _mm_prefetch((const char*)(p), _MM_HINT_T0)
static __forceinline DWORD QlD(const void* p, DWORD off) { return *(const DWORD*)((const u8*)p + off); }
static __forceinline u8* QlP(const void* p, DWORD off) { return *(u8* const*)((const u8*)p + off); }

// Where the answers go: the game's vector, or (shadow) a comparison with what the game already wrote.
struct QlOut { QlVec* v; const u8 *at, *end; bool shadow, bad; };
static __forceinline void QlPut(QlOut& o, const void* val, DWORD n, QlGrowFn grow) {
    if (o.shadow) {
        if ((DWORD)(o.end - o.at) < n || memcmp(o.at, val, n)) o.bad = true;
        else o.at += n;
        return;
    }
    u8* const e = o.v->e;
    if (e >= o.v->cap) { grow(o.v, NULL, e, val); return; }
    o.v->e = e + n;
    if (!e) return;  // as the game: no write through a null end
    *(DWORD*)e = *(const DWORD*)val;
    if (n == 8) *(DWORD*)(e + 4) = ((const DWORD*)val)[1];
}

// 0x935770: component of one mask bit = pointer number popcount(mask below the bit) at object +0x34
static __forceinline u8* QlComp(const u8* obj, DWORD bit) {
    const DWORD m = QlD(obj, 0x2C);
    if (!(m & bit)) return NULL;
    DWORD x = m & (bit - 1);
    x -= x >> 1 & 0x55555555;
    x = (x & 0x33333333) + (x >> 2 & 0x33333333);
    x = ((x + (x >> 4)) & 0x0F0F0F0F) * 0x01010101 >> 24;
    return QlP(obj, 0x34 + x * 4);
}

static DWORD QlLotRun(DWORD lo, DWORD hi, DWORD room, QlOut& o) {
    DWORD items = 0;
    u8* const mgr = *g_qylMgr;
    u8* const lot = mgr ? g_qylLotById(mgr, NULL, lo, hi, 0) : NULL;
    if (!lot) return 0;
    u8* const* p = *(u8* const**)(lot + 0x14);
    u8* const* e = *(u8* const**)(lot + 0x18);
    if (!o.shadow) g_qylReserve(o.v, NULL, (DWORD)(e - p));
    p = *(u8* const**)(lot + 0x14), e = *(u8* const**)(lot + 0x18);
    const DWORD bit = *g_qylBit;
    items += (DWORD)(e - p);
    for (; p != e; p++) {
        if (e - p > 8) QL_PF(p[8] + 8);
        const u8* obj = *p;
        if (room != 0xFFFFFFFF) {
            if (e - p > 8) QL_PF(p[8] + 0x38);
            if (QlD(QlComp(obj, bit), 0x20) != room) continue;  // no component = the game's own null read
        }
        QlPut(o, obj + 8, 8, g_qylGrow8);
    }
    u8* const world = QlP(mgr, 0xB0);
    if (!world) return items;
    p = *(u8* const**)(world + 0x14), e = *(u8* const**)(world + 0x18);
    items += (DWORD)(e - p);
    const DWORD total = (DWORD)(e - p);
    for (DWORD i = 0; i < total && i < 16; i++)
        if (p[i]) QL_PF(p[i] + 0x2C), QL_PF(p[i] + 0x44);
    for (DWORD i = 0; i < total; i += 16) {
        const DWORD n = total - i < 16 ? total - i : 16, more = total - i - n < 16 ? total - i - n : 16;
        u8* c[16];
        for (DWORD k = 0; k < more; k++)
            if (p[i + 16 + k]) QL_PF(p[i + 16 + k] + 0x2C), QL_PF(p[i + 16 + k] + 0x44);
        for (DWORD k = 0; k < n; k++) {
            c[k] = p[i + k] ? QlComp(p[i + k], bit) : NULL;
            if (c[k]) QL_PF(c[k] + 8);
        }
        for (DWORD k = 0; k < n; k++) {
            if (!c[k] || QlD(c[k], 8) != lo || QlD(c[k], 0xC) != hi) continue;
            if (room != 0xFFFFFFFF && (DWORD)(QlD(c[k], 0x20) == room) != room) continue;  // EA's test, kept
            QlPut(o, p[i + k] + 8, 8, g_qylGrow8);
        }
    }
    return items;
}

static int __cdecl QlLot(DWORD lo, DWORD hi, DWORD room, QlVec* v) {
    if (g_qylShadow) {
        const DWORD had = (DWORD)(v->e - v->b);
        const int r = g_qylLotOrig(lo, hi, room, v);
        QlOut o = {v, v->b + had, v->e, true, false};
        QlLotRun(lo, hi, room, o);
        g_qylLots++;
        if ((o.bad || o.at != o.end) && ++g_qylBad <= 20)
            Log("querylot: MISMATCH lot 0x%08lX%08lX room %ld: the game has %d ids, ours differs at %d", hi, lo, (LONG)room, r, (int)(o.at - v->b) / 8);
        return r;
    }
    const LONG on = g_qylOn;
    const unsigned __int64 t0 = g_qylTime ? __rdtsc() : 0;
    int r;
    if (on) {
        QlOut o = {v, NULL, NULL, false, false};
        QlLotRun(lo, hi, room, o);
        r = (int)(v->e - v->b) >> 3;
    } else r = g_qylLotOrig(lo, hi, room, v);
    if (g_qylTime) g_qylClk[on ? 1 : 0][0].cyc += __rdtsc() - t0, g_qylClk[on ? 1 : 0][0].calls++, g_qylClk[on ? 1 : 0][0].items += r;
    return r;
}

// Host map 0xD726F0: +4 buckets (count + 1, the last is the end marker), +8 count; node: id +0, MonoObject* +0xC, next +0x10.
static __forceinline u8* const* QlSlot(const u8* map, const DWORD* id) { return *(u8* const**)(map + 4) + *id % QlD(map, 8); }
// left = ids from this one to the last one, this one included
static __forceinline void QlAhead(const u8* map, const DWORD* id, DWORD left) {
    if (left > 12) QL_PF(QlSlot(map, id + 24));
    if (left > 7)
        if (const u8* n = *QlSlot(map, id + 14)) QL_PF(n + 0xC);
    if (left > 3)
        if (const u8* n = *QlSlot(map, id + 6)) QL_PF(QlP(n, 0xC));  // isinst reads the object's vtable next
}
// The call at 0xD79990; the caller's count of ids left is its [esp+14h], +0x20 from our return address slot.
static __declspec(noinline) void* __fastcall QlFind(u8* map, void* edx, void* out, const DWORD* id) {
    if (g_qylOn) QlAhead(map, id, *(const DWORD*)((const u8*)_AddressOfReturnAddress() + 0x20));
    return g_qylFindOrig(map, edx, out, id);
}

static DWORD QlWalkRun(u8* self, u8* map, u8* klass, QlOut& o) {
    u8* const* const b = *(u8* const**)(map + 4);
    const DWORD n = QlD(map, 8);
    const u8* const gone = self + 0xC04;  // list of ids to leave out: next +0, id +8
    const u8* const first = QlP(gone, 0);
    struct { DWORD vt, yes; } memo[64];
    memset(memo, 0, sizeof(memo));
    DWORD items = 0;
    for (DWORD i = 0; i < n; i++) {
        if (n - i > 12)
            if (const u8* a = b[i + 12]) QL_PF(a + 0xC);
        if (n - i > 6)
            if (const u8* a = b[i + 6]) QL_PF(QlP(a, 0xC));
        for (const u8* nd = b[i]; nd; nd = QlP(nd, 0x10)) {
            items++;
            u8* const obj = QlP(nd, 0xC);
            const DWORD vt = obj ? QlD(obj, 0) : 0, h = (vt >> 3 ^ vt >> 9) & 63;
            DWORD yes;
            if (vt && memo[h].vt == vt) yes = memo[h].yes;
            else {
                yes = g_qylIsInst(obj, klass) != NULL;
                if (vt && QlD((const void*)(uintptr_t)vt, 0) != *g_qylProxy) memo[h].vt = vt, memo[h].yes = yes;
            }
            if (!yes) continue;
            const u8* g = first;
            while (g != gone && (QlD(g, 8) != QlD(nd, 0) || QlD(g, 0xC) != QlD(nd, 4))) g = QlP(g, 0);
            if (g == gone) QlPut(o, nd + 0xC, 4, g_qylGrow4);
        }
    }
    return items;
}

static void __fastcall QlWalk(u8* self, void* edx, u8* map, u8* klass, QlVec* v) {
    if (g_qylShadow) {
        const DWORD had = (DWORD)(v->e - v->b);
        g_qylWalkOrig(self, edx, map, klass, v);
        QlOut o = {v, v->b + had, v->e, true, false};
        QlWalkRun(self, map, klass, o);
        g_qylWalks++;
        if ((o.bad || o.at != o.end) && ++g_qylBad <= 20)
            Log("querylot: MISMATCH class walk 0x%08lX: the game has %d objects, ours differs at %d", (DWORD)(uintptr_t)klass, (int)(v->e - v->b) / 4, (int)(o.at - v->b) / 4);
        return;
    }
    const LONG on = g_qylOn;
    const unsigned __int64 t0 = g_qylTime ? __rdtsc() : 0;
    if (on) {
        QlOut o = {v, NULL, NULL, false, false};
        QlWalkRun(self, map, klass, o);
    } else g_qylWalkOrig(self, edx, map, klass, v);
    if (g_qylTime) g_qylClk[on ? 1 : 0][1].cyc += __rdtsc() - t0, g_qylClk[on ? 1 : 0][1].calls++;
}

static DWORD g_qylTick;
static LONG g_qylLines;
static void __cdecl QlPump() {
    const DWORD now = GetTickCount();
    if (now - g_qylTick < (g_qylTime ? 60000u : 600000u)) return;
    g_qylTick = now;
    if (g_qylTime) {
        QlClock* const c = g_qylClk[g_qylOn ? 1 : 0];
        if (++g_qylLines <= 400)
            Log("querylot: %s: lot lists %lu, %lu cycles each; class walks %lu, %lu cycles each", g_qylOn ? "on" : "off", c[0].calls,
                (DWORD)(c[0].calls ? c[0].cyc / c[0].calls : 0), c[1].calls, (DWORD)(c[1].calls ? c[1].cyc / c[1].calls : 0));
        memset(c, 0, sizeof(g_qylClk[0]));
        g_qylOn = !g_qylOn;
    } else if (++g_qylLines <= 400) Log("querylot: shadow: lot lists %ld, class walks %ld, mismatches %ld", g_qylLots, g_qylWalks, g_qylBad);
}

static bool ApplyQueryLot(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"QueryLot", L"Enabled", 0, ini);
    if (!mode) return false;
    const CallSite s[] = {{TS3A(0x00749C09), QL_LOT, (void*)QlLot},   {TS3A(0x00749D7B), QL_LOT, (void*)QlLot},
                          {TS3A(0x00D79990), QL_FIND, (void*)QlFind}, {TS3A(0x00D79A61), QL_WALK, (void*)QlWalk},
                          {TS3A(0x00D79A75), QL_WALK, (void*)QlWalk}};
    g_qylShadow = mode == 2, g_qylTime = mode == 3, g_qylOn = mode == 1, g_qylTick = GetTickCount();
    if (!PatchCalls("querylot", s, 5)) return false;
    if (mode != 1) SimPumpAdd(QlPump, "querylot: count line");
    return true;
}
