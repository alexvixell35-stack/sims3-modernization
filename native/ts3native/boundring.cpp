// [BoundRing] (2026-12-25, EA-100 of issue #2099): the catalog preview no longer hangs on an object that names itself as its stand-in.
// Included by ts3native.cpp. docs/2067.
//
// The buy catalog asks for the size of the object in its preview window (BBCatalogPreviewPanelController.FrameObject -> 0x777B80 ->
// 0xD4EEE0). When an object has no stored size, 0xD4EEE0 goes on with the object its catalog entry names (entry+0x138) until one has a
// size or there is no entry. Nothing notices a ring, so the game never returns. [measured, 11,635 objects of all packs and the installed
// mods: 4 game objects name themselves, the large toddler food bowl, the toddler food plate, the 4x4 ceiling area light and
// WorldBuilderDataObject; the longest chain without a ring has 3 objects] Fix: after 16 steps the entry counts as not found, and the
// preview takes its default frame, as for every object without a size.
// Log "bound ring:". Export ts3native_boundring.
static const DWORD BRG_ASK = TS3A(0x00777BAD), BRG_BOUND = TS3A(0x00D4EEE0);     // the only call of the search
static const DWORD BRG_NEXT = TS3A(0x00D4EFEC), BRG_PRODUCT = TS3A(0x00C8EC50);  // the search asks for a catalog entry
static const LONG BRG_STEPS = 16;

typedef bool (__fastcall* BrgBoundFn)(void*, void*, DWORD, DWORD, void*, void*);
typedef void* (__fastcall* BrgProductFn)(void*, void*, const void*);
static BrgBoundFn g_brgBound;
static BrgProductFn g_brgProduct;
static LONG g_brgStep;  // the search runs inside a script call, so only on the main thread
struct BoundRingCounters { LONG mode, asked, cut; };
extern "C" __declspec(dllexport) BoundRingCounters ts3native_boundring = {};

static bool __fastcall BrgBound(void* self, void*, DWORD idLow, DWORD idHigh, void* min, void* max) {
    ts3native_boundring.asked++, g_brgStep = 0;
    return g_brgBound(self, NULL, idLow, idHigh, min, max);
}
static void* __fastcall BrgProduct(void* catalog, void*, const void* key) {
    if (++g_brgStep <= BRG_STEPS || !ts3native_boundring.mode) return g_brgProduct(catalog, NULL, key);
    const DWORD* k = (const DWORD*)key;
    if (++ts3native_boundring.cut <= 20) Log("bound ring: object 0x%08X%08X has no size and its stand-ins lead back to it; the search ends", k[1], k[0]);
    return NULL;
}

static void InstallBoundRing(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"BoundRing", L"Enabled", 1, ini) || !BRG_ASK || !BRG_NEXT) return;
    g_brgBound = (BrgBoundFn)(uintptr_t)BRG_BOUND, g_brgProduct = (BrgProductFn)(uintptr_t)BRG_PRODUCT;
    const CallSite s[] = {{BRG_ASK, BRG_BOUND, (void*)BrgBound}, {BRG_NEXT, BRG_PRODUCT, (void*)BrgProduct}};
    if (!PatchCalls("bound ring", s, 2)) return;
    ts3native_boundring.mode = 1;
    Log("bound ring: the catalog's size search ends after %ld objects", BRG_STEPS);
}
