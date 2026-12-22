using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Trait fixes (docs/2027). Six EA defects from the trait scan. Each has a base switch (default on, never a household,
    // selected or unknown-scope Sim) and an `...hh` switch (default on: an EA bug, EA's own path) that widens it to those
    // Sims; traitrandomweight has one switch (it only changes the game's own trait rolls). simler90's core has the same
    // code [verified, decompiled]. Rules: TraitScanCore.cs, tools/selftest/traitscan. Nothing saved.
    //
    // Counters (block 22480-22519, PR 1102): [22480] errors (all six); per fix fixed / would (the case seen with the runtime
    // switch off, or out of scope, EA's result kept; the detection is read-only and the same on and off):
    // traitinheritweight 22481 / 22482, traitrandomweight 22483 / 22484 (+ 22485 weight writes that failed),
    // lovestoswimscuba 22486 / 22487, traitrollconflicts 22488 / 22489, couchpotatojog 22490 / 22491,
    // hydrophobicpetpuddle 22492 / 22493; 22494-22519 spare. TraitScanCheck "result" logs one line per fix.
    //
    // 1. traitinheritweight: Genetics.SelectGeneticTrait's grandparent and parent branches build the weight list
    //    positives first, but decode it negatives first, so a trait is drawn with another trait's weight (Insane, weight
    //    1, at a positive trait's 20). EA's body runs with the two lists built in decode order (the random branch's order).
    // 2. traitrandomweight: 11 visible personality traits have RandomWeight 0 (the XML column default), so the game's
    //    rolls (generated Sims and pets, newborns, inherited traits) never pick them. While one of EA's roll methods runs
    //    they weigh the median weight of the visible traits of their species; afterwards EA's 0 is back.
    // 3. lovestoswimscuba: AddTraitSkillGainModifiers adds the Loves to Swim scuba gain, RemoveTraitSkillGainModifiers has
    //    no case for it. After EA's method the same amount is taken back, the way EA adds it.
    // 4. traitrollconflicts: five contradicting pairs share no conflict set. While the game rolls traits (random traits
    //    for generated Sims and pets, newborn genetics, random trait gifts) TraitManager.IsConflictingTrait also answers
    //    true for the partner of a pair the Sim has. CAS and the player's own picks are never in that scope; no Sim's
    //    existing traits change.
    // 5. couchpotatojog: the Couch Potato mood gate of AthleticGameObject.WorkOut, with its tunable and tooltip, on the
    //    two jog tests (Terrain.GoJogging, Terrain.JogHere), autonomous and user-directed as EA's gate.
    // 6. hydrophobicpetpuddle: both PlayInPuddle tests refuse an autonomous NeatPet; a HydrophobicPet is refused too.
    public static partial class Fixes
    {
        static readonly FieldInfo sTrsGp = typeof(Genetics).GetField("kInheritGrandparentTrait", kStaticAll);
        static readonly FieldInfo sTrsPar = typeof(Genetics).GetField("kInheritParentTrait", kStaticAll);
        static readonly MethodInfo sTrsAddToBaby = typeof(Genetics).GetMethod("AddTraitToBaby", kStaticAll);
        static readonly FieldInfo sTrsNpd = typeof(Trait).GetField("mNonPersistableData", kInstAll);
        static readonly FieldInfo sTrsNpdWeight = sTrsNpd == null ? null : sTrsNpd.FieldType.GetField("mRandomWeight", kInstAll);
        static readonly FieldInfo sTrsTmDesc = typeof(TraitManager).GetField("mSimDescription", kInstAll);
        const string kTrsCpKey = "Gameplay/Abstracts/AthleticGameObject/WorkOut:CouchPotatoTraitGreyedTooltip";

        // RandomWeight 0 (XML default), visible, not a reward; UntrainedHorse (a horse's state) is left out
        static readonly TraitNames[] kTrsZeroWeight = { TraitNames.EnvironmentallyConscious, TraitNames.Perceptive, TraitNames.BornSalesman,
            TraitNames.Eccentric, TraitNames.Dramatic, TraitNames.Shy, TraitNames.XFactor, TraitNames.Rebellious, TraitNames.ShyPet,
            TraitNames.LovesTheCold, TraitNames.LovesTheHeat };

        static TraitManager sTrsTm;          // the Sim whose traits the game is rolling now
        static bool sTrsPlayer = true;       // its scope (household, selected or unknown = true)
        static int sTrsDepth, sTrsWDepth;
        static Dictionary<ulong, float> sTrsMedians;
        static readonly List<Trait> sTrsWSet = new List<Trait>();  // weights replaced for the running roll
        static string sTrsMissing = "";
        const int kTrsErr = 22480, kTrsInherit = 22481, kTrsInheritWould = 22482, kTrsWeightRolls = 22483, kTrsWeightWould = 22484,
            kTrsWeightFail = 22485, kTrsSwim = 22486, kTrsSwimWould = 22487, kTrsConf = 22488, kTrsConfWould = 22489, kTrsJog = 22490,
            kTrsJogWould = 22491, kTrsPuddle = 22492, kTrsPuddleWould = 22493;
        static void TrsCount(int slot) { PatchCounters()[slot]++; }

        static Type TrsDef(Type outer, string interaction)
        {
            const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
            Type t = outer.GetNestedType(interaction, nested);
            return t == null ? null : t.GetNestedType("Definition", nested);
        }

        static void ApplyTraitScan()
        {
            if (sTrsGp == null || sTrsPar == null || sTrsAddToBaby == null) sTrsMissing += " Genetics.kInheritGrandparentTrait/kInheritParentTrait/AddTraitToBaby";
            if (sTrsNpdWeight == null) sTrsMissing += " Trait.mNonPersistableData.mRandomWeight";
            if (sTrsTmDesc == null) sTrsMissing += " TraitManager.mSimDescription";
            ulong[] game = { (ulong)TraitNames.Good, (ulong)TraitNames.MeanSpirited, (ulong)TraitNames.GeniusPet, (ulong)TraitNames.CluelessPet,
                (ulong)TraitNames.LoyalPet, (ulong)TraitNames.IndependentPet, (ulong)TraitNames.FriendlyPet, (ulong)TraitNames.ShyPet,
                (ulong)TraitNames.LovesTheCold, (ulong)TraitNames.LovesTheHeat };
            for (int i = 0; i < game.Length; i++) if (game[i] != TraitScanCore.kPairs[i]) { sTrsMissing += " pair-guid-" + i; }
            if (sTrsMissing.Length != 0) AppliedLog().Add("traitscan: not found:" + sTrsMissing);
            Type lt = typeof(List<Trait>), src = typeof(List<Genetics.InheritedTraitSource>), names = typeof(List<TraitNames>), sd = typeof(SimDescription), cb = typeof(GreyedOutTooltipCallback).MakeByRefType();
            Patch(typeof(Genetics), "SelectGeneticTrait", new Type[] { typeof(Random), typeof(float), src, typeof(bool).MakeByRefType(), sd, lt, lt, lt, lt, lt, lt, names }, typeof(TrsSelHook), "SelHook", "SelOrig");  // runs EA's when a handle is missing
            Patch(typeof(Genetics), "InheritTraits", new Type[] { lt, lt, lt, typeof(float), typeof(Random), sd, sd, sd, names, src, typeof(CASAgeGenderFlags) }, typeof(TrsScopeHook), "InhHook", "InhOrig");
            Patch(typeof(Genetics), "AssignTraits", new Type[] { sd, sd, sd, typeof(bool), typeof(float), typeof(Random) }, typeof(TrsScopeHook), "AsgHook", "AsgOrig");
            Patch(typeof(GeneticsPet), "AssignTraits", new Type[] { sd, sd, sd, typeof(Random) }, typeof(TrsScopeHook), "PetHook", "PetOrig");
            Patch(typeof(TraitManager), "AddRandomTrait", new Type[] { typeof(int), typeof(bool) }, typeof(TrsGiftHook), "AddHook", "AddOrig");
            Patch(typeof(TraitManager), "RandomizeTraitsDuringGameplay", new Type[] { typeof(int) }, typeof(TrsGiftHook), "RandHook", "RandOrig");
            Patch(typeof(TraitManager), "IsConflictingTrait", new Type[] { typeof(TraitNames), typeof(Trait).MakeByRefType() }, typeof(TrsConfHook), "ConfHook", "ConfOrig");
            Patch(typeof(TraitManager), "RemoveTraitSkillGainModifiers", new Type[] { sd, typeof(TraitNames) }, typeof(TrsSwimHook), "RemHook", "RemOrig");
            // the four Definitions are private nested classes; a missing one is a null target, logged by Patch
            Patch(TrsDef(typeof(Terrain), "GoJogging"), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), cb }, typeof(TrsJogHook), "GoHook", "GoOrig");
            Patch(TrsDef(typeof(Terrain), "JogHere"), "Test", new Type[] { typeof(Sim), typeof(Terrain), typeof(bool), cb }, typeof(TrsJogHook), "HereHook", "HereOrig");
            Patch(TrsDef(typeof(Sim), "PlayInPuddle"), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), cb }, typeof(TrsPuddleHook), "SimHook", "SimOrig");
            Patch(TrsDef(typeof(Terrain), "PlayInPuddle"), "Test", new Type[] { typeof(Sim), typeof(Terrain), typeof(bool), cb }, typeof(TrsPuddleHook), "TerrainHook", "TerrainOrig");
        }

        // ---- roll scope (2. and 4.) ----------------------------------------------------------------------------------
        // A newborn has no household yet: its parents give the scope. A Sim made with no parents is unknown scope.
        static bool TrsScopePlayer(SimDescription sim, SimDescription mom, SimDescription dad)
        {
            if (mom == null && dad == null) return IsPlayerDesc(sim);
            return (mom != null && IsPlayerDesc(mom)) || (dad != null && IsPlayerDesc(dad));
        }

        static bool TrsEnter(TraitManager tm, bool player, bool weights)
        {
            if (tm == null) return false;
            sTrsTm = tm; sTrsPlayer = player; sTrsDepth++;
            if (weights && sTrsWDepth++ == 0) { try { TrsWeightsOn(); } catch (Exception) { TrsCount(kTrsErr); } }
            return true;
        }

        static void TrsExit(TraitManager prevTm, bool prevPlayer, bool weights)
        {
            sTrsTm = prevTm; sTrsPlayer = prevPlayer;
            if (--sTrsDepth < 0) sTrsDepth = 0;
            if (weights && --sTrsWDepth <= 0) { sTrsWDepth = 0; try { TrsWeightsOff(); } catch (Exception) { TrsCount(kTrsErr); } }
        }

        // ---- 2. traitrandomweight ------------------------------------------------------------------------------------
        static bool TrsListed(ulong guid)
        {
            for (int i = 0; i < kTrsZeroWeight.Length; i++) if ((ulong)kTrsZeroWeight[i] == guid) return true;
            return false;
        }

        // per listed trait: the median weight of the visible traits that share an age/species with it (taken once, from EA's
        // own weights: the listed traits are left out)
        static Dictionary<ulong, float> TrsMedians()
        {
            if (sTrsMedians != null) return sTrsMedians;
            Dictionary<ulong, float> d = new Dictionary<ulong, float>();
            foreach (TraitNames n in kTrsZeroWeight)
            {
                Trait t = TraitManager.GetTraitFromDictionary(n);
                if (t == null) continue;
                List<float> w = new List<float>();
                foreach (Trait c in TraitManager.GetDictionaryTraits)
                {
                    if (c == null || TrsListed((ulong)c.Guid) || !c.IsVisible) continue;
                    if ((c.AgeSpeciesAvailabiltiyFlag & t.AgeSpeciesAvailabiltiyFlag) == CASAGSAvailabilityFlags.None) continue;
                    w.Add(c.RandomWeight);
                }
                d[(ulong)n] = TraitScanCore.Median(w);
            }
            sTrsMedians = d;
            return d;
        }

        // The dictionary's own instance: TraitManager.GetTraitFromDictionary hands out a Clone(), so a weight written there
        // never reaches the traits EA's rolls enumerate (GetDictionaryTraits).
        static Trait TrsDictTrait(TraitNames n)
        {
            foreach (Trait c in TraitManager.GetDictionaryTraits) if (c != null && c.Guid == n) return c;
            return null;
        }

        static void TrsSetWeight(Trait t, float w)
        {
            object box = sTrsNpd.GetValue(t);  // a struct: written through the boxed copy, then stored back
            sTrsNpdWeight.SetValue(box, w);
            sTrsNpd.SetValue(t, box);
        }

        static void TrsWeightsOn()
        {
            sTrsWSet.Clear();
            if (sTrsNpdWeight == null) return;
            if (!ShortcutOn("traitrandomweight"))
            {
                // would: a game roll with a listed trait still at EA's 0
                foreach (TraitNames n in kTrsZeroWeight)
                {
                    Trait t0 = TrsDictTrait(n);
                    if (t0 != null && t0.RandomWeight == 0f) { TrsCount(kTrsWeightWould); break; }
                }
                return;
            }
            Dictionary<ulong, float> med = TrsMedians();
            foreach (TraitNames n in kTrsZeroWeight)
            {
                Trait t = TrsDictTrait(n);
                float m = 0f;
                if (t == null || !med.TryGetValue((ulong)n, out m)) continue;
                float w = TraitScanCore.RollWeight(true, t.RandomWeight, m);
                if (w == t.RandomWeight) continue;
                TrsSetWeight(t, w);
                if (t.RandomWeight == w) sTrsWSet.Add(t);
                else TrsCount(kTrsWeightFail);
            }
            if (sTrsWSet.Count != 0) TrsCount(kTrsWeightRolls);
        }

        static void TrsWeightsOff()
        {
            for (int i = 0; i < sTrsWSet.Count; i++) TrsSetWeight(sTrsWSet[i], 0f);  // EA's 0 back
            sTrsWSet.Clear();
        }

        public class TrsScopeHook
        {
            // genetics of newborns (and the inherited part of AssignTraits, interactive or not)
            public static Genetics.TraitOutcome InhHook(List<Trait> remainingTraits, List<Trait> negativeTraits, List<Trait> horribleTraits, float averageMood, Random rnd, SimDescription mom, SimDescription dad, SimDescription babySim, List<TraitNames> babyTraitNames, List<Genetics.InheritedTraitSource> traitSources, CASAgeGenderFlags age)
            {
                TraitManager prevTm = sTrsTm;
                bool prevPlayer = sTrsPlayer, entered = false;
                try { entered = babySim != null && TrsEnter(babySim.TraitManager, TrsScopePlayer(babySim, mom, dad), true); } catch (Exception) { TrsCount(kTrsErr); entered = false; }
                try { return InhOrig(remainingTraits, negativeTraits, horribleTraits, averageMood, rnd, mom, dad, babySim, babyTraitNames, traitSources, age); }
                finally { if (entered) TrsExit(prevTm, prevPlayer, true); }
            }
            public static Genetics.TraitOutcome InhOrig(List<Trait> remainingTraits, List<Trait> negativeTraits, List<Trait> horribleTraits, float averageMood, Random rnd, SimDescription mom, SimDescription dad, SimDescription babySim, List<TraitNames> babyTraitNames, List<Genetics.InheritedTraitSource> traitSources, CASAgeGenderFlags age)
            { return Genetics.TraitOutcome.Average; } // receives Genetics.InheritTraits's original header

            // random traits for generated Sims and the rest of a newborn's traits; interactive: the player picks the rest
            public static Genetics.TraitOutcome AsgHook(SimDescription newSim, SimDescription dad, SimDescription mom, bool interactive, float averageMood, Random pregoRandom)
            {
                TraitManager prevTm = sTrsTm;
                bool prevPlayer = sTrsPlayer, entered = false;
                try { entered = !interactive && newSim != null && TrsEnter(newSim.TraitManager, TrsScopePlayer(newSim, mom, dad), true); } catch (Exception) { TrsCount(kTrsErr); entered = false; }
                try { return AsgOrig(newSim, dad, mom, interactive, averageMood, pregoRandom); }
                finally { if (entered) TrsExit(prevTm, prevPlayer, true); }
            }
            public static Genetics.TraitOutcome AsgOrig(SimDescription newSim, SimDescription dad, SimDescription mom, bool interactive, float averageMood, Random pregoRandom)
            { return Genetics.TraitOutcome.Average; } // receives Genetics.AssignTraits's original header

            // pets: random and newborn
            public static void PetHook(SimDescription newSim, SimDescription dad, SimDescription mom, Random pregoRandom)
            {
                TraitManager prevTm = sTrsTm;
                bool prevPlayer = sTrsPlayer, entered = false;
                try { entered = newSim != null && TrsEnter(newSim.TraitManager, TrsScopePlayer(newSim, mom, dad), true); } catch (Exception) { TrsCount(kTrsErr); entered = false; }
                try { PetOrig(newSim, dad, mom, pregoRandom); }
                finally { if (entered) TrsExit(prevTm, prevPlayer, true); }
            }
            public static void PetOrig(SimDescription newSim, SimDescription dad, SimDescription mom, Random pregoRandom) { } // receives GeneticsPet.AssignTraits's original header
        }

        // random trait gifts (no weights read there)
        public class TrsGiftHook
        {
            public void AddHook(int NumberToAdd, bool duringGameplay)
            {
                TraitManager tm = (TraitManager)(object)this, prevTm = sTrsTm;
                bool prevPlayer = sTrsPlayer, entered = false;
                try { entered = TrsEnter(tm, IsPlayerDesc(sTrsTmDesc == null ? null : sTrsTmDesc.GetValue(tm) as SimDescription), false); } catch (Exception) { TrsCount(kTrsErr); entered = false; }
                try { AddOrig(NumberToAdd, duringGameplay); }
                finally { if (entered) TrsExit(prevTm, prevPlayer, false); }
            }
            public void AddOrig(int NumberToAdd, bool duringGameplay) { } // receives TraitManager.AddRandomTrait(int, bool)'s original header

            public bool RandHook(int numberToRandomize)
            {
                TraitManager tm = (TraitManager)(object)this, prevTm = sTrsTm;
                bool prevPlayer = sTrsPlayer, entered = false;
                try { entered = TrsEnter(tm, IsPlayerDesc(sTrsTmDesc == null ? null : sTrsTmDesc.GetValue(tm) as SimDescription), false); } catch (Exception) { TrsCount(kTrsErr); entered = false; }
                try { return RandOrig(numberToRandomize); }
                finally { if (entered) TrsExit(prevTm, prevPlayer, false); }
            }
            public bool RandOrig(int numberToRandomize) { return false; } // receives TraitManager.RandomizeTraitsDuringGameplay's original header
        }

        // ---- 4. traitrollconflicts -----------------------------------------------------------------------------------
        static Trait TrsContra(TraitManager tm, TraitNames traitName)
        {
            if (sTrsDepth == 0 || tm == null || tm != sTrsTm) return null;
            ulong g = (ulong)traitName;
            Trait hit = null;
            foreach (Trait t in tm.List)
            {
                if (t != null && TraitScanCore.Contradict((ulong)t.Guid, g)) { hit = t; break; }
            }
            if (hit == null) return null;
            if (!ShortcutOn("traitrollconflicts") || !TraitScanCore.Applies(true, ShortcutOn("traitrollconflictshh"), sTrsPlayer)) { TrsCount(kTrsConfWould); return null; }
            TrsCount(kTrsConf);
            return hit;
        }

        public class TrsConfHook
        {
            public bool ConfHook(TraitNames traitName, out Trait conflictingTrait)
            {
                bool r = ConfOrig(traitName, out conflictingTrait);
                if (r || sTrsDepth == 0) return r;
                Trait c = null;
                try { c = TrsContra((TraitManager)(object)this, traitName); } catch (Exception) { TrsCount(kTrsErr); c = null; }
                if (c == null) return r;
                conflictingTrait = c;
                return true;
            }
            public bool ConfOrig(TraitNames traitName, out Trait conflictingTrait) { conflictingTrait = null; return false; } // receives TraitManager.IsConflictingTrait's original header
        }

        // ---- 1. traitinheritweight -----------------------------------------------------------------------------------
        static void TrsAddWeights(List<float> weights, List<Trait> traits)
        {
            foreach (Trait trait in traits) weights.Add(trait.RandomWeight);  // EA's Genetics.AddWeights
        }

        static bool TrsAddToBaby(List<TraitNames> babyTraitNames, SimDescription babySim, List<Trait> toAddFrom, int index, List<Genetics.InheritedTraitSource> traitSources, Genetics.InheritedTraitSource source)
        {
            return (bool)sTrsAddToBaby.Invoke(null, new object[] { babyTraitNames, babySim, toAddFrom, index, traitSources, source });  // EA's Genetics.AddTraitToBaby
        }

        // EA's Genetics.SelectGeneticTrait; the only change: the grandparent and parent branches add the negative weights
        // first, the order their decode (and EA's random branch) reads.
        static bool TrsSelect(float gpChance, float parentChance, Random rnd, float traitSource, List<Genetics.InheritedTraitSource> traitSources, ref bool foundNeg, SimDescription babySim, List<Trait> grandparentPosTraits, List<Trait> grandparentNegTraits, List<Trait> parentPosTraits, List<Trait> parentNegTraits, List<Trait> remainingTraits, List<Trait> negativeTraits, List<TraitNames> babyTraitNames)
        {
            bool flag = false;
            if (traitSource < gpChance)
            {
                if (!foundNeg)
                {
                    int num = grandparentPosTraits.Count + grandparentNegTraits.Count;
                    while (!flag && num > 0)
                    {
                        List<float> list = new List<float>();
                        TrsAddWeights(list, grandparentNegTraits);  // EA: positives first
                        TrsAddWeights(list, grandparentPosTraits);
                        TrsCount(kTrsInherit);
                        int weightedIndex = RandomUtil.GetWeightedIndex(list, rnd);
                        if (weightedIndex >= grandparentNegTraits.Count)
                        {
                            weightedIndex -= grandparentNegTraits.Count;
                            flag = TrsAddToBaby(babyTraitNames, babySim, grandparentPosTraits, weightedIndex, traitSources, Genetics.InheritedTraitSource.Grandparent);
                        }
                        else
                        {
                            flag = TrsAddToBaby(babyTraitNames, babySim, grandparentNegTraits, weightedIndex, traitSources, Genetics.InheritedTraitSource.Grandparent);
                            if (flag) foundNeg = true;
                        }
                        num = grandparentPosTraits.Count + grandparentNegTraits.Count;
                    }
                    if (flag) return flag;
                }
                else
                {
                    int count = grandparentPosTraits.Count;
                    while (!flag && count > 0)
                    {
                        List<float> list2 = new List<float>();
                        TrsAddWeights(list2, grandparentPosTraits);
                        int weightedIndex2 = RandomUtil.GetWeightedIndex(list2, rnd);
                        flag = TrsAddToBaby(babyTraitNames, babySim, grandparentPosTraits, weightedIndex2, traitSources, Genetics.InheritedTraitSource.Grandparent);
                        count = grandparentPosTraits.Count;
                    }
                    if (flag) return flag;
                }
            }
            else if (traitSource < parentChance)
            {
                if (!foundNeg)
                {
                    int num2 = parentPosTraits.Count + parentNegTraits.Count;
                    while (!flag && num2 > 0)
                    {
                        List<float> list3 = new List<float>();
                        TrsAddWeights(list3, parentNegTraits);  // EA: positives first
                        TrsAddWeights(list3, parentPosTraits);
                        TrsCount(kTrsInherit);
                        int weightedIndex3 = RandomUtil.GetWeightedIndex(list3, rnd);
                        if (weightedIndex3 >= parentNegTraits.Count)
                        {
                            weightedIndex3 -= parentNegTraits.Count;
                            flag = TrsAddToBaby(babyTraitNames, babySim, parentPosTraits, weightedIndex3, traitSources, Genetics.InheritedTraitSource.Parent);
                        }
                        else
                        {
                            flag = TrsAddToBaby(babyTraitNames, babySim, parentNegTraits, weightedIndex3, traitSources, Genetics.InheritedTraitSource.Parent);
                            if (flag) foundNeg = true;
                        }
                        num2 = parentPosTraits.Count + parentNegTraits.Count;
                    }
                    if (flag) return flag;
                }
                else
                {
                    int count2 = parentPosTraits.Count;
                    while (!flag && count2 > 0)
                    {
                        List<float> list4 = new List<float>();
                        TrsAddWeights(list4, parentPosTraits);
                        int weightedIndex4 = RandomUtil.GetWeightedIndex(list4, rnd);
                        flag = TrsAddToBaby(babyTraitNames, babySim, parentPosTraits, weightedIndex4, traitSources, Genetics.InheritedTraitSource.Parent);
                        count2 = parentPosTraits.Count;
                    }
                    if (flag) return flag;
                }
            }
            if (!foundNeg)
            {
                int num3 = negativeTraits.Count + remainingTraits.Count;
                while (!flag && num3 > 0)
                {
                    List<float> list5 = new List<float>();
                    TrsAddWeights(list5, negativeTraits);
                    TrsAddWeights(list5, remainingTraits);
                    int weightedIndex5 = RandomUtil.GetWeightedIndex(list5, rnd);
                    if (weightedIndex5 >= negativeTraits.Count)
                    {
                        weightedIndex5 -= negativeTraits.Count;
                        flag = TrsAddToBaby(babyTraitNames, babySim, remainingTraits, weightedIndex5, traitSources, Genetics.InheritedTraitSource.Random);
                    }
                    else
                    {
                        flag = TrsAddToBaby(babyTraitNames, babySim, negativeTraits, weightedIndex5, traitSources, Genetics.InheritedTraitSource.Random);
                        if (flag) foundNeg = true;
                    }
                    num3 = negativeTraits.Count + remainingTraits.Count;
                }
                return flag;
            }
            int count3 = remainingTraits.Count;
            while (!flag && count3 > 0)
            {
                List<float> list6 = new List<float>();
                TrsAddWeights(list6, remainingTraits);
                int weightedIndex6 = RandomUtil.GetWeightedIndex(list6, rnd);
                flag = TrsAddToBaby(babyTraitNames, babySim, remainingTraits, weightedIndex6, traitSources, Genetics.InheritedTraitSource.Random);
                count3 = remainingTraits.Count;
            }
            return flag;
        }

        public class TrsSelHook
        {
            public static bool SelHook(Random rnd, float traitSource, List<Genetics.InheritedTraitSource> traitSources, ref bool foundNeg, SimDescription babySim, List<Trait> grandparentPosTraits, List<Trait> grandparentNegTraits, List<Trait> parentPosTraits, List<Trait> parentNegTraits, List<Trait> remainingTraits, List<Trait> negativeTraits, List<TraitNames> babyTraitNames)
            {
                bool fix = false;
                float gp = 0f, par = 0f;
                try
                {
                    if (sTrsGp != null && sTrsPar != null && sTrsAddToBaby != null)
                    {
                        gp = (float)sTrsGp.GetValue(null); par = (float)sTrsPar.GetValue(null);
                        fix = ShortcutOn("traitinheritweight") && TraitScanCore.Applies(true, ShortcutOn("traitinheritweighthh"), sTrsDepth == 0 || sTrsPlayer);
                        // would: a grandparent or parent branch with both lists filled, decoded in the wrong order by EA
                        if (!fix && !foundNeg && (traitSource < gp ? grandparentPosTraits.Count > 0 && grandparentNegTraits.Count > 0
                            : traitSource < par && parentPosTraits.Count > 0 && parentNegTraits.Count > 0)) TrsCount(kTrsInheritWould);
                    }
                }
                catch (Exception) { TrsCount(kTrsErr); fix = false; }
                if (!fix) return SelOrig(rnd, traitSource, traitSources, ref foundNeg, babySim, grandparentPosTraits, grandparentNegTraits, parentPosTraits, parentNegTraits, remainingTraits, negativeTraits, babyTraitNames);
                return TrsSelect(gp, par, rnd, traitSource, traitSources, ref foundNeg, babySim, grandparentPosTraits, grandparentNegTraits, parentPosTraits, parentNegTraits, remainingTraits, negativeTraits, babyTraitNames);
            }
            public static bool SelOrig(Random rnd, float traitSource, List<Genetics.InheritedTraitSource> traitSources, ref bool foundNeg, SimDescription babySim, List<Trait> grandparentPosTraits, List<Trait> grandparentNegTraits, List<Trait> parentPosTraits, List<Trait> parentNegTraits, List<Trait> remainingTraits, List<Trait> negativeTraits, List<TraitNames> babyTraitNames)
            { return false; } // receives Genetics.SelectGeneticTrait's original header
        }

        // ---- 3. lovestoswimscuba -------------------------------------------------------------------------------------
        static void TrsSwimRemove(SimDescription actor)
        {
            if (actor == null || actor.SkillManager == null) return;
            float amount = TraitTuning.kLovesToSwimScubaDivingSkillMultiplier - 1f;  // what AddTraitSkillGainModifiers adds
            if (!TraitScanCore.SwimRemove(actor.SkillManager.GetSkillGainModifier(SkillNames.ScubaDiving), amount)) return;
            if (!ShortcutOn("lovestoswimscuba") || !TraitScanCore.Applies(true, ShortcutOn("lovestoswimscubahh"), IsPlayerDesc(actor))) { TrsCount(kTrsSwimWould); return; }
            actor.SkillManager.SubtractFromSkillGainModifier(SkillNames.ScubaDiving, amount);
            TrsCount(kTrsSwim);
        }

        public class TrsSwimHook
        {
            public void RemHook(SimDescription actor, TraitNames guid)
            {
                RemOrig(actor, guid);
                if (guid != TraitNames.LovesToSwim) return;
                try { TrsSwimRemove(actor); } catch (Exception) { TrsCount(kTrsErr); }
            }
            public void RemOrig(SimDescription actor, TraitNames guid) { } // receives TraitManager.RemoveTraitSkillGainModifiers's original header
        }

        // ---- 5. couchpotatojog ---------------------------------------------------------------------------------------
        static string TrsCpMale() { return Localization.LocalizeString(false, kTrsCpKey); }
        static string TrsCpFemale() { return Localization.LocalizeString(true, kTrsCpKey); }

        // true = refuse EA's pass, with EA's WorkOut tooltip
        static bool TrsJogBlock(Sim a, ref GreyedOutTooltipCallback cb)
        {
            try
            {
                if (a == null || a.TraitManager == null || a.MoodManager == null) return false;
                if (!TraitScanCore.CouchPotatoBlocks(a.TraitManager.HasElement(TraitNames.CouchPotato), (float)a.MoodManager.MoodValue, TraitTuning.CouchPotatoMoodForWorkOut)) return false;
                if (!ShortcutOn("couchpotatojog") || !TraitScanCore.Applies(true, ShortcutOn("couchpotatojoghh"), IsPlayerSim(a))) { TrsCount(kTrsJogWould); return false; }
                cb = a.IsFemale ? new GreyedOutTooltipCallback(TrsCpFemale) : new GreyedOutTooltipCallback(TrsCpMale);
                TrsCount(kTrsJog);
                return true;
            }
            catch (Exception) { TrsCount(kTrsErr); return false; }
        }

        public class TrsJogHook
        {
            public bool GoHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return GoOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !TrsJogBlock(a, ref greyedOutTooltipCallback);
            }
            public bool GoOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Terrain.GoJogging.Definition.Test's original header

            public bool HereHook(Sim a, Terrain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return HereOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !TrsJogBlock(a, ref greyedOutTooltipCallback);
            }
            public bool HereOrig(Sim a, Terrain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Terrain.JogHere.Definition.Test's original header
        }

        // ---- 6. hydrophobicpetpuddle ---------------------------------------------------------------------------------
        static bool TrsPuddleBlock(Sim a, bool isAutonomous)
        {
            try
            {
                if (!isAutonomous || a == null || a.TraitManager == null) return false;
                if (!TraitScanCore.PuddleBlocks(isAutonomous, a.TraitManager.HasElement(TraitNames.HydrophobicPet))) return false;
                if (!ShortcutOn("hydrophobicpetpuddle") || !TraitScanCore.Applies(true, ShortcutOn("hydrophobicpetpuddlehh"), IsPlayerSim(a))) { TrsCount(kTrsPuddleWould); return false; }
                TrsCount(kTrsPuddle);
                return true;
            }
            catch (Exception) { TrsCount(kTrsErr); return false; }
        }

        public class TrsPuddleHook
        {
            public bool SimHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return SimOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !TrsPuddleBlock(a, isAutonomous);
            }
            public bool SimOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sim.PlayInPuddle.Definition.Test's original header

            public bool TerrainHook(Sim actor, Terrain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TerrainOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback) && !TrsPuddleBlock(actor, isAutonomous);
            }
            public bool TerrainOrig(Sim actor, Terrain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Terrain.PlayInPuddle.Definition.Test's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string TrsSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static readonly string[] kTrsNames = { "traitinheritweight", "traitrandomweight", "lovestoswimscuba", "traitrollconflicts", "couchpotatojog", "hydrophobicpetpuddle" };
        static readonly int[] kTrsSlots = { kTrsInherit, kTrsInheritWould, kTrsWeightRolls, kTrsWeightWould, kTrsSwim, kTrsSwimWould, kTrsConf, kTrsConfWould,
            kTrsJog, kTrsJogWould, kTrsPuddle, kTrsPuddleWould };

        // "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors 22480=n" (+ weight-fails for traitrandomweight),
        // also to ts3native.log (the queue's logRequire)
        static string TrsResult(int i)
        {
            int[] c = PatchCounters();
            string sw = kTrsNames[i];
            int f = kTrsSlots[2 * i], w = kTrsSlots[2 * i + 1];
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + w + "=" + c[w] + ", fixed " + f + "=" + c[f]
                + ", errors " + kTrsErr + "=" + c[kTrsErr] + (i == 1 ? ", weight-fails " + kTrsWeightFail + "=" + c[kTrsWeightFail] : "");
            DiagLine(line);
            return line;
        }

        // 'status': hooks in place (12 on a full install), the medians traitrandomweight uses and, per fix, how often it
        // acted this session: decode-order weight lists, rolls with the weights in place (failed writes), scuba gains
        // taken back, pair conflicts answered, jog and puddle tests refused.
        // 'result' (all six lines) or 'result <switch>' (one line): see TrsResult.
        public static string TraitScanCheck(string op)
        {
            if (op == "result" || (op != null && op.StartsWith("result ")))
            {
                string want = op.Length > 7 ? op.Substring(7).Trim() : "", all = "";
                for (int i = 0; i < kTrsNames.Length; i++)
                    if (want.Length == 0 || want == kTrsNames[i]) all += (all.Length == 0 ? "" : "\n") + TrsResult(i);
                return all.Length == 0 ? "traitscan: no fix named " + want : all;
            }
            if (op != "status") return "traitscan <status|result [switch]>";
            int[] k = PatchCounters();
            int hooks = EpSwapCount(typeof(TrsSelHook)) + EpSwapCount(typeof(TrsScopeHook)) + EpSwapCount(typeof(TrsGiftHook)) + EpSwapCount(typeof(TrsConfHook))
                + EpSwapCount(typeof(TrsSwimHook)) + EpSwapCount(typeof(TrsJogHook)) + EpSwapCount(typeof(TrsPuddleHook));
            string med = "";
            try
            {
                Dictionary<ulong, float> d = sTrsNpdWeight == null || sTrsWDepth != 0 ? null : TrsMedians();
                if (d != null) foreach (TraitNames n in kTrsZeroWeight) { float m = 0f; d.TryGetValue((ulong)n, out m); med += (med.Length == 0 ? "" : ",") + n + ":" + m; }
            }
            catch (Exception) { TrsCount(kTrsErr); }
            return "traitscan: status hooks=" + hooks + "/12 traitinheritweight=" + k[kTrsInherit] + " traitrandomweight=" + k[kTrsWeightRolls] + " weight-fails=" + k[kTrsWeightFail]
                + " lovestoswimscuba=" + k[kTrsSwim] + " traitrollconflicts=" + k[kTrsConf] + " couchpotatojog=" + k[kTrsJog] + " hydrophobicpetpuddle=" + k[kTrsPuddle]
                + " errors=" + k[kTrsErr] + " not-found=" + (sTrsMissing.Length == 0 ? "none" : sTrsMissing.Trim()) + " medians=" + (med.Length == 0 ? "none" : med)
                + " switches=" + TrsSw("traitinheritweight") + (ShortcutOn("traitrandomweight") ? "1" : "0") + TrsSw("lovestoswimscuba") + TrsSw("traitrollconflicts")
                + TrsSw("couchpotatojog") + TrsSw("hydrophobicpetpuddle");
        }
    }
}
