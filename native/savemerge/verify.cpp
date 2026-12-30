// Save merge verifier (docs/1005 section 8): re-reads <work>.merge against EA's working copy and the pages. Shares no code with
// savemerge.cpp on purpose: own file access, own unpacker, own record walker, own lot record reader. Nothing is held whole except
// the two file indexes, the merged class table, a page's script state and key table (4 MB cap each); lot records of any size are
// read forward through 256 KB windows (Cursor).
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <algorithm>
#include <functional>
#include <map>
#include <set>
#include <string>
#include <vector>
#include "savemerge.h"
#ifndef _WIN32  // build.sh on Linux: the verifier's own stand-ins for the MSVC CRT calls below (wide path: UTF-16 or 32 to UTF-8)
#include <stdarg.h>
#include <errno.h>
namespace {
int _wfopen_s(FILE** f, const wchar_t* p, const wchar_t* m) {
    std::string s[2];
    for (int k = 0; k < 2; k++) for (const wchar_t* w = k ? m : p; *w; w++) {
        uint32_t c = (uint32_t)*w;
        if (c >= 0xD800 && c < 0xDC00 && w[1] >= 0xDC00 && w[1] < 0xE000) c = 0x10000 + ((c - 0xD800) << 10) + ((uint32_t)*++w - 0xDC00);
        if (c == '\\') c = '/';
        if (c < 0x80) s[k] += (char)c;
        else if (c < 0x800) s[k] += (char)(0xC0 | c >> 6), s[k] += (char)(0x80 | (c & 63));
        else if (c < 0x10000) s[k] += (char)(0xE0 | c >> 12), s[k] += (char)(0x80 | (c >> 6 & 63)), s[k] += (char)(0x80 | (c & 63));
        else s[k] += (char)(0xF0 | c >> 18), s[k] += (char)(0x80 | (c >> 12 & 63)), s[k] += (char)(0x80 | (c >> 6 & 63)), s[k] += (char)(0x80 | (c & 63));
    }
    *f = fopen(s[0].c_str(), s[1].c_str()); return *f ? 0 : errno;
}
int _fseeki64(FILE* f, long long at, int how) { return fseeko(f, (off_t)at, how); }
long long _ftelli64(FILE* f) { return (long long)ftello(f); }
const size_t _TRUNCATE = (size_t)-1;
template <size_t N> int strncpy_s(char (&d)[N], const char* s, size_t) { snprintf(d, N, "%s", s); return 0; }
}  // namespace
#endif

namespace {
// Mutants (tools/harness/run-mutants.ts, check: bash native/savemerge/build.sh quick); each must make a test FAIL:
// mutant: ["lot bytes not compared", "|| r[i] == q[i]) continue;", "|| true) continue;"]
// mutant: ["skip list stuck", "while (k < skip.size() && skip[k] + 4 <= i) k++;", "while (false) k++;"]
// mutant: ["group field compared as bytes", "skip.push_back(o.group);", ""]
// mutant: ["object ids not collected", "if (ids) ids->push_back(r.u8(q));", "if (false) ids->push_back(r.u8(q));"]
// mutant: ["packed tail unchecked", "if (r.packed) while (!done) step();", "if (false) while (!done) step();"]
// mutant: ["sleeping task accepted", "check(pt < tasks.size() && tasks[pt] == 0xFFFFFFFF,", "check(true,"]
// mutant: ["task entry not a free one", "check(saveFree(mt),", "check(saveFree(mt) || true,"]
// mutant: ["script outside the lot", "check(v >= S.lo && v < S.hi,", "check(true,"]
// mutant: ["two objects on one script", "check(scripts.insert(v).second,", "check(true || scripts.insert(v).second,"]
// mutant: ["lot object count unchecked", "check(o.at.size() == count &&", "check(true ||"]
// mutant: ["kept resource not compared", "if (A.byte((uint64_t)x.at + i) != M.byte((uint64_t)y.at + i)) throw", "if (false) throw"]
// mutant: ["page token mapped twice accepted", "check(j.token.insert({pg, to}).second,", "check(true,"]
// mutant: ["save record mapped twice in a lot accepted", "check(j.live.insert(to).second,", "check(true || j.live.insert(to).second,"]
// mutant: ["map outside the save accepted", "check(t.second < n0, \"a map names a record outside the save\")", "check(true, \"a map names a record outside the save\")"]
// mutant: ["map to a record that is not an object of its class accepted", "check(M.byte(va) == 16 && M.word(va + 1) < S.nc && S.cls[M.word(va + 1)].name == l.cname.at(t.first),", "check(va || true,"]
// mutant: ["map of a page record that is not a token accepted", "check(t.first < Q.n && P.byte(Q.off(t.first)) == 20,", "check(t.first < Q.n || true,"]
// mutant: ["unmapped token accepted", "if (v && moved && !(*moved)[v - 1]) { if (trial) throw Misread(); throw Wrong", "if (false) { if (trial) throw Misread(); throw Wrong"]
// mutant: ["job version unchecked", "check(l == \"savemerge 2\", \"job version\")", "check(true, \"job version\")"]
using std::string; using std::vector;
typedef vector<uint8_t> Bytes;
struct Wrong { string what; };
void check(bool ok, const char* what) { if (!ok) throw Wrong{what}; }
uint32_t le(const uint8_t* p, int n = 4) { uint32_t v = 0; while (n--) v = v << 8 | p[n]; return v; }

struct Key { uint32_t t, g; uint64_t i; bool operator<(const Key& o) const { return t != o.t ? t < o.t : g != o.g ? g < o.g : i < o.i; } };
struct Res { uint32_t at, len, mem; bool packed; uint32_t flags; };

// A package, read through eight 16 KB windows.
struct Window { uint64_t at = 0; Bytes b; };
struct Package {
    FILE* f = nullptr; uint64_t size = 0; Window win[8]; std::map<Key, Res> all;
    Package() {}
    Package(const Package&) = delete; Package& operator=(const Package&) = delete;
    ~Package() { if (f) fclose(f); }
    Bytes held;  // set: the bytes come from here, not from the file
    uint8_t byte(uint64_t at) {
        if (!held.empty()) { check(at < held.size(), "read past the end"); return held[(size_t)at]; }
        Window& w = win[at >> 14 & 7]; uint64_t from = at & ~0x3FFFull;
        if (w.b.empty() || w.at != from) {
            check(at < size, "read past the end"); w.at = from; w.b.resize((size_t)std::min<uint64_t>(0x4000, size - from));
            check(!_fseeki64(f, (long long)from, SEEK_SET) && fread(w.b.data(), 1, w.b.size(), f) == w.b.size(), "read error");
        }
        check(at - from < w.b.size(), "read past the end"); return w.b[(size_t)(at - from)];
    }
    uint32_t word(uint64_t at) { uint32_t v = 0; for (int i = 4; i--;) v = v << 8 | byte(at + i); return v; }
    void open(const wchar_t* path) {
        check(!_wfopen_s(&f, path, L"rb") && f, "cannot open a file");
        _fseeki64(f, 0, SEEK_END); size = (uint64_t)_ftelli64(f);
        check(size >= 96 && word(0) == 0x46504244 && word(4) == 2 && word(60) == 3, "not a package");
        uint32_t n = word(36); uint64_t p = word(64), e = p + word(44); check(p >= 96 && e <= size, "index outside the file");
        uint32_t flags = word(p); check(flags < 8, "index flags"); p += 4;
        uint32_t c[3] = {0, 0, 0}; for (int k = 0; k < 3; k++) if (flags >> k & 1) c[k] = word(p), p += 4;
        for (uint32_t i = 0; i < n; i++) {
            uint32_t v[3]; for (int k = 0; k < 3; k++) { if (flags >> k & 1) v[k] = c[k]; else v[k] = word(p), p += 4; }
            Key key = {v[0], v[1], (uint64_t)v[2] << 32 | word(p)};
            Res r = {word(p + 4), word(p + 8) & 0x7FFFFFFF, word(p + 12), (word(p + 16) & 0xFFFF) != 0, (word(p + 8) & 0x80000000) | word(p + 16)}; p += 20;
            check(r.packed || r.len == r.mem, "resource size");
            check(r.at >= 96 && (uint64_t)r.at + r.len <= size, "resource outside the file");
            check(all.emplace(key, r).second, "a resource key twice");
        }
        check(p == e, "index size");
    }
    // unpacked bytes in pieces
    void read(const Res& r, const std::function<void(const uint8_t*, size_t)>& to) {
        uint64_t p = r.at, e = p + r.len; Bytes b; size_t given = 0; uint64_t total = 0;
        if (!r.packed) {
            while (p < e) { b.clear(); while (p < e && b.size() < 0x8000) b.push_back(byte(p++)); to(b.data(), b.size()); }
            return;
        }
        auto next = [&] { check(p < e, "packed data ends early"); return byte(p++); };
        auto out = [&](uint8_t x) {
            b.push_back(x); total++;
            if (b.size() == 0x60000) { to(b.data() + given, b.size() - given); b.erase(b.begin(), b.begin() + 0x40000); given = b.size(); }
        };
        uint8_t h = next(); check(next() == 0xFB, "packed data mark");
        int w = h >> 7 ? 4 : 3; if (h & 1) p += w;
        uint32_t want = 0; while (w--) want = want * 256 + next();
        check(want == r.mem, "packed size");
        for (;;) {
            unsigned a = next(), lit, n = 0, back = 0;
            if (a >= 0xFC) { for (lit = a & 3; lit; lit--) out(next()); break; }
            if (a >= 0xE0) lit = (a - 0xDF) * 4;
            else if (a >= 0xC0) { unsigned x = next(), y = next(), z = next(); lit = a % 4; n = (a >> 2 & 3) * 256 + z + 5; back = (a >> 4 & 1) * 65536 + x * 256 + y + 1; }
            else if (a >= 0x80) { unsigned x = next(), y = next(); lit = x / 64; n = a % 64 + 4; back = x % 64 * 256 + y + 1; }
            else { unsigned x = next(); lit = a % 4; n = (a >> 2 & 7) + 3; back = (a >> 5 & 3) * 256 + x + 1; }
            for (; lit; lit--) out(next());
            check(!n || back <= b.size(), "packed data looks back too far"); check(total + n <= want, "packed data too long");
            for (; n; n--) out(b[b.size() - back]);
        }
        check(total == want, "packed data length"); if (b.size() > given) to(b.data() + given, b.size() - given);
    }
    Bytes whole(const Res& r) { check(r.mem <= 4u << 20, "a page script state or key table over 4 MB"); Bytes b; b.reserve(r.mem); read(r, [&](const uint8_t* p, size_t n) { b.insert(b.end(), p, p + n); }); return b; }
    const Res& need(const Key& k, const char* what) { auto i = all.find(k); if (i == all.end()) throw Wrong{what}; return i->second; }
    Key sole(uint32_t t) { Key k = {0, 0, 0}; int n = 0; for (auto& e : all) if (e.first.t == t) k = e.first, n++; check(n == 1, "not exactly one script state"); return k; }
};

struct JobLot { uint64_t id; std::wstring page; std::set<uint32_t> live; std::map<uint32_t, uint32_t> token; std::map<uint32_t, string> cname; };

// ---- merged script state
struct Class { string type, name; vector<string> args; string codes; bool listed; uint64_t sum; };
struct State {
    Package& P; uint32_t base = 0, len = 0, nc = 0, n = 0, ct = 0, ot = 0, kt = 0, nk = 0; vector<Class> cls;
    State(Package& p) : P(p) {}
    State& operator=(const State&) = delete;
    uint32_t off(uint32_t i) { return i == n ? ot : P.word((uint64_t)base + ot + 4ull * i); }
    void header(const Res& r) {
        check(!r.packed && r.len == r.mem && r.len >= 32, "script state is packed or short"); base = r.at; len = r.len;
        check(P.word(base) == 1280 && P.word(base + 4) == 0x534A424F, "script state header");
        nc = P.word(base + 8); n = P.word(base + 12); ct = P.word(base + 16); ot = P.word(base + 20); kt = P.word(base + 24);
        check(ot >= 28 && (uint64_t)ot + 4ull * n == ct && ct <= kt && (uint64_t)kt + 4 <= len, "script state tables");
        nk = P.word(base + kt); check((uint64_t)kt + 4 + 16ull * nk == len, "key table");
    }
    string typeAt(uint32_t& p, Class* c, int depth) {  // raw bytes of a type
        check(depth < 20 && p < kt, "class table"); uint32_t s = p; uint8_t k = P.byte(base + p++);
        if (k == 0 || k == 4) { string t = text(p); if (c) c->name = t; }
        else if ((k >= 1 && k <= 3) || k >> 4 == 1) { if (c) c->name = "[]"; typeAt(p, nullptr, depth + 1); }
        else { check(k >> 4 == 2, "class table type"); typeAt(p, c, depth + 1); for (int i = 0; i <= (k & 15); i++) { string a = typeAt(p, nullptr, depth + 1); if (c) c->args.push_back(a); } }
        string raw; for (uint32_t i = s; i < p; i++) raw += (char)P.byte(base + i);
        return raw;
    }
    string text(uint32_t& p) {
        uint32_t n_ = 0; for (int s = 0;; s += 7) { check(s < 28 && p < kt, "class table text"); uint8_t b = P.byte(base + p++); n_ |= (uint32_t)(b & 127) << s; if (!(b & 128)) break; }
        check(n_ <= kt - p, "class table text"); string t; while (n_--) t += (char)P.byte(base + p++);
        return t;
    }
    void classes(uint32_t known) {
        uint32_t p = ct; std::set<string> seen; check(nc <= kt - ct, "class count");
        for (uint32_t i = 0; i < nc; i++) {
            Class c; uint32_t s0 = p; c.type = typeAt(p, &c, 0); uint32_t nf = 0; uint8_t b;
            do { check(p < kt, "class table"); b = P.byte(base + p++); nf = nf << 7 | (b & 127); } while (b & 128);
            c.listed = nf != 127; if (c.listed) for (; nf; nf--) { text(p); check(p < kt, "class table"); c.codes += (char)P.byte(base + p++); }
            c.sum = 0xCBF29CE484222325ull; for (uint32_t x = s0; x < p; x++) c.sum = (c.sum ^ P.byte(base + x)) * 0x100000001B3ull;
            check(seen.insert(c.type).second || i < known, "a merged class twice"); cls.push_back(c);
        }
        check(p == kt, "class table size");
    }
    // One appended record: it must end where the next begins, with every number in range.
    Bytes rec; size_t at = 0; const JobLot* lot = nullptr; uint32_t lo = 0, hi = 0; bool loose = false, trial = false;  // trial: a reading pairs() may drop
    // A record's digest: its plain bytes, and for every number what it stands for (record of the merged file, class, key), so that
    // a page's record and its merged copy, walked one after the other, must give the same one.
    uint64_t dig = 0; const vector<uint32_t>* moved = nullptr;  // moved: page record -> merged record + 1, 0 = dropped
    void mix(uint8_t b) { dig = (dig ^ b) * 0x100000001B3ull; }
    void mix4(uint32_t v) { for (int i = 0; i < 4; i++) mix((uint8_t)(v >> 8 * i)); }
    void plain(size_t from) { for (; from < at; from++) mix(rec[from]); }
    struct Misread {};
    void got(size_t k) { if (k > rec.size() - at) throw Misread(); }
    uint32_t u4() { got(4); at += 4; return le(&rec[at - 4]); }
    uint32_t big() { uint32_t v = 0; for (int i = 0; i < 5; i++) { got(1); uint8_t b = rec[at++]; v = v << 7 | (b & 127); if (b < 128) return v; } throw Misread(); }
    void words() { size_t s0 = at; readWords(); plain(s0); }
    void readWords() { uint32_t v = 0; for (int s = 0; s < 28; s += 7) { got(1); uint8_t b = rec[at++]; v |= (uint32_t)(b & 127) << s; if (b < 128) break; } got(v); at += v; }
    uint32_t link() {
        uint32_t v = u4(); if (v > n) throw Misread();
        // a lot's record may point at its own records and at the live records the job named, at nothing else
        if (v && !loose) check((v - 1 >= lo && v - 1 < hi) || lot->live.count(v - 1), "a merged record points outside its lot");
        // a page record may point at a token only when the job maps it (the merge drops every other token)
        if (v && moved && !(*moved)[v - 1]) { if (trial) throw Misread(); throw Wrong{"a page record points at a token the job does not map (unmapped)"}; }
        mix4(v && moved ? (*moved)[v - 1] : v); return v;
    }
    const Class& klass(uint32_t v) { if (v >= nc) throw Misread(); for (char b : cls[v].type) mix((uint8_t)b); return cls[v]; }
    void value(int code, int depth) {
        static const int W[] = {0, -1, 1, 1, -1, 8, 16, 8, 2, 4, 8, 1, 4, 2, 4, 8};
        if (depth > 60 || code < 0 || code > 26) throw Misread();
        if (code < 16 && W[code] >= 0) { got(W[code]); at += W[code]; plain(at - W[code]); return; }
        if (code == 1) link();
        else if (code == 4) { got(1); size_t k = rec[at] < 0x80 ? 1 : rec[at] < 0xE0 ? 2 : 3; got(k); at += k; plain(at - k); }
        else if (code == 16) body(depth + 1);
        else if (code == 17) { uint32_t k = u4(); mix4(k); int e = element(); if (e >= 16 && e <= 17) e = 1; if (k > (e ? rec.size() - at : 1u << 20)) throw Misread(); while (k--) value(e, depth + 1); }
        else if (code == 18) klass(big());
        else if (code == 22) { uint32_t k = big(); mix((uint8_t)(k >> 31)); if (k >> 31) return; size_t to = at + k; got(k); body(depth + 1); if (at != to) throw Misread(); }
        else if (code == 23) { number(); got(1); int c = rec[at++]; mix((uint8_t)c); if (c != 3 && (c < 8 || c > 15 || c == 12)) throw Misread(); value(c, depth + 1); }
        else if (code == 24) { if (link()) link(), link(), link(); }
        else if (code == 25) { uint32_t v = u4(); if (v >= nk) throw Misread(); for (uint32_t i = 0; i < 16; i++) mix(P.byte((uint64_t)base + kt + 4 + 16ull * v + i)); }
        else if (code == 26) { uint32_t v = big(); mix(v != 0); if (v) klass(v - 1); }
        else throw Misread();
    }
    const Class& number() { got(1); if (rec[at] & 0x40) throw Misread(); return klass(big()); }  // signed: bit 6 of the first byte = negative
    int element() {
        got(1); int c = rec[at++]; mix((uint8_t)c);
        if (c == 16) klass(u4()); else if (c == 23) number(); else if (c == 17) element(); else if (c > 26 || c == 21) throw Misread();
        return c;
    }
    int argument(const string& raw) {
        static const char* const N[] = {"", "", "System.Boolean", "System.Byte", "System.Char", "System.DateTime", "System.Decimal", "System.Double", "System.Int16", "System.Int32", "System.Int64", "System.SByte", "System.Single", "System.UInt16", "System.UInt32", "System.UInt64"};
        if (raw.size() < 3 || raw[0]) return 1;
        string t = raw.substr(2); if ((uint8_t)raw[1] != t.size()) return 1;
        for (int i = 2; i < 16; i++) if (t == N[i]) return i;
        return t == "Sims3.SimIFace.ResourceKey" ? 25 : t == "System.Type" ? 26 : 1;
    }
    void pairs(const Class& c, int depth) {
        if (c.args.size() != 2) throw Misread();
        size_t s = at; bool was = loose, wasTrial = trial; uint64_t d = dig;
        for (int way = 0; way < 4; way++) {
            try {
                for (int pass = 0; pass < 2; pass++) {  // first loose: a wrong reading may hit any number; then for real
                    loose = pass ? was : true; trial = pass ? wasTrial : true; at = s; dig = d; uint32_t k = big(); mix4(k);
                    for (; k; k--) for (int x = 0; x < 2; x++) {
                        int code = argument(c.args[x]);
                        if (way >> x & 1) { if (code != 1) throw Misread(); size_t q = at; if (number().type != c.args[x]) throw Misread(); at = q; code = 23; }
                        value(code, depth + 1);
                    }
                    if (at != rec.size()) throw Misread();
                }
                trial = wasTrial; return;
            } catch (Misread&) { loose = was; trial = wasTrial; }
        }
        throw Misread();
    }
    void body(int depth) {
        const Class& c = klass(u4()); const string& t = c.name;
        static const std::set<string> never = {"Sims3.Gameplay.Actors.Sim", "Sims3.Gameplay.CAS.SimDescription", "Sims3.Gameplay.CAS.MiniSimDescription", "Sims3.Gameplay.CAS.Household", "ScriptCore.ScriptObjectGroup", "Sims3.Gameplay.Utilities.AlarmManager", "Sims3.Gameplay.Utilities.SimClockUtils", "Sims3.SimIFace.PersistStatic", "Sims3.SimIFace.PersistStatic+PersistVariable", "Sims3.Gameplay.CAS.CASLogic", "ScriptCore.TaskStateCollection"};
        check(!never.count(t), "a merged record is a Sim, household or world record");
        const string gen = "System.Collections.Generic.", cas = "Sims3.Gameplay.CAS.CAS"; auto bytes = [&](size_t k) { got(k); at += k; plain(at - k); };
        if (t == gen + "List`1" || t == gen + "Stack`1" || t == gen + "Queue`1" || t == "System.Collections.ArrayList") link();
        else if (t == gen + "Dictionary`2" || t == gen + "SortedList`2") pairs(c, depth);
        else if (t == "System.Collections.Hashtable") { uint32_t k = big(); mix4(k); for (; k; k--) link(), link(); }
        else if (t == "System.String") words();
        else if (t == "ScriptCore.Simulator" || t == "ScriptCore.SACS" || t == "Sims3.Gameplay.Core.Terrain") {}
        else if (t == "Sims3.Gameplay.Core.Lot" || t == "Sims3.Gameplay.Core.WorldLot" || t == cas + "SupernaturalData") bytes(8);
        else if (t == "Sims3.SimIFace.StateMachineClient+DriverHandleWrapper" || t == "ScriptCore.RouteHandleWrapper") { bytes(t[0] == 'S' && t[1] == 'i' ? 4 : 2); check(u4() == 0xFFFFFFFF, "a merged record holds a native handle"); }
        else if (t == "Sims3.Gameplay.Socializing.SocialRule") bytes(2), words(), words(), bytes(5), words();
        else if (t == cas + "FairyData" || t == cas + "GhostData" || t == cas + "MermaidData" || t == cas + "PlantSimData" || t == cas + "RobotData") bytes(rec.size() - at);
        else if (t == "Sims3.Gameplay.CAS.OutfitCategoryMap") { uint32_t k = u4(); mix4(k); if (k > rec.size() / 20) throw Misread(); bytes(20 * k); }
        else if (!c.codes.empty()) for (char f : c.codes) value((uint8_t)f, depth + 1);
        else if (at != rec.size()) {  // a delegate
            uint32_t k = big(); mix4(k); if (!k) throw Misread();
            while (k--) { link(); uint32_t m = link(); if (m && P.byte((uint64_t)base + off(m - 1)) != 24) throw Misread(); }
        }
    }
    uint64_t record(uint32_t i) {
        uint32_t a = off(i), b = off(i + 1); check(a < b && b <= ot && b - a <= 1u << 20, "merged record table");
        rec.resize(b - a); for (uint32_t k = 0; k < b - a; k++) rec[k] = P.byte((uint64_t)base + a + k);
        check(rec[0] != 20, "a token was left in the save");
        bool ok = true; try { at = 1; dig = 0xCBF29CE484222325ull; mix(rec[0]); value(rec[0], 0); } catch (Misread&) { ok = false; }
        if (!ok || at != rec.size()) throw Wrong{"merged record " + std::to_string(i) + " does not read"};
        return dig;
    }
};

// ---- lot record, own reader (layout: docs/handoff/save-merge-core-1211.md, "Lot record layout")
// A lot record is read forward through a window, never whole (one Rivervue lot record is over 4 MB): a byte may be read again up to
// BACK bytes behind the furthest one read; further back is an error of this reader (never a wrong byte). Packed: own RefPack
// decoder, one command at a time into a 256 KB ring (BACK + its 128 KB history + one command's output fit).
struct Cursor {
    static const uint64_t BACK = 64 << 10, RING = 256 << 10;
    Package& P; Res r; uint64_t size, top = 0, p, e; Bytes ring; bool done = false;
    Cursor(Package& pk, const Res& rs) : P(pk), r(rs), size(rs.mem), p(rs.at), e((uint64_t)rs.at + rs.len) {
        if (!r.packed) return;
        ring.resize(RING); uint8_t h = next(); check(next() == 0xFB, "packed data mark");
        int w = h >> 7 ? 4 : 3; if (h & 1) p += w;
        uint32_t want = 0; while (w--) want = want * 256 + next();
        check(want == r.mem, "packed size");
    }
    Cursor(const Cursor&) = delete; Cursor& operator=(const Cursor&) = delete;
    uint8_t next() { check(p < e, "packed data ends early"); return P.byte(p++); }
    void out(uint8_t x) { check(top < size, "packed data too long"); ring[top++ % RING] = x; }
    void step() {  // one command
        check(!done, "packed data length"); unsigned a = next(), lit, n = 0, back = 0;
        if (a >= 0xFC) { for (lit = a & 3; lit; lit--) out(next()); done = true; check(top == size, "packed data length"); return; }
        if (a >= 0xE0) lit = (a - 0xDF) * 4;
        else if (a >= 0xC0) { unsigned x = next(), y = next(), z = next(); lit = a % 4; n = (a >> 2 & 3) * 256 + z + 5; back = (a >> 4 & 1) * 65536 + x * 256 + y + 1; }
        else if (a >= 0x80) { unsigned x = next(), y = next(); lit = x / 64; n = a % 64 + 4; back = x % 64 * 256 + y + 1; }
        else { unsigned x = next(); lit = a % 4; n = (a >> 2 & 7) + 3; back = (a >> 5 & 3) * 256 + x + 1; }
        for (; lit; lit--) out(next());
        check(!n || back <= top, "packed data looks back too far");
        for (; n; n--) out(ring[(top - back) % RING]);
    }
    uint8_t operator[](uint64_t i) {
        check(i < size, "a lot record does not read");
        if (!r.packed) { if (i >= top) top = i + 1; check(top - i <= BACK, "a lot record read back too far"); return P.byte(r.at + i); }
        while (top <= i) step();
        check(top - i <= BACK, "a lot record read back too far"); return ring[i % RING];
    }
    uint32_t u4(uint64_t i) { uint32_t v = 0; for (int k = 4; k--;) v = v << 8 | (*this)[i + k]; return v; }
    uint32_t u2(uint64_t i) { return (uint32_t)(*this)[i + 1] << 8 | (*this)[i]; }
    uint64_t u8(uint64_t i) { return (uint64_t)u4(i + 4) << 32 | u4(i); }
    void finish() { if (r.packed) while (!done) step(); }  // the whole packed stream must decode to its size, read or not
};
const uint32_t HEAD[] = {0x54CB7EBB, 0x2954E734, 0xEE17C6AD, 0x23177498, 0x1A8FEB14, 0x2EF1E401, 0xDA6C50FD, 0x50B3D17C, 0xC807312A, 0x3FC40859, 0x461922C8, 0x3AE9A8E7, 0x22706EFA, 0x61BD317C, 0xC602CD31, 0x80D91E9E};
size_t headOf(Cursor& r, size_t q, size_t e) {  // end of the object head at q, 0 = none
    if (q + 22 > e || r.u4(q + 8) != 10) return 0;
    uint32_t k = r.u4(q + 12); if (!k || k > 16 || q + 22 + 4ull * k > e) return 0;
    for (uint32_t i = 0; i < k; i++) if (std::find(std::begin(HEAD), std::end(HEAD), r.u4(q + 16 + 4 * i)) == std::end(HEAD)) return 0;
    return q + 22 + 4 * k;
}
struct Objects { size_t group = 0, sec = 0, end = 0; uint32_t groupRec = 0; vector<size_t> at; };
Objects lotRead(Cursor& r, vector<uint64_t>* ids) {  // ids: each object's id is added
    size_t p = 0, size = (size_t)r.size; auto u = [&]() { check(p + 4 <= size, "a lot record does not read"); p += 4; return r.u4(p - 4); };
    check(u() == 20, "lot record version");
    for (int t = 0; t < 2; t++) for (uint32_t k = u(); k; k--) { u(); uint64_t c = u(); check(c * 12 <= size - p, "lot record key table"); p += (size_t)c * 12; }
    check(p + 16 <= size, "a lot record does not read"); p += 16;
    check(!u() && !u(), "a lot record holds a script stream");
    Objects o; o.group = p; o.groupRec = u(); uint32_t span = u(); check(span >= 4 && span <= size - p, "lot object section");
    o.end = p + span; uint32_t count = u(); o.sec = p;
    for (size_t q = p; q < o.end; q++) if (headOf(r, q, o.end)) { o.at.push_back(q); if (ids) ids->push_back(r.u8(q)); }
    check(o.at.size() == count && (count ? o.at[0] == p : p == o.end), "lot object count");
    size_t e = o.end; check(e + 4 <= size && r.u2(e) == 0x101, "lot shared sections");
    uint32_t k = r.u2(e + 2); e += 4;
    while (k--) { check(e + 8 <= size && r.u4(e + 4) <= size - e - 8, "lot shared section"); e += 8 + r.u4(e + 4); }
    check(e == size, "bytes after a lot record");
    return o;
}
bool isName(Cursor& r, size_t at, uint32_t n) {
    for (uint32_t i = 0; i < n; i++) {
        uint8_t c = r[at + i]; bool letter = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_';
        if (!letter && !(i && ((c >= '0' && c <= '9') || c == '.' || c == '+' || c == '`'))) return false;
    }
    return true;
}
// the object's script part: u32 6, u32 length, class name, u8, script record, task entry. at = offset of the script record, 0 = none;
// rec and task are its two numbers. A name over 4 KB is no class name here (the window): such a part reads as none, so a writer that
// took one is caught as "does not read".
struct Script { size_t at = 0; string name; uint32_t rec = 0, task = 0; };
Script scriptOf(Cursor& r, size_t q, size_t to) {
    size_t b = headOf(r, q, to); uint32_t k = r.u4(q + 12); bool has = false; while (k--) has |= r.u4(q + 16 + 4 * k) == 0x23177498;
    Script s; int hits = 0;
    if (has) for (size_t x = b; x + 17 <= to; x++) {
        if (r.u4(x) != 6) continue;
        uint32_t n = r.u4(x + 4); if (n > to - x - 17 || n > 4096) continue;
        if (n ? !isName(r, x + 8, n) : r.u4(x + 9) != 0xFFFFFFFF || r.u4(x + 13) != 0xFFFFFFFF) continue;
        hits++; s.at = x + 9 + n; s.name.clear(); for (uint32_t i = 0; i < n; i++) s.name += (char)r[x + 8 + i];
        s.rec = r.u4(s.at); s.task = r.u4(s.at + 4);
    }
    check(hits == (has ? 1 : 0), "an object's script part does not read");
    return s;
}

std::wstring wide(const string& s) {  // UTF-8
    std::wstring w;
    for (size_t i = 0; i < s.size();) {
        uint32_t c = (uint8_t)s[i++]; int more = c >= 0xF0 ? 3 : c >= 0xE0 ? 2 : c >= 0xC0 ? 1 : 0; if (more) c &= 0x3F >> more;
        while (more-- && i < s.size()) c = c << 6 | ((uint8_t)s[i++] & 63);
        if (c > 0xFFFF) w += (wchar_t)(0xD7C0 + (c >> 10)), c = 0xDC00 | (c & 0x3FF);
        w += (wchar_t)c;
    }
    return w;
}

void verify(const wchar_t* job) {
    std::wstring work, out; vector<JobLot> lots;
    {
        FILE* f = nullptr; check(!_wfopen_s(&f, job, L"rb") && f, "cannot open the job"); string all; char rd[4096]; size_t k;
        while ((k = fread(rd, 1, sizeof rd, f)) > 0) all.append(rd, k);
        fclose(f);
        bool first = true;
        for (size_t s = 0; s < all.size();) {
            size_t e = std::min(all.find('\n', s), all.size()); string l = all.substr(s, e - s); s = e + 1; if (!l.empty() && l.back() == '\r') l.pop_back();
            if (first) { check(l == "savemerge 2", "job version"); first = false; continue; }
            if (l.rfind("work ", 0) == 0) work = wide(l.substr(5));
            if (l.rfind("out ", 0) == 0) out = wide(l.substr(4));
            if (l.rfind("lot ", 0) == 0) { size_t q = l.find(" npc "); check(q != string::npos, "job lot"); JobLot j; j.id = std::stoull(l.substr(4, q - 4), nullptr, 16); j.page = wide(l.substr(q + 5)); lots.push_back(j); }
            if (l.rfind("map ", 0) == 0) {  // map <page token> <save record> <class>
                check(!lots.empty(), "job map"); JobLot& j = lots.back(); size_t a = l.find(' ', 4), b = a == string::npos ? a : l.find(' ', a + 1);
                check(b != string::npos && b + 1 < l.size() && l.find(' ', b + 1) == string::npos, "job map line");
                uint32_t pg = (uint32_t)std::stoul(l.substr(4, a - 4)), to = (uint32_t)std::stoul(l.substr(a + 1, b - a - 1));
                check(j.token.insert({pg, to}).second, "a page token mapped twice"); j.cname[pg] = l.substr(b + 1);
                check(j.live.insert(to).second, "a save record mapped twice in one lot");
            }
        }
    }
    const uint32_t OBJ = 0x06B981ED, LOT = 0x4D1A5589, KEYS = 0x05ED1226, KG = 0xF0B54D;
    Package A, M; A.open(work.c_str()); M.open(out.c_str());
    // the file: no two resources overlap, nothing after the index
    vector<std::pair<uint64_t, uint64_t>> spans; for (auto& e : M.all) if (e.second.len) spans.push_back({e.second.at, (uint64_t)e.second.at + e.second.len});
    spans.push_back({M.word(64), (uint64_t)M.word(64) + M.word(44)}); std::sort(spans.begin(), spans.end());
    for (size_t i = 1; i < spans.size(); i++) check(spans[i].first >= spans[i - 1].second, "resources overlap");
    check(spans.back().second == M.size && spans.back().first == M.word(64), "bytes after the index");
    for (int i = 0; i < 96; i += 4) if (i != 36 && i != 44 && i != 64) check(A.word(i) == M.word(i), "package header changed");
    // every resource of the save: kept byte for byte, or one the job replaces
    std::set<Key> replaced; Key ok = A.sole(OBJ); replaced.insert(ok);
    for (auto& l : lots) { check(replaced.insert({LOT, 0, l.id}).second, "a job lot twice"); replaced.insert({KEYS, KG, l.id}); }
    for (auto& e : M.all) check(replaced.count(e.first) ? e.second.flags == 0x80010000 : A.all.count(e.first) != 0, "a resource nobody asked for, or wrong index flags");
    for (auto& e : A.all) {
        const Res &x = e.second, &y = M.need(e.first, "a resource of the save is missing"); if (replaced.count(e.first)) continue;
        check(x.flags == y.flags, "index flags");
        check(x.len == y.len && x.mem == y.mem && x.packed == y.packed, "a kept resource changed size");
        for (uint32_t i = 0; i < x.len; i++) if (A.byte((uint64_t)x.at + i) != M.byte((uint64_t)y.at + i)) throw Wrong{"a kept resource changed"};
    }
    // script state: the save's own records and tables come first, unchanged
    State S(M); check(!(M.sole(OBJ) < ok) && !(ok < M.sole(OBJ)), "script state key"); S.header(M.need(ok, "no script state"));
    Bytes h; uint32_t a0 = 0, n0 = 0, c0 = 0, o0 = 0, k0 = 0, nk0 = 0;
    A.read(A.need(ok, "no script state"), [&](const uint8_t* p, size_t n) {
        for (size_t i = 0; i < n; i++, a0++) {
            if (a0 < 28) { h.push_back(p[i]); if (a0 == 27) c0 = le(&h[16]), n0 = le(&h[12]), o0 = le(&h[20]), k0 = le(&h[24]); continue; }
            if (a0 >= k0 && a0 < k0 + 4) { nk0 |= (uint32_t)p[i] << 8 * (a0 - k0); continue; }
            uint32_t to = a0 < o0 ? a0 : a0 < c0 ? a0 - o0 + S.ot : a0 < k0 ? a0 - c0 + S.ct : a0 - k0 + S.kt;
            check(to < S.len && M.byte((uint64_t)S.base + to) == p[i], "a record or table of the save changed");
        }
    });
    uint32_t nc0 = le(&h[8]); check(S.n >= n0 && S.nc >= nc0 && S.nk >= nk0 && S.ot >= o0 && le(&h[0]) == 1280, "the save's counts shrank");
    S.classes(nc0);
    // each map names a record of the save (kept as it was, compared above) that is an object of the class its line names: not the
    // reference record EA appends for an object listed twice (docs/handoff/save-merge-re-1222.md B1), not an empty one, not another class
    for (auto& l : lots) for (auto& t : l.token) {
        check(t.second < n0, "a map names a record outside the save");
        uint64_t va = (uint64_t)S.base + S.off(t.second);
        check(M.byte(va) == 16 && M.word(va + 1) < S.nc && S.cls[M.word(va + 1)].name == l.cname.at(t.first), "a map names a save record that is not an object of its class");
    }
    std::set<uint64_t> fresh; for (uint32_t i = nc0; i < S.nc; i++) fresh.insert(S.cls[i].sum);  // classes no page was seen to bring yet
    // lots: one record each, objects once in the whole save, scripts inside the appended part
    vector<uint64_t> ids; std::set<uint32_t> scripts; vector<uint32_t> first; uint32_t nextRec = n0;
    for (auto& e : M.all) if (e.first.t == LOT) { Cursor r(M, e.second); lotRead(r, &ids); r.finish(); }
    std::sort(ids.begin(), ids.end()); check(std::adjacent_find(ids.begin(), ids.end()) == ids.end(), "an object id twice");
    // the save's own task list (ScriptCore.TaskStateCollection: u32 257, count, list offset, ...; -1 = free entry)
    uint64_t st = 0, stEnd = 0;
    for (uint32_t i = 0; i < n0; i++) {
        uint64_t a = (uint64_t)S.base + S.off(i); if (M.byte(a) != 16 || M.word(a + 1) >= S.nc || S.cls[M.word(a + 1)].name != "ScriptCore.TaskStateCollection") continue;
        check(!st, "the save has two task lists"); st = a + 5; stEnd = (uint64_t)S.base + S.off(i + 1);
    }
    auto saveFree = [&](uint32_t t) { return st && stEnd - st >= 20 && M.word(st) == 257 && t < M.word(st + 4) && M.word(st + 8) + 4ull * t + 4 <= stEnd - st && M.word(st + M.word(st + 8) + 4ull * t) == 0xFFFFFFFF; };
    for (auto& l : lots) {
        Package P; P.open(l.page.c_str()); vector<uint32_t> tasks;
        // where each record of the page must have gone: a token to its live record, its task states nowhere, the rest on from nextRec
        {
            Res pr = P.need(P.sole(OBJ), "page"); P.held = P.whole(pr); pr.at = 0; pr.len = pr.mem = (uint32_t)P.held.size(); pr.packed = false;
            State Q(P); Q.header(pr); Q.classes(Q.nc); Q.loose = true;
            for (auto& c : Q.cls) fresh.erase(c.sum);
            vector<uint32_t> moved(Q.n, 0); S.lot = &l; S.lo = nextRec;
            for (uint32_t i = 0; i < Q.n; i++) {
                uint32_t q = Q.off(i); check(q < Q.ot, "page record"); uint8_t tag = P.byte(q);
                if (tag == 20) { auto t = l.token.find(i); if (t != l.token.end()) moved[i] = t->second + 1; continue; }
                if (tag == 16 && q + 5 <= Q.ot) { uint32_t c = P.word(q + 1); check(c < Q.nc, "page record class"); if (Q.cls[c].name == "ScriptCore.TaskStateCollection") {
                    uint32_t e = Q.off(i + 1); check(tasks.empty() && e >= q + 25 && P.word(q + 5) == 257, "page task list");
                    uint32_t k = P.word(q + 9), lo = P.word(q + 13); check(lo >= 20 && lo <= e - q - 5 && k <= (e - q - 5 - lo) / 4, "page task list");
                    for (uint32_t j = 0; j < k; j++) tasks.push_back(P.word(q + 5 + lo + 4 * j));
                    continue;
                } }
                moved[i] = ++nextRec;
            }
            S.hi = nextRec; check(S.hi <= S.n, "records are missing"); Q.moved = &moved;
            for (auto& t : l.token) check(t.first < Q.n && P.byte(Q.off(t.first)) == 20, "a map names a page record that is not a token");
            for (uint32_t i = 0; i < Q.n; i++) if (P.byte(Q.off(i)) != 20 && moved[i]) { uint64_t want = Q.record(i); check(S.record(moved[i] - 1) == want, "a merged record differs from its page"); }
            Bytes().swap(P.held);
        }
        // the lot record equals the page's outside the group and script numbers: three passes, each through fresh windows
        Key lk = {LOT, 0, l.id}; const Res &mr = M.need(lk, "a job lot is missing"), &pl = P.need(lk, "page lot record");
        check(mr.mem == pl.mem, "a merged lot record differs from its page");
        Objects o, op;
        { Cursor r(M, mr), q(P, pl); o = lotRead(r, nullptr); op = lotRead(q, nullptr); r.finish(); q.finish(); }
        check(o.at == op.at && o.group == op.group && o.end == op.end && !o.at.empty(), "a merged lot has other objects than its page");
        vector<size_t> skip;  // 4-byte fields the merge rewrote: compared by meaning here, not as bytes below
        uint32_t g = o.groupRec; check(g < n0, "a lot's script group"); uint64_t ga = (uint64_t)S.base + S.off(g);
        check(M.byte(ga) == 16 && M.word(ga + 1) < S.nc && S.cls[M.word(ga + 1)].name == "ScriptCore.ScriptObjectGroup" && M.word(ga + 5) == (uint32_t)l.id && M.word(ga + 9) == (uint32_t)(l.id >> 32), "a lot's script group is not its own");
        skip.push_back(o.group);
        {
            Cursor r(M, mr), q(P, pl);
            for (size_t i = 0; i < o.at.size(); i++) {
                size_t to = i + 1 < o.at.size() ? o.at[i + 1] : o.end; Script s = scriptOf(r, o.at[i], to), sp = scriptOf(q, o.at[i], to);
                check(s.at == sp.at && s.name == sp.name, "an object's script part moved");
                if (s.name.empty()) continue;  // none, or -1 / -1: compared as bytes below
                uint32_t v = s.rec; check(v >= S.lo && v < S.hi, "an object's script is not its lot's");
                uint64_t va = (uint64_t)S.base + S.off(v); check(M.byte(va) == 16 && M.word(va + 1) < S.nc && S.cls[M.word(va + 1)].name == s.name, "an object's script is not its lot's record of that class");
                check(scripts.insert(v).second, "two objects share a script"); skip.push_back(s.at);
                uint32_t pt = sp.task, mt = s.task;
                if (pt == 0xFFFFFFFF) continue;  // the page's own "reset at load", compared as bytes
                check(pt < tasks.size() && tasks[pt] == 0xFFFFFFFF, "an object with a sleeping task");
                check(saveFree(mt), "an object's task entry is not a free one of the save"); skip.push_back(s.at + 4);
            }
        }
        {
            std::sort(skip.begin(), skip.end()); Cursor r(M, mr), q(P, pl); size_t k = 0;
            for (uint64_t i = 0; i < r.size; i++) {
                while (k < skip.size() && skip[k] + 4 <= i) k++;
                if ((k < skip.size() && i >= skip[k]) || r[i] == q[i]) continue;
                throw Wrong{"a merged lot record differs from its page"};
            }
            r.finish(); q.finish();
        }
        Key kk = {KEYS, KG, l.id}; check(M.whole(M.need(kk, "a lot's key table is missing")) == P.whole(P.need(kk, "page key table")), "a lot's key table differs from its page");
    }
    check(nextRec == S.n, "records nobody brought"); check(fresh.empty(), "a class no page brought");
}
}  // namespace

// 0 = the merged file is good, else the reason.
const char* SaveMergeVerify(const wchar_t* job) {
    static char why[256]; string s;
    try { verify(job); return nullptr; }
    catch (Wrong& w) { s = w.what; }
    catch (State::Misread&) { s = "a merged record does not read"; }
    catch (std::exception& e) { s = e.what(); }
    strncpy_s(why, ("verify: " + s).c_str(), _TRUNCATE); return why;
}
