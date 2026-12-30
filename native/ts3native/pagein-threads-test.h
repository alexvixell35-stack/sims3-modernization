// TestPageInThreads (docs/399 §19, AW21): a lot taken out (F, then the drop) or brought in on the sim thread while a route
// worker job, then the save helper, runs on a second, real thread. Same style as devlist-test.h (two real threads, mutant
// markers), but a model: the product side is managed (CbFirst / FpoFirst / CbPageIn in mods/ts3fixes/src/CloudedBorn.cs and
// CloudedFrozenPageOut.cs, the drop in CloudedRecloud.cs) and cannot run here, so each step names the C# it stands for and the
// mutants live in this file. Portable std threads, no game, no Win32. Builds alone:
//   g++ -std=c++17 -O2 -pthread -DPAGEIN_THREADS_STANDALONE -x c++ native/ts3native/pagein-threads-test.h -o pit && ./pit
//   cl /EHsc /O2 /MT /std:c++17 /DPAGEIN_THREADS_STANDALONE /Tp native/ts3native/pagein-threads-test.h   [not compiled with cl]
// Mutants: node tools/harness/run-mutants.ts native/ts3native/pagein-threads-test.h --check "<the g++ line above>"
// Checks (failure counts in g_bad[1..6]):
//   C1 whole lot: live + paged objects == objects made, and never live objects beside a written row; every observer, under the lot lock
//   C2 no NPC route into a lot that is out (the drop cancels them: sRcRouteCancel)
//   C3 the drop never runs while a household Sim routes into the lot (FarLotExempt: F cancels, the lot stays live)
//   C4 lock order: the lot first, then Sims by rising id (rank check at every acquire: the passive detector)
//   C5 no deadlock: every acquire is timed (30 s); a timeout ends the run
//   C6 end state: one copy of every object, no route into an out lot, no lock held
// mutant: ["gate removed", "if (L.fActive) FCancel(", "if (false) FCancel("]
// mutant: ["gate behind the row check", "if (L.fActive) FCancel(", "if (L.row && L.fActive) FCancel("]
// mutant: ["cancel leaves F running", "L.state = kLive; L.fActive = false; L.census.clear();  // FpoFClear", "L.state = kLive; L.census.clear();  // FpoFClear"]
// mutant: ["page-in of a lot without a row loads", "if (!L.row) return true;", "if (false) return true;"]
// mutant: ["page-in without the lot lock", "constexpr bool kLockPageIn = true;", "constexpr bool kLockPageIn = false;"]
// mutant: ["drop without the lot lock", "constexpr bool kLockDrop = true;", "constexpr bool kLockDrop = false;"]
// mutant: ["route not cancelled at the drop", "S[i].routeTo = -1;  // sRcRouteCancel", ";  // sRcRouteCancel"]
// mutant: ["household exemption removed", "if (S[kHh].routeTo >= 0) {  // FarLotExempt", "if (false) {  // FarLotExempt"]
// mutant: ["worker takes Sims before the lot", "constexpr bool kWorkerLotFirst = true;", "constexpr bool kWorkerLotFirst = false;"]
// mutant: ["Sims taken by falling id", "constexpr bool kSimsRising = true;", "constexpr bool kSimsRising = false;"]
// mutant: ["save helper without the lot lock", "constexpr bool kLockSave = true;", "constexpr bool kLockSave = false;"]
// mutant: ["re-cloud takes a clouded lot", "if (L.row) continue;  // RcOut", "if (false) continue;  // RcOut"]
#include <algorithm>
#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <mutex>
#include <thread>
#include <utility>
#include <vector>

namespace pit {
constexpr bool kLockPageIn = true;
constexpr bool kLockDrop = true;
constexpr bool kWorkerLotFirst = true;
constexpr bool kSimsRising = true;
constexpr bool kLockSave = true;
enum { kLive, kF, kOut };
const int kSims = 4, kHh = 0;  // Sim 0 is a household Sim (HhExempt / FarLotExempt): its route is never cancelled by us
struct Lot {
    std::timed_mutex m;          // lot+0xD0 (ClLayerPre: "as Lot_FinishLoad")
    int state = kLive;           // F = frozen page-out in steps (sFpoIt), Out = row written and objects gone
    bool row = false, fActive = false;  // row = CbIndex(id) >= 0; fActive = FpoInF(id)
    std::vector<int> objs, census, page;  // live objects, census at the freeze, page file (kept on disk after a page-in)
    int made = 0;                // objects that exist (live or paged)
};
struct Sim { std::timed_mutex m; int routeTo = -1; };  // route job target: an object of the lot, -1 none
static Lot L;
static Sim S[kSims];
static std::atomic<int> g_bad[7];  // [5] unused: C5 ends the run
static std::atomic<bool> g_stop;
static int g_next = 1, g_hhRefused, g_gateCancels;  // sim thread only
static thread_local std::vector<int> t_held;     // ranks held: the lot 0, Sim i 1 + i

static void Y() { std::this_thread::yield(); }
static bool Take(std::timed_mutex& m, int rank) {
    if (!t_held.empty() && rank <= t_held.back()) g_bad[4]++;                    // C4
    // C5: the game's lock waits, so a slow holder must not make a step skip (FCancel skipped under load: stale census); a
    // deadlock ends the run here, a model that went on without the lock would only report follow-on failures
    if (!m.try_lock_for(std::chrono::seconds(30))) puts("FAIL pagein-threads: C5 lock not taken in 30 s"), std::_Exit(3);
    t_held.push_back(rank);
    return true;
}
struct Held {  // releases what it took, last first
    std::vector<std::pair<std::timed_mutex*, int>> v;
    bool Add(std::timed_mutex& m, int rank) { return Take(m, rank) ? (v.push_back({&m, rank}), true) : false; }
    bool Sims() {
        for (int k = 0; k < kSims; k++) {
            const int i = kSimsRising ? k : kSims - 1 - k;
            if (!Add(S[i].m, 1 + i)) return false;
        }
        return true;
    }
    ~Held() {
        for (auto it = v.rbegin(); it != v.rend(); ++it)
            it->first->unlock(), t_held.erase(std::find(t_held.begin(), t_held.end(), it->second));
    }
};
static bool Whole() { return (int)L.objs.size() + (L.row ? (int)L.page.size() : 0) == L.made && !(L.row && !L.objs.empty()); }

// CbPageIn: a lot with no row answers "already whole" without a load (an F lot ends here, F goes on); else the native load under
// the lot lock, the Sims it places after it
static bool CbPageIn() {
    if (!L.row) return true;
    Held h;
    if ((kLockPageIn && !h.Add(L.m, 0)) || !h.Sims()) return false;
    for (int o : L.page) L.objs.push_back(o), Y();
    L.row = false, L.state = kLive;
    return true;
}
// FpoFCancel: the freeze ends, the lot stays live
static void FCancel(const char*) {
    Held h;
    if (!h.Add(L.m, 0)) return;
    L.state = kLive; L.fActive = false; L.census.clear();  // FpoFClear
}
// CbFirst: the gate (FpoFirst) runs before the CbCount / CbIndex gate, because an F lot has no row
static void CbFirst() {
    if (L.fActive) FCancel("reader"), g_gateCancels++;
    if (L.row) CbPageIn();
}
// a CbFirst reader that changes the lot (move-in, real estate, lot type): one object more, or one fewer past 8
static void ReaderWrite() {
    Held h;
    if (!h.Add(L.m, 0)) return;
    if (L.objs.size() >= 8) L.objs.erase(L.objs.begin()), L.made--;
    else L.objs.push_back(g_next++), L.made++;
}
// RcOut: the freeze starts before the census (FpoBegin)
static void FBegin() {
    Held h;
    if (!h.Add(L.m, 0)) return;
    L.census = L.objs, L.state = kF, L.fActive = true;
}
// the end of F into the drop (RcSliceEnd): routes into the lot cancelled, objects destroyed, the page written from the census
static void Drop() {
    Held h;
    if ((kLockDrop && !h.Add(L.m, 0)) || !h.Sims()) return;
    if (S[kHh].routeTo >= 0) {  // FarLotExempt: a household route into the lot cancels F (vanilla path, the lot waits)
        L.state = kLive, L.fActive = false, L.census.clear(), g_hhRefused++;
        return;
    }
    if (S[kHh].routeTo >= 0) g_bad[3]++;  // C3
    for (int i = 0; i < kSims; i++)
        if (i != kHh) S[i].routeTo = -1;  // sRcRouteCancel
    while (!L.objs.empty()) L.objs.pop_back(), Y();
    L.page = L.census, L.row = true, L.state = kOut, L.fActive = false, L.census.clear();
}
// the sim thread: bring the lot in (a row-filtered direct caller: must-load), take it out in F steps; a CbFirst reader and a
// direct CbPageIn meet the lot in F
static void SimThread(int rounds) {
    for (int r = 0; r < rounds; r++) {
        if (r % 3 != 2 && L.row) CbPageIn();
        Y();
        if (L.row) continue;  // RcOut: "is clouded already"
        FBegin();
        for (int step = 0; step < 3 && L.fActive; step++) {
            Y();
            if (step == 0) CbPageIn();  // a direct caller handed this live id (none can, docs/399 §19 table): no load
            if (step == 1 && r % 4 == 0) CbFirst(), ReaderWrite();
        }
        if (L.fActive) Drop();
    }
}
// a route worker job: plans against the lot under its lock (reads its objects), then attaches to actor and target by rising id
static void Worker() {
    unsigned x = 12345;
    auto rnd = [&x](unsigned n) { return (x = x * 1103515245u + 12345u) / 65536u % n; };
    while (!g_stop) {
        const int a = (int)rnd(kSims), b = (a + 1 + (int)rnd(kSims - 1)) % kSims, lo = (std::min)(a, b), hi = (std::max)(a, b);
        Held h;
        if (kWorkerLotFirst && !h.Add(L.m, 0)) continue;
        if (kWorkerLotFirst && !Whole()) g_bad[1]++;  // C1
        Y();
        if (!h.Add(S[lo].m, 1 + lo) || !h.Add(S[hi].m, 1 + hi)) continue;
#pragma warning(suppress : 4127)
        if (!kWorkerLotFirst)
            if (!h.Add(L.m, 0)) continue;
        for (int s : {lo, hi})
            if (L.state == kOut && S[s].routeTo >= 0) g_bad[2]++;  // C2
        if (L.state != kOut && !L.objs.empty() && (a != kHh || rnd(8) == 0)) S[a].routeTo = L.objs[rnd((unsigned)L.objs.size())];
        else if (rnd(3) == 0) S[a].routeTo = -1;  // the job ended
    }
}
// the save helper: reads the lot whole (under its lock), then every Sim by rising id
static void SaveHelper() {
    while (!g_stop) {
        Held h;
        if (kLockSave && !h.Add(L.m, 0)) continue;
        if (!Whole()) g_bad[1]++;  // C1
        Y();
        if (!h.Sims()) continue;
        if (!Whole()) g_bad[1]++;
    }
}
// a lot lock held for long by another thread (a loaded machine starves a waiter): the gate must wait, as the sim thread does in
// game, and not skip the cancel while the reader goes on and the drop writes the old census
static void SlowHolder() {
    FBegin();
    std::atomic<bool> held{false};
    std::thread t([&held] {
        Held h;
        h.Add(L.m, 0);
        held = true;
        std::this_thread::sleep_for(std::chrono::milliseconds(1500));
    });
    while (!held) Y();
    CbFirst(), ReaderWrite();
    t.join();
    if (L.fActive) Drop();
    if (!Whole()) g_bad[6]++;
}
static int Phase(void (*other)(), int rounds) {
    g_stop = false;
    std::thread t(other);
    SimThread(rounds);
    g_stop = true;
    t.join();
    return 0;
}
}  // namespace pit

static int TestPageInThreads() {
    using namespace pit;
    L.objs.reserve(64), L.census.reserve(64), L.page.reserve(64);  // no reallocation under a racing reader (a mutant's torn read stays a read)
    for (int i = 0; i < 5; i++) L.objs.push_back(g_next++), L.made++;
    SlowHolder();
    Phase(Worker, 4000);
    for (Sim& s : S) s.routeTo = -1;  // the jobs are done
    Phase(SaveHelper, 4000);
    if (!Whole() || L.fActive || !t_held.empty()) g_bad[6]++;  // C6
    for (Sim& s : S)
        if (L.state == kOut && s.routeTo >= 0) g_bad[6]++;
    int fail = 0;
    for (int c = 1; c <= 6; c++)
        if (g_bad[c]) fail++, printf("FAIL pagein-threads: C%d failed %d times\n", c, (int)g_bad[c]);
    if (!fail) printf("ok   pagein-threads: 2 x 4000 rounds, gate cancels %d, household refusals %d, objects %d, lot %s\n", g_gateCancels, g_hhRefused, L.made, L.row ? "out" : "in");
    return fail;
}
#ifdef PAGEIN_THREADS_STANDALONE
int main() {
    std::thread([] { std::this_thread::sleep_for(std::chrono::seconds(30)); fputs("pagein-threads: TIMEOUT\n", stderr); std::_Exit(3); }).detach();
    return TestPageInThreads() ? 1 : 0;
}
#endif
