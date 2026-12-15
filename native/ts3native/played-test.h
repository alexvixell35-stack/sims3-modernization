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
    assert(n == 4 && bad == 0);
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
    assert(!g_swDone[0] && has("ownhas 7") && same(b) && !same(L""));  // EA's copy matches; no file noted = no match
    PlLine("ownput 8"), PlLine("ownend");  // a travel save or a failed one
    assert(has("ownhas 7") && !has("ownhas 8") && same(b));
    put(b, "world two");
    assert(!same(b));  // another save
    for (int i = 1; i <= kPlOwnMax + 1; i++) { char l[32]; SFmt(l, "ownput %d", i), PlLine(l); }
    wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(has("ownhas 4096") && !has("ownhas 4097") && !same(a));  // a cut list is never whole
    PlLine("ownput 9"), wcscpy_s(g_swDone, a), PlLine("ownend");
    assert(same(a));  // the cut does not stick
    DeleteFileW(a), DeleteFileW(b);
    g_plOwnN = 0, g_plOwnNhd = 0, g_plOpen = open0, g_plKey[0] = 0;
#endif
}
