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
    // widens it to household, selected and unknown-scope Sims. Defaults (Instantiator.cs): on, except npcageoccult and
    // tripregnancymerge (base and hh OFF); lifespantext (options text only) has no hh switch. simler90's
    // core has the same code in every place [verified, decompiled]. Rules: LifeStageFixCore.cs, tools/selftest/lifestagefix.
    // Nothing saved. Counters (PatchCounters, block 22840-22879), three per fix in the order below: would (the bug case
    // seen and EA's result kept: switch off, or hh twin off for a household Sim), fixed, errors; 22864 npcageoccult
    // outfit skips. resurrectmarryable 22840-22842, npcageoccult 22843-22845, twingenderdraw 22846-22848, lifefruitextend
    // 22849-22851, tripregnancymerge 22852-22854, supervampelder 22855-22857, petaginground 22858-22860, lifespantext
    // 22861-22863. Read by LifeStageFixCheck ("status", "result", "result:<switch>").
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
    // 9. lifespantext: GetAverageSimLifespanInDays(level) runs its days-to-half loop on the percent death chance as if it
    //    were a fraction (one day, every level) and on the live setting, not the level the options panel asks about. The
    //    loop's day is swapped for the days to half of the level's own chance.
    public static partial class Fixes
    {
        static int sLsfVamp;  // of v0.3.6, used only by the kept released bodies
        // LsfVampKeep of v0.3.6, used only by the kept released bodies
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

        static int sLsfErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sLsfGender = typeof(Pregnancy).GetField("mGender", kInstAll);
        static readonly FieldInfo sLsfExt = typeof(AgingState).GetField("ElderLifeSpanExtensionInSimDays", kInstAll);
        static readonly FieldInfo sLsfDadOccult = typeof(Pregnancy).GetField("mDadOccultType", kInstAll);
        static readonly FieldInfo[] sLsfMerge = LsfFields(typeof(Pregnancy), LifeStageFixCore.kMergeCopy);
        static readonly FieldInfo[] sLsfChance = LsfFields(typeof(AgingManager), new string[] { "kChancePerDayElderWillDieShort",
            "kChancePerDayElderWillDieMedium", "kChancePerDayElderWillDieNormal", "kChancePerDayElderWillDieLong", "kChancePerDayElderWillDieEpic" });
        static readonly string[] kLsfNames = { "resurrectmarryable", "npcageoccult", "twingenderdraw", "lifefruitextend", "tripregnancymerge",
            "supervampelder", "petaginground", "lifespantext" };
        const int kLsfMarry = 0, kLsfOccult = 1, kLsfTwin = 2, kLsfFruit = 3, kLsfTrip = 4, kLsfVamp = 5, kLsfPet = 6, kLsfText = 7;
        const int kLsfBase = 22840, kLsfWould = 0, kLsfFixed = 1, kLsfErr = 2, kLsfOutfitSkips = 22864;

        static int LsfSlot(int fix, int what) { return kLsfBase + 3 * fix + what; }
        static void LsfCount(int fix, int what) { PatchCounters()[LsfSlot(fix, what)]++; }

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
        static void LsfMarry(Sim sim)
        {
            SimDescription sd = sim == null ? null : sim.SimDescription;
            if (sd == null || !LifeStageFixCore.MarryAfterGhost(sd.IsGhost, sd.Marryable)) return;
            if (!LifeStageFixCore.Applies(ShortcutOn("resurrectmarryable"), ShortcutOn("resurrectmarryablehh"), IsPlayerSim(sim))) { LsfCount(kLsfMarry, kLsfWould); return; }
            sd.Marryable = true;  // as EA's GhostToPlayableGhost
            LsfCount(kLsfMarry, kLsfFixed);
        }

        public class LsfGhostHook
        {
            public void GhostHook(Sim sim, bool bResetAge, bool modifyHousehold)
            {
                GhostOrig(sim, bResetAge, modifyHousehold);
                try { LsfMarry(sim); } catch (Exception) { LsfCount(kLsfMarry, kLsfErr); }
            }

            // GhostHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void GhostHook_v036(Sim sim, bool bResetAge, bool modifyHousehold)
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
        // Read-only and with the switch off too (LsfAgeAfter counts would then).
        static CASAgeGenderFlags LsfAgeBefore(AgingState st)
        {
            try
            {
                if (st == null || !st.WillAgeUpOnInstantiation) return CASAgeGenderFlags.None;
                SimDescription sd = LsfDesc(st);
                return sd == null || sd.OccultManager == null || (!sd.IsVampire && !sd.IsMermaid) ? CASAgeGenderFlags.None : sd.Age;
            }
            catch (Exception) { LsfCount(kLsfOccult, kLsfErr); return CASAgeGenderFlags.None; }
        }

        // The category and index of the outfit PreInstantiateSim hands to Instantiate, so a re-made outfit can be found.
        static bool LsfFindOutfit(SimDescription sd, ResourceKey key, out OutfitCategories cat, out int idx)
        {
            cat = default(OutfitCategories);
            idx = -1;
            foreach (OutfitCategories c in Enum.GetValues(typeof(OutfitCategories)))
            {
                int n = 0;
                try { n = sd.GetOutfitCount(c); } catch (Exception) { n = 0; }  // a category with no outfit list: not an error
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
                if (!LifeStageFixCore.Applies(ShortcutOn("npcageoccult"), ShortcutOn("npcageocculthh"), IsPlayerDesc(sd))) { LsfCount(kLsfOccult, kLsfWould); return; }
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
                    else PatchCounters()[kLsfOutfitSkips]++;
                }
                if ((steps & LifeStageFixCore.kMermaid) != 0) sd.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, true);
                if ((steps & LifeStageFixCore.kTail) != 0) OccultMermaid.CreateTailOutfit(sd);
                LsfCount(kLsfOccult, kLsfFixed);
            }
            catch (Exception) { LsfCount(kLsfOccult, kLsfErr); }
        }

        // ---- 3. twingenderdraw -------------------------------------------------------------------------------------
        static bool LsfTwinSkip(Pregnancy p)
        {
            if (p == null || sLsfGender == null) return false;
            if (!LifeStageFixCore.TwinSkip((CASAgeGenderFlags)sLsfGender.GetValue(p) != CASAgeGenderFlags.None)) return false;
            if (!LifeStageFixCore.Applies(ShortcutOn("twingenderdraw"), ShortcutOn("twingenderdrawhh"), IsPlayerSim(p.Mom))) { LsfCount(kLsfTwin, kLsfWould); return false; }
            LsfCount(kLsfTwin, kLsfFixed);
            return true;
        }

        public class LsfGenderHook
        {
            public CASAgeGenderFlags GenderHook(Random gen)
            {
                try { if (LsfTwinSkip((Pregnancy)(object)this) && gen != null) gen.NextDouble(); } catch (Exception) { LsfCount(kLsfTwin, kLsfErr); }
                return GenderOrig(gen);
            }

            // GenderHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public CASAgeGenderFlags GenderHook_v036(Random gen)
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
            if (!LifeStageFixCore.Applies(ShortcutOn("lifefruitextend"), ShortcutOn("lifefruitextendhh"), IsPlayerDesc(sd))) { LsfCount(kLsfFruit, kLsfWould); return; }
            sLsfExt.SetValue(st, fix);
            LsfCount(kLsfFruit, kLsfFixed);
        }

        public class LsfFruitHook
        {
            public void ExtendHook(float simDaysToExtendLifeBy)
            {
                float before = float.NaN;
                try { before = LsfExtBefore((AgingState)(object)this); } catch (Exception) { LsfCount(kLsfFruit, kLsfErr); before = float.NaN; }
                ExtendOrig(simDaysToExtendLifeBy);
                if (float.IsNaN(before)) return;
                try { LsfExtAfter((AgingState)(object)this, before, simDaysToExtendLifeBy); } catch (Exception) { LsfCount(kLsfFruit, kLsfErr); }
            }

            // ExtendHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void ExtendHook_v036(float simDaysToExtendLifeBy)
            {
                float before = float.NaN;
                try { before = LsfExtBefore((AgingState)(object)this); } catch (Exception) { sLsfErrors++; before = float.NaN; }
                ExtendOrig(simDaysToExtendLifeBy);
                if (float.IsNaN(before)) return;
                try { LsfExtAfter((AgingState)(object)this, before, simDaysToExtendLifeBy); } catch (Exception) { sLsfErrors++; }
            }
            public void ExtendOrig(float simDaysToExtendLifeBy) { } // receives AgingState.ExtendElderLifeSpan's original header
        }

        // ---- 5. tripregnancymerge (called from DdPregMergeHook.MergeHook) ------------------------------------------
        static void LsfMergeAfter(Sim woman, Pregnancy incoming)
        {
            try
            {
                if (woman == null || incoming == null) return;
                Pregnancy p = woman.SimDescription == null ? null : woman.SimDescription.Pregnancy;
                if (p == null || p == incoming) return;
                if (!LifeStageFixCore.Applies(ShortcutOn("tripregnancymerge"), ShortcutOn("tripregnancymergehh"), IsPlayerSim(woman))) { LsfCount(kLsfTrip, kLsfWould); return; }
                foreach (FieldInfo f in sLsfMerge) if (f != null) f.SetValue(p, f.GetValue(incoming));
                SimDescription dad = SimDescription.Find(p.DadDescriptionId);
                if (dad != null && dad.OccultManager != null && sLsfDadOccult != null) sLsfDadOccult.SetValue(p, dad.OccultManager.CurrentOccultTypes);
                LsfCount(kLsfTrip, kLsfFixed);
            }
            catch (Exception) { LsfCount(kLsfTrip, kLsfErr); }
        }

        // ---- 6. supervampelder -------------------------------------------------------------------------------------
        // 0: not a Super Vampire elder; 1: kept (the fix); 2: one, fix not acting (would, counted when EA says close)
        static int LsfVampCase(AgingState state)
        {
            SimDescription sd = LsfDesc(state);
            if (sd == null || !sd.Elder) return 0;  // the trait test only for elders (hot path: every aging check)
            if (!LifeStageFixCore.SuperVampKeep(true, sd.HasTrait(TraitNames.SuperVampire))) return 0;
            if (!LifeStageFixCore.Applies(ShortcutOn("supervampelder"), ShortcutOn("supervampelderhh"), IsPlayerDesc(sd))) return 2;
            LsfCount(kLsfVamp, kLsfFixed);
            return 1;
        }

        public class LsfCloseHook
        {
            public bool CloseHook(AgingState state, float howCloseInDays)
            {
                int k = 0;
                try { k = LsfVampCase(state); } catch (Exception) { LsfCount(kLsfVamp, kLsfErr); k = 0; }
                if (k == 1) return false;  // as EA's MiniSimDescription path: a Super Vampire elder does not die of old age
                bool ea = CloseOrig(state, howCloseInDays);
                if (k == 2 && ea) LsfCount(kLsfVamp, kLsfWould);  // EA lets the Super Vampire elder die
                return ea;
            }

            // CloseHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool CloseHook_v036(AgingState state, float howCloseInDays)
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
            if (key == null) return;
            AgingManager mgr = AgingManager.Singleton;
            if (mgr == null) return;
            uint days = 0u;
            OptionsModel.GetOptionSetting(key, out days);  // EA's own read, after EA raised it to kMinAgingDays
            float years = mgr.SimDaysToAgingYears(days);
            if (!LifeStageFixCore.PetRoundOff(days, years)) return;
            // one value for every pet of that species and age: needs both switches
            if (!LifeStageFixCore.Applies(ShortcutOn("petaginground"), ShortcutOn("petagingroundhh"), true)) { LsfCount(kLsfPet, kLsfWould); return; }
            mgr.SetAgingStageLength(species, age, years);  // as the human path and OptionsModel.SetAgingStageLength
            LsfCount(kLsfPet, kLsfFixed);
        }

        public class LsfPetAgingHook
        {
            public static void OptionsHook(string key, CASAgeGenderFlags species, CASAgeGenderFlags age, float defaultValue)
            {
                OptionsOrig(key, species, age, defaultValue);
                try { LsfPetAging(key, species, age); } catch (Exception) { LsfCount(kLsfPet, kLsfErr); }
            }

            // OptionsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void OptionsHook_v036(string key, CASAgeGenderFlags species, CASAgeGenderFlags age, float defaultValue)
            {
                OptionsOrig(key, species, age, defaultValue);
                try { LsfPetAging(key, species, age); } catch (Exception) { sLsfErrors++; }
            }
            public static void OptionsOrig(string key, CASAgeGenderFlags species, CASAgeGenderFlags age, float defaultValue) { } // receives AgingManager.SetAgingLengthFromOptions's original header
        }

        // ---- 9. lifespantext ---------------------------------------------------------------------------------------
        static float LsfLifespan(AgingManager mgr, int spanLevel, float ea)
        {
            if (mgr == null) return ea;
            FieldInfo f = sLsfChance[spanLevel >= 0 && spanLevel < sLsfChance.Length ? spanLevel : 2];  // EA's switch: other levels read Normal
            if (f == null) return ea;
            float fix = LifeStageFixCore.LifespanDays(ea, mgr.GetChancePerDayElderWillDie(CASAgeGenderFlags.Human, false, false), (float)f.GetValue(null));
            if (fix == ea) return ea;
            if (!ShortcutOn("lifespantext")) { LsfCount(kLsfText, kLsfWould); return ea; }
            LsfCount(kLsfText, kLsfFixed);
            return fix;
        }

        public class LsfLifespanHook
        {
            public float AverageHook(int spanLevel)
            {
                float ea = AverageOrig(spanLevel);
                try { return LsfLifespan((AgingManager)(object)this, spanLevel, ea); } catch (Exception) { LsfCount(kLsfText, kLsfErr); return ea; }
            }

            // AverageHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public float AverageHook_v036(int spanLevel)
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
        // 'result': one line per fix "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n", each also
        // to ts3native.log (DiagLine, for the queue's logRequire); 'result:<sw>' the one fix (the forced repros use it).
        public static string LifeStageFixCheck(string op)
        {
            int[] c = PatchCounters();
            if (op != null && (op == "result" || op.StartsWith("result:")))
            {
                string want = op == "result" ? null : op.Substring(7), all = "";
                for (int i = 0; i < kLsfNames.Length; i++)
                {
                    if (want != null && want != kLsfNames[i]) continue;
                    string line = kLsfNames[i] + " result (switch " + (ShortcutOn(kLsfNames[i]) ? "on" : "off") + "): would " + LsfSlot(i, kLsfWould) + "=" + c[LsfSlot(i, kLsfWould)]
                        + ", fixed " + LsfSlot(i, kLsfFixed) + "=" + c[LsfSlot(i, kLsfFixed)] + ", errors " + LsfSlot(i, kLsfErr) + "=" + c[LsfSlot(i, kLsfErr)]
                        + (i == kLsfOccult ? ", outfit-skips " + kLsfOutfitSkips + "=" + c[kLsfOutfitSkips] : "");
                    DiagLine(line);
                    all += (all.Length == 0 ? "" : "\n") + line;
                }
                return all.Length == 0 ? "lifestagefix: unknown switch " + want : all;
            }
            if (op != "status") return "lifestagefix <status|result|result:<switch>>";
            int hooks = EpSwapCount(typeof(LsfGhostHook)) + EpSwapCount(typeof(LsfGenderHook)) + EpSwapCount(typeof(LsfFruitHook)) + EpSwapCount(typeof(LsfCloseHook))
                + EpSwapCount(typeof(LsfPetAgingHook)) + EpSwapCount(typeof(LsfLifespanHook)) + EpSwapCount(typeof(AgeUpAbortHook)) + EpSwapCount(typeof(DdPregMergeHook));
            string missing = LsfMissing();
            int errors = 0;
            for (int i = 0; i < kLsfNames.Length; i++) errors += c[LsfSlot(i, kLsfErr)];
            return "lifestagefix: status hooks=" + hooks + "/8 resurrectmarryable=" + c[LsfSlot(kLsfMarry, kLsfFixed)] + " stuck-unmarryable=" + LsfStuckCount()
                + " npcageoccult=" + c[LsfSlot(kLsfOccult, kLsfFixed)] + " outfit-skips=" + c[kLsfOutfitSkips] + " twingenderdraw=" + c[LsfSlot(kLsfTwin, kLsfFixed)]
                + " lifefruitextend=" + c[LsfSlot(kLsfFruit, kLsfFixed)] + " tripregnancymerge=" + c[LsfSlot(kLsfTrip, kLsfFixed)] + " supervampelder=" + c[LsfSlot(kLsfVamp, kLsfFixed)]
                + " petaginground=" + c[LsfSlot(kLsfPet, kLsfFixed)] + " lifespantext=" + c[LsfSlot(kLsfText, kLsfFixed)]
                + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + LsfSw("resurrectmarryable") + LsfSw("npcageoccult") + LsfSw("twingenderdraw") + LsfSw("lifefruitextend")
                + LsfSw("tripregnancymerge") + LsfSw("supervampelder") + LsfSw("petaginground") + (ShortcutOn("lifespantext") ? "1" : "0");
        }
    }
}
