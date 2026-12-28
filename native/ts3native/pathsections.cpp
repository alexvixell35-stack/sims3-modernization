// [PathSections] Enabled (default 1), docs/2099, EA-173. RoutingPath slot +0x44 (0x81EEB0) renumbers the sections of a path from 0
// without gaps, and with them the portals (doors, stairs) that belong to a section. [verified, capstone; run in an emulator]
// It compares each node's old section number with the NEW number of the node before. After a gap (0, 0, 2, 2, 2) the two are never
// the same again, so the section is cut after its first node, or after every node (0, 0, 1, 2, 2), and a portal of it stays with the
// first node alone. Fix: 18 bytes at the end of the loop keep the node's old number for the next comparison instead.
static const DWORD PSC_SITE = TS3A(0x0081EF5D);
//                               mov [eax+28h],esi | mov eax,[esp+14h]    | add eax,1       | cmp eax,edi | addss xmm2,xmm0       | mov edx,esi
static const u8 PSC_WAS[18] = {0x89, 0x70, 0x28,     0x8B, 0x44, 0x24, 0x14, 0x83, 0xC0, 0x01, 0x3B, 0xC7,   0xF3, 0x0F, 0x58, 0xD0, 0x8B, 0xD6};
//                               mov edx,esi | xchg [eax+28h],edx | the same as before
static const u8 PSC_NOW[18] = {0x8B, 0xD6,   0x87, 0x50, 0x28,     0x8B, 0x44, 0x24, 0x14, 0x83, 0xC0, 0x01, 0x3B, 0xC7,   0xF3, 0x0F, 0x58, 0xD0};
static bool PscApply(u8* site) {
    if (!Matches(site, PSC_WAS, 18)) return Log("SKIP path sections: other code at 0x%08X, nothing written", PSC_SITE), false;
    if (!Write(site, PSC_NOW, 18)) return Log("FAIL path sections: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   path sections at 0x%08X", PSC_SITE), true;
}
static void InstallPathSections(const wchar_t* ini) {
    if (PSC_SITE && GetPrivateProfileIntW(L"PathSections", L"Enabled", 1, ini)) PscApply((u8*)(uintptr_t)PSC_SITE);
}
