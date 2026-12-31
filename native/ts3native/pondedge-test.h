// docs/12635 pondedge.cpp: both byte rows run on a stand-in stack frame; the search takes one place only.
typedef void(__cdecl* PdtRun)(void* frame);
static void PdtExec(const u8* code, float* f) {  // f = the frame at esp; ecx and edx are read by nobody here
    u8* const m = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(m);
    u8* p = m;
    static const u8 in[] = {0x55, 0x8B, 0xEC, 0x8B, 0x65, 0x08};  // push ebp; mov ebp,esp; mov esp,[ebp+8]
    static const u8 out[] = {0x8B, 0xE5, 0x5D, 0xC3};             // mov esp,ebp; pop ebp; ret
    memcpy(p, in, sizeof(in)), p += sizeof(in);
    memcpy(p, code, 42), p += 42;
    memcpy(p, out, sizeof(out));
    ((PdtRun)(void*)m)(f);
    VirtualFree(m, 0, MEM_RELEASE);
}
static void TestPondEdge() {
    static float room[0x600];  // space below the frame for an interrupt of the push
    float* const f = room + 0x400;
    for (int k = 0; k < 2; k++) {
        f[0x80 / 4] = 10.f, f[0x90 / 4] = 20.f;    // the edge
        f[0xE0 / 4] = 11.75f, f[0x34 / 4] = 21.f;  // P
        f[0x38 / 4] = f[0x30 / 4] = -1.f;
        PdtExec(k ? kPdeNew : kPdeOld, f);
        assert(f[0x38 / 4] == (k ? 10.f : 11.75f) && f[0x30 / 4] == (k ? 20.f : 21.f));
        assert(f[0x34 / 4] == 21.f && f[0xE0 / 4] == 11.75f && f[0x80 / 4] == 10.f && f[0x90 / 4] == 20.f);
    }
    static u8 b[200];
    memset(b, 0xF3, sizeof(b));
    assert(!PdeFind(b, b + sizeof(b), kPdeOld, sizeof(kPdeOld)));
    memcpy(b + 158, kPdeOld, sizeof(kPdeOld));
    assert(PdeFind(b, b + sizeof(b), kPdeOld, sizeof(kPdeOld)) == b + 158);
    assert(!PdeFind(b, b + sizeof(b) - 1, kPdeOld, sizeof(kPdeOld)));
    memcpy(b + 7, kPdeOld, sizeof(kPdeOld));
    assert(!PdeFind(b, b + sizeof(b), kPdeOld, sizeof(kPdeOld)));
}
