using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12566. Each op is one step and puts everything back before it ends.
    // walkshamehome_force: Sims away from home get Walk of Shame from EA's own method, then EA's and the fix's listeners on
    //   Sim.OnLotChangedEvent are called, in the event's order, as if a Sim had come home (the Sim itself is not moved).
    //   run = two Sims, the first loses the moodlet, the second comes home; control = one Sim, who comes to another lot, then home.
    // cprwait_force: EA's InjuryDelegate is called for an injury that is made but not started; the rescuer has EA's GiveCPR in his
    //   queue for the length of the call. run = time over, rescuer on the way; control = the four cases where EA's answer stays.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFslShame = 120570, kFslCpr = 120573;

        static void RegisterForceShoreLife()
        {
            Dispatcher.Register("walkshamehome_force", ForceWalkshamehome);
            Dispatcher.Register("cprwait_force", ForceCprwait);
        }

        static object ForceWalkshamehome(Args a)
        {
            RequireLive();
            return FslRun(a, "walkshamehome", kFslShame);
        }

        static object ForceCprwait(Args a)
        {
            RequireLive();
            return FslRun(a, "cprwait", kFslCpr);
        }

        static object FslRun(Args a, string sw, int slot)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFslCpr + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            bool control = op == "control", bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            string what = slot == kFslShame ? FslShame(control, out bug, out right) : FslCpr(control, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            bool on = ModOn(sw) == true;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- walkshamehome ----
        static string FslShame(bool control, out bool bug, out bool right)
        {
            object had = FdtGet(null, typeof(Sim), "sOnLotChangedDelegates");
            List<Sim> sims = new List<Sim>();
            bool before, after;
            try
            {
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (sims.Count == (control ? 1 : 2)) break;
                    if (!FslFree(s) || s.LotHome == null || s.LotCurrent == null || s.LotCurrent == s.LotHome || s.BuffManager == null) continue;
                    if (s.BuffManager.HasElement(BuffNames.WalkOfShame) || s.BuffManager.HasElement(BuffNames.StrideOfPride)) continue;
                    s.BuffManager.AddElement(BuffNames.WalkOfShame, Origin.FromRejectedWooHooOffHome);
                    if (s.BuffManager.HasElement(BuffNames.WalkOfShame)) sims.Add(s);
                }
                if (sims.Count < (control ? 1 : 2)) throw new McpException("setup: " + sims.Count + " Sims away from home took the moodlet (Late Night needed, and two Sims out in town)");
                Sim last = sims[sims.Count - 1];
                if (control) FslArrive(last, last.LotCurrent);
                else sims[0].BuffManager.RemoveElement(BuffNames.WalkOfShame);
                before = last.BuffManager.HasElement(BuffNames.WalkOfShame);
                FslArrive(last, last.LotHome);
                after = last.BuffManager.HasElement(BuffNames.WalkOfShame);
            }
            finally
            {
                foreach (Sim s in sims) s.BuffManager.RemoveElement(BuffNames.WalkOfShame);
                FdtSet(null, typeof(Sim), "sOnLotChangedDelegates", had);  // the test's moodlets put EA's listener on and off
            }
            bug = before && after; right = before && !after;
            return control ? "one Sim: moodlet at another lot " + before + ", at home " + after
                : "first Sim lost the moodlet, second Sim: moodlet before " + before + ", at home " + after;
        }

        // The other listeners (parties, jukeboxes, situations) would act on an arrival that did not happen, so they are left out.
        static void FslArrive(Sim s, Lot lot)
        {
            Delegate all = FdtGet(null, typeof(Sim), "sOnLotChangedDelegates") as Delegate;
            bool ours = false;
            if (all != null)
            {
                foreach (Delegate d in all.GetInvocationList())
                {
                    bool fix = d.Method.Name == "WshArrived";
                    if (!fix && !(d.Target is BuffWalkOfShame)) continue;
                    ours |= fix;
                    ((Sim.OnLotChanged)d)(s, s.LotCurrent, lot);
                }
            }
            if (!ours) throw new McpException("setup: the fix's listener is not on Sim.OnLotChangedEvent");
        }

        static bool FslFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.InteractionQueue != null;
        }

        // ---- cprwait ----
        static string FslCpr(bool control, out bool bug, out bool right)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP10)) throw new McpException("setup: the test needs Island Paradise");
            Sim hurt = null, guard = null;
            foreach (Sim s in LotManager.Actors)
            {
                if (!FslFree(s) || s.IsSelectable) continue;
                Lifeguard.GiveCPR real = s.CurrentInteraction as Lifeguard.GiveCPR;
                if (real != null || s.CurrentInteraction is Lifeguard.FakeInjury) continue;
                if (hurt == null) { if (!s.HasExitReason(ExitReason.Finished)) hurt = s; }
                else { guard = s; break; }
            }
            if (guard == null) throw new McpException("setup: the test needs two adult townspeople in the world");
            float limit = (float)FdtGet(null, typeof(Lifeguard.FakeInjury), "kInjuryTimeout");
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            Lifeguard.FakeInjury injury = Lifeguard.FakeInjury.Singleton.CreateInstance(hurt, hurt, p, false, true) as Lifeguard.FakeInjury;
            InteractionInstance cpr = Lifeguard.GiveCPR.Singleton.CreateInstance(hurt, guard, p, false, true);
            if (injury == null || !(cpr is Lifeguard.GiveCPR)) throw new McpException("setup: EA made no injury or no CPR");
            if (!control)
            {
                bool up = FslUp(injury, limit + 1f, guard, cpr, true);
                bug = up; right = !up;
                return "injured for " + (int)(limit + 1f) + " of " + (int)limit + " minutes, lifeguard on the way: gets up " + up;
            }
            bool early = FslUp(injury, limit - 1f, guard, cpr, true), alone = FslUp(injury, limit + 1f, null, null, false);
            bool queued = FslUp(injury, limit + 1f, guard, cpr, false), late = FslUp(injury, limit * 3f + 1f, guard, cpr, true);
            bug = false; right = !early && alone && queued && late;
            return "gets up before the time " + early + ", without lifeguard " + alone + ", CPR only queued " + queued + ", after three times the time " + late;
        }

        // Does EA's method (and the fix) tell the injured Sim to get up? The guard's queue and the exit reason are back before the step ends;
        // the listeners of the exit reason (a route under way) are not told.
        static bool FslUp(Lifeguard.FakeInjury injury, float minutes, Sim guard, InteractionInstance cpr, bool running)
        {
            Sim hurt = injury.Actor;
            InteractionInstance.InsideLoopFunction ea = (InteractionInstance.InsideLoopFunction)FdtFn(typeof(InteractionInstance.InsideLoopFunction), injury, typeof(Lifeguard.FakeInjury), "InjuryDelegate");  // bind-ok: EA's method, swapped by the fix
            InteractionInstance.LoopData time = new InteractionInstance.LoopData();
            time.mLifeTime = minutes;
            Type tq = typeof(InteractionQueue);
            List<InteractionInstance> list = guard == null ? null : (List<InteractionInstance>)FdtGet(guard.InteractionQueue, tq, "mInteractionList");
            object hadActive = guard == null ? null : FdtGet(guard.InteractionQueue, tq, "mIsHeadInteractionActive");
            object hadTold = FdtGet(hurt, typeof(Sim), "OnExitReasonsAdded");
            try
            {
                FdtSet(hurt, typeof(Sim), "OnExitReasonsAdded", null);
                if (list != null)
                {
                    if (running) { list.Insert(0, cpr); FdtSet(guard.InteractionQueue, tq, "mIsHeadInteractionActive", true); }
                    else
                    {
                        if (list.Count == 0) FdtSet(guard.InteractionQueue, tq, "mIsHeadInteractionActive", false);
                        list.Add(cpr);
                    }
                }
                ea(null, time);
                return hurt.HasExitReason(ExitReason.Finished);
            }
            finally
            {
                hurt.RemoveExitReason(ExitReason.Finished);
                FdtSet(hurt, typeof(Sim), "OnExitReasonsAdded", hadTold);
                if (list != null) { list.Remove(cpr); FdtSet(guard.InteractionQueue, tq, "mIsHeadInteractionActive", hadActive); }
            }
        }
    }
}
