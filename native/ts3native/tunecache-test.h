// TestTuneCache ([TuneCache], docs/2300): the signature changes with what the cache depends on, and with nothing else.
struct TcxDb {
    void** vt;
    const wchar_t* path;
    DWORD keys[3][4];
    LONG n;
};
static LONG __fastcall TcxKeys(TcxDb* db, void*, void*, TcaFilter* filter) {
    for (LONG i = 0; i < db->n; i++) assert(!filter->Takes(db->keys[i]));
    return 0;
}
static const wchar_t* __fastcall TcxPath(TcxDb* db, void*) { return db->path; }
static void TestTuneCache() {
    void* vt[16] = {};
    vt[0x30 / 4] = (void*)TcxKeys, vt[0x28 / 4] = (void*)TcxPath;
    wchar_t dir[MAX_PATH], file[MAX_PATH];
    assert(GetTempPathW(MAX_PATH, dir) && GetTempFileNameW(dir, L"tca", 0, file));
    TcxDb a = {vt, file, {{1, 2, 0x0333406C, 0}, {3, 4, 0x03B33DDF, 0}}, 2};
    TcxDb b = {vt, L"no such file", {{5, 6, 0x073FAA07, 0}}, 1};
    TcxDb pictures = {vt, file, {{7, 8, 0x00B2D882, 0}}, 1};
    LONG used = 0;
    const auto sign = [&](TcxDb* x, TcxDb* y, TcxDb* z) {
        u8* const dbs[3] = {(u8*)x, (u8*)y, (u8*)z};
        used = 0;
        return TcaPackages(dbs, z ? 3 : y ? 2 : 1, TcaTuning, &used);
    };
    const u64 h = sign(&a, &b, nullptr);
    assert(used == 2 && h == sign(&a, &b, nullptr));
    assert(h == sign(&a, &pictures, &b) && used == 2);  // a package without tuning does not count
    assert(h != sign(&b, &a, nullptr));                 // the first package wins: the order counts
    assert(h != sign(&a, nullptr, nullptr));
    std::swap(a.keys[0][0], a.keys[1][0]);
    assert(h != sign(&a, &b, nullptr));  // other keys
    std::swap(a.keys[0][0], a.keys[1][0]);
    const HANDLE f = CreateFileW(file, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    DWORD wrote;
    assert(f != INVALID_HANDLE_VALUE && WriteFile(f, "x", 1, &wrote, nullptr) && CloseHandle(f));
    assert(h != sign(&a, &b, nullptr));  // the file changed
    DeleteFileW(file);
    assert(!TcaChecksum(nullptr, nullptr, nullptr, nullptr));  // TuningControl asks first: no cache, EA's code is not called
}
