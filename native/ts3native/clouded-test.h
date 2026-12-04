// TestClouded ([Clouded] Born, clouded.cpp, docs/370 P2). Included by selftest.cpp. Host checks: list / manifest parse and
// round trip, the skip decision on synthetic lot memory (every refusal is a one-byte mutation of the skipped case), the slot
// swap, the manifest choice and the reload plan (world file changed = refill), the ledger match.
static void TestClouded() {
#ifndef TS3A_TABLE
    ClLot l[4];
    const char* txt = "# x\n00000000004f3a21 214 0a0b0c0d 5120\r\nzz\n0000000000000007 3 0 0 2\n\n";
    assert(ClParseList(txt, strlen(txt), l, 4) == 2 && l[0].id == 0x4F3A21 && l[0].count == 214 && l[0].census == 0x0A0B0C0D && l[0].worth == 5120);
    assert(l[1].id == 7 && l[1].count == 3 && l[1].flags == CL_VACANT);
    assert(ClParseList(txt, strlen(txt), l, 1) == 1);  // capped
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
    char key[128];
    ClKey("C:\\Game\\Worlds\\Sunset Valley.world", key, sizeof key);
    assert(!strcmp(key, "Sunset_Valley.world"));
    ClKey(".x", key, sizeof key);
    assert(!strcmp(key, "_x"));
    ClU64 nt = 0;
    assert(ClNameTicks(L"born.00000a1b2c3d4e5f.txt", &nt) && nt == 0xA1B2C3D4E5Full && !ClNameTicks(L"born.00000a1b2c3d4e5f.tmp", &nt) && !ClNameTicks(L"born.1.txt", &nt));
    assert(ClUse(0xA0, true, 0x90, 0xB0) == 0xA0 && ClUse(0xA0, false, 0x90, 0x90) == 0x90 && ClUse(0xA0, false, 0x90, 0xB0) == 0 && ClUse(0xA0, false, 0, 0xB0) == 0);
    // reload plan: same file = born (0); changed size, changed time, unreadable or unknown size = refill (1), never empty
    assert(ClReloadPlan(10, 20, true, 10, 20) == 0 && ClReloadPlan(10, 20, true, 11, 20) == 1 && ClReloadPlan(10, 20, true, 10, 21) == 1);
    assert(ClReloadPlan(10, 20, false, 10, 20) == 1 && ClReloadPlan(0, 0, true, 0, 0) == 1);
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
    *(DWORD*)(lot + 0x48) = 8, assert(ClWhy(W, L, S, &id, s2) == 6), *(DWORD*)(lot + 0x48) = 0x4F3A21;
    *(DWORD*)lot = CL_LOT_VT + 4, assert(ClWhy(W, L, S, &id, s2) == 2), *(DWORD*)lot = CL_LOT_VT;
    *(DWORD*)(lot + 0x408) = 0, assert(ClWhy(W, L, S, &id, s2) == 10);  // residential, row not flagged vacant
    *(DWORD*)(lot + 0x48) = 0x51, assert(ClWhy(W, L, S, &id, s2) == 0 && id == 0x51);  // residential, row flagged vacant: skipped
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
    g_clSetN = 0;
    assert(ClQuitImpl() == 0 && g_clSetN == 0);
    printf("clouded: PASS\n");
#endif
}
