// A re-cloud that is refused, cancelled or fails destroys nothing: the spawn-gate clear runs only in the page-in check of a written row.
// Mutant: put SgClear back before the write in CloudedRecloud.cs -> FAIL.
import { readFileSync } from "node:fs";
import { join } from "node:path";

const read = (f: string) => readFileSync(join(import.meta.dirname, "..", "mods/ts3fixes/src", f), "utf8");
const CLEAR = 'if (skip == null) SgClear(lot, null, "recloud", owed);';

// mutant: ["a second clear call accepted", "length === 1],", "length >= 1],"]
// mutant: ["missing write accepted", "write > 0 && ", ""]
// mutant: ["missing fail-write path accepted", "failed > write && ", ""]
// mutant: ["clear owed before the write accepted", "&& due > failed]", "]"]
// mutant: ["missing page-in compare accepted", "cmp > 0 && ", ""]
// mutant: ["clear before the page-in compare accepted", "c > cmp && ", ""]
// mutant: ["clear after the catch-up accepted", "c < rc.indexOf(\"CxRecloud(lot, k.Id\")", "true"]
// mutant: ["owed entry removed outside the check accepted", "&& !sg.includes(\"sSgDue.Remove\")", ""]
// mutant: ["world quit keeps the owed list", "sg.includes(\"sSgDue.Clear();\")]", "true]"]
function judge(rc: string, sg: string): [string, boolean][] {
  const write = rc.indexOf("CloudedIc.OutWrite("), failed = rc.indexOf("fail write ", write), due = rc.indexOf("sSgDue[id] = ");
  const c = rc.indexOf(CLEAR), cmp = rc.indexOf("census=\" + (equal");
  return [
    ["one SgClear call in the re-cloud code (the page-in check)", (rc.match(/\bSgClear\s*\(/g) || []).length === 1],
    ["clear is owed only after a successful write", write > 0 && failed > write && due > failed],
    ["only an owed lot is cleared, after the page-in compare and before the catch-up", cmp > 0 && c > cmp && c < rc.indexOf("CxRecloud(lot, k.Id") && !sg.includes("sSgDue.Remove")],
    ["world quit drops the owed list", sg.includes("sSgDue.Clear();")],
  ];
}

const rc = read("CloudedRecloud.cs"), sg = read("CloudedSpawnGate.cs");
const checks = judge(rc, sg);
// each check must fail on a source broken its way (a replace that finds nothing leaves the source good, so it fails here too)
const moved = rc.replace(CLEAR, "");
const broken: [string, number, string, string?][] = [
  ["SgClear before the write", 0, rc.replace("CloudedIc.OutWrite(", "SgClear(lot); CloudedIc.OutWrite(")],
  ["no write", 1, rc.replaceAll("CloudedIc.OutWrite(", "Gone(")],
  ["no fail-write path", 1, rc.replaceAll("fail write ", "")],
  ["clear owed before the write", 1, "// sSgDue[id] = x\n" + rc],
  ["no page-in compare", 2, rc.replaceAll("census=\" + (equal", "")],
  ["clear before the compare", 2, "  " + CLEAR + "\n" + moved],
  ["clear after the catch-up", 2, moved + CLEAR],
  ["unguarded clear", 2, rc.replace(CLEAR, 'SgClear(lot, null, "recloud", owed);')],
  ["owed entry removed by the clear code", 2, rc, sg + "sSgDue.Remove(x);"],
  ["owed list kept on world quit", 3, rc, sg.replace("sSgDue.Clear();", "")],
];
for (const [name, i, r, g] of broken) checks.push(["rejects: " + name, !judge(r, g ?? sg)[i][1]]);
let bad = 0;
for (const [name, ok] of checks) { console.log((ok ? "PASS " : "FAIL ") + name); if (!ok) bad++; }
process.exit(bad ? 1 : 0);
