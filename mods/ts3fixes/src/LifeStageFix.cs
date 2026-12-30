using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Life-stage fixes (docs/2037). Eight EA defects in aging, death and pregnancy, each behind a base switch and an `...hh` switch that
    // widens it to household, selected and unknown-scope Sims. Defaults (Instantiator.cs): only resurrectmarryable and
    // lifefruitextend (base and hh) are ON; lifespantext (options text only) has no hh switch. simler90's
    // core has the same code in every place [verified, decompiled]. Rules: LifeStageFixCore.cs, tools/selftest/lifestagefix.
    // Nothing saved. resurrectmarryable and lifefruitextend count in PatchCounters (would / fixed / errors); the other
    // numbers are statics read by LifeStageFixCheck.
    //
    // 1. resurrectmarryable: death sets Marryable and Contactable off; Urnstone.GhostToSim puts back only Contactable
    //    (GhostToPlayableGhost puts back both). After EA's GhostToSim a living Sim gets Marryable back.
    // 2. npcageoccult: an age-up without a Sim (AgeUp.Execute, CreatedSim null: NPCs, boarding school) is finished in
    //    AgingState.PreInstantiateSim, which never runs the occult block of the interactive AgeUp (vampire re-added for
    //    a baby or teen, mermaid re-added for a new toddler or teen, a new tail for teen or older). The block runs after
    //    EA's PreInstantiateSim, extended in AgeUpAbortHook (AgeUpAbort.cs), the method's one hook.
    // 3. twingenderdraw: after the doctor's gender reveal, twin 2 gets the reveal's draw again (same sex). The hook on
    //    Pregnancy.DetermineGenderOfBaby(Random) uses up one draw when the gender is already set.
    // 4. lifefruitextend: AgingState.ExtendElderLifeSpan past the elder minimum drops a larger stored extension. After
    //    EA's method the extension is kept at the one before plus the days at least.
    // 5. tripregnancymerge: Pregnancy.StartFromMerge (a pregnancy that began on a trip) keeps only the dad and his death
    //    type. The other fields EA's ExportContent carries come over, and the dad's occult types from his description.
    //    Extended in DdPregMergeHook (DeadRefsDescRev.cs), the method's one hook.
    // 6. supervampelder: AgingManager.SimIsCloseToAging lets a Super Vampire elder die of old age (its MiniSimDescription
    //    twin does not). A Super Vampire elder is not old enough.
    // 7. petaginground: SetAgingLengthFromOptions rounds a pet's stage length to 0.1 aging year at load (Epic: 2 or 3
    //    days become 0). After EA's method the stage is set again, unrounded, with EA's SetAgingStageLength. The setting
    //    is shared by household pets and others: it needs both switches.
    // 9. lifespantext: GetAverageSimLifespanInDays(level) reads the elder death chance of the live setting, not of the
    //    level the options panel asks about. The days past the elder minimum are swapped for the level's own.
    public static partial class Fixes
    {
        static readonly FieldInfo sLsfGender = typeof(Pregnancy).GetField("mGender", kInstAll);
        static readonly FieldInfo sLsfExt = typeof(AgingState).GetField("ElderLifeSpanExtensionInSimDays", kInstAll);
        static readonly FieldInfo sLsfDadOccult = typeof(Pregnancy).GetField("mDadOccultType", kInstAll);
        static readonly FieldInfo[] sLsfMerge = LsfFields(typeof(Pregnancy), LifeStageFixCore.kMergeCopy);
        static readonly FieldInfo[] sLsfChance = LsfFields(typeof(AgingManager), new string[] { "kChancePerDayElderWillDieShort",
            "kChancePerDayElderWillDieMedium", "kChancePerDayElderWillDieNormal", "kChancePerDayElderWillDieLong", "kChancePerDayElderWillDieEpic" });
        const int kLsfMarry = 9604, kLsfFruit = 9607;  // each: would (EA's result stands) / fixed / errors
        static void LsfCount(int slot) { PatchCounters()[slot]++; }
        static int sLsfOccult, sLsfOutfitSkips, sLsfTwin, sLsfTrip, sLsfVamp, sLsfPet, sLsfText, sLsfErrors;

        static FieldInfo[] LsfFields(Type t, string[] names)
        {
            FieldInfo[] f = new FieldInfo[names.Length];
            for (int i = 0; i < names.Length; i++) f[i] = t.GetField(names[i], kInstAll | kStaticAll);
            return f;
        }

        static string LsfMissing()
        {
            string m = (sLsfGender == null ? " Pregnancy.mGender" : "") + (sLsfExt == null ? " AgingState.ElderLifeSpanExtensionInSimDays" : "")
                + (sLsfDadOccult == null ? " Pregnancy.mDadOccultType" : "") + (sAuDesc == null ? " AgingState.SimDescription" : "");
            for (int i = 0; i < sLsfMerge.Length; i++) if (sLsfMerge[i] == null) m += " Pregnancy." + LifeStageFixCore.kMergeCopy[i];
            foreach (FieldInfo f in sLsfChance) if (f == null) { m += " AgingManager.kChancePerDayElderWillDie*"; break; }
            return m;
        }

        static void ApplyLifeStageFix()
        {
            string m = LsfMissing();
            if (m.Length != 0) AppliedLog().Add("lifestagefix: not found:" + m);
            Patch(typeof(Urnstone), "GhostToSim", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(LsfGhostHook), "GhostHook", "GhostOrig");
            Patch(typeof(Pregnancy), "DetermineGenderOfBaby", new Type[] { typeof(Random) }, typeof(LsfGenderHook), "GenderHook", "GenderOrig");
            Patch(typeof(AgingState), "ExtendElderLifeSpan", new Type[] { typeof(float) }, typeof(LsfFruitHook), "ExtendHook", "ExtendOrig");
            Patch(typeof(AgingManager), "SimIsCloseToAging", new Type[] { typeof(AgingState), typeof(float) }, typeof(LsfCloseHook), "CloseHook", "CloseOrig");
            Patch(typeof(AgingManager), "SetAgingLengthFromOptions", new Type[] { typeof(string), typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags), typeof(float) }, typeof(LsfPetAgingHook), "OptionsHook", "OptionsOrig");
            Patch(typeof(AgingManager), "GetAverageSimLifespanInDays", new Type[] { typeof(int) }, typeof(LsfLifespanHook), "AverageHook", "AverageOrig");
        }

        static SimDescription LsfDesc(AgingState st) { return st == null || sAuDesc == null ? null : sAuDesc.GetValue(st) as SimDescription; }

        // ---- 1. resurrectmarryable -----------------------------------------------------------------------------------
        // Catches and counts here: GhostHook's IL is frozen (below).
        static void LsfMarry(Sim sim)
        {
            try { LsfMarryNow(sim); } catch (Exception) { LsfCount(kLsfMarry + 2); }
        }

        static void LsfMarryNow(Sim sim)
        {
            SimDescription sd = sim == null ? null : sim.SimDescription;
            if (sd == null || !LifeStageFixCore.MarryAfterGhost(sd.IsGhost, sd.Marryable)) return;
            if (!LifeStageFixCore.Applies(ShortcutOn("resurrectmarryable"), ShortcutOn("resurrectmarryablehh"), IsPlayerSim(sim))) { LsfCount(kLsfMarry); return; }
            sd.Marryable = true;  // as EA's GhostToPlayableGhost
            LsfCount(kLsfMarry + 1);
        }

        public class LsfGhostHook
        {
            // IL frozen as released in v0.3.5 to v0.3.7, a save holds its frame by name and checksum (tools/selftest/hookbodies). The
            // checksum equals BfxSingedHook.AddHook's, as released: keep the two alike.
            public void GhostHook(Sim sim, bool bResetAge, bool modifyHousehold)
            {
                GhostOrig(sim, bResetAge, modifyHousehold);
                try { LsfMarry(sim); } catch (Exception) { sLsfErrors++; }
            }
            public void GhostOrig(Sim sim, bool bResetAge, bool modifyHousehold) { } // receives Urnstone.GhostToSim's original header
        }

        // Loaded Sims that look resurrected and are still not marryable (count only, see LifeStageFixCore.StuckUnmarryable).
        static int LsfStuckCount()
        {
            int n = 0;
            if (Household.sHouseholdList == null) return 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsServiceNpcHousehold || h.AllSimDescriptions == null) continue;
                foreach (SimDescription sd in h.AllSimDescriptions)
                    if (sd != null && LifeStageFixCore.StuckUnmarryable(!sd.IsGhost && !sd.IsDead, sd.IsHuman, sd.YoungAdultOrAbove, sd.Marryable, sd.Contactable, false, sd.IsGenie)) n++;
            }
            return n;
        }

        // ---- 2. npcageoccult (called from AgeUpAbortHook.PreHook) ---------------------------------------------------
        // The age before EA's PreInstantiateSim; None when no deferred age-up is pending or the Sim has neither occult.
        static CASAgeGenderFlags LsfAgeBefore(AgingState st)
        {
            try
            {
                if (st == null || !ShortcutOn("npcageoccult") || !st.WillAgeUpOnInstantiation) return CASAgeGenderFlags.None;
                SimDescription sd = LsfDesc(st);
                return sd == null || sd.OccultManager == null || (!sd.IsVampire && !sd.IsMermaid) ? CASAgeGenderFlags.None : sd.Age;
            }
            catch (Exception) { sLsfErrors++; return CASAgeGenderFlags.None; }
        }

        // The category and index of the outfit PreInstantiateSim hands to Instantiate, so a re-made outfit can be found.
        static bool LsfFindOutfit(SimDescription sd, ResourceKey key, out OutfitCategories cat, out int idx)
        {
            cat = default(OutfitCategories);
            idx = -1;
            foreach (OutfitCategories c in Enum.GetValues(typeof(OutfitCategories)))
            {
                int n = 0;
                try { n = sd.GetOutfitCount(c); } catch (Exception) { n = 0; }
                for (int i = 0; i < n; i++)
                {
                    SimOutfit o = sd.GetOutfit(c, i);
                    if (o != null && o.Key == key) { cat = c; idx = i; return true; }
                }
            }
            return false;
        }

        static void LsfAgeAfter(AgingState st, CASAgeGenderFlags oldAge, ref ResourceKey outfitKey)
        {
            try
            {
                SimDescription sd = LsfDesc(st);
                if (sd == null || sd.Age == oldAge || sd.OccultManager == null) return;
                bool baby = oldAge == CASAgeGenderFlags.Baby;
                int steps = LifeStageFixCore.OccultSteps(baby, oldAge == CASAgeGenderFlags.Teen, sd.Toddler, sd.Teen, sd.TeenOrAbove, sd.IsVampire, sd.IsMermaid);
                if (steps == 0) return;
                if (!LifeStageFixCore.Applies(ShortcutOn("npcageoccult"), ShortcutOn("npcageocculthh"), IsPlayerDesc(sd))) return;
                if ((steps & LifeStageFixCore.kVampire) != 0)
                {
                    // a baby's vampire outfit re-makes (and releases) every outfit: Instantiate must get the new key
                    OutfitCategories cat = default(OutfitCategories);
                    int idx = -1;
                    if ((steps & LifeStageFixCore.kVampireOutfit) == 0 || LsfFindOutfit(sd, outfitKey, out cat, out idx))
                    {
                        try { sd.OccultManager.AddOccultType(OccultTypes.Vampire, baby, false, true); }  // EA's AgeUp: addOutfit for a baby
                        finally
                        {
                            // the outfits may be re-made before a later step of AddOccultType throws: move the key anyway
                            SimOutfit o = idx >= 0 ? sd.GetOutfit(cat, idx) : null;
                            if (o != null) outfitKey = o.Key;
                        }
                    }
                    else sLsfOutfitSkips++;
                }
                if ((steps & LifeStageFixCore.kMermaid) != 0) sd.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, true);
                if ((steps & LifeStageFixCore.kTail) != 0) OccultMermaid.CreateTailOutfit(sd);
                sLsfOccult++;
            }
            catch (Exception) { sLsfErrors++; }
        }

        // ---- 3. twingenderdraw -------------------------------------------------------------------------------------
        static bool LsfTwinSkip(Pregnancy p)
        {
            if (p == null || sLsfGender == null || !ShortcutOn("twingenderdraw")) return false;
            if (!LifeStageFixCore.TwinSkip((CASAgeGenderFlags)sLsfGender.GetValue(p) != CASAgeGenderFlags.None)) return false;
            if (!LifeStageFixCore.Applies(ShortcutOn("twingenderdraw"), ShortcutOn("twingenderdrawhh"), IsPlayerSim(p.Mom))) return false;
            sLsfTwin++;
            return true;
        }

        public class LsfGenderHook
        {
            public CASAgeGenderFlags GenderHook(Random gen)
            {
                try { if (LsfTwinSkip((Pregnancy)(object)this) && gen != null) gen.NextDouble(); } catch (Exception) { sLsfErrors++; }
                return GenderOrig(gen);
            }
            public CASAgeGenderFlags GenderOrig(Random gen) { return CASAgeGenderFlags.None; } // receives Pregnancy.DetermineGenderOfBaby(Random)'s original header
        }

        // ---- 4. lifefruitextend ------------------------------------------------------------------------------------
        static float LsfExtBefore(AgingState st)
        {
            if (st == null || sLsfExt == null) return float.NaN;  // read with the switch off too (would)
            return (float)sLsfExt.GetValue(st);
        }

        static void LsfExtAfter(AgingState st, float before, float days)
        {
            SimDescription sd = LsfDesc(st);
            if (sd == null) return;
            float ea = (float)sLsfExt.GetValue(st);
            float fix = LifeStageFixCore.FruitExtension(before, ea, days);
            if (fix == ea) return;
            if (!LifeStageFixCore.Applies(ShortcutOn("lifefruitextend"), ShortcutOn("lifefruitextendhh"), IsPlayerDesc(sd))) { LsfCount(kLsfFruit); return; }
            sLsfExt.SetValue(st, fix);
            LsfCount(kLsfFruit + 1);
        }

        public class LsfFruitHook
        {
            public void ExtendHook(float simDaysToExtendLifeBy)
            {
                float before = float.NaN;
                try { before = LsfExtBefore((AgingState)(object)this); } catch (Exception) { LsfCount(kLsfFruit + 2); before = float.NaN; }
                ExtendOrig(simDaysToExtendLifeBy);
                if (float.IsNaN(before)) return;
                try { LsfExtAfter((AgingState)(object)this, before, simDaysToExtendLifeBy); } catch (Exception) { LsfCount(kLsfFruit + 2); }
            }
            public void ExtendOrig(float simDaysToExtendLifeBy) { } // receives AgingState.ExtendElderLifeSpan's original header
        }

        // ---- 5. tripregnancymerge (called from DdPregMergeHook.MergeHook) ------------------------------------------
        static void LsfMergeAfter(Sim woman, Pregnancy incoming)
        {
            try
            {
                if (woman == null || incoming == null || !ShortcutOn("tripregnancymerge")) return;
                Pregnancy p = woman.SimDescription == null ? null : woman.SimDescription.Pregnancy;
                if (p == null || p == incoming) return;
                if (!LifeStageFixCore.Applies(ShortcutOn("tripregnancymerge"), ShortcutOn("tripregnancymergehh"), IsPlayerSim(woman))) return;
                foreach (FieldInfo f in sLsfMerge) if (f != null) f.SetValue(p, f.GetValue(incoming));
                SimDescription dad = SimDescription.Find(p.DadDescriptionId);
                if (dad != null && dad.OccultManager != null && sLsfDadOccult != null) sLsfDadOccult.SetValue(p, dad.OccultManager.CurrentOccultTypes);
                sLsfTrip++;
            }
            catch (Exception) { sLsfErrors++; }
        }

        // ---- 6. supervampelder -------------------------------------------------------------------------------------
        static bool LsfVampKeep(AgingState state)
        {
            if (state == null || !ShortcutOn("supervampelder")) return false;
            SimDescription sd = LsfDesc(state);
            if (sd == null || !sd.Elder) return false;  // the trait test only for elders (hot path: every aging check)
            if (!LifeStageFixCore.SuperVampKeep(true, sd.HasTrait(TraitNames.SuperVampire))) return false;
            if (!LifeStageFixCore.Applies(ShortcutOn("supervampelder"), ShortcutOn("supervampelderhh"), IsPlayerDesc(sd))) return false;
            sLsfVamp++;
            return true;
        }

        public class LsfCloseHook
        {
            public bool CloseHook(AgingState state, float howCloseInDays)
            {
                bool keep = false;
                try { keep = LsfVampKeep(state); } catch (Exception) { sLsfErrors++; keep = false; }
                if (keep) return false;  // as EA's MiniSimDescription path: a Super Vampire elder does not die of old age
                return CloseOrig(state, howCloseInDays);
            }
            public bool CloseOrig(AgingState state, float howCloseInDays) { return false; } // receives AgingManager.SimIsCloseToAging's original header
        }

        // ---- 7. petaginground --------------------------------------------------------------------------------------
        static void LsfPetAging(string key, CASAgeGenderFlags species, CASAgeGenderFlags age)
        {
            if (key == null || !ShortcutOn("petaginground")) return;
            if (!LifeStageFixCore.Applies(ShortcutOn("petaginground"), ShortcutOn("petagingroundhh"), true)) return;  // one value for every pet of that species and age
            AgingManager mgr = AgingManager.Singleton;
            if (mgr == null) return;
            uint days = 0u;
            OptionsModel.GetOptionSetting(key, out days);  // EA's own read, after EA raised it to kMinAgingDays
            float years = mgr.SimDaysToAgingYears(days);
            if (!LifeStageFixCore.PetRoundOff(days, years)) return;
            mgr.SetAgingStageLength(species, age, years);  // as the human path and OptionsModel.SetAgingStageLength
            sLsfPet++;
        }

        public class LsfPetAgingHook
        {
            public static void OptionsHook(string key, CASAgeGenderFlags species, CASAgeGenderFlags age, float defaultValue)
            {
                OptionsOrig(key, species, age, defaultValue);
                try { LsfPetAging(key, species, age); } catch (Exception) { sLsfErrors++; }
            }
            public static void OptionsOrig(string key, CASAgeGenderFlags species, CASAgeGenderFlags age, float defaultValue) { } // receives AgingManager.SetAgingLengthFromOptions's original header
        }

        // ---- 9. lifespantext ---------------------------------------------------------------------------------------
        static float LsfLifespan(AgingManager mgr, int spanLevel, float ea)
        {
            if (mgr == null || !ShortcutOn("lifespantext")) return ea;
            FieldInfo f = sLsfChance[spanLevel >= 0 && spanLevel < sLsfChance.Length ? spanLevel : 2];  // EA's switch: other levels read Normal
            if (f == null) return ea;
            float fix = LifeStageFixCore.LifespanDays(ea, mgr.GetChancePerDayElderWillDie(CASAgeGenderFlags.Human, false, false), (float)f.GetValue(null));
            if (fix != ea) sLsfText++;
            return fix;
        }

        public class LsfLifespanHook
        {
            public float AverageHook(int spanLevel)
            {
                float ea = AverageOrig(spanLevel);
                try { return LsfLifespan((AgingManager)(object)this, spanLevel, ea); } catch (Exception) { sLsfErrors++; return ea; }
            }
            public float AverageOrig(int spanLevel) { return 0f; } // receives AgingManager.GetAverageSimLifespanInDays's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string LsfSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install: 6 here, the PreInstantiateSim and StartFromMerge hooks they
        // extend) and, per fix, how often it acted this session; stuck-unmarryable counts loaded Sims that look
        // resurrected before this fix (never repaired); outfit-skips counts vampire babies whose outfit key was not found.
        // 'result:<resurrectmarryable|lifefruitextend>': that fix's counters, also written to ts3native.log (the forced repros
        // read it there).
        public static string LifeStageFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result:resurrectmarryable" || op == "result:lifefruitextend")
            {
                string sw = op.Substring(7);
                int k = sw == "lifefruitextend" ? kLsfFruit : kLsfMarry;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + k + "=" + c[k] + ", fixed " + (k + 1) + "=" + c[k + 1]
                    + ", errors " + (k + 2) + "=" + c[k + 2];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "lifestagefix <status|result:resurrectmarryable|result:lifefruitextend>";
            int hooks = EpSwapCount(typeof(LsfGhostHook)) + EpSwapCount(typeof(LsfGenderHook)) + EpSwapCount(typeof(LsfFruitHook)) + EpSwapCount(typeof(LsfCloseHook))
                + EpSwapCount(typeof(LsfPetAgingHook)) + EpSwapCount(typeof(LsfLifespanHook)) + EpSwapCount(typeof(AgeUpAbortHook)) + EpSwapCount(typeof(DdPregMergeHook));
            string missing = LsfMissing();
            return "lifestagefix: status hooks=" + hooks + "/8 resurrectmarryable=" + c[kLsfMarry + 1] + " stuck-unmarryable=" + LsfStuckCount()
                + " npcageoccult=" + sLsfOccult + " outfit-skips=" + sLsfOutfitSkips + " twingenderdraw=" + sLsfTwin + " lifefruitextend=" + c[kLsfFruit + 1]
                + " tripregnancymerge=" + sLsfTrip + " supervampelder=" + sLsfVamp + " petaginground=" + sLsfPet + " lifespantext=" + sLsfText
                + " errors=" + (sLsfErrors + c[kLsfMarry + 2] + c[kLsfFruit + 2]) + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + LsfSw("resurrectmarryable") + LsfSw("npcageoccult") + LsfSw("twingenderdraw") + LsfSw("lifefruitextend")
                + LsfSw("tripregnancymerge") + LsfSw("supervampelder") + LsfSw("petaginground") + (ShortcutOn("lifespantext") ? "1" : "0");
        }
    }
}
