// TestPlayed (played.cpp, docs/14 section 8.6). Included by selftest.cpp. Pure helpers only: key check, id parse, file
// text parse (comments, blanks, CRLF, duplicates, corrupt lines, overflow, cap).
static void TestPlayed() {
    assert(PlKeyOk("MultiGen-Test-BP.sims3"));
    assert(PlKeyOk("unsaved_SunsetValley"));
    assert(!PlKeyOk(""));
    assert(!PlKeyOk(".hidden"));
    assert(!PlKeyOk("a b"));
    assert(!PlKeyOk("..\\x"));
    assert(!PlKeyOk("a/b"));
    char longKey[120];
    memset(longKey, 'a', 101);
    longKey[101] = 0;
    assert(!PlKeyOk(longKey));

    u64 id = 0;
    const char* s = "  1234567890123 \r";
    assert(PlParseId(s, s + strlen(s), &id) && id == 1234567890123ULL);
    s = "18446744073709551615";
    assert(PlParseId(s, s + strlen(s), &id) && id == ~0ULL);
    s = "18446744073709551616";  // overflow
    assert(!PlParseId(s, s + strlen(s), &id));
    s = "0";
    assert(!PlParseId(s, s + strlen(s), &id));
    s = "12x";
    assert(!PlParseId(s, s + strlen(s), &id));

    u64 ids[4];
    int bad = -1;
    const char* txt = "# header\r\n# save X\r\n\r\n42\r\n 7 \n42\nnot an id\n99999999999999999999999\n8";
    int n = PlParse(txt, strlen(txt), ids, 4, &bad);
    assert(n == 3 && ids[0] == 42 && ids[1] == 7 && ids[2] == 8 && bad == 2);
    n = PlParse("", 0, ids, 4, &bad);
    assert(n == 0 && bad == 0);
    txt = "1\n2\n3\n4\n5\n";
    n = PlParse(txt, strlen(txt), ids, 4, &bad);  // cap: the rest dropped, not counted as bad
    assert(n == 4 && bad == 1);
    static const char junk[] = "\xFF\xFE\0x\n5";  // binary garbage: skipped, never a crash
    n = PlParse(junk, sizeof(junk) - 1, ids, 4, &bad);
    assert(n == 1 && ids[0] == 5 && bad == 1);

    // docs/924 §4 stone line: a comment to the household parser, read by PlStoneOf (last one wins, bad id = none)
    txt = "# header\r\n# stone 77\r\n42\n";
    n = PlParse(txt, strlen(txt), ids, 4, &bad);
    assert(n == 1 && ids[0] == 42 && bad == 0);
    assert(PlStoneOf(txt, strlen(txt)) == 77);
    txt = "# stone 5\n# stone 6\n";
    assert(PlStoneOf(txt, strlen(txt)) == 6);
    txt = "# stone x\n#stone 7\n7\n";
    assert(PlStoneOf(txt, strlen(txt)) == 0);
    assert(PlStoneOf("", 0) == 0);

    // save stamp: last line of the file, cut off = none; a full set loses the "since new" mark. Unsaved key: no file is written
    txt = "1\n# seal 90\n";
    assert(PlStoneOf(txt, strlen(txt), "# seal ") == 90 && PlStoneOf("1\n# sea", 8, "# seal ") == 0);
    txt = "1\n# sealnhd 44\n# seal 90\n";
    assert(PlStoneOf(txt, strlen(txt), "# seal ") == 90 && PlStoneOf(txt, strlen(txt), "# sealnhd ") == 44);
    auto ans = [](const char* l) { PlLine(l); return g_plAnswer == 1; };
    PlLine("open unsaved_seal w");
    assert(!ans("sealis 50"));
    PlLine("add 1"), PlLine("seal 50");
    assert(g_plSeal == 50 && !ans("sealis 50") && ans("ask 1"));  // no save file known at the save: matches nothing
    // a line that is not known or has no valid number never keeps the "yes" of the line before (docs/handoff/lostsim-repair-1222.md A1)
    for (const char* l : {"sealis 0", "sealis", "sealis x", "sealwhat 50", "seal 0", "saveas ../x w", ""}) assert(ans("ask 1") && !ans(l));
    char add[32];
    for (int i = 2; i <= kPlMax; i++) sprintf_s(add, "add %d", i), PlLine(add);
    assert(g_plN == kPlMax && ans("ask 1"));
    PlLine("add 999999");
    assert(!ans("ask 1") && ans("ask 2"));
    PlLine("open unsaved_seal w");
    assert(!ans("sealis 50"));
    g_plOpen = false;

    // docs/2016: household things of foreign lots; other comment lines are not taken, a list without its end line has no clock
    u64 own[2], nhd = 9;
    s = "# stone 5\r\n# own 7\r\n# own x\r\n# own 8\r\n# own 9\r\n# ownnhd 44\r\n12\r\n";
    assert(PlOwnOf(s, strlen(s), own, 2, &nhd) == 2 && own[0] == 7 && own[1] == 8 && nhd == 44);
    s = "# own 7\r\n";
    assert(PlOwnOf(s, strlen(s), own, 2, &nhd) == 1 && nhd == 0);

#if !defined(TS3A_RETAIL)
    // the list belongs to the save whose .nhd has the same bytes. An unsaved key: nothing is written to the sidecar folder
    wchar_t a[MAX_PATH], b[MAX_PATH];
    GetTempPathW(MAX_PATH, b);
    GetTempFileNameW(b, L"plo", 0, a), GetTempFileNameW(b, L"plo", 0, b);
    auto put = [](const wchar_t* f, const char* body) {
        HANDLE h = CreateFileW(f, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        DWORD w = 0;
        assert(h != INVALID_HANDLE_VALUE && WriteFile(h, body, (DWORD)strlen(body), &w, NULL)), CloseHandle(h);
    };
    auto same = [](const wchar_t* f) { wcscpy_s(g_clLoadNhd, f), PlLine("ownsame"); assert(!g_clLoadNhd[0]); return g_plAnswer == 1; };
    auto has = [](const char* q) { PlLine(q); return g_plAnswer == 1; };
    put(a, "world one"), put(b, "world one");
    const bool open0 = g_plOpen;
    PlLine("open unsaved_1 1");
    assert(g_plOpen && !same(b));  // no list yet
    PlLine("ownput 7"), wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(has("ownhas 7") && same(b) && !same(L""));  // EA's copy matches; no file noted = no match
    PlLine("ownput 8"), g_swDone[0] = 0, PlLine("ownend");  // a travel save or a failed one
    assert(has("ownhas 7") && !has("ownhas 8") && same(b));
    put(b, "world two");
    assert(!same(b));  // another save
    for (int i = 1; i <= kPlOwnMax + 1; i++) { char l[32]; SFmt(l, "ownput %d", i), PlLine(l); }
    wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(has("ownhas 4096") && !has("ownhas 4097") && !same(a));  // a cut list is never whole
    PlLine("ownput 9"), wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(same(a));  // the cut does not stick

    // a half-sent list is dropped at the next send and at the next open
    PlLine("ownput 5"), PlLine("ownbegin"), PlLine("ownput 6"), wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(!has("ownhas 5") && has("ownhas 6"));
    PlLine("ownput 5"), PlLine("open unsaved_2 1"), PlLine("ownput 6"), PlLine("ownend");
    assert(!has("ownhas 5") && has("ownhas 6"));
    {   // a file that cannot be read is kept, and merged once it can
        wchar_t tb[MAX_PATH], file[MAX_PATH];
        GetTempPathW(MAX_PATH, file), swprintf_s(tb, L"%sts3plblind-%lu", file, GetCurrentProcessId()), CreateDirectoryW(tb, NULL);
        g_plTestBase = tb;
        assert(PlPathIn(tb, "K", file));
        put(file, "5\r\n");
        HANDLE lk = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(lk != INVALID_HANDLE_VALUE);
        PlLine("open K w"), PlLine("add 6");
        assert(g_plBlind && has("ask 6"));
        CloseHandle(lk);
        PlLine("add 7");
        assert(!g_plBlind && has("ask 5") && has("ask 6") && has("ask 7"));
        PlLine("open K w");
        assert(has("ask 5") && has("ask 6") && has("ask 7") && has("whole"));

        // readable but over the buffer: unread as well, and nothing but the guard keeps it from being written over
        static char big[300 * 1024 + 1];
        memset(big, '#', sizeof big - 1);
        auto size = [](const wchar_t* f) {
            WIN32_FILE_ATTRIBUTE_DATA a = {};
            return GetFileAttributesExW(f, GetFileExInfoStandard, &a) ? a.nFileSizeLow : 0ul;
        };
        put(file, big);
        PlLine("open K w"), PlLine("add 8");
        assert(g_plBlind && size(file) == sizeof big - 1 && !has("whole"));

        // Save As while the old file is locked: the new one owes its households, over a second Save As and a reload
        wchar_t fileL[MAX_PATH], fileM[MAX_PATH];
        assert(PlPathIn(tb, "L", fileL) && PlPathIn(tb, "M", fileM));
        put(file, "5\r\n# stone 77\r\n");
        lk = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        PlLine("open K w"), PlLine("add 6"), PlLine("saveas L w"), PlLine("saveas M w");
        assert(has("ask 6") && !has("ask 5") && !has("whole"));
        PlLine("open M w");
        assert(has("ask 6") && !has("whole"));
        CloseHandle(lk);
        assert(has("ask 5") && has("whole") && has("stoneis 77"));
        PlLine("open M w");
        assert(has("ask 5") && has("ask 6") && !g_plFrom[0]);

        // Save As back onto the file still owed: not written over, merged once readable
        put(file, "5\r\n");
        lk = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        PlLine("open K w"), PlLine("add 6"), PlLine("saveas L w"), PlLine("saveas K w");
        assert(g_plBlind && !has("whole"));
        CloseHandle(lk);
        assert(has("ask 5") && has("ask 6") && has("whole"));
        PlLine("open K w");
        assert(has("ask 5") && has("ask 6"));

        // an owed file that owes another
        put(file, "5\r\n"), put(fileL, "6\r\n# from K\r\n"), put(fileM, "7\r\n# from L\r\n");
        PlLine("open M w"), PlLine("ask 1");
        assert(has("ask 5") && has("ask 6") && has("ask 7") && has("whole"));
        // locked for the whole session: the add is kept beside the file and the next load has it
        put(file, "5\r\n");
        wchar_t kept[MAX_PATH];
        swprintf_s(kept, L"%s.add", file);
        lk = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        PlLine("open K w"), PlLine("add 8");
        assert(g_plBlind && !has("whole"));
        CloseHandle(lk);
        g_plOpen = false, g_plN = 0;  // quit
        PlLine("open K w");
        assert(has("ask 5") && has("ask 8") && has("whole"));
        lk = CreateFileW(kept, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        PlLine("open K w");
        assert(!has("whole"));  // the kept adds cannot be read: unknown
        CloseHandle(lk);
        DeleteFileW(kept);
        // a lock that starts after a good load changes no answer
        PlLine("open K w");
        lk = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(has("ask 5") && has("whole"));
        CloseHandle(lk);
        g_plTestBase = L"";  // no user folder: unknown, not an empty set
        PlLine("open K w");
        assert(!has("whole"));
        g_plTestBase = tb;

        auto path = [&](const char* key, const wchar_t* suffix, wchar_t (&out)[MAX_PATH]) {
            assert(PlPathIn(tb, key, out));
            wcscat_s(out, suffix);
        };
        auto lock = [](const wchar_t* f) {
            // share 0 fails while any other process has the file just written open (a virus scanner under load): wait it out
            HANDLE h = INVALID_HANDLE_VALUE;
            for (const ULONGLONG t0 = GetTickCount64();; Sleep(10)) {
                h = CreateFileW(f, GENERIC_READ, 0, NULL, OPEN_ALWAYS, 0, NULL);
                if (h != INVALID_HANDLE_VALUE || GetLastError() != ERROR_SHARING_VIOLATION || GetTickCount64() - t0 > 5000) break;
            }
            if (h == INVALID_HANDLE_VALUE) printf("played: cannot lock %ls (%lu)\n", f, GetLastError());
            assert(h != INVALID_HANDLE_VALUE);
            return h;
        };
        wchar_t p[MAX_PATH], pa[MAX_PATH], pt[MAX_PATH], q[MAX_PATH], qa[MAX_PATH];
        path("P", L"", p), path("P", L".add", pa), path("N", L".tmp", pt), path("N", L"", q), path("N", L".add", qa);

        // an add that neither file takes stays pending: a reload has it, and the next line writes it
        put(p, "5\r\n");
        PlLine("open P w");
        lk = lock(p);
        HANDLE lka = lock(pa);
        PlLine("add 9"), PlLine("add 10"), PlLine("open P w");
        assert(has("ask 9") && has("ask 10") && !has("whole"));
        CloseHandle(lka), CloseHandle(lk);
        PlLine("ask 1");
        assert(!g_plPend);
        g_plOpen = false, g_plN = 0;  // quit
        PlLine("open P w");
        assert(has("ask 9") && has("ask 10") && has("ask 5"));
        // a torn earlier line does not swallow the next entry
        put(pa, "12");
        PlLine("open P w");
        lk = lock(p);
        PlLine("add 9");
        CloseHandle(lk);
        PlLine("open P w");
        assert(has("ask 12") && has("ask 9") && !has("ask 129"));
        DeleteFileW(pa);
        // Save As while the old file is locked and the new one cannot be written, nor at first its .add: the debt survives
        for (int locked = 0; locked < 2; locked++) {
            put(p, "5\r\n");
            assert(CreateDirectoryW(pt, NULL));
            lk = lock(p);
            lka = locked ? lock(qa) : INVALID_HANDLE_VALUE;
            PlLine("open P w"), PlLine("add 6"), PlLine("saveas N w");
            CloseHandle(lk);
            if (locked) PlLine("open N w"), assert(!strcmp(g_plFrom, "P"));  // the pending debt is loaded
            if (locked) CloseHandle(lka), PlLine("open unsaved_3 1");
            g_plOpen = false, g_plN = 0, g_plFrom[0] = 0;  // quit
            PlLine("open N w"), PlLine("ask 1");
            assert(has("ask 5") && has("ask 6"));
            RemoveDirectoryW(pt), DeleteFileW(q), DeleteFileW(qa), DeleteFileW(pa);
        }
        // the old key's .add is owed too
        put(p, "5\r\n"), put(pa, "4\r\n");
        lk = lock(pa);
        PlLine("open P w"), PlLine("saveas N w");
        assert(!has("whole"));
        CloseHandle(lk);
        assert(has("ask 4") && has("ask 5") && has("whole"));
        // two different owed files: only one is followed, so the set is not whole
        put(q, "5\r\n# from K\r\n"), put(qa, "# from P\r\n");
        PlLine("open N w");
        assert(!has("whole"));
        DeleteFileW(q), DeleteFileW(qa);
        // over an existing save that cannot be written: the .add keeps "partial" for the set it replaces
        put(q, "6\r\n"), assert(CreateDirectoryW(pt, NULL));
        PlLine("open R w"), PlLine("add 8"), PlLine("saveas N w");  // R: saved town with no file, unknown
        RemoveDirectoryW(pt), PlLine("open N w");
        assert(has("ask 6") && has("ask 8") && !has("whole"));
        path("R", L"", pa), DeleteFileW(pa), path("N", L".add", pa), DeleteFileW(pa), DeleteFileW(q), path("P", L".add", pa);
        // a header-only file and an add it cannot take: still unknown after a restart
        put(q, "# header only\r\n"), assert(CreateDirectoryW(pt, NULL));
        PlLine("open N w"), PlLine("add 8");
        RemoveDirectoryW(pt), PlLine("open N w");
        assert(has("ask 8") && !has("whole"));
        DeleteFileW(q), DeleteFileW(qa);
        // two files that owe each other end
        put(p, "5\r\n# from N\r\n"), put(q, "6\r\n# from P\r\n"), put(fileL, "7\r\n# from P\r\n"), DeleteFileW(pa);
        PlLine("open L w");
        for (int i = 0; i < 20; i++) PlLine("ask 1");
        assert(!g_plFrom[0] && has("ask 5") && has("ask 6"));
        DeleteFileW(p), DeleteFileW(q);
        // no file or no id in a saved game (renamed or copied save): unknown, for good
        PlLine("open R w");
        assert(!has("whole"));
        PlLine("add 9"), PlLine("open R w");
        assert(has("ask 9") && !has("whole"));
        PlLine("saveas N w"), PlLine("open N w");
        assert(!has("whole"));
        DeleteFileW(q), put(qa, "5\r\n");  // no file, only what it could not take
        PlLine("open N w");
        assert(has("ask 5") && !has("whole"));
        DeleteFileW(qa);
        put(q, "# header only\r\n");
        PlLine("open N w");
        assert(!has("whole"));
        PlLine("open unsaved_4 1");
        assert(has("whole"));
        PlLine("add 9"), PlLine("saveas S w"), PlLine("open S w");
        assert(has("whole"));
        path("R", L"", p), DeleteFileW(p), path("S", L"", p), DeleteFileW(p), DeleteFileW(q);

        // more households than the set holds, across the file and its .add: not whole
        {
            static char all[kPlMax * 8];
            int len = 0;
            for (int i = 0; i < kPlMax; i++) len += sprintf_s(all + len, sizeof all - len, "%d\n", 1000 + i);
            path("T", L"", p), path("T", L".add", pa);
            put(p, all), put(pa, "7\n");
            PlLine("open T w");
            assert(!has("whole"));
            DeleteFileW(p), DeleteFileW(pa);
        }

        g_plBlind = g_plPartial = false, g_plN = 0;
        DeleteFileW(file), DeleteFileW(fileL), DeleteFileW(fileM), g_plTestBase = NULL;
    }

    // the save stamp: the clock and the bytes of the save. "ownend" / "ownsame" need the same mark and still get it, in either order
    auto note = [](const wchar_t* f) { wcscpy_s(g_clLoadNhd, f); };
    PlLine("open unsaved_1 1"), PlLine("add 1");
    put(a, "town one"), put(b, "town one");
    PlLine("ownput 7"), wcscpy_s(g_swDone, a), PlLine("seal 50");
    PlLine("ownend"), g_swDone[0] = 0;  // the next save empties it
    assert(g_plSealNhd && g_plSealNhd == g_plOwnNhd);
    note(b), assert(!has("sealis 51") && !wcscmp(g_clLoadNhd, b));                  // a wrong clock leaves the mark
    assert(has("sealis 50") && !has("sealis 51") && has("ownsame"));                // sealis first
    assert(!has("sealis 50") && !has("ownsame"));                                   // each once per load
    note(b), assert(has("ownsame") && has("sealis 50") && !has("ownsame"));         // ownsame first
    assert(!has("sealis 50"));                                                      // no file noted
    note(L"C:\\no\\such.nhd"), assert(!has("sealis 50") && !has("ownsame"));         // not readable
    put(b, "town two");                                                             // same sidecar name, same clock, another town
    note(b), assert(!has("sealis 50") && !has("ownsame") && has("ask 1"));
    note(a), assert(has("ownsame")), PlLine("open unsaved_1 1");                    // a new game drops the mark kept for sealis
    assert(!g_plLoadMark[0] && !g_plLoadMark[1]);
    PlLine("seal 50"), note(a), assert(g_plSeal == 50 && !g_plSealNhd && !has("sealis 50"));  // the save's file was not known: no match
    assert(has("ownsame") == false && !g_clLoadNhd[0]);
    PlLine("open unsaved_1 1");
    DeleteFileW(a), DeleteFileW(b);
    g_plOwnN = 0, g_plOwnNhd = 0, g_plOpen = open0, g_plKey[0] = 0;
#endif
    // lost-Sim list (lostsim.cpp): channel answers without an open file, save twice, another save's mark, cut and changed files
    g_plOpen = false;
    auto lost = [](const char* l) { PlLine(l); return PlAnswer() == 1; };
    g_lsN = 0;
    assert(!lost("lostany") && lost("lostadd 11") && lost("lostadd 11") && lost("lostadd 12") && g_lsN == 2);
    assert(lost("lostany") && lost("lostis 11") && !lost("lostis 13") && !lost("ask 11"));
    assert(lost("lostdel 11") && !lost("lostis 11") && !lost("lostadd x") && !lost("lostload 0 ../x"));
    assert(lost("lostload 1 AnyKey") && g_lsN == 1);  // travel: memory stays
    wchar_t base[MAX_PATH], path[MAX_PATH];
    GetTempPathW(MAX_PATH, path);
    swprintf_s(base, L"%sts3lost-%lu", path, GetCurrentProcessId());
    CreateDirectoryW(base, NULL);
    assert(LsProbe(base, "K") && !LsProbe(L"", "K") && !LsWrite(L"", "K", 5));
    assert(LsWrite(base, "K", 5) && LsWrite(base, "K", 5));  // save twice
    g_lsN = 0;
    assert(LsRead(base, "K", 5) && g_lsN == 1 && g_ls[0] == 12);
    assert(LsRead(base, "K", 6) && g_lsN == 0);  // another save's mark
    assert(LsRead(base, "K", 5) && LsRead(base, "Other", 5) && g_lsN == 0);
    assert(LsRead(base, "K", 0) && g_lsN == 0);
    assert(LsWrite(base, "K", 7) && LsRead(base, "K", 7) && g_lsN == 0);  // an empty list is a whole list
#if !defined(TS3A_RETAIL)
    // the lines of one save in the order ts3fixes sends them: the list with a Sim in it still gets the mark after "seal" and "ownend"
    wchar_t world[MAX_PATH];
    GetTempFileNameW(base, L"nhd", 0, world);  // empty file: ClFileMark needs bytes
    assert(ClWriteAll(world, "town", 4));
    const bool lostOpen0 = g_plOpen;
    g_lsN = 0, wcscpy_s(g_swDone, world);
    PlLine("open unsaved_1 1");
    assert(LsAdd(77));
    PlLine("seal 50"), PlLine("ownput 7"), PlLine("ownend");
    assert(PlLostLine("lostsave S", base) == 1);
    assert(LsRead(base, "S", ClFileMark(world)) && g_lsN == 1 && g_ls[0] == 77);
    g_swDone[0] = 0;  // no file written: a list with a Sim in it says so
    assert(PlLostLine("lostsave S", base) == 0);
    g_lsN = 0, g_plN = 0, g_plSeal = g_plSealNhd = 0, g_plOwnN = 0, g_plOwnNhd = 0, g_plOpen = lostOpen0, g_plKey[0] = 0;
    DeleteFileW(world);
#endif
    u64 got[4];
    char good[96];
    const u64 two[2] = {11, 12};
    int len = sprintf_s(good, "# lost 1\n11\n12\n# end 2 %llu\n", LsCheck(two, 2));
    assert(LsParse(good, len, got, 4) == 2 && got[1] == 12);
    for (int cut = 0; cut < len; cut++) assert(LsParse(good, cut, got, 4) == -1);  // truncated anywhere
    assert(LsParse(good, len, got, 1) == -1);
    good[10] = '3';  // damaged id: 11 -> 31
    assert(LsParse(good, len, got, 4) == -1);
    assert(LsPathIn(base, "K", 5, path));
    HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    DWORD w;
    WriteFile(h, good, (DWORD)len, &w, NULL);
    CloseHandle(h);
    g_lsN = 1;
    assert(!LsRead(base, "K", 5) && g_lsN == 0);
    for (int i = 0; i < kLsMax; i++) assert(LsAdd(1000 + i));
    assert(!LsAdd(5) && LsAdd(1000));
    for (u64 m = 20; m < 40; m++) assert(LsWrite(base, "P", m));  // pruned to the newest kLsKeep
    int files = 0;
    WIN32_FIND_DATAW f;
    wchar_t pat[MAX_PATH];
    swprintf_s(pat, L"%s\\ts3native\\lost\\*", base);
    HANDLE fh = FindFirstFileW(pat, &f);
    do {
        if (f.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) continue;
        files += f.cFileName[0] == L'P';
        swprintf_s(path, L"%s\\ts3native\\lost\\%s", base, f.cFileName);
        DeleteFileW(path);
    } while (FindNextFileW(fh, &f));
    FindClose(fh);
    assert(files == kLsKeep);
    swprintf_s(path, L"%s\\ts3native\\lost", base);
    RemoveDirectoryW(path);
    swprintf_s(path, L"%s\\ts3native", base);
    RemoveDirectoryW(path);
    RemoveDirectoryW(base);
    g_lsN = 0;
}

// Per-save rows (simrows.cpp) through the real channel lines and real files, in a folder of its own
static int g_rowFullLines;
static void TestSimRows() {
#if !defined(TS3A_RETAIL)
    wchar_t dir[MAX_PATH], tmp[MAX_PATH], sv[MAX_PATH], one[MAX_PATH], two[MAX_PATH], f1[MAX_PATH], f2[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp);
    swprintf_s(dir, L"%sts3rows-%lu", tmp, GetCurrentProcessId());
    g_plTestBase = dir;
    swprintf_s(sv, L"%s\\Saves", dir);
    swprintf_s(one, L"%s\\My Town.sims3", sv), swprintf_s(two, L"%s\\Two.sims3", sv);
    CreateDirectoryW(dir, NULL), CreateDirectoryW(sv, NULL), CreateDirectoryW(one, NULL), CreateDirectoryW(two, NULL);
    swprintf_s(f1, L"%s\\W.nhd", one), swprintf_s(f2, L"%s\\W.nhd", two);
    auto put = [](const wchar_t* f, const char* body, size_t len) {
        HANDLE h = CreateFileW(f, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        DWORD w = 0;
        assert(h != INVALID_HANDLE_VALUE && WriteFile(h, body, (DWORD)len, &w, NULL)), CloseHandle(h);
    };
    auto ok = [](const char* l) { PlLine(l); return PlAnswer() == 1; };
    auto val = [](int field) { u64 v = 0; for (int b = 0; b < 64; b++) v |= (u64)PlRowBit(field * 64 + b) << b; return v; };
    auto saved = [&](const wchar_t* f, const char* bytes) { put(f, bytes, strlen(bytes)), wcscpy_s(g_swDone, f); };
    auto load = [&](const char* key, const wchar_t* f, const char* rowload) {
        char l[160];
        wcscpy_s(g_clLoadNhd, f), SFmt(l, "open %s 1", key), PlLine(l);
        return ok(rowload);
    };
    const bool open0 = g_plOpen;
    g_plOpen = g_rowReady = false, g_swDone[0] = g_clLoadNhd[0] = 0;
    assert(!ok("rowload 0 W.world") && !ok("rowput butler 1 2"));  // no store open
    assert(ok("open unsaved_1 1") && !ok("rowput butler 1 2") && !ok("rowload 1 W.world") && !ok("rowload 2 W.world"));
    assert(ok("rowload 0 W.world"));
    // put, get, replace, remove, keys by owner, bad lines
    assert(ok("rowput butler 5 0 18446744073709551615 3") && ok("rowget butler 5") && val(0) == 5 && val(1) == 3 && !val(2) && val(3) == ~0ULL && val(4) == 3);
    assert(!ok("rowget mummy 5") && val(1) == 0 && !ok("rowget butler 6"));
    assert(ok("rowput butler 5 9") && g_rowLiveN == 1 && ok("rowget butler 5") && val(1) == 1 && val(2) == 9 && val(3) == 0);
    assert(ok("rowput butler 0") && ok("rowput mummy 5 1 2 3 4 5 6 7 8") && !ok("rowput mummy 6 1 2 3 4 5 6 7 8 9"));
    assert(!ok("rowput Butler 1 1") && !ok("rowput a_b 1 1") && !ok("rowput abcdefghijklmnop 1 1") && !ok("rowput butler x") && !ok("rowput butler"));
    assert(ok("rowat butler 0") && ok("rowat butler 1") && !ok("rowat butler 2") && ok("rowat mummy 0") && val(9) == 8);
    assert(ok("rowdel butler 0") && ok("rowdel butler 0") && !ok("rowget butler 0") && g_rowLiveN == 2);
    // a failed save, a folder that is no save: nothing written, live stays. First save: the name comes from the written file
    assert(!ok("rowsave") && g_rowSavedN == 0 && PlUnsaved(g_plKey));
    saved(f1, "town 1");
    wchar_t odd[MAX_PATH];
    swprintf_s(odd, L"%s\\W.nhd", sv), saved(odd, "town 1");
    assert(!ok("rowsave") && g_rowLiveN == 2);
    saved(f1, "town 1");
    assert(ok("rowsave") && !strcmp(g_plKey, "My_Town.sims3") && g_swDone[0]);
    // not saved yet: an "add" writes the file without them, and a second "open" leaves live alone
    assert(ok("rowput butler 7 1")), PlLine("add 77");
    assert(ok("open My_Town.sims3 1") && g_rowSavedN == 2 && g_rowLiveN == 3 && ok("ask 77"));
    // Save As while ts3fixes still sends the old name: the old file keeps its rows, the new one gets all
    saved(f2, "town 2");
    assert(ok("rowsave") && !strcmp(g_plKey, "Two.sims3"));
    assert(load("My_Town.sims3", f1, "rowload 0 W.world") && g_rowLiveN == 2 && !ok("rowget butler 7"));
    assert(load("Two.sims3", f2, "rowload 0 w.WORLD") && g_rowLiveN == 3 && ok("rowget butler 7") && ok("ask 77"));
    // travel: live stays, another world's rows are not shown
    assert(ok("rowload 1 Egypt.world") && !ok("rowget butler 7") && !ok("rowat butler 0") && ok("rowput butler 7 2") && g_rowLiveN == 4);
    assert(ok("rowload 1 W.world") && ok("rowget butler 7") && val(2) == 1);
    // the save's file with other bytes (an older backup), or an unreadable one: no rows
    put(f2, "town 0", 6), assert(load("Two.sims3", f2, "rowload 0 W.world") && g_rowLiveN == 0 && g_rowSavedN == 3);
    assert(load("Two.sims3", L"C:\\no\\such.nhd", "rowload 0 W.world") && g_rowLiveN == 0);
    // the same save loaded again: a mark that a load left over (it was not ready) is not this load's
    put(f2, "town 2", 6), assert(!load("Two.sims3", f2, "rowload 2 W.world") && ok("rowload 0 W.world") && g_rowLiveN == 0 && g_rowSavedN == 3);
    // not sure = not ready, and a save then writes no rows over the file's
    assert(!ok("rowload 2 W.world") && !ok("rowget butler 7"));
    saved(f2, "town 3"), assert(!ok("rowsave") && g_rowSavedN == 3);
    // the limit: one log line, a row it has can still change; a full store of the longest rows loads again
    put(f2, "town 2", 6), assert(load("Two.sims3", f2, "rowload 0 W.world") && g_rowLiveN == 3);
    g_rowLiveN = 0, g_rowFullLines = 0;
    auto tap = g_logTap;
    g_logTap = [](const char* l) { g_rowFullLines += strstr(l, "rows: full") != NULL; };
    for (int i = 0; i < kRowMax + 3; i++) {
        char l[300], *e = l + sprintf_s(l, "rowput abcdefghijklmno %llu", ~0ULL - i);
        for (int k = 0; k < kRowVals; k++) e += sprintf_s(e, l + sizeof(l) - e, " %llu", ~0ULL);
        assert(ok(l) == (i < kRowMax));
    }
    assert(g_rowFullLines == 1 && ok("rowput abcdefghijklmno 18446744073709551615 4") && g_rowLiveN == kRowMax);
    g_logTap = tap;
    saved(f2, "town 4");
    assert(ok("rowsave") && load("Two.sims3", f2, "rowload 0 W.world") && g_rowLiveN == kRowMax);
    // damaged, cut, second and too many lines
    PlRow r = {5, 6, "butler", 7, 1, {8}};
    char good[300], text[700];
    const int n = sprintf_s(good, "# row butler 5 6 7 8 %llu\r\n", LsCheck((const u64*)&r, kRowWords));
    RowParse(good, n), assert(g_rowSavedN == 1 && !memcmp(&g_rowSaved[0], &r, sizeof(r)));
    for (int cut = 0; cut < n - 3; cut++) RowParse(good, cut), assert(g_rowSavedN == 0);
    sprintf_s(text, "%s%s# row butler 5 6 9 8 1\r\n# row\r\n# row butler\r\n12\r\n", good, good);
    RowParse(text, strlen(text)), assert(g_rowSavedN == 1);
    int bad = 0;
    u64 ids[4];
    assert(PlParse(text, strlen(text), ids, 4, &bad) == 1 && !bad);  // the ids do not see them, as in older builds
    static char many[(kRowMax + 1) * kRowLine];
    int mn = 0;
    for (r.key = 1; r.key <= kRowMax + 1; r.key++)
        mn += sprintf_s(many + mn, sizeof(many) - mn, "# row butler 5 6 %llu 8 %llu\n", r.key, LsCheck((const u64*)&r, kRowWords));
    RowParse(many, mn), assert(g_rowSavedN == kRowMax);
    // the store cannot be written: 0, nothing else happens
    assert(load("Two.sims3", f2, "rowload 0 W.world"));
    wchar_t file[MAX_PATH];
    g_plTestBase = L"C:\\no\\such", saved(f2, "town 5");
    assert(!ok("rowsave") && g_rowLiveN == kRowMax);
    g_plTestBase = dir;
    // an unreadable played file: not ready, its rows stay in it; readable again = the next line reads it, the next load has them
    PlLine("open Two.sims3 1");
    const int had = g_rowSavedN;
    swprintf_s(file, L"%s\\ts3native\\played\\Two.sims3.txt", dir);
    HANDLE lock = CreateFileW(file, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(had > 0 && lock != INVALID_HANDLE_VALUE);
    assert(!load("Two.sims3", f2, "rowload 0 W.world") && g_plBlind && !g_rowSavedN && !ok("rowput butler 1 1"));
    saved(f1, "town 6"), assert(!ok("rowsave") && !strcmp(g_plKey, "Two.sims3"));
    CloseHandle(lock);
    assert(!ok("rowget butler 1") && !g_plBlind && g_rowSavedN == had && load("Two.sims3", f2, "rowload 0 W.world"));
    // Save As of a ready set while the list could not be read again: the old key is owed, not lost
    g_plBlind = true;
    saved(f1, "town 7"), assert(RowSave() && !strcmp(g_plKey, "My_Town.sims3") && !strcmp(g_plFrom, "Two.sims3") && !g_plBlind);
    g_plFrom[0] = 0;
    for (const wchar_t* k : {L"My_Town", L"Two"}) swprintf_s(file, L"%s\\ts3native\\played\\%s.sims3.txt", dir, k), DeleteFileW(file), wcscat_s(file, L".add"), DeleteFileW(file);
    DeleteFileW(f1), DeleteFileW(f2), DeleteFileW(odd);
    for (const wchar_t* d : {L"Saves\\My Town.sims3", L"Saves\\Two.sims3", L"Saves", L"ts3native\\played", L"ts3native"})
        swprintf_s(file, L"%s\\%s", dir, d), RemoveDirectoryW(file);
    RemoveDirectoryW(dir);
    PlLine("open unsaved_1 1");
    g_plTestBase = NULL, g_swDone[0] = g_clLoadNhd[0] = g_plKey[0] = 0, g_plOpen = open0, g_rowReady = false, g_rowLiveN = 0;
#endif
}
