using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Career sibling fixes of docs/976 (default off; hooks installed only when the package turns the switch on).
    // [verified, decompiled 1.67] EA bug fixes, state only; no Sim is moved, no chance, reward or timing changes.
    //
    // beeperend / beeperendhh (kBeeperEnd, kBeeperEndHousehold; docs/978): Medical and LawEnforcement
    // .EndOfBeeperEventHandler add ExitReason.CanceledByScript to the owner Sim at the end of a pager call-out with no
    // test of the Sim's current interaction, so a Sim that ignored the page, left early or left the job has whatever
    // it is doing cancelled (a player order too). Fix: EA's body runs only when the Sim is in WorkInRabbitHole for
    // this job; otherwise the two call-out flags are cleared (and Medical's next page rolled for a held job) as EA does
    // and no exit reason is added. beeperend covers other Sims, beeperendhh the household.
    // Counters: [7080] exit reasons withheld (other Sims), [7081] withheld (household), [7082] would (switch off),
    // [7083] EA's body run (Sim in the work interaction), [7084] errors, [7085] of the withheld: job no longer held.
    //
    // skipworkstale (kSkipWorkStale; docs/978 section 4): Career.SkippingWorkCallback fires for a school or part-time
    // job the Sim left in the half hour after the shift started and reports the Sim as skipping. Fix: the alarm of a
    // career that is no longer the Sim's occupation or school is dropped (its handle cleared as EA does).
    // Counters: [7090] dropped, [7091] would, [7092] errors.
    //
    // medalarmnull (kMedAlarmNull; docs/979): Medical.RemoveLotAlarm dereferences OwnerDescription.CreatedSim when
    // the emergency alarm handle is set; the handle outlives the alarm and the Sim object. Fix: with no Sim object the
    // handle is cleared and EA's body is skipped. Counters: [7100] cleared, [7101] would, [7102] errors.
    // Checks: BeeperEndCheck, SkipWorkStaleCheck, MedAlarmNullCheck.
    public static partial class Fixes
    {
        const int kBeNpc = 7080, kBeHh = 7081, kBeWould = 7082, kBeEa = 7083, kBeErrors = 7084, kBeLeft = 7085;
        const int kSkwDropped = 7090, kSkwWould = 7091, kSkwErrors = 7092;
        const int kManCleared = 7100, kManWould = 7101, kManErrors = 7102;
        static FieldInfo sBeSpecial, sBePunishMed, sBePunishLaw, sBeChance, sSkwAlarm, sManAlarm;
        static MethodInfo sBeRollMed;

        static string BeMissing()
        {
            sBeSpecial = typeof(Occupation).GetField("mIsSpecialWorkTime", kInstAll);
            sBePunishMed = typeof(Medical).GetField("mPunishForMissingWork", kInstAll);
            sBePunishLaw = typeof(LawEnforcement).GetField("mPunishForMissingWork", kInstAll);
            sBeChance = typeof(Medical).GetField("kChanceOfBeeperGoingOffAgain", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            sBeRollMed = typeof(Medical).GetMethod("PossiblyAddBeeperEvent", kInstAll, null, new Type[] { typeof(float) }, null);
            string m = "";
            if (sBeSpecial == null) m += " Occupation.mIsSpecialWorkTime";
            if (sBePunishMed == null) m += " Medical.mPunishForMissingWork";
            if (sBePunishLaw == null) m += " LawEnforcement.mPunishForMissingWork";
            if (sBeChance == null) m += " Medical.kChanceOfBeeperGoingOffAgain";
            if (sBeRollMed == null) m += " Medical.PossiblyAddBeeperEvent";
            return m.Length == 0 ? "" : m.Substring(1);
        }

        static string SkwMissing()
        {
            sSkwAlarm = typeof(Career).GetField("mCheckForSkippingWorkAlarm", kInstAll);
            return sSkwAlarm == null ? "Career.mCheckForSkippingWorkAlarm" : "";
        }

        static string ManMissing()
        {
            sManAlarm = typeof(Medical).GetField("mMedicalEmergencyAlarm", kInstAll);
            return sManAlarm == null ? "Medical.mMedicalEmergencyAlarm" : "";
        }

        static void ApplyBeeperEnd()
        {
            if (!Instantiator.kBeeperEnd && !Instantiator.kBeeperEndHousehold) return;  // installed only when the package turns one on (called from ApplyTuned)
            string missing = BeMissing();
            if (missing.Length != 0) { AppliedLog().Add("beeperend: " + missing + " not found, not patched"); return; }
            Patch(typeof(Medical), "EndOfBeeperEventHandler", Type.EmptyTypes, typeof(BeMedHook), "Hook", "Orig");
            Patch(typeof(LawEnforcement), "EndOfBeeperEventHandler", Type.EmptyTypes, typeof(BeLawHook), "Hook", "Orig");
            TunedLog("kBeeperEnd", EpSwapCount(typeof(BeMedHook)) > 0 && EpSwapCount(typeof(BeLawHook)) > 0, "beeperend hooks");
        }

        static void ApplySkipWorkStale()
        {
            if (!Instantiator.kSkipWorkStale) return;  // installed only when the package turns it on (called from ApplyTuned)
            string missing = SkwMissing();
            if (missing.Length != 0) { AppliedLog().Add("skipworkstale: " + missing + " not found, not patched"); return; }
            Patch(typeof(Career), "SkippingWorkCallback", Type.EmptyTypes, typeof(SkwHook), "Hook", "Orig");
            TunedLog("kSkipWorkStale", EpSwapCount(typeof(SkwHook)) > 0, "skipworkstale hook");
        }

        static void ApplyMedAlarmNull()
        {
            if (!Instantiator.kMedAlarmNull) return;  // installed only when the package turns it on (called from ApplyTuned)
            string missing = ManMissing();
            if (missing.Length != 0) { AppliedLog().Add("medalarmnull: " + missing + " not found, not patched"); return; }
            Patch(typeof(Medical), "RemoveLotAlarm", Type.EmptyTypes, typeof(ManHook), "Hook", "Orig");
            TunedLog("kMedAlarmNull", EpSwapCount(typeof(ManHook)) > 0, "medalarmnull hook");
        }

        // beeperend: end of a Medical pager call-out
        public class BeMedHook
        {
            public void Hook()
            {
                bool done = false;
                try { done = BeBefore((Career)(object)this, true, ShortcutOn("beeperend"), ShortcutOn("beeperendhh")); } catch (Exception) { PatchCounters()[kBeErrors]++; }
                if (!done) Orig();
            }
            public void Orig() { }  // receives Medical.EndOfBeeperEventHandler's original body
        }

        // beeperend: end of a LawEnforcement pager call-out
        public class BeLawHook
        {
            public void Hook()
            {
                bool done = false;
                try { done = BeBefore((Career)(object)this, false, ShortcutOn("beeperend"), ShortcutOn("beeperendhh")); } catch (Exception) { PatchCounters()[kBeErrors]++; }
                if (!done) Orig();
            }
            public void Orig() { }  // receives LawEnforcement.EndOfBeeperEventHandler's original body
        }

        // skipworkstale: the skipping-work alarm of a career the Sim left
        public class SkwHook
        {
            public void Hook()
            {
                bool drop = false;
                try { drop = SkwBefore((Career)(object)this, ShortcutOn("skipworkstale")); } catch (Exception) { PatchCounters()[kSkwErrors]++; }
                if (!drop) Orig();
            }
            public void Orig() { }  // receives Career.SkippingWorkCallback's original body
        }

        // medalarmnull: Medical.RemoveLotAlarm for a Sim with no Sim object
        public class ManHook
        {
            public void Hook()
            {
                bool done = false;
                try { done = ManBefore((Medical)(object)this, ShortcutOn("medalarmnull")); } catch (Exception) { PatchCounters()[kManErrors]++; }
                if (!done) Orig();
            }
            public void Orig() { }  // receives Medical.RemoveLotAlarm's original body
        }

        static bool C2Held(Career c, bool schoolToo)
        {
            SimDescription d = c == null ? null : c.OwnerDescription;
            CareerManager cm = d == null ? null : d.CareerManager;
            if (cm == null) return false;
            return object.ReferenceEquals(cm.Occupation, c) || (schoolToo && object.ReferenceEquals(cm.School, c));
        }

        // True when the end of the call-out was handled here (EA's body must not run).
        static bool BeBefore(Career c, bool medical, bool on, bool onHh)
        {
            FieldInfo punish = medical ? sBePunishMed : sBePunishLaw;
            if (sBeSpecial == null || punish == null || (medical && (sBeRollMed == null || sBeChance == null))) return false;
            SimDescription d = c.OwnerDescription;
            Sim sim = d == null ? null : d.CreatedSim;
            if (sim != null && sim.HasBeenDestroyed) sim = null;
            bool held = C2Held(c, false);
            bool inWork = sim != null && sim.InteractionQueue != null && sim.CurrentInteraction is WorkInRabbitHole;
            bool household = BeeperEndCore.HouseholdScope(sim != null, sim != null && IsPlayerSim(sim));
            bool scope = household ? onHh : on;
            int what = BeeperEndCore.End(scope, sim != null, held, inWork);
            int[] n = PatchCounters();
            if (what == BeeperEndCore.kEa) { n[kBeEa]++; return false; }
            if (what == BeeperEndCore.kWould) { n[kBeWould]++; return false; }
            // EA's body without the exit reason. Medical rolls the next page first; only a job still held with its Sim
            // in the world can use one (BeeperEventHandler tests both again when it fires).
            if (medical && held && sim != null)
            {
                Sm7BeepClear(c);  // beeperagain
                sBeRollMed.Invoke(c, new object[] { (float)sBeChance.GetValue(null) });
            }
            sBeSpecial.SetValue(c, false);
            punish.SetValue(c, false);
            n[household ? kBeHh : kBeNpc]++;
            if (!held) n[kBeLeft]++;
            return true;
        }

        // True when the alarm is stale and was dropped (EA's body must not run).
        static bool SkwBefore(Career c, bool on)
        {
            if (sSkwAlarm == null) return false;
            int what = SkipWorkStaleCore.Fire(on, c.OwnerDescription != null, C2Held(c, true));
            if (what == SkipWorkStaleCore.kEa) return false;
            if (what == SkipWorkStaleCore.kWould) { PatchCounters()[kSkwWould]++; return false; }
            sSkwAlarm.SetValue(c, AlarmHandle.kInvalidHandle);  // EA's last line; the firing alarm is already off the queue
            PatchCounters()[kSkwDropped]++;
            return true;
        }

        // True when the handle was cleared here (EA's body, which needs the Sim object, must not run).
        static bool ManBefore(Medical m, bool on)
        {
            if (sManAlarm == null) return false;
            bool set = (AlarmHandle)sManAlarm.GetValue(m) != AlarmHandle.kInvalidHandle;
            SimDescription d = m.OwnerDescription;
            int what = MedAlarmNullCore.Remove(on, set, d != null && d.CreatedSim != null);
            if (what == MedAlarmNullCore.kEa) return false;
            if (what == MedAlarmNullCore.kWould) { PatchCounters()[kManWould]++; return false; }
            sManAlarm.SetValue(m, AlarmHandle.kInvalidHandle);
            PatchCounters()[kManCleared]++;
            return true;
        }

        // BeeperEndCheck run: the rule on stand-in values. census: read-only count of pager careers in the loaded world
        // and of those in a call-out right now (the Sims the end-of-call-out alarm will reach).
        public static object BeeperEndCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = BeMissing();
            bool installed = Instantiator.kBeeperEnd || Instantiator.kBeeperEndHousehold;
            string live = installed ? EpJoin(EpLive(typeof(BeMedHook), 1), EpLive(typeof(BeLawHook), 1)) : "hooks not installed (package has kBeeperEnd and kBeeperEndHousehold False)";
            string counters = "beeperend: withheld 7080=" + c[kBeNpc] + ", household withheld 7081=" + c[kBeHh] + ", would 7082=" + c[kBeWould] + ", EA's body 7083=" + c[kBeEa]
                + ", errors 7084=" + c[kBeErrors] + ", job no longer held 7085=" + c[kBeLeft] + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result") return counters;
            if (what == "census")
            {
                if (missing.Length != 0) return counters;
                int pagers = 0, calledOut = 0, notInWork = 0;
                string first = "";
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        Career job = d == null || d.CareerManager == null ? null : d.CareerManager.Occupation as Career;
                        if (!(job is Medical) && !(job is LawEnforcement)) continue;
                        pagers++;
                        if (!(bool)sBeSpecial.GetValue(job)) continue;
                        calledOut++;
                        Sim s = d.CreatedSim;
                        if (s != null && s.InteractionQueue != null && s.CurrentInteraction is WorkInRabbitHole) continue;
                        notInWork++;
                        if (first.Length == 0) first = d.FullName;
                    }
                }
                return "beeperend census: Medical / LawEnforcement careers " + pagers + ", in a call-out now " + calledOut + ", of them not in the work interaction " + notInWork
                    + (first.Length != 0 ? " (first: " + first + ")" : "") + "; " + counters;
            }
            if (what != "run") return "beeperend <run|census|result>";
            bool on = ShortcutOn("beeperend"), onHh = ShortcutOn("beeperendhh");
            // the bug: the Sim is not in the work interaction (ignored page), or has left the job
            bool ok = BeeperEndCore.End(on, true, true, false) == BeeperEndCore.kWithhold && BeeperEndCore.End(on, true, false, true) == BeeperEndCore.kWithhold;
            bool okHh = BeeperEndCore.End(onHh, true, true, false) == BeeperEndCore.kWithhold;
            bool ctl = BeeperEndCore.End(on, true, true, true) == BeeperEndCore.kEa && BeeperEndCore.End(onHh, true, true, true) == BeeperEndCore.kEa;
            return "beeperend check (beeperend " + (on ? "on" : "off") + ", beeperendhh " + (onHh ? "on" : "off") + "): exit reason withheld outside the work interaction=" + ok + ", household=" + okHh
                + "; Sim in the work interaction runs EA's body=" + ctl + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + ", household: " + GlVerdict(onHh, okHh, ctl, missing.Length == 0) + "; " + counters;
        }

        public static object SkipWorkStaleCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = SkwMissing();
            string live = Instantiator.kSkipWorkStale ? EpLive(typeof(SkwHook), 1) : "hook not installed (package has kSkipWorkStale False)";
            string counters = "skipworkstale: dropped 7090=" + c[kSkwDropped] + ", would 7091=" + c[kSkwWould] + ", errors 7092=" + c[kSkwErrors]
                + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result") return counters;
            if (what != "run") return "skipworkstale <run|result>";
            bool on = ShortcutOn("skipworkstale");
            bool ok = SkipWorkStaleCore.Fire(on, true, false) == SkipWorkStaleCore.kDrop;
            bool ctl = SkipWorkStaleCore.Fire(on, true, true) == SkipWorkStaleCore.kEa;
            return "skipworkstale check (switch " + (on ? "on" : "off") + "): alarm of a left job dropped=" + ok + "; held job runs EA's body=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + "; " + counters;
        }

        // census: read-only count of Medical careers (held or left) whose emergency alarm handle is set, and of those with
        // no Sim object (the ones EA's RemoveLotAlarm throws for).
        public static object MedAlarmNullCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = ManMissing();
            string live = Instantiator.kMedAlarmNull ? EpLive(typeof(ManHook), 1) : "hook not installed (package has kMedAlarmNull False)";
            string counters = "medalarmnull: cleared 7100=" + c[kManCleared] + ", would 7101=" + c[kManWould] + ", errors 7102=" + c[kManErrors]
                + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result") return counters;
            if (what == "census")
            {
                if (missing.Length != 0) return counters;
                int medical = 0, set = 0, noSim = 0;
                string first = "";
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        Medical m = d == null || d.CareerManager == null ? null : d.CareerManager.Occupation as Medical;
                        if (m == null) continue;
                        medical++;
                        if ((AlarmHandle)sManAlarm.GetValue(m) == AlarmHandle.kInvalidHandle) continue;
                        set++;
                        if (d.CreatedSim != null) continue;
                        noSim++;
                        if (first.Length == 0) first = d.FullName;
                    }
                }
                return "medalarmnull census: Medical careers " + medical + ", emergency alarm handle set " + set + ", of them with no Sim object " + noSim
                    + (first.Length != 0 ? " (first: " + first + ")" : "") + "; " + counters;
            }
            if (what != "run") return "medalarmnull <run|census|result>";
            bool on = ShortcutOn("medalarmnull");
            bool ok = MedAlarmNullCore.Remove(on, true, false) == MedAlarmNullCore.kClear;
            bool ctl = MedAlarmNullCore.Remove(on, true, true) == MedAlarmNullCore.kEa && MedAlarmNullCore.Remove(on, false, false) == MedAlarmNullCore.kEa;
            return "medalarmnull check (switch " + (on ? "on" : "off") + "): handle cleared with no Sim object=" + ok + "; Sim object present or no handle runs EA's body=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + "; " + counters;
        }
    }
}
