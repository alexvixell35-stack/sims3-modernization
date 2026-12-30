using System;
using System.Collections.Generic;
using Ts3Fixes;

// docs/370 sec. 159.2: a fake career tree for CloudedRhGateCore.Overrides (EA override, mod subclass of it, hiding, abstract, open generic,
// other signature, unrelated class, skipped type, protected override)
class FBase { public virtual void Leave(int r) { } protected virtual void LeaveP(int r) { } }
class FMed : FBase { public override void Leave(int r) { } }
class FMod : FMed { public override void Leave(int r) { } }
class FNoOv : FMed { }
abstract class FAbs : FBase { public abstract override void Leave(int r); }
class FHide : FBase { public new virtual void Leave(int r) { } }
class FGen<T> : FBase { public override void Leave(int r) { } }
class FSig : FBase { public virtual void Leave(string s) { } }
class FOther { public virtual void Leave(int r) { } }
class FSkip : FBase { public override void Leave(int r) { } }
class FProt : FBase { protected override void LeaveP(int r) { } }
class FMid : FBase { public new virtual void Leave(int r) { } }
class FLow : FMid { public override void Leave(int r) { } }
// ActiveCareer vs Career: both under Occupation, which declares LeaveJob; only the root's subtree counts
class FTop { public virtual void Up(int r) { } }
class FRoot : FTop { }
class FSibling : FTop { public override void Up(int r) { } }
class FKid : FRoot { public override void Up(int r) { } }

// docs/370 sec. 158: offline checks of CloudedRhGateCore (occupation gate of park-all careers). Every gate branch:
// state (none / bound / parked / held) x scope (household / instantiated / unseen) x entry point x (live, worker, re-entry,
// window due, target household). Prints the branch coverage of Gate and Need.
static class RhGateTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static bool Has(int a, int f) { return (a & f) != 0; }

    static int Main()
    {
        int[] states = { CloudedRhGateCore.kStNone, CloudedRhGateCore.kStBound, CloudedRhGateCore.kStParked, CloudedRhGateCore.kStHeld };
        int[] scopes = { CloudedRhLiveCore.kHousehold, CloudedRhLiveCore.kInstantiated, CloudedRhLiveCore.kUnseen };
        bool[] tf = { false, true };
        bool[] paths = new bool[CloudedRhGateCore.kPaths];
        Dictionary<string, bool> needSeen = new Dictionary<string, bool>();
        int combos = 0;
        foreach (int st in states)
            foreach (int sc in scopes)
                for (int en = 0; en < CloudedRhGateCore.kEntries; en++)
                    foreach (bool live in tf) foreach (bool worker in tf) foreach (bool re in tf) foreach (bool due in tf) foreach (bool target in tf)
                    {
                        combos++;
                        bool need = CloudedRhGateCore.Need(en, sc, target, due);
                        needSeen[en + "/" + need] = true;
                        int a = CloudedRhGateCore.Gate(st, live, worker, re, need);
                        paths[CloudedRhGateCore.LastPath] = true;
                        string w = "st " + st + " scope " + sc + " entry " + en + " live " + live + " worker " + worker + " re " + re + " due " + due + " target " + target;
                        bool waiting = st == CloudedRhGateCore.kStParked || st == CloudedRhGateCore.kStHeld;
                        // nothing waits: vanilla, no gate work at all
                        if (!waiting) { Check(a == CloudedRhGateCore.kNone, "bound / none: vanilla (" + w + ")"); continue; }
                        // never a drop: worker thread, re-entry or not live = yield only (the career stays parked / held)
                        if (worker || re || !live) { Check(a == CloudedRhGateCore.kYield, "yield off thread / re-entry / not live (" + w + ")"); continue; }
                        Check(!Has(a, CloudedRhGateCore.kYield), "live sim thread: no yield (" + w + ")");
                        // a held career always comes back into the manager first (G1: EA's LeaveJob / quit record need it there)
                        Check(Has(a, CloudedRhGateCore.kUnhold) == (st == CloudedRhGateCore.kStHeld), "held -> unhold, parked stays (" + w + ")");
                        // page-in: every change entry; household add only into the player household (G2); creation of an NPC only in
                        // its commute window (G3 storm), household creation always
                        bool wantPage = en == CloudedRhGateCore.kEnHouseholdAdd ? target
                            : en == CloudedRhGateCore.kEnCreation ? (sc == CloudedRhLiveCore.kHousehold || due) : true;
                        Check(Has(a, CloudedRhGateCore.kPageIn) == wantPage, "page-in rule (" + w + ")");
                        Check(!Has(a, CloudedRhGateCore.kBind) && !Has(a, CloudedRhGateCore.kLend), "bind / lend only after the page-in (" + w + ")");
                    }
        // household scope (and unknown = household) at creation: always the page-in (results equal vanilla)
        Check(CloudedRhGateCore.Need(CloudedRhGateCore.kEnCreation, CloudedRhLiveCore.kHousehold, false, false), "household creation needs its career");
        Check(!CloudedRhGateCore.Need(CloudedRhGateCore.kEnCreation, CloudedRhLiveCore.kInstantiated, false, false), "T4 / walk-on outside the window: no page-in");
        Check(!CloudedRhGateCore.Need(CloudedRhGateCore.kEnCreation, CloudedRhLiveCore.kUnseen, true, false), "far wake outside the window: no page-in");
        Check(CloudedRhGateCore.Need(CloudedRhGateCore.kEnCreation, CloudedRhLiveCore.kUnseen, false, true), "far wake in the window: page-in");
        Check(!CloudedRhGateCore.Need(CloudedRhGateCore.kEnHouseholdAdd, CloudedRhLiveCore.kHousehold, false, true), "add into an NPC household: no page-in");
        Check(CloudedRhGateCore.Need(CloudedRhGateCore.kEnHouseholdAdd, CloudedRhLiveCore.kUnseen, true, false), "NPC into the player household: page-in (G2)");
        Check(!CloudedRhGateCore.Need(-1, CloudedRhLiveCore.kHousehold, true, true) && !CloudedRhGateCore.Need(CloudedRhGateCore.kEntries, CloudedRhLiveCore.kHousehold, true, true), "unknown entry: no work");
        for (int en = 0; en < CloudedRhGateCore.kEntries; en++)
            if (en != CloudedRhGateCore.kEnHouseholdAdd && en != CloudedRhGateCore.kEnCreation)
                Check(CloudedRhGateCore.Need(en, CloudedRhLiveCore.kUnseen, false, false), "change entry " + en + " always needs the career");
        // second phase
        Check(CloudedRhGateCore.Finish(true) == CloudedRhGateCore.kBind, "building ready: bind (EA's bind step)");
        Check(CloudedRhGateCore.Finish(false) == CloudedRhGateCore.kLend, "building not made yet: lend for the EA call");

        int hit = 0; foreach (bool p in paths) if (p) hit++;
        // Need: 3 return statements (household add, creation, rest) x both answers where reachable
        int needBranches = 0;
        foreach (string k in new string[] { "6/True", "6/False", "8/True", "8/False", "0/True" }) if (needSeen.ContainsKey(k)) needBranches++;
        Check(hit == CloudedRhGateCore.kPaths, "every Gate return reached (" + hit + "/" + CloudedRhGateCore.kPaths + ")");
        Check(needBranches == 5, "every Need branch reached (" + needBranches + "/5)");
        Console.WriteLine("rhgate core: " + combos + " combos, Gate returns " + hit + "/" + CloudedRhGateCore.kPaths + ", Need branches " + needBranches + "/5, Finish 2/2"
            + (sFails == 0 ? ", ok" : ", " + sFails + " FAIL"));

        // ---- docs/370 sec. 159.1: leave / relocation of a parked career before its building is initialised ----
        int lf0 = sFails, lCombos = 0;
        bool[] lPaths = new bool[CloudedRhGateCore.kLeavePaths];
        foreach (bool parked in tf) foreach (bool valid in tf) foreach (bool mod in tf) foreach (bool bindNow in tf)
            for (int reason = 0; reason <= 9; reason++)
            {
                lCombos++;
                int a = CloudedRhGateCore.LeaveNow(parked, valid, reason, mod, bindNow);
                lPaths[CloudedRhGateCore.LastLeave] = true;
                string w = "parked " + parked + " valid " + valid + " reason " + reason + " mod " + mod + " bindNow " + bindNow;
                // a bound career, or a description being disposed: EA's leave runs now (vanilla; the lend covers the parked one)
                if (!parked || !valid) { Check(a == CloudedRhGateCore.kLnRun, "bound / disposing: run (" + w + ")"); continue; }
                // the pre-init caller: a mod's "no location" cleanup (kJobBecameInvalid) never reaches EA's body while parked
                if (reason == CloudedRhGateCore.kReasonInvalid && mod)
                {
                    Check(a == (bindNow ? CloudedRhGateCore.kLnResolve : CloudedRhGateCore.kLnDefer), "mod invalid-location leave: resolve when bindable, else defer (" + w + ")");
                    Check(a != CloudedRhGateCore.kLnRun && a != CloudedRhGateCore.kLnGate, "mod invalid-location leave never runs on the parked career (" + w + ")");
                    continue;
                }
                // EA's own reasons (boarding school / university kJobBecameInvalid included) and every other reason: the gate, then EA
                Check(a == CloudedRhGateCore.kLnGate, "real leave reason: gate then run (" + w + ")");
            }
        int lHit = 0; foreach (bool p in lPaths) if (p) lHit++;
        Check(lHit == CloudedRhGateCore.kLeavePaths, "every LeaveNow return reached (" + lHit + "/" + CloudedRhGateCore.kLeavePaths + ")");
        // deferred step: never a drop while parked; resolved once bound with a location; rerun only when the reason still holds
        bool[] dsSeen = new bool[4];
        foreach (bool valid in tf) foreach (bool cur in tf) foreach (bool parked in tf) foreach (bool loc in tf)
        {
            int s = CloudedRhGateCore.DeferStep(valid, cur, parked, loc);
            dsSeen[s] = true;
            string w = "valid " + valid + " current " + cur + " parked " + parked + " loc " + loc;
            if (!valid || !cur) Check(s == CloudedRhGateCore.kDsObsolete, "Sim gone / job changed: obsolete (" + w + ")");
            else if (parked) Check(s == CloudedRhGateCore.kDsWait, "still parked: wait, never rerun (" + w + ")");
            else Check(s == (loc ? CloudedRhGateCore.kDsResolved : CloudedRhGateCore.kDsRerun), "bound: resolved with a location, rerun without (" + w + ")");
        }
        int dsHit = 0; foreach (bool p in dsSeen) if (p) dsHit++;
        Check(dsHit == 4, "every DeferStep outcome reached (" + dsHit + "/4)");
        // relocation: only a parked career moved to another building by a caller outside our bind / gate is held back
        int rlBlocked = 0, rlPassed = 0;
        foreach (bool parked in tf) foreach (bool vnull in tf) foreach (bool same in tf) foreach (bool ours in tf)
        {
            bool b = CloudedRhGateCore.BlockReloc(parked, vnull, same, ours);
            if (b) rlBlocked++; else rlPassed++;
            Check(b == (parked && !vnull && !same && !ours), "relocation rule parked " + parked + " null " + vnull + " same " + same + " ours " + ours);
        }
        Check(rlBlocked == 1 && rlPassed == 15, "relocation: exactly one blocked row (" + rlBlocked + "/" + rlPassed + ")");
        // sec. 199: EA's per-worker leave step is owed only for an ownerless stand-in whose career left the manager
        foreach (bool si in tf) foreach (bool inMgr in tf)
            Check(CloudedRhGateCore.OrphanLeaveOwed(si, inMgr) == (si && !inMgr), "orphan leave owed standIn " + si + " inManager " + inMgr);
        // vanilla Workers of the out building: another Sim, same career guid, same (valid) owner id
        Check(CloudedRhGateCore.SameWorkplace(false, 7, 7, 0x55, 0x55), "workplace: coworker at the same building");
        Check(!CloudedRhGateCore.SameWorkplace(true, 7, 7, 0x55, 0x55), "workplace: the leaver itself is no worker");
        Check(!CloudedRhGateCore.SameWorkplace(false, 8, 7, 0x55, 0x55), "workplace: other career at the same building");
        Check(!CloudedRhGateCore.SameWorkplace(false, 7, 7, 0x56, 0x55), "workplace: same career, other building");
        Check(!CloudedRhGateCore.SameWorkplace(false, 7, 7, 0, 0), "workplace: no owner id matches nothing");
        // caller frames
        foreach (string ea in new string[] { "Sims3GameplaySystems", "Sims3GameplayObjects", "ScriptCore", "SimIFace", "UI", "Sims3Metadata", "Sims3StoreObjects" })
            Check(CloudedRhGateCore.FrameKind(ea) == 1, "EA assembly " + ea);
        foreach (string rt in new string[] { null, "mscorlib", "System", "System.Xml" }) Check(CloudedRhGateCore.FrameKind(rt) == 0, "runtime frame skipped " + rt);
        foreach (string m in new string[] { "NRaasOverwatch", "NRaasStoryProgression", "NRaasErrorTrap", "Ts3Agent", "Sims3GameplaySystemsX", "nraas" })
            Check(CloudedRhGateCore.FrameKind(m) == 2, "mod assembly " + m);
        // sec. 159.3: native CallerFrames rows -> columns -> PickCaller (the same rule for the managed StackTrace)
        {
            string txt = "Ts3Fixes|CloudedIc|CallerFrames\nTs3Fixes|Fixes|RhLjModCaller\nbroken row\n?|?|?\nSims3GameplaySystems|Career|LeaveJobNow\n"
                + "NRaasOverwatch|OccupationX|LeaveJob\nmscorlib|List|ForEach\nNRaasOverwatch|Corrections|FixCareer\nSims3GameplaySystems|CareerManager|OnLoadFixup\n";
            char[] buf = (txt + "junk-not-counted").ToCharArray();
            string[] a = new string[32], c = new string[32], m = new string[32];
            int n = CloudedRhGateCore.ParseFrames(buf, txt.Length, a, c, m);
            Check(n == 8 && a[0] == "Ts3Fixes" && c[0] == "CloudedIc" && m[0] == "CallerFrames" && a[2] == "?" && m[7] == "OnLoadFixup", "frames: 8 rows parsed, the broken one skipped (" + n + ")");
            string who;
            Check(CloudedRhGateCore.PickCaller(a, c, m, n, "Ts3Fixes", out who) == 2 && who == "Corrections.FixCareer", "frames: NRaas FixCareer past ours, ?, the leave chain and mscorlib, got " + who);
            Check(CloudedRhGateCore.PickCaller(a, c, m, 6, "Ts3Fixes", out who) == 0 && who == "?", "frames: no row outside the chain = 0 (fallback), got " + who);
            a[6] = "Sims3GameplaySystems";
            Check(CloudedRhGateCore.PickCaller(a, c, m, n, "Ts3Fixes", out who) == 1 && who == "Corrections.FixCareer", "frames: an EA caller = 1");
            Check(CloudedRhGateCore.PickCaller(a, c, m, n, "Other", out who) == 2 && who == "CloudedIc.CallerFrames", "frames: our assembly by name only");
            string[] n0 = new string[2];
            Check(CloudedRhGateCore.ParseFrames(buf, txt.Length, n0, n0, n0) == 2, "frames: stops at the column capacity");
            Check(CloudedRhGateCore.ParseFrames(buf, 0, a, c, m) == 0 && CloudedRhGateCore.ParseFrames(null, 5, a, c, m) == 0, "frames: empty / null buffer");
            Check(CloudedRhGateCore.ParseFrames("A|b|c".ToCharArray(), 99, a, c, m) == 1 && m[0] == "c", "frames: a last row without newline, length clamped");
            Check(CloudedRhGateCore.ParseFrames("|b|c\nA|b\n".ToCharArray(), 9, a, c, m) == 0, "frames: an empty assembly or one '|' is no row");
        }
        // sec. 159.2: every override found, nothing else
        Type[] fakes = { typeof(FBase), typeof(FMed), typeof(FMod), typeof(FNoOv), typeof(FAbs), typeof(FHide), typeof(FGen<>), typeof(FSig), typeof(FOther), typeof(FSkip), typeof(FProt), typeof(FMid), typeof(FLow), null };
        List<System.Reflection.MethodInfo> ov = CloudedRhGateCore.Overrides(fakes, typeof(FBase), "Leave", new Type[] { typeof(int) }, new Type[] { typeof(FSkip) });
        List<string> got = new List<string>(); foreach (System.Reflection.MethodInfo m in ov) got.Add(m.DeclaringType.Name);
        string gs = string.Join(",", got.ToArray());
        Check(gs == "FMed,FMod", "overrides: EA override + its mod subclass only, got " + gs);
        List<System.Reflection.MethodInfo> ovp = CloudedRhGateCore.Overrides(fakes, typeof(FBase), "LeaveP", new Type[] { typeof(int) }, null);
        Check(ovp.Count == 1 && ovp[0].DeclaringType == typeof(FProt), "overrides: a protected override (EA's LeaveJobNow is protected)");
        Check(CloudedRhGateCore.Overrides(new Type[] { typeof(FMed) }, typeof(FMed), "Leave", new Type[] { typeof(int) }, null).Count == 0, "overrides: the root's own declaration is not a slot");
        List<System.Reflection.MethodInfo> ovu = CloudedRhGateCore.Overrides(new Type[] { typeof(FTop), typeof(FRoot), typeof(FSibling), typeof(FKid) }, typeof(FRoot), "Up", new Type[] { typeof(int) }, null);
        Check(ovu.Count == 1 && ovu[0].DeclaringType == typeof(FKid), "overrides: an ancestor's virtual counts only in the root's subtree (ActiveCareer is no Career)");
        // §191: partial only for an own, unhooked declaration between the type and the root (1209f: Culinary had none)
        Type[] i1 = { typeof(int) };
        List<Type> hk = new List<Type> { typeof(FMed) };
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FNoOv), typeof(FBase), "Leave", i1, hk) == null, "unhookedown: inherits a hooked override");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FMod), typeof(FBase), "Leave", i1, hk) == typeof(FMod), "unhookedown: its own unhooked override");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FNoOv), typeof(FBase), "Leave", i1, new List<Type>()) == typeof(FMed), "unhookedown: an unhooked ancestor override");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FBase), typeof(FBase), "Leave", i1, new List<Type>()) == null, "unhookedown: the root's own body is no override");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FOther), typeof(FBase), "Leave", i1, new List<Type>()) == null, "unhookedown: outside the root's subtree");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FProt), typeof(FBase), "LeaveP", i1, new List<Type>()) == typeof(FProt), "unhookedown: a protected override (EA's LeaveJobNow)");
        Check(CloudedRhGateCore.UnhookedOwn(typeof(FSig), typeof(FBase), "Leave", i1, new List<Type>()) == null, "unhookedown: another signature is no override");
        Console.WriteLine("rhleave overrides: " + got.Count + " of 13 fake types (EA override, mod subclass), protected 1, root 0" + (gs == "FMed,FMod" ? ", ok" : ", FAIL"));
        Console.WriteLine("rhleave core: " + lCombos + " combos, LeaveNow returns " + lHit + "/" + CloudedRhGateCore.kLeavePaths + ", DeferStep outcomes " + dsHit
            + "/4, BlockReloc 16 rows, FrameKind 3/3" + (sFails == lf0 ? ", ok" : ", " + (sFails - lf0) + " FAIL"));
        return sFails == 0 ? 0 : 1;
    }
}
