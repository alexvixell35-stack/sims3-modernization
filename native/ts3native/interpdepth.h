// [Interp] Depth128 (docs/873, default 0): shared part. The patch itself is interpdepth.cpp; this header is what the
// modules that read or check ves_exec's frame records need (mintcall.cpp, monojit.cpp, monojit-ret.h, monothread-m5.cpp),
// so it is also seen by native/monohost (through mintcall.cpp), where nothing is patched and every answer is EA's.
//
// ves_exec_method_with_context 0xE53EB0 keeps its interpreted frames in a record array on its own C frame: ebp-0x4C74,
// 63 records of 0x130, limit `cmp edx, 0x3F` at 0xE56290 (docs/130 §1). With the switch on, the C frame grows from 0x4C74
// to 0x99A4 bytes and the array starts at ebp-0x99A4 (128 records); the locals above the array (ebp-0x1A4 .. ebp) keep
// their offsets. Every place that names the array's start reads g_idRecBase instead of the literal.
#ifndef TS3N_INTERPDEPTH_H
#define TS3N_INTERPDEPTH_H

static long g_idRecBase = -0x4C74;  // record 0 off ves_exec's ebp (EA: -0x4C74; [Interp] Depth128: -0x99A4)
static int g_idOn;                  // 1 once every site below holds its new value

// One instruction field the patch rewrites. bytes = EA's whole instruction (Steam 1.67), off/size = the field in it.
struct IdSite {
    unsigned long addr;
    unsigned char len, off, size;
    unsigned char bytes[7];
    long newv;
};
// [verified: capstone over 0xE53EB0-0xE59880; every ebp-relative operand below -0x1A4 in the function is listed (20), there
// is none in [-0x1A4, -0x100), and the frame size, the two stack restores and the limit are the only other users]
static const IdSite kIdSites[22] = {
    {TS3A(0x00E53EB3), 5, 1, 4, {0xB8, 0x74, 0x4C, 0x00, 0x00}, 0x99A4},                  // mov eax, 0x4C74 (_chkstk size)
    {TS3A(0x00E53ECF), 6, 2, 4, {0x8D, 0x85, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // lea eax, [ebp-0x4C74] (array global)
    {TS3A(0x00E53F34), 7, 3, 4, {0x8D, 0xBC, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},     // resume: record
    {TS3A(0x00E5405E), 7, 3, 4, {0x8B, 0x8C, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},
    {TS3A(0x00E54068), 7, 3, 4, {0x8B, 0xB4, 0x05, 0x94, 0xB3, 0xFF, 0xFF}, -0x999C},     // record +8
    {TS3A(0x00E5406F), 7, 3, 4, {0x8D, 0x84, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},
    {TS3A(0x00E543EA), 7, 3, 4, {0x8B, 0x8C, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},     // frame return
    {TS3A(0x00E543F1), 7, 3, 4, {0x8B, 0xBC, 0x05, 0x90, 0xB3, 0xFF, 0xFF}, -0x99A0},     // record +4
    {TS3A(0x00E543F8), 7, 3, 4, {0x8B, 0xB4, 0x05, 0x94, 0xB3, 0xFF, 0xFF}, -0x999C},     // record +8
    {TS3A(0x00E543FF), 7, 3, 4, {0x8D, 0x9C, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},
    {TS3A(0x00E544BA), 6, 2, 4, {0x8D, 0x95, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // frame save arg
    {TS3A(0x00E544FA), 6, 2, 4, {0x8D, 0x8D, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // sim_chkyld: pause check arg
    {TS3A(0x00E54535), 6, 2, 4, {0x8D, 0x85, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // sim_chkyld2: pause check arg
    {TS3A(0x00E56290), 3, 2, 1, {0x83, 0xFA, 0x3F}, 0x7F},                                 // cmp edx, 0x3F: the limit
    {TS3A(0x00E562A4), 7, 3, 4, {0x8D, 0x84, 0x05, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},     // common push: caller record
    {TS3A(0x00E562F2), 7, 3, 4, {0x8D, 0xBC, 0x15, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},     // common push: callee record
    {TS3A(0x00E5939F), 6, 2, 4, {0x8D, 0x8D, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // sim_sleep: pause check arg
    {TS3A(0x00E59796), 6, 2, 4, {0x8D, 0x95, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},           // exit: frame save arg
    {TS3A(0x00E597C5), 6, 2, 4, {0x8D, 0xA5, 0x80, 0xB3, 0xFF, 0xFF}, -0x99B0},           // lea esp, [ebp-0x4C80] (exit A)
    {TS3A(0x00E597F0), 7, 3, 4, {0x8D, 0xBC, 0x15, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},
    {TS3A(0x00E59841), 6, 2, 4, {0x8B, 0x85, 0x8C, 0xB3, 0xFF, 0xFF}, -0x99A4},
    {TS3A(0x00E59872), 6, 2, 4, {0x8D, 0xA5, 0x80, 0xB3, 0xFF, 0xFF}, -0x99B0},           // lea esp, [ebp-0x4C80] (exit B)
};

// `lit` (EA's bytes at `at`) as the game holds them after the patch: every patched field inside [at, at+n) gets its new value.
inline const unsigned char* IdLive(unsigned long at, const unsigned char* lit, unsigned long n, unsigned char* out) {
    memcpy(out, lit, n);
    if (!g_idOn) return out;
    for (int i = 0; i < 22; i++) {
        const IdSite& s = kIdSites[i];
        for (unsigned k = 0; k < s.size; k++) {
            const unsigned long a = s.addr + s.off + k;
            if (a >= at && a < at + n) out[a - at] = (unsigned char)((unsigned long)s.newv >> (8 * k));
        }
    }
    return out;
}

// The game's bytes at `at` as EA shipped them: the live bytes with every patched field put back (for checks that hash EA's code).
inline const unsigned char* IdOrig(unsigned long at, unsigned long n, unsigned char* out) {
    memcpy(out, (const void*)(uintptr_t)at, n);
    if (!g_idOn) return out;
    for (int i = 0; i < 22; i++) {
        const IdSite& s = kIdSites[i];
        for (unsigned k = 0; k < s.size; k++) {
            const unsigned long a = s.addr + s.off + k;
            if (a >= at && a < at + n) out[a - at] = s.bytes[s.off + k];
        }
    }
    return out;
}

#endif
