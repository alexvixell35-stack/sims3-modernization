// The game half of PetStockCore: a stock EA outfit for a pet with no usable one (probe-out/re-pet-stock-outfit-1223.md).
// Behind recreatelostsim, through DsRecreate, so behind its copy of the save. Nothing here yields: no MakePet, MakeRandomPet or RandomizePet.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // pets a save found broken: built in a frame, not in the save. Holds broken pets only, emptied by the tick
        static readonly List<SimDescription> sDsPetWait = new List<SimDescription>();
        static bool sDsInSave { get { return SaveRun.Cur.sDsInSave; } set { SaveRun.Cur.sDsInSave = value; } }
        static bool sDsTrace;   // trace: ShortcutLog lines also go to ts3native.log
        static string sDsAt = "";   // the last step of a rebuild reached, for "make threw"

        delegate void DsSetFn();
        sealed class DsLook { public List<KeyValuePair<OutfitCategories, ResourceKey>> Made; public Dictionary<ResourceKey, bool> Source; }

        static void DsPetQueue(SimDescription d) { if (!sDsPetWait.Contains(d)) sDsPetWait.Add(d); }

        static int sDsPetFailed, sDsPetGap;   // of the pet at the head of the queue

        // one pet a frame; a failed try keeps it queued (PetStockCore.Again), after that the next save queues it again.
        // Every way out of the queue logs one line with its reason
        static void DsPetTick()
        {
            if (sDsPetWait.Count == 0) return;
            if (sDsPetGap > 0) { sDsPetGap--; return; }
            SimDescription d = sDsPetWait[0];
            // a far record is no reason to skip: the save that would hand it back is refused until this pet is built
            sDsTrace = true;   // the reason of a failed try (no copy, preset rejected, make threw, body incomplete) shows in the log
            bool failed = true;
            string name = "?";
            try
            {
                name = DsName(d);
                bool gone = DsShortGone(d), has = !gone && DsHasSim(d);
                if (gone || has)
                {
                    failed = false;
                    ShortcutLog("desimsave: pet left sim=" + name + " why=" + (gone ? "counted as gone" : "already has a body"));
                    return;
                }
                if (!DsRepair(d, Vector3.Zero, false)) { ShortcutLog("desimsave: pet try failed sim=" + name + " why=not rebuilt repairlostsim=" + ShortcutOn("repairlostsim")); return; }
                failed = false;
                bool far = sFt4Desc.ContainsKey(d.SimDescriptionId);
                ShortcutLog("desimsave: pet left sim=" + name + " why=rebuilt far=" + far);
                if (!far) return;
                DsRec r = new DsRec(); r.D = d; r.Far = true; r.HasAt = sFt4Pos.TryGetValue(d.SimDescriptionId, out r.At);
                DsHandBack(r);
            }
            catch (Exception x) { ShortcutLog("desimsave: pet try failed sim=" + name + " why=" + x.GetType().Name + " " + x.Message); }
            finally
            {
                if (failed && PetStockCore.Again(++sDsPetFailed)) sDsPetGap = PetStockCore.kGap;
                else
                {
                    if (failed) ShortcutLog("desimsave: pet left sim=" + name + " why=gave up after " + sDsPetFailed + " tries");
                    sDsPetWait.Remove(d);
                    sDsPetFailed = 0;
                }
                sDsTrace = false;
            }
        }

        static void DsPetReset()
        {
            if (sDsPetWait.Count > 0) DiagLine("desimsave: pet queue dropped why=world reset count=" + sDsPetWait.Count);
            sDsPetWait.Clear(); sDsPetFailed = 0; sDsPetGap = 0;
        }

        static List<KeyValuePair<OutfitCategories, ResourceKey>> DsPetStock(SimDescription d, out string from)
        {
            SimBuilder b = new SimBuilder();
            SimDescription trip = null;
            try
            {
                b.TextureSize = 1024u;
                b.UseCompression = true;
                List<ResourceKey> own = DsPetOwn(d);
                List<CASController.BreedOutfit> breeds = DsPetBreeds(d);
                List<SimDescription> parents = new List<SimDescription>();
                if (d.Genealogy != null && d.Genealogy.Parents != null)
                    foreach (Genealogy g in d.Genealogy.Parents)
                        if (g != null && g.SimDescription != null && g.SimDescription.Species == d.Species) parents.Add(g.SimDescription);
                string breed = d.PetManager == null ? null : d.PetManager.BreedName;
                int[] counts = new int[] { own.Count, 1, breeds.Count, parents.Count, breeds.Count };
                int step;
                DsLook look = PetStockCore.Pick<DsLook>(false, counts,
                    PetStockCore.Seed(d.SimDescriptionId, (uint)d.Species, (uint)d.Age, (uint)d.Gender),
                    delegate(int s, int i)
                    {
                        if (s == 1) return DsPetCopy(b, d, new SimOutfit(own[i]));
                        if (s == 2)
                        {
                            MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
                            if (m == null || m.TravelKey == ResourceKey.kInvalidResourceKey) return null;
                            trip = new SimDescription();
                            ResourceKeyContentCategory c = ResourceKeyContentCategory.kInstalled;
                            if (!DownloadContent.ImportSimDescription(m.TravelKey, trip, ref c)) return null;
                            return DsPetCopy(b, d, trip.GetOutfit(OutfitCategories.Everyday, 0));
                        }
                        if (s == 3) return breeds[i].BreedLocKey == breed ? DsPetPreset(b, d, breeds[i], 0) : null;
                        if (s == 4)
                        {
                            SimDescription p = parents[i];   // only the parent's breed: nothing of the parent's outfit (Rodney 2026-12-23)
                            string pb = p.PetManager == null ? null : p.PetManager.BreedName;
                            CASController.BreedOutfit of = breeds.Find(delegate(CASController.BreedOutfit x) { return x.BreedLocKey == pb; });
                            return of == null ? null : DsPetPreset(b, d, of, 0);
                        }
                        return DsPetPreset(b, d, breeds[i], PetStockCore.Seed(d.SimDescriptionId, (uint)d.Species, (uint)d.Age, (uint)d.Gender) >> 8);
                    },
                    delegate(int s, DsLook l) { return DsPetClean(l); },
                    delegate(int s, Exception x) { ShortcutLog("desimsave: pet step " + s + " threw " + x.GetType().Name); },
                    out step);
                from = look == null ? "no stock look" : "pet step " + step;
                return look == null ? null : look.Made;
            }
            finally
            {
                sDsAt = "stock dispose";
                b.Dispose();
                if (trip != null) try { trip.Dispose(false, false); } catch (Exception x) { ShortcutLog("desimsave: travel copy dispose threw " + x.GetType().Name); }
            }
        }

        // a Sim with no usable outfit and no clean donor. Own face, skin and hair where an own outfit still reads, CC parts off.
        // Nothing here yields (runs inside a save): no Genetics. PartSearch directly, EA's cached search can time-slice
        static List<KeyValuePair<OutfitCategories, ResourceKey>> DsHumanStock(SimDescription d, out string from)
        {
            SimBuilder b = new SimBuilder();
            try
            {
                b.TextureSize = 1024u;
                b.UseCompression = true;
                List<ResourceKey> own = DsOtherOutfits(d);
                int step;
                DsLook look = PetStockCore.Dress<DsLook>(
                    delegate(int s, int i) { return DsHumanLook(b, d, own.Count > 0 ? new SimOutfit(own[0]) : null, s == 1); },
                    delegate(int s, DsLook l) { return DsPetClean(l); },
                    delegate(int s, Exception x) { ShortcutLog("desimsave: stock clothes step " + s + " threw " + x.GetType().Name); },
                    out step);
                from = look == null ? "no stock look" : step == 1 ? "random EA clothes" : "EA default clothes";
                return look == null ? null : look.Made;
            }
            finally { b.Dispose(); }
        }

        static DsLook DsHumanLook(SimBuilder b, SimDescription d, SimOutfit own, bool random)
        {
            List<PetStockCore.Part> clothes = null;
            if (random)
            {
                List<PetStockCore.Part> all = new List<PetStockCore.Part>();
                foreach (CASPart p in new PartSearch())
                    all.Add(new PetStockCore.Part { Ags = (uint)p.AgeGenderSpecies, Type = (int)p.BodyType, Flags = p.CategoryFlags, Item = p });
                clothes = PetStockCore.Clothes(all, (uint)d.Age | (uint)d.Gender | (uint)d.Species, (uint)OutfitCategories.Everyday,
                    PetStockCore.Seed(d.SimDescriptionId, (uint)d.Species, (uint)d.Age, (uint)d.Gender),
                    delegate(PetStockCore.Part p) { return DsCc(((CASPart)p.Item).Key); });
                if (clothes == null) return null;
            }
            DsLook look = new DsLook { Made = new List<KeyValuePair<OutfitCategories, ResourceKey>>() };
            foreach (OutfitCategories cat in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Naked })
            {
                b.Clear();
                if (own != null && own.IsValid)
                {
                    OutfitUtils.SetOutfit(b, own, d, false);
                    b.RemoveParts(BodyTypes.FullBody, BodyTypes.UpperBody, BodyTypes.LowerBody, BodyTypes.Shoes);
                    foreach (CASPart p in own.Parts) if (DsCc(p.Key)) b.RemovePart(p);
                }
                else b.SkinTone = d.SkinToneKey;
                b.Species = d.Species; b.Age = d.Age; b.Gender = d.Gender;
                if (cat == OutfitCategories.Everyday && clothes != null)
                    foreach (PetStockCore.Part p in clothes) b.AddPart((CASPart)p.Item);
                OutfitUtils.AddMissingParts(b, cat, false, d, false);   // false = EA's fixed defaults, not a random part
                OutfitUtils.MakeAgeAppropriate(b, cat, d);
                b.MorphFat = Math.Max(d.Weight, 0f); b.MorphThin = Math.Max(-d.Weight, 0f); b.MorphFit = d.Fitness;
                ResourceKey k = b.CacheOutfit("ts3fixes_recreate_" + d.SimDescriptionId + "_" + cat);
                if (!new SimOutfit(k).IsValid) return null;
                look.Made.Add(new KeyValuePair<OutfitCategories, ResourceKey>(cat, k));
            }
            return look;
        }

        // the pet's other valid outfits, the maternity map included
        static List<ResourceKey> DsPetOwn(SimDescription d)
        {
            List<ResourceKey> keys = DsOtherOutfits(d);
            try
            {
                OutfitCategoryMap m = sCtMaternity.GetValue(d) as OutfitCategoryMap;
                if (m != null)
                    foreach (OutfitCategories cat in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Naked })
                    {
                        System.Collections.ArrayList l = m[cat] as System.Collections.ArrayList;
                        if (l != null) foreach (SimOutfit o in l) if (o != null && o.IsValid) keys.Add(o.Key);
                    }
            }
            catch (Exception x) { ShortcutLog("desimsave: maternity outfits threw " + x.GetType().Name); }
            return keys;
        }

        // empty without EP5 (EA leaves the list empty, and the lookup then throws)
        static List<CASController.BreedOutfit> DsPetBreeds(SimDescription d)
        {
            try
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return new List<CASController.BreedOutfit>();
                CASLogic.LoadPetBreedsXML();
                return CASLogic.GetBreedOutfitList(d.Species).FindAll(delegate(CASController.BreedOutfit x) { return !x.BreedOutfitName.Contains("Delta"); });
            }
            catch (Exception x) { ShortcutLog("desimsave: pet breeds threw " + x.GetType().Name); return new List<CASController.BreedOutfit>(); }
        }

        static DsLook DsPetCopy(SimBuilder b, SimDescription d, SimOutfit src)
        {
            if (src == null || !src.IsValid) return null;
            return DsPetCache(b, d, delegate
            {
                OutfitUtils.SetOutfit(b, src, d, false);
                b.Species = d.Species; b.Age = d.Age; b.Gender = d.Gender;   // SetOutfit takes the source's
            }, src.Key);
        }

        static DsLook DsPetPreset(SimBuilder b, SimDescription d, CASController.BreedOutfit breed, ulong coatSeed)
        {
            SimOutfit preset = new SimOutfit(ResourceKey.CreateOutfitKey(breed.BreedOutfitName, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP5)));
            if (!preset.IsValid) return null;
            SimOutfit coat = breed.CoatKeys.Count == 0 ? null : new SimOutfit(breed.CoatKeys[(int)(coatSeed % (ulong)breed.CoatKeys.Count)]);
            DsLook look = DsPetCache(b, d, delegate
            {
                OutfitUtils.SetOutfit(b, preset, d, false);
                b.Species = d.Species; b.Age = d.Age; b.Gender = d.Gender;   // SetOutfit takes the preset's
                if (coat != null && coat.IsValid) CASLogic.ExecuteSetCoat(b, coat);
                if (d.Elder) CASLogic.MakePetElder(b);
            }, preset.Key);
            if (look == null) return null;
            look.Source = new Dictionary<ResourceKey, bool>();
            foreach (SimOutfit s in new SimOutfit[] { preset, coat })
                if (s != null && s.IsValid) foreach (CASPart p in s.Parts) look.Source[p.Key] = true;
            return look;
        }

        // Everyday and Naked of the pet's own: missing parts by EA's fixed defaults (horse hair colours from the record), then its body shape
        static DsLook DsPetCache(SimBuilder b, SimDescription d, DsSetFn set, ResourceKey not)
        {
            DsLook look = new DsLook { Made = new List<KeyValuePair<OutfitCategories, ResourceKey>>() };
            foreach (OutfitCategories cat in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Naked })
            {
                b.Clear();
                set();
                OutfitUtils.AddMissingParts(b, cat, false, d, false);
                OutfitUtils.MakeAgeAppropriate(b, cat, d);
                b.MorphFat = Math.Max(d.Weight, 0f); b.MorphThin = Math.Max(-d.Weight, 0f); b.MorphFit = d.Fitness;
                ResourceKey k = b.CacheOutfit("ts3fixes_pet_" + d.SimDescriptionId + "_" + cat);
                if (k == not || !new SimOutfit(k).IsValid) return null;
                look.Made.Add(new KeyValuePair<OutfitCategories, ResourceKey>(cat, k));
            }
            return look;
        }

        // the old map with only its unreadable entries gone; made (null = none) takes the place of the first in its category
        static OutfitCategoryMap DsMend(OutfitCategoryMap old, List<KeyValuePair<OutfitCategories, ResourceKey>> made)
        {
            OutfitCategoryMap m = new OutfitCategoryMap();
            PetStockCore.OkFn ok = delegate(object o) { SimOutfit s = o as SimOutfit; return s != null && s.IsValid; };
            if (old != null)
                try
                {
                    foreach (System.Collections.DictionaryEntry e in old)
                    {
                        object now = null;
                        if (made != null) foreach (KeyValuePair<OutfitCategories, ResourceKey> n in made) if (n.Key.Equals(e.Key)) now = new SimOutfit(n.Value);
                        System.Collections.ArrayList l = PetStockCore.Mend(e.Value as System.Collections.IList, now, ok);
                        if (l != null) m[e.Key] = l;
                    }
                }
                catch (Exception x) { ShortcutLog("desimsave: outfit map threw " + x.GetType().Name); }
            if (made != null)
                foreach (KeyValuePair<OutfitCategories, ResourceKey> n in made)
                    if (!m.ContainsKey(n.Key)) m[n.Key] = PetStockCore.Mend(null, new SimOutfit(n.Value), ok);
            return m;
        }

        // the game's answer for the part's resource: an outfit's part key has its layer in the group, and with it EA's own parts read as CC
        static bool DsCc(ResourceKey k) { return DownloadContent.IsCustomContent(new ResourceKey(k.InstanceId, k.TypeId, PetStockCore.BaseGroup(k.GroupId))); }

        // no CC: the game's own answer for every part; a preset look also takes only parts of its preset, its coat or EP5
        static bool DsPetClean(DsLook l)
        {
            uint ep5 = ResourceUtils.ProductVersionToGroupId(ProductVersion.EP5) >> 24;
            foreach (KeyValuePair<OutfitCategories, ResourceKey> e in l.Made)
            {
                CASPart[] parts = new SimOutfit(e.Value).Parts;
                if (parts == null || parts.Length == 0) { ShortcutLog("desimsave: preset rejected why=no parts in " + e.Key); return false; }
                foreach (CASPart p in parts)
                    if (DsCc(p.Key) || l.Source != null && !l.Source.ContainsKey(p.Key) && p.Key.GroupId >> 24 != ep5)
                    { ShortcutLog("desimsave: preset rejected why=" + (DsCc(p.Key) ? "CC part " : "part outside the preset ") + p.Key + " in " + e.Key); return false; }
            }
            return true;
        }
    }
}
