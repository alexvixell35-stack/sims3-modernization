// Lost-Sim list (docs/handoff/bodiless-sim-keep-1224.md): the Sims a save was written without a body for. ts3fixes rebuilds exactly
// these on a later world load. The list lives in memory, so it survives travel and town move, and is written beside each game save as
//   <Documents>\Electronic Arts\The Sims 3\ts3native\lost\<key>-<mark>.txt     (mark = hash of the written world file, 16 hex)
// "# lost 1", one SimDescription id per line, "# end <count> <check>". A cut or changed file loads nothing and says so; it stays on disk.
// Lines of the [UserDiag] text channel (played.cpp):
//   "played: lostload <keep> <key>"  keep 1 (travel, town move): memory stays. 0: memory = the file of the loaded save, else empty. 0 = damaged
//   "played: lostadd <id>" / "lostdel <id>" / "lostis <id>" / "lostany"
//   "played: lostprobe <key>"        can a list be written
//   "played: lostsave <key>"         after a save that returned true. 0 = the list is not on disk
static const int kLsMax = 1024, kLsKeep = 8;  // ids; files kept per save key
static u64 g_ls[kLsMax];
static int g_lsN;

static u64 LsCheck(const u64* ids, int n) {  // FNV-1a over the id bytes
    u64 h = 14695981039346656037ULL;
    const u8* p = (const u8*)ids;
    for (size_t i = 0; i < (size_t)n * 8; i++) h = (h ^ p[i]) * 1099511628211ULL;
    return h ? h : 1;
}

// File text -> ids; -1 = damaged or cut. The end line must be the last one and end in a newline.
static int LsParse(const char* txt, size_t len, u64* ids, int cap) {
    static const char head[] = "# lost 1\n";
    if (len < sizeof(head) - 1 || memcmp(txt, head, sizeof(head) - 1) || txt[len - 1] != '\n') return -1;
    const char* end = txt + len;
    int n = 0;
    u64 count, check;
    for (const char* s = txt + sizeof(head) - 1; s < end;) {
        const char* e = (const char*)memchr(s, '\n', (size_t)(end - s));
        if (e - s > 6 && !memcmp(s, "# end ", 6)) {
            const char* sp = (const char*)memchr(s + 6, ' ', (size_t)(e - s - 6));
            if (e + 1 != end || !sp) return -1;
            count = 0;  // PlParseId refuses 0, and 0 ids is a valid list
            if (!(sp == s + 7 && s[6] == '0') && !PlParseId(s + 6, sp, &count)) return -1;
            return PlParseId(sp + 1, e, &check) && count == (u64)n && check == LsCheck(ids, n) ? n : -1;
        }
        if (n >= cap || !PlParseId(s, e, &ids[n])) return -1;
        n++;
        s = e + 1;
    }
    return -1;
}

static bool LsPathIn(const wchar_t* base, const char* key, u64 mark, wchar_t* out) {
    wchar_t dir[MAX_PATH];
    out[0] = 0;
    if (!base[0] || !PathFmt(dir, L"%s\\ts3native", base)) return false;  // docs/323: "" would write into the drive root
    CreateDirectoryW(dir, NULL);
    if (!PathFmt(dir, L"%s\\ts3native\\lost", base)) return false;
    CreateDirectoryW(dir, NULL);
    return PathFmt(out, MAX_PATH, L"%s\\%S-%016llX.txt", dir, key, mark);
}

// Drops the oldest files of this key beyond kLsKeep.
static void LsPrune(const wchar_t* base, const char* key) {
    for (;;) {
        wchar_t pat[MAX_PATH], old[MAX_PATH] = {0};
        WIN32_FIND_DATAW f;
        if (!PathFmt(pat, L"%s\\ts3native\\lost\\%S-????????????????.txt", base, key)) return;
        HANDLE h = FindFirstFileW(pat, &f);
        if (h == INVALID_HANDLE_VALUE) return;
        int n = 0;
        FILETIME t = {0xFFFFFFFF, 0x7FFFFFFF};
        do {
            n++;
            if (CompareFileTime(&f.ftLastWriteTime, &t) < 0 && PathFmt(old, L"%s\\ts3native\\lost\\%s", base, f.cFileName)) t = f.ftLastWriteTime;
        } while (FindNextFileW(h, &f));
        FindClose(h);
        if (n <= kLsKeep || !old[0] || !DeleteFileW(old)) return;
    }
}

static bool LsWrite(const wchar_t* base, const char* key, u64 mark) {
    wchar_t path[MAX_PATH], tmp[MAX_PATH];
    if (!LsPathIn(base, key, mark, path) || !PathFmt(tmp, L"%s.tmp", path)) return false;
    static char buf[kLsMax * 24 + 128];
    int n = sprintf_s(buf, "# lost 1\n");
    for (int i = 0; i < g_lsN; i++) n += sprintf_s(buf + n, sizeof(buf) - n, "%llu\n", g_ls[i]);
    n += sprintf_s(buf + n, sizeof(buf) - n, "# end %d %llu\n", g_lsN, LsCheck(g_ls, g_lsN));
    HANDLE h = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD w = 0;
    const BOOL ok = WriteFile(h, buf, (DWORD)n, &w, NULL) && w == (DWORD)n && FlushFileBuffers(h);
    CloseHandle(h);
    if (!ok || !MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING)) { DeleteFileW(tmp); return false; }
    LsPrune(base, key);
    return true;
}

// Memory = the file of (key, mark); no file or mark 0 = empty. false = a file is there and cannot be used.
static bool LsRead(const wchar_t* base, const char* key, u64 mark) {
    g_lsN = 0;
    wchar_t path[MAX_PATH];
    if (!mark || !LsPathIn(base, key, mark, path)) return true;
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    if (h == INVALID_HANDLE_VALUE) return GetLastError() == ERROR_FILE_NOT_FOUND;
    static char buf[kLsMax * 24 + 128];
    DWORD got = 0;
    const BOOL ok = ReadFile(h, buf, sizeof(buf), &got, NULL) && GetFileSize(h, NULL) == got;
    CloseHandle(h);
    const int n = ok ? LsParse(buf, got, g_ls, kLsMax) : -1;
    if (n < 0) return false;
    g_lsN = n;
    return true;
}

static bool LsProbe(const wchar_t* base, const char* key) {
    wchar_t path[MAX_PATH], tmp[MAX_PATH];
    if (!LsPathIn(base, key, 0, path) || !PathFmt(tmp, L"%s.probe", path)) return false;
    HANDLE h = CreateFileW(tmp, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_FLAG_DELETE_ON_CLOSE, NULL);
    if (h == INVALID_HANDLE_VALUE) return false;
    static const BYTE zero[65536] = {};   // more than the largest list: a full disk must not pass
    DWORD done = 0;
    bool ok = WriteFile(h, zero, sizeof(zero), &done, NULL) && done == sizeof(zero) && FlushFileBuffers(h);
    CloseHandle(h);
    return ok;
}

static bool LsAdd(u64 id) {
    if (PlHas(g_ls, g_lsN, id)) return true;
    if (g_lsN >= kLsMax) return false;
    g_ls[g_lsN++] = id;
    return true;
}

static void LsDel(u64 id) {
    for (int i = 0; i < g_lsN; i++)
        if (g_ls[i] == id) { g_ls[i] = g_ls[--g_lsN]; return; }
}
