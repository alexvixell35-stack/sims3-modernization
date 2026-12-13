using System;
using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // docs/399 S1 (frozen re-cloud page-out): the pure parts, offline-tested (tools/selftest/frozenpageout). No game types.
    // The managed glue is CloudedFrozenPageOut.cs. Decided 12-09 (Rodney, docs/399 sec. 10): every recommended option.
    public static class FrozenPageOutCore
    {
        // what an interaction run / queued on an object of a lot does
        public const int kActNone = 0;     // not frozen (or the switch is off): today's behaviour
        public const int kActRefuse = 1;   // frozen lot, NPC actor: the insert / run is refused, autonomy picks again
        public const int kActFlush = 2;    // frozen lot, household / selected / unknown-scope actor: vanilla insert, the drop flushes first (the lot waits)

        public const long kCapUs = 30000000L;   // decision 4: freeze cap 30 s of sim-thread time
        public const int kLineMax = 480;        // the diag line cap (docs/370 sec. 114 point 1)

        // actor: 0 = NPC, 1 = household / selected / unknown scope (callers pass IsPlayerSim; a null or gone actor is unknown = 1)
        public static int InsertAct(bool on, bool frozen, bool actorPlayerScope)
        {
            if (!on || !frozen) return kActNone;
            return actorPlayerScope ? kActFlush : kActRefuse;
        }

        // ---- docs/399 sec. 10.2 gap fixes (O1-a, O1-b, O1-c, O3-a, O4) ----

        // O1-a: the household facts, read right after the census and before the Global hold and the reset. vals are 0 no / 1 yes / other unknown;
        // the first value that is not no refuses: yes = its reason, else unknownReason (unknown counts as household). -1 = go on (the later full
        // decide still runs: the NPC facts it reads are what the reset and the desim clear).
        public static int PreDecide(int[] vals, int[] reasons, int unknownReason)
        {
            for (int i = 0; i < vals.Length; i++)
            {
                if (vals[i] == 0) continue;
                return vals[i] == 1 ? reasons[i] : unknownReason;
            }
            return -1;
        }

        // O1-b: an NPC acting for a household plan (linked interaction, shared situation) or of unknown link takes the household path
        public static bool Linked(bool linkedActorHousehold, bool situationHousehold, bool unknown) { return linkedActorHousehold || situationHousehold || unknown; }

        // O1-c: a spawn blocked only because the lot was frozen (not clouded) is replayed when F is cancelled (the lot stays live, no page-in catch-up)
        public static bool ReplayNote(bool frozen, bool clouded) { return frozen && !clouded; }

        // O3-a: the reason a CbFirst reader gives the F cancel, made one token for the end line (why=[\w-]+)
        public static string FirstWhy(string why)
        {
            StringBuilder b = new StringBuilder("first");
            if (why != null) { b.Append('-'); foreach (char ch in why) b.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '-'); }
            return b.Length > 60 ? b.ToString(0, 60) : b.ToString();
        }

        // O4: a repeating timer whose period is a whole number of sim days keeps its phase (EA re-arms from its own due: due + k * period),
        // so the frozen time dt is never added to it (no drift per re-cloud). Non-repeating timers keep the shift (one firing late, no drift).
        public static bool DayPeriod(bool repeating, long periodTicks, long ticksPerDay) { return repeating && periodTicks > 0 && ticksPerDay > 0 && periodTicks % ticksPerDay == 0; }

        // O4: what a held Global handle is shifted by: the hold part always, the frozen-time part only when not a day-period handle
        public static long HandleShift(long ticks, long dtPart, bool dayPeriod) { return dayPeriod ? ticks - dtPart : ticks; }

        // ---- docs/399 sec. 10.3 (O2, O3-b, O4 handle snapshot, EA Dispose cascade pre-pass) ----

        // O4: a lot timer handle is shifted by the frozen time it lived through: from its own first sight (start, the snapshot at the freeze
        // or the first one after it was added) to now. A handle no snapshot saw (added after the last one) = 0 (it was not frozen yet).
        public static long HandleDt(long nowTicks, long freezeTicks, bool known, long startTicks)
        {
            if (!known) return 0;
            return ShiftTicks(nowTicks, startTicks > freezeTicks ? startTicks : freezeTicks);
        }

        // cascade pre-pass: a frozen drop notes the kids of every census object before its first destroy (an owner a parent's destroy took
        // with it is never reached by the per-destroy note). Sliced like the drop: a cursor into the vector, the slice budget per sim step.
        public static bool PreNote(bool frozen, int next, int count) { return frozen && next < count; }
        public delegate void FVisit(int i);
        // census objects [next, count) noted in order until the slice budget (from t0) is used, at least one per call (progress); the new cursor
        public static int NoteSlice(int count, int next, long t0, long budgetUs, FNow now, FVisit note)
        {
            while (next < count)
            {
                note(next); next++;
                if (now() - t0 >= budgetUs) break;
            }
            return next;
        }
        // a slice that ran the pre-pass destroys nothing while the pass is unfinished or used the budget (a flush has an endless one)
        public static bool NoteOnly(bool done, long usedUs, long budgetUs) { return !done || usedUs >= budgetUs; }
        public const int kOwnPerKid = 4;   // owner types kept per kid (a decoy owner noted first must not hide the real one)

        // one owner type more for kid (at most max per kid, each type once). True = the kid is new in the table (counted once)
        public static bool OwnAdd<T>(Dictionary<ulong, List<T>> own, ulong kid, T ownerType, int max)
        {
            List<T> l;
            if (!own.TryGetValue(kid, out l)) { l = new List<T>(); l.Add(ownerType); own[kid] = l; return true; }
            if (l.Count < max && !l.Contains(ownerType)) l.Add(ownerType);
            return false;
        }

        // a noted kid is a cascade when the Dispose of ANY of its owner types is on the stack
        public static bool AnyOwner<T>(List<T> owners, Predicate<T> onStack)
        {
            if (owners == null) return false;
            foreach (T t in owners) if (onStack(t)) return true;
            return false;
        }

        // O2: a threaded game object (its own script task: Sim, Lot, MarineLifeBase, MinorPet, BirdCage, any mod class) never sees a
        // managed reset (DoRootReset resets synchronously only a non-simulating object), so it refuses the pass like the named list
        public static bool ResetExcluded(IEnumerable<string> typeAndBaseNames, bool threaded) { return threaded || ResetExcluded(typeAndBaseNames); }

        // O3-b: "recloud: frozen-check lot=0x.. kill-after-pagein=[ids]" (Split under kLineMax)
        public static List<string> KillLines(ulong lot, List<ulong> ids)
        {
            string l = "recloud: frozen-check lot=0x" + lot.ToString("X16");
            return Split(l, l, "kill-after-pagein", ids);
        }

        public static bool TimedOut(long t0Us, long nowUs) { return nowUs - t0Us > kCapUs; }

        // sim ticks the lot was frozen: what a cancel (and the end of the drop) shifts each lot timer by
        public static long ShiftTicks(long nowTicks, long freezeTicks) { return nowTicks > freezeTicks ? nowTicks - freezeTicks : 0; }

        // the time left of a carried alarm counts from the freeze moment, never from "now" (docs/399 sec. 4)
        public static long TimeLeft(long dueTicks, long freezeTicks, long nowTicks, bool frozen) { return dueTicks - (frozen ? freezeTicks : nowTicks); }

        // the clock the page-in catch-up counts from (RcLot.OutT)
        public static long OutClock(bool frozen, long freezeTicks, long nowTicks) { return frozen ? freezeTicks : nowTicks; }

        // the Hook A decision for the frozen lot's alarm manager: skip unless the lot became household scope (re-read on every call)
        public static bool SkipManager(bool frozen, bool thisLot, bool lotExempt) { return frozen && thisLot && !lotExempt; }

        public class EndResult
        {
            public bool Ok; public int Census, Dropped; public List<string> Lines = new List<string>();
            public List<ulong> Missing = new List<ulong>(), Extra = new List<ulong>(), Game = new List<ulong>();
        }

        // census set C against what is left on the lot after the drop (native object list): every census id must be gone
        // (destroyed set == census set) and nothing outside C may remain (an extra id = something changed on the frozen lot)
        public static EndResult EndCheck(ulong lot, ICollection<ulong> census, ICollection<ulong> leftOnLot) { return EndCheck(lot, census, leftOnLot, null); }

        // S4: gameDestroyed = census ids with a destroy-ring record of the GAME (not our drop) from the freeze to the drop end: the lot changed
        // under the freeze, a FAIL of its own (docs/399 sec. 5). null = no ring (older ts3native / ring off): not checked.
        public static EndResult EndCheck(ulong lot, ICollection<ulong> census, ICollection<ulong> leftOnLot, ICollection<ulong> gameDestroyed)
        {
            EndResult r = new EndResult();
            Dictionary<ulong, bool> c = new Dictionary<ulong, bool>(), left = new Dictionary<ulong, bool>();   // the game's runtime has no HashSet
            foreach (ulong id in census) c[id] = true;
            foreach (ulong id in leftOnLot) left[id] = true;
            foreach (ulong id in c.Keys) if (left.ContainsKey(id)) r.Missing.Add(id);
            foreach (ulong id in left.Keys) if (!c.ContainsKey(id)) r.Extra.Add(id);
            if (gameDestroyed != null) foreach (ulong id in gameDestroyed) if (c.ContainsKey(id) && !r.Game.Contains(id)) r.Game.Add(id);
            r.Census = c.Count; r.Dropped = c.Count - r.Missing.Count;
            r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0 && r.Game.Count == 0;
            string l = "lot=0x" + lot.ToString("X16"), counts = " census=" + r.Census + " dropped=" + r.Dropped;
            if (r.Ok) { r.Lines.Add("recloud: frozen-check " + l + counts + " ok"); return r; }
            string first = "recloud: FAIL frozen-check " + l + counts, cont = "recloud: FAIL frozen-check+ " + l;
            bool used = false;
            if (r.Missing.Count > 0) { r.Lines.AddRange(Split(used ? cont : first, cont, "missing", r.Missing)); used = true; }
            if (r.Extra.Count > 0) { r.Lines.AddRange(Split(used ? cont : first, cont, "extra", r.Extra)); used = true; }
            if (r.Game.Count > 0) r.Lines.AddRange(Split(used ? cont : first, cont, "game-destroyed", r.Game));
            return r;
        }

        // S4: the census ids the GAME destroyed in the destroy-ring window [from, head) (flag 0 = the game's, 1 = our drop's, < 0 = gone).
        // False = a record is gone (the ring overran): the caller skips the check and says so. found gets each id once.
        public static bool GameCensus(int from, int head, Converter<int, int> flag, Converter<int, ulong> idOf, ICollection<ulong> census, List<ulong> found)
        {
            return GameCensus(from, int.MaxValue, head, flag, idOf, census, null, found);
        }

        // docs/399 sec. 14 addendum (S4 fix): records at or after seq0 (the drop start) that are the game's count only when the id is NOT
        // a Dispose cascade of an object our drop destroyed (cascade(id) true = noted at the destroy: owner link + the owner's Dispose on
        // the stack). Records before seq0 always count. cascade null = none forgiven (the plain S4 rule).
        public static bool GameCensus(int from, int seq0, int head, Converter<int, int> flag, Converter<int, ulong> idOf, ICollection<ulong> census, Predicate<ulong> cascade, List<ulong> found)
        {
            return GameCensus(from, seq0, head, flag, idOf, census, cascade, null, found);
        }

        // docs/399 sec. 10.3 O3-b: with killD set, a game record at or after seq0 that is no cascade goes to killD (destroyed again after
        // the page-in: the game's own destroy, kept) instead of found; records before seq0 (the lot changed in F) still count as found
        public static bool GameCensus(int from, int seq0, int head, Converter<int, int> flag, Converter<int, ulong> idOf, ICollection<ulong> census, Predicate<ulong> cascade, List<ulong> killD, List<ulong> found)
        {
            Dictionary<ulong, bool> c = new Dictionary<ulong, bool>();
            foreach (ulong id in census) c[id] = true;
            for (int q = from; q < head; q++)
            {
                int f = flag(q); ulong id = idOf(q);
                if (f < 0 || id == 0) return false;
                if (f != 0 || !c.ContainsKey(id) || found.Contains(id)) continue;
                if (q >= seq0 && cascade != null && cascade(id)) continue;
                if (q >= seq0 && killD != null) { if (!killD.Contains(id)) killD.Add(id); continue; }
                found.Add(id);
            }
            return true;
        }

        // a game destroy of an object is the drop's Dispose cascade only when both hold: it is the field / parent kid of an object our
        // drop destroyed (noted before that Destroy) AND a Dispose of that owner's type is on the stack right now
        public static bool CascadeKid(bool linked, bool ownerDisposeOnStack) { return linked && ownerDisposeOnStack; }

        // S4 harness op recloud-farrive:<npc|household>[:<lot>]: 0 = unknown, 1 = an NPC, 2 = a household Sim is sent to the lot while it is frozen
        public const int kArriveNone = 0, kArriveNpc = 1, kArriveHousehold = 2;
        public static int ArriveWho(string a) { return a == "npc" ? kArriveNpc : a == "household" ? kArriveHousehold : kArriveNone; }
        // the arrival fires once, before the F step number kArriveAfterSteps + 1 (so F has run at least that many steps and still has more)
        public const int kArriveAfterSteps = 1;
        public static bool ArriveDue(bool pending, int stepsRun) { return pending && stepsRun >= kArriveAfterSteps; }
        // "recloud: farrive who=<npc|household> phase=<F|D> lot=0x.. queued=<0|1> gate=<state>" (gate = the arrival gate's answer for the lot)
        public static string ArriveLine(int who, bool inF, ulong lot, bool queued, string gate)
        {
            return "recloud: farrive who=" + (who == kArriveHousehold ? "household" : "npc") + " phase=" + (inF ? "F" : "D") + " lot=0x" + lot.ToString("X16") + " queued=" + (queued ? 1 : 0) + " gate=" + gate;
        }

        // "<first> <name>=[id,id,...]" cut into lines under kLineMax; a continuation line starts <cont> and names "<name>+". Never cuts an id.
        public static List<string> Split(string first, string cont, string name, List<ulong> ids)
        {
            List<string> o = new List<string>();
            StringBuilder sb = new StringBuilder(first + " " + name + "=[");
            int n = 0;
            foreach (ulong id in ids)
            {
                string t = (n > 0 ? "," : "") + id.ToString("X16");
                if (n > 0 && sb.Length + t.Length + 1 > kLineMax) { o.Add(sb.Append(']').ToString()); sb = new StringBuilder(cont + " " + name + "+=["); n = 0; t = id.ToString("X16"); }
                sb.Append(t); n++;
            }
            o.Add(sb.Append(']').ToString());
            return o;
        }

        // "recloud: frozen done|cancel lot=0x.. step=<s> ms=<f> max-slice-ms=<f> why=<w>"
        public static string EndLine(bool cancel, ulong lot, string step, double ms, double maxSliceMs, string why)
        {
            return "recloud: frozen " + (cancel ? "cancel" : "done") + " lot=0x" + lot.ToString("X16") + " step=" + step + " ms=" + ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + " max-slice-ms=" + maxSliceMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + (why != null ? " why=" + why : "");
        }


        // ---- S2: the F steps (everything before the native begin) run in slices of kFBudgetUs per sim step ----
        public const long kFBudgetUs = 10000L;          // S2: 10 ms per sim step for the F steps (a step is never cut: the budget is checked between steps)
        public const long kGlobalHoldTicks = 86400000L; // S2: a held Global timer of a lot object is pushed this far out (1 sim day in ticks) and brought back
        public delegate long FNow();   // the game's runtime has no generic delegate types
        public delegate string FCancel();
        public const int kRunMore = 0, kRunDone = 1, kRunCancel = 2;

        // true = run another F step in this sim step: the first step always runs, then only while the budget is not used up
        public static bool FMore(long elapsedUs, long budgetUs, int stepsRun) { return stepsRun == 0 || elapsedUs < budgetUs; }

        // drives an F iterator (one MoveNext = one step; it ends after the answer is stored by the iterator itself). cancel is read before
        // every step (household / selected / unknown-scope Sim on the lot): a non-null answer stops the run before that step.
        // A step that yields false used its own slice (docs/416 §5, the sliced walk): the sim step ends there, budget left or not.
        public static int Drive(IEnumerator<bool> it, long budgetUs, FNow nowUs, FCancel cancel, out string cancelWhy, out int steps)
        {
            long t0 = nowUs();
            steps = 0; cancelWhy = null;
            while (FMore(nowUs() - t0, budgetUs, steps))
            {
                cancelWhy = cancel == null ? null : cancel();
                if (cancelWhy != null) return kRunCancel;
                steps++;
                if (!it.MoveNext()) return kRunDone;
                if (!it.Current) return kRunMore;
            }
            return kRunMore;
        }

        // the lot object ids the census took, against what the lot holds now (same ids, same order): false = the lot changed while F waited
        public static bool SameIds(IList<ulong> census, IList<ulong> now)
        {
            if (census.Count != now.Count) return false;
            for (int i = 0; i < census.Count; i++) if (census[i] != now[i]) return false;
            return true;
        }

        // ticks a held Global timer is moved by when the hold ends: back by the hold; a cancel adds the frozen time (the timer resumes with the
        // time left it had), a drop that goes on does not (AcCapture counts from the freeze clock, docs/399 sec. 4)
        public static long GlobalRelease(long dtTicks, long holdTicks, bool toDrop) { return (toDrop ? 0 : (dtTicks > 0 ? dtTicks : 0)) - holdTicks; }

        // the NPC readers of "clouded" (spawn gate, NPC route-around, car drop): a frozen lot counts from the freeze, F and D; the household
        // readers keep HpClouded (the native row only), a lot in F is not clouded for them (docs/399 sec. 6.4)
        public static bool NpcClouded(bool clouded, bool frozen) { return clouded || frozen; }


        // ---- S3: the reset step (docs/399 sec. 3, 13) ----
        // what the reset step does with one user Sim of a lot object (docs/399 sec. 3.2): household / selected / unknown scope refuses the
        // whole pass (never reset, never cancelled); an NPC gets EA's cancel first, then waits (unseen kUnseenWaitUs, seen up to the 2 s
        // ceiling kSeenCeilingUs, then EA's fade); only an unseen NPC still using the object after its wait is reset with the object
        public const int kUsRefuse = 0, kUsCancel = 1, kUsWait = 2, kUsFade = 3, kUsReset = 4;
        public const long kUnseenWaitUs = 1000000L, kSeenCeilingUs = 2000000L;
        public static int UserStep(bool playerScope, bool seen, bool cancelled, long sinceCancelUs)
        {
            if (playerScope) return kUsRefuse;
            if (!cancelled) return kUsCancel;
            if (seen) return sinceCancelUs >= kSeenCeilingUs ? kUsFade : kUsWait;
            return sinceCancelUs >= kUnseenWaitUs ? kUsReset : kUsWait;
        }

        // transient = in use, a user / reference / routing-reference Sim, a held slot (docs/399 sec. 3.3); only these are reset
        public static bool Transient(bool inUse, int users, int refs, int routing) { return inUse || users > 0 || refs > 0 || routing > 0; }

        // classes whose reset writes saved fields or re-arms alarms (CowPlant re-arms hunger alarms and revives a dead plant): never reset, an
        // excluded transient object refuses the pass. Matched against the class and every base class name.
        public static readonly string[] kResetNever = { "CowPlant", "BabyDragon", "MarineLifeBase", "MinorPet" };
        public static bool ResetExcluded(IEnumerable<string> typeAndBaseNames)
        {
            foreach (string n in typeAndBaseNames) if (Array.IndexOf(kResetNever, n) >= 0) return true;
            return false;
        }

        // after the reset the lot may hold no more objects than before (a reset never creates, a destroying one lowers the count)
        public static bool PostCount(int before, int after) { return after <= before; }

        // the reset step's refusal lines: "frozen: <what>" ends in " in flight (retry)" when a wait is open (the job reruns), else a refusal
        public static string UsersWait(int n) { return "frozen: " + n + " user Sims in flight (retry)"; }
        public static string HouseholdUser(string cls) { return "frozen: household user on " + cls; }
        public static string ExcludedObj(string cls) { return "frozen: reset excluded " + cls + " (in use)"; }
        public static string StillBusy(string cls) { return "frozen: reset left " + cls + " in use"; }
        public static string Grew(int before, int after) { return "frozen: reset grew the lot " + before + " -> " + after; }

        // docs/399 sec. 8 (S5). clean = the lot may page out as "reset to the world file" (OutWrite same = 1); everything else is the exact path.
        // dirty-marked: a household / selected / unknown-scope Sim entered the lot, ran an interaction on it, or Build/Buy / Edit Town was open on it.
        // Unknown means dirty: only a lot with a born baseline this session (sRcBorn) can be clean.
        public static bool DirtyBase(bool marked, bool bornKnown) { return marked || !bornKnown; }
        // OutWrite's same flag. Switch off or not frozen: today's value (census = born baseline). Frozen: and the lot is not dirty-marked.
        public static bool SameFlag(bool frozen, bool marked, bool unchanged) { return unchanged && !(frozen && marked); }
        // a household-scope Sim (or an unknown one) in or on the lot marks it; an NPC never does
        public static bool MarksDirty(bool simPlayerScope) { return simPlayerScope; }
        // S6: Build/Buy marks the active lot only (EA lets the player build only there); Edit Town marks no lot by being open
        public static bool BuildMarks(bool on, bool buildBuyActive) { return on && buildBuyActive; }
        // S6: an Edit Town change the player made (place / move / bulldoze / lot type) marks exactly the lot it changed; a lot of null, or the switch off, marks nothing
        public static bool EditTownMarks(bool on, bool lotKnown, bool changed) { return on && lotKnown && changed; }
        public static string PathWord(bool same) { return same ? "clean" : "dirty"; }
        public static string PathLine(ulong lot, bool same) { return "recloud: frozen path=" + PathWord(same) + " lot=0x" + lot.ToString("X16"); }
    }
}
// mutant: ["household user steps on","if (playerScope) return kUsRefuse;",""]
// mutant: ["household refused","return actorPlayerScope ? kActFlush : kActRefuse;","return actorPlayerScope ? kActRefuse : kActFlush;"]
// mutant: ["manager skipped for a household lot","return frozen && thisLot && !lotExempt;","return frozen && thisLot;"]
// mutant: ["end check ignores extra ids","r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0 && r.Game.Count == 0;","r.Ok = r.Missing.Count == 0 && r.Game.Count == 0;"]
// mutant: ["dirty mark ignored when frozen","return unchanged && !(frozen && marked);","return unchanged;"]
// mutant: ["a wait step runs on in the same frame","if (!it.Current) return kRunMore;",""]
