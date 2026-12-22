using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Autonomy and motive fixes (docs/2034). Four EA defects, each behind a base switch (default on, never a household,
    // selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix keeps EA's own path)
    // that widens it to those Sims. simler90's core has the same code [verified, decompiled]. Rules: AutonomyFixCore.cs,
    // tools/selftest/autonomyfix. Nothing saved; the numbers are session statics read by AutonomyFixCheck.
    //
    // 1. funexittest: (a) the autonomous FunExit test (InteractionDefinition.Test -> Motives.FunInteractionTest(false))
    //    blocks at the user-directed human limits (kFunExit*) for every species, while the exit it guards
    //    (InteractionInstance.UpdateLoop -> FunExitCheck -> CheckMotivesForTimeToLeave) uses kAutonomousFunExit* for
    //    humans and kAutonomousPetFunExit* for pets. In the gap a Sim picks a FunExit activity and leaves on the first
    //    tick. The test now uses the exit's limits. EA's two in-interaction callers (playground, cocktail arcade) keep
    //    EA's test; funMaxed calls run EA's method. (b) CheckIfTimeToLeave's normal branch leaves for a motive the
    //    interaction itself satisfies (StressExitCheck and EA's fun-maxed branch do not): the hook returns false there,
    //    before EA's method would push the MotiveFail balloon.
    // 2. bedtimeenergydesire: InteractionScorer.HowMuchCommodityChangeIsDesired returns kDesireToGoToSleepWhenSleepy
    //    for any Energy change at bedtime (flat desire curve), a zero or negative change included. Kept for a gain
    //    only; a zero or negative change gets EA's own formula there (0). Not scaled by the change: Motives.
    //    EnergyGainRate is the bed's actual per-hour rate (mActualValue x mMultiplier), the scorer's change is the
    //    advertised mConstantChange, so the two are not in the same units (docs/2034 §2).
    // 3. resortpoolhygiene: Motive.UpdateMotiveWithDecay's -20/h Hygiene loss in an unchlorinated resort pool never runs:
    //    SwimmingInPool.InitPosture freezes Hygiene. After EA's Motives.UpdateMotives (MotiveBuf.cs hook, shared) the
    //    same condition applies the same rate through EA's Motives.SetValue, with the freeze lifted for that one write.
    // 4. decayfreezerestore: Motives.SetDecay(c, true), RestoreDecay(c) and RestoreDecays() turn decay on whatever froze
    //    it, so a swim, a rabbit-hole cleanup or an interaction's restore ends Pristine's, Stuffed's, Sanguine Snack's,
    //    Short Out's, Fairy Aura Failure's or (mermaids) Soaked's freeze while the buff stays. After EA's method, a motive whose freezing
    //    buff is still on the Sim is frozen again (EA's FreezeDecay, value kept). A buff's own OnRemoval runs after the
    //    buff left the manager (GenericManager.RemoveElement), so it still restores.
    // Observe-only counters for the A/B (counted with the switches on or off): fun-quick-exits (autonomous FunExit
    // interactions that leave on a motive within one sim-minute of starting, human / pet), bed-picks and
    // other-energy-picks (autonomous picks with an Energy output while ConsiderSleepingEvenWhenNotSleepy is true).
    public static partial class Fixes
    {
        // the private tunables the fixes read, cached once after the tuning loader ran (a FieldInfo read boxes)
        const int kAfxBladder = 0, kAfxEnergy = 1, kAfxHunger = 2, kAfxSocial = 3, kAfxPetBladder = 4, kAfxPetEnergy = 5, kAfxPetHunger = 6,
            kAfxPetSocial = 7, kAfxHorseThirst = 8, kAfxAlien = 9, kAfxBattery = 10, kAfxMaint = 11, kAfxCold = 12, kAfxHot = 13, kAfxPoolRate = 14, kAfxMaxHours = 15;
        static readonly string[] kAfxFieldNames = {
            "Motives.kAutonomousFunExitBladder", "Motives.kAutonomousFunExitEnergy", "Motives.kAutonomousFunExitHunger", "Motives.kAutonomousFunExitSocial",
            "Motives.kAutonomousPetFunExitBladder", "Motives.kAutonomousPetFunExitEnergy", "Motives.kAutonomousPetFunExitHunger", "Motives.kAutonomousPetFunExitSocial",
            "Motives.kAutonomousPetFunExitHorseThirst", "Motives.kAutonomousFunExitAlienBrainPower", "Motives.kAutonomousFunExitBatteryPower",
            "Motives.kAutonomousFunExitMaintenence", "Motives.kAutonomousFunExitSimTemperatureCold", "Motives.kAutonomousFunExitSimTemperatureHot",
            "Motive.kSwimmingInUnchlorinatedResortPoolHygieneAmount", "Motive.kMaxUpdateHoursBeforeAutoSatisfy" };
        static readonly FieldInfo sAfxMotivesSim = typeof(Motives).GetField("mSim", kInstAll);
        static FieldInfo[] sAfxFields;
        static float[] sAfxTun;  // null until read

        // the buffs whose OnAddition freezes decay, and the motives each one freezes (Motives.FreezeDecay) [verified, decompiled]
        static readonly Type[] kAfxFreezeBuffs = { typeof(BuffPristine), typeof(BuffStuffed), typeof(BuffSanguineSnack), typeof(BuffShortOut), typeof(BuffFairyAuraFailure), typeof(BuffSoaked) };
        static readonly CommodityKind[][] kAfxFreezeKinds = {
            new CommodityKind[] { CommodityKind.Hygiene },
            new CommodityKind[] { CommodityKind.Hunger },
            new CommodityKind[] { CommodityKind.VampireThirst },
            new CommodityKind[] { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Energy, CommodityKind.Social, CommodityKind.Fun },
            new CommodityKind[] { CommodityKind.AuraPower },
            new CommodityKind[] { CommodityKind.MermaidDermalHydration } };  // Soaked holds a mermaid's hydration at its maximum (docs/7003)
        const int kAfxPristineRow = 0;
        static ulong[][] sAfxFreezeGuids;  // per row, the guids of the buffs of that class (BuffManager.BuffDictionary), once

        static readonly int kSwAfxFun = SwSlot("funexittest"), kSwAfxFunHh = SwSlot("funexittesthh"),
            kSwAfxBed = SwSlot("bedtimeenergydesire"), kSwAfxBedHh = SwSlot("bedtimeenergydesirehh");

        static int sAfxQuickHuman, sAfxQuickPet, sAfxBedPicks, sAfxOtherEnergyPicks;   // observe only
        static int sAfxTestBlocks, sAfxKeeps, sAfxBedtime, sAfxPool, sAfxRefrozen, sAfxErrors;  // fix acted

        static void ApplyAutonomyFix()
        {
            sAfxFields = new FieldInfo[kAfxFieldNames.Length];
            for (int i = 0; i < kAfxFieldNames.Length; i++)
            {
                string n = kAfxFieldNames[i];
                int dot = n.IndexOf('.');
                FieldInfo f = (n.StartsWith("Motives.") ? typeof(Motives) : typeof(Motive)).GetField(n.Substring(dot + 1), kStaticAll);
                sAfxFields[i] = f != null && f.FieldType == typeof(float) ? f : null;
            }
            string miss = AfxMissing();
            // without Motives.mSim every Motives hook passes through (AfxSim null); without a tunable, the test part and the pool loss do
            if (miss.Length != 0) AppliedLog().Add("autonomyfix: not found:" + miss + " (the parts that read them pass through)");
            Patch(typeof(Motives), "FunInteractionTest", new Type[] { typeof(bool) }, typeof(AfxFunHook), "TestHook", "TestOrig");
            Patch(typeof(Motives), "CheckMotivesForTimeToLeave", new Type[] { typeof(Motives), typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(AfxFunHook), "LeaveAllHook", "LeaveAllOrig");
            Patch(typeof(Motives), "CheckIfTimeToLeave", new Type[] { typeof(Motives), typeof(bool), typeof(bool), typeof(CommodityKind), typeof(float), typeof(float), typeof(ReactionTypes), typeof(bool) }, typeof(AfxFunHook), "LeaveHook", "LeaveOrig");
            Patch(typeof(Motives), "SetDecay", new Type[] { typeof(CommodityKind), typeof(bool) }, typeof(AfxDecayHook), "SetDecayHook", "SetDecayOrig");
            Patch(typeof(Motives), "RestoreDecay", new Type[] { typeof(CommodityKind) }, typeof(AfxDecayHook), "RestoreHook", "RestoreOrig");
            Patch(typeof(Motives), "RestoreDecays", Type.EmptyTypes, typeof(AfxDecayHook), "RestoreAllHook", "RestoreAllOrig");
            Patch(typeof(InteractionScorer), "HowMuchCommodityChangeIsDesired", new Type[] { typeof(CommodityKind), typeof(float) }, typeof(AfxDesireHook), "DesireHook", "DesireOrig");
            Patch(typeof(AutonomyT), "PerformInteraction", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(AfxPickHook), "PickHook", "PickOrig");
        }

        static string AfxMissing()
        {
            string miss = sAfxMotivesSim == null ? " Motives.mSim" : "";
            if (sAfxFields == null) return miss;
            for (int i = 0; i < sAfxFields.Length; i++) if (sAfxFields[i] == null) miss += " " + kAfxFieldNames[i];
            return miss;
        }

        static bool AfxTunables()
        {
            if (sAfxTun != null) return true;
            if (sAfxFields == null || !Instantiator.TuningSet) return false;
            float[] v = new float[sAfxFields.Length];
            for (int i = 0; i < v.Length; i++)
            {
                if (sAfxFields[i] == null) return false;
                v[i] = (float)sAfxFields[i].GetValue(null);
            }
            sAfxTun = v;
            return true;
        }

        static Sim AfxSim(Motives m) { return m == null || sAfxMotivesSim == null ? null : sAfxMotivesSim.GetValue(m) as Sim; }

        static bool AfxBuffsReady()
        {
            if (sAfxFreezeGuids != null) return true;
            Dictionary<ulong, BuffInstance> d = BuffManager.BuffDictionary;
            if (d == null || d.Count == 0) return false;
            List<ulong>[] rows = new List<ulong>[kAfxFreezeBuffs.Length];
            for (int i = 0; i < rows.Length; i++) rows[i] = new List<ulong>();
            foreach (KeyValuePair<ulong, BuffInstance> kv in d)
            {
                Buff b = kv.Value == null ? null : kv.Value.mBuff;
                if (b == null) continue;
                for (int i = 0; i < kAfxFreezeBuffs.Length; i++) if (kAfxFreezeBuffs[i].IsInstanceOfType(b)) rows[i].Add(kv.Key);
            }
            ulong[][] g = new ulong[rows.Length][];
            for (int i = 0; i < rows.Length; i++) g[i] = rows[i].ToArray();
            sAfxFreezeGuids = g;
            return true;
        }

        static bool AfxAnyBuff(BuffManager bm, ulong[] guids)
        {
            if (bm == null) return false;
            for (int i = 0; i < guids.Length; i++) if (bm.HasElement(guids[i])) return true;
            return false;
        }

        // ---- 1. funexittest ----------------------------------------------------------------------------------------
        // EA's FunInteractionTest(funMaxed: false) with the limits CheckMotivesForTimeToLeave uses for an autonomous
        // interaction. 1 = blocked, 0 = not blocked, -1 = EA's method (not ready, scope, or an in-interaction caller).
        static int AfxFunTest(Motives self)
        {
            if (!AfxTunables()) return -1;
            Sim sim = AfxSim(self);
            if (sim == null || sim.SimDescription == null || sim.Motives == null) return -1;
            InteractionInstance cur = sim.CurrentInteraction;
            // EA's other two callers run inside an interaction on these objects (exit checks, not the autonomous test)
            if (cur != null && cur.InteractionObjectPair != null && (cur.Target is PlayGroundObject || cur.Target is CocktailTableArcadeMachine)) return -1;
            if (!AutonomyFixCore.Applies(SwOn(kSwAfxFun), SwOn(kSwAfxFunHh), IsPlayerSim(sim))) return -1;
            float[] v = sAfxTun;
            Motives motives = sim.Motives;  // EA reads mSim.Motives
            bool human = sim.IsHuman;
            if (motives.GetValue(CommodityKind.Bladder) <= AutonomyFixCore.SpeciesLimit(human, v[kAfxBladder], v[kAfxPetBladder])) return 1;
            if (!sim.HasBuffsToPreventSleepiness() && motives.GetValue(CommodityKind.Energy) <= AutonomyFixCore.SpeciesLimit(human, v[kAfxEnergy], v[kAfxPetEnergy])) return 1;
            if (motives.GetValue(CommodityKind.Hunger) <= AutonomyFixCore.SpeciesLimit(human, v[kAfxHunger], v[kAfxPetHunger])) return 1;
            if (motives.GetValue(CommodityKind.Social) <= AutonomyFixCore.SpeciesLimit(human, v[kAfxSocial], v[kAfxPetSocial])) return 1;
            if (sim.IsHorse && motives.GetValue(CommodityKind.HorseThirst) <= v[kAfxHorseThirst]) return 1;
            if (sim.SimDescription.IsAlien && motives.GetValue(CommodityKind.AlienBrainPower) <= v[kAfxAlien]) return 1;
            if (sim.SimDescription.IsEP11Bot)
            {
                if (motives.GetValue(CommodityKind.BatteryPower) <= v[kAfxBattery]) return 1;
                if (motives.GetValue(CommodityKind.Maintenence) <= v[kAfxMaint]) return 1;
            }
            if (GameUtils.IsInstalled(ProductVersion.EP8) && AutonomyFixCore.TempOut(motives.GetValue(CommodityKind.Temperature), v[kAfxCold], v[kAfxHot])) return 1;
            return 0;
        }

        // (b): true = stay, the hook answers false without running EA's method (which would push the MotiveFail balloon).
        static bool AfxStay(Motives self, bool funMaxed, CommodityKind c, float funExitNormal, bool negate)
        {
            Motive mo = self.GetMotive(c);  // EA: mMotives.TryGetValue
            bool crosses = mo != null && AutonomyFixCore.Crosses(mo.Value, funExitNormal, negate);
            if (!crosses) return false;
            Sim sim = AfxSim(self);
            InteractionInstance cur = sim == null ? null : sim.CurrentInteraction;
            if (cur == null || !AutonomyFixCore.StayForSatiable(crosses, cur.IsInteractionProvidingSatiableMotive(c))) return false;
            if (!AutonomyFixCore.Applies(SwOn(kSwAfxFun), SwOn(kSwAfxFunHh), IsPlayerSim(sim))) return false;
            if (!funMaxed || cur.IsInteractionProvidingBenefit()) sAfxKeeps++;  // EA's normal branch would have left
            return true;
        }

        // fun-quick-exits: CheckMotivesForTimeToLeave said leave, for an autonomous FunExit interaction in its first minute
        static void AfxNoteQuick(Motives self, InteractionInstance i, bool funMaxed)
        {
            InteractionObjectPair iop = i.InteractionObjectPair;
            InteractionTuning t = iop == null ? null : iop.Tuning;
            if (t == null || t.mTradeoff == null || !t.mTradeoff.FunExit) return;
            if (funMaxed && i.HasInteractionBeenRunningLongEnoughToConsiderFunExit) return;  // EA's fun-maxed exit, not a motive
            if (!AutonomyFixCore.QuickExit(SimClock.ElapsedTime(TimeUnit.Minutes, i.InteractionStartedAt))) return;
            Sim sim = AfxSim(self);
            if (sim == null) return;
            if (sim.IsHuman) sAfxQuickHuman++; else sAfxQuickPet++;
        }

        public class AfxFunHook
        {
            public bool TestHook(bool funMaxed)
            {
                if (funMaxed || !SwOn(kSwAfxFun)) return TestOrig(funMaxed);
                int r = -1;
                try { r = AfxFunTest((Motives)(object)this); } catch (Exception) { sAfxErrors++; r = -1; }
                if (r < 0) return TestOrig(funMaxed);
                if (r == 1 && !OnWorker() && !TestOrig(funMaxed)) sAfxTestBlocks++;  // blocked where EA's limits let it through
                return r == 1;
            }
            public bool TestOrig(bool funMaxed) { return false; } // receives Motives.FunInteractionTest's original header

            public bool LeaveAllHook(Motives motives, InteractionInstance interaction, bool funMaxed, bool autonomous)
            {
                bool leave = LeaveAllOrig(motives, interaction, funMaxed, autonomous);
                if (leave && autonomous && interaction != null)
                {
                    try { AfxNoteQuick((Motives)(object)this, interaction, funMaxed); } catch (Exception) { sAfxErrors++; }
                }
                return leave;
            }
            public bool LeaveAllOrig(Motives motives, InteractionInstance interaction, bool funMaxed, bool autonomous) { return false; } // receives Motives.CheckMotivesForTimeToLeave's original header

            public bool LeaveHook(Motives simMotives, bool longEnough, bool funMaxed, CommodityKind commodity, float funExitNormal, float funExitMaxed, ReactionTypes reaction, bool negateValue)
            {
                bool stay = false;
                if (SwOn(kSwAfxFun))
                {
                    try { stay = AfxStay((Motives)(object)this, funMaxed, commodity, funExitNormal, negateValue); } catch (Exception) { sAfxErrors++; stay = false; }
                }
                if (stay) return false;
                return LeaveOrig(simMotives, longEnough, funMaxed, commodity, funExitNormal, funExitMaxed, reaction, negateValue);
            }
            public bool LeaveOrig(Motives simMotives, bool longEnough, bool funMaxed, CommodityKind commodity, float funExitNormal, float funExitMaxed, ReactionTypes reaction, bool negateValue) { return false; } // receives Motives.CheckIfTimeToLeave(8 args)'s original header
        }

        // ---- 2. bedtimeenergydesire -------------------------------------------------------------------------------
        static float AfxBedtime(InteractionScorer scorer, float change, float ea)
        {
            float want = AutonomyFixCore.BedtimeDesire(true, change, ea, AutonomyT.kDesireToGoToSleepWhenSleepy);
            if (want == ea) return ea;
            if (!AutonomyFixCore.Applies(SwOn(kSwAfxBed), SwOn(kSwAfxBedHh), IsPlayerSim(scorer.Actor))) return ea;
            if (!OnWorker()) sAfxBedtime++;
            return want;
        }

        public class AfxDesireHook
        {
            // hot path (every scored commodity change): one compare for anything but Energy
            public float DesireHook(CommodityKind c, float change)
            {
                float ea = DesireOrig(c, change);
                if (c != CommodityKind.Energy || change > 0f || ea != AutonomyT.kDesireToGoToSleepWhenSleepy) return ea;
                try { return AfxBedtime((InteractionScorer)(object)this, change, ea); } catch (Exception) { sAfxErrors++; return ea; }
            }
            public float DesireOrig(CommodityKind c, float change) { return 0f; } // receives InteractionScorer.HowMuchCommodityChangeIsDesired's original header
        }

        // bed-picks / other-energy-picks: an autonomous pick (not a reaction) with an Energy output, at bedtime
        static void AfxNotePick(AutonomyT a, InteractionInstance i)
        {
            InteractionObjectPair iop = i.InteractionObjectPair;
            InteractionTuning t = iop == null ? null : iop.Tuning;
            List<CommodityChange> outs = t == null || t.mTradeoff == null ? null : t.mTradeoff.mOutputs;
            if (outs == null) return;
            bool energy = false;
            for (int k = 0; k < outs.Count && !energy; k++) energy = outs[k] != null && outs[k].Commodity == CommodityKind.Energy;
            if (!energy || !a.ConsiderSleepingEvenWhenNotSleepy()) return;
            if (i is BedSleep) sAfxBedPicks++; else sAfxOtherEnergyPicks++;
        }

        public class AfxPickHook
        {
            public void PickHook(InteractionInstance interactionInstance, bool isReaction)
            {
                if (!isReaction && interactionInstance != null)
                {
                    try { AfxNotePick((AutonomyT)(object)this, interactionInstance); } catch (Exception) { sAfxErrors++; }
                }
                PickOrig(interactionInstance, isReaction);
            }
            public void PickOrig(InteractionInstance interactionInstance, bool isReaction) { } // receives Autonomy.PerformInteraction's original header
        }

        // ---- 3. resortpoolhygiene ---------------------------------------------------------------------------------
        // Called by MotiveBuf.cs MotivesUpdateHook (Motives.UpdateMotives, one hook per method) after EA's update, for a
        // Sim in the SwimmingInPool posture.
        static void AfxPoolHygiene(Sim sim, float simMinutesPassed)
        {
            if (sim.HasBeenDestroyed || !ShortcutOn("resortpoolhygiene")) return;
            Posture p = sim.Posture;
            Pool pool = p == null ? null : p.Container as Pool;
            Lot lot = pool == null ? null : pool.LotCurrent;
            if (lot == null || !p.Satisfies(CommodityKind.SwimmingInPool, p.Container) || !AfxTunables()) return;
            Motives ms = sim.Motives;
            Motive hyg = ms == null ? null : ms.GetMotive(CommodityKind.Hygiene);
            if (hyg == null) return;
            float hours = simMinutesPassed / 60f;
            bool pristine = AfxBuffsReady() && AfxAnyBuff(sim.BuffManager, sAfxFreezeGuids[kAfxPristineRow]);
            if (!AutonomyFixCore.PoolLoss(lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort, pool.IsChlorinated, !hyg.HasDecay, pristine,
                sim.Autonomy != null && sim.Autonomy.IsRunningHighLODSimulation, AutonomyRestrictions.IsMotiveDecayEnabled(sim), hours, sAfxTun[kAfxMaxHours])) return;
            if (!AutonomyFixCore.Applies(true, ShortcutOn("resortpoolhygienehh"), IsPlayerSim(sim))) return;
            float target = AutonomyFixCore.PoolTarget(hyg.Value, sAfxTun[kAfxPoolRate], hours);
            hyg.SetDecay(true);  // EA's SetValue writes only while decay is on; the swim freeze is put back right after
            try { ms.SetValue(CommodityKind.Hygiene, target, hours); }
            finally { hyg.SetDecay(false); }
            sAfxPool++;
        }

        static void AfxPoolHygieneSafe(Sim sim, float simMinutesPassed)
        {
            try { AfxPoolHygiene(sim, simMinutesPassed); } catch (Exception) { sAfxErrors++; }
        }

        // ---- 4. decayfreezerestore --------------------------------------------------------------------------------
        // After EA's restore of c (all = every motive): freeze again each motive of the table whose buff is on the Sim.
        static void AfxRefreeze(Motives self, CommodityKind c, bool all)
        {
            if (!ShortcutOn("decayfreezerestore") || !AfxBuffsReady()) return;
            Sim sim = AfxSim(self);
            if (sim == null || sim.HasBeenDestroyed || sim.BuffManager == null) return;
            int gate = -1;
            for (int r = 0; r < kAfxFreezeKinds.Length; r++)
            {
                CommodityKind[] kinds = kAfxFreezeKinds[r];
                bool hit = all;
                for (int k = 0; k < kinds.Length && !hit; k++) hit = kinds[k] == c;
                if (!hit) continue;
                bool active = AfxAnyBuff(sim.BuffManager, sAfxFreezeGuids[r]);
                for (int k = 0; k < kinds.Length; k++)
                {
                    if (!all && kinds[k] != c) continue;
                    Motive mo = self.GetMotive(kinds[k]);
                    if (!AutonomyFixCore.Refreeze(active, mo != null && mo.HasDecay)) continue;
                    if (gate < 0) gate = AutonomyFixCore.Applies(ShortcutOn("decayfreezerestore"), ShortcutOn("decayfreezerestorehh"), IsPlayerSim(sim)) ? 1 : 0;
                    if (gate == 0) return;
                    self.FreezeDecay(kinds[k], false);  // EA's freeze, value kept
                    sAfxRefrozen++;
                }
            }
        }

        static void AfxRefreezeSafe(Motives self, CommodityKind c, bool all)
        {
            try { AfxRefreeze(self, c, all); } catch (Exception) { sAfxErrors++; }
        }

        public class AfxDecayHook
        {
            public void SetDecayHook(CommodityKind c, bool decay)
            {
                SetDecayOrig(c, decay);
                if (decay) AfxRefreezeSafe((Motives)(object)this, c, false);
            }
            public void SetDecayOrig(CommodityKind c, bool decay) { } // receives Motives.SetDecay's original header

            public void RestoreHook(CommodityKind commodity)
            {
                RestoreOrig(commodity);
                AfxRefreezeSafe((Motives)(object)this, commodity, false);
            }
            public void RestoreOrig(CommodityKind commodity) { } // receives Motives.RestoreDecay's original header

            public void RestoreAllHook()
            {
                RestoreAllOrig();
                AfxRefreezeSafe((Motives)(object)this, CommodityKind.None, true);
            }
            public void RestoreAllOrig() { } // receives Motives.RestoreDecays' original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string AfxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (9 on a full install: 3 fun, 1 desire, 1 pick, 3 decay, MotiveBuf's shared one), the
        // observe-only A/B counters, and per switch how often the fix acted this session (funexittest: test blocks +
        // exits kept). 'reset' zeroes the counters first (one A/B arm).
        public static string AutonomyFixCheck(string op)
        {
            if (op == "reset") sAfxQuickHuman = sAfxQuickPet = sAfxBedPicks = sAfxOtherEnergyPicks = sAfxTestBlocks = sAfxKeeps = sAfxBedtime = sAfxPool = sAfxRefrozen = sAfxErrors = 0;
            else if (op != "status") return "autonomyfix <status|reset>";
            int hooks = EpSwapCount(typeof(AfxFunHook)) + EpSwapCount(typeof(AfxDesireHook)) + EpSwapCount(typeof(AfxPickHook)) + EpSwapCount(typeof(AfxDecayHook))
                + EpSwapCount(typeof(MotivesUpdateHook));
            string missing = AfxMissing().Trim();
            return "autonomyfix: status hooks=" + hooks + "/9 fun-quick-exits-human=" + sAfxQuickHuman + " fun-quick-exits-pet=" + sAfxQuickPet
                + " bed-picks=" + sAfxBedPicks + " other-energy-picks=" + sAfxOtherEnergyPicks
                + " fix-acted: funexittest=" + sAfxTestBlocks + "+" + sAfxKeeps + " bedtimeenergydesire=" + sAfxBedtime + " resortpoolhygiene=" + sAfxPool
                + " decayfreezerestore=" + sAfxRefrozen + " errors=" + sAfxErrors + " not-found=" + (missing.Length == 0 ? "none" : missing)
                + " switches=" + AfxSw("funexittest") + AfxSw("bedtimeenergydesire") + AfxSw("resortpoolhygiene") + AfxSw("decayfreezerestore");
        }
    }
}
