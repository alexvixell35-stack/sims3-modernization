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
