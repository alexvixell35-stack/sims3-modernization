// docs/2101: [OpenUrl] which way an address goes, and what comes back
#pragma once
static int g_ouTestShell, g_ouTestOrig;
static INT_PTR g_ouTestAnswer;
static HINSTANCE WINAPI OuTestShell(HWND, LPCWSTR verb, LPCWSTR file, LPCWSTR args, LPCWSTR, INT) {
    assert(!wcscmp(verb, L"open") && file && !args);
    g_ouTestShell++;
    return (HINSTANCE)g_ouTestAnswer;
}
static const wchar_t* __cdecl OuTestCommand(wchar_t* buf, DWORD bytes) { assert(bytes == 0x1000); wcscpy_s(buf, bytes / 2, L"x.exe %1"); return buf; }
static const wchar_t* __cdecl OuTestNoCommand(wchar_t*, DWORD) { return NULL; }
static bool __cdecl OuTestOrig(const wchar_t*) { g_ouTestOrig++; return true; }
static void TestOpenUrl() {
    // a web page goes to the browser of the player, also without the registry entry; its errors come back as "not opened"
    g_ouTestAnswer = 42;
    assert(OuOpen(L"http://www.thesims3.com/", OuTestShell, OuTestNoCommand, OuTestOrig) && g_ouTestShell == 1 && !g_ouTestOrig);
    assert(OuOpen(L"HTTPS://www.thesims3.com/?a=b&c=%20", OuTestShell, OuTestCommand, OuTestOrig) && g_ouTestShell == 2 && !g_ouTestOrig);
    g_ouTestAnswer = 31;  // SE_ERR_NOASSOC
    assert(!OuOpen(L"http://www.thesims3.com/", OuTestShell, OuTestCommand, OuTestOrig) && g_ouTestShell == 3 && !g_ouTestOrig);
    // anything else never reaches ShellExecuteW, and never EA's code without the registry entry
    const wchar_t* const other[] = {L"\\\\server\\share\\x.exe", L"C:\\x.exe", L"file:///C:/x.exe", L"httpx://a", L"www.thesims3.com", L""};
    for (int i = 0; i < 6; i++) {
        assert(OuOpen(other[i], OuTestShell, OuTestCommand, OuTestOrig) && g_ouTestOrig == i + 1);
        assert(!OuOpen(other[i], OuTestShell, OuTestNoCommand, OuTestOrig) && g_ouTestOrig == i + 1);
    }
    assert(!OuOpen(NULL, OuTestShell, OuTestCommand, OuTestOrig) && g_ouTestShell == 3);
}
