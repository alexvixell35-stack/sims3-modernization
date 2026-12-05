// TestNatAudit (docs/942): self-checks for the stability-audit fixes. Included by selftest.cpp after crashreport-test.h
// and userdiag-test.h.

// §5 WToA: a text that fits converts as WideCharToMultiByte does; one that does not leaves "" (never unterminated)
static void TestNatWToA() {
    char b[8];
    memset(b, 'x', sizeof(b));
    assert(WToA(CP_ACP, L"abc", b) == 4 && !strcmp(b, "abc"));
    memset(b, 'x', sizeof(b));
    assert(WToA(CP_ACP, L"abcdefg", b) == 8 && !strcmp(b, "abcdefg"));  // exactly full
    memset(b, 'x', sizeof(b));
    assert(WToA(CP_ACP, L"abcdefgh", b) == 0 && b[0] == 0);  // one over: was unterminated before docs/942
    memset(b, 'x', sizeof(b));
    assert(WToA(CP_UTF8, L"éééé", b) == 0 && b[0] == 0);  // 8 UTF-8 bytes + terminator
    assert(WToA(CP_ACP, NULL, b) == 0 && b[0] == 0);
    assert(WToA(CP_ACP, L"a", b, 0) == 0 && WToA(CP_ACP, L"a", NULL, 4) == 0);
    char one[1] = {'x'};
    assert(WToA(CP_ACP, L"", one) == 1 && one[0] == 0 && WToA(CP_ACP, L"a", one) == 0 && one[0] == 0);
    // adaptdiag's [Escalate] reader: a long line is skipped, not copied
    wchar_t lng[200];
    for (int i = 0; i < 199; i++) lng[i] = L'a';
    lng[199] = 0;
    char a[96];
    assert(!WToA(CP_ACP, lng, a) && !a[0]);
    printf("nataudit: WToA ok\n");
}

// §4 CrModOf from many threads: rows are claimed once, a match is never half-written, the count never reads past the table
static const DWORD* g_natMods;
static volatile LONG g_natBad, g_natGo;
static DWORD WINAPI NatCrModThread(LPVOID p) {
    const int me = (int)(uintptr_t)p;
    while (!g_natGo) YieldProcessor();
    for (int i = 0; i < 4000; i++) {
        DWORD base = 0;
        const DWORD a = g_natMods[(i + me) % 3];
        const char* n = CrModOf(a, &base, false);
        if (!n || !n[0] || strnlen(n, 64) == 64) InterlockedIncrement(&g_natBad);
    }
    return 0;
}
static void TestNatCrModOf() {
    // the module bases (the header page is always a committed image page): base + 0x1000 is reserved, not committed, where a
    // DLL's sections are 64 KB aligned (Windows 11 and the CI runner's kernel32), and CrModOf rightly returns NULL there
    const DWORD mods[3] = {(DWORD)(uintptr_t)GetModuleHandleW(L"kernel32.dll"), (DWORD)(uintptr_t)GetModuleHandleW(L"ntdll.dll"),
                           (DWORD)(uintptr_t)GetModuleHandleW(NULL)};
    g_natMods = mods;
    memset(g_crMods, 0, sizeof(g_crMods)), g_crModN = 0;
    HANDLE th[8];
    for (int i = 0; i < 8; i++) th[i] = CreateThread(NULL, 0, NatCrModThread, (LPVOID)(uintptr_t)i, 0, NULL);
    g_natGo = 1;
    WaitForMultipleObjects(8, th, TRUE, INFINITE);
    for (HANDLE h : th) CloseHandle(h);
    assert(g_natBad == 0);
    assert(g_crModN >= 3 && g_crModN <= 3 * 8);  // a race may claim a duplicate row per thread, never more
    // a full table: names come from the thread's own row, nothing is written past g_crMods, the count does not grow
    memset(g_crMods, 0, sizeof(g_crMods)), g_crModN = 32;
    DWORD base = 0;
    const char* n = CrModOf(mods[0], &base, false);
    assert(n && !_stricmp(n, "kernel32") && n == t_crModOver.name && g_crModN == 32 && !g_crMods[31].base);
    memset(g_crMods, 0, sizeof(g_crMods)), g_crModN = 0;
    n = CrModOf(mods[0], &base, false);
    assert(n == g_crMods[0].name && g_crMods[0].base == base && g_crModN == 1);
    assert(CrModOf(mods[0], &base, false) == n && g_crModN == 1);  // cached
    memset(g_crMods, 0, sizeof(g_crMods)), g_crModN = 0;
    printf("nataudit: CrModOf threads ok\n");
}

// §4 one memory sample at a time; the exit sample still runs when a killed worker left the lock held
static volatile LONG g_natSampled;
static DWORD WINAPI NatSampleThread(LPVOID) {
    UdMemSample("diag: memory at nataudit");
    InterlockedExchange(&g_natSampled, 1);
    return 0;
}
static void TestNatMemSampleLock() {
    AcquireSRWLockExclusive(&g_udSampleLock);  // as the worker inside a walk
    HANDLE t = CreateThread(NULL, 0, NatSampleThread, NULL, 0, NULL);
    assert(t && WaitForSingleObject(t, 200) == WAIT_TIMEOUT && !g_natSampled);  // the mark waits
    UdMemSampleAtExit("diag: memory at nataudit exit");  // the exit sample does not
    ReleaseSRWLockExclusive(&g_udSampleLock);
    assert(WaitForSingleObject(t, 10000) == WAIT_OBJECT_0 && g_natSampled);
    CloseHandle(t);
    assert(TryAcquireSRWLockExclusive(&g_udSampleLock));  // released after each sample
    ReleaseSRWLockExclusive(&g_udSampleLock);
    printf("nataudit: memory sample lock ok\n");
}

static void TestNatAudit() {
    TestNatWToA();
    TestNatCrModOf();
    TestNatMemSampleLock();
}
