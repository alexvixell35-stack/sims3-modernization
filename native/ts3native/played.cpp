// Played-household store for ts3fixes (docs/14 section 8.6). Our data never goes into a save: the set of households that were ever
// the active one lives in a sidecar text file per save,
//   <Documents>\Electronic Arts\The Sims 3\ts3native\played\<key>.txt
// one decimal household id per line, '#' lines are comments (a header names the save key, world and write time). Script code
// cannot write files, so ts3fixes talks to this store over the [UserDiag] text channel (top byte 0x87, userdiag.cpp):
//   text line "played: open <key> <world>"    load <key>.txt (missing = empty set, bad lines skipped, both logged)
//   text line "played: saveas <key> <world>"  Save As / first save: the current set written under the new key, now current
//   text line "played: whole"                 answer = no file's households are missing from the set (unreadable now or at a Save As,
//                                             or a saved game whose set began with no file or no id: "# partial", for good)
//   text line "played: add <id>"              add one id and rewrite the file (temp file + rename)
//   text line "played: ask <id>"              answer = id in the set
//   text line "played: seal <clock>"          the save stamp, written after each save: "# sealnhd <mark>" (the bytes of the saved .nhd)
//                                             and, as the file's LAST line, "# seal <clock>"
//   text line "played: sealis <clock>"        answer = <clock> is the stamp and the loaded save has its mark (0 never matches). A bad, cut or full set also loses id 1 (PlDrop):
//                                             ts3fixes then never treats the set as complete
//   text line "played: stone <lot>"           docs/924 §4 stone pin: the lot holding the world's WeatherStone, kept as a
//                                             "# stone <lot>" comment line of the same file (the household parser skips it)
//   text line "played: stoneis <lot>"         answer = <lot> is the stored stone lot
//   text lines "played: ownput <object>" ... "played: ownend"   docs/2016: after a save, the household things standing on
//                                             foreign lots, kept as "# own <object>" + "# ownnhd <mark>" (the bytes of the saved .nhd)
//   text line "played: ownhas <object>"       answer = <object> is in the stored set
//   text line "played: ownsame"               answer = the stored set was written by the save that was loaded (its mark; 0 never matches)
//   op 6                                      the answer: after open/saveas 1 = store ready, after ask 1 = played, after stoneis 1 = stone lot
// Old builds and [UserDiag] off answer op 6 with 0: ts3fixes then treats the store as unavailable and the aggressive save
// cleanup stands down. Sim thread only (the text channel is called from script), so no lock.

static const int kPlMax = 4096;   // ids per save (a world has a few hundred households at most)
static u64 g_plIds[kPlMax];
static int g_plN;
static bool g_plOpen;
static u8 g_plAnswer;
static char g_plKey[104], g_plWorld[64];
static u64 g_plStone;  // docs/924 §4: the stone lot of this save, 0 = none recorded
static u64 g_plSeal;   // the sim clock of the last save the set was written for, 0 = none
static u64 g_plSealNhd;  // the mark of the file that save wrote, 0 = unknown: the stamp then matches nothing
static const u64 kPlSinceNew = 1;  // ts3fixes' mark "recorded since the town was new" (kPlayedSinceNew)

// Save key: 1-100 characters of [A-Za-z0-9._-], not starting with '.' (ts3fixes sanitizes the save name to this).
static bool PlKeyOk(const char* k) {
    size_t n = strlen(k);
    if (n == 0 || n > 100 || k[0] == '.') return false;
    for (size_t i = 0; i < n; i++) {
        const char c = k[i];
        if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-')) return false;
    }
    return true;
}

// Decimal id (1..2^64-1, nothing else on the line but spaces/CR); false for anything else.
static bool PlParseId(const char* s, const char* e, u64* out) {
    while (s < e && (*s == ' ' || *s == '\t')) s++;
    while (e > s && (e[-1] == ' ' || e[-1] == '\t' || e[-1] == '\r')) e--;
    if (s == e || e - s > 20) return false;
    u64 v = 0;
    for (const char* p = s; p < e; p++) {
        if (*p < '0' || *p > '9') return false;
        const u64 d = (u64)(*p - '0');
        if (v > (~0ULL - d) / 10) return false;  // overflow
        v = v * 10 + d;
    }
    if (!v) return false;
    *out = v;
    return true;
}

static bool PlHas(const u64* ids, int n, u64 id) {
    for (int i = 0; i < n; i++)
        if (ids[i] == id) return true;
    return false;
}

// File text -> ids (duplicates dropped, at most cap); *bad = lines that are neither blank, comment nor an id.
static int PlParse(const char* txt, size_t len, u64* ids, int cap, int* bad) {
    int n = 0;
    *bad = 0;
    const char* end = txt + len;
    for (const char* s = txt; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        const char* t = s;
        while (t < e && (*t == ' ' || *t == '\t' || *t == '\r')) t++;
        u64 id;
        if (t < e && *t != '#') {
            if (!PlParseId(t, e, &id)) (*bad)++;
            else if (!PlHas(ids, n, id)) {
                if (n < cap) ids[n++] = id;
                else (*bad)++;  // a household that does not fit makes the set partial
            }
        }
        s = e < end ? e + 1 : end;
    }
    return n;
}

// docs/2016: the household things of this save's foreign lots. New = the list being sent; it replaces the stored one at "ownend".
static const int kPlOwnMax = 4096;
static u64 g_plOwn[kPlOwnMax], g_plOwnNew[kPlOwnMax];
static int g_plOwnN, g_plOwnNewN;
static u64 g_plOwnNhd;  // 0 = not a whole list
static bool g_plOwnOver;

// The "# own <object>" and "# ownnhd <mark>" lines of a file text. Returns the ids stored; *nhd = 0 when the list has no end line.
static int PlOwnOf(const char* txt, size_t len, u64* ids, int max, u64* nhd) {
    int n = 0;
    u64 id;
    *nhd = 0;
    const char* end = txt + len;
    for (const char* s = txt; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        if (e - s > 6 && !memcmp(s, "# own ", 6) && PlParseId(s + 6, e, &id) && n < max) ids[n++] = id;
        else if (e - s > 9 && !memcmp(s, "# ownnhd ", 9) && PlParseId(s + 9, e, &id)) *nhd = id;
        s = e < end ? e + 1 : end;
    }
    return n;
}

// The mark of the loaded save. Reading it uses up the noted path, and "ownsame" and "sealis" both need it, in either order: the first
// one to ask keeps it for the other. Each gets it once per load, else 0.
// mutant: ["the first question uses the mark up for the other", "for (u64& k : g_plLoadMark) k = m;", "g_plLoadMark[who] = m;"]
// mutant: ["a question gets the mark twice", "g_plLoadMark[who] = 0;", ""]
enum { kPlForOwn, kPlForSeal, kPlForLost, kPlForRows, kPlAskers };
static u64 g_plLoadMark[kPlAskers];
static u64 PlLoadedMark(int who) {
    if (const u64 m = ClLoadedMark())
        for (u64& k : g_plLoadMark) k = m;
    const u64 mark = g_plLoadMark[who];
    g_plLoadMark[who] = 0;
    return mark;
}

static void PlDrop(u64 id) {
    for (int i = 0; i < g_plN; i++)
        if (g_plIds[i] == id) { g_plIds[i] = g_plIds[--g_plN]; return; }
}

// docs/924 §4: the "# stone <lot>" comment line of a file text (the last one wins); 0 = none or not an id. Also "# seal ".
static u64 PlStoneOf(const char* txt, size_t len, const char* tag = "# stone ") {
    u64 stone = 0, id;
    const ptrdiff_t tn = (ptrdiff_t)strlen(tag);
    const char* end = txt + len;
    for (const char* s = txt; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        if (e - s > tn && !memcmp(s, tag, tn) && PlParseId(s + tn, e, &id)) stone = id;
        s = e < end ? e + 1 : end;
    }
    return stone;
}

static bool PlPathIn(const wchar_t* base, const char* key, wchar_t* out) {  // base: <Documents>\Electronic Arts\The Sims 3
    wchar_t dir[MAX_PATH];
    out[0] = 0;
    if (!base[0]) return false;  // docs/323: "" would put ts3native\played in the drive root
    if (!PathFmt(dir, L"%s\\ts3native", base)) return false;
    CreateDirectoryW(dir, NULL);
    if (!PathFmt(dir, L"%s\\ts3native\\played", base)) return false;
    CreateDirectoryW(dir, NULL);
    return PathFmt(out, MAX_PATH, L"%s\\%S.txt", dir, key);
}
static bool PlPath(const char* key, wchar_t* out) {
    wchar_t base[MAX_PATH];
    UserSims3Dir(base);  // apex.cpp
    return PlPathIn(base, key, out);
}

static bool g_plBlind;  // the open key's file is there but could not be read: never written over
static const wchar_t* g_plTestBase;  // selftest only
// Save As while the open key's file was unreadable: the key of that file. Its households are still missing here, and the current file
// says so ("# from <key>") until a read of it succeeds. "whole" answers 0 meanwhile, so no cleanup trusts the set.
static char g_plFrom[104];
static char g_plBuf[256 * 1024];
// The set began without a list (no file or no id: a renamed or copied save, or played before the mod), so who was played is unknown.
// Kept as a "# partial" line.
static bool g_plPartial;
static int g_plHops;  // owed files read since the load: two that owe each other must end
// The whole played file of a key -> g_plBuf. 0 = read, else the error (ERROR_FILE_TOO_LARGE: over the buffer, or read short).
static DWORD PlRead(const char* key, DWORD* got, const wchar_t* suffix = L"") {
    wchar_t path[MAX_PATH];
    *got = 0;
    if (g_plTestBase ? !PlPathIn(g_plTestBase, key, path) : !PlPath(key, path)) return ERROR_BAD_PATHNAME;
    if (wcslen(path) + wcslen(suffix) >= MAX_PATH) return ERROR_BAD_PATHNAME;
    wcscat_s(path, suffix);
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return GetLastError();
    const BOOL ok = ReadFile(h, g_plBuf, sizeof(g_plBuf), got, NULL);
    const DWORD size = GetFileSize(h, NULL);
    CloseHandle(h);
    return ok && size <= sizeof(g_plBuf) && *got == size ? 0 : ERROR_FILE_TOO_LARGE;
}
static bool PlPartialIn(const char* txt, size_t len) {
    const char* end = txt + len;
    for (const char* s = txt; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        if (e - s >= 9 && !memcmp(s, "# partial", 9)) return true;
        s = e < end ? e + 1 : end;
    }
    return false;
}
// mutant: ["a second owed file passes as whole", "if (out[0] && strcmp(out, k)) g_plPartial = true;", ";"]
// out owes k's households (never the open key). Only one can be owed: a second, different one leaves the set partial.
static void PlOwe(char (&out)[104], const char* k) {
    if (!k[0] || !strcmp(k, g_plKey)) return;
    if (out[0] && strcmp(out, k)) g_plPartial = true;
    SCpy(out, k);
}
// The "# from <key>" lines of a file text.
static void PlFromOf(const char* txt, size_t len, char (&out)[104]) {
    const char* end = txt + len;
    for (const char* s = txt; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        if (e - s > 7 && !memcmp(s, "# from ", 7)) {
            const char* t = e;
            while (t > s + 7 && (t[-1] == '\r' || t[-1] == ' ')) t--;
            char k[104] = {0};
            if (t - s - 7 < (ptrdiff_t)sizeof k) memcpy(k, s + 7, (size_t)(t - s - 7));
            if (PlKeyOk(k)) PlOwe(out, k);
        }
        s = e < end ? e + 1 : end;
    }
}
// The open store goes on under g_plKey (Save As); old = its key before.
static void PlMoved(const char* old) {
    if (!strcmp(g_plFrom, g_plKey)) g_plFrom[0] = 0, g_plBlind = true;  // back onto the unread file: never written over, read it first
    else if (strcmp(old, g_plKey)) {
        if (g_plBlind) SCpy(g_plFrom, old), Log("played: %s: could not be read, %s gets its households once it can be", old, g_plKey);
        g_plBlind = false;
    }
}

#include "lostsim.cpp"  // "played: lost..." lines: the lost-Sim list
static bool PlSave();
#include "simrows.cpp"  // "played: row..." lines: the per-save rows

// mutant: ["any open error is no file yet", "g_plBlind = e != ERROR_FILE_NOT_FOUND", "g_plBlind = false && e"]
// mutant: ["no path is an empty set", "g_plBlind = e != ERROR_FILE_NOT_FOUND;", "g_plBlind = e != ERROR_FILE_NOT_FOUND && e != ERROR_BAD_PATHNAME;"]
// mutant: ["the kept adds are not read", "PlMergeAdds(key);", ";"]
// mutant: ["a file over the buffer is read cut", "return ok && size <= sizeof(g_plBuf) && *got == size ? 0 :", "return ok && size + 1 ? 0 :"]
static void PlLoadFile(const char* key) {
    g_plBlind = false;
    g_plFrom[0] = 0;
    g_plPartial = false;
    g_plHops = 0;
    g_plN = 0;
    g_plStone = 0;
    g_plSeal = g_plSealNhd = 0;
    g_plOwnN = 0;
    g_plOwnNhd = 0;
    g_rowSavedN = 0;
    DWORD got = 0;
    const DWORD e = PlRead(key, &got);
    if (e) {
        g_plBlind = e != ERROR_FILE_NOT_FOUND;  // no path (no user folder) is unknown, not an empty set
        g_plPartial = !g_plBlind;
        Log("played: %s: %s (%lu), empty set", key, g_plBlind ? "cannot read, the file is kept" : "no file yet", e);
        return;
    }
    const char* buf = g_plBuf;
    PlFromOf(buf, got, g_plFrom);
    int bad = 0;
    g_plN = PlParse(buf, got, g_plIds, kPlMax, &bad);
    g_plStone = PlStoneOf(buf, got);
    g_plSeal = PlStoneOf(buf, got, "# seal ");
    g_plSealNhd = PlStoneOf(buf, got, "# sealnhd ");
    if (bad) PlDrop(kPlSinceNew);
    g_plPartial = g_plPartial || PlPartialIn(buf, got);
    g_plOwnN = PlOwnOf(buf, got, g_plOwn, kPlOwnMax, &g_plOwnNhd);
    Log("played: %s: %d household things on foreign lots, save mark %016llX", key, g_plOwnN, g_plOwnNhd);
    RowParse(buf, got);
    if (g_plStone) Log("played: %s: stone lot 0x%016llX", key, g_plStone);
    Log("played: %s: %d households read%s", key, g_plN, bad ? " (bad lines skipped)" : "");
    if (bad) Log("played: %s: %d lines were not household ids", key, bad);
}

// <key>.txt.add: households the played file could not take (unread or not writable). Only ever appended to, so no read is needed
// to keep them; every load adds them to the set. An unread .add leaves the set unknown. What the .add cannot take either stays
// pending in memory and is tried again at every line.
struct PlPend {
    PlPend* next;
    char key[104], from[104];
    bool partial;
    int n;
    u64 ids[kPlMax];
};
static PlPend* g_plPend;

static void PlUnion(u64* to, int* n, const u64* ids, int add) {
    for (int i = 0; i < add; i++) {
        if (PlHas(to, *n, ids[i])) continue;
        if (*n < kPlMax) to[(*n)++] = ids[i];
        else g_plPartial = true;
    }
}
// mutant: ["a full union passes as whole", "else g_plPartial = true;", "else (void)0;"]
// mutant: ["the debt in the .add is not read", "PlFromOf(g_plBuf, got, g_plFrom);\n        g_plPartial", "g_plPartial"]
// mutant: ["a pending add is not loaded", "PlUnion(g_plIds, &g_plN, p->ids, p->n);", ";"]
// mutant: ["a pending debt is not loaded", "PlOwe(g_plFrom, p->from);", ";"]
static void PlMergeAdds(const char* key) {
    DWORD got = 0;
    const DWORD e = PlRead(key, &got, L".add");
    if (e) {
        if (e != ERROR_FILE_NOT_FOUND) g_plBlind = true;
    } else {
        static u64 ids[kPlMax];
        int bad = 0;
        const int n = PlParse(g_plBuf, got, ids, kPlMax, &bad);
        PlUnion(g_plIds, &g_plN, ids, n);
        PlFromOf(g_plBuf, got, g_plFrom);
        g_plPartial = g_plPartial || PlPartialIn(g_plBuf, got);
        if (bad) PlDrop(kPlSinceNew);
    }
    for (const PlPend* p = g_plPend; p; p = p->next) {
        if (strcmp(p->key, key)) continue;
        PlUnion(g_plIds, &g_plN, p->ids, p->n);
        PlOwe(g_plFrom, p->from);
        g_plPartial = g_plPartial || p->partial;
    }
}
// mutant: ["an empty list is whole", "&& !g_plN) g_plPartial = true;", "&& !g_plN) (void)0;"]
// mutant: ["no file is whole", "g_plPartial = !g_plBlind;", "g_plPartial = false;"]
// mutant: ["the partial line is not read", "g_plPartial = g_plPartial || PlPartialIn(buf, got);", ";"]
static void PlLoad(const char* key) {
    PlLoadFile(key);
    PlMergeAdds(key);
    if (!g_plBlind && !g_plFrom[0] && !g_plN) g_plPartial = true;
}
// One append, begun with CRLF: a line torn earlier cannot swallow the first entry. false = not on disk.
// mutant: ["an append does not start its own line", "\"\\r\\n%s\", partial", "\"%s\", partial"]
// mutant: ["the .add loses the debt", "if (ok && from[0]) {\n        len", "if (false) {\n        len"]
// mutant: ["a failed append is forgotten", "p->next = g_plPend, g_plPend = p;", "free(p); return;"]
// mutant: ["pending is never retried", "    PlRetryPend();\n", ""]
// mutant: ["a written pending entry stays", "*at = p->next, free(p);", "at = &p->next;"]
// mutant: ["the .add loses partial", "partial ? \"# partial\\r\\n\" : \"\"", "partial && !partial ? \"# partial\\r\\n\" : \"\""]
static bool PlAppend(const char* key, const u64* ids, int n, const char* from, bool partial) {
    wchar_t path[MAX_PATH];
    if (g_plTestBase ? !PlPathIn(g_plTestBase, key, path) : !PlPath(key, path)) return false;
    if (wcslen(path) + 4 >= MAX_PATH) return false;
    wcscat_s(path, L".add");
    HANDLE h = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ, NULL, OPEN_ALWAYS, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    char line[128];
    DWORD w;
    int len = SFmt(line, "\r\n%s", partial ? "# partial\r\n" : "");
    BOOL ok = len > 0 && WriteFile(h, line, (DWORD)len, &w, NULL);
    if (ok && from[0]) {
        len = SFmt(line, "# from %s\r\n", from);
        ok = len > 0 && WriteFile(h, line, (DWORD)len, &w, NULL);
    }
    for (int i = 0; ok && i < n; i++) {
        len = SFmt(line, "%llu\r\n", ids[i]);
        ok = len > 0 && WriteFile(h, line, (DWORD)len, &w, NULL);
    }
    ok = ok && FlushFileBuffers(h);
    CloseHandle(h);
    return ok != 0;
}
static void PlKeepAdds(const u64* ids, int n, const char* from = "", bool partial = false) {
    if (PlAppend(g_plKey, ids, n, from, partial)) return;
    Log("played: %s: households not kept yet (%lu), tried again", g_plKey, GetLastError());
    PlPend* p = g_plPend;
    while (p && strcmp(p->key, g_plKey)) p = p->next;
    if (!p) {
        p = (PlPend*)calloc(1, sizeof(PlPend));
        if (!p) return;
        SCpy(p->key, g_plKey);
        p->next = g_plPend, g_plPend = p;
    }
    PlUnion(p->ids, &p->n, ids, n);
    partial = partial || p->n == kPlMax;  // cut, or too full to tell
    if (from[0]) SCpy(p->from, from);
    p->partial = p->partial || partial;
}
static void PlRetryPend() {
    for (PlPend** at = &g_plPend; *at;) {
        PlPend* p = *at;
        if (PlAppend(p->key, p->ids, p->n, p->from, p->partial)) *at = p->next, free(p);
        else at = &p->next;
    }
}

// mutant: ["an unread file is written over", "if (g_plBlind) { Log(", "if (false) { Log("]
// mutant: ["partial is not saved", "if (ok && g_plPartial) {", "if (false) {"]
// mutant: ["whole ignores partial", "&& !g_plPartial;", ";"]
static bool PlSave() {
    wchar_t path[MAX_PATH], tmp[MAX_PATH];
    if (g_plBlind) { Log("played: %s: not written, the file could not be read", g_plKey); return false; }
    if ((g_plTestBase ? !PlPathIn(g_plTestBase, g_plKey, path) : !PlPath(g_plKey, path)) || !PathFmt(tmp, L"%s.tmp", path)) { Log("played: %s: no path, not written", g_plKey); return false; }
    HANDLE h = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) { Log("played: %s: cannot write (%lu)", g_plKey, GetLastError()); return false; }
    SYSTEMTIME st;
    GetSystemTime(&st);
    char line[256];
    DWORD w;
    int n = SFmt(line, "# ts3native played households (ts3fixes save cleanup, docs/14 section 8.6). One household id per line.\r\n"
                            "# Not part of the save: deleting this file only forgets which households were played.\r\n");
    BOOL ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    n = SFmt(line, "# save %s\r\n# world %s\r\n# written %04u-%02u-%02u %02u:%02u UTC\r\n", g_plKey, g_plWorld, st.wYear, st.wMonth, st.wDay,
                  st.wHour, st.wMinute);
    ok = ok && n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    if (ok && g_plStone) {
        n = SFmt(line, "# stone %llu\r\n", g_plStone);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    if (ok && g_plPartial) {
        n = SFmt(line, "# partial\r\n");
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    if (ok && g_plFrom[0]) {
        n = SFmt(line, "# from %s\r\n", g_plFrom);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    for (int i = 0; ok && i < g_plOwnN; i++) {
        n = SFmt(line, "# own %llu\r\n", g_plOwn[i]);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    if (ok && g_plOwnNhd) {
        n = SFmt(line, "# ownnhd %llu\r\n", g_plOwnNhd);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    ok = ok && RowWrite(h);
    for (int i = 0; ok && i < g_plN; i++) {
        n = SFmt(line, "%llu\r\n", g_plIds[i]);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    if (ok && g_plSealNhd) {
        n = SFmt(line, "# sealnhd %llu\r\n", g_plSealNhd);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    if (ok && g_plSeal) {  // last: a file cut short loses it
        n = SFmt(line, "# seal %llu\r\n", g_plSeal);
        ok = n > 0 && WriteFile(h, line, (DWORD)n, &w, NULL);
    }
    ok = ok && FlushFileBuffers(h);  // on disk before it replaces the old file
    CloseHandle(h);
    if (!ok || !MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING)) { Log("played: %s: write failed (%lu)", g_plKey, GetLastError()); DeleteFileW(tmp); return false; }
    return true;
}

// Read the unread file again; what memory got meanwhile is added to it.
// mutant: ["a late read drops the new ids", "g_plIds[g_plN++] = ids[i];", ";"]
static void PlRetry() {
    static u64 ids[kPlMax], own[kPlOwnMax];
    const int n = g_plN, ownN = g_plOwnN;
    const bool partial = g_plPartial;
    const u64 stone = g_plStone, seal = g_plSeal, sealNhd = g_plSealNhd, ownNhd = g_plOwnNhd;
    memcpy(ids, g_plIds, sizeof(u64) * n);
    memcpy(own, g_plOwn, sizeof(u64) * ownN);
    PlLoad(g_plKey);
    g_plPartial = g_plPartial || partial;
    for (int i = 0; i < n; i++) {
        if (PlHas(g_plIds, g_plN, ids[i])) continue;
        if (g_plN < kPlMax) g_plIds[g_plN++] = ids[i];
        else PlDrop(kPlSinceNew);
    }
    if (stone) g_plStone = stone;
    if (seal) g_plSeal = seal, g_plSealNhd = sealNhd;
    if (ownN || ownNhd) memcpy(g_plOwn, own, sizeof(u64) * ownN), g_plOwnN = ownN, g_plOwnNhd = ownNhd;
    if (!g_plBlind && (n || stone || seal || ownN || ownNhd)) PlSave();
}

// Add the households (and the stone lot) of the file a Save As could not read. Unreadable or gone: tried again at the next line.
// mutant: ["the owed file is never read", "if (!any) return;", "if (had >= 0) return;"]
// mutant: ["a chain of owed files stops at the first", "PlFromOf(g_plBuf, got, next);  // it may owe one too", ";"]
// mutant: ["the old .add is not owed", "part < 2", "part < 1"]
// mutant: ["owed files may loop", "++g_plHops < 16 ? next : \"\"", "next"]
static void PlFromMerge() {
    static u64 ids[kPlMax];
    char next[104] = {0};
    const int had = g_plN;
    bool any = false, main = false;
    for (int part = 0; part < 2; part++) {  // the file, then what it could not take
        DWORD got = 0;
        const DWORD e = PlRead(g_plFrom, &got, part ? L".add" : L"");
        if (e == ERROR_FILE_NOT_FOUND) continue;
        if (e) return;
        any = true, main = main || !part;
        int bad = 0;
        const int n = PlParse(g_plBuf, got, ids, kPlMax, &bad), before = g_plN;
        PlUnion(g_plIds, &g_plN, ids, n);
        if (bad || (g_plN == kPlMax && before < kPlMax)) PlDrop(kPlSinceNew);
        if (!g_plStone) g_plStone = PlStoneOf(g_plBuf, got);
        PlFromOf(g_plBuf, got, next);  // it may owe one too
        // its own set was partial (marked, no file, or no id)
        if (PlPartialIn(g_plBuf, got) || (!part && !n && !next[0])) g_plPartial = true;
    }
    if (!any) return;
    if (!main) g_plPartial = true;
    Log("played: %s: %d households added from %s, unreadable at Save As", g_plKey, g_plN - had, g_plFrom);
    if (next[0] && g_plHops >= 15) g_plPartial = true;  // the chain is cut here
    SCpy(g_plFrom, ++g_plHops < 16 ? next : "");
    PlSave();
}

// "<key> <world>" -> g_plKey / g_plWorld; false for a bad key.
static bool PlKeyWorld(const char* arg) {
    char key[104] = {0};
    const char* sp = strchr(arg, ' ');
    const size_t kn = sp ? (size_t)(sp - arg) : strlen(arg);
    if (kn >= sizeof(key)) return false;
    memcpy(key, arg, kn);
    if (!PlKeyOk(key)) return false;
    SCpy(g_plKey, key);
    strncpy_s(g_plWorld, sp ? sp + 1 : "?", _TRUNCATE);
    return true;
}

// ts3fixes sends "unsaved_<world>" for a game that has no save yet: kept in memory only, written at the first save (saveas).
static bool PlUnsaved(const char* key) { return !strncmp(key, "unsaved_", 8); }

static bool g_plLostLine;  // the last line was a lost-list one: its answer needs no open played file

static u8 PlLostLine(const char* s, const wchar_t* base) {
    u64 id;
    if (!strncmp(s, "lostadd ", 8) && PlParseId(s + 8, s + strlen(s), &id)) return LsAdd(id);
    if (!strncmp(s, "lostdel ", 8) && PlParseId(s + 8, s + strlen(s), &id)) { LsDel(id); return 1; }
    if (!strncmp(s, "lostis ", 7) && PlParseId(s + 7, s + strlen(s), &id)) return PlHas(g_ls, g_lsN, id);
    if (!strcmp(s, "lostany")) return g_lsN > 0;
    if (!strncmp(s, "lostprobe ", 10) && PlKeyOk(s + 10)) return LsProbe(base, s + 10);
    if (!strncmp(s, "lostload 1 ", 11)) return 1;  // travel or town move: the list in memory is the right one
    if (!strncmp(s, "lostload 0 ", 11) && PlKeyOk(s + 11)) {
        const bool ok = LsRead(base, s + 11, PlLoadedMark(kPlForLost));
        Log("lost: %s: %d Sims on the list%s", s + 11, g_lsN, ok ? "" : ", FILE DAMAGED (kept on disk, nothing read)");
        return ok;
    }
    if (!strncmp(s, "lostsave ", 9) && PlKeyOk(s + 9)) {
        const u64 mark = ClSavedMark();
        const bool ok = mark ? LsWrite(base, s + 9, mark) : g_lsN == 0;
        if (g_lsN || !ok) Log("lost: %s: %d Sims, save mark %016llX, %s", s + 9, g_lsN, mark, ok ? "written" : "NOT written");
        return ok;
    }
    Log("lost: unknown line '%s'", s);
    return 0;
}

// One "played: ..." line (prefix already cut).
// mutant: ["a rejected line keeps the last answer", "g_plAnswer = 0;  // unknown", "(void)0;  //"]
// mutant: ["an add kept aside loses partial", "PlKeepAdds(&id, 1, g_plFrom, g_plPartial);", "PlKeepAdds(&id, 1);"]
// mutant: ["the stamp is the clock alone", "g_plSealNhd && PlLoadedMark(kPlForSeal) == g_plSealNhd", "true"]
// mutant: ["a missing mark matches a missing mark", "g_plSeal == id && g_plSealNhd &&", "g_plSeal == id &&"]
// mutant: ["a new send keeps the cut one", "g_plOwnNewN = 0, g_plOwnOver = false;\n    } else if (!strncmp(s, \"ownput", ";\n    } else if (!strncmp(s, \"ownput"]
// mutant: ["an open keeps the cut list", "g_plOwnNewN = 0, g_plOwnOver = false;  // a list", ";  // a list"]
static void PlLine(const char* s) {
    u64 id;
    g_plAnswer = 0;  // unknown or rejected: never the answer to the line before
    g_plLostLine = !strncmp(s, "lost", 4);
    if (g_plLostLine) {
        wchar_t base[MAX_PATH];
        UserSims3Dir(base);
        g_plAnswer = PlLostLine(s, base);
        return;
    }
    PlRetryPend();
    if (g_plBlind && g_plOpen) PlRetry();  // a brief lock is usually gone by the next line
    if (g_plFrom[0] && !g_plBlind && g_plOpen) PlFromMerge();
    if (!strncmp(s, "row", 3)) { g_plAnswer = RowLine(s); return; }  // after the retry: an unread file has no rows to give yet
    if (!strncmp(s, "open ", 5)) {
        char old[104];
        SCpy(old, g_plKey);
        if (!PlKeyWorld(s + 5)) { g_plOpen = false; g_plAnswer = 0; Log("played: bad key in '%s'", s); return; }
        if (PlUnsaved(g_plKey) || strcmp(old, g_plKey)) memset(g_plLoadMark, 0, sizeof(g_plLoadMark));  // left from another load
        if (PlUnsaved(g_plKey)) { g_plBlind = g_plPartial = false; g_plFrom[0] = 0; g_plN = 0; g_plStone = 0; g_plSeal = g_plSealNhd = 0; g_plOwnN = 0; g_plOwnNhd = 0; g_rowSavedN = 0; Log("played: %s: game not saved yet, set kept in memory until the first save", g_plKey); }
        else PlLoad(g_plKey);
        g_plOpen = true;
        g_plAnswer = 1;
        g_plOwnNewN = 0, g_plOwnOver = false;  // a list cut off in the game before
    } else if (!strncmp(s, "saveas ", 7)) {
        char old[104];
        SCpy(old, g_plKey);
        if (!PlKeyWorld(s + 7)) { Log("played: bad key in '%s'", s); return; }
        if (!g_plOpen) { PlLoad(g_plKey); g_plOpen = true; }  // nothing open yet: read what the new key already holds
        else {
            PlMoved(old);
            if (!PlSave()) PlKeepAdds(g_plIds, g_plN, g_plFrom, g_plPartial);
            Log("played: %d households copied from %s to %s", g_plN, old, g_plKey);
        }
        g_plAnswer = 1;
    } else if (!strncmp(s, "add ", 4) && PlParseId(s + 4, s + strlen(s), &id)) {
        if (!g_plOpen || PlHas(g_plIds, g_plN, id)) return;
        if (g_plN >= kPlMax) {
            Log("played: %s full (%d), %llu not added", g_plKey, kPlMax, id);
            PlDrop(kPlSinceNew);
            if (!PlUnsaved(g_plKey)) PlSave();
            return;
        }
        g_plIds[g_plN++] = id;
        if (!PlUnsaved(g_plKey) && !PlSave()) PlKeepAdds(&id, 1, g_plFrom, g_plPartial);
        Log("played: added hh=%llu to %s (%d played)", id, g_plKey, g_plN);
    } else if (!strcmp(s, "whole")) {  // 1 = the set lacks no file's households: a cleanup may trust a "no"
        g_plAnswer = g_plOpen && !g_plBlind && !g_plFrom[0] && !g_plPartial;
    } else if (!strncmp(s, "seal ", 5) && PlParseId(s + 5, s + strlen(s), &id)) {
        if (!g_plOpen) return;
        g_plSeal = id;
        g_plSealNhd = ClSavedMark();
        if (!PlUnsaved(g_plKey)) PlSave();
    } else if (!strncmp(s, "sealis ", 7) && PlParseId(s + 7, s + strlen(s), &id)) {
        // the mark is asked only at the right clock: a wrong one leaves it for the next question
        g_plAnswer = g_plOpen && g_plSeal == id && g_plSealNhd && PlLoadedMark(kPlForSeal) == g_plSealNhd ? 1 : 0;
    } else if (!strncmp(s, "stone ", 6) && PlParseId(s + 6, s + strlen(s), &id)) {
        if (!g_plOpen || g_plStone == id) return;
        g_plStone = id;
        if (!PlUnsaved(g_plKey)) PlSave();
        Log("played: stone lot 0x%016llX recorded for %s", id, g_plKey);
    } else if (!strncmp(s, "stoneis ", 8) && PlParseId(s + 8, s + strlen(s), &id)) {
        g_plAnswer = g_plOpen && g_plStone == id ? 1 : 0;
    } else if (!strcmp(s, "ownbegin")) {  // a half-sent list from an earlier save is dropped
        g_plOwnNewN = 0, g_plOwnOver = false;
    } else if (!strncmp(s, "ownput ", 7) && PlParseId(s + 7, s + strlen(s), &id)) {
        if (g_plOwnNewN < kPlOwnMax) g_plOwnNew[g_plOwnNewN++] = id;
        else g_plOwnOver = true;
    } else if (!strcmp(s, "ownend")) {
        const u64 mark = ClSavedMark();
        if (mark) {
            memcpy(g_plOwn, g_plOwnNew, sizeof(u64) * g_plOwnNewN);
            g_plOwnN = g_plOwnNewN;
            g_plOwnNhd = g_plOwnOver ? 0 : mark;  // a cut list must not pass for a whole one: the next load treats it as missing
            if (g_plOwnOver) Log("played: over %d household things on foreign lots, the list does not count as whole", kPlOwnMax);
            if (g_plOpen && !PlUnsaved(g_plKey)) PlSave();
        } else Log("played: no save file written (travel save, or the file cannot be read): the stored list of household things stays");
        g_plOwnNewN = 0;
        g_plOwnOver = false;
    } else if (!strncmp(s, "ownhas ", 7) && PlParseId(s + 7, s + strlen(s), &id)) {
        g_plAnswer = g_plOpen && PlHas(g_plOwn, g_plOwnN, id) ? 1 : 0;
    } else if (!strcmp(s, "ownany")) {
        g_plAnswer = g_plOpen && g_plOwnN > 0 ? 1 : 0;
    } else if (!strcmp(s, "ownsame")) {
        const u64 mark = PlLoadedMark(kPlForOwn);  // asked in every case: it uses up the noted path
        g_plAnswer = g_plOpen && mark != 0 && g_plOwnNhd == mark ? 1 : 0;
    } else if (!strncmp(s, "ask ", 4) && PlParseId(s + 4, s + strlen(s), &id)) {
        g_plAnswer = g_plOpen && PlHas(g_plIds, g_plN, id) ? 1 : 0;
    } else
        Log("played: unknown line '%s'", s);
}

static u8 PlAnswer() { return g_plOpen || g_plLostLine ? g_plAnswer : 0; }
