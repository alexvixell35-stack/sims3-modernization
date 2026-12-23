using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // showstagerelease / showstagereleasehh (docs/973 §2, EA bug fix; showstagerelease ON, showstagereleasehh OFF in v0.3.6 (Rodney 2026-12-19); Showtime). [verified, decompiled ShowStage.cs]
    // SetupStage.StartTheShow sets ShowStage.mPerformingSim = performer and queues PerformTheShow (or PerformTheShowAsDJ).
    // The stage is given back (CleanUpStage: props to the inventory, mPerformingSim = null) only by statements inside
    // Run: its end and its failed-route exit. PerformTheShow.Cleanup resets the career's stage and the sounds, not the
    // stage; PerformTheShowAsDJ.Cleanup does nothing. Run takes the stage with StandardEntry(addToUseList: false), so a
    // reset of the performer does not reset the stage either. A show whose Run never starts or is cut short (the performer
    // is reset, a script error, the queued show is cancelled) leaves mPerformingSim set for the rest of the save:
    // ShowInProgress stays true, SetupStage refuses every performer ("!target.ShowInProgress"), the props stay on the
    // stage, the lot lights stay off and the performance meter stays up. Only a reset of the stage object clears it
    // (ShowStage.DoReset does exactly that clean-up).
    // Fix: after EA's Cleanup of a show interaction, a stage still held by that interaction's own performer gets EA's
    // DoReset clean-up (kShowErrorReset to the stage's slaves, meter hidden, CleanUpStage(performer)) plus the end-of-show
    // lights step; the gig's timeout delegate that points at the dead interaction is dropped.
    // Second leak, same field family: ShowStage.mSimToKillAfterShow (the Box of Danger death, persisted) is read at the end
    // of Run and never cleared, so every later show on that stage kills the same Sim again (a ghost household member, a
    // resurrected Sim). It is cleared once EA's end has used it; a show cut short before EA's kill step still owes the
    // death EA already played (ghost state, autonomy off, no socials), so the Sim is killed a sim-minute later (EA's own
    // call) and the reference cleared.
    // Scope: showstagerelease = NPC performers, showstagereleasehh = household / selected performers. The hooks are
    // installed only when one of the two switches is True in the package.
    // Counters 7000-7006: [7000] stages released (NPC), [7001] stages released (household), [7002] would release (off),
    // [7003] household left (hh off), [7004] used kill references cleared, [7005] owed deaths carried out, [7006] errors.
    // Rule: EpCareerCore.StageDecide / KillDecide (tools/selftest/epcareer). Check: ShowStageReleaseCheck.
    public static partial class Fixes
    {
        const int kSsrNpc = 7000, kSsrHh = 7001, kSsrWould = 7002, kSsrLeft = 7003, kSsrKillClear = 7004, kSsrKilled = 7005, kSsrErrors = 7006;

        static readonly Type sSsrShow = typeof(ShowStage).GetNestedType("PerformTheShow", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sSsrDj = typeof(ShowStage).GetNestedType("PerformTheShowAsDJ", BindingFlags.Public | BindingFlags.NonPublic);
        static FieldInfo sSsrPerformer;
        static MethodInfo sSsrCleanUp;
        static bool sSsrInstalled;

        static void ApplyShowStageRelease()
        {
            sSsrPerformer = typeof(ShowStage).GetField("mPerformingSim", kInstAll);
            sSsrCleanUp = typeof(ShowStage).GetMethod("CleanUpStage", kInstAll, null, new Type[] { typeof(Sim) }, null);
            if (sSsrShow == null || sSsrDj == null || sSsrPerformer == null || sSsrCleanUp == null)
            {
                AppliedLog().Add("showstagerelease: ShowStage show classes / mPerformingSim / CleanUpStage(Sim) not found, not patched");
                return;
            }
            if (Instantiator.kShowStageRelease || Instantiator.kShowStageReleaseHh)  // off in the package: no hook (called from ApplyTuned: the package tuning is set there)
            {
                Patch(sSsrShow, "Cleanup", typeof(SsrShowHook), "CleanupHook", "CleanupOrig");
                Patch(sSsrDj, "Cleanup", typeof(SsrDjHook), "CleanupHook", "CleanupOrig");
                sSsrInstalled = EpSwapCount(typeof(SsrShowHook)) > 0 && EpSwapCount(typeof(SsrDjHook)) > 0;
                TunedLog("kShowStageRelease", sSsrInstalled, "showstagerelease hooks");
            }
        }

        public class SsrShowHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                SsrAfterCleanup((InteractionInstance)(object)this);
            }
            public void CleanupOrig() { } // receives ShowStage.PerformTheShow.Cleanup's original body
        }

        public class SsrDjHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                SsrAfterCleanup((InteractionInstance)(object)this);
            }
            public void CleanupOrig() { } // receives ShowStage.PerformTheShowAsDJ.Cleanup's original body
        }

        static bool SsrIsShow(InteractionInstance i)
        {
            if (i == null) return false;
            Type t = i.GetType();
            return t == sSsrShow || t == sSsrDj;
        }

        static void SsrAfterCleanup(InteractionInstance show)
        {
            int[] c = PatchCounters();
            try
            {
                ShowStage stage = show.Target as ShowStage;
                Sim actor = show.InstanceActor;
                if (stage == null || actor == null || stage.HasBeenDestroyed) return;
                bool held = sSsrPerformer.GetValue(stage) == actor;
                bool live = !actor.HasBeenDestroyed && actor.SimDescription != null;
                InteractionInstance cur = live && actor.InteractionQueue != null ? actor.InteractionQueue.GetCurrentInteraction() : null;
                bool other = cur != show && SsrIsShow(cur) && cur.Target == stage;
                bool household = !live;  // docs/1024: EA bug fix for every Sim
                bool on = ShortcutOn("showstagerelease"), onHh = ShortcutOn("showstagereleasehh");
                int d = EpCareerCore.StageDecide(on, onHh, held, other, household);
                if (d == EpCareerCore.kStageWould) c[kSsrWould]++;
                else if (d == EpCareerCore.kStageHousehold) c[kSsrLeft]++;
                bool release = d == EpCareerCore.kStageRelease;
                // the kill reference first: CleanUpStage does not touch it, but the owed death needs the performer's scope
                Sim marked = stage.mSimToKillAfterShow;
                bool markedHousehold = marked == null || marked.HasBeenDestroyed || marked.SimDescription == null || HouseholdExempt(marked);
                bool allowed = !markedHousehold && on;  // docs/1024: the owed death changes save data, so a household, selected or unknown-scope performer is never killed by this path (showstagereleasehh no longer lifts it)
                bool alive = marked != null && !marked.HasBeenDestroyed && marked.SimDescription != null && marked.SimDescription.DeathStyle != SimDescription.DeathType.None;
                int k = EpCareerCore.KillDecide(allowed, release, EpCareerCore.NormalEnd(sSsrPerformer.GetValue(stage) != null, other), marked != null, alive);
                if (k != EpCareerCore.kKillNone)
                {
                    stage.mSimToKillAfterShow = null;
                    if (k == EpCareerCore.kKillThenClear)
                    {
                        // not from inside Cleanup: a reset is emptying the queue right now and would drop the death interaction
                        SsrOwedDeath owed = new SsrOwedDeath();
                        owed.Sim = marked;
                        AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, owed.Fire, "ts3fixes showstagerelease: owed show death", AlarmType.NeverPersisted, stage);
                    }
                    else c[kSsrKillClear]++;
                }
                if (!release) return;
                SsrRelease(stage, live ? actor : null, show);
                c[household ? kSsrHh : kSsrNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSsrErrors]++; }
        }

        sealed class SsrOwedDeath
        {
            public Sim Sim;
            public void Fire()
            {
                try
                {
                    Sim s = Sim;
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.DeathStyle == SimDescription.DeathType.None) return;
                    s.Kill(s.SimDescription.DeathStyle);  // EA's statement at the end of PerformTheShow.Run
                    PatchCounters()[kSsrKilled]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSsrErrors]++; }
            }
        }

        // EA's ShowStage.DoReset clean-up for a show in progress, plus Run's end-of-show lights step.
        static void SsrRelease(ShowStage stage, Sim actor, InteractionInstance show)
        {
            stage.PostEvent(ShowEventType.kShowErrorReset);
            if (actor != null && actor.PerformanceMeter != null) PerformanceMeter.HidePerformanceMeter(actor, false);
            if (stage.LotCurrent != null)
                foreach (LightGameObject light in Sims3.Gameplay.Queries.GetObjects<LightGameObject>(stage.LotCurrent))
                    light.SwitchLight(true, false);
            if (actor != null)
            {
                PerformanceCareer pc = actor.OccupationAsPerformanceCareer;
                Gig gig = pc == null ? null : pc.CurrentJob as Gig;
                if (gig != null && gig.OnGigTimeoutDelegate != null && gig.OnGigTimeoutDelegate.Target == show) gig.OnGigTimeoutDelegate = null;
            }
            sSsrCleanUp.Invoke(stage, new object[] { actor });  // also when the performer is gone: mPerformingSim = null
        }

        // ---- check (pure rule + whether the hooks are live) ----
        // ShowStageReleaseCheck 'run': the rule on a show cut short while its performer still holds the stage, for an NPC
        // performer (showstagerelease) and a household performer (showstagereleasehh), with the controls (stage already
        // released by EA, a live show holding the stage). 'stages': the lot's stages that are held by a Sim with no show
        // interaction running or queued (the leak as it sits in a save; read only).
        public static object ShowStageReleaseCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "showstagerelease: released npc 7000=" + c[kSsrNpc] + ", household 7001=" + c[kSsrHh] + ", would 7002=" + c[kSsrWould] + ", household left 7003=" + c[kSsrLeft]
                + ", kill refs cleared 7004=" + c[kSsrKillClear] + ", owed deaths 7005=" + c[kSsrKilled] + ", errors 7006=" + c[kSsrErrors] + "; hooks installed=" + sSsrInstalled;
            if (what == "result") return counters;
            if (what == "stages")
            {
                FieldInfo f = sSsrPerformer ?? typeof(ShowStage).GetField("mPerformingSim", kInstAll);
                if (f == null) return "showstagerelease stages: mPerformingSim not found (UNEXPECTED)";
                int n = 0, stuck = 0;
                string names = "";
                foreach (ShowStage st in Sims3.Gameplay.Queries.GetObjects<ShowStage>())
                {
                    n++;
                    Sim p = f.GetValue(st) as Sim;
                    if (p == null) continue;
                    bool busy = false;
                    if (!p.HasBeenDestroyed && p.InteractionQueue != null)
                        foreach (InteractionInstance i in p.InteractionQueue.InteractionList) if (i != null && i.Target == st) { busy = true; break; }
                    if (busy) continue;
                    stuck++;
                    if (stuck <= 5) names += (names.Length > 0 ? ", " : "") + (p.HasBeenDestroyed ? "(destroyed Sim)" : p.FullName);
                }
                return "showstagerelease stages: " + n + " stage(s), held with no show interaction " + stuck + (stuck > 0 ? " [" + names + "]" : "") + "; " + counters;
            }
            if (what != "run") return "showstagerelease <run|stages|result>";
            bool on = ShortcutOn("showstagerelease"), onHh = ShortcutOn("showstagereleasehh");
            int npc = EpCareerCore.StageDecide(on, onHh, true, false, false), hh = EpCareerCore.StageDecide(on, onHh, true, false, true);
            bool controls = EpCareerCore.StageDecide(on, onHh, false, false, false) == EpCareerCore.kStageNone && EpCareerCore.StageDecide(on, onHh, true, true, false) == EpCareerCore.kStageNone
                && EpCareerCore.KillDecide(true, false, false, true, true) == EpCareerCore.kKillNone;
            bool members = sSsrShow != null && sSsrDj != null && typeof(ShowStage).GetField("mPerformingSim", kInstAll) != null
                && typeof(ShowStage).GetMethod("CleanUpStage", kInstAll, null, new Type[] { typeof(Sim) }, null) != null;
            string verdict = !controls || !members ? "UNEXPECTED"
                : !on ? (npc == EpCareerCore.kStageWould ? "BROKEN" : "UNEXPECTED")
                : npc != EpCareerCore.kStageRelease ? "UNEXPECTED" : sSsrInstalled ? "FIXED" : "FIXED by rule, hooks not installed (switch False in the package)";
            return "showstagerelease check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): cut-short NPC show releases the stage=" + (npc == EpCareerCore.kStageRelease)
                + ", household=" + (hh == EpCareerCore.kStageRelease) + ", controls ok=" + controls + ", members found=" + members + "; verdict: " + verdict + "; " + counters;
        }
    }
}
