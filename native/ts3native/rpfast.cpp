// [RefPackFast]: the RefPack compressor core 0x4EBB90 rewritten, same output bytes. Included by ts3native.cpp.
//
// Core (cdecl: dst or NULL for "size only", src, len, mask, head table 0x40000 bytes, chain table (mask+1)*4 bytes, once),
// one caller: RefPack_Compress 0x4EC0A0 at 0x4EC1AC (inputs > 0x4000 bytes; mask 0x1FFFF or 0x3FFF; once = bit 1 of the
// mode). [verified disassembly 0x4EBB90-0x4EBFC1; host-test.cpp: the records of saves the game wrote come out byte-identical]
//   - every position is hashed over 3 bytes ((b0 << 8 | b2) ^ b1 << 4) and put in a chain, the newest first; after a match
//     all its positions are, or with `once` only its first;
//   - at a position with at least 8 bytes left the chain is walked back to `mask` bytes: a candidate with match length l
//     (at most min(left - 4, 0x404)) replaces the best one when l > best and l - cost(l, distance) > best - cost(best);
//     start values 2 and 2; a match of 0x404 ends the walk. No lazy matching. Then literals (runs of 4..0x70, the last
//     0..3 in the match command) and the 2, 3 or 4 byte match command;
//   - the end: runs, then 0xFC + the last 0..3 literals.
// The game compares candidates byte by byte, and its 16-bit hash puts many strangers in one chain.
//
// Here the same candidates are looked at in the same order, less those that cannot win:
//   - cost is 2 only below distance 0x400 and 3 only below 0x4000, so for the best match so far a candidate needs at least
//     n = best + 1 (near), best - cost + 4 (middle) or best - cost + 5 (far) equal bytes. The last 4 of those n bytes are
//     compared first; n never gets smaller with distance, so n > limit ends the walk;
//   - 3 equal bytes can win only as the first match below distance 0x400: a small table of its own (on the stack) finds that
//     one. Everything else needs 4 equal bytes, so the game's two scratch tables hold chains of a 4-byte hash instead
//     (the caller frees both right after the call and never reads them).
// No global state: any thread, also the [SaveCompress] workers. Reads stay inside src, writes are those of the game's code.
//
// Enabled=2 (shadow): the game's core writes dst, then this one a private buffer; length and bytes are compared.
// Install AFTER ApplySaveCompress: that one checks a hash of the code that holds the call site.

struct RpNear { int head[4096]; int prev[0x400]; };  // positions of the last 0x400 bytes by a 3-byte hash

static __forceinline DWORD Rp32(const u8* p) { return *(const DWORD*)p; }

// equal bytes at a and b, at most `limit` (limit >= 4 readable bytes at both)
static __forceinline int RpMatch(const u8* a, const u8* b, int limit) {
    int l = 0;
    for (; l + 16 <= limit; l += 16) {
        const __m128i eq = _mm_cmpeq_epi8(_mm_loadu_si128((const __m128i*)(a + l)), _mm_loadu_si128((const __m128i*)(b + l)));
        const DWORD ne = (DWORD)_mm_movemask_epi8(eq) ^ 0xFFFF;
        if (ne) {
            unsigned long bit;
            _BitScanForward(&bit, ne);
            return l + (int)bit;
        }
    }
    for (; l + 4 <= limit; l += 4) {
        const DWORD x = Rp32(a + l) ^ Rp32(b + l);
        if (x) {
            unsigned long bit;
            _BitScanForward(&bit, x);
            return l + (int)(bit >> 3);
        }
    }
    while (l < limit && a[l] == b[l]) l++;
    return l;
}

static __forceinline int RpCost(int l, int off) { return off < 0x400 && l <= 10 ? 2 : off < 0x4000 && l <= 0x43 ? 3 : 4; }
static __forceinline DWORD RpHash4(DWORD v) { return v * 0x9E3779B1u >> 16; }
static __forceinline DWORD RpHash3(DWORD v) { return (v << 8) * 0x9E3779B1u >> 20; }

// p = position `pos` of the input; at least 4 bytes are left there
static __forceinline void RpInsert(RpNear* near3, int* head, int* prev, DWORD mask, const u8* p, int pos) {
    const DWORD v = Rp32(p);
    int* h = &head[RpHash4(v)];
    prev[pos & mask] = *h;
    *h = pos;
    h = &near3->head[RpHash3(v)];
    near3->prev[pos & 0x3FF] = *h;
    *h = pos;
}

// literal runs of 4..0x70; leaves 0..3 (*lit, *from)
static __forceinline DWORD RpRuns(u8* dst, DWORD out, const u8** from, DWORD* lit) {
    while (*lit > 3) {
        DWORD n = *lit & ~3u;
        if (n > 0x70) n = 0x70;
        if (dst) {
            dst[out] = (u8)((n >> 2) + 0xDF);
            memcpy(dst + out + 1, *from, n);
        }
        out += n + 1;
        *from += n;
        *lit -= n;
    }
    return out;
}

static int __cdecl RpCore(u8* dst, const u8* src, int len, DWORD mask, int* head, int* prev, DWORD once) {
    RpNear near3;
    memset(head, 0xFF, 0x40000);
    memset(near3.head, 0xFF, sizeof(near3.head));
    const u8* cur = src;
    const u8* from = src;  // the first literal not written yet
    DWORD lit = 0, out = 0;
    int left = len - 4;
    while (left >= 0) {
        const int pos = (int)(cur - src);
        int best = 2, cost = 2, off = 0;
        if (left >= 4) {
            const int limit = left < 0x404 ? left : 0x404;
            const DWORD v = Rp32(cur);
            const int near0 = pos > 0x400 ? pos - 0x400 : 0, far0 = pos > (int)mask ? pos - (int)mask : 0;
            for (int c = near3.head[RpHash3(v)]; c >= near0; c = near3.prev[c & 0x3FF]) {
                if ((Rp32(src + c) ^ v) & 0xFFFFFF) continue;
                best = RpMatch(cur, src + c, limit);
                off = pos - c - 1;
                cost = RpCost(best, off);
                break;
            }
            int nNear = 0, nMid = 0, nFar = 0;  // equal bytes needed to win, by distance
            bool fresh = true;
            for (int c = head[RpHash4(v)]; c >= far0 && best < limit; c = prev[c & mask]) {
                if (fresh) {
                    nNear = best < 3 ? 4 : best + 1;
                    nMid = best - cost + 4 > nNear ? best - cost + 4 : nNear;
                    nFar = best - cost + 5 > nNear ? best - cost + 5 : nNear;
                    fresh = false;
                }
                const int o = pos - c - 1;
                const int tryAt = o < 0x400 ? nNear : o < 0x4000 ? nMid : nFar;
                if (tryAt > limit) break;
                const u8* p = src + c;
                if (Rp32(p + tryAt - 4) != Rp32(cur + tryAt - 4) || Rp32(p) != v) continue;
                const int l = RpMatch(cur, p, limit);
                if (l <= best) continue;
                const int k = RpCost(l, o);
                if (l - k <= best - cost) continue;
                best = l, cost = k, off = o;
                fresh = true;
            }
        }
        if (cost >= best) {  // no match
            RpInsert(&near3, head, prev, mask, cur, pos);
            lit++, cur++, left--;
            continue;
        }
        out = RpRuns(dst, out, &from, &lit);
        if (dst) {
            u8* q = dst + out;
            if (cost == 2) {
                q[0] = (u8)((off >> 3 & 0xE0) + (best - 3) * 4 + lit);
                q[1] = (u8)off;
            } else if (cost == 3) {
                q[0] = (u8)(0x7C + best);
                q[1] = (u8)((off >> 8) + (lit << 6));
                q[2] = (u8)off;
            } else {
                q[0] = (u8)(((best - 5) >> 6 & 0xFC) + (off >> 12 & 0xF0) + lit + 0xC0);
                q[1] = (u8)(off >> 8);
                q[2] = (u8)off;
                q[3] = (u8)(best - 5);
            }
            for (DWORD i = 0; i < lit; i++) q[cost + i] = from[i];
        }
        out += cost + lit;
        lit = 0;
        const int n = once ? 1 : best;
        for (int i = 0; i < n; i++) RpInsert(&near3, head, prev, mask, cur + i, pos + i);
        cur += best;
        left -= best;
        from = cur;
    }
    lit += left + 4;
    out = RpRuns(dst, out, &from, &lit);
    if (dst) {
        dst[out] = (u8)(0xFC + lit);
        for (DWORD i = 0; i < lit; i++) dst[out + 1 + i] = from[i];
    }
    return (int)(out + 1 + lit);
}

typedef int(__cdecl* RpCoreFn)(u8* dst, const u8* src, int len, DWORD mask, int* head, int* prev, DWORD once);
static RpCoreFn g_rpfOrig;
static volatile LONG g_rpfCalls, g_rpfWrong, g_rpfSkipped;
static volatile LONG64 g_rpfBytes, g_rpfTicks, g_rpfGameTicks;

static void RpCount(int len, LONG64 ticks, LONG64 gameTicks) {
    const LONG n = InterlockedIncrement(&g_rpfCalls);
    const LONG64 bytes = InterlockedExchangeAdd64(&g_rpfBytes, len) + len;
    const LONG64 t = InterlockedExchangeAdd64(&g_rpfTicks, ticks) + ticks;
    const LONG64 g = InterlockedExchangeAdd64(&g_rpfGameTicks, gameTicks) + gameTicks;
    if (n != 1 && n != 10 && n != 100 && n % 1000) return;
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    Log("refpack fast: %ld calls, %lld KB, %lld ms here, %lld ms in the game's core, %ld wrong, %ld not compared", n, bytes >> 10,
        t * 1000 / f.QuadPart, g * 1000 / f.QuadPart, g_rpfWrong, g_rpfSkipped);
}

static int __cdecl RpHook(u8* dst, const u8* src, int len, DWORD mask, int* head, int* prev, DWORD once) {
    LARGE_INTEGER t0, t1;
    QueryPerformanceCounter(&t0);
    const int n = RpCore(dst, src, len, mask, head, prev, once & 0xFF);
    QueryPerformanceCounter(&t1);
    RpCount(len, t1.QuadPart - t0.QuadPart, 0);
    return n;
}

static int __cdecl RpShadowHook(u8* dst, const u8* src, int len, DWORD mask, int* head, int* prev, DWORD once) {
    LARGE_INTEGER t0, t1, t2, t3;
    QueryPerformanceCounter(&t0);
    const int real = g_rpfOrig(dst, src, len, mask, head, prev, once);
    QueryPerformanceCounter(&t1);
    // at most one command byte per 4 literals; a match is never longer than its bytes
    u8* own = dst && len >= 0 ? (u8*)HeapAlloc(GetProcessHeap(), 0, (SIZE_T)len + len / 4 + 16) : NULL;
    if (dst && !own) {
        InterlockedIncrement(&g_rpfSkipped);
        return real;
    }
    QueryPerformanceCounter(&t2);
    const int n = RpCore(own, src, len, mask, head, prev, once & 0xFF);
    QueryPerformanceCounter(&t3);
    if ((n != real || (own && memcmp(own, dst, real))) && InterlockedIncrement(&g_rpfWrong) <= 10)
        Log("refpack fast MISMATCH: len %d mask 0x%X once %lu: %d bytes, the game %d", len, mask, once & 0xFF, n, real);
    if (own) HeapFree(GetProcessHeap(), 0, own);
    RpCount(len, t3.QuadPart - t2.QuadPart, t1.QuadPart - t0.QuadPart);
    return real;
}

// [RefPackFast] Enabled=1 replaces the core, 2 runs both and compares (returns the game's).
static bool ApplyRefPackFast(const wchar_t* ini) {
    const int mode = (int)GetPrivateProfileIntW(L"RefPackFast", L"Enabled", 0, ini);
    if (mode != 1 && mode != 2) { Log("refpack fast off (Enabled=0)"); return false; }
    if (ApexStandsDown(AXF_FAST_CACHE, "[RefPackFast]", "RefPack core 0x4EBB90")) return false;
    // both from table rows that exist: the core lies in the block 0x4EB750-0x4EBFD0, the call in the wrapper 0x4EC0A0
    const DWORD core = TS3A(0x004EB750) + 0x440, at = TS3A(0x004EC0A0) + 0x10C;
    static const u8 kCore[16] = {0x83, 0xEC, 0x2C, 0x8B, 0x44, 0x24, 0x40, 0x53, 0x55, 0x8B, 0x6C, 0x24, 0x3C, 0x56, 0x8B, 0x74};
    static const u8 kCost[13] = {0x8D, 0x51, 0xFF, 0x81, 0xFA, 0x00, 0x04, 0x00, 0x00, 0x73, 0x0C, 0x83, 0xF8};  // lea edx,[ecx-1]; cmp edx,400h
    if (!Matches((void*)(uintptr_t)core, kCore, sizeof(kCore)) || !Matches((void*)(uintptr_t)(core + 0x14E), kCost, sizeof(kCost))) {
        Log("SKIP refpack fast: the core at 0x%08X differs, nothing written", core);
        return false;
    }
    g_rpfOrig = (RpCoreFn)(uintptr_t)core;
    const CallSite site = {at, core, mode == 2 ? (void*)RpShadowHook : (void*)RpHook};
    if (!PatchCalls("refpack fast", &site, 1)) return false;
    Log("OK   refpack fast: call 0x%08X, core 0x%08X, %s", at, core, mode == 2 ? "shadow (game's output kept)" : "on");
    return true;
}
