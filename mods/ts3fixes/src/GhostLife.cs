using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.UI;

namespace Ts3Fixes
{
    // Ghost life-cycle guards (docs/5801). Three switches, each ON by default (EA bug fixes, every Sim; no teleport, fake or
    // save-path change), plus the test aid ghostspawncaptest (default off). Hooks go in only when their switch is on at load.
    //
    // ghostspawnresurrect (tuning kGhostSpawnResurrect) [verified, decompiled]: Urnstone.GhostSpawn returns false when
    //   kGhostMaxGhostsInWorld (15) NPC ghosts are already in the world (GhostsInWorld over Sim.VisibleActors) or when
    //   PlaceAtGoodLocation fails, and then no ghost exists. Three resurrect callers never test the result and dereference the
    //   ghost: OccultGenie.MakeWish.RessurectSim (urnstone.MyGhost.InteractionQueue), GrimReaperSituation.DeathResurrectSim.Run
    //   (the pet-save success: createdSim.InteractionQueue) and GrimReaperSituation.PostChessMatch.Init (same after the chess
    //   match). Each throws a NullReferenceException: a script error, and the resurrection the player won is lost (the reaper
    //   ones also skip EA's own follow-up). Fix: while one of the three runs (per script task), the NPC-ghost cap does not apply
    //   (the ghost becomes a living Sim at once, it never joins the NPC ghost population the cap limits), so EA's resurrect
    //   outcome stays. If the spawn still fails (no spot), the caller ends cleanly: the genie wish and DeathResurrectSim return
    //   false (EA's own failure paths: the wish is not granted, the reaper goes to ResurrectFail), PostChessMatch shows EA's
    //   notification and clears the chess data as EA's body would after it.
    // ghostageupgrave (tuning kGhostAgeUpGrave): AgeUp.Run, for a ghost toddler that became a child, calls
    //   Urnstone.FindGhostsGrave(Actor).GhostSetup(...) without a null test, after AnimateSim("Exit"). A playable ghost whose urn
    //   was sold or destroyed throws there and skips EA's StandardExit. Fix: that one throw is caught and EA's StandardExit runs.
    // resurrectevent (tuning kResurrectEvent): Urnstone.ResurrectSim.Run sends EventTypeId.kResurrectedSim whether or not EA's
    //   GhostToSim ran (its callback does nothing when the Sim's grave is gone, e.g. a playable ghost without its urn eats
    //   Ambrosia). Resurrect wishes and opportunities then complete while the Sim is still a ghost. Fix: EA's own send is held
    //   back and the event is sent after EA's body only if the Sim is no longer a ghost.
    //
    // Counters (fixes-48420): ghostspawnresurrect [48420] cap lifted for a resurrection, [48421] would (cap refused, off),
    //   [48422] spawn failed and the caller ended cleanly, [48423] errors; ghostageupgrave [48424] guarded, [48425] would,
    //   [48426] errors; resurrectevent [48427] event held back (still a ghost), [48428] would, [48429] errors.
    public static partial class Fixes
    {
        const int kGlCap = 48420, kGlCapWould = 48421, kGlGuard = 48422, kGlCapErr = 48423, kGlAge = 48424, kGlAgeWould = 48425,
            kGlAgeErr = 48426, kGlEvent = 48427, kGlEventWould = 48428, kGlEventErr = 48429;
        static FieldInfo sGlCapField;
        static MethodInfo sGlStandardExit;
        static string sGlWhy = "";
        static readonly List<ObjectGuid> sGlCtx = new List<ObjectGuid>();     // script tasks inside a resurrect caller
        static readonly List<ObjectGuid> sGlFailed = new List<ObjectGuid>();  // of those, tasks whose GhostSpawn failed

        static void ApplyGhostLife()
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;
            if (ShortcutOn("ghostspawnresurrect"))
            {
                sGlCapField = typeof(Urnstone).GetField("kGhostMaxGhostsInWorld", BindingFlags.Static | any);
                if (sGlCapField == null) { sGlWhy += "Urnstone.kGhostMaxGhostsInWorld not found; "; AppliedLog().Add("ghostspawnresurrect: kGhostMaxGhostsInWorld not found, cap left to EA"); }
                Patch(typeof(Urnstone), "GhostsInWorld", new Type[] { typeof(bool) }, typeof(GlCountHook), "CountHook", "CountOrig");
                Patch(typeof(Urnstone), "GhostSpawn", new Type[] { typeof(bool), typeof(Vector3), typeof(Lot), typeof(bool), typeof(float) }, typeof(GlSpawnHook), "SpawnHook", "SpawnOrig");
                Type dr = typeof(GrimReaperSituation).GetNestedType("DeathResurrectSim", any);
                if (dr == null) sGlWhy += "DeathResurrectSim not found; "; else Patch(dr, "Run", Type.EmptyTypes, typeof(GlReaperRunHook), "RunHook", "RunOrig");
                Patch(typeof(GrimReaperSituation.PostChessMatch), "Init", new Type[] { typeof(GrimReaperSituation) }, typeof(GlChessHook), "InitHook", "InitOrig");
                Patch(typeof(OccultGenie.MakeWish), "RessurectSim", Type.EmptyTypes, typeof(GlGenieHook), "WishHook", "WishOrig");
            }
            if (ShortcutOn("ghostageupgrave"))
            {
                sGlStandardExit = typeof(InteractionInstance).GetMethod("StandardExit", BindingFlags.Instance | any, null, new Type[] { typeof(bool), typeof(bool) }, null);
                if (sGlStandardExit == null) { sGlWhy += "InteractionInstance.StandardExit(bool,bool) not found; "; AppliedLog().Add("ghostageupgrave: StandardExit(bool,bool) not found, not patched"); }
                else Patch(typeof(AgeUp), "Run", Type.EmptyTypes, typeof(GlAgeUpHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("resurrectevent")) Patch(typeof(Urnstone.ResurrectSim), "Run", Type.EmptyTypes, typeof(GlResurrectHook), "RunHook", "RunOrig");
        }

        // ---- ghostspawnresurrect -------------------------------------------------------------------------------------
        static bool GlInCtx() { return sGlCtx.Count > 0 && sGlCtx.Contains(Simulator.CurrentTask); }
        static void GlEnter() { sGlCtx.Add(Simulator.CurrentTask); }
        static void GlLeave() { ObjectGuid t = Simulator.CurrentTask; sGlCtx.Remove(t); sGlFailed.Remove(t); }
        // true: the NullReferenceException comes from the ghost this task failed to spawn, and the switch is on.
        static bool GlCatch()
        {
            if (!ShortcutOn("ghostspawnresurrect") || !sGlFailed.Contains(Simulator.CurrentTask)) return false;
            PatchCounters()[kGlGuard]++;
            return true;
        }

        public class GlCountHook
        {
            public int CountHook(bool excludePlayableGhosts)
            {
                int n = CountOrig(excludePlayableGhosts);
                if (!GlInCtx() || sGlCapField == null) return n;
                int[] c = PatchCounters();
                try
                {
                    int cap = (int)sGlCapField.GetValue(null);
                    if (ShortcutOn("ghostspawncaptest") && n < cap) n = cap;  // test aid: the world counts as full
                    int act = GhostLifeCore.CapRule(ShortcutOn("ghostspawnresurrect"), true, n, cap);
                    if (act == GhostLifeCore.kWould) c[kGlCapWould]++;
                    else if (act == GhostLifeCore.kFix) c[kGlCap]++;
                    return GhostLifeCore.CapCount(act, n, cap);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGlCapErr]++; return n; }
            }
            public int CountOrig(bool excludePlayableGhosts) { return 0; } // receives Urnstone.GhostsInWorld's original body
        }

        public class GlSpawnHook
        {
            public bool SpawnHook(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration)
            {
                bool r = SpawnOrig(creatingForBurialGround, position, lot, isAngry, spawnDuration);
                if (!r && GlInCtx()) { ObjectGuid t = Simulator.CurrentTask; if (!sGlFailed.Contains(t)) sGlFailed.Add(t); }
                return r;
            }
            public bool SpawnOrig(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration) { return false; } // receives Urnstone.GhostSpawn's original body
        }

        public class GlReaperRunHook
        {
            public bool RunHook()
            {
                GlEnter();
                try { return RunOrig(); }
                catch (NullReferenceException) { if (!GlCatch()) throw; return false; }  // EA's failure path: ResurrectFail
                finally { GlLeave(); }
            }
            public bool RunOrig() { return false; } // receives GrimReaperSituation.DeathResurrectSim.Run's original body
        }

        public class GlChessHook
        {
            public void InitHook(GrimReaperSituation parent)
            {
                GlEnter();
                try { InitOrig(parent); }
                catch (NullReferenceException)
                {
                    if (!GlCatch()) throw;
                    try  // the rest of EA's body after the resurrect push: the notification and the chess data cleanup
                    {
                        StyledNotification.Format f = new StyledNotification.Format(Localization.LocalizeString("Gameplay/Services/GrimReaper:ChessMatchLost",
                            parent.ChessOpponent, parent.LastGraveCreated.DeadSimsDescription), parent.Worker.ObjectId, StyledNotification.NotificationStyle.kSimTalking);
                        StyledNotification.Show(f);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kGlCapErr]++; }
                    parent.ClearChessData(parent.Worker, 0f);
                }
                finally { GlLeave(); }
            }
            public void InitOrig(GrimReaperSituation parent) { } // receives GrimReaperSituation.PostChessMatch.Init's original body
        }

        public class GlGenieHook
        {
            public bool WishHook()
            {
                GlEnter();
                try { return WishOrig(); }
                catch (NullReferenceException) { if (!GlCatch()) throw; return false; }  // before PreMakeWishProcessing: the wish is not granted
                finally { GlLeave(); }
            }
            public bool WishOrig() { return false; } // receives OccultGenie.MakeWish.RessurectSim's original body
        }

        // ---- ghostageupgrave -------------------------------------------------------------------------------------------
        public class GlAgeUpHook
        {
            public bool RunHook()
            {
                InteractionInstance self = (InteractionInstance)(object)this;
                int act = GhostLifeCore.kKeep;
                int[] c = PatchCounters();
                try
                {
                    Sim a = self.InstanceActor as Sim;
                    if (a != null && a.SimDescription != null)
                        act = GhostLifeCore.AgeUpRule(ShortcutOn("ghostageupgrave"), a.SimDescription.IsGhost, a.SimDescription.Toddler,
                            !a.SimDescription.IsGhost || !a.SimDescription.Toddler || Urnstone.FindGhostsGrave(a) != null);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGlAgeErr]++; }
                if (act == GhostLifeCore.kWould) c[kGlAgeWould]++;
                if (act != GhostLifeCore.kFix) return RunOrig();
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    Sim a2 = self.InstanceActor as Sim;
                    if (a2 == null || a2.SimDescription == null || !a2.SimDescription.Child) throw;  // not EA's last step: left to EA
                    // the age-up itself is done (the throw is EA's last step before StandardExit); EA's exit still runs
                    c[kGlAge]++;
                    sGlStandardExit.Invoke(self, new object[] { false, false });
                    return true;
                }
            }
            public bool RunOrig() { return false; } // receives AgeUp.Run's original body
        }

        // ---- resurrectevent --------------------------------------------------------------------------------------------
        public class GlResurrectHook
        {
            public bool RunHook()
            {
                Urnstone.ResurrectSim self = (Urnstone.ResurrectSim)(object)this;
                bool send = self.ShouldSendRessurectEvent, on = ShortcutOn("resurrectevent");
                if (on) self.ShouldSendRessurectEvent = false;  // EA's send moves after the body
                bool r;
                try { r = RunOrig(); }
                finally { if (on) self.ShouldSendRessurectEvent = send; }
                int[] c = PatchCounters();
                try
                {
                    Sim a = self.InstanceActor as Sim;
                    bool ghost = a != null && a.SimDescription != null && a.SimDescription.IsGhost;
                    int act = GhostLifeCore.EventRule(on, send, ghost);
                    if (act == GhostLifeCore.kWould) c[kGlEventWould]++;
                    else if (act == GhostLifeCore.kFix) c[kGlEvent]++;
                    else if (on && send && a != null) EventTracker.SendEvent(EventTypeId.kResurrectedSim, a);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGlEventErr]++; }
                return r;
            }
            public bool RunOrig() { return false; } // receives Urnstone.ResurrectSim.Run's original body
        }
    }
}
