using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Fixes
{
    // docs/12703. A trip, a move to another town and the library make NEW objects and copy the state with ExportContent / ImportContent. All three ON by
    // default (EA bugs). Counters are would (switch off, lost) / done (given to the new object) / errors.
    //
    //   phonekeeps [123090-123092] the photos, the ringtone and the silence of the phone in a pocket. The phone writes them, but Inventory.ImportContent
    //                              never calls the phone's ImportContent: it only tests for a second phone. Here each phone reads its own data just before
    //                              EA's import, in EA's own order (read, then add). What a second phone holds goes to the one that is kept.
    //                              BinCommon.CreateSimInventories keeps the smart phone a Sim already has and destroys the one that arrives: its
    //                              photos and settings go over to the phone that stays. [123093] photos moved from phone to phone
    //                              Before the way home from a trip EA moves every photo out of the phone into the pocket (GameStates.CopyPhotosToInventory),
    //                              because the phone would arrive empty. Now it arrives with its photos, so that step is left out: also the photos from home stay.
    //   herbkeeps  [123100-123102] the herb on a served meal (ServingContainer.mAddedHerb, not written by EA)
    //   catchkeeps [123110-123112] which cat caught a small animal, a fish or a beetle (CatHuntingComponent, not written by EA)
    //
    // The keys of herbkeeps and catchkeeps are ours and hold plain values. EA's reader never sees a key it does not ask for.
    public static partial class Fixes
    {
        const int kPhk = 123090, kHbk = 123100, kCtk = 123110;
        const uint kPhkItems = 2151963051u;  // EA's key for the list of things in an inventory
        static uint sHbkKeyHerb, sHbkKeyQuality, sCtkKeyId, sCtkKeyName, sCtkKeyFlags;
        static Dictionary<Inventory, IPhoneSmart> sPhkStay;  // only inside BinCommon.CreateSimInventories: pocket -> the phone the Sim had before
        static readonly FieldInfo sHbkName = typeof(Herb.HerbData).GetField("mKey", kInstAll), sHbkQuality = typeof(Herb.HerbData).GetField("mHerbQuality", kInstAll),
            sCtkId = typeof(CatHuntingComponent).GetField("mCatcherId", kInstAll), sCtkName = typeof(CatHuntingComponent).GetField("mCatcherName", kInstAll),
            sCtkShown = typeof(CatHuntingComponent).GetField("mHasBeenPresented", kInstAll);

        static void ApplyPhoneKeeps()
        {
            sHbkKeyHerb = ResourceUtils.HashString32("ts3fixes.ServingContainer.Herb");
            sHbkKeyQuality = ResourceUtils.HashString32("ts3fixes.ServingContainer.HerbQuality");
            sCtkKeyId = ResourceUtils.HashString32("ts3fixes.Prey.CatcherId");
            sCtkKeyName = ResourceUtils.HashString32("ts3fixes.Prey.CatcherName");
            sCtkKeyFlags = ResourceUtils.HashString32("ts3fixes.Prey.Flags");
            Type[] r = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, w = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) };
            // without the reader EA's own rescue of the photos must stay
            if (Patch(typeof(Inventory), "ImportContent", r, typeof(PhkPocketHook), "InHook", "InOrig")) Patch(typeof(GameStates), "CopyPhotosToInventory", Type.EmptyTypes, typeof(PhkTripHook), "HomeHook", "HomeOrig");
            Type bin = typeof(Inventory).Assembly.GetType("Sims3.Gameplay.BinCommon");  // internal class
            if (bin == null) AppliedLog().Add("phonekeeps: not found: Sims3.Gameplay.BinCommon");
            else Patch(bin, "CreateSimInventories", new Type[] { typeof(List<SimDescription>), typeof(HouseholdContents), typeof(List<ulong>) }, typeof(PhkMergeHook), "MakeHook", "MakeOrig");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (sHbkName == null || sHbkQuality == null) AppliedLog().Add("herbkeeps: not found: a field of Herb.HerbData");
            else if (Patch(typeof(ServingContainer), "ImportContent", r, typeof(HbkHook), "InHook", "InOrig")) Patch(typeof(ServingContainer), "ExportContent", w, typeof(HbkHook), "OutHook", "OutOrig");
            if (sCtkId == null || sCtkName == null || sCtkShown == null) { AppliedLog().Add("catchkeeps: not found: a field of CatHuntingComponent"); return; }
            if (Patch(typeof(MinorPet), "ImportContent", r, typeof(CtkPetHook), "InHook", "InOrig")) Patch(typeof(MinorPet), "ExportContent", w, typeof(CtkPetHook), "OutHook", "OutOrig");
            if (Patch(typeof(Fish), "ImportContent", r, typeof(CtkFishHook), "InHook", "InOrig")) Patch(typeof(Fish), "ExportContent", w, typeof(CtkFishHook), "OutHook", "OutOrig");
            if (Patch(typeof(Terrarium), "ImportContent", r, typeof(CtkBugHook), "InHook", "InOrig")) Patch(typeof(Terrarium), "ExportContent", w, typeof(CtkBugHook), "OutHook", "OutOrig");
        }

        static void PhkError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // Buy mode's copy of one single thing is new, not moved: only there the thing is not in the table of ids (GameObject.CloneScriptData).
        static bool PhkMoved(GameObject o, ObjectIdTable ids) { return ids != null && ids.GetIndex(o.ObjectId) != -1; }

        // ---- phonekeeps

        // The phones of this pocket read their data. left: photos that found no room in a phone, for the pocket.
        static void PhkRead(Inventory pocket, ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader, List<IGameObject> left)
        {
            uint[] items;
            if (!reader.ReadUint32(kPhkItems, out items) || items == null) return;
            PhoneCell first = null;
            foreach (uint n in items)
            {
                PhoneCell p = GameObject.GetObject<IGameObject>(ids[(int)n]) as PhoneCell;
                IPropertyStreamReader child = p == null ? null : reader.GetChild(n);
                if (child == null) continue;
                if (!ShortcutOn("phonekeeps")) { PatchCounters()[kPhk]++; continue; }
                // EA destroys a thing that fails to read. A phone without its data is what EA has now, so it stays.
                try { p.ImportContent(keys, ids, child); }
                catch (ResetException) { throw; }
                catch (Exception e) { PhkError("phonekeeps", kPhk, e); }
                if (first != null) { PhkPhotos(p, first, left); continue; }  // EA keeps one phone only
                first = p;
                PatchCounters()[kPhk + 1]++;
            }
            IPhoneSmart had;
            if (first == null || sPhkStay == null || !sPhkStay.TryGetValue(pocket, out had)) return;
            PhoneCell stays = had as PhoneCell;
            // EA has it in the hand, out of the pocket. Still in there means that EA could not take it out: then it goes and the new one stays.
            if (stays == null || stays.HasBeenDestroyed || Inventory.ParentInventory(stays) != null) return;
            PhkPhotos(first, stays, left);
            PhkSettings(first, stays);
        }

        static void PhkPhotos(PhoneCell from, PhoneCell to, List<IGameObject> left)
        {
            if (from.Inventory == null) return;
            foreach (IPhotograph photo in from.Inventory.FindAll<IPhotograph>(false))
            {
                if (!from.Inventory.TryToRemove(photo)) continue;
                // temporary only means: not tested against what a townie may keep. EA would destroy the photo of a Sim who is not played.
                if (to.Inventory != null && to.Inventory.TryToAddTemporary(photo)) PatchCounters()[kPhk + 3]++;
                else left.Add(photo);
            }
        }

        static void PhkSettings(PhoneCell from, PhoneCell to)
        {
            to.Silenced = from.Silenced;
            to.SetRingtoneWithoutAudio(from.GetRingtone());
            PhoneSmart a = from as PhoneSmart, b = to as PhoneSmart;
            if (a == null || b == null) return;
            // EA's export has no skin: without phoneskinkeep (docs/12362) the arriving phone shows the first one, then the phone keeps its own.
            foreach (PhoneSkins s in a.mUnlockedSkins) b.UnlockPhoneSkin(s);
            if (a.GetPhoneSkin() != PhoneSkins.SkinDefault) b.SetPhoneSkin(a.GetPhoneSkin());
        }

        static void PhkPocket(Inventory pocket, List<IGameObject> left)
        {
            Sim sim = pocket.Owner as Sim;
            Household h = sim == null ? null : sim.Household;
            foreach (IGameObject photo in left)
                if (!pocket.TryToAddTemporary(photo) && h != null && h.SharedFamilyInventory != null) h.SharedFamilyInventory.Inventory.TryToAddTemporary(photo);
        }

        public class PhkPocketHook
        {
            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                Inventory pocket = (Inventory)(object)this;
                List<IGameObject> left = new List<IGameObject>();
                try { PhkRead(pocket, resKeyTable, objIdTable, reader, left); }
                catch (ResetException) { throw; }
                catch (Exception e) { PhkError("phonekeeps", kPhk, e); }
                bool r = InOrig(resKeyTable, objIdTable, reader);
                if (left.Count == 0) return r;
                try { PhkPocket(pocket, left); }
                catch (ResetException) { throw; }
                catch (Exception e) { PhkError("phonekeeps", kPhk, e); }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Inventory.ImportContent
        }

        public class PhkTripHook
        {
            public static void HomeHook() { if (!ShortcutOn("phonekeeps")) HomeOrig(); }
            public static void HomeOrig() { }  // receives GameStates.CopyPhotosToInventory (only ReturnFromVacationWorld calls it)
        }

        static Dictionary<Inventory, IPhoneSmart> PhkHeld(List<SimDescription> sims)
        {
            Dictionary<Inventory, IPhoneSmart> held = new Dictionary<Inventory, IPhoneSmart>();
            foreach (SimDescription d in sims)
            {
                Inventory pocket = d == null || d.CreatedSim == null ? null : d.CreatedSim.Inventory;
                IPhoneSmart p = pocket == null ? null : pocket.Find<IPhoneSmart>();
                if (p != null) held[pocket] = p;
            }
            return held;
        }

        public class PhkMergeHook
        {
            public static void MakeHook(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap)
            {
                Dictionary<Inventory, IPhoneSmart> was = sPhkStay;
                try
                {
                    try { sPhkStay = ShortcutOn("phonekeeps") && sims != null ? PhkHeld(sims) : null; }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sPhkStay = null; PhkError("phonekeeps", kPhk, e); }
                    MakeOrig(sims, contents, indexMap);
                }
                finally { sPhkStay = was; }
            }
            public static void MakeOrig(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap) { }  // receives BinCommon.CreateSimInventories
        }

        // ---- herbkeeps

        static void HbkOut(ServingContainer s, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            if (!s.HasHerb || !PhkMoved(s, ids)) return;
            if (!ShortcutOn("herbkeeps")) { PatchCounters()[kHbk]++; return; }
            object herb = s.AddedHerb;
            string name = sHbkName.GetValue(herb) as string;
            if (string.IsNullOrEmpty(name)) return;
            w.WriteString(sHbkKeyHerb, name);
            w.WriteInt32(sHbkKeyQuality, (int)(Quality)sHbkQuality.GetValue(herb));
        }

        static void HbkIn(ServingContainer s, IPropertyStreamReader r)
        {
            string name; int q;
            if (!r.ReadString(sHbkKeyHerb, out name, null) || string.IsNullOrEmpty(name) || s.HasHerb) return;
            r.ReadInt32(sHbkKeyQuality, out q, (int)Quality.Neutral);
            if (Herb.sIngredientToHerbDataMap == null || !Herb.sIngredientToHerbDataMap.ContainsKey(name) || !Enum.IsDefined(typeof(Quality), q)) return;
            Herb.HerbData herb = new Herb.HerbData(name, (Quality)q);
            if (s.InWorld) s.AddHerb(herb);  // with the sparkle
            else s.AddedHerb = herb;         // EA ends the sparkle of a plate that goes into a pocket or a fridge
            PatchCounters()[kHbk + 1]++;
        }

        public class HbkHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try { if (r) HbkOut((ServingContainer)(object)this, objIdTable, writer); }
                catch (ResetException) { throw; }
                catch (Exception e) { PhkError("herbkeeps", kHbk, e); }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives ServingContainer.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try { if (r && ShortcutOn("herbkeeps")) HbkIn((ServingContainer)(object)this, reader); }
                catch (ResetException) { throw; }
                catch (Exception e) { PhkError("herbkeeps", kHbk, e); }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives ServingContainer.ImportContent
        }

        // ---- catchkeeps

        static void CtkOut(bool ok, GameObject o, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            try
            {
                CatHuntingComponent c = ok ? o.CatHuntingComponent : null;
                if (c == null || !PhkMoved(o, ids)) return;
                ulong id = (ulong)sCtkId.GetValue(c);
                if (id == 0UL) return;
                if (!ShortcutOn("catchkeeps")) { PatchCounters()[kCtk]++; return; }
                w.WriteUint64(sCtkKeyId, id);
                w.WriteString(sCtkKeyName, (sCtkName.GetValue(c) as string) ?? "");
                w.WriteInt32(sCtkKeyFlags, ((bool)sCtkShown.GetValue(c) ? 1 : 0) | (c.IsUnconscious ? 2 : 0));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PhkError("catchkeeps", kCtk, e); }
        }

        // prey: EA's data of this kind. EA adds the component when the object starts, but a new object of an import learns only afterwards what kind it is.
        static void CtkIn(bool ok, GameObject o, CatHuntingComponent.PreyData prey, IPropertyStreamReader r)
        {
            try
            {
                ulong id; string name; int flags;
                if (!ok || !ShortcutOn("catchkeeps") || !r.ReadUint64(sCtkKeyId, out id, 0UL) || id == 0UL) return;
                // AddComponent refuses this kind of component once the object has started; this is EA's way for imports.
                if (o.CatHuntingComponent == null && prey != null && GameUtils.IsInstalled(ProductVersion.EP5)
                    && o.AddComponentFromImport<CatHuntingComponent>(new object[] { prey }) && o.CatHuntingComponent != null) o.CatHuntingComponent.OnStartup();  // its entries in the menu
                CatHuntingComponent c = o.CatHuntingComponent;
                if (c == null) return;
                r.ReadString(sCtkKeyName, out name, "");
                r.ReadInt32(sCtkKeyFlags, out flags, 0);
                // A cat whose id was taken already got a new one. EA's map knows it until the household is placed; pockets and house are read before that.
                SimDescription cat;
                if (Household.sOldIdToNewSimDescriptionMap != null && Household.sOldIdToNewSimDescriptionMap.TryGetValue(id, out cat) && cat != null) id = cat.SimDescriptionId;
                sCtkId.SetValue(c, id);
                sCtkName.SetValue(c, name ?? "");
                sCtkShown.SetValue(c, (flags & 1) != 0);
                c.IsUnconscious = (flags & 2) != 0;  // in a Sim's pocket EA sets it anew when the thing is added
                c.HasBeenCaught = true;
                PatchCounters()[kCtk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PhkError("catchkeeps", kCtk, e); }
        }

        static CatHuntingComponent.PreyData CtkBeetle(InsectType t)
        {
            InsectData d;
            BeetleData b = InsectData.sData.TryGetValue(t, out d) ? d as BeetleData : null;
            return b == null ? null : b.PreyData;
        }

        public class CtkPetHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                CtkOut(r, (GameObject)(object)this, objIdTable, writer);
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives MinorPet.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                MinorPet p = (MinorPet)(object)this;
                CtkIn(r, p, p.Data == null ? null : p.Data.PreyData, reader);
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives MinorPet.ImportContent
        }

        public class CtkFishHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                CtkOut(r, (GameObject)(object)this, objIdTable, writer);
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives Fish.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                CtkIn(r, (GameObject)(object)this, null, reader);  // a fish has the component from the start
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Fish.ImportContent
        }

        public class CtkBugHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                CtkOut(r, (GameObject)(object)this, objIdTable, writer);
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives Terrarium.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                CtkIn(r, (GameObject)(object)this, r ? CtkBeetle(((Terrarium)(object)this).InsectType) : null, reader);
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Terrarium.ImportContent
        }
    }
}
