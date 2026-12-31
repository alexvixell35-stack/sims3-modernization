// rmnames.cpp: a name through nested classes, and wrong addresses.
static void TestRmNames() {
    static DWORD out[32], in[32], m[16];
    out[0x34 / 4] = (DWORD)(uintptr_t)"Outer"; out[0x38 / 4] = (DWORD)(uintptr_t)"A.B";
    in[0x34 / 4] = (DWORD)(uintptr_t)"Inner"; in[0x38 / 4] = (DWORD)(uintptr_t)""; in[0x28 / 4] = (DWORD)(uintptr_t)out;
    m[2] = (DWORD)(uintptr_t)in; m[6] = (DWORD)(uintptr_t)"Run";
    char b[900];
    RnName((DWORD)(uintptr_t)m, b, 900);
    assert(strcmp(b, "A.B.Outer+Inner.Run") == 0);
    RnName(0x58000000, b, 900);
    m[2] = 0x58000000;
    char c[900];
    RnName((DWORD)(uintptr_t)m, c, 900);
    assert(b[0] == 0 && c[0] == 0);
}
