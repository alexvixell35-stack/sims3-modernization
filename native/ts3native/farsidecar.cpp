// Far sidecar file (docs/343 ST-14; the ts3native half of FO-5, docs/358 §10). ts3fixes builds the far state of a world as
// JSON lines (FarSidecarCore.cs) and sends them over the [UserDiag] text channel: transport a of docs/343 §9, the pattern of
// played.cpp. This file owns the file, its integrity check (§5.1), the stamp check (§5.2), the carry-over of the other
// worlds' blocks and the atomic write (§6):
//   <Documents>\Electronic Arts\The Sims 3\ts3native\far\<key>.far.jsonl
// Lines (userdiag.cpp cuts the "far: " prefix):
//   open <key> <world> <ticks> <sims>  world load: read the file, check it and this world's stamp, keep every block for the
//                                      next write (a bad, newer or too big file keeps nothing)
//   hh <id>                            an id the writer must refuse (docs/343 §8: the pass's household lots): a put line that
//                                      names it in "id", "to" or "lot" is dropped and counted (fscHhRefused, must stay 0),
//                                      and the commit that follows is refused
//   put <line>                         one line of this world's new block, W line first
//   commit <key>                       after EA's save returned true: header, blocks by world name, Z line; temp file, flush,
//                                      rename. A failed write deletes the old file of that key too (the next load: missing)
// "world quit" (userdiag.cpp) frees everything (docs/343 §9 "close"). Op 51 answers: lo 0 = the last open / commit was
// accepted, lo 1 = this world's block matched its stamp at open, lo 2..65 = bit lo-2 of that block's seed.
// [Far] Sidecar=0 (default), [UserDiag] off or a build without this file: every answer is 0, nothing is read or written,
// and ts3fixes keeps a per-session seed. Fail closed: a missing, damaged, too big, newer or stale file is never used and
// never a crash; the game's save is never touched. Not built: the repair file (A / P lines, §7), the travel capture,
// orphan cleanup, read-back of K / H lines. Sim thread only (the text channel is called from script), so no lock.
// Also the DT-2 replay record (<key>.rec, "far: rec" lines, op 52): see FrecOpen below.

static int g_fscOn;  // [Far] Sidecar (ts3native.cpp reads it at start)
static const size_t kFscFileMax = 4u << 20, kFscBlockMax = 1u << 20, kFscLineMax = 4096;
static const int kFscWorldMax = 64, kFscHhMax = 1024;
enum { FSC_OK, FSC_MISSING, FSC_STALE, FSC_BAD, FSC_VERSION, FSC_TOOBIG };
static const char* const kFscStatus[] = {"ok", "missing", "stale", "bad", "version", "toobig"};
#if defined(TS3A_RETAIL)
static const char kFscEdition[] = "retail167";
#elif defined(TS3A_TABLE)
static const char kFscEdition[] = "ea169";
#else
static const char kFscEdition[] = "steam167";
#endif

struct FscBuf { char* p; size_t n, cap; };
struct FscBlk { const char* p; size_t n; char w[64]; };  // one world block: W line to its last line, '\n' included

static FscBuf g_fscFile, g_fscNew;  // the file as read or last written / this world's new block
static FscBlk g_fscBlk[kFscWorldMax];
static int g_fscBlkN;
static u64 g_fscHh[kFscHhMax];
static int g_fscHhN, g_fscNewLines;
static bool g_fscReady, g_fscUsed, g_fscNewBad;
static u8 g_fscAnswer;
static u64 g_fscSeed;
static char g_fscKey[104], g_fscWorld[64];

static void FscHeld() { ts3native_counters.fscHeldBytes = (LONG)(g_fscFile.cap + g_fscNew.cap); }

static bool FscReserve(FscBuf* b, size_t need) {
    if (need <= b->cap) return true;
    size_t cap = b->cap ? b->cap : 4096;
    while (cap < need) cap *= 2;
    char* p = (char*)realloc(b->p, cap);
    if (!p) return false;
    b->p = p, b->cap = cap;
    return true;
}
static bool FscAdd(FscBuf* b, const char* s, size_t n) {
    if (!FscReserve(b, b->n + n)) return false;
    memcpy(b->p + b->n, s, n);
    b->n += n;
    return true;
}
static void FscFree(FscBuf* b) { free(b->p), b->p = NULL, b->n = b->cap = 0; }

// Everything dropped: world quit, a new open.
static void FscClear() {
    FscFree(&g_fscFile), FscFree(&g_fscNew);
    g_fscBlkN = g_fscHhN = g_fscNewLines = 0;
    g_fscReady = g_fscUsed = g_fscNewBad = false;
    g_fscAnswer = 0, g_fscSeed = 0;
    FscHeld();
}

// CRC-32 (IEEE, reflected), the one of FarSidecarCore.Crc: the Z line's crc covers every byte before the Z line.
static DWORD FscCrc(DWORD crc, const char* s, size_t n) {
    static DWORD tab[256];
    if (!tab[1])
        for (DWORD i = 0; i < 256; i++) {
            DWORD c = i;
            for (int k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            tab[i] = c;
        }
    crc = ~crc;
    for (size_t i = 0; i < n; i++) crc = tab[(crc ^ (u8)s[i]) & 0xFF] ^ (crc >> 8);
    return ~crc;
}

// Decimal (0 allowed, at most 20 digits, nothing else); false otherwise.
static bool FscDec(const char* s, u64* out) {
    const size_t n = strlen(s);
    if (!n || n > 20) return false;
    u64 v = 0;
    for (size_t i = 0; i < n; i++) {
        if (s[i] < '0' || s[i] > '9') return false;
        const u64 d = (u64)(s[i] - '0');
        if (v > (~0ULL - d) / 10) return false;
        v = v * 10 + d;
    }
    *out = v;
    return true;
}

// The value of "key" in one of our lines, in our writer's exact form (as FarSidecarCore.Field): quoted = a string value.
static bool FscField(const char* s, size_t n, const char* key, bool quoted, char* out, size_t cap) {
    char pat[24];
    const int pn = SFmt(pat, quoted ? "\"%s\":\"" : "\"%s\":", key);
    if (pn <= 0) return false;
    for (size_t i = 0; i + (size_t)pn <= n; i++) {
        if (memcmp(s + i, pat, (size_t)pn)) continue;
        const size_t a = i + (size_t)pn;
        size_t e = a;
        while (e < n && (quoted ? s[e] != '"' : s[e] != ',' && s[e] != '}')) e++;
        if (e >= n || e - a >= cap) return false;
        memcpy(out, s + a, e - a);
        out[e - a] = 0;
        return true;
    }
    return false;
}

static bool FscStarts(const char* s, size_t n, const char* t) { const size_t k = strlen(t); return n >= k && !memcmp(s, t, k); }

// docs/343 §5.1 and §5.2 over a whole file. ok / stale / missing (no block of this world) also fill the block list (for the
// carry-over) and, when ok, the seed; bad / version / toobig leave both empty. Blocks must be in strict world-name order.
static int FscCheck(const char* t, size_t len, const char* world, u64 ticks, u64 sims, FscBlk* blk, int cap, int* nblk, u64* seed) {
    *nblk = 0, *seed = 0;
    if (len > kFscFileMax) return FSC_TOOBIG;
    if (!len || t[len - 1] != '\n') return FSC_BAD;
    char v[112];
    u64 mn, worlds, lines, n, wt, ws;
    const size_t hn = (size_t)((const char*)memchr(t, '\n', len) - t);
    if (hn > kFscLineMax || !FscStarts(t, hn, "{\"far\":") || !FscField(t, hn, "min", false, v, sizeof(v)) || !FscDec(v, &mn)) return FSC_BAD;
    if (mn > 1) return FSC_VERSION;
    if (!FscField(t, hn, "kind", true, v, sizeof(v)) || strcmp(v, "main") || !FscField(t, hn, "worlds", false, v, sizeof(v)) || !FscDec(v, &worlds))
        return FSC_BAD;
    const char* z = t + len - 1;  // the Z line: from after the previous '\n' to the last byte
    while (z > t && z[-1] != '\n') z--;
    const size_t zn = (size_t)(t + len - 1 - z);
    if (z == t || zn > kFscLineMax || !FscStarts(z, zn, "{\"t\":\"Z\",") || !FscField(z, zn, "lines", false, v, sizeof(v)) || !FscDec(v, &lines) ||
        !FscField(z, zn, "crc", true, v, sizeof(v)) || strlen(v) != 8 || strtoul(v, NULL, 16) != FscCrc(0, t, (size_t)(z - t)))
        return FSC_BAD;
    int status = FSC_MISSING, nb = 0;
    u64 count = 1;
    for (const char* s = t + hn + 1; s < z;) {
        const char* we = (const char*)memchr(s, '\n', (size_t)(z - s));  // found: z[-1] is '\n'
        const size_t wn = (size_t)(we - s);
        char w[64];
        if (wn > kFscLineMax || !FscStarts(s, wn, "{\"t\":\"W\",") || !FscField(s, wn, "w", true, w, sizeof(w)) ||
            !FscField(s, wn, "n", false, v, sizeof(v)) || !FscDec(v, &n) || nb >= cap || (nb && strcmp(blk[nb - 1].w, w) >= 0))
            return FSC_BAD;
        const char* p = we + 1;
        for (u64 i = 0; i < n; i++) {
            if (p >= z) return FSC_BAD;
            const char* le = (const char*)memchr(p, '\n', (size_t)(z - p));
            if ((size_t)(le - p) > kFscLineMax || FscStarts(p, (size_t)(le - p), "{\"t\":\"W\",")) return FSC_BAD;
            p = le + 1;
        }
        if (!strcmp(w, world)) {
            if (!FscField(s, wn, "ticks", true, v, sizeof(v)) || !FscDec(v, &wt) || !FscField(s, wn, "sims", false, v, sizeof(v)) || !FscDec(v, &ws) ||
                !FscField(s, wn, "seed", true, v, sizeof(v)) || strlen(v) != 16)
                return FSC_BAD;
            status = wt == ticks && ws == sims ? FSC_OK : FSC_STALE;
            if (status == FSC_OK) *seed = _strtoui64(v, NULL, 16);
        }
        blk[nb].p = s, blk[nb].n = (size_t)(p - s), SCpy(blk[nb].w, w), nb++;
        count += n + 1;
        s = p;
    }
    if (count != lines || (u64)nb != worlds) return FSC_BAD;
    *nblk = nb;
    if (status != FSC_OK) *seed = 0;
    return status;
}

// The whole file: header, the old blocks without the new block's world plus the new block, by world name, then Z.
// shortcut: over the 4 MB cap the carried blocks are dropped from the last name back (no visit times yet); upgrade to
// "least recently visited first" (docs/343 §10) when the travel capture lands.
static bool FscBuild(FscBuf* out, const FscBlk* old, int nold, const FscBlk* nw, const char* key, const char* written) {
    const FscBlk* all[kFscWorldMax + 1];
    int n = 0;
    for (int i = 0; i < nold && n < kFscWorldMax; i++)
        if (strcmp(old[i].w, nw->w)) all[n++] = &old[i];
    all[n++] = nw;
    for (int i = 1; i < n; i++)  // insertion sort by world name (ordinal)
        for (int j = i; j > 0 && strcmp(all[j - 1]->w, all[j]->w) > 0; j--) { const FscBlk* x = all[j]; all[j] = all[j - 1], all[j - 1] = x; }
    size_t total = 0;
    for (int i = 0; i < n; i++) total += all[i]->n;
    for (int i = n - 1; i >= 0 && total > kFscFileMax - 1024; i--)
        if (all[i] != nw) { total -= all[i]->n; memmove(&all[i], &all[i + 1], (size_t)(n - i - 1) * sizeof(all[0])); n--; }
    if (total > kFscFileMax - 1024) return false;
    char line[400];
    int k = SFmt(line, "{\"far\":1,\"min\":1,\"writer\":\"%s\",\"edition\":\"%s\",\"kind\":\"main\",\"save\":\"%s\",\"key\":\"%s\",\"written\":\"%s\",\"worlds\":%d}\n",
                 TS3NATIVE_VERSION, kFscEdition, key, key, written, n);
    out->n = 0;
    if (k <= 0 || !FscAdd(out, line, (size_t)k)) return false;
    for (int i = 0; i < n; i++)
        if (!FscAdd(out, all[i]->p, all[i]->n)) return false;
    DWORD lines = 0;
    for (size_t i = 0; i < out->n; i++) lines += out->p[i] == '\n' ? 1 : 0;
    k = SFmt(line, "{\"t\":\"Z\",\"lines\":%lu,\"crc\":\"%08lx\"}\n", lines, FscCrc(0, out->p, out->n));
    return k > 0 && FscAdd(out, line, (size_t)k);
}

static bool FscPathIn(const wchar_t* base, const char* key, wchar_t* out) {  // base: <Documents>\Electronic Arts\The Sims 3
    wchar_t dir[MAX_PATH];
    out[0] = 0;
    if (!base[0] || !PathFmt(dir, L"%s\\ts3native", base)) return false;  // docs/323: never the drive root
    CreateDirectoryW(dir, NULL);
    if (!PathFmt(dir, L"%s\\ts3native\\far", base)) return false;
    CreateDirectoryW(dir, NULL);
    return PathFmt(out, MAX_PATH, L"%s\\%S.far.jsonl", dir, key);
}

// FSC_OK (whole file in b), FSC_MISSING (no file), FSC_TOOBIG, FSC_BAD (unreadable).
static int FscRead(const wchar_t* path, FscBuf* b, size_t max = kFscFileMax) {
    b->n = 0;
    // share write: after a rewind (docs/270 §30) run 1's record writer may still hold the file open with its memory reset
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return FSC_MISSING;
    LARGE_INTEGER sz;
    int st = FSC_BAD;
    if (!GetFileSizeEx(h, &sz)) st = FSC_BAD;
    else if (sz.QuadPart > (LONGLONG)max) st = FSC_TOOBIG;
    else if (FscReserve(b, (size_t)sz.QuadPart + 1)) {
        DWORD got = 0;
        if (ReadFile(h, b->p, (DWORD)sz.QuadPart, &got, NULL) && got == (DWORD)sz.QuadPart) b->n = got, st = FSC_OK;
    }
    CloseHandle(h);
    return st;
}

// docs/343 §6: temp file, flush, rename over the old one. Any failure deletes the temp and the old file of this key, so the
// next load sees "missing", never an old file with an equal stamp.
static bool FscWrite(const wchar_t* path, const char* p, size_t n) {
    wchar_t tmp[MAX_PATH];
    if (!PathFmt(tmp, L"%s.tmp", path)) return false;
    HANDLE h = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    bool ok = h != INVALID_HANDLE_VALUE;
    if (ok) {
        DWORD w = 0;
        ok = WriteFile(h, p, (DWORD)n, &w, NULL) && w == (DWORD)n && FlushFileBuffers(h);
        CloseHandle(h);
    }
    if (ok && MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) return true;
    DeleteFileW(tmp);
    DeleteFileW(path);
    return false;
}

static void FscOpen(const wchar_t* base, const char* arg) {
    Ts3nCounters& k = ts3native_counters;
    FscClear();
    char key[104] = {0}, world[64] = {0};
    u64 ticks = 0, sims = 0;
    if (sscanf_s(arg, "%103s %63s %llu %llu", key, (unsigned)sizeof(key), world, (unsigned)sizeof(world), &ticks, &sims) != 4 || !PlKeyOk(key)) {
        Log("far: bad open line '%s'", arg);
        return;
    }
    SCpy(g_fscKey, key), SCpy(g_fscWorld, world);
    g_fscReady = true, g_fscAnswer = 1;
    InterlockedIncrement(&k.fscOpens);
    wchar_t path[MAX_PATH];
    int st = PlUnsaved(key) || !FscPathIn(base, key, path) ? FSC_MISSING : FscRead(path, &g_fscFile);
    if (st == FSC_OK) st = FscCheck(g_fscFile.p, g_fscFile.n, world, ticks, sims, g_fscBlk, kFscWorldMax, &g_fscBlkN, &g_fscSeed);
    if (st > FSC_STALE) FscFree(&g_fscFile), g_fscBlkN = 0;  // nothing of a bad, newer or too big file is kept or carried
    g_fscUsed = st == FSC_OK;
    InterlockedIncrement(st == FSC_OK ? &k.fscUsed : st == FSC_MISSING ? &k.fscMissing : st == FSC_STALE ? &k.fscStale : st == FSC_BAD ? &k.fscBad
                         : st == FSC_VERSION ? &k.fscVersion : &k.fscTooBig);
    FscHeld();
    Log("far: %s %s: %s (%d world blocks kept for the next write)", key, world, kFscStatus[st], g_fscBlkN);
}

static bool FscHhHit(const char* s, size_t n) {
    static const char* const kKeys[] = {"id", "to", "lot"};
    char v[32];
    u64 id;
    for (const char* key : kKeys)
        if (FscField(s, n, key, true, v, sizeof(v)) && FscDec(v, &id))
            for (int i = 0; i < g_fscHhN; i++)
                if (g_fscHh[i] == id) return true;
    return false;
}

static void FscPut(const char* s) {
    static LONG s_lines;
    if (!g_fscReady) return;
    const size_t n = strlen(s);
    const bool w = FscStarts(s, n, "{\"t\":\"W\",");
    const bool hh = FscHhHit(s, n);
    const char* why = n > kFscLineMax || !FscStarts(s, n, "{\"t\":\"") || s[n - 1] != '}' || FscStarts(s, n, "{\"t\":\"Z\",") ? "not a block line"
                      : w != (g_fscNewLines == 0)        ? "W line not first"
                      : g_fscNew.n + n + 1 > kFscBlockMax ? "block over 1 MB"
                      : hh                               ? "household id"
                                                         : NULL;
    if (why) {
        if (hh) InterlockedIncrement(&ts3native_counters.fscHhRefused);
        g_fscNewBad = true;  // the block is refused whole at commit
        if (s_lines++ < 20) Log("far: %s: put refused (%s): %.80s", g_fscKey, why, s);
        return;
    }
    if (!FscAdd(&g_fscNew, s, n) || !FscAdd(&g_fscNew, "\n", 1)) g_fscNewBad = true;
    g_fscNewLines++;
    FscHeld();
}

static void FscCommit(const wchar_t* base, const char* key) {
    Ts3nCounters& k = ts3native_counters;
    g_fscAnswer = 0;
    char v[112], w[64] = {0};
    u64 n = 0;
    const size_t wn = g_fscNew.n ? (size_t)((const char*)memchr(g_fscNew.p, '\n', g_fscNew.n) - g_fscNew.p) : 0;
    const char* why = !g_fscReady                         ? "not open"
                      : !PlKeyOk(key) || PlUnsaved(key)   ? "no save key"
                      : g_fscNewBad || !g_fscNewLines     ? "block refused or empty"
                      : !FscField(g_fscNew.p, wn, "w", true, w, sizeof(w)) || strcmp(w, g_fscWorld) ? "W line of another world"
                      : !FscField(g_fscNew.p, wn, "n", false, v, sizeof(v)) || !FscDec(v, &n) || n + 1 != (u64)g_fscNewLines ? "W line count differs"
                                                                                                         : NULL;
    FscBuf out = {};
    wchar_t path[MAX_PATH];
    if (!why) {
        FscBlk nw;
        nw.p = g_fscNew.p, nw.n = g_fscNew.n, SCpy(nw.w, w);
        SYSTEMTIME st;
        GetSystemTime(&st);
        char written[24];
        SFmt(written, "%04u-%02u-%02uT%02u:%02uZ", st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute);
        if (!FscBuild(&out, g_fscBlk, g_fscBlkN, &nw, key, written)) why = "file over the cap or no memory";
        else if (!FscPathIn(base, key, path) || !FscWrite(path, out.p, out.n)) why = "write failed, old file deleted", InterlockedIncrement(&k.fscWriteFail);
    }
    FscFree(&g_fscNew), g_fscNewLines = 0, g_fscNewBad = false, g_fscHhN = 0;
    if (why) {
        FscFree(&out), FscHeld();
        Log("far: %s %s: not written (%s)", key, g_fscWorld, why);
        return;
    }
    u64 seed;
    FscFree(&g_fscFile);
    g_fscFile = out;  // what the next save of this session carries over
    FscCheck(g_fscFile.p, g_fscFile.n, "", 0, 0, g_fscBlk, kFscWorldMax, &g_fscBlkN, &seed);
    SCpy(g_fscKey, key);
    g_fscAnswer = 1;
    InterlockedIncrement(&k.fscWrites);
    k.fscBytes = (LONG)out.n, k.fscLines = 0;
    for (size_t i = 0; i < out.n; i++) k.fscLines += out.p[i] == '\n' ? 1 : 0;
    FscHeld();
    Log("far: %s %s: written, %ld lines, %ld bytes, %d world blocks", key, g_fscWorld, k.fscLines, k.fscBytes, g_fscBlkN);
}

// ---- DT-2 replay record (docs/921 §8.4): run 1's far-Sim machine inputs, read back by run 2 ----
//   <Documents>\Electronic Arts\The Sims 3\ts3native\far\<key>.rec
// Lines (after "far: rec "):
//   open <key> <world>           a new record of this save key (the old one is replaced); the file starts "#far-rec 1 <key> <world>"
//   <line>                       one record line (FarSimRecord's farrec line without "farrec "), written at once (a killed game
//                                loses nothing written); "R" (the shadow's reset) ends the file with "#end <lines>". Over
//                                g_frecMax the file ends "#truncated <lines>"; a refused line answers 0 on the channel's end op,
//                                and ts3fixes stops recording. A write failure deletes the file (the next read: missing).
//   read <key> <world> <ticks per sim hour>   load the record for replay
// Op 52 answers: lo 0 = a record is loaded, lo 1 = it is complete ("#end", line count equal), lo 2 = the next bit of the
// served text (7 bits per character, low bit first; character 0 = the end), lo 3 = the writer is open.
// Served: the record lines but E (trace) and '#' lines. An incomplete record (cap, a killed game) is cut before the first
// timed line in the hour of its last timed line, so run 2 replays only the hours it fully covers. Fail closed: no file, another
// key / world, a non-ASCII byte or over the cap = nothing loaded (op 52 lo 0 answers 0, ts3fixes runs the shadow live).
// "world quit" ends the writer ("#end") and frees the reader. Sim thread only, as the rest of this file.
static size_t g_frecMax = 16u << 20;  // the cap (the selftest lowers it)
static HANDLE g_frecH = INVALID_HANDLE_VALUE;
static size_t g_frecBytes, g_frecAt;
static unsigned long g_frecLines;
static int g_frecBit;
static bool g_frecLoaded, g_frecWhole;
static FscBuf g_frecRd;  // the served text
static char g_frecKey[104];
static wchar_t g_frecPath[MAX_PATH];

static bool FrecPathIn(const wchar_t* base, const char* key, wchar_t* out) {
    if (!FscPathIn(base, key, out)) return false;
    const size_t n = wcslen(out);  // "<key>.far.jsonl" -> "<key>.rec"
    return n > 10 && !wcscpy_s(out + n - 10, MAX_PATH - (n - 10), L".rec");
}

static void FrecEnd(const char* why) {  // "end" or "truncated"
    if (g_frecH == INVALID_HANDLE_VALUE) return;
    char t[48];
    const int k = SFmt(t, "#%s %lu\n", why, g_frecLines);
    DWORD w = 0;
    const bool ok = k > 0 && WriteFile(g_frecH, t, (DWORD)k, &w, NULL) && w == (DWORD)k && FlushFileBuffers(g_frecH);
    CloseHandle(g_frecH);
    g_frecH = INVALID_HANDLE_VALUE;
    if (!ok) DeleteFileW(g_frecPath);
    Log("far: rec %s: %s, %lu lines, %lu bytes%s", g_frecKey, why, g_frecLines, (unsigned long)g_frecBytes, ok ? "" : " (end not written, file deleted)");
}

static bool FrecWrite(const char* s, size_t n) {
    DWORD w = 0;
    if (WriteFile(g_frecH, s, (DWORD)n, &w, NULL) && w == (DWORD)n) return g_frecBytes += n, true;
    CloseHandle(g_frecH);
    g_frecH = INVALID_HANDLE_VALUE;
    DeleteFileW(g_frecPath);
    Log("far: rec %s: write failed, file deleted", g_frecKey);
    return false;
}

static void FrecOpen(const wchar_t* base, const char* arg) {
    FrecEnd("end");
    char key[104] = {0}, world[64] = {0}, head[200];
    if (sscanf_s(arg, "%103s %63s", key, (unsigned)sizeof(key), world, (unsigned)sizeof(world)) != 2 || !PlKeyOk(key) || PlUnsaved(key) ||
        !FrecPathIn(base, key, g_frecPath)) {
        Log("far: rec: not opened ('%.80s')", arg);
        return;
    }
    g_frecH = CreateFileW(g_frecPath, GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (g_frecH == INVALID_HANDLE_VALUE) { Log("far: rec %s: cannot create the file (%lu)", key, GetLastError()); return; }
    SCpy(g_frecKey, key);
    g_frecBytes = 0, g_frecLines = 0;
    const int k = SFmt(head, "#far-rec 1 %s %s\n", key, world);
    if (k > 0 && FrecWrite(head, (size_t)k)) Log("far: rec %s %s: recording", key, world);
}

static bool FrecPut(const char* s) {
    if (g_frecH == INVALID_HANDLE_VALUE) return false;
    char l[480];
    const size_t n = strlen(s);
    if (!n || n + 2 > sizeof(l) || s[0] == '#') return false;  // never a line of our own kind
    if (g_frecBytes + n + 1 + 32 > g_frecMax) { FrecEnd("truncated"); return false; }  // 32: room for the end line
    memcpy(l, s, n);
    l[n] = '\n';
    if (!FrecWrite(l, n + 1)) return false;
    g_frecLines++;
    if (n == 1 && s[0] == 'R') FrecEnd("end");  // the shadow's reset: the session is over
    return true;
}

static void FrecFree() { FscFree(&g_frecRd), g_frecAt = 0, g_frecBit = 0, g_frecLoaded = g_frecWhole = false; }

// A timed call line (B P L X S D A F C, tick second): its tick.
static bool FrecTick(const char* s, size_t n, u64* t) {
    if (n < 3 || s[1] != ' ' || !s[0] || !strchr("BPLXSDAFC", s[0])) return false;
    u64 v = 0;
    size_t i = 2;
    for (; i < n && i < 22 && s[i] >= '0' && s[i] <= '9'; i++) v = v * 10 + (u64)(s[i] - '0');
    *t = v;
    return i > 2;
}

static void FrecRead(const wchar_t* base, const char* arg) {
    FrecFree();
    char key[104] = {0}, world[64] = {0}, head[200];
    u64 tph = 0;
    wchar_t path[MAX_PATH];
    if (sscanf_s(arg, "%103s %63s %llu", key, (unsigned)sizeof(key), world, (unsigned)sizeof(world), &tph) != 3 || !tph || !PlKeyOk(key) ||
        PlUnsaved(key) || !FrecPathIn(base, key, path)) {
        Log("far: rec: bad read line '%.80s'", arg);
        return;
    }
    const int st = FscRead(path, &g_frecRd, g_frecMax);
    const int hk = SFmt(head, "#far-rec 1 %s %s\n", key, world);
    char* p = g_frecRd.p;
    const size_t len = g_frecRd.n;
    const char* why = st != FSC_OK ? kFscStatus[st] : hk <= 0 || len < (size_t)hk || memcmp(p, head, (size_t)hk) ? "another key, world or format" : NULL;
    for (size_t i = 0; !why && i < len; i++)
        if (p[i] != '\n' && ((u8)p[i] < 0x20 || (u8)p[i] > 0x7E)) why = "not ASCII text";
    if (why) {
        FrecFree();
        Log("far: rec %s %s: not loaded (%s)", key, world, why);
        return;
    }
    // pass 1: complete? (the last line "#end <n>" with n = the record lines) and the last timed tick
    unsigned long lines = 0, endN = ~0ul;
    u64 last = 0, t;
    for (size_t a = (size_t)hk; a < len;) {
        const char* e = (const char*)memchr(p + a, '\n', len - a);
        if (!e) break;  // a line cut by a killed game: not served
        const size_t n = (size_t)(e - (p + a));
        if (p[a] != '#') lines++;
        if (FrecTick(p + a, n, &t)) last = t;
        endN = n > 5 && !memcmp(p + a, "#end ", 5) ? strtoul(p + a + 5, NULL, 10) : ~0ul;
        a += n + 1;
    }
    g_frecWhole = endN == lines && len && p[len - 1] == '\n';
    const u64 limit = g_frecWhole ? ~0ULL : last - last % tph;
    // pass 2, in place (the served text is never longer): record lines but E and '#', up to the cut
    size_t out = 0;
    unsigned long served = 0;
    for (size_t a = (size_t)hk; a < len;) {
        const char* e = (const char*)memchr(p + a, '\n', len - a);
        if (!e) break;
        const size_t n = (size_t)(e - (p + a)) + 1;
        if (FrecTick(p + a, n - 1, &t) && t >= limit) break;
        if (p[a] != '#' && !(p[a] == 'E' && p[a + 1] == ' ')) memmove(p + out, p + a, n), out += n, served++;
        a += n;
    }
    g_frecRd.n = out;
    g_frecLoaded = true;
    Log("far: rec %s %s: loaded, %s, %lu of %lu lines served%s", key, world, g_frecWhole ? "complete" : "incomplete", served, lines,
        g_frecWhole ? "" : " (cut before the last hour)");
}

static u8 FrecOp(DWORD lo) {
    if (!g_fscOn) return 0;
    if (lo == 0) return g_frecLoaded ? 1 : 0;
    if (lo == 1) return g_frecLoaded && g_frecWhole ? 1 : 0;
    if (lo == 3) return g_frecH != INVALID_HANDLE_VALUE ? 1 : 0;
    if (lo != 2 || !g_frecLoaded || g_frecAt >= g_frecRd.n) return 0;
    const u8 b = (u8)((u8)g_frecRd.p[g_frecAt] >> g_frecBit & 1);
    if (++g_frecBit == 7) g_frecBit = 0, g_frecAt++;
    return b;
}

static void FrecQuit() { FrecEnd("end"), FrecFree(); }

// "rec ..." lines; false = a record line not written (ts3fixes stops recording)
static bool FrecLine(const wchar_t* base, const char* s) {
    if (!strncmp(s, "open ", 5)) FrecOpen(base, s + 5);
    else if (!strncmp(s, "read ", 5)) FrecRead(base, s + 5);
    else return FrecPut(s);
    return true;
}

// One "far: ..." line (prefix already cut); base = the user folder (UserSims3Dir), a temp folder in the selftest. False only
// for a record line not written.
static bool FscLineIn(const wchar_t* base, const char* s) {
    if (!g_fscOn) return true;  // [Far] Sidecar=0: nothing read, nothing written, every answer 0
    u64 id;
    if (!strncmp(s, "rec ", 4)) return FrecLine(base, s + 4);
    if (!strncmp(s, "open ", 5)) FscOpen(base, s + 5);
    else if (!strncmp(s, "hh ", 3) && FscDec(s + 3, &id)) { if (g_fscHhN < kFscHhMax) g_fscHh[g_fscHhN++] = id; else g_fscNewBad = true; }
    else if (!strncmp(s, "put ", 4)) FscPut(s + 4);
    else if (!strncmp(s, "commit ", 7)) FscCommit(base, s + 7);
    else Log("far: unknown line '%.80s'", s);
    return true;
}
static bool FscLine(const char* s) {
    wchar_t base[MAX_PATH];
    UserSims3Dir(base);  // apex.cpp
    return FscLineIn(base, s);
}

static u8 FscOp(DWORD lo) {
    if (!g_fscOn) return 0;
    if (lo == 0) return g_fscAnswer;
    if (lo == 1) return g_fscUsed ? 1 : 0;
    return lo < 66 && g_fscUsed && (g_fscSeed >> (lo - 2) & 1) ? 1 : 0;
}
