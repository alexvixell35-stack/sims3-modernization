// [RmNames] TEST BUILDS ONLY: script names for a profile. Reads "rmnames-in.txt" (hex addresses of MonoMethod, one a line) beside the exe and writes
// "rmnames-out.txt" (address name). Every read is guarded: a wrong address gives an empty name.
static DWORD g_rnTick;
static DWORD RnRd(DWORD a) { __try { return *(volatile DWORD*)(uintptr_t)a; } __except (EXCEPTION_EXECUTE_HANDLER) { return 0; } }
static bool RnStr(DWORD a, char* out, int cap) {
    __try {
        const volatile char* const s = (const volatile char*)(uintptr_t)a;
        int i = 0;
        if (a < 0x10000) return false;
        for (; i < cap - 1 && s[i]; ++i) { if (s[i] <= 32 || s[i] > 126) return false; out[i] = s[i]; }
        out[i] = 0;
        return i > 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
static void RnName(DWORD m, char* out, int cap) {
    char n[160], c[160], o[160], ns[160];
    out[0] = 0;
    DWORD k = RnRd(m + 8);
    if (!k || !RnStr(RnRd(m + 0x18), n, 160) || !RnStr(RnRd(k + 0x34), c, 160)) return;
    char full[640];
    strncpy_s(full, 640, c, _TRUNCATE);
    if (!RnStr(RnRd(k + 0x38), ns, 160)) ns[0] = 0;
    for (int g = 0; g < 3; ++g) {
        k = RnRd(k + 0x28);
        if (!k || !RnStr(RnRd(k + 0x34), o, 160)) break;
        char t[640];
        _snprintf_s(t, 640, _TRUNCATE, "%s+%s", o, full);
        strncpy_s(full, 640, t, _TRUNCATE);
        if (!RnStr(RnRd(k + 0x38), ns, 160)) ns[0] = 0;
    }
    _snprintf_s(out, cap, _TRUNCATE, "%s%s%s.%s", ns, ns[0] ? "." : "", full, n);
}
static char g_rnDir[MAX_PATH];
static const char* RnPath(const char* f, char* b) { _snprintf_s(b, MAX_PATH, _TRUNCATE, "%s%s", g_rnDir, f); return b; }
static void __cdecl RnPump() {
    const DWORD now = GetTickCount();
    if (now - g_rnTick < 1000) return;
    g_rnTick = now;
    char pi[MAX_PATH], pt[MAX_PATH], po[MAX_PATH];
    RnPath("rmnames-in.txt", pi); RnPath("rmnames-out.tmp", pt); RnPath("rmnames-out.txt", po);
    if (GetFileAttributesA(pi) == INVALID_FILE_ATTRIBUTES) return;
    FILE* in = nullptr; FILE* out = nullptr;
    if (fopen_s(&in, pi, "r") || !in) return;
    if (fopen_s(&out, pt, "w") || !out) { fclose(in); return; }
    char line[32], name[900];
    while (fgets(line, 32, in)) {
        const DWORD m = strtoul(line, nullptr, 16);
        if (!m) continue;
        RnName(m, name, 900);
        fprintf(out, "%08lX %s\n", m, name);
    }
    fclose(in); fclose(out);
    DeleteFileA(pi);
    MoveFileExA(pt, po, MOVEFILE_REPLACE_EXISTING);
    Log("rmnames: answered");
}
static bool ApplyRmNames(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"RmNames", L"Enabled", 0, ini)) return false;
    GetModuleFileNameA(nullptr, g_rnDir, MAX_PATH);
    char* const cut = strrchr(g_rnDir, '\\');
    if (cut) cut[1] = 0;
    SimPumpAdd(RnPump, "rmnames");
    Log("OK   rmnames: test tool");
    return true;
}
