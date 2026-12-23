// [PackageIndex] (docs/2061): a search for a resource asks only the packages that can hold its key. Included by ts3native.cpp after pkglock.cpp.
// GetPackageSource (0x4AFFC0) asks every registered package in order "do you hold this key?" until one says yes: ~290 packages, each with
// two locks, a division and a walk of its own hash table. Materials look up every texture of a lot or Sim that comes into view, so the
// frames of a lot load spend a third of their extra time here [measured, docs/2061]. Apex
// Radiance (over the same function, through its table slots) remembers keys that were asked before; the first question for a key stays this walk.
// Fix: one table with the keys of all read-only packages (vtable 0xFFE078). The walk stays the game's own; before each question it moves on
// to the next package that can hold the key or that is not in the table (packages that can be written, or that have no key set yet).
// The keys come from what the game itself answers from: the key set of a closed package (D+0xB0: complete when it is put there, never
// changed after, counted references) or the index of an open one (D+0x70). Open and close change between the two, with the same keys.
// When the file changed (0x7343C0) or the package gets another file (0x72CD50) it leaves the table.
// Locks: the walk holds the manager's list lock at 0x4AFFF4 and 0x4B004A, which guards g_pkiList. A package's lock is only tried, here and by the worker.
static const DWORD PKI_NEXT_SITE = TS3A(0x004AFFF4), PKI_FOUND_SITE = TS3A(0x004B004A), PKI_ACQUIRE = TS3A(0x004E16F0), PKI_RELEASE = TS3A(0x004E17B0);
static const DWORD PKI_CHANGED_SLOT = TS3A(0x00FFE0DC), PKI_CHANGED = TS3A(0x007343C0), PKI_DTOR = TS3A(0x00734820), PKI_SET_RELEASE = TS3A(0x0072DB80), PKI_RENAME_SLOT = TS3A(0x00FFE0A4), PKI_RENAME = TS3A(0x0072CD50);
static const DWORD PKI_READ_ONLY = TS3A(0x00FFE078), PKI_MANAGER = TS3A(0x011C78D8), PKI_INDEX = TS3A(0x00FB2840);
static const int PKI_MAX = 2048;                                      // packages in the list, and packages the table can name (11 bits)
static const DWORD PKI_SLOTS = 1u << 21, PKI_KEYS = 1400000;          // 8 MB; packages past the limit are asked as before
struct PkgIndexCounters { volatile LONG mode; LONG searches, asked, passed, found, wrong, packages, indexed, keys, looks; };
extern "C" __declspec(dllexport) PkgIndexCounters ts3native_pkgindex = {};  // mode 1 = on, 0 = off, 3 = walk everything and compare
enum { PKI_NEW, PKI_QUEUED, PKI_IN, PKI_OUT };
struct PkiPackage { u8 *db, *set; LONG state; };
static PkiPackage g_pkiPkg[PKI_MAX];  // under g_pkiLock, with g_pkiCount
static int g_pkiCount = 1;             // 0 names no package: a slot is never 0
static CRITICAL_SECTION g_pkiLock, g_pkiReading;  // g_pkiReading: the worker looks into a package, which must not die now
static HANDLE g_pkiWake;
static DWORD* g_pkiTable;             // a slot: 21 bits of the key's hash, 11 bits package; 0 = empty. One writer (the worker), never removed
static volatile LONG g_pkiChange = 1; // the list has to be looked at again
static struct { u8* manager; LONG bytes, change; DWORD at; int waiting; u8 copy[PKI_MAX * 8]; short id[PKI_MAX], next[PKI_MAX + 1], pos[PKI_MAX]; } g_pkiList;
static LockAcquireFn g_pkiAcq = (LockAcquireFn)(uintptr_t)PKI_ACQUIRE;
static LockReleaseFn g_pkiRel = (LockReleaseFn)(uintptr_t)PKI_RELEASE;
typedef LONG(__fastcall* PkiSetReleaseFn)(void* set, void*);
static PkiSetReleaseFn g_pkiSetRelease = (PkiSetReleaseFn)(uintptr_t)PKI_SET_RELEASE;
static DWORD g_pkiManagerAt = PKI_MANAGER;  // selftest: its own

static ULONGLONG PkiHash(const DWORD* k) {
    ULONGLONG h = (k[0] | (ULONGLONG)k[1] << 32) * 0x9E3779B97F4A7C15ull ^ (k[2] | (ULONGLONG)k[3] << 32);
    h = (h ^ h >> 32) * 0xD6E8FEB86659FD93ull;
    return h ^ h >> 32;
}
static DWORD PkiSlot(ULONGLONG h, DWORD id) { return ((DWORD)(h >> 32) & ~(DWORD)(PKI_MAX - 1)) | id; }

// The first package from position i on that has to be asked for the key; the last one when none has to (it is asked, says no, and the walk ends).
static int PkiFind(const DWORD* key, int i, int n) {
    int best = g_pkiList.next[i];
    if (best > i) {
        const ULONGLONG h = PkiHash(key);
        const DWORD tag = PkiSlot(h, 0);
        for (DWORD s = (DWORD)h & (PKI_SLOTS - 1), e; (e = g_pkiTable[s]) != 0; s = (s + 1) & (PKI_SLOTS - 1))
            if ((e & ~(DWORD)(PKI_MAX - 1)) == tag) {
                const int p = g_pkiList.pos[e & (PKI_MAX - 1)];
                if (p >= i && p < best) best = p;
            }
    }
    return best < n ? best : n - 1;
}

// The index of an open package (its lock is held): +0x50 groups; +0x38 one row for each and one more: type, group, first key, next; +8 keys
// by group: instance (8 bytes), place in the file.
static const u8* PkiIndexOf(const u8* db) {
    const u8* const ix = *(DWORD*)(db + 0x14) ? *(u8**)(db + 0x70) : NULL;
    return ix && *(DWORD*)ix == PKI_INDEX && *(DWORD*)(ix + 0x50) && *(DWORD*)(ix + 0x38) && *(DWORD*)(ix + 8) ? ix : NULL;
}

// The list changed, or packages wait for their keys: which package is where, and which are in the table. Under the list lock.
static bool PkiLook(u8* manager, u8* begin, int n) {
    auto& l = g_pkiList;
    PkgIndexCounters& c = ts3native_pkgindex;
    if (n <= 0 || n > PKI_MAX || manager != *(u8**)(uintptr_t)g_pkiManagerAt) return false;
    const int before = l.bytes >> 3;
    memset(l.pos, 0xFF, sizeof l.pos);
    EnterCriticalSection(&g_pkiLock);
    l.change = g_pkiChange, l.waiting = 0, c.packages = c.indexed = 0;
    for (int i = 0; i < n; i++) {
        u8* const db = *(u8**)(begin + 8 * i);
        int id = -1;
        if (*(DWORD*)db == PKI_READ_ONLY) {
            c.packages++;
            if (i < before && l.id[i] >= 0 && g_pkiPkg[l.id[i]].db == db) id = l.id[i];
            else {
                for (id = 1; id < g_pkiCount && g_pkiPkg[id].db != db; id++) {}
                if (id == g_pkiCount) { if (g_pkiCount < PKI_MAX) g_pkiPkg[g_pkiCount++] = {db, NULL, PKI_NEW}; else id = -1; }
            }
            if (id >= 0 && g_pkiPkg[id].state == PKI_IN) l.pos[id] = (short)i, c.indexed++;
            if (id >= 0 && g_pkiPkg[id].state == PKI_NEW) l.waiting++;  // no key set and not open
        }
        l.id[i] = (short)id;
    }
    LeaveCriticalSection(&g_pkiLock);
    memcpy(l.copy, begin, n * 8);
    l.next[n] = (short)n;
    for (int i = n; i-- > 0;) l.next[i] = l.id[i] >= 0 && l.pos[l.id[i]] == i ? l.next[i + 1] : (short)i;
    l.manager = manager, l.bytes = n * 8, l.at = GetTickCount(), c.looks++;
    if (!l.waiting) return true;
    bool queued = false;
    const DWORD now = 0;  // a try, never a wait
    for (int i = 0; i < n; i++) {
        PkiPackage* const p = l.id[i] < 0 ? NULL : &g_pkiPkg[l.id[i]];
        if (!p || p->state != PKI_NEW) continue;
        u8* const db = *(u8**)(begin + 8 * i);
        if (g_pkiAcq(db + 0x40, NULL, &now) < 0) continue;
        u8* const set = *(u8**)(db + 0xB0);
        if (set || PkiIndexOf(db)) {
            if (set) InterlockedIncrement((LONG*)(set + 0x20));
            p->set = set, InterlockedExchange(&p->state, PKI_QUEUED), queued = true;
        }
        g_pkiRel(db + 0x40, NULL);
    }
    if (queued) SetEvent(g_pkiWake);
    return true;
}

static u8* __cdecl PkiNext(u8* lock, const DWORD* key, u8* cur, u8* end) {
    auto& l = g_pkiList;
    PkgIndexCounters& c = ts3native_pkgindex;
    u8 *const manager = lock - 0x48, *const begin = *(u8**)(manager + 0x30);
    c.asked++;
    if (cur == begin) {
        c.searches++;
        const bool same = l.manager == manager && l.bytes == end - begin && l.change == g_pkiChange && !memcmp(l.copy, begin, l.bytes);
        if ((!same || (l.waiting && GetTickCount() - l.at > 2000)) && !PkiLook(manager, begin, (int)(end - begin) >> 3)) return cur;
    } else if (l.manager != manager || l.bytes != end - begin || cur < begin || cur >= end || *(u8**)cur != *(u8**)(l.copy + (cur - begin))) return cur;  // changed under the walk
    if (c.mode != 1) return cur;
    const int i = (int)(cur - begin) >> 3, to = PkiFind(key, i, l.bytes >> 3);
    c.passed += to - i;
    return begin + 8 * to;
}

// The walk found the key at cur. Mode 3: would the table have passed over it?
static void __cdecl PkiFound(u8* lock, const DWORD* key, u8* cur) {
    const auto& l = g_pkiList;
    PkgIndexCounters& c = ts3native_pkgindex;
    u8 *const manager = lock - 0x48, *const begin = *(u8**)(manager + 0x30);
    c.found++;
    const int i = (int)(cur - begin) >> 3, n = l.bytes >> 3;
    if (c.mode != 3 || l.manager != manager || l.change != g_pkiChange || i < 0 || i >= n || *(u8**)cur != *(u8**)(l.copy + 8 * i) || PkiFind(key, i, n) == i) return;
    if (c.wrong++ < 5) Log("package index: WRONG, key %08X:%08X:%08X:%08X is in package %d of %d, which the table does not know", key[0], key[1], key[2], key[3], i, n);
}

static __declspec(naked) void PkiNextStub() {  // the call at 0x4AFFF4: ecx = ebx = the list lock, esi = entry, ebp = end, edi = package, [esp+1Ch] = key
    __asm {
        cmp dword ptr [ts3native_pkgindex], 0
        je go
        push ecx
        push ebp
        push esi
        push dword ptr [esp + 28h]
        push ebx
        call PkiNext
        add esp, 10h
        pop ecx
        mov esi, eax
        mov edi, [eax]
    go:
        jmp dword ptr [g_pkiRel]
    }
}
static __declspec(naked) void PkiFoundStub() {  // the call at 0x4B004A (ret 4): esi = the entry that holds the key, [esp+20h] = key
    __asm {
        push dword ptr [esp + 4]
        call dword ptr [g_pkiAcq]
        cmp dword ptr [ts3native_pkgindex], 0
        je done
        push eax
        push esi
        push dword ptr [esp + 28h]
        push ebx
        call PkiFound
        add esp, 0Ch
        pop eax
    done:
        ret 4
    }
}

static void PkiForget(u8* db) {
    EnterCriticalSection(&g_pkiLock);
    for (int id = 1; id < g_pkiCount; id++)
        if (g_pkiPkg[id].db == db) {
            g_pkiPkg[id].db = NULL;  // its rows stay in the table and name no package of the list
            if (g_pkiPkg[id].state != PKI_QUEUED) g_pkiPkg[id].state = PKI_OUT;
            InterlockedIncrement(&g_pkiChange);
            break;
        }
    LeaveCriticalSection(&g_pkiLock);
}
typedef u8(__fastcall* PkiChangedFn)(u8* outer, void*);
static PkiChangedFn g_pkiChanged;
static u8 __fastcall PkiChangedHook(u8* outer, void*) {
    const u8 r = g_pkiChanged(outer, NULL);
    if (r) PkiForget(outer + 8);
    return r;
}
typedef u8(__fastcall* PkiRenameFn)(u8* db, void*, const wchar_t* path);
static PkiRenameFn g_pkiRename;
static u8 __fastcall PkiRenameHook(u8* db, void*, const wchar_t* path) {
    PkiForget(db);
    return g_pkiRename(db, NULL, path);
}
typedef void*(__fastcall* PkiDtorFn)(u8* outer, void*, DWORD flags);
static PkiDtorFn g_pkiDtor;
static void* __fastcall PkiDtorHook(u8* outer, void*, DWORD flags) {
    EnterCriticalSection(&g_pkiReading);
    PkiForget(outer + 8);
    LeaveCriticalSection(&g_pkiReading);
    return g_pkiDtor(outer, NULL, flags);
}

static bool PkiAdd(const DWORD* key, DWORD id) {
    if (ts3native_pkgindex.keys >= (LONG)PKI_KEYS) return false;
    const ULONGLONG h = PkiHash(key);
    DWORD s = (DWORD)h & (PKI_SLOTS - 1);
    while (g_pkiTable[s]) s = (s + 1) & (PKI_SLOTS - 1);
    g_pkiTable[s] = PkiSlot(h, id);
    ts3native_pkgindex.keys++;
    return true;
}
static bool PkiAddSet(const u8* set, DWORD id) {
    void** const buckets = *(void***)(set + 4);
    for (DWORD b = 0, n = *(DWORD*)(set + 8); b < n; b++)
        for (const DWORD* k = (const DWORD*)buckets[b]; k; k = (const DWORD*)(uintptr_t)k[4])
            if (!PkiAdd(k, id)) return false;
    return true;
}
// Both tables of the index are copied with the package's lock held, the keys go in after. false = closed meanwhile.
static bool PkiAddIndex(PkiPackage& p, DWORD id, bool* fits) {
    DWORD *rows = NULL, *keys = NULL, groups = 0, n = 0;
    const DWORD now = 0;
    EnterCriticalSection(&g_pkiReading);
    u8* db;  // another thread may clear p.db
    for (int i = 0; !rows && i < 200 && (db = p.db) != NULL; i++) {
        if (g_pkiAcq(db + 0x40, NULL, &now) < 0) { Sleep(1); continue; }
        const u8* const ix = PkiIndexOf(db);
        if (ix) {
            groups = *(DWORD*)(ix + 0x50), n = (*(DWORD**)(ix + 0x38))[4 * groups + 2];
            rows = (DWORD*)malloc((groups + 1) * 16), keys = (DWORD*)malloc(n * 16 + 16);
            if (rows && keys) memcpy(rows, *(void**)(ix + 0x38), (groups + 1) * 16), memcpy(keys, *(void**)(ix + 8), n * 16);
        }
        g_pkiRel(db + 0x40, NULL);
        if (!ix) break;
    }
    LeaveCriticalSection(&g_pkiReading);
    const bool read = rows && keys;
    for (DWORD g = 0; read && *fits && g < groups; g++)
        for (DWORD i = rows[4 * g + 2]; *fits && i < rows[4 * g + 6]; i++) {
            const DWORD key[4] = {keys[4 * i], keys[4 * i + 1], rows[4 * g], rows[4 * g + 1]};
            *fits = PkiAdd(key, id);
        }
    free(rows), free(keys);
    return read;
}
static void PkiIndexQueued() {
    PkgIndexCounters& c = ts3native_pkgindex;
    bool any = false;
    for (int id = 1; id < PKI_MAX; id++) {
        PkiPackage& p = g_pkiPkg[id];
        if (InterlockedCompareExchange(&p.state, PKI_QUEUED, PKI_QUEUED) != PKI_QUEUED) continue;
        bool fits = true, read = true;
        if (p.set) fits = PkiAddSet(p.set, id), g_pkiSetRelease(p.set, NULL);
        else read = PkiAddIndex(p, id, &fits);
        if (!fits) Log("package index: full at %ld keys, package %d is asked as before", c.keys, id);
        EnterCriticalSection(&g_pkiLock);
        p.set = NULL, p.state = !p.db || !fits ? PKI_OUT : read ? PKI_IN : PKI_NEW;
        LeaveCriticalSection(&g_pkiLock);
        any = true;
    }
    if (any) InterlockedIncrement(&g_pkiChange);
}
static DWORD WINAPI PkiWorker(void*) {
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
    PkgIndexCounters& c = ts3native_pkgindex;
    for (LONG last = 0;;) {
        if (WaitForSingleObject(g_pkiWake, 60000) == WAIT_OBJECT_0) { PkiIndexQueued(); continue; }
        if (c.searches == last) continue;
        last = c.searches;
        Log("package index: mode %ld, %ld of %ld read-only packages in the table, %ld keys; %ld searches (%ld found) asked %ld packages and passed over %ld; list looked at %ld times, wrong %ld",
            c.mode, c.indexed, c.packages, c.keys, c.searches, c.found, c.asked, c.passed, c.looks, c.wrong);
    }
}

static void InstallPackageIndex(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"PackageIndex", L"Enabled", 1, ini);  // 2 = installed, switch off; 3 = compare
    const char* const n = "package index";
    static const u8 kDtor[] = {0x56, 0x8B, 0xF1, 0x8D, 0x86, 0xC0, 0x00, 0x00, 0x00};
    if (!on || !PKI_CHANGED_SLOT) return;
    g_pkiTable = (DWORD*)VirtualAlloc(NULL, PKI_SLOTS * 4, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    g_pkiWake = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (!g_pkiTable || !g_pkiWake) return;
    InitializeCriticalSection(&g_pkiLock), InitializeCriticalSection(&g_pkiReading);
    g_pkiChanged = (PkiChangedFn)(uintptr_t)PKI_CHANGED, g_pkiRename = (PkiRenameFn)(uintptr_t)PKI_RENAME;
    const CallSite s[] = {{PKI_NEXT_SITE, PKI_RELEASE, (void*)PkiNextStub}, {PKI_FOUND_SITE, PKI_ACQUIRE, (void*)PkiFoundStub}};
    if (!PkSwapSlot((DWORD*)(uintptr_t)PKI_CHANGED_SLOT, PKI_CHANGED, (void*)PkiChangedHook, "package index: file changed") ||
        !PkSwapSlot((DWORD*)(uintptr_t)PKI_RENAME_SLOT, PKI_RENAME, (void*)PkiRenameHook, "package index: another file") ||
        !InstallDetour(n, PKI_DTOR, kDtor, sizeof kDtor, (void*)PkiDtorHook, &g_pkiDtor) || !PatchCalls(n, s, 2)) return;
    if (HANDLE t = CreateThread(NULL, 64 * 1024, PkiWorker, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL)) CloseHandle(t); else return;
    ts3native_pkgindex.mode = on == 2 ? 0 : on;
    Log("OK   package index: a search asks only packages that can hold the key (switch %ld)", ts3native_pkgindex.mode);
}
