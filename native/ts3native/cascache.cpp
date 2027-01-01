// [CasCache] (2027-01-01): the table of all clothes, hair and accessories is kept between starts. docs/2301.
//
// CASPartCacheService::Init (0x5AEDF0) runs once per session, at the first world load or Create a Sim. It opens and decodes every part in
// every package (7,279 parts, 3 s, on the test PC), because the part lists that EA ships in its packages are empty and the game keeps none of
// its own for these parts. [disassembly, memory of a running game]
// Here: after that work both tables go into <user folder>\ts3native\casparts.bin; the next session reads them back when the signature is the
// same: every package that holds parts (path, size, time, keys, order; tunecache.cpp) and the installed packs. Anything else: the game's way.
static const DWORD CSC_INIT = TS3A(0x005AEDF0), CSC_CLEAR = TS3A(0x005A3BA0), CSC_ADD = TS3A(0x005A4270), CSC_PACKS = TS3A(0x011CDDE4);
static const u8 CSC_INIT_WAS[6] = {0x83, 0xEC, 0x18, 0x56, 0x8B, 0xF1};
static const DWORD CSC_PART = 0x034AEECB, CSC_MAGIC = 0x32505343;  // "CSP2": change it with the layout
typedef void(__thiscall* CscInitFn)(u8* svc);
static CscInitFn g_cscInit;

struct CscPart {  // the first 64 bytes of a table entry: key, then flags, a number and two more keys; no pointers
    DWORD key[4], data[12];
};
struct CscNode {
    CscPart part;
    CscNode* next;
};
struct CscTable {  // at +0x28 (listed parts) and +0x50 (all others) of the service
    DWORD vt;
    CscNode** buckets;
    DWORD bucketCount, count;
};
struct CscHead {
    DWORD magic, count[2], slots;
    u64 sign, sum;
};
static bool CscIsPart(DWORD type) { return type == CSC_PART; }
static DWORD CscSlots(const CscTable* a, const CscTable* b) { return a->bucketCount * 65599 + b->bucketCount; }
// EA's add puts an entry in front of its slot. With the same number of slots the same entries are in each slot: give them the old order.
static bool CscOrder(CscTable* const* tables, const CscPart* parts, const CscHead& head) {
    if (CscSlots(tables[0], tables[1]) != head.slots) return false;
    for (int t = 0; t < 2; t++)
        if (tables[t]->count != head.count[t]) return false;
    for (int t = 0; t < 2; t++)
        for (DWORD i = 0; i < tables[t]->bucketCount; i++)
            for (CscNode* p = tables[t]->buckets[i]; p; p = p->next) p->part = *parts++;
    return true;
}
static u64 CscSum(const CscPart* p, size_t n) {
    u64 h = 14695981039346656037ull;
    for (const DWORD *d = (const DWORD*)p, *end = (const DWORD*)(p + n); d < end; d++) h = Fnv(h, *d);
    return h;
}
static CscPart* CscRead(const wchar_t* path, u64 sign, CscHead* head) {  // free() it; null = no such table
    const HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return nullptr;
    DWORD got = 0;
    LARGE_INTEGER size = {};
    const bool ok = GetFileSizeEx(f, &size) && ReadFile(f, head, sizeof(*head), &got, nullptr) && got == sizeof(*head) &&
              head->magic == CSC_MAGIC && head->sign == sign && head->count[0] < 1000000 && head->count[1] < 1000000;
    const size_t n = ok ? head->count[0] + head->count[1] : 0;
    CscPart* parts = nullptr;
    if (n && size.QuadPart == (LONGLONG)(sizeof(*head) + n * sizeof(CscPart))) parts = (CscPart*)malloc(n * sizeof(CscPart));
    if (parts && (!ReadFile(f, parts, (DWORD)(n * sizeof(CscPart)), &got, nullptr) || got != n * sizeof(CscPart) ||
                  CscSum(parts, n) != head->sum)) {
        free(parts);
        parts = nullptr;
    }
    CloseHandle(f);
    return parts;
}
static bool CscWrite(const wchar_t* path, u64 sign, const CscTable* a, const CscTable* b) {
    const CscTable* const tables[2] = {a, b};
    CscHead head = {CSC_MAGIC, {a->count, b->count}, CscSlots(a, b), sign, 0};
    const size_t n = a->count + b->count;
    wchar_t tmp[MAX_PATH];
    CscPart* const parts = n && PathFmt(tmp, L"%s.tmp", path) ? (CscPart*)malloc(n * sizeof(CscPart)) : nullptr;
    if (!parts) return false;
    size_t found = 0;
    for (const CscTable* t : tables)
        for (DWORD i = 0; i < t->bucketCount; i++)
            for (const CscNode* p = t->buckets[i]; p; p = p->next, found++)
                if (found < n) parts[found] = p->part;
    head.sum = CscSum(parts, n);
    const HANDLE f = found == n ? CreateFileW(tmp, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr) : INVALID_HANDLE_VALUE;
    DWORD got = 0;
    const DWORD bytes = (DWORD)(n * sizeof(CscPart));
    bool ok = f != INVALID_HANDLE_VALUE && WriteFile(f, &head, sizeof(head), &got, nullptr) && WriteFile(f, parts, bytes, &got, nullptr) &&
              got == bytes;
    free(parts);
    if (f == INVALID_HANDLE_VALUE) return false;
    CloseHandle(f);
    ok = ok && MoveFileExW(tmp, path, MOVEFILE_REPLACE_EXISTING);
    if (!ok) DeleteFileW(tmp);
    return ok;
}
static bool CscPath(wchar_t* out) {
    wchar_t user[MAX_PATH], dir[MAX_PATH];
    UserSims3Dir(user);
    if (!user[0] || !PathFmt(dir, L"%s\\ts3native", user)) return false;
    CreateDirectoryW(dir, nullptr);
    return PathFmt(out, MAX_PATH, L"%s\\casparts.bin", dir);
}
static void CscRun(u8* svc, const wchar_t* path, u64 sign) {
    const ULONGLONG t0 = GetTickCount64();
    CscTable* const tables[2] = {(CscTable*)(svc + 0x28), (CscTable*)(svc + 0x50)};
    CscHead head;
    if (CscPart* const parts = CscRead(path, sign, &head)) {
        svc[0x78] = 1;  // done, as Init sets it
        const CscPart* p = parts;
        for (int t = 0; t < 2; t++) {
            ((void(__thiscall*)(void*))(uintptr_t)CSC_CLEAR)(tables[t]);
            for (DWORD i = 0; i < head.count[t]; i++, p++)
                ((void(__thiscall*)(void*, const DWORD*, const DWORD*))(uintptr_t)CSC_ADD)(tables[t], p->key, p->data);
        }
        const bool same = CscOrder(tables, parts, head);
        free(parts);
        return Log("clothing table: %lu parts read back%s, %llu ms", head.count[0] + head.count[1], same ? "" : " in another order",
                   GetTickCount64() - t0);
    }
    g_cscInit(svc);
    const ULONGLONG t1 = GetTickCount64();
    const bool kept = CscWrite(path, sign, tables[0], tables[1]);
    Log("clothing table: %lu parts decoded by the game, %llu ms; %s, %llu ms", tables[0]->count + tables[1]->count, t1 - t0,
        kept ? "kept for the next start" : "NOT kept", GetTickCount64() - t1);
}
static void __fastcall CscInit(u8* svc, void*) {
    if (svc[0x78]) return;
    wchar_t path[MAX_PATH];
    u64 sign;
    if (!CscPath(path) || !TcaRegistered("clothing table", CscIsPart, &sign)) return g_cscInit(svc);
    CscRun(svc, path, Fnv(sign, *(DWORD*)(uintptr_t)CSC_PACKS));
}
static void InstallCasCache(const wchar_t* ini) {
    if (!CSC_INIT || !GetPrivateProfileIntW(L"CasCache", L"Keep", 1, ini)) return;
    if (!InstallDetour("clothing table", CSC_INIT, CSC_INIT_WAS, 6, (void*)CscInit, &g_cscInit)) return;
    Log("OK   clothing table: kept between starts (0x%08X)", CSC_INIT);
}
