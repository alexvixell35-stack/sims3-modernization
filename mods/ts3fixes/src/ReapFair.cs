using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // unluckydive, rantgrace, deathreactionend (docs/12655), all ON by default (EA bugs). No tuning change, no new type in a save. [verified, decompiled]
    // unluckydive: Death sends an Unlucky Sim back, but the reaping under water (ReapSoulDiving.Run) asks only for a Death Flower.
    // rantgrace: a first death by ranting is a warning, but only where Death and the Sim can play their scene together (ReapSoul.Run): not when that scene
    //   fails, and not when the reaping is broken off (ReapSoul.Cleanup).
    // Both places know the Death Flower. So the Sim is lent one for the length of the reaping and EA's own flower path does the rest, under water with its
    // way up; when it brings the Sim back, EA's Unlucky or ranting text and moodlet take the place of the flower's.
    // The lent flower: a dying Sim counts as an NPC (KillSim.Run sets IsNeverSelectable), so EA's ordinary add would destroy it; TryToAddTemporary is EA's add
    //   without that. It carries a mark in its quality level, which is saved and which EA does not read for this flower. So it is known again after a load too. It is
    //   taken away when the reaping ends, in the Cleanup when the reaper is destroyed, and by an alarm from any Sim who is not dying.
    // Bringing up: EA's way up hangs on the Sim's half of the scene. Where that half fails, the Sim, alive again, stays faded out on the sea floor, also with a
    // flower of his own. Here EA's own way up (BeUnReaped) is pushed then.
    // deathreactionend: a dying Sim who is reset lives on (Urnstone.KillSim.Cleanup), but what makes others mourn round the place is left on.
    public static partial class Fixes
    {
        const int kUld = 121320;  // Unlucky divers who died (off) / sent back (on) / errors / brought up because EA's way up had failed
        const int kRgr = 121326;  // first deaths by ranting that were final (off) / warned (on) / errors
        const int kDre = 121332;  // death reactions left on (off) / ended (on) / errors

        static readonly FieldInfo sRprProgress = typeof(GrimReaperSituation.ReapSoul).GetField("mDeathProgress", kInstAll),
            sRprFlower = typeof(GrimReaperSituation.ReapSoul).GetField("mDeathFlower", kInstAll), sRprSit = typeof(GrimReaperSituation.ReapSoul).GetField("mSituation", kInstAll);
        static readonly MethodInfo sRprUnlucky = typeof(GrimReaperSituation.ReapSoul).GetMethod("EventCallbackResurrectSimUnlucky", kInstAll),
            sRprRanting = typeof(GrimReaperSituation.ReapSoul).GetMethod("EventCallbackResurrectSimRanting", kInstAll);
        static readonly Type sRprBeReaped = typeof(GrimReaperSituation).GetNestedType("BeReapedDiving", BindingFlags.Public | BindingFlags.NonPublic),
            sRprUp = typeof(GrimReaperSituation).GetNestedType("BeUnReaped", BindingFlags.Public | BindingFlags.NonPublic);
        const float kRprMark = 7.25f;  // EA's quality levels end at Perfect's; above that EA reads Perfect
        const int kRprMaxTicks = 48;  // four Sim hours at five minutes; no reaping takes that long
        static readonly Dictionary<DeathFlower, int> sRprLent = new Dictionary<DeathFlower, int>();  // and the alarm ticks it is out
        static AlarmHandle sRprWatch = AlarmHandle.kInvalidHandle;
        static bool sRprSweep;

        static void ApplyReapFair()
        {
            Patch(typeof(Urnstone.KillSim), "Cleanup", Type.EmptyTypes, typeof(DreHook), "CleanupHook", "CleanupOrig");
            if (sRprProgress == null || sRprFlower == null || sRprSit == null || sRprUnlucky == null || sRprRanting == null || sRprBeReaped == null || sRprUp == null)
            {
                AppliedLog().Add("unluckydive, rantgrace: not found: a member of GrimReaperSituation.ReapSoul");
                return;
            }
            World.OnWorldLoadFinishedEventHandler -= RprLoaded;
            World.OnWorldLoadFinishedEventHandler += RprLoaded;
            // first the text and moodlet: without them a lent flower would speak for itself
            if (!Patch(typeof(GrimReaperSituation.ReapSoul), "EventCallbackResurrectSimDeathFlower", null, typeof(RprHook), "BackHook", "BackOrig")) return;
            Patch(typeof(GrimReaperSituation.ReapSoul), "Run", Type.EmptyTypes, typeof(RprHook), "RunHook", "RunOrig");
            Patch(typeof(GrimReaperSituation.ReapSoul), "Cleanup", Type.EmptyTypes, typeof(RprHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(GrimReaperSituation.ReapSoulDiving), "Run", Type.EmptyTypes, typeof(RprDiveHook), "RunHook", "RunOrig");
        }

        static bool RprUnlucky(Sim s)
        {
            return s != null && s.TraitManager != null && s.TraitManager.HasElement(TraitNames.Unlucky) && s.SimDescription.DeathStyle != SimDescription.DeathType.OldAge
                && s.SimDescription.DeathStyle != SimDescription.DeathType.None;
        }
        // As EA's test, and no Unlucky Sim: he is sent back anyway.
        static bool RprFirstRant(Sim s)
        {
            return s != null && s.IsHuman && s.TraitManager != null && s.SimDescription.DeathStyle == SimDescription.DeathType.Ranting && !s.TraitManager.HasElement(TraitNames.ThereAndBackAgain)
                && !s.TraitManager.HasElement(TraitNames.Unlucky);
        }
        static bool RprAlive(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.DeathStyle == SimDescription.DeathType.None; }
        static string RprState(GrimReaperSituation.ReapSoul r) { return sRprProgress.GetValue(r).ToString(); }

        static bool RprOurs(DeathFlower f) { return f != null && (sRprLent.ContainsKey(f) || (f.Plantable != null && f.Plantable.QualityLevel == kRprMark)); }
        static DeathFlower RprHeld(GrimReaperSituation.ReapSoul r) { return sRprFlower.GetValue(r) as DeathFlower; }

        // A flower in the Sim's pocket; null when he has one of his own (EA uses that) or none can be made. One lent before is used again.
        static DeathFlower RprLend(Sim s, int slot)
        {
            DeathFlower f = null;
            try
            {
                if (s.Inventory == null) return null;
                DeathFlower has = s.Inventory.Find<DeathFlower>();
                if (has != null) return RprOurs(has) ? has : null;
                PlantableNonIngredientData data = PlantableNonIngredientData.GetSeedDataForName("Death Flower Bush");
                f = data == null ? null : PlantableNonIngredient.Create(data) as DeathFlower;
                if (f != null && f.Plantable != null)
                {
                    f.Plantable.QualityLevel = kRprMark;
                    RprWatch(f);
                    if (s.Inventory.TryToAddTemporary(f) && s.Inventory.Contains(f)) return f;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
            PatchCounters()[slot + 2]++;
            if (f != null) RprDrop(null, f, true);
            return null;
        }

        // Out of whatever inventory it is in, and gone. "loose": also when it is in none (EA has taken it out but not destroyed it).
        static void RprDrop(GrimReaperSituation.ReapSoul r, DeathFlower f, bool loose)
        {
            try
            {
                sRprLent.Remove(f);
                if (r != null && ReferenceEquals(RprHeld(r), f)) sRprFlower.SetValue(r, null);
                Inventory inv = f.ItemComp == null ? null : f.ItemComp.InventoryParent;
                bool pocket = inv != null && inv.Contains(f);
                if (pocket) inv.RemoveByForce(f);
                if (pocket || loose) f.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUld + 2]++; }
        }

        // The reaping is over or broken off. EA has destroyed a flower it used up; the one of a ranter that it holds half-way goes with ReapSoul.Cleanup.
        static void RprTakeBack(GrimReaperSituation.ReapSoul r, DeathFlower f, bool cleanupNext)
        {
            if (f == null) return;
            bool held = false;
            try
            {
                held = ReferenceEquals(RprHeld(r), f);
                if (held && cleanupNext && RprState(r) == "DeathFlowerStarted" && RprFirstRant(r.Target)) return;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUld + 2]++; }
            RprDrop(r, f, held);
        }

        // ---- the last guard: no Sim who is not dying keeps a lent flower ----

        static void RprWatch(DeathFlower f)
        {
            if (f != null) sRprLent[f] = 0;
            if (sRprWatch == AlarmHandle.kInvalidHandle && AlarmManager.Global != null)
                sRprWatch = AlarmManager.Global.AddAlarmRepeating(5f, TimeUnit.Minutes, RprWatchTick, 5f, TimeUnit.Minutes, "Ts3Fixes.ReapFair", AlarmType.NeverPersisted, null);
        }

        static void RprLoaded(object sender, EventArgs e)
        {
            try
            {
                sRprLent.Clear();
                sRprWatch = AlarmHandle.kInvalidHandle;  // the old world's
                sRprSweep = true;
                RprWatch(null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUld + 2]++; }
        }

        static void RprWatchTick()
        {
            try
            {
                if (sRprSweep)
                {
                    sRprSweep = false;
                    foreach (Sim s in new List<Sim>(LotManager.Actors))
                        if (s != null && s.Inventory != null)
                            foreach (DeathFlower f in s.Inventory.FindAll<DeathFlower>(false))
                                if (RprOurs(f) && !sRprLent.ContainsKey(f)) sRprLent[f] = 0;
                }
                foreach (DeathFlower f in new List<DeathFlower>(sRprLent.Keys))
                {
                    if (f.HasBeenDestroyed) { sRprLent.Remove(f); continue; }
                    Inventory inv = f.ItemComp == null ? null : f.ItemComp.InventoryParent;
                    Sim s = inv == null ? null : inv.Owner as Sim;
                    bool dying = s != null && s.SimDescription != null && s.SimDescription.IsNeverSelectable && s.SimDescription.DeathStyle != SimDescription.DeathType.None;
                    int ticks = sRprLent[f] + 1;
                    if (ticks > kRprMaxTicks || (inv != null && !dying)) RprDrop(null, f, true);
                    else sRprLent[f] = ticks;  // the reaping goes on, or EA holds it for the scene
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUld + 2]++; }
            if (sRprLent.Count > 0) return;
            AlarmManager.Global.RemoveAlarm(sRprWatch);
            sRprWatch = AlarmHandle.kInvalidHandle;
        }

        // EA's callback for a Sim who comes back for another reason than the flower; null = the flower was his own.
        static SacsEventHandler RprBack(GrimReaperSituation.ReapSoul r)
        {
            bool rant = false;
            try
            {
                if (!RprOurs(RprHeld(r))) return null;
                rant = RprFirstRant(r.Target);
                SacsEventHandler e = (SacsEventHandler)Bind(typeof(SacsEventHandler), r, rant ? sRprRanting : sRprUnlucky);
                if (!rant && r.Target.SimDescription.DeathStyle == SimDescription.DeathType.Thirst) r.Target.Motives.SetValue(CommodityKind.VampireThirst, -50f);  // as EA for an Unlucky Sim on land
                PatchCounters()[(rant ? kRgr : kUld) + 1]++;
                return e;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[(rant ? kRgr : kUld) + 2]++; return null; }
        }

        // Looks once a Sim minute whether EA's way up is still to come. The alarm is not saved.
        class RprRise
        {
            readonly Sim mSim;
            int mLeft = 30;
            AlarmHandle mAlarm;
            RprRise(Sim s) { mSim = s; }

            internal static void Start(Sim s)
            {
                RprRise r = new RprRise(s);
                r.mAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, r.Tick, 1f, TimeUnit.Minutes, "unluckydive: way up", AlarmType.NeverPersisted, s);
            }

            void Tick()
            {
                bool done = true;
                try
                {
                    if (!RprAlive(mSim) || !(mSim.Posture is ScubaDiving) || --mLeft < 0) return;
                    InteractionQueue q = mSim.InteractionQueue;
                    if (q.HasInteractionOfType(sRprBeReaped) || q.HasInteractionOfType(sRprUp) || q.HasInteractionOfType(typeof(Urnstone.KillSim))) { done = false; return; }
                    InteractionDefinition up = (InteractionDefinition)sRprUp.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                    // as EA pushes it: a continuation that must run, or the test for divers refuses it
                    q.PushAsContinuation(up, mSim, false, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 0f), true, false);
                    PatchCounters()[kUld + 3]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kUld + 2]++; }
                finally { if (done) AlarmManager.Global.RemoveAlarm(mAlarm); }
            }
        }

        // After a reaping under water: alive again and still down there?
        static void RprBringUp(Sim s)
        {
            try { if (ShortcutOn("unluckydive") && RprAlive(s) && s.Posture is ScubaDiving) RprRise.Start(s); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kUld + 2]++; }
        }

        static void RprWarn(Sim s)
        {
            try
            {
                if (!RprAlive(s) || s.TraitManager.HasElement(TraitNames.ThereAndBackAgain)) return;
                s.BuffManager.AddElement(BuffNames.ThereAndBackAgain, Origin.FromRanting);  // it also brings the hidden trait: the next time is final
                PatchCounters()[kRgr + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRgr + 2]++; }
        }

        static void DreEnd(Sim s)
        {
            try
            {
                if (s == null || s.DeathReactionBroadcast == null || s.SimDescription == null || s.SimDescription.DeathStyle != SimDescription.DeathType.None) return;
                if (!ShortcutOn("deathreactionend")) { PatchCounters()[kDre]++; return; }
                s.DeathReactionBroadcast.Dispose();
                s.DeathReactionBroadcast = null;  // EA's reaction ends itself on this
                PatchCounters()[kDre + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDre + 2]++; }
        }

        public class RprHook
        {
            public bool RunHook()
            {
                GrimReaperSituation.ReapSoul r = (GrimReaperSituation.ReapSoul)(object)this;
                bool rant = RprFirstRant(r.Target), ok = false;
                DeathFlower lent = rant && ShortcutOn("rantgrace") ? RprLend(r.Target, kRgr) : null;
                try { ok = RunOrig(); }
                finally { RprTakeBack(r, lent, !ok); }
                if (rant && ok && !RprAlive(r.Target)) PatchCounters()[kRgr]++;
                return ok;
            }
            public bool RunOrig() { return false; } // receives GrimReaperSituation.ReapSoul.Run

            public void CleanupHook()
            {
                GrimReaperSituation.ReapSoul r = (GrimReaperSituation.ReapSoul)(object)this;
                DeathFlower lent = null;
                bool warn = false, dive = false, lost = false;
                try
                {
                    string at = RprState(r);
                    bool broken = at != "Complete" && sRprSit.GetValue(r) != null;
                    dive = broken && r is GrimReaperSituation.ReapSoulDiving;
                    // Lent and still here: the reaper was destroyed and his Run never came to its end, or EA holds the flower half-way.
                    DeathFlower held = RprHeld(r);
                    lent = held ?? (r.Target.Inventory == null ? null : r.Target.Inventory.Find<DeathFlower>());
                    if (!RprOurs(lent)) lent = null;
                    // later steps have had their say already
                    warn = broken && RprFirstRant(r.Target) && (at == "None" || at == "GraveCreated" || at == "GravePlaced" || at == "UnluckyStarted" || at == "DeathFlowerStarted");
                    if (warn && !ShortcutOn("rantgrace") && !(at == "DeathFlowerStarted" && lent != null))  // a scene begun with our flower is ended with it
                    { warn = false; lost = true; }
                    if (warn && at != "UnluckyStarted")
                    {
                        if (lent == null && held == null) lent = RprLend(r.Target, kRgr);
                        warn = lent != null;  // else one of his own
                    }
                    // EA must not take it for his own; an Unlucky Sim comes back without it
                    if (!warn && lent != null) { RprDrop(r, lent, true); lent = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRgr + 2]++; warn = false; }
                try { CleanupOrig(); }
                finally
                {
                    if (lent != null) RprDrop(r, lent, false);  // EA has used it up, or it is still in the pocket
                    if (warn) RprWarn(r.Target);
                    else if (lost && !RprAlive(r.Target)) PatchCounters()[kRgr]++;
                    if (dive) RprBringUp(r.Target);
                }
            }
            public void CleanupOrig() { } // receives GrimReaperSituation.ReapSoul.Cleanup

            public void BackHook(StateMachineClient sender, IEvent evt)
            {
                SacsEventHandler back = RprBack((GrimReaperSituation.ReapSoul)(object)this);
                if (back == null) { BackOrig(sender, evt); return; }
                back(sender, evt);
            }
            public void BackOrig(StateMachineClient sender, IEvent evt) { } // receives GrimReaperSituation.ReapSoul.EventCallbackResurrectSimDeathFlower
        }

        public class RprDiveHook
        {
            public bool RunHook()
            {
                GrimReaperSituation.ReapSoul r = (GrimReaperSituation.ReapSoul)(object)this;
                bool unlucky = RprUnlucky(r.Target), ok = false;
                DeathFlower lent = unlucky && ShortcutOn("unluckydive") ? RprLend(r.Target, kUld) : null;
                try { ok = RunOrig(); }
                finally { RprTakeBack(r, lent, !ok); }
                if (unlucky && ok && !RprAlive(r.Target)) PatchCounters()[kUld]++;
                if (ok) RprBringUp(r.Target);
                return ok;
            }
            public bool RunOrig() { return false; } // receives GrimReaperSituation.ReapSoulDiving.Run
        }

        public class DreHook
        {
            public void CleanupHook()
            {
                Urnstone.KillSim kill = (object)this as Urnstone.KillSim;
                Sim s = kill != null && kill.CancelDeath ? kill.InstanceActor : null;
                CleanupOrig();
                DreEnd(s);
            }
            public void CleanupOrig() { } // receives Urnstone.KillSim.Cleanup
        }
    }
}
