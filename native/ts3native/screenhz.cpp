// [ScreenHz] (2026-12-26): the screen runs at a lower refresh rate while the game is open. docs/2070.
//
// On a laptop whose screen hangs on the processor's own graphics, Windows draws the desktop there at the screen's rate, and processor,
// graphics card and that part share one power and heat limit. [measured, 240 Hz laptop, bridge, game capped at 60 fps, 1225cc, one game
// load, changed back and forth: frames of 25 ms and more 530 and 71 a minute at 240 Hz, 14 and 16 at 60 Hz] A game capped at 60 shows
// nothing more at 240. The mode is temporary (CDS_FULLSCREEN): Windows restores the user's own when the game ends or is killed [tested].
static bool ShzWanted(DWORD now, LONG want) { return want >= 24 && now > (DWORD)want; }  // 0 and 1 = the driver's default rate: left alone

static BOOL CALLBACK ShzWindow(HWND w, LPARAM found) {
    DWORD pid = 0;
    RECT r;
    GetWindowThreadProcessId(w, &pid);
    if (pid != GetCurrentProcessId() || !IsWindowVisible(w) || !GetClientRect(w, &r) || r.right < 640) return TRUE;
    *(HWND*)found = w;
    return FALSE;
}
static DWORD WINAPI ShzThread(void* arg) {
    const LONG want = (LONG)(uintptr_t)arg;
    HWND w = NULL;
    for (int i = 0; i < 300 && !w; i++) Sleep(1000), EnumWindows(ShzWindow, (LPARAM)&w);
    if (!w) return 0;
    Sleep(5000);  // the game and Apex set their own window first
    MONITORINFOEXW m = {};
    m.cbSize = sizeof m;
    DEVMODEW d = {}, x = {};
    d.dmSize = x.dmSize = sizeof d;
    if (!GetMonitorInfoW(MonitorFromWindow(w, MONITOR_DEFAULTTONEAREST), &m) || !EnumDisplaySettingsW(m.szDevice, ENUM_CURRENT_SETTINGS, &d)) return 0;
    const DWORD was = d.dmDisplayFrequency;
    if (!ShzWanted(was, want)) { Log("screen rate: %lu Hz stays (Hz=%ld)", was, want); return 0; }
    DWORD best = 0;  // the lowest rate of this very mode that is not under the wish
    for (DWORD i = 0; EnumDisplaySettingsW(m.szDevice, i, &x); i++)
        if (x.dmPelsWidth == d.dmPelsWidth && x.dmPelsHeight == d.dmPelsHeight && x.dmBitsPerPel == d.dmBitsPerPel &&
            x.dmDisplayFrequency + 1 >= (DWORD)want && x.dmDisplayFrequency < was && (!best || x.dmDisplayFrequency < best)) best = x.dmDisplayFrequency;
    if (!best) { Log("screen rate: no rate from %ld Hz on under %lu Hz for this mode", want, was); return 0; }
    d.dmDisplayFrequency = best, d.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_BITSPERPEL | DM_DISPLAYFREQUENCY;
    const LONG res = ChangeDisplaySettingsExW(m.szDevice, &d, NULL, CDS_FULLSCREEN, NULL);
    Log("%s screen rate: %lu -> %lu Hz while the game is open (result %ld)", res ? "FAIL" : "OK  ", was, best, res);
    return 0;
}
static void InstallScreenHz(const wchar_t* ini) {
    const int want = GetPrivateProfileIntW(L"ScreenHz", L"Hz", 0, ini);
    if (want < 24) return;
    const HANDLE t = CreateThread(NULL, 0, ShzThread, (void*)(uintptr_t)want, 0, NULL);
    if (t) CloseHandle(t);
}
