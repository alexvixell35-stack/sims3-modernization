using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // SimBot, water and forced-trait fixes (docs/2025). Four EA defects, each behind a base switch and an `...hh` switch that
    // widens it to household, selected and unknown-scope Sims. Defaults: Instantiator.cs. Rules: SimbotWaterCore.cs,
    // tools/selftest/simbotwater.
    //
    // Counters (PatchCounters, block 21960-21999; would = the bug case seen with the switch off for the Sim's scope, by
    // the same read-only test the on path makes; fixed = the fix acted, NPC / household):
    //   forcedtraitroom [21960] would / [21961] fixed NPC / [21962] fixed household / [21963] errors;
    //   simbotwatergate [21964] would / [21965] refused NPC / [21966] refused household / [21967] errors;
    //   hydrophobicwaterplay [21968] would / [21969] refused NPC / [21970] refused household / [21971] errors;
    //   mermaidhydrophobic [21972] would / [21973] dropped NPC / [21974] dropped household / [21975] errors;
    //   [21976] forced traits landed / [21977] traits removed for them / [21978] blocked / [21979] failed / [21980] undone.
    // Check: SimbotWaterCheck (status / result-<switch>).
    //
    // 1. forcedtraitroom / forcedtraitroomhh [verified, decompiled]
    //    TraitManager.AddElement(guid, hidden, doFail) answers false, with no message, when the hidden flag does not
    //    match the trait's CAS group, when the trait conflicts with one the Sim has, when the Sim has it, and when a
    //    human Sim's visible traits are at the cap. EA's sites that force one trait ignore the answer, and several make
    //    room with TraitManager.GetRandomElement, which also picks hidden and reward traits. One rule
    //    (SimbotWaterCore.Room): the conflicting traits go, then one visible trait if the Sim is still at the cap (the
    //    lowest guid, never a hidden or reward trait), then the trait is added with the flag its CAS group needs. It runs
    //    before EA's method where EA's own "has the trait" test then skips EA's removal, else after it:
    //      OccultFrankenstein.OnAddition (Brave, Hydrophobic), Urnstone.FinalizeSimDeath (Evil on a mummy-curse death;
    //      NoisyPet and AggressivePet on a bad pet death), BuffTraumatizedByTrash.OnAddition (Neat; one trait, restored
    //      by EA's OnRemoval), MaidSituation.HangAroundBeforeLeaving.Init (Inappropriate), SarcophagusOfTheKingsCursed.PostSleepBehavior (Evil; EA's change is undone from a
    //      snapshot, then the rule runs), GhostHunterJob.CreateAngryGhost (Hydrophobic, AntiTV: EA asks for a hidden
    //      add of a visible trait), UnicornCreator.AddCharacteristics (BravePet).
    //    The traits move with EA's own TraitManager.RemoveElement / AddElement, as at each site.
    // 2. simbotwatergate / simbotwatergatehh [verified, decompiled]
    //    Seven autonomous water tests refuse a Sim by the Hydrophobic trait only, and three later ones (sprinkler play,
    //    puddle splash, water balloon fight) have no test at all. A SimBot without the trait (Brain Enhancing Machine,
    //    trait rewards, finding 1 of docs/2025) walks into water, shorts out and repeats. Fix: after EA's Test, an
    //    autonomous SimBot is refused by life form (SimDescription.IsFrankenstein).
    // 3. hydrophobicwaterplay / hydrophobicwaterplayhh [verified, decompiled; ITUN trait rows not read]
    //    The three later tests also refuse an autonomous Hydrophobic Sim, as the sibling SlippySlide does.
    // 4. mermaidhydrophobic / mermaidhydrophobichh [verified, decompiled; trait XML read]
    //    Hydrophobic's OccultsTypesValidForTrait leaves out Mermaid, but OccultMermaid.OnAddition keeps the trait on a
    //    Sim that becomes one. Fix: after EA's method the new mermaid loses Hydrophobic through
    //    SimDescription.RemoveTrait (what EA's method uses for its Evil conflict).
    public static partial class Fixes
    {
        static int sFtrUndone;  // of v0.3.6, used only by the kept released bodies
        // FtrCursedAfter of v0.3.6, used only by the kept released bodies
        static void FtrCursedAfter(SimDescription sd, List<TraitNames> before, bool evilBefore)
        {
            TraitManager tm = sd.TraitManager;
            bool lost = false;
            foreach (TraitNames g in before) if (!tm.HasElement(g)) { lost = true; break; }
            bool evilNow = tm.HasElement(TraitNames.Evil);
            if (!SimbotWaterCore.EvilBranchRan(evilBefore, evilNow, lost)) return;
            if (lost)
            {
                if (evilNow) tm.RemoveElement(TraitNames.Evil);
                foreach (TraitNames g in before) if (!tm.HasElement(g) && FtrReadd(tm, g)) sFtrUndone++;
            }
            FtrLand(sd, TraitNames.Evil, null, null, "cursed sarcophagus");
        }

        static int sFtrErrors;  // of v0.3.6, used only by the kept released bodies
        static int sXmhDropped;  // of v0.3.6, used only by the kept released bodies
        const BindingFlags kXwgNested = BindingFlags.Public | BindingFlags.NonPublic;
        static string sFtrMissing = "";
        static readonly FieldInfo sFtrMaidRude = typeof(MaidSituation).GetField("IsInappropriate", kInstAll);
        const int kFtrWould = 21960, kFtrNpc = 21961, kFtrHh = 21962, kFtrErr = 21963;
        const int kXwgWould = 21964, kXwgNpc = 21965, kXwgHh = 21966, kXwgErr = 21967;
        const int kXhpWould = 21968, kXhpNpc = 21969, kXhpHh = 21970, kXhpErr = 21971;
        const int kXmhWould = 21972, kXmhNpc = 21973, kXmhHh = 21974, kXmhErr = 21975;
        const int kFtrLanded = 21976, kFtrRemoved = 21977, kFtrBlocked = 21978, kFtrFailed = 21979, kFtrUndone = 21980;

        static void SbwCount(int slot) { PatchCounters()[slot]++; }

        static Type XwgDef(Type outer, string interaction)
        {
            Type t = outer == null ? null : (interaction == null ? outer : outer.GetNestedType(interaction, kXwgNested));
            return t == null ? null : t.GetNestedType("Definition", kXwgNested);
        }

        static void XwgPatch(Type outer, string interaction, Type target, Type hook)
        {
            Type def = XwgDef(outer, interaction);
            if (def == null) { sFtrMissing += outer.Name + "." + (interaction ?? "") + ".Definition "; return; }
            Patch(def, "Test", new Type[] { typeof(Sim), target, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, hook, "TestHook", "TestOrig");
        }

        static void ApplySimbotWater()
        {
            sFtrMissing = "";
            Type[] occult = new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) };
            // forcedtraitroom
            Patch(typeof(OccultFrankenstein), "OnAddition", occult, typeof(FtrBotHook), "AddHook", "AddOrig");
            Patch(typeof(Urnstone), "FinalizeSimDeath", new Type[] { typeof(SimDescription), typeof(Household), typeof(bool) }, typeof(FtrDeathHook), "DeathHook", "DeathOrig");
            Patch(typeof(BuffTraumatizedByTrash), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(FtrTrashHook), "AddHook", "AddOrig");
            Patch(typeof(SarcophagusOfTheKingsCursed), "PostSleepBehavior", new Type[] { typeof(Sim), typeof(float), typeof(bool) }, typeof(FtrCursedHook), "SleepHook", "SleepOrig");
            Patch(typeof(GhostHunter.GhostHunterJob), "CreateAngryGhost", new Type[] { typeof(Vector3), typeof(SimDescription).MakeByRefType() }, typeof(FtrGhostHook), "GhostHook", "GhostOrig");
            Patch(typeof(UnicornCreator), "AddCharacteristics", new Type[] { typeof(SimDescription) }, typeof(FtrUnicornHook), "AddHook", "AddOrig");
            if (sFtrMaidRude == null) sFtrMissing += "MaidSituation.IsInappropriate ";
            else Patch(typeof(MaidSituation.HangAroundBeforeLeaving), "Init", new Type[] { typeof(MaidSituation) }, typeof(FtrMaidHook), "InitHook", "InitOrig");
            // mermaidhydrophobic
            Patch(typeof(OccultMermaid), "OnAddition", occult, typeof(XmhHook), "AddHook", "AddOrig");
            // simbotwatergate: EA's seven trait-only gates
            Type pool = XwgDef(typeof(GetInPool), null);
            if (pool == null) sFtrMissing += "GetInPool.Definition ";
            else Patch(pool, "Test", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(XwgPoolHook), "TestHook", "TestOrig");
            XwgPatch(typeof(DivingBoard), "Dive", typeof(DivingBoard), typeof(XwgDiveHook));
            XwgPatch(typeof(WaterSlide), "Slide", typeof(WaterSlide), typeof(XwgWaterSlideHook));
            XwgPatch(typeof(PoolLadder), "GetInPool", typeof(PoolLadder), typeof(XwgLadderHook));
            XwgPatch(typeof(HotTubBase), "GetIn", typeof(HotTubBase), typeof(XwgHotTubHook));
            XwgPatch(typeof(Sink), "WashHands", typeof(Sink), typeof(XwgSinkHook));
            XwgPatch(typeof(SlippySlide), "WaitToSlide", typeof(SlippySlide), typeof(XwgSlipWaitHook));
            XwgPatch(typeof(SlippySlide), "Slide", typeof(SlippySlide), typeof(XwgSlipHook));
            // simbotwatergate + hydrophobicwaterplay: the three tests with no gate
            XwgPatch(typeof(Sprinkler), "PlayWithSprinkler", typeof(Sprinkler), typeof(XwgSprinklerHook));
            XwgPatch(typeof(Sim), "AutonomousSplashInPuddle", typeof(Sim), typeof(XwgPuddleHook));
            XwgPatch(typeof(SnowWaterFight), "PlayWith", typeof(GameObject), typeof(XwgBalloonHook));
            XwgPatch(typeof(SnowWaterFight), "JoinSnowWaterFight", typeof(SnowWaterFight), typeof(XwgBalloonJoinHook));
            sFtrMissing = sFtrMissing.Trim();
            if (sFtrMissing.Length > 0) AppliedLog().Add("simbotwater: not found: " + sFtrMissing);
        }

        // ---- 1. forcedtraitroom ------------------------------------------------------------------------------------
        static bool FtrOn(SimDescription d) { return SimbotWaterCore.Applies(ShortcutOn("forcedtraitroom"), ShortcutOn("forcedtraitroomhh"), IsPlayerDesc(d)); }

        static ulong[] FtrGuids(TraitNames[] a)
        {
            if (a == null) return null;
            ulong[] r = new ulong[a.Length];
            for (int i = 0; i < a.Length; i++) r[i] = (ulong)a[i];
            return r;
        }

        // The rule's plan for this Sim and trait: the traits to remove (null = cannot land, empty = none).
        static List<ulong> FtrPlan(SimDescription sd, Trait t, TraitNames[] prefer, TraitNames[] keep)
        {
            TraitManager tm = sd.TraitManager;
            List<Trait> list = new List<Trait>(tm.List);
            ulong[] guids = new ulong[list.Count];
            int[] flags = new int[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                Trait x = list[i];
                guids[i] = (ulong)x.Guid;
                flags[i] = (x.IsVisible ? SimbotWaterCore.kVisible : 0)
                    | (x.Guid != t.Guid && TraitManager.DoTraitsConflict(x.Guid, t.Guid) ? SimbotWaterCore.kConflicts : 0);
            }
            // EA's cap test in AddElement
            bool capApplies = sd.IsHuman && t.AgeSpeciesAvailabiltiyFlag != Sims3.SimIFace.CAS.CASAGSAvailabilityFlags.None && !t.IsReward;
            return SimbotWaterCore.Room(guids, flags, tm.HasElement(t.Guid), capApplies, tm.NumTraitsForAge(), FtrGuids(prefer), FtrGuids(keep));
        }

        // The rule: true = the Sim has the trait when this returns. Nothing is removed when the trait cannot land.
        static bool FtrLand(SimDescription sd, TraitNames guid, TraitNames[] prefer, TraitNames[] keep, string site)
        {
            TraitManager tm = sd == null ? null : sd.TraitManager;
            Trait t = TraitManager.GetTraitFromDictionary(guid);
            if (tm == null || t == null || !GameUtils.IsInstalled(t.ProductVersion)) return false;
            if (tm.HasElement(guid)) return true;
            List<ulong> plan = FtrPlan(sd, t, prefer, keep);
            if (plan == null) { SbwCount(kFtrBlocked); return false; }
            bool ok;
            try
            {
                foreach (ulong g in plan) tm.RemoveElement((TraitNames)g);
                ok = tm.AddElement(guid, SimbotWaterCore.HiddenFlag(t.IsHidden));
            }
            catch (Exception)
            {
                // an exception between the removals and the add: put back every removed trait still missing, then let it go on
                foreach (ulong g in plan) { try { if (!tm.HasElement((TraitNames)g)) FtrReadd(tm, (TraitNames)g); } catch (Exception) { SbwCount(kFtrErr); } }
                throw;
            }
            if (!ok)
            {
                // put back what was removed: no trait is lost for a trait that did not land
                foreach (ulong g in plan) FtrReadd(tm, (TraitNames)g);
                SbwCount(kFtrFailed);
                return false;
            }
            int[] c = PatchCounters();
            c[kFtrLanded]++;
            c[kFtrRemoved] += plan.Count;
            c[IsPlayerDesc(sd) ? kFtrHh : kFtrNpc]++;
            ShortcutLog("forcedtraitroom: " + site + ": " + guid + " added" + (plan.Count > 0 ? ", " + plan.Count + " trait(s) removed for it" : ""));
            return true;
        }

        // Switch on for the Sim's scope: the rule; off: the same read-only plan, counted as would when the rule would act
        // (after = EA's method already ran: its add failed when the trait is still missing).
        static bool FtrGo(SimDescription sd, TraitNames guid, TraitNames[] prefer, TraitNames[] keep, string site, bool after)
        {
            if (FtrOn(sd)) return FtrLand(sd, guid, prefer, keep, site);
            TraitManager tm = sd == null ? null : sd.TraitManager;
            Trait t = TraitManager.GetTraitFromDictionary(guid);
            if (tm == null || t == null || !GameUtils.IsInstalled(t.ProductVersion) || tm.HasElement(guid)) return false;
            List<ulong> plan = after ? null : FtrPlan(sd, t, prefer, keep);
            if (after || plan == null || plan.Count > 0) SbwCount(kFtrWould);
            return false;
        }

        static bool FtrReadd(TraitManager tm, TraitNames guid)
        {
            Trait t = TraitManager.GetTraitFromDictionary(guid);
            return t != null && tm.AddElement(guid, SimbotWaterCore.HiddenFlag(t.IsHidden));
        }

        public class FtrBotHook
        {
            public void AddHook(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                try
                {
                    // EA's two blocks start with "has the trait": a trait the rule landed skips EA's random removal
                    if (!fromRestore && simDes != null && simDes.TraitManager != null)
                    {
                        FtrGo(simDes, TraitNames.Brave, null, new TraitNames[] { TraitNames.Hydrophobic }, "SimBot", false);
                        FtrGo(simDes, TraitNames.Hydrophobic, null, new TraitNames[] { TraitNames.Brave }, "SimBot", false);
                    }
                }
                catch (Exception) { SbwCount(kFtrErr); }
                AddOrig(simDes, addOutfit, isReward, fromRestore);
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                try
                {
                    // EA's two blocks start with "has the trait": a trait the rule landed skips EA's random removal
                    if (!fromRestore && simDes != null && simDes.TraitManager != null && FtrOn(simDes))
                    {
                        FtrLand(simDes, TraitNames.Brave, null, new TraitNames[] { TraitNames.Hydrophobic }, "SimBot");
                        FtrLand(simDes, TraitNames.Hydrophobic, null, new TraitNames[] { TraitNames.Brave }, "SimBot");
                    }
                }
                catch (Exception) { sFtrErrors++; }
                AddOrig(simDes, addOutfit, isReward, fromRestore);
            }
            public void AddOrig(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore) { } // receives OccultFrankenstein.OnAddition's original header
        }

        public class FtrDeathHook
        {
            public static void DeathHook(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded)
            {
                try
                {
                    if (deadSim != null && deadSim.TraitManager != null)
                    {
                        if (deadSim.DeathStyle == SimDescription.DeathType.MummyCurse)
                            FtrGo(deadSim, TraitNames.Evil, null, null, "mummy-curse death", false);
                        else if (deadSim.DeathStyle == SimDescription.DeathType.PetOldAgeBad)
                        {
                            FtrGo(deadSim, TraitNames.NoisyPet, null, new TraitNames[] { TraitNames.AggressivePet }, "bad pet death", false);
                            FtrGo(deadSim, TraitNames.AggressivePet, null, new TraitNames[] { TraitNames.NoisyPet }, "bad pet death", false);
                        }
                    }
                }
                catch (Exception) { SbwCount(kFtrErr); }
                DeathOrig(deadSim, originalHousehold, requestSocialWorkerIfNeeded);
            }

            // DeathHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void DeathHook_v036(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded)
            {
                try
                {
                    if (deadSim != null && deadSim.TraitManager != null && FtrOn(deadSim))
                    {
                        if (deadSim.DeathStyle == SimDescription.DeathType.MummyCurse)
                            FtrLand(deadSim, TraitNames.Evil, null, null, "mummy-curse death");
                        else if (deadSim.DeathStyle == SimDescription.DeathType.PetOldAgeBad)
                        {
                            FtrLand(deadSim, TraitNames.NoisyPet, null, new TraitNames[] { TraitNames.AggressivePet }, "bad pet death");
                            FtrLand(deadSim, TraitNames.AggressivePet, null, new TraitNames[] { TraitNames.NoisyPet }, "bad pet death");
                        }
                    }
                }
                catch (Exception) { sFtrErrors++; }
                DeathOrig(deadSim, originalHousehold, requestSocialWorkerIfNeeded);
            }
            public static void DeathOrig(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded) { } // receives Urnstone.FinalizeSimDeath's original header
        }

        // EA's buff swaps one trait for Neat and its OnRemoval swaps back (TraitRemoved). true = handled, EA's method is
        // skipped. A Sim with Neat, or with room and no conflict, keeps EA's method.
        static bool FtrTrash(BuffManager bm, BuffInstance bi)
        {
            BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash inst = bi as BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash;
            Sim actor = bm == null ? null : bm.Actor;
            SimDescription sd = actor == null ? null : actor.SimDescription;
            TraitManager tm = sd == null ? null : sd.TraitManager;
            Trait neat = TraitManager.GetTraitFromDictionary(TraitNames.Neat);
            if (inst == null || tm == null || neat == null || tm.HasElement(TraitNames.Neat)) return false;
            List<ulong> plan = FtrPlan(sd, neat, null, null);  // read-only, the same on and off
            if (plan != null && plan.Count == 0) return false;
            if (!FtrOn(sd)) { SbwCount(kFtrWould); return false; }  // EA's method: a random removal, or Neat refused by a conflict
            // no plan, or more than the one trait TraitRemoved can hold: the Sim keeps its traits (EA would remove a
            // random one of any kind here)
            if (plan == null || plan.Count != 1) { inst.TraitRemoved = TraitNames.Neat; SbwCount(kFtrBlocked); return true; }  // Neat: EA's mark for "nothing to undo"
            TraitNames gone = (TraitNames)plan[0];
            tm.RemoveElement(gone);
            if (tm.AddElement(TraitNames.Neat))
            {
                inst.TraitRemoved = gone;
                int[] c = PatchCounters();
                c[kFtrLanded]++;
                c[kFtrRemoved]++;
                c[IsPlayerDesc(sd) ? kFtrHh : kFtrNpc]++;
                ShortcutLog("forcedtraitroom: Traumatized by Trash: Neat for " + gone + " until the buff ends");
            }
            else { FtrReadd(tm, gone); inst.TraitRemoved = TraitNames.Neat; SbwCount(kFtrFailed); }
            return true;
        }

        public class FtrTrashHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                bool done = false;
                try { done = FtrTrash(bm, bi); } catch (Exception) { SbwCount(kFtrErr); }
                if (!done) AddOrig(bm, bi, travelReaddition);
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                bool done = false;
                try { done = FtrTrash(bm, bi); } catch (Exception) { sFtrErrors++; }
                if (!done) AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffTraumatizedByTrash.OnAddition's original header
        }

        // After EA's cursed sleep: when its "give Evil" branch ran, the Sim's traits go back to the snapshot and the
        // rule gives Evil. Switch off: the same read-only test counts would.
        static void FtrCursedAfter(SimDescription sd, List<TraitNames> before, bool evilBefore, bool on)
        {
            TraitManager tm = sd.TraitManager;
            bool lost = false;
            foreach (TraitNames g in before) if (!tm.HasElement(g)) { lost = true; break; }
            bool evilNow = tm.HasElement(TraitNames.Evil);
            if (!SimbotWaterCore.EvilBranchRan(evilBefore, evilNow, lost)) return;
            if (!on) { SbwCount(kFtrWould); return; }
            if (lost)
            {
                if (evilNow) tm.RemoveElement(TraitNames.Evil);
                foreach (TraitNames g in before) if (!tm.HasElement(g) && FtrReadd(tm, g)) SbwCount(kFtrUndone);
            }
            FtrLand(sd, TraitNames.Evil, null, null, "cursed sarcophagus");
        }

        public class FtrCursedHook
        {
            public void SleepHook(Sim Actor, float minutesSlept, bool fromCleanup)
            {
                SimDescription sd = null;
                List<TraitNames> before = null;
                bool evilBefore = false, on = false;
                try
                {
                    sd = Actor == null ? null : Actor.SimDescription;
                    if (sd != null && sd.TraitManager != null)
                    {
                        on = FtrOn(sd);  // the snapshot is taken in both arms (read-only, once per cursed sleep)
                        before = new List<TraitNames>();
                        foreach (Trait t in sd.TraitManager.List) before.Add(t.Guid);
                        evilBefore = sd.TraitManager.HasElement(TraitNames.Evil);
                    }
                }
                catch (Exception) { SbwCount(kFtrErr); before = null; }
                SleepOrig(Actor, minutesSlept, fromCleanup);
                try { if (before != null) FtrCursedAfter(sd, before, evilBefore, on); } catch (Exception) { SbwCount(kFtrErr); }
            }

            // SleepHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void SleepHook_v036(Sim Actor, float minutesSlept, bool fromCleanup)
            {
                SimDescription sd = null;
                List<TraitNames> before = null;
                bool evilBefore = false;
                try
                {
                    sd = Actor == null ? null : Actor.SimDescription;
                    if (sd != null && sd.TraitManager != null && FtrOn(sd))
                    {
                        before = new List<TraitNames>();
                        foreach (Trait t in sd.TraitManager.List) before.Add(t.Guid);
                        evilBefore = sd.TraitManager.HasElement(TraitNames.Evil);
                    }
                }
                catch (Exception) { sFtrErrors++; before = null; }
                SleepOrig(Actor, minutesSlept, fromCleanup);
                try { if (before != null) FtrCursedAfter(sd, before, evilBefore); } catch (Exception) { sFtrErrors++; }
            }
            public void SleepOrig(Sim Actor, float minutesSlept, bool fromCleanup) { } // receives SarcophagusOfTheKingsCursed.PostSleepBehavior's original header
        }

        public class FtrGhostHook
        {
            public bool GhostHook(Vector3 position, out SimDescription ghost)
            {
                bool r = GhostOrig(position, out ghost);
                try
                {
                    // EA: AddHiddenElement(Hydrophobic / AntiTV), refused because both are visible traits
                    if (r && ghost != null && ghost.TraitManager != null)
                    {
                        if (ghost.DeathStyle == SimDescription.DeathType.Drown) FtrGo(ghost, TraitNames.Hydrophobic, null, null, "angry ghost", true);
                        else if (ghost.DeathStyle == SimDescription.DeathType.Electrocution) FtrGo(ghost, TraitNames.AntiTV, null, null, "angry ghost", true);
                    }
                }
                catch (Exception) { SbwCount(kFtrErr); }
                return r;
            }

            // GhostHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool GhostHook_v036(Vector3 position, out SimDescription ghost)
            {
                bool r = GhostOrig(position, out ghost);
                try
                {
                    // EA: AddHiddenElement(Hydrophobic / AntiTV), refused because both are visible traits
                    if (r && ghost != null && ghost.TraitManager != null && FtrOn(ghost))
                    {
                        if (ghost.DeathStyle == SimDescription.DeathType.Drown) FtrLand(ghost, TraitNames.Hydrophobic, null, null, "angry ghost");
                        else if (ghost.DeathStyle == SimDescription.DeathType.Electrocution) FtrLand(ghost, TraitNames.AntiTV, null, null, "angry ghost");
                    }
                }
                catch (Exception) { sFtrErrors++; }
                return r;
            }
            public bool GhostOrig(Vector3 position, out SimDescription ghost) { ghost = null; return false; } // receives GhostHunterJob.CreateAngryGhost's original header
        }

        public class FtrUnicornHook
        {
            public void AddHook(SimDescription pet)
            {
                AddOrig(pet);
                // EA adds 0-2 random traits first; NervousPet among them refuses BravePet
                try { if (pet != null && pet.TraitManager != null) FtrGo(pet, TraitNames.BravePet, null, null, "wild unicorn", true); }
                catch (Exception) { SbwCount(kFtrErr); }
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(SimDescription pet)
            {
                AddOrig(pet);
                // EA adds 0-2 random traits first; NervousPet among them refuses BravePet
                try { if (pet != null && pet.TraitManager != null && FtrOn(pet)) FtrLand(pet, TraitNames.BravePet, null, null, "wild unicorn"); }
                catch (Exception) { sFtrErrors++; }
            }
            public void AddOrig(SimDescription pet) { } // receives UnicornCreator.AddCharacteristics's original header
        }

        public class FtrMaidHook
        {
            public void InitHook(MaidSituation parent)
            {
                try
                {
                    // EA adds Inappropriate to a maid whose traits Service.SetRandomTraits filled to the cap
                    Sim maid = parent == null ? null : parent.Worker;
                    SimDescription sd = maid == null ? null : maid.SimDescription;
                    if (sd != null && (bool)sFtrMaidRude.GetValue(parent))
                        FtrGo(sd, TraitNames.Inappropriate, null, new TraitNames[] { TraitNames.Neat, TraitNames.Brave }, "inappropriate maid", false);
                }
                catch (Exception) { SbwCount(kFtrErr); }
                InitOrig(parent);
            }

            // InitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void InitHook_v036(MaidSituation parent)
            {
                try
                {
                    // EA adds Inappropriate to a maid whose traits Service.SetRandomTraits filled to the cap
                    Sim maid = parent == null ? null : parent.Worker;
                    SimDescription sd = maid == null ? null : maid.SimDescription;
                    if (sd != null && (bool)sFtrMaidRude.GetValue(parent) && FtrOn(sd))
                        FtrLand(sd, TraitNames.Inappropriate, null, new TraitNames[] { TraitNames.Neat, TraitNames.Brave }, "inappropriate maid");
                }
                catch (Exception) { sFtrErrors++; }
                InitOrig(parent);
            }
            public void InitOrig(MaidSituation parent) { } // receives MaidSituation.HangAroundBeforeLeaving.Init's original header
        }

        // ---- 2. simbotwatergate, 3. hydrophobicwaterplay -----------------------------------------------------------
        // true = refuse EA's pass. play: one of the three tests that also get the Hydrophobic gate.
        static bool XwgRefuse(Sim a, bool autonomous, bool play)
        {
            try
            {
                if (!autonomous || a == null) return false;
                SimDescription d = a.SimDescription;
                if (d == null) return false;
                bool bot = d.IsFrankenstein, hydro = play && a.HasTrait(TraitNames.Hydrophobic);
                if (!bot && !hydro) return false;
                bool player = IsPlayerSim(a);
                bool botOn = SimbotWaterCore.Applies(ShortcutOn("simbotwatergate"), ShortcutOn("simbotwatergatehh"), player);
                bool hydroOn = SimbotWaterCore.Applies(ShortcutOn("hydrophobicwaterplay"), ShortcutOn("hydrophobicwaterplayhh"), player);
                int k = SimbotWaterCore.Gate(true, bot, hydro, botOn, hydroOn);
                if (k == 1) SbwCount(player ? kXwgHh : kXwgNpc);
                else if (k == 2) SbwCount(player ? kXhpHh : kXhpNpc);
                else if (bot && !botOn) SbwCount(kXwgWould);  // EA's pass kept for a SimBot
                else if (hydro && !hydroOn) SbwCount(kXhpWould);  // EA's pass kept for a Hydrophobic Sim
                return k != 0;
            }
            catch (Exception) { SbwCount(play ? kXhpErr : kXwgErr); return false; }
        }

        public class XwgPoolHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                InteractionTestResult r = TestOrig(ref parameters, ref greyedOutTooltipCallback);
                if (r == InteractionTestResult.Pass && XwgRefuse(parameters.Actor as Sim, parameters.Autonomous, false)) return InteractionTestResult.GenericFail;
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.GenericFail; } // receives GetInPool.Definition.Test's original header
        }

        public class XwgDiveHook
        {
            public bool TestHook(Sim a, DivingBoard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, DivingBoard target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives DivingBoard.Dive.Definition.Test's original header
        }

        public class XwgWaterSlideHook
        {
            public bool TestHook(Sim a, WaterSlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, WaterSlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives WaterSlide.Slide.Definition.Test's original header
        }

        public class XwgLadderHook
        {
            public bool TestHook(Sim a, PoolLadder target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, PoolLadder target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives PoolLadder.GetInPool.Definition.Test's original header
        }

        public class XwgHotTubHook
        {
            public bool TestHook(Sim a, HotTubBase target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, HotTubBase target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives HotTubBase.GetIn.Definition.Test's original header
        }

        public class XwgSinkHook
        {
            public bool TestHook(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sink.WashHands.Definition.Test's original header
        }

        public class XwgSlipWaitHook
        {
            public bool TestHook(Sim a, SlippySlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, SlippySlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SlippySlide.WaitToSlide.Definition.Test's original header
        }

        public class XwgSlipHook
        {
            public bool TestHook(Sim a, SlippySlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, false); }
            public bool TestOrig(Sim a, SlippySlide target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SlippySlide.Slide.Definition.Test's original header
        }

        public class XwgSprinklerHook
        {
            public bool TestHook(Sim a, Sprinkler target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, true); }
            public bool TestOrig(Sim a, Sprinkler target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sprinkler.PlayWithSprinkler.Definition.Test's original header
        }

        public class XwgPuddleHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && !XwgRefuse(a, isAutonomous, true); }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sim.AutonomousSplashInPuddle.Definition.Test's original header
        }

        // SnowWaterFight is one object for water balloons, snowballs and dew: only the water balloon fight is gated
        public class XwgBalloonHook
        {
            public bool TestHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                bool water = false;
                try
                {
                    SnowWaterFight.PlayWith.Definition def = (object)this as SnowWaterFight.PlayWith.Definition;  // the hook runs on EA's object
                    water = def != null && def.FightType == SnowWaterFight.BallFightType.Waterballoon;
                }
                catch (Exception) { SbwCount(kXhpErr); }
                return !(water && XwgRefuse(a, isAutonomous, true));
            }
            public bool TestOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SnowWaterFight.PlayWith.Definition.Test's original header
        }

        public class XwgBalloonJoinHook
        {
            public bool TestHook(Sim a, SnowWaterFight target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                return !(target != null && target.CurrBallFightType == SnowWaterFight.BallFightType.Waterballoon && XwgRefuse(a, isAutonomous, true));
            }
            public bool TestOrig(Sim a, SnowWaterFight target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SnowWaterFight.JoinSnowWaterFight.Definition.Test's original header
        }

        // ---- 4. mermaidhydrophobic ---------------------------------------------------------------------------------
        public class XmhHook
        {
            public void AddHook(SimDescription simDesc, bool addOutfit, bool isReward, bool fromRestore)
            {
                bool before = true;
                try { before = simDesc == null || simDesc.TraitManager == null || simDesc.TraitManager.HasElement(TraitNames.MermaidHiddenTrait); } catch (Exception) { SbwCount(kXmhErr); }
                AddOrig(simDesc, addOutfit, isReward, fromRestore);
                try
                {
                    if (before || !GameUtils.IsInstalled(ProductVersion.EP10)) return;
                    TraitManager tm = simDesc.TraitManager;
                    if (!SimbotWaterCore.MermaidDrops(fromRestore, before, tm.HasElement(TraitNames.Hydrophobic))) return;
                    bool player = IsPlayerDesc(simDesc);
                    if (!SimbotWaterCore.Applies(ShortcutOn("mermaidhydrophobic"), ShortcutOn("mermaidhydrophobichh"), player)) { SbwCount(kXmhWould); return; }
                    simDesc.RemoveTrait(TraitManager.GetTraitFromDictionary(TraitNames.Hydrophobic));
                    SbwCount(player ? kXmhHh : kXmhNpc);
                    ShortcutLog("mermaidhydrophobic: a new mermaid lost Hydrophobic");
                }
                catch (Exception) { SbwCount(kXmhErr); }
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(SimDescription simDesc, bool addOutfit, bool isReward, bool fromRestore)
            {
                bool before = true;
                try { before = simDesc == null || simDesc.TraitManager == null || simDesc.TraitManager.HasElement(TraitNames.MermaidHiddenTrait); } catch (Exception) { sFtrErrors++; }
                AddOrig(simDesc, addOutfit, isReward, fromRestore);
                try
                {
                    if (before || !GameUtils.IsInstalled(ProductVersion.EP10)) return;
                    TraitManager tm = simDesc.TraitManager;
                    if (!SimbotWaterCore.MermaidDrops(fromRestore, before, tm.HasElement(TraitNames.Hydrophobic))) return;
                    if (!SimbotWaterCore.Applies(ShortcutOn("mermaidhydrophobic"), ShortcutOn("mermaidhydrophobichh"), IsPlayerDesc(simDesc))) return;
                    simDesc.RemoveTrait(TraitManager.GetTraitFromDictionary(TraitNames.Hydrophobic));
                    sXmhDropped++;
                    ShortcutLog("mermaidhydrophobic: a new mermaid lost Hydrophobic");
                }
                catch (Exception) { sFtrErrors++; }
            }
            public void AddOrig(SimDescription simDesc, bool addOutfit, bool isReward, bool fromRestore) { } // receives OccultMermaid.OnAddition's original header
        }

        // ---- check (tools/harness/repros.json simbotwater-check) ---------------------------------------------------
        // "status": one line. forced-landed: forced traits the rule added; forced-removed: traits it removed for them;
        // forced-blocked: no plan (a hidden or reward trait conflicts, or no visible trait to give up), nothing changed;
        // forced-failed: EA's add still refused, the removed traits were put back; cursed-undone: traits put back after
        // EA's cursed-sleep removal. gate-simbot / gate-hydrophobic: autonomous tests refused (a test runs many times).
        // mermaid-dropped: new mermaids that lost Hydrophobic.
        // "result-<switch>" (forcedtraitroom, simbotwatergate, hydrophobicwaterplay, mermaidhydrophobic): one line with the
        // switch's would / fixed / errors counters, also written to ts3native.log (queue logRequire).
        public static string SimbotWaterCheck(string op)
        {
            int[] k = PatchCounters();
            if (op != null && op.StartsWith("result-"))
            {
                string sw = op.Substring(7);
                int b = sw == "forcedtraitroom" ? kFtrWould : sw == "simbotwatergate" ? kXwgWould : sw == "hydrophobicwaterplay" ? kXhpWould : sw == "mermaidhydrophobic" ? kXmhWould : -1;
                if (b < 0) return "simbotwater result-<forcedtraitroom|simbotwatergate|hydrophobicwaterplay|mermaidhydrophobic>";
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + b + "=" + k[b] + ", fixed " + (b + 1) + "=" + k[b + 1]
                    + ", fixed hh " + (b + 2) + "=" + k[b + 2] + ", errors " + (b + 3) + "=" + k[b + 3]
                    + (b == kFtrWould ? ", landed " + kFtrLanded + "=" + k[kFtrLanded] + ", removed " + kFtrRemoved + "=" + k[kFtrRemoved] + ", blocked " + kFtrBlocked + "=" + k[kFtrBlocked]
                        + ", failed " + kFtrFailed + "=" + k[kFtrFailed] + ", undone " + kFtrUndone + "=" + k[kFtrUndone] : "");
                DiagLine(line);
                return line;
            }
            if (op != "status") return "simbotwater <status|result-<switch>>";
            Type[] hooks = { typeof(FtrBotHook), typeof(FtrDeathHook), typeof(FtrTrashHook), typeof(FtrCursedHook), typeof(FtrGhostHook), typeof(FtrUnicornHook), typeof(FtrMaidHook), typeof(XmhHook),
                typeof(XwgPoolHook), typeof(XwgDiveHook), typeof(XwgWaterSlideHook), typeof(XwgLadderHook), typeof(XwgHotTubHook), typeof(XwgSinkHook), typeof(XwgSlipWaitHook), typeof(XwgSlipHook),
                typeof(XwgSprinklerHook), typeof(XwgPuddleHook), typeof(XwgBalloonHook), typeof(XwgBalloonJoinHook) };
            int n = 0;
            foreach (Type h in hooks) n += EpSwapCount(h);
            return "simbotwater: status forced-landed=" + k[kFtrLanded] + " forced-removed=" + k[kFtrRemoved] + " forced-blocked=" + k[kFtrBlocked] + " forced-failed=" + k[kFtrFailed]
                + " cursed-undone=" + k[kFtrUndone] + " gate-simbot=" + (k[kXwgNpc] + k[kXwgHh]) + " gate-hydrophobic=" + (k[kXhpNpc] + k[kXhpHh]) + " mermaid-dropped=" + (k[kXmhNpc] + k[kXmhHh])
                + " errors=" + (k[kFtrErr] + k[kXwgErr] + k[kXhpErr] + k[kXmhErr])
                + " hooks=" + n + "/" + hooks.Length
                + " switches=" + XwgSw("forcedtraitroom") + XwgSw("simbotwatergate") + XwgSw("hydrophobicwaterplay") + XwgSw("mermaidhydrophobic")
                + (sFtrMissing.Length > 0 ? " not-found=" + sFtrMissing.Replace(' ', ',') : "");
        }

        static string XwgSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }
    }
}
