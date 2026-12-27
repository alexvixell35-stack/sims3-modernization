// [CatalogSort] (2026-12-26): a list of the catalog reads each product's name once. docs/2081.
//
// UserToolUtils.GetObjectProductListFiltered (0xCEAD70 -> 0xCEA970) picks the products of a category and sorts them (0xCEA7C0). Products of
// the same price are ordered by their name, and the comparison 0xCE8360 looks both names up each time (0xC93410 at 0xCE86AE and 0xCE86BE).
// A look-up goes through every text table (0x59CB00), 32 us with thousands of packages. [measured, Bridgeport: 2,152 products, 12,240
// look-ups, 391 ms. A Kleptomaniac who ends work or school asks for two lists, 490 ms, four times in 24 minutes; buy mode asks too]
// Fix: a text once looked up for a list is kept for the session (the tables are read at the start) and copied from then on. Same names,
// same order. Log "catalog sort:".
static const DWORD CLG_SITE = TS3A(0x00CEA9C1), CLG_SORT = TS3A(0x00CEA7C0), CLG_NAME = TS3A(0x00C93410), CLG_ASSIGN = TS3A(0x00408E20);
static const DWORD CLG_NAME1 = TS3A(0x00CE86AE), CLG_NAME2 = TS3A(0x00CE86BE);
static const u64 CLG_OWN = 0xCBF29CE484222325ull;  // this name key = the text is in the product itself
struct CatalogSortCounters { volatile LONG mode; LONG lists, products, asked, read; double ms, most; };
extern "C" __declspec(dllexport) CatalogSortCounters ts3native_catalogsort = {};
struct ClgText { const wchar_t *from, *end, *room; void* name; };  // the game's string of wide characters
typedef void(__cdecl* ClgSortFn)(void** first, void** last, void* alloc, DWORD kind, void* filter);
typedef bool(__fastcall* ClgNameFn)(const u8* product, void*, ClgText* out);
typedef void(__fastcall* ClgAssignFn)(ClgText* text, void*, const wchar_t* from, const wchar_t* end);
static ClgSortFn g_clgSort;
static ClgNameFn g_clgName;
static ClgAssignFn g_clgAssign;
struct ClgRow { u64 key; DWORD at, length; bool used, known; };
static ClgRow* g_clgRows;  // open addressing, at most half full
static DWORD g_clgSize, g_clgCount;
static wchar_t* g_clgPool;
static DWORD g_clgUsed, g_clgRoom;
static volatile LONG g_clgThread;  // the thread that sorts; 0 = no sort runs

static ClgRow* ClgFind(u64 key) {
    DWORD i = (DWORD)(key ^ key >> 32) * 2654435761u >> 7 & g_clgSize - 1;
    while (g_clgRows[i].used && g_clgRows[i].key != key) i = i + 1 & g_clgSize - 1;
    return &g_clgRows[i];
}
// Room for one more text of this length; false = no memory, or more texts than a catalog can have.
static bool ClgRoom(DWORD length) {
    if (g_clgUsed + length > g_clgRoom) {
        const DWORD room = (g_clgUsed + length) * 2 + 4096;
        wchar_t* const pool = (wchar_t*)realloc(g_clgPool, room * sizeof(wchar_t));
        if (!pool) return false;
        g_clgPool = pool, g_clgRoom = room;
    }
    if (g_clgCount * 2 < g_clgSize) return true;
    if (g_clgSize >= 1 << 18) return false;
    ClgRow* const old = g_clgRows;
    const DWORD n = g_clgSize;
    ClgRow* const rows = (ClgRow*)calloc(n ? n * 2 : 1024, sizeof(ClgRow));
    if (!rows) return false;
    g_clgRows = rows, g_clgSize = n ? n * 2 : 1024;
    for (DWORD i = 0; i < n; i++)
        if (old[i].used) *ClgFind(old[i].key) = old[i];
    free(old);
    return true;
}
static bool __fastcall ClgName(const u8* product, void*, ClgText* out) {
    const u64 key = *(const u64*)(product + 0x28);
    if (key == CLG_OWN || g_clgThread != (LONG)GetCurrentThreadId()) return g_clgName(product, NULL, out);
    CatalogSortCounters& c = ts3native_catalogsort;
    c.asked++;
    const ClgRow* const r = g_clgSize ? ClgFind(key) : NULL;
    if (r && r->used) {
        if (r->known) g_clgAssign(out, NULL, g_clgPool + r->at, g_clgPool + r->at + r->length);
        return r->known;
    }
    c.read++;
    const bool known = g_clgName(product, NULL, out);
    const DWORD length = known ? (DWORD)(out->end - out->from) : 0;
    if (!ClgRoom(length)) return known;  // not kept: asked again next time
    if (length) memcpy(g_clgPool + g_clgUsed, out->from, length * sizeof(wchar_t));
    const ClgRow row = {key, g_clgUsed, length, true, known};
    *ClgFind(key) = row, g_clgCount++, g_clgUsed += length;
    return known;
}
static void __cdecl ClgSort(void** first, void** last, void* alloc, DWORD kind, void* filter) {
    CatalogSortCounters& c = ts3native_catalogsort;
    LARGE_INTEGER hz, from, to;
    QueryPerformanceFrequency(&hz), QueryPerformanceCounter(&from);
    const LONG asked = c.asked, read = c.read, n = (LONG)(last - first);
    const bool mine = c.mode == 1 && !InterlockedCompareExchange(&g_clgThread, GetCurrentThreadId(), 0);
    g_clgSort(first, last, alloc, kind, filter);
    if (mine) g_clgThread = 0;
    QueryPerformanceCounter(&to);
    const double ms = (to.QuadPart - from.QuadPart) * 1000.0 / hz.QuadPart;
    c.lists++, c.products += n, c.ms += ms;
    if (ms > c.most) c.most = ms;
    if (c.lists <= 20 || ms >= 20) Log("catalog sort: %ld products in %.1f ms, names asked %ld, looked up %ld, kept %lu", n, ms, c.asked - asked, c.read - read, g_clgCount);
}
static void InstallCatalogSort(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"CatalogSort", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !CLG_SITE) return;
    g_clgSort = (ClgSortFn)(uintptr_t)CLG_SORT, g_clgName = (ClgNameFn)(uintptr_t)CLG_NAME, g_clgAssign = (ClgAssignFn)(uintptr_t)CLG_ASSIGN;
    const CallSite s[] = {{CLG_SITE, CLG_SORT, (void*)ClgSort}, {CLG_NAME1, CLG_NAME, (void*)ClgName}, {CLG_NAME2, CLG_NAME, (void*)ClgName}};
    if (PatchCalls("catalog sort", s, _countof(s))) ts3native_catalogsort.mode = on == 1;
}
