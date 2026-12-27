// Selftest of [CatalogSort] (catalogsort.cpp): the same order with each name looked up once, also when the names' memory grows.
struct ClgtProduct { u8 before[0x28]; u64 key; int id; };
static LONG g_clgtReads;
static wchar_t g_clgtText[2][64];
static bool __fastcall ClgtName(const u8* product, void*, ClgText* out) {
    g_clgtReads++;
    const int id = ((const ClgtProduct*)product)->id;
    if (id % 50 == 7) return false;  // a product without a name
    out->end = out->from + swprintf_s((wchar_t*)out->from, 64, L"product %05d of the test", id * 7919 % 10007);
    return true;
}
static void __fastcall ClgtAssign(ClgText* text, void*, const wchar_t* from, const wchar_t* end) {
    memcpy((wchar_t*)text->from, from, (end - from) * 2);
    text->end = text->from + (end - from);
}
static bool ClgtLess(void* a, void* b) {
    ClgText x = {g_clgtText[0], g_clgtText[0]}, y = {g_clgtText[1], g_clgtText[1]};
    if (!ClgName((u8*)a, NULL, &x) || !ClgName((u8*)b, NULL, &y)) return ((ClgtProduct*)a)->id < ((ClgtProduct*)b)->id;
    const size_t n = x.end - x.from, m = y.end - y.from;
    int d = 0;
    for (size_t i = 0; !d && i < n && i < m; i++) d = x.from[i] - y.from[i];
    return d ? d < 0 : n < m;
}
static void __cdecl ClgtSort(void** first, void** last, void*, DWORD, void*) {
    for (void** i = first + 1; i < last; i++)
        for (void** j = i; j > first && ClgtLess(*j, j[-1]); j--) { void* t = *j; *j = j[-1], j[-1] = t; }
}
static void TestCatalogSort() {
    CatalogSortCounters& c = ts3native_catalogsort;
    g_clgSort = ClgtSort, g_clgName = ClgtName, g_clgAssign = ClgtAssign;
    static ClgtProduct p[600];
    static void *a[600], *b[600];
    for (int i = 0; i < 600; i++) p[i].id = i, p[i].key = i == 5 ? CLG_OWN : 0x9E3779B97F4A7C15ull * (i + 1), a[i] = b[i] = &p[i];
    c.mode = 0, ClgSort(a, a + 600, NULL, 3, NULL);
    const LONG before = g_clgtReads;
    assert(c.asked == 0);
    c.mode = 1, ClgSort(b, b + 600, NULL, 3, NULL);
    assert(!memcmp(a, b, sizeof(a)) && c.read == 599 && c.asked > before / 2 && g_clgCount == 599 && !g_clgThread);
    for (int i = 0; i < 600; i++) b[i] = &p[i];
    ClgSort(b, b + 600, NULL, 3, NULL);  // the second list: nothing looked up
    assert(!memcmp(a, b, sizeof(a)) && c.read == 599);
    ClgSort(b, b, NULL, 3, NULL);
    printf("catalog sort: same order, %ld name look-ups become %ld\n", before, c.read);
    free(g_clgRows), free(g_clgPool), g_clgRows = NULL, g_clgPool = NULL, g_clgSize = g_clgCount = g_clgUsed = g_clgRoom = 0;
    memset(&c, 0, sizeof(c)), g_clgSort = NULL, g_clgName = NULL, g_clgAssign = NULL;
}
