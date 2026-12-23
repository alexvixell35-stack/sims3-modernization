// [SaveImposter] (docs/2058): a save does not wait a frame for each lot's distant model. Included by ts3native.cpp after footprint.cpp.
//
// Lot_Save 0xACB8A0 asks for the lot's imposter to be written (0xACB9A9 -> 0xAE0540 -> LotImposter_Build 0xADAF60). That hands a job to the render
// thread and waits for it, for every lot. A lot that did not change (0xAD9730) needs no render thread: step 0 of the job (0xADAB00) finds the model and
// its second resource in the packages and copies both into the save. The render thread takes such a job about once a frame.
// [measured, Icopolis: 122 lots, 122 waits, 1.1 s of one save]
// Fix: the sim thread makes the two copies itself, with the game's own copy functions (Package_CopyResources 0x7D8F00, which it runs in the same save
// for the world's resources too). A lot that changed, a model that is in no package and a copy that fails go the game's way.
static const DWORD SIP_SITE = TS3A(0x00ACB9A9), SIP_BUILD = TS3A(0x00AE0540), SIP_CHANGED = TS3A(0x00AD9730), SIP_COPY = TS3A(0x00AD9920), SIP_COPY2 = TS3A(0x00AD99A0),
                   SIP_MANAGER = TS3A(0x004AFD20), SIP_WORLD = TS3A(0x011ECBC4);
struct SaveImposterCounters { volatile LONG mode; LONG lots, copied, asked, us, maxUs; };
extern "C" __declspec(dllexport) SaveImposterCounters ts3native_saveimposter = {};
typedef bool(__fastcall* SipBuildFn)(u8* model, void*, void** pkg, DWORD lo, DWORD hi);
typedef bool(__fastcall* SipChangedFn)(u8* imp, void*, DWORD lo, DWORD hi);
typedef bool(__cdecl* SipCopyFn)(void** pkg, void* from, DWORD lo, DWORD hi, DWORD toLo, DWORD toHi);
typedef void*(__cdecl* SipManagerFn)();
typedef void*(__fastcall* SipFindFn)(void* manager, void*, const DWORD* key);
static SipBuildFn g_sipBuild;
static SipChangedFn g_sipChanged;
static SipCopyFn g_sipCopy, g_sipCopy2;
static SipManagerFn g_sipManager;
static u8** g_sipWorld;

static void* SipFind(const u8* imp, DWORD group) {
    void* m = g_sipManager();
    const DWORD key[4] = {*(DWORD*)(imp + 0x30), *(DWORD*)(imp + 0x34), 0x01661233, group};
    return m ? (*(SipFindFn**)m)[0x44 / 4](m, NULL, key) : NULL;
}
static bool SipCopied(u8* imp, void** pkg, DWORD lo, DWORD hi) {
    const u8* lot = *(u8**)(imp + 0x2C);
    if (!*pkg || !lot || !*(DWORD*)(lot + 0x298) || g_sipChanged(imp, NULL, lo, hi)) return false;
    void* from = SipFind(imp, 0xB0 << 16 | 0xC507);  // a resource group
    if (!from) return false;  // the game would build it
    const DWORD ownLo = *(DWORD*)(imp + 0x30), ownHi = *(DWORD*)(imp + 0x34);
    // 0xADABA7: a model in this one package stays there, only its second resource is copied
    const u8* world = *g_sipWorld;
    const bool stays = *(DWORD*)(world + 0x1B4) && *(void**)(world + 0x80) == from;
    if (!stays && !g_sipCopy(pkg, from, ownLo, ownHi, lo, hi)) return false;
    void* second = SipFind(imp, 0x001064CA);
    if (second && (stays || second != from)) g_sipCopy2(pkg, second, ownLo, ownHi, lo, hi);  // its result does not count in the game either
    imp[0x24] = 0;
    return true;
}
static bool __fastcall SipSave(u8* model, void*, void** pkg, DWORD lo, DWORD hi) {
    SaveImposterCounters& c = ts3native_saveimposter;
    LARGE_INTEGER t0;
    QueryPerformanceCounter(&t0);
    const bool done = c.mode && SipCopied(model + 0x370, pkg, lo, hi);
    const bool ok = done || g_sipBuild(model, NULL, pkg, lo, hi);
    const LONG us = UsSince(t0);
    c.lots++, c.us += us, ++(done ? c.copied : c.asked);
    Max(&c.maxUs, us);
    return ok;
}
static void SipReport() {  // end of the world write (FpSaveEnd)
    SaveImposterCounters& c = ts3native_saveimposter;
    if (!c.lots) return;
    Log("save imposters: mode %ld, %ld lots in %ld ms, longest %ld us; copied here %ld, by the render thread %ld", c.mode, c.lots, c.us / 1000, c.maxUs, c.copied, c.asked);
    c.lots = c.copied = c.asked = c.us = c.maxUs = 0;
}
static void InstallSaveImposter(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"SaveImposter", L"Enabled", 1, ini);  // 2 = installed and counting, switch off
    if (!on || !SIP_SITE || !SIP_BUILD || !SIP_CHANGED || !SIP_COPY || !SIP_COPY2 || !SIP_MANAGER || !SIP_WORLD) return;
    g_sipBuild = (SipBuildFn)(uintptr_t)SIP_BUILD, g_sipChanged = (SipChangedFn)(uintptr_t)SIP_CHANGED;
    g_sipCopy = (SipCopyFn)(uintptr_t)SIP_COPY, g_sipCopy2 = (SipCopyFn)(uintptr_t)SIP_COPY2, g_sipManager = (SipManagerFn)(uintptr_t)SIP_MANAGER;
    g_sipWorld = (u8**)(uintptr_t)SIP_WORLD;
    const CallSite s[] = {{SIP_SITE, SIP_BUILD, (void*)SipSave}};
    if (!PatchCalls("save imposters", s, 1)) return;
    ts3native_saveimposter.mode = on == 1;
    Log("save imposters: the distant model of an unchanged lot is copied by the thread that saves (switch %ld)", ts3native_saveimposter.mode);
}
