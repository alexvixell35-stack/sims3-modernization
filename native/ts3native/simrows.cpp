// Per-save rows for ts3fixes (docs/handoff/clouded-sim-rows-1228.md): "<owner> <key> -> up to 8 values" of one world, kept as "# row"
// lines in the played store's file (played.cpp, which includes this file). Two sets: live = what put / remove / get see, saved = what
// the file holds. Only "rowsave" (after a save that worked) copies live to saved, only "rowload" copies saved to live, so a store
// written in the middle of a session never holds rows of a save that was not made. A row belongs to the bytes of one save (its mark).
static const int kRowMax = 200, kRowVals = 8;
struct PlRow { u64 mark, world; char tag[16]; u64 key, n, v[kRowVals]; };  // unused parts are zero: the check covers all of it
static const int kRowWords = sizeof(PlRow) / 8;
static_assert(kRowWords == 14, "PlRow has a gap");
// "# row " + tag + mark, world, key, values and check, each with its space + CRLF
static const int kRowLine = 6 + 15 + (3 + kRowVals + 1) * 21 + 2;
// a store over 256 KB is refused as a whole, by older builds too: ids + things on foreign lots + rows + head and mark lines
static_assert(kPlMax * 22 + kPlOwnMax * 28 + kRowMax * kRowLine + 800 <= 256 * 1024, "a full store would not load");
static PlRow g_rowLive[kRowMax], g_rowSaved[kRowMax], g_rowSel;
static int g_rowLiveN, g_rowSavedN;
static u64 g_rowWorld;
static bool g_rowReady, g_rowFull;

// "<tag> <number>..." -> tag and numbers (0 allowed); the count, -1 = not such a text
// mutant: ["a tag with other characters passes", "if (!((*p >= 'a' && *p <= 'z') || (*p >= '0' && *p <= '9') || *p == '-')) return -1;", ""]
static int RowWords(const char* s, const char* e, char (&tag)[16], u64* out, int max) {
    while (e > s && (e[-1] == '\r' || e[-1] == ' ')) e--;
    const char* t = s;
    while (t < e && *t != ' ') t++;
    if (t == s || t - s >= (ptrdiff_t)sizeof(tag)) return -1;
    for (const char* p = s; p < t; p++)
        if (!((*p >= 'a' && *p <= 'z') || (*p >= '0' && *p <= '9') || *p == '-')) return -1;
    memset(tag, 0, sizeof(tag));
    memcpy(tag, s, t - s);
    int n = 0;
    while (t < e) {
        s = ++t;
        while (t < e && *t != ' ') t++;
        if (n >= max) return -1;
        if (t - s == 1 && *s == '0') out[n] = 0;
        else if (!PlParseId(s, t, &out[n])) return -1;
        n++;
    }
    return n;
}

// mutant: ["another world's row is taken", "r[i].world == world && ", ""]
// mutant: ["another owner's row is taken", " && !strcmp(r[i].tag, tag)", ""]
static int RowFind(const PlRow* r, int n, const char* tag, u64 world, u64 key) {
    for (int i = 0; i < n; i++)
        if (r[i].world == world && r[i].key == key && !strcmp(r[i].tag, tag)) return i;
    return -1;
}

// The "# row" lines of a file text -> the saved set. A damaged, cut or second line is skipped, the other rows stay.
// mutant: ["the check is not compared", "LsCheck((const u64*)&r, kRowWords) != w[c - 1]", "false"]
// mutant: ["a second line for a row is taken", "|| RowFind(g_rowSaved, g_rowSavedN, r.tag, r.world, r.key) >= 0", ""]
// mutant: ["more rows than the limit are read", "no || g_rowSavedN >= kRowMax", "no"]
static void RowParse(const char* txt, size_t len) {
    g_rowSavedN = 0;
    int bad = 0;
    const char* end = txt + len;
    for (const char *s = txt, *e; s < end; s = e < end ? e + 1 : end) {
        e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (!e) e = end;
        if (e - s < 6 || memcmp(s, "# row ", 6)) continue;
        PlRow r = {0};
        u64 w[3 + kRowVals + 1];
        const int c = RowWords(s + 6, e, r.tag, w, _countof(w));
        if (c >= 4) {
            r.mark = w[0], r.world = w[1], r.key = w[2], r.n = (u64)(c - 4);
            memcpy(r.v, w + 3, (size_t)(c - 4) * sizeof(u64));
        }
        const bool no = c < 4 || LsCheck((const u64*)&r, kRowWords) != w[c - 1] || RowFind(g_rowSaved, g_rowSavedN, r.tag, r.world, r.key) >= 0;
        if (no || g_rowSavedN >= kRowMax) { bad++; continue; }
        g_rowSaved[g_rowSavedN++] = r;
    }
    if (bad) Log("rows: %d damaged lines skipped, %d rows read", bad, g_rowSavedN);
}

static bool RowWrite(HANDLE h) {
    for (int i = 0; i < g_rowSavedN; i++) {
        const PlRow& r = g_rowSaved[i];
        char line[kRowLine + 1];
        int n = sprintf_s(line, "# row %s %llu %llu %llu", r.tag, r.mark, r.world, r.key);
        for (u64 k = 0; k < r.n; k++) n += sprintf_s(line + n, sizeof(line) - n, " %llu", r.v[k]);
        n += sprintf_s(line + n, sizeof(line) - n, " %llu\r\n", LsCheck((const u64*)&r, kRowWords));
        DWORD w;
        if (!WriteFile(h, line, (DWORD)n, &w, NULL)) return false;
    }
    return true;
}

// <..>\<name>.sims3\<world>.nhd -> the save's key, as ts3fixes makes it from EA's save name (SaveCleanupCore.PlayedKey)
// mutant: ["any folder counts as a save", "if (e - s < 6 || _wcsnicmp(e - 6, L\".sims3\", 6)) return false;", ""]
static bool RowTarget(const wchar_t* nhd, char (&key)[104]) {
    const wchar_t* e = wcsrchr(nhd, L'\\');
    if (!e) return false;
    const wchar_t* s = e;
    while (s > nhd && s[-1] != L'\\') s--;
    if (e - s < 6 || _wcsnicmp(e - 6, L".sims3", 6)) return false;
    while (iswspace(*s)) s++;
    int n = 0;
    for (; s < e && n < 100; s++) {
        const wchar_t c = *s;
        const bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || (c == '.' && n);
        key[n++] = ok ? (char)c : '_';
    }
    key[n] = 0;
    return PlKeyOk(key);
}

// "rowload <keep> <world file name>", after "open". keep 1 = travel: live stays. keep 0 = a loaded game or a town move: the rows of the
// save that was loaded, none when it has none. Anything else (the caller is not sure) = not ready until the next load.
// mutant: ["a load that is not ready leaves its mark", "const u64 mark = PlLoadedMark(kPlForRows);", "const u64 mark = *s == '0' ? PlLoadedMark(kPlForRows) : 0;"]
// mutant: ["keep is ignored", "if (!keep) {", "{"]
// mutant: ["the mark is not compared", "if (mark && g_rowSaved[i].mark == mark)", ""]
// mutant: ["travel after a load that was not ready is ready", " || (keep && !g_rowReady)", ""]
// mutant: ["an unclear flag counts as a load", "(*s != '0' && *s != '1') || ", "!*s || "]
// mutant: ["no open store is ready", "if (!g_plOpen || g_plBlind", "if (g_plBlind"]
// mutant: ["an unread store is ready", "g_plOpen || g_plBlind || (*s", "g_plOpen || (*s"]
static u8 RowLoad(const char* s) {
    const u64 mark = PlLoadedMark(kPlForRows);  // asked in every case: a mark left over would pass for the next load's
    const bool keep = *s == '1';
    memset(&g_rowSel, 0, sizeof(g_rowSel));
    g_rowFull = false;
    if (!g_plOpen || g_plBlind || (*s != '0' && *s != '1') || s[1] != ' ' || !s[2] || (keep && !g_rowReady)) {
        g_rowReady = false;
        Log("rows: '%s': not ready", s);
        return 0;
    }
    g_rowWorld = 14695981039346656037ULL;
    for (const char* p = s + 2; *p; p++) g_rowWorld = (g_rowWorld ^ (u8)(*p >= 'A' && *p <= 'Z' ? *p + 32 : *p)) * 1099511628211ULL;
    if (!keep) {
        g_rowLiveN = 0;
        for (int i = 0; i < g_rowSavedN; i++)
            if (mark && g_rowSaved[i].mark == mark) g_rowLive[g_rowLiveN++] = g_rowSaved[i];
    }
    g_rowReady = true;
    Log("rows: %s: %d rows (%d in the file, %s)", g_plKey, g_rowLiveN, g_rowSavedN, keep ? "travel" : "load");
    return 1;
}

// "rowsave", after a save that worked and before "ownend". The file's name comes from the file that save wrote, not from the key
// ts3fixes sent last: after Save As that key may still be the old save's, whose file must keep its own rows.
// mutant: ["the name of the written save is ignored", "SCpy(g_plKey, key);", ""]
// mutant: ["an unread file is written over after Save As", "PlMoved(old);", ""]
// mutant: ["a failed save writes", "if (!g_plOpen || !g_rowReady || !mark || !RowTarget(ClSavedPath(), key)) {", "if (!g_plOpen || !g_rowReady) {"]
// mutant: ["rows that were never loaded are written", "|| !g_rowReady || !mark", "|| !mark"]
// mutant: ["the rows keep their old mark", "g_rowSaved[i].mark = mark;", ";"]
static u8 RowSave() {
    char key[104] = {0};
    const u64 mark = ClSavedMark();
    if (!g_plOpen || !g_rowReady || !mark || !RowTarget(ClSavedPath(), key)) {
        Log("rows: NOT written (%s), %d rows stay in memory", !g_plOpen || !g_rowReady ? "not ready" : "no save file written", g_rowLiveN);
        return 0;
    }
    if (_stricmp(key, g_plKey)) {
        Log("rows: the save went to %s, the store follows from %s", key, g_plKey);
        char old[104];
        SCpy(old, g_plKey);
        SCpy(g_plKey, key);
        PlMoved(old);
    }
    memcpy(g_rowSaved, g_rowLive, sizeof(g_rowLive));
    g_rowSavedN = g_rowLiveN;
    for (int i = 0; i < g_rowSavedN; i++) g_rowSaved[i].mark = mark;
    const bool ok = PlSave();
    if (g_rowSavedN || !ok) Log("rows: %s: %d rows, save mark %016llX, %s", g_plKey, g_rowSavedN, mark, ok ? "written" : "NOT written");
    return ok;
}

// The "row..." lines. rowput <owner> <key> <values> / rowdel <owner> <key> (1 = no such row now) / rowget <owner> <key> and
// rowat <owner> <i> (1 = found: PlRowBit reads it)
// mutant: ["no limit", "if (at < 0 && g_rowLiveN >= kRowMax) {", "if (false) {"]
// mutant: ["a full store refuses a row it has", "if (at < 0 && g_rowLiveN >= kRowMax) {", "if (g_rowLiveN >= kRowMax) {"]
// mutant: ["a log line for every refused row", "g_rowFull = true;", ""]
// mutant: ["a row not found leaves the last one readable", "memset(&g_rowSel, 0, sizeof(g_rowSel));  // none", ""]
static u8 RowLine(const char* s) {
    if (!strncmp(s, "rowload ", 8)) return RowLoad(s + 8);
    if (!strcmp(s, "rowsave")) return RowSave();
    memset(&g_rowSel, 0, sizeof(g_rowSel));  // none
    PlRow r = {0};
    u64 w[1 + kRowVals];
    const char* sp = strchr(s, ' ');
    const int c = sp ? RowWords(sp + 1, s + strlen(s), r.tag, w, _countof(w)) : -1;
    if (!g_plOpen || !g_rowReady || c < 1) { Log("rows: '%s' %s", s, c < 1 ? "is no row line" : "before the rows are ready"); return 0; }
    r.world = g_rowWorld, r.key = w[0], r.n = (u64)(c - 1);
    memcpy(r.v, w + 1, (size_t)(c - 1) * sizeof(u64));
    const int at = RowFind(g_rowLive, g_rowLiveN, r.tag, r.world, r.key);
    if (!strncmp(s, "rowput ", 7)) {
        if (at < 0 && g_rowLiveN >= kRowMax) {
            if (!g_rowFull) Log("rows: full (%d), %s %llu and later ones are not kept", kRowMax, r.tag, r.key);
            g_rowFull = true;
            return 0;
        }
        g_rowLive[at < 0 ? g_rowLiveN++ : at] = r;
        return 1;
    }
    if (c != 1) return 0;
    if (!strncmp(s, "rowdel ", 7)) {
        if (at >= 0) g_rowLive[at] = g_rowLive[--g_rowLiveN];
        return 1;
    }
    if (!strncmp(s, "rowget ", 7)) {
        if (at >= 0) g_rowSel = g_rowLive[at];
        return at >= 0;
    }
    if (strncmp(s, "rowat ", 6)) return 0;
    u64 i = r.key;
    for (int k = 0; k < g_rowLiveN; k++)
        if (g_rowLive[k].world == r.world && !strcmp(g_rowLive[k].tag, r.tag) && !i--) { g_rowSel = g_rowLive[k]; return 1; }
    return 0;
}

// Op 6 with low word 1 + field * 64 + bit: one bit of the row chosen last. Field 0 = key, 1 = number of values, 2.. = the values.
static u8 PlRowBit(DWORD i) {
    return i < (2 + kRowVals) * 64 ? (u8)((&g_rowSel.key)[i / 64] >> (i % 64) & 1) : 0;
}
