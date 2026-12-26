using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of ts3fixes fire2 (docs/985, PR #937). Test set-up only; every step builds the bug state with EA's own
    // objects and methods, then reads what EA did. Each step: {op: "setup", who: "npc"|"hh"} picks the Sims and snapshots the
    // counters; {op: "trigger"} makes the case; {op: "poll"} -> {done} for an `until`; {op: "read"} -> "line" =
    // "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup (and undoes the set-up).
    //
    // fireputout_force: an NPC (who npc) or household (who hh) helper that is not Brave puts out an NPC set on fire with EA's
    //   OnFire buff (Origin.FromSpell: EA's OnTimeout kills only for other origins, so the test Sim cannot die). The helper
    //   runs EA's Sim.ExtinguishSim; once EA paused the buff and set BeingPutOut, the helper gets ExitReason.CanceledByScript
    //   (what a push or reset does): EA's DoTimedLoop returns false and nothing unpauses the buff. read: OnFire still
    //   paused = BROKEN, running again = FIXED.
    // firebrave_force: the same pair, the helper with EA's OddlyPowerful buff (EA's Brave test), not interrupted. read: sim-
    //   minutes from BeingPutOut to the helper's Finished exit reason on the burning Sim; at or over the midpoint of EA's time
    //   and its Brave time = BROKEN (EA's unscaled loop), under it = FIXED.
    // firefalsefail_force: a FirefighterSituation built with EA's persistence constructor for an idle NPC worker on a lot with
    //   no fire department visit, in EA's ExtinguishSim state for a Sim who is not on fire; EA's private FailedToExtinguish
    //   callback is run in a simulator task (EA's yielding test). read: a fail walk counted (mFailedAttemptsToReachBurningObject
    //   1, state HangAroundThenExtinguish) = BROKEN, not counted = FIXED.
    // firegonetile_force: one of EA's fire tiles (FireTile) made out of world and destroyed, then EA's Fire.TimeToExtinguish
    //   for an NPC / household Sim (what ExtinguishBase.RemoveFire asks after the walk). read: EA's spray time = BROKEN, 0 = FIXED.
    // firewatchlist_force: EA's FireSource (no emergency type: only that branch of WatchFire.Run ends on a failed walk) on a
    //   lot that is not the watcher's home (WatchFire's test refuses home Sims there), WatchFire pushed on an idle NPC /
    //   household Sim; from the tick EA listed the Sim the watch gets ExitReason.CanceledByScript, so its route fails and Run
    //   returns false. read: the Sim still in mSimsWatchingFire and counted as would = BROKEN, removed by the fix = FIXED.
    public static partial class Handlers
    {
        delegate void FfsFailFn(Sim actor, float x);

        static void RegisterForceFire()
        {
            Dispatcher.Register("fireputout_force", ForceFirePutOut);
            Dispatcher.Register("firebrave_force", ForceFireBrave);
            Dispatcher.Register("firefalsefail_force", ForceFireFalseFail);
            Dispatcher.Register("firegonetile_force", ForceFireGoneTile);
            Dispatcher.Register("firewatchlist_force", ForceFireWatchList);
        }

        const BindingFlags kFfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FfCounters(string step)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7186) throw new McpException(step + ": ts3fixes counters 7160-7186 missing (ts3fixes without fire2 loaded?)");
            return c;
        }

        static bool FfIdle(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimDescription.TeenOrAbove && x.Household != null && x.LotCurrent != null && x.BuffManager != null
                && !x.BuffManager.HasAnyElement(BuffNames.OnFire, BuffNames.Torched) && x.InteractionQueue != null;
        }

        // hh: a member of the active household; npc: a Sim of another household, not selectable (ts3fixes' NPC scope).
        static Sim FfPick(bool hh, Sim not1, Sim not2, Predicate<Sim> more, string step)
        {
            foreach (Sim x in new List<Sim>(LotManager.Actors))
            {
                if (x == not1 || x == not2 || !FfIdle(x)) continue;
                if (hh ? x.Household != Household.ActiveHousehold : !BoatGoneNpc(x)) continue;
                if (more != null && !more(x)) continue;
                return x;
            }
            throw new McpException(step + " setup: no idle teen+ human " + (hh ? "household" : "NPC") + " Sim that fits in the world");
        }

        // A Sim EA lets burn its full time: no Brave / Daredevil / fire-immune self-extinguish alarm, not a mummy.
        static bool FfBurnable(Sim x)
        {
            return !x.IsBrave && !x.SimDescription.IsMummy && !x.BuffManager.HasElement(BuffNames.OddlyPowerful)
                && !x.BuffManager.HasElement(BuffNames.Blizzard) && !x.TraitManager.HasElement(TraitNames.Daredevil)
                && !x.TraitManager.HasElement(TraitNames.ImmuneToFire);
        }

        static string FfVerdict(string seen, string facts) { return seen.Length == 0 ? "NOBUG" : facts; }

        static Dictionary<string, object> FfLine(string sw, string hhSw, string facts, string verdict, string deltas)
        {
            bool on = ModOn(sw) == true;
            string line = sw + " force (switch " + (on ? "on" : "off") + "): " + (hhSw != null ? "hh " + (ModOn(hhSw) == true ? "on" : "off") + ", " : "")
                + facts + ", counters " + deltas + "; verdict: " + verdict;
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            return r;
        }

        // ---------------- fireputout_force / firebrave_force: one Sim putting out another ----------------
        static Sim sFpqHelper, sFpqBurning;
        static Sim.ExtinguishSim sFpqInst;
        static Sim.BeExtinguished sFpqBe;
        static int[] sFpqC0;
        static string sFpqWho = "", sFpqNote = "";
        static bool sFpqBrave, sFpqInterrupted, sFpqEnded, sFpqDone, sFpqAddedBuff;
        static long sFpqStart = -1, sFpqPutOutAt = -1, sFpqFinishedAt = -1, sFpqEndAt = -1;
        static int sFpqGen, sFpqTries;

        static object ForceFirePutOut(Args a) { return FfPair(a, false); }
        static object ForceFireBrave(Args a) { return FfPair(a, true); }

        static float FfStaticFloat(string name)
        {
            FieldInfo f = typeof(Sim.ExtinguishSim).GetField(name, kFfAll);
            return f != null ? (float)f.GetValue(null) : 0f;
        }

        static bool FfInQueue(Sim s, InteractionInstance ii)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == ii) return true;
            return false;
        }

        static Sim.BeExtinguished FfPartner()
        {
            if (sFpqBurning == null || sFpqBurning.HasBeenDestroyed) return null;
            foreach (InteractionInstance q in sFpqBurning.InteractionQueue.InteractionList)
            {
                Sim.BeExtinguished be = q as Sim.BeExtinguished;
                if (be != null && be.ExtinguishInst == sFpqInst) return be;
            }
            return null;
        }

        static float FfMin(long from, long to) { return SimClock.ConvertFromTicks(to - from, TimeUnit.Minutes); }

        // the burning Sim (again) on fire and EA's put-out queued next for the helper; null = queued, else what the game refused
        static string FfStartPutOut()
        {
            if (!FirefighterSituation.IsSimOnFire(sFpqBurning))
                sFpqBurning.BuffManager.AddElement(BuffNames.OnFire, Origin.FromSpell);  // FromSpell: EA's OnTimeout does not kill (test Sim)
            if (!FirefighterSituation.IsSimOnFire(sFpqBurning)) return "the OnFire buff";
            sFpqTries++;
            sFpqBe = null;
            sFpqInst = Sim.ExtinguishSim.Singleton.CreateInstance(sFpqBurning, sFpqHelper, new InteractionPriority(InteractionPriorityLevel.Fire, 10f), false, true) as Sim.ExtinguishSim;
            return sFpqInst != null && sFpqHelper.InteractionQueue.AddNext(sFpqInst) ? null : "Sim.ExtinguishSim";
        }

        // Runs once a simulator tick while a pair is under test (a OneShotFunctionTask: Sleep is allowed there).
        static void FfPairWatch(int gen)
        {
            try
            {
                while (gen == sFpqGen && !sFpqDone)
                {
                    long now = SimClock.CurrentTicks;
                    Sim.BeExtinguished live = FfPartner();
                    if (sFpqBe == null) sFpqBe = live;
                    if (sFpqBe != null && sFpqBe.BeingPutOut && sFpqPutOutAt < 0)
                    {
                        sFpqPutOutAt = now;
                        if (!sFpqBrave && sFpqHelper.CurrentInteraction == sFpqInst)
                        {
                            sFpqHelper.AddExitReason(ExitReason.CanceledByScript);  // what a push, a reset or a higher order does inside EA's loop
                            sFpqInterrupted = true;
                        }
                    }
                    if (sFpqPutOutAt >= 0 && sFpqFinishedAt < 0 && !sFpqBurning.HasBeenDestroyed && sFpqBurning.HasExitReason(ExitReason.Finished))
                        sFpqFinishedAt = now;  // EA's helper ended its timed loop and told the burning Sim it is done
                    if (!sFpqEnded && sFpqStart >= 0 && !FfInQueue(sFpqHelper, sFpqInst) && sFpqHelper.CurrentInteraction != sFpqInst)
                    {
                        if (sFpqPutOutAt < 0 && sFpqTries < 4 && !sFpqHelper.HasBeenDestroyed && !sFpqBurning.HasBeenDestroyed)
                        {
                            // the put-out stopped before EA's loop (route, a push on either Sim, fire out by itself): not the case under test, once more
                            sFpqNote = "put-out " + sFpqTries + " stopped before the loop (partner " + (sFpqBe == null ? "never queued" : "queued") + ", "
                                + (FirefighterSituation.IsSimOnFire(sFpqBurning) ? "still burning" : "fire out") + ", " + (sFpqHelper.Position - sFpqBurning.Position).Length().ToString("0.0") + " m)";
                            sFpqHelper.InteractionQueue.CancelAllInteractions();
                            sFpqBurning.InteractionQueue.CancelAllInteractions();
                            Simulator.Sleep(60);
                            if (gen != sFpqGen) return;
                            sFpqHelper.ClearExitReasons();
                            sFpqBurning.ClearExitReasons();
                            string refused = FfStartPutOut();
                            if (refused == null) { Simulator.Sleep(1); continue; }
                            sFpqNote += ", then the game refused " + refused;
                        }
                        sFpqEnded = true;
                        sFpqEndAt = SimClock.CurrentTicks;
                    }
                    if (sFpqEnded)
                    {
                        // fireputout's alarm ticks once a sim-minute and waits for the burning Sim's side to end
                        if (sFpqBrave || (live == null && FfMin(sFpqEndAt, now) >= 4f)) sFpqDone = true;
                    }
                    if (FfMin(sFpqStart, now) > 90f) { sFpqNote = "timed out after 90 sim-minutes"; sFpqDone = true; }
                    if (!sFpqDone) Simulator.Sleep(1);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sFpqNote = "watch error " + e.GetType().Name; sFpqDone = true; }
        }

        static object FfPair(Args a, bool brave)
        {
            RequireLive();
            string step = brave ? "firebrave_force" : "fireputout_force";
            string op = a.Str("op", "read");
            int[] c = FfCounters(step);
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                // the helper: fireputout wants EA's own body (not Brave: firebrave would run its copy), firebrave a helper that is
                // made Brave below; the burning Sim is always an NPC (fireputouthh is chosen by the helper's household)
                Sim helper = FfPick(hh, null, null, delegate(Sim x) { return !x.IsBrave && !x.BuffManager.HasElement(BuffNames.OddlyPowerful); }, step);
                Sim burning = FfPick(false, helper, null, FfBurnable, step);
                sFpqGen++;
                sFpqHelper = helper; sFpqBurning = burning; sFpqBrave = brave; sFpqWho = hh ? "household" : "npc";
                sFpqInst = null; sFpqBe = null; sFpqInterrupted = false; sFpqEnded = false; sFpqDone = false; sFpqAddedBuff = false; sFpqNote = "";
                sFpqStart = -1; sFpqPutOutAt = -1; sFpqFinishedAt = -1; sFpqEndAt = -1;
                r["sims"] = SetupSimsAt(new List<Sim> { helper, burning }, null, helper.Position, true, true, true, false);
                sFpqC0 = (int[])c.Clone();
                r["helper"] = helper.FullName; r["burning"] = burning.FullName; r["who"] = sFpqWho;
                return r;
            }
            if (op == "trigger")
            {
                Sim h = sFpqHelper, b = sFpqBurning;
                if (sFpqC0 == null || !FfIdle(h) || !FfIdle(b)) throw new McpException(step + " trigger: run setup first (a picked Sim is gone, busy or already burning)");
                if ((h.Position - b.Position).Length() > 6f) throw new McpException(step + " trigger: the two Sims are " + (h.Position - b.Position).Length().ToString("0.0") + " m apart (teleport not done)");
                if (brave && !h.BuffManager.HasElement(BuffNames.OddlyPowerful))
                {
                    h.BuffManager.AddElement(BuffNames.OddlyPowerful, Origin.None);
                    sFpqAddedBuff = true;
                    if (!h.BuffManager.HasElement(BuffNames.OddlyPowerful)) throw new McpException(step + " trigger: the game refused EA's OddlyPowerful buff on " + h.FullName);
                }
                sFpqTries = 0;
                string no = FfStartPutOut();
                if (no != null) throw new McpException(step + " trigger: the game refused " + no);
                sFpqStart = SimClock.CurrentTicks;
                int gen = sFpqGen;
                Simulator.AddObject(new OneShotFunctionTask(delegate { FfPairWatch(gen); }));
                r["helper"] = h.FullName; r["burning"] = b.FullName;
                return r;
            }
            if (op == "poll") { r["done"] = sFpqDone; r["note"] = sFpqNote; return r; }
            if (sFpqC0 == null || sFpqStart < 0) throw new McpException(step + " read: run setup and trigger first");
            string who = sFpqWho + " helper (" + sFpqWho + ") putting out a burning npc, try " + sFpqTries;
            string facts, verdict, deltas;
            if (!brave)
            {
                int dWould = c[7164] - sFpqC0[7164], dFixed = c[7161] - sFpqC0[7161], dErr = c[7166] - sFpqC0[7166], dWait = c[7165] - sFpqC0[7165], dSeen = c[7160] - sFpqC0[7160];
                BuffInstance bi = sFpqBurning.HasBeenDestroyed ? null : sFpqBurning.BuffManager.GetElement(BuffNames.OnFire);
                string buff = bi == null ? "OnFire gone" : bi.mTimeoutPaused ? "OnFire timer still paused" : "OnFire timer running";
                facts = who + ": " + (sFpqInterrupted ? "helper interrupted inside EA's loop" : "helper not interrupted (" + (sFpqPutOutAt < 0 ? "never reached BeingPutOut" : "not current") + ")")
                    + (sFpqEnded ? ", put-out ended" : ", put-out still running") + ", " + buff + (sFpqNote.Length > 0 ? ", " + sFpqNote : "");
                verdict = !sFpqInterrupted || !sFpqEnded || bi == null || dSeen == 0 ? "NOBUG" : bi.mTimeoutPaused ? "BROKEN" : "FIXED";
                deltas = "would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + " would-wait +" + dWait + " seen +" + dSeen;
                r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            }
            else
            {
                int dWould = c[7177] - sFpqC0[7177], dFixed = c[7176] - sFpqC0[7176], dErr = c[7178] - sFpqC0[7178];
                float ea = FfStaticFloat("kTimeToExtinguishSim"), mult = FfStaticFloat("kBraveSimExtinguishMultiplier");
                float mid = ea > 0f && mult > 0f && mult < 1f ? ea * (1f + mult) / 2f : -1f;
                float took = sFpqPutOutAt >= 0 && sFpqFinishedAt >= 0 ? FfMin(sFpqPutOutAt, sFpqFinishedAt) : -1f;
                facts = who + " (OddlyPowerful): EA time " + ea + " x " + mult + ", " + (took < 0f ? "loop not finished" : "loop took " + took.ToString("0.0") + " sim-minutes")
                    + (sFpqNote.Length > 0 ? ", " + sFpqNote : "");
                verdict = took < 0f || mid < 0f ? "NOBUG" : took >= mid ? "BROKEN" : "FIXED";
                deltas = "would +" + dWould + " fixed +" + dFixed + " errors +" + dErr;
                r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr; r["minutes"] = took;
            }
            r = FfLineMerge(r, FfLine(brave ? "firebrave" : "fireputout", brave ? "firebravehh" : "fireputouthh", facts, verdict, deltas));
            // undo: the burning Sim stops burning, the helper loses the test buff; both drop what is left of the put-out
            sFpqGen++;
            try { if (!sFpqBurning.HasBeenDestroyed) { sFpqBurning.BuffManager.RemoveElement(BuffNames.OnFire); sFpqBurning.BuffManager.RemoveElement(BuffNames.Torched); sFpqBurning.InteractionQueue.CancelAllInteractions(); } } catch (Exception) { }
            try { if (sFpqAddedBuff && !sFpqHelper.HasBeenDestroyed) sFpqHelper.BuffManager.RemoveElement(BuffNames.OddlyPowerful); sFpqHelper.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            sFpqC0 = null;
            return r;
        }

        static Dictionary<string, object> FfLineMerge(Dictionary<string, object> r, Dictionary<string, object> line)
        {
            foreach (KeyValuePair<string, object> kv in line) r[kv.Key] = kv.Value;
            return r;
        }

        // ---------------- firefalsefail_force: a failure callback for a Sim who no longer burns ----------------
        static FirefighterSituation sFfsSit;
        static FirefighterSituation.ExtinguishSim sFfsState;
        static Sim sFfsWorker, sFfsTarget;
        static int[] sFfsC0;
        static string sFfsOutcome = "";
        static bool sFfsRan;

        static FieldInfo FfField(Type t, string name, string step)
        {
            FieldInfo f = t.GetField(name, kFfAll);
            if (f == null) throw new McpException(step + ": " + t.Name + "." + name + " not found");
            return f;
        }

        static object ForceFireFalseFail(Args a)
        {
            RequireLive();
            const string step = "firefalsefail_force";
            string op = a.Str("op", "read");
            int[] c = FfCounters(step);
            Dictionary<string, object> r = Util.Obj();
            FieldInfo failed = FfField(typeof(FirefighterSituation), "mFailedAttemptsToReachBurningObject", step);
            if (op == "setup")
            {
                Sim worker = FfPick(false, null, null, delegate(Sim x) { return x.SimDescription.YoungAdultOrAbove; }, step);
                Sim target = FfPick(false, worker, null, null, step);
                Lot lot = worker.LotCurrent;
                if (lot == null || lot.IsWorldLot) throw new McpException(step + " setup: " + worker.FullName + " is on no lot");
                if (Firefighter.sFirefighterDictionary != null && Firefighter.sFirefighterDictionary.ContainsKey(lot.LotId))
                    throw new McpException(step + " setup: the fire department already works on " + lot.Name);
                if (sFfsSit != null) { try { sFfsSit.Exit(); } catch (Exception) { } }
                // EA's persistence constructor: no role, no route to the lot, no fee; lot and worker as EA's own constructor sets them
                FirefighterSituation fs = new FirefighterSituation();
                FfField(typeof(RootSituation), "mLot", step).SetValue(fs, lot);
                FfField(typeof(RootSituation), "mLotId", step).SetValue(fs, lot.LotId);
                FfField(typeof(ServiceSituation), "Worker", step).SetValue(fs, worker);
                FirefighterSituation.ExtinguishSim st = new FirefighterSituation.ExtinguishSim(fs, target);
                fs.SetState(st);  // EA's Init returns at once: no fire department entry for this lot
                if (fs.Child != st || fs.Worker != worker) { try { fs.Exit(); } catch (Exception) { } throw new McpException(step + " setup: the situation state could not be made"); }
                sFfsSit = fs; sFfsState = st; sFfsWorker = worker; sFfsTarget = target; sFfsRan = false; sFfsOutcome = "";
                sFfsC0 = (int[])c.Clone();
                r["worker"] = worker.FullName; r["target"] = target.FullName; r["lot"] = lot.Name;
                return r;
            }
            if (op == "trigger")
            {
                if (sFfsState == null || sFfsC0 == null) throw new McpException(step + " trigger: run setup first");
                if (FirefighterSituation.IsSimOnFire(sFfsTarget)) throw new McpException(step + " trigger: " + sFfsTarget.FullName + " is on fire (the case needs a Sim who no longer burns)");
                MethodInfo m = typeof(FirefighterSituation.ExtinguishSim).GetMethod("FailedToExtinguish", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Sim), typeof(float) }, null);
                if (m == null) throw new McpException(step + " trigger: FirefighterSituation.ExtinguishSim.FailedToExtinguish not found");
                FirefighterSituation.ExtinguishSim st = sFfsState;
                Sim w = sFfsWorker;
                // EA's callback runs on a Sim's thread; a simulator task is a yielding context as well (EA's first test)
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { ((FfsFailFn)Delegate.CreateDelegate(typeof(FfsFailFn), st, m))(w, 0f); sFfsOutcome = "callback returned"; }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    catch (Exception e) { sFfsOutcome = "EA threw " + e.GetType().Name; }
                    sFfsRan = true;
                }));
                r["worker"] = w.FullName;
                return r;
            }
            if (op == "poll") { r["done"] = sFfsRan; return r; }
            if (sFfsC0 == null || sFfsSit == null) throw new McpException(step + " read: run setup and trigger first");
            int n = (int)failed.GetValue(sFfsSit);
            Situation child = sFfsSit.Child;
            string state = child != null ? child.GetType().Name : "none";
            int dWould = c[7174] - sFfsC0[7174], dFixed = c[7172] - sFfsC0[7172], dErr = c[7175] - sFfsC0[7175], dEa = c[7173] - sFfsC0[7173];
            string facts = sFfsWorker.FullName + " (npc firefighter) failure callback for " + sFfsTarget.FullName + " (not on fire): "
                + (sFfsRan ? sFfsOutcome : "callback not run yet") + ", failed attempts " + n + ", state " + state;
            string verdict = !sFfsRan || dEa > 0 ? "NOBUG" : n > 0 ? "BROKEN" : "FIXED";
            r = FfLineMerge(r, FfLine("firefalsefail", null, facts, verdict, "would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + " ea-body +" + dEa));
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr; r["failed_attempts"] = n;
            // undo: the test situation ends (its forced fail walk goes with it)
            try { sFfsSit.Exit(); } catch (Exception) { }
            try { sFfsWorker.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            sFfsSit = null; sFfsState = null; sFfsC0 = null;
            return r;
        }

        // ---------------- firegonetile_force: EA's spray time for a destroyed fire tile ----------------
        static Sim sFgtSim;
        static int[] sFgtC0;
        static string sFgtWho = "", sFgtFacts = "", sFgtVerdict = "";

        static object ForceFireGoneTile(Args a)
        {
            RequireLive();
            const string step = "firegonetile_force";
            string op = a.Str("op", "read");
            int[] c = FfCounters(step);
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                sFgtSim = FfPick(hh, null, null, null, step);
                sFgtWho = hh ? "household" : "npc"; sFgtFacts = ""; sFgtVerdict = "";
                sFgtC0 = (int[])c.Clone();
                r["sim"] = sFgtSim.FullName; r["who"] = sFgtWho;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFgtSim;
                if (sFgtC0 == null || s == null || s.HasBeenDestroyed) throw new McpException(step + " trigger: run setup first");
                Fire f = GlobalFunctions.CreateObjectOutOfWorld("FireTile") as Fire;
                if (f == null) throw new McpException(step + " trigger: EA's FireTile could not be made");
                f.Destroy();  // as a tile put out by someone else while this Sim walked to it
                if (!f.HasBeenDestroyed) throw new McpException(step + " trigger: the fire tile was not destroyed");
                float t = f.TimeToExtinguish(s);  // ExtinguishBase.RemoveFire's question after the walk
                sFgtFacts = s.FullName + " (" + sFgtWho + ") at a destroyed fire tile: spray time " + t.ToString("0.##") + " sim-minutes";
                sFgtVerdict = t > 0f ? "BROKEN" : "FIXED";
                r["facts"] = sFgtFacts;
                return r;
            }
            if (op == "poll") { r["done"] = sFgtFacts.Length > 0; return r; }
            if (sFgtC0 == null) throw new McpException(step + " read: run setup and trigger first");
            int dWould = c[7181] - sFgtC0[7181], dFixed = c[7180] - sFgtC0[7180], dErr = c[7182] - sFgtC0[7182];
            r = FfLineMerge(r, FfLine("firegonetile", "firegonetilehh", sFgtFacts.Length > 0 ? sFgtFacts : "not triggered",
                FfVerdict(sFgtFacts, sFgtVerdict), "would +" + dWould + " fixed +" + dFixed + " errors +" + dErr));
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            sFgtC0 = null;
            return r;
        }

        // ---------------- firewatchlist_force: a watch whose route fails ----------------
        static Sim sFwlSim;
        static FireSource sFwlSrc;
        static InteractionInstance sFwlInst;
        static int[] sFwlC0;
        static string sFwlWho = "", sFwlNote = "";
        static bool sFwlListed, sFwlCanceled, sFwlDone;
        static long sFwlStart = -1;
        static int sFwlGen;

        static List<Sim> FwlList()
        {
            FieldInfo f = typeof(FireSource).GetField("mSimsWatchingFire", kFfAll);
            return f != null && sFwlSrc != null ? f.GetValue(sFwlSrc) as List<Sim> : null;
        }

        static void FwlWatch(int gen)
        {
            try
            {
                while (gen == sFwlGen && !sFwlDone)
                {
                    List<Sim> list = FwlList();
                    if (list != null && list.Contains(sFwlSim) && sFwlSim.CurrentInteraction == sFwlInst)  // every tick: planning may clear it
                    {
                        sFwlListed = true;
                        sFwlSim.AddExitReason(ExitReason.CanceledByScript);  // the walk to the watching spot fails (as a blocked route does)
                        sFwlCanceled = true;
                    }
                    if (!FfInQueue(sFwlSim, sFwlInst) && sFwlSim.CurrentInteraction != sFwlInst) sFwlDone = true;
                    if (FfMin(sFwlStart, SimClock.CurrentTicks) > 30f) { sFwlNote = "timed out after 30 sim-minutes"; sFwlDone = true; }
                    if (!sFwlDone) Simulator.Sleep(1);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { sFwlNote = "watch error " + e.GetType().Name; sFwlDone = true; }
        }

        // the lot nearest to the household's home that is neither the world lot nor a boat, dive or apartment lot
        static Lot FwlOtherLot(Lot home)
        {
            Lot best = null;
            float bestD = float.MaxValue;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
            {
                if (l == null || l == home || l.IsWorldLot || l.IsHouseboatLot() || l.IsDivingLot || l.HasVirtualResidentialSlots) continue;
                float d = (l.Position - home.Position).Length();
                if (d < bestD) { bestD = d; best = l; }
            }
            return best;
        }

        static void FwlDropSource()
        {
            try { if (sFwlSrc != null && !sFwlSrc.HasBeenDestroyed) sFwlSrc.Destroy(); } catch (Exception) { }
            sFwlSrc = null;
        }

        static object ForceFireWatchList(Args a)
        {
            RequireLive();
            const string step = "firewatchlist_force";
            string op = a.Str("op", "read");
            int[] c = FfCounters(step);
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                if (home == null) throw new McpException(step + " setup: the active household has no home lot");
                // the household watches a fire on the nearest other lot, an NPC one on the household's lot: nobody at home
                Lot lot = hh ? FwlOtherLot(home) : home;
                if (lot == null) throw new McpException(step + " setup: no other lot in this world");
                // FfBurnable: a Brave / Daredevil / Blizzard Sim leaves the watch by EA's own exit, which does remove it
                Sim s = FfPick(hh, null, null, delegate(Sim x) { return x.LotHome != lot && FfBurnable(x); }, step);
                sFwlGen++;
                FwlDropSource();
                sFwlSim = s; sFwlWho = hh ? "household" : "npc"; sFwlInst = null; sFwlListed = false; sFwlCanceled = false; sFwlDone = false; sFwlNote = ""; sFwlStart = -1;
                // the watcher stands at the lot's centre, where trigger puts the fire: EA's watching spot is a walk away from it
                SetupSimsAt(new List<Sim> { s }, lot, lot.GetCenterPosition(), true, true, true, false);
                sFwlC0 = (int[])c.Clone();
                r["who"] = sFwlWho; r["other_lot"] = hh;  // no Sim names in test output
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sFwlSim;
                if (sFwlC0 == null || !FfIdle(s)) throw new McpException(step + " trigger: run setup first (the picked Sim is gone or busy)");
                Lot lot = s.LotCurrent;
                if (lot == null || lot.IsWorldLot) throw new McpException(step + " trigger: the watcher is on no lot (teleport not done)");
                Vector3 p = s.Position;
                sFwlSrc = GlobalFunctions.CreateObject("FireSource", p, s.Level, Vector3.UnitZ) as FireSource;
                if (sFwlSrc == null) throw new McpException(step + " trigger: EA's FireSource could not be made");
                sFwlSrc.EmergencyFireType = FireManager.FireSituationTypes.None;  // the emergency branch ignores a failed walk and never returns false
                sFwlInst = FireSource.WatchFire.Singleton.CreateInstance(sFwlSrc, s, new InteractionPriority(InteractionPriorityLevel.Fire, 10f), false, true);
                if (sFwlInst == null || !s.InteractionQueue.AddNext(sFwlInst)) { FwlDropSource(); throw new McpException(step + " trigger: the game refused WatchFire for the watcher"); }
                sFwlStart = SimClock.CurrentTicks;
                int gen = sFwlGen;
                Simulator.AddObject(new OneShotFunctionTask(delegate { FwlWatch(gen); }));
                r["queued"] = true; r["outside"] = sFwlSrc.IsOutside;
                return r;
            }
            if (op == "poll") { r["done"] = sFwlDone; r["note"] = sFwlNote; return r; }
            if (sFwlC0 == null || sFwlStart < 0) throw new McpException(step + " read: run setup and trigger first");
            List<Sim> l = FwlList();
            bool still = l != null && l.Contains(sFwlSim);
            int dWould = c[7185] - sFwlC0[7185], dFixed = c[7184] - sFwlC0[7184], dErr = c[7186] - sFwlC0[7186];
            string facts = "watcher (" + sFwlWho + ") watch " + (sFwlCanceled ? "cancelled on the walk after EA listed the Sim" : "never listed") + ", "
                + (sFwlDone ? "watch ended" : "watch still running") + ", " + (still ? "still in the watcher list" : "not in the watcher list") + (sFwlNote.Length > 0 ? ", " + sFwlNote : "");
            string verdict = !sFwlListed || !sFwlDone ? "NOBUG" : still && dWould > 0 ? "BROKEN" : !still && dFixed > 0 ? "FIXED" : "NOBUG";
            r = FfLineMerge(r, FfLine("firewatchlist", "firewatchlisthh", facts, verdict, "would +" + dWould + " fixed +" + dFixed + " errors +" + dErr));
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            sFwlGen++;
            FwlDropSource();
            try { sFwlSim.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            sFwlC0 = null;
            return r;
        }
    }
}
