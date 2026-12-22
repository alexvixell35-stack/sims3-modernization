using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Clothes, skin and names of a Sim (docs/11601). Five switches, all ON by default. No tuning value changes and nothing of ours goes into
    // the save. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   careeroutfitflag [103030-103032] trying on a uniform removes only the uniforms tried on before, never a work outfit the player made
    //   surgeryoutfit    [103033-103035] plastic surgery also works in a coat, in work clothes or in a costume
    //   occulttan        [103036-103038] a vampire, werewolf, genie or alien shows a tan, a sunburn or frostbite in play, not only after a load
    //   giface           [103039-103041] the martial arts suit gets the new face and hair after Create-a-Sim
    //   blankname        [103042-103044] a name of blanks is no name
    public static partial class Fixes
    {
        const int kLkpCareer = 103030, kLkpSurgery = 103033, kLkpTan = 103036, kLkpGi = 103039, kLkpBlank = 103042;

        const BindingFlags kLkpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). LkpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool LkpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LkpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool LkpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sLkpGiSim = typeof(Skill).GetField("mSkillOwner", kLkpAll);

        static void ApplyLookKeeper()
        {
            if (ShortcutOn("careeroutfitflag"))
                Patch(typeof(Sim), "CreateAndAddTempOutfit", new Type[] { typeof(Sim), typeof(ResourceKey) }, typeof(LkpUniformHook), "TempHook", "TempOrig");
            if (ShortcutOn("surgeryoutfit"))
                Patch(typeof(Hospital), "StartPlasticSurgeryCAS", new Type[] { typeof(Sim), typeof(Hospital.SurgeryTypes) }, typeof(LkpSurgeryHook), "StartHook", "StartOrig");
            if (ShortcutOn("occulttan"))
            {
                Patch(typeof(Sim), "FadeInSkinColoration", Type.EmptyTypes, typeof(LkpFadeHook), "FadeHook", "FadeOrig");
                Patch(typeof(SimTemperature), "SetSkinColoration", new Type[] { typeof(Sim), typeof(eSkinDiscolorations), typeof(bool) }, typeof(LkpSkinHook), "SkinHook", "SkinOrig");
            }
            if (ShortcutOn("giface") && LkpHave("giface", sLkpGiSim, "Skill.mSkillOwner"))
                Patch(typeof(MartialArts), "ChangeIntoKarateGi", Type.EmptyTypes, typeof(LkpGiHook), "GiHook", "GiOrig");
            if (ShortcutOn("blankname"))
                Patch(typeof(CASLogic), "RemoveWhitespace", new Type[] { typeof(string) }, typeof(LkpBlankHook), "BlankHook", "BlankOrig");
            World.OnWorldQuitEventHandler += delegate { sLkpTemps.Clear(); sLkpSeen.Clear(); };
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May this work outfit go when another uniform is tried on? Only one that was tried on before and is not worn.
        internal static bool LkpGoes(bool tried, bool worn) { return tried && !worn; }

        // Does the hospital know what to do in these clothes? EA's list.
        internal static bool LkpSurgeryKnows(OutfitCategories c)
        {
            return c == OutfitCategories.Everyday || c == OutfitCategories.Formalwear || c == OutfitCategories.Sleepwear || c == OutfitCategories.Swimwear || c == OutfitCategories.Athletic;
        }

        internal static string LkpStrip(string s) { return s.Replace(" ", "").Replace("\t", "").Replace("\n", "").Replace("\r", ""); }

        // ---- careeroutfitflag -------------------------------------------------------------------------------------------

        // Uniforms put on through EA's method since the game was started: Sim id -> keys. After a load an outfit of before counts as the player's.
        static readonly Dictionary<ulong, List<ResourceKey>> sLkpTemps = new Dictionary<ulong, List<ResourceKey>>();

        static List<ResourceKey> LkpTried(SimDescription d)
        {
            List<ResourceKey> l;
            if (!sLkpTemps.TryGetValue(d.SimDescriptionId, out l)) sLkpTemps[d.SimDescriptionId] = l = new List<ResourceKey>();
            return l;
        }

        // The work outfits after the first one that nobody tried on.
        static int LkpOwn(SimDescription d, List<ResourceKey> tried)
        {
            int n = 0;
            ArrayList l = d.GetOutfits(OutfitCategories.Career);
            for (int i = 1; i < l.Count; i++) if (!tried.Contains(((SimOutfit)l[i]).Key)) n++;
            return n;
        }

        public class LkpUniformHook
        {
            public static ResourceKey TempHook(Sim sim, ResourceKey uniformKey)
            {
                List<ResourceKey> tried = null;
                int own = 0;
                bool flag = SimOutfit.mCareerUserFlag, on = ShortcutOn("careeroutfitflag");
                try
                {
                    tried = LkpTried(sim.SimDescription);
                    own = LkpOwn(sim.SimDescription, tried);
                    if (on) SimOutfit.mCareerUserFlag = true;  // EA's loop leaves all of them; the tried ones go below
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLkpCareer + 2]++; }
                ResourceKey key;
                try { key = TempOrig(sim, uniformKey); }
                finally { SimOutfit.mCareerUserFlag = flag; }
                try
                {
                    SimDescription d = sim.SimDescription;
                    if (!on) { if (LkpOwn(d, tried) - (tried.Contains(key) ? 0 : 1) < own) PatchCounters()[kLkpCareer]++; if (!tried.Contains(key)) tried.Add(key); return key; }
                    ArrayList l = d.GetOutfits(OutfitCategories.Career);
                    ResourceKey worn = CASUtils.GetOutfitInGameObject(sim.ObjectId), first = l.Count > 0 ? ((SimOutfit)l[0]).Key : ResourceKey.kInvalidResourceKey;
                    int gone = 0;
                    for (int i = l.Count - 2; i > 0; i--)  // the last one is new, the first one belongs to the job
                    {
                        ResourceKey k = ((SimOutfit)l[i]).Key;
                        if (!LkpGoes(tried.Contains(k) || k == key, k == worn && k != key)) continue;
                        d.RemoveOutfit(OutfitCategories.Career, i, k != first && k != key && k != worn);
                        gone++;
                    }
                    if (!tried.Contains(key)) tried.Add(key);
                    if ((own > 0 && !flag) || (gone > 0 && flag)) LkpDone(LkpOwn(d, tried) == own, kLkpCareer);  // EA would have deleted the player's, or kept all the tried ones
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLkpCareer + 2]++; }
                return key;
            }
            public static ResourceKey TempOrig(Sim sim, ResourceKey uniformKey) { return ResourceKey.kInvalidResourceKey; }
        }

        // ---- surgeryoutfit ----------------------------------------------------------------------------------------------

        public class LkpSurgeryHook
        {
            public static bool StartHook(Sim sim, Hospital.SurgeryTypes type)
            {
                bool face = type == Hospital.SurgeryTypes.PlasticSurgeryFaceCheap || type == Hospital.SurgeryTypes.PlasticSurgeryFaceExpensive, body = type == Hospital.SurgeryTypes.PlasticSurgeryBodyCheap || type == Hospital.SurgeryTypes.PlasticSurgeryBodyExpensive;
                if (sim == null || sim.SimDescription == null || LkpSurgeryKnows(sim.CurrentOutfitCategory) || !(face || body) || !LkpTry("surgeryoutfit", kLkpSurgery)) return StartOrig(sim, type);
                // EA's own steps with the everyday outfit, which CASLogic.LoadSim itself takes for a Sim in a costume or without clothes
                CASChangeReporter.Instance.ClearChanges();
                if (face) GameStates.TransitionToCASSurgeryFaceMode();
                else GameStates.TransitionToCASSurgeryBodyMode();
                CASLogic cas = CASLogic.GetSingleton();
                cas.LoadSim(sim.SimDescription, OutfitCategories.Everyday, 0);
                cas.UseTempSimDesc = true;
                LkpDone(true, kLkpSurgery);
                while (GameStates.NextInWorldStateId != InWorldState.SubState.LiveMode) Simulator.Sleep(0u);
                CASChangeReporter.Instance.SendChangedEvents(sim);
                bool done = !CASChangeReporter.Instance.CasCancelled;
                CASChangeReporter.Instance.ClearChanges();
                return done;
            }
            public static bool StartOrig(Sim sim, Hospital.SurgeryTypes type) { return false; }
        }

        // ---- occulttan --------------------------------------------------------------------------------------------------

        // EA's order in Sim.FadeInSkinColoration. None: an ordinary Sim.
        static eVisualOverrideTypes LkpOccult(Sim s)
        {
            SimDescription d = s.SimDescription;
            return d == null ? eVisualOverrideTypes.None : d.IsVampire ? eVisualOverrideTypes.Vampire : d.IsWerewolf ? eVisualOverrideTypes.Werewolf : d.IsGenie ? eVisualOverrideTypes.Genie : d.IsAlien ? eVisualOverrideTypes.Alien : eVisualOverrideTypes.None;
        }

        public class LkpFadeHook
        {
            public void FadeHook()
            {
                FadeOrig();
                try
                {
                    Sim s = (Sim)(object)this;
                    if (s.HasBeenDestroyed || s.CurrentSkinColoration == eSkinDiscolorations.None || LkpOccult(s) == eVisualOverrideTypes.None || !LkpTry("occulttan", kLkpTan)) return;
                    LkpDone(SimTemperature.SetSkinColoration(s, s.CurrentSkinColoration, false), kLkpTan);  // EA's way after a load
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLkpTan + 2]++; }
            }
            public void FadeOrig() { }
        }

        public class LkpSkinHook
        {
            public static bool SkinHook(Sim sim, eSkinDiscolorations coloration, bool yield)
            {
                bool set = SkinOrig(sim, coloration, yield);
                try
                {
                    if (yield || coloration != eSkinDiscolorations.None || sim == null) return set;
                    eVisualOverrideTypes o = LkpOccult(sim);  // EA thinks of the vampire here, and of all four in the slow way
                    if (o != eVisualOverrideTypes.None && o != eVisualOverrideTypes.Vampire && LkpTry("occulttan", kLkpTan)) LkpDone(World.ObjectSetVisualOverride(sim.ObjectId, o, null), kLkpTan);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLkpTan + 2]++; }
                return set;
            }
            public static bool SkinOrig(Sim sim, eSkinDiscolorations coloration, bool yield) { return false; }
        }

        // ---- giface -----------------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, ResourceKey> sLkpSeen = new Dictionary<ulong, ResourceKey>();  // the everyday outfit the suits were last compared with

        const ulong kLkpClothes = 0x31C300FFF0UL;  // clothes, shoes, jewellery, gloves, socks, garters: BodyTypes 4-15, 24, 25, 30-32, 36, 37

        static CASPart LkpPart(SimOutfit o, BodyTypes t)
        {
            foreach (CASPart p in o.Parts) if (p.BodyType == t) return p;
            return default(CASPart);
        }

        // Same hair (style and colour) and same face?
        static bool LkpSameHead(SimOutfit a, SimOutfit b)
        {
            CASPart x = LkpPart(a, BodyTypes.Hair), y = LkpPart(b, BodyTypes.Hair);
            if (x.Key != y.Key || a.GetPartPreset(x.Key) != b.GetPartPreset(y.Key) || a.SkinToneKey != b.SkinToneKey) return false;
            SimOutfit.BlendInfo[] p = a.Blends, q = b.Blends;
            foreach (SimOutfit.BlendInfo i in p) if (Math.Abs(i.amount - LkpBlend(q, i.key)) > 0.01f) return false;
            foreach (SimOutfit.BlendInfo i in q) if (Math.Abs(i.amount - LkpBlend(p, i.key)) > 0.01f) return false;
            return true;
        }

        static float LkpBlend(SimOutfit.BlendInfo[] l, ResourceKey k)
        {
            foreach (SimOutfit.BlendInfo i in l) if (i.key == k) return i.amount;
            return 0f;
        }

        static bool LkpSameClothes(SimOutfit a, SimOutfit b)
        {
            foreach (BodyTypes t in new BodyTypes[] { BodyTypes.FullBody, BodyTypes.UpperBody, BodyTypes.LowerBody }) if (LkpPart(a, t).Key != LkpPart(b, t).Key) return false;
            return true;
        }

        static void LkpRefreshGi(SimDescription d)
        {
            if (d == null || !d.IsHuman || d.OccultManager == null || d.OccultManager.DisallowClothesChange() || d.IsPregnant) return;
            SimOutfit day = d.GetOutfit(OutfitCategories.Everyday, 0);
            ArrayList l = d.GetOutfits(OutfitCategories.MartialArts);
            if (day == null || !day.IsValid || l == null || l.Count == 0 || (d.CreatedSim != null && d.CreatedSim.CurrentOutfitCategory == OutfitCategories.MartialArts)) return;
            ResourceKey seen;
            if (sLkpSeen.TryGetValue(d.SimDescriptionId, out seen) && seen == day.Key) return;
            sLkpSeen[d.SimDescriptionId] = day.Key;
            bool same = true;
            foreach (SimOutfit o in l) if (o.AgeGenderSpecies == day.AgeGenderSpecies && !LkpSameHead(o, day)) same = false;
            if (same || !LkpTry("giface", kLkpGi)) return;
            // EA's method for uniforms, with the old suit as the uniform: its clothes stay as they are, also if the player changed them
            List<SimOutfit> made = new List<SimOutfit>();
            foreach (SimOutfit o in l)
            {
                SimOutfit n = new SimOutfit(OutfitUtils.ApplyUniformToOutfit(day, o, d, kLkpClothes, "Ts3Fixes.giface", null));
                if (!n.IsValid || !LkpSameClothes(n, o) || !LkpSameHead(n, day)) { LkpDone(false, kLkpGi); return; }  // nothing has been changed
                made.Add(n);
            }
            foreach (SimOutfit n in made) { d.RemoveOutfit(OutfitCategories.MartialArts, 0, true); d.AddOutfit(n, OutfitCategories.MartialArts, false); }  // the order stays
            LkpDone(d.GetOutfits(OutfitCategories.MartialArts).Count == made.Count, kLkpGi);
        }

        public class LkpGiHook
        {
            public void GiHook()
            {
                try { LkpRefreshGi((SimDescription)sLkpGiSim.GetValue(this)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLkpGi + 2]++; }
                GiOrig();
            }
            public void GiOrig() { }
        }

        // ---- blankname --------------------------------------------------------------------------------------------------

        public class LkpBlankHook
        {
            public string BlankHook(string str)
            {
                if (string.IsNullOrEmpty(str)) return BlankOrig(str);
                string s = LkpStrip(str);
                if (s.Length > 0) return ShortcutOn("blankname") ? s : BlankOrig(str);  // the callers ask only whether something is left
                if (!LkpTry("blankname", kLkpBlank)) return BlankOrig(str);
                LkpDone(true, kLkpBlank);
                return s;
            }
            public string BlankOrig(string str) { return str; }
        }
    }
}
