// [RouteFast]: two small functions of the route search without their store-forwarding stalls. Included by ts3native.cpp
// before clouded.cpp (after savewrite.cpp PatchCalls).
//
// The CPU cannot hand a load the data of several smaller stores that are still on their way to the cache: the load waits
// until they are written. Both functions below build a value from small stores and read it back wider [verified disassembly].
//
// RayTri: RayTriangle_Int16 0x67E2B0 (thiscall, ecx unused; vertices, triangle, origin, direction, out; ret 14h; al). The
//   innermost test of every terrain height ray (0xC2A570 -> 0x67EDE0 -> 0x67EA80 -> 0x67E740, its only caller, 0x67E8A8).
//   It builds three vectors from four 4-byte stores each. RfRay does the same packed operations in the same order and with
//   the same early exits, but puts the vectors together in registers. Pure: reads its arguments, writes out only on a hit,
//   so any thread may run it (route worker and sim thread do). Same bits, also in the unused fourth lane.
//   1 = on (the call goes straight to RfRay), 2 = shadow: the game answers, ours is compared, 3 = in turns of 256 calls,
//   one call in 16 timed.
// CellCopy: the position record of the in-room search. 0x61B7C0 (thiscall dst, src; ret 4; eax = dst) copies +4..+23h bit
//   field by bit field with a byte store in front of a 4-byte read of the same place, twice; the sum of its steps is a plain
//   copy of 8 DWORDs. The child step 0x66A040 stores its byte at +1Ch and reads 4 bytes back to clear the other three; ecx /
//   the constant already has them clear, so one 4-byte store does both.
//   1 = same-length patches in place, 2 = shadow: 0x61B7C0 runs as it is and "all 32 bytes equal the source" is checked.
// Not the same in one case that cannot come up: a signalling NaN in +10h / +14h stays one (the game's fld / fstp quiets it).

static const DWORD RF_RAY = TS3A(0x0067E2B0), RF_RAYSITE = TS3A(0x0067E8A8), RF_COPY = TS3A(0x0061B7C0);
static const DWORD RF_STEP1 = TS3A(0x0066A100), RF_STEP2 = TS3A(0x0066A13F), RF_STEP3 = TS3A(0x0066A210);
static const u8 kRfRayOld[16] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x83, 0xEC, 0x74, 0x8B, 0x55, 0x0C, 0x0F, 0xB7, 0x02, 0x0F};

static const u8 kRfCopyOld[57] = {
    0x8B, 0xC1, 0x8B, 0x4C, 0x24, 0x04, 0x8B, 0x51, 0x04, 0x89, 0x50, 0x04, 0x8B, 0x51, 0x08, 0x89, 0x50, 0x08, 0x8B, 0x51,
    0x0C, 0x89, 0x50, 0x0C, 0xD9, 0x41, 0x10, 0x8B, 0x50, 0x18, 0xD9, 0x58, 0x10, 0xD9, 0x41, 0x14, 0x56, 0xD9, 0x58, 0x14,
    0x33, 0x51, 0x18, 0x81, 0xE2, 0xFF, 0x0F, 0x00, 0x00, 0x31, 0x50, 0x18, 0x8B, 0x51, 0x18, 0x8B, 0x70};
static const u8 kRfCopyNew[57] = {
    0x8B, 0xC1, 0x8B, 0x4C, 0x24, 0x04,              // mov eax,ecx; mov ecx,[esp+4]
    0x8B, 0x51, 0x04, 0x89, 0x50, 0x04, 0x8B, 0x51, 0x08, 0x89, 0x50, 0x08, 0x8B, 0x51, 0x0C, 0x89, 0x50, 0x0C,
    0x8B, 0x51, 0x10, 0x89, 0x50, 0x10, 0x8B, 0x51, 0x14, 0x89, 0x50, 0x14, 0x8B, 0x51, 0x18, 0x89, 0x50, 0x18,
    0x8B, 0x51, 0x1C, 0x89, 0x50, 0x1C, 0x8B, 0x51, 0x20, 0x89, 0x50, 0x20,  // mov edx,[ecx+n]; mov [eax+n],edx
    0xC2, 0x04, 0x00};                               // ret 4
static const u8 kRfStep1Old[11] = {0xC6, 0x40, 0x1C, 0x00, 0x81, 0x60, 0x1C, 0xFF, 0x00, 0x00, 0x00};  // mov byte [eax+1Ch],0; and dword [eax+1Ch],0FFh
static const u8 kRfStep1New[11] = {0xC7, 0x40, 0x1C, 0x00, 0x00, 0x00, 0x00, 0x0F, 0x1F, 0x40, 0x00};  // mov dword [eax+1Ch],0; nop
static const u8 kRfStep2Old[18] = {0x88, 0x4F, 0x1C, 0x25, 0x00, 0x03, 0x00, 0x00, 0x31, 0x47, 0x20,   // mov [edi+1Ch],cl; and eax,300h; xor [edi+20h],eax
                                   0x81, 0x67, 0x1C, 0xFF, 0x00, 0x00, 0x00};                          // and dword [edi+1Ch],0FFh
static const u8 kRfStep2New[18] = {0x89, 0x4F, 0x1C, 0x25, 0x00, 0x03, 0x00, 0x00, 0x31, 0x47, 0x20,   // mov [edi+1Ch],ecx (ecx = the byte)
                                   0x0F, 0x1F, 0x80, 0x00, 0x00, 0x00, 0x00};
static const u8 kRfStep3Old[10] = {0x88, 0x48, 0x1C, 0x81, 0x60, 0x1C, 0xFF, 0x00, 0x00, 0x00};        // mov [eax+1Ch],cl; and dword [eax+1Ch],0FFh
static const u8 kRfStep3New[10] = {0x89, 0x48, 0x1C, 0x0F, 0x1F, 0x80, 0x00, 0x00, 0x00, 0x00};

typedef bool(__fastcall* RfRayFn)(void* shape, void* edx, const u8* verts, const WORD* tri, const float* org, const float* dir, float* out);
typedef void*(__fastcall* RfCopyFn)(void* dst, void* edx, const void* src);
static RfRayFn g_rfRayGame;
static RfCopyFn g_rfCopyOrig;
static volatile LONG g_rfCalls, g_rfWrong, g_rfLogged, g_rfTick, g_rfCyc[2], g_rfN[2], g_rfCopies, g_rfCopyWrong;

// A vertex is three int16 (exactly 6 bytes are read): x, y, z, x as int32.
static inline __m128i RfVertex(const u8* verts, DWORD i) {
    const u8* const p = verts + i * 6;
    __m128i v = _mm_cvtsi32_si128(*(const int*)p);
    v = _mm_insert_epi16(v, *(const WORD*)(p + 4), 2);
    v = _mm_shufflelo_epi16(v, 0x24);
    return _mm_srai_epi32(_mm_unpacklo_epi16(v, v), 16);
}

static inline __m128 RfSum(__m128 t) {  // lane 0 = (t2 + t1) + t0, the game's order
    return _mm_add_ss(_mm_add_ss(_mm_shuffle_ps(t, t, 0x02), _mm_shuffle_ps(t, t, 0x01)), t);
}

static bool __fastcall RfRay(void*, void*, const u8* verts, const WORD* tri, const float* org, const float* dir, float* out) {
    const __m128i i0 = RfVertex(verts, tri[0]);
    const __m128 e1 = _mm_cvtepi32_ps(_mm_sub_epi32(RfVertex(verts, tri[1]), i0));
    const __m128 e2 = _mm_cvtepi32_ps(_mm_sub_epi32(RfVertex(verts, tri[2]), i0));
    const __m128 d = _mm_load_ps(dir);
    const __m128 e2a = _mm_shuffle_ps(e2, e2, 0x12), e2b = _mm_shuffle_ps(e2, e2, 0x09);
    const __m128 p = _mm_sub_ps(_mm_mul_ps(_mm_shuffle_ps(d, d, 0x09), e2a), _mm_mul_ps(_mm_shuffle_ps(d, d, 0x12), e2b));
    const __m128 det = RfSum(_mm_mul_ps(p, e1));
    if (_mm_comile_ss(_mm_max_ss(_mm_mul_ss(_mm_set_ss(-1.0f), det), det), _mm_set_ss(1.1920928955078125e-07f))) return false;
    const __m128 inv = _mm_div_ss(_mm_set_ss(1.0f), det);
    const __m128 t = _mm_sub_ps(_mm_load_ps(org), _mm_cvtepi32_ps(i0));
    const __m128 lo = _mm_set_ss(-9.999999747378752e-06f), hi = _mm_set_ss(1.0000100135803223f);
    const __m128 u = _mm_mul_ss(RfSum(_mm_mul_ps(t, p)), inv);
    if (_mm_comigt_ss(lo, u) || _mm_comigt_ss(u, hi)) return false;
    const __m128 e1a = _mm_shuffle_ps(e1, e1, 0x12), e1b = _mm_shuffle_ps(e1, e1, 0x09);
    const __m128 q = _mm_sub_ps(_mm_mul_ps(_mm_shuffle_ps(t, t, 0x09), e1a), _mm_mul_ps(_mm_shuffle_ps(t, t, 0x12), e1b));
    const __m128 v = _mm_mul_ss(RfSum(_mm_mul_ps(d, q)), inv);
    if (_mm_comigt_ss(lo, v) || _mm_comigt_ss(_mm_add_ss(v, u), hi)) return false;
    const __m128 w = _mm_mul_ss(RfSum(_mm_mul_ps(q, e2)), inv);
    if (_mm_comigt_ss(_mm_setzero_ps(), w)) return false;
    _mm_store_ss(out, w);
    _mm_store_ps(out + 4, _mm_sub_ps(_mm_mul_ps(e1b, e2a), _mm_mul_ps(e1a, e2b)));
    return true;
}

static void RfLine(const char* what) {
    const LONG now = (LONG)GetTickCount(), was = g_rfTick;
    if (now - was < 60000 || InterlockedCompareExchange(&g_rfTick, now, was) != was) return;
    const LONG c0 = InterlockedExchange(&g_rfCyc[0], 0), n0 = InterlockedExchange(&g_rfN[0], 0);
    const LONG c1 = InterlockedExchange(&g_rfCyc[1], 0), n1 = InterlockedExchange(&g_rfN[1], 0);
    Log("route fast: ray triangle %s: %lu calls, wrong %ld; cycles a call (timer included): game %lu (%ld timed), ours %lu (%ld timed); cell copies %ld, wrong %ld",
        what, (DWORD)g_rfCalls, g_rfWrong, n0 ? (DWORD)c0 / (DWORD)n0 : 0, n0, n1 ? (DWORD)c1 / (DWORD)n1 : 0, n1, g_rfCopies, g_rfCopyWrong);
}

static bool __fastcall RfRayShadow(void* shape, void* edx, const u8* verts, const WORD* tri, const float* org, const float* dir, float* out) {
    if ((InterlockedIncrement(&g_rfCalls) & 0xFFFF) == 0) RfLine("shadow");
    __declspec(align(16)) float mine[8];
    const bool m = RfRay(shape, edx, verts, tri, org, dir, mine);
    const bool g = g_rfRayGame(shape, edx, verts, tri, org, dir, out);
    if (m != g || (g && (memcmp(mine, out, 4) || memcmp(mine + 4, out + 4, 16)))) {
        InterlockedIncrement(&g_rfWrong);
        if (InterlockedIncrement(&g_rfLogged) <= 10)
            Log("ROUTE FAST MISMATCH ray triangle %u %u %u: ours %d %08lX game %d %08lX", tri[0], tri[1], tri[2], m, m ? *(const DWORD*)mine : 0, g,
                g ? *(const DWORD*)out : 0);
    }
    return g;
}

static bool __fastcall RfRayTurns(void* shape, void* edx, const u8* verts, const WORD* tri, const float* org, const float* dir, float* out) {
    const DWORD n = (DWORD)InterlockedIncrement(&g_rfCalls);
    if ((n & 0xFFFF) == 0) RfLine("in turns");
    const int side = (n >> 8) & 1;
    const RfRayFn fn = side ? RfRay : g_rfRayGame;
    if (n & 15) return fn(shape, edx, verts, tri, org, dir, out);
    const unsigned __int64 t = __rdtsc();
    const bool r = fn(shape, edx, verts, tri, org, dir, out);
    const unsigned __int64 dt = __rdtsc() - t;
    if (dt < 5000) {  // more: the thread was interrupted
        InterlockedExchangeAdd(&g_rfCyc[side], (LONG)dt);
        InterlockedIncrement(&g_rfN[side]);
    }
    return r;
}

static void* __fastcall RfCopyShadow(void* dst, void* edx, const void* src) {
    DWORD s[8];
    memcpy(s, (const u8*)src + 4, 32);
    void* const r = g_rfCopyOrig(dst, edx, src);
    InterlockedIncrement(&g_rfCopies);
    if (r != dst || memcmp(s, (const u8*)dst + 4, 32)) {
        InterlockedIncrement(&g_rfCopyWrong);
        if (InterlockedIncrement(&g_rfLogged) <= 10) Log("ROUTE FAST MISMATCH cell copy %p -> %p is no plain copy", src, dst);
    }
    return r;
}

static bool RfPatchCopy(u8* copy, u8* s1, u8* s2, u8* s3) {  // all four or none
    if (!Matches(copy, kRfCopyOld, sizeof(kRfCopyOld)) || !Matches(s1, kRfStep1Old, sizeof(kRfStep1Old)) ||
        !Matches(s2, kRfStep2Old, sizeof(kRfStep2Old)) || !Matches(s3, kRfStep3Old, sizeof(kRfStep3Old))) return false;
    // each patch keeps the function's results, so a failed write in between leaves a working mix
    return Write(copy, kRfCopyNew, sizeof(kRfCopyNew)) && Write(s1, kRfStep1New, sizeof(kRfStep1New)) &&
           Write(s2, kRfStep2New, sizeof(kRfStep2New)) && Write(s3, kRfStep3New, sizeof(kRfStep3New));
}

static bool ApplyRouteFast(const wchar_t* ini) {
    const UINT ray = GetPrivateProfileIntW(L"RouteFast", L"RayTri", 0, ini), copy = GetPrivateProfileIntW(L"RouteFast", L"CellCopy", 0, ini);
    bool on = false;
    g_rfTick = (LONG)GetTickCount();
    if (ray >= 1 && ray <= 3) {
        g_rfRayGame = (RfRayFn)(uintptr_t)RF_RAY;
        if (!Matches((const void*)(uintptr_t)RF_RAY, kRfRayOld, sizeof(kRfRayOld))) {
            Log("SKIP route fast: bytes at 0x%08lX differ, the ray stays the game's", RF_RAY);
        } else {
            const CallSite s = {RF_RAYSITE, RF_RAY, ray == 1 ? (void*)RfRay : ray == 2 ? (void*)RfRayShadow : (void*)RfRayTurns};
            on = PatchCalls(ray == 1 ? "route fast ray triangle" : ray == 2 ? "route fast ray triangle (shadow)" : "route fast ray triangle (in turns)", &s, 1);
        }
    }
    if (copy == 2) {
        g_rfCopyOrig = (RfCopyFn)InstallDetour("route cell copy (shadow)", RF_COPY, kRfCopyOld, 6, (void*)RfCopyShadow, &g_rfCopyOrig);
        on = g_rfCopyOrig != NULL || on;
    } else if (copy == 1) {
        const bool ok = RfPatchCopy((u8*)(uintptr_t)RF_COPY, (u8*)(uintptr_t)RF_STEP1, (u8*)(uintptr_t)RF_STEP2, (u8*)(uintptr_t)RF_STEP3);
        Log("%s route fast: cell copy 0x%08lX and child step 0x%08lX without byte merges", ok ? "OK  " : "SKIP", RF_COPY, RF_STEP1);
        on = ok || on;
    }
    return on;
}
