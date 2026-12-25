using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Four fixes for the ways to cure a PlantSim (docs/7101), each behind its own switch, all ON by default (EA bug fixes). No tuning
    // value changes, no player order is touched, every Sim (docs/1024). [verified, decompiled] each.
    //
    // plantcurepays (kPlantCurePays): ScienceLab+CurePlantSim (also offered by the College of Science) shows EA's price in its menu name,
    //   refuses a household that cannot pay it, and never takes it. Fix: a finished cure takes EA's price. If the money is gone by then,
    //   it goes on the household's bills with EA's notice, as the same building's Restore Ghost does. [60020] would, [60021] fixed,
    //   [60022] errors.
    // plantcurehair (kPlantCureHair): turning puts leaf hair into every outfit and EA stores the old hairstyle, but the cure rolls a new
    //   random one for each outfit. Fix: the stored one in all of them, else the inherited one, else one random pick.
    //   [60023] would, [60024] fixed, [60025] errors.
    // plantcureborn (kPlantCureBorn): a PlantSim from a forbidden fruit or a sample has no stored skin, so the cure gives the palest skin,
    //   after a trip black hair too, and the leaf clothes stay on (also on a turned Sim that aged up or changed the outfit). Fix: the skin
    //   and, if missing, the hair colour come from a parent, and the leaf outfit is found by its parts. [60026] would, [60027] fixed,
    //   [60028] errors.
    // cureplant (kCurePlant): the Cure elixir leaves the PlantSim infection, so the cured Sim still turns, and EA's list of what the elixir
    //   can cure leaves PlantSims out, so curing one counts for nothing. Fix: both. [60029] would, [60030] fixed, [60031] errors.
    // 60032-60039 spare.
    public static partial class Fixes
    {
        const int kPcpWould = 60020, kPcpErrors = 60022;
        const int kPchWould = 60023, kPchErrors = 60025;
        const int kPcbWould = 60026, kPcbErrors = 60028;
        const int kCupWould = 60029, kCupErrors = 60031;
        static readonly FieldInfo sPcCost = typeof(ScienceLab.CurePlantSim).GetField("kCurePlantSimCost", kStaticAll);
        static readonly FieldInfo sPcSkinKey = typeof(OccultPlantSim).GetField("mOldSkinToneKey", kInstAll);
        static readonly FieldInfo sPcSkinIndex = typeof(OccultPlantSim).GetField("mOldSkinIndex", kInstAll);
        static readonly FieldInfo sPcHairStyle = typeof(OccultPlantSim).GetField("mOldHairStyle", kInstAll);
        static readonly FieldInfo sPcHairColor = typeof(OccultPlantSim).GetField("mOldHairColor", kInstAll);
        static readonly FieldInfo sPcLeafKey = typeof(OccultPlantSim).GetField("mOccultOutfitKey", kInstAll);
        static readonly MethodInfo sPcLeafName = typeof(OccultPlantSim).GetMethod("CreateUniformName", kStaticAll);
        static readonly Dictionary<SimDescription, ResourceKey> sPcCuring = new Dictionary<SimDescription, ResourceKey>();  // the Sims inside OnRemoval and their hairstyle

        static void ApplyPlantSimCure()
        {
            if (ShortcutOn("plantcurepays"))
            {
                if (sPcCost == null) AppliedLog().Add("plantcurepays: not found: ScienceLab+CurePlantSim.kCurePlantSimCost");
                else Patch(typeof(ScienceLab.CurePlantSim), "InRabbitHole", Type.EmptyTypes, typeof(PcPayHook), "InHook", "InOrig");
            }
            bool hair = ShortcutOn("plantcurehair"), born = ShortcutOn("plantcureborn");
            if (hair && sPcHairStyle == null) { AppliedLog().Add("plantcurehair: not found: OccultPlantSim.mOldHairStyle"); hair = false; }
            if (born && (sPcSkinKey == null || sPcSkinIndex == null || sPcHairColor == null || sPcLeafKey == null || sPcLeafName == null))
            { AppliedLog().Add("plantcureborn: not found: OccultPlantSim.mOldSkinToneKey / mOldSkinIndex / mOldHairColor / mOccultOutfitKey / CreateUniformName"); born = false; }
            bool outfits = ShortcutOn("plantspecialoutfits");
            if (hair || outfits) Patch(typeof(SimDescriptionCore), "SetSkinAndHairForAllOutfits", new Type[] { typeof(CASAgeGenderFlags), typeof(ResourceKey), typeof(float), typeof(ResourceKey), typeof(bool), typeof(Color[]) }, typeof(PcHairHook), "HairHook", "HairOrig");
            if (outfits) ApplyPlantSpecialOutfits();  // PlantSpecialOutfits.cs
            if (hair || born) Patch(typeof(OccultPlantSim), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(PcRemHook), "RemHook", "RemOrig");
            if (born) Patch(typeof(OccultPlantSim), "OnAddition", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) }, typeof(PcAddHook), "AddHook", "AddOrig");
            if (ShortcutOn("cureplant"))
            {
                Patch(typeof(BuffFeelingCured), "CureTheSim", new Type[] { typeof(BuffManager) }, typeof(CupCureHook), "CureHook", "CureOrig");
                Patch(typeof(RewardsManager), "GetOccultsThatCanBeRemoved", new Type[] { typeof(ArrayList) }, typeof(CupListHook), "ListHook", "ListOrig");
            }
        }

        // Counts one case; true = the switch is on and the caller acts.
        static bool PcAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure (also used by the check): the colours were never stored (the saved copy of a born PlantSim holds zeros).
        internal static bool PcNoColor(uint a, uint b, uint c, uint d) { return a == 0u && b == 0u && c == 0u && d == 0u; }

        // ---- plantcurepays ----------------------------------------------------------------------------------------
        public class PcPayHook
        {
            public bool InHook()
            {
                bool cured = InOrig();
                if (!cured) return false;
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    int cost = (int)sPcCost.GetValue(null);
                    if (a == null || cost <= 0 || !PcAct("plantcurepays", kPcpWould)) return true;
                    if (a.FamilyFunds >= cost) a.ModifyFunds(-cost);
                    else if (!GameUtils.IsFutureWorld())  // EA's own rule in RestoreGhost, same building
                    {
                        a.UnpaidBills += cost;
                        StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString("Gameplay/Objects/RabbitHoles/ScienceLab/RestoreGhost:NotEnoughMoney"), StyledNotification.NotificationStyle.kGameMessageNegative));
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPcpErrors]++; }
                return true;
            }
            public bool InOrig() { return false; }
        }

        // ---- plantcurehair ----------------------------------------------------------------------------------------
        static bool PcHairFits(ResourceKey key, SimDescription d)
        {
            if (key == ResourceKey.kInvalidResourceKey) return false;
            CASPart p = new CASPart(key);
            return p.Key.TypeId != 0u && p.BodyType == BodyTypes.Hair && (p.Age & d.Age) != CASAgeGenderFlags.None && (p.Gender & d.Gender) != CASAgeGenderFlags.None;
        }

        // The hairstyle for all outfits: the one from before, the inherited one, else one random pick by EA's own method.
        static ResourceKey PcHair(OccultPlantSim o, SimDescription d)
        {
            ResourceKey key = (ResourceKey)sPcHairStyle.GetValue(o);
            if (PcHairFits(key, d)) return key;
            if (PcHairFits(d.GeneticHairstyleKey, d)) return d.GeneticHairstyleKey;
            SimOutfit any = d.GetOutfit(OutfitCategories.Everyday, 0);
            if (any == null || !any.IsValid) return ResourceKey.kInvalidResourceKey;
            SimBuilder b = new SimBuilder();
            try
            {
                b.UseCompression = true;
                b.Age = d.Age;
                OutfitUtils.SetAutomaticModifiers(b);
                OutfitUtils.SetOutfit(b, any, null);
                b.RemoveParts(BodyTypes.Hair);
                OutfitUtils.AddMissingParts(b, OutfitCategories.Naked, true, d, false);
                List<CASPart> worn = b.GetWornParts(BodyTypes.Hair);
                return worn.Count > 0 ? worn[0].Key : ResourceKey.kInvalidResourceKey;
            }
            finally { b.Dispose(); }
        }

        public class PcHairHook
        {
            public void HairHook(CASAgeGenderFlags simsAge, ResourceKey skinToneKey, float skinToneIndex, ResourceKey hairKey, bool randomHair, Color[] hairColors)
            {
                if (randomHair && sPcCuring.Count > 0)
                    try
                    {
                        SimDescription d = (object)this as SimDescription;
                        ResourceKey key;
                        if (d != null && sPcCuring.TryGetValue(d, out key) && key != ResourceKey.kInvalidResourceKey && PcAct("plantcurehair", kPchWould)) { hairKey = key; randomHair = false; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPchErrors]++; }
                SimDescriptionCore me = (SimDescriptionCore)(object)this;
                bool places = PloBegin(me);  // plantspecialoutfits
                try { HairOrig(simsAge, skinToneKey, skinToneIndex, hairKey, randomHair, hairColors); }
                finally { if (places) PloEnd(me); }
            }
            public void HairOrig(CASAgeGenderFlags simsAge, ResourceKey skinToneKey, float skinToneIndex, ResourceKey hairKey, bool randomHair, Color[] hairColors) { }
        }

        // ---- plantcureborn ----------------------------------------------------------------------------------------
        static bool PcGreen(ResourceKey tone) { return tone.InstanceId == (ulong)CASSkinTones.GreenSkinTone; }

        // The look the Sim would have had: its own skin while it is not green, else a parent's (a PlantSim parent's look from before), as
        // Genetics.InheritSkinColor does; else EA's human skin with a random shade.
        static void PcLook(SimDescription d, out ResourceKey skin, out float index, out Color[] hair)
        {
            skin = ResourceKey.kInvalidResourceKey; index = 0f; hair = null;
            if (!PcGreen(d.SkinToneKey)) { skin = d.SkinToneKey; index = d.SkinToneIndex; }
            if (d.Genealogy != null && d.Genealogy.Parents != null)
                foreach (Genealogy g in d.Genealogy.Parents)
                {
                    SimDescription p = g != null ? g.SimDescription : null;
                    if (p == null || p.OccultManager == null) continue;
                    ResourceKey k = p.SkinToneKey; float i = p.SkinToneIndex; Color[] h = null;
                    if (p.IsPlantSim)
                    {
                        OccultPlantSim po = p.OccultManager.GetOccultType(OccultTypes.PlantSim) as OccultPlantSim;
                        if (po == null) continue;
                        k = (ResourceKey)sPcSkinKey.GetValue(po); i = (float)sPcSkinIndex.GetValue(po); h = (Color[])((Color[])sPcHairColor.GetValue(po)).Clone();
                    }
                    else if (p.IsGenie || p.IsAlien || p.IsMummy || p.IsFrankenstein || p.IsRobot || p.IsImaginaryFriend) continue;
                    else
                    {
                        GeneticColor[] c = p.HairColors;
                        h = new Color[] { c[0].BaseColor, c[1].BaseColor, c[2].BaseColor, c[3].BaseColor };
                    }
                    if (skin == ResourceKey.kInvalidResourceKey && k != ResourceKey.kInvalidResourceKey && !PcGreen(k)) { skin = k; index = i; }
                    if (hair == null && !PcNoColor(h[0].ARGB, h[1].ARGB, h[2].ARGB, h[3].ARGB)) hair = h;
                }
            if (skin == ResourceKey.kInvalidResourceKey) skin = Genetics.RandomSkin(false, d.HomeWorld, ref index);
            if (hair == null)
            {
                Color[] any = Genetics.GetGeneticHairColor(d.HomeWorld);
                hair = new Color[] { any[0], any[1], any[2], any[3] };
            }
        }

        static bool PcNoColors(OccultPlantSim o)
        {
            Color[] h = (Color[])sPcHairColor.GetValue(o);
            return PcNoColor(h[0].ARGB, h[1].ARGB, h[2].ARGB, h[3].ARGB);
        }

        // Index of the everyday outfit that wears one of EA's three leaf uniforms, -1 for none.
        static int PcLeafOutfit(SimDescription d)
        {
            List<ResourceKey> leaf = new List<ResourceKey>();
            for (uint n = 1; n <= 3; n++)
            {
                string name = (string)sPcLeafName.Invoke(null, new object[] { d.Age, d.Gender, n });
                if (name == null) return -1;
                SimOutfit u = new SimOutfit(ResourceKey.CreateOutfitKeyFromProductVersion(name, ProductVersion.EP9));
                if (u.IsValid) foreach (CASPart p in u.Parts) if (PcClothes(p.BodyType)) leaf.Add(p.Key);
            }
            for (int i = 0; i < d.GetOutfitCount(OutfitCategories.Everyday); i++)
                foreach (CASPart p in d.GetOutfit(OutfitCategories.Everyday, i).Parts) if (PcClothes(p.BodyType) && leaf.Contains(p.Key)) return i;
            return -1;
        }

        static bool PcClothes(BodyTypes b) { return b == BodyTypes.FullBody || b == BodyTypes.UpperBody || b == BodyTypes.LowerBody; }

        // The leaf outfit is the only everyday outfit (a garden-born Sim that grew up): the same Sim in clothes picked by EA's own method.
        static bool PcDress(SimDescription d, int leaf)
        {
            SimBuilder b = new SimBuilder();
            try
            {
                b.UseCompression = true;
                b.Age = d.Age;
                OutfitUtils.SetAutomaticModifiers(b);
                OutfitUtils.SetOutfit(b, d.GetOutfit(OutfitCategories.Everyday, leaf), null);
                b.RemoveParts(BodyTypes.FullBody, BodyTypes.UpperBody, BodyTypes.LowerBody, BodyTypes.Shoes);
                OutfitUtils.AddMissingParts(b, OutfitCategories.Everyday, true, d, false);
                SimOutfit o = new SimOutfit(b.CacheOutfit("Ts3Fixes.PlantCureBorn_" + d.FullName));
                if (!o.IsValid) return false;
                d.AddOutfit(o, OutfitCategories.Everyday);
                return true;
            }
            finally { b.Dispose(); }
        }

        static void PcBorn(OccultPlantSim o, SimDescription d)
        {
            bool skin = (ResourceKey)sPcSkinKey.GetValue(o) == ResourceKey.kInvalidResourceKey, hair = PcNoColors(o);
            int leaf = d.ToddlerOrAbove && d.HasOutfit(OutfitCategories.Everyday, (ResourceKey)sPcLeafKey.GetValue(o)) < 0 ? PcLeafOutfit(d) : -1;
            if ((!skin && !hair && leaf < 0) || !PcAct("plantcureborn", kPcbWould)) return;
            if (skin || hair)
            {
                ResourceKey k; float i; Color[] h;
                PcLook(d, out k, out i, out h);
                if (skin) { sPcSkinKey.SetValue(o, k); sPcSkinIndex.SetValue(o, i); }
                if (hair) sPcHairColor.SetValue(o, h);
            }
            // EA removes the outfit with this key next
            if (leaf >= 0 && (d.GetOutfitCount(OutfitCategories.Everyday) > 1 || PcDress(d, leaf))) sPcLeafKey.SetValue(o, d.GetOutfit(OutfitCategories.Everyday, leaf).Key);
        }

        public class PcRemHook
        {
            public void RemHook(SimDescription simDes)
            {
                OccultPlantSim o = (OccultPlantSim)(object)this;
                bool live = simDes.CreatedSim != null && !simDes.Baby;
                if (live && sPcSkinKey != null && sPcLeafName != null)
                    try { PcBorn(o, simDes); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPcbErrors]++; }
                if (live && sPcHairStyle != null)
                    try { sPcCuring[simDes] = PcHair(o, simDes); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPchErrors]++; }
                try { RemOrig(simDes); }
                finally { sPcCuring.Remove(simDes); }
            }
            public void RemOrig(SimDescription simDes) { }
        }

        public class PcAddHook
        {
            // A birth: EA stores nothing, so a trip or a move loses the hair colour. Store what EA stores for a turned Sim.
            public void AddHook(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                Color[] had = null;
                if (!addOutfit && !fromRestore && simDes != null)
                    try { GeneticColor[] c = simDes.HairColors; had = new Color[] { c[0].ActiveColor, c[1].ActiveColor, c[2].ActiveColor, c[3].ActiveColor }; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPcbErrors]++; }
                AddOrig(simDes, addOutfit, isReward, fromRestore);
                if (had == null) return;
                try
                {
                    OccultPlantSim o = (OccultPlantSim)(object)this;
                    CASPlantSimData data = simDes.SupernaturalData as CASPlantSimData;
                    if (data == null || !ShortcutOn("plantcureborn")) return;
                    ResourceKey k; float i; Color[] h;
                    sPcHairColor.SetValue(o, had);
                    PcLook(simDes, out k, out i, out h);
                    if (PcNoColor(had[0].ARGB, had[1].ARGB, had[2].ARGB, had[3].ARGB)) sPcHairColor.SetValue(o, had = h);
                    sPcSkinKey.SetValue(o, k); sPcSkinIndex.SetValue(o, i);
                    data.OriginalSkinToneKey = k; data.OriginalSkinToneIndex = i; data.UniformIndex = o.UniformIndex;
                    for (int n = 0; n < 4; n++) data.OriginalHairColor[n] = had[n];
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPcbErrors]++; }
            }
            public void AddOrig(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore) { }
        }

        // ---- cureplant --------------------------------------------------------------------------------------------
        public class CupCureHook
        {
            public void CureHook(BuffManager bm)
            {
                CureOrig(bm);
                try
                {
                    Sim a = bm != null ? bm.Actor : null;
                    if (a == null || !bm.HasElement(BuffNames.BotinitusMinorous) || !PcAct("cureplant", kCupWould)) return;
                    // the Science Lab cure's own two lines: the moodlet's end asks for the change, which is taken back
                    bm.RemoveElement(BuffNames.BotinitusMinorous);
                    a.InteractionQueue.CancelAllInteractionsByType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCupErrors]++; }
            }
            public void CureOrig(BuffManager bm) { }
        }

        public class CupListHook
        {
            // EA lists what the Cure moodlet removes (BuffFeelingCured removes every occult) and stops before PlantSim.
            public static OccultTypes ListHook(ArrayList rewardsList)
            {
                OccultTypes r = ListOrig(rewardsList);
                try
                {
                    if (rewardsList == null || (r & OccultTypes.PlantSim) != OccultTypes.None) return r;
                    foreach (RewardInfo i in rewardsList)
                        if (i.mType == RewardType.Buff && i.mGuid == (ulong)BuffNames.FeelingCured)
                        {
                            if (PcAct("cureplant", kCupWould)) r |= OccultTypes.PlantSim;
                            break;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCupErrors]++; }
                return r;
            }
            public static OccultTypes ListOrig(ArrayList rewardsList) { return OccultTypes.None; }
        }
    }
}
