// TestEaCrashFixes ([EaCrashFixes] ConformActor + ThumbPose + ThumbPoseBones + GeomBoneIndex + MintDivGuard, eafix.cpp, docs/67 §26.4 / §27.5 /
// §28, docs/213 §8). Included by selftest.cpp.
// Fake AnimationComponents, controllers and refcounted owners; the patched ask sequence and the after-evaluation stub run
// for real on copies of the game's bytes.

static DWORD g_eaVts[3][8];  // [0] live AnimationComponent +8 stand-in, [1] another actor type, [2] slot +0x10 outside .text
static LONG g_eaAsks;
static u8* g_eaAskActor;
static bool __fastcall EaFakeAsk(u8* actor, void*, u8* ctl) {
    g_eaAsks++, g_eaAskActor = actor;
    return ctl[0x24] == 0;  // any answer the caller can see
}
static void* __fastcall EaFakeCtor(u8* comp, void*, void* owner) {
    *(void**)(comp + 4) = owner, *(DWORD*)(comp + 8) = (DWORD)(uintptr_t)g_eaVts[0];
    return comp;
}
static void __fastcall EaFakeDtor(u8* comp) { *(DWORD*)(comp + 8) = CA_ANIM_VT8; }  // EA's dtor leaves this vtable word

static LONG g_eaReleases, g_eaFreed;
static void __fastcall EaFakeRelease(u8** ref) {
    g_eaReleases++;
    if (*ref && --*(LONG*)(*ref + 4) == 0) g_eaFreed++;
}

static u8* g_eaStubObj;
static DWORD g_eaStubOut[5];  // ecx, ebx, esi, edi, eax after the stub
static void EaRunTpStub() {
    __asm {
        push ebx
        push esi
        push edi
        sub esp, 0x100
        mov eax, g_eaStubObj
        mov [esp + 0x28], eax
        lea ecx, [esp + 0x28]
        call TpDefer
        mov dword ptr [esp + 0xAC], 0x5A5A5A5A
        mov ebx, 0x11111111
        mov esi, 0x22222222
        mov edi, 0x33333333
        mov eax, 0x44444444
        call TpAfterStub
        mov g_eaStubOut[0], ecx
        mov g_eaStubOut[4], ebx
        mov g_eaStubOut[8], esi
        mov g_eaStubOut[12], edi
        mov g_eaStubOut[16], eax
        add esp, 0x100
        pop edi
        pop esi
        pop ebx
    }
}

// ThumbPoseBones: the stubs run on a fake render frame (call sites b / a; site c is jumped to and jumps to TbtBackC)
static u8* g_tbtHolder;
static u8* g_tbtRig;
static DWORD g_tbtOut[6];  // stored pose (c: eax), ecx, esi, eax, ebx, edi
static __declspec(naked) void TbtBackC() { __asm { ret } }  // [esp] = the return address of the call to TbtEnterC
static __declspec(naked) void TbtEnterC() { __asm { jmp TbStubC } }
static void EaRunTbStub(int which) {  // 0 = a, 1 = b
    void* stub = which ? (void*)&TbStubB : (void*)&TbStubA;
    __asm {
        push ebx
        push esi
        push edi
        mov edx, stub
        sub esp, 0x500
        mov eax, g_tbtRig
        mov [esp + 0x7C], eax
        mov dword ptr [esp + 0xA8], 0x5A5A5A5A
        mov dword ptr [esp + 0x45C], 0x77777777
        mov eax, g_tbtHolder
        mov [esp + 0x28], eax
        mov ebx, 0x11111111
        mov esi, 0x22222222
        mov edi, 0x33333333
        call edx
        mov g_tbtOut[4], ecx
        mov g_tbtOut[8], esi
        mov g_tbtOut[12], eax
        mov g_tbtOut[16], ebx
        mov g_tbtOut[20], edi
        mov eax, [esp + 0x45C]
        mov g_tbtOut[0], eax
        add esp, 0x500
        pop edi
        pop esi
        pop ebx
    }
}
static void EaRunTbStubC() {
    __asm {
        push ebx
        push esi
        push edi
        sub esp, 0x500
        mov eax, g_tbtRig
        mov [esp + 0x78], eax  // the stub's [esp+0x7C]: it runs below our return address
        mov eax, g_tbtHolder
        mov ebx, 0x11111111
        mov esi, 0x22222222
        mov edi, 0x33333333
        mov ecx, 0x44444444
        call TbtEnterC
        mov g_tbtOut[0], eax
        mov g_tbtOut[4], ecx
        mov g_tbtOut[8], esi
        mov g_tbtOut[16], ebx
        mov g_tbtOut[20], edi
        add esp, 0x500
        pop edi
        pop esi
        pop ebx
    }
}

// MintDivGuard: a stub runs on a fake eval stack; the game's targets are landing pads that record where it went
static DWORD g_mdtSp, g_mdtKind, g_mdtEsi, g_mdtEdi, g_mdtSlot;
static DWORD g_mdtFrame[4];  // ebp = &g_mdtFrame[2], so [ebp-4] = g_mdtFrame[1] (the frame's saved ip)
static __declspec(naked) void MdtBack() {  // eax = 1 the game's handler, 2 the OverflowException stub, 3 the dispatch head
    __asm {
        mov g_mdtKind, eax
        mov g_mdtEsi, esi
        mov g_mdtEdi, edi
        mov eax, [ebp - 4]
        mov g_mdtSlot, eax
        mov esp, g_mdtSp
        pop ebp
        pop edi
        pop esi
        pop ebx
        ret
    }
}
static __declspec(naked) void MdtGame() { __asm { mov eax, 1 } __asm { jmp MdtBack } }
static __declspec(naked) void MdtOvf() { __asm { mov eax, 2 } __asm { jmp MdtBack } }
static __declspec(naked) void MdtNext() { __asm { mov eax, 3 } __asm { jmp MdtBack } }
static __declspec(naked) void __cdecl MdtRun(const void* /*stub*/, DWORD* /*esi*/, DWORD /*edi*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov g_mdtSp, esp
        mov eax, [esp + 20]
        mov esi, [esp + 24]
        mov edi, [esp + 28]
        lea ebp, [g_mdtFrame + 8]
        jmp eax
    }
}
// dividend a, divisor b in 8-byte slots ev[0..1] / ev[2..3]; esi = &ev[4] (the handler's top of stack)
static DWORD g_mdtEv[6];
static int MdtCase(const void* stub, DWORD a, DWORD b) {
    memset(g_mdtEv, 0xCC, sizeof(g_mdtEv)), memset(g_mdtFrame, 0, sizeof(g_mdtFrame));
    g_mdtEv[0] = a, g_mdtEv[2] = b, g_mdtKind = 0;
    MdtRun(stub, g_mdtEv + 4, 0x1000);
    return (int)g_mdtKind;
}

// SimNoTexture: SnStub runs with the game's stack slot [esp+74h] = the first texture; the targets are landing pads. The
// flags of the stub's compare reach the game's `ja`, so the continue pad records "above".
static DWORD g_sntSp, g_sntKind, g_sntAbove, g_sntEsi, g_sntEbp, g_sntEdi;
static __declspec(naked) void SntBack() {
    __asm {
        mov g_sntKind, eax
        mov g_sntEsi, esi
        mov g_sntEbp, ebp
        mov g_sntEdi, edi
        mov esp, g_sntSp
        pop ebp
        pop edi
        pop esi
        pop ebx
        ret
    }
}
static __declspec(naked) void SntSkip() { __asm { mov eax, 1 } __asm { jmp SntBack } }
static __declspec(naked) void SntCont() {
    __asm {
        seta al
        movzx eax, al
        mov g_sntAbove, eax
        mov eax, 2
        jmp SntBack
    }
}
static __declspec(naked) void __cdecl SntRun(void* /*first*/, void* /*esi*/, void* /*ebp*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov g_sntSp, esp
        mov eax, [esp + 20]
        mov esi, [esp + 24]
        mov ebp, [esp + 28]
        sub esp, 0x80
        mov [esp + 0x74], eax
        mov edi, 0x5A5A5A5A
        jmp SnStub
    }
}
static int SntCase(void* first, void* req, void* second) {
    g_sntKind = 0, g_sntAbove = 9;
    SntRun(first, req, second);
    assert(g_sntEsi == (DWORD)(uintptr_t)req && g_sntEbp == (DWORD)(uintptr_t)second && g_sntEdi == 0x5A5A5A5A);
    return (int)g_sntKind;
}

// SimNoTextureAtlas: SaStub runs with [esp+18h] = the first texture, esi = the builder, ebx = the second
static DWORD g_satEdx;
static __declspec(naked) void SatCont() {
    __asm {
        mov g_satEdx, edx
        mov eax, 2
        jmp SntBack
    }
}
static __declspec(naked) void __cdecl SatRun(void* /*first*/, void* /*esi*/, void* /*ebx*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov g_sntSp, esp
        mov eax, [esp + 20]
        mov esi, [esp + 24]
        mov ebx, [esp + 28]
        sub esp, 0x80
        mov [esp + 0x18], eax
        mov ebp, 0x5A5A5A5A
        mov edi, 0x5A5A5A5A
        jmp SaStub
    }
}
static int SatCase(void* first, void* builder, void* second) {
    g_sntKind = 0, g_satEdx = 0;
    SatRun(first, builder, second);
    assert(g_sntEsi == (DWORD)(uintptr_t)builder && g_sntEbp == 0x5A5A5A5A && g_sntEdi == 0x5A5A5A5A);
    return (int)g_sntKind;
}

// GeomNoMaterial: GnStub runs with ebx = &part.mesh and esi = a fake builder; the two targets are landing pads
static DWORD g_gntSp, g_gntKind, g_gntEbx, g_gntEsi, g_gntEdi, g_gntEbp;
static __declspec(naked) void GntBack() {  // eax = 1 the skip tail, 2 the next instruction
    __asm {
        mov g_gntKind, eax
        mov g_gntEbx, ebx
        mov g_gntEsi, esi
        mov g_gntEdi, edi
        mov g_gntEbp, ebp
        mov esp, g_gntSp
        pop ebp
        pop edi
        pop esi
        pop ebx
        ret
    }
}
static __declspec(naked) void GntSkip() { __asm { mov eax, 1 } __asm { jmp GntBack } }
static __declspec(naked) void GntCont() { __asm { mov eax, 2 } __asm { jmp GntBack } }
static __declspec(naked) void __cdecl GntRun(const void* /*stub*/, void* /*ebx*/, void* /*esi*/) {
    __asm {
        push ebx
        push esi
        push edi
        push ebp
        mov g_gntSp, esp
        mov eax, [esp + 20]
        mov ebx, [esp + 24]
        mov esi, [esp + 28]
        mov edi, 0x5A5A5A5A
        mov ebp, 0x6B6B6B6B
        jmp eax
    }
}
static int GntCase(void* slot, void* builder) {
    g_gntKind = 0;
    GntRun((const void*)&GnStub, slot, builder);
    assert(g_gntEbx == (DWORD)(uintptr_t)slot && g_gntEsi == (DWORD)(uintptr_t)builder && g_gntEdi == 0x5A5A5A5A &&
           g_gntEbp == 0x6B6B6B6B);
    return (int)g_gntKind;
}

// ---- SlaveUnlink + DeadSlaveTrip: fakes with the game's SetSlaves / base destructor / get-slave semantics ----
static u8** TslSt(u8* part) { return (u8**)(part + 0x30); }  // each fake master's slave vector storage, inside its part
static LONG g_tslDtors;
static DWORD g_tslLive[8], g_tslDead[8];
static void __fastcall TslSet(u8* part, void*, u8** arr, DWORD n, DWORD flag) {  // 0x83A650: copy in, or end = begin
    if (arr && (LONG)n > 0) {
        part[0x20] = (u8)flag, *(LONG*)(part + 0xC) = (LONG)n, *(u8***)(part + 0x10) = TslSt(part);
        for (DWORD i = 0; i < n; i++) TslSt(part)[i] = arr[i];
        *(u8***)(part + 0x14) = TslSt(part) + n;
    } else *(u8***)(part + 0x14) = *(u8***)(part + 0x10), *(LONG*)(part + 0xC) = 0, part[0x20] = 0;
}
static void __fastcall TslDtor(u8* part, void*) { g_tslDtors++, *(DWORD*)part = (DWORD)(uintptr_t)g_tslDead; }  // 0x839E60: base vt
static u8* __fastcall TslGet(u8* part, void*, int i) {  // 0x839CA0
    u8** b = *(u8***)(part + 0x10);
    return i < *(LONG*)(part + 0xC) && b + i < *(u8***)(part + 0x14) ? b[i] : NULL;
}
static void SlReset() {  // selftest: back to the image's 64 pairs, all free
    if (g_slPairs != g_slPairs0) HeapFree(GetProcessHeap(), 0, g_slPairs);
    g_slPairs = g_slPairs0, g_slCap = SL_CAP0, memset(g_slPairs0, 0, sizeof(g_slPairs0));
    ts3native_slavelink.cap = SL_CAP0, ts3native_slavelink.hw = ts3native_slavelink.grows = 0;
}
static void TestSlaveLink() {
    SlaveLinkCounters& c = ts3native_slavelink;
    const SlSetFn s0 = g_slSet;
    const SlDtorFn d0 = g_slDtor;
    const SlGetFn g0 = g_slGet;
    g_slSet = &TslSet, g_slDtor = &TslDtor, g_slGet = &TslGet;
    SlReset(), c.sets = c.unlinks = c.overflow = c.tripHits = 0, g_tslDtors = 0;
    g_tslLive[6] = 0x00401000, g_tslDead[6] = SL_PURECALL;
    alignas(8) static u8 ag[5][0x60], own[5][0x10];  // agents M, A, B, X, N; part = agent+8, owner = agent+4, id at owner+8
    u8* p[5];
    for (int i = 0; i < 5; i++) {
        memset(ag[i], 0, sizeof(ag[i]));
        p[i] = ag[i] + 8, *(DWORD*)p[i] = (DWORD)(uintptr_t)g_tslLive, *(u8**)(ag[i] + 4) = own[i];
        *(DWORD*)(own[i] + 8) = 0x100 + i, *(DWORD*)(own[i] + 0xC) = 0xA0000000;
    }
    u8 *m = p[0], *a = p[1], *b = p[2], *x = p[3];
    auto relive = [&]() { for (int i = 1; i < 5; i++) *(DWORD*)p[i] = (DWORD)(uintptr_t)g_tslLive; };
    u8* two[2] = {a, b};
    // two slaves (a boat's driver and passenger): the first destroyed leaves the second listed, the last clears the list
    SlSetHook(m, NULL, two, 2, 1);
    assert(c.sets == 1 && *(LONG*)(m + 0xC) == 2 && m[0x20] == 1);
    SlDtorHook(a, NULL);
    assert(g_tslDtors == 1 && c.unlinks == 1 && *(LONG*)(m + 0xC) == 1 && TslSt(m)[0] == b && *(u8***)(m + 0x14) == TslSt(m) + 1 &&
           m[0x20] == 1);
    assert(SlTripGet(m, NULL, 0) == b && c.tripHits == 0);  // a live slave passes the tripwire
    SlDtorHook(b, NULL);
    assert(g_tslDtors == 2 && c.unlinks == 2 && *(LONG*)(m + 0xC) == 0 && *(u8***)(m + 0x14) == TslSt(m) && m[0x20] == 0);
    // an entity on no list: only the destructor
    SlDtorHook(x, NULL);
    assert(g_tslDtors == 3 && c.unlinks == 2);
    // the list EA cleared itself (route end), or replaced by a new route without that slave: unchanged
    relive();
    SlSetHook(m, NULL, two, 2, 1);
    TslSet(m, NULL, NULL, 0, 0);
    SlDtorHook(a, NULL);
    assert(c.unlinks == 2 && *(LONG*)(m + 0xC) == 0);
    relive();
    SlSetHook(m, NULL, two, 2, 1);
    SlSetHook(m, NULL, &x, 1, 1);
    SlDtorHook(a, NULL);
    assert(c.sets == 4 && c.unlinks == 2 && *(LONG*)(m + 0xC) == 1 && TslSt(m)[0] == x);
    // the master destroyed first, or its memory reused (another vtable): the slave's later destruction writes nothing
    relive();
    SlSetHook(m, NULL, two, 2, 1);
    SlDtorHook(m, NULL);
    *(DWORD*)m = (DWORD)(uintptr_t)g_tslLive;
    SlDtorHook(a, NULL);
    assert(c.unlinks == 2 && *(LONG*)(m + 0xC) == 2);
    relive();
    SlSetHook(m, NULL, two, 2, 1);
    *(DWORD*)m = 0x12345678;
    SlDtorHook(b, NULL);
    assert(c.unlinks == 2 && *(LONG*)(m + 0xC) == 2);
    *(DWORD*)m = (DWORD)(uintptr_t)g_tslLive;
    // a full table: pairs whose master no longer lists them are reused (no grow, as before docs/321)
    TslSet(m, NULL, NULL, 0, 0);
    SlReset();
    for (int i = 0; i < SL_CAP0; i++) g_slPairs[i].master = m, g_slPairs[i].slave = x, g_slPairs[i].mPartVt = 0x12345678;
    relive();
    SlSetHook(p[4], NULL, &a, 1, 0);
    assert(c.overflow == 0 && g_slCap == SL_CAP0 && c.grows == 0);
    // docs/321 H4: every pair live: the table doubles and the new list is recorded and guarded (was: overflow, no guard)
    TslSet(p[4], NULL, &a, 1, 0);
    for (int i = 0; i < SL_CAP0; i++) g_slPairs[i].master = p[4], g_slPairs[i].slave = a, g_slPairs[i].mPartVt = *(DWORD*)p[4];
    SlSetHook(m, NULL, &b, 1, 0);
    assert(c.overflow == 0 && g_slCap == 2 * SL_CAP0 && c.grows == 1 && c.cap == 2 * SL_CAP0 && c.hw == SL_CAP0 + 1);
    assert(g_slPairs[0].master == p[4] && g_slPairs[SL_CAP0 - 1].slave == a);  // the old pairs kept their slots
    SlDtorHook(b, NULL);
    assert(c.unlinks == 3 && *(LONG*)(m + 0xC) == 0);  // the pair past the old cap unlinks like any other
    // at the ceiling, every pair live: overflow as before
    relive();
    g_slCapMax = 2 * SL_CAP0;
    for (int i = 0; i < g_slCap; i++) g_slPairs[i].master = p[4], g_slPairs[i].slave = a, g_slPairs[i].mPartVt = *(DWORD*)p[4];
    SlSetHook(m, NULL, &b, 1, 0);
    assert(c.overflow == 1 && g_slCap == 2 * SL_CAP0 && c.grows == 1 && ts3native_caps.r[CAP_SLAVE].full >= 1);
    g_slCapMax = 65536;
    SlReset();
    // tripwire: a destroyed slave 0 (the crash: base vtable, slot +0x18 the purecall thunk) and an unreadable one answer null
    TslSet(m, NULL, two, 2, 1);
    relive();
    *(DWORD*)a = (DWORD)(uintptr_t)g_tslDead;
    assert(SlTripGet(m, NULL, 0) == NULL && c.tripHits == 1);
    assert(SlTripGet(m, NULL, 1) == b && SlTripGet(m, NULL, 2) == NULL && c.tripHits == 1);
    u8* page = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    VirtualFree(page, 0, MEM_RELEASE);
    TslSt(m)[0] = page;
    assert(SlTripGet(m, NULL, 0) == NULL && c.tripHits == 2);
    g_slSet = s0, g_slDtor = d0, g_slGet = g0;
    SlReset(), c.sets = c.unlinks = c.overflow = c.tripHits = 0;
    printf("EaCrashFixes: SlaveUnlink a destroyed slave taken off its master's list (one of two kept, the last through SetSlaves(0)), "
           "unlisted / EA-cleared / replaced lists and destroyed or reused masters unchanged, full table reuses stale pairs, all-live table grows "
           "(docs/321 H4), overflow only at the ceiling; "
           "DeadSlaveTrip live slaves passed, destroyed / unreadable slave answered null: ok\n");
}

// [EaCrashFixes] VbFreeDelay + VbOwnerDelay (docs/67 §44 / §44.1): the delayed-free ring with a fake free and fake dtors,
// VbGuard's owner lookup from a fake 0xA84D00 stack.
static LONG g_vqtFrees, g_vqtDtorFlags = -1;
static void* g_vqtLastFree;
static void __cdecl VqtFree(void* p) { g_vqtFrees++, g_vqtLastFree = p; }
static void* __fastcall VqtOwnerDtor(u8* self, void*, DWORD flags) {  // EA 0xA85DF0: wrapper released only when byte +0 == 0
    g_vqtDtorFlags = (LONG)flags;
    if (!self[0] && *(DWORD*)(self + 0x70)) *(DWORD*)(self + 0x70) = 0;
    return self;
}
static u8* __fastcall VqtAlCopy(u8* self, void*, const u8* src) { memcpy(self, src, 0x80); return self; }  // EA 0xA89030: raw copy
static void* __fastcall VqtWrapDtor(u8* self, void*, DWORD flags) { g_vqtDtorFlags = (LONG)flags, *(DWORD*)self = 0xFF39F8; return self; }
static void TestVbDelay() {
    VbDelayCounters& k = ts3native_vbdelay;
    void (__cdecl* free0)(void*) = g_vqFree;
    const VqDelFn own0 = g_voOrig, wrap0 = g_vqOrig[0];
    g_vqFree = VqtFree, g_voOrig = VqtOwnerDtor, g_vqOrig[0] = VqtWrapDtor, g_vqMs = 10000;
    alignas(4) static u8 a[0x80], b[0x80], w[0x30];
    a[0] = 0, *(DWORD*)(a + 0x70) = 0x1234;  // EA releases and clears +0x70
    b[0] = 1, *(DWORD*)(b + 0x70) = 0x5678;  // EA keeps +0x70: we clear it
    VoDtor(a, NULL, 1);
    assert(g_vqtDtorFlags == 0 && *(DWORD*)(a + 0x70) == 0 && g_vqtFrees == 0 && k.owners == 1 && k.ownerZeroed == 0 && k.queued == 1);
    VoDtor(b, NULL, 1);
    assert(*(DWORD*)(b + 0x70) == 0 && k.owners == 2 && k.ownerZeroed == 1 && k.queued == 2 && g_vqtFrees == 0);
    *(DWORD*)(w + 4) = 1;
    VqDelA(w, NULL, 1);
    assert(g_vqtDtorFlags == 0 && *(DWORD*)(w + 4) == 0x40000000 && k.wrappers == 1 && k.queued == 3);  // pinned, owners are not
    VoDtor(a, NULL, 0);  // non-deleting call: nothing queued
    assert(k.owners == 2 && k.queued == 3);
    const DWORD now = GetTickCount();
    assert(VqDrain(now, kVqCap) == 0 && g_vqtFrees == 0);                       // delay not over
    assert(VqDrain(now + 10000, 1) == 1 && g_vqtLastFree == a && k.queued == 2);  // oldest first, max honoured
    assert(VqDrain(now + 10000, kVqCap) == 2 && g_vqtLastFree == w && k.queued == 0 && k.freed == 3 && g_vqtFrees == 3);
    // ring full: the oldest is freed early, never more than kVqCap held
    for (DWORD i = 0; i < kVqCap + 3; i++) VqPush((u8*)(uintptr_t)(0x10000 + i * 16), false);
    assert(k.queued == (LONG)kVqCap && k.hw == (LONG)kVqCap && k.forced == 3 && g_vqtFrees == 6 && g_vqtLastFree == (void*)(uintptr_t)(0x10000 + 2 * 16));
    // flush at world load: everything past the delay goes
    g_vqMs = 1;
    Sleep(20);
    VqFlush("selftest");
    assert(k.queued == 0 && k.flushes == 1 && g_vqtFrees == 6 + (LONG)kVqCap);
    // aliases (I-604-5): copies hold the owner's wrapper; the owner's delete clears theirs, an alias delete only drops itself
    static u8* alTab[2 * 16];
    alignas(4) static u8 own[0x80], al1[0x80], al2[0x80], other[0x80];
    const AlCopyFn copy0 = g_alCopy;
    g_alPtr = alTab, g_alCopy = VqtAlCopy, g_vqMs = 10000;
    own[0] = 0, *(DWORD*)(own + 0x70) = 0xAB00;
    other[0] = 0, *(DWORD*)(other + 0x70) = 0xCD00;
    AlCopyHook(al1, NULL, own), al1[0] = 1;
    AlCopyHook(al2, NULL, own), al2[0] = 1;
    u8 al3[0x80];
    AlCopyHook(al3, NULL, other), al3[0] = 1;
    assert(k.aliases == 3 && k.aliasHw == 3 && *(DWORD*)(al1 + 0x70) == 0xAB00);
    VoDtor(al2, NULL, 1);  // alias deleted first: it leaves the table, its own +0x70 cleared by the owner path
    assert(k.aliases == 2 && k.aliasCleared == 0 && *(DWORD*)(al2 + 0x70) == 0);
    VoDtor(own, NULL, 1);  // owner releases 0xAB00: al1 cleared, al3 (other wrapper) kept
    assert(k.aliases == 1 && k.aliasCleared == 1 && *(DWORD*)(al1 + 0x70) == 0 && *(DWORD*)(al3 + 0x70) == 0xCD00);
    VoDtor(al3, NULL, 0);
    assert(k.aliases == 0 && k.aliasCleared == 1);
    for (int i = 0; i < 9; i++) AlCopyHook(al1, NULL, other);  // a 16-pair test table: all 9 tracked
    assert(k.aliases == 9 && k.aliasFull == 0);
    g_alN = 0, g_alPtr = NULL, g_alCopy = copy0;
    VqDrain(GetTickCount() + 20000, kVqCap);
    // VbGuard: the owner from a 0xA84D00 frame, nothing from another caller
    DWORD item[2] = {0x1111, 0x22334450}, sp[9] = {kVbDrawRet, 0, 0, 0, 0, 0, 0, 0x7A0AD9, (DWORD)(uintptr_t)item};
    assert(VbOwnerOf(sp) == 0x22334450);
    sp[0] = 0x0068F5EB;
    assert(VbOwnerOf(sp) == 0);
    g_vqFree = free0, g_voOrig = own0, g_vqOrig[0] = wrap0, g_vqMs = 0, g_vqHead = g_vqN = 0;
    memset(&k, 0, sizeof(k));
    g_vqtFrees = 0, g_vqtDtorFlags = -1;
    printf("EaCrashFixes VbFreeDelay + VbOwnerDelay: owner dtor run without its free, +0x70 cleared (ours when EA keeps it), "
           "owners queued unpinned, wrappers pinned, freed after the delay oldest first, ring full frees early (cap %lu), "
           "flush frees all due; VbGuard owner from the 0xA84D00 frame: ok\n", kVqCap);
}

// [EaCrashFixes] PresetTableLock (docs/12740): a table of our own with the game's layout and rules, and stand-ins for its functions
struct PztNode { DWORD key[4]; DWORD tmpl[34]; PztNode* next; };  // template +0x10, next +0x98
struct PztTable { DWORD vt; DWORD* buckets; DWORD n, count; };
static_assert(offsetof(PztNode, tmpl) == 0x10 && offsetof(PztNode, next) == 0x98, "the game's node");
static PztNode g_pztNodes[4096];
static DWORD g_pztBuckets[8];  // 7 buckets + the end mark
static PztTable g_pztT = {0, g_pztBuckets, 7, 0};
static volatile LONG g_pztIn, g_pztMost, g_pztBad;
static void PztEnter() {
    const LONG n = InterlockedIncrement(&g_pztIn);
    if (n > g_pztMost) g_pztMost = n;
}
static PztNode* PztSeek(const DWORD* key) {
    for (PztNode* p = (PztNode*)(uintptr_t)g_pztBuckets[(key[0] ^ key[3]) % 7]; p; p = p->next)
        if (!memcmp(p->key, key, 16)) return p;
    return NULL;
}
static void __fastcall PztFind(const DWORD* table, void*, DWORD* pair, const DWORD* key) {
    assert(table == (const DWORD*)&g_pztT);
    PztEnter();
    PztNode* const p = PztSeek(key);
    pair[0] = p ? (DWORD)(uintptr_t)p : g_pztBuckets[7];
    InterlockedDecrement(&g_pztIn);
}
static void __fastcall PztCopy(void* to, void*, const void* from) {
    PztEnter();
    memcpy(to, from, sizeof(g_pztNodes[0].tmpl));
    InterlockedDecrement(&g_pztIn);
}
static void __cdecl PztInsert(const DWORD* key, const void* tmpl) {
    PztEnter();
    if (!PztSeek(key)) {  // linked first, filled afterwards, as the game does
        PztNode* const p = &g_pztNodes[g_pztT.count++];
        memcpy(p->key, key, 16), memset(p->tmpl, 0, sizeof(p->tmpl));
        DWORD& b = g_pztBuckets[(key[0] ^ key[3]) % 7];
        p->next = (PztNode*)(uintptr_t)b, b = (DWORD)(uintptr_t)p;
        YieldProcessor();
        memcpy(p->tmpl, tmpl, sizeof(p->tmpl));
    }
    InterlockedDecrement(&g_pztIn);
}
static void __cdecl PztClear() { memset(g_pztBuckets, 0, 28), g_pztT.count = 0; }
// The frame of 0x5BB000 at 0x5BB01F: ebp = the template, esi = the key, two arguments pushed; answers as its two ways out do.
static DWORD g_pztEsp;
static __declspec(naked) void PztEnd() {  // al = the answer
    __asm {
        cmp esp, g_pztEsp                  // the two arguments were taken off
        jne bad
        cmp ebx, 0x11223344
        jne bad
        cmp edi, 0x55667788
        jne bad
        cmp esi, [esp + 20]
        jne bad
        cmp ebp, [esp + 24]
        je fine
    bad:
        int 3
    fine:
        pop edi
        pop ebx
        pop esi
        pop ebp
        ret
    }
}
static __declspec(naked) void PztFound() {
    __asm {
        mov al, 1
        jmp PztEnd
    }
}
static __declspec(naked) void PztMissed() {
    __asm {
        xor al, al
        jmp PztEnd
    }
}
static __declspec(naked) bool __cdecl PztLookup(const DWORD*, void*) {
    __asm {
        push ebp
        push esi
        push ebx
        push edi
        mov esi, [esp + 20]
        mov ebp, [esp + 24]
        mov ebx, 0x11223344
        mov edi, 0x55667788
        mov g_pztEsp, esp
        push esi
        push eax
        jmp PzGetStub
    }
}
static DWORD g_pztSim;
static DWORD WINAPI PztWaiter(void* key) {  // the "sim thread" of this test
    DWORD got[34];
    g_pztSim = GetCurrentThreadId();
    PzFindCopy((const DWORD*)key, got);
    return 0;
}
static DWORD WINAPI PztThread(void* arg) {
    const DWORD salt = (DWORD)(uintptr_t)arg;
    for (DWORD i = 1; i <= 2000; i++) {
        DWORD key[4] = {i, 0, 0, 0}, t[34], got[34];
        for (DWORD& x : t) x = i * 7 + 1;
        if (i % 2 == salt) PzInsertHook(key, t);  // each thread adds half of the keys and looks for the other's
        for (int r = 0; r < 4; r++) {
            key[0] = i + (DWORD)r % 2;
            if (PzFindCopy(key, got))
                for (DWORD x : got) if (x != key[0] * 7 + 1) InterlockedIncrement(&g_pztBad);
        }
    }
    return 0;
}
static void TestPresetTableLock() {
    PresetTableCounters& k = ts3native_presettable;
    const DWORD main0 = g_mainTid;
    const DWORD* const sim0 = g_rtSimTidSlot;
    g_mainTid = GetCurrentThreadId(), g_rtSimTidSlot = &g_pztSim, g_pztSim = 1;
    g_pzHitAt = (DWORD)(uintptr_t)&PztFound, g_pzMissAt = (DWORD)(uintptr_t)&PztMissed;
    g_pzInsert = &PztInsert, g_pzClear = &PztClear, g_pzFind = &PztFind, g_pzCopy = &PztCopy, g_pzTable = (const DWORD*)&g_pztT;
    g_pztBuckets[7] = 0xFFFFFFFF;
    InitializeCriticalSectionAndSpinCount(&g_pzLock, 1000);
    memset(&k, 0, sizeof(k));
    // the lookup's head, the game's operands: where the install takes table, find and copy from
    assert(sizeof(kPzGetHead) == 0x5B && *(const DWORD*)(kPzGetHead + kPzSite + 1) == 0x11559C0 && kPzGetHead[kPzMiss] == 0xE8 &&
           0x5BB000 + kPzFindEnd + *(const LONG*)(kPzGetHead + kPzFindEnd - 4) == 0x5B7350 &&
           0x5BB000 + kPzCopyEnd + *(const LONG*)(kPzGetHead + kPzCopyEnd - 4) == 0x5BAE60);
    DWORD a[4] = {5, 6, 7, 8}, b[4] = {5, 6, 7, 9}, t[34], u[34], got[34] = {};
    for (int i = 0; i < 34; i++) t[i] = 100 + i, u[i] = 900 + i;
    assert(!PztLookup(a, got) && !got[0] && k.finds[0] == 1 && !k.hits);
    PzInsertHook(a, t);
    assert(PztLookup(a, got) && !memcmp(got, t, sizeof(t)) && !PztLookup(b, got) && k.hits == 1 && k.finds[0] == 3 && k.inserts[0] == 1);
    PzInsertHook(a, u);  // what a second thread that missed too does: the first template stays
    assert(PztLookup(a, got) && !memcmp(got, t, sizeof(t)) && k.twice == 1 && g_pztT.count == 1 && g_pzSaid[PZ_TWICE] == 1 && g_pzSaid[PZ_INSERT] == 1);
    PzClearHook();
    assert(!PztLookup(a, got) && k.clears == 1 && !g_pztT.count && !g_pztBad);
    // a thread that has to wait: counted for its own side, with a line
    LONG tries = 0;
    while (!k.waitFind[1] && tries < 20) {  // again when a busy machine did not run the waiter before the lock was left
        tries++;
        EnterCriticalSection(&g_pzLock);
        g_pzIn = g_mainTid, g_pzInWhat = PZ_ADD;
        g_pztSim = 0;
        HANDLE w = CreateThread(NULL, 0, &PztWaiter, a, 0, NULL);
        while (!*(volatile DWORD*)&g_pztSim) Sleep(1);
        Sleep(50);
        LeaveCriticalSection(&g_pzLock);
        WaitForSingleObject(w, INFINITE), CloseHandle(w);
    }
    assert(k.finds[1] == tries && k.waitFind[1] == 1 && !k.waitFind[0] && k.clash == 1 && g_pzSaid[PZ_WAIT] == 1);
    // two threads: one inside at a time, every template found is whole
    g_pztMost = 0;
    HANDLE h[2];
    g_pztSim = 1;  // the last waiter has ended: Windows may give its number to one of the two threads below
    for (DWORD i = 0; i < 2; i++) h[i] = CreateThread(NULL, 0, &PztThread, (void*)(uintptr_t)i, 0, NULL);
    WaitForMultipleObjects(2, h, TRUE, INFINITE);
    for (HANDLE x : h) CloseHandle(x);
    assert(g_pztMost == 1 && !g_pztBad && k.inserts[2] == 2000 && k.finds[2] == 16000 && g_pztT.count == 2000 && g_pzSaid[PZ_INSERT] >= kPzLines);
    DeleteCriticalSection(&g_pzLock);
    memset(&k, 0, sizeof(k)), memset((void*)g_pzSaid, 0, sizeof(g_pzSaid));
    g_pzIn = 0;
    g_mainTid = main0, g_rtSimTidSlot = sim0;
    printf("EaCrashFixes PresetTableLock: found / not found through the stub with registers and stack kept, a second insert keeps the first template, clear, "
           "a wait counted for its thread, two threads one at a time with whole templates: ok\n");
}

// [CondemnedCount] (docs/12740 §2)
static DWORD g_cdtTake;
static DWORD __fastcall CdtPush(u8*, void*, const DWORD*) { return g_cdtTake; }
static void __fastcall CdtDrain(u8* self, void*, DWORD) { *(DWORD*)(self + 0x22C) = *(DWORD*)(self + 0x228); }
// The stack as the game has it at a push: a caller (up), the code that gives up the reference (rel), the shared Release 0x731D40, the slot. The two
// registers the Release saves hold a code address here: it must not be taken for a caller.
static __declspec(naked) DWORD __cdecl CdtGamePush(u8*, const DWORD*, DWORD, DWORD, DWORD) {  // (self, res, rel, up, saved)
    __asm {
        mov ecx, [esp + 4]
        mov eax, [esp + 8]
        mov edx, [esp + 12]
        push dword ptr [esp + 16]  // up
        push edx                   // rel: the return address of the Release
        mov edx, [esp + 28]
        push edx                   // its saved esi
        push edx                   // its saved edi
        push kCdRelRet             // the slot's return address
        push esi                   // the slot's saved esi
        push eax                   // res, taken off by the push
        call CdPushHook
        add esp, 24
        ret
    }
}
static void TestCondemnedCount() {
    CondemnedCounters& k = ts3native_condemned;
    const DWORD main0 = g_mainTid;
    const DWORD* const sim0 = g_rtSimTidSlot;
    static DWORD s_sim = 1, s_res[2] = {0x1234, 1};
    static u8 s_sys[0x240];
    g_mainTid = GetCurrentThreadId(), g_rtSimTidSlot = &s_sim;
    g_cdPush = &CdtPush, g_cdDrain = &CdtDrain;
    memset(&k, 0, sizeof(k));
    g_cdtTake = 0xABCDEF00;  // al = 0: the main thread's answer, the rest of eax passes through
    assert(CdPushHook(s_sys, NULL, s_res) == 0xABCDEF00 && k.mainAsks == 1 && !k.pushOther && !g_cdFrom[0].n);
    g_cdtTake = 1;
    for (int i = 0; i < 3; i++) CdPushHook(s_sys, NULL, s_res);
    s_sim = GetCurrentThreadId();
    CdPushHook(s_sys, NULL, s_res);
    LONG kept = k.fromFull;
    for (const CdFrom& f : g_cdFrom) kept += f.n;
    assert(k.pushOther == 3 && k.pushSim == 1 && kept == 4);
    // the shared Release is stepped over: the code that called it is named, and the next one above
    memset(g_cdFrom, 0, sizeof(g_cdFrom));
    const DWORD rel = TS3A(0x00401000) + 0x10, up = rel + 0x10, saved = rel + 0x20;
    for (int i = 0; i < 2; i++) assert(CdtGamePush(s_sys, s_res, rel, up, saved) == 1);
    assert(g_cdFrom[0].n == 2 && g_cdFrom[0].rel == rel && g_cdFrom[0].up == up && !g_cdFrom[1].n && k.pushSim == 3);
    DWORD* const v = (DWORD*)(s_sys + 0x228);
    v[0] = 0x1000, v[1] = 0x1014;
    CdDrainHook(s_sys, NULL, 0);
    assert(v[1] == v[0] && k.drains == 1 && k.maxDrain == 5);
    v[1] = 0x1008, CdDrainHook(s_sys, NULL, 0);
    v[1] = 0x1020, CdDrainHook(s_sys, NULL, 1);
    assert(k.drains == 2 && k.maxDrain == 5 && k.flushes == 1 && k.maxFlush == 8 && !k.drainOff);
    memset(&k, 0, sizeof(k)), memset(g_cdFrom, 0, sizeof(g_cdFrom)), g_cdSaid = 0;
    g_mainTid = main0, g_rtSimTidSlot = sim0;
    printf("CondemnedCount: answer passed on, pushes by thread and caller, the shared Release stepped over, largest vector of drains and flushes: ok\n");
}

static void TestEaCrashFixes() {
    static_assert(offsetof(Ts3nCounters, caOn) == 0x5480 && offsetof(Ts3nCounters, caSkip) == 0x5484 &&
                      offsetof(Ts3nCounters, caOther) == 0x5490 && offsetof(Ts3nCounters, caOverflow) == 0x549C &&
                      offsetof(Ts3nCounters, tpOn) == 0x54A0 && offsetof(Ts3nCounters, tpNoSlot) == 0x54AC &&
                      sizeof(Ts3nCounters) == 6902 * 4,
                  "counters v141 layout after v140 (docs/registry.md)");
    Ts3nCounters& k = ts3native_counters;
    assert(k.version == 912);

    // ---- ConformActor ----
    const DWORD rd0 = g_ecaRdLo, rd1 = g_ecaRdHi, tx0 = g_ecaTxLo, tx1 = g_ecaTxHi;
    g_ecaRdLo = (DWORD)(uintptr_t)g_eaVts, g_ecaRdHi = g_ecaRdLo + sizeof(g_eaVts);
    g_ecaTxLo = 0x10000, g_ecaTxHi = 0xFFFF0000;
    g_eaVts[0][4] = g_eaVts[1][4] = (DWORD)(uintptr_t)&EaFakeAsk;
    g_eaVts[2][4] = 0x10;
    const CaCtorFn ctor0 = g_ecaCtor;
    const CaDtorFn dtor0 = g_ecaDtor;
    g_ecaCtor = &EaFakeCtor, g_ecaDtor = &EaFakeDtor;
    if (!g_ecaSet) g_ecaSet = (DWORD*)VirtualAlloc(NULL, CA_CAP * 4, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    assert(g_ecaSet && !g_ecaLive);
    memset(k.caSkip, 0, sizeof(k.caSkip)), k.caOther = 0;

    alignas(8) static u8 comp[0x40], other[0x10], badSlot[0x10], ctl[0x48];
    static u8 owner[0x40];
    assert(CaCtorHook(comp, NULL, owner) == comp && CaHas((DWORD)(uintptr_t)comp) && k.caLive == 1);
    *(u8**)(ctl + 0x1C) = comp + 8, *(DWORD*)(ctl + 0x20) = 77;

    // live: the game's call, unchanged
    g_eaAsks = 0;
    assert(CaGuard(ctl) && g_eaAsks == 1 && g_eaAskActor == comp + 8);
    ctl[0x24] = 1;
    assert(!CaGuard(ctl) && g_eaAsks == 2);  // the actor's own "done" answer passes through
    ctl[0x24] = 0;
    // destroyed: answered "done", no call through it
    CaDtorHook(comp);
    assert(!CaHas((DWORD)(uintptr_t)comp) && k.caLive == 0);
    assert(!CaGuard(ctl) && g_eaAsks == 2 && k.caSkip[1] == 1);
    // the same address constructed again: live again
    CaCtorHook(comp, NULL, owner);
    assert(CaGuard(ctl) && g_eaAsks == 3);
    CaDtorHook(comp);
    // null actor, released page, clobbered vtable words (0x002B002B in #98, 0 in crash I)
    *(u8**)(ctl + 0x1C) = NULL;
    assert(!CaGuard(ctl) && k.caSkip[0] == 1);
    u8* page = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    VirtualFree(page, 0, MEM_RELEASE);
    *(u8**)(ctl + 0x1C) = page + 8;
    assert(!CaGuard(ctl) && k.caSkip[2] == 1);
    *(DWORD*)(comp + 8) = 0x002B002B, *(u8**)(ctl + 0x1C) = comp + 8;
    assert(!CaGuard(ctl) && k.caSkip[2] == 2);
    *(DWORD*)(comp + 8) = 0;
    assert(!CaGuard(ctl) && k.caSkip[2] == 3);
    // another actor type (vtable in .rdata, slot in .text): the game's call; slot outside .text: skipped
    *(DWORD*)other = (DWORD)(uintptr_t)g_eaVts[1], *(u8**)(ctl + 0x1C) = other;
    assert(CaGuard(ctl) && g_eaAsks == 4 && g_eaAskActor == other && k.caOther == 1);
    *(DWORD*)badSlot = (DWORD)(uintptr_t)g_eaVts[2], *(u8**)(ctl + 0x1C) = badSlot;
    assert(!CaGuard(ctl) && k.caSkip[2] == 4 && g_eaAsks == 4);

    // the patched ask sequence, run: mov eax,[esp+4]; <11 site bytes>; ret 4
    u8* code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    static const u8 pre[4] = {0x8B, 0x44, 0x24, 0x04}, post[3] = {0xC2, 0x04, 0x00};
    memcpy(code, pre, 4), memcpy(code + 4, kCaAsk, 11), memcpy(code + 15, post, 3);
    typedef bool(__stdcall * AskSeq)(u8* ctl);
    const AskSeq run = (AskSeq)(void*)code;
    CaCtorHook(comp, NULL, owner);
    *(u8**)(ctl + 0x1C) = comp + 8;
    assert(run(ctl) && g_eaAsks == 5);  // the game's bytes
    assert(CaPatchAsk(code + 4) && code[4] == 0x50 && code[5] == 0xE8 && code[10] == 0x0F);
    assert(run(ctl) && g_eaAsks == 6);  // patched, live
    CaDtorHook(comp);
    assert(!run(ctl) && g_eaAsks == 6 && k.caSkip[1] == 2);  // patched, destroyed
    assert(!CaPatchAsk(code + 4));                            // ours now: not patched twice
    VirtualFree(code, 0, MEM_RELEASE);

    // set churn: tombstones force rebuilds; membership stays exact
    for (DWORD i = 0; i < 200000; i++) CaAdd(0x10000000 + i * 8), CaDel(0x10000000 + i * 8);
    for (DWORD i = 0; i < 1000; i++) CaAdd(0x20000000 + i * 0x40);
    for (DWORD i = 0; i < 1000; i += 2) CaDel(0x20000000 + i * 0x40);
    for (DWORD i = 0; i < 1000; i++) assert(CaHas(0x20000000 + i * 0x40) == ((i & 1) == 1));
    assert(!CaHas(0x10000008) && k.caLive == 500 && k.caMaxLive >= 500 && !g_ecaFull && g_ecaUsed < CA_CAP / 4 * 3);
    memset(g_ecaSet, 0, CA_CAP * 4), g_ecaUsed = g_ecaLive = 0, k.caLive = k.caMaxLive = 0;
    memset(k.caSkip, 0, sizeof(k.caSkip)), k.caOther = 0;
    g_ecaCtor = ctor0, g_ecaDtor = dtor0, g_ecaRdLo = rd0, g_ecaRdHi = rd1, g_ecaTxLo = tx0, g_ecaTxHi = tx1;

    // ---- ThumbPose ----
    const TpReleaseFn rel0 = g_tpRelease;
    g_tpRelease = &EaFakeRelease;
    k.tpHeld = k.tpLastRef = k.tpNoSlot = 0;
    alignas(8) static u8 obj[0x20];
    u8* frame[0x40] = {};  // stands in for the render's stack: the RefPtr local sits at frame+0x28
    u8** local = (u8**)((u8*)frame + 0x28);
    const DWORD f = (DWORD)(uintptr_t)frame;
    // last reference: kept across "the evaluation", released after it
    *(LONG*)(obj + 4) = 1, *local = obj, g_eaReleases = g_eaFreed = 0;
    TpDefer(local);
    assert(g_eaReleases == 0 && *(LONG*)(obj + 4) == 1 && k.tpHeld == 1);
    TpAfter(f + 0x10);  // another frame: nothing
    assert(g_eaReleases == 0);
    TpAfter(f);
    assert(g_eaReleases == 1 && g_eaFreed == 1 && k.tpLastRef == 1);
    TpAfter(f);  // branch (b) / (c) next time: nothing kept, nothing released
    assert(g_eaReleases == 1);
    // shared owner: released after, not counted as last
    *(LONG*)(obj + 4) = 2;
    TpDefer(local), TpAfter(f);
    assert(g_eaReleases == 2 && *(LONG*)(obj + 4) == 1 && k.tpLastRef == 1 && k.tpHeld == 2);
    // empty RefPtr: nothing to keep
    *local = NULL;
    TpDefer(local);
    assert(k.tpHeld == 2 && g_eaReleases == 2);
    // every slot taken by other threads: released at once (the game's order)
    TpSlot saved[8];
    memcpy(saved, g_tp, sizeof(g_tp));
    for (int i = 0; i < 8; i++) g_tp[i].tid = 0x7FFF0000 + i, g_tp[i].frame = 0, g_tp[i].obj = obj;
    *(LONG*)(obj + 4) = 2, *local = obj;
    TpDefer(local);
    assert(k.tpNoSlot == 1 && g_eaReleases == 3 && *(LONG*)(obj + 4) == 1);
    memcpy(g_tp, saved, sizeof(g_tp));
    // the naked stub on a real stack: releases the frame's reference, keeps every register, runs the moved instruction
    *(LONG*)(obj + 4) = 1, g_eaStubObj = obj;
    EaRunTpStub();
    assert(g_eaReleases == 4 && g_eaFreed == 2 && k.tpLastRef == 2);
    assert(g_eaStubOut[0] == 0x5A5A5A5A && g_eaStubOut[1] == 0x11111111 && g_eaStubOut[2] == 0x22222222 &&
           g_eaStubOut[3] == 0x33333333 && g_eaStubOut[4] == 0x44444444);
    for (const TpSlot& s : g_tp) assert(!s.obj);
    // patch on dummies laid out like the two sites
    alignas(4) static u8 defer[8], after[8];
    defer[0] = 0xE8, *(LONG*)(defer + 1) = (LONG)(TP_RELEASE - ((uintptr_t)defer + 5));
    memcpy(after, kTpAfter, 7);
    u8 dOrig[8], aOrig[8];
    memcpy(dOrig, defer, 8), memcpy(aOrig, after, 8);
    after[3] = 0xA8;  // foreign bytes: nothing written anywhere
    assert(!TpPatch(defer, after) && !memcmp(defer, dOrig, 8));
    after[3] = 0xAC;
    assert(TpPatch(defer, after));
    assert(defer[0] == 0xE8 && (uintptr_t)defer + 5 + *(LONG*)(defer + 1) == (uintptr_t)&TpDefer);
    assert(after[0] == 0xE8 && (uintptr_t)after + 5 + *(LONG*)(after + 1) == (uintptr_t)&TpAfterStub && after[5] == 0x66 && after[6] == 0x90);
    assert(!TpPatch(defer, after));  // ours now
    g_tpRelease = rel0;
    k.tpHeld = k.tpLastRef = k.tpNoSlot = 0;

    // ---- ThumbPoseBones ----
    alignas(4) static u8 tbRig[0x40], tbHolder[0x14], tbOther[0x14];
    static u8 tbPose[16];
    const DWORD tbBack0 = g_tbBackC;
    g_tbBackC = (DWORD)(uintptr_t)&TbtBackC;
    *(DWORD*)(tbRig + 0x2C) = 0x1000, *(DWORD*)(tbRig + 0x30) = 0x1000 + 225 * 112;
    *(DWORD*)tbHolder = TB_HOLDER_VT, *(DWORD*)(tbHolder + 8) = 42, *(u8**)(tbHolder + 0xC) = tbPose;
    memcpy(tbOther, tbHolder, sizeof(tbOther)), *(DWORD*)tbOther = 0x00FC3310;
    assert(TbPose(tbHolder, tbRig, 0) == NULL && g_tbDropped == 1 && g_tbSeen == 1);  // the dump's case: 42 bones, rig 225
    *(DWORD*)(tbHolder + 8) = 225;
    assert(TbPose(tbHolder, tbRig, 0) == tbPose);
    *(DWORD*)(tbHolder + 8) = 300;
    assert(TbPose(tbHolder, tbRig, 0) == tbPose);  // more bones than the rig: every index in range
    assert(TbPose(tbOther, tbRig, 0) == tbPose && g_tbSeen == 3 && g_tbDropped == 1);  // another holder type: the game's value
    assert(TbPose(tbHolder, NULL, 0) == tbPose);
    assert(TbPose((const u8*)(uintptr_t)0x10, tbRig, 0) == NULL);  // unreadable holder
    for (int m = 0; m < 2; m++) {  // the stubs on a real stack: a short holder, then a matching one
        *(DWORD*)(tbHolder + 8) = m ? 225 : 42;
        const DWORD want = m ? (DWORD)(uintptr_t)tbPose : 0, h = (DWORD)(uintptr_t)tbHolder;
        g_tbtHolder = tbHolder, g_tbtRig = tbRig;
        EaRunTbStub(1);  // b: ecx = the pose, esi = [esp+0A8h], eax = the holder
        assert(g_tbtOut[0] == want && g_tbtOut[1] == want && g_tbtOut[2] == 0x5A5A5A5A && g_tbtOut[3] == h &&
               g_tbtOut[4] == 0x11111111 && g_tbtOut[5] == 0x33333333);
        EaRunTbStub(0);  // a: eax = the holder from [esp+28h], esi unchanged
        assert(g_tbtOut[0] == want && g_tbtOut[1] == want && g_tbtOut[2] == 0x22222222 && g_tbtOut[3] == h &&
               g_tbtOut[4] == 0x11111111 && g_tbtOut[5] == 0x33333333);
        EaRunTbStubC();  // c: eax = the pose, the rest unchanged
        assert(g_tbtOut[0] == want && g_tbtOut[1] == 0x44444444 && g_tbtOut[2] == 0x22222222 && g_tbtOut[4] == 0x11111111 &&
               g_tbtOut[5] == 0x33333333);
    }
    assert(g_tbDropped == 4);
    alignas(4) static u8 tsb[24], tsa[24], tsc[8];  // patch on dummies laid out like the three sites
    memcpy(tsb, kTbB, sizeof(kTbB)), memcpy(tsa, kTbA, sizeof(kTbA)), memcpy(tsc, kTbC, sizeof(kTbC));
    tsc[2] = 0x10;  // foreign bytes at one site: nothing written anywhere
    assert(!TbPatch(tsb, tsa, tsc) && tsb[0] == 0x8B && tsa[0] == 0x8B && tsc[0] == 0x8B);
    tsc[2] = 0x0C;
    assert(TbPatch(tsb, tsa, tsc));
    assert(tsb[0] == 0xE8 && (uintptr_t)tsb + 5 + *(LONG*)(tsb + 1) == (uintptr_t)&TbStubB && tsb[5] == 0x90 && tsb[16] == 0x90);
    assert(tsa[0] == 0xE8 && (uintptr_t)tsa + 5 + *(LONG*)(tsa + 1) == (uintptr_t)&TbStubA && tsa[5] == 0x90 && tsa[13] == 0x90);
    assert(tsc[0] == 0xE9 && (uintptr_t)tsc + 5 + *(LONG*)(tsc + 1) == (uintptr_t)&TbStubC);
    assert(!TbPatch(tsb, tsa, tsc));  // ours now
    g_tbBackC = tbBack0, g_tbSeen = g_tbDropped = 0;

    // ---- GeomBoneIndex ----
    static DWORD bones[3] = {0x816E191A, 0x11111111, 0x22222222};
    alignas(4) static u8 geom[0x60];
    *(DWORD**)(geom + 0x58) = bones, *(DWORD**)(geom + 0x5C) = bones + 3;
    // the logged key: type:group:instance from the resource base (instance at +8, type +0x10, group +0x14)
    *(DWORD*)(geom + 8) = 0x8DAFEEA9, *(DWORD*)(geom + 0xC) = 0xC014AA21, *(DWORD*)(geom + 0x10) = 0x015A1849, *(DWORD*)(geom + 0x14) = 0x009B6C36;
    char gkey[40];
    GeomKey(gkey, geom);
    assert(!strcmp(gkey, "015A1849:009B6C36:C014AA218DAFEEA9"));
    g_gbBad = 0;
    assert(GbGetBone(geom, NULL, 0) == 0x816E191A && GbGetBone(geom, NULL, 2) == 0x22222222 && g_gbBad == 0);
    assert(GbGetBone(geom, NULL, 3) == 0 && GbGetBone(geom, NULL, 0x6D) == 0 && g_gbBad == 2);  // 0x6D: crash X's index
    *(DWORD**)(geom + 0x5C) = bones;  // empty list
    assert(GbGetBone(geom, NULL, 0) == 0 && g_gbBad == 3);
    *(DWORD**)(geom + 0x5C) = bones + 3;
    // the game's two getters, run on the fake, and the patch on a stand-in vtable slot
    u8* gcode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(gcode, kGbGet, sizeof(kGbGet)), memcpy(gcode + 16, kGbCount, sizeof(kGbCount));
    typedef DWORD(__fastcall * GbGetFn)(u8* geom, void*, DWORD i);
    typedef int(__fastcall * GbCountFn)(u8* geom);
    assert(((GbGetFn)(void*)gcode)(geom, NULL, 1) == 0x11111111 && ((GbCountFn)(void*)(gcode + 16))(geom) == 3);
    static DWORD gslot;
    gslot = (DWORD)(uintptr_t)gcode;
    gcode[16 + 2] = 0x60;  // a count getter of another layout: nothing written
    assert(!GbPatch(&gslot, gcode + 16) && gslot == (DWORD)(uintptr_t)gcode);
    gcode[16 + 2] = 0x5C;
    assert(GbPatch(&gslot, gcode + 16) && gslot == (DWORD)(uintptr_t)&GbGetBone);
    assert(!GbPatch(&gslot, gcode + 16));  // ours now
    const GbGetFn patched = (GbGetFn)(uintptr_t)gslot;
    assert(patched(geom, NULL, 1) == 0x11111111 && patched(geom, NULL, 4) == 0 && g_gbBad == 4);
    VirtualFree(gcode, 0, MEM_RELEASE);
    g_gbBad = 0;

    // ---- LotLevelPastEnd ----
    // a fake lot: lowest level -1, a deque of 5 Groups that starts at entry 62 of its first block (so it spans two blocks)
    {
        static DWORD llBlk[2][64], *llNode[2] = {llBlk[0], llBlk[1]}, llId = 0x10, llGets;
        alignas(4) static u8 llLot[0x400], llObj[0x60], llComp[0x40];
        for (DWORD i = 0; i < 128; i++) llBlk[i / 64][i % 64] = 0xBAD00000 + i;  // entry 67 = the word past the table
        for (DWORD i = 0; i < 5; i++) llBlk[(62 + i) / 64][(62 + i) % 64] = 0x6000 + i;
        DWORD* q = (DWORD*)(llLot + 0x378);
        q[0] = (DWORD)(uintptr_t)&llBlk[0][62], q[1] = (DWORD)(uintptr_t)llBlk[0], q[2] = (DWORD)(uintptr_t)(llBlk[0] + 64), q[3] = (DWORD)(uintptr_t)&llNode[0];
        q[4] = (DWORD)(uintptr_t)&llBlk[1][3], q[5] = (DWORD)(uintptr_t)llBlk[1], q[6] = (DWORD)(uintptr_t)(llBlk[1] + 64), q[7] = (DWORD)(uintptr_t)&llNode[1];
        *(LONG*)(llLot + 0x17C) = -1;
        *(DWORD*)(llObj + 0x2C) = 0x10 | 0x4 | 0x1, *(u8**)(llObj + 0x34 + 2 * 4) = llComp;  // two components below the level's
        assert(LlLevels(llLot) == 5);
        struct LlT { static DWORD __fastcall Get(u8*, void*, u8*) { llGets++; return 0x77; } };  // the game's getter stand-in
        const LlFn get0 = g_llGet;
        const DWORD id0 = g_llIdLevel;
        g_llGet = &LlT::Get, g_llIdLevel = (DWORD)(uintptr_t)&llId, g_llHits = 0;
        const LONG in[] = {-5, -1, 0, 3, 0x7FFFFFFF};  // below the lowest (clamped), each end, "no level" = 0: the game's getter
        for (LONG lv : in) { *(LONG*)(llComp + 0x18) = lv; assert(LlGroup(llLot, NULL, llObj) == 0x77); }
        assert(llGets == 5 && g_llHits == 0);
        *(LONG*)(llComp + 0x18) = 4;  // index 5 of 5 (a Bridgeport crash's ask): the top Group, not entry 67
        assert(LlGroup(llLot, NULL, llObj) == 0x6004 && g_llHits == 1 && llGets == 5);
        *(LONG*)(llComp + 0x18) = 3, *(DWORD*)(llComp + 0x2C) = 0x20;  // the +1 flag
        assert(LlGroup(llLot, NULL, llObj) == 0x6004 && g_llHits == 2);
        *(DWORD*)(llComp + 0x2C) = 0, *(LONG*)(llComp + 0x18) = 0x7FFFFFFE;  // far past; lv - lowest overflows: still a hit
        assert(LlGroup(llLot, NULL, llObj) == 0x6004 && g_llHits == 3);
        q[4] = q[0], q[5] = q[1], q[6] = q[2], q[7] = q[3];  // an empty table: the root Group (0)
        *(LONG*)(llComp + 0x18) = 0;
        assert(LlLevels(llLot) == 0 && LlGroup(llLot, NULL, llObj) == 0 && g_llHits == 4 && llGets == 5);
        // no object, no level component, a null component: the game's getter (it answers 0 there)
        *(DWORD*)(llObj + 0x2C) = 0x5;
        assert(LlGroup(llLot, NULL, NULL) == 0x77 && LlGroup(llLot, NULL, llObj) == 0x77);
        *(DWORD*)(llObj + 0x2C) = 0x15, *(u8**)(llObj + 0x34 + 2 * 4) = NULL;
        assert(LlGroup(llLot, NULL, llObj) == 0x77 && llGets == 8 && g_llHits == 4);
        // the patch: only over the game's getter bytes, once
        u8* lcode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
        memcpy(lcode, kLlHead, sizeof(kLlHead)), memcpy(lcode + 0x4D, kLlLow, sizeof(kLlLow));
        memcpy(lcode + 0x66, kLlDeq, sizeof(kLlDeq)), memcpy(lcode + 0x79, kLlBlk, sizeof(kLlBlk));
        static DWORD lslot;
        lslot = (DWORD)(uintptr_t)lcode;
        lcode[0x68] = 0x80;  // another deque offset: nothing written
        assert(!LlPatch(&lslot) && lslot == (DWORD)(uintptr_t)lcode);
        lcode[0x68] = 0x7C;
        assert(LlPatch(&lslot) && lslot == (DWORD)(uintptr_t)&LlGroup);
        assert(!LlPatch(&lslot));  // ours now
        VirtualFree(lcode, 0, MEM_RELEASE);
        g_llGet = get0, g_llIdLevel = id0, g_llHits = 0;
    }

    // ---- GeomNoMaterial ----
    const DWORD gn0[3] = {g_gnSkip, g_gnCont, g_gnGet};
    u8* ncode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(ncode, kGnGet, sizeof(kGnGet));  // the game's getter, at a stand-in address
    g_gnGet = (DWORD)(uintptr_t)ncode;
    typedef void*(__fastcall * GnGetFn)(u8* geom);
    static DWORD gnVt[0x20], otherVt[0x20];  // a GEOM vtable (slot +0x58 = the getter) and another type's
    gnVt[0x58 / 4] = g_gnGet, otherVt[0x58 / 4] = 0x12345678;
    alignas(4) static u8 gmesh[0x60], builder[0x1A4];
    static DWORD mat[4] = {0, 0x2B, 0, 0};
    *(DWORD*)(builder + 0x1A0) = 2;
    *(DWORD**)gmesh = gnVt;
    *(DWORD**)(gmesh + 0x28) = mat;
    assert(((GnGetFn)(void*)ncode)(gmesh) == mat);  // the game's getter on the fake: the material
    void* part = gmesh;
    g_gnSkip = (DWORD)(uintptr_t)&GntSkip, g_gnCont = (DWORD)(uintptr_t)&GntCont, g_gnBad = 0;
    assert(GntCase(&part, builder) == 2 && g_gnBad == 0);  // a GEOM with its material: the game's path
    *(DWORD**)(gmesh + 0x28) = NULL;
    assert(GntCase(&part, builder) == 1 && g_gnBad == 1);  // no material: skipped (issue #80)
    *(DWORD**)gmesh = otherVt;
    assert(GntCase(&part, builder) == 2 && g_gnBad == 1);  // another type with the same field 0: the game's path
    part = NULL;
    assert(GntCase(&part, builder) == 1 && g_gnBad == 1);  // no mesh: the game's own skip, not counted
    // patch on a stand-in site; foreign bytes or a foreign slot write nothing
    u8* site = ncode + 64;
    memcpy(site, kGnSite, sizeof(kGnSite));
    static DWORD nslot;
    nslot = g_gnGet + 1;
    assert(!GnPatch(site, &nslot) && !memcmp(site, kGnSite, sizeof(kGnSite)));
    nslot = g_gnGet, site[7] = 0x06;
    assert(!GnPatch(site, &nslot) && site[0] == 0x8B);
    site[7] = 0x05;
    assert(GnPatch(site, &nslot) && site[0] == 0xE9 && (uintptr_t)site + 5 + *(LONG*)(site + 1) == (uintptr_t)&GnStub && site[9] == 0x90);
    assert(!GnPatch(site, &nslot));  // ours now
    VirtualFree(ncode, 0, MEM_RELEASE);
    g_gnSkip = gn0[0], g_gnCont = gn0[1], g_gnGet = gn0[2], g_gnBad = 0;

    // ---- SimNoTexture ----
    const DWORD sn0[2] = {g_snCont, g_snSkip};
    g_snCont = (DWORD)(uintptr_t)&SntCont, g_snSkip = (DWORD)(uintptr_t)&SntSkip, g_snBad = 0;
    alignas(4) static u8 img[0x20], snReq[0x20];
    *(DWORD*)(img + 0x14) = 0x400;
    assert(SntCase(img, snReq, img) == 2 && g_sntAbove == 0 && g_snBad == 0);  // a normal texture: the game's `ja`, not taken
    *(DWORD*)(img + 0x14) = 0x801;
    assert(SntCase(img, snReq, NULL) == 2 && g_sntAbove == 1 && g_snBad == 0);  // too wide: the game's `ja`, taken
    assert(SntCase(NULL, snReq, NULL) == 1 && g_snBad == 1);                    // missing, second missing too (the crash)
    assert(SntCase(NULL, snReq, img) == 1 && g_snBad == 2);                     // missing, second present
    u8* scode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(scode, kSnSite, sizeof(kSnSite));
    scode[3] = 0x70;  // another frame layout
    assert(!SnPatch(scode) && scode[0] == 0x8B);
    scode[3] = 0x74;
    assert(SnPatch(scode) && scode[0] == 0xE9 && (uintptr_t)scode + 5 + *(LONG*)(scode + 1) == (uintptr_t)&SnStub && scode[10] == 0x90);
    assert(!SnPatch(scode));  // ours now
    VirtualFree(scode, 0, MEM_RELEASE);
    g_snCont = sn0[0], g_snSkip = sn0[1], g_snBad = 0;

    // ---- SimNoTextureAtlas ----
    const DWORD sa0[2] = {g_saCont, g_saSkip};
    g_saCont = (DWORD)(uintptr_t)&SatCont, g_saSkip = (DWORD)(uintptr_t)&SntSkip, g_saBad = 0;
    alignas(4) static u8 saBuilder[0x100];
    *(DWORD*)(saBuilder + 0xA8) = 0x12345678;
    assert(SatCase(img, saBuilder, img) == 2 && g_satEdx == 0x12345678 && g_saBad == 0);  // present: the game's load, the game's path
    assert(SatCase(NULL, saBuilder, NULL) == 1 && g_saBad == 1);                          // missing, second missing too
    assert(SatCase(NULL, saBuilder, img) == 1 && g_saBad == 2);                           // missing, second present
    u8* sacode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(sacode, kSaSite, sizeof(kSaSite));
    sacode[2] = 0xAC;  // another field
    assert(!SaPatch(sacode) && sacode[0] == 0x8B);
    sacode[2] = 0xA8;
    assert(SaPatch(sacode) && sacode[0] == 0xE9 && (uintptr_t)sacode + 5 + *(LONG*)(sacode + 1) == (uintptr_t)&SaStub && sacode[5] == 0x90);
    assert(!SaPatch(sacode));  // ours now
    VirtualFree(sacode, 0, MEM_RELEASE);
    g_saCont = sa0[0], g_saSkip = sa0[1], g_saBad = 0;

    // ---- MintDivGuard ----
    static_assert(offsetof(Ts3nCounters, mdOn) == 0x5520 && offsetof(Ts3nCounters, mdDivOverflow) == 0x5524 &&
                      offsetof(Ts3nCounters, mdRemMinus1) == 0x5528 && offsetof(Ts3nCounters, mdSpare) == 0x552C,
                  "counters v144 layout after v143 (docs/registry.md)");
    const DWORD md0[4] = {g_mdDiv, g_mdRem, g_mdOvf, g_mdNext};
    // patch on a stand-in table whose two handlers start with EA's bytes; foreign bytes write nothing
    u8* hcode = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(hcode, kMdHead, sizeof(kMdHead)), memcpy(hcode + 16, kMdHead, sizeof(kMdHead));
    static DWORD tbl[0x1C1];
    g_mdDiv = (DWORD)(uintptr_t)hcode, g_mdRem = (DWORD)(uintptr_t)(hcode + 16);
    tbl[0x127] = g_mdDiv, tbl[0x143] = g_mdRem;
    hcode[16 + 3] = 1;  // rem handler of another build
    assert(!MdPatch(tbl) && tbl[0x127] == g_mdDiv && tbl[0x143] == g_mdRem);
    hcode[16 + 3] = 0;
    assert(MdPatch(tbl) && tbl[0x127] == (DWORD)(uintptr_t)&MdDivStub && tbl[0x143] == (DWORD)(uintptr_t)&MdRemStub);
    assert(!MdPatch(tbl));  // ours now
    VirtualFree(hcode, 0, MEM_RELEASE);
    // the stubs, run: every case but INT_MIN by -1 lands on the game's handler with the registers as they came
    g_mdDiv = g_mdRem = (DWORD)(uintptr_t)&MdtGame, g_mdOvf = (DWORD)(uintptr_t)&MdtOvf, g_mdNext = (DWORD)(uintptr_t)&MdtNext;
    k.mdDivOverflow = k.mdRemMinus1 = 0, g_mdLogged = 0;
    const DWORD kMin = 0x80000000, kM1 = 0xFFFFFFFF;
    const DWORD normal[][2] = {{7, 2}, {(DWORD)-7, 2}, {kMin, 1}, {5, kM1}, {5, 0}, {kMin, 2}, {0x7FFFFFFF, kM1}, {kMin, 0}, {0, kM1}};
    for (const auto& c : normal) {
        for (int rem = 0; rem < 2; rem++) {
            assert(MdtCase(rem ? (void*)&MdRemStub : (void*)&MdDivStub, c[0], c[1]) == 1);
            assert(g_mdtEsi == (DWORD)(uintptr_t)(g_mdtEv + 4) && g_mdtEdi == 0x1000 && g_mdtSlot == 0);
            assert(g_mdtEv[0] == c[0] && g_mdtEv[2] == c[1]);
        }
    }
    assert(k.mdDivOverflow == 0 && k.mdRemMinus1 == 0);
    // div INT_MIN / -1: the OverflowException stub, nothing popped, ip still this instruction
    assert(MdtCase((void*)&MdDivStub, kMin, kM1) == 2);
    assert(g_mdtEsi == (DWORD)(uintptr_t)(g_mdtEv + 4) && g_mdtEdi == 0x1000 && g_mdtSlot == 0 && g_mdtEv[0] == kMin);
    assert(k.mdDivOverflow == 1 && k.mdRemMinus1 == 0);
    // rem INT_MIN % -1: 0 over the dividend, divisor popped, next instruction saved and dispatched (as the game's handler)
    assert(MdtCase((void*)&MdRemStub, kMin, kM1) == 3);
    assert(g_mdtEsi == (DWORD)(uintptr_t)(g_mdtEv + 2) && g_mdtEdi == 0x1002 && g_mdtSlot == 0x1002 && g_mdtEv[0] == 0);
    assert(k.mdDivOverflow == 1 && k.mdRemMinus1 == 1 && g_mdLogged == 2);
    g_mdDiv = md0[0], g_mdRem = md0[1], g_mdOvf = md0[2], g_mdNext = md0[3];
    k.mdDivOverflow = k.mdRemMinus1 = 0, g_mdLogged = 0;
    printf("EaCrashFixes: ConformActor live call unchanged, destroyed / null / freed / clobbered actors skipped, other types "
           "called, patched sequence run; ThumbPose reference kept across the evaluation and released by the stub; "
           "ThumbPoseBones short holders dropped at all three stubs, matching / longer / other holders unchanged, sites patched once; "
           "GeomBoneIndex in-range bones unchanged, past-the-list indices answered 0, key printed, vtable slot patched once; "
           "LotLevelPastEnd in-range levels on the game's getter, past-the-table levels answered the top Group, empty table 0, slot patched once; "
           "GeomNoMaterial meshes with a material unchanged, no material skipped, other types and null meshes unchanged, "
           "site patched once; "
           "MintDivGuard 18 normal div/rem cases on the game's path, INT_MIN / -1 to the overflow stub, INT_MIN %% -1 = 0, "
           "table patched once: ok\n");
    TestPresetTableLock();
    TestSlaveLink();
    TestVbDelay();
}
