// TestClouded ([Clouded] Born, clouded.cpp, docs/370 P2). Included by selftest.cpp. Host checks: list / manifest parse and
// round trip, the skip decision on synthetic lot memory (every refusal is a one-byte mutation of the skipped case), the slot
// swap, the manifest choice and the reload plan (world file changed = refill), the ledger match.
static void TestClouded() {
#ifndef TS3A_TABLE
    ClLot l[4];
    const char* txt = "# x\n00000000004f3a21 214 0a0b0c0d 5120\r\nzz\n0000000000000007 3 0 0 2\n\n";
    assert(ClParseList(txt, strlen(txt), l, 4) == 2 && l[0].id == 0x4F3A21 && l[0].count == 214 && l[0].census == 0x0A0B0C0D && l[0].worth == 5120);
    assert(l[1].id == 7 && l[1].count == 3 && l[1].flags == CL_VACANT && l[0].ext == 0 && l[1].ext == 0);  // §55: 5 columns read ext = 0
    {  // docs/370 §55 row layout: the masks of each word are pairwise disjoint and cover the word; a 6th column is the ext word
        const DWORD fm[] = {CL_FOREIGN, CL_VACANT, CL_REFILL, CL_WBDATA, CL_KEEPS, CL_PROXY, CL_PROXY_KINDS, CL_PROXY_WSTART, CL_PROXY_WEND, CL_PAGED, CL_VTYPE};
        const DWORD xm[] = {CL_EXT_UNIT, CL_EXT_CWT, CL_EXT_PICK, CL_EXT_NOTEMPTY, CL_EXT_CESPAWNER, CL_EXT_COST, CL_EXT_ADVKEYS};
        DWORD fa = 0, xa = 0;
        for (DWORD m : fm) assert(m && !(fa & m)), fa |= m;
        for (DWORD m : xm) assert(m && !(xa & m)), xa |= m;
        assert(fa == 0xFFFFFFFFu && xa == 0xFFFFFFFFu);
        {  // §70.5 adventure-key lines: parsed only from 't' lines, key to the line end, non-ASCII / empty refused; row parsers skip them
            static ClAdvKey ak[4];
            const char* kt = "t 00000000000000aa 00000000000000bb Tomb Room A\r\nt 1 2 \nk 1 2\nt 3 4 Key\x7f\n00000000000000aa 3 0 0 0\nt 5 6 k2\n";
            assert(ClParseKeys(kt, strlen(kt), ak, 4) == 2 && ak[0].lot == 0xAA && ak[0].obj == 0xBB && !strcmp(ak[0].key, "Tomb Room A") && !strcmp(ak[1].key, "k2"));
            ClLot lr[4];
            ClCloud cr[4];
            assert(ClParseList(kt, strlen(kt), lr, 4) == 1 && lr[0].id == 0xAA && ClParseCloud(kt, strlen(kt), cr, 4) == 1);
            assert(ClKeyOk("a b") && !ClKeyOk("") && !ClKeyOk("a\tb"));
        }
        ClLot x[1];
        const char* six = "0000000000000009 4 0 0 3221225474 4294967103\n";  // venue 0xC0 + vacant; tomb keys, cost max, pick, cwt, unit 15
        assert(ClParseList(six, strlen(six), x, 1) == 1 && x[0].flags == (0xC0000000u | CL_VACANT) && x[0].ext == 0xFFFFFF3Fu);
        static char b6[256];
        static ClLot r6[1];
        ClU64 g6, t6, s6, m6;
        wchar_t w6[MAX_PATH];
        const int n6 = ClFormat(b6, sizeof b6, 1, 2, 3, 4, L"-", x, 1);
        assert(n6 > 0 && ClParse(b6, (size_t)n6, &g6, &t6, &s6, &m6, w6, r6, 1) == 1 && r6[0].ext == 0xFFFFFF3Fu && r6[0].flags == x[0].flags);
    }
    // §41.7 born gate: a born id not being paged in skips; the paged-in id, an unknown id and id 0 run the creator
    assert(ClDeferPure(7, l, 2, 0) == 1 && ClDeferPure(7, l, 2, 7) == 0 && ClDeferPure(8, l, 2, 0) == 0 && ClDeferPure(0, l, 2, 0) == 0);
    assert(ClParseList(txt, strlen(txt), l, 1) == 1);  // capped
    // §56 keep: 'k' cloud rows are skipped by the lot parser, read by ClParseCloud; the gate acts only on its own mode
    {
        const char* kt = "# x\n0000000000000007 3 0 0 16\nk 0000000000000007 00000000000000a1\r\nk 7 0\nk zz\nk 0000000000000007 00000000000000a2\n";
        ClLot kl[4];
        assert(ClParseList(kt, strlen(kt), kl, 4) == 1 && kl[0].id == 7 && kl[0].flags == CL_KEEPS);
        assert(ClParseCloud(kt, strlen(kt), g_clCloud, CL_CLOUD_MAX) == 2 && g_clCloud[0].obj == 0xA1 && g_clCloud[1].obj == 0xA2);
        g_clCloudN = 2;
        assert(ClClouds(7, 0xA1) && !ClClouds(7, 0xA3) && !ClClouds(8, 0xA1) && ClCloudCount(7) == 2 && ClCloudCount(8) == 0);
        assert(ClGateAct(1, true) == 1 && ClGateAct(1, false) == 0);   // born: cloud ids flagged, kept load
        assert(ClGateAct(2, false) == 2 && ClGateAct(2, true) == 0);   // page-in: kept records twin, cloud records load
        assert(ClGateAct(0, true) == 0 && ClGateAct(0, false) == 0);   // off: EA as is
        assert(ClParseCloud(kt, strlen(kt), g_clCloud, 1) == 1);       // capped
        g_clCloudN = 0;
    }
    // §57 record skip: gate choice, index round trip (every header byte refused when changed), pick list, hash
    {
        assert(RkAct(1, true, false, false, true) == 1 && RkAct(1, true, false, false, false) == 0 && RkAct(1, false, false, false, true) == 0);
        assert(RkAct(2, true, true, false, true) == 0 && RkAct(2, true, true, true, true) == 1 && RkAct(2, false, false, false, true) == 1);
        assert(RkAct(2, false, false, false, false) == 2 && RkAct(2, true, true, true, false) == 2 && RkAct(0, true, true, false, true) == 0);
        static RkRow rr[3] = {{7, 0xA1, 0x11, 100, 40}, {7, 0xA2, 0x22, 140, 12}, {9, 0xB1, 0x33, 600, 8}};
        static u8 ib[512];
        static RkRow rb[4];
        const DWORD n = RkFormatIndex(ib, sizeof ib, 0x1234, 0x5678, rr, 3);
        assert(n == 28 + 3 * sizeof(RkRow) && RkFormatIndex(ib, n - 1, 0x1234, 0x5678, rr, 3) == 0);
        assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 4) == 3 && rb[1].obj == 0xA2 && rb[1].start == 140 && rb[1].len == 12 && rb[2].hash == 0x33);
        assert(RkParseIndex(ib, n, 0x1235, 0x5678, rb, 4) == -2 && RkParseIndex(ib, n, 0x1234, 0x5679, rb, 4) == -2);  // world file changed
        assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 2) == -3 && RkParseIndex(ib, n - 1, 0x1234, 0x5678, rb, 4) == -3);
        for (int b = 0; b < 8; b++) {  // magic / version mutated
            ib[b] ^= 0x40;
            assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 4) == -1);
            ib[b] ^= 0x40;
        }
        assert(RkIndexHash(rr, 3) != RkIndexHash(rr, 2) && RkFnv(RK_FNV0, (const u8*)"a", 1) == 0xAF63DC4C8601EC8Cull);
        const char* pk = "# 1234 5678\ns 0000000000000007 00000000000000a1\r\ns 7 0\nzz\ns 9 b1\n";
        static RkKey pkl[4];
        assert(RkParsePick(pk, strlen(pk), 0x1234, 0x5678, pkl, 4) == 2 && pkl[0].obj == 0xA1 && pkl[1].lot == 9 && pkl[1].obj == 0xB1);
        assert(RkParsePick(pk, strlen(pk), 0x1234, 0x5679, pkl, 4) == -1 && RkParsePick(pk, strlen(pk), 0x1234, 0x5678, pkl, 1) == 1);
        assert(RkHas(pkl, 2, 9, 0xB1) && !RkHas(pkl, 2, 9, 0xA1) && RkDrop(pkl, 2, 7, 0xA1) == 1 && pkl[0].obj == 0xB1 && RkDrop(pkl, 1, 7, 0xA1) == 1);
        memcpy(g_rkRow, rr, sizeof rr), g_rkRowN = 3;
        assert(RkFind(7, 0xA2) == &g_rkRow[1] && !RkFind(9, 0xA2) && RkLotRows(7) == 2 && RkLotRows(8) == 0);
        g_rkRowN = 0;
    }
    // docs/370 sec. 69: 'r' rabbit-hole records: 9 fields or skipped; lot and cloud parsers ignore them; the IC reads by index
        const char* rt = "0000000000000007 3 0 0 16\nr 0000000000000007 a1 0 3c 0 42c80000 0 43480000 0\r\nr 7 1 2\nr 0 1 2 3 4 5 6 7 8\nk 0000000000000007 a2\n";
        ClLot rl[4];
        assert(ClParseList(rt, strlen(rt), rl, 4) == 1 && ClParseCloud(rt, strlen(rt), g_clCloud, CL_CLOUD_MAX) == 1);
        g_clRhN = ClParseRh(rt, strlen(rt), g_clRh, CL_RH_MAX);
        assert(g_clRhN == 1 && g_clRh[0].lot == 7 && g_clRh[0].v[0] == 0xA1 && g_clRh[0].v[2] == 0x3C && g_clRh[0].v[6] == 0x43480000);
        assert(ClRhRecImpl(-1, 0) == 1 && ClRhRecImpl(0, 0) == 7 && ClRhRecImpl(0, 1) == 0 && ClRhRecImpl(0, 2) == 0xA1 && ClRhRecImpl(0, 8) == 0x43480000);
        assert(ClRhRecImpl(1, 2) == 0 && ClRhRecImpl(0, 10) == 0 && ClParseRh(rt, strlen(rt), g_clRh, 0) == 0);
        // sec. 62.7: 13-field line = draw point v8..v10 with v11 == 1; any other v11, or 10..12 fields, skipped
        const char* rt2 = "r 9 1 2 3 4 5 6 7 8 41200000 42000000 41a00000 1\nr 9 1 2 3 4 5 6 7 8 1 2 3 2\nr 9 1 2 3 4 5 6 7 8 1\n";
        g_clRhN = ClParseRh(rt2, strlen(rt2), g_clRh, CL_RH_MAX);
        assert(g_clRhN == 1 && ClRhRecImpl(0, 10) == 0x41200000 && ClRhRecImpl(0, 12) == 0x41A00000 && ClRhRecImpl(0, 13) == 1 && ClRhRecImpl(0, 14) == 0);
        g_clRhN = 0;
    static char buf[4096];
    static ClLot back[4];
    ClU64 gid, t, s, tm;
    wchar_t src[MAX_PATH];
    int k = ClFormat(buf, sizeof buf, 0x1122334455667788ull, 0x99, 123456789ull, 0xABCDEFull, L"C:\\G\\Sunset Valley.world", l, 2);
    assert(k > 0 && ClParse(buf, (size_t)k, &gid, &t, &s, &tm, src, back, 4) == 2 && gid == 0x1122334455667788ull && t == 0x99 && s == 123456789ull && tm == 0xABCDEF);
    assert(!wcscmp(src, L"C:\\G\\Sunset Valley.world") && back[0].worth == 5120 && back[1].flags == CL_VACANT);
    assert(ClParse("clouded-born 2 guid=1\n", 22, &gid, &t, &s, &tm, src, back, 4) < 0 && ClParse("x", 1, &gid, &t, &s, &tm, src, back, 4) < 0);
    k = ClFormat(buf, sizeof buf, 0x77, 0xA0, 0, 0, L"-", l, 0);  // 0-lot manifest
    assert(k > 0 && ClParse(buf, (size_t)k, &gid, &t, &s, &tm, src, back, 4) == 0 && t == 0xA0 && !wcscmp(src, L"-"));
    ClU64 ls = 0, lt = 0;
    const char* hd = "# clouded born-skip 1 size=80331776 time=01db3f00aabbccdd\n0000000000000007 3\n";
    assert(ClListHead(hd, strlen(hd), &ls, &lt) && ls == 80331776ull && lt == 0x01DB3F00AABBCCDDull);
    assert(!ClListHead("# atlas born-skip 2 size=1 time=2\n", 34, &ls, &lt));  // Atlas's own lists are not ours
    const char* hd2 = "# clouded born-skip 2 size=5 time=6\n";  // §55 version 2 (ext column); an unknown version is refused
    assert(ClListHead(hd2, strlen(hd2), &ls, &lt) && ls == 5 && lt == 6 && !ClListHead("# clouded born-skip 3 size=5 time=6\n", 36, &ls, &lt));
    char key[128];
    ClKey("C:\\Game\\Worlds\\Sunset Valley.world", key, sizeof key);
    assert(!strcmp(key, "Sunset_Valley.world"));
    ClKey(".x", key, sizeof key);
    assert(!strcmp(key, "_x"));
    {  // docs/370 §49 seen line: control chars and line breaks become '_', capped, empty stays empty
        char sl[8];
        assert(ClSeenLine("A b\nc", sl, sizeof sl) == 5 && !strcmp(sl, "A b_c"));
        assert(ClSeenLine("123456789", sl, sizeof sl) == 7 && !strcmp(sl, "1234567"));
        assert(ClSeenLine("", sl, sizeof sl) == 0 && ClSeenLine(NULL, sl, sizeof sl) == 0 && !sl[0]);
    }
    ClU64 nt = 0;
    assert(ClNameTicks(L"born.00000a1b2c3d4e5f.txt", &nt) && nt == 0xA1B2C3D4E5Full && !ClNameTicks(L"born.00000a1b2c3d4e5f.tmp", &nt) && !ClNameTicks(L"born.1.txt", &nt));
    assert(ClUse(0xA0, true, 0x90, 0xB0) == 0xA0 && ClUse(0xA0, false, 0x90, 0x90) == 0x90 && ClUse(0xA0, false, 0x90, 0xB0) == 0 && ClUse(0xA0, false, 0, 0xB0) == 0);
    // reload plan: same file = born (0); changed size, changed time, unreadable or unknown size = refill (1), never empty
    assert(ClReloadPlan(10, 20, true, 10, 20) == 0 && ClReloadPlan(10, 20, true, 11, 20) == 1 && ClReloadPlan(10, 20, true, 10, 21) == 1);
    assert(ClReloadPlan(10, 20, false, 10, 20) == 1 && ClReloadPlan(0, 0, true, 0, 0) == 1);
    {  // the plan of an unchanged file on disk is born (0): the stat fills size and time before the compare (rerun8: always refill)
        wchar_t me[MAX_PATH];
        ClU64 ms = 0, mt = 0, cs = 1, ct = 1;
        assert(GetModuleFileNameW(NULL, me, MAX_PATH) && ClStat(me, &ms, &mt));
        assert(ClPlanFor(me, ms, mt, &cs, &ct) == 0 && cs == ms && ct == mt);
        assert(ClPlanFor(me, ms + 1, mt, &cs, &ct) == 1 && ClPlanFor(L"C:\\no\\such.world", ms, mt, &cs, &ct) == 1 && cs == 0);
    }
    // objects already on a born lot: none, or exactly the announced terrain ponds (Mark 5); anything else stays -7
    assert(ClBeforeOk(0, 0) && ClBeforeOk(0, 2) && ClBeforeOk(2, 2) && !ClBeforeOk(1, 0) && !ClBeforeOk(1, 2) && !ClBeforeOk(3, 2) && !ClBeforeOk(-1, 0));
    assert(ClMarkImpl(5, 0x77, 2, 0, 0, 0) == 0 && g_clPreId == 0x77 && g_clPreN == 2);
    {  // docs/370 §27: the mark keeps the vacant and world-builder bits, never refill or foreign
        const int n0 = g_clMarkN; wchar_t f0[MAX_PATH]; wcscpy_s(f0, g_clMarkFor), wcscpy_s(g_clMarkFor, L"C:\\G\\x.world");
        assert(ClMarkImpl(1, 0x78, 3, 0, 0, CL_FOREIGN | CL_VACANT | CL_REFILL | CL_WBDATA) == n0 + 1 && g_clMark[n0].flags == (CL_VACANT | CL_WBDATA));
        assert(ClMarkImpl(1, 0x79, 3, 0, 0, 0xABCD0070u | CL_FOREIGN | CL_REFILL) == n0 + 2 && g_clMark[n0 + 1].flags == 0xABCD0070u);  // ts3fixes row bits kept as given
        assert(ClMarkExtImpl(0x79, 0xFFFFFF3Fu) == n0 + 2 && g_clMark[n0 + 1].ext == 0xFFFFFF3Fu && g_clMark[n0].ext == 0);  // §55 ext as given
        assert(ClMarkExtImpl(0x7A, 1) == -2);  // no row: refused
        assert(ClMarkImpl(1, 0x7B, 3, 0, 0, CL_FOREIGN | CL_REFILL | CL_PROXY | CL_PROXY_KINDS | CL_PROXY_WSTART | CL_PROXY_WEND) == n0 + 3
               && g_clMark[n0 + 2].flags == (CL_PROXY | CL_PROXY_KINDS | CL_PROXY_WSTART | CL_PROXY_WEND));  // §52 / §55: the proxy bit and record are kept
        g_clMarkN = n0, wcscpy_s(g_clMarkFor, f0);
    }
    {  // docs/370 §19 manifest rows: every lot still born is written (rerun11 dropped two pond lots, count 1, not yet foreign);
        // objects on it are of another source (flagged foreign), a lot not found is dropped; the reload takes empty or foreign rows
        DWORD f = CL_VACANT;
        assert(ClManifestRow(0, &f) && f == CL_VACANT);                              // empty: written, not foreign
        assert(ClManifestRow(1, &f) && f == (CL_VACANT | CL_FOREIGN));               // pond only, before any -7: written foreign
        f = CL_FOREIGN, assert(ClManifestRow(3, &f) && f == CL_FOREIGN);              // already foreign (a -7 ran)
        f = 0, assert(!ClManifestRow(-1, &f) && f == 0);                              // lot not found: dropped
        f = CL_FOREIGN, assert(ClReloadTakes(0, &f, false) && f == 0);                // empty in the save: taken, foreign cleared
        f = CL_FOREIGN, assert(ClReloadTakes(1, &f, false) && f == CL_FOREIGN);       // the saved pond: taken, layer loads beside it
        f = 0, assert(!ClReloadTakes(5, &f, false) && !ClReloadTakes(-1, &f, false)); // filled after an earlier manifest / gone: kept as saved
        f = CL_VACANT, ClManifestRow(1, &f), assert(ClReloadTakes(1, &f, false));     // write then read: the rerun11 lot comes back born
        // §59 gape3 bp: written empty (0 at the save), 6 Stairs at the reload, this save's own manifest: taken foreign
        f = CL_VACANT, ClManifestRow(0, &f), assert(ClReloadTakes(6, &f, true) && f == (CL_VACANT | CL_FOREIGN));
        f = 0, assert(!ClReloadTakes(-1, &f, true) && f == 0);                       // gone: still dropped with an exact manifest
    }
    g_clPreId = 0, g_clPreN = 0;
    // an unsaved new game has no guid: Open reports no born lots (0, the mark runs) instead of -1 (no mark, clouded-p2-1204 marks 0)
    assert(ClNoGameYet(0) && !ClNoGameYet(0x1234));
    const char* lg = "Sunset_Valley.world 0000000000000001\r\nRiverview.world 0000000000000002\n";
    assert(ClLedgerHas(lg, strlen(lg), "Riverview.world 0000000000000002") && ClLedgerHas(lg, strlen(lg), "Sunset_Valley.world 0000000000000001"));
    assert(!ClLedgerHas(lg, strlen(lg), "Riverview.world 000000000000000") && !ClLedgerHas(lg, strlen(lg), "Valley.world 0000000000000001"));
    DWORD slot = CL_EA_LOAD;
    assert(!ClSwap((DWORD)(uintptr_t)&slot, CL_EA_LOAD, 0x12345678) && slot == 0x12345678);
    assert(ClSwap((DWORD)(uintptr_t)&slot, CL_EA_LOAD, 1) != NULL && slot == 0x12345678);  // refused on another owner's value
    // the decision on synthetic memory: world manager, lot, package with a path, I/O set with a script context
    static u8 wm[0xB4], lot[0x430], pkg[0x40], set[0x40], ctx[0x60];
    static DWORD arr[1];
    static wchar_t path[] = L"C:\\W\\Test World.world";
    *(DWORD*)lot = CL_LOT_VT, *(DWORD*)(lot + 0x48) = 0x4F3A21, *(DWORD*)(lot + 0x3A8) = (DWORD)(uintptr_t)pkg, *(DWORD*)(lot + 0x408) = 1;
    *(DWORD*)pkg = CL_PKG_VT, *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
    *(DWORD*)ctx = CL_CTX_VT, arr[0] = (DWORD)(uintptr_t)ctx, *(DWORD*)(set + 4) = 1, *(DWORD*)(set + 8) = (DWORD)(uintptr_t)arr;
    wcscpy_s(g_clSkipFor, path), g_clSkipN = 2, g_clSkip[0] = l[0], g_clSkip[1] = l[0], g_clSkip[1].id = 0x51, g_clSkip[1].flags = CL_VACANT, g_clSetN = 0;
    ClU64 id = 0;
    wchar_t s2[MAX_PATH];
    const DWORD W = (DWORD)(uintptr_t)wm, L = (DWORD)(uintptr_t)lot, S = (DWORD)(uintptr_t)set;
    assert(ClWhy(W, L, S, &id, s2) == 0 && id == 0x4F3A21 && !wcscmp(s2, path));  // listed community lot of a .world load: skipped
    wm[0x41] = 1, assert(ClWhy(W, L, S, &id, s2) == 1), wm[0x41] = 0;  // never once the world is loaded (our own page-ins)
    lot[0xC1] = 1, assert(ClWhy(W, L, S, &id, s2) == 3), lot[0xC1] = 0;  // active lot
    ctx[0x42] = 1, assert(ClWhy(W, L, S, &id, s2) == 4), ctx[0x42] = 0;  // save load
    ctx[0x40] = 1, assert(ClWhy(W, L, S, &id, s2) == 4), ctx[0x40] = 0;
    *(DWORD*)ctx = 0, assert(ClWhy(W, L, S, &id, s2) == 4), *(DWORD*)ctx = CL_CTX_VT;
    *(DWORD*)pkg = 0x1234, assert(ClWhy(W, L, S, &id, s2) == 5), *(DWORD*)pkg = CL_PKG_VT;
    *(DWORD*)pkg = CL_PSTREAM_VT, assert(ClWhy(W, L, S, &id, s2) == 5);  // PackedStream with no path at +0x1C: refused
    *(DWORD*)(pkg + 0x1C) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x20) = (DWORD)(uintptr_t)(path + wcslen(path));
    assert(ClWhy(W, L, S, &id, s2) == 0 && !wcscmp(s2, path));  // PackedStream: the new-game source (clouded-p2-rerun2 marks 0, V-660-8)
    *(DWORD*)(pkg + 0x1C) = *(DWORD*)(pkg + 0x20) = 0, *(DWORD*)pkg = CL_PKG_VT;
    *(DWORD*)pkg = CL_PKG_VT2, assert(ClWhy(W, L, S, &id, s2) == 0 && !wcscmp(s2, path)), *(DWORD*)pkg = CL_PKG_VT;  // world database DBPF subclass (clouded-p2-rerun1 marks 0)
    *(DWORD*)(pkg + 0x28) += 2, assert(ClWhy(W, L, S, &id, s2) == 0 && !wcscmp(s2, path)), *(DWORD*)(pkg + 0x28) -= 2;  // counted string with its terminator
    {  // a save load: the lot comes from the save's .nhd (script objects pair by save index, V-660-5): never skipped, even when listed
        static wchar_t nhd[] = L"C:\\U\\CurrentGame.sims3\\Sunset Valley_0x0859db43ad4b8f2e.nhd";
        *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)nhd, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(nhd + wcslen(nhd));
        assert(ClWhy(W, L, S, &id, s2) == 11);
        *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
        assert(ClWorldFile(L"x.WORLD") && !ClWorldFile(L".world") && !ClWorldFile(L"a.world.nhd"));
    }
    *(DWORD*)(lot + 0x48) = 8, assert(ClWhy(W, L, S, &id, s2) == 6), *(DWORD*)(lot + 0x48) = 0x4F3A21;
    *(DWORD*)lot = CL_LOT_VT + 4, assert(ClWhy(W, L, S, &id, s2) == 2), *(DWORD*)lot = CL_LOT_VT;
    *(DWORD*)(lot + 0x408) = 0, assert(ClWhy(W, L, S, &id, s2) == 10);  // residential, row not flagged vacant
    *(DWORD*)(lot + 0x48) = 0x51, assert(ClWhy(W, L, S, &id, s2) == 0 && id == 0x51);  // residential, row flagged 2 (vacant, or NPC home under unloaddesim): skipped
    *(DWORD*)(lot + 0x408) = 2, assert(ClWhy(W, L, S, &id, s2) == 10), *(DWORD*)(lot + 0x408) = 1, *(DWORD*)(lot + 0x48) = 0x4F3A21;
    wcscpy_s(g_clSrc, L"C:\\W\\Other.world"), g_clSetN = 1, g_clSet[0].id = 1;
    assert(ClWhy(W, L, S, &id, s2) == 8);  // one world file per set
    g_clSetN = CL_MAX, assert(ClWhy(W, L, S, &id, s2) == 7);
    g_clSetN = 0, g_clSrc[0] = 0, g_clSkipFor[0] = 0, g_clSkipN = 0;
    // the lot walk: a layer holding a lot, a nested layer holding a lot, a top lot, an unknown node, a null slot
    static __declspec(align(16)) u8 mem[5][0x420];
    const DWORD la = (DWORD)(uintptr_t)mem[0], lb = (DWORD)(uintptr_t)mem[1], lc = (DWORD)(uintptr_t)mem[2], y1 = (DWORD)(uintptr_t)mem[3], y2 = (DWORD)(uintptr_t)mem[4];
    CL_RD(la) = CL_RD(lb) = CL_RD(lc) = CL_LOT_VT, CL_RD(y1) = CL_RD(y2) = CL_LAYER_VT;
    CL_RD(la + 0x48) = 0xC, CL_RD(la + 0x4C) = 0x6C11001C, CL_RD(lb + 0x48) = 0xD, CL_RD(lc + 0x48) = 0xE;
    static DWORD top[4], k1[2], k2[1];
    static DWORD junk = 0x01079D68;
    top[0] = y1, top[1] = 0, top[2] = lc, top[3] = (DWORD)(uintptr_t)&junk, k1[0] = la, k1[1] = y2, k2[0] = lb;
    CL_RD(y1 + 0xA0) = (DWORD)(uintptr_t)k1, CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 2), CL_RD(y2 + 0xA0) = (DWORD)(uintptr_t)k2, CL_RD(y2 + 0xA4) = (DWORD)(uintptr_t)(k2 + 1);
    const DWORD b = (DWORD)(uintptr_t)top, e = b + sizeof top;
    DWORD got[4];
    assert(ClCollect(b, e, got, 4, 0) == 3 && ClFindIn(b, e, 0x6C11001C0000000Cull) == la && ClFindIn(b, e, 0xD) == lb && ClFindIn(b, e, 0xC) == 0);
    // done: -7 keeps the lot born and foreign; 0 takes it out
    g_clSetN = 2, g_clSet[0] = l[0], g_clSet[1] = l[0], g_clSet[1].id = 0x99;
    ClDoneImpl(0x4F3A21, -7, 0);
    assert(g_clSetN == 2 && (g_clSet[0].flags & CL_FOREIGN));
    {  // §78.2 PagedExt: only a page row of the live set takes an ext word (houseboat unit through re-cloud)
        const ClLot keep0 = g_clSet[0], keep1 = g_clSet[1];
        g_clSet[1].flags |= CL_PAGED, g_clSet[1].ext = 0;
        assert(ClPagedExtImpl(g_clSet[1].id, 0x3) == 2 && g_clSet[1].ext == 0x3);
        assert(ClPagedExtImpl(g_clSet[0].id, 0x3) == -2 && g_clSet[0].ext == keep0.ext);  // born row: refused
        assert(ClPagedExtImpl(0x7777, 1) == -1);
        g_clSet[0] = keep0, g_clSet[1] = keep1;
    }
    {  // re-cloud page rows (docs/370 §75): generation survives the manifest round trip, old 5-column rows read gen 0
        ClLot pr[2] = {};
        pr[0].id = 0x0908001D21C2C960ull, pr[0].count = 54, pr[0].flags = CL_PAGED | CL_FOREIGN, pr[0].gen = 3;
        pr[1].id = 0x0908001D2809F2B0ull, pr[1].count = 46, pr[1].gen = 9;  // not paged: gen is not kept
        static ClLot rb[4];
        const int pk = ClFormat(buf, sizeof buf, 0x77, 0xB0, 1, 2, L"C:\\G\\Sunset Valley.world", pr, 2);
        assert(pk > 0 && ClParse(buf, (size_t)pk, &gid, &t, &s, &tm, src, rb, 4) == 2);
        assert(rb[0].gen == 3 && rb[0].flags == (CL_PAGED | CL_FOREIGN) && rb[1].gen == 0);
        const char* old = "0000000000000007 3 0 0 8388608\n";  // CL_PAGED = bit 23 (§55 spare; 16/32 are KEEPS/PROXY)
        assert(ClParseList(old, strlen(old), rb, 4) == 1 && rb[0].flags == CL_PAGED && rb[0].gen == 0);
        const char* keeps = "0000000000000007 3 0 0 16 0 00000005\n";  // §55 KEEPS (bit 4) is not a page row: the 7th column is dropped
        assert(ClParseList(keeps, strlen(keeps), rb, 4) == 1 && rb[0].flags == CL_KEEPS && rb[0].gen == 0);
        pr[0].ext = 0x123;  // a paged row keeps both its ext word (6th column) and its generation (7th)
        const int pk2 = ClFormat(buf, sizeof buf, 0x77, 0xB0, 1, 2, L"C:\\G\\Sunset Valley.world", pr, 2);
        assert(pk2 > 0 && ClParse(buf, (size_t)pk2, &gid, &t, &s, &tm, src, rb, 4) == 2 && rb[0].ext == 0x123 && rb[0].gen == 3);
        pr[0].ext = 0;
        ClU64 pid = 0;
        DWORD pg = 0;
        assert(ClPageNameParse(L"page.0908001d21c2c960.00000003.pkg", &pid, &pg) && pid == 0x0908001D21C2C960ull && pg == 3);
        assert(!ClPageNameParse(L"page.0908001d21c2c960.00000000.pkg", &pid, &pg) && !ClPageNameParse(L"born.0908001d21c2c960.txt", &pid, &pg));
        assert(!ClPageNameParse(L"page.0908001d21c2c960.00000003.pkg.temp", &pid, &pg));
        assert(ClPageKept(0x0908001D21C2C960ull, 3, pr, 2));                  // named by a paged row
        assert(!ClPageKept(0x0908001D21C2C960ull, 2, pr, 2));                                  // an older generation goes
        assert(!ClPageKept(0x0908001D2809F2B0ull, 9, pr, 2));                                  // a born row never keeps a page
        assert(ClPlanFlags(CL_PAGED, 1) == CL_PAGED && ClPlanFlags(0, 1) == CL_REFILL && ClPlanFlags(0, 0) == 0);  // world file changed: born refills, pages do not
        DWORD rf = CL_PAGED | CL_FOREIGN;
        assert(ClManifestRow(2, &rf) && ClReloadTakes(2, &rf, false) && (rf & CL_PAGED));     // a re-clouded lot with its pond: saved, taken back
        // RC1b: page name build / parse round trip
        wchar_t nm[40];
        ClPageName(nm, 40, 0x0908001D21C2C960ull, 0x1A);
        assert(!wcscmp(nm, L"page.0908001d21c2c960.0000001a.pkg") && ClPageNameParse(nm, &pid, &pg) && pid == 0x0908001D21C2C960ull && pg == 0x1A);
        // next generation: highest of this lot's pages + 1 (gaps never reused); other lots, headers and temps do not count
        const wchar_t* pn[] = {L"page.0908001d21c2c960.00000001.pkg", L"page.0908001d21c2c960.00000003.pkg", L"page.0908001d2809f2b0.00000007.pkg",
                               L"page.0908001d21c2c960.00000009.pkg.hdr", L"page.0908001d21c2c960.00000008.pkg.temp"};
        assert(ClNextGen(0x0908001D21C2C960ull, pn, 5) == 4 && ClNextGen(0x0908001D2809F2B0ull, pn, 5) == 8 && ClNextGen(0x55, pn, 5) == 1 && ClNextGen(1, pn, 0) == 1);
        // CL_SAME (in defer, memory only): a paged row saved as a plain born row (6 columns, no CL_PAGED, gen 0); never written
        ClLot sr[2] = {};
        sr[0].id = 0x31, sr[0].count = 12, sr[0].flags = CL_PAGED, sr[0].defer = CL_SAME, sr[0].gen = 4;
        sr[1].id = 0x32, sr[1].count = 13, sr[1].flags = CL_PAGED | CL_FOREIGN, sr[1].gen = 5;
        ClSaveRow(&sr[0]), ClSaveRow(&sr[1]);
        assert(sr[0].flags == 0 && sr[0].defer == 0 && sr[0].gen == 0 && sr[1].flags == (CL_PAGED | CL_FOREIGN) && sr[1].gen == 5);
        ClLot so = {};
        so.defer = CL_SAME, ClSaveRow(&so), assert(so.flags == 0 && so.defer == 0);
        const int sk = ClFormat(buf, sizeof buf, 0x77, 0xB1, 1, 2, L"C:\\G\\Sunset Valley.world", sr, 2);
        assert(sk > 0 && strstr(buf, "\n0000000000000031 12 00000000 0 0 0\n") && strstr(buf, " 00000005\n"));
        assert(ClParse(buf, (size_t)sk, &gid, &t, &s, &tm, src, rb, 4) == 2 && rb[0].flags == 0 && rb[0].gen == 0 && rb[1].gen == 5);
        const char* paged7 = "0000000000000031 12 0 0 8388608 0 00000004\n";  // a paged row read back: gen from the 7th column, defer 0
        assert(ClParseList(paged7, strlen(paged7), rb, 4) == 1 && rb[0].flags == CL_PAGED && rb[0].gen == 4 && rb[0].defer == 0);
        // page header: CRC-32 vector, sealed header accepted; each changed field or page byte refused
        assert(ClCrc32((const u8*)"123456789", 9) == 0xCBF43926 && ClFnv("a") == 0xE40C292C);
        static u8 pkgb[100];
        for (int i = 0; i < 100; i++) pkgb[i] = (u8)(i * 7);
        ClPageHdr ph;
        memset(&ph, 0, sizeof ph);
        ph.lotId = 0x31, ph.generation = 4, ph.worldHash = 0xAB, ph.gameGuid = 0x77, ph.linkStamp = 0x52DEC247, ph.pkgLength = 100, ph.pkgCrc = ClCrc32(pkgb, 100), ph.objectCount = 12;
        ClHdrSeal(&ph);
        const u8* hp = (const u8*)&ph;
        assert(!ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 63, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(NULL, 0, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 99, 0x31, 4, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, NULL, 0, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 5, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, pkgb, 100, 0x32, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x78, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAC, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x11111111));
        pkgb[50] ^= 1, assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247)), pkgb[50] ^= 1;
        ph.objectCount ^= 1, assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247)), ph.objectCount ^= 1;  // header crc
        assert(!ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        // DBPF index walk: object list of the lot and the script stream found; truncated / wrong version refused
        static u8 pkd[256];
        memset(pkd, 0, sizeof pkd), memcpy(pkd, "DBPF", 4);
        DWORD* dw = (DWORD*)pkd;
        dw[1] = 2, dw[9] = 2, dw[16] = 110;
        DWORD *q = (DWORD*)(pkd + 110), *q0 = q;
        *q++ = 0;
        *q++ = CL_T_OBJECTS, *q++ = 0, *q++ = 0, *q++ = 0x31, *q++ = 96, *q++ = 5 | 0x80000000, *q++ = 5, *q++ = 0x10000;
        *q++ = CL_T_SCRIPT, *q++ = 0, *q++ = 0, *q++ = 1, *q++ = 101, *q++ = 9 | 0x80000000, *q++ = 9, *q++ = 0x10000;
        dw[11] = (DWORD)((u8*)q - (u8*)q0);
        const size_t pl = (size_t)((u8*)q - pkd);
        DWORD sz = 0;
        assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x31, &sz) == 2 && sz == 5 && ClDbpf(pkd, pl, CL_T_SCRIPT, 1, &sz) == 2 && sz == 9);
        assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x32, &sz) == 2 && sz == 0 && ClDbpf(pkd, pl - 8, CL_T_OBJECTS, 0x31, &sz) == -1);
        dw[1] = 1, assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x31, &sz) == -1);
    }
    g_clSetN = 0;
    assert(ClQuitImpl() == 0 && g_clSetN == 0);
    {  // docs/370 §65.8 id reserve set, redraw loop and page-in remap (fake generator / ReserveId)
        assert(ClReserveImpl(0, 0, 0) == 0 && ClReserveImpl(3, 0, 0) == 0);
        assert(ClReserveImpl(1, 0x10, 0x5) == 1 && ClReserveImpl(1, 0x10, 0x5) == 0 && ClReserveImpl(1, 1, 0) == -1);
        assert(ClReserveImpl(4, 0x10, 0x5) == 1 && ClReserveImpl(4, 0x11, 0x5) == 0 && ClReserveImpl(3, 0, 0) == 1);
        for (DWORD i = 0; i < 200; i++) assert(ClReserveImpl(1, 0x1000 + i * CL_RES_CAP, 7) == 1);  // many ids: probing works
        assert(ClReserveImpl(2, 0x1000 + 50 * CL_RES_CAP, 7) == 1 && ClReserveImpl(4, 0x1000 + 50 * CL_RES_CAP, 7) == 0);
        assert(ClReserveImpl(4, 0x1000 + 199 * CL_RES_CAP, 7) == 1);  // a deleted slot does not cut the chain
        struct G { static ClU64 __cdecl Seq(int) { static ClU64 n = 0x700000000ULL; return ++n; } };
        ClDrawFn saveDraw = g_clDraw;
        g_clDraw = G::Seq;
        ClReserveImpl(1, 1, 7), ClReserveImpl(1, 2, 7);  // the next two draws (0x700000001, 0x700000002) are clouded ids
        const LONG r0 = g_clRedraws;
        assert(ClDrawHook(0) == 0x700000003ULL && g_clRedraws - r0 == 2);  // redrawn past both
        assert(ClDrawHook(0) == 0x700000004ULL && g_clRedraws - r0 == 2);  // a free id is kept
        struct R { static ClU64 __fastcall Res(void*, void*, DWORD lo, DWORD hi) { return (lo | hi) ? 0 : 0x900000001ULL; } };
        ClReserveFn saveRes = g_clReserve;
        g_clReserve = R::Res;
        assert(ClReserveRetry(NULL, 0, 0x55, 0x66) == 0 && ClReserveImpl(5, 0, 0) == 0);  // outside a page-in: EA's failure stands
        g_clInPageIn = 0x1234;
        assert(ClReserveRetry(NULL, 0x77, 0x55, 0x66) == 0x77 && ClReserveImpl(5, 0, 0) == 0);  // EA's success is kept
        assert(ClReserveRetry(NULL, 0, 0x55, 0x66) == 0x900000001ULL && ClReserveImpl(5, 0, 0) == 1);
        assert(ClReserveImpl(6, 0, 0) == 0x55 && ClReserveImpl(7, 0, 0) == 0x66 && ClReserveImpl(8, 0, 0) == 1 && ClReserveImpl(9, 0, 0) == 9);
        assert(ClReserveImpl(6, 1, 0) == -1 && ClReserveImpl(10, 0, 0) == 0 && ClReserveImpl(5, 0, 0) == 0);
        g_clInPageIn = 0, g_clReserve = saveRes, g_clDraw = saveDraw;
        ClReserveImpl(0, 0, 0);
        assert(ClReserveImpl(3, 0, 0) == 0 && ClReserveImpl(13, 0, 0) == 0);
    }
    printf("clouded: PASS\n");
#endif
}
