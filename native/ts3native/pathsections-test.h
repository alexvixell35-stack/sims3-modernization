// Selftest of [PathSections] (pathsections.cpp, docs/2099): the real patch on a loop that does what 0x81EEB0 does.
struct PsxNode { float pos[8]; float len, at; int section; int rest; };
static_assert(sizeof(PsxNode) == 0x30 && offsetof(PsxNode, len) == 0x20 && offsetof(PsxNode, section) == 0x28, "the game's path node");
struct PsxPath { PsxNode *first, *end; int portal; };  // portal = the section of the one portal
static __declspec(naked) void __fastcall PsxRenumber(PsxPath*) {
    __asm {
        push ebx
        push esi
        push edi
        sub esp, 20h
        mov edi, [ecx + 4]
        sub edi, [ecx]
        mov eax, edi
        cdq
        mov ebx, 30h
        idiv ebx
        mov edi, eax
        xorps xmm0, xmm0
        xor edx, edx
        xor esi, esi
        mov [esp + 14h], edx
        mov [esp + 18h], edx
        test edi, edi
        je done
    next:
        mov eax, [ecx]
        add eax, [esp + 18h]
        cmp [eax + 28h], edx
        je same
        cmp dword ptr [esp + 14h], 0
        jbe first
        add esi, 1
    first:
        cmp [eax + 28h], esi
        je same
        mov ebx, [eax + 28h]
        cmp [ecx + 8], ebx
        jne same
        mov [ecx + 8], esi
    same:
        movss xmm2, [eax + 20h]
        add dword ptr [esp + 18h], 30h
        movss [eax + 24h], xmm0
        _emit 0x89
        _emit 0x70
        _emit 0x28
        _emit 0x8B
        _emit 0x44
        _emit 0x24
        _emit 0x14
        _emit 0x83
        _emit 0xC0
        _emit 0x01
        _emit 0x3B
        _emit 0xC7
        _emit 0xF3
        _emit 0x0F
        _emit 0x58
        _emit 0xD0
        _emit 0x8B
        _emit 0xD6
        movaps xmm0, xmm2
        mov [esp + 14h], eax
        jb next
    done:
        add esp, 20h
        pop edi
        pop esi
        pop ebx
        ret
    }
}
static u8* g_psxCode;  // a copy that may be written
static bool PsxIs(const char* in, const char* out, int portal, int portalOut) {  // one digit per node
    PsxNode n[16] = {};
    const int count = (int)strlen(in);
    PsxPath p = {n, n + count, portal};
    for (int i = 0; i < count; i++) n[i].section = in[i] - '0', n[i].len = 1.0f;
    ((void(__fastcall*)(PsxPath*))g_psxCode)(&p);
    bool good = p.portal == portalOut;
    for (int i = 0; i < count; i++) good = good && n[i].section == out[i] - '0' && n[i].at == (float)i;
    return good;
}
static void TestPathSections() {
    const u8* from = (const u8*)(uintptr_t)PsxRenumber;
    if (*from == 0xE9) from += 5 + *(const int*)(from + 1);  // an incremental link jumps to the body
    g_psxCode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(g_psxCode, from, 256);
    u8* site = g_psxCode;
    while (memcmp(site, PSC_WAS, 18)) site++;
    assert(PsxIs("00011122", "00011122", 1, 1));  // no gap: right without the patch
    assert(PsxIs("00222", "00122", 2, 1));        // EA's fault: the section is cut and its portal stays with the first node
    assert(PsxIs("0333777", "0123456", 3, 1));    // ... after every node
    site[0] ^= 1;
    assert(!PscApply(site) && site[1] == 0x70);  // other code: nothing is written
    site[0] ^= 1;
    assert(PscApply(site) && !memcmp(site, PSC_NOW, 18));
    assert(PsxIs("00011122", "00011122", 1, 1) && PsxIs("00222", "00111", 2, 1) && PsxIs("0333777", "0111222", 7, 2));
    assert(PsxIs("2223345", "0001123", 3, 1) && PsxIs("5", "0", 5, 0) && PsxIs("", "", 4, 4));
    VirtualFree(g_psxCode, 0, MEM_RELEASE);
}
