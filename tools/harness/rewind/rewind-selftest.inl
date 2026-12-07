// Toy selftest of rewind-spike.cpp (included there): one case per guard, each with the path that must work and the path
// that must be refused. Every case starts its own rewind-toy.exe.
static int fails;
static void check(bool ok, const char* what) { printf("  %s %s\n", ok ? "ok  " : "FAIL", what); fails += !ok; }
#define CHECK(c) check((c), #c)

struct Toy {
  PROCESS_INFORMATION pi{}; ULONG64 st = 0; Sess S;
  bool start(const char* exe, const char* mode) {
    SECURITY_ATTRIBUTES sa{sizeof sa, nullptr, TRUE};
    HANDLE rdEnd, wrEnd;
    CreatePipe(&rdEnd, &wrEnd, &sa, 0);
    SetHandleInformation(rdEnd, HANDLE_FLAG_INHERIT, 0);
    STARTUPINFOA si{sizeof si}; si.dwFlags = STARTF_USESTDHANDLES; si.hStdOutput = wrEnd; si.hStdError = wrEnd;
    std::string cmd = fmt("\"%s\" %s", exe, mode);
    if (!CreateProcessA(nullptr, cmd.data(), nullptr, nullptr, TRUE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi)) { printf("  FAIL cannot start %s\n", exe); ++fails; return false; }
    CloseHandle(wrEnd);
    char line[128]{}; DWORD got = 0;
    ReadFile(rdEnd, line, sizeof line - 1, &got, nullptr);
    CloseHandle(rdEnd);
    if (sscanf_s(line, "state %llx", &st) != 1) { printf("  FAIL no state line: %s\n", line); ++fails; return false; }
    S.p = pi.hProcess;
    S.o.retries = 15;
    if (!attach(S, pi.dwProcessId, false)) { ++fails; return false; }
    Sleep(150);
    if (state().bad) { printf("  FAIL toy setup, bad=%x\n", state().bad); ++fails; return false; }
    return true;
  }
  ToyState state() { return rd<ToyState>(S.p, st); }
  bool cmd(uint32_t c) {
    wr<uint32_t>(S.p, st + offsetof(ToyState, cmd), c);
    for (int i = 0; i < 6000; ++i, Sleep(1)) if (!state().cmd) return true;
    return false;
  }
  bool alive() { DWORD c = 0; return GetExitCodeProcess(pi.hProcess, &c) && c == STILL_ACTIVE; }
  bool advancing() { uint32_t a = state().a; Sleep(30); return alive() && state().a != a; }
  bool audit() { return cmd(C_AUDIT) && state().bad == 0 && alive(); }
  bool parkedAt(uint32_t tick) {  // waits until the toy parked itself at that tick
    for (int i = 0; i < 5000; ++i, Sleep(1)) if (rd<int32_t>(S.p, S.coop + offsetof(RewindCoop, parked)) == 1 && state().tick >= tick) return true;
    return false;
  }
  ~Toy() {
    freeAll(S);
    if (!pi.hProcess) return;
    TerminateProcess(pi.hProcess, 0); CloseHandle(pi.hThread);
    WaitForSingleObject(pi.hProcess, 3000);  // then its file B (rewind-toy.cpp) can go
    char dir[MAX_PATH], pb[MAX_PATH]; GetTempPathA(MAX_PATH, dir);
    sprintf_s(pb, "%srewind-toy-%lu-b.bin", dir, pi.dwProcessId);
    DeleteFileA(pb);
  }
};
static bool ok(const Result& r) { if (r.code) r.print(); return r.code == 0; }
static bool refused(const Result& r, const char* word) {
  bool hit = false;
  for (auto& w : r.why) hit |= w.find(word) != std::string::npos;
  if (r.code != 2 || !hit) r.print();
  return r.code == 2 && hit;
}

static void caseBasic(const char* exe) {  // memory, registers, region map; equal runs from one snapshot; the clock
  Toy t; if (!t.start(exe, "")) return;
  Result s = snapshot(t.S); s.print();
  CHECK(ok(s) && s.stat("viewsPinned") >= 4 && s.stat("threadsWaiting") >= 3);
  const uint32_t N = 2000000;
  ToyState run[2];
  for (int i = 0; i < 2; ++i) {
    Sleep(450);
    Result r = rewind(t.S, false, N);
    if (i == 0) r.print();
    CHECK(ok(r) && r.stat("hashEqual") == 1 && r.stat("pagesWritten") > 0);
    CHECK(t.parkedAt(t.S.s.tick + N));
    run[i] = t.state();
  }
  CHECK(run[0].tick == t.S.s.tick + N && run[0].a == run[0].tick);
  CHECK(run[0].tick == run[1].tick && run[0].a == run[1].a && run[0].rng == run[1].rng && run[0].allocs == run[1].allocs);
  CHECK(!memcmp(run[0].blk, run[1].blk, sizeof run[0].blk));
  CHECK(ok(rewind(t.S, false)) && t.advancing() && t.audit());
  CHECK(t.state().timeJumps == 0);
}
static void caseViews(const char* exe) {
  Toy t; if (!t.start(exe, "")) return;
  CHECK(ok(snapshot(t.S)));
  CHECK(t.cmd(C_SCRIBBLE) && t.cmd(C_MAPNEW) && t.cmd(C_UNMAP_A));
  Result r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("viewsRemapped") == 2 && r.stat("viewsUnmapped") == 2 && t.audit());
  CHECK(t.cmd(C_UNMAP_A_CLOSE));
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("viewsRemapped") == 2 && r.stat("handlesReinserted") == 1 && t.audit());
  CHECK(t.cmd(C_REMAP_A_OTHER));
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("viewsRemapped") == 1 && t.audit());
  CHECK(t.cmd(C_UNMAP_B));  // no section handle left for B
  CHECK(refused(rewind(t.S, false), "no section handle is left") && t.advancing());
  t.S.o.recreateViews = true;
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("viewsRecreated") == 1 && t.audit());
  // the window system's read-only views (desktop heap, USER handle table) grow when another process on the desktop makes
  // windows: not the target's memory, so pages committed there after the snapshot do not stop a rewind
  // (measured: 600 windows with 4000-character titles made by this host committed pages in both views of the toy). Growing
  // them for real would raise the desktop's committed high-water mark at every run, so the snapshot is told a committed
  // page there was only reserved.
  Result a = snapshot(t.S);
  std::set<std::string> kinds;
  for (auto& [b, what] : t.S.s.sysViews) kinds.insert(what);
  CHECK(ok(a) && kinds.count("desktop heap") && kinds.count("USER handle table"));
  auto fakeReserved = [&](bool sys) -> Reg* {
    for (auto& g : t.S.s.regs)
      if (g.type == MEM_MAPPED && g.state == MEM_COMMIT && !writable(g.aprot) && (t.S.s.sysViews.count(g.abase) > 0) == sys) { g.state = MEM_RESERVE; return &g; }
    return nullptr;
  };
  Reg* g = fakeReserved(true);
  r = rewind(t.S, false);
  std::vector<std::string> other;  // the notes besides the per-rewind window-system object lines (docs/270 §45)
  for (auto& n : r.notes) if (n.rfind("rewind gui:", 0) != 0) other.push_back(n);
  CHECK(g && ok(r) && r.stat("viewsSystemGrew") == 1 && other.size() == 1 && other[0].find("window system's") != std::string::npos && t.audit());
  if (g) g->state = MEM_COMMIT;
  // any other read-only view still refuses
  g = fakeReserved(false);
  CHECK(g && refused(rewind(t.S, false), "committed inside a mapped view") && t.advancing());
}
static void caseFiles(const char* exe) {
  Toy t; if (!t.start(exe, "")) return;
  Result s = snapshot(t.S);
  CHECK(ok(s) && s.stat("diskFiles") >= 2);
  CHECK(closedPins(t.S).code == 0 && closedPins(t.S).stat("closedFiles") == 0);  // docs/270 §43: nothing closed yet
  CHECK(s.stat("filesByName") >= 2);  // disk files are kept by name, not held open
  {  // docs/270 §43: a file the target closes after the snapshot opens exclusively for another opener while the snapshot
     // is held (EA's reopen at the next world load); a rewind reopens it at its value and position
    char dir[MAX_PATH], pb[MAX_PATH]; GetTempPathA(MAX_PATH, dir);
    sprintf_s(pb, "%srewind-toy-%lu-b.bin", dir, t.pi.dwProcessId);
    CHECK(t.cmd(C_FILEB_CLOSE));
    Result c = closedPins(t.S);
    CHECK(c.stat("closedFiles") == 1 && c.stat("closedHeld") == 0 && !c.notes.empty() && c.notes[0].find("-b.bin") != std::string::npos);
    HANDLE x = CreateFileA(pb, GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    CHECK(x != INVALID_HANDLE_VALUE);
    if (x != INVALID_HANDLE_VALUE) CloseHandle(x);
    Result rb = rewind(t.S, false);
    CHECK(ok(rb) && rb.stat("filesReopened") == 1 && rb.stat("handlesReinserted") == 1 && t.audit());
    CHECK(closedPins(t.S).stat("closedFiles") == 0);
  }
  CHECK(t.cmd(C_FILE_OPEN) && t.cmd(C_FILE_SEEK));
  Result r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("handlesClosed") >= 1 && t.audit());
  CHECK(t.cmd(C_FILE_CLOSE));
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("handlesReinserted") == 1 && r.stat("handlesClosed") >= 3 && t.audit());
  {  // a reinsert verify would reject is refused by the plan, game as it was (docs/270 §35): fake a snapshot access the
     // duplicate cannot come back with
    CHECK(t.cmd(C_FILE_CLOSE));
    HRec* gone = nullptr;
    for (auto& h : t.S.s.handles) if (!h.path.empty() && sameFile(t.S, h) == 0) gone = &h;
    CHECK(gone != nullptr);
    Result c = closedPins(t.S);  // the detector names the closed file
    CHECK(c.code == 0 && c.stat("closedFiles") == 1 && !c.notes.empty() && c.notes[0].find(" File ") != std::string::npos);
    if (gone) {  // a file that cannot be reopened by name is refused before any change
      std::wstring keep = gone->path;
      gone->path += L".gone";
      CHECK(refused(rewind(t.S, false), "cannot be reopened by name") && t.advancing());
      gone->path = keep;
      r = rewind(t.S, false);
      CHECK(ok(r) && r.stat("handlesReinserted") == 1 && t.audit());
    }
  }
  if (s.stat("handlesNotPinned") > 0) {  // a handle kind that cannot be duplicated (ETW registration): closing it is refused
    CHECK(t.cmd(C_ETW_CLOSE));
    CHECK(refused(rewind(t.S, false), "cannot be duplicated") && t.advancing());
  } else printf("  skip: every handle kind of the toy can be duplicated here\n");
}
static void caseWaits(const char* exe) {
  Toy t; if (!t.start(exe, "")) return;
  CHECK(ok(snapshot(t.S)));
  {  // the bridge's event names are <base>_<guid> (docs/270 §27, §28): real names match, near misses do not
    const wchar_t* yes[] = {L"\\Sessions\\1\\BaseNamedObjects\\RewindDone_3f2a9c10-7b1d-4e2a-9f00-0a1b2c3d4e5f",
                            L"\\BaseNamedObjects\\RewindApplied_3F2A9C10-7B1D-4E2A-9F00-0A1B2C3D4E5F",
                            L"RewindResume_00000000-0000-0000-0000-000000000000"};
    const wchar_t* no[] = {L"\\BaseNamedObjects\\RewindDone", L"\\BaseNamedObjects\\Rewind_3f2a9c10-7b1d-4e2a-9f00-0a1b2c3d4e5f",
                           L"\\BaseNamedObjects\\RewindDone_3f2a9c10-7b1d-4e2a-9f00-0a1b2c3d4e5fx",
                           L"\\BaseNamedObjects\\RewindDone_3f2a9c10x7b1d-4e2a-9f00-0a1b2c3d4e5f",
                           L"\\BaseNamedObjects\\xRewindDone_3f2a9c10-7b1d-4e2a-9f00-0a1b2c3d4e5f",
                           L"\\BaseNamedObjects\\rewind-toy-12-RewindApplied", L""};
    for (auto n : yes) CHECK(bridgeHandshakeName(n));
    for (auto n : no) CHECK(!bridgeHandshakeName(n));
  }
  {  // a bridge handshake event set after the snapshot (as the server's RewindDone) is not put back (docs/270 §27)
    HANDLE ev = OpenEventA(EVENT_ALL_ACCESS, FALSE, fmt("Local\\RewindDone_%08lx-0000-0000-0000-000000000000", t.S.pid).c_str());
    CHECK(ev && SetEvent(ev));
    Result a = rewind(t.S, false);
    CHECK(ok(a) && a.stat("bridgeEventsKept") == 1 && WaitForSingleObject(ev, 0) == WAIT_OBJECT_0);
    if (ev) CloseHandle(ev);
  }
  uint32_t w0 = t.state().wakes;
  CHECK(t.cmd(C_SIGNAL) && t.state().wakes == w0 + 1);
  Result r = rewind(t.S, false);  // the waiter is in the same wait again: left alone
  CHECK(ok(r) && r.stat("threadsLeft") >= 1 && t.state().wakes == w0);
  CHECK(t.cmd(C_SPIN_ON));        // the waiter now runs: put back into its wait
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("threadsRestarted") >= 1 && t.state().spin == 0 && t.state().wakes == w0);
  CHECK(t.cmd(C_SIGNAL) && t.state().wakes == w0 + 1 && t.audit());
  CHECK(t.cmd(C_BLOCK2));         // the waiter sits in another wait: nothing can move it
  t.S.o.retries = 3;
  CHECK(refused(rewind(t.S, false), "at the snapshot it was") && t.advancing());
  CHECK(t.cmd(C_UNBLOCK2) && ok(rewind(t.S, false)) && t.audit());
  wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, sleeperSpin), 0);
  Sleep(150);
  {  // registers through a late context (queue runs 10-11, 12-06/07: TS3W's mixer thread, running at the snapshot and late-set
    // from a Sleep, came back with esi = its TEB and crashed). Running at the snapshot: refused, it cannot go late
    CHECK(t.cmd(C_REGCHK) && ok(snapshot(t.S)) && t.cmd(C_REGCHK_SLEEP));
    Result g = rewind(t.S, false); g.print();
    Sleep(300);
    printf("  regchk running: late %.0f, regBad %u, esi %08x\n", g.stat("threadsSetLate"), t.state().regBad, t.state().badEsi);
    CHECK(refused(g, "at the snapshot it was") && t.state().regBad == 0 && t.advancing());
    wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, regFlag), 0);
    // in its Sleep(50) at the snapshot, in a Sleep(60) at the rewind: late at the stub, which loads what it needs; the caller's
    // ebx, esi and edi must come back through the two Sleeps
    bool lateOk = false;
    for (int tries = 0; tries < 2 && !lateOk; ++tries) {
      Sleep(150);
      CHECK(ok(snapshot(t.S)));
      wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, sleepMs2), 60);
      Sleep(150);
      Result h = rewind(t.S, false); h.print();
      uint32_t n0 = t.state().regRuns;
      Sleep(300);
      printf("  regchk stub: late %.0f, regBad %u, esi %08x, runs %u -> %u\n", h.stat("threadsSetLate"), t.state().regBad, t.state().badEsi, n0, t.state().regRuns);
      lateOk = ok(h) && h.stat("threadsSetLate") >= 1 && t.state().regRuns != n0;
      CHECK(t.state().regBad == 0);
    }
    CHECK(lateOk && t.audit());
  }
  CHECK(ok(snapshot(t.S)));
  CHECK(t.cmd(C_CB_ON));          // the window thread is inside a callback from the kernel
  CHECK(refused(rewind(t.S, false), "user-callback depth") && t.advancing());
  CHECK(t.cmd(C_CB_OFF) && ok(rewind(t.S, false)) && t.audit());
  CHECK(t.cmd(C_GUI));            // a window made after the snapshot: an orphan within the budget (docs/270 §45, case gui)
  CHECK(ok(rewind(t.S, false)) && t.audit());
}
static void caseThreads(const char* exe) {
  { Toy t; if (!t.start(exe, "")) return;
    CHECK(ok(snapshot(t.S)) && t.cmd(C_THREAD_NEW));
    CHECK(refused(rewind(t.S, false), "was made after the snapshot") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // a thread made after the snapshot that turns into a window-system thread
    CHECK(ok(snapshot(t.S)) && t.cmd(C_GUI_THREAD));
    Result r = rewind(t.S, false); r.print();
    CHECK(refused(r, "was made after the snapshot") && t.advancing());
    for (auto& w : r.why)  // a protected handle it brings is named by type (docs/270 §36: 654/1c1c were numbers only)
      if (w.find("protected from close") != std::string::npos) CHECK(w.find(") made after") != std::string::npos); }
  { Toy t; if (!t.start(exe, "")) return;
    CHECK(ok(snapshot(t.S)) && t.cmd(C_THREAD_EXIT));  // a game thread ends: refused, named by its start module
    Result r = rewind(t.S, false);
    CHECK(refused(r, "(start rewind-toy.exe+") && refused(r, "called from rewind-toy.exe+") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // a thread that runs half the time is taken in its wait (two-world run 23, 12-07)
    CHECK(t.cmd(C_BLINK));
    int inWait = 0;
    double soft = 0;
    for (int i = 0; i < 4; ++i) {
      Result b = snapshot(t.S);
      CHECK(ok(b));
      soft += b.stat("freezeSoftTries");
      for (auto& o : t.S.s.threads) if (o.tid == t.state().blinkTid) inWait += o.kernel;
    }
    printf("  blink: in its wait at %d of 4 snapshots, %.0f soft tries\n", inWait, soft);
    CHECK(inWait == 4 && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // snapshot precondition (docs/270 §40): a steady thread set
    Result r = steady(t.S, 10, 1);          // steady toy: holds still at once
    CHECK(r.code == 0 && r.stat("steadyMs") < 3000 && r.stat("threads") >= 2);
    struct Churn { Toy* t; volatile LONG stop; } c{&t, 0};  // a transient worker keeps coming: never steady, named, no snapshot
    HANDLE h = CreateThread(nullptr, 0, [](void* p) -> DWORD { auto* c = (Churn*)p; while (!c->stop) { c->t->cmd(C_THREAD_NEW); Sleep(300); } return 0; }, &c, 0, nullptr);
    r = steady(t.S, 3, 2);
    c.stop = 1; WaitForSingleObject(h, INFINITE); CloseHandle(h);
    CHECK(refused(r, "not steady") && refused(r, "(start rewind-toy.exe+") && refused(r, ") started;") && t.advancing());
    // a short-lived thread (by a return address on its stack): brief waits it out, or notes it at its limit; steady notes it
    wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, napMs), 2500);
    CHECK(t.cmd(C_NAPPER));
    View tv{}; for (auto& v : viewsOf(t.S.p, regions(t.S.p))) if (v.type == MEM_IMAGE && baseName(v.file) == "rewind-toy.exe") tv = v;
    shortLived.push_back({"rewind-toy.exe", t.state().napRet - (DWORD)tv.base, "toy napper"});
    r = brief(t.S, 10);
    printf("  short-lived: waited %.0f ms, notes %zu\n", r.stat("briefMs"), r.notes.size());
    CHECK(tv.base && r.code == 0 && r.stat("briefMs") >= 1500 && r.notes.empty());
    wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, napMs), 6000);
    CHECK(t.cmd(C_NAPPER));
    r = brief(t.S, 2);
    CHECK(r.code == 0 && r.stat("shortLived") == 1 && r.notes.size() == 1 && r.notes[0].find("toy napper") != std::string::npos);
    r = steady(t.S, 10, 1);
    CHECK(r.code == 0 && r.stat("steadyMs") < 3000 && r.stat("shortLived") == 1 && r.notes.size() == 1);
    shortLived.pop_back();
    Sleep(6500);
    r = steady(t.S, 10, 1);                 // the churn ended: steady again, then a steady thread that ends is still the backstop's
    CHECK(r.code == 0 && ok(snapshot(t.S)) && t.cmd(C_THREAD_EXIT) && refused(rewind(t.S, false), "exited after the snapshot") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // an idle pool worker ends although held (hold lifted here): refused before any change
    CHECK(t.cmd(C_TP_BURST));               // (docs/270 §32: its TEB pages are gone and cannot be committed again from outside)
    Sleep(100);
    CHECK(ok(snapshot(t.S)) && !t.S.s.poolMin.empty());
    ULONG mn = 0, tot0 = 0, tot = 0;
    HANDLE f = t.S.s.poolMin.empty() ? nullptr : t.S.s.poolMin[0].first;
    LARGE_INTEGER idle; idle.QuadPart = -2000000;  // minimum back, WorkerFactoryIdleTimeout 200 ms: idle workers end now
    CHECK(f && poolCounts(f, mn, tot0) && poolSetMin(f, t.S.s.poolMin[0].second) && NtSetInformationWorkerFactory_(f, 2, &idle, sizeof idle) >= 0);
    for (int i = 0; i < 100 && f && poolCounts(f, mn, tot) && tot >= tot0; ++i) Sleep(100);
    CHECK(tot < tot0);
    CHECK(refused(rewind(t.S, false), "(start ntdll.dll+") && t.advancing() && t.cmd(C_TP) && t.audit()); }
  Toy t; if (!t.start(exe, "")) return;
  CHECK(ok(snapshot(t.S)));
  uint32_t runs = t.state().tpRuns;
  CHECK(t.cmd(C_TP_BURST));
  Sleep(100);
  CHECK(refused(rewind(t.S, false), "pool worker") && t.advancing());
  t.S.o.reapWorkers = true;
  Result r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("workersReaped") >= 1 && t.state().tpRuns == runs);
  CHECK(t.cmd(C_TP) && t.state().tpRuns == runs + 1 && t.audit());
  // a pool worker inside a work item (docs/270 §21): the snapshot waits until it is idle again, or refuses naming it
  t.S.o.retries = 2;
  // the work item sleeps 300 ms; a slow park on a loaded machine can outlast it (timing only): tried once more, with a note
  bool busy = t.cmd(C_TP_SLEEP) && refused(snapshot(t.S), "thread-pool worker inside a work item");
  if (!busy) { printf("  note: work item ended before the snapshot looked (timing only), trying again\n"); Sleep(400); busy = t.cmd(C_TP_SLEEP) && refused(snapshot(t.S), "thread-pool worker inside a work item"); }
  CHECK(busy && t.advancing());
  t.S.o.retries = 40;
  Sleep(400);
  CHECK(t.cmd(C_TP_SLEEP));
  Result p = snapshot(t.S); p.print();
  CHECK(ok(p) && p.stat("freezeAttempts") > 1 && t.advancing());
  // while the snapshot is held, each worker factory's minimum is its thread count: idle workers do not end (docs/270 §25)
  CHECK(p.stat("poolFactoriesHeld") >= 1 && p.stat("poolWorkersHeld") >= 1);
  ULONG mn = 0, tot = 0, held = 0, orig = 0;
  HANDLE f = t.S.s.poolMin.empty() ? nullptr : t.S.s.poolMin[0].first;
  CHECK(f && poolCounts(f, mn, tot) && mn == tot && tot >= 1);
  HANDLE f2 = nullptr;
  CHECK(DuplicateHandle(GetCurrentProcess(), f, GetCurrentProcess(), &f2, 0, FALSE, DUPLICATE_SAME_ACCESS));
  held = mn; orig = t.S.s.poolMin[0].second;
  freeSnap(t.S.s);  // dropping the snapshot puts the minimum back
  CHECK(poolCounts(f2, mn, tot) && mn == orig && held > orig);
  CloseHandle(f2);
}
static void caseKeepalive(const char* exe) {  // ts3native's [Rewind] keepalive and the settle command (docs/270 §32)
  Toy t; if (!t.start(exe, "")) return;
  CHECK(t.cmd(C_WSA_KEEP) && ok(snapshot(t.S)));
  const TS* a = nullptr;
  for (auto& o : t.S.s.threads) { const View* v = viewAt(t.S.s.views, o.start); if (v && baseName(v->file) == "mswsock.dll") a = &o; }
  // SockAsyncThread holding the select's reference waits in NtRemoveIoCompletion with no timeout (5th argument NULL),
  // so it never reaches its 300 s idle end
  CHECK(a && a->kernel && a->name == "NtRemoveIoCompletion" && a->sig[11] == 0);
  CHECK(ok(rewind(t.S, false)) && t.audit());
  Result r = settle(t.S, 5, "nosuch.dll");  // no such threads: returns at once
  CHECK(r.stat("settleLeft") == 0 && r.stat("settleMs") < 1000);
  r = settle(t.S, 1, "mswsock.dll");  // still there: waits its time, names them, the target runs on
  CHECK(r.stat("settleLeft") >= 1 && r.stat("settleMs") >= 1000 && !r.notes.empty() && t.advancing());
  // busy (docs/270 §36): the toy's own threads are not in combase's idle wait, so each counts, is named, and the target
  // runs on after the short suspends; the idle-wait test itself on the two combase shapes (WorkerLoop / ROID ping loop)
  r = settle(t.S, 5, "nosuch.dll", true);
  CHECK(r.stat("settleLeft") == 0 && r.stat("settleMs") < 1000);
  r = settle(t.S, 1, "rewind-toy.exe", true);
  CHECK(r.stat("settleLeft") >= 1 && r.stat("settleMs") >= 1000 && r.notes.size() == 1 && r.notes[0].find("idle wait") != std::string::npos && r.stat("settlePing") == 0 && t.advancing());
  TS idle; idle.kernel = true; idle.name = "NtWaitForMultipleObjects"; idle.sig[7] = 2; idle.sig[10] = 1;
  TS roid = idle; roid.sig[7] = 1; roid.sig[10] = 0;
  TS other = idle; other.name = "NtWaitForSingleObject";
  CHECK(comIdleWait(idle) && !comIdleWait(roid) && !comIdleWait(other));
  CHECK(comPingWait(roid) && !comPingWait(idle) && !comPingWait(other) && comWaitShape(roid).find("ping loop") != std::string::npos && comWaitShape(idle).find("ping loop") == std::string::npos);
  // gone (docs/270 §36): no forbidden module returns at once; one that stays (the toy's own image) refuses after its time,
  // names the module, changes nothing
  r = gone(t.S, 5);
  CHECK(r.code == 0 && r.stat("goneMs") < 1000);
  auto forbid = t.S.o.forbid; t.S.o.forbid = {"rewind-toy"};
  r = gone(t.S, 1);
  CHECK(r.code == 2 && r.stat("goneMs") >= 1000 && r.why.size() == 1 && r.why[0].find("rewind-toy.exe is still loaded") != std::string::npos && t.advancing());
  t.S.o.forbid = forbid;
}
static void caseMemory(const char* exe) {  // stack growth, protection changes, patched code, kernel object states
  Toy t; if (!t.start(exe, "")) return;
  CHECK(ok(snapshot(t.S)));
  CHECK(t.cmd(C_STACK) && t.cmd(C_PROTECT) && t.cmd(C_PATCH));
  Result r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("decommitted") >= 1 && t.audit());
  CHECK(t.cmd(C_STACK) && t.advancing());
  CHECK(t.cmd(C_SYNC_DRAIN));
  r = rewind(t.S, false);
  CHECK(ok(r) && r.stat("semaphoresReset") == 1 && r.stat("eventsReset") == 1 && t.audit());
  CHECK(t.cmd(C_SYNC_UP) && ok(rewind(t.S, false)) && t.audit());
  CHECK(t.cmd(C_MUTEX));
  CHECK(refused(rewind(t.S, false), "changed owner") && t.advancing());
  CHECK(t.cmd(C_MAPNEW));  // --plan-only: lists the work, changes nothing
  t.S.o.allowGui = true;
  Result p1 = rewind(t.S, true), p2 = rewind(t.S, true);
  CHECK(p1.code == 2 && p1.stat("viewsUnmapped") == 2 && p2.stat("viewsUnmapped") == 2);
}
static void caseRefusals(const char* exe) {  // states no snapshot is taken in
  { Toy t; if (!t.start(exe, "nopark")) return;
    t.S.o.quiesceMs = 300;
    CHECK(refused(snapshot(t.S), "passed its park point") && t.advancing()); }
  { Toy t; if (!t.start(exe, "nocoop")) return;
    CHECK(refused(snapshot(t.S), "no cooperation block") && t.advancing());
    t.S.o.coop = false;  // the caller vouches for a quiet target: the busy thread is caught wherever it is
    CHECK(ok(snapshot(t.S)));
    Sleep(100);
    Result r = rewind(t.S, false);
    CHECK(ok(r) && r.stat("threadsSet") >= 1 && t.advancing() && t.audit()); }
  { Toy t; if (!t.start(exe, "audioflag")) return;
    CHECK(refused(snapshot(t.S), "open sound device") && t.advancing()); }
  { Toy t; if (!t.start(exe, "audio")) return;
    if (t.state().audioOpen) {
      CHECK(refused(snapshot(t.S), "sound module") && t.advancing());
      t.S.o.allowAudio = true;  // the sound stack also shares memory with the audio service: found as a shared view, left alone
      Result a = snapshot(t.S); a.print();
      CHECK(ok(a) && a.stat("viewsForeign") >= 1 && !a.notes.empty() && t.advancing());
      bool namedAudiodg = false;  // a holder named audiodg.exe (opened or from the handle table) must make it an audio view: no skip then
      for (auto& n : a.notes) namedAudiodg |= n.find("audiodg.exe pid") != std::string::npos;
      CHECK(!namedAudiodg || !t.S.s.audioViews.empty());
      // the holder the tool cannot open is named from the system handle table when it shows object addresses: audiodg.exe,
      // the audio engine. A change there (the engine moving its stream) does not stop the rewind under --allow-audio.
      if (!t.S.s.audioViews.empty()) {
        // The sound stack's idle pool worker runs work items between snapshot and rewind (more of them on a loaded machine);
        // its esi then differs for good and the rewind refuses (code 2, a thread wait differs): environment, not the view
        // check under test. Snapshot, change, rewind again, bounded; any other refusal or result still fails.
        t.S.o.reapWorkers = true;  // the sound stack starts idle pool workers of its own after the snapshot now and then
        Result r; unsigned char x = 0;
        for (int attempt = 0; attempt < 6; ++attempt) {
          if (attempt) { r = snapshot(t.S); if (r.code) continue; }
          ULONG_PTR av = *t.S.s.audioViews.begin();
          CHECK(ReadProcessMemory(t.S.p, (void*)av, &x, 1, nullptr));
          x ^= 0x5A;
          CHECK(WriteProcessMemory(t.S.p, (void*)av, &x, 1, nullptr));
          r = rewind(t.S, false);
          bool wait = r.code == 2 && !r.why.empty() && r.why[0].find("differs:") != std::string::npos;
          if (!wait) break;
          printf("  retry: pool worker moved on under load (attempt %d)\n", attempt + 1);
        }
        CHECK(ok(r) && r.stat("viewsAudioMoved") == 1 && t.advancing());
        t.S.o.allowAudio = false;  // without it, the same change (still there: the view is not put back) refuses before any change
        CHECK(refused(rewind(t.S, false), "changed since the snapshot"));
      } else printf("  skip: audio view holder not named (system handle table hides object addresses)\n");
    } else printf("  skip: no sound device to open\n"); }
  { Toy t; if (!t.start(exe, "extshare")) return;
    HANDLE m = OpenFileMappingA(FILE_MAP_READ, FALSE, fmt("Local\\rewind-toy-ext-%lu", t.S.pid).c_str());
    volatile unsigned char* v = m ? (unsigned char*)MapViewOfFile(m, FILE_MAP_READ, 0, 0, 0) : nullptr;
    CHECK(v && v[0] == 1);
    // held only by the target (and this host, which is the tool): the target's own memory, restored like the rest
    Result a = snapshot(t.S); a.print();
    CHECK(ok(a) && a.stat("viewsSharedSelf") == 1 && a.stat("viewsForeign") == 0 && a.notes.empty());
    // a second process holds it: left alone at a rewind, which goes on only while its bytes are as at the snapshot
    STARTUPINFOA si{sizeof si}; PROCESS_INFORMATION pi{};
    std::string peer = fmt("\"%s\" nocoop", exe);
    CHECK(CreateProcessA(nullptr, peer.data(), nullptr, nullptr, FALSE, CREATE_SUSPENDED | CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi) != 0);
    HANDLE inPeer = nullptr;
    CHECK(pi.hProcess && DuplicateHandle(GetCurrentProcess(), m, pi.hProcess, &inPeer, 0, FALSE, DUPLICATE_SAME_ACCESS));
    a = snapshot(t.S); a.print();
    CHECK(ok(a) && a.stat("viewsForeign") == 1 && !a.notes.empty() && a.notes[0].find(fmt("rewind-toy.exe pid %lu x1", pi.dwProcessId)) != std::string::npos);
    Result b = rewind(t.S, false);
    CHECK(ok(b) && b.stat("viewsForeignSame") >= 1 && b.stat("hashEqual") == 1 && t.advancing() && t.audit());
    HANDLE mw = OpenFileMappingA(FILE_MAP_WRITE, FALSE, fmt("Local\\rewind-toy-ext-%lu", t.S.pid).c_str());
    unsigned char* w = mw ? (unsigned char*)MapViewOfFile(mw, FILE_MAP_WRITE, 0, 0, 0) : nullptr;
    CHECK(w != nullptr);
    if (w) w[0] = 2;  // the other side writes: the rewind refuses before any change
    b = rewind(t.S, false); b.print();
    CHECK(refused(b, "changed since the snapshot and is not put back") && b.why[0].find("rewind-toy-ext-") != std::string::npos && t.advancing() && v[0] == 2);
    if (w) UnmapViewOfFile(w);
    if (mw) CloseHandle(mw);
    t.S.o.allowShared = true;  // the old switch: restored with the rest
    CHECK(ok(snapshot(t.S)));
    if (pi.hProcess) { TerminateProcess(pi.hProcess, 0); CloseHandle(pi.hProcess); CloseHandle(pi.hThread); }
    if (v) UnmapViewOfFile((void*)v);
    if (m) CloseHandle(m); }
  { Toy t; if (!t.start(exe, "")) return;  // bridge protocol on the fake bridge client: snapshot = op 1, rewind = op 3 (plan) then op 2
    CHECK(t.cmd(C_BRIDGE_ON));
    Result a = snapshot(t.S);
    CHECK(ok(a) && a.stat("bridgeKept") == 1);
    Sleep(100);
    Result b = rewind(t.S, false);
    CHECK(ok(b) && b.stat("bridgeKept") == 3 && b.stat("bridgeRewound") == 1 && b.stat("hashEqual") == 1 && t.advancing());
    CHECK(t.cmd(C_BRIDGE_REFUSE));
    CHECK(refused(rewind(t.S, false), "bridge server") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // a GPU driver module in the target: the device is not rewound
    t.S.o.gpu = {"winmm"};
    CHECK(refused(snapshot(t.S), "GPU device") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;
    t.S.o.forbid = {"winmm"};
    CHECK(refused(snapshot(t.S), "is loaded") && t.advancing());
    t.S.o.planOnly = true;  // --plan-only: the refused snapshot stays, so plans can still be listed; a real rewind cannot run
    CHECK(refused(snapshot(t.S), "is loaded") && t.S.s.have && refused(rewind(t.S, true), "is loaded") && refused(rewind(t.S, false), "no memory copy")); }
  { Toy t; if (!t.start(exe, "")) return;  // without the clock fix the toy sees the jump: the detector works
    t.S.o.timeFix = false;
    CHECK(ok(snapshot(t.S)));
    Sleep(900);
    CHECK(ok(rewind(t.S, false)));
    Sleep(100);
    CHECK(t.state().timeJumps >= 1); }
}
// Threads parked in a wait for another process (docs/270 §14): the pipe server in ConnectNamedPipe and the waiter in
// WaitForSingleObject are left alone; a pipe server that moved on is refused; a thread with live AVX state is put back whole.
static void caseParked(const char* exe) {
  { Toy t; if (!t.start(exe, "")) return;
    uint32_t c0 = t.state().pipeConns;
    Result s = snapshot(t.S); s.print();
    CHECK(ok(s) && s.stat("threadsParked") == 1 && s.stat("threadsWaiting") >= 4);
    Sleep(100);
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("threadsLeft") >= 2 && r.stat("hashEqual") == 1 && t.advancing() && t.audit());
    CHECK(t.cmd(C_PIPE_CONNECT) && t.state().pipeConns == c0 + 1);  // the server took a client and now sits in ReadFile
    t.S.o.retries = 3;
    CHECK(refused(rewind(t.S, false), "left the NtFsControlFile wait") && t.advancing());
    Result n = snapshot(t.S);  // a server inside ReadFile is not a parked wait: refused, with who and where
    CHECK(refused(n, "is inside NtReadFile") && n.why[0].find("rewind-toy") != std::string::npos && n.why[0].find("start rewind-toy.exe+") != std::string::npos);
    printf("  refusal: %s\n", n.why.empty() ? "" : n.why[0].c_str());
    t.S.o.gpu = {"winmm"};  // the module guard runs before the thread checks: its reason alone, nothing frozen (refuse-gpu)
    Result g = snapshot(t.S);
    CHECK(refused(g, "GPU device") && g.why.size() == 1 && g.ms.empty() && t.advancing());
    t.S.o.gpu = Opt().gpu;
    CHECK(t.cmd(C_PIPE_DONE) && ok(snapshot(t.S)));  // back in its listen at the same place: snapshot and rewind work again
    CHECK(t.cmd(C_PIPE_CONNECT) && t.cmd(C_PIPE_DONE) && t.state().pipeConns == c0 + 2);
    r = rewind(t.S, false);  // same call, same context, same handle after a whole connection: left alone
    CHECK(ok(r) && t.state().pipeConns == c0 + 1 && t.advancing() && t.audit());
    CHECK(t.cmd(C_PIPE_CONNECT) && t.state().pipeConns == c0 + 2 && t.cmd(C_PIPE_DONE) && t.audit()); }  // the pipe still works
  { Toy t; if (!t.start(exe, "avx")) return;
    t.S.o.coop = false; t.S.o.retries = 5;
    Result s = snapshot(t.S);
    CHECK(ok(s) && s.stat("threadsXState") >= 1);
    for (int i = 0; i < 3; ++i) {
      Sleep(100);
      uint32_t tick = t.state().tick;
      Result r = rewind(t.S, false);
      if (i == 0) r.print();
      CHECK(ok(r) && t.state().tick < tick);
    }
    Sleep(200);
    CHECK(t.alive() && t.state().bad == 0); }
}
// Write watch (docs/270 §15): the toy GC reads and resets dirty bits; after a rewind every write-watch page must report
// dirty again (a superset), else the GC misses the page written before the snapshot. Owner guard: an unknown importer.
static void caseWriteWatch(const char* exe) {
  for (int redirty = 1; redirty >= 0; --redirty) {
    Toy t; if (!t.start(exe, "")) return;
    t.S.o.wwRedirty = redirty != 0;
    CHECK(t.cmd(C_WW_DIRTY));        // page 3 written, the GC has not seen it yet
    Result s = snapshot(t.S);
    CHECK(ok(s) && s.stat("writeWatchAllocs") >= 1);
    CHECK(t.cmd(C_GC) && t.audit()); // the GC takes page 3 and resets the bits
    Result r = rewind(t.S, false);   // the heap is unchanged since the snapshot: no page of it is written back
    if (redirty) r.print();
    CHECK(ok(r) && (!redirty || (r.stat("writeWatchPages") == 16 && r.stat("writeWatchProbe") == 1)));
    CHECK(t.cmd(C_GC));
    if (redirty) CHECK(t.audit() && t.state().gcRuns >= 1);
    else CHECK((t.state().bad & B_GC) != 0);  // control: without re-dirtying the GC keeps a stale copy of page 3
  }
  Toy t; if (!t.start(exe, "")) return;
  t.S.o.wwOwners = {"kernel32.dll", "kernelbase.dll", "ntdll.dll"};
  CHECK(refused(snapshot(t.S), "rewind-toy.exe imports GetWriteWatch") && t.advancing());
}
// Waits left and taken up again (docs/270 §16): a worker that woke and went back into the same wait, and threads made
// after the snapshot that sit in a wait.
static void caseRearm(const char* exe) {
  { Toy t; if (!t.start(exe, "")) return;
    CHECK(ok(snapshot(t.S)));
    uint32_t r0 = t.state().rearms[0];
    CHECK(t.cmd(C_REARM) && t.state().rearms[0] == r0 + 1);  // woke, back in the same wait; the word above its arguments changed
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("threadsRearmed") >= 1 && t.state().rearms[0] == r0 && t.audit());
    CHECK(t.cmd(C_REARM) && t.state().rearms[0] == r0 + 1 && t.state().bad == 0);  // wakes from the left wait, consistent
    CHECK(ok(snapshot(t.S)) && t.cmd(C_THREAD_NEW));
    CHECK(refused(rewind(t.S, false), "ends threads in a wait") && t.advancing());
    t.S.o.reapWorkers = true;
    r = rewind(t.S, false);
    CHECK(ok(r) && r.stat("workersReaped") == 1 && t.advancing() && t.audit()); }
  { Toy t; if (!t.start(exe, "rearmdead")) return;  // esi differs but is overwritten right after the return: left
    CHECK(ok(snapshot(t.S)));
    uint32_t r1 = t.state().rearms[1];
    CHECK(t.cmd(C_REARM) && t.state().rearms[1] == r1 + 1);
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("threadsDeadRegs") >= 1 && t.state().rearms[1] == r1);
    CHECK(t.cmd(C_REARM) && t.state().rearms[1] == r1 + 1 && t.state().bad == 0 && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // condition-variable waiter at another depth: snapshot context, then alerted
    CHECK(ok(snapshot(t.S)));
    uint32_t a0 = t.state().addrRuns;
    CHECK(t.cmd(C_ADDR_A) && t.state().addrRuns == a0 + 1);  // now waits on B, one frame deeper
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("threadsRealerted") == 1 && t.state().addrRuns == a0);
    Sleep(100);
    CHECK(t.cmd(C_ADDR_A) && t.state().addrRuns == a0 + 1);  // back in the snapshot's wait on A: the waker finds it there
    CHECK(t.cmd(C_ADDR_B) && t.cmd(C_ADDR_A) && t.state().addrRuns == a0 + 2 && t.advancing() && t.audit()); }
  Toy t; if (!t.start(exe, "rearmreg")) return;
  CHECK(ok(snapshot(t.S)) && t.cmd(C_REARM));
  t.S.o.retries = 3;
  Result r = rewind(t.S, false);
  CHECK(refused(r, "differs: ebx") && r.why[0].find("returns to rewind-toy.exe+") != std::string::npos && t.advancing());
}
// Busy threads (docs/270 §18): a worker at its shallow wait at the snapshot that later sits mostly in a deeper wait. The
// catch polls it alone until it is back in the snapshot's wait, holds it, and freezes the rest around it.
static void caseCatch(const char* exe) {
  { Toy t; if (!t.start(exe, "")) return;  // no gap: never back at the shallow wait; the catch gives up, nothing changed
    CHECK(ok(snapshot(t.S)));
    const uint32_t bs = t.state().busyRuns;  // at the snapshot: an exact rewind comes back to this count, not to b0
    CHECK(t.cmd(C_BUSY_NOGAP));
    t.S.o.retries = 3; t.S.o.catchMs = 500;
    uint32_t b0 = t.state().busyRuns;
    Result r = rewind(t.S, false); r.print();
    // the shallow wait still shows up for a few us now and then; when the catch hits one, the rewind is exact instead
    if (ok(r)) CHECK(r.stat("threadsCaught") >= 1 && t.state().busyRuns == bs && t.audit() && t.advancing());
    else {
      CHECK(refused(r, "differs: esp") && r.stat("catchPolls") > 0 && r.stat("threadsCaught") == 0);
      CHECK(t.state().busyRuns > b0 && t.advancing() && t.state().bad == 0);
    } }
  Toy t; if (!t.start(exe, "")) return;  // ~300 us gap per pulse: caught there
  CHECK(ok(snapshot(t.S)));
  uint32_t b0 = t.state().busyRuns;
  CHECK(t.cmd(C_BUSY_GAP) && t.state().busyRuns > b0);
  t.S.o.retries = 3;  // a lucky first freeze needs no catch
  Result r = rewind(t.S, false); r.print();
  CHECK(ok(r) && (r.stat("threadsCaught") >= 1 || r.stat("freezeAttempts") == 1) && t.state().busy == 0 && t.state().busyRuns == b0 && t.audit());
  Sleep(100);
  CHECK(t.state().busyRuns == b0 && t.cmd(C_BUSY_GAP) && t.state().busyRuns > b0 && t.state().bad == 0 && t.advancing());
}
// ts3native [Rewind] Park (docs/270 §19): the busy worker of the no-gap case above, but the target publishes the park
// block: the worker comes back to its idle wait before the freeze, no catch needed.
static void caseWorkerPark(const char* exe) {
  Toy t; if (!t.start(exe, "ts3npark")) return;
  CHECK(ok(snapshot(t.S)));
  uint32_t b0 = t.state().busyRuns;
  CHECK(t.cmd(C_BUSY_NOGAP) && t.state().busyRuns > b0);
  t.S.o.retries = 3; t.S.o.catchMs = 0;
  Result r = rewind(t.S, false); r.print();
  CHECK(ok(r) && r.stat("workerParked") == 1 && t.state().busyRuns == b0 && t.audit());
  CHECK(t.cmd(C_BUSY_NOGAP) && t.state().busyRuns > b0 && t.state().bad == 0 && t.advancing());  // unparked: works again
  // --no-coop (the game smoke jobs): the worker is parked all the same, at the snapshot and at the plan
  t.S.o.coop = false;
  Result a = snapshot(t.S);
  CHECK(ok(a) && a.stat("workerParked") == 1);
  uint32_t b1 = t.state().busyRuns;
  CHECK(t.cmd(C_BUSY_NOGAP) && t.state().busyRuns > b1);
  r = rewind(t.S, true); r.print();
  CHECK(ok(r) && r.stat("workerParked") == 1 && r.stat("catchPolls") == 0 && t.advancing());
}
// Run by caseWatchdog in a second host: freezes the toy, marks the phase, and dies without cleaning up.
static int crashtest(DWORD pid, int phase) {
  Sess S;
  if (!attach(S, pid)) return 1;
  if (!freeze(S)) return 1;
  guard->phase = phase;
  TerminateProcess(GetCurrentProcess(), 99);
  return 0;
}
static void caseWatchdog(const char* exe) {
  for (int phase = 1; phase <= 2; ++phase) {
    Toy t; if (!t.start(exe, "")) return;
    char self[MAX_PATH]; GetModuleFileNameA(nullptr, self, MAX_PATH);
    std::string cmd = fmt("\"%s\" crashtest %lu %d", self, t.S.pid, phase);
    // the second host exits 99 once it froze the toy and died; 1 = attach or freeze did not go through (a thread starting
    // or ending mid-freeze): tried again, or the toy is never touched and the check below fails for the wrong reason
    DWORD code = 0;
    for (int tries = 0; tries < 3 && code != 99; ++tries) {
      STARTUPINFOA si{sizeof si}; PROCESS_INFORMATION pi{};
      CHECK(CreateProcessA(nullptr, cmd.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi) != 0);
      WaitForSingleObject(pi.hProcess, 10000);
      GetExitCodeProcess(pi.hProcess, &code);
      CloseHandle(pi.hThread); CloseHandle(pi.hProcess);
      if (code != 99) printf("  note: crashtest host exit %lu (try %d)\n", code, tries + 1);
    }
    CHECK(code == 99);
    // the watchdog acts when it sees the host gone; it may be slow to get the CPU on a busy machine: wait up to 5 s
    bool done = false;
    for (int i = 0; i < 50 && !done; ++i, Sleep(100)) done = phase == 1 ? t.advancing() : !t.alive();
    CHECK(done);  // phase 1: host died with the target only suspended: resumed; phase 2: host died mid-rewind: target ended
  }
}

// Restore timing at about the game's sizes (docs/270 §26): 340 MB of private pages changed, a 380 MB write-watch heap.
// Only when named (build.cmd speed): the toy takes 1.3 GB.
static void caseSpeed(const char* exe) {
  Toy t; if (!t.start(exe, "big")) return;
  ToyState st = t.state();
  CHECK(st.bigPriv && st.bigWW);
  Result a = snapshot(t.S); a.print();
  CHECK(ok(a));
  std::vector<unsigned char> one(1);
  // one byte in every second page: 87040 separate page runs, as the game's 86802 changed pages
  for (uint32_t i = 0; i < (340u << 8); ++i) {
    one[0] = (unsigned char)(i % 255 + 1);  // never the page's 0 at +8
    wvm(t.S.p, st.bigPriv + i * 8192 + 8, one.data(), 1);
  }
  Result r = rewind(t.S, false); r.print();
  CHECK(ok(r) && r.stat("pagesWritten") >= 87040 && r.stat("hashEqual") == 1 && t.audit());
  // a second and third rewind to the same snapshot (docs/270 §26)
  for (int k = 0; k < 2; ++k) {
    Sleep(200);
    wvm(t.S.p, st.bigPriv + 8, one.data(), 1);
    Result q = rewind(t.S, false);
    CHECK(ok(q) && q.stat("hashEqual") == 1 && t.advancing() && t.audit());
  }
}
static void caseGui(const char* exe) {  // window-system objects (docs/270 §45): additions are orphans within a budget, a snapshot object gone is refused
  { Toy t; if (!t.start(exe, "")) return;
    Result s = snapshot(t.S);
    CHECK(ok(s) && s.stat("gdiExact") == 1);  // the GDI handle table adds up to GetGuiResources on this Windows build
    CHECK(t.cmd(C_GUI) && t.cmd(C_GDI_NEW));
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("windowAdded") >= 1 && r.stat("GDIAdded") >= 1 && r.stat("windowGone") == 0 && r.stat("GDIGone") == 0 && t.audit());
    double was = r.stat("windowAdded") + r.stat("GDIAdded");
    r = rewind(t.S, false);  // nothing new: the first rewind's orphans still count against the budget
    CHECK(ok(r) && r.stat("windowAdded") + r.stat("GDIAdded") >= was && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // an object of the snapshot destroyed: restored memory would hold a dead handle
    CHECK(t.cmd(C_GUI) && t.cmd(C_GDI_NEW) && ok(snapshot(t.S)) && t.cmd(C_GUI_DEL));
    CHECK(refused(rewind(t.S, false), "window handle(s) of the snapshot gone") && t.advancing());
    CHECK(ok(snapshot(t.S)) && t.cmd(C_GDI_DEL));
    CHECK(refused(rewind(t.S, false), "GDI handle(s) of the snapshot gone") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // past the budget
    t.S.o.gdiBudget = 0; t.S.o.userBudget = 0;
    CHECK(ok(snapshot(t.S)) && t.cmd(C_GUI));
    CHECK(refused(rewind(t.S, false), "window handle(s) added since the snapshot") && t.advancing());
    t.S.o.userBudget = 500;
    CHECK(t.cmd(C_GDI_NEW) && refused(rewind(t.S, false), "GDI handle(s) added since the snapshot") && t.advancing());
    t.S.o.allowGui = true;
    CHECK(ok(rewind(t.S, false)) && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // count-only objects (docs/270 §47): an icon's GDI bitmaps are not named as the target's
    CHECK(t.cmd(C_ICON_NEW));
    Result s = snapshot(t.S);
    CHECK(ok(s) && s.stat("gdiExact") == 1 && s.stat("gdiOther") >= 1);  // the walk names a subset, the rest is counted
    CHECK(t.cmd(C_ICON_NEW));  // growth since the snapshot: allowed within the budget
    Result r = rewind(t.S, false); r.print();
    CHECK(ok(r) && r.stat("USEROtherGrowth") >= 1 && r.stat("GDIOtherGrowth") >= 1 && t.audit());
    CHECK(ok(snapshot(t.S)) && t.cmd(C_ICON_DEL));  // an object of the snapshot gone: fewer than at the snapshot
    CHECK(refused(rewind(t.S, false), "other USER objects") && t.advancing());
    t.S.o.userBudget = 0;  // the first snapshot's rewind left one icon: carried into the budget
    CHECK(ok(snapshot(t.S)) && refused(rewind(t.S, false), "count-only) over this process's rewinds, past the budget") && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // a first brush: win32k allocates its attribute memory after the snapshot
    CHECK(ok(snapshot(t.S)) && t.cmd(C_BRUSH_NEW));
    CHECK(refused(rewind(t.S, false), "is held by the kernel") && t.advancing()); }
}
static void caseMulti(const char* exe) {  // several snapshots in one session (docs/270 §49)
  const uint32_t N = 1000;
  DWORD gpid = 0;
  { Toy t; if (!t.start(exe, "")) return;  // a world load after the snapshot empties EA's CurrentGame.sims3 (two-world run 3,
    // 12-06): --game-folder keeps the folder with each snapshot and puts it back, so the world file it held reopens by name.
    // The game's order: snapshot a, world switch, snapshot b, rewind to a from the shelf, rewind to b.
    gpid = t.pi.dwProcessId;
    t.S.o.gameFolder = true;
    CHECK(t.cmd(C_GAME_OPEN));
    CHECK(ok(snapshotAs(t.S, "a")) && t.S.s.gameFiles.size() == 1);
    CHECK(t.cmd(C_GAME_SWAP) && t.audit());
    CHECK(ok(snapshotAs(t.S, "b")) && t.S.s.gameFiles.size() == 1);
    char d[MAX_PATH], p[MAX_PATH]; GetTempPathA(MAX_PATH, d);
    auto has = [&](const char* n) { sprintf_s(p, "%srewind-toy-%lu-g\\CurrentGame.sims3\\%s", d, gpid, n); return GetFileAttributesA(p) != INVALID_FILE_ATTRIBUTES; };
    for (const char* id : {"a", "b"}) {
      Result r = rewindTo(t.S, id, false); r.print();
      CHECK(ok(r) && r.stat("gameFilesDeleted") == 1 && r.stat("gameFilesWritten") == 1 && r.stat("filesReopened") >= 1 && t.advancing() && t.audit());
      CHECK(has(*id == 'a' ? "a.package" : "b.package") && !has(*id == 'a' ? "b.package" : "a.package"));  // only that world's file
    }
    t.S.o.gameFolder = false;  // without it: refused before any change, as in the game
    Result r = rewindTo(t.S, "a", false);
    CHECK(r.code == 2 && !r.why.empty() && r.why[0].find("cannot be reopened by name (status c0000034)") != std::string::npos && t.advancing() && t.audit()); }
  DWORD gpid2 = 0;
  { Toy t; if (!t.start(exe, "")) return;  // a file held across the snapshot read-write, not shared for writing, written after it
    // (two-world run 6, 12-06: TravelDB.package, `cannot write ... (error 32)` after the first changes, game ended): the plan
    // finds it different and the rewind writes it back through the toy's own handle
    gpid2 = t.pi.dwProcessId;
    t.S.o.gameFolder = true;
    CHECK(t.cmd(C_GAME_HOLDW) && ok(snapshotAs(t.S, "a")) && t.cmd(C_GAME_WRITEW) && t.audit());
    Result r = rewindTo(t.S, "a", false); r.print();
    CHECK(ok(r) && r.stat("gameFilesWrittenVia") == 1 && r.stat("gameFilesWritten") == 0 && t.advancing() && t.audit());
    Result r2 = rewindTo(t.S, "a", false);  // the same bytes again: nothing written
    CHECK(ok(r2) && r2.stat("gameFilesWrittenVia") == 0 && r2.stat("gameFilesWritten") == 0 && t.audit()); }
  for (uint32_t mb : {32u, 64u}) { Toy t; if (!t.start(exe, "")) return;  // a kept thread's stack where the target's memory goes
    // back (two-world run 4, 12-06: `cannot reserve ... again: error 487`, game ended): the stacks are released while the thread is
    // kept (run 5 refused here), and the rewind to b puts them back. The thread waits on its own handle array with a timeout on its
    // stack, so the plan of the rewind to b reads them from the saved bytes. After `drop b` the thread is reaped, and the kernel
    // must not free its old stack range, which holds a's 64 MB then. 32 MB: the 64 MB reserved again; 64 MB: same base, another allocation
    t.S.o.reapWorkers = true;
    if (mb == 32) CHECK(t.cmd(C_BRIDGE_V2));  // a bridge client: the plan runs twice, its counts must not (run 8: 12 stacks for 5 threads;
                                              // keptWaitsBack 4 below without it; stacksReleased is 1 or 2, by where the 64-bit stack lands)
    CHECK(t.cmd(C_HOLE) && ok(snapshotAs(t.S, "a")));
    wr<uint32_t>(t.S.p, t.st + offsetof(ToyState, holeStackMB), mb);
    CHECK(t.cmd(C_HOLE_THREAD));
    if (!t.state().holeTaken) printf("  note: the new thread's %u MB stack did not take the freed 64 MB; overlap case not run\n", mb);
    else {
      CHECK(ok(snapshotAs(t.S, "b")));
      for (const char* id : {"a", "b", "a"}) {
        Result r = rewindTo(t.S, id, false); r.print();
        CHECK(ok(r) && t.advancing() && t.audit() && (*id == 'a' ? r.stat("stacksReleased") >= 1 && r.stat("stacksReleased") <= 2 && r.stat("threadsKept") == 1 && t.state().hole != 0
                                                                 : r.stat("threadsBack") == 1 && r.stat("keptWaitsBack") == 2));
      }
      CHECK(ok(dropAs(t.S, "b")));
      Result r2 = rewindTo(t.S, "a", false); r2.print();
      CHECK(ok(r2) && r2.stat("workersReaped") == 1 && t.advancing() && t.audit() && t.state().hole != 0);
    } }
  { Toy t; if (!t.start(exe, "")) return;  // the same block made again with another allocation protection (two-world run 10,
    // 12-06: a 256 KB block 4 -> 40 at one base; the plan took it for the snapshot's, the verify found the map changed, code 3)
    CHECK(t.cmd(C_HOLE) && ok(snapshotAs(t.S, "a")) && t.cmd(C_HOLE_RWX) && t.state().hole != 0);
    Result r = rewindTo(t.S, "a", false); r.print();
    MEMORY_BASIC_INFORMATION m{};
    CHECK(ok(r) && t.advancing() && t.audit() && VirtualQueryEx(t.S.p, (void*)(ULONG_PTR)t.state().hole, &m, sizeof m) && m.AllocationProtect == PAGE_READWRITE); }
  for (ToyCmd gcmd : {C_HOLE_GUARD, C_HOLE_GUARD2}) { Toy t; if (!t.start(exe, "")) return;  // a write-watch block of the
    // snapshot where a guard page is now (one-world run 9, 12-06: a stack's guard page in b's write-watch range, the probe
    // refused): the block is made again with write watch. Same extent: the plan must not take the new block for the snapshot's
    CHECK(t.cmd(C_HOLE_WW) && ok(snapshotAs(t.S, "a")) && t.cmd(gcmd) && t.state().hole != 0);
    Result r = rewindTo(t.S, "a", false); r.print();
    CHECK(ok(r) && t.advancing() && t.audit() && r.stat("allocsFreed") >= 1 && wwDirty(t.S.p, t.state().hole, 1 << 20) >= 1); }
  {  // the toy's folder
    char d[MAX_PATH], p[MAX_PATH]; GetTempPathA(MAX_PATH, d);
    for (DWORD id : {gpid, gpid2}) {
      for (const char* n : {"a.package", "b.package", "c.package"}) { sprintf_s(p, "%srewind-toy-%lu-g\\CurrentGame.sims3\\%s", d, id, n); DeleteFileA(p); }
      sprintf_s(p, "%srewind-toy-%lu-g\\CurrentGame.sims3", d, id); RemoveDirectoryA(p);
      sprintf_s(p, "%srewind-toy-%lu-g", d, id); RemoveDirectoryA(p);
    } }
  { Toy t; if (!t.start(exe, "")) return;  // a kept thread waits on a handle made after the first snapshot: the rewind to it closes
    // the handle, the rewind to the second puts it back as the object the thread still waits on (game run 5, 12-06: 5 Apex workers)
    t.S.o.reapWorkers = true;
    CHECK(ok(snapshotAs(t.S, "a")) && t.cmd(C_THREAD_WAIT_NEW) && ok(snapshotAs(t.S, "b")));
    Result ra = rewindTo(t.S, "a", false);
    CHECK(ok(ra) && ra.stat("threadsKept") == 1 && t.S.keptWaits.size() == 1 && t.advancing() && t.audit());
    Result rb = rewindTo(t.S, "b", false); rb.print();
    CHECK(ok(rb) && rb.stat("keptWaitsBack") == 1 && rb.stat("threadsBack") == 1 && t.S.keptWaits.empty() && t.advancing() && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // views made between two snapshots (one without a section handle): the rewind to the
    // first leaves them mapped, the rewind to the second finds them (game run 6, 12-06: 3 views refused the rewind to b)
    CHECK(ok(snapshotAs(t.S, "a")) && t.cmd(C_MAPNEW) && ok(snapshotAs(t.S, "b")));
    Result ra = rewindTo(t.S, "a", false); ra.print();
    CHECK(ok(ra) && ra.stat("viewsKept") == 2 && t.advancing() && t.audit());
    Result rb = rewindTo(t.S, "b", false); rb.print();
    CHECK(ok(rb) && rb.stat("viewsKept") == 0 && t.advancing() && t.audit());
    CHECK(ok(dropAs(t.S, "b")));
    Result rx = rewindTo(t.S, "a", false);  // no held snapshot has them: unmapped, as with one snapshot
    CHECK(ok(rx) && rx.stat("viewsKept") == 0 && t.advancing() && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // a thread made between two snapshots: kept by the rewind to the first, back at the second's
    t.S.o.reapWorkers = true;
    Result a = snapshotAs(t.S, "a");
    CHECK(ok(a) && t.cmd(C_THREAD_NEW));
    Result b = snapshotAs(t.S, "b");
    CHECK(ok(b) && b.stat("threads") == a.stat("threads") + 1);
    ULONG64 kteb = 0;  // the new thread's TEB, and its TLS vector at b (the toy has static TLS, as the game)
    for (auto& o : t.S.s.threads) { bool inA = false; for (auto& x : t.S.shelf.at("a").s.threads) inA |= x.tid == o.tid; if (!inA) kteb = o.teb; }
    const DWORD tlsAtB = kteb ? rd<DWORD>(t.S.p, kteb + 0x2000 + 0x2C) : 0;
    CHECK(kteb && tlsAtB);
    Result ra = rewindTo(t.S, "a", false); ra.print();
    CHECK(ok(ra) && ra.stat("threadsKept") == 1 && ra.stat("workersReaped") == 0 && t.S.stash.size() == 1 && t.advancing() && t.audit());
    CHECK(rd<DWORD>(t.S.p, kteb + 0x2000 + 0x2C) == 0);  // its vector is a heap block of b: cleared while kept
    Result c = snapshotAs(t.S, "c");  // taken while the thread is kept: it is not part of this state
    CHECK(ok(c) && c.stat("threadsKeptOut") == 1 && c.stat("threads") == a.stat("threads"));
    // a DLL with static TLS loaded while the thread is kept: every thread's vector is swapped and the old ones freed
    // (game run 4: the probe's re-attach crashed in LdrpHandleTlsData -> RtlFreeHeap on the kept thread's old vector)
    bool tlsDll = false;
    CHECK(t.cmd(C_LOAD_TLS));
    for (auto& v : viewsOf(t.S.p, regions(t.S.p))) tlsDll |= baseName(v.file) == "rewind-tls.dll";
    CHECK(tlsDll && t.advancing() && t.audit());
    Result rb = rewindTo(t.S, "b", false); rb.print();
    CHECK(ok(rb) && rb.stat("threadsBack") == 1 && t.S.stash.empty() && t.advancing() && t.audit());
    CHECK(rd<DWORD>(t.S.p, kteb + 0x2000 + 0x2C) == tlsAtB);  // its TEB back from b's copy
    Result rc = rewindTo(t.S, "c", false);  // c does not have it, b still does: kept again
    CHECK(ok(rc) && rc.stat("threadsKept") == 1 && t.advancing() && t.audit());
    CHECK(ok(rewindTo(t.S, "b", false)) && t.advancing());  // and back once more
    CHECK(ok(dropAs(t.S, "b")));
    Result rx = rewindTo(t.S, "a", false);  // no held snapshot has it any more: ended, as a single snapshot does
    CHECK(ok(rx) && rx.stat("workersReaped") == 1 && rx.stat("threadsKept") == 0 && t.S.stash.empty() && t.advancing() && t.audit()); }
  { Toy t; if (!t.start(exe, "")) return;  // two snapshots of one run: each rewind lands on its own state, in any order
    Result a = snapshotAs(t.S, "a");
    CHECK(ok(a) && a.stat("held") == 1);
    Sleep(200);  // the toy runs on: counter, RNG and blocks move
    Result b = snapshotAs(t.S, "b");
    CHECK(ok(b) && b.stat("held") == 2 && t.S.shelf.count("a") == 1);
    uint32_t ta = t.S.shelf.at("a").s.tick, tb = t.S.s.tick;
    CHECK(tb > ta);
    Sleep(200);
    Result r = rewindTo(t.S, "a", false, N); r.print();
    CHECK(ok(r) && r.stat("hashEqual") == 1 && t.S.cur == "a" && t.parkedAt(ta + N) && t.state().tick == ta + N);
    r = rewindTo(t.S, "b", false, N);
    CHECK(ok(r) && r.stat("hashEqual") == 1 && t.S.cur == "b" && t.parkedAt(tb + N) && t.state().tick == tb + N);
    CHECK(ok(rewindTo(t.S, "a", false)) && t.advancing() && t.audit());
    Result l = listHeld(t.S); l.print();
    CHECK(ok(l) && l.stat("held") == 2 && l.notes.size() == 2);
    CHECK(ok(dropAs(t.S, "a")) && heldCount(t.S) == 1);
    CHECK(refused(rewindTo(t.S, "a", false), "no snapshot a is held") && t.advancing());
    Result rb = rewindTo(t.S, "b", false);
    bool adv = t.advancing(), aud = t.audit();
    if (!adv || !aud) printf("  debug: advancing %d audit %d bad %x\n", adv, aud, t.state().bad);
    CHECK(ok(rb) && adv && aud); }
  { Toy t; if (!t.start(exe, "")) return;  // a version 1 bridge client: the server keeps one state, so a new snapshot drops the others
    CHECK(t.cmd(C_BRIDGE_ON));
    Result a = snapshotAs(t.S, "a");
    CHECK(ok(a) && a.stat("bridgeKept") == 1 && a.stat("slot") == 0);  // op 1, no slot bits
    Result b = snapshotAs(t.S, "b");
    CHECK(ok(b) && b.stat("dropped") == 1 && b.stat("held") == 1 && b.stat("bridgeSlotsDropped") == 0);
    CHECK(refused(rewindTo(t.S, "a", false), "no snapshot a is held") && t.advancing());
    CHECK(ok(rewindTo(t.S, "b", false)) && t.advancing()); }
  { Toy t; if (!t.start(exe, "")) return;  // a version 2 client: each id gets a slot, sent in bits 8-15 of the op
    CHECK(t.cmd(C_BRIDGE_V2));
    Result a = snapshotAs(t.S, "a"); a.print();
    CHECK(ok(a) && a.stat("slot") == 1 && a.stat("bridgeKept") == (1 | 1 << 8));
    Result b = snapshotAs(t.S, "b");
    CHECK(ok(b) && b.stat("slot") == 2 && b.stat("bridgeKept") == (1 | 2 << 8) && b.stat("held") == 2);
    Result r = rewindTo(t.S, "a", false);
    CHECK(ok(r) && r.stat("bridgeKept") == (3 | 1 << 8) && r.stat("bridgeRewound") == 1 && t.advancing());  // the plan op of slot 1
    Result d = dropAs(t.S, "b");
    CHECK(ok(d) && d.stat("bridgeSlotsDropped") == 1 && rd<uint32_t>(t.S.p, t.S.coop + offsetof(RewindCoop, bridgeStats)) == (4 | 2 << 8));
    Result c = snapshotAs(t.S, "c");
    CHECK(ok(c) && c.stat("slot") == 2 && t.advancing()); }  // slot 2 is free again
  { Toy t; if (!t.start(exe, "")) return;  // the budget drops the least recently used snapshot
    CHECK(ok(snapshotAs(t.S, "a")) && ok(snapshotAs(t.S, "b")) && ok(snapshotAs(t.S, "c")));
    CHECK(ok(rewindTo(t.S, "a", false)) && t.advancing());  // a is now used last, b first
    t.S.o.keepMB = 1;  // under one toy snapshot: every held one goes before the new one
    Result d = snapshotAs(t.S, "d"); d.print();
    CHECK(ok(d) && d.stat("dropped") == 3 && d.stat("held") == 1 && d.notes.size() >= 3 && d.notes[0] == "dropped b");
    t.S.o.keepMB = 0;
    CHECK(ok(snapshotAs(t.S, "e")) && heldCount(t.S) == 2 && ok(rewindTo(t.S, "d", false)) && t.audit()); }
}
static ULONG_PTR accessAt;  // the 4-page allocation caseAccess changes between the snapshot's map and its copy
static void accessChange(Sess& S) {
  DWORD old;
  VirtualProtectEx(S.p, (void*)(accessAt + 0x1000), 0x1000, PAGE_NOACCESS, &old);
  VirtualFreeEx(S.p, (void*)(accessAt + 0x2000), 0x1000, MEM_DECOMMIT);
}
static void caseAccess(const char* exe) {  // pages that stop reading after the map (live: cannot read region, docs/270 §46)
  Toy t; if (!t.start(exe, "")) return;
  accessAt = (ULONG_PTR)VirtualAllocEx(t.S.p, nullptr, 0x4000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
  unsigned char pg[0x1000];
  for (int i = 0; i < 4; ++i) { memset(pg, 0x40 + i, sizeof pg); wvm(t.S.p, accessAt + i * 0x1000, pg, sizeof pg); }
  testBeforeCopy = accessChange;
  Result s = snapshot(t.S);
  testBeforeCopy = nullptr;
  CHECK(ok(s) && s.stat("regionsResplit") == 1 && s.stat("regionsUnreadable") == 1);
  memset(pg, 0, sizeof pg);
  DWORD old;
  CHECK(wvm(t.S.p, accessAt, pg, sizeof pg) && wvm(t.S.p, accessAt + 0x3000, pg, sizeof pg));
  CHECK(VirtualAllocEx(t.S.p, (void*)(accessAt + 0x2000), 0x1000, MEM_COMMIT, PAGE_READWRITE) && VirtualProtectEx(t.S.p, (void*)(accessAt + 0x1000), 0x1000, PAGE_READWRITE, &old));
  Result r = rewind(t.S, false);
  CHECK(ok(r) && t.audit());
  MEMORY_BASIC_INFORMATION m{};
  CHECK(rd<uint32_t>(t.S.p, accessAt) == 0x40404040 && rd<uint32_t>(t.S.p, accessAt + 0x3000) == 0x43434343);
  CHECK(VirtualQueryEx(t.S.p, (void*)(accessAt + 0x1000), &m, sizeof m) && m.State == MEM_COMMIT && m.Protect == PAGE_NOACCESS);
  CHECK(VirtualQueryEx(t.S.p, (void*)(accessAt + 0x2000), &m, sizeof m) && m.State == MEM_RESERVE);
  VirtualProtectEx(t.S.p, (void*)(accessAt + 0x1000), 0x1000, PAGE_READWRITE, &old);
  CHECK(rd<uint32_t>(t.S.p, accessAt + 0x1000) == 0x41414141);
}
static ULONG_PTR freedPriv, freedView;  // caseFreed: a 2-region private allocation and a mapped view, freed in the middle of the copy
static void freeMidRead(Sess& S, ULONG_PTR base) {  // the tool's thread frees while the target stays frozen (live: a view unmapped, docs/270 §48)
  if (base == freedPriv + 0x1000) VirtualFreeEx(S.p, (void*)freedPriv, 0, MEM_RELEASE);  // its first region is copied already
  if (base == freedView) NtUnmapViewOfSection_(S.p, (void*)freedView);
}
static void caseFreed(const char* exe) {  // whole allocations freed between the map and their read (live: error 299, page now state 10000)
  Toy t; if (!t.start(exe, "")) return;
  DWORD old;
  freedPriv = (ULONG_PTR)VirtualAllocEx(t.S.p, nullptr, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
  CHECK(freedPriv && VirtualProtectEx(t.S.p, (void*)(freedPriv + 0x1000), 0x1000, PAGE_READONLY, &old));  // two regions, one allocation
  HANDLE sec = CreateFileMappingA(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, 0x2000, nullptr);
  PVOID vb = nullptr; SIZE_T vs = 0;
  CHECK(sec && NtMapViewOfSection_(sec, t.S.p, &vb, 0, 0, nullptr, &vs, 2, 0, PAGE_READWRITE) >= 0);
  freedView = (ULONG_PTR)vb;
  testBeforeRead = freeMidRead;
  Result s = snapshot(t.S);
  testBeforeRead = nullptr;
  s.print();
  CHECK(ok(s) && s.stat("allocsFreedDuringCopy") == 2);
  MEMORY_BASIC_INFORMATION m{};
  // the reverse: memory at both places after the snapshot, where the snapshot holds free space; the rewind frees it again
  CHECK(VirtualAllocEx(t.S.p, (void*)freedPriv, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE) == (void*)freedPriv);
  vb = (void*)freedView; vs = 0;
  CHECK(NtMapViewOfSection_(sec, t.S.p, &vb, 0, 0, nullptr, &vs, 2, 0, PAGE_READWRITE) >= 0 && (ULONG_PTR)vb == freedView);
  CloseHandle(sec);
  CHECK(wr<uint32_t>(t.S.p, freedPriv, 0x5A5A5A5Au) && wr<uint32_t>(t.S.p, freedView, 0x5A5A5A5Au));
  Result r = rewind(t.S, false); r.print();
  CHECK(ok(r) && t.audit() && r.stat("allocsFreed") == 1 && r.stat("viewsUnmapped") == 1);
  CHECK(!VirtualQueryEx(t.S.p, (void*)freedPriv, &m, sizeof m) || m.State == MEM_FREE || rd<uint32_t>(t.S.p, freedPriv) != 0x5A5A5A5Au);  // the toy runs again after a rewind and may reuse the free space: the marker must be gone
  CHECK(!VirtualQueryEx(t.S.p, (void*)freedView, &m, sizeof m) || m.State == MEM_FREE || rd<uint32_t>(t.S.p, freedView) != 0x5A5A5A5Au);  // the toy runs again after a rewind and may reuse the free space: the marker must be gone
  CHECK(ok(rewind(t.S, false)) && t.audit());  // a second rewind of the same snapshot: still nothing mapped back
  CHECK(!VirtualQueryEx(t.S.p, (void*)freedView, &m, sizeof m) || m.State == MEM_FREE || rd<uint32_t>(t.S.p, freedView) != 0x5A5A5A5Au);  // the toy runs again after a rewind and may reuse the free space: the marker must be gone
  { Toy u; if (!u.start(exe, "")) return;  // the space taken again by memory of another kind (a reserved view where the private block was) stays refused
    freedPriv = (ULONG_PTR)VirtualAllocEx(u.S.p, nullptr, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    CHECK(freedPriv && VirtualProtectEx(u.S.p, (void*)(freedPriv + 0x1000), 0x1000, PAGE_READONLY, &old));
    freedView = 0;
    testBeforeRead = [](Sess& S, ULONG_PTR base) {
      if (base != freedPriv + 0x1000) return;
      VirtualFreeEx(S.p, (void*)freedPriv, 0, MEM_RELEASE);
      HANDLE h = CreateFileMappingA(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE | SEC_RESERVE, 0, 0x2000, nullptr);  // reserved pages: the read fails
      PVOID b = (void*)freedPriv; SIZE_T n = 0;
      NtMapViewOfSection_(h, S.p, &b, 0, 0, nullptr, &n, 2, 0, PAGE_READWRITE);
      CloseHandle(h);
    };
    Result x = snapshot(u.S);
    testBeforeRead = nullptr;
    CHECK(refused(x, "the map changed beyond the allocation") && x.stat("allocsFreedDuringCopy") == 0 && u.advancing()); }
  { Toy u; if (!u.start(exe, "")) return;  // a thread made after the freeze (made suspended here, so it never runs) refuses
    static HANDLE late = nullptr;
    testBeforeCopy = [](Sess& S) { NtCreateThreadEx_(&late, THREAD_ALL_ACCESS, nullptr, S.p, (PVOID)0x1000, nullptr, 1, 0, 0, 0, nullptr); };
    Result x = snapshot(u.S);
    testBeforeCopy = nullptr;
    x.print();
    CHECK(late && refused(x, "started after the freeze and ran during the copy") && x.stat("threadsStartedDuringCopy") == 1);
    if (late) { TerminateThread(late, 0); WaitForSingleObject(late, 5000); CloseHandle(late); late = nullptr; }
    CHECK(ok(snapshot(u.S)) && u.advancing()); }
}
static int selftest(const char* exe, const char* only) {
  struct { const char* name; void (*fn)(const char*); } cases[] = {
    {"basic", caseBasic}, {"views", caseViews}, {"files", caseFiles}, {"waits", caseWaits}, {"threads", caseThreads}, {"keepalive", caseKeepalive},
    {"memory", caseMemory}, {"refusals", caseRefusals}, {"parked", caseParked}, {"writewatch", caseWriteWatch},
    {"rearm", caseRearm}, {"catch", caseCatch}, {"workerpark", caseWorkerPark}, {"watchdog", caseWatchdog}, {"gui", caseGui}, {"access", caseAccess},
    {"multi", caseMulti}, {"freed", caseFreed}, {"speed", caseSpeed},
  };
  for (auto& c : cases) {
    if (*only ? strcmp(only, c.name) != 0 : !strcmp(c.name, "speed")) continue;
    printf("case %s\n", c.name);
    fflush(stdout);
    c.fn(exe);
  }
  printf("%s\n", fails ? "FAIL" : "PASS");
  return fails ? 1 : 0;
}
