using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Things around the Sim don't throw away or hold up the player's orders (docs/12376). Four switches, ON by default. No tuning
    // value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   dogshakequeue   [118791-118793] a shaking wet dog, a splashing horse at the trough and an ordinary ghost push their reaction with
    //                   rank High at the END of the queue: everything of lower rank before it is cancelled. A Sim with an order stays with it
    //                   (the dog's part is in BEp5SpHook, EpBatch5bLogic.cs)
    //   petwatchyield   [118794-118796] a Sim who stops by himself to watch a pet makes way for a click
    //   videowatchnext  [118797-118799] watching a phone video doesn't go in front of a waiting order
    //   rockyield       [118800-118802] rocking on by himself makes way for a click
    public static partial class Fixes
    {
        const int kOkpShake = 118791, kOkpWatch = 118794, kOkpVideo = 118797, kOkpRock = 118800;
        const BindingFlags kOkpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sOkpSplash = typeof(WaterTrough).GetNestedType("SplashAround", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sOkpSplashRadius = sOkpSplash == null ? null : sOkpSplash.GetField("kSplashReactRadius", kOkpAll);
        static readonly FieldInfo sOkpRockSim = typeof(RockingChair.RockingPosture).GetField("mSim", kOkpAll);

        static void ApplyOrdersKept()
        {
            if (sOkpSplashRadius != null) Patch(sOkpSplash, "NearbySimReaction", new Type[] { typeof(Sim) }, typeof(OkpSplashHook), "NearbyHook", "NearbyOrig");
            else AppliedLog().Add("dogshakequeue: not found: WaterTrough+SplashAround.kSplashReactRadius");
            Patch(typeof(Urnstone), "OnReactToGhost", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(OkpGhostHook), "GhostHook", "GhostOrig");
            Patch(typeof(Sim.PointLaughCheer), "Run", Type.EmptyTypes, typeof(OkpWatchHook), "RunHook", "RunOrig");
            Patch(typeof(Sim), "ReactToSmartPhoneVideo", new Type[] { typeof(Sim), typeof(ReactionBroadcaster), typeof(WatchReactions) }, typeof(OkpVideoHook), "VideoHook", "VideoOrig");
            if (sOkpRockSim != null) Patch(typeof(RockingChair.RockingPosture), "OnInteractionQueueEmpty", Type.EmptyTypes, typeof(OkpRockHook), "EmptyHook", "EmptyOrig");
            else AppliedLog().Add("rockyield: not found: RockingPosture.mSim");
        }

        // ---- pure rules --------------------------------------------------------------------------------------------------

        // An order that a reaction of rank High would cancel and that is not the Sim's own idea. High and above survive it anyway.
        internal static bool OkpOrder(bool autonomous, InteractionPriorityLevel level) { return !autonomous && level == InteractionPriorityLevel.UserDirected; }

        // At the player's rank and not lowered yet; a continuation is the rest of an order (the cat gym's "Watch" from the menu).
        internal static bool OkpLower(bool continuation, InteractionPriority p) { return !continuation && p.Level == InteractionPriorityLevel.UserDirected && p.Value >= 0f; }

        // EA's own rule of AddNextIfPossible: the new one goes in front of the next one only with a higher rank.
        internal static bool OkpInFront(InteractionPriority entry, InteractionPriority next) { return entry.CompareTo(next) == 1; }

        static bool OkpHasOrder(Sim s)
        {
            if (s == null || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && OkpOrder(i.Autonomous, i.GetPriority().Level)) return true;
            return false;
        }

        // Counts; true = this Sim is left out. Only Sims who stand react (EA's TestPosture), so only they count.
        static bool OkpSpared(Sim s, bool on)
        {
            try
            {
                if (s == null || !(s.Posture is Sim.StandingPosture) || !OkpHasOrder(s)) return false;
                PatchCounters()[on ? kOkpShake + 1 : kOkpShake]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kOkpShake + 2]++; return false; }
        }

        // Both switches of the shake off: EA's body runs, this only counts whom it costs an order.
        static void OkpShakeOff(Sim dog, float radius)
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(dog.Position, radius))
                    if (s != dog && (dog.LotCurrent == s.LotCurrent || dog.RoomId == 0) && dog.RoomId == s.RoomId && dog.Level == s.Level) OkpSpared(s, false);
            }
            catch (Exception) { PatchCounters()[kOkpShake + 2]++; }
        }

        static void OkpYield(InteractionInstance i, string sw, int slot)
        {
            try
            {
                if (i == null || !OkpLower(i.PushedAsContinuation, i.GetPriority())) return;
                if (!ShortcutOn(sw)) { PatchCounters()[slot]++; return; }
                i.LowerPriority();  // as EA does for relaxing in the hot tub and dancing at the stereo
                PatchCounters()[slot + 1]++;
            }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        // ---- hooks -------------------------------------------------------------------------------------------------------

        public abstract class OkpSplashHook : Interaction<Sim, WaterTrough>
        {
            public void NearbyHook(Sim rider)
            {
                bool on = ShortcutOn("dogshakequeue");
                float radius = (float)sOkpSplashRadius.GetValue(null);
                if (!on)
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(Target.Position, radius)) if (s.IsHuman && s != rider) OkpSpared(s, false);
                    NearbyOrig(rider);
                    return;
                }
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(Target.Position, radius))
                {
                    if (!s.IsHuman || s == rider || OkpSpared(s, true)) continue;
                    s.InteractionQueue.AddAfterCheckingForDuplicates(BuffSoakedPet.ReactToShakeWaterOff.WaterTroughSingleton.CreateInstance(Actor, s, new InteractionPriority(InteractionPriorityLevel.High), true, true));
                }
            }
            public void NearbyOrig(Sim rider) { }
        }

        // Ordinary ghosts only: an angry one (ghost hunter jobs) has another callback. Not noted as "has reacted", so a Sim who meets the
        // ghost again without an order still does. A coward's fright is his trait and stays.
        public class OkpGhostHook
        {
            public static void GhostHook(Sim actor, ReactionBroadcaster broadcaster)
            {
                if (OkpGhostSpared(actor, broadcaster)) return;
                GhostOrig(actor, broadcaster);
            }
            public static void GhostOrig(Sim actor, ReactionBroadcaster broadcaster) { }
        }

        static bool OkpGhostSpared(Sim s, ReactionBroadcaster b)
        {
            try
            {
                Sim ghost = b == null ? null : b.BroadcastingObject as Sim;
                if (s == null || ghost == null || ghost == s || s.HasTrait(TraitNames.Coward) || ghost.SimsReactedToGhost == null || ghost.SimsReactedToGhost.Contains(s)) return false;
                if (!OkpHasOrder(s)) return false;
                bool on = ShortcutOn("dogshakequeue");
                PatchCounters()[on ? kOkpShake + 1 : kOkpShake]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kOkpShake + 2]++; return false; }
        }

        // All four watches (cat toy, cat gym, singing along, playing with a pet) end up in this Run.
        public abstract class OkpWatchHook : Interaction<Sim, Sim>
        {
            public bool RunHook()
            {
                OkpYield(this, "petwatchyield", kOkpWatch);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class OkpVideoHook
        {
            public void VideoHook(Sim s, ReactionBroadcaster broadcaster, WatchReactions reaction)
            {
                if (OkpVideoWaits(s)) return;
                VideoOrig(s, broadcaster, reaction);
            }
            public void VideoOrig(Sim s, ReactionBroadcaster broadcaster, WatchReactions reaction) { }
        }

        static bool OkpVideoWaits(Sim s)
        {
            try
            {
                InteractionInstance next = s == null || s.InteractionQueue == null ? null : s.InteractionQueue.GetNextInteraction();
                if (next == null || OkpInFront(new InteractionPriority(InteractionPriorityLevel.UserDirected), next.GetPriority())) return false;
                bool on = ShortcutOn("videowatchnext");
                PatchCounters()[on ? kOkpVideo + 1 : kOkpVideo]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kOkpVideo + 2]++; return false; }
        }

        public class OkpRockHook
        {
            public void EmptyHook()
            {
                EmptyOrig();
                try
                {
                    Sim s = sOkpRockSim.GetValue(this) as Sim;
                    // the queue was empty, so a Rock at its head is the one EA has just pushed
                    OkpYield(s == null || s.InteractionQueue == null ? null : s.InteractionQueue.GetHeadInteraction() as RockingChair.Rock, "rockyield", kOkpRock);
                }
                catch (Exception) { PatchCounters()[kOkpRock + 2]++; }
            }
            public void EmptyOrig() { }
        }

        // ---- harness checks: "run" the pure rows and EA's members, "result" the counters (also to ts3native.log) ----------

        static InteractionPriority OkpP(InteractionPriorityLevel l, float v) { return new InteractionPriority(l, v); }

        public static object DogshakequeueCheck(string what)
        {
            return OkpCheck("dogshakequeue", what, kOkpShake, OkpOrder(false, InteractionPriorityLevel.UserDirected) && !OkpOrder(true, InteractionPriorityLevel.UserDirected) && !OkpOrder(false, InteractionPriorityLevel.High)
                && !OkpOrder(false, InteractionPriorityLevel.Autonomous) && sOkpSplashRadius != null && sSoRadius != null && EpSwapCount(typeof(OkpSplashHook)) == 1 && EpSwapCount(typeof(OkpGhostHook)) == 1 && EpSwapCount(typeof(BEp5SpHook)) == 1);
        }

        public static object PetwatchyieldCheck(string what)
        {
            return OkpCheck("petwatchyield", what, kOkpWatch, OkpLower(false, OkpP(InteractionPriorityLevel.UserDirected, 0f)) && !OkpLower(true, OkpP(InteractionPriorityLevel.UserDirected, 0f))
                && !OkpLower(false, OkpP(InteractionPriorityLevel.UserDirected, -1f)) && !OkpLower(false, OkpP(InteractionPriorityLevel.Autonomous, 0f)) && EpSwapCount(typeof(OkpWatchHook)) == 1);
        }

        public static object VideowatchnextCheck(string what)
        {
            InteractionPriority p = OkpP(InteractionPriorityLevel.UserDirected, 0f);
            return OkpCheck("videowatchnext", what, kOkpVideo, !OkpInFront(p, p) && OkpInFront(p, OkpP(InteractionPriorityLevel.Autonomous, 0f)) && !OkpInFront(p, OkpP(InteractionPriorityLevel.High, 0f)) && EpSwapCount(typeof(OkpVideoHook)) == 1);
        }

        public static object RockyieldCheck(string what) { return OkpCheck("rockyield", what, kOkpRock, sOkpRockSim != null && EpSwapCount(typeof(OkpRockHook)) == 1); }

        static object OkpCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
