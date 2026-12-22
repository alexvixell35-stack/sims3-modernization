#!/usr/bin/env python3
"""tuning-default-check: which tunables does a branch quote with the default of EA's code instead of the shipped value?

A [Tunable] field has a default in the decompiled code, and the game overwrites it at load from its tuning XML. For many
fields the two differ, so "kSomething (5)" read off the code can be wrong in the shipped game. This check lists those.

Usage: python3 -I tools/static/tuning-default-check.py (--game <dir> | --tuning <dir>) [options] [<rev> ...]
  --game <dir>        the game folder; its GameplayData.package is read (read only)
  --tuning <dir>      or: a folder written by tools/static/tuning-xml-dump.py
  --decompiled <dir>  decompiled gameplay code (default: game-copy/decompiled of this repo)
  --base <rev>        compare against the merge base with this (default upstream/main)
  --mentions          also list differing tunables that are named without either value (never a failure)
  --list <regex>      no branch: print class, field, default and shipped value of the differing tunables that match
  <rev> ...           branches or commits, read from git; none: the working tree, with files not yet added
  --self-check        run the built-in rows (no game copy needed)
Exit code 1 when a quote with the default is found.

What counts as a quote: an added line of a doc, a data file, a queue, a repro note, or a comment or string in C#, with the
field's name (or EA's property of the same name without the k) and, within 90 characters (the next and the previous added line count too), the default as a number of its own,
while the shipped value is not there. An array counts when all its different values are there.
Lines with "code default" or "default in the code" next to the name are left out: they mean the default.

What it cannot see: a value quoted without the field's name ("the 5 days"), or a conclusion drawn from it. So for each hit
read the whole doc and the fix, not only the line. Fields without tuning XML keep their code default and are never listed.

The XML of a class has the FNV-64 hash of its full name (Outer+Inner for a nested class) as its instance.
Nothing of the game is stored in this repo: both sides are read from the user's own copy at every run.
"""
import importlib.util, os, re, subprocess, sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
NEAR = 90
NUM = re.compile(r"(?<![\w.])-?\d+(?:\.\d+)?(?![\w]|\.\d)")
TEXT_EXT = (".md", ".json", ".csv", ".txt", ".xml", ".ts", ".py")


def fnv64(s):
    h = 0xCBF29CE484222325
    for c in s.lower().encode():
        h = ((h * 0x100000001B3) & 0xFFFFFFFFFFFFFFFF) ^ c
    return h


def norm(text):
    """A tuning value as a tuple of floats or lower-case words; None when it holds no value."""
    out = []
    for part in re.split(r"[,\s]+", text.strip().strip("{}").strip()):
        part = part.strip().strip('"')
        if not part:
            continue
        try:
            out.append(float(re.sub(r"(?<=[\d.])[fFdDuUlLmM]+$", "", part)))
        except ValueError:
            out.append(part.split(".")[-1].lower())
    return tuple(out) or None


CLASS = re.compile(r"\b(?:class|struct)\s+(\w+)")
FIELD = re.compile(r"\bstatic\s+(?:readonly\s+)?[\w.<>\[\], ]+?\s+(k?\w+)\s*(?:=\s*(.*?))?;", re.S)


def class_defaults(src):
    """(class path, field) -> default, for the [Tunable] fields of one decompiled file."""
    ns = re.search(r"^namespace\s+([\w.]+)", src, re.M)
    ns = ns.group(1) + "." if ns else ""
    out, stack, depth, pending, tunable, i = {}, [], 0, None, False, 0
    lines = src.split("\n")
    path = lambda: ns + "+".join(n for n, _ in stack)
    while i < len(lines):
        line = lines[i]
        s = line.strip()
        bare = re.sub(r'"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])\'|//.*', '""', line)
        if s.startswith("[Tunable]") or re.match(r"\[(?:\w+,\s*)*Tunable\b", s):
            tunable = True
        elif not s.startswith("["):
            m = CLASS.search(bare)
            if m and "(" not in bare[:m.start()]:
                pending = m.group(1)
            elif tunable and stack:
                stmt = line
                while ";" not in stmt and i + 1 < len(lines):
                    i += 1
                    stmt += "\n" + lines[i]
                f = FIELD.search(stmt)
                if f:
                    out[path(), f.group(1)] = f.group(2)
                i += 1
                tunable = False
                continue
            else:
                a = re.match(r"(k\w+)\s*=\s*(.*);$", s)  # static constructor
                if a and stack and (path(), a.group(1)) in out and out[path(), a.group(1)] is None:
                    out[path(), a.group(1)] = a.group(2)
            if s:
                tunable = False
        for c in bare:
            if c == "{":
                depth += 1
                if pending:
                    stack.append((pending, depth))
                    pending = None
            elif c == "}":
                if stack and stack[-1][1] == depth:
                    stack.pop()
                depth -= 1
        i += 1
    res = {}
    for k, v in out.items():
        if v is None:
            continue
        v = re.sub(r"^new\s+[\w.<>]+\s*(?:\[[^\]]*\])+\s*", "", v.strip())
        v = re.sub(r"\((?:uint|int|float|long|ulong|byte|short)\)", "", v)
        if "new " in v or "(" in v:
            continue  # built from something else
        n = norm(v)
        if n:
            res[k] = n
    return res


def load_defaults(root):
    out = {}
    for d, _, files in os.walk(root):
        for f in files:
            if f.endswith(".cs"):
                with open(os.path.join(d, f), encoding="utf-8-sig", errors="replace") as h:
                    src = h.read()
                if "[Tunable" in src:
                    out.update(class_defaults(src))
    return out


def shipped_values(data):
    try:
        root = ET.fromstring(data)
    except ET.ParseError:
        return {}
    cur = root.find("Current_Tuning")
    if cur is None:
        return {}
    return {e.tag: norm(e.get("value")) for e in cur if e.get("value") is not None}


def load_xml(game, folder):
    """class-name hash -> field -> shipped value"""
    out = {}
    if folder:
        for f in os.listdir(folder):
            if re.fullmatch(r"[0-9a-f]{16}\.xml", f):
                with open(os.path.join(folder, f), "rb") as h:
                    out[int(f[:16], 16)] = shipped_values(h.read())
        return out
    spec = importlib.util.spec_from_file_location("tuning_xml_dump", os.path.join(HERE, "tuning-xml-dump.py"))
    dump = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(dump)
    for d, _, files in os.walk(game):
        for f in files:
            if f.lower() == "gameplaydata.package":
                for inst, data in dump.resources(os.path.join(d, f)):
                    out[inst] = shipped_values(data)
    return out


def same(a, b):
    if a == b:
        return True
    words = {0.0: "false", 1.0: "true"}
    return len(a) == len(b) and all(x == y or words.get(x, x) == words.get(y, y) for x, y in zip(a, b))


def differing(defaults, xml):
    """field -> [(class, default, shipped)]"""
    out = {}
    for (cls, field), dflt in defaults.items():
        ship = xml.get(fnv64(cls), {}).get(field)
        if ship and not same(dflt, ship):
            out.setdefault(field, []).append((cls, dflt, ship))
    return out


def show(v):
    return ", ".join("%g" % x if isinstance(x, float) else x for x in v)


def quoted(window, value):
    """All different numbers (or words) of value stand in the window as tokens of their own."""
    nums = {float(m) for m in NUM.findall(window)}
    words = set(re.findall(r"[a-z]\w*", window.lower()))
    # a loss of -1 is often written "loses 1"
    return all((x in nums or -x in nums) if isinstance(x, float) else x in words for x in set(value))


def check_lines(lines, diff, mentions=False):
    """lines: [(line number, text)] added lines of one file. Yields (kind, line, field, class, default, shipped)."""
    for i, (no, text) in enumerate(lines):
        for m in re.finditer(r"\b[A-Za-z]\w{4,}", text):
            field = m.group(0)
            if field not in diff:
                # EA's read-only property of a private field: PhoneService.HourItsTooLateToCall for kHourItsTooLateToCall
                if not field[0].isupper() or len(field) < 10 or "k" + field not in diff:
                    continue
                field = "k" + field
            prev = lines[i - 1][1] if i and lines[i - 1][0] == no - 1 else ""
            nxt = lines[i + 1][1] if i + 1 < len(lines) and lines[i + 1][0] == no + 1 else ""
            joined = prev + " " + text + " " + nxt
            at = len(prev) + 1 + m.start()
            end = at + len(m.group(0))
            window = joined[max(0, at - NEAR):at] + " " + joined[end:end + NEAR]
            wide = window + joined[end + NEAR:end + 3 * NEAR]  # the shipped values of an array can stand a table column further
            if re.search(r"code default|default in (?:the|EA's) code", window, re.I):
                continue
            hits = [(c, d, s) for c, d, s in diff[field] if quoted(window, d) and not quoted(wide if len(s) > 2 else window, s)]
            if len(hits) == len(diff[field]) or (hits and any(c.split(".")[-1].split("+")[0] in joined for c, _, _ in hits)):
                for c, d, s in hits:
                    yield "DEFAULT", no, field, c, d, s
            elif mentions and not any(quoted(window, s) for _, _, s in diff[field]):
                for c, d, s in diff[field]:
                    yield "MENTION", no, field, c, d, s


def git(repo, *args):
    return subprocess.run(["git", "-C", repo, *args], capture_output=True, check=True).stdout.decode("utf-8", "replace")


def added_lines(repo, base, rev):
    """file -> [(line number, text)]"""
    mb = git(repo, "merge-base", base, rev or "HEAD").strip()
    out, cur, no = {}, None, 0
    for l in git(repo, "diff", "--unified=0", "--no-color", "--no-ext-diff", mb, *([rev] if rev else [])).split("\n"):
        if l.startswith("+++ "):
            cur = l[6:] if l.startswith("+++ b/") else None
        elif l.startswith("@@"):
            no = int(re.search(r"\+(\d+)", l).group(1))
        elif l.startswith("+") and cur:
            out.setdefault(cur, []).append((no, l[1:]))
            no += 1
    if not rev:
        for f in git(repo, "ls-files", "--others", "--exclude-standard").split("\n"):
            if f:
                with open(os.path.join(repo, f), encoding="utf-8", errors="replace") as h:
                    out[f] = list(enumerate(h.read().split("\n"), 1))
    return out


def readable(path, lines):
    if path.endswith(TEXT_EXT):
        return lines
    if path.endswith(".cs"):  # only comments and strings: code that uses the field reads the live value
        keep = []
        for no, t in lines:
            parts = re.findall(r'"(?:\\.|[^"\\])*"|//.*', t)
            keep.append((no, " ".join(parts)))
        return keep
    return []


def self_check():
    src = """namespace A.B;
public class Outer : Base
{
	public class Inner
	{
		[Tunable]
		[TunableComment("Range: 1. { x")]
		private static float kTime = 30f;
	}
	[Tunable]
	private static int kDays = 5;
	[Tunable]
	private static int[] kChips;
	[Tunable]
	public static bool kFlag = false;
	private static int kPlain = 3;
	static Outer()
	{
		kChips = new int[2] { 10, 12 };
	}
}
"""
    d = class_defaults(src)
    assert d == {("A.B.Outer+Inner", "kTime"): (30.0,), ("A.B.Outer", "kDays"): (5.0,), ("A.B.Outer", "kFlag"): ("false",),
                 ("A.B.Outer", "kChips"): (10.0, 12.0)}, d
    xml = {fnv64("A.B.Outer"): shipped_values(b'<base><Current_Tuning><kDays value="4"/><kFlag value="False"/><kChips value="1, 2"/></Current_Tuning></base>'),
           fnv64("A.B.Outer+Inner"): shipped_values(b'<base><Current_Tuning><kTime value="90.0"/></Current_Tuning></base>')}
    diff = differing(d, xml)
    assert sorted(diff) == ["kChips", "kDays", "kTime"], diff
    diff["kLongEnoughName"] = [("A.B.Outer", (7.0,), (8.0,))]
    k = lambda *t: [(h[0], h[2]) for h in check_lines(list(enumerate(t, 1)), diff, True)]
    assert k("up to `kDays` (5)") == [("DEFAULT", "kDays")]
    assert k("up to `kDays` (4)") == [] and k("`kDays` 4, not 5") == []
    assert k("`kDays` (code default 5)") == []
    assert k("up to `kDays`") == [("MENTION", "kDays")] and k("`kDays` is 15, docs/5.5, s5") == [("MENTION", "kDays")]
    assert k("the alarm waits `kTime`", "(30 minutes)") == [("DEFAULT", "kTime")]
    assert k("`kChips` 10") == [("MENTION", "kChips")] and k("`kChips` 10, 12") == [("DEFAULT", "kChips")]
    assert k("`Outer.LongEnoughName` is 7") == [("DEFAULT", "kLongEnoughName")]
    assert readable("a.cs", [(1, 'x = kDays * 5; // kDays 5')]) == [(1, "// kDays 5")]
    print("tuning-default-check: self-check OK")


def main():
    args = sys.argv[1:]
    if "--self-check" in args:
        return self_check()
    opt = {"--game": None, "--tuning": None, "--decompiled": None, "--base": "upstream/main", "--repo": os.path.dirname(os.path.dirname(HERE)), "--list": None}
    revs, mentions = [], False
    while args:
        a = args.pop(0)
        if a in opt and args:
            opt[a] = args.pop(0)
        elif a == "--mentions":
            mentions = True
        elif a.startswith("-"):
            sys.exit(__doc__)
        else:
            revs.append(a)
    if not (opt["--game"] or opt["--tuning"]):
        sys.exit("give --game <dir> or --tuning <dir>; see --help")
    dec = opt["--decompiled"] or os.path.join(opt["--repo"], "game-copy", "decompiled")
    defaults, xml = load_defaults(dec), load_xml(opt["--game"], opt["--tuning"])
    diff = differing(defaults, xml)
    if not defaults or not xml:
        sys.exit("nothing to compare: %d defaults in %s, %d tuning files" % (len(defaults), dec, len(xml)))
    print("%d tunables with a default, %d tuning files, %d shipped values differ from the code" % (len(defaults), len(xml), sum(map(len, diff.values()))))
    if opt["--list"]:
        for field in sorted(diff):
            for c, d, s in diff[field]:
                if re.search(opt["--list"], c + "." + field):
                    print("%s.%s: code %s, shipped %s" % (c, field, show(d), show(s)))
        return
    bad = 0
    for rev in revs or [None]:
        hits = []
        for path, lines in added_lines(opt["--repo"], opt["--base"], rev).items():
            for kind, no, field, c, d, s in check_lines(readable(path, lines), diff, mentions):
                hits.append("  %s %s:%d %s: code %s, shipped %s (%s)" % (kind, path, no, field, show(d), show(s), c))
                bad += kind == "DEFAULT"
        print("%s: %d" % (rev or "working tree", len(hits)))
        for h in dict.fromkeys(hits):
            print(h)
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
