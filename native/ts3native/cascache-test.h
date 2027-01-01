// TestCasCache ([CasCache], docs/2301): what was written comes back entry for entry; a wrong signature, a cut or changed file does not.
static void TestCasCache() {
    static_assert(sizeof(CscPart) == 64 && offsetof(CscNode, next) == 0x40 && sizeof(CscHead) == 32, "layout of the game's table");
    wchar_t dir[MAX_PATH], path[MAX_PATH];
    assert(GetTempPathW(MAX_PATH, dir) && GetTempFileNameW(dir, L"csc", 0, path));
    CscNode n[3] = {};
    for (DWORD i = 0; i < 3; i++) n[i].part.key[0] = i + 1, n[i].part.key[2] = CSC_PART, n[i].part.data[11] = 7 * i;
    n[1].next = &n[2];
    CscNode* one[1] = {&n[0]};
    CscNode* two[3] = {nullptr, &n[1], nullptr};
    CscTable a = {0, one, 1, 1}, b = {0, two, 3, 2}, none = {0, two, 1, 0};
    CscHead head;
    const auto reads = [&](u64 sign) {
        CscPart* const p = CscRead(path, sign, &head);
        free(p);
        return p != nullptr;
    };
    assert(!reads(5));  // an empty file
    assert(CscWrite(path, 5, &a, &b));
    CscPart* const parts = CscRead(path, 5, &head);
    assert(parts && head.count[0] == 1 && head.count[1] == 2);
    for (int i = 0; i < 3; i++) assert(!memcmp(&parts[i], &n[i].part, sizeof(CscPart)));
    CscTable* const both[2] = {&a, &b};
    std::swap(n[1].part, n[2].part);
    assert(CscOrder(both, parts, head) && !memcmp(&parts[1], &n[1].part, sizeof(CscPart)) && !memcmp(&parts[2], &n[2].part, sizeof(CscPart)));
    b.bucketCount = 2;
    assert(!CscOrder(both, parts, head));  // other slots: left as it is
    b.bucketCount = 3;
    free(parts);
    assert(!reads(6));   // other packages
    assert(!CscWrite(path, 6, &none, &none));   // nothing decoded: the old file stays
    b.count = 3;
    assert(!CscWrite(path, 6, &a, &b));         // the table is not what it says
    assert(reads(5));
    const HANDLE f = CreateFileW(path, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    DWORD wrote;
    SetFilePointer(f, 100, nullptr, FILE_BEGIN);
    assert(WriteFile(f, "x", 1, &wrote, nullptr) && CloseHandle(f));
    assert(!reads(5));   // one byte changed
    b.count = 2;
    assert(CscWrite(path, 5, &a, &b));
    const HANDLE g = CreateFileW(path, GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    SetFilePointer(g, -64, nullptr, FILE_END);
    assert(SetEndOfFile(g) && CloseHandle(g) && !reads(5));  // cut
    DeleteFileW(path);
}
