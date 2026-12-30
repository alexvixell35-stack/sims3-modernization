using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Rodney 2026-12-22: an NPC we removed that stays unreadable or cannot be rebuilt is cleared from the save and counts as dead, so it
    // does not refuse every save. Pure rules (tools/selftest/clearnpc). Game side: ClearNpc.cs.
    public sealed class ClearNpcCore
    {
        // why the save has no Sim for an id
        public const int kScopeUnreadable = 0, kReadThrew = 1, kFadeStuck = 2, kMakeFailed = 3;
        public const int kLimit = 2;   // the save of the player in a row that may clear; the one before it is refused and copies (Rodney 2026-12-22)

        // Refuse = as without this rule. Copy = write nothing, only copy the old save. Clear = the copy is confirmed.
        public const int kRefuse = 0, kCopy = 1, kClear = 2;

        public const int kNpc = 0, kPlayer = 1;   // player = household, selected or unknown scope
        public delegate int ScopeFn(ulong id);
        public delegate string BlockFn(ulong id);   // null = may be cleared, else the reason it may not (pregnant, ...)
        public delegate void Step(ulong id);
        public delegate bool Check(ulong id);

        public const int kMaxClear = 3;   // lost NPCs one save may clear; above that the save is refused and none is cleared (Rodney 2026-12-22)
        public const int kTries = 3;   // failed real tries (make or read) each of those saves needs, = UD.kSaveTries

        sealed class Count { public int N, Attempt, Why; public bool Told; }   // Told: a dialog that was shown said this Sim is removed next
        readonly Dictionary<ulong, Count> mTries = new Dictionary<ulong, Count>();   // this save only: N failed real tries of the kind Why
        readonly Dictionary<ulong, Count> mFails = new Dictionary<ulong, Count>();
        string mCopied;            // the save whose old file is copied (or had none)
        string mNoFile;            // the name that had no file at the last save of the player
        bool mNoOld;               // no file now, and none at the save before: "no old save" is proven
        public bool HasCopy;       // the last copy-only save made a real copy (false: there was no old save)
        public string Broken;      // set = a clear stopped halfway: every later game save is refused

        public int Fails(ulong id) { Count c; return mFails.TryGetValue(id, out c) ? c.N : 0; }
        public int Lost { get { return mFails.Count; } }
        // more used up their real tries than one save may clear. After Note: Sims lost for a passing reason may still come back
        public bool Over { get { return Lost > kMaxClear; } }
        public void Good(ulong id) { mFails.Remove(id); }

        // the dialog with AskText was shown: it is about every id that is lost now
        public void Tell() { foreach (Count c in mFails.Values) c.Told = true; }

        public void Begin() { mTries.Clear(); }   // every run of the save step counts its own tries
        // one failed try. real: a make reached EA's call with the home and the spot in the world, a read threw with the home in. Another kind starts again
        public void Tried(ulong id, int why, bool real)
        {
            if (!real) return;
            Count t;
            if (!mTries.TryGetValue(id, out t) || t.Why != why) { mTries[id] = t = new Count(); t.Why = why; }
            t.N++;
        }
        public int Tries(ulong id, int why) { Count t; return mTries.TryGetValue(id, out t) && t.Why == why ? t.N : 0; }

        // once per run of the save step. attempt = one save of the player; a save written again inside the same attempt counts once.
        // An id that is not lost now was read or made, and one without all its real tries proves nothing: its count starts again. So does one
        // that fails in another way than at the save before.
        public void Note(int attempt, ICollection<ulong> lost, IDictionary<ulong, int> why)
        {
            foreach (ulong id in new List<ulong>(mFails.Keys)) if (!lost.Contains(id)) mFails.Remove(id);
            foreach (ulong id in lost)
            {
                Count c;
                int w;
                if (!why.TryGetValue(id, out w) || Tries(id, w) < kTries) { mFails.Remove(id); continue; }
                if (!mFails.TryGetValue(id, out c) || c.Why != w) { mFails[id] = c = new Count(); c.Why = w; }
                else if (c.Attempt == attempt) continue;
                c.Attempt = attempt; c.N++;
            }
        }

        // Rodney 2026-12-22: a Sim of a household that was ever played, or whose history cannot be read, is never removed. EA keeps no
        // played flag. complete = our played set was opened on a new game; trace = a member has what only a selectable Sim earns.
        // null = never played, as far as both can tell
        // mutant: ["an unreadable played set removes","if (!storeReady || !complete) return \"history unreadable\";",""]
        // mutant: ["a played household is removed","played || trace","trace"]
        // mutant: ["a household with a trace is removed","played || trace","played"]
        // an older ts3native does not know "sealis" and leaves the yes of the question before: a yes counts only when another clock gets a no
        // mutant: ["an older ts3native passes as stamped","now && !other","now"]
        public static bool Stamped(bool now, bool other) { return now && !other; }

        // the set is complete: it has the "new town" mark, and it is this new town or it carries this save's stamp.
        // A first visit to a travel world is a new game to EA too, but an old set can lie there: only the stamp counts
        // mutant: ["a stale played set passes","mark && (newGame && !travelling || stamped)","mark"]
        // mutant: ["a set without the mark passes","mark && (newGame && !travelling || stamped)","newGame && !travelling || stamped"]
        // mutant: ["a travel world's first visit passes","newGame && !travelling || stamped","newGame || stamped"]
        public static bool Complete(bool mark, bool newGame, bool travelling, bool stamped) { return mark && (newGame && !travelling || stamped); }

        public static string History(bool storeReady, bool complete, bool played, bool trace)
        {
            if (!storeReady || !complete) return "history unreadable";
            return played || trace ? "played household" : null;
        }

        // a throw is unknown scope, and that counts as household
        public delegate bool RepairFn();
        public delegate void UndoFn();
        public delegate void ThrewFn(string step, Exception x);
        // a destroyed save task goes on up (by name: no game types here); everything else is logged as before
        // mutant: ["a reset is only logged","if (x.GetType().Name == \"ResetException\") throw x; log(","log("]
        public static ThrewFn Rethrowing(ThrewFn log) { return delegate(string step, Exception x) { if (x.GetType().Name == "ResetException") throw x; log(step, x); }; }
        // one repair of a Sim the normal rebuild could not make: a failure or a throw puts the Sim back as it was, and the save refuses
        // mutant: ["a throw is not caught","catch (Exception x) { threw(\"repair\", x); }","finally { }"]
        // mutant: ["a failed repair is not undone","if (!ok) try { undo(); }","if (ok) try { undo(); }"]
        public static bool Repair(RepairFn build, UndoFn undo, ThrewFn threw)
        {
            bool ok = false;
            try
            {
                try { ok = build(); }
                catch (Exception x) { threw("repair", x); }
            }
            // finally: threw rethrows a destroyed save task, and the undo still runs
            finally { if (!ok) try { undo(); } catch (Exception x) { threw("undo", x); } }
            return ok;
        }

        // recreatelostsim: a repair failed, so the Sim is built again with parts of its record set aside (docs/handoff/lostsim-recreate-1222.md 4).
        // Same record, same ID. Read = the part is usable. Aside = put the default in (false = there is none). Back = the original again.
        public sealed class RePart { public string Name; public PartFn Read; public RepairFn Aside; public UndoFn Back; }
        public const int kReOff = 0, kReWait = 1, kReFail = 2, kReDone = 3;
        // one build and its completeness test; calls aside before EA's build and keep after it. false from either = no body
        public delegate bool AttemptFn(RepairFn aside, RepairFn keep);
        // the player is told what a rebuild changed (Rodney 2026-12-22), pets too. null = nothing did
        // mutant: ["a lost job is not told","if (job) l.Add(","if (false) l.Add("]
        public static string RecreatedText(string name, bool outfit, bool job, bool school)
        {
            System.Collections.Generic.List<string> l = new System.Collections.Generic.List<string>();
            if (outfit) l.Add("their clothes changed");
            if (job) l.Add("their job was lost");
            if (school) l.Add("their school changed");
            return l.Count == 0 ? null : name + " was broken and has been rebuilt: " + string.Join(", ", l.ToArray()) + ". The safety copy of your save has the old state.";
        }
        // copy = the safety copy is confirmed; without it nothing is read or touched. lost = the parts whose default stays. A part that
        // cannot be read keeps its default before the body is judged, so nothing can fail after a body passed
        // mutant: ["the switch is ignored","if (!on) return kReOff;",""]
        // mutant: ["no copy needed","if (!Holds(copy, \"copy\", threw)) return kReWait;",""]
        // mutant: ["an unreadable part is kept","if (Holds(p.Read, \"keep \" + p.Name, threw)) continue;","continue;"]
        // mutant: ["a part without a default passes","if (!p.Aside()) return false;","p.Aside();"]
        // mutant: ["a failed recreate is not undone","if (!ok) try { undo(); }","if (ok) try { undo(); }"]
        // mutant: ["a failed undo is not remembered","Broken = \"recreate undo threw \" + x.GetType().Name;",""]
        // mutant: ["the suspects are never set aside together","if (suspects.Count > 1) tries.Add(suspects);",""]
        // mutant: ["a part is not put back","for (int i = done.Count - 1; i >= 0; i--) done[i].Back();",""]
        // mutant: ["a failed try keeps its defaults","foreach (RePart p in kept) p.Back();",""]
        public int Recreate(bool on, PartFn copy, RePart[] parts, AttemptFn attempt, UndoFn undo, ThrewFn threw, List<string> lost)
        {
            if (!on) return kReOff;
            if (!Holds(copy, "copy", threw)) return kReWait;
            bool ok = false;
            try
            {
            try
            {
                List<RePart> suspects = new List<RePart>(), others = new List<RePart>();
                foreach (RePart p in parts) (Holds(p.Read, "read " + p.Name, threw) ? others : suspects).Add(p);
                List<List<RePart>> tries = new List<List<RePart>>();
                foreach (RePart p in suspects) tries.Add(new List<RePart> { p });
                foreach (RePart p in others) tries.Add(new List<RePart> { p });
                if (suspects.Count > 1) tries.Add(suspects);
                foreach (List<RePart> set in tries)
                {
                    List<RePart> done = new List<RePart>(), kept = new List<RePart>();
                    ok = attempt(delegate
                    {
                        foreach (RePart p in set)
                        {
                            done.Add(p);   // before Aside: one that stops halfway is put back too
                            if (!p.Aside()) return false;
                        }
                        return true;
                    }, delegate
                    {
                        for (int i = done.Count - 1; i >= 0; i--) done[i].Back();
                        done.Clear();
                        foreach (RePart p in parts)
                        {
                            if (Holds(p.Read, "keep " + p.Name, threw)) continue;
                            if (!kept.Contains(p)) kept.Add(p);   // a build that is made again runs this again
                            if (!p.Aside()) return false;
                        }
                        return true;
                    });
                    if (ok) { foreach (RePart p in kept) lost.Add(p.Name); break; }
                    foreach (RePart p in kept) p.Back();
                }
            }
            catch (Exception x) { ok = false; threw("recreate", x); }
            }
            finally { if (!ok) try { undo(); } catch (Exception x) { Broken = "recreate undo threw " + x.GetType().Name; threw("recreate undo", x); } }
            return ok ? kReDone : kReFail;
        }
        public static bool Holds(PartFn part, string step, ThrewFn threw)
        {
            try { return part(); }
            catch (Exception x) { threw(step, x); return false; }
        }

        // part C: every Sim but a never-played NPC is repaired only once a copy of the old save exists. A throw = household
        // mutant: ["a household Sim needs no copy","scope(id) != kNpc || past() != null","past() != null"]
        // mutant: ["a played NPC needs no copy","scope(id) != kNpc || past() != null","scope(id) != kNpc"]
        // mutant: ["a scope that throws is an NPC","past() != null; } catch (Exception) { return true; }","past() != null; } catch (Exception) { return false; }"]
        public delegate string PastFn();
        public static bool NeedsCopy(ScopeFn scope, ulong id, PastFn past) { try { return scope(id) != kNpc || past() != null; } catch (Exception) { return true; } }
        // only a Sim with no working body is repaired; a body that cannot be read may work, so it is left alone
        // mutant: ["a working body is repaired","return !working();","return true;"]
        // mutant: ["a body that cannot be read is repaired","threw(\"body check\", x); return false;","threw(\"body check\", x); return true;"]
        public delegate bool BodyFn();
        public static bool NoBody(BodyFn working, ThrewFn threw)
        {
            try { return !working(); }
            catch (Exception x) { threw("body check", x); return false; }
        }
        // a copy the native confirms right now. "No old save" and a native that cannot say are not a copy
        // mutant: ["no old save counts as a copy","return CopyIs(save) && HasCopy && Ask(","return CopyIs(save) && Ask("]
        // mutant: ["the copy of another save counts","return CopyIs(save) && HasCopy && Ask(","return HasCopy && Ask("]
        // mutant: ["a deleted copy counts","&& Ask(carry, kKeptOp, 0) == 1; }","; }"]
        public bool CopyThere(string save, Carry carry) { return CopyIs(save) && HasCopy && Ask(carry, kKeptOp, 0) == 1; }
        // a copy was made, but this native cannot say whether it is still there (no op 17): no repair on it, and waiting does not help
        // mutant: ["an older native waits for a copy","return r != 1 && r != 2;","return false;"]
        // mutant: ["a deleted copy counts as unconfirmable","return r != 1 && r != 2;","return r != 1;"]
        public bool CannotConfirm(string save, Carry carry)
        {
            if (!CopyIs(save) || !HasCopy) return false;
            int r = Ask(carry, kKeptOp, 0);
            return r != 1 && r != 2;
        }
        // Sims whose repair waits for the copy. only = nobody else is lost at this save, so saving again may work
        // mutant: ["a promise although others are lost","head + (only ? ","head + (copied ? "]
        // mutant: ["a promise without a copy","if (!copied) return head","if (!copied && !only) return head"]
        // mutant: ["intact save not said","string back = intact ? ","string back = !intact ? "]
        public static string RepairText(string names, bool copied, bool only, bool intact)
        {
            string head = names + " could not be put back in the world, so the game was not saved. ";
            string back = intact ? "Your previous save is intact. Quit without saving and load it again." : "Quit without saving and load your last save again.";
            if (!copied) return head + "They are repaired only after a safety copy of your previous save, and none could be made, so nothing was changed. " + back;
            head += "They may be Sims you have played, so nothing was changed yet: a safety copy of your previous save was made first. ";
            return head + (only ? "Save again: the game then tries to repair them." : "Other Sims cannot be put back either, so saving again may not work. " + back);
        }

        // a body kept incomplete for want of the copy, at a later save. Dropped only when free (nothing held, a selected Sim left)
        // and keep has put items and car away; else undo, and the body stays
        // mutant: ["a short body goes without a copy","if (!copy()) return kShWait;",""]
        // mutant: ["a busy body is dropped","if (!free()) return kShBusy;",""]
        // mutant: ["a body goes although items stayed on it","if (!kept)","if (false)"]
        // mutant: ["a failed keep is not undone","try { undo(); } catch","try { } catch"]
        // mutant: ["a failing undo escapes","try { undo(); } catch (Exception x) { threw(\"undo\", x); }","undo();"]
        // mutant: ["a failed rebuild counts as saved","return rebuild() && complete() ? kShDone : kShFailed;","rebuild(); return kShDone;"]
        public const int kShDone = 0, kShWait = 1, kShBusy = 2, kShKept = 3, kShFailed = 4;
        public static int ShortRepair(BodyFn complete, BodyFn copy, BodyFn free, BodyFn keep, UndoFn undo, UndoFn drop, BodyFn rebuild, ThrewFn threw)
        {
            if (complete()) return kShDone;
            if (!copy()) return kShWait;
            if (!free()) return kShBusy;
            bool kept = false;
            try
            {
                try { kept = keep(); } catch (Exception x) { threw("keep", x); }
            }
            // finally: threw rethrows a destroyed save task, and the items and car still come back
            finally { if (kept == false) try { undo(); } catch (Exception x) { threw("undo", x); } }
            if (!kept) return kShKept;
            try
            {
                drop();
                return rebuild() && complete() ? kShDone : kShFailed;
            }
            catch (Exception x) { threw("rebuild", x); return kShFailed; }
        }

        // a remembered short body that is no longer ours to rebuild: the Sim left (invalid, dead, homeless of household, away, far) or
        // the body we saw is gone or another one (dropped = we took it ourselves). Unreadable keeps it
        // mutant: ["a gone Sim is rebuilt","return left() || ","return "]
        // mutant: ["a replaced body is rebuilt","!dropped && !sameBody()","false"]
        public static bool ShortStale(BodyFn left, bool dropped, BodyFn sameBody)
        {
            try { return left() || !dropped && !sameBody(); }
            catch (Exception) { return false; }
        }

        // a short body waits for a copy that cannot come (a town never saved, or a native that cannot confirm one): the save is written.
        // Unreadable = refused, as before
        // mutant: ["a travel save warns","return game && (","return ("]
        // mutant: ["a possible copy is not waited for","(!oldFile || cannotConfirm())","true"]
        public static bool ShortWrites(bool game, bool oldFile, BodyFn cannotConfirm)
        {
            try { return game && (!oldFile || cannotConfirm()); }
            catch (Exception) { return false; }
        }

        public static string AsItIsText(string name)
        {
            return name + " is not complete and was saved as it is: there is no confirmed safety copy, so no repair was tried. Nothing was removed.";
        }

        public static string BusyText(string names, bool intact)
        {
            return names + " could not be repaired while carrying or riding, so the game was not saved. Nothing was removed. "
                + "Let them finish and save again. " + (intact ? "Your previous save is intact." : "");
        }

        // left = belongings or a car that stayed on the body, "" = none
        // mutant: ["what stayed is not named","(left.Length > 0 ? ","(false ? "]
        public static string ShortText(string names, string left, bool intact)
        {
            return names + " could not be put back in the world complete, so the game was not saved. Nothing was removed. "
                + (left.Length > 0 ? "Could not be set aside first: " + left + ". " : "")
                + (intact ? "Your previous save is intact. Quit without saving and load it again." : "Quit without saving and load your last save again.");
        }

        // a body just built is good only if nothing is missing (docs/handoff/lostsim-recreate-facts-1222.md d). Returns the first miss,
        // null = complete. A part that cannot be read is a miss
        // mutant: ["a missing part passes","if (!parts[i]()) return names[i];","parts[i]();"]
        // mutant: ["a part that throws passes","catch (Exception) { return names[i]; }","catch (Exception) { }"]
        public delegate bool PartFn();
        // a build whose body may be dropped. EA's build runs our hooks before the body is judged; while Held is d they must not end
        // its claim or move stashed items or the car (a drop would lose both). accept = what the hooks skipped, run once the body passed.
        // Not strict: the hooks act at once and nothing is dropped
        public object Held;
        public bool Holds(object d) { return d != null && Held == d; }
        // mutant: ["the hooks act during a strict build","if (strict) Held = d;",""]
        // mutant: ["still held after the build","finally { Held = null; }","finally { }"]
        // mutant: ["an incomplete body is accepted","if (strict && !ok) { drop(); return false; }",""]
        // mutant: ["a good body never gets what was held","if (strict) accept();",""]
        public bool Strict(object d, bool strict, RepairFn complete, UndoFn drop, UndoFn accept)
        {
            bool ok;
            if (strict) Held = d;
            try { ok = complete(); }
            finally { Held = null; }
            if (strict && !ok) { drop(); return false; }
            if (strict) accept();
            return true;
        }
        public static string Missing(string[] names, PartFn[] parts)
        {
            for (int i = 0; i < parts.Length; i++)
                try { if (!parts[i]()) return names[i]; }
                catch (Exception) { return names[i]; }
            return null;
        }
        // the FailureObject of our own failed build, all three: new since the build, at our spot, EA's engine create failure
        // mutant: ["an older FailureObject is ours","return !wasThere && ","return "]
        // mutant: ["a far FailureObject is ours","distance <= 1f && ","true && "]
        // mutant: ["any error text is ours","&& text != null && text.StartsWith(","&& (text != null || true) || false && text.StartsWith("]
        public static bool OurFailure(bool wasThere, float distance, string text)
        {
            return !wasThere && distance <= 1f && text != null && text.StartsWith("Missing object resource instance Game", StringComparison.Ordinal);
        }

        public static bool Npc(ScopeFn scope, ulong id) { try { return scope(id) == kNpc; } catch (Exception) { return false; } }

        // the giver of an object, a thief, or the father of a pregnancy: the save needs its body. A scan that did not end proves nothing
        public static string Needed(bool scanned, bool needed) { return !scanned ? "scan of the needed Sims incomplete" : needed ? "still needed" : null; }

        // a make that failed proves something only when EA really built: no body left over (EA hands that one back), no other build of the Sim
        // under way, and its home and the spot in the world. home = CnHomeIn's answer, null = in
        public static bool RealMake(bool body, bool building, string home, bool spotOut) { return !body && !building && home == null && !spotOut; }

        // alive as EA counts it: not dead, or a playable ghost. lost = goes in the same clear
        public struct Member
        {
            public readonly bool Pet, Teen, Alive, Lost;
            public Member(bool pet, bool teen, bool alive, bool lost) { Pet = pet; Teen = teen; Alive = alive; Lost = lost; }
        }
        // EA's Urnstone.CheckForAbandonedChildren: without a living human teen or older a homeless household is disposed with every child and pet
        // in it. rest = the household without the one to clear; petPool = EA's household of strays, which it leaves alone. null = nobody goes along
        public static string Abandons(bool homeless, bool petPool, IEnumerable<Member> rest)
        {
            if (!homeless || petPool) return null;
            bool left = false;
            foreach (Member m in rest)
            {
                bool older = m.Teen && !m.Pet;
                if (older && m.Alive && !m.Lost) return null;
                left |= !older;
            }
            return left ? "last teen or older of a homeless household" : null;
        }

        // null = this id may be cleared. A household Sim never is: its own answer (repair, reset, then refuse) goes in at "household".
        public string Blocked(ulong id, int why, ScopeFn scope, BlockFn block)
        {
            if (why == kScopeUnreadable) return "scope unreadable";
            if (!Npc(scope, id)) return "household";
            if (why == kFadeStuck) return "its body cannot be ended";   // EA's kill destroys the same body and would stop halfway
            if (Tries(id, why) < kTries) return "only " + Tries(id, why) + " real tries";
            try { return block(id); }
            catch (Exception x) { return "check threw " + x.GetType().Name; }
        }

        // All or nothing: one Sim that may not be cleared refuses the save anyway, so none is cleared for it.
        // game = the player's own save, not a trip, town move or background save. save = the name it is written under, null = unreadable
        public int Plan(bool on, bool game, string save, ICollection<string> blocked)
        {
            if (!on || !game || Broken != null || string.IsNullOrEmpty(save) || blocked.Count > kMaxClear) return kRefuse;   // one entry per lost NPC (+1 for a lost household Sim, which refuses anyway)
            foreach (string b in blocked) if (b != null) return kRefuse;
            foreach (Count c in mFails.Values) if (c.N < kLimit || !c.Told) return kCopy;   // lost for the first time, or never announced: another Sim's copy does not clear it
            return mCopied == save ? kClear : kCopy;
        }

        // the answer of the copy-only save. armed: native took the copy-only order; write: EA's result; res: 1 copied, 2 no old save of that name
        public bool Copied(string save, bool armed, int res, uint write)
        {
            mCopied = armed && write != 0 && (res == 1 || (res == 2 && mNoOld)) ? save : null;
            HasCopy = mCopied != null && res == 1;
            return mCopied != null;
        }

        // May a save under this name be copied or cleared? Save As over an old name and the Passport delete that file before our hook, so a
        // missing file counts as "no old save" only when it was missing at the player's save before this one too. Ask once per save.
        public bool Sure(string save, bool exists)
        {
            mNoOld = !exists && mNoFile == save;
            bool ok = exists || mNoOld || mCopied == save;
            mNoFile = exists ? null : save;
            return ok;
        }

        // mutant: ["a copy is made at every save","if (CopyIs(save) && HasCopy && Ask(carry, kKeptOp, 0) == 1)","if (false)"]
        // mutant: ["a deleted copy is reused","&& Ask(carry, kKeptOp, 0) == 1) {",") {"]
        // mutant: ["a deleted copy clears","if (there == 2) { mCopied = null; return kCopy; }",""]
        // mutant: ["an older native clears without a copy","|| Ask(carry, 12, 1) == 1 ? kClear : kCopy;","|| true ? kClear : kCopy;"]
        public delegate int Carry(int op, uint lo, uint hi);   // CloudedIc.Carry
        public delegate uint Write();                          // EA's save call
        public const uint kRefused = 11;                       // eLoadSaveErrorCode.kPreSaveCallbackFailure
        // The copy-only save. Only the answer 2 arms it: an older native answers 1 and would write, so EA is not called then.
        // Returns EA's result (0 = the game wrote after all, without the Sim); done = the next save may clear.
        public uint CopyRun(string save, Carry carry, Write ea, out bool done)
        {
            done = false;
            // the old file is the one already copied (no write since): another full copy would only fill the disk
            if (CopyIs(save) && HasCopy && Ask(carry, kKeptOp, 0) == 1) { done = true; return kRefused; }   // deleted, moved or unknown: copied again
            bool armed = false;
            try { armed = carry(12, 2, 0) == 2; } catch (Exception) { }
            if (!armed) { mCopied = null; return kRefused; }
            uint w = 0;   // a throw in EA's call counts as written: never a proven copy
            int res = 0;
            try { w = ea(); }
            finally
            {
                try { res = carry(13, 0, 0); } catch (Exception) { }
                done = Copied(save, true, res, w);
            }
            return w;
        }
        public bool CopyIs(string save) { return save != null && mCopied == save; }
        public const int kKeptOp = 17;   // savewrite.cpp: is the copy-only copy still there? 1 yes, 2 no; anything else: this native cannot say
        static int Ask(Carry carry, int op, uint arg) { try { return carry(op, arg, 0); } catch (Exception) { return 0; } }
        // Right before a Sim is cleared or reset on the strength of a copy: a copy the player deleted or moved is no copy, the next save makes
        // another. An older native cannot say: a strict copy is armed on this very write instead (a failed copy writes nothing), so no save is locked.
        public int Recheck(int plan, Carry carry)
        {
            if (plan != kClear || !HasCopy) return plan;
            int there = Ask(carry, kKeptOp, 0);
            if (there == 2) { mCopied = null; return kCopy; }
            return there == 1 || Ask(carry, 12, 1) == 1 ? kClear : kCopy;
        }
        // mutant: ["every id counts as warned","if (!mWarned.ContainsKey(id)) return false;","{ }"]
        // mutant: ["an empty list goes on","return lost.Count > 0;","return true;"]
        // mutant: ["a repaired Sim stays warned","if (!lost.Contains(id)) mWarned.Remove(id);",";"]
        // mutant: ["the warning outlives a load"," mWarned.Clear();",""]
        // mutant: ["written without a copy","if (Ask(carry, 12, 1) != 1) return kRefused;",""]
        // mutant: ["the copy on the write is not strict","if (Ask(carry, 12, 1) != 1)","if (Ask(carry, 12, 0) != 1)"]
        // mutant: ["a deleted copy is trusted","&& Ask(carry, kKeptOp, 0) == 1) { res = 1;",") { res = 1;"]
        // Rodney 2026-12-23 (repairlostsim): a Sim that cannot be repaired refuses the save once; after the player was told, later saves go on.
        // One safety copy per lost Sim. Warned ids last until quit, load or travel, or until the Sim has a body again
        readonly Dictionary<ulong, bool> mWarned = new Dictionary<ulong, bool>();   // true = covered: a save went on behind its copy
        public void Warn(ICollection<ulong> ids) { foreach (ulong id in ids) if (!mWarned.ContainsKey(id)) mWarned[id] = false; }
        public bool Covered(ulong id) { bool b; return mWarned.TryGetValue(id, out b) && b; }
        // right before a household repair or reset on the strength of covered: the copy must still be there (native confirms it), else the Sim is no
        // longer warned, so the save is refused behind a new copy. A copy the native cannot name (armed on the write, or no old save) counts as gone
        // mutant: ["a covered Sim whose copy is gone is repaired","if (Ask(carry, kKeptOp, 0) == 1) return true;","return true;"]
        // mutant: ["a gone copy stays covered","mWarned.Remove(id); return false;","return false;"]
        public bool CoveredStill(ulong id, Carry carry)
        {
            if (!Covered(id)) return false;
            if (Ask(carry, kKeptOp, 0) == 1) return true;
            mWarned.Remove(id); return false;
        }
        public bool AllCovered(ICollection<ulong> lost)
        {
            foreach (ulong id in lost) if (!Covered(id)) return false;
            return lost.Count > 0;
        }
        public void Keep(ICollection<ulong> lost) { foreach (ulong id in new List<ulong>(mWarned.Keys)) if (!lost.Contains(id)) mWarned.Remove(id); }
        public bool AllWarned(ICollection<ulong> lost)
        {
            foreach (ulong id in lost) if (!mWarned.ContainsKey(id)) return false;
            return lost.Count > 0;
        }
        // the write of a save that goes on. All lost already covered: written, no new copy (res 3). Else the copy of the refused save if still there,
        // or a strict one armed on this very write (a failed copy writes nothing). Not armed: EA is not called. res: -1 no copy, 1 copied, 2 no old save
        public uint GoRun(ICollection<ulong> lost, string save, Carry carry, Write ea, out int res)
        {
            res = -1;
            if (AllCovered(lost)) { res = 3; return ea(); }
            uint w;
            if (CopyIs(save) && HasCopy && Ask(carry, kKeptOp, 0) == 1) { res = 1; w = ea(); }
            else
            {
                if (Ask(carry, 12, 1) != 1) return kRefused;
                w = ea();
                int got = Ask(carry, 13, 0);
                res = got == 1 || got == 2 ? got : w == 0 ? 0 : -1;
            }
            if (w == 0) foreach (ulong id in lost) mWarned[id] = true;
            return w;
        }
        // the player's texts for it. made = the safety copy stands (or there is provably nothing to copy); intact = the old file is there
        public static string OnceText(string names, bool made, bool copied, bool intact)
        {
            string who = Who(names), head = who + " could not be put back in the world, so the game was not saved. ";
            if (!made) return head + "No safety copy could be made, so nothing was changed. " + (intact ? "Your previous save is intact. Quit without saving and load it again." : "Quit without saving and load your last save again.");
            return head + (copied ? "A safety copy of your previous save was made next to it, in your Saves folder (its name ends in .keep- and the date). " : "There is no older save under this name, so there was nothing to copy. ")
                + "Save again and the game will save even if " + who + " still cannot be put back; nobody is removed.";
        }
        public static string GoText(string names, bool copied)
        {
            return Who(names) + " is still not back in the world. The game was saved; nobody was removed." + (copied ? " A safety copy of your previous save is kept in your Saves folder." : "");
        }
        static string Who(string names) { return string.IsNullOrEmpty(names) || names.Contains("?") ? "A neighborhood Sim" : names; }
        public void Written() { mCopied = null; mNoFile = null; }   // the old save is a new one now: the copy is not of it

        // All or nothing again, right before the first kill: every id is checked, then each is cleared (Clear checks it once more). null = all cleared,
        // else the reason; clear answers false = not cleared, and the rest stays.
        public static string ClearAll(ICollection<ulong> ids, ScopeFn scope, BlockFn block, Check clear)
        {
            List<ulong> all = new List<ulong>(ids);
            foreach (ulong id in all) { string b = Free(id, scope, block); if (b != null) return b; }
            foreach (ulong id in all) if (!clear(id)) return "stopped";
            return null;
        }

        static string Free(ulong id, ScopeFn scope, BlockFn block)
        {
            if (!Npc(scope, id)) return "household";
            try { return block(id); }
            catch (Exception x) { return "check threw " + x.GetType().Name; }
        }

        // null = cleared. The scope is read again here. Before kill nothing has changed; from kill on every throw and every failed check is Broken.
        // stays: valid with no urn (EA's early return), or an urn that keeps the description; finish: Dispose, or the urn's
        public string Clear(ulong id, ScopeFn scope, BlockFn block, Step kill, Check stays, Step finish, Check gone)
        {
            if (Broken != null) return Broken;
            if (kill == null) return "kill not found";
            string b = Free(id, scope, block);
            if (b != null) return b;
            string at = "kill";
            try
            {
                kill(id);
                at = "finish"; if (stays(id)) finish(id);
                at = "check"; if (!gone(id)) return Broken = "still there after the clear";
            }
            catch (Exception x)
            {   // a destroyed save task (by name) goes on up. In finish only its wait can be cut: the urn's Dispose still runs next tick
                bool reset = x.GetType().Name == "ResetException";
                if (!reset || at != "finish") Broken = at + " threw " + x.GetType().Name;
                if (reset) throw;
                return Broken;
            }
            mFails.Remove(id);
            return null;
        }

        // the text of a refused save that lost no household Sim for good. n = how many names there are, for whatever reason they are lost
        public string RefuseText(bool over, int n, string names, bool ask, bool way)
        {
            return over ? OverText(n, names) : ask ? AskText(n, names, HasCopy) : StayText(names, way);
        }
        // the player's texts. names holds "?" for each name that did not read: then nobody is named
        public static string AskText(int n, string names, bool copied)
        {
            bool one = n == 1;
            string who = string.IsNullOrEmpty(names) || names.Contains("?") ? "" : " (" + names + ")";
            return "The game cannot read the data of " + (one ? "one neighborhood Sim" : n + " neighborhood Sims") + who + ", so nothing was saved this time. "
                + (copied ? "A backup copy of your last save was made. " : "") + "If you save again, " + (one ? "this Sim" : "these Sims") + " will be removed from the town as if they had died, and the save will work.";
        }
        // the default text. way: kClearLostNpc is on, but this Sim may not be cleared or the old save could not be copied
        public static string StayText(string names, bool way)
        {
            return "These Sims could not be put back in the world: " + names + ". Saving now would lose them, so your last save was left as it is. Play on for a moment and save again."
                + (way ? " If this keeps happening, quit without saving and load your previous save." : "");
        }
        // more lost than one save may clear: saving again cannot help, so the way out is the last save
        public static string OverText(int n, string names)
        {
            string who = string.IsNullOrEmpty(names) || names.Contains("?") ? "" : " (" + names + ")";
            return n + " neighborhood Sims" + who + " could not be put back in the world. That is too many to remove safely, so nothing was saved and nobody was removed. "
                + "Please quit without saving, then load your previous save.";
        }
        // the copy-only save was written after all (another mod took the native save hook): the old save went to the game's own backup
        public static string WroteText(string names)
        {
            return "The game wrote this save without " + (string.IsNullOrEmpty(names) || names.Contains("?") ? "one or more Sims" : names)
                + ", who could not be put back in the world. Please do not save again: quit without saving and load your previous save or its backup copy.";
        }
        public static string BrokenText()
        {
            return "Removing a neighborhood Sim that could not be read went wrong halfway, so the town can no longer be saved safely. Nothing was saved. Please quit without saving, then load your last save or its backup copy.";
        }

        // travelling: a trip keeps the half-changed world, so its save stays refused; a load from file does not
        public void Reset(bool travelling) { mFails.Clear(); mTries.Clear(); mWarned.Clear(); mCopied = null; mNoFile = null; if (!travelling) Broken = null; }
    }
}
