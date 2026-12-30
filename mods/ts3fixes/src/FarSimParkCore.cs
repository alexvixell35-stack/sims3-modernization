using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-7 of docs/340 §6.3 (parts named in docs/355 §7): park and unpark at the park point (mechanism c, docs/355 §3.2-3.3),
    // the go-far lines GF4-GF6 (§3.1), the restore checks of go-live lines 1-6 and 8 (§4). No game types: the game side
    // (FarSimPark.cs) passes its writes in through IOps, the self-test (tools/selftest/farsimpark) passes fakes, a fake hold
    // among them. Every Sim this class moves has a row in FS-6's ownership table first (FarSimOwnCore, owner tag OwnerFS
    // only), and every write it makes is a mark on that row, so an undo can always find it (never half built).
    public sealed class FarSimParkCore
    {
        // The writes of a park, undone in reverse order. Hold is asked first: while it refuses (FarHoldSim, until FS-8)
        // nothing else is written. Unqueue has no undo: EA's own loop re-adds the Sim to the autonomy queue at its next
        // autonomy test (docs/355 §3.2 step 7).
        public interface IOps
        {
            bool Hold(ulong id);             // FarHold add for the Sim's alarms (docs/346), owner FS
            void Unhold(ulong id);           // FarHold release
            bool Unqueue(ulong id);          // AutonomyManager.RemoveActor
            bool DropUpdate(ulong id);       // SimUpdate destroyed, the Sim's id field invalid
            bool AddUpdate(ulong id);        // a new SimUpdate, id written to the field (as Sim.OnStartup)
            bool Hide(ulong id, bool on);    // EA's low-LOD hide flags
            bool T4(ulong id);               // the machine's T4: the record lands in a far state
            bool Wake(ulong id);             // Simulator.Wake
        }

        public const int SHold = 0, SUnqueue = 1, SDropUpdate = 2, SHide = 3, ST4 = 4, kSteps = 5;
        public const int kOk = 0, kRefused = 1, kHoldRefused = 2, kAborted = 3;
        // Woke: what a Sim's park loop found when its sleep returned.
        public const int WOurs = 0, WForeign = 1, WGone = 2;
        // Restore check lines (docs/355 §4), bit = 1 << line.
        public const int LOne = 1, LSpot = 2, LMotives = 3, LAlarms = 4, LDrift = 5, LOutfit = 6;

        sealed class P { public long WakeAt = -1; public bool Fallback; public int Seq; }

        public readonly FarSimOwnCore Own;
        readonly Dictionary<ulong, P> mPark = new Dictionary<ulong, P>();
        public int Parks, WouldPark, Aborted, Resumes, Fallbacks, Timeouts, Foreign, High;
        public readonly int[] LineFail = new int[9];
        public int FailStep = -1;  // test hook (docs/355 §5 far_fail): the park throws before this step, once

        public FarSimParkCore(FarSimOwnCore own) { Own = own; }

        public int Count { get { return mPark.Count; } }
        public bool Parked(ulong id) { return mPark.ContainsKey(id); }
        public bool Woken(ulong id) { P p; return mPark.TryGetValue(id, out p) && p.WakeAt >= 0; }
        // The number of the park this Sim is in (Parks at that park, from 1); 0: not parked. Ended: the park with that number
        // is over. A check asks this, not "parked now": a far Sim that left the park is parked again once its dwell is over.
        public int Seq(ulong id) { P p; return mPark.TryGetValue(id, out p) ? p.Seq : 0; }
        public bool Ended(ulong id, int seq) { return seq != 0 && Seq(id) != seq; }
        // Verdict of a line whose arm adds an interaction through EA (push, contact). EA's insert runs the interaction's Test
        // and returns without a word when it fails: nothing is queued, no add hook runs, no wake. queued: the add was seen;
        // counted: how far the line's counter moved. null: pass. A refused arm is named as such, not as a wake defect.
        public static string AddWhy(bool queued, int counted)
        {
            if (!queued) return "EA refused the arm's interaction (its Test): nothing was queued, so there was nothing to wake for";
            return counted > 0 ? null : "the interaction was queued but the line's counter did not move";
        }
        public List<ulong> Ids() { List<ulong> l = new List<ulong>(mPark.Keys); l.Sort(); return l; }  // id order (docs/355 §3.4)

        void Fail(int step) { if (FailStep == step) { FailStep = -1; throw new InvalidOperationException("far_fail " + step); } }

        // §3.2 steps 1-5 (hold first), all or nothing (GF5). kRefused: no row (household, selected, unknown scope, or a second
        // owner, docs/345 V1, V2); kHoldRefused: the T4 gate (docs/345 §6.5: no T4 without the hold), nothing written;
        // kAborted: a step failed or threw, every earlier step undone, the Sim is live and whole.
        public int Park(ulong id, bool player, IOps ops)
        {
            if (Own.Claim(id, player) != FarSimOwnCore.kOk) return kRefused;
            try
            {
                Fail(SHold);
                if (!ops.Hold(id)) { WouldPark++; Own.Release(id, FarHoldCore.OwnerFS); return kHoldRefused; }
                Own.Mark(id, FarSimOwnCore.MHeld, true);
                Fail(SUnqueue);
                if (!ops.Unqueue(id)) return Abort(id, ops);
                Fail(SDropUpdate);
                if (!ops.DropUpdate(id)) return Abort(id, ops);
                Own.Mark(id, FarSimOwnCore.MNoUpdate, true);
                Fail(SHide);
                if (!ops.Hide(id, true)) { ops.Hide(id, false); return Abort(id, ops); }
                Own.Mark(id, FarSimOwnCore.MHide, true);
                Fail(ST4);
                if (!ops.T4(id)) return Abort(id, ops);
                Own.Mark(id, FarSimOwnCore.MAsleep, true);
            }
            catch (Exception) { return Abort(id, ops); }
            P n = new P();
            n.Seq = ++Parks;
            mPark[id] = n;
            if (mPark.Count > High) High = mPark.Count;
            return kOk;
        }

        int Abort(ulong id, IOps ops)
        {
            Clear(id, ops);
            Own.Release(id, FarHoldCore.OwnerFS);
            Aborted++;
            return kAborted;
        }

        // Undo every write mark in reverse order of the park; one undo that throws does not skip the others. True: no write
        // mark is left (MAsleep is the sleep entry, cleared when the Sim's task runs again).
        public bool Clear(ulong id, IOps ops)
        {
            int m = Own.Marks(id);
            if ((m & FarSimOwnCore.MHide) != 0) { try { if (ops.Hide(id, false)) Own.Mark(id, FarSimOwnCore.MHide, false); } catch (Exception) { } }
            if ((m & FarSimOwnCore.MNoUpdate) != 0) { try { if (ops.AddUpdate(id)) Own.Mark(id, FarSimOwnCore.MNoUpdate, false); } catch (Exception) { } }
            if ((m & FarSimOwnCore.MHeld) != 0) { try { ops.Unhold(id); Own.Mark(id, FarSimOwnCore.MHeld, false); } catch (Exception) { } }
            return (Own.Marks(id) & ~FarSimOwnCore.MAsleep) == 0;
        }

        // §3.3: unpark on the restore task (steps 1-3: unhide, SimUpdate back, hold released before the wake), then the wake.
        // fallback: line 8 ran before this call (T19 at the resume). False: a mark is left or the wake failed; the caller
        // resets the Sim through EA.
        public bool Unpark(ulong id, IOps ops, long now, bool fallback)
        {
            P p;
            if (!mPark.TryGetValue(id, out p) || p.WakeAt >= 0) return false;
            p.Fallback = fallback;
            if (!Clear(id, ops)) return false;
            p.WakeAt = now;
            return ops.Wake(id);
        }

        // The Sim's park loop, after its sleep returned. WOurs: our wake (T18, or T19 when the restore fell back; fallback
        // says which); the row is released. WForeign: somebody else woke it (docs/355 §3.2 step 6, foreignWake); the caller
        // restores it inline, then calls Resumed again. WGone: the record was already dropped (unpark all), nothing to do.
        public int Resumed(ulong id, IOps ops, out bool fallback)
        {
            P p;
            fallback = false;
            if (!mPark.TryGetValue(id, out p)) return WGone;
            if (p.WakeAt < 0) { Foreign++; return WForeign; }
            fallback = p.Fallback;
            Drop(id, ops);
            if (fallback) Fallbacks++; else Resumes++;
            return WOurs;
        }

        // A woken Sim that did not resume within the timeout (docs/355 §3.3, T19), in id order.
        public List<ulong> TimedOut(long now, long ticks)
        {
            List<ulong> l = null;
            foreach (KeyValuePair<ulong, P> e in mPark) if (e.Value.WakeAt >= 0 && now - e.Value.WakeAt > ticks) { if (l == null) l = new List<ulong>(); l.Add(e.Key); }
            if (l != null) { l.Sort(); Timeouts += l.Count; }
            return l;
        }

        // The park record and the row go together: write marks undone, sleep mark off, row released (T18, T19, T24).
        public void Drop(ulong id, IOps ops)
        {
            Clear(id, ops);
            mPark.Remove(id);
            Own.Mark(id, FarSimOwnCore.MAsleep, false);
            Own.Release(id, FarHoldCore.OwnerFS);
        }

        // Go-live restore checks (docs/355 §4), read on the restore task before the wake. Bit (1 << line) per failed line.
        public struct Facts
        {
            public bool OneInstance, Owned;                  // 1: CreatedSim is this object, no second Sim, our row until T18
            public bool SpotFromEa, OnScreen, ViewReason;    // 2: EA's placement; out of view unless jump / observed
            public bool MotivesInRange, QueueEmpty, EaPush;  // 3: no motive write, empty queue unless EA pushed (eaPush)
            public bool Held;                                // 4: still held after the release (must be false)
            public int DriftWrites;                          // 5: drift writes that reached a player pair (FS-9 FvDrift; must be 0)
            public bool OutfitOk, AgeOk, AtWork, Standing, NoCarry;  // 6
        }

        public int Check(Facts f)
        {
            int bad = 0;
            if (!f.OneInstance || !f.Owned) bad |= 1 << LOne;
            if (!f.SpotFromEa || (f.OnScreen && !f.ViewReason)) bad |= 1 << LSpot;
            if (!f.MotivesInRange || (!f.QueueEmpty && !f.EaPush)) bad |= 1 << LMotives;
            if (f.Held) bad |= 1 << LAlarms;
            if (f.DriftWrites != 0) bad |= 1 << LDrift;
            if (!f.OutfitOk || !f.AgeOk || f.AtWork || !f.Standing || !f.NoCarry) bad |= 1 << LOutfit;
            for (int i = 1; i <= LOutfit; i++) if ((bad & (1 << i)) != 0) LineFail[i]++;
            if (bad != 0) LineFail[8]++;  // line 8: the fallback runs
            return bad;
        }

        // World quit, switch off (after every Sim was unparked and dropped): a record left is counted half built by the table.
        public void Reset() { mPark.Clear(); FailStep = -1; }
    }
}
