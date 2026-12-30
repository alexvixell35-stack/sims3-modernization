using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // farscenelease (F4 of the far-Sim liveness design, 2026-12-18: return to far when the camera leaves; default on, needs the
    // live far driver). Rules: FarLeaseCore.cs (selftest tools/selftest/farlease). [not compiled] NOT RUN.
    //   - Lease: every scene Sim once F2's fade is done (FarScene.cs ScnStep) and every street walker F3 pushed (FarWalk.cs
    //     FwkBring) gets a lease that lives only in memory (at most 16; a full table makes no lease, counted).
    //   - Once a real second (not while DrHeld: save, travel, CAS, build; the far frame does not run while paused): the lease
    //     ENDS when the Sim was unseen (off screen and UfPosUnseen) for 20 real s with no household-scope Sim within 80 m, at a
    //     safe point (no parent: not carried, not in a car [guess: a Sim in a car has the car as parent]; not in a rabbit hole).
    //     The Sim then goes far with F2's take (ScnTake: FS-16's take steps, a record without placeholder at its spot; a child,
    //     teen or elder of F5 goes back as a removed resident, FarGroup.cs FsgTakeAway), one take a check, and the Sim is noted
    //     for its venue (FarLeaseCore.Back, memory only): F2's pick asks that list first when the view comes back to the lot
    //     (pick rule 2; FarScene.cs ScnPick). The far model's own row is not written: it is computed from its plan [the design
    //     says "the far model records it at this venue"; the note is ours, so nothing changes in the machine].
    //     Extra hold [shortcut]: while a viewer is inside FS-16's wake distance (UhHoldStays false), the unseen clock is held as
    //     for a household Sim near; a take there would be rebuilt by FS-16 on the next near wake (the 1208n loop of FarTake.cs).
    //   - The lease is DROPPED (the Sim stays an ordinary NPC, EA's) when the Sim is gone, turns household scope, is parked by
    //     the ring (FS-7 owns it), a household Sim's interaction targets it or is linked to it (HhLinkedNpc, also a situation
    //     with a household Sim), any far exclusion names it (LgTakeExcl: FsExcl with situations such as a party or a date, ties,
    //     timed buffs, plus clubkeep), the player clicks or follows it (FarSimLive.cs FslSeen: camera focus or follow, map tag),
    //     or a due take finds no safe point for 30 real s (the wait's maximum).
    //   - Cap: with farscenelease on, a scene Sim still leased counts toward F2's cap (4, or 8 with farscenegroup), so a Sim left
    //     behind holds a slot until its lease ends (FlsRoom, asked in ScnTry). Both off: F2's own 4 alone.
    // Save: the lease table is never saved and the save changes nothing here; F2's flush handles hidden and fading scene Sims.
    // After a load every Sim is an ordinary far-model Sim (a new far driver drops the table). Household, selected and unknown
    // scope: never leased, never taken (IsPlayerSim at the lease, each check and in ScnTake). HouseholdToo is not read.
    // Lines "farscenelease: lease|far|drop|kept ..." (capped) and "farscenelease: sum" every 30 checks. Counter slots 9884-9899
    // (kFlsSlots, docs/registry.md `fixes-9884`, PR #3 question 1): FarLeaseCore.K slot i.
    public static partial class Fixes
    {
        sealed class FlsRec { public Sim S; public SimDescription D; public Lot L; public bool Walker; public readonly FarLeaseCore.Clock C = new FarLeaseCore.Clock(); }
        static readonly FarLeaseCore sFls = new FarLeaseCore();
        static readonly FarLeaseCore.Back sFlsBack = new FarLeaseCore.Back();
        static readonly Dictionary<ulong, FlsRec> sFlsL = new Dictionary<ulong, FlsRec>();
        static readonly List<ulong> sFlsClick = new List<ulong>();   // clicked or followed since the last check
        static readonly long[] sFlsArm = new long[FarLeaseCore.kK], sFsgArm = new long[FarGroupCore.kK];
        static object sFlsModel;
        static int sFlsLines, sFlsChecks;
        const int kFlsSlots = 9884, kFlsLogCap = 300, kFlsClickCap = 16;

        static bool FlsOn() { return ShortcutOn("farscenelease") && sFs != null && FsoLive(); }

        // LgFrame (Liveness.cs), every far frame: F5's pending members, then once a real second the leases
        static void FlsFrame(long now)
        {
            if (sFlsModel != sFs) { sFlsL.Clear(); sFlsBack.Clear(); sFlsClick.Clear(); sFsgL.Clear(); sFlsModel = sFs; sFlsLines = 0; sFsgLines = 0; }   // a new world
            long us = CbNowUs();
            try { FsgFrame(us); }
            catch (ResetException) { throw; }
            catch (Exception) { sFsg.K[FarGroupCore.Errors]++; }
            if (kFsgSlots >= 0 && FsgOn()) KMirror(sFsg.K, kFsgSlots, FarGroupCore.kK);
            if (!FlsOn()) { if (sFlsL.Count > 0 || sFlsBack.Count > 0) { sFlsL.Clear(); sFlsBack.Clear(); } sFlsClick.Clear(); return; }   // off: the Sims stay EA's
            if (!sFls.Due(us)) return;
            try { if (!DrHeld()) { if (sFls.Resumed(us)) foreach (FlsRec r in sFlsL.Values) r.C.Reset(); FlsCheck(us); } }
            catch (ResetException) { throw; }
            catch (Exception) { sFls.K[FarLeaseCore.Errors]++; }
            sFlsClick.Clear();
            sFls.K[FarLeaseCore.Live] = sFlsL.Count;
            if (kFlsSlots >= 0) KMirror(sFls.K, kFlsSlots, FarLeaseCore.kK);
            if (++sFlsChecks % kVwTickS == 0) { FlsLog(sFls.Line("sum", sFlsL.Count)); if (FsgOn()) FsgLog(sFsg.Line("sum", sFsgL.Count)); }
        }

        static void FlsCheck(long us)
        {
            if (sFlsL.Count == 0) return;
            bool took = false;
            foreach (ulong id in new List<ulong>(sFlsL.Keys))
            {
                FlsRec r = sFlsL[id];
                try
                {
                Sim s = r.S;
                bool gone = s == null || s.HasBeenDestroyed || r.D.CreatedSim != s, player = !gone && IsPlayerSim(s);
                int st;
                if (gone || player) st = FarLeaseCore.Step(r.C, gone, player, false, false, false, false, false, 0, false, us);
                else
                {
                    bool seen = World.IsObjectOnScreen(s.ObjectId) || !UfPosUnseen(s.Position, kUfSimRadiusM);
                    int hh = ScnHoldCm(s);   // F4's hold, shared with F2's give-up (FarScene.cs): a viewer inside FS-16's wake distance holds the clock (header)
                    st = FarLeaseCore.Step(r.C, false, false, sFpCore != null && Fp.Parked(id), FlsHhLinked(s), LgTakeExcl(s, r.D) != FM.XNone,
                        sFlsClick.Contains(id), seen, hh, s.Parent == null && !s.SimInRabbitHolePosture, us);
                }
                if (st == FarLeaseCore.Keep) { if (r.C.DueUs >= 0) sFls.K[FarLeaseCore.WaitSafe]++; continue; }
                if (st == FarLeaseCore.End && took) continue;   // one take a check; it is due again next second
                sFlsL.Remove(id);
                if (st != FarLeaseCore.End)
                {
                    int k = FarLeaseCore.Counter(st);
                    sFls.K[k]++;
                    FlsLog("drop why=" + FarLeaseCore.kName[k], r);
                    continue;
                }
                took = true;
                ScnRec t = new ScnRec(); t.S = s; t.D = r.D; t.L = r.L; t.Spot = s.Position; t.Us = us;
                if (!ScnTake(t)) { sFls.K[FarLeaseCore.TakeNo]++; FlsLog("kept why=take-refused", r); continue; }
                sFls.K[FarLeaseCore.Taken]++;
                if (r.L != null && Ft4AgeOk(r.D)) sFlsBack.Note(r.L.LotId, id);   // F2 leads are young adults or adults: only they are picked again
                FlsLog("far kind=" + (r.Walker ? "walker" : "scene"), r);
                }
                catch (ResetException) { throw; }
                catch (Exception) { sFls.K[FarLeaseCore.Errors]++; sFlsL.Remove(id); }   // only this lease ends; the Sim stays EA's
            }
        }

        // a household Sim's interaction links to or targets this Sim, or it shares a situation with one (HhLinkedNpc)
        static bool FlsHhLinked(Sim s)
        {
            if (HhLinkedNpc(s, s.CurrentInteraction)) return true;
            Household hh = Household.ActiveHousehold;
            if (hh == null) return true;   // no active household: unknown scope
            foreach (Sim h in hh.AllActors)
            {
                if (h == null || h.HasBeenDestroyed) continue;
                InteractionInstance ii = h.CurrentInteraction;
                if (ii != null && ii.Target == s) return true;
            }
            return false;
        }

        // F2 (fade done, FarScene.cs ScnStep) and F3 (pushed, FarWalk.cs FwkBring): the Sim is ours until its lease ends or drops
        static void FlsLease(Sim s, SimDescription d, Lot l, bool walker)
        {
            try
            {
                if (!FlsOn() || s == null || d == null || s.HasBeenDestroyed || IsPlayerSim(s)) return;
                ulong id = d.SimDescriptionId;
                if (!sFlsL.ContainsKey(id) && sFlsL.Count >= FarLeaseCore.kMaxLeases) { sFls.K[FarLeaseCore.Full]++; return; }
                FlsRec r = new FlsRec(); r.S = s; r.D = d; r.L = l; r.Walker = walker;
                sFlsL[id] = r;
                sFlsBack.Forget(id);
                sFls.K[walker ? FarLeaseCore.Walkers : FarLeaseCore.Leased]++;
                FlsLog("lease kind=" + (walker ? "walker" : "scene"), r);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFls.K[FarLeaseCore.Errors]++; }
        }

        // ScnTry: room for one more scene Sim (F2's list plus leased scene Sims, cap 4 or 8 with groups)
        static bool FlsRoom()
        {
            bool on = FlsOn();
            int leased = 0;
            if (on) foreach (FlsRec r in sFlsL.Values) if (!r.Walker) leased++;
            return FarLeaseCore.Room(sScnL.Count, leased, on, FsgOn());
        }

        // F2's pick (ScnPick), first: a Sim taken far from this lot, newest first, still far, idle and of F2's kind
        static SimDescription FlsBack(Lot lot)
        {
            if (lot == null || sFlsBack.Count == 0 || !FlsOn()) return null;
            foreach (ulong id in sFlsBack.Of(lot.LotId))
            {
                SimDescription d = SimDescription.Find(id);
                int dist;
                if (d == null || IsPlayerDesc(d) || !Ft4AgeOk(d) || sLg.IsPending(id) || sEc.Has(id) || !EcMay(d)) continue;   // EcMay: no body, scope, role, idle, away, home
                if (!sFt4.Has(id) && !sDs.ContainsKey(id)) continue;   // no longer far
                if (sFt4.Has(id) && !sUhNoPh.ContainsKey(id) && LgT4(id, out dist) == null) continue;   // a placeholder: F2's own rule (off screen, past R_far)
                sFls.K[FarLeaseCore.BackPick]++;
                return d;
            }
            return null;
        }

        // FarSimLive.cs FslSeen (camera focus or follow, map tag click): a leased Sim the player looks at stays EA's
        static void FlsClicked(Sim s)
        {
            try
            {
                if (sFlsL.Count == 0 || s == null || s.SimDescription == null || sFlsClick.Count >= kFlsClickCap) return;
                ulong id = s.SimDescription.SimDescriptionId;
                if (sFlsL.ContainsKey(id) && !sFlsClick.Contains(id)) sFlsClick.Add(id);
            }
            catch (Exception) { }
        }

        static void FlsLog(string what, FlsRec r)
        {
            FlsLog("farscenelease: " + what + " sim=0x" + r.D.SimDescriptionId.ToString("X16") + " lot=0x" + (r.L != null ? r.L.LotId : 0UL).ToString("X16"));
        }
        static void FlsLog(string l) { if (sFlsLines++ < kFlsLogCap) DiagLine(l); }

        // agent / harness: the counts now (both features)
        public static string FarSceneLeaseStatus()
        {
            return sFls.Line("now on=" + (FlsOn() ? 1 : 0), sFlsL.Count) + " | " + sFsg.Line("now on=" + (FsgOn() ? 1 : 0), sFsgL.Count);
        }

        // harness (reflect_call Ts3Fixes.Fixes.FarSceneLeaseCheck "<what>", tour farsim-live-lease-group-1218): "arm" keeps the
        // counters; "wait" reports since arm and never throws (a step's until polls it); "expect broken": both switches off,
        // nothing leased or grouped since arm; "lease expect fixed": a lease made and a lease ended far since arm; "group expect
        // fixed": a group of 2 or more since arm. Every expect: errors 0, groups' player 0 and schoolCast 0 since arm, leases at
        // most 16. A WRONG answer throws, so the repro step fails.
        static long FlsSince(int i) { return sFls.K[i] - sFlsArm[i]; }
        static long FsgSince(int i) { return sFsg.K[i] - sFsgArm[i]; }
        public static string FarSceneLeaseCheck(string what)
        {
            string r;
            bool clean = FlsSince(FarLeaseCore.Errors) == 0 && FsgSince(FarGroupCore.Errors) == 0 && FsgSince(FarGroupCore.Player) == 0
                && FsgSince(FarGroupCore.SchoolCast) == 0 && sFlsL.Count <= FarLeaseCore.kMaxLeases;
            long leased = FlsSince(FarLeaseCore.Leased) + FlsSince(FarLeaseCore.Walkers), taken = FlsSince(FarLeaseCore.Taken), g2 = FsgSince(FarGroupCore.Groups2);
            string tail = " leased " + leased + " taken " + taken + " backpick " + FlsSince(FarLeaseCore.BackPick) + " groups2 " + g2 + " members " + FsgSince(FarGroupCore.Members)
                + " schoolCast " + FsgSince(FarGroupCore.SchoolCast) + " player " + FsgSince(FarGroupCore.Player) + " errors " + (FlsSince(FarLeaseCore.Errors) + FsgSince(FarGroupCore.Errors)) + " live " + sFlsL.Count;
            if (what == "arm") { Array.Copy(sFls.K, sFlsArm, FarLeaseCore.kK); Array.Copy(sFsg.K, sFsgArm, FarGroupCore.kK); r = "armed: " + FarSceneLeaseStatus(); }
            else if (what == "wait") r = "armed: wait" + tail;
            else if (what == "expect broken") r = (!FlsOn() && !FsgOn() && leased == 0 && FsgSince(FarGroupCore.Members) == 0 && clean ? "as expected: switches off" : "WRONG: switches off") + tail;
            else if (what == "lease expect fixed") r = (leased > 0 && taken > 0 && clean ? "as expected: lease" : "WRONG: lease") + tail;
            else if (what == "group expect fixed") r = (g2 > 0 && clean ? "as expected: group" : "WRONG: group") + tail;
            else r = "WRONG: unknown check";
            r += " (" + what + ")";
            DiagLine("farscenelease check: " + r);
            if (r.StartsWith("WRONG")) throw new InvalidOperationException("farscenelease check: " + r);
            return r;
        }
    }
}
