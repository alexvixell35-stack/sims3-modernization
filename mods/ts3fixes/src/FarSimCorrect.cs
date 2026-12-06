using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;

namespace Ts3Fixes
{
    // FS-10 of docs/340 §6.3 (2026-12-04): the harness side of the far-Sim correctness queue (fs10-correct-1204). No switch,
    // no game effect unless a repro calls it (reflect_call Ts3Fixes.Fixes.FarSimCorrectCheck "<mode> ...").
    //   - Forced go-far (docs/355 §5 far_force_far): "force-arm N" takes the N lowest-id NPCs that are eligible (GF1), not in
    //     a rabbit hole and farther than R_far from every viewer point of the last pass, cancels their queues (as setup_sims)
    //     and moves their dwell clock back by FarDwellMin. Nothing else is skipped: the machine's T1 runs through the normal
    //     Boundary call, then each Sim's own park point runs GF2-GF7, the snapshot, the FS-8 hold and the park.
    //   - Contract lines on a parked Sim (docs/340 §3.5, docs/355 §4), "<line>-arm" then "<line> expect fixed": timer (an
    //     alarm the Sim owns comes due), level (Career.PromoteIfShould), push (Sim.MakeSimGoHome, an EA push; Go Here at its
    //     own spot when EA's GoHome test refuses a Sim on its home lot; a push EA did not queue fails by that name), camera
    //     (Camera.FocusOnSim), follow (Camera.FollowSim, unlocked by the check; replaces a select line: PlumbBob.ForceSelectActor
    //     on an NPC runs CheckForChangeInActiveHousehold, which changes the active household and marks its Sims protected), contact
    //     (the active Sim adds Chat on it), travel (the travel hook's body; EA's travel itself is not run). Each check: the
    //     Sim left the park (the park of the arm is over, FarSimParkCore.Ended; a later park of the still-far Sim is allowed;
    //     travel: nothing parked right after the flush), the line's counter moved, nothing half built. FS-14 story (farsimnraas, FarSimNraas.cs): Household.Remove
    //     then Household.Add on a parked Sim in a household of 2 or more; the Sim wakes before EA's Remove body, ownerConflict 0.
    //   - "save expect fixed" (flush before EA's save), "reload expect fixed" (after load_save: nothing parked, no row, no
    //     far record), "household expect fixed" (every household Sim refused by the forced go-far and never parked),
    //     "whole expect fixed" (must-be-0 counters: half built, [5177], [5207], [5218], [5219], the machine's household
    //     counters).
    //   - "drift expect fixed" (farsimdrift on, after a travel-arm flush): no drift write reached a player pair, counts.
    //   - Off arm ("<mode> expect broken", farsimt3 off): no live driver, nothing parked, the forced go-far refuses.
    // Counters [5320-5329]: forced go-fars / forced refused (not eligible, not far, no pass yet) / line checks passed /
    // line checks failed / test alarms fired / of those with the owner still parked (must be 0) / 5326-5329 spare.
    public static partial class Fixes
    {
        const int kFsc = 5320;
        static readonly List<ulong> sFsCorUsed = new List<ulong>();
        static Sim sFscSim;
        static InteractionInstance sFscChat;
        static long sFscDue = -1, sFscFire = -1;
        static bool sFscFireParked;
        static int sFscBase, sFscSeq, sFscAfter;  // Seq: the park the armed Sim was in; After: parked right after the travel flush
        static ulong sFscId;
        static bool sFscQueued;  // push, contact: EA queued the arm's interaction (its Test passed)
        static string sFscHow;   // push: which EA push the arm used

        public static string FarSimCorrectCheck(string what)
        {
            string r;
            try { r = FscCheck(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            r = r + " (" + what + ")";
            DiagLine("farsim correct check: " + r);
            int[] k = PatchCounters();
            if (r.StartsWith("as expected")) k[kFsc + 2]++;
            else if (!r.StartsWith("armed")) { k[kFsc + 3]++; throw new InvalidOperationException("farsim correct check: " + r); }
            return r;
        }

        static string FscForce(Sim s, long now)
        {
            SimDescription d = s.SimDescription;
            ulong id = d.SimDescriptionId;
            int excl = FsExcl(s);
            if (excl != FM.XNone) return "excluded " + FM.kExclName[excl];
            int dCm = FsDistCm(s.Position);
            if (dCm <= sFs.C.FarRadiusCm) return "not far (" + dCm / 100 + " m)";
            ulong home = d.LotHome != null ? d.LotHome.LotId : 0;
            // the dwell this hook skips is what keeps a T1 out of the flap window: farstack4-1204e and -1205h forced a Sim
            // 359 ticks after its go-live and the sweep counted the flap
            FM.Rec r0 = sFs.Find(id);
            if (sFs.M.InFlapWindow(r0, now)) return "live " + (now - r0.LastGoLive) + " ticks ago (inside FlapWindowMin)";
            sFs.Boundary(id, now, FM.XNone, dCm, false, false, false, home);  // the record, FarSince = now
            FM.Rec r = sFs.Find(id);
            if (r == null || r.State != FM.Live) return "no live record (" + (r == null ? "none" : FM.kStateName[r.State]) + ")";
            r.FarSince = now - sFs.C.Ticks(sFs.C.FarDwellMin);  // test hook: the dwell is over; nothing else is skipped
            sFs.Boundary(id, now, FM.XNone, dCm, false, false, false, home);  // T1
            return r.State == FM.GoFarPending ? null : "T1 refused (" + FM.kStateName[r.State] + (now < r.RetryAt ? ", retry wait" : "") + ")";
        }

        // The parked Sim a line uses: lowest id, not used by an earlier line of this load; career: one with a Career.
        static Sim FscParked(bool career, bool pair)
        {
            foreach (ulong id in Fp.Ids())
            {
                Sim s;
                if (sFsCorUsed.Contains(id) || !sFpSims.TryGetValue(id, out s) || s == null || s.HasBeenDestroyed || !FpAsleep(s)) continue;
                if (career && !(s.SimDescription.Occupation is Career)) continue;
                if (pair && (s.SimDescription.Household == null || s.SimDescription.Household.NumMembers < 2)) continue;  // FS-14 story: the household stays
                sFsCorUsed.Add(id);
                return s;
            }
            return null;
        }

        // "reload expect fixed": what the load left. The world quit reset every table (FsReset). With the driver on over the
        // load (farsim + farsimt3) the answer is taken when the world load ends, before the driver starts again (FscAtLoad),
        // not when the check runs: seconds later at speed 3 the new driver has far records and parks of its own.
        static string sFscLoad;
        static string FscReload()
        {
            bool far = false;
            if (sFs != null) for (int i = 0; i < sFs.Count; i++) if (sFs.At(i).State >= FM.GoFarPending && sFs.At(i).State <= FM.PendingLive) far = true;
            return (Fp.Count == 0 && sFso.Count == 0 && !far && sFso.HalfBuilt == 0 ? "as expected: " : "WRONG: ") + "after the load: parked " + Fp.Count + ", owned " + sFso.Count + ", far records " + far + ", half built " + sFso.HalfBuilt;
        }
        // null (driver off, or an error here: never in the way of the driver start): the check reads its own moment
        static void FscAtLoad() { sFscLoad = null; try { if (FsOn()) sFscLoad = FscReload() + " (at the end of the world load)"; } catch (Exception) { } }

        static void FscFired() { sFscFire = SimClock.CurrentTicks; sFscFireParked = FpAsleep(sFscSim); int[] k = PatchCounters(); k[kFsc + 4]++; if (sFscFireParked) k[kFsc + 5]++; }

        static bool FscWhole(out string why)
        {
            int[] k = PatchCounters();
            long hh = sFs == null ? 0 : sFs.N[FM.CHouseholdInFar] + sFs.N[FM.CHhCaughtInFar] + sFs.N[FM.CDriftHousehold] + sFs.N[FM.COwnerConflict];
            why = "half built " + sFso.HalfBuilt + ", [5177] " + k[kFpC + 7] + FpMust0Why() + ", [5207] " + k[kFhs + 7] + ", [5218] " + k[kFsl + 7] + ", [5219] " + k[kFsl + 8] + ", household counters " + hh + ", parked " + Fp.Count;
            return sFso.HalfBuilt == 0 && k[kFpC + 7] == 0 && k[kFhs + 7] == 0 && k[kFsl + 7] == 0 && k[kFsl + 8] == 0 && hh == 0;
        }

        static string FscCheck(string what)
        {
            int[] k = PatchCounters();
            string[] w = what.Split(' ');
            string mode = w[0];
            bool on = what.EndsWith("expect fixed"), arm = mode.EndsWith("-arm");
            if (arm) mode = mode.Substring(0, mode.Length - 4);
            if (!arm && !on)
                return !FsoLive() && Fp.Count == 0 ? "as expected: farsimt3 off, no live driver, nothing parked, a forced go-far has nothing to run"
                    : "WRONG: farsimt3 " + ShortcutOn("farsimt3") + ", parked " + Fp.Count;
            if (mode == "reload") return sFscLoad ?? FscReload();
            if (sFs == null || !FsoLive()) return "WRONG: live driver not running (farsim + farsimt3 + farhold on, farsimshadow off, FarSimShadow start)";
            long now = SimClock.CurrentTicks;
            string why;
            if (mode == "force")
            {
                if (!arm) return "WRONG: use force-arm N";
                if (sFsViewers.Count == 0) { k[kFsc + 1]++; return "armed: no boundary pass yet (no viewer points)"; }
                int n = w.Length > 1 ? int.Parse(w[1]) : 4, done = 0;
                List<Sim> l = new List<Sim>();
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.InWorld && !IsPlayerSim(s)
                        && !s.SimInRabbitHolePosture && !Fp.Parked(s.SimDescription.SimDescriptionId)) l.Add(s);
                l.Sort(FsCmpSim);
                string log = "";
                Dictionary<string, int> refused = new Dictionary<string, int>();   // why each candidate was refused (farstack4-1204f: 0 of 4, reasons unknown)
                foreach (Sim s in l)
                {
                    if (done >= n) break;
                    string no = FscForce(s, now);
                    if (no != null)
                    {
                        k[kFsc + 1]++;
                        int cut = no.IndexOf(" (");
                        string key = cut > 0 && !no.StartsWith("T1") && !no.StartsWith("no live") ? no.Substring(0, cut) : no;   // keep the state of T1 and no-record refusals
                        int c; refused.TryGetValue(key, out c); refused[key] = c + 1;
                        continue;
                    }
                    if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();  // as setup_sims: the park needs an idle pass (GF2)
                    done++; k[kFsc]++;
                    log += (log.Length > 0 ? ", " : "") + s.FullName;
                }
                string no2 = "";
                foreach (KeyValuePair<string, int> e in refused) no2 += (no2.Length > 0 ? ", " : "") + e.Key + " x" + e.Value;
                return "armed: forced go-far of " + done + " of " + n + " (" + log + ")" + (no2.Length > 0 ? "; candidates " + l.Count + ", refused: " + no2 : "");
            }
            if (mode == "parked") return Fp.Count > 0 ? "as expected: " + Fp.Count + " parked through the real path (parks " + Fp.Parks + ", would park " + Fp.WouldPark + ", aborted " + Fp.Aborted + ")"
                                                     : "WRONG: nothing parked (parks " + Fp.Parks + ", would park " + Fp.WouldPark + ", park-point waits " + sFpWait + ", aborted " + Fp.Aborted + ")";
            if (mode == "drift") return (FscWhole(out why) && sFsDrift ? "as expected: " : "WRONG: ") + "farsimdrift " + sFsDrift + ", pairs written " + k[kFsl + 4] + ", skipped (EP7) " + k[kFsl + 5] + ", cut to keep the state " + k[kFsl + 6] + ", pair-days " + k[kFsPairDays] + "; " + why;
            if (mode == "whole") return (FscWhole(out why) ? "as expected: " : "WRONG: ") + why;
            if (mode == "save") return (sFpFlushes > 0 && sFpAfterFlush == 0 && FscWhole(out why) ? "as expected: " : "WRONG: ") + "flushes " + sFpFlushes + ", parked when EA saved " + sFpAfterFlush;
            if (mode == "household")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) return "WRONG: no active household";
                int refused = 0, all = 0;
                foreach (Sim s in hh.AllActors)
                {
                    if (s == null || s.SimDescription == null) continue;
                    all++;
                    if (FscForce(s, now) != null && !Fp.Parked(s.SimDescription.SimDescriptionId) && !sFso.Owned(s.SimDescription.SimDescriptionId)) refused++;
                }
                return (all > 0 && refused == all && FscWhole(out why) ? "as expected: " : "WRONG: ") + "household Sims refused " + refused + " of " + all + " (HouseholdToo " + HouseholdTooOn() + ")";
            }
            // contract lines on one parked Sim
            if (arm)
            {
                sFscSim = FscParked(mode == "level", mode == "story");
                if (sFscSim == null) return "armed: no parked Sim" + (mode == "level" ? " with a career" : mode == "story" ? " in a household of 2 or more" : "");
                Sim s = sFscSim;
                sFscId = s.SimDescription.SimDescriptionId; sFscSeq = Fp.Seq(sFscId);
                sFscBase = mode == "timer" ? k[kFhs + 3] : mode == "level" ? k[kFhs + 5] : mode == "push" ? Fp.Foreign : mode == "camera" || mode == "follow" || mode == "contact" ? k[kFsl + 1] : mode == "travel" ? k[kFsl + 2] : mode == "story" ? k[kFsn + 2] + k[kFsn + 3] : 0;
                if (mode == "timer") { sFscFire = -1; sFscDue = now + SimClock.ConvertToTicks(1f, TimeUnit.Minutes); AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, FscFired, "Ts3Fixes farsim correct", AlarmType.NeverPersisted, s); }
                else if (mode == "level") ((Career)s.SimDescription.Occupation).PromoteIfShould();
                else if (mode == "push")
                {
                    // EA's GoHome test refuses a Sim on its home lot (GoHome.Definition.Test [decompiled]); InsertInteraction then
                    // returns before OnAddedToQueue: no add hook, no wake (farstack4-1204d: "left the park True, foreign wakes 0").
                    // Then Go Here at its own spot, whose Test() always passes [decompiled]. [5206] counts the add hook on a parked Sim.
                    int h0 = k[kFhs + 6];
                    Sim.MakeSimGoHome(s, false);
                    sFscHow = "GoHome";
                    if (k[kFhs + 6] == h0)
                    {
                        sFscHow = "GoHere at its spot (EA refused GoHome, on its home lot " + (s.LotCurrent == s.LotHome) + ")";
                        InteractionInstance gh = Terrain.GoHere.GetSingleton(s, s.Position).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                        if (gh is Terrain.GoHere) ((Terrain.GoHere)gh).SetDestination(s.Position, false);
                        s.InteractionQueue.Add(gh);
                    }
                    sFscQueued = k[kFhs + 6] > h0;
                }
                else if (mode == "camera") Camera.FocusOnSim(s);
                else if (mode == "follow") Camera.FollowSim(s, false);  // never PlumbBob.ForceSelectActor: it switches the active household
                else if (mode == "contact")
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null) return "armed: no active Sim";
                    sFscChat = new SocialInteractionA.Definition("Chat", new string[0], null, false).CreateInstance(s, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sFscQueued = a.InteractionQueue.Add(sFscChat);  // false: EA's Chat test refused, no contact to observe
                }
                else if (mode == "travel") { FslTravel(); sFscAfter = Fp.Count; }
                else if (mode == "story") { Household h = s.SimDescription.Household; h.Remove(s.SimDescription); h.Add(s.SimDescription); }  // FS-14: move-out and back, as a story mod does
                else return "WRONG: unknown line " + mode;
                return "armed: " + mode + " on " + s.FullName + (mode == "level" || mode == "travel" || mode == "story" ? ", parked after the call " + FpAsleep(s) : "")
                    + (mode == "push" ? ", " + sFscHow + ", queued " + sFscQueued : mode == "contact" ? ", queued " + sFscQueued : "");
            }
            Sim t = sFscSim;
            if (t == null) return "WRONG: no parked Sim for " + mode + " (the forced go-far did not park)";
            // The park of the arm is over. Not "not parked now": the Sim is still far, so it is parked again once its dwell is
            // over (30 sim minutes, under 3 s at speed 3), before this check runs (farstack4-1204c, farsim-fs10-level).
            bool left = Fp.Ended(sFscId, sFscSeq), ok;
            string res;
            if (mode == "timer") { ok = sFscFire >= 0 && !sFscFireParked && sFscFire - sFscDue <= kFhsLateTicks && k[kFhs + 3] > sFscBase; res = "fired " + (sFscFire >= 0) + " late " + (sFscFire - sFscDue) + " ticks, parked at the fire " + sFscFireParked + ", wakes " + (k[kFhs + 3] - sFscBase); }
            else if (mode == "level") { ok = k[kFhs + 5] > sFscBase; res = "level wakes " + (k[kFhs + 5] - sFscBase); }
            else if (mode == "push")
            {
                string no = FarSimParkCore.AddWhy(sFscQueued, Fp.Foreign - sFscBase);
                ok = no == null; res = "foreign wakes " + (Fp.Foreign - sFscBase) + ", pushed " + sFscHow + (no != null ? " (" + no + ")" : "");
            }
            else if (mode == "camera" || mode == "follow" || mode == "contact")
            {
                string no = mode == "contact" ? FarSimParkCore.AddWhy(sFscQueued, k[kFsl + 1] - sFscBase) : null;
                ok = no == null && k[kFsl + 1] > sFscBase; res = "observed go-lives " + (k[kFsl + 1] - sFscBase) + (no != null ? " (" + no + ")" : "");
                if (sFscChat != null) { try { Sim.ActiveActor.InteractionQueue.CancelInteraction(sFscChat, false); } catch (Exception) { } sFscChat = null; }
                if (mode == "follow") Camera.UnlockFromSim();
            }
            else if (mode == "story") { ok = k[kFsn + 2] + k[kFsn + 3] > sFscBase && k[kFsn + 8] == 0 && k[kFsn + 9] == 0; res = "story wakes " + (k[kFsn + 2] + k[kFsn + 3] - sFscBase) + ", ownerConflict [4917] " + k[kFsn + 8] + ", errors [4918] " + k[kFsn + 9] + ", household kept " + (t.SimDescription.Household != null); }
            else if (mode == "travel") { ok = k[kFsl + 2] > sFscBase && sFscAfter == 0; res = "travel flushes " + (k[kFsl + 2] - sFscBase) + ", parked after the flush " + sFscAfter + ", parked now " + Fp.Count; }
            else return "WRONG: unknown line " + mode;
            bool whole = FscWhole(out why);
            return (ok && left && whole ? "as expected: " : "WRONG: ") + mode + ": " + t.FullName + " left the park " + left + (left && Fp.Parked(sFscId) ? " (parked again)" : "") + ", " + res + "; " + why;
        }
    }
}
