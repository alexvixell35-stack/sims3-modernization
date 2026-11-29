// docs/537 §39: [MonoJit] I8Tmpl (the i8 compare-and-branch templates) and [MonoJit] YbInline (leaf inlining of four named
// callees, for yield bodies), shared by ts3native (monojit.cpp) and monohost (monohost-jit.cpp). Included after JitTryInline and
// monojit-bound.h. The includer defines JYB_FORCEJIT and JYB_PROXY (addresses, as JitTryInline reads them), JYB_OPLEN(w),
// JYB_SUPER(w) (EA's opcode length table and superop descriptor), JYB_OPNAME(op), JYB_LOG(...) (one capped log line) and,
// in the host only, JYB_TESTKEY (the corpus kernels' class prefix, inlined by the same rules).
#pragma once

// ---- I8Tmpl: a = [esi-16], b = [esi-8], both popped first (EA's handlers 0xE54CEE-0xE5585C pop with sub esi, 0x10 and compare
// the high dwords, then the low dwords unsigned [verified: 0xE55091 blt.i8.s, 0xE55837 blt.un.i8]). sub / sbb over the halves
// leaves SF, OF and CF of the full 64-bit difference, so jl / jge / jb / jae decide a < b and a >= b exactly; gt / le swap the
// operands. x: the jcc byte | 0x100 (b - a instead of a - b) | 0x200 (equality: xor and or of the halves, ZF). Returns the rel32.
static u8* EmitBr8(Em& e, int x) {
    e.addEsi(-16);  // first: add / sub change the flags the jcc reads
    if (x & 0x200) {
        e.op(0x8B, EAX, ESI, 0); e.op(0x33, EAX, ESI, 8); e.op(0x8B, ECX, ESI, 4); e.op(0x33, ECX, ESI, 12);
        e.rr(0x0B, ECX, EAX);  // or eax, ecx
    } else {
        const int l = x & 0x100 ? 8 : 0, r = 8 - l;
        e.op(0x8B, EAX, ESI, l); e.op(0x8B, EDX, ESI, l + 4); e.op(0x3B, EAX, ESI, r); e.op(0x1B, EDX, ESI, r + 4);  // cmp lo; sbb hi
    }
    return e.jcc(x & 0xFF);
}
// ldc.i8 (EA's 0xE546D0): the two dwords of words 1-4 to [esi], [esi+4]; esi += 8
static void EmitLdc8(Em& e, const unsigned short* ip) {
    e.b(0xC7); e.m(0, ESI, 0); e.d(*(const DWORD*)(ip + 1)); e.b(0xC7); e.m(0, ESI, 4); e.d(*(const DWORD*)(ip + 3)); e.addEsi(8);
}

// ---- YbInline. Kinds (log names): 0 static leaf (GameUtils.IsInstalled: ldsfld, ldarg, and, ceq), 1 guard (Lot.UpdateDoorPrivacy's
// `if (!mbNeedPrivacyUpdate) return;`: the call is skipped while the field is 0), 2 bound static (SimClock.get_CurrentTicks, an
// EA native body: called through EA's 0xE525C0 as BoundCall does, no interpreter call). List`1.get_Count is JitTryInline's
// (Inline >= 1, listed and compiled). The rules are JitTryInline's: every test before any write (null this, remoting class,
// ForceJIT, the frame fits the arena chunk, an uninitialised class), each failing test runs EA's call from the same state, so its
// exceptions and class constructors stay EA's. One difference: the callee is not hash-gated (a ts3fixes swap of UpdateDoorPrivacy
// changes its body); its live transformed words are read instead and the code pointer is compared at run time.
#ifndef JYB_SWITCH_DECLARED  // the host reads it before this include
static bool g_jitYbInline;  // [MonoJit] YbInline / MONOHOST_JITYBI
#endif
static LONG g_jybHits[3], g_jybNo, g_jybRuns;  // sites inlined per kind, keyed sites refused, bound calls run
static const char* const kJybKind[3] = {"static", "guard", "bound"};
static const char* const kJybKeys[] = {"GameUtils.IsInstalled", "Lot.UpdateDoorPrivacy", "SimClock.get_CurrentTicks", "List`1.get_Count"};
static bool JybEnds(const char* s, const char* key) {  // s ends in ".key" or is key
    const size_t n = strlen(s), k = strlen(key);
    return n >= k && !strcmp(s + n - k, key) && (n == k || s[n - k - 1] == '.');
}
static bool JybKeyName(const char* s) {
    for (const char* k : kJybKeys) if (JybEnds(s, k)) return true;
#ifdef JYB_TESTKEY
    if (strstr(s, JYB_TESTKEY)) return true;
#endif
    return false;
}
static bool JybNo() { g_jybNo++; return false; }
// the callee's base ops from its original words (superops expanded, compiled words read through the table); real[] = first op of an
// instruction. all: the whole body must fit max ops. Returns the op count, -1 = not decodable here
static int JybDecode(const u8* c, unsigned short* ops, const unsigned short** at, bool* real, int max, bool all) {
    const unsigned short* code = *(const unsigned short* const*)c;
    const int words = *(const unsigned short*)(c + 0x3A);
    int no = 0, i = 0;
    for (; i < words && no < max;) {
        const unsigned short w = JitOrigWord(code + i);
        if (w == 0xE8 || w > 0x1C0 || w == 0x1A9 || w == 0x1AA) return -1;
        unsigned short tmp[2] = {w, 0};
        const int len = w <= 0x1A8 ? JYB_OPLEN(w) : JitLen(tmp);
        if (len <= 0) return -1;
        if (w >= 0x1AB) {
            const u8* d = JYB_SUPER(w);
            int m = *(const unsigned short*)(d + 4), p = i;
            for (int k = 0; k < m; k++) {
                if (no >= max) return all ? -1 : no;
                const unsigned short b = ((const unsigned short*)(d + 6))[k];
                ops[no] = b, at[no] = code + p, real[no++] = k == 0;
                p += JYB_OPLEN(b);
            }
        } else
            ops[no] = w, at[no] = code + i, real[no++] = true;
        i += len;
    }
    return all && i < words ? -1 : no;
}
// the high dword of EA's return copy (callee eval slot 0, the frame placed at the chunk top) and the low dword: as JitTryInline
static void JybResult(Em& b, int resOff, unsigned short w3E) {
    b.op(0x8B, EAX, EBP, 8); b.op(0x8B, EAX, EAX, 0x13C); b.op(0x8B, EAX, EAX, 0); b.op(0x8B, EAX, EAX, w3E + 4);
    b.op(0x89, EAX, ESI, resOff + 4);
    b.op(0x89, ECX, ESI, resOff);
}
static void JybFitsChunk(Em& b, unsigned short w38, u8** slow, int& ns) {  // the callee frame fits the current arena chunk
    b.op(0x8B, ECX, EBP, 8); b.op(0x8B, ECX, ECX, 0x13C);
    b.rr(0x85, ECX, ECX); slow[ns++] = b.jcc(0x84);
    b.op(0x8B, EDX, ECX, 0); b.b(0x81); b.b(0xC2); b.d(w38);
    b.op(0x3B, EDX, ECX, 4); slow[ns++] = b.jcc(0x87);
}
// inline body in buf, then jmp over EA's call; every slow jcc lands on that call (EmitExit from the site's state)
static bool JybCommit(Em& e, const u8* buf, Em& b, u8* const* slow, int ns, const unsigned short* ip, DWORD op, int kind, const u8* c, const u8* callerRm) {
    const size_t len = (size_t)(b.p - buf);
    u8* base = e.p;
    memcpy(e.p, buf, len);
    e.p += len;
    u8* skip = e.jmp();
    for (int s = 0; s < ns; s++) Fix(slow[s] - buf + base, e.p);
    EmitExit(e, ip, op, false);
    Fix(skip, e.p);
    if (g_jybHits[kind]++ < 64) {
        char a[256], m[256];
        JYB_LOG("jit: ybinline %s %s in %s", kJybKind[kind], JitMethodName(c, a, sizeof(a)), JitMethodName(callerRm, m, sizeof(m)));
    }
    return true;
}
// kind 0: a static leaf. ldarg (32-bit and narrower), ldsfld of a 32-bit or narrower field, constants, and / or / xor / add / sub,
// the compares, ceq0, not / neg, pop, ret / ret.void; up to 12 ops. Arguments are the caller's top n slots; the result replaces them.
static bool JybStatic(Em& e, const unsigned short* ip, DWORD op, const u8* c, const u8* callerRm) {
    if (*(const DWORD*)(c + 0x24) || c[0x41] || !(*(const DWORD*)(c + 0x44) & 0x100)) return JybNo();  // native body, clauses, not transformed
    unsigned short ops[24]; const unsigned short* at[24]; bool real[24];
    const int no = JybDecode(c, ops, at, real, 24, true);
    if (no < 0) return JybNo();
    const int n = c[0x40];
    const bool value = c[0x44] != 1;
    const DWORD* argOff = *(const DWORD* const*)(c + 0x1C);
    const DWORD* citems = *(const DWORD* const*)(c + 0x14);
    static u8 buf[512];
    Em b = {buf};
    u8* slow[20];
    int ns = 0;
    b.b(0x80); b.b(0x3D); b.d(JYB_FORCEJIT); b.b(0x75); slow[ns++] = b.jcc(0x85);  // MonoPatcher ForceJIT active
    b.b(0x81); b.b(0x3D); b.d((DWORD)(uintptr_t)c); b.d(*(const DWORD*)c);          // cmp [rm], code: still the body read here
    slow[ns++] = b.jcc(0x85);
    if (value) JybFitsChunk(b, *(const unsigned short*)(c + 0x38), slow, ns);
    const int regs[2] = {ECX, EDX};
    int sp = 0, k = 0, ret = -1;
    for (; k < no && g_opInfo[ops[k]].kind == K_STINARG; k++) {}
    if (no - k > 12) return JybNo();
    for (; k < no && ret < 0; k++) {
        const JitOpInfo t = g_opInfo[ops[k]];
        const int w = t.width, u16 = at[k][1];
        const int r = sp < 2 ? regs[sp] : -1, r0 = sp >= 2 ? regs[sp - 2] : -1, r1 = sp >= 1 ? regs[sp - 1] : -1;
        switch (t.kind) {
        case K_LDARG: {
            int idx = -1;
            for (int a = 0; a < n; a++) if ((int)argOff[a] == u16) idx = a;
            if (r < 0 || idx < 0 || w == 6 || w == 7) return JybNo();
            b.load(w, r, ESI, -(n - idx) * 8); sp++; break;
        }
        case K_LDSFLD: {  // as JitCompile resolves it: the vtable and offset are constants, a thread static or a value type is refused
            const u8* item = (const u8*)(uintptr_t)citems[u16];
            if (r < 0 || !item) return JybNo();
            const int ww = w == 8 ? JitTypeWidth(*(const u8* const*)item) : w;
            const bool fast = ops[k] == 0x067 || ops[k] == 0x068;
            const DWORD vt = ops[k] == 0x066 || fast ? citems[at[k][2]] : (DWORD)(uintptr_t)JitStaticVt(item);
            const int off = *(const int*)(item + 8);
            if (ww < 1 || ww > 5 || !vt || off < 0 || (!fast && JitSpecialStatic(item))) return JybNo();
            slow[ns++] = b.classInitExit(vt);                       // not initialised: EA's call runs the class constructor
            b.b(0x8B); b.b(0x05 | (r << 3)); b.d(vt + 0xC);           // mov r, [vt+0xC] (the class's static data)
            b.load(ww, r, r, off); sp++; break;
        }
        case K_LDC: if (r < 0) return JybNo(); b.movRI(r, (DWORD)t.x); sp++; break;
        case K_LDCS: if (r < 0) return JybNo(); b.movRI(r, (DWORD)(int)(short)u16); sp++; break;
        case K_LDCI4: if (r < 0) return JybNo(); b.movRI(r, *(const DWORD*)(at[k] + 1)); sp++; break;
        case K_BIN: if (sp < 2) return JybNo(); b.rr(t.x, r0, r1); sp--; break;
        case K_CMP:
            if (sp < 2) return JybNo();
            b.rr(0x39, r0, r1); b.b(0x0F); b.b(t.x); b.b(0xC0 | r0); b.b(0x0F); b.b(0xB6); b.b(0xC0 | (r0 << 3) | r0);
            sp--; break;
        case K_CEQ0:
            if (sp < 1) return JybNo();
            b.rr(0x85, r1, r1); b.b(0x0F); b.b(0x94); b.b(0xC0 | r1); b.b(0x0F); b.b(0xB6); b.b(0xC0 | (r1 << 3) | r1); break;
        case K_UN: if (sp < 1) return JybNo(); b.b(0xF7); b.b(0xC0 | (t.x << 3) | r1); break;
        case K_POP: if (sp < 1) return JybNo(); sp--; break;
        case K_RET: ret = k; break;
        default: return JybNo();
        }
    }
    const char* rn = ret >= 0 ? JYB_OPNAME(ops[ret]) : "";
    if (ret != no - 1 || (value ? strcmp(rn, "ret") || sp != 1 : strcmp(rn, "ret.void") || sp != 0)) return JybNo();
    const int resOff = -n * 8;
    if (value) JybResult(b, resOff, *(const unsigned short*)(c + 0x3E));
    const int dsp = resOff + (value ? 8 : 0);
    if (dsp) { b.b(0x81); b.b(dsp > 0 ? 0xC6 : 0xEE); b.d((DWORD)(dsp > 0 ? dsp : -dsp)); }
    return JybCommit(e, buf, b, slow, ns, ip, op, 0, c, callerRm);
}
// kind 1: an instance void callee of a reference type whose body starts `ldthis; ldfld (1-4 bytes); brfalse T` with ret.void at T.
// Field 0: the call is skipped (this and the arguments popped, as the callee's ret.void leaves the caller); else EA's call runs.
// Nothing before the branch can throw once this is not null, so a clause anywhere in the body does not matter.
static bool JybGuard(Em& e, const unsigned short* ip, DWORD op, const u8* c, const u8* callerRm) {
    const DWORD fl = *(const DWORD*)(c + 0x44);
    if ((fl & 0x400) || c[0x44] != 1 || *(const DWORD*)(c + 0x24) || !(fl & 0x100)) return JybNo();  // vt this, a value, native, not transformed
    unsigned short ops[3]; const unsigned short* at[3]; bool real[3];
    if (JybDecode(c, ops, at, real, 3, false) != 3) return JybNo();
    const JitOpInfo t1 = g_opInfo[ops[1]], t2 = g_opInfo[ops[2]];
    if (g_opInfo[ops[0]].kind != K_LDTHIS || t1.kind != K_LDFLD || t1.width < 1 || t1.width > 5 || !real[2] || (t2.kind != K_BFS && t2.kind != K_BF)) return JybNo();
    const unsigned short* code = *(const unsigned short* const*)c;
    const int words = *(const unsigned short*)(c + 0x3A);
    const int tw = (int)(at[2] - code) + (t2.kind == K_BFS ? (int)(short)at[2][1] : *(const int*)(at[2] + 1));
    if (tw <= 0 || tw >= words) return JybNo();
    const unsigned short rw = JitOrigWord(code + tw);
    if (rw > 0x1A8 || strcmp(JYB_OPNAME(rw), "ret.void")) return JybNo();
    const int n = c[0x40], thisOff = -(n + 1) * 8;
    static u8 buf[256];
    Em b = {buf};
    u8* slow[8];
    int ns = 0;
    b.op(0x8B, EAX, ESI, thisOff);                                     // mov eax, this
    b.rr(0x85, EAX, EAX); slow[ns++] = b.jcc(0x84);                   // null: EA's path throws
    b.b(0x80); b.b(0x3D); b.d(JYB_FORCEJIT); b.b(0x75); slow[ns++] = b.jcc(0x85);
    b.op(0x8B, ECX, EAX, 0); b.rr(0x85, ECX, ECX); slow[ns++] = b.jcc(0x84);  // EA's remoting check reads this->vtable->klass
    b.op(0x8B, ECX, ECX, 0); b.b(0x3B); b.b(0x0D); b.d(JYB_PROXY); slow[ns++] = b.jcc(0x84);
    b.b(0x81); b.b(0x3D); b.d((DWORD)(uintptr_t)c); b.d((DWORD)(uintptr_t)code); slow[ns++] = b.jcc(0x85);  // still the body read here
    b.load(t1.width, ECX, EAX, at[1][1]); b.rr(0x85, ECX, ECX); slow[ns++] = b.jcc(0x85);  // field set: EA's call
    b.b(0x81); b.b(0xEE); b.d((DWORD)-thisOff);                       // sub esi: this and the arguments gone
    return JybCommit(e, buf, b, slow, ns, ip, op, 1, c, callerRm);
}
// kind 2: SimClock.get_CurrentTicks's EA native body (binder row 359): invoker 0xE05860 (0x24 bytes) and body 0xE057C0 (0x92
// bytes) [verified: disassembly, Steam 1.67]; FNV-1a of both must match, so another build or a changed body stays a call.
static const DWORD kJybTicksFnv = 0xC0259CA6u;  // FNV-1a of the two byte ranges in the Steam 1.67 exe (PE stamp 0x52DEC247)
static DWORD g_jybTicksInv;  // the invoker whose bytes matched once (the selftest sets its stand-in here)
static bool JybTicksOk(DWORD inv) {
    if (inv && inv == g_jybTicksInv) return true;
    const u8* p = (const u8*)(uintptr_t)inv;
    if (!inv || p[0x1B] != 0xE8) return false;  // the invoker's call to its body
    const DWORD body = inv + 0x20 + *(const DWORD*)(p + 0x1C);
    if (JitBoundFnv(JitBoundFnv(0x811C9DC5, inv, 0x24), body, 0x92) != kJybTicksFnv) return false;
    g_jybTicksInv = inv;
    return true;
}
// EA's static call into a native body, as JitBoundCall (frame +8 the return slot = the eval top, +0x14 the arguments, no this);
// 0 = the body left an exception: nothing of the caller's was written, the site exits and EA's call runs the reader again
static DWORD __cdecl JybBoundStatic(const u8* rm, DWORD* top, const DWORD* ebp) {
    const int n = rm[0x40];
    DWORD f[10] = {};
    f[0] = ebp[-2], f[1] = (DWORD)(uintptr_t)rm, f[2] = (DWORD)(uintptr_t)top, f[5] = (DWORD)(uintptr_t)(top - 2 * n);
    u8* ctx = (u8*)(uintptr_t)ebp[3];
    const DWORD cur = *(const DWORD*)(ctx + 8);
    *(DWORD*)(ctx + 8) = (DWORD)(uintptr_t)f;
    g_jitBoundEntry((DWORD)(uintptr_t)f, (DWORD)(uintptr_t)ctx);
    *(DWORD*)(ctx + 8) = cur;
    if (f[8]) return 0;
    g_jybRuns++;
    DWORD* slot = top - 2 * n;
    slot[0] = top[0], slot[1] = top[1];
    return (DWORD)(uintptr_t)(slot + 2);
}
static bool JybBound(Em& e, const unsigned short* ip, DWORD op, const u8* c, const u8* callerRm) {
    const DWORD inv = *(const DWORD*)(c + 0x24);
    if (g_jitLazyPass || c[0x44] == 1 || (*(const DWORD*)(c + 0x44) & 0x400) || !JybTicksOk(inv)) return JybNo();  // lazy body: no frame of its own
    static u8 buf[64];
    Em b = {buf};
    u8* slow[2];
    int ns = 0;
    b.b(0x80); b.b(0x3D); b.d(JYB_FORCEJIT); b.b(0x75); slow[ns++] = b.jcc(0x85);
    b.b(0x50 + EBP); b.b(0x50 + ESI); b.b(0x68); b.d((DWORD)(uintptr_t)c);  // push ebp; push esi; push rm
    b.b(0xE8); const DWORD callAt = (DWORD)(b.p - buf); b.d(0);             // call JybBoundStatic (fixed after the copy)
    b.b(0x83); b.b(0xC4); b.b(12);
    b.rr(0x85, EAX, EAX); slow[ns++] = b.jcc(0x84);                        // an exception: EA's call runs it again
    b.rr(0x8B, EAX, ESI);                                                  // mov esi, eax
    u8* const base = e.p;
    JybCommit(e, buf, b, slow, ns, ip, op, 2, c, callerRm);
    *(DWORD*)(base + callAt) = (DWORD)(uintptr_t)JybBoundStatic - ((DWORD)(uintptr_t)(base + callAt) + 4);
    return true;
}
// a call / callvirt site of a compiled body: one of the keyed callees inlined, else false (nothing emitted)
static bool JitYbiSite(Em& e, const unsigned short* ip, DWORD op, const u8* callerRm) {
    if (op != 0xEA && op != 0xEC) return false;
    const DWORD* items = *(const DWORD* const*)(callerRm + 0x14);
    const u8* c = (const u8*)(uintptr_t)items[op == 0xEA ? ip[1] : ip[3]];
    const u8* mm = c ? *(const u8* const*)(c + 8) : NULL;
    if (!mm) return false;
    char nm[256];
    if (!JybKeyName(JitMethodName(c, nm, sizeof(nm)))) return false;
    const DWORD fl = *(const DWORD*)(c + 0x44);
    if (op == 0xEC && ((fl & 0x400) || (*(const unsigned short*)mm & 0x40))) return JybNo();  // callvirt: non-virtual, reference type
    if (!(fl & 0x200)) return *(const DWORD*)(c + 0x24) ? JybBound(e, ip, op, c, callerRm) : JybStatic(e, ip, op, c, callerRm);
    return JybGuard(e, ip, op, c, callerRm);
}
