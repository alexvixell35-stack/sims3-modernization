// docs/537 §39: [MonoJit] I8Tmpl and YbInline (monojit-ybi.h). Included by monojit-test.h before TestMonoJit, which calls
// TestMonoJitI8Ybi last. Fake opcodes 0x150-0x16F are named here only and unnamed again at the end.
enum { JY_LDLOC8 = 0x150, JY_LDC8, JY_BFS, JY_LDFLDU1, JY_RETV, JY_AND, JY_CEQ0, JY_LDARG, JY_BR8 = 0x158, JY_LDSFLDI4 = 0x067 };
static const char* const kJyBr8[10] = {"beq.i8", "bne.un.i8", "blt.i8", "bge.i8", "bgt.i8", "ble.i8", "blt.un.i8", "bge.un.i8", "bgt.un.i8", "ble.un.i8"};
static char g_jyBr8Names[20][16];
static bool JyBr8Want(int i, long long a, long long b) {
    const unsigned long long ua = (unsigned long long)a, ub = (unsigned long long)b;
    switch (i) {
    case 0: return a == b; case 1: return a != b; case 2: return a < b; case 3: return a >= b; case 4: return a > b; case 5: return a <= b;
    case 6: return ua < ub; case 7: return ua >= ub; case 8: return ua > ub; default: return ua <= ub;
    }
}
static DWORD g_jyTicks[2], g_jyTicksThrow, g_jyTicksCalls;
static void __cdecl JyTicksInv(DWORD frame, DWORD ctx) {  // get_CurrentTicks's shape: 8 bytes to the return slot [frame+8], or an exception
    (void)ctx;
    g_jyTicksCalls++;
    if (g_jyTicksThrow) { *(DWORD*)(uintptr_t)(frame + 0x20) = 0x4321; return; }
    DWORD* r = *(DWORD**)(uintptr_t)(frame + 8);
    r[0] = g_jyTicks[0], r[1] = g_jyTicks[1];
}
static void TestMonoJitI8Ybi() {
    // ---- I8Tmpl: group 2048 only; every op, short and long form, against C's 64-bit compares on edge values
    g_jitMode = 1, g_jitVerifyOn = 0, g_jitLazy = false, g_jitInline = 0;
    g_jtNames[JY_LDLOC8] = "ldloc.i8", g_jtLen[JY_LDLOC8] = 2, g_jtNames[JY_LDC8] = "ldc.i8", g_jtLen[JY_LDC8] = 5;
    for (int i = 0; i < 10; i++) {
        sprintf_s(g_jyBr8Names[2 * i], "%s.s", kJyBr8[i]), strcpy_s(g_jyBr8Names[2 * i + 1], kJyBr8[i]);
        g_jtNames[JY_BR8 + 2 * i] = g_jyBr8Names[2 * i], g_jtLen[JY_BR8 + 2 * i] = 2;
        g_jtNames[JY_BR8 + 2 * i + 1] = g_jyBr8Names[2 * i + 1], g_jtLen[JY_BR8 + 2 * i + 1] = 3;
    }
    assert(JitTemplates(511) == 30 + 1 && g_opInfo[JY_LDC8].kind == K_EXIT && g_opInfo[JY_BR8].kind == K_EXIT);  // + ldloc.i8 (30: the ret.vt row of TestMonoJitLazyRetVt); I8Tmpl rows not in 511
    assert(JitTemplates(511 | 2048) - JitTemplates(511) == 21 && g_opInfo[JY_LDC8].kind == K_LDC8 && g_opInfo[JY_BR8].kind == K_BC8S && g_opInfo[JY_BR8 + 1].kind == K_BC8);
    static const long long kV[] = {0, 1, -1, 2, LLONG_MAX, LLONG_MIN, LLONG_MIN + 1, 0x7FFFFFFFLL, 0x80000000LL, 0xFFFFFFFFLL, 0x100000000LL,
                                   0x7FFFFFFFFFFFFFFELL, 0x500000007LL, 0x600000007LL, (long long)0xFFFFFFFF00000007ULL, 7, (long long)0x8000000000000007ULL,
                                   0x7FFFFFFF00000000LL, (long long)0xFFFFFFFF00000000ULL, (long long)0x80000000FFFFFFFFULL};
    const int nv = (int)(sizeof(kV) / sizeof(kV[0]));
    int runs = 0;
    for (int i = 0; i < 20; i++) {
        const bool lng = i & 1;
        static unsigned short code[20][12];
        unsigned short* c = code[i];
        int w = 0;
        c[w++] = JY_LDLOC8, c[w++] = 0, c[w++] = JY_LDLOC8, c[w++] = 8;
        const int br = w;
        c[w++] = (unsigned short)(JY_BR8 + i);
        if (lng) c[w++] = 5, c[w++] = 0; else c[w++] = 4;  // to the LDC3 below
        c[w++] = JT_LDC2, c[w++] = JT_RET, c[w++] = JT_LDC3, c[w++] = JT_RET;
        assert(br + (lng ? 5 : 4) == w - 2);
        static JtMeth m[20];
        JtCompile(m[i], c, w);
        for (int x = 0; x < nv; x++)
            for (int y = 0; y < nv; y++) {
                JtFrame();
                memcpy(g_jtLocals, &kV[x], 8), memcpy(g_jtLocals + 2, &kV[y], 8);
                JtGo(c);
                const bool want = JyBr8Want(i / 2, kV[x], kV[y]);
                assert(g_jtEax == JT_RET && g_jtArena[0] == (want ? 3u : 2u) && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2));
                assert(g_jtEdi == (DWORD)(uintptr_t)(c + (want ? w - 1 : w - 3)));
                runs++;
            }
    }
    {   // ldc.i8: both dwords of the constant, esi + 8
        static unsigned short c[] = {JY_LDC8, 0x7788, 0x5566, 0x3344, 0x8122, JT_RET};
        static JtMeth m;
        JtCompile(m, c, 6);
        JtFrame();
        JtGo(c);
        assert(g_jtEax == JT_RET && g_jtArena[0] == 0x55667788 && g_jtArena[1] == 0x81223344 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2));
    }

    // ---- YbInline. 0: nothing happens at a keyed site; then the three kinds and every guard
    g_jitForceJit = &g_jtForceByte, g_jitProxyClassP = (const void* const*)&g_jtProxy;
    g_jtLen[0xEA] = 2, g_jtLen[0xEC] = 4;
    g_jtNames[JY_BFS] = "brfalse.i4.s", g_jtLen[JY_BFS] = 2, g_jtNames[JY_LDFLDU1] = "ldfld.u1", g_jtLen[JY_LDFLDU1] = 2;
    g_jtNames[JY_RETV] = "ret.void", g_jtNames[JY_AND] = "and.i4", g_jtNames[JY_CEQ0] = "ceq0.i4", g_jtNames[JY_LDARG] = "ldarg.i4", g_jtLen[JY_LDARG] = 2;
    g_jtNames[JY_LDSFLDI4] = "ldsfld.i4", g_jtLen[JY_LDSFLDI4] = 3;
    assert(JitTemplates(511) == 30 + 1 + 7);
    const LONG no0 = g_jybNo;
    // kind 0: static GameUtils.IsInstalled(v) = (flags & v) != 0 as ldsfld.i4, ldarg.i4, and.i4, ceq0, ceq0, ret
    static DWORD statics[4], vt[8], field[6];
    vt[3] = (DWORD)(uintptr_t)statics;   // +0xC: the class's static data
    field[2] = 4;                        // +8: the field offset
    static DWORD sItems[2], argOff[1] = {0x10};
    sItems[0] = (DWORD)(uintptr_t)field, sItems[1] = (DWORD)(uintptr_t)vt;
    static unsigned short sc[] = {JY_LDSFLDI4, 0, 1, JY_LDARG, 0x10, JY_AND, JY_CEQ0, JY_CEQ0, JT_RET};
    static JtMeth ms;
    JtInit(ms, sc, 9, "IsInstalled");
    *(const char**)(ms.klass + 0x34) = "GameUtils";
    *(DWORD*)(ms.rm + 0x44) = 0x100, ms.rm[0x40] = 1;  // static, transformed, a value
    *(const DWORD**)(ms.rm + 0x14) = sItems, *(const DWORD**)(ms.rm + 0x1C) = argOff;
    *(WORD*)(ms.rm + 0x38) = 256, *(WORD*)(ms.rm + 0x3E) = 32;
    static DWORD fItems[1];
    fItems[0] = (DWORD)(uintptr_t)ms.rm;
    static unsigned short f0[] = {JT_LDLOC, 0, 0xEA, 0, JT_RET}, fs[] = {JT_LDLOC, 0, 0xEA, 0, JT_RET};
    static JtMeth c0, cs;
    g_jitYbInline = false;
    JtMake(c0, f0, 5, 0, fItems);
    assert(g_jybHits[0] == 0 && g_jybNo == no0);
    g_jitYbInline = true;
    JtMake(cs, fs, 5, 0, fItems);
    assert(g_jybHits[0] == 1);
    const auto runS = [&](DWORD v) {
        JtLazyFrame();
        g_jtChunkWords[(32 + 4) / 4] = 0x11223344;  // callee eval slot 0's high dword
        g_jtLocals[0] = v, g_jtArena[1] = 0xAAAAAAAA;
        JtLazyGo(fs);
    };
    statics[1] = 0x4010, vt[6] = 2;  // flags; +0x18 bit 1: initialised
    for (DWORD v : {0u, 1u, 0x10u, 0x4000u, 0x4010u, 0x8000u, 0xFFFFFFFFu}) {
        runS(v);
        assert(g_jtEax == JT_RET && g_jtArena[0] == ((statics[1] & v) != 0 ? 1u : 0u) && g_jtArena[1] == 0x11223344 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2));
    }
    const auto slowS = [&]() { return g_jtEax == 0xEA && g_jtEdi == (DWORD)(uintptr_t)(fs + 2) && g_jtArena[0] == 0x10 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2); };
    vt[6] = 0;  // the class is not initialised: EA's call (its ldsfld runs the class constructor)
    runS(0x10);
    assert(slowS());
    vt[6] = 2, g_jtForceByte = 0x74;
    runS(0x10);
    assert(slowS());
    g_jtForceByte = 0x75;
    static unsigned short other[1];
    *(unsigned short**)ms.rm = other;  // another body now (a swap): EA's call
    runS(0x10);
    assert(slowS());
    *(unsigned short**)ms.rm = sc;
    JtLazyFrame();
    g_jtChunk[1] = g_jtChunk[0] + 16;  // no room for the callee's frame
    g_jtLocals[0] = 0x10;
    JtLazyGo(fs);
    assert(slowS());
    {   // refused: a store in the body
        static unsigned short bad[] = {JT_LDC2, JT_STLOC, 8, JT_LDC3, JT_RET};
        static JtMeth mb, cb;
        JtInit(mb, bad, 5, "IsInstalled");
        *(const char**)(mb.klass + 0x34) = "GameUtils";
        *(DWORD*)(mb.rm + 0x44) = 0x100;
        static DWORD bItems[1];
        bItems[0] = (DWORD)(uintptr_t)mb.rm;
        static unsigned short fb[] = {0xEA, 0, JT_RET};
        const LONG n0 = g_jybNo;
        JtMake(cb, fb, 3, 0, bItems);
        assert(g_jybNo == n0 + 1 && g_jybHits[0] == 1);
    }

    // kind 1: Lot.UpdateDoorPrivacy's early return: ldthis; ldfld.u1 8; brfalse.s -> ret.void
    static unsigned short gc[] = {JT_LDTHIS, JY_LDFLDU1, 8, JY_BFS, 3, JT_LDC2, JY_RETV};  // past the guard: never run here
    static JtMeth mg;
    JtInit(mg, gc, 7, "UpdateDoorPrivacy");
    *(const char**)(mg.klass + 0x34) = "Lot";
    *(DWORD*)(mg.rm + 0x44) = 0x301;  // instance, transformed, void
    static DWORD gItems[1];
    gItems[0] = (DWORD)(uintptr_t)mg.rm;
    static unsigned short fg[] = {JT_LDLOC, 0, 0xEA, 0, JT_LDC3, JT_RET};
    static JtMeth cg;
    JtMake(cg, fg, 6, 0, gItems);
    assert(g_jybHits[1] == 1);
    static BYTE klassA[8], klassP[8];
    static DWORD vtA[1], vtP[1], obj[4], objP[4];
    vtA[0] = (DWORD)(uintptr_t)klassA, vtP[0] = (DWORD)(uintptr_t)klassP, g_jtProxy = klassP;
    obj[0] = (DWORD)(uintptr_t)vtA, objP[0] = (DWORD)(uintptr_t)vtP;
    const auto runG = [&](DWORD self) { JtLazyFrame(); g_jtLocals[0] = self; JtLazyGo(fg); };
    const auto slowG = [&](DWORD self) { return g_jtEax == 0xEA && g_jtEdi == (DWORD)(uintptr_t)(fg + 2) && g_jtArena[0] == self && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2); };
    obj[2] = 0;  // the flag clear: the call is skipped, this popped, the caller goes on
    runG((DWORD)(uintptr_t)obj);
    assert(g_jtEax == JT_RET && g_jtArena[0] == 3 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2) && g_jtEdi == (DWORD)(uintptr_t)(fg + 5));
    obj[2] = 1;  // set: EA's call
    runG((DWORD)(uintptr_t)obj);
    assert(slowG((DWORD)(uintptr_t)obj));
    obj[2] = 0x100;  // only a byte is read (ldfld.u1)
    runG((DWORD)(uintptr_t)obj);
    assert(g_jtEax == JT_RET && g_jtArena[0] == 3);
    obj[2] = 0;
    runG(0);  // a null receiver: EA's call throws
    assert(slowG(0));
    runG((DWORD)(uintptr_t)objP);  // the remoting class
    assert(slowG((DWORD)(uintptr_t)objP));
    g_jtForceByte = 0x74;
    runG((DWORD)(uintptr_t)obj);
    assert(slowG((DWORD)(uintptr_t)obj));
    g_jtForceByte = 0x75;
    *(unsigned short**)mg.rm = other;
    runG((DWORD)(uintptr_t)obj);
    assert(slowG((DWORD)(uintptr_t)obj));
    *(unsigned short**)mg.rm = gc;
    {   // docs/537 §36 + §39: the same guard site in a yield body (region code only; the ret exits to EA)
        static unsigned short fy[] = {JT_LDLOC, 0, 0xEA, 0, JT_LDC3, JT_RET};
        static JtMeth cy;
        const LONG g0 = g_jybHits[1];
        g_jitYbNow = true;
        JtMake(cy, fy, 6, 0, gItems);
        g_jitYbNow = false;
        assert(g_jybHits[1] == g0 + 1 && g_jitMeth[g_jitMethN - 1].yb);
        JtFrame();
        g_jtLocals[0] = (DWORD)(uintptr_t)obj;  // flag clear: skipped, the caller runs on to its ret
        JtGo(fy);
        if (!(g_jtEax == JT_RET && g_jtArena[0] == 3 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2) && g_jtEdi == (DWORD)(uintptr_t)(fy + 5)))
            printf("monojit: yb guard skip eax %lX arena0 %lX esi +%d edi +%d\n", g_jtEax, g_jtArena[0], (int)((g_jtEsi - (DWORD)(uintptr_t)g_jtArena) / 4), (int)((g_jtEdi - (DWORD)(uintptr_t)fy) / 2));
        assert(g_jtEax == JT_RET && g_jtArena[0] == 3 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2) && g_jtEdi == (DWORD)(uintptr_t)(fy + 5));
        obj[2] = 1;  // set: EA's call
        JtFrame();
        g_jtLocals[0] = (DWORD)(uintptr_t)obj;
        JtGo(fy);
        assert(g_jtEax == 0xEA && g_jtEdi == (DWORD)(uintptr_t)(fy + 2) && g_jtArena[0] == (DWORD)(uintptr_t)obj);
        obj[2] = 0;
    }
    {   // refused: the branch target is not ret.void; a value return; a value-type this
        static unsigned short g2[] = {JT_LDTHIS, JY_LDFLDU1, 8, JY_BFS, 2, JT_LDC2, JY_RETV};
        static JtMeth m2, m3, m4, k2, k3, k4;
        JtInit(m2, g2, 7, "UpdateDoorPrivacy"), JtInit(m3, gc, 7, "UpdateDoorPrivacy"), JtInit(m4, gc, 7, "UpdateDoorPrivacy");
        *(const char**)(m2.klass + 0x34) = *(const char**)(m3.klass + 0x34) = *(const char**)(m4.klass + 0x34) = "Lot";
        *(DWORD*)(m2.rm + 0x44) = 0x301, *(DWORD*)(m3.rm + 0x44) = 0x300, *(DWORD*)(m4.rm + 0x44) = 0x701;
        static DWORD it2[1], it3[1], it4[1];
        it2[0] = (DWORD)(uintptr_t)m2.rm, it3[0] = (DWORD)(uintptr_t)m3.rm, it4[0] = (DWORD)(uintptr_t)m4.rm;
        static unsigned short h2[] = {0xEA, 0, JT_RET}, h3[] = {0xEA, 0, JT_RET}, h4[] = {0xEA, 0, JT_RET};
        const LONG n0 = g_jybNo, h0 = g_jybHits[1];  // refusals add no hit (the guard block above already hit once)
        JtMake(k2, h2, 3, 0, it2), JtMake(k3, h3, 3, 0, it3), JtMake(k4, h4, 3, 0, it4);
        if (!(g_jybNo == n0 + 3 && g_jybHits[1] == h0)) printf("monojit: yb refusals no %ld (want %ld) hits %ld (want %ld)\n", g_jybNo, n0 + 3, g_jybHits[1], h0);
        assert(g_jybNo == n0 + 3 && g_jybHits[1] == h0);
    }

    // kind 2: SimClock.get_CurrentTicks, an EA native body, called through the 0xE525C0 stand-in
    const JitBoundEntryFn entry0 = g_jitBoundEntry;
    g_jitBoundEntry = JtE525C0, g_jybTicksInv = (DWORD)(uintptr_t)JyTicksInv;
    static unsigned short tc[] = {JT_RET};
    static JtMeth mt;
    JtInit(mt, tc, 1, "get_CurrentTicks");
    *(const char**)(mt.klass + 0x34) = "SimClock";
    *(DWORD*)(mt.rm + 0x44) = 0x100, *(DWORD*)(mt.rm + 0x24) = (DWORD)(uintptr_t)JyTicksInv;
    static DWORD tItems[1];
    tItems[0] = (DWORD)(uintptr_t)mt.rm;
    static unsigned short ft[] = {0xEA, 0, JT_RET};
    static JtMeth ct;
    JtMake(ct, ft, 3, 0, tItems);
    assert(g_jybHits[2] == 1);
    const LONG runs0 = g_jybRuns;
    g_jyTicks[0] = 0x89ABCDEF, g_jyTicks[1] = 0x01234567;
    JtLazyFrame();
    JtLazyGo(ft);
    assert(g_jtEax == JT_RET && g_jtArena[0] == 0x89ABCDEF && g_jtArena[1] == 0x01234567 && g_jtEsi == (DWORD)(uintptr_t)(g_jtArena + 2));
    assert(g_jybRuns == runs0 + 1 && *(const DWORD*)(g_jtCtx + 8) == 0 && g_jyTicksCalls == 1);  // ThreadContext+8 put back
    g_jyTicksThrow = 1;  // an exception: the site exits, EA's call runs the reader again
    JtLazyFrame();
    JtLazyGo(ft);
    assert(g_jtEax == 0xEA && g_jtEdi == (DWORD)(uintptr_t)ft && g_jtEsi == (DWORD)(uintptr_t)g_jtArena && g_jybRuns == runs0 + 1);
    g_jyTicksThrow = 0, g_jtForceByte = 0x74;
    JtLazyFrame();
    JtLazyGo(ft);
    assert(g_jtEax == 0xEA && g_jyTicksCalls == 2);  // ForceJIT: not called
    g_jtForceByte = 0x75;
    {   // another invoker whose bytes are not EA's: a call
        static JtMeth m5, k5;
        JtInit(m5, tc, 1, "get_CurrentTicks");
        *(const char**)(m5.klass + 0x34) = "SimClock";
        static BYTE notEa[0x40];
        *(DWORD*)(m5.rm + 0x44) = 0x100, *(DWORD*)(m5.rm + 0x24) = (DWORD)(uintptr_t)notEa;
        static DWORD it5[1];
        it5[0] = (DWORD)(uintptr_t)m5.rm;
        static unsigned short h5[] = {0xEA, 0, JT_RET};
        const LONG n0 = g_jybNo;
        JtMake(k5, h5, 3, 0, it5);
        assert(g_jybNo == n0 + 1 && g_jybHits[2] == 1);
    }
    printf("monojit: I8Tmpl %d compare runs (20 ops x %d x %d edge values) equal to C's; YbInline static / guard / bound sites and every refusal ok\n", runs, nv, nv);

    g_jitBoundEntry = entry0, g_jybTicksInv = 0, g_jitYbInline = false;
    memset(g_jybHits, 0, sizeof(g_jybHits)), g_jybNo = g_jybRuns = 0;
    for (DWORD op = 0x150; op < 0x170; op++) g_jtNames[op] = NULL, g_jtLen[op] = 1, g_opInfo[op] = JitOpInfo{K_EXIT, 0, 0};
    g_jtNames[JY_LDSFLDI4] = NULL, g_jtLen[JY_LDSFLDI4] = 1, g_opInfo[JY_LDSFLDI4] = JitOpInfo{K_EXIT, 0, 0};
    g_jitForceJit = (const BYTE*)(uintptr_t)TS3A(0x00E5637D), g_jitProxyClassP = (const void* const*)(uintptr_t)TS3A(0x01220EC0);
}
