// TestRetired ([Cleanup] RetiredModules, retired.cpp, docs/1025). Included by selftest.cpp. Offline: a temp folder tree stands
// in for Game\Bin and Documents\...\The Sims 3; kernel32.dll stands in for an already loaded retired asi.

static bool RtWrite(const wchar_t* path, const char* data, size_t n) {
    HANDLE f = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    DWORD w = 0;
    const bool ok = WriteFile(f, data, (DWORD)n, &w, NULL) && w == n;
    CloseHandle(f);
    return ok;
}
static bool RtRead(const wchar_t* path, char* out, size_t cap, DWORD* got) {
    HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, NULL);
    if (f == INVALID_HANDLE_VALUE) return false;
    const bool ok = ReadFile(f, out, (DWORD)cap, got, NULL) != 0;
    CloseHandle(f);
    return ok;
}
static bool RtExists(const wchar_t* path) { return GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES; }
static bool RtHasContent(const wchar_t* path, const char* data) {
    char b[64] = {0};
    DWORD got = 0;
    return RtRead(path, b, sizeof(b), &got) && got == strlen(data) && !memcmp(b, data, got);
}
static void RtShaOf(const char* data, size_t n, char out[65]) {
    RmSha s;
    RmShaInit(s);
    RmShaAdd(s, (const u8*)data, n);
    RmShaHex(s, out);
}

static void RtRmTree(const wchar_t* dir) {  // our own temp tree only
    wchar_t pat[MAX_PATH];
    swprintf_s(pat, L"%s\\*", dir);
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(pat, &fd);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            wchar_t f[MAX_PATH];
            if (!wcscmp(fd.cFileName, L".") || !wcscmp(fd.cFileName, L"..")) continue;
            swprintf_s(f, L"%s\\%s", dir, fd.cFileName);
            if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) RtRmTree(f);
            else DeleteFileW(f);
        } while (FindNextFileW(h, &fd));
        FindClose(h);
    }
    RemoveDirectoryW(dir);
}

static void TestRetired() {
    // 1. SHA-256 known answers, across the padding edges (55 / 56 / 64 bytes) and several blocks
    char h[65];
    RtShaOf("", 0, h);
    assert(!strcmp(h, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"));
    RtShaOf("abc", 3, h);
    assert(!strcmp(h, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
    const char* two = "abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq";  // 56 bytes: the length spills into a second block
    RtShaOf(two, 56, h);
    assert(!strcmp(h, "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"));
    static char million[1000000];
    memset(million, 'a', sizeof(million));
    RtShaOf(million, sizeof(million), h);
    assert(!strcmp(h, "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0"));
    RmSha s;  // fed in odd pieces = the same answer
    RmShaInit(s);
    for (size_t i = 0; i < 56; i += 7) RmShaAdd(s, (const u8*)two + i, 7);
    RmShaHex(s, h);
    assert(!strcmp(h, "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"));

    // fixture tree
    wchar_t root[MAX_PATH], bin[MAX_PATH], user[MAX_PATH], pk[MAX_PATH], tmp[MAX_PATH], p[MAX_PATH], q[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp);
    swprintf_s(root, L"%sts3n-retired-%lu", tmp, GetCurrentProcessId());
    swprintf_s(bin, L"%s\\Bin", root);
    swprintf_s(user, L"%s\\User", root);
    swprintf_s(pk, L"%s\\Mods\\Packages\\CC\\deep", user);
    assert(RmMakeDirs(bin) && RmMakeDirs(pk));
    char shaOld[65], shaNew[65], shaPkg[65];
    RtShaOf("old-v1", 6, shaOld);
    RtShaOf("old-v2", 6, shaNew);
    RtShaOf("pkg-v1", 6, shaPkg);
    const RmEntry list[] = {{L"retired.asi", RM_BIN, {shaOld, shaNew, NULL}},
                            {L"edited.asi", RM_BIN, {shaOld, NULL}},
                            {L"kernel32.dll", RM_BIN, {shaOld, NULL}},  // stands in for a loaded retired module
                            {L"ts3native.asi", RM_BIN, {shaOld, NULL}},  // never ours
                            {L"retired.package", RM_PKG, {shaPkg, NULL}},
                            {L"unlisted-version.package", RM_PKG, {shaPkg, NULL}},
                            {NULL, 0, {NULL}}};
    const wchar_t* date = L"2026-12-17";
    RetiredCounters c = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    swprintf_s(p, L"%s\\retired.asi", bin);                       RtWrite(p, "old-v2", 6);  // second released version
    swprintf_s(p, L"%s\\edited.asi", bin);                        RtWrite(p, "player edit", 11);
    swprintf_s(p, L"%s\\kernel32.dll", bin);                      RtWrite(p, "old-v1", 6);
    swprintf_s(p, L"%s\\ts3native.asi", bin);                     RtWrite(p, "old-v1", 6);
    swprintf_s(p, L"%s\\other.asi", bin);                         RtWrite(p, "old-v1", 6);  // same bytes, not listed
    swprintf_s(p, L"%s\\Mods\\Packages\\CC\\deep\\Retired.PACKAGE", user);  RtWrite(p, "pkg-v1", 6);  // name case differs
    swprintf_s(p, L"%s\\Mods\\Packages\\unlisted-version.package", user);    RtWrite(p, "pkg-other", 9);
    swprintf_s(p, L"%s\\Mods\\Packages\\someones-cc.package", user);         RtWrite(p, "pkg-v1", 6);

    // 2. one pass: matching hash moved (bin, packages in a subfolder, loaded module), unknown hash kept, unlisted and our own untouched
    const int n = RmRun(list, bin, user, date, L"", c);
    assert(n == 3 && c.listed == 6 && c.moved == 3 && c.kept == 2 && c.failed == 0 && c.renamed == 0 && c.restartNeeded == 1 && c.manifestSkip == 0);
    swprintf_s(p, L"%s\\retired.asi", bin);                       assert(!RtExists(p));
    swprintf_s(q, L"%s\\Mods\\ts3modernization-retired\\%s\\bin\\retired.asi", user, date);  assert(RtHasContent(q, "old-v2"));
    swprintf_s(p, L"%s\\kernel32.dll", bin);                      assert(!RtExists(p));
    swprintf_s(q, L"%s\\Mods\\ts3modernization-retired\\%s\\bin\\kernel32.dll", user, date); assert(RtHasContent(q, "old-v1"));
    swprintf_s(p, L"%s\\Mods\\Packages\\CC\\deep\\Retired.PACKAGE", user);  assert(!RtExists(p));
    swprintf_s(q, L"%s\\Mods\\ts3modernization-retired\\%s\\packages\\CC\\deep\\Retired.PACKAGE", user, date); assert(RtHasContent(q, "pkg-v1"));
    swprintf_s(p, L"%s\\edited.asi", bin);                        assert(RtHasContent(p, "player edit"));
    swprintf_s(p, L"%s\\ts3native.asi", bin);                     assert(RtHasContent(p, "old-v1"));
    swprintf_s(p, L"%s\\other.asi", bin);                         assert(RtHasContent(p, "old-v1"));
    swprintf_s(p, L"%s\\Mods\\Packages\\unlisted-version.package", user);    assert(RtHasContent(p, "pkg-other"));
    swprintf_s(p, L"%s\\Mods\\Packages\\someones-cc.package", user);         assert(RtHasContent(p, "pkg-v1"));  // same bytes, other name

    // 3. a second pass finds nothing new (the moved files are gone), the kept ones stay kept
    RetiredCounters c2 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(list, bin, user, date, L"", c2) == 0 && c2.moved == 0 && c2.kept == 2);

    // 4. the same name comes back (an old zip unpacked again): both copies kept, the second as .1
    swprintf_s(p, L"%s\\retired.asi", bin);                       RtWrite(p, "old-v1", 6);
    RetiredCounters c3 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(list, bin, user, date, L"", c3) == 1 && c3.moved == 1);
    swprintf_s(q, L"%s\\Mods\\ts3modernization-retired\\%s\\bin\\retired.asi", user, date);  assert(RtHasContent(q, "old-v2"));
    swprintf_s(q, L"%s\\Mods\\ts3modernization-retired\\%s\\bin\\retired.asi.1", user, date); assert(RtHasContent(q, "old-v1"));

    // 4b. depth and junctions: a retired package 8 folders down is found, 9 down is not; a junction is not followed
    const RmEntry deep[] = {{L"deep8.package", RM_PKG, {shaPkg, NULL}}, {L"deep9.package", RM_PKG, {shaPkg, NULL}}, {L"viajunction.package", RM_PKG, {shaPkg, NULL}}, {NULL, 0, {NULL}}};
    wchar_t d8[MAX_PATH], d9[MAX_PATH], tgt[MAX_PATH], lnk[MAX_PATH];
    swprintf_s(d8, L"%s\\Mods\\Packages\\a\\b\\c\\d\\e\\f\\g\\h", user);
    swprintf_s(d9, L"%s\\i", d8);
    assert(RmMakeDirs(d9));
    swprintf_s(p, L"%s\\deep8.package", d8);                       RtWrite(p, "pkg-v1", 6);
    swprintf_s(q, L"%s\\deep9.package", d9);                       RtWrite(q, "pkg-v1", 6);
    swprintf_s(tgt, L"%s\\JunctionTarget", root);
    assert(RmMakeDirs(tgt));
    wchar_t jp[MAX_PATH];
    swprintf_s(jp, L"%s\\viajunction.package", tgt);                RtWrite(jp, "pkg-v1", 6);
    swprintf_s(lnk, L"%s\\Mods\\Packages\\link", user);
    wchar_t mk[3 * MAX_PATH];
    swprintf_s(mk, L"cmd /c mklink /J \"%s\" \"%s\" >nul", lnk, tgt);
    const bool junction = _wsystem(mk) == 0 && RtExists(lnk);  // no mklink rights: that part is not checked
    RetiredCounters c3b = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(deep, bin, user, date, L"", c3b) == 1 && c3b.moved == 1 && c3b.kept == 0);
    swprintf_s(p, L"%s\\deep8.package", d8);                       assert(!RtExists(p));
    swprintf_s(q, L"%s\\deep9.package", d9);                       assert(RtHasContent(q, "pkg-v1"));
    if (junction) assert(RtHasContent(jp, "pkg-v1"));
    if (junction) RemoveDirectoryW(lnk);  // the junction itself, not its target

    // 5. our own module's file name is refused even when listed with its hash
    const RmEntry selfList[] = {{L"mine.asi", RM_BIN, {shaOld, NULL}}, {NULL, 0, {NULL}}};
    swprintf_s(p, L"%s\\mine.asi", bin);                          RtWrite(p, "old-v1", 6);
    RetiredCounters c4 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(selfList, bin, user, date, L"Mine.ASI", c4) == 0 && RtHasContent(p, "old-v1"));
    assert(RmRun(selfList, bin, user, date, L"", c4) == 1 && !RtExists(p));

    // 6. an installer manifest in Bin owns the cleanup: nothing moves
    const RmEntry one[] = {{L"edited.asi", RM_BIN, {shaOld, NULL}}, {NULL, 0, {NULL}}};
    swprintf_s(p, L"%s\\edited.asi", bin);                        RtWrite(p, "old-v1", 6);
    swprintf_s(q, L"%s\\ts3native.manifest.json", bin);           RtWrite(q, "{}", 2);
    RetiredCounters c5 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(one, bin, user, date, L"", c5) == 0 && c5.manifestSkip == 1 && c5.scanned == 0 && RtHasContent(p, "old-v1"));
    DeleteFileW(q);
    RetiredCounters c5b = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(one, bin, user, date, L"", c5b) == 1 && c5b.manifestSkip == 0);  // without it the same file goes

    // 7. the move cannot be made (a plain file sits where the retired folder must be): renamed in place, never deleted
    const RmEntry blocked[] = {{L"edited.asi", RM_BIN, {shaOld, NULL}}, {NULL, 0, {NULL}}};
    swprintf_s(p, L"%s\\edited.asi", bin);                        RtWrite(p, "old-v1", 6);
    wchar_t other[MAX_PATH];
    swprintf_s(other, L"%s\\Mods\\ts3modernization-retired\\2099-01-01", user);
    RtWrite(other, "x", 1);  // dest for date 2099-01-01 is this file: its folder cannot be made
    RetiredCounters c6 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    assert(RmRun(blocked, bin, user, L"2099-01-01", L"", c6) == 1 && c6.renamed == 1 && c6.moved == 0 && c6.failed == 0);
    swprintf_s(q, L"%s\\edited.asi.retired-2099-01-01", bin);     assert(RtHasContent(q, "old-v1"));
    swprintf_s(p, L"%s\\edited.asi", bin);                        assert(!RtExists(p));

    // 8. missing folders and an empty Documents path: nothing found, nothing created, no crash
    RetiredCounters c7 = {RM_VERSION, 1, 0, 0, 0, 0, 0, 0, 0, 0};
    swprintf_s(p, L"%s\\nope", root);
    swprintf_s(q, L"%s\\nope2", root);
    assert(RmRun(list, p, q, date, L"", c7) == 0 && c7.scanned == 0 && !RtExists(p) && !RtExists(q));
    assert(RmRun(list, L"", L"", date, L"", c7) == 0);
    const RmEntry none[] = {{NULL, 0, {NULL}}};
    assert(RmRun(none, bin, user, date, L"", c7) == 0);
    assert(RmRun(kRm, bin, user, date, L"", c7) >= 0);  // the shipped table runs clean on the fixture (no entry matches a fixture file)

    // 9. the switch gate: [Cleanup] RetiredModules=0 leaves a listed file alone and reads back enabled = 0
    swprintf_s(p, L"%s\\retired.asi", bin);                       RtWrite(p, "old-v1", 6);
    wchar_t iniPath[MAX_PATH];
    swprintf_s(iniPath, L"%s\\ts3native.ini", bin);
    WritePrivateProfileStringW(L"Cleanup", L"RetiredModules", L"0", iniPath);
    ts3native_retired.enabled = 1;
    ApplyRetiredCleanup(iniPath, NULL);
    assert(ts3native_retired.enabled == 0 && RtHasContent(p, "old-v1"));
    assert(GetPrivateProfileIntW(L"Cleanup", L"RetiredModules", 1, L"nope.ini") == 1);  // missing key = on

    RtRmTree(root);
    printf("selftest retired: ok\n");
}
