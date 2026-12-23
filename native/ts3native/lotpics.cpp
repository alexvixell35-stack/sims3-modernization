// [LotPictures] (docs/2058): a save does not wait a minute for a lot picture. Included by ts3native.cpp.
//
// OptionsModel.SaveGameSynchronous puts "Saving..." up and asks for a picture of the active lot, of the household and of every lot that has none
// (IC 0x778CC0). The script task sleeps until they are drawn. The picture service (0xD5A3xx, request state +0x108) first asks for the finest room
// light of the lot (0xD5A809 -> 0xAE06E0 -> 0xADC180: lot lighting +0x4D). Unless the camera is on that lot, this throws away the light it has:
// 0x6A5EF0 -> 0x6A5C90 starts every room again. Then the service looks once a frame if each room has its last of three stages (0xD5BE2F ->
// 0xAE06B0 -> 0xADBC30: +0x104 == 2). After the picture 0xAE6290 takes the wish back, and every room starts again.
// [measured, Icopolis, home lot with 6 levels and 29 rooms: 59 s for one picture. Nothing of that light is seen but in one small picture, drawn from
// outside]
// Fix: the lot keeps the light it has, and the picture waits only until every room has one (0xADBBA0, the game's own test for a lot that
// streams in).
static const DWORD LPC_SITE = TS3A(0x00D5BE2F), LPC_READY = TS3A(0x00AE06B0), LPC_FINE_SITE = TS3A(0x00D5A809), LPC_FINE = TS3A(0x00AE06E0), LPC_LIT = TS3A(0x00ADBBA0);
struct LotPicCounters { volatile LONG mode; LONG pictures, waitMs, longestMs, looks, kept; };
extern "C" __declspec(dllexport) LotPicCounters ts3native_lotpics = {};
typedef bool(__fastcall* LpcReadyFn)(u8* lot);
static LpcReadyFn g_lpcReady, g_lpcFine, g_lpcLit;
static struct { u64 lot; DWORD from, at; LONG looks; } g_lpcWait;  // render thread only

static bool __fastcall LpcAskFine(u8* lot) {
    if (!ts3native_lotpics.mode) return g_lpcFine(lot);
    if (!*(u8**)(lot + 0x23C)) return false;  // no room light yet: ask again next frame, as the game does
    ts3native_lotpics.kept++;
    return true;
}
static bool __fastcall LpcLook(u8* lot) {
    LotPicCounters& c = ts3native_lotpics;
    u8* light = *(u8**)(lot + 0x23C);
    const bool ready = c.mode && light ? g_lpcLit(light) : g_lpcReady(lot);
    const u64 id = *(u64*)(*(u8**)(lot + 0x18) + 0x48);
    const DWORD now = GetTickCount();
    if (g_lpcWait.lot != id || now - g_lpcWait.at > 1000) g_lpcWait = {id, now, now, 0};
    g_lpcWait.at = now, g_lpcWait.looks++, c.looks++;
    if (!ready) return false;
    const LONG ms = (LONG)(now - g_lpcWait.from);
    c.pictures++, c.waitMs += ms;
    Max(&c.longestMs, ms);
    if (c.pictures <= 200 || !(c.pictures & 63))
        Log("lot picture: mode %ld, lot %08lX%08lX ready after %ld ms, %ld looks; %ld pictures waited %ld ms", c.mode, (DWORD)(id >> 32), (DWORD)id, ms,
            g_lpcWait.looks, c.pictures, c.waitMs);
    g_lpcWait.lot = 0;
    return true;
}
static void InstallLotPictures(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"LotPictures", L"Enabled", 1, ini);  // 2 = installed and logging, switch off
    if (!on || !LPC_SITE || !LPC_FINE_SITE || !LPC_LIT) return;
    g_lpcReady = (LpcReadyFn)(uintptr_t)LPC_READY, g_lpcFine = (LpcReadyFn)(uintptr_t)LPC_FINE, g_lpcLit = (LpcReadyFn)(uintptr_t)LPC_LIT;
    const CallSite s[] = {{LPC_SITE, LPC_READY, (void*)LpcLook}, {LPC_FINE_SITE, LPC_FINE, (void*)LpcAskFine}};
    if (!PatchCalls("lot pictures", s, 2)) return;
    ts3native_lotpics.mode = on == 1;
    Log("lot pictures: drawn with the room light the lot has (switch %ld)", ts3native_lotpics.mode);
}
