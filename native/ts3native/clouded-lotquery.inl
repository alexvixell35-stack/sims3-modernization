// Lot query exports for other modules (docs/1008, Apex Radiance's lot streaming). Included by clouded.cpp (Steam 1.67 branch).
// Apex ranks / widens lot detail on its own call path and asks "is this lot clouded" (born-paged or re-clouded, page-in pending);
// a clouded lot is skipped there instead of being detailed empty. Callers resolve the exports with GetProcAddress on ts3native
// and check ts3native_lot_query_version() first.
//
// Thread safety: callers may be on any thread. They never touch g_clSet: the sim thread publishes a seqlock snapshot of the
// set's ids (ClLqPub) at every set change; a reader retries while a publish is in flight and answers -1 (unknown) after a few
// failed tries. No managed code, no lock, no allocation on the caller's thread.
//
// Page-in request ([Clouded] PageInRequests, default 0): ts3native_lot_pagein_request only queues the id (lock-free, 16
// slots); ts3fixes drains the queue in its once-a-second must-load scan (CbScan) and treats a requested lot as camera-near,
// so the normal CloudedCore.Decide gates and the normal page-in run. Household lots: the query answers honestly; a request
// only ever adds a page-in (never a refusal or a cloud), and household lots page in anyway by Decide.
static const int CL_LQ_VERSION = 1, CL_LQ_REQ = 16, CL_LQ_TRIES = 8;
static volatile LONG g_clLqSeq;      // odd while a publish is in flight
static volatile LONG g_clLqN = -1;   // ids in the snapshot; -1 = never published (unknown)
static ClU64 g_clLqIds[CL_MAX];
static volatile LONGLONG g_clLqReq[CL_LQ_REQ];  // queued page-in requests, 0 = free
static int g_clLqReqOn;              // [Clouded] PageInRequests
static volatile LONG g_clLqStat[5];  // queries, requests queued, requests already queued, requests dropped (full), requests taken

// sim thread only (every writer of g_clSet)
static void ClLqPub(const ClLot* set, int n) {
    InterlockedIncrement(&g_clLqSeq);
    for (int i = 0; i < n && i < CL_MAX; i++) g_clLqIds[i] = set[i].id;
    InterlockedExchange(&g_clLqN, n < CL_MAX ? n : CL_MAX);
    InterlockedIncrement(&g_clLqSeq);
}
// any thread: 1 in the snapshot, 0 not in it, -1 unknown (never published, id 0, or a publish kept racing)
static int ClLqFind(ClU64 id) {
    if (!id) return -1;
    for (int t = 0; t < CL_LQ_TRIES; t++) {
        const LONG s = InterlockedCompareExchange(&g_clLqSeq, 0, 0);
        if (s & 1) {
            YieldProcessor();
            continue;
        }
        const LONG n = g_clLqN;
        int hit = n < 0 ? -1 : 0;
        for (LONG i = 0; i < n; i++)
            if (g_clLqIds[i] == id) {
                hit = 1;
                break;
            }
        if (InterlockedCompareExchange(&g_clLqSeq, 0, 0) == s) return hit;
    }
    return -1;
}
// any thread: 1 queued, 2 already queued, -2 queue full
static int ClLqPush(ClU64 id) {
    for (int i = 0; i < CL_LQ_REQ; i++)
        if ((ClU64)InterlockedCompareExchange64(&g_clLqReq[i], 0, 0) == id) return InterlockedIncrement(&g_clLqStat[2]), 2;
    for (int i = 0; i < CL_LQ_REQ; i++)
        if (InterlockedCompareExchange64(&g_clLqReq[i], (LONGLONG)id, 0) == 0) return InterlockedIncrement(&g_clLqStat[1]), 1;
    InterlockedIncrement(&g_clLqStat[3]);
    return -2;
}
// sim thread (ts3fixes CbScan): the next queued id, 0 = none
static ClU64 ClLqTake() {
    for (int i = 0; i < CL_LQ_REQ; i++) {
        const ClU64 id = (ClU64)InterlockedExchange64(&g_clLqReq[i], 0);
        if (id) return InterlockedIncrement(&g_clLqStat[4]), id;
    }
    return 0;
}
static void ClLqClear() {
    while (ClLqTake()) {}
}

extern "C" __declspec(dllexport) int __cdecl ts3native_lot_query_version() { return CL_LQ_VERSION; }
// 1 = clouded (page-in pending), 0 = not clouded (loaded, or never clouded), -1 = unknown (clouding off, no snapshot)
extern "C" __declspec(dllexport) int __cdecl ts3native_lot_clouded(unsigned __int64 lotId) {
    InterlockedIncrement(&g_clLqStat[0]);
    return g_clLive ? ClLqFind(lotId) : -1;
}
// 1 queued, 2 already queued, 0 not clouded (nothing to page in), -1 off (clouding or PageInRequests off) or unknown, -2 full
extern "C" __declspec(dllexport) int __cdecl ts3native_lot_pagein_request(unsigned __int64 lotId) {
    if (!g_clLive || !g_clLqReqOn) return -1;
    const int f = ClLqFind(lotId);
    return f == 1 ? ClLqPush(lotId) : f;
}
static ClU64 __cdecl ClIcTakeRequest() { return g_clLive && g_clLqReqOn ? ClLqTake() : 0; }
