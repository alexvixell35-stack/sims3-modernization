using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Trait audit fixes (docs/2021). Twelve EA defects of the trait code, each behind a base switch (default on, never a
    // household, selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix restores EA's own path) that widens it to those Sims.
    // simler90's core has the same code in all twelve places [verified, decompiled; fix 12's wish function is in the
    // objects DLL, not compared]. Rules: TraitAuditCore.cs,
    // tools/selftest/traitaudit. Counters 21840-21879 (fixes-21840): fix n (1-12 below) has would 21840+3(n-1) (the bug case
    // seen while its switch does not apply: EA's code ran), fixed 21841+3(n-1), errors 21842+3(n-1); extra 21876 temp
    // re-add failed, 21877 CAS keep skipped, 21878 effectiveness entries the pass added, 21879 ticket events deduped.
    // The world-load snapshot (sims / commodity-empty / commodity-expected) and clueless-running stay statics.
    // TraitAuditCheck "result" logs one line per fix; "pass" runs the passes of fixes 1, 6 and 11 now (forced repros).
    //
    // 1. traitcommodityload / traitcommodityloadhh [verified, decompiled; effect in game inferred]
    //    TraitManager.mAutonomousCommodities and mAvoidedCommodities are [Persistable(false)]. AddElement fills them,
    //    RemoveElement takes entries out, the copy constructor copies them; Fixup does not rebuild them. After a load
    //    every Sim has two empty lists, so SocialComponent.CalculateDesiredSocialCommodity gets no trait commodity and
    //    SocialScore's IsAvoidedCommodity is always false. Fix: at world load (and again 5 sim-minutes later, and within
    //    5 sim-minutes of a change of one of the two switches) each SimDescription's lists that lost entries are cleared and refilled from its
    //    traits the way AddElement fills them (the dictionary trait's two arrays, Undefined skipped, duplicates kept).
    //    A list that holds everything its traits name is left alone, so the pass is idempotent.
    // 2. traitneuroticstale / traitneuroticstalehh [verified, decompiled]
    //    TraitFunctions.CheckForNeuroticAnxiety starts its DeleteOnReset alarm only while Sim.NeuroticCheckHandle is the
    //    invalid handle, and only the three alarm callbacks (and Dispose) clear the handle. AlarmManager.OnReset drops the
    //    timer when the Sim is reset inside the delay; the handle stays, it is a saved field, and the Sim never gets
    //    Feeling Anxious from a sink, stove or fireplace again. Fix: before EA's method, a handle with no timer in
    //    AlarmManager.Global (a Sim's alarms are always there) is set back to the invalid handle.
    // 3. traitmarkerinherit / traitmarkerinherithh [verified, decompiled; that each trait is hidden in XML: inferred from
    //    its AddHiddenElement / AddElement(hidden: true) call sites]
    //    Genetics.AssignTraits copies every hidden trait of both parents to the newborn unless it is in
    //    kHiddenTraitsToNotInherit, a list that ends with the Mermaid trait. Later one-Sim markers are missing, so a child
    //    is born with the parent's Kraken cooldown, dream pod use, mascot uniform right and so on, for life. The array is
    //    global and the fix is per baby, so it is not extended: after EA's method the markers below that the newborn
    //    gained in it are removed. The newborn has no household yet; its parents decide the scope.
    // 4. traitoppositeself / traitoppositeselfhh [verified, decompiled]
    //    TraitManager.GetDictionaryConflictingTraits(TraitNames) excludes the trait with a reference test against a
    //    clone, so every trait with set numbers is in its own conflict list. MakeOpposite (clone drone) and
    //    MakeOppositeDuringGameplay (the OppositeTraits reward) pick from that list: the "opposite" can be the trait
    //    itself, which is removed, added again and counted as a change. BuffTemporaryTrait tests the guid. Fix: EA's two
    //    methods in EA's order, picking from the list without the trait's own guid. GetDictionaryConflictingTraits is not
    //    changed (CAS reads it).
    // 5. traittempswap / traittempswaphh [verified, decompiled; that no trait has guid 0 (TraitNames.Unknown): inferred]
    //    BuffTemporaryTrait (reward TemporaryTrait) swaps traits with TraitManager.RemoveElement / AddElement only.
    //    SimDescription.AddTrait's AddTraitEffects, AddEffectiveness and IdleManager.NotifyTraitAdded never run for the
    //    new trait, the removed traits keep theirs, GetRandomVisibleElement's null is not tested, and OnRemoval's
    //    AddElement fails silently when the Sim gained a conflicting trait or reached its trait cap during the buff: the
    //    old trait is lost. Fix: EA's two methods in EA's order with SimDescription.RemoveTrait / AddTrait(t, false,
    //    false). A swap the fix made is marked with TraitNames.Unknown as the first TraitsRemoved entry (a saved list;
    //    EA's AddElement answers false for it). Only a marked instance is ended the fix's way, and it is ended that way
    //    whatever the switches say then: the end has to undo what the swap did. An unmarked instance (EA's swap) gets
    //    EA's OnRemoval. A trait that cannot come back is counted and logged; no Sim is pushed over its trait cap.
    // 6. traitcasrebind / traitcasrebindhh [verified, decompiled]
    //    SimDescriptionCore.Set does TraitManager = new TraitManager(sdCore.TraitManager) and the copy constructor copies
    //    mSimDescription. CASLogic.SaveSimToWorld calls mSimDescEditExisting.Set(mCurrentSimData), so after every
    //    accepted CAS edit of an existing Sim (dresser, mirror, stylist, Edit in CAS) the Sim's trait manager points at
    //    the discarded CAS copy until the next load, travel or age-up: Actor is null, so trait rewards change the dead
    //    copy and a gained trait sends no event and starts no listener. Fix: after EA's Set a SimDescription whose
    //    manager is bound to another object gets TraitManager.SetSimDescription(this) (what EA's copy constructor of
    //    SimDescription and AgingManager do). The pass of fix 1 also rebinds every SimDescription found bound elsewhere.
    // 7. traitcaskeep / traitcaskeephh [verified, decompiled; UI.dll read for the caller]
    //    CASLogic.ExecuteSetTraits calls TraitManager.RemoveAllNonOccultTraitsForCAS, which keeps only
    //    kOccultTraitsToKeepWhenClearIdentity (Vampire, Unicorn), then adds the visible traits the UI passed. Opening
    //    the trait picker of an existing Sim (Cancel too) or Randomize drops every other hidden trait (Witch, Fairy,
    //    Werewolf, Genie, career markers) and every lifetime reward trait, and the accept writes that to the real Sim.
    //    Fix: only while CAS edits an existing Sim (CASLogic.mSimDescEditExisting set) and for the manager of CAS's
    //    current Sim: the hidden and reward traits are listed before EA's method and each one missing after it is added
    //    again the way EA adds its kept ones (AddElement, hidden for hidden traits; a reward trait goes to RewardTraits
    //    in AddElement). AddElement skips one that conflicts or is not installed. A new Sim in CAS keeps EA's behaviour.
    // 8. traithatesjump / traithatesjumphh [verified, decompiled]
    //    TraitManager.AddTraitSkillGainModifiers adds 1 - HatesJumpingSkillMultiplier (0.4) to the Jumping gain modifier
    //    for HatesJumpingPet; Jumping.OnSkillAddition subtracts the same amount, and the sibling LazyHorse subtracts on
    //    both paths. A horse that gets the trait through the trait path (SimDescription.AddTrait, or the first load of
    //    a Sim with no modifier table, SkillManager.OnLoadFixup) learns jumping x1.4, not x0.6.
    //    RemoveTraitSkillGainModifiers subtracts the amount, the mirror of the wrong add. Fix: after EA's add the
    //    amount is subtracted twice (net -0.4). After EA's removal it is added twice (net +0.4) only when the modifier
    //    before the removal was negative: a share EA's own add left (zero or positive) is undone by EA's removal
    //    alone, so a horse from before the fix ends at the same value as without it. The skill path is not touched.
    // 9. traitcluelesspet / traitcluelesspethh [verified, decompiled]
    //    Sim.AddTraitAlarms starts three idle chains (AbsentMinded, NervousPet, CluelessPet) when the Sim object is
    //    made; AddTraitEffects starts only the first two when the trait is gained in play. A pet that gains CluelessPet
    //    has no blank-stare idle until its Sim object is rebuilt. Fix: after EA's AddTraitEffects, for CluelessPet and
    //    a live Sim, Sim.CluelessPetAlarm (EA's own start) unless one of the Sim's alarms already calls
    //    CluelessPetDelegate (a chain left from an earlier hold of the trait ends only at its next tick).
    // 10. traitdelusional / traitdelusionalhh [verified, decompiled]
    //    BuffDelusional (the Unstable trait's buff) adds its temporary traits with AddRandomTrait(n, true), which is
    //    SimDescription.AddTrait with the trait effects, and ends with TraitManager.RemoveElement, which leaves them:
    //    skill gain modifiers, the trait motive, the social effectiveness flags. The stored traits never lost theirs
    //    (RemoveElement at the start, AddElement at the end). Fix: before EA's OnRemoval, each visible trait that is
    //    not in the stored list leaves through SimDescription.RemoveTrait; EA's method then does the rest as before.
    //    Not fixed: a temporary trait that is also a stored one (AddRandomTrait picked a trait just removed).
    // 11. traitsocialeff / traitsocialeffhh [verified, decompiled; the buff lists are XML: inferred]
    //    SocialComponent.IncreasedEffectiveness / ReducedEffectiveness are saved lists used as sets. A removal by
    //    BachelorParty, ReputationStatistics, a buff or TraitManager.RemoveEffectiveness takes out the entry a trait
    //    of the Sim still needs, and only the SocialComponent constructor fills the lists from the traits. Fix: after
    //    EA's two Remove methods an entry that a trait of the Sim still lists (the trait leaving in
    //    TraitManager.RemoveEffectiveness not counted) is added again with EA's Add method. The pass of fix 1 also
    //    calls EA's TraitManager.UpdateEffectiveness for every live Sim: it only adds missing trait entries.
    // 12. traitfestivaltickets / traitfestivalticketshh [verified, decompiled; that travel and library placement go
    //    through Inventory.ImportContent, and that no play path makes a new ticket object outside live mode: inferred]
    //    FestivalTicket.ItemComp_OnAddToInventoryEvent (Sims3GameplayObjects) runs on every Inventory.AddInternal of
    //    the ticket object. It multiplies NumTickets by FestivalFrequenterTicketMultiplier (2) for a Sim with the
    //    Festival Frequenter reward trait, sends kCollectedFestivalTickets and merges the other stacks into the added
    //    one. A stack that is moved to another Sim, or added again by Inventory.ImportContent, is doubled again and
    //    counted by the ticket wishes again (CollectedFestivalTicketsFeedbackFunction adds NumTickets), and
    //    EasterEgg sends the event a second time after its TryToAdd, when the object already holds the whole stack.
    //    Fix: a runtime table of the ticket objects that were handled once (filled at world load; nothing is saved).
    //    A known object, and any add outside live mode or during travel, gets only EA's merge: no multiplier, no
    //    event. A new object in live mode gets EA's method. A hook on the feedback function counts a ticket object
    //    once per wish node. An inventory whose owner is not a Sim keeps EA's method.
    public static partial class Fixes
    {
        static readonly FieldInfo sTaDesired = typeof(TraitManager).GetField("mAutonomousCommodities", kInstAll);
        static readonly FieldInfo sTaAvoided = typeof(TraitManager).GetField("mAvoidedCommodities", kInstAll);
        static readonly FieldInfo sTaTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly FieldInfo sTaSwapSim = typeof(BuffTemporaryTrait.BuffInstanceTemporaryTrait).GetField("mTargetSim", kInstAll);
        static readonly FieldInfo sTaCasOne = typeof(CASLogic).GetField("sSingleton", kStaticAll);
        static readonly FieldInfo sTaCasExisting = typeof(CASLogic).GetField("mSimDescEditExisting", kInstAll);
        static readonly FieldInfo sTaCasCurrent = typeof(CASLogic).GetField("mCurrentSimData", kInstAll);
        static readonly FieldInfo sTaAlarmIndex = typeof(AlarmManager).GetField("mGameObjectIndex", kInstAll);
        static readonly Type sTaTimerType = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sTaTimerCall = sTaTimerType == null ? null : sTaTimerType.GetField("CallBack", kInstAll);
        static readonly FieldInfo sTaScSim = typeof(SocialComponent).GetField("mSim", kInstAll);
        static readonly FieldInfo sTaScInc = typeof(SocialComponent).GetField("IncreasedEffectiveness", kInstAll);
        static readonly FieldInfo sTaScRed = typeof(SocialComponent).GetField("ReducedEffectiveness", kInstAll);
        static ulong sTaEffLeaving;  // the trait TraitManager.RemoveEffectiveness is taking out right now, 0 = none
        static int sTaCluelessRunning;
        // FestivalTicket is internal to Sims3GameplayObjects
        static readonly Type sTaTicketType = typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.FestivalTicket");
        static readonly Dictionary<ulong, Sims3.Gameplay.Interfaces.IGameObject> sTaTickets = new Dictionary<ulong, Sims3.Gameplay.Interfaces.IGameObject>();  // ticket objects handled once (runtime only)
        static readonly Dictionary<Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode, List<ulong>> sTaTicketNodes = new Dictionary<Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode, List<ulong>>();  // ticket ids a wish node counted
        static string sTaMissing = "";
        static int sTaSims = -1, sTaEmpty, sTaExpected, sTaMask = -1, sTaGen;

        // Counter slots (docs/registry.md, fixes-21840). Fix numbers as in the comment above.
        const int kTaBase = 21840, kTaSwapLost = 21876, kTaCasSkipped = 21877, kTaEffRestored = 21878, kTaTicketDeduped = 21879;
        const int kTaCommodity = 1, kTaNeurotic = 2, kTaMarker = 3, kTaOpposite = 4, kTaSwap = 5, kTaRebindN = 6, kTaCasKeep = 7, kTaJumpN = 8,
            kTaCluelessN = 9, kTaDelusionalN = 10, kTaEff = 11, kTaTickets = 12;
        static readonly string[] kTaSwitches = { "traitcommodityload", "traitneuroticstale", "traitmarkerinherit", "traitoppositeself", "traittempswap",
            "traitcasrebind", "traitcaskeep", "traithatesjump", "traitcluelesspet", "traitdelusional", "traitsocialeff", "traitfestivaltickets" };
        static int TaWouldSlot(int fix) { return kTaBase + 3 * (fix - 1); }
        static int TaFixedSlot(int fix) { return kTaBase + 3 * (fix - 1) + 1; }
        static int TaErrSlot(int fix) { return kTaBase + 3 * (fix - 1) + 2; }
        static void TaWould(int fix, int n) { PatchCounters()[TaWouldSlot(fix)] += n; }
        static void TaFixed(int fix, int n) { PatchCounters()[TaFixedSlot(fix)] += n; }
        static void TaErr(int fix) { PatchCounters()[TaErrSlot(fix)]++; }
        static int TaGet(int slot) { return PatchCounters()[slot]; }
        // TaOn, and when it is false the bug case was seen with the switch off (or the Sim out of its scope): would counted.
        static bool TaGate(int fix, string name, string nameHh, bool player, int cases)
        {
            if (TaOn(name, nameHh, player)) return true;
            TaWould(fix, cases);
            return false;
        }

        // One-Sim state markers added hidden by later packs. Not here: RobotHiddenTrait (bots have no children) and
        // RecentlyGotUniversityOpportunity (added visible, docs/2021 "Not built").
        static readonly TraitNames[] kTaMarkers =
        {
            TraitNames.KrakenCooldownHiddenTrait, TraitNames.DreamPodHiddenTrait, TraitNames.TimeTravelerHiddenTrait,
            TraitNames.DescendantHiddenTrait, TraitNames.JuniorMascotHiddenTrait, TraitNames.DaycareProblemChildHiddenTrait,
            TraitNames.RobotModeOnHiddenTrait, TraitNames.BotHappyModeHiddenTrait, TraitNames.BotSadModeHiddenTrait,
            TraitNames.BotAngryModeHiddenTrait
        };

        static void ApplyTraitAudit()
        {
            sTaMissing = ((sTaDesired == null ? "TraitManager.mAutonomousCommodities " : "") + (sTaAvoided == null ? "TraitManager.mAvoidedCommodities " : "")
                + (sTaTimers == null ? "AlarmManager.mTimers " : "") + (sTnDesc == null ? "TraitManager.mSimDescription " : "")
                + (sTaSwapSim == null ? "BuffInstanceTemporaryTrait.mTargetSim " : "") + (sTaCasOne == null ? "CASLogic.sSingleton " : "")
                + (sTaCasExisting == null ? "CASLogic.mSimDescEditExisting " : "") + (sTaCasCurrent == null ? "CASLogic.mCurrentSimData " : "")
                + (sTaAlarmIndex == null ? "AlarmManager.mGameObjectIndex " : "") + (sTaTimerCall == null ? "AlarmManager.Timer.CallBack " : "")
                + (sTaScSim == null ? "SocialComponent.mSim " : "") + (sTaScInc == null ? "SocialComponent.IncreasedEffectiveness " : "")
                + (sTaScRed == null ? "SocialComponent.ReducedEffectiveness " : "") + (sTaTicketType == null ? "FestivalTicket" : "")).Trim();
            if (sTaMissing.Length > 0) AppliedLog().Add("traitaudit: not found: " + sTaMissing);
            if (sTaTimers != null)
                Patch(typeof(TraitFunctions), "CheckForNeuroticAnxiety", new Type[] { typeof(Sim), typeof(TraitFunctions.NeuroticTraitAnxietyType) }, typeof(TaNeuroticHook), "CheckHook", "CheckOrig");
            Patch(typeof(Genetics), "AssignTraits", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(SimDescription), typeof(bool), typeof(float), typeof(Random) }, typeof(TaInheritHook), "AssignHook", "AssignOrig");
            if (sTnDesc != null)
            {
                Patch(typeof(TraitManager), "MakeOpposite", Type.EmptyTypes, typeof(TaOppositeHook), "OppositeHook", "OppositeOrig");
                Patch(typeof(TraitManager), "MakeOppositeDuringGameplay", new Type[] { typeof(int) }, typeof(TaGameplayHook), "GameplayHook", "GameplayOrig");
            }
            if (sTaSwapSim != null)
            {
                Patch(typeof(BuffTemporaryTrait.BuffInstanceTemporaryTrait), "AddTemporaryTrait", new Type[] { typeof(TraitNames) }, typeof(TaSwapHook), "AddHook", "AddOrig");
                Patch(typeof(BuffTemporaryTrait), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(TaSwapEndHook), "RemovalHook", "RemovalOrig");
            }
            // the declaring type's body: SimDescription.Set's base call and every virtual call end in it
            if (sTnDesc != null)
                Patch(typeof(SimDescriptionCore), "Set", new Type[] { typeof(SimDescriptionCore) }, typeof(TaRebindHook), "SetHook", "SetOrig");
            if (sTaCasOne != null && sTaCasExisting != null && sTaCasCurrent != null)
                Patch(typeof(TraitManager), "RemoveAllNonOccultTraitsForCAS", Type.EmptyTypes, typeof(TaCasKeepHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(TraitManager), "AddTraitSkillGainModifiers", new Type[] { typeof(SimDescription), typeof(TraitNames) }, typeof(TaJumpAddHook), "AddHook", "AddOrig");
            Patch(typeof(TraitManager), "RemoveTraitSkillGainModifiers", new Type[] { typeof(SimDescription), typeof(TraitNames) }, typeof(TaJumpRemoveHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(TraitManager), "AddTraitEffects", new Type[] { typeof(SimDescription), typeof(TraitNames), typeof(bool) }, typeof(TaEffectsHook), "EffectsHook", "EffectsOrig");
            Patch(typeof(BuffDelusional), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(TaDelusionalHook), "RemovalHook", "RemovalOrig");
            if (sTaScSim != null)
            {
                Patch(typeof(SocialComponent), "RemoveIncreasedEffectiveness", new Type[] { typeof(SocialManager.SocialEffectiveness) }, typeof(TaEffIncHook), "IncHook", "IncOrig");
                Patch(typeof(SocialComponent), "RemoveReducedEffectiveness", new Type[] { typeof(SocialManager.SocialEffectiveness) }, typeof(TaEffRedHook), "RedHook", "RedOrig");
                Patch(typeof(TraitManager), "RemoveEffectiveness", new Type[] { typeof(SocialComponent), typeof(TraitNames) }, typeof(TaEffTraitHook), "TraitHook", "TraitOrig");
            }
            if (sTaTicketType != null)
                Patch(sTaTicketType, "ItemComp_OnAddToInventoryEvent", new Type[] { typeof(Sims3.Gameplay.Interfaces.IGameObject), typeof(Sims3.Gameplay.Inventory) }, typeof(TaTicketHook), "AddHook", "AddOrig");
            Patch(typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions), "CollectedFestivalTicketsFeedbackFunction", new Type[] { typeof(Sims3.Gameplay.EventSystem.Event), typeof(Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode) }, typeof(TaTicketWishHook), "FeedbackHook", "FeedbackOrig");
        }

        // Both names as written in the code: the switch cache (SwitchCacheCore.cs) keeps one entry per string object, so a name put together here
        // (name + "hh") left one more entry at every ask.
        static bool TaOn(string name, string nameHh, bool player) { return TraitAuditCore.Applies(ShortcutOn(name), ShortcutOn(nameHh), player); }

        // ---- 1. traitcommodityload ---------------------------------------------------------------------------------
        // Instantiator's world-load handler: the snapshot for TraitAuditCheck, then the first pass.
        public static void TraitAuditWorldLoad()
        {
            sTaSims = 0; sTaEmpty = 0; sTaExpected = 0;
            try { TaTicketsWorldLoad(); } catch (Exception) { TaErr(kTaTickets); }
            TaPasses(true);
            // Every 5 sim-minutes: one more pass after the load (the active household may not be known at world load:
            // every Sim is then of unknown scope and skipped), then a pass whenever one of the two switches changed.
            // A one-shot that re-adds itself, no handle kept; a chain carried into the next world ends by its number.
            int gen = ++sTaGen;
            bool first = true;
            AlarmTimerCallback tick = null;
            tick = delegate
            {
                if (gen != sTaGen || AlarmManager.Global == null) return;
                if (first || TaMask() != sTaMask) TaPasses(false);
                first = false;
                AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, tick, "Ts3Fixes.TraitAudit", AlarmType.NeverPersisted, null);
            };
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(5f, TimeUnit.Minutes, tick, "Ts3Fixes.TraitAudit", AlarmType.NeverPersisted, null);
        }

        // The passes of fixes 6, 11 and 1, each with its own error counter.
        static void TaPasses(bool snapshot)
        {
            try { TaRebindPass(); } catch (Exception) { TaErr(kTaRebindN); }
            try { TaEffPass(); } catch (Exception) { TaErr(kTaEff); }
            try { TaPass(snapshot); } catch (Exception) { TaErr(kTaCommodity); }
        }

        static int TaMask()
        {
            return (ShortcutOn("traitcommodityload") ? 1 : 0) | (ShortcutOn("traitcommodityloadhh") ? 2 : 0)
                | (ShortcutOn("traitcasrebind") ? 4 : 0) | (ShortcutOn("traitcasrebindhh") ? 8 : 0)
                | (ShortcutOn("traitsocialeff") ? 16 : 0) | (ShortcutOn("traitsocialeffhh") ? 32 : 0);
        }

        static List<short> TaList(TraitManager tm, FieldInfo f)
        {
            List<short> r = new List<short>();
            List<CommodityTypes> l = f.GetValue(tm) as List<CommodityTypes>;
            if (l != null) foreach (CommodityTypes c in l) r.Add((short)c);
            return r;
        }

        static short[] TaShorts(CommodityTypes[] a)
        {
            if (a == null) return null;
            short[] r = new short[a.Length];
            for (int i = 0; i < a.Length; i++) r[i] = (short)a[i];
            return r;
        }

        // The two arrays of the dictionary trait (what AddElement reads), cached for one pass: [0] desired, [1] avoided.
        static short[][] TaArrays(TraitNames guid, Dictionary<ulong, short[][]> cache)
        {
            short[][] r;
            if (cache.TryGetValue((ulong)guid, out r)) return r;
            Trait t = TraitManager.GetTraitFromDictionary(guid);
            r = t == null ? new short[2][] : new short[][] { TaShorts(t.AutonomousDesiredCommodity), TaShorts(t.AutonomousAvoidedCommodity) };
            cache[(ulong)guid] = r;
            return r;
        }

        static void TaExpected(TraitManager tm, Dictionary<ulong, short[][]> cache, out List<short> desired, out List<short> avoided)
        {
            List<short[]> d = new List<short[]>(), a = new List<short[]>();
            foreach (Trait t in tm.List)
            {
                if (t == null) continue;
                short[][] two = TaArrays(t.Guid, cache);
                d.Add(two[0]);
                a.Add(two[1]);
            }
            desired = TraitAuditCore.Commodities(d);
            avoided = TraitAuditCore.Commodities(a);
        }

        static void TaFill(TraitManager tm, FieldInfo f, List<short> expected)
        {
            List<CommodityTypes> l = f.GetValue(tm) as List<CommodityTypes>;
            if (l == null) { l = new List<CommodityTypes>(); f.SetValue(tm, l); }
            l.Clear();
            foreach (short c in expected) l.Add((CommodityTypes)c);
        }

        static List<SimDescription> TaAllDescs()
        {
            List<SimDescription> all = new List<SimDescription>();
            if (Household.sHouseholdList == null) return all;
            foreach (Household h in new List<Household>(Household.sHouseholdList)) if (h != null) all.AddRange(h.AllSimDescriptions);
            return all;
        }

        // snapshot: count the state before this pass changes anything (world load only). Returns the Sims still empty.
        static int TaPass(bool snapshot)
        {
            if (sTaDesired == null || sTaAvoided == null) return -1;
            bool on = ShortcutOn("traitcommodityload"), hh = ShortcutOn("traitcommodityloadhh");
            sTaMask = TaMask();
            Dictionary<ulong, short[][]> cache = new Dictionary<ulong, short[][]>();
            int rebuilt = 0, emptyLeft = 0;
            foreach (SimDescription d in TaAllDescs())
            {
                try
                {
                    TraitManager tm = d == null ? null : d.TraitManager;
                    if (tm == null) continue;
                    List<short> expD, expA, curD = TaList(tm, sTaDesired), curA = TaList(tm, sTaAvoided);
                    TaExpected(tm, cache, out expD, out expA);
                    bool empty = TraitAuditCore.EmptyButExpected(curD.Count + curA.Count, expD.Count + expA.Count);
                    if (snapshot)
                    {
                        sTaSims++;
                        if (expD.Count + expA.Count > 0) sTaExpected++;
                        if (empty) sTaEmpty++;
                    }
                    bool lostD = TraitAuditCore.LostEntries(curD, expD), lostA = TraitAuditCore.LostEntries(curA, expA);
                    if ((lostD || lostA) && TraitAuditCore.Applies(on, hh, IsPlayerDesc(d)))
                    {
                        if (lostD) TaFill(tm, sTaDesired, expD);
                        if (lostA) TaFill(tm, sTaAvoided, expA);
                        rebuilt++;
                    }
                    else
                    {
                        if (lostD || lostA) TaWould(kTaCommodity, 1);  // switch off or out of scope: the lists stay as the load left them
                        if (empty) emptyLeft++;
                    }
                }
                catch (Exception) { TaErr(kTaCommodity); }
            }
            TaFixed(kTaCommodity, rebuilt);
            if (rebuilt > 0) ShortcutLog("traitcommodityload: trait social commodities rebuilt for " + rebuilt + " Sim(s)");
            return emptyLeft;
        }

        // ---- 2. traitneuroticstale ---------------------------------------------------------------------------------
        static void TaNeuroticClear(Sim a)
        {
            if (a == null || a.NeuroticCheckHandle == AlarmHandle.kInvalidHandle) return;
            AlarmManager am = AlarmManager.Global;
            IDictionary timers = am == null ? null : sTaTimers.GetValue(am) as IDictionary;
            if (timers == null || !TraitAuditCore.StaleHandle(true, timers.Contains(a.NeuroticCheckHandle))) return;
            if (!TaGate(kTaNeurotic, "traitneuroticstale", "traitneuroticstalehh", IsPlayerSim(a), 1)) return;
            a.NeuroticCheckHandle = AlarmHandle.kInvalidHandle;
            TaFixed(kTaNeurotic, 1);
        }

        public class TaNeuroticHook
        {
            public static void CheckHook(Sim Actor, TraitFunctions.NeuroticTraitAnxietyType type)
            {
                try { TaNeuroticClear(Actor); } catch (Exception) { TaErr(kTaNeurotic); }
                CheckOrig(Actor, type);
            }
            public static void CheckOrig(Sim Actor, TraitFunctions.NeuroticTraitAnxietyType type) { } // receives TraitFunctions.CheckForNeuroticAnxiety's original header
        }

        // ---- 3. traitmarkerinherit ---------------------------------------------------------------------------------
        static List<ulong> TaMarkersOf(SimDescription d)
        {
            List<ulong> r = new List<ulong>();
            TraitManager tm = d == null ? null : d.TraitManager;
            if (tm == null) return r;
            foreach (TraitNames m in kTaMarkers) if (tm.HasElement(m)) r.Add((ulong)m);
            return r;
        }

        static void TaDropMarkers(SimDescription baby, SimDescription dad, SimDescription mom, List<ulong> before)
        {
            ulong[] markers = new ulong[kTaMarkers.Length];
            for (int i = 0; i < markers.Length; i++) markers[i] = (ulong)kTaMarkers[i];
            List<ulong> gained = TraitAuditCore.Gained(markers, before, TaMarkersOf(baby));
            if (gained.Count == 0) return;
            bool hasHh = baby.Household != null;
            bool player = TraitAuditCore.BabyIsPlayer(hasHh, hasHh && IsPlayerDesc(baby), mom != null, mom != null && IsPlayerDesc(mom), dad != null, dad != null && IsPlayerDesc(dad));
            if (!TaGate(kTaMarker, "traitmarkerinherit", "traitmarkerinherithh", player, gained.Count)) return;
            foreach (ulong g in gained) { baby.TraitManager.RemoveElement((TraitNames)g); TaFixed(kTaMarker, 1); }
        }

        public class TaInheritHook
        {
            public static Genetics.TraitOutcome AssignHook(SimDescription newSim, SimDescription dad, SimDescription mom, bool interactive, float averageMood, Random pregoRandom)
            {
                List<ulong> before = null;
                try { before = TaMarkersOf(newSim); } catch (Exception) { TaErr(kTaMarker); }
                Genetics.TraitOutcome r = AssignOrig(newSim, dad, mom, interactive, averageMood, pregoRandom);
                try { if (before != null && newSim != null) TaDropMarkers(newSim, dad, mom, before); } catch (Exception) { TaErr(kTaMarker); }
                return r;
            }
            public static Genetics.TraitOutcome AssignOrig(SimDescription newSim, SimDescription dad, SimDescription mom, bool interactive, float averageMood, Random pregoRandom) { return Genetics.TraitOutcome.Average; } // receives Genetics.AssignTraits' original header
        }

        // ---- 4. traitoppositeself ----------------------------------------------------------------------------------
        static bool TaOppositeOn(TraitManager tm, out SimDescription sd)
        {
            sd = null;
            try
            {
                sd = sTnDesc.GetValue(tm) as SimDescription;
                if (TaOn("traitoppositeself", "traitoppositeselfhh", IsPlayerDesc(sd))) return true;  // no description = unknown scope
                // switch off: EA picks; would counts the traits whose pick list holds the trait itself (read-only; the two
                // methods run once per clone drone or OppositeTraits reward)
                int self = 0;
                foreach (Trait t in tm.List)
                {
                    if (t == null) continue;
                    foreach (Trait c in tm.GetDictionaryConflictingTraits(t.Guid))
                        if (c != null && c.Guid == t.Guid) { self++; break; }
                }
                if (self > 0) TaWould(kTaOpposite, self);
                return false;
            }
            catch (Exception) { TaErr(kTaOpposite); return false; }
        }

        // EA's conflict list without the trait itself.
        static List<Trait> TaOpposites(TraitManager tm, TraitNames self)
        {
            List<Trait> all = tm.GetDictionaryConflictingTraits(self), r = new List<Trait>();
            ulong[] guids = new ulong[all.Count];
            for (int i = 0; i < guids.Length; i++) guids[i] = (ulong)all[i].Guid;
            foreach (int i in TraitAuditCore.NotSelf(guids, (ulong)self)) r.Add(all[i]);
            TaFixed(kTaOpposite, all.Count - r.Count);
            return r;
        }

        public class TaOppositeHook
        {
            public void OppositeHook()
            {
                TraitManager tm = (TraitManager)(object)this;
                SimDescription sd;
                if (!TaOppositeOn(tm, out sd)) { OppositeOrig(); return; }
                // EA's MakeOpposite, the pick list without the trait itself
                foreach (Trait value in new List<Trait>(tm.List))
                {
                    List<Trait> c = TaOpposites(tm, value.Guid);
                    if (c.Count > 0)
                    {
                        Trait trait = c[RandomUtil.GetInt(c.Count - 1)];
                        tm.RemoveElement(value.Guid);
                        tm.AddElement(trait.Guid);
                    }
                }
            }
            public void OppositeOrig() { } // receives TraitManager.MakeOpposite's original header
        }

        public class TaGameplayHook
        {
            public int GameplayHook(int numberToChange)
            {
                TraitManager tm = (TraitManager)(object)this;
                SimDescription sd;
                if (!TaOppositeOn(tm, out sd) || sd == null) return GameplayOrig(numberToChange);
                // EA's MakeOppositeDuringGameplay in EA's order, the pick list without the trait itself
                int num = 0;
                bool flag = false;
                foreach (Trait value in new List<Trait>(tm.List))
                {
                    List<Trait> c = TaOpposites(tm, value.Guid);
                    if (c.Count <= 0) continue;
                    Trait trait = c[RandomUtil.GetInt(c.Count - 1)];
                    sd.RemoveTrait(value);
                    if (sd.AddTrait(trait, false, false))
                    {
                        num++;
                        if (num >= numberToChange) break;
                    }
                    else sd.AddTrait(value);
                    flag = true;
                }
                Sim actor = sd.CreatedSim;
                if (flag && actor != null)
                {
                    actor.Autonomy.RecreateAllMotives();
                    actor.SocialComponent.UpdateTopicsForTraits();
                }
                return num;
            }
            public int GameplayOrig(int numberToChange) { return 0; } // receives TraitManager.MakeOppositeDuringGameplay's original header
        }

        // ---- 5. traittempswap --------------------------------------------------------------------------------------
        static bool TaSwapMarked(List<TraitNames> removed)
        {
            if (removed == null) return false;
            ulong[] g = new ulong[removed.Count];
            for (int i = 0; i < g.Length; i++) g[i] = (ulong)removed[i];
            return TraitAuditCore.SwapMarked(g);
        }

        // EA's HUD call of both methods
        static void TaSwapHud(Sim s)
        {
            Sims3.Gameplay.UI.HudModel hud = Sims3.UI.Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
            if (s != null && hud != null) hud.OnSimAgeChanged(s.ObjectId);
        }

        // RemoveTrait does nothing for the two academic traits: only a trait that left is listed for the re-add.
        static void TaSwapOut(BuffTemporaryTrait.BuffInstanceTemporaryTrait bi, SimDescription sd, TraitNames guid)
        {
            Trait own = sd.TraitManager.GetElement((ulong)guid);
            if (own == null) return;
            sd.RemoveTrait(own);
            if (!sd.TraitManager.HasElement(guid)) bi.TraitsRemoved.Add(guid);
        }

        public class TaSwapHook
        {
            public void AddHook(TraitNames trait)
            {
                BuffTemporaryTrait.BuffInstanceTemporaryTrait bi = (BuffTemporaryTrait.BuffInstanceTemporaryTrait)(object)this;
                SimDescription sd = null;
                bool on = false;
                try
                {
                    sd = sTaSwapSim.GetValue(bi) as SimDescription;
                    on = sd != null && sd.TraitManager != null && TaGate(kTaSwap, "traittempswap", "traittempswaphh", IsPlayerDesc(sd), 1);
                }
                catch (Exception) { TaErr(kTaSwap); }
                if (!on) { AddOrig(trait); return; }
                // EA's AddTemporaryTrait in EA's order, with the SimDescription methods so the trait effects follow
                TraitManager tm = sd.TraitManager;
                if (tm.HasElement(trait)) return;
                List<Trait> conflicts = tm.GetDictionaryConflictingTraits(trait);
                bi.TraitsRemoved = new List<TraitNames>();
                bi.TraitsRemoved.Add(TraitNames.Unknown);  // the fix's mark, before anything is removed
                bool found = false;
                if (conflicts != null)
                    foreach (Trait item in conflicts)
                        if (item.Guid != trait && sd.HasTrait(item.Guid)) { found = true; TaSwapOut(bi, sd, item.Guid); }
                if (!found)
                {
                    Trait any = tm.GetRandomVisibleElement();  // null for a Sim with no visible trait: EA throws here
                    if (any != null) TaSwapOut(bi, sd, any.Guid);
                }
                Trait add = TraitManager.GetTraitFromDictionary(trait);
                if (add != null && tm.CanAddTrait((ulong)trait) && sd.AddTrait(add, false, false)) bi.TraitAdded = trait;
                TaFixed(kTaSwap, 1);
                TaSwapHud(sd.CreatedSim);
            }
            public void AddOrig(TraitNames trait) { } // receives BuffInstanceTemporaryTrait.AddTemporaryTrait's original header
        }

        public class TaSwapEndHook
        {
            public void RemovalHook(BuffManager bm, BuffInstance bi)
            {
                BuffTemporaryTrait.BuffInstanceTemporaryTrait i = bi as BuffTemporaryTrait.BuffInstanceTemporaryTrait;
                Sim actor = bm == null ? null : bm.Actor;
                SimDescription sd = actor == null ? null : actor.SimDescription;
                bool marked = false;
                try { marked = i != null && sd != null && sd.TraitManager != null && TaSwapMarked(i.TraitsRemoved); } catch (Exception) { TaErr(kTaSwap); }
                if (!marked) { RemovalOrig(bm, bi); return; }
                // EA's OnRemoval in EA's order for a swap the fix made
                TraitManager tm = sd.TraitManager;
                if (i.TraitAdded != TraitNames.Unknown)
                {
                    Trait own = tm.GetElement((ulong)i.TraitAdded);
                    if (own != null) sd.RemoveTrait(own);
                    i.TraitAdded = TraitNames.Unknown;
                }
                foreach (TraitNames g in i.TraitsRemoved)
                {
                    if (g == TraitNames.Unknown) continue;
                    Trait t = TraitManager.GetTraitFromDictionary(g);
                    bool ok = t != null && sd.AddTrait(t, false, false);
                    if (!TraitAuditCore.SwapLost(ok, tm.HasElement(g))) continue;
                    // a conflicting trait gained during the buff, or the trait cap: the trait stays off, its effects are off too
                    PatchCounters()[kTaSwapLost]++;
                    string line = "traittempswap: " + sd.FullName + " did not get trait " + g + " back after the temporary trait (a conflicting trait or the trait cap)";
                    ShortcutLog(line);
                    DiagLine(line);
                }
                i.TraitsRemoved.Clear();
                TaSwapHud(actor);
            }
            public void RemovalOrig(BuffManager bm, BuffInstance bi) { } // receives BuffTemporaryTrait.OnRemoval's original header
        }

        // ---- 6. traitcasrebind -------------------------------------------------------------------------------------
        static bool TaRebind(SimDescription sd)
        {
            TraitManager tm = sd == null ? null : sd.TraitManager;
            if (tm == null || sTnDesc == null) return false;
            if (!TraitAuditCore.BoundElsewhere(object.ReferenceEquals(sTnDesc.GetValue(tm), sd))) return false;
            if (!TaGate(kTaRebindN, "traitcasrebind", "traitcasrebindhh", IsPlayerDesc(sd), 1)) return false;
            tm.SetSimDescription(sd);
            TaFixed(kTaRebindN, 1);
            return true;
        }

        // World load, 5 sim-minutes later and after a switch change (the alarm of fix 1): Sims a CAS accept left bound
        // to the copy while the switch was off. A load rebinds by itself (SimDescription.Fixup), so 0 is normal there.
        static void TaRebindPass()
        {
            if (sTnDesc == null) return;
            int n = 0;
            foreach (SimDescription d in TaAllDescs())
            {
                try { if (TaRebind(d)) n++; } catch (Exception) { TaErr(kTaRebindN); }
            }
            if (n > 0) ShortcutLog("traitcasrebind: trait manager bound to its own Sim again for " + n + " Sim(s)");
        }

        public class TaRebindHook
        {
            public void SetHook(SimDescriptionCore sdCore)
            {
                SetOrig(sdCore);
                try
                {
                    object self = this;
                    TaRebind(self as SimDescription);  // null for a MiniSimDescription
                }
                catch (Exception) { TaErr(kTaRebindN); }
            }
            public void SetOrig(SimDescriptionCore sdCore) { } // receives SimDescriptionCore.Set's original header
        }

        // ---- 7. traitcaskeep ---------------------------------------------------------------------------------------
        // The guids of the manager's traits that are not visible (hidden or reward), or null when EA's method runs alone:
        // no CAS, a new Sim in CAS, a manager that is not the one of CAS's current Sim, or the switch does not apply to
        // the existing Sim. The singleton field is read, never GetSingleton (it creates one).
        static List<ulong> TaCasKeepList(TraitManager tm)
        {
            object logic = sTaCasOne.GetValue(null);
            if (logic == null) return null;
            SimDescription existing = sTaCasExisting.GetValue(logic) as SimDescription;
            SimDescriptionCore cur = sTaCasCurrent.GetValue(logic) as SimDescriptionCore;
            if (existing == null || cur == null || !object.ReferenceEquals(cur.TraitManager, tm)) return null;
            List<ulong> keep = TaNotVisible(tm);
            // switch off: EA's clear drops every one of them (read-only list, as on the on path)
            return TaGate(kTaCasKeep, "traitcaskeep", "traitcaskeephh", IsPlayerDesc(existing), keep.Count > 0 ? 1 : 0) ? keep : null;
        }

        static List<ulong> TaNotVisible(TraitManager tm)
        {
            List<ulong> r = new List<ulong>();
            foreach (Trait t in tm.List) if (t != null && TraitAuditCore.CasKeep(t.IsVisible)) r.Add((ulong)t.Guid);
            return r;
        }

        public class TaCasKeepHook
        {
            public void RemoveHook()
            {
                TraitManager tm = (TraitManager)(object)this;
                List<ulong> keep = null;
                try { keep = TaCasKeepList(tm); } catch (Exception) { TaErr(kTaCasKeep); }
                RemoveOrig();
                if (keep == null) return;
                try
                {
                    foreach (ulong g in TraitAuditCore.CasRestore(keep, TaNotVisible(tm)))
                    {
                        Trait t = TraitManager.GetTraitFromDictionary((TraitNames)g);
                        // EA's own add of its kept traits; AddElement answers false for a conflict or a pack not installed
                        if (t != null && tm.AddElement((TraitNames)g, TraitAuditCore.CasAddHidden(t.IsReward))) TaFixed(kTaCasKeep, 1);
                        else PatchCounters()[kTaCasSkipped]++;
                    }
                }
                catch (Exception) { TaErr(kTaCasKeep); }
            }
            public void RemoveOrig() { } // receives TraitManager.RemoveAllNonOccultTraitsForCAS's original header
        }

        // ---- 8. traithatesjump -------------------------------------------------------------------------------------
        // After EA's method. before: the Jumping gain modifier before EA's removal (not read when adding).
        static void TaJump(SimDescription actor, bool adding, float before)
        {
            float fix = TraitAuditCore.JumpCorrection(adding, 1f - Sims3.Gameplay.TuningValues.TraitTuning.HatesJumpingSkillMultiplier, before);
            if (fix == 0f) return;
            if (!TaGate(kTaJumpN, "traithatesjump", "traithatesjumphh", IsPlayerDesc(actor), 1)) return;
            actor.SkillManager.AddToSkillGainModifier(Sims3.Gameplay.Skills.SkillNames.Jumping, fix);
            TaFixed(kTaJumpN, 1);
        }

        public class TaJumpAddHook
        {
            public void AddHook(SimDescription actor, TraitNames guid)
            {
                AddOrig(actor, guid);
                try { if (guid == TraitNames.HatesJumpingPet && actor != null && actor.SkillManager != null) TaJump(actor, true, 0f); } catch (Exception) { TaErr(kTaJumpN); }
            }
            public void AddOrig(SimDescription actor, TraitNames guid) { } // receives TraitManager.AddTraitSkillGainModifiers' original header
        }

        public class TaJumpRemoveHook
        {
            public void RemoveHook(SimDescription actor, TraitNames guid)
            {
                float before = 0f;
                bool read = false;
                try
                {
                    if (guid == TraitNames.HatesJumpingPet && actor != null && actor.SkillManager != null)
                    {
                        before = actor.SkillManager.GetSkillGainModifier(Sims3.Gameplay.Skills.SkillNames.Jumping);
                        read = true;
                    }
                }
                catch (Exception) { TaErr(kTaJumpN); }
                RemoveOrig(actor, guid);
                try { if (read) TaJump(actor, false, before); } catch (Exception) { TaErr(kTaJumpN); }
            }
            public void RemoveOrig(SimDescription actor, TraitNames guid) { } // receives TraitManager.RemoveTraitSkillGainModifiers' original header
        }

        // ---- 9. traitcluelesspet -----------------------------------------------------------------------------------
        // true = one of the Sim's alarms in the global manager calls the named method of the Sim (an idle chain that
        // is still running). False when a field is missing: the start then goes ahead, as EA's own two starts do.
        static bool TaHasAlarm(Sim s, string method)
        {
            AlarmManager am = AlarmManager.Global;
            if (am == null || sTaAlarmIndex == null || sTaTimers == null || sTaTimerCall == null) return false;
            IDictionary index = sTaAlarmIndex.GetValue(am) as IDictionary, timers = sTaTimers.GetValue(am) as IDictionary;
            if (index == null || timers == null || !index.Contains(s)) return false;
            IEnumerable handles = index[s] as IEnumerable;
            if (handles == null) return false;
            foreach (object h in handles)
            {
                IEnumerable list = timers.Contains(h) ? timers[h] as IEnumerable : null;
                if (list == null) continue;
                foreach (object t in list)
                {
                    Delegate d = t == null ? null : sTaTimerCall.GetValue(t) as Delegate;
                    if (d != null && d.Method != null && d.Method.Name == method && object.ReferenceEquals(d.Target, s)) return true;
                }
            }
            return false;
        }

        static void TaClueless(SimDescription actor)
        {
            Sim s = actor.CreatedSim;
            if (s == null || s.SimDescription == null || s.TraitManager == null) return;
            bool has = s.TraitManager.HasElement(TraitNames.CluelessPet);
            if (!has) return;
            bool running = TaHasAlarm(s, "CluelessPetDelegate");  // read-only walk of the Sim's alarms, once per CluelessPet gain
            if (!TraitAuditCore.StartIdle(has, running)) { sTaCluelessRunning++; return; }
            if (!TaGate(kTaCluelessN, "traitcluelesspet", "traitcluelesspethh", IsPlayerDesc(actor), 1)) return;
            s.CluelessPetAlarm();  // EA's start, the one Sim.AddTraitAlarms calls
            TaFixed(kTaCluelessN, 1);
        }

        public class TaEffectsHook
        {
            public void EffectsHook(SimDescription actor, TraitNames guid, bool isTrained)
            {
                EffectsOrig(actor, guid, isTrained);
                try { if (guid == TraitNames.CluelessPet && actor != null) TaClueless(actor); } catch (Exception) { TaErr(kTaCluelessN); }
            }
            public void EffectsOrig(SimDescription actor, TraitNames guid, bool isTrained) { } // receives TraitManager.AddTraitEffects' original header
        }

        // ---- 10. traitdelusional -----------------------------------------------------------------------------------
        // Before EA's OnRemoval: the temporary traits (visible, not Unstable, not stored) leave with their effects.
        static void TaDelusionalEnd(BuffManager bm, BuffDelusional.BuffInstanceDelusional i)
        {
            Sim a = bm == null ? null : bm.Actor;
            SimDescription sd = a == null ? null : a.SimDescription;
            TraitManager tm = sd == null ? null : sd.TraitManager;
            if (i == null || tm == null || i.mStoredTraits == null || i.mStoredTraits.Count == 0) return;  // EA does nothing then (timed out)
            List<ulong> now = new List<ulong>();
            foreach (Trait t in tm.List)
                if (t != null && t.Guid != TraitNames.Unstable && t.IsVisible) now.Add((ulong)t.Guid);
            List<ulong> temp = TraitAuditCore.TempTraits(now, i.mStoredTraits);
            if (temp.Count == 0 || !TaGate(kTaDelusionalN, "traitdelusional", "traitdelusionalhh", IsPlayerSim(a), temp.Count)) return;
            foreach (ulong g in temp)
            {
                Trait own = tm.GetElement(g);
                if (own == null) continue;
                sd.RemoveTrait(own);  // does nothing for the two academic traits: EA's RemoveElement takes those, as before
                TaFixed(kTaDelusionalN, 1);
            }
        }

        public class TaDelusionalHook
        {
            public void RemovalHook(BuffManager bm, BuffInstance bi)
            {
                try { TaDelusionalEnd(bm, bi as BuffDelusional.BuffInstanceDelusional); } catch (Exception) { TaErr(kTaDelusionalN); }
                RemovalOrig(bm, bi);
            }
            public void RemovalOrig(BuffManager bm, BuffInstance bi) { } // receives BuffDelusional.OnRemoval's original header
        }

        // ---- 11. traitsocialeff ------------------------------------------------------------------------------------
        // The dictionary trait's list (what EA's AddEffectiveness reads) as numbers, null when it has none.
        static int[] TaEffFlags(TraitNames guid, bool increased)
        {
            Trait t = TraitManager.GetTraitFromDictionary(guid);
            List<SocialManager.SocialEffectiveness> l = t == null ? null : (increased ? t.IncreasedEffectiveness : t.ReducedEffectiveness);
            if (l == null || l.Count == 0) return null;
            int[] r = new int[l.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (int)l[i];
            return r;
        }

        // After EA's Remove: the entry comes back when a trait the Sim keeps lists it.
        static void TaEffKeep(SocialComponent sc, SocialManager.SocialEffectiveness type, bool increased)
        {
            Sim s = sTaScSim.GetValue(sc) as Sim;
            SimDescription sd = s == null ? null : s.SimDescription;
            TraitManager tm = sd == null ? null : sd.TraitManager;
            if (tm == null) return;
            List<int[]> kept = new List<int[]>();
            foreach (Trait t in tm.List)
                if (t != null && TraitAuditCore.EffCounts((ulong)t.Guid, sTaEffLeaving)) kept.Add(TaEffFlags(t.Guid, increased));
            if (!TraitAuditCore.EffOwned(kept, (int)type)) return;
            if (!TaGate(kTaEff, "traitsocialeff", "traitsocialeffhh", IsPlayerSim(s), 1)) return;
            if (increased) sc.AddIncreasedEffectiveness(type); else sc.AddReducedEffectiveness(type);
            TaFixed(kTaEff, 1);
        }

        public class TaEffIncHook
        {
            public void IncHook(SocialManager.SocialEffectiveness type)
            {
                IncOrig(type);
                try { TaEffKeep((SocialComponent)(object)this, type, true); } catch (Exception) { TaErr(kTaEff); }
            }
            public void IncOrig(SocialManager.SocialEffectiveness type) { } // receives SocialComponent.RemoveIncreasedEffectiveness' original header
        }

        public class TaEffRedHook
        {
            public void RedHook(SocialManager.SocialEffectiveness type)
            {
                RedOrig(type);
                try { TaEffKeep((SocialComponent)(object)this, type, false); } catch (Exception) { TaErr(kTaEff); }
            }
            public void RedOrig(SocialManager.SocialEffectiveness type) { } // receives SocialComponent.RemoveReducedEffectiveness' original header
        }

        // SimDescription.RemoveTrait calls RemoveEffectiveness before the trait leaves the list: the leaving trait is
        // named here so the two hooks above do not count it as an owner.
        public class TaEffTraitHook
        {
            public void TraitHook(SocialComponent socialComponent, TraitNames guid)
            {
                ulong outer = sTaEffLeaving;
                sTaEffLeaving = (ulong)guid;
                try { TraitOrig(socialComponent, guid); }
                finally { sTaEffLeaving = outer; }
            }
            public void TraitOrig(SocialComponent socialComponent, TraitNames guid) { } // receives TraitManager.RemoveEffectiveness' original header
        }

        static int TaEffCount(SocialComponent sc)
        {
            ICollection a = sTaScInc == null ? null : sTaScInc.GetValue(sc) as ICollection, b = sTaScRed == null ? null : sTaScRed.GetValue(sc) as ICollection;
            return (a == null ? 0 : a.Count) + (b == null ? 0 : b.Count);
        }

        // World load, 5 sim-minutes later and after a switch change (the alarm of fix 1): EA's own rebuild for every
        // live Sim. It only adds entries the Sim's traits list and the saved lists lost.
        static void TaEffPass()
        {
            int n = 0;
            foreach (SimDescription d in TaAllDescs())
            {
                try
                {
                    Sim s = d == null ? null : d.CreatedSim;
                    SocialComponent sc = s == null ? null : s.SocialComponent;
                    if (sc == null || d.TraitManager == null || !TaOn("traitsocialeff", "traitsocialeffhh", IsPlayerDesc(d))) continue;
                    int before = TaEffCount(sc);
                    d.TraitManager.UpdateEffectiveness(sc);
                    int added = TaEffCount(sc) - before;
                    if (added > 0) { PatchCounters()[kTaEffRestored] += added; n++; }
                }
                catch (Exception) { TaErr(kTaEff); }
            }
            if (n > 0) ShortcutLog("traitsocialeff: trait social effectiveness entries added again for " + n + " Sim(s)");
        }

        // ---- 12. traitfestivaltickets ------------------------------------------------------------------------------
        // Known = handled once. The object is kept beside its id so an id that is used again is not taken for it.
        static bool TaTicketKnown(Sims3.Gameplay.Interfaces.IGameObject t)
        {
            Sims3.Gameplay.Interfaces.IGameObject o;
            return sTaTickets.TryGetValue(t.ObjectId.Value, out o) && object.ReferenceEquals(o, t);
        }

        // After an add: destroyed objects (merged or spent) leave the table, the added one is known.
        static void TaTicketMark(Sims3.Gameplay.Interfaces.IGameObject t)
        {
            List<ulong> gone = null;
            foreach (KeyValuePair<ulong, Sims3.Gameplay.Interfaces.IGameObject> p in sTaTickets)
            {
                if (!p.Value.HasBeenDestroyed) continue;
                if (gone == null) gone = new List<ulong>();
                gone.Add(p.Key);
            }
            if (gone != null) foreach (ulong g in gone) sTaTickets.Remove(g);
            if (!t.HasBeenDestroyed) sTaTickets[t.ObjectId.Value] = t;
        }

        // World load: every ticket object that exists is known. Queries.GetObjects is the query by type over all
        // script objects; EA reads InInventory on its results (Commands.cs, the nectar bottle command), so objects
        // in inventories are in it.
        static void TaTicketsWorldLoad()
        {
            sTaTickets.Clear();
            sTaTicketNodes.Clear();
            foreach (Sims3.Gameplay.Interfaces.IFestivalTicket t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Interfaces.IFestivalTicket>())
                if (t != null && !t.HasBeenDestroyed) sTaTickets[t.ObjectId.Value] = t;
        }

        // EA's handler without the multiplier and the event: the other stacks go into the added one.
        static void TaTicketMerge(Sims3.Gameplay.Interfaces.IFestivalTicket added, Sim sim, Sims3.Gameplay.Inventory inv)
        {
            List<Sims3.Gameplay.Interfaces.IFestivalTicket> list = inv.FindAll<Sims3.Gameplay.Interfaces.IFestivalTicket>(false);
            if (sim.HasTrait(TraitNames.FestivalFrequenter)) TaFixed(kTaTickets, 1);
            if (list.Count <= 1) return;
            int num = 0;
            foreach (Sims3.Gameplay.Interfaces.IFestivalTicket item in list)
            {
                num += item.NumTickets;
                if (!object.ReferenceEquals(item, added)) item.Destroy();
            }
            added.NumTickets = num;
        }

        public class TaTicketHook
        {
            public void AddHook(Sims3.Gameplay.Interfaces.IGameObject objAdded, Sims3.Gameplay.Inventory inv)
            {
                Sim sim = null;
                Sims3.Gameplay.Interfaces.IFestivalTicket t = null;
                bool mergeOnly = false;
                try
                {
                    sim = inv == null ? null : inv.Owner as Sim;
                    t = objAdded as Sims3.Gameplay.Interfaces.IFestivalTicket;
                    // a known stack (or an add outside live mode) re-added: EA would multiply and count it again. Would counts
                    // only a Festival Frequenter's (the multiplier); the event goes out for every Sim.
                    if (sim != null && t != null && !TraitAuditCore.TicketFresh(TaTicketKnown(objAdded), Sims3.Gameplay.GameStates.IsLiveState && !Sims3.Gameplay.GameStates.IsTravelling))
                        mergeOnly = TaGate(kTaTickets, "traitfestivaltickets", "traitfestivalticketshh", IsPlayerSim(sim), sim.HasTrait(TraitNames.FestivalFrequenter) ? 1 : 0);
                }
                catch (Exception) { TaErr(kTaTickets); mergeOnly = false; }
                if (mergeOnly) TaTicketMerge(t, sim, inv);
                else AddOrig(objAdded, inv);
                // known from now on, whatever the switches say (a switch turned on later must not take it for new);
                // not in a mailbox: the multiplier is still due when the object first reaches a Sim
                try { if (sim != null && objAdded != null) TaTicketMark(objAdded); } catch (Exception) { TaErr(kTaTickets); }
            }
            public void AddOrig(Sims3.Gameplay.Interfaces.IGameObject objAdded, Sims3.Gameplay.Inventory inv) { } // receives FestivalTicket.ItemComp_OnAddToInventoryEvent's original header
        }

        public class TaTicketWishHook
        {
            public static Sims3.Gameplay.DreamsAndPromises.FeedbackResult FeedbackHook(Sims3.Gameplay.EventSystem.Event e, Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode node)
            {
                bool again = false;
                try
                {
                    Sims3.Gameplay.Interfaces.IFestivalTicket t = e == null ? null : e.TargetObject as Sims3.Gameplay.Interfaces.IFestivalTicket;
                    if (t != null && node != null && TaOn("traitfestivaltickets", "traitfestivalticketshh", IsPlayerSim(node.Owner)))
                    {
                        // shortcut: nodes and ids stay listed until the next world load (a few per session), prune when that shows in memory
                        List<ulong> counted;
                        if (!sTaTicketNodes.TryGetValue(node, out counted)) sTaTicketNodes[node] = counted = new List<ulong>();
                        again = !TraitAuditCore.TicketCountOnce(counted, t.ObjectId.Value);
                    }
                }
                catch (Exception) { TaErr(kTaTickets); again = false; }
                if (!again) return FeedbackOrig(e, node);
                PatchCounters()[kTaTicketDeduped]++;  // no would here: the node table is filled only with the switch on
                return new Sims3.Gameplay.DreamsAndPromises.FeedbackResult(false);  // EA's answer for an event that does not count
            }
            public static Sims3.Gameplay.DreamsAndPromises.FeedbackResult FeedbackOrig(Sims3.Gameplay.EventSystem.Event e, Sims3.Gameplay.DreamsAndPromises.ActiveDreamNode node) { return null; } // receives DreamsAndPromisesDelegateFunctions.CollectedFestivalTicketsFeedbackFunction's original header
        }

        // ---- check (tools/harness/repros.json traitaudit-check and the <switch>-force repros) -------------------------------
        // "status": one line. sims / commodity-empty / commodity-expected are the world-load snapshot, taken before the
        // first pass: SimDescriptions seen, those with two empty lists whose traits name commodities, those whose traits
        // name commodities. rebuilt: Sims refilled (counter 21841, the whole session). commodity-empty-now is counted at the call.
        // temp-swaps: temporary trait swaps the fix made. temp-readd-failed: old traits that could not come back.
        // cas-rebound: trait managers bound to their own Sim again (hook and pass). cas-kept: hidden and reward traits
        // added again after EA's CAS clear. cas-keep-skipped: ones AddElement refused.
        // jump-fixed: Hates Jumping corrections (add and removal). clueless-started: Clueless idle chains started;
        // clueless-running: starts skipped because a chain ran. delusional-removed: temporary traits of the Unstable
        // buff removed with their effects. eff-kept: effectiveness entries added again after a Remove; eff-restored:
        // entries the pass added. tickets-kept: adds of a Festival Frequenter's ticket stack that got no second
        // multiplier. ticket-events-deduped: ticket events a wish node did not count a second time. errors: all twelve.
        // "result": one line per fix "<switch> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>"
        // (extra counters after it), each also written to ts3native.log; "result <switch>" only that fix's line.
        // "pass": the passes of fixes 6, 11 and 1 now (the 5-minute alarm runs them only after a switch change).
        public static string TraitAuditCheck(string op)
        {
            if (op == "pass")
            {
                int r0 = TaGet(TaFixedSlot(kTaCommodity)), w0 = TaGet(TaWouldSlot(kTaCommodity));
                TaPasses(false);
                return "traitaudit: pass rebuilt " + (TaGet(TaFixedSlot(kTaCommodity)) - r0) + ", would " + (TaGet(TaWouldSlot(kTaCommodity)) - w0);
            }
            if (op != null && op.StartsWith("result"))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "";
                List<string> lines = new List<string>();
                for (int f = 1; f <= kTaSwitches.Length; f++)
                {
                    string sw = kTaSwitches[f - 1];
                    if (only.Length > 0 && only != sw) continue;
                    string line = sw + " result (switch " + (ShortcutOn(sw) && ShortcutOn(sw + "hh") ? "on" : "off") + "): would " + TaWouldSlot(f) + "=" + TaGet(TaWouldSlot(f))
                        + ", fixed " + TaFixedSlot(f) + "=" + TaGet(TaFixedSlot(f)) + ", errors " + TaErrSlot(f) + "=" + TaGet(TaErrSlot(f));
                    if (f == kTaSwap) line += ", readd-failed " + kTaSwapLost + "=" + TaGet(kTaSwapLost);
                    if (f == kTaCasKeep) line += ", skipped " + kTaCasSkipped + "=" + TaGet(kTaCasSkipped);
                    if (f == kTaCluelessN) line += ", running " + sTaCluelessRunning;
                    if (f == kTaEff) line += ", pass-restored " + kTaEffRestored + "=" + TaGet(kTaEffRestored);
                    if (f == kTaTickets) line += ", events-deduped " + kTaTicketDeduped + "=" + TaGet(kTaTicketDeduped);
                    DiagLine(line);
                    lines.Add(line);
                }
                if (lines.Count == 0) return "traitaudit: result: no switch " + only;
                return string.Join("\n", lines.ToArray());
            }
            if (op == "names") return TaNamesCheck();
            if (op != "status") return "traitaudit <status|result [switch]|pass|names>";
            int now = -1;
            try { now = TaEmptyNow(); } catch (Exception) { TaErr(kTaCommodity); }
            int errors = 0;
            for (int f = 1; f <= kTaSwitches.Length; f++) errors += TaGet(TaErrSlot(f));
            return "traitaudit: status sims=" + sTaSims + " commodity-empty=" + sTaEmpty + " commodity-expected=" + sTaExpected + " rebuilt=" + TaGet(TaFixedSlot(kTaCommodity))
                + " neurotic-stale=" + TaGet(TaFixedSlot(kTaNeurotic)) + " opposite-self=" + TaGet(TaFixedSlot(kTaOpposite)) + " hidden-markers-added=" + kTaMarkers.Length
                + " hidden-markers-dropped=" + TaGet(TaFixedSlot(kTaMarker)) + " temp-swaps=" + TaGet(TaFixedSlot(kTaSwap)) + " temp-readd-failed=" + TaGet(kTaSwapLost) + " cas-rebound=" + TaGet(TaFixedSlot(kTaRebindN)) + " cas-kept=" + TaGet(TaFixedSlot(kTaCasKeep)) + " cas-keep-skipped=" + TaGet(kTaCasSkipped)
                + " jump-fixed=" + TaGet(TaFixedSlot(kTaJumpN)) + " clueless-started=" + TaGet(TaFixedSlot(kTaCluelessN)) + " clueless-running=" + sTaCluelessRunning + " delusional-removed=" + TaGet(TaFixedSlot(kTaDelusionalN)) + " eff-kept=" + TaGet(TaFixedSlot(kTaEff)) + " eff-restored=" + TaGet(kTaEffRestored) + " tickets-kept=" + TaGet(TaFixedSlot(kTaTickets)) + " ticket-events-deduped=" + TaGet(kTaTicketDeduped) + " commodity-empty-now=" + now + " errors=" + errors
                + " hooks=" + (EpSwapCount(typeof(TaNeuroticHook)) + EpSwapCount(typeof(TaInheritHook)) + EpSwapCount(typeof(TaOppositeHook)) + EpSwapCount(typeof(TaGameplayHook)) + EpSwapCount(typeof(TaSwapHook)) + EpSwapCount(typeof(TaSwapEndHook)) + EpSwapCount(typeof(TaRebindHook)) + EpSwapCount(typeof(TaCasKeepHook))
                    + EpSwapCount(typeof(TaJumpAddHook)) + EpSwapCount(typeof(TaJumpRemoveHook)) + EpSwapCount(typeof(TaEffectsHook)) + EpSwapCount(typeof(TaDelusionalHook)) + EpSwapCount(typeof(TaEffIncHook)) + EpSwapCount(typeof(TaEffRedHook)) + EpSwapCount(typeof(TaEffTraitHook)) + EpSwapCount(typeof(TaTicketHook)) + EpSwapCount(typeof(TaTicketWishHook))) + "/17"
                + " switches=" + TaSw("traitcommodityload") + TaSw("traitneuroticstale") + TaSw("traitmarkerinherit") + TaSw("traitoppositeself") + TaSw("traittempswap") + TaSw("traitcasrebind") + TaSw("traitcaskeep") + TaSw("traithatesjump") + TaSw("traitcluelesspet") + TaSw("traitdelusional") + TaSw("traitsocialeff") + TaSw("traitfestivaltickets")
                + (sTaMissing.Length > 0 ? " not-found=" + sTaMissing.Replace(' ', ',') : "");
        }

        // "names": 300 asks for traitsocialeff with both names from the code, and 300 the old way (the second name put together at each ask).
        // Same answers; the switch cache must not grow with the new way. The cache is built anew before, between and after.
        static uint TaAskTime(string name, string nameHh)
        {
            uint t = SrcNowUs();
            for (int i = 0; i < 300; i++) TaOn(name, nameHh ?? name + "hh", false);
            return SrcNowUs() - t;
        }

        static string TaNamesCheck()
        {
            const string kName = "traitsocialeff", kHh = "traitsocialeffhh";
            string line = kName + " names (switch " + (ShortcutOn(kName) ? "on" : "off") + "): ";
            SwitchesChanged();
            bool same = true;
            string built = kName;
            for (int i = 0; i < 2; i++) if (TaOn(kName, kHh, i > 0) != TaOn(built, built + "hh", i > 0)) same = false;
            SwitchesChanged();
            TaOn(kName, kHh, false);
            SwitchCache t = SwCurrent();
            if (t == null) return line + "the switch cache is off; verdict: SETUP";
            int at = t.Used;
            uint n1 = TaAskTime(kName, kHh);
            int grewNew = SwCurrent().Used - at;
            uint o1 = TaAskTime(kName, null);
            int grewOld = SwCurrent().Used - at - grewNew;
            int probe = SwCurrent().MaxProbe();
            SwitchesChanged();
            TaOn(kName, kHh, false);
            uint o2 = TaAskTime(kName, null);
            SwitchesChanged();
            TaOn(kName, kHh, false);
            uint n2 = TaAskTime(kName, kHh);
            line += "same answers " + same + ", 300 asks leave " + grewNew + " entries, the old way " + grewOld + " (longest search then " + probe + " steps), new/old " + n1 + "/" + o1 + " us, old/new " + o2 + "/" + n2
                + " us; verdict: " + (grewOld < 300 ? "SETUP (the old way left no entries)" : same && grewNew == 0 ? "FIXED" : "WRONG");
            DiagLine(line);
            return line;
        }

        static string TaSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static int TaEmptyNow()
        {
            if (sTaDesired == null || sTaAvoided == null) return -1;
            Dictionary<ulong, short[][]> cache = new Dictionary<ulong, short[][]>();
            int n = 0;
            foreach (SimDescription d in TaAllDescs())
            {
                TraitManager tm = d == null ? null : d.TraitManager;
                if (tm == null) continue;
                List<short> expD, expA;
                TaExpected(tm, cache, out expD, out expA);
                if (TraitAuditCore.EmptyButExpected(TaList(tm, sTaDesired).Count + TaList(tm, sTaAvoided).Count, expD.Count + expA.Count)) n++;
            }
            return n;
        }
    }
}
