using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // snubend (tuning kSnubEnd, ON by default, restores EA intent; docs/2109). A teen's snub ends when EA's own code says it
    // ends: at the NPC timeout, at Stop Snub / a successful apology, at EA's kSnubDurationHours and when the snubber ages up.
    //
    // [verified, decompiled SnubManager] A snub is four things: the target's id in mListOfSnubTargets (the only thing
    // IsSnubbing, InterruptSocial and autonomy read), the "IsSnubbing" topic, Relationship.mSnubStartTime[own slot] and the
    // broadcaster that hands out the Being Ignored buff. EA's ending paths each drop only some of them:
    //  - OnSnubTimeout (the NPC alarm) only stops the broadcaster. The list, topic and start time stay.
    //  - StopSnubbing returns at "mSnubEffectBroadcaster == null" before it removes the target from the list, so after
    //    the timeout neither Stop Snub nor the apology (SocialCallback.OnSnubApologize) can end the snub. It also removes
    //    one list entry only, and Sim.OnStartup adds every snub again on each start, so a doubled entry survives too.
    //  - EnterSnubBuffCallback zeroes the start time once kSnubDurationHours have passed, but on a local copy
    //    (DateAndTime is a struct), so the expiry is never stored.
    //  - OnSimAgeTransition (snubber aged up) zeroes the start times and stops the broadcaster; the list and topic stay.
    //  - Sim.OnStartup rebuilds the list from relationships where EITHER slot of mSnubStartTime is set, so the snubbed Sim
    //    gets the snubber in its own list, and expired snubs come back.
    // Fix: each of those paths ends the snub through EA's own StopSnubbing; where EA's StopSnubbing leaves the target in
    // the list, the hook removes it (and, when the list is empty, drops the list, the broadcaster and the topic the way EA's
    // own last-target branch does). After a Sim starts, list entries whose own start time is unset or older than
    // kSnubDurationHours are ended the same way. No EA tuning value changes; kSnubDurationHours is read at use.
    // All Sims, household included: this is EA's own state cleanup, not a teleport, a fake or a save change. A player's own
    // snub now ends after kSnubDurationHours, as EA's tuning comment says ("Number of hours a sim will be snubbed for").
    // The hooks go in only when the switch is on at load.
    //
    // Counters: [28400] timeouts that ended their snubs, [28401] targets StopSnubbing had left in the list, [28402] snubs
    // ended at kSnubDurationHours, [28403] lists dropped at the snubber's age-up, [28404] Sims whose list was put right after
    // they started, [28405] would (any of those seen with the runtime switch off: EA's state kept), [28406] errors.
    // Check: SnubEndChecks.cs.
    public static partial class Fixes
    {
        const int kSneTimeout = 28400, kSneStop = 28401, kSneExpiry = 28402, kSneAgeUp = 28403, kSneStartup = 28404, kSneWould = 28405, kSneErrors = 28406;
        static readonly FieldInfo sSneOwner = typeof(SnubManager).GetField("mOwner", kInstAll);
        static EventListener sSneListener;

        static void ApplySnubEnd()
        {
            if (!ShortcutOn("snubend")) return;
            if (sSneOwner == null) { AppliedLog().Add("snubend: not found: SnubManager.mOwner"); return; }
            Patch(typeof(SnubManager), "OnSnubTimeout", Type.EmptyTypes, typeof(SneHook), "TimeoutHook", "TimeoutOrig");
            Patch(typeof(SnubManager), "OnSimAgeTransition", new Type[] { typeof(Event) }, typeof(SneHook), "AgeHook", "AgeOrig");
            Patch(typeof(SnubManager), "StopSnubbing", new Type[] { typeof(Sim), typeof(SimDescription) }, typeof(SneStaticHook), "StopHook", "StopOrig");
            Patch(typeof(SnubManager), "EnterSnubBuffCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(SneStaticHook), "EnterHook", "EnterOrig");
            World.OnWorldLoadFinishedEventHandler -= SneWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += SneWorldLoaded;
            SneWorldLoaded(null, null);   // ApplyTuned runs inside the first world load: that load's own pass
        }

        // Pure: has a snub that started at startTicks run its full length? (EA's test in EnterSnubBuffCallback)
        internal static bool SneExpired(long startTicks, long nowTicks, long durationTicks)
        {
            return startTicks > 0 && nowTicks - startTicks >= durationTicks;
        }

        // Pure: does a list entry stand for a snub that is still running? own = the snubber's own start time.
        internal static bool SneLive(bool hasRelationship, long ownStartTicks, long nowTicks, long durationTicks)
        {
            return hasRelationship && ownStartTicks > 0 && !SneExpired(ownStartTicks, nowTicks, durationTicks);
        }

        static long SneDuration() { return SimClock.ConvertToTicks(SnubManager.kSnubDurationHours, TimeUnit.Hours); }

        // The snubber's own start time for this target (0: none, or no relationship; has tells the two apart).
        static long SneOwnStart(SimDescription snubber, SimDescription target, out bool has)
        {
            Relationship r = snubber == null || target == null ? null : Relationship.Get(snubber, target, false);
            has = r != null;
            return r == null ? 0L : r.mSnubStartTime[r.SimDescriptionA == snubber ? 0 : 1].Ticks;
        }

        // Removes every entry for id; an empty list goes the way EA's StopSnubbing drops it. Returns the entries removed.
        static int SneDrop(Sim actor, ulong id)
        {
            SnubManager m = actor.mSnubManager;
            List<ulong> l = m == null ? null : m.ListOfSnubTargets;
            if (l == null) return 0;
            int n = l.RemoveAll(delegate(ulong x) { return x == id; });
            if (l.Count == 0)
            {
                m.ListOfSnubTargets = null;
                m.StopSnubBroadcaster();
                ActiveTopic.RemoveTopicFromSim(actor, "IsSnubbing");
            }
            return n;
        }

        // Ends actor's snub of the Sim with this id: EA's StopSnubbing (buff, start time, list), then whatever it left.
        static void SneEnd(Sim actor, ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            if (d != null) SnubManager.StopSnubbing(actor, d);
            SneDrop(actor, id);
        }

        // List entries of s that do not stand for a running snub of its own (doubled entries count once each).
        static List<ulong> SneStale(Sim s, out bool doubled)
        {
            doubled = false;
            SnubManager m = s == null ? null : s.mSnubManager;
            List<ulong> l = m == null ? null : m.ListOfSnubTargets;
            if (l == null || l.Count == 0 || s.SimDescription == null) return null;
            List<ulong> seen = new List<ulong>(), stale = null;
            long now = SimClock.CurrentTicks, dur = SneDuration();
            foreach (ulong id in l)
            {
                if (seen.Contains(id)) { doubled = true; continue; }
                seen.Add(id);
                bool has;
                long own = SneOwnStart(s.SimDescription, SimDescription.Find(id), out has);
                if (SneLive(has, own, now, dur)) continue;
                if (stale == null) stale = new List<ulong>();
                stale.Add(id);
            }
            return stale;
        }

        // After a Sim started (EA's OnStartup rebuild): end the entries that are not its own running snubs.
        static void SneAfterStart(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                bool doubled;
                List<ulong> stale = SneStale(s, out doubled);
                if (stale == null && !doubled) return;
                if (!ShortcutOn("snubend")) { c[kSneWould]++; return; }
                if (doubled)
                {
                    List<ulong> once = new List<ulong>();
                    foreach (ulong id in s.mSnubManager.ListOfSnubTargets) if (!once.Contains(id)) once.Add(id);
                    s.mSnubManager.ListOfSnubTargets = once;
                }
                if (stale != null) foreach (ulong id in stale) SneEnd(s, id);
                c[kSneStartup]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSneErrors]++; }
        }

        static ListenerAction SneInstantiated(Event e)
        {
            Sim s = e == null ? null : e.TargetObject as Sim;
            if (s != null && s.mSnubManager != null) SneAfterStart(s);
            return ListenerAction.Keep;
        }

        static void SneWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                if (sSneListener != null) { EventTracker.RemoveListener(sSneListener); sSneListener = null; }
                if (EventTracker.Instance != null) sSneListener = EventTracker.AddListener(EventTypeId.kSimInstantiated, SneInstantiated);
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.mSnubManager != null) SneAfterStart(s);
            }
            catch (Exception) { PatchCounters()[kSneErrors]++; }
        }

        public class SneHook
        {
            public void TimeoutHook()
            {
                int[] c = PatchCounters();
                try
                {
                    SnubManager m = (SnubManager)(object)this;
                    List<ulong> l = m.ListOfSnubTargets;
                    if (l != null && l.Count > 0)
                    {
                        Sim owner = sSneOwner.GetValue(m) as Sim;
                        if (!ShortcutOn("snubend")) c[kSneWould]++;   // EA: broadcaster off, list / topic / start times stay
                        else if (owner != null)
                        {
                            foreach (ulong id in new List<ulong>(l)) SneEnd(owner, id);
                            c[kSneTimeout]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSneErrors]++; }
                TimeoutOrig();
            }
            public void TimeoutOrig() { } // receives SnubManager.OnSnubTimeout's original body

            public ListenerAction AgeHook(Event e)
            {
                ListenerAction r = AgeOrig(e);
                int[] c = PatchCounters();
                try
                {
                    SnubManager m = (SnubManager)(object)this;
                    SimDescriptionEvent se = e as SimDescriptionEvent;
                    Sim owner = sSneOwner.GetValue(m) as Sim;
                    // EA's owner branch just zeroed every own start time and stopped the broadcaster
                    if (se != null && owner != null && se.SimDescription == owner.SimDescription && owner.mSnubManager == m && m.ListOfSnubTargets != null)
                    {
                        if (!ShortcutOn("snubend")) c[kSneWould]++;
                        else
                        {
                            m.ListOfSnubTargets = null;
                            ActiveTopic.RemoveTopicFromSim(owner, "IsSnubbing");
                            c[kSneAgeUp]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSneErrors]++; }
                return r;
            }
            public ListenerAction AgeOrig(Event e) { return ListenerAction.Keep; } // receives SnubManager.OnSimAgeTransition's original body
        }

        public class SneStaticHook
        {
            public static bool StopHook(Sim Actor, SimDescription TargetDescription)
            {
                bool r = StopOrig(Actor, TargetDescription);
                int[] c = PatchCounters();
                try
                {
                    SnubManager m = Actor == null ? null : Actor.mSnubManager;
                    List<ulong> l = m == null || TargetDescription == null ? null : m.ListOfSnubTargets;
                    // still listed after EA's StopSnubbing: broadcaster gone (timeout), no relationship, or a doubled entry
                    if (l != null && l.Contains(TargetDescription.SimDescriptionId))
                    {
                        if (!ShortcutOn("snubend")) { c[kSneWould]++; return r; }
                        SneDrop(Actor, TargetDescription.SimDescriptionId);
                        c[kSneStop]++;
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSneErrors]++; }
                return r;
            }
            public static bool StopOrig(Sim Actor, SimDescription TargetDescription) { return false; } // receives SnubManager.StopSnubbing's original body

            public static void EnterHook(Sim target, ReactionBroadcaster rb)
            {
                EnterOrig(target, rb);
                int[] c = PatchCounters();
                try
                {
                    Sim sim = rb == null ? null : rb.BroadcastingObject as Sim;
                    if (sim == null || target == null || target.SimDescription == null) return;
                    bool has;
                    long own = SneOwnStart(sim.SimDescription, target.SimDescription, out has);
                    if (!SneExpired(own, SimClock.CurrentTicks, SneDuration())) return;
                    if (!ShortcutOn("snubend")) { c[kSneWould]++; return; }   // EA zeroed a copy: the snub goes on
                    c[kSneExpiry]++;
                    ulong id = target.SimDescription.SimDescriptionId;
                    // not from inside the broadcaster's own callback: ending the last snub disposes that broadcaster
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        try { if (!sim.HasBeenDestroyed) SneEnd(sim, id); }
                        catch (Exception) { PatchCounters()[kSneErrors]++; }
                    }));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSneErrors]++; }
            }
            public static void EnterOrig(Sim target, ReactionBroadcaster rb) { } // receives SnubManager.EnterSnubBuffCallback's original body
        }
    }
}
