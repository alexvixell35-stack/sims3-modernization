// [TuneCache] (2027-01-01): the game's own tuning cache works with mods that change tuning. docs/2300.
//
// scriptCache.package keeps what the start reads from thousands of XML files: tunables, interaction tuning, wish trees. The game uses it only
// when nothing in GameplayData is replaced by another package (0x73C6C0), because its signature (assemblies, size and checksum of
// GameplayData) does not see such packages. One tuning mod turns the cache off for good. [disassembly]
// Allowed: that test is skipped. Checksum (0x73C7C0): every registered package that holds tuning or scripts goes into the signature, in the
// order of the game's list: path, size, time of the last change, keys. Packages without such records (pictures, caches) do not count.
// Tunables stay on XML: the cache knows a class by its name only, so mods with the same class name lose their values, and it sets some
// tuning objects to null (docs/2300 section 2). Without ts3fixes, which asks again, the cache stays off as before.
static const DWORD TCA_ALLOWED = TS3A(0x0073C75B), TCA_CHECKSUM = TS3A(0x0073C7C0), TCA_MANAGER = TS3A(0x011C78D8);
static const DWORD TCA_LOCK = TS3A(0x004E16F0), TCA_UNLOCK = TS3A(0x004E17B0);
static const u8 TCA_ALLOWED_WAS[2] = {0x74, 0x27}, TCA_ALLOWED_NOW[2] = {0xEB, 0x27};  // no keys to compare: allowed
static const u8 TCA_CHECKSUM_WAS[8] = {0x83, 0xEC, 0x28, 0x53, 0x8B, 0x5C, 0x24, 0x38};
typedef BYTE(__cdecl* TcaChecksumFn)(const wchar_t* name, u64* checksum, u64* size, LONG* records);
static TcaChecksumFn g_tcaChecksum;

static bool TcaTuning(DWORD type) {  // XML, interaction tuning, wish tree, wish table of the store, script assembly
    return type == 0x0333406C || type == 0x03B33DDF || type == 0x0604ABDA || type == 0xBC7CE2BF || type == 0x073FAA07;
}
struct TcaFilter {  // EA's key filter: slot 1 is asked for every key of a package, "no" keeps the key out of the list
    virtual void __thiscall Free() {}
    virtual bool __thiscall Takes(const DWORD* key) {
        if (wants(key[2])) records++, keys += Fnv(Fnv(Fnv(Fnv(14695981039346656037ull, key[0]), key[1]), key[2]), key[3]);
        return false;
    }
    bool (*wants)(DWORD type);
    LONG records;
    u64 keys;  // a sum: the order inside a package does not matter
};
static u64 TcaPackages(u8* const* dbs, size_t count, bool (*wants)(DWORD), LONG* used) {
    u64 h = 14695981039346656037ull;
    for (size_t i = 0; i < count; i++) {
        void*** const db = (void***)dbs[i];
        TcaFilter filter;
        filter.wants = wants, filter.records = 0, filter.keys = 0;
        DWORD list[4] = {};
        ((LONG(__thiscall*)(void*, void*, void*))(*db)[0x30 / 4])(db, list, &filter);
        if (!filter.records) continue;
        ++*used;
        const wchar_t* const path = ((const wchar_t*(__thiscall*)(void*))(*db)[0x28 / 4])(db);
        WIN32_FILE_ATTRIBUTE_DATA file = {};
        if (path) {
            for (const wchar_t* p = path; *p; p++) h = Fnv(h, *p);
            GetFileAttributesExW(path, GetFileExInfoStandard, &file);
        }
        h = Fnv(Fnv(h, file.nFileSizeLow), file.nFileSizeHigh);
        h = Fnv(Fnv(h, file.ftLastWriteTime.dwLowDateTime), file.ftLastWriteTime.dwHighDateTime);
        h = Fnv(Fnv(h, (DWORD)filter.keys), (DWORD)(filter.keys >> 32));
    }
    return h;
}
// The signature of all registered packages that hold such records; false = no list, or too many packages for it.
static bool TcaRegistered(const char* what, bool (*wants)(DWORD), u64* sign) {
    u8* const mgr = *(u8**)(uintptr_t)TCA_MANAGER;
    if (!mgr) return false;
    const ULONGLONG t0 = GetTickCount64();
    static u8* dbs[4096];  // the script thread only
    ((void(__thiscall*)(void*, const char*))(uintptr_t)TCA_LOCK)(mgr + 0x48, "TuneCache");
    u8** const list = *(u8***)(mgr + 0x30);  // pairs: package, priority
    const size_t all = (*(u8**)(mgr + 0x34) - (u8*)list) / 8;
    for (size_t i = 0; i < all && i < 4096; i++) dbs[i] = list[2 * i];
    ((void(__thiscall*)(void*))(uintptr_t)TCA_UNLOCK)(mgr + 0x48);
    if (all > 4096) return false;
    LONG used = 0;
    *sign = TcaPackages(dbs, all, wants, &used);
    Log("%s: %ld of %u packages count, signature %016llX, %llu ms", what, used, (unsigned)all, *sign, GetTickCount64() - t0);
    return true;
}
static BYTE __cdecl TcaChecksum(const wchar_t* name, u64* checksum, u64* size, LONG* records) {
    static bool asked;  // the first question of a start comes from TuningControl, whose part of the cache gives wrong values: no cache for it.
    if (!asked) return asked = true, 0;  // ts3fixes' TuneCacheAsk lets the game ask again for the other parts
    const BYTE ok = g_tcaChecksum(name, checksum, size, records);
    u64 h;
    if (!ok) return ok;
    if (!TcaRegistered("tuning cache", TcaTuning, &h)) return 0;  // no signature: the game neither reads nor writes the cache
    *checksum ^= h;
    return ok;
}
static void InstallTuneCache(const wchar_t* ini) {
    if (!TCA_ALLOWED || !GetPrivateProfileIntW(L"TuneCache", L"Mods", 1, ini)) return;
    u8* const allowed = (u8*)(uintptr_t)TCA_ALLOWED;
    if (!Matches(allowed, TCA_ALLOWED_WAS, 2)) return Log("SKIP tuning cache: other code, nothing written");
    // the signature first: without it the cache must stay off
    if (!InstallDetour("tuning cache signature", TCA_CHECKSUM, TCA_CHECKSUM_WAS, 8, (void*)TcaChecksum, &g_tcaChecksum)) return;
    if (!Write(allowed, TCA_ALLOWED_NOW, 2)) return Log("FAIL tuning cache: VirtualProtect (err %lu)", GetLastError());
    Log("OK   tuning cache: on with mods that change tuning (0x%08X, 0x%08X)", TCA_ALLOWED, TCA_CHECKSUM);
}
