using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Which bed, and which side of it (docs/9901), each with its own switch, ON by default. Nobody's ownership is changed, and a side
    // or bed the player clicks is never replaced.
    //   ownbedside    [86020-86022] in a double bed a Sim lies on his own side, not on the one he happens to stand next to
    //   otherownerbed [86023-86025] the free half of somebody else's bed is somebody else's bed, not a free one
    //   borrowbed     [86026-86028] a Tired or Exhausted Sim without a usable bed may take an empty one of his own family
    //   lastnightbed  [86029-86031] a Sim without a bed of his own goes back to the one he slept in last night
    public static partial class Fixes
    {
        const int kObsSide = 86020, kObsOther = 86023, kObsBorrow = 86026, kObsLast = 86029;
        const BindingFlags kObsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ObsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ObsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ObsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ObsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sObsBase = typeof(BedSleep).GetField("kAutonomyScoreMultiplierBase", kObsAll), sObsOwn = typeof(BedSleep).GetField("kAutonomyScoreMultiplierForBedOwner", kObsAll),
            sObsNon = typeof(BedSleep).GetField("kAutonomyScoreMultiplierForNonOwner", kObsAll);
        static readonly Type sObsSleepDef = typeof(BedSleep).GetNestedType("Definition", kObsAll), sObsNapDef = typeof(BedNap).GetNestedType("Definition", kObsAll);
        // Sim -> the bed without an owner he slept in last. In memory only: after a load the first night is EA's choice again.
        static readonly Dictionary<ulong, ObjectGuid> sObsNight = new Dictionary<ulong, ObjectGuid>();
        static bool sObsWorld;

        static bool sObsScoreArmed;  // otherownerbed or lastnightbed was on at load and EA's tuning fields are there

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as "already compiled". The tuning is not read yet: EA's score until ApplyOwnBed arms it.
        static void ApplyOwnBedScore()
        {
            Patch(typeof(BedSleep), "BedSleepScoringFunction", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(ObsScoreHook), "ScoreHook", "ScoreOrig");
        }

        static void ApplyOwnBed()
        {
            if (ShortcutOn("ownbedside"))
                Patch(typeof(SimRoutingComponent), "PlanToUnusedPart", new Type[] { typeof(Route), typeof(List<PartData>), typeof(PartData), typeof(bool), typeof(bool).MakeByRefType() }, typeof(ObsSideHook), "PlanHook", "PlanOrig");
            bool night = ShortcutOn("lastnightbed");
            if ((night || ShortcutOn("otherownerbed")) && ObsHave("otherownerbed, lastnightbed", sObsBase, "BedSleep.kAutonomyScoreMultiplierBase")
                && ObsHave("otherownerbed, lastnightbed", sObsNon, "BedSleep.kAutonomyScoreMultiplierForNonOwner") && ObsHave("lastnightbed", sObsOwn, "BedSleep.kAutonomyScoreMultiplierForBedOwner"))
                sObsScoreArmed = true;
            if (night)
            {
                Patch(typeof(Sim), "SetIsSleeping", new Type[] { typeof(bool), typeof(bool) }, typeof(ObsAsleepHook), "AsleepHook", "AsleepOrig");
                if (!sObsWorld) { sObsWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sObsNight.Clear(); }; }
            }
            if (ShortcutOn("borrowbed") && ObsHave("borrowbed", sObsSleepDef, "BedSleep.Definition") && ObsHave("borrowbed", sObsNapDef, "BedNap.Definition"))
            {
                Patch(sObsSleepDef, "BedSleepTest", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(bool) }, typeof(ObsSleepTestHook), "TestHook", "TestOrig");
                Patch(sObsNapDef, "Test", new Type[] { typeof(Sim), typeof(Bed), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ObsNapTestHook), "TestHook", "TestOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How the score of a bed with a free side changes. EA's three values: own (shipped 1), a free side (0.9), somebody else's
        // (0.2). 1 = as EA. A bed without a free side was rated by EA already.
        internal static float ObsFactor(bool freeSide, bool others, bool thisLast, bool otherLast, float b, float own, float non)
        {
            if (!freeSide || b <= 0f) return 1f;
            if (thisLast) return own / b;
            return others || otherLast ? non / b : 1f;
        }

        // May the Sim take this side's bed for a night? The owner is of his household or his partner.
        internal static bool ObsFamily(bool sameHousehold, bool partner) { return sameHousehold || partner; }

        // ---- ownbedside --------------------------------------------------------------------------------------------------

        // The side the Sim should make for; null = EA's choice stands. His own when it is free; when he owns none here, a free side
        // nobody owns before one that belongs to somebody.
        static PartData ObsSide(Bed bed, Sim s, PartData ea)
        {
            BedData own = bed.GetPartOwnedBy(s);
            if (own != null) return own.InUse ? null : own;
            BedData near = ea as BedData;
            if (near == null || near.Owner == null) return null;
            foreach (PartData p in bed.PartComponent.PartDataList.Values)
            {
                BedData b = p as BedData;
                if (b != null && b.Owner == null && !b.InUse) return b;
            }
            return null;
        }

        // Did the player click a side? EnterSleeping and EnterRelaxing get the click of the order they are made for; without a click
        // EA takes the side next to the Sim.
        static bool ObsNoClick(Sim s, Bed bed)
        {
            InteractionGameObjectHit<Sim, Bed> i = s.InteractionQueue == null ? null : (s.InteractionQueue.TransitionInteraction ?? s.CurrentInteraction) as InteractionGameObjectHit<Sim, Bed>;
            return i != null && i.Target == bed && i.Hit.mPoint == Vector3.Zero;
        }

        public class ObsSideHook
        {
            public static void PlanHook(Route r, List<PartData> parts, PartData preferredPart, bool lastSegment, out bool alreadyClose)
            {
                BedMultiPart bed = parts == null || parts.Count < 2 || !(parts[0] is BedData) ? null : parts[0].Container as BedMultiPart;
                if (bed != null)
                    try
                    {
                        Sim s = r.Follower == null ? null : r.Follower.Target as Sim;
                        PartData side = s == null || !ObsNoClick(s, bed) ? null : ObsSide(bed, s, preferredPart);
                        if (side != null && side != preferredPart && parts.Contains(side) && ObsTry("ownbedside", kObsSide))
                        {
                            preferredPart = side;  // only the preferred one: a side that cannot be reached still loses to the other
                            ObsDone(true, kObsSide);
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kObsSide + 2]++; }
                PlanOrig(r, parts, preferredPart, lastSegment, out alreadyClose);
            }
            public static void PlanOrig(Route r, List<PartData> parts, PartData preferredPart, bool lastSegment, out bool alreadyClose) { alreadyClose = false; }
        }

        // ---- otherownerbed, lastnightbed ---------------------------------------------------------------------------------

        static bool ObsClose(Sim s, Sim owner)
        {
            if (owner == s || owner.Partner == s.SimDescription) return true;
            Relationship r = Relationship.Get(s, owner, false);
            return r != null && r.AreRomantic();
        }

        // Last night's bed, when it can be slept in again; null when it is gone, moved away, owned by now or taken
        static Bed ObsLastBed(Sim s, CommodityKind use)
        {
            ObjectGuid id;
            if (s.Bed != null || s.SimDescription == null || s.LotHome == null || !sObsNight.TryGetValue(s.SimDescription.SimDescriptionId, out id)) return null;
            Bed bed = GameObject.GetObject<Bed>(id);
            if (bed == null || bed.HasBeenDestroyed || !bed.InWorld || bed.LotCurrent != s.LotHome || !bed.CanBeUsedAsBed || !bed.CanShareBed(s, use)) return null;
            bool free = false;
            foreach (PartData p in bed.PartComponent.PartDataList.Values)
            {
                BedData b = p as BedData;
                if (b == null) continue;
                if (b.Owner != null) return null;
                free |= !b.InUse;
            }
            return free ? bed : null;
        }

        // A couple without beds of their own: the one goes where the other lies (EA's bonus for couples decides)
        static bool ObsPartnerElsewhere(Sim s, Bed last)
        {
            Sim p = s.Partner == null || s.Partner.Household != s.Household ? null : s.Partner.CreatedSim;
            Bed his = p == null || p.Posture == null ? null : p.Posture.Container as Bed;
            return his != null && his != last;
        }

        public class ObsScoreHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim actor, InteractionObjectPair pair)
            {
                float score = ScoreOrig(actor, pair);
                if (score <= 0f || !sObsScoreArmed) return score;
                try
                {
                    Bed bed = pair.Target as Bed;
                    if (bed == null || bed is Tent || actor.SimDescription == null) return score;
                    bool free = false, others = false;
                    foreach (PartData p in bed.PartComponent.PartDataList.Values)
                    {
                        BedData b = p as BedData;
                        if (b == null) continue;
                        if (b.Owner == null) free = true;
                        else if (ObsClose(actor, b.Owner)) return score;  // his own, his partner's or his love's bed
                        else others = true;
                    }
                    if (!free) return score;
                    Bed last = bed.LotCurrent != actor.LotHome ? null : ObsLastBed(actor, pair.InteractionDefinition == BedSleep.Singleton ? CommodityKind.Sleeping : CommodityKind.Relaxing);
                    if (last != null && ObsPartnerElsewhere(actor, last)) last = null;
                    float b0 = (float)sObsBase.GetValue(null), own = (float)sObsOwn.GetValue(null), non = (float)sObsNon.GetValue(null);
                    float f = ObsFactor(true, others, last == bed, last != null && last != bed, b0, own, non);
                    if (f == 1f) return score;
                    if (others && ObsTry("otherownerbed", kObsOther)) { ObsDone(true, kObsOther); return score * f; }
                    if (last != null && ObsTry("lastnightbed", kObsLast)) { ObsDone(true, kObsLast); return score * f; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kObsOther + 2]++; }
                return score;
            }
            public static float ScoreOrig(Sim actor, InteractionObjectPair pair) { return 0f; }
        }

        public class ObsAsleepHook
        {
            public void AsleepHook(bool value, bool autoGameSpeed)
            {
                AsleepOrig(value, autoGameSpeed);
                if (!value) return;
                try
                {
                    Sim s = (Sim)(object)this;
                    BedSleep i = s.CurrentInteraction as BedSleep;
                    if (i == null || s.SimDescription == null || i.Target is Tent || i.Target.LotCurrent != s.LotHome) return;
                    if (s.Bed != null) sObsNight.Remove(s.SimDescription.SimDescriptionId);
                    else sObsNight[s.SimDescription.SimDescriptionId] = i.Target.ObjectId;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kObsLast + 2]++; }
            }
            public void AsleepOrig(bool value, bool autoGameSpeed) { }
        }

        // ---- borrowbed ---------------------------------------------------------------------------------------------------

        // An empty bed at home whose owners are all family, for a Sim who is Tired or Exhausted and has no bed he can use. EA rates such
        // a bed lowest of all (0.2), so any free bed goes first. Locked and private rooms are left out by autonomy before it asks.
        static bool ObsMayBorrow(Bed bed, Sim s)
        {
            if (bed == null || s == null || bed is Tent || s.IsPet || s.Household == null || s.LotHome == null || bed.LotCurrent != s.LotHome) return false;
            if (!s.BuffManager.HasElement(BuffNames.Exhausted) && !s.BuffManager.HasElement(BuffNames.Tired)) return false;
            Bed own = s.Bed as Bed;
            if (own == bed || (own != null && own.InWorld && own.LotCurrent == s.LotHome && own.CanBeUsedAsBed && own.CanShareBed(s, CommodityKind.Sleeping))) return false;
            foreach (Sim u in bed.ActorsUsingMe) if (u != s) return false;
            if (bed.RoutingReferenceList != null) foreach (Sim u in bed.RoutingReferenceList) if (u != s) return false;
            foreach (PartData p in bed.PartComponent.PartDataList.Values)
            {
                BedData b = p as BedData;
                if (b == null) continue;
                if (b.Owner == null || b.Owner == s || (b.ContainedSim != null && b.ContainedSim != s)) return false;
                if (!ObsFamily(b.Owner.Household == s.Household, b.Owner.Partner == s.SimDescription)) return false;
                if (b.Owner.InteractionQueue != null)
                    foreach (InteractionInstance i in b.Owner.InteractionQueue.InteractionList) if (i != null && i.Target == bed) return false;  // on the way to it
            }
            return true;
        }

        // EA's own test once more, for this one question as if nobody owned the bed: everything else it asks (bed time, noise, fear
        // of the bed, who may sleep here) still counts. Nothing yields in between.
        static List<Sim> ObsClear(Bed bed)
        {
            List<Sim> was = new List<Sim>();
            foreach (PartData p in bed.PartComponent.PartDataList.Values) was.Add(p is BedData ? ((BedData)p).Owner : null);
            foreach (PartData p in bed.PartComponent.PartDataList.Values) if (p is BedData) ((BedData)p).Owner = null;
            return was;
        }

        static void ObsRestore(Bed bed, List<Sim> was)
        {
            int n = 0;
            foreach (PartData p in bed.PartComponent.PartDataList.Values)
            {
                if (p is BedData) ((BedData)p).Owner = was[n];
                n++;
            }
        }

        public class ObsSleepTestHook
        {
            public bool TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback callback, bool isInstanceRunning)
            {
                bool ok = TestOrig(ref parameters, ref callback, isInstanceRunning);
                if (ok || !parameters.Autonomous) return ok;
                try
                {
                    Bed bed = parameters.Target as Bed;
                    if (!ObsMayBorrow(bed, parameters.Actor as Sim)) return false;
                    List<Sim> was = ObsClear(bed);
                    try { ok = TestOrig(ref parameters, ref callback, isInstanceRunning); }
                    finally { ObsRestore(bed, was); }
                    if (!ok || !ObsTry("borrowbed", kObsBorrow)) return false;
                    ObsDone(true, kObsBorrow);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kObsBorrow + 2]++; }
                return false;
            }
            public bool TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback callback, bool isInstanceRunning) { return false; }
        }

        public class ObsNapTestHook
        {
            public bool TestHook(Sim actor, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback callback)
            {
                bool ok = TestOrig(actor, target, isAutonomous, ref callback);
                if (ok || !isAutonomous) return ok;
                try
                {
                    if (!ObsMayBorrow(target, actor)) return false;
                    List<Sim> was = ObsClear(target);
                    try { ok = TestOrig(actor, target, isAutonomous, ref callback); }
                    finally { ObsRestore(target, was); }
                    if (!ok || !ObsTry("borrowbed", kObsBorrow)) return false;
                    ObsDone(true, kObsBorrow);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kObsBorrow + 2]++; }
                return false;
            }
            public bool TestOrig(Sim actor, Bed target, bool isAutonomous, ref GreyedOutTooltipCallback callback) { return false; }
        }
    }
}
