using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // docs/370 sec. 159 occupation gate (park-all careers): pure rules, offline self-test tools/selftest/rhhousehold (RhGateTest.cs).
    // Game code: CloudedRhGate.cs. Before EA changes a Sim's occupation (join, school, leave, level, household move, creation), a
    // Sim whose job / school waits for its rabbit hole (parked: in the manager, unbound with its owner id; held: the old fallback,
    // out of the manager) gets it back: held -> parked, the lot pages in, the career binds when its building is ready, else it is
    // lent for the EA call. Never a drop: off the sim thread, outside live mode or inside another gate the career stays parked.
    public static class CloudedRhGateCore
    {
        // career state of one Sim
        public const int kStNone = 0, kStBound = 1, kStParked = 2, kStHeld = 3;
        // gate actions (flags)
        public const int kNone = 0, kYield = 1, kUnhold = 2, kPageIn = 4, kBind = 8, kLend = 16;
        // entry points (EA methods the gate runs before; creation runs after Sim.OnCreation's own CareerManager.OnLoadFixup)
        public const int kEnAcquire = 0, kEnAssignJob = 1, kEnAssignSchool = 2, kEnDescSchool = 3, kEnLeave = 4, kEnLevel = 5,
            kEnHouseholdAdd = 6, kEnActiveChange = 7, kEnCreation = 8, kEntries = 9;
        // scope (CloudedRhLiveCore): kUnseen 0, kInstantiated 1, kHousehold 2 (household, selected and unknown scope)

        // does this entry need the career now? creation of an NPC outside its commute window does not (T4 rebuild, walk-on, far
        // wake: the parked career's readers are guarded, a page-in per creation would storm); a Household.Add into a household the
        // player does not control does not (story progression moves NPCs every day); every other entry does
        public static bool Need(int entry, int scope, bool targetIsPlayer, bool windowDue)
        {
            if (entry == kEnHouseholdAdd) return targetIsPlayer;
            if (entry == kEnCreation) return scope == CloudedRhLiveCore.kHousehold || windowDue;
            return entry >= 0 && entry < kEntries;   // unknown entry: no gate work (nothing to page)
        }

        public static int LastPath;   // which return ran (offline branch coverage); kPaths returns in Gate
        public const int kPaths = 6;

        // first phase: what to do before the building is known to be ready
        public static int Gate(int state, bool live, bool onWorker, bool reentry, bool need)
        {
            if (state != kStParked && state != kStHeld) { LastPath = 0; return kNone; }   // bound or no career: vanilla
            if (onWorker || reentry || !live) { LastPath = 1; return kYield; }           // stays parked / held: never a drop
            int a = state == kStHeld ? kUnhold : kNone;                                    // held -> parked first (in the manager again)
            if (!need) { LastPath = state == kStHeld ? 2 : 3; return a; }
            LastPath = state == kStHeld ? 4 : 5;
            return a | kPageIn;
        }

        // second phase, after the page-in: bind when the building's CareerLocation exists, else lend for the EA call
        public static int Finish(bool buildingReady) { return buildingReady ? kBind : kLend; }

        // ---- docs/370 sec. 199: a leave EA ran on a lent stand-in without its building (rhhh read before init) ----
        // Career.LeaveJobNow walks CareerLoc.Workers (RemoveCoworker, boss reset); a stand-in whose Owner is null has no Workers, so
        // that step is owed once the career has left the leaver's manager (School.LeaveJobNow puts the stand-in back, so the field
        // cannot tell). Vanilla's Workers of that building = every other waiting career with the same career guid and owner id.
        public static bool OrphanLeaveOwed(bool standInNoBuilding, bool stillInManager) { return standInNoBuilding && !stillInManager; }
        public static bool SameWorkplace(bool isLeaver, ulong guid, ulong leftGuid, ulong owner, ulong leftOwner)
        {
            return !isLeaver && leftOwner != 0 && owner == leftOwner && guid == leftGuid;
        }

        // ---- docs/370 sec. 159.1: a leave or relocation of a parked career before its building is initialised ----
        // NRaas Corrections.FixCareer (Overwatch load cleanup, OnDelayedWorldLoadFinished) reads CareerLoc == null on a parked
        // career and calls LeaveJobNow(kJobBecameInvalid), or moves the job to the closest loaded building of the career. Its
        // reason is "no location": once the building is in and bound the reason is gone. EA's own kJobBecameInvalid callers
        // (boarding school, university) have other reasons and keep the vanilla gate (page in, bind or lend, run).
        public const int kReasonInvalid = 9;   // Career.LeaveJobReason.kJobBecameInvalid [verified enum order]
        public const int kLnRun = 0, kLnGate = 1, kLnResolve = 2, kLnDefer = 3;
        public static int LastLeave;   // offline branch coverage; kLeavePaths returns in LeaveNow
        public const int kLeavePaths = 5;

        // outermost LeaveJob / LeaveJobNow frame: run (bound, or a description being disposed), gate (page in, bind or lend, run),
        // resolve (bind now; skip the call when the location is then valid) or defer (skip; RhLjStep decides after the bind)
        public static int LeaveNow(bool parked, bool ownerValid, int reason, bool modCaller, bool bindNow)
        {
            if (!parked) { LastLeave = 0; return kLnRun; }
            if (!ownerValid) { LastLeave = 1; return kLnRun; }   // SimDescription.Dispose: the leave must happen now (lend)
            if (reason != kReasonInvalid || !modCaller) { LastLeave = 2; return kLnGate; }
            if (bindNow) { LastLeave = 3; return kLnResolve; }
            LastLeave = 4; return kLnDefer;   // never dropped: kept with its reason until the bind decides
        }

        // a relocation (Career.CareerLoc setter) of a parked career to another building, outside our own bind / gate: deferred
        public static bool BlockReloc(bool parked, bool valueNull, bool sameOwner, bool ours)
        {
            return parked && !valueNull && !sameOwner && !ours;
        }

        // one deferred leave / relocation per tick: wait while parked; once bound its reason ("no location") is gone (resolved);
        // when the bind left it without a location the reason holds (rerun the call); a job the Sim no longer has is obsolete
        public const int kDsWait = 0, kDsResolved = 1, kDsObsolete = 2, kDsRerun = 3;
        public static int DeferStep(bool ownerValid, bool current, bool parked, bool locValid)
        {
            if (!ownerValid || !current) return kDsObsolete;
            if (parked) return kDsWait;
            return locValid ? kDsResolved : kDsRerun;
        }

        // docs/370 sec. 159.2: every override (EA or mod) of a gated virtual entry declared on `root`: declared in a concrete,
        // closed subclass, an override of root's method (not a `new` method that hides it), with a body, not in `skip`
        public static List<MethodInfo> Overrides(IEnumerable<Type> types, Type root, string name, Type[] args, ICollection<Type> skip)
        {
            List<MethodInfo> r = new List<MethodInfo>();
            const BindingFlags decl = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (Type t in types)
            {
                if (t == null || t == root || !root.IsAssignableFrom(t) || t.ContainsGenericParameters || (skip != null && skip.Contains(t))) continue;
                MethodInfo m = t.GetMethod(name, decl, null, args, null);
                if (m == null || m.IsAbstract || !m.IsVirtual) continue;
                MethodInfo b = m.GetBaseDefinition();
                if (b == null || !b.DeclaringType.IsAssignableFrom(root)) continue;   // root's virtual (or an ancestor's), not a `new` one below it
                r.Add(m);
            }
            return r;
        }

        // docs/370 §191: the first type from t up to root (root excluded) that declares its own name(args) and is not in hooked; null =
        // none (t inherits root's hooked body). Walks DeclaredOnly per type: GetMethod's DeclaringType for an inherited protected
        // override is runtime-dependent (1209f: Culinary / Political / SchoolElementary, no own LeaveJobNow, logged `rhleave partial`)
        public static Type UnhookedOwn(Type t, Type root, string name, Type[] args, ICollection<Type> hooked)
        {
            const BindingFlags decl = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type b = t; b != null && b != root && root.IsAssignableFrom(b); b = b.BaseType)
                if (b.GetMethod(name, decl, null, args, null) != null && !hooked.Contains(b)) return b;
            return null;
        }

        // the caller frame's assembly: 0 skip (runtime), 1 EA, 2 a mod (NRaas, StoryProgression, any other script mod)
        public static int FrameKind(string assembly)
        {
            if (assembly == null || assembly == "mscorlib" || assembly == "System" || assembly == "System.Xml") return 0;
            switch (assembly)
            {
                case "Sims3GameplaySystems": case "Sims3GameplayObjects": case "ScriptCore": case "SimIFace": case "UI":
                case "Sims3Metadata": case "Sims3StoreObjects": return 1;
            }
            return 2;
        }

        // docs/370 §159.3: the caller of a leave / relocation from frame rows (innermost first: assembly, class, method), the
        // same rule for native CallerFrames rows and the managed StackTrace: the first row outside our assembly, the EA leave
        // chain (LeaveJob / LeaveJobNow), the runtime and unreadable rows ("?"). Its FrameKind (1 EA, 2 mod); 0 = none (who "?").
        public static int PickCaller(string[] asm, string[] cls, string[] meth, int n, string ours, out string who)
        {
            who = "?";
            for (int i = 0; i < n; i++)
            {
                if (asm[i] == null || asm[i] == "?" || asm[i] == ours) continue;
                if (meth[i] == "LeaveJob" || meth[i] == "LeaveJobNow") continue;
                int k = FrameKind(asm[i]);
                if (k == 0) continue;
                who = cls[i] + "." + meth[i];
                return k;
            }
            return 0;
        }

        // native CallerFrames text ("<assembly>|<class>|<method>\n" rows) into the columns; a row without both '|' is skipped.
        // Returns the rows stored (at most asm.Length).
        public static int ParseFrames(char[] buf, int len, string[] asm, string[] cls, string[] meth)
        {
            int n = 0, start = 0;
            if (buf == null || len <= 0) return 0;
            if (len > buf.Length) len = buf.Length;
            for (int i = 0; i <= len && n < asm.Length; i++)
            {
                if (i < len && buf[i] != '\n') continue;
                string row = new string(buf, start, i - start);
                start = i + 1;
                int a = row.IndexOf('|'), b = a < 0 ? -1 : row.IndexOf('|', a + 1);
                if (a <= 0 || b < 0) continue;
                asm[n] = row.Substring(0, a); cls[n] = row.Substring(a + 1, b - a - 1); meth[n] = row.Substring(b + 1);
                n++;
            }
            return n;
        }
    }
}
