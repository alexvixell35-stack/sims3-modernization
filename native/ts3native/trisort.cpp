// [TriSort]: the triangle sort of the Sim model builder, 4 vertices at a time, and its last results kept. Included by ts3native.cpp
// after apex.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67]:
//   - 0x5D1960 ("CAS/ModelBuilder/TriangleSortDataList"), cdecl(WORD* idx, const u8* verts, DWORD idxCount, DWORD vertCount,
//     WORD stride, u8 posOffset), one caller: 0x5D38F3. It makes one list node a triangle, counts for each triangle the vertices of
//     the whole part that lie in front of its plane (node+0x10), sorts the list by that count (0x5CC2D0) and writes the indices
//     back in the new order: triangles x vertices. docs/247 §11.5: frames of 181-208 ms on the main thread.
//   - Inner loop 0x5D1B5E..0x5D1C73, once per triangle when vertCount > 0. In: edi = node, xmm6 = plane normal, [esp+0x80] = first
//     corner (esp 16-aligned), xmm4 = 1.0, xmm5 = 0.5 (kept for the next triangle). Out: node+0x10 only. After it, 0x5D1C74 loads
//     edi and ecx again; eax, ebx, edx, xmm0-3, xmm6, xmm7 are written before they are read by the next triangle and by the sort.
//   - A position is 4 shorts x y z w, used as (x/w, y/w, z/w). The game divides them again for every triangle, and its packed read
//     of 4 values stored one by one waits for the store buffer each time (0x5D1BBC, hottest spot).
//   - The vertex number is cut to 16 bits (0x5D1B76), so more than 65536 vertices are left to the game.
//
// Same answers: the kernel does the game's operations in the game's order (z*z + y*y) + x*x, rsqrtps with two correction steps,
// (z + y) + x, "greater than" that is false for NaN; only the lanes hold 4 vertices instead of x y z of one. The list, the sort and
// the writing back stay the game's.
// Memo: the output depends on the triangles' indices, the positions and the counts only. The last inputs are kept whole and compared
// whole (no hash decides); on a match the kept output is written and the game's function is not called.
// Enabled: 1 = on; 2 = shadow (the game's loop answers, every count and every memo answer is compared); 3 = the game's loop and the
// kernel in turns, memo not used, cycles of both in the log. Memo=0: kernel only.

#include <emmintrin.h>

static const DWORD TS_FN = TS3A(0x005D1960), TS_CALL = TS3A(0x005D38F3), TS_LOOP = TS3A(0x005D1B5E), TS_NEXT = TS3A(0x005D1C74),
                   TS_EPS = TS3A(0x00FE3474), TS_ONE = TS3A(0x0107A538), TS_HALF = TS3A(0x00F9A5AC);
static const u8 kTsFn[12] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x81, 0xEC, 0xA4, 0x00, 0x00, 0x00};
static const u8 kTsLoop[4] = {0xF3, 0x0F, 0x10, 0x05};                    // movss xmm0,[0xFE3474]; the address is checked apart
static const u8 kTsNext[6] = {0x8B, 0x3F, 0x8D, 0x4C, 0x24, 0x14};       // mov edi,[edi]; lea ecx,[esp+14h]

typedef void(__cdecl* TsFn)(WORD* idx, const u8* verts, DWORD idxCount, DWORD vertCount, DWORD stride, DWORD posOffset);
static TsFn g_tsOrig = (TsFn)(uintptr_t)TS_FN;
static void* g_tsLoopTramp;
static void* g_tsNextTramp;
static DWORD g_tsNextAddr = TS_NEXT;

enum { kTsMaxVerts = 65536, kTsMemos = 6, kTsMemoBytes = 512 * 1024, kTsMemoPairs = 200000 };
static float* g_tsX;  // x[cap], y[cap], z[cap], 16-aligned
static DWORD g_tsCap, g_tsQuads;
static float g_tsEps, g_tsOne, g_tsHalf;
static volatile LONG g_tsTid;  // thread whose call uses the kernel now, 0 = none; other threads run the game's loop
static DWORD g_tsMine;         // shadow: the kernel's count for the triangle in the game's loop
static int g_tsMode, g_tsMemoOn;

struct TsMemo { u8* mem; DWORD tris, verts, used; };  // mem: indices in, indices out (6 bytes a triangle each), positions (8 a vertex)
static TsMemo g_tsMemo[kTsMemos];
static DWORD g_tsClock;

static LONG g_tsCalls, g_tsKernel, g_tsMemoHits, g_tsMemoStored, g_tsGame, g_tsWrong, g_tsMemoWrong, g_tsWrongLogged;
static unsigned __int64 g_tsPairs, g_tsPairsSaved, g_tsCyc[2], g_tsCycPairs[2];  // [0] game, [1] ours
static DWORD g_tsTick;

static inline const short* TsPos(const u8* verts, DWORD i, DWORD stride, DWORD off) { return (const short*)(verts + i * stride + off); }

static bool TsDecode(const u8* verts, DWORD n, DWORD stride, DWORD off) {
    if (n + 4 > g_tsCap) {
        const DWORD cap = (n + 4 + 4095) & ~4095u;
        float* const p = (float*)VirtualAlloc(NULL, cap * 12, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
        if (!p) return false;
        if (g_tsX) VirtualFree(g_tsX, 0, MEM_RELEASE);
        g_tsX = p, g_tsCap = cap;
    }
    float *const x = g_tsX, *const y = x + g_tsCap, *const z = y + g_tsCap;
    const DWORD end = (n + 3) & ~3u;
    for (DWORD i = 0; i < end; i += 4) {
        __m128i r[4];
        for (DWORD k = 0; k < 4; k++)  // past the end: 0/0 = NaN, never counted
            r[k] = i + k < n ? _mm_loadl_epi64((const __m128i*)TsPos(verts, i + k, stride, off)) : _mm_setzero_si128();
        const __m128i a = _mm_unpacklo_epi16(r[0], r[1]), b = _mm_unpacklo_epi16(r[2], r[3]);  // x0x1 y0y1 z0z1 w0w1
        const __m128i xy = _mm_unpacklo_epi32(a, b), zw = _mm_unpackhi_epi32(a, b);            // x0..3 y0..3 | z0..3 w0..3
        const __m128 w = _mm_cvtepi32_ps(_mm_srai_epi32(_mm_unpackhi_epi16(zw, zw), 16));
        _mm_store_ps(x + i, _mm_div_ps(_mm_cvtepi32_ps(_mm_srai_epi32(_mm_unpacklo_epi16(xy, xy), 16)), w));
        _mm_store_ps(y + i, _mm_div_ps(_mm_cvtepi32_ps(_mm_srai_epi32(_mm_unpackhi_epi16(xy, xy), 16)), w));
        _mm_store_ps(z + i, _mm_div_ps(_mm_cvtepi32_ps(_mm_srai_epi32(_mm_unpacklo_epi16(zw, zw), 16)), w));
    }
    g_tsQuads = end;
    return true;
}

// Vertices in front of the plane through v0 with this normal.
static DWORD __cdecl TsCount(const float* normal, const float* v0) {
    const float *const x = g_tsX, *const y = x + g_tsCap, *const z = y + g_tsCap;
    const __m128 one = _mm_set1_ps(g_tsOne), half = _mm_set1_ps(g_tsHalf), eps = _mm_set1_ps(g_tsEps);
    const __m128 nx = _mm_set1_ps(normal[0]), ny = _mm_set1_ps(normal[1]), nz = _mm_set1_ps(normal[2]);
    const __m128 ox = _mm_set1_ps(v0[0]), oy = _mm_set1_ps(v0[1]), oz = _mm_set1_ps(v0[2]);
    __m128i sum = _mm_setzero_si128();
    for (DWORD i = 0; i < g_tsQuads; i += 4) {
        const __m128 dx = _mm_sub_ps(_mm_load_ps(x + i), ox), dy = _mm_sub_ps(_mm_load_ps(y + i), oy), dz = _mm_sub_ps(_mm_load_ps(z + i), oz);
        const __m128 l = _mm_add_ps(_mm_add_ps(_mm_mul_ps(dz, dz), _mm_mul_ps(dy, dy)), _mm_mul_ps(dx, dx));
        const __m128 r = _mm_rsqrt_ps(l);
        const __m128 s = _mm_add_ps(_mm_mul_ps(_mm_sub_ps(one, _mm_mul_ps(_mm_mul_ps(r, r), l)), _mm_mul_ps(half, r)), r);
        const __m128 t = _mm_add_ps(_mm_mul_ps(_mm_sub_ps(one, _mm_mul_ps(_mm_mul_ps(s, s), l)), _mm_mul_ps(half, s)), s);
        const __m128 px = _mm_mul_ps(_mm_mul_ps(t, dx), nx), py = _mm_mul_ps(_mm_mul_ps(t, dy), ny), pz = _mm_mul_ps(_mm_mul_ps(t, dz), nz);
        sum = _mm_sub_epi32(sum, _mm_castps_si128(_mm_cmplt_ps(eps, _mm_add_ps(_mm_add_ps(pz, py), px))));
    }
    sum = _mm_add_epi32(sum, _mm_shuffle_epi32(sum, 0x4E));
    return (DWORD)_mm_cvtsi128_si32(_mm_add_epi32(sum, _mm_shuffle_epi32(sum, 0xB1)));
}

static void __cdecl TsCompare(DWORD game) {
    if (g_tsMine == game) return;
    ++g_tsWrong;
    if (++g_tsWrongLogged <= 10) Log("trisort MISMATCH: %lu vertices in front, game %lu", g_tsMine, game);
}

// In place of the inner loop: node+0x10 = count, on to the next triangle.
static __declspec(naked) void TsLoopStub() {
    __asm {
        mov eax, fs:[0x24]
        cmp eax, g_tsTid
        jne game
        sub esp, 0x40
        movaps [esp + 0x10], xmm4
        movaps [esp + 0x20], xmm5
        movaps [esp + 0x30], xmm6
        lea eax, [esp + 0x40 + 0x80]
        mov [esp + 4], eax
        lea eax, [esp + 0x30]
        mov [esp], eax
        call TsCount
        movaps xmm4, [esp + 0x10]
        movaps xmm5, [esp + 0x20]
        movaps xmm6, [esp + 0x30]
        add esp, 0x40
        cmp dword ptr [g_tsMode], 2
        je shadow
        add [edi + 0x10], eax
        jmp dword ptr [g_tsNextAddr]
    shadow:
        mov g_tsMine, eax
    game:
        jmp dword ptr [g_tsLoopTramp]
    }
}

// Shadow only, at 0x5D1C74: the game's loop has counted.
static __declspec(naked) void TsNextStub() {
    __asm {
        mov eax, fs:[0x24]
        cmp eax, g_tsTid
        jne game
        sub esp, 0x30
        movaps [esp + 0x10], xmm4
        movaps [esp + 0x20], xmm5
        mov eax, [edi + 0x10]
        mov [esp], eax
        call TsCompare
        movaps xmm4, [esp + 0x10]
        movaps xmm5, [esp + 0x20]
        add esp, 0x30
    game:
        jmp dword ptr [g_tsNextTramp]
    }
}

static TsMemo* TsMemoFind(const WORD* idx, const u8* verts, DWORD tris, DWORD n, DWORD stride, DWORD off) {
    for (int m = 0; m < kTsMemos; m++) {
        TsMemo& e = g_tsMemo[m];
        if (!e.mem || e.tris != tris || e.verts != n || memcmp(e.mem, idx, tris * 6) != 0) continue;
        const u8* p = e.mem + tris * 12;
        DWORD i = 0;
        for (; i < n; i++, p += 8) {
            const DWORD* const v = (const DWORD*)TsPos(verts, i, stride, off);
            if (v[0] != ((const DWORD*)p)[0] || v[1] != ((const DWORD*)p)[1]) break;
        }
        if (i < n) continue;
        e.used = ++g_tsClock;
        return &e;
    }
    return NULL;
}

// The input goes in before the sort; the entry counts only once the output is there (tris set last).
static TsMemo* TsMemoTake(const WORD* idx, const u8* verts, DWORD tris, DWORD n, DWORD stride, DWORD off) {
    if (n > kTsMemoBytes / 8 || tris > kTsMemoBytes / 12 || tris * 12 + n * 8 > kTsMemoBytes) return NULL;
    TsMemo* e = &g_tsMemo[0];
    for (int m = 1; m < kTsMemos; m++)
        if (g_tsMemo[m].used < e->used) e = &g_tsMemo[m];
    if (e->mem) VirtualFree(e->mem, 0, MEM_RELEASE);
    e->tris = 0;
    e->mem = (u8*)VirtualAlloc(NULL, tris * 12 + n * 8, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    if (!e->mem) return NULL;
    memcpy(e->mem, idx, tris * 6);
    u8* p = e->mem + tris * 12;
    for (DWORD i = 0; i < n; i++, p += 8) memcpy(p, TsPos(verts, i, stride, off), 8);
    e->verts = n;
    e->used = ++g_tsClock;
    return e;
}

static void TsLine() {
    const DWORD now = GetTickCount();
    if (now - g_tsTick < 60000u) return;
    g_tsTick = now;
    Log("trisort: mode %d: %ld sorts (kernel %ld, memo %ld, game %ld), %lu M triangle-vertex pairs, %lu M not computed again, "
        "memos stored %ld, wrong counts %ld, wrong memos %ld",
        g_tsMode, g_tsCalls, g_tsKernel, g_tsMemoHits, g_tsGame, (DWORD)(g_tsPairs / 1000000), (DWORD)(g_tsPairsSaved / 1000000),
        g_tsMemoStored, g_tsWrong, g_tsMemoWrong);
    if (g_tsCycPairs[0] && g_tsCycPairs[1])
        Log("trisort: cycles per 100 pairs, whole function: game %lu, kernel %lu", (DWORD)(g_tsCyc[0] * 100 / g_tsCycPairs[0]),
            (DWORD)(g_tsCyc[1] * 100 / g_tsCycPairs[1]));
}

static void __cdecl TsHook(WORD* idx, const u8* verts, DWORD idxCount, DWORD vertCount, DWORD strideArg, DWORD offArg) {
    const DWORD tris = idxCount / 3, stride = strideArg & 0xFFFF, off = offArg & 0xFF;  // the game reads 16 and 8 bits of the two
    const LONG tid = (LONG)__readfsdword(0x24);
    if (!tris || !vertCount || vertCount > kTsMaxVerts || InterlockedCompareExchange(&g_tsTid, -1, 0) != 0) {
        g_tsOrig(idx, verts, idxCount, vertCount, strideArg, offArg);
        return;
    }
    // -1: ours alone from here on, the stubs still leave every thread to the game
    const unsigned __int64 pairs = (unsigned __int64)tris * vertCount;
    ++g_tsCalls;
    g_tsPairs += pairs;
    TsMemo *hit = NULL, *put = NULL;
    if (g_tsMemoOn && pairs >= kTsMemoPairs) {
        hit = TsMemoFind(idx, verts, tris, vertCount, stride, off);
        if (hit) ++g_tsMemoHits, g_tsPairsSaved += pairs;
        else put = TsMemoTake(idx, verts, tris, vertCount, stride, off);
    }
    if (hit && g_tsMode == 1) {
        memcpy(idx, hit->mem + tris * 6, tris * 6);
    } else {
        const int mine = g_tsMode != 3 || (g_tsCalls & 1);
        const unsigned __int64 t = __rdtsc();
        if (mine && TsDecode(verts, vertCount, stride, off)) {
            ++g_tsKernel;
            InterlockedExchange(&g_tsTid, tid);
        } else {
            ++g_tsGame;
        }
        g_tsOrig(idx, verts, idxCount, vertCount, strideArg, offArg);
        g_tsCyc[mine] += __rdtsc() - t;
        g_tsCycPairs[mine] += pairs;
        InterlockedExchange(&g_tsTid, -1);
        if (hit && memcmp(idx, hit->mem + tris * 6, tris * 6) != 0) {
            ++g_tsMemoWrong;
            Log("trisort MISMATCH: kept order of %lu triangles, %lu vertices differs from the game's", tris, vertCount);
        }
        if (put) {
            memcpy(put->mem + tris * 6, idx, tris * 6);
            put->tris = tris;
            ++g_tsMemoStored;
        }
    }
    TsLine();
    InterlockedExchange(&g_tsTid, 0);
}

static bool ApplyTriSort(const wchar_t* ini) {
    g_tsMode = Clamp(GetPrivateProfileIntW(L"TriSort", L"Enabled", 0, ini), 0, 3);
    if (!g_tsMode) return false;
    const LONG rel = (LONG)(TS_FN - (TS_CALL + 5));
    u8 call[5] = {0xE8}, loop[8];
    memcpy(call + 1, &rel, 4);
    memcpy(loop, kTsLoop, 4);
    memcpy(loop + 4, &TS_EPS, 4);
    // Apex Radiance (FastCasSort) puts its own sort at the entry: then these bytes differ
    if (!Matches((const u8*)(uintptr_t)TS_FN, kTsFn, sizeof(kTsFn)) || !Matches((const u8*)(uintptr_t)TS_CALL, call, sizeof(call)) ||
        !Matches((const u8*)(uintptr_t)TS_LOOP, loop, sizeof(loop)) || !Matches((const u8*)(uintptr_t)TS_NEXT, kTsNext, sizeof(kTsNext))) {
        Log("SKIP trisort: bytes at 0x%08lX, 0x%08lX, 0x%08lX or 0x%08lX differ: not installed", TS_FN, TS_CALL, TS_LOOP, TS_NEXT);
        return false;
    }
    g_tsEps = *(const float*)(uintptr_t)TS_EPS;
    g_tsOne = *(const float*)(uintptr_t)TS_ONE;
    g_tsHalf = *(const float*)(uintptr_t)TS_HALF;
    g_tsMemoOn = g_tsMode != 3 && GetPrivateProfileIntW(L"TriSort", L"Memo", 1, ini) != 0;
    g_tsTick = GetTickCount();
    // the stubs do nothing until the call site arms them
    if (g_tsMode == 2 && !InstallDetour("triangle sort, next triangle (trisort shadow)", TS_NEXT, kTsNext, sizeof(kTsNext), (void*)TsNextStub, &g_tsNextTramp))
        return false;
    if (!InstallDetour("triangle sort, vertex loop (trisort)", TS_LOOP, loop, sizeof(loop), (void*)TsLoopStub, &g_tsLoopTramp)) return false;
    const LONG to = (LONG)((uintptr_t)(void*)TsHook - (TS_CALL + 5));
    if (!Write((u8*)(uintptr_t)TS_CALL + 1, &to, 4)) return false;
    Log("OK   trisort: Sim part triangle sort 0x%08lX, mode %d%s", TS_FN, g_tsMode, g_tsMemoOn ? ", memo" : "");
    return true;
}
