// Save merge tests on made-up saves in %TEMP% (no EA bytes). `savemerge-test kill <bytes> <job>` is the child that dies midway.
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <psapi.h>
#else
#define SAVEMERGE_POSIX_MAIN
#include "posix.h"  // build.sh on Linux
#endif
#include <stdio.h>
#include <string>
#include <vector>
#include "savemerge.h"
#pragma comment(lib, "psapi.lib")
using std::string; using std::wstring;

static int g_bad, g_ran;
#define CHECK(x, name) do { g_ran++; if (!(x)) { g_bad++; printf("FAIL %s (line %d): %s\n", name, __LINE__, SaveMergeWhy()); } } while (0)
static wstring dir;
static string u32s(unsigned v) { return string((char*)&v, 4); }
static string u64s(unsigned long long v) { return string((char*)&v, 8); }
static void save(const wstring& p, const string& s) { FILE* f; if (_wfopen_s(&f, p.c_str(), L"wb")) { printf("cannot write\n"); exit(1); } fwrite(s.data(), 1, s.size(), f); fclose(f); }
static string read(const wstring& p) { FILE* f; if (_wfopen_s(&f, p.c_str(), L"rb")) return ""; string s; char b[4096]; size_t n; while ((n = fread(b, 1, 4096, f)) > 0) s.append(b, n); fclose(f); return s; }

static string pack(const string& s) {  // RefPack, literals plus one short back reference form for runs
    string o = s.size() >> 24 ? "\x90\xFB" : "\x10\xFB"; if (s.size() >> 24) o += (char)(s.size() >> 24);  // a 4-byte size from 16 MB
    o += (char)(s.size() >> 16); o += (char)(s.size() >> 8); o += (char)s.size(); size_t i = 0;
    auto lit = [&](size_t to) { while (to - i >= 4) { size_t k = (to - i) & ~3u; if (k > 112) k = 112; o += (char)(0xE0 + k / 4 - 1); o.append(s, i, k); i += k; } };
    for (size_t j = 1; j < s.size();) {
        size_t r = 0; while (j + r < s.size() && r < 10 && s[j + r] == s[j - 1]) r++;
        if (r < 3) { j++; continue; }
        lit(j); size_t k = j - i; o += (char)((r - 3) << 2 | k); o += (char)0; o.append(s, i, k); i = j += r; j++;
    }
    lit(s.size()); o += (char)(0xFC + (s.size() - i)); o.append(s, i, string::npos); return o;
}
struct R { unsigned t, g; unsigned long long i; string b; bool z; string packed = ""; };  // packed: these packed bytes stand for b
static string package(const std::vector<R>& rs) {
    string f(96, 0), ix = u32s(0); memcpy(&f[0], "DBPF\2", 5);
    for (auto& r : rs) { string d = r.z ? (r.packed.empty() ? pack(r.b) : r.packed) : r.b; ix += u32s(r.t) + u32s(r.g) + u32s((unsigned)(r.i >> 32)) + u32s((unsigned)r.i) + u32s((unsigned)f.size()) + u32s((unsigned)d.size() | 0x80000000) + u32s((unsigned)r.b.size()) + u32s(r.z ? 0x1FFFF : 0x10000); f += d; }
    unsigned w[3] = {(unsigned)rs.size(), (unsigned)ix.size(), (unsigned)f.size()}; memcpy(&f[36], w, 4); memcpy(&f[44], w + 1, 4); f[60] = 3; memcpy(&f[64], w + 2, 4); return f + ix;
}
static string cls(const string& n, const string& codes, bool listed = true) { string s = string(1, 0) + (char)n.size() + n; s += listed ? (char)codes.size() : (char)127; for (char c : codes) s += string("\1f") + c; return s; }
static string objs(const std::vector<string>& recs, const std::vector<string>& cl, const std::vector<string>& keys) {
    string o(28, 0), off, ct, kt = u32s((unsigned)keys.size()); for (auto& r : recs) off += u32s((unsigned)o.size()), o += r;
    for (auto& c : cl) ct += c; for (auto& k : keys) kt += k;
    unsigned at = (unsigned)o.size(); string h = u32s(1280) + "OBJS" + u32s((unsigned)cl.size()) + u32s((unsigned)recs.size()) + u32s(at + (unsigned)off.size()) + u32s(at) + u32s(at + (unsigned)(off.size() + ct.size()));
    return h + o.substr(28) + off + ct + kt;
}
static string obj(unsigned c, const string& b) { return "\x10" + u32s(c) + b; }
// a lot object: kind 0 = script part naming `name`, record v, task entry st; 1 = no script part; 2 = empty script part (-1, -1);
// 3 = a script part in its head but none in its bytes
struct LO { unsigned long long id; string name; unsigned v, st; int kind; };
static string lotObj(const LO& x) {
    string b = u64s(x.id) + u32s(10) + u32s(2) + u32s(0x54CB7EBB) + u32s(x.kind == 1 ? 0x2954E734 : 0x23177498) + string("\1\0\2\0\3\0", 6) + "\x01\x02\x03";
    if (x.kind == 0) b += u32s(6) + u32s((unsigned)x.name.size()) + x.name + '\1' + u32s(x.v) + u32s(x.st);
    if (x.kind == 2) b += u32s(6) + u32s(0) + '\1' + u32s(0xFFFFFFFF) + u32s(0xFFFFFFFF);
    return b + "\x09\x09\x09\x09";
}
static string lotRec(int group, const std::vector<LO>& os, const string& shared = "zz") {  // the real layout, docs/handoff/save-merge-core-1211.md
    string b; for (auto& x : os) b += lotObj(x);
    return u32s(20) + u32s(1) + u32s(0x1234) + u32s(1) + string(12, '\x0B') + u32s(0) + string(16, '\xEE') + u32s(0) + u32s(0) + u32s(group) + u32s((unsigned)b.size() + 4) + u32s((unsigned)os.size()) + b +
        string("\1\1\1\0", 4) + u32s(0x77) + u32s((unsigned)shared.size()) + shared;
}
static string tasks(const std::vector<unsigned>& e) { string s = u32s(257) + u32s((unsigned)e.size()) + u32s(20) + u32s(0) + u32s(20 + 4 * (unsigned)e.size()); for (unsigned x : e) s += u32s(x); return s; }
static string keyTable(int n, unsigned salt = 0) { string s("\3\0\0", 3); s += u32s(n); for (int i = 0; i < n; i++) s += u32s(i + 1 + salt) + u32s(0) + u32s(7) + u32s(8) + (char)i + (char)0; return s + u32s(0); }
static const unsigned O = 0x06B981ED, L = 0x4D1A5589, K = 0x05ED1226, KG = 0xF0B54D; static const unsigned long long A1 = 0x1100000001ull, A2 = 0x1100000002ull;
static const char FOO[] = {1, 25, 9, 0}; static string key(char c) { return string(16, c); }

struct Opt { unsigned long long dupId = 0; string pageClass = "Test.Bar", word = "npc", extra; const char* fooFields = FOO; bool noMap = false, twice = false, big = false, saveFull = false; unsigned stack = 2, native = 0xFFFFFFFF;
    unsigned records = 0, pageObjs = 0, saveObjs = 0;
    string saveRec, map0 = "map 1 3 Test.Foo\n", extra0; bool pageTok2 = false;  // saveRec: one more record of the save (at g_saveRecAt); map0: lot 0's map lines; extra0: added to them; pageTok2: a second token on each page (record g_tok2)
    int badOffs = 0; bool shortTail = false, saveLotFull = false, keysDiffer = false, noPart = false, twinFoo = false, badCount77 = false, badCountPage = false, wrongClass = false; };  // badOffs: 1 records out of order, 2 a record inside the header, 3 a record at the table; shortTail: lot 77 packed, its last 100 bytes missing  // records: filler records of the save (0 = 70, or 200,000 when big); objects without a script added to page 0's lot and to the save's lot 77 (then packed)
static wstring job() { return dir + L"job.txt"; } static wstring work() { return dir + L"work.nhd"; } static wstring merged() { return dir + L"work.nhd.merge"; }
static string narrow(const wstring& w) { char b[2048]; WideCharToMultiByte(CP_UTF8, 0, w.c_str(), -1, b, 2048, 0, 0); return b; }
static string foo(unsigned c, unsigned ref, unsigned k) { return obj(c, u32s(ref) + u32s(k) + u32s(0x55555555)); }

static unsigned g_saveRecAt, g_tok2;
static void fixture(const Opt& o) {
    const string G = cls("ScriptCore.ScriptObjectGroup", "", false), F = cls("Test.Foo", FOO);
    std::vector<string> recs = {foo(1, 0, 0), obj(0, u64s(A1) + u32s(0)), obj(0, u64s(A2) + u32s(0)), foo(1, 1, 1)}, bc = {G, F}, bk = {key('a'), key('b')};
    for (unsigned i = 0; i < (o.records ? o.records : o.big ? 200000u : 70u); i++) { recs.push_back(foo(1, 1, 0)); }
    g_saveRecAt = (unsigned)recs.size(); if (!o.saveRec.empty()) recs.push_back(o.saveRec);
    std::vector<LO> lot77 = {{0x900, "Test.Foo", 0, 0, 0}}; for (unsigned i = 0; i < o.saveObjs; i++) lot77.push_back({0x20000000ull + i, "", 0, 0, 1});
    for (int i = 0; i < 70; i++) bc.push_back(cls("Pad.C" + std::to_string(i), string("\x09")));
    recs.push_back(obj((unsigned)bc.size(), tasks({0x30, o.saveFull ? 0x30u : 0xFFFFFFFF, o.saveFull ? 0x30u : 0xFFFFFFFF}))); bc.push_back(cls("ScriptCore.TaskStateCollection", "", false));
    string so = objs(recs, bc, bk), l77 = lotRec(0, lot77, o.shortTail ? string(300, 'z') : "zz"), p77;
    if (o.badOffs) {  // the save's record offset table
        unsigned at; memcpy(&at, &so[20], 4);
        if (o.badOffs == 1) { string t = so.substr(at + 4, 4); so.replace(at + 4, 4, so, at + 8, 4); so.replace(at + 8, 4, t); }
        if (o.badOffs == 2) so.replace(at, 4, u32s(20));
        if (o.badOffs == 3) so.replace(at + 4 * (unsigned)(recs.size() - 1), 4, u32s(at));
    }
    if (o.badCount77) l77[64]++;  // its object count
    if (o.shortTail) { p77 = pack(l77.substr(0, l77.size() - 100)); p77[2] = (char)(l77.size() >> 16); p77[3] = (char)(l77.size() >> 8); p77[4] = (char)l77.size(); }
    save(work(), package({{0x1234, 5, 6, "kept bytes", false}, {0x1234, 5, 7, string(5000, 'z') + "q", true}, {O, 0, 9, so, true},
        {L, 0, A1, lotRec(1, o.saveLotFull ? std::vector<LO>{{0xE00, "", 0, 0, 1}} : std::vector<LO>{}), false}, {K, KG, A1, keyTable(1, o.keysDiffer ? 100 : 0), false}, {L, 0, A2, lotRec(2, {}), true}, {L, 0, 0x77, l77, o.saveObjs > 0 || o.shortTail, p77}}));
    for (int p = 0; p < 2; p++) {
        // classes: token, Foo (the save has it as 1), a new one, an enum whose new number needs two bytes, a map, a driver handle
        string en = cls("Test.Kind", ""), map = string("\x21\0\x27", 3) + string("System.Collections.Generic.Dictionary`2").substr(0) + string("\0\x0c", 2) + "System.Int32" + string("\0\x09", 2) + "Test.Kind"; map += (char)127;
        std::vector<string> pc = {cls("ScriptCore.TaskStateCollection", "", false), cls("NRaas.RcToken", "", false), cls("Test.Foo", o.fooFields), cls(o.pageClass, string("\1\x16\x17\x12\x1A\x18", 6)), en, map, cls("Sims3.SimIFace.StateMachineClient+DriverHandleWrapper", "", false), cls("System.String", "", false)};
        string token = string("\x14\x01", 2) + string(12, 't') + string(3, 0), inner = u32s(2) + u32s(1) + u32s(0) + u32s(0x66);
        string bar = obj(3, u32s(2) + (char)inner.size() + inner + string("\x04\x09", 2) + u32s(3) + string("\x07\x03", 2) + u32s(7) + u32s(1) + u32s(0) + u32s(0));  // ref to the token, shared object, enum, two types, a method
        string dic = obj(5, string("\2", 1) + u32s(11) + string("\x04\x09", 2) + u32s(1) + u32s(12) + string("\x04\x09", 2) + u32s(2));
        std::vector<string> pr = {bar, token, foo(2, 2, 0), dic, obj(6, u32s(1) + u32s(o.native)), obj(7, "\2hi"), "\x18" + u32s(0), obj(0, tasks({0xFFFFFFFF, 0x40, 0xFFFFFFFF}))}, pk = {key('b')};
        if (o.twinFoo) pr.push_back(foo(2, 2, 0));  // record 8: a second Foo, for a second Foo object
        g_tok2 = (unsigned)pr.size(); if (o.pageTok2) pr.push_back(token);  // a second token, used by no record
        pr[0].replace(pr[0].size() - 16, 4, u32s(7));
        std::vector<LO> lo = {{o.dupId ? o.dupId : 0xA00u + p, o.pageClass, 0, 0, 0}, {0xB00u + p, o.wrongClass ? "Test.Bar" : "Test.Foo", 2, o.stack, 0}, {0xC00u + p, "", 0, 0, 1}, {0xD00u + p, "", 0, 0, 2}};
        if (o.noPart) lo.push_back({0xF00u + p, "", 0, 0, 3});
        if (o.twinFoo) lo.push_back({0xB10u + p, "Test.Foo", 8, 0xFFFFFFFF, 0});
        for (unsigned i = 0; !p && i < o.pageObjs; i++) lo.push_back({0x10000000ull + i, "", 0, 0, 1});
        string lr = lotRec(0, lo); if (o.badCountPage && !p) lr[64]++;  // its object count
        save(dir + L"page" + std::to_wstring(p), package({{O, 0, 1, objs(pr, pc, pk), p == 1}, {L, 0, p ? A2 : A1, lr, false}, {K, KG, p ? A2 : A1, keyTable(2), false}}));
    }
    auto at = [&](string t) { for (size_t q; (q = t.find("@R")) != string::npos;) t.replace(q, 2, std::to_string(g_saveRecAt)); for (size_t q; (q = t.find("@T")) != string::npos;) t.replace(q, 2, std::to_string(g_tok2)); return t; };
    auto lot = [&](int p) { char b[64]; sprintf_s(b, "lot %llX ", p ? A2 : A1); return string(b) + (p ? "npc" : o.word) + " " + narrow(dir) + "page" + (char)('0' + p) + "\r\n" + (o.noMap ? "" : p ? "map 1 3 Test.Foo\n" : at(o.map0 + o.extra0)); };
    save(job(), "savemerge 2\nwork " + narrow(work()) + "\nout " + narrow(merged()) + "\n" + lot(0) + lot(1) + (o.twice ? lot(0) : "") + o.extra + "end\n");
    DeleteFileW(merged().c_str());
}
static bool gone() { return GetFileAttributesW(merged().c_str()) == INVALID_FILE_ATTRIBUTES; }
static bool noSpill() { return GetFileAttributesW((merged() + L".offs").c_str()) == INVALID_FILE_ATTRIBUTES; }  // the writer's offset table spill
static int g_spillLeft;  // runs after which the spill was still in the folder
static int run() { int c = SaveMergeRun(job().c_str(), 0); g_spillLeft += !noSpill(); return c; }
static void refuse(const Opt& o, const char* name, const char* why) { fixture(o); string w = read(work()); int c = run(); CHECK(c == SM_REFUSED && gone() && strstr(SaveMergeWhy(), why) && read(work()) == w, name); }
// the same job with the writer's map checks off: the verifier alone must refuse the file the writer wrote, and it is deleted
static void vrefuse(const Opt& o, const char* name, const char* why) {
    g_smMapChecksOff = true; fixture(o); string w = read(work()); int c = run(); g_smMapChecksOff = false;
    CHECK(c == SM_REFUSED && gone() && !strncmp(SaveMergeWhy(), "verify: ", 8) && strstr(SaveMergeWhy(), why) && read(work()) == w, name);
}
// a good merge, then the job changed: the verifier must refuse the file against it
static void vjob(const string& from, const string& to, const char* name, const char* why) {
    Opt d; fixture(d); bool ok = SaveMergeRun(job().c_str(), 0) == SM_OK; string j = read(job()); size_t q = j.find(from);
    if (q != string::npos) { j.replace(q, from.size(), to); save(job(), j); }
    const char* v = SaveMergeVerify(job().c_str()); CHECK(ok && q != string::npos && v && strstr(v, why), name); DeleteFileW(merged().c_str());
}

// the verifier's heap: every new and delete of this process
size_t g_heap = 0, g_heapPeak = 0;
void* operator new(size_t n) { size_t* p = (size_t*)malloc(n + 16); if (!p) throw std::bad_alloc(); *p = n; g_heap += n + 16; if (g_heap > g_heapPeak) g_heapPeak = g_heap; return (char*)p + 16; }
void operator delete(void* p) noexcept { if (p) { size_t* q = (size_t*)((char*)p - 16); g_heap -= *q + 16; free(q); } }
void operator delete(void* p, size_t) noexcept { operator delete(p); }

int wmain(int n, wchar_t** a) {
    if (n == 3 && !wcscmp(a[1], L"job")) {  // tools/save-merge-real.ts: one job; merges, or only verifies if the output is there
        g_smNoLots = true; size_t before = g_heap; g_heapPeak = before; int c = SaveMergeRun(a[2], 0);
        if (c == SM_FAILED && strstr(SaveMergeWhy(), "create:")) { const char* v = SaveMergeVerify(a[2]); printf("verify %s\n", v ? v : "ok"); return v ? 1 : 0; }
        printf("code %d writer %u verifier %u why %s\n", c, SaveMergePeak(), (unsigned)(g_heapPeak - before), SaveMergeWhy()); return c;
    }
    if (n == 4 && !wcscmp(a[1], L"kill")) { g_smKillAt = _wtoi64(a[2]); return SaveMergeRun(a[3], 0); }
    wchar_t t[MAX_PATH]; GetTempPathW(MAX_PATH, t); dir = wstring(t) + L"savemerge-" + std::to_wstring(GetCurrentProcessId()) + L"\\"; CreateDirectoryW(dir.c_str(), 0);
    Opt d; fixture(d); string w = read(work());
    CHECK(run() == SM_OK && !gone() && read(work()) == w && !SaveMergeVerify(job().c_str()), "round trip");
    string good = read(merged());
    CHECK(run() == SM_FAILED && read(merged()) == good, "an existing .merge is never touched");
    // the verifier against every one-byte change of a good file
    int missed = 0; string miss; for (size_t i = 0; i < good.size(); i++) { string x = good; x[i] ^= 0x41; save(merged(), x); if (!SaveMergeVerify(job().c_str())) { missed++; miss += " " + std::to_string(i); } }
    printf("verifier: %d of %d one-byte changes not seen:%s\n", missed, (int)good.size(), miss.c_str()); CHECK(!missed, "verifier sees every change");
    for (size_t k = 0; k < good.size(); k += 97) { save(merged(), good.substr(0, k)); CHECK(SaveMergeVerify(job().c_str()), "verifier: truncated"); }
    auto script = [&](unsigned long long id) { size_t x = good.find(u32s(6), good.find(u64s(id) + u32s(10)) + 30); unsigned k; memcpy(&k, &good[x + 4], 4); return x + 9 + k; };
    string cut = good; cut.replace(script(0xA00), 4, u32s(3)); save(merged(), cut); CHECK(SaveMergeVerify(job().c_str()), "verifier: an object on a record of the save");
    cut = good; cut.replace(script(0xA00), 4, good, script(0xB00), 4); save(merged(), cut); CHECK(SaveMergeVerify(job().c_str()), "verifier: two objects on one script");
    auto partAt = [](const string& f, unsigned long long id) { size_t x = f.find(u32s(6), f.find(u64s(id) + u32s(10)) + 30); unsigned k; memcpy(&k, &f[x + 4], 4); return x + 9 + k; };
    cut = good; cut.replace(script(0xB00) + 4, 4, u32s(0)); save(merged(), cut); CHECK(SaveMergeVerify(job().c_str()), "verifier: a task entry that is not free in the save");
    { string p0 = read(dir + L"page0"), sl = p0; sl.replace(partAt(p0, 0xB00) + 4, 4, u32s(1)); save(dir + L"page0", sl); save(merged(), good); CHECK(SaveMergeVerify(job().c_str()), "verifier: the page's object sleeps"); save(dir + L"page0", p0); }
    string pg = read(dir + L"page1");
    DeleteFileW(merged().c_str()); for (size_t k = 0; k < w.size(); k += 41) { save(work(), w.substr(0, k)); CHECK(run() != SM_OK && gone(), "truncated save"); } save(work(), w);
    for (size_t k = 0; k < pg.size(); k += 23) { save(dir + L"page1", pg.substr(0, k)); CHECK(run() != SM_OK && gone(), "truncated page"); } save(dir + L"page1", pg);
    for (size_t k = 0; k < good.size(); k += 199) { g_smWriteBudget = (long long)k; CHECK(run() == SM_FAILED && gone() && read(work()) == w, "disk full"); } g_smWriteBudget = -1;
    volatile long stop = 1; CHECK(SaveMergeRun(job().c_str(), &stop) == SM_FAILED && gone() && noSpill(), "cancel");
    for (int k : {1, 500, 5000, (int)good.size() - 10}) {
        wchar_t me[MAX_PATH]; GetModuleFileNameW(0, me, MAX_PATH); wstring c = L"\"" + wstring(me) + L"\" kill " + std::to_wstring(k) + L" \"" + job() + L"\"";
        STARTUPINFOW si = {sizeof si}; PROCESS_INFORMATION pi; DWORD x = 0; DeleteFileW(merged().c_str());
        if (CreateProcessW(0, &c[0], 0, 0, 0, CREATE_NO_WINDOW, 0, 0, &si, &pi)) { WaitForSingleObject(pi.hProcess, 60000); GetExitCodeProcess(pi.hProcess, &x); CloseHandle(pi.hProcess); CloseHandle(pi.hThread); }
        string part = read(merged()); CHECK(x == 77 && part.compare(0, 4, "DBPF") && SaveMergeVerify(job().c_str()) && read(work()) == w && noSpill(), "writer killed midway");
    }
    Opt o; o.word = "household"; refuse(o, "household lot", "npc"); o.word = "unknown"; refuse(o, "unknown scope", "npc");
    o = d; o.twice = true; refuse(o, "lot twice", "twice"); o = d; o.dupId = 0x900; refuse(o, "object id of another lot", "object id twice");
    o = d; o.noMap = true; refuse(o, "unmapped token", "unmapped"); o = d; o.stack = 1; refuse(o, "sleeping task", "task entry"); o.stack = 7; refuse(o, "task entry out of range", "task entry");
    o = d; o.saveFull = true; refuse(o, "save task list full", "no free entry"); o = d; o.native = 4; refuse(o, "native handle", "live native");
    o = d; o.extra = "map 0 0 Test.Foo\n"; refuse(o, "map of a record", "not a token"); vrefuse(o, "verifier: map of a record", "not a token");
    o.extra = "map 1 99999 Test.Foo\n"; refuse(o, "map out of range", "save record"); o.extra = "what\n"; refuse(o, "bad line", "bad line");
    // the token table built after EA listed every object (docs/1005 §10.1 step 4, handoff save-merge-re-1222 B1): writer, then verifier
    o = d; o.saveRec = string("\x01", 1) + u32s(1); o.map0 = "map 1 @R Test.Foo\n";  // EA's second entry for record 0's object (a Foo)
    refuse(o, "map to EA's entry for an object listed twice", "not an object of class"); vrefuse(o, "verifier: map to an object listed twice", "not an object of its class");
    o.saveRec = string(1, '\0'); refuse(o, "map to an empty record", "not an object of class"); vrefuse(o, "verifier: map to an empty record", "not an object of its class");
    o = d; o.map0 = "map 1 1 Test.Foo\n"; refuse(o, "map to a record of another class", "not an object of class"); vrefuse(o, "verifier: map to a record of another class", "not an object of its class");
    o.map0 = "map 1 3 Test.Bar\n"; refuse(o, "map line names another class", "not an object of class"); vrefuse(o, "verifier: map line names another class", "not an object of its class");
    o = d; o.extra0 = "map 1 3 Test.Foo\n"; refuse(o, "duplicate map line", "mapped twice"); vrefuse(o, "verifier: duplicate map line", "a page token mapped twice");
    o = d; o.pageTok2 = true; o.extra0 = "map @T 3 Test.Foo\n"; refuse(o, "one save record for two tokens of a lot", "named by two tokens"); vrefuse(o, "verifier: one save record for two tokens", "mapped twice in one lot");
    o.extra0 = "map @T 0 Test.Foo\n"; fixture(o); CHECK(run() == SM_OK, "two tokens of a lot on two save records");
    o = d; o.map0 = "map 1 99999 Test.Foo\n"; refuse(o, "map index out of range", "save record 99999 of"); vjob("map 1 3 Test.Foo\n", "map 1 99999 Test.Foo\n", "verifier: map index out of range", "outside the save");
    o = d; o.map0 = "map 1 3\n"; refuse(o, "map line without its class", "without its class"); o = d; o.noMap = true; refuse(o, "a used token with no map line", "lot 1100000001: a record of the page points");
    vjob("map 1 3 Test.Foo\n", "", "verifier: a used token with no map line", "unmapped");
    vjob("map 1 3 Test.Foo\n", "map 1 3\n", "verifier: map line without its class", "job map line");
    vjob("savemerge 2\n", "savemerge 1\n", "verifier: job version", "job version");
    { Opt v1; fixture(v1); string j = read(job()); j.replace(0, 11, "savemerge 1"); save(job(), j); CHECK(run() == SM_REFUSED && gone() && strstr(SaveMergeWhy(), "job version"), "job version 1"); }
    o = d; o.fooFields = "\1\1\11"; refuse(o, "other fields", "other fields");
    for (int b = 1; b <= 3; b++) { o = d; o.badOffs = b; refuse(o, "save record table", "record table"); }
    o = d; o.shortTail = true; refuse(o, "a packed lot record of the save that ends early", "packed data length");
    o = d; o.saveLotFull = true; refuse(o, "lot not empty in the save", "not empty"); o = d; o.keysDiffer = true; refuse(o, "key tables disagree", "disagree");
    o = d; o.noPart = true; refuse(o, "script part named in the head, none in the bytes", "script parts");
    o = d; o.badCount77 = true; refuse(o, "object count of a lot of the save", "lot object count");
    o = d; o.badCountPage = true; refuse(o, "object count of a page lot", "objects of"); o = d; o.wrongClass = true; refuse(o, "script part names another class", "another class");
    o = d; o.twinFoo = true; fixture(o); CHECK(run() == SM_OK, "two Foo objects");
    { string g2 = read(merged()), c2 = g2; c2.replace(partAt(g2, 0xB10), 4, g2, partAt(g2, 0xB00), 4); save(merged(), c2); CHECK(SaveMergeVerify(job().c_str()), "verifier: two objects of one class on one script"); }
    for (const char* c : {"Sims3.Gameplay.CAS.Household", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.Actors.Sim"}) { o = d; o.pageClass = c; refuse(o, c, "page holds"); }
    o = d; o.big = true; fixture(o); CHECK(run() == SM_OK, "200,000 records");
    PROCESS_MEMORY_COUNTERS m; GetProcessMemoryInfo(GetCurrentProcess(), &m, sizeof m);
    printf("200,000 records: writer arena %.2f MB of 8\n", SaveMergePeak() / 1048576.0); CHECK(SaveMergePeak() <= 8u << 20, "cap");
    // Rivervue sizes (docs/handoff/save-merge-core-1212.md): 1M records (offset table 4 MB, streamed through the spill), a 2.4 MB lot
    // record to merge and a packed lot record over 4 MB in the save (read through the verifier's windows), then a page lot over 4 MB
    auto peaks = [&](const char* what) {
        size_t before = g_heap; g_heapPeak = before; const char* v = SaveMergeVerify(job().c_str());
        printf("%s: writer arena %.2f MB of 8, verifier heap %.2f MB, %s\n", what, SaveMergePeak() / 1048576.0, (g_heapPeak - before) / 1048576.0, v ? v : "verified");
        return !v && SaveMergePeak() <= 8u << 20;
    };
    o = d; o.records = 1000000; o.pageObjs = 68000; o.saveObjs = 125000; fixture(o);
    printf("1M records: page lot record %u bytes, save lot record %u bytes\n", (unsigned)lotRec(0, std::vector<LO>(68004, LO{1, "", 0, 0, 1})).size(), (unsigned)lotRec(0, std::vector<LO>(125001, LO{1, "", 0, 0, 1})).size());
    CHECK(run() == SM_OK && peaks("1M records + 2.4 MB lot + 4.4 MB packed lot"), "1M records, lots over the old caps");
    good = read(merged()); size_t deep = good.find(u64s(0x10000000ull + 60000));
    CHECK(deep != string::npos, "the big lot is in the merged file");
    if (deep != string::npos) { cut = good; cut[deep + 20] ^= 1; save(merged(), cut); CHECK(SaveMergeVerify(job().c_str()), "verifier: a byte 2 MB into a lot record"); }
    o = d; o.pageObjs = 120000; fixture(o); CHECK(run() == SM_OK && peaks("page lot record over 4 MB"), "page lot record over 4 MB");
    o = d; o.records = 1000000; o.pageObjs = 200000; refuse(o, "1M records + 7 MB page lot: over the 8 MB cap", "8 MB cap");
    CHECK(!g_spillLeft, "the spill never stays in the folder");
    for (auto f : {L"job.txt", L"work.nhd", L"work.nhd.merge", L"page0", L"page1"}) DeleteFileW((dir + f).c_str());
    RemoveDirectoryW(dir.c_str()); printf("%d checks, %d FAIL\n", g_ran, g_bad); return g_bad != 0;
}
