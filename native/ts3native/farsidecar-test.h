// TestFarSidecar (farsidecar.cpp, docs/343 §12 items 1, 2, 3, 5 and the native half of 6). Included by selftest.cpp.
// Files go to a per-process folder under %TEMP%, never the player's Documents.
static void FscTestPut(const wchar_t* base, const char* const* lines, int n) {
    char s[480];
    for (int i = 0; i < n; i++) {
        SFmt(s, "put %s", lines[i]);
        FscLineIn(base, s);
    }
}

// The served text of the loaded record, through op 52 lo 2 as ts3fixes reads it (7 bits per character, 0 = the end).
static void FrecTestText(char* out, size_t cap) {
    size_t n = 0;
    for (;;) {
        int c = 0;
        for (int i = 0; i < 7; i++) c |= FrecOp(2) << i;
        if (!c || n + 1 >= cap) break;
        out[n++] = (char)c;
    }
    out[n] = 0;
}

static void FrecTestPut(const wchar_t* base, const char* const* lines, int n) {
    char s[480];
    for (int i = 0; i < n; i++) {
        SFmt(s, "rec %s", lines[i]);
        assert(FscLineIn(base, s));
    }
}

// DT-2 replay record (docs/921 §8.4): write + read round trip (E and '#' lines not served), another world refused, a killed
// game (no end line) and the cap (truncated) both cut before the last hour, unsaved key and switch off refused.
static void TestFarRec(const wchar_t* base) {
    static const char* const kRec[] = {"H 2 1 TpmNum=75", "C 100 TpmNum=75", "D 100 8", "a 5 x 0", "E 100 5 1 0 1 0", "B 100 5 0 6000 4 9", "Q 5 0",
                                       "a 5 w 360", "D 3700 8", "B 7300 5 0 6000 4 9"};
    char got[512];
    wchar_t path[MAX_PATH];
    assert(FrecPathIn(base, "Test_Save", path) && wcsstr(path, L"\\ts3native\\far\\Test_Save.rec"));
    FscLineIn(base, "rec open Test_Save Bridgeport");
    assert(FrecOp(3) == 1);
    FrecTestPut(base, kRec, 10);
    assert(FscLineIn(base, "rec R") && FrecOp(3) == 0 && !FscLineIn(base, "rec G 5"));  // R ends the file; later lines refused
    FscLineIn(base, "rec read Test_Save Bridgeport 2250");
    assert(FrecOp(0) == 1 && FrecOp(1) == 1);
    FrecTestText(got, sizeof(got));
    assert(!strcmp(got, "H 2 1 TpmNum=75\nC 100 TpmNum=75\nD 100 8\na 5 x 0\nB 100 5 0 6000 4 9\nQ 5 0\na 5 w 360\nD 3700 8\nB 7300 5 0 6000 4 9\nR\n"));
    assert(FrecOp(2) == 0);
    FscLineIn(base, "rec read Test_Save SunsetValley 2250");
    assert(FrecOp(0) == 0 && FrecOp(1) == 0 && FrecOp(2) == 0);

    // a killed game: no end line, and a last line without its '\n'; the hour of the last timed tick (7300 / 2250 = hour 3,
    // from 6750) is cut, so the B at 7300 and everything after it is not served
    FscLineIn(base, "rec open Test_Save Bridgeport");
    FrecTestPut(base, kRec, 10);
    assert(FrecWrite("a 5 x", 5));
    HANDLE held = g_frecH;  // as after a rewind: the writer's memory is reset, its handle still open
    g_frecH = INVALID_HANDLE_VALUE;
    FscLineIn(base, "rec read Test_Save Bridgeport 2250");
    assert(FrecOp(0) == 1 && FrecOp(1) == 0);
    FrecTestText(got, sizeof(got));
    assert(!strcmp(got, "H 2 1 TpmNum=75\nC 100 TpmNum=75\nD 100 8\na 5 x 0\nB 100 5 0 6000 4 9\nQ 5 0\na 5 w 360\nD 3700 8\n"));
    CloseHandle(held);

    // the cap: the line that would pass it ends the file ("#truncated"), the channel answers 0, the read cuts the last hour
    g_frecMax = 180;  // header 32 + the first 9 lines 108 bytes fit with the 32 kept for the end line; "B 7300" does not
    FscLineIn(base, "rec open Test_Save Bridgeport");
    int put = 0;
    char s[480];
    for (; put < 10; put++) {
        SFmt(s, "rec %s", kRec[put]);
        if (!FscLineIn(base, s)) break;
    }
    assert(put == 9 && FrecOp(3) == 0);
    g_frecMax = 16u << 20;
    FscLineIn(base, "rec read Test_Save Bridgeport 2250");
    assert(FrecOp(0) == 1 && FrecOp(1) == 0);
    FrecTestText(got, sizeof(got));  // last tick 3700 (hour 1, from 2250): "D 3700" and after are cut
    assert(!strcmp(got, "H 2 1 TpmNum=75\nC 100 TpmNum=75\nD 100 8\na 5 x 0\nB 100 5 0 6000 4 9\nQ 5 0\na 5 w 360\n"));

    // refused: an unsaved game's key, any line with the switch off; world quit ends the writer and frees the reader
    FscLineIn(base, "rec open unsaved_Bridgeport Bridgeport");
    assert(FrecOp(3) == 0 && !FscLineIn(base, "rec D 1 8"));
    FscLineIn(base, "rec open Test_Save Bridgeport");
    g_fscOn = 0;
    assert(FrecOp(0) == 0 && FrecOp(3) == 0);
    g_fscOn = 1;
    FrecQuit();
    assert(FrecOp(0) == 0 && FrecOp(3) == 0 && g_frecRd.p == NULL);
    FscLineIn(base, "rec read Test_Save Bridgeport 2250");
    assert(FrecOp(0) == 1 && FrecOp(1) == 1);  // the writer quit with "#end": a complete empty record
    FrecTestText(got, sizeof(got));
    assert(!strcmp(got, ""));
    FrecFree();
    DeleteFileW(path);
}

static void TestFarSidecar() {
    Ts3nCounters& k = ts3native_counters;
    static const char* const kSv[] = {
        "{\"t\":\"W\",\"w\":\"SunsetValley\",\"ticks\":\"1834200\",\"sims\":212,\"seed\":\"9c41d2e07b53a611\",\"mv\":{\"fs\":0,\"fo\":1,\"lz\":0},\"n\":2}",
        "{\"t\":\"K\",\"k\":\"parkEdgeM\",\"v\":300,\"src\":\"default\"}",
        "{\"t\":\"E\",\"ticks\":\"1834100\",\"id\":\"77\",\"ti\":3,\"from\":\"Live\",\"to\":\"FarParked\",\"lot\":\"77\"}"};
    static const char* const kBp[] = {
        "{\"t\":\"W\",\"w\":\"Bridgeport\",\"ticks\":\"5000\",\"sims\":90,\"seed\":\"0000000000000003\",\"mv\":{\"fs\":0,\"fo\":1,\"lz\":0},\"n\":1}",
        "{\"t\":\"H\",\"ticks\":\"4000\",\"k\":\"season\",\"v\":\"Fall\"}"};
    wchar_t base[MAX_PATH], tmp[MAX_PATH], path[MAX_PATH], dir[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp);
    swprintf_s(base, L"%sts3n-selftest-far-%lu", tmp, GetCurrentProcessId());  // per process: parallel runs
    CreateDirectoryW(base, NULL);
    assert(FscPathIn(base, "Test_Save", path));
    DeleteFileW(path);

    // switch off: nothing read or written, every answer 0
    g_fscOn = 0;
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(!g_fscReady && FscOp(0) == 0 && k.fscOpens == 0);
    g_fscOn = 1;

    // first save: no file, then the block is written; the read-back gives the same lines and the seed (item 1)
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(FscOp(0) == 1 && FscOp(1) == 0 && k.fscMissing == 1);
    FscTestPut(base, kSv, 3);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 1 && k.fscWrites == 1 && k.fscLines == 5 && g_fscNew.n == 0);
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(FscOp(1) == 1 && k.fscUsed == 1 && g_fscSeed == 0x9c41d2e07b53a611ULL && g_fscBlkN == 1);
    u64 seed = 0;
    for (DWORD b = 0; b < 64; b++) seed |= (u64)FscOp(2 + b) << b;
    assert(seed == 0x9c41d2e07b53a611ULL && FscOp(66) == 0);
    char want[1024];
    SFmt(want, "%s\n%s\n%s\n", kSv[0], kSv[1], kSv[2]);
    assert(g_fscBlk[0].n == strlen(want) && !memcmp(g_fscBlk[0].p, want, g_fscBlk[0].n));

    // stamp differs (ticks, then Sim count): refused, no seed (§5.2)
    FscLineIn(base, "open Test_Save SunsetValley 1834201 212");
    assert(FscOp(0) == 1 && FscOp(1) == 0 && FscOp(2) == 0 && k.fscStale == 1 && g_fscBlkN == 1);
    FscLineIn(base, "open Test_Save SunsetValley 1834200 213");
    assert(FscOp(1) == 0 && k.fscStale == 2);

    // another world of the same save: its block joins, the first one is carried byte for byte, blocks by name (§6)
    FscLineIn(base, "open Test_Save Bridgeport 5000 90");
    assert(FscOp(1) == 0 && k.fscMissing == 2 && g_fscBlkN == 1);
    FscTestPut(base, kBp, 2);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 1 && k.fscWrites == 2 && g_fscBlkN == 2 && !strcmp(g_fscBlk[0].w, "Bridgeport"));
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(FscOp(1) == 1 && g_fscBlk[1].n == strlen(want) && !memcmp(g_fscBlk[1].p, want, g_fscBlk[1].n));

    // determinism (item 2): the same blocks in another order give the same bytes
    {
        FscBlk a[2] = {g_fscBlk[1], g_fscBlk[0]}, nw = g_fscBlk[0];
        FscBuf x = {}, y = {};
        assert(FscBuild(&x, g_fscBlk, 2, &nw, "K", "2026-12-04T10:00Z") && FscBuild(&y, a, 2, &nw, "K", "2026-12-04T10:00Z"));
        assert(x.n == y.n && !memcmp(x.p, y.p, x.n));
        FscFree(&x), FscFree(&y);
    }

    // reader refuses (item 3): truncated, a changed byte, newer min, over the cap; the file is left alone
    FscBuf f = {};
    assert(FscRead(path, &f) == FSC_OK && f.n > 100);
    FscBlk blk[4];
    int nb;
    assert(FscCheck(f.p, f.n, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_OK && nb == 2);
    assert(FscCheck(f.p, f.n - 10, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_BAD && nb == 0 && seed == 0);
    assert(FscCheck(f.p, f.n - 1, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_BAD);  // last '\n' missing
    f.p[f.n - 60] ^= 1;
    assert(FscCheck(f.p, f.n, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_BAD);  // CRC
    f.p[f.n - 60] ^= 1;
    assert(FscCheck(f.p, f.n, "SunsetValley", 1834200, 212, blk, 1, &nb, &seed) == FSC_BAD);  // more blocks than the reader holds
    assert(FscCheck(f.p, kFscFileMax + 1, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_TOOBIG);
    static const char kNewer[] = "{\"far\":2,\"min\":2,\"kind\":\"main\",\"worlds\":0}\n{\"t\":\"Z\",\"lines\":1,\"crc\":\"00000000\"}\n";
    assert(FscCheck(kNewer, sizeof(kNewer) - 1, "SunsetValley", 1834200, 212, blk, 4, &nb, &seed) == FSC_VERSION);
    assert(FscWrite(path, f.p, f.n - 10));  // a truncated file on disk: open refuses it and keeps nothing
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(FscOp(0) == 1 && FscOp(1) == 0 && k.fscBad == 1 && g_fscBlkN == 0 && g_fscFile.p == NULL);
    assert(FscWrite(path, f.p, f.n));
    FscFree(&f);

    // household id (item 6, native half): the line is refused and counted, the commit refused, the file unchanged
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    FscLineIn(base, "hh 77");
    FscTestPut(base, kSv, 3);
    assert(k.fscHhRefused == 1 && g_fscNewBad);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 0 && k.fscWrites == 2 && g_fscHhN == 0);
    FscLineIn(base, "open Test_Save SunsetValley 1834200 212");
    assert(FscOp(1) == 1 && g_fscBlkN == 2);

    // refused blocks: wrong n, W of another world, W not first, unsaved key
    FscTestPut(base, kSv, 2);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 0);
    FscTestPut(base, kBp, 2);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 0);
    FscTestPut(base, kSv + 1, 2);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 0);
    FscTestPut(base, kSv, 3);
    FscLineIn(base, "commit unsaved_SunsetValley");
    assert(FscOp(0) == 0 && k.fscWrites == 2);

    // write failure (item 5): the temp cannot be made, the old file of this key is deleted, another key's file kept
    wchar_t other[MAX_PATH];
    assert(FscPathIn(base, "Other_Save", other) && FscWrite(other, "x\n", 2));
    swprintf_s(dir, L"%s.tmp", path);
    assert(CreateDirectoryW(dir, NULL));
    FscTestPut(base, kSv, 3);
    FscLineIn(base, "commit Test_Save");
    assert(FscOp(0) == 0 && k.fscWriteFail == 1 && GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES && GetFileAttributesW(other) != INVALID_FILE_ATTRIBUTES);
    RemoveDirectoryW(dir);

    TestFarRec(base);

    // world quit frees everything
    FscClear();
    assert(k.fscHeldBytes == 0 && !g_fscReady && FscOp(1) == 0);
    g_fscOn = 0;
    DeleteFileW(other);
    DeleteFileW(path);
    swprintf_s(dir, L"%s\\ts3native\\far", base);
    RemoveDirectoryW(dir);
    swprintf_s(dir, L"%s\\ts3native", base);
    RemoveDirectoryW(dir);
    RemoveDirectoryW(base);
    memset(&k.fscOn, 0, (size_t)((char*)(&k.fscLines + 1) - (char*)&k.fscOn));
    printf("far sidecar (docs/343 §12): round trip + seed bits, stamp mismatch, carry-over by name, determinism, truncated / CRC / cap / "
           "newer / too big refused, household line refused, bad blocks refused, write failure deletes the old file only, switch off ok; "
           "replay record (docs/921 §8.4): round trip over op 52, another world refused, killed game (handle still open) and cap cut "
           "before the last hour, unsaved key, switch off, world quit ok\n");
}
