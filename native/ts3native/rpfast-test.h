// rpfast.cpp: RpCore against the game's algorithm written out byte by byte from the disassembly of 0x4EBB90, on data with
// short and long matches at all three distances, in both windows, with and without `once`, and in the size-only pass.
static int __cdecl RptGame(u8* dst, const u8* src, int len, DWORD mask, int* head, int* prev, DWORD once) {
    memset(head, 0xFF, 0x40000);
    DWORD out = 0, lit = 0, from = 0;
    int pos = 0, left = len - 4;
    for (;;) {
        const bool end = left < 0;
        DWORD best = 2, cost = 2, off = 0;
        const u8* cur = src + pos;
        DWORD h = 0;
        if (end) lit += left + 4;
        else {
            const DWORD limit = left < 0x404 ? left : 0x404;
            h = (DWORD)(cur[0] << 8 | cur[2]) ^ (DWORD)(cur[1] << 4);
            int low = pos - (int)mask;
            if (low < 0) low = 0;
            for (int c = head[h]; c >= low; c = prev[c & mask]) {
                const u8* p = src + c;
                if (cur[best] != p[best]) continue;
                DWORD l = 0;
                while (l < limit && cur[l] == p[l]) l++;
                if (l <= best) continue;
                const DWORD o = (DWORD)(pos - c - 1);
                const DWORD k = o < 0x400 && l <= 10 ? 2 : o < 0x4000 && l <= 0x43 ? 3 : 4;
                if (l - k + 4 <= best - cost + 4) continue;
                best = l, cost = k, off = o;
                if (l >= 0x404) break;
            }
        }
        if (!end && (cost >= best || left < 4)) {
            prev[pos & mask] = head[h];
            head[h] = pos;
            lit++, pos++, left--;
            continue;
        }
        while (lit > 3) {
            const DWORD n = (lit & ~3u) > 0x70 ? 0x70 : lit & ~3u;
            if (dst) dst[out] = (u8)((n >> 2) - 0x21), memcpy(dst + out + 1, src + from, n);
            out += n + 1, from += n, lit -= n;
        }
        u8 cmd[4] = {(u8)(lit - 4), 0, 0, 0};
        if (end) cost = 1;
        else if (cost == 2) cmd[0] = (u8)((off >> 3 & 0xE0) + (best - 3) * 4 + lit), cmd[1] = (u8)off;
        else if (cost == 3) cmd[0] = (u8)(best + 0x7C), cmd[1] = (u8)((off >> 8) + (lit << 6)), cmd[2] = (u8)off;
        else cmd[0] = (u8)(((best - 5) >> 6 & 0xFC) + (off >> 12 & 0xF0) + lit - 0x40), cmd[1] = (u8)(off >> 8), cmd[2] = (u8)off, cmd[3] = (u8)(best - 5);
        if (dst) memcpy(dst + out, cmd, cost), memcpy(dst + out + cost, src + from, lit);
        out += cost + lit;
        lit = 0;
        if (end) return (int)out;
        for (DWORD i = 0; i < (once ? 1 : best); i++) {
            const u8* p = src + pos + i;
            const DWORD g = (DWORD)(p[0] << 8 | p[2]) ^ (DWORD)(p[1] << 4);
            prev[(pos + i) & mask] = head[g];
            head[g] = (int)(pos + i);
        }
        pos += best, left -= best, from = pos;
    }
}

static void TestRefPackFast() {
    enum { MAXLEN = 300000 };
    static const DWORD kMask[2] = {0x1FFFF, 0x3FFF};
    static const int kLen[] = {0, 1, 3, 4, 5, 7, 8, 9, 11, 12, 13, 0x403, 0x404, 0x408, 0x409, 0x40C, 5000, 0x4001, 40000, MAXLEN};
    int* head = (int*)malloc(0x40000);
    int* prev = (int*)malloc(0x80000);
    u8* src = (u8*)malloc(MAXLEN);
    u8* a = (u8*)malloc(MAXLEN * 5 / 4 + 32);
    u8* b = (u8*)malloc(MAXLEN * 5 / 4 + 32);
    assert(head && prev && src && a && b);
    DWORD seed = 1;
    for (int kind = 0; kind < 6; kind++) {
        for (int i = 0; i < MAXLEN;) {
            seed = seed * 1103515245 + 12345;
            const DWORD r = seed >> 8;
            const DWORD far1 = kind == 3 ? 0x3FE + r % 5 : kind == 4 ? 0x3FFE + r % 5 : kind == 5 ? 0x1FFFC + r % 6 : 1 + (r >> 4) % 0x24000;
            if (kind == 0) src[i++] = 0;
            else if (kind == 1) src[i++] = (u8)(r >> 6);
            else if (kind == 2) src[i++] = (u8)(r >> 6 & 3);
            else if (r % 3 == 0 || (DWORD)i < far1) src[i++] = (u8)(r >> 9);
            else {  // a copy: mostly short, some near the length limits 10, 0x43 and 0x404
                static const int kNear[4] = {3, 9, 0x42, 0x402};
                for (int n = kNear[(seed >> 28) % ((seed >> 20 & 15) ? 2 : 4)] + (int)(seed >> 25 & 3); n > 0 && i < MAXLEN; n--, i++) src[i] = src[i - far1];
            }
        }
        for (int li = 0; li < (int)(sizeof(kLen) / sizeof(kLen[0])); li++)
            for (int m = 0; m < 4; m++) {
                const int len = kLen[li] == MAXLEN && (kind == 0 || kind == 2) ? 60000 : kLen[li];  // long chains: keep the slow one short
                const int na = RptGame(a, src, len, kMask[m & 1], head, prev, m >> 1);
                memset(b, 0xCC, na + 16);
                memset(prev, 0x11, 0x80000);  // the game does not clear this table
                assert(RpCore(b, src, len, kMask[m & 1], head, prev, m >> 1) == na);
                assert(!memcmp(a, b, na));
                for (int i = 0; i < 16; i++) assert(b[na + i] == 0xCC);
                assert(RpCore(NULL, src, len, kMask[m & 1], head, prev, m >> 1) == na);
            }
    }
    // both hooks, with RptGame standing in for the game's core
    const RpCoreFn orig = g_rpfOrig;
    g_rpfOrig = RptGame;
    const int na = RptGame(a, src, 40000, 0x1FFFF, head, prev, 0);
    assert(RpHook(b, src, 40000, 0x1FFFF, head, prev, 0x100) == na && !memcmp(a, b, na));  // only the low byte of `once` counts
    memset(b, 0, na);
    assert(RpShadowHook(b, src, 40000, 0x1FFFF, head, prev, 0) == na && !memcmp(a, b, na));
    assert(RpShadowHook(NULL, src, 40000, 0x1FFFF, head, prev, 0) == na);
    assert(g_rpfCalls == 3 && !g_rpfWrong && !g_rpfSkipped);
    g_rpfOrig = orig;
    g_rpfCalls = 0, g_rpfBytes = g_rpfTicks = g_rpfGameTicks = 0;
    free(head), free(prev), free(src), free(a), free(b);
}
