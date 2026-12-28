// [OpenUrl] Enabled (default 1), docs/2101, EA-006. 0x747060 opens a web page outside the game. [verified, capstone]
// EA takes the program from HKEY_CLASSES_ROOT\htmlfile\shell\open\command, which is Internet Explorer whatever browser the player
// uses, leaves its "%1" in the command line, waits up to 5 s for the program on the calling thread and says true when it did not
// start. Without that registry entry 0x745C80 returns null and 0x40B700 reads through it: the game crashes.
// Fix: http and https addresses go to ShellExecuteW, the way of EA's own second branch in the function. Any other address keeps
// EA's way (ShellExecuteW would run a program), and is refused when the registry entry is missing.
static const DWORD OU_OPEN = TS3A(0x00747060), OU_COMMAND = TS3A(0x00745C80);
static const u8 kOuOpenPro[5] = {0xB8, 0x64, 0x10, 0x00, 0x00};                                       // mov eax,1064h
static const u8 kOuCommandPro[10] = {0x83, 0xEC, 0x08, 0x56, 0x8D, 0x44, 0x24, 0x04, 0x50, 0x68};     // the reader of the registry entry
typedef bool(__cdecl* OuOpenFn)(const wchar_t* url);
typedef const wchar_t*(__cdecl* OuCommandFn)(wchar_t* buf, DWORD bytes);
typedef HINSTANCE(WINAPI* OuShellFn)(HWND, LPCWSTR, LPCWSTR, LPCWSTR, LPCWSTR, INT);
static OuOpenFn g_ouOrig;
static OuShellFn g_ouShell;
static bool OuIsWeb(const wchar_t* url) { return url && (!_wcsnicmp(url, L"http://", 7) || !_wcsnicmp(url, L"https://", 8)); }
static bool OuOpen(const wchar_t* url, OuShellFn shell, OuCommandFn command, OuOpenFn orig) {
    if (OuIsWeb(url)) return (INT_PTR)shell(NULL, L"open", url, NULL, NULL, SW_SHOWNORMAL) > 32;  // 32 and less are its errors
    wchar_t buf[0x800];
    return url && command(buf, sizeof(buf)) && orig(url);
}
static bool __cdecl OuOpenHook(const wchar_t* url) {
    const bool web = OuIsWeb(url), ok = OuOpen(url, g_ouShell, (OuCommandFn)(uintptr_t)OU_COMMAND, g_ouOrig);
    Log("open url: %s, %s", web ? "web page to the default browser" : "not a web page, EA's way", ok ? "opened" : "not opened");
    return ok;
}
static void InstallOpenUrl(const wchar_t* ini) {
    if (!OU_OPEN || !OU_COMMAND || !GetPrivateProfileIntW(L"OpenUrl", L"Enabled", 1, ini)) return;
    HMODULE shell = GetModuleHandleW(L"shell32.dll");  // the game imports it
    g_ouShell = shell ? (OuShellFn)GetProcAddress(shell, "ShellExecuteW") : NULL;
    if (!g_ouShell || !Matches((const u8*)(uintptr_t)OU_COMMAND, kOuCommandPro, sizeof(kOuCommandPro))) { Log("SKIP open url: other code at 0x%08X", OU_COMMAND); return; }
    InstallDetour("open url", OU_OPEN, kOuOpenPro, sizeof(kOuOpenPro), (void*)OuOpenHook, &g_ouOrig);
}
