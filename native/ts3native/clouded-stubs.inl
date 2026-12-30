// docs/370 §113 follow-up (docs/384 §13): with clouding off ([Clouded] Born=0, refused, or retail 1.67) every CloudedNative icall is
// registered to a stub that returns ts3fixes' "none / refused / no row" value (the CloudedIc fallback), so an unguarded managed
// call can no longer jump to address 0 (C0000005 at EIP 0). Registered at the first viewer code 38 ask (ClReadyMsg: ts3fixes'
// CbLive asks it before its first CloudedNative call, Mono is up); Mono binds an icall at the wrapper's first call, so the stubs
// are in place before any. Born live never registers them (the live set rides ClThunk as before): g_clLive is fixed at start,
// so a session never has both. Values: tools/selftest/cloudednativeguard checks each row against the CloudedIc fallback.
// All icalls are cdecl; a stub with fewer args than the managed signature is safe (the caller cleans the stack), and a 64-bit
// return (edx:eax) covers int, uint, ulong and void callers.
static unsigned __int64 __cdecl ClStub0() { return 0; }
static unsigned __int64 __cdecl ClStub1() { return 1; }
static unsigned __int64 __cdecl ClStub2() { return 2; }
static unsigned __int64 __cdecl ClStubM1() { return ~0ull; }
static unsigned __int64 __cdecl ClStubM40() { return (unsigned __int64)(__int64)-40; }
static unsigned __int64 __cdecl ClStubM99() { return (unsigned __int64)(__int64)-99; }
struct ClStubIc { const char* name; int value; };
#define CL_STUB(n, v) {"Ts3Fixes.CloudedNative::" #n, v}
static const ClStubIc kClStubs[] = {  // value -1 also answers ListRow's ~0u (none)
    CL_STUB(KeepFrom, -1),
    CL_STUB(Version, 0),     CL_STUB(Count, 0),        CL_STUB(Id, 0),          CL_STUB(Expect, 0),       CL_STUB(PageIn, -1),
    CL_STUB(Done, -1),       CL_STUB(Mark, -1),        CL_STUB(MarkExt, -1),    CL_STUB(Clock, 0),        CL_STUB(Open, -1),
    CL_STUB(Quit, -1),       CL_STUB(LotCount, -1),    CL_STUB(Log, 0),         CL_STUB(Seen, 1),         CL_STUB(ListRow, -1),
    CL_STUB(OutBegin, -1),   CL_STUB(OutWrite, -99),   CL_STUB(OutAbort, 0),    CL_STUB(LotObject, 0),    CL_STUB(Imposter, -1),
    CL_STUB(PagedState, -1), CL_STUB(PagedExt, -1),    CL_STUB(Reserve, -1),    CL_STUB(Rng, 0),          CL_STUB(RhRec, 0),
    CL_STUB(MarkKey, -1),    CL_STUB(AdvKeyCount, 0),  CL_STUB(AdvKeyId, 0),    CL_STUB(AdvKeyChar, 0),   CL_STUB(ScriptPairs, -1),
    CL_STUB(ScriptPair, 0),  CL_STUB(PageInCost, 0),   CL_STUB(TreeMerge, 0) ,  CL_STUB(PageInSlice, -40), CL_STUB(PageInSliced, 0),
    CL_STUB(ImposterGate, -1),  // docs/382 §8 (ic version 6): -1 = [Clouded] ImposterVeto off
    CL_STUB(DeferStage, -1), CL_STUB(DeferMatch, 0),   CL_STUB(DeferCount, 0),  CL_STUB(Bound, -1),        CL_STUB(DeferRow, -1), CL_STUB(Carry, -1),  // docs/370 §10.1, docs/1001 Carry
    CL_STUB(DeferLoadNow, -1), CL_STUB(Census, 0),
    CL_STUB(DestroyRec, -1), CL_STUB(DestroyRecId, 0),  // docs/384 §4.1 r2k (ic version 7): -1 = [Clouded] DestroyRecord off
    CL_STUB(RecHash, -1), CL_STUB(LotJournal, -1), CL_STUB(LotJournalId, 0),  // docs/389 N2 (ic version 9): -1 = [Clouded] LotJournal off
    CL_STUB(IndexOf, -1),    CL_STUB(Gen, 0),          CL_STUB(LotObjects, -1),  // docs/389 N1 (ic version 8)
    CL_STUB(CallerFrames, -1),  // docs/370 §159.3 (ic version 10): -1 = no answer, ts3fixes reads StackTrace
    CL_STUB(Prefetch, -1),  // docs/395 (ic version 11): -1 = [Clouded] Offload / OffloadPrefetch off
    CL_STUB(RcKeep, -1),  // docs/370 §217.6 (ic version 12)
    CL_STUB(TakeRequest, 0),  // docs/1008: 0 = no request (PageInRequests off, no module asked)
    CL_STUB(LodDist, 0),  // docs/1007: 0 = none (managed keeps its 250 m ring); the stub row was missing on the integ fold
};
#undef CL_STUB
static const void* ClStubFn(int v) {
    switch (v) {
    case 0: return (const void*)ClStub0;
    case 1: return (const void*)ClStub1;
    case 2: return (const void*)ClStub2;
    case -1: return (const void*)ClStubM1;
    case -99: return (const void*)ClStubM99;
    case -40: return (const void*)ClStubM40;
    }
    return NULL;
}
static bool g_clStubsOk;
static void ClRegisterStubs() {
    if (g_clStubsOk || !g_asAddIc) return;
    for (const auto& st : kClStubs) g_asAddIc(st.name, ClStubFn(st.value));
    g_clStubsOk = true;
    Log("clouded: CloudedNative stubs registered (%d icalls, clouding off: none / refused values, docs/370 §113)", (int)(sizeof kClStubs / sizeof kClStubs[0]));
}
