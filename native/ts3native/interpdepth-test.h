// selftest: [Interp] Depth128 site table (interpdepth.h). The game's bytes are checked at install (all or nothing); this
// checks the table itself: every record operand moves by the same 0x4D30, the frame size and the limit get the values the
// 128-record array needs, and IdLive / IdOrig rewrite exactly the listed fields.
static void TestInterpDepth() {
    const long kMove = 0x99A4 - 0x4C74;  // 65 more records of 0x130
    assert(kMove == 65 * 0x130 && 0x99A4 - 128 * 0x130 == 0x4C74 - 63 * 0x130);  // the locals above the array stay put
    for (int i = 0; i < 22; i++) {
        const IdSite& s = kIdSites[i];
        assert(s.off + s.size == s.len && (i == 0 || kIdSites[i - 1].addr + kIdSites[i - 1].len <= s.addr));  // sorted, apart
        long old = 0;
        memcpy(&old, s.bytes + s.off, s.size);
        if (s.size == 1) assert(old == 0x3F && s.newv == 0x7F);                    // cmp edx, imm8
        else if (s.bytes[0] == 0xB8) assert(old == 0x4C74 && s.newv == 0x99A4);   // mov eax, frame size
        else assert(old - s.newv == kMove && old >= -0x4C80 && old <= -0x4C6C);   // ebp-relative record operand / stack restore
    }
    const IdSite& lea = kIdSites[1];  // lea eax, [ebp-0x4C74] at 0xE53ECF: the [MonoThread] P4 entry block holds it
    u8 lit[16], out[16];
    for (int i = 0; i < 16; i++) lit[i] = (u8)(0xA0 + i);
    memcpy(lit + 4, lea.bytes, lea.len);
    const DWORD at = lea.addr - 4;
    assert(IdLive(at, lit, 16, out) && !memcmp(out, lit, 16));  // switch off: EA's bytes
    g_idOn = 1;
    IdLive(at, lit, 16, out);
    long v = 0;
    memcpy(&v, out + 6, 4);
    assert(v == -0x99A4 && !memcmp(out, lit, 6) && !memcmp(out + 10, lit + 10, 6));
    IdLive(at + 4, lit, 4, out);  // a span that starts before the field and ends inside it gets only its share
    const unsigned long nv = (unsigned long)-0x99A4;
    assert(out[0] == lit[0] && out[1] == lit[1] && out[2] == (nv & 0xFF) && out[3] == ((nv >> 8) & 0xFF));
    g_idOn = 0;
    printf("interp depth: 22 sites, record operands +0x4D30 (65 records), limit 0x7F, IdLive rewrites only the listed fields ok\n");
}

#ifndef TS3A_RETAIL
// selftest: [Interp] StackGuardKB (docs/873 §9) with fakes for ves_exec, EA's exception builder, domain and string.
static int g_tigExecCalls;
static unsigned char g_tigEx[0x20];
static void __cdecl TigExec(unsigned char*, void*) { g_tigExecCalls++; }
static int g_tigBuildDepth;
// as EA's 0xE777E0: the exception's .ctor runs through runtime_invoke, a fresh activation on the same short stack
static void* __cdecl TigSoBuild() {
    if (++g_tigBuildDepth > 2) return 0;  // the bug: refused again, endless; stop the fake here so the assert names it
    unsigned char ctor[0x150] = {};
    *(LONG*)(ctor + 0x140) = -1;
    IdExecGuard(ctor, 0);
    return g_tigEx;
}
static void* __cdecl TigDomain() { return (void*)0x1234; }
static void* __cdecl TigStrNew(void* d, const char* t) { return d == (void*)0x1234 && t && *t == 'T' ? (void*)0x5678 : 0; }

static void TestInterpStackGuard() {
    // the pure rule: headroom (sp - reservation bottom) below frame + margin refuses
    assert(IdStackShort(0x200000, 0x100000, 0x99A4, 0x20000) == false);           // 1 MB left
    assert(IdStackShort(0x100000 + 0x99A4 + 0x1FFFF, 0x100000, 0x99A4, 0x20000));  // one byte short
    assert(!IdStackShort(0x100000 + 0x99A4 + 0x20000, 0x100000, 0x99A4, 0x20000)); // exactly enough
    const IdExecFn e0 = g_idExec;
    g_idExec = &TigExec, g_idSoBuild = &TigSoBuild, g_idDomain = &TigDomain, g_idStrNew = &TigStrNew;
    g_idSoText = "The maximum stack depth for the interpreter has been exceeded.";
    const DWORD tls0 = g_idBuildTls;
    if (g_idBuildTls == TLS_OUT_OF_INDEXES) g_idBuildTls = TlsAlloc();
    unsigned char state[0x150] = {};
    *(LONG*)(state + 0x140) = -1;
    g_idGuardBytes = 16 << 10;  // plenty left on this thread: EA's call
    IdExecGuard(state, 0);
    assert(g_tigExecCalls == 1 && !*(void**)(state + 0x0C) && g_idGuardRefused == 0);
    g_idGuardBytes = 64u << 20;  // more than any stack: refused with EA's exception and message, ves_exec not entered
    IdExecGuard(state, 0);
    // the builder's .ctor activation passed (exec once), the builder ran once, the flag is clear again
    assert(g_tigBuildDepth == 1 && g_tigExecCalls == 2 && !TlsGetValue(g_idBuildTls));
    assert(*(void**)(state + 0x0C) == g_tigEx && *(void**)(g_tigEx + 0xC) == (void*)0x5678);
    assert(g_idGuardRefused == 1);
    *(void**)(state + 0x0C) = 0;
    *(LONG*)(state + 0x140) = 3;  // a resume always enters, even when short
    IdExecGuard(state, 0);
    assert(g_tigExecCalls == 3 && !*(void**)(state + 0x0C));
    if (tls0 == TLS_OUT_OF_INDEXES) TlsFree(g_idBuildTls);
    g_idBuildTls = tls0, g_tigBuildDepth = 0;
    g_idExec = e0, g_idGuardBytes = 0, g_idGuardRefused = 0, g_idSoBuild = 0, g_idDomain = 0, g_idStrNew = 0, g_idSoText = 0;
    printf("interp stack guard: headroom rule, refusal leaves EA's StackOverflowException in state+0x0C, the exception's .ctor activation passes (no endless refusal), resume passes ok\n");
}
#endif
