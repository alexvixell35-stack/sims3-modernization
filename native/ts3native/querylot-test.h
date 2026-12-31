// querylot.cpp: random lots and host maps, ours against plain ports of the game's loops (0x7499B0, 0xD79800).
static u8 g_qltMem[1 << 20];
static DWORD g_qltUsed, g_qltSeed = 1, g_qltIsInst, g_qltBitV = 0x40, g_qltProxyV;
static u8 *g_qltLot, *g_qltMgr;
static DWORD QltRnd(DWORD n) { return (g_qltSeed = g_qltSeed * 1103515245u + 12345u) / 65536u % n; }
static u8* QltNew(DWORD n) { u8* p = g_qltMem + g_qltUsed; g_qltUsed += (n + 15) & ~15u; assert(g_qltUsed <= sizeof(g_qltMem)); memset(p, 0, n); return p; }
static void QltSet(u8* p, DWORD off, DWORD v) { *(DWORD*)(p + off) = v; }
static DWORD QltA(const void* p) { return (DWORD)(uintptr_t)p; }
static u8* __fastcall QltLotById(void*, void*, DWORD lo, DWORD, DWORD) { return lo == 99 ? NULL : g_qltLot; }
static void __fastcall QltReserve(QlVec*, void*, DWORD) {}
static void QltGrow(QlVec* v, u8* pos, const void* val, DWORD n) {
    assert(pos == v->e);
    const DWORD used = (DWORD)(v->e - v->b), cap = used ? used * 2 : n;
    u8* const b = QltNew(cap);
    memcpy(b, v->b, used), memcpy(b + used, val, n);
    v->b = b, v->e = b + used + n, v->cap = b + cap;
}
static void __fastcall QltGrow8(QlVec* v, void*, u8* pos, const void* val) { QltGrow(v, pos, val, 8); }
static void __fastcall QltGrow4(QlVec* v, void*, u8* pos, const void* val) { QltGrow(v, pos, val, 4); }
static void QltPush(QlVec* v, const void* val, DWORD n) {
    if (v->e >= v->cap) { QltGrow(v, v->e, val, n); return; }
    memcpy(v->e, val, n), v->e += n;
}
static int __cdecl QltLotRef(DWORD lo, DWORD hi, DWORD room, QlVec* v) {
    u8* const lot = *g_qylMgr ? QltLotById(*g_qylMgr, NULL, lo, hi, 0) : NULL;
    for (int w = 0; lot && w < 2; w++) {
        const u8* const box = w ? QlP(*g_qylMgr, 0xB0) : lot;
        if (!box) break;
        for (u8** p = *(u8***)(box + 0x14); p != *(u8***)(box + 0x18); p++) {
            const u8* c = NULL;
            if (*p && QlD(*p, 0x2C) & *g_qylBit) {
                DWORD k = 0;
                for (DWORD b = 1; b < *g_qylBit; b <<= 1) k += (QlD(*p, 0x2C) & b) != 0;
                c = QlP(*p, 0x34 + 4 * k);
            }
            if (!w && room != 0xFFFFFFFF && QlD(c, 0x20) != room) continue;
            if (w && (!c || QlD(c, 8) != lo || QlD(c, 0xC) != hi)) continue;
            if (w && room != 0xFFFFFFFF && (DWORD)(QlD(c, 0x20) == room) != room) continue;
            QltPush(v, *p + 8, 8);
        }
    }
    return (int)(v->e - v->b) >> 3;
}
static u8* __cdecl QltIsInst(u8* obj, u8* klass) {  // vtable +4 = class number, or (proxy) the object's own +4
    g_qltIsInst++;
    if (!obj || !QlD(obj, 0)) return NULL;
    const u8* vt = QlP(obj, 0);
    return (QlD(vt, 0) == g_qltProxyV ? QlD(obj, 4) : QlD(vt, 4)) % 3 == QlD(klass, 0) ? obj : NULL;
}
static void __fastcall QltWalkRef(u8* self, void*, u8* map, u8* klass, QlVec* v) {
    for (DWORD i = 0; i < QlD(map, 8); i++)
        for (u8* n = QlP(QlP(map, 4), i * 4); n; n = QlP(n, 0x10)) {
            if (!QltIsInst(QlP(n, 0xC), klass)) continue;
            bool gone = false;
            for (u8* g = QlP(self, 0xC04); g != self + 0xC04; g = QlP(g, 0)) gone |= !memcmp(g + 8, n, 8);
            if (!gone) QltPush(v, n + 0xC, 4);
        }
}
static u8* QltBox(DWORD n, bool world) {
    u8* const box = QltNew(0x20);
    u8** const list = (u8**)QltNew(n * 4 + 4);
    for (DWORD i = 0; i < n; i++) {
        if (world && QltRnd(9) == 0) continue;  // null entry
        u8* const o = list[i] = QltNew(0x70);
        QltSet(o, 8, QltRnd(1000)), QltSet(o, 0xC, i);
        const DWORD m = QltRnd(0x80) | (world && QltRnd(5) == 0 ? 0 : g_qltBitV);
        QltSet(o, 0x2C, world && QltRnd(7) == 0 ? m & ~g_qltBitV : m);
        for (DWORD b = 1, k = 0; b <= g_qltBitV; b <<= 1)
            if (QlD(o, 0x2C) & b) {
                u8* const c = QltNew(0x30);
                QltSet(o, 0x34 + 4 * k++, QltA(c));
                QltSet(c, 8, QltRnd(2)), QltSet(c, 0xC, QltRnd(4) == 0), QltSet(c, 0x20, QltRnd(3));
            }
    }
    QltSet(box, 0x14, QltA(list)), QltSet(box, 0x18, QltA(list + n));
    return box;
}
static void QltSame(const QlVec& a, const QlVec& b) { assert(a.e - a.b == b.e - b.b && (a.e == a.b || !memcmp(a.b, b.b, a.e - a.b))); }
static void TestQueryLot() {
    g_qylLotById = QltLotById, g_qylReserve = QltReserve, g_qylGrow8 = QltGrow8, g_qylGrow4 = QltGrow4, g_qylIsInst = QltIsInst;
    g_qylLotOrig = QltLotRef, g_qylWalkOrig = QltWalkRef;
    g_qylMgr = &g_qltMgr, g_qylBit = &g_qltBitV, g_qylProxy = &g_qltProxyV;
    static const DWORD kN[] = {0, 1, 7, 8, 9, 15, 16, 17, 31, 32, 33, 100};
    static const DWORD kRoom[] = {0xFFFFFFFF, 0, 1, 2};
    LONG found = 0;
    for (int t = 0; t < 400; t++) {
        g_qltUsed = 0, g_qylOn = 1, g_qylShadow = 0;
        g_qltMgr = t == 5 ? NULL : QltNew(0xC0);
        g_qltLot = QltBox(kN[QltRnd(12)], false);
        if (g_qltMgr && t % 10) QltSet(g_qltMgr, 0xB0, QltA(QltBox(kN[t % 12], true)));
        const DWORD lo = t % 50 == 7 ? 99 : t & 1, room = kRoom[t / 2 % 4];
        QlVec a = {0, 0, 0}, b = {0, 0, 0};
        assert(QlLot(lo, 0, room, &a) == QltLotRef(lo, 0, room, &b));
        QltSame(a, b), found += (LONG)(a.e - a.b);
        g_qylShadow = 1, QlLot(lo, 0, room, &a);  // appends to what is there; equal
        assert(!g_qylBad);
    }
    assert(found > 1000);
    static const DWORD kB[] = {1, 2, 6, 7, 12, 13, 14, 97};
    for (int t = 0; t < 400; t++) {
        g_qltUsed = 0, g_qylOn = 1, g_qylShadow = 0;
        const DWORD nb = kB[t % 8], cnt = QltRnd(150);
        u8 *const self = QltNew(0xC10), *const map = QltNew(0x20), *const bk = QltNew(nb * 4 + 4), *const klass = QltNew(0x70), *vt[90];
        QltSet(map, 4, QltA(bk)), QltSet(map, 8, nb), QltSet(bk, nb * 4, 0xFFFFFFFF), QltSet(self, 0xC04, QltA(self + 0xC04));
        QltSet(klass, 0, t % 3);
        u8* const proxy = QltNew(16);
        g_qltProxyV = QltA(proxy);
        for (DWORD i = 0; i < 90; i++) vt[i] = QltNew(16), QltSet(vt[i], 0, i % 10 ? QltA(klass) : QltA(proxy)), QltSet(vt[i], 4, i);
        for (DWORD i = 0; i < cnt; i++) {
            u8 *const n = QltNew(0x18), *const o = QltNew(16), *const s = bk + i % nb * 4;
            QltSet(o, 0, QltRnd(20) ? QltA(vt[QltRnd(90)]) : 0), QltSet(o, 4, QltRnd(9));
            QltSet(n, 0, i), QltSet(n, 4, 5), QltSet(n, 0xC, QltRnd(20) ? QltA(o) : 0), QltSet(n, 0x10, QlD(s, 0)), QltSet(s, 0, QltA(n));
            if (QltRnd(12) == 0) {
                u8* const g = QltNew(16);
                QltSet(g, 0, QlD(self, 0xC04)), QltSet(g, 8, i), QltSet(g, 0xC, QltRnd(3) ? 5 : 6), QltSet(self, 0xC04, QltA(g));
            }
        }
        QlVec a = {0, 0, 0}, b = {0, 0, 0};
        QlWalk(self, NULL, map, klass, &a), QltWalkRef(self, NULL, map, klass, &b);
        QltSame(a, b);
        g_qylShadow = 1, QlWalk(self, NULL, map, klass, &a);
        assert(!g_qylBad);
        DWORD ids[26];  // look-ahead at every distance from the end: never past the last id, the map unchanged
        for (int i = 0; i < 26; i++) ids[i] = QltRnd(200);
        for (DWORD l = 1; l <= 13; l++) QlAhead(map, ids + 26 - 2 * l, l);
    }
    // the shadow mode must see a wrong answer
    QlVec v = {0, 0, 0};
    DWORD two[2] = {1, 2};
    v.b = (u8*)two, v.e = v.cap = (u8*)(two + 2);
    QlOut o = {&v, v.b, v.e, true, false};
    const DWORD wrong[2] = {1, 3};
    QlPut(o, wrong, 8, g_qylGrow8);
    assert(o.bad && o.at == v.b);
    g_qylOn = g_qylShadow = 0, g_qylLots = g_qylWalks = 0;
}
