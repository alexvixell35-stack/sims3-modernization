using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Fairy auras, wings and menu (docs/6504), all ON by default. No tuning value changes. [verified, decompiled] each.
    //
    // aurafreewill (kAuraFreeWill, logic): an aura reaches Sims through a ReactionBroadcaster whose tuning asks for AutonomyLevel.One.
    //   Sim.CanReact fails that for the player's Sims when their Free Will is off, so the aura the player pays Aura Power for does
    //   nothing for the household. An aura is no reaction: its callbacks only add and remove a moodlet. Fix: an aura's broadcaster
    //   gets a copy of its params (ReactionBroadcasterParams.Clone) with EA's level for "NPCs only", which leaves every other part
    //   of CanReact (asleep, busy, posture) in place. Counters [54070] would, [54071] fixed (auras started), [54072] errors.
    // soothelevel (kSootheLevel, logic): the Soothe moodlets take their mood from the fairy's level when they start and keep it,
    //   although projecting is what trains the skill. Fix: when her level gives more, hers and those of the Sims in her aura are
    //   raised with EA's BuffManager.ChangeMoodValue. Checked in UpdateColor, which only a projecting fairy's Aura Power update
    //   calls. Counters [54073] would, [54074] fixed (level steps), [54075] errors.
    // wingcolorseed (kWingColorSeed, logic): FutureDescendantService.FixupOccults and CASFairyData() roll wings with `new Random()`,
    //   seeded from the clock: descendants of one household are done in one loop, often within one clock tick, and then get the same rolls. Fix:
    //   those rolls use one shared Random. A pregnancy's own Random (which makes the baby repeatable) is left alone.
    //   Counters [54076] would, [54077] fixed, [54078] errors.
    // fairymenutest (kFairyMenuTest, performance): SetWingColor and ProjectAura build their entries (11 colours with an enum walk and
    //   two texts each; three auras) for every menu on any Sim, and the Test then refuses them all for a Sim that is no Queen / no
    //   fairy. Fix: that test first. Same menu. Counters [54079] would, [54080] fixed, [54081] errors. 54082-54099 spare.
    public static partial class Fixes
    {
        const int kAfwWould = 54070, kAfwFixed = 54071, kAfwErrors = 54072;
        const int kSthWould = 54073, kSthFixed = 54074, kSthErrors = 54075;
        const int kWcsWould = 54076, kWcsFixed = 54077, kWcsErrors = 54078;
        const int kFmtWould = 54079, kFmtFixed = 54080, kFmtErrors = 54081;
        static readonly FieldInfo sAfwBroadcaster = typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase).GetField("mAuraBroadcaster", kInstAll);
        static readonly FieldInfo sSthActor = typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase).GetField("mActor", kInstAll);
        static readonly FieldInfo sSthHeld = typeof(ReactionBroadcaster).GetField("SimsAlreadyConsidered", kInstAll);
        static Random sWcsRandom;       // made at the first roll
        static bool sWcsDescendants;    // FixupOccults is running
        static bool sWcsInherit;        // InheritWings is running: its Random is the caller's choice

        static void ApplyFairyAura()
        {
            Type aura = typeof(BuffFairyAuraProjecting.BuffAuraInstanceBase);
            if (ShortcutOn("aurafreewill"))
            {
                if (sAfwBroadcaster == null) AppliedLog().Add("aurafreewill: not found: BuffAuraInstanceBase.mAuraBroadcaster");
                else Patch(aura, "OnAddition", new Type[] { typeof(Sim) }, typeof(AfwHook), "AddHook", "AddOrig");
            }
            if (ShortcutOn("soothelevel"))
            {
                if (sAfwBroadcaster == null || sSthActor == null || sSthHeld == null) AppliedLog().Add("soothelevel: not found: aura or broadcaster fields");
                else Patch(aura, "UpdateColor", Type.EmptyTypes, typeof(SthHook), "ColorHook", "ColorOrig");
            }
            if (ShortcutOn("wingcolorseed"))
            {
                Patch(typeof(Genetics), "GenerateRandomWingColor", new Type[] { typeof(Random) }, typeof(WcsColorHook), "ColorHook", "ColorOrig");
                Patch(typeof(Genetics), "InheritWings", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(SimDescription), typeof(Random), typeof(Vector3).MakeByRefType(), typeof(WingTypes).MakeByRefType() },
                    typeof(WcsInheritHook), "WingsHook", "WingsOrig");
                Patch(typeof(FutureDescendantService), "FixupOccults", new Type[] { typeof(FutureDescendantService.FutureDescendantHouseholdInfo) }, typeof(WcsFixupHook), "FixupHook", "FixupOrig");
            }
            if (ShortcutOn("fairymenutest"))
            {
                Type[] a = new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) };
                Patch(typeof(OccultFairy.SetWingColor.Definition), "AddInteractions", a, typeof(FmtWingHook), "AddHook", "AddOrig");
                Patch(typeof(OccultFairy.ProjectAura).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), "AddInteractions", a, typeof(FmtAuraHook), "AddHook", "AddOrig");
            }
        }

        // Pure (also used by the check): the level an aura's broadcaster asks for.
        internal static AutonomyLevel AfwLevel(AutonomyLevel tuned) { return tuned > AutonomyLevel.OffForSelectableSims ? AutonomyLevel.OffForSelectableSims : tuned; }

        // Pure: may the menu entries be left out? (each entry's Test needs a fairy, and the trait or the lowest level)
        internal static bool FmtSkip(bool fairy, bool unlocked) { return !fairy || !unlocked; }

        static bool FmtMenuSkip(Sim actor, bool wings)
        {
            if (actor == null || actor.SimDescription == null) return false;
            int[] c = PatchCounters();
            try
            {
                bool fairy = actor.SimDescription.IsFairy, unlocked = fairy && (wings ? actor.HasTrait(TraitNames.FairyQueen)
                    : actor.SkillManager.GetSkillLevel(SkillNames.FairyMagic) >= Math.Min(OccultFairy.kFairySkillLevelRequiredCreative, Math.Min(OccultFairy.kFairySkillLevelRequiredBodyMind, OccultFairy.kFairySkillLevelRequiredSoothing)));
                if (!FmtSkip(fairy, unlocked)) return false;
                bool on = ShortcutOn("fairymenutest");
                c[on ? kFmtFixed : kFmtWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFmtErrors]++; return false; }
        }

        static Random WcsShared()
        {
            if (sWcsRandom == null) sWcsRandom = new Random();
            return sWcsRandom;
        }

        public class AfwHook
        {
            public void AddHook(Sim sim)
            {
                AddOrig(sim);
                int[] c = PatchCounters();
                try
                {
                    ReactionBroadcaster rb = sAfwBroadcaster.GetValue(this) as ReactionBroadcaster;
                    if (rb == null || rb.BroadcasterParams == null || AfwLevel(rb.BroadcasterParams.AutonomyLevelToReact) == rb.BroadcasterParams.AutonomyLevelToReact) return;
                    if (!ShortcutOn("aurafreewill")) { c[kAfwWould]++; return; }
                    ReactionBroadcasterParams p = rb.BroadcasterParams.Clone();  // EA's tuned object is shared by every aura
                    p.AutonomyLevelToReact = AfwLevel(p.AutonomyLevelToReact);
                    rb.BroadcasterParams = p;
                    c[kAfwFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kAfwErrors]++; }
            }
            public void AddOrig(Sim sim) { }
        }

        public class SthHook
        {
            public void ColorHook()
            {
                ColorOrig();
                BuffFairyAuraProjecting.BuffInstanceSootheAura b = (object)this as BuffFairyAuraProjecting.BuffInstanceSootheAura;
                if (b == null) return;
                int[] c = PatchCounters();
                try
                {
                    Sim fairy = sSthActor.GetValue(b) as Sim;
                    if (fairy == null || fairy.BuffManager == null) return;
                    int gain = BuffFairyAuraEffect.BuffInstanceSootheAuraEffect.MoodGain(fairy);
                    if (gain <= b.mEffectValue) return;  // nearly always: the level did not change
                    if (!ShortcutOn("soothelevel")) { c[kSthWould]++; return; }
                    fairy.BuffManager.ChangeMoodValue(b, gain);
                    ReactionBroadcaster rb = sAfwBroadcaster.GetValue(b) as ReactionBroadcaster;
                    IDictionary held = rb != null ? sSthHeld.GetValue(rb) as IDictionary : null;
                    if (held != null)
                    {
                        // copied by hand: the game's mscorlib casts the target array in KeyCollection's CopyTo, so new ArrayList(Keys) always throws
                        List<ObjectGuid> ids = new List<ObjectGuid>(held.Count);
                        foreach (ObjectGuid id in held.Keys) ids.Add(id);
                        foreach (ObjectGuid id in ids)
                        {
                            Sim s = GameObject.GetObject<Sim>(id);
                            BuffInstance has = s != null && s.BuffManager != null ? s.BuffManager.GetElement(BuffNames.FairyAuraEffectSoothe) : null;
                            if (has != null && has.mEffectValue < gain) s.BuffManager.ChangeMoodValue(has, gain);  // never lowers one a stronger fairy gave
                        }
                    }
                    c[kSthFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { c[kSthErrors]++; ThrewOncePerKind("soothelevel", e); }
            }
            public void ColorOrig() { }
        }

        public class WcsColorHook
        {
            public static Vector3 ColorHook(Random rand)
            {
                if (!sWcsInherit)  // CASFairyData(), CAS: always a Random made for this one roll
                {
                    bool on = ShortcutOn("wingcolorseed");
                    PatchCounters()[on ? kWcsFixed : kWcsWould]++;
                    if (on) rand = WcsShared();
                }
                return ColorOrig(rand);
            }
            public static Vector3 ColorOrig(Random rand) { return Vector3.Zero; }
        }

        public class WcsInheritHook
        {
            public static void WingsHook(SimDescription newSim, SimDescription mom, SimDescription dad, Random pregoRandom, out Vector3 wingcolor, out WingTypes wingshape)
            {
                if (sWcsDescendants)
                {
                    bool on = ShortcutOn("wingcolorseed");
                    PatchCounters()[on ? kWcsFixed : kWcsWould]++;
                    // wingshapeinherit (docs/6402) hands its own dice down to see the mutation roll: change the dice inside them, not the wrapper
                    WingDice d = pregoRandom as WingDice;
                    if (on && d != null) d.Dice = WcsShared();
                    else if (on) pregoRandom = WcsShared();
                }
                sWcsInherit = true;
                try { WingsOrig(newSim, mom, dad, pregoRandom, out wingcolor, out wingshape); }
                finally { sWcsInherit = false; }
            }
            public static void WingsOrig(SimDescription newSim, SimDescription mom, SimDescription dad, Random pregoRandom, out Vector3 wingcolor, out WingTypes wingshape)
            {
                wingcolor = Vector3.Zero;
                wingshape = WingTypes.FairyWingA;
            }
        }

        public class WcsFixupHook
        {
            public void FixupHook(FutureDescendantService.FutureDescendantHouseholdInfo descendantHouseholdInfo)
            {
                sWcsDescendants = true;
                try { FixupOrig(descendantHouseholdInfo); }
                finally { sWcsDescendants = false; }
            }
            public void FixupOrig(FutureDescendantService.FutureDescendantHouseholdInfo descendantHouseholdInfo) { }
        }

        public class FmtWingHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                if (!FmtMenuSkip(actor, true)) AddOrig(iop, actor, target, results);
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }

        public class FmtAuraHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                if (!FmtMenuSkip(actor, false)) AddOrig(iop, actor, target, results);
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }
    }
}
