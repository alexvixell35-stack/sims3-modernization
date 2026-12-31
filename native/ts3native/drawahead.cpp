// [DrawAhead]: what the next draws read is fetched while the current one is drawn. Included by ts3native.cpp after querylot.cpp.
//
// 0x6EE5E0 (thiscall renderer; .., entries, count, ctx, ..; ret 14h) draws one sorted list. An entry is {record*, key}, a record
// {object* +0, part index +4}. The draw 0x6F6250 and 0x68FD80 / 0x6C9440 below it go from the record to the object, its models, its
// model resource, the part, the part's two materials and their parameters (32 bytes each): every step waits for the one before
// [verified disassembly, Steam 1.67]. With Apex 5.0 these first reads hold 3.95 % of the main thread's samples.
//
// The loop head 0x6EE6C0 (first record and back jump 0x6EE909, nothing else lands there) goes through DaStub. One step per later
// record: step k + 8 fetches the record, k + 7 the object, .., k + 2 the material parameters, so each step reads only what an
// earlier one fetched. Nothing is written or kept, every step starts at the record again. Followed are only plain SceneModels
// (vtable 0xFF97F8 or 0x105F390, slot +18h = 0x6F6250) that the draw will not skip. Pointers are checked before they are read;
// a page that is gone ends in the handler, and after kDaFaults of them the feature is off.
// Enabled: 1 = on, 2 = count only (nothing fetched; the chain read two records early is compared with the one at the draw),
// 3 = on or off by chance per list, cycles per record of both.
static const DWORD DA_LOOP = TS3A(0x006EE6C0), DA_BACK = TS3A(0x006EE6C5), DA_JCC = TS3A(0x006EE901), DA_DRAW = TS3A(0x006F6250);
static const DWORD DA_IDX = TS3A(0x006F6893), DA_MAT = TS3A(0x006C9440);
static DWORD g_daVt[2] = {TS3A(0x00FF97F8), TS3A(0x0105F390)};
// mov eax,[ebp+0Ch]; mov ebx,[eax]; mov edx,[esp+20h]; sub [ebp+10h],1; add eax,8; cmp edx,[ebx+24h]; mov [ebp+0Ch],eax
static const u8 kDaLoop[22] = {0x8B, 0x45, 0x0C, 0x8B, 0x18, 0x8B, 0x54, 0x24, 0x20, 0x83, 0x6D,
                               0x10, 0x01, 0x83, 0xC0, 0x08, 0x3B, 0x53, 0x24, 0x89, 0x45, 0x0C};
static const u8 kDaJcc[14] = {0x83, 0x7D, 0x10, 0x00, 0x8B, 0x7C, 0x24, 0x18, 0x0F, 0x85, 0xB1, 0xFD, 0xFF, 0xFF};  // cmp [ebp+10h],0; jne 0x6EE6C0
static const u8 kDaIdx[13] = {0x8B, 0x4A, 0x40, 0x8B, 0x55, 0x08, 0x8B, 0x0C, 0x91, 0x83, 0x79, 0x74, 0x00};  // part = [res+40h][index]
static const u8 kDaMat[7] = {0x51, 0x8B, 0x41, 0x64, 0x3B, 0x41, 0x68};  // parameters from [material+64h] to [material+68h]

struct DaEntry { const u8* rec; DWORD key; };
struct DaChain { const u8 *obj, *part, *mat[2]; };
struct DaTime { unsigned __int64 cyc; DWORD records, lists, cut; };
enum { kDaFaults = 16, kDaLongest = 400000 };  // cycles: longer than this between two records = interrupted or a wait for the GPU
typedef void(__fastcall* DaFn)(const DaEntry* e, DWORD left, const u8* ctx);
static volatile LONG g_daFault;
static DWORD g_daTid, g_daTick;

#define DA_PF(p) _mm_prefetch((const char*)(p), _MM_HINT_T0)
static __forceinline DWORD DaD(const u8* p, DWORD off) { return *(const DWORD*)(p + off); }
static __forceinline const u8* DaP(const u8* p, DWORD off) { return *(const u8* const*)(p + off); }
static __forceinline bool DaOk(const void* p) { return (DWORD)(uintptr_t)p >= 0x10000 && !((DWORD)(uintptr_t)p & 3); }

// The object of an entry, if the draw will follow it: 0x6F6250 leaves at once for +40h & 1000h, +2B8h != 0 or no models.
static __forceinline const u8* DaObject(const DaEntry* e) {
    if (!DaOk(e->rec)) return NULL;
    const u8* const obj = DaP(e->rec, 0);
    if (!DaOk(obj)) return NULL;
    const DWORD vt = DaD(obj, 0);
    if (vt != g_daVt[0] && vt != g_daVt[1]) return NULL;
    if ((DaD(obj, 0x40) & 0x1000) || DaD(obj, 0x2B8) || DaD(obj, 0x1F8) == DaD(obj, 0x1FC)) return NULL;
    return obj;
}
// 0x6DB810: [object+218h] counts only with its two low bits clear
static __forceinline const u8* DaPartSlot(const DaEntry* e, const u8* obj) {
    const u8* const res = DaP(obj, 0x218);
    if (!DaOk(res)) return NULL;
    const u8* const parts = DaP(res, 0x40);
    const DWORD index = DaD(e->rec, 4);
    return DaOk(parts) && index < DaD(res, 0x44) ? parts + index * 4 : NULL;
}
static __forceinline const u8* DaPart(const DaEntry* e) {
    const u8* const obj = DaObject(e);
    const u8* const slot = obj ? DaPartSlot(e, obj) : NULL;
    const u8* const part = slot ? DaP(slot, 0) : NULL;
    return DaOk(part) ? part : NULL;
}
static __forceinline void DaParams(const u8* mat) {
    if (!DaOk(mat)) return;
    const u8 *const b = DaP(mat, 0x64), *const e = DaP(mat, 0x68);
    if (!DaOk(b) || b >= e) return;
    DA_PF(b);
    if (b + 0x40 < e) DA_PF(b + 0x40);
    if (b + 0x80 < e) DA_PF(b + 0x80);
}

// e = the entry drawn now, left = entries from this one to the end, this one included: e[j] is there while left > j
static __forceinline void DaSteps(const DaEntry* e, DWORD left, const u8* ctx) {
    const bool plain = !(ctx[4] & 8);  // with this flag the draw takes [object+220h] first (0x6F627A)
    if (left > 2 && plain) {
        if (const u8* const part = DaPart(e + 2)) DaParams(DaP(part, 0x2C)), DaParams(DaP(part, 0x30));
        if (left > 3) {
            if (const u8* const part = DaPart(e + 3)) {
                const u8 *const m1 = DaP(part, 0x2C), *const m2 = DaP(part, 0x30);
                if (DaOk(m1)) DA_PF(m1 + 0x30), DA_PF(m1 + 0x64);
                if (DaOk(m2)) DA_PF(m2 + 0x30), DA_PF(m2 + 0x64);
            }
            if (left > 4) {
                if (const u8* const part = DaPart(e + 4)) DA_PF(part + 0x20), DA_PF(part + 0x50), DA_PF(part + 0x74), DA_PF(part + 0xC0);
                if (left > 5) {
                    if (const u8* const obj = DaObject(e + 5)) {
                        const u8* const models = DaP(obj, 0x1F8);
                        if (DaOk(models)) DA_PF(DaP(models, 0) + 0x1D4);  // a hint only: not read through here
                        if (const u8* const slot = DaPartSlot(e + 5, obj)) DA_PF(slot);
                    }
                    if (left > 6)
                        if (const u8* const obj = DaObject(e + 6)) DA_PF(DaP(obj, 0x1F8)), DA_PF(DaP(obj, 0x218) + 0x40);
                }
            }
        }
    }
    if (left <= 7) return;
    if (DaOk(e[7].rec)) {
        const u8* const obj = DaP(e[7].rec, 0);
        DA_PF(obj), DA_PF(obj + 0x40), DA_PF(obj + 0x1C0), DA_PF(obj + 0x200), DA_PF(obj + 0x2B8);
    }
    if (left > 8) DA_PF(e[8].rec), DA_PF(e[8].rec + 0x20);
}

static void DaFaulted() {
    const LONG n = InterlockedIncrement(&g_daFault);
    if (n == 1 || n == kDaFaults) Log("draw ahead: %ld list entries could not be read ahead%s", n, n == 1 ? "" : ": switched off");
}
static void __fastcall DaFetch(const DaEntry* e, DWORD left, const u8* ctx) {
    if (g_daFault >= kDaFaults) return;
    __try { DaSteps(e, left, ctx); }
    __except (EXCEPTION_EXECUTE_HANDLER) { DaFaulted(); }
}

// Modes 2 and 3 keep numbers, for the first thread that draws only.
static const DaEntry* g_daLast;
static DWORD g_daLeft;
static bool DaMine() {
    const DWORD tid = GetCurrentThreadId();
    if (!g_daTid) g_daTid = tid;
    return g_daTid == tid;
}
// A list ends with left = 1 and none has 0 entries, so this can not take two lists for one.
static bool DaNewList(const DaEntry* e, DWORD left) {
    const bool same = e == g_daLast + 1 && left + 1 == g_daLeft;
    g_daLast = e, g_daLeft = left;
    return !same;
}
static bool DaMinute() {
    static LONG lines;
    const DWORD now = GetTickCount();
    if (now - g_daTick < 60000u) return false;
    g_daTick = now;
    return ++lines <= 400;
}

// ---- mode 3
static DaTime g_daT[2];
static DWORD g_daRnd = 0x2545F491, g_daSide;
static unsigned __int64 g_daT0;
static void DaTimeLine() {
    DaTime* const t = g_daT;
    if (!DaMinute()) return;
    Log("draw ahead: off %lu lists, %lu records, %lu cycles each (%lu left out); on %lu lists, %lu records, %lu cycles each (%lu left out)",
        t[0].lists, t[0].records, t[0].records ? (DWORD)(t[0].cyc / t[0].records) : 0, t[0].cut, t[1].lists, t[1].records,
        t[1].records ? (DWORD)(t[1].cyc / t[1].records) : 0, t[1].cut);
    memset(g_daT, 0, sizeof(g_daT));
}
// From one loop head to the next, our own work included; the last record of a list has no next one and is missing on both sides.
static void __fastcall DaTurns(const DaEntry* e, DWORD left, const u8* ctx) {
    if (!DaMine()) return;
    const unsigned __int64 now = __rdtsc();
    if (DaNewList(e, left)) {
        g_daRnd ^= g_daRnd << 13, g_daRnd ^= g_daRnd >> 17, g_daRnd ^= g_daRnd << 5;  // by chance: a frame's lists come in a fixed order
        g_daSide = g_daRnd >> 16 & 1;
        g_daT[g_daSide].lists++;
        if (!(g_daRnd & 0xFF00)) DaTimeLine();
        g_daT0 = __rdtsc();
    } else {
        DaTime& t = g_daT[g_daSide];
        if (now - g_daT0 < kDaLongest) t.cyc += now - g_daT0, t.records++;
        else t.cut++;
        g_daT0 = now;
    }
    if (g_daSide) DaFetch(e, left, ctx);
}

// ---- mode 2
struct DaCount {
    DWORD lists, length[5], records, flag8, other, skipped, noPart, followed, sameObj, samePart, sameMat, sameMat2, mat1, mat2, params, compared, changed;
};
static DaCount g_daC;
static DaChain g_daPrev, g_daSoon[2];  // the chain of the last record; of the next two, as read two records early
static int DaChainOf(const DaEntry* e, DaChain& c) {  // 0 followed, 1 no plain SceneModel, 2 the draw skips it, 3 no part
    memset(&c, 0, sizeof(c));
    const u8* const any = DaOk(e->rec) ? DaP(e->rec, 0) : NULL;
    if (!DaOk(any) || (DaD(any, 0) != g_daVt[0] && DaD(any, 0) != g_daVt[1])) return 1;
    if (!DaObject(e)) return 2;
    const u8* const part = DaPart(e);
    if (!part) return 3;
    c.obj = any, c.part = part, c.mat[0] = DaP(part, 0x2C), c.mat[1] = DaP(part, 0x30);
    return 0;
}
static DWORD DaLines(const u8* mat) { return DaOk(mat) && DaP(mat, 0x64) < DaP(mat, 0x68) ? (DWORD)(DaP(mat, 0x68) - DaP(mat, 0x64)) / 32 : 0; }
static void DaCountOne(const DaEntry* e, DWORD left, const u8* ctx) {
    DaCount& c = g_daC;
    if (DaNewList(e, left)) {
        c.lists++, c.length[left < 3 ? 0 : left < 9 ? 1 : left < 33 ? 2 : left < 129 ? 3 : 4]++;
        memset(&g_daPrev, 0, sizeof(g_daPrev)), memset(g_daSoon, 0, sizeof(g_daSoon));
    }
    c.records++;
    if (ctx[4] & 8) { c.flag8++; return; }
    DaChain now;
    const int kind = DaChainOf(e, now);
    if (kind == 1) c.other++;
    else if (kind == 2) c.skipped++;
    else if (kind == 3) c.noPart++;
    else {
        c.followed++;
        c.sameObj += now.obj == g_daPrev.obj, c.samePart += now.part == g_daPrev.part;
        c.sameMat += now.mat[0] && now.mat[0] == g_daPrev.mat[0], c.sameMat2 += now.mat[1] && now.mat[1] == g_daPrev.mat[1];
        c.mat1 += now.mat[0] != NULL, c.mat2 += now.mat[1] != NULL;
        c.params += DaLines(now.mat[0]) + DaLines(now.mat[1]);
    }
    if (g_daSoon[0].obj) c.compared++, c.changed += memcmp(&g_daSoon[0], &now, sizeof(now)) != 0;
    g_daPrev = now, g_daSoon[0] = g_daSoon[1];
    if (left > 2) DaChainOf(e + 2, g_daSoon[1]);
    else memset(&g_daSoon[1], 0, sizeof(g_daSoon[1]));
}
static void __fastcall DaCounts(const DaEntry* e, DWORD left, const u8* ctx) {
    if (!DaMine() || g_daFault >= kDaFaults) return;
    __try { DaCountOne(e, left, ctx); }
    __except (EXCEPTION_EXECUTE_HANDLER) {
        DaFaulted();
        memset(&g_daPrev, 0, sizeof(g_daPrev)), memset(g_daSoon, 0, sizeof(g_daSoon));
    }
    if ((g_daC.records & 0xFFF) || !DaMinute()) return;
    const DaCount& c = g_daC;
    Log("draw ahead (count): %lu lists (1-2 / 3-8 / 9-32 / 33-128 / more records: %lu %lu %lu %lu %lu), %lu records: %lu followed, %lu other class, "
        "%lu skipped by the draw, %lu without part, %lu in flag 8 lists; unreadable %ld",
        c.lists, c.length[0], c.length[1], c.length[2], c.length[3], c.length[4], c.records, c.followed, c.other, c.skipped, c.noPart, c.flag8, g_daFault);
    Log("draw ahead (count): same as the record before: object %lu, part %lu, material 1 %lu of %lu, material 2 %lu of %lu; %lu parameters; "
        "read two early %lu, different at the draw %lu", c.sameObj, c.samePart, c.sameMat, c.mat1, c.sameMat2, c.mat2, c.params, c.compared, c.changed);
    memset(&g_daC, 0, sizeof(g_daC));
}

// At 0x6EE6C0: ebp+0Ch = entry, +10h = entries left (this one included), +14h = ctx. eax, ebx, ecx, edx, flags and xmm are written
// before they are read there; esi, edi kept.
static DaFn g_daFn = DaFetch;
static __declspec(naked) void DaStub() {
    __asm {
        mov ecx, dword ptr [ebp + 0x0C]
        mov edx, dword ptr [ebp + 0x10]
        push dword ptr [ebp + 0x14]
        call dword ptr [g_daFn]
        mov eax, dword ptr [ebp + 0x0C]
        mov ebx, dword ptr [eax]
        jmp dword ptr [DA_BACK]
    }
}

static bool ApplyDrawAhead(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"DrawAhead", L"Enabled", 0, ini);
    if (mode < 1 || mode > 3) return false;
    if (!Matches((const void*)(uintptr_t)DA_LOOP, kDaLoop, sizeof(kDaLoop)) || !Matches((const void*)(uintptr_t)DA_JCC, kDaJcc, sizeof(kDaJcc)) ||
        !Matches((const void*)(uintptr_t)DA_IDX, kDaIdx, sizeof(kDaIdx)) || !Matches((const void*)(uintptr_t)DA_MAT, kDaMat, sizeof(kDaMat))) {
        Log("SKIP draw ahead: bytes at 0x%08lX, 0x%08lX, 0x%08lX or 0x%08lX differ", DA_LOOP, DA_JCC, DA_IDX, DA_MAT);
        return false;
    }
    for (int i = 0; i < 2; i++) {
        const u8* const slot = (const u8*)(uintptr_t)(g_daVt[i] + 0x18);
        if (!Readable(slot, 4) || DaD(slot, 0) != DA_DRAW) { Log("SKIP draw ahead: the class table 0x%08lX draws with another function", g_daVt[i]); return false; }
    }
    g_daFn = mode == 1 ? DaFetch : mode == 2 ? DaCounts : DaTurns;
    g_daTick = GetTickCount();
    u8 jmp[5] = {0xE9};
    const DWORD rel = (DWORD)(uintptr_t)DaStub - DA_BACK;
    memcpy(jmp + 1, &rel, 4);
    if (!Write((void*)(uintptr_t)DA_LOOP, jmp, sizeof(jmp))) { Log("FAIL draw ahead: 0x%08lX could not be written", DA_LOOP); return false; }
    Log("OK   draw ahead: draw loop 0x%08lX%s", DA_LOOP, mode == 1 ? "" : mode == 2 ? " (count only)" : " (on and off by chance, timed)");
    return true;
}
