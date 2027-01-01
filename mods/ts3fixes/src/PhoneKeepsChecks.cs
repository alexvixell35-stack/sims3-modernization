using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Fixes
{
    // Harness checks of PhoneKeeps.cs (docs/12703). Real: the things, the game's store for pockets (DownloadContent.StoreInventory and ImportInventory, which
    // make the new objects and call Inventory.ImportContent) and BinCommon.CreateSimInventories. Forced: a Sim of our own, no trip is made.
    // force: one step. The Sim and its things are destroyed at the end; the played family is not touched.
    public static partial class Fixes
    {
        delegate string PhkForce(Sim me, Sim other);
        delegate void PhkMerge(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap);

        static object PhkCheck(string sw, string what, int slot, PhkForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            Sim other = null;
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    Service s = Sims3.Gameplay.Services.PizzaDelivery.Instance;
                    SimDescription d = s == null ? null : Service.CreateSimDescription(s, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                    other = d == null ? null : s.CreateNpcSim(d, me.Position);
                    line += other == null || other.Inventory == null ? "no test Sim; verdict: SETUP" : force(me, other);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            finally { if (other != null) PhkGone(other); }
            DiagLine(line);
            return line;
        }

        static void PhkGone(Sim s)
        {
            try
            {
                SimDescription d = s.SimDescription;
                s.Inventory.DestroyItems();
                s.Destroy();
                if (d != null) d.Dispose();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { DiagLine("phonekeeps check: the test Sim could not be taken away: " + ex.Message); }
        }

        // As HouseholdContents stores a pocket before a trip or a move.
        static ulong PhkStore(Inventory pocket)
        {
            ObjectIdTable ids = new ObjectIdTable();
            pocket.AddToObjectIdTable(ids);
            return DownloadContent.StoreInventory(pocket, ids);
        }

        // Out and in again. The pocket's old things are destroyed by Inventory.ImportContent, the new ones are made by the game.
        static bool PhkRound(Inventory pocket)
        {
            ulong id = PhkStore(pocket);
            if (id == 0UL) return false;
            bool ok = DownloadContent.ImportInventory(id, pocket);
            DownloadContent.DeleteInventory(id);
            return ok;
        }

        static PhoneSmart PhkPhone(Inventory pocket)
        {
            PhoneSmart p = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9, "Sims3.Gameplay.Objects.Electronics.PhoneSmart", null) as PhoneSmart;
            return p != null && pocket.TryToAddTemporary(p) ? p : null;
        }

        static bool PhkPhoto(Sim painter, Inventory into)
        {
            PhotographInitParameters init = new PhotographInitParameters(painter, ResourceKey.CreateTextureKey("easelPainting_OrangeAndApple", 0u), 10, PhotographSize.SmartPhone,
                PaintingStyle.PhotoPlain, null, null, GameUtils.GetCurrentWorld(), OccupationNames.Undefined, JobId.Invalid);
            Photograph p = GlobalFunctions.CreateObjectOutOfWorld("frameEP09Tall", ProductVersion.EP9, null, init) as Photograph;
            return p != null && into != null && into.TryToAddTemporary(p);
        }

        static int PhkCount(Inventory i) { return i == null ? -1 : i.FindAll<Photograph>(false).Count; }

        // A smart phone with two photos, a ringtone of our choice and silence. null: why is in "not".
        static PhoneSmart PhkFull(Sim s, uint ring, ref string not)
        {
            s.Inventory.DestroyItems();
            PhoneSmart p = PhkPhone(s.Inventory);
            if (p == null) { not = "no smart phone in the pocket"; return null; }
            if (!PhkPhoto(s, p.Inventory) || !PhkPhoto(s, p.Inventory) || PhkCount(p.Inventory) != 2) { not = "photos in the phone " + PhkCount(p.Inventory) + " of 2"; return null; }
            p.Silenced = true;
            p.SetRingtoneWithoutAudio(ring);
            return p;
        }

        // EA's step before the way home, for a travelling household with this Sim only. Nothing yields in between, so nobody else sees the trip. null: done.
        static string PhkWayHome(Sim s)
        {
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kInstAll | BindingFlags.Static);
            FieldInfo g = f == null ? null : f.FieldType.GetField("mTravelHouse", kInstAll);
            if (g == null) return "the field of the trip or of its household was not found";
            object was = f.GetValue(null);
            try
            {
                object trip = Activator.CreateInstance(f.FieldType, true);
                Household h = new Household(false);  // on no list of the game, the Sim does not move
                h.AllSimDescriptions.Add(s.SimDescription);
                g.SetValue(trip, h);
                f.SetValue(null, trip);
                if (GameStates.TravelHousehold != h) return "no trip set";
                GameStates.CopyPhotosToInventory();
                return null;
            }
            finally { f.SetValue(null, was); }
        }

        static string PhkForceAll(Sim me, Sim s)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "University Life (EP9) is not installed; verdict: SETUP";
            uint ring = 0;
            if (Phone.sRingtones != null) foreach (uint k in Phone.sRingtones.Keys) ring = k;
            if (ring == 0) return "no ringtones; verdict: SETUP";
            string not = null;
            // 1. a pocket with the phone and one more photo, stored and read back
            PhoneSmart old = PhkFull(s, ring, ref not);
            if (old == null) return not + "; verdict: SETUP";
            if (!PhkPhoto(s, s.Inventory) || PhkCount(s.Inventory) != 1) return "no photo in the pocket; verdict: SETUP";
            ObjectGuid was = old.ObjectId;
            if (!PhkRound(s.Inventory)) return "the pocket was not stored or not read; verdict: SETUP";
            PhoneCell now = s.Inventory.Find<IPhoneCell>() as PhoneCell;
            if (now == null || now.ObjectId == was) return "no new phone in the pocket; verdict: SETUP";
            int inPhone = PhkCount(now.Inventory), inPocket = PhkCount(s.Inventory);
            bool set = now.Silenced && now.GetRingtone() == ring;
            string line = "phone photos 2 -> " + inPhone + ", pocket photos 1 -> " + inPocket + ", ringtone and silence kept " + set;
            // 2. the same phone arrives for a Sim who holds one: that one stays, has one photo and room for one more only
            if (PhkFull(s, ring, ref not) == null) return line + "; second case: " + not + "; verdict: SETUP";
            HouseholdContents box = new HouseholdContents();
            ulong id = PhkStore(s.Inventory);
            FieldInfo inv = typeof(HouseholdContents).GetField("mInventories", kInstAll);
            Type bin = typeof(Inventory).Assembly.GetType("Sims3.Gameplay.BinCommon");
            MethodInfo make = bin == null ? null : bin.GetMethod("CreateSimInventories", new Type[] { typeof(List<SimDescription>), typeof(HouseholdContents), typeof(List<ulong>) });
            if (id == 0UL || inv == null || make == null) return line + "; second case: stored " + (id != 0UL) + ", field " + (inv != null) + ", method " + (make != null) + "; verdict: SETUP";
            inv.SetValue(box, new ulong[] { id });
            s.Inventory.DestroyItems();
            PhoneSmart stays = PhkPhone(s.Inventory);
            if (stays == null || !PhkPhoto(s, stays.Inventory)) return line + "; second case: no phone with a photo to stay; verdict: SETUP";
            stays.Inventory.mMaxInventoryCapacity = 2;
            stays.Silenced = false;
            List<SimDescription> one = new List<SimDescription>();
            one.Add(s.SimDescription);
            ((PhkMerge)Delegate.CreateDelegate(typeof(PhkMerge), make))(one, box, null);
            if (!s.Inventory.Contains(stays)) return line + "; second case: the phone did not stay; verdict: SETUP";
            int kept = PhkCount(stays.Inventory), rest = PhkCount(s.Inventory);
            bool set2 = stays.Silenced && stays.GetRingtone() == ring;
            line += "; phone that stays (room for 2) 1 -> " + kept + ", rest in the pocket " + rest + ", settings taken over " + set2;
            // 3. the way home from a trip: EA's step with the photos, then the pocket is stored and read back
            if (PhkFull(s, ring, ref not) == null) return line + "; way home: " + not + "; verdict: SETUP";
            not = PhkWayHome(s);
            if (not != null) return line + "; way home: " + not + "; verdict: SETUP";
            if (!PhkRound(s.Inventory)) return line + "; way home: the pocket was not stored or not read; verdict: SETUP";
            PhoneCell home = s.Inventory.Find<IPhoneCell>() as PhoneCell;
            if (home == null) return line + "; way home: no phone in the pocket; verdict: SETUP";
            int homePhone = PhkCount(home.Inventory), homePocket = PhkCount(s.Inventory);
            line += "; way home from a trip: phone photos 2 -> " + homePhone + ", pocket photos 0 -> " + homePocket;
            bool good = inPhone == 2 && set && kept == 2 && rest == 1 && set2 && homePhone == 2 && homePocket == 0;
            bool bad = inPhone == 0 && !set && kept == 1 && rest == 0 && !set2 && homePhone == 0 && homePocket == 0;  // EA moves them into the pocket, and the pocket of a Sim who is not played throws photos away
            return line + "; verdict: " + (inPocket != 1 ? "WRONG" : good ? "FIXED" : bad ? "BROKEN" : "WRONG");
        }

        static string HbkSay(ServingContainer s)
        {
            if (!s.HasHerb) return "none";
            object h = s.AddedHerb;
            return sHbkName.GetValue(h) + " " + sHbkQuality.GetValue(h);
        }

        // A dish with basil and one without, as a group meal or single plates, through the pocket.
        static string HbkOne(Sim s, Recipe recipe, Recipe.MealQuantity size, out int state)
        {
            state = -1;
            s.Inventory.DestroyItems();
            for (int i = 0; i < 2; i++)
            {
                ServingContainer d = recipe.CreateFinishedFood(size, Quality.Nice) as ServingContainer;
                if (d == null) return size + ": no dish; ";
                if (i == 0) { d.AddHerb(new Herb.HerbData("Basil", Quality.Perfect)); if (HbkSay(d) != "Basil Perfect") return size + ": no herb on it; "; }
                if (!s.Inventory.TryToAddTemporary(d)) { d.Destroy(); return size + ": does not go into the pocket; "; }
            }
            if (!PhkRound(s.Inventory)) return size + ": not stored or not read; ";
            List<ServingContainer> now = s.Inventory.FindAll<ServingContainer>(false);
            int basil = 0, none = 0;
            foreach (ServingContainer d in now) { string h = HbkSay(d); if (h == "Basil Perfect") basil++; else if (h == "none") none++; }
            if (now.Count == 2) state = basil == 1 && none == 1 ? 1 : none == 2 ? 0 : 2;
            return size + ": dishes " + now.Count + ", with Basil Perfect 1 -> " + basil + ", without 1 -> " + none + "; ";
        }

        static string HbkForceAll(Sim me, Sim s)
        {
            if (Herb.sIngredientToHerbDataMap == null || !Herb.sIngredientToHerbDataMap.ContainsKey("Basil")) return "no basil in this game; verdict: SETUP";
            Recipe recipe = null;
            foreach (Recipe r in Recipe.Recipes) if (r.CanMakeSingleServing && r.CanMakeGroupServing && !r.IsSnack && !r.IsPetFood) { recipe = r; break; }
            if (recipe == null) return "no recipe; verdict: SETUP";
            int a, b;
            string line = HbkOne(s, recipe, Recipe.MealQuantity.Group, out a) + HbkOne(s, recipe, Recipe.MealQuantity.Single, out b);
            return line + "verdict: " + (a == -1 || b == -1 ? "SETUP" : a == 1 && b == 1 ? "FIXED" : a == 0 && b == 0 ? "BROKEN" : "WRONG");
        }

        static string CtkWho(GameObject o, Sim old, Sim fresh)
        {
            if (o == null) return "gone";
            CatHuntingComponent c = o.CatHuntingComponent;
            ulong id = c == null ? 0UL : (ulong)sCtkId.GetValue(c);
            if (id == 0UL) return "nobody";
            string who = id == old.SimDescription.SimDescriptionId ? "same id" : id == fresh.SimDescription.SimDescriptionId ? "new id" : "a stranger";
            return who + (c.HasBeenCaught && c.IsViewable(old) && (string)sCtkName.GetValue(c) == old.SimDescription.FirstName ? "" : " but not all");
        }

        static GameObject CtkMake(int kind)
        {
            if (kind == 0)
                foreach (KeyValuePair<MinorPetSpecies, MinorPetData> d in MinorPet.sData) if (d.Value.PreyData != null) return MinorPet.Make(d.Key, true, false) as GameObject;
            if (kind == 1) return Fish.MakeFish(FishType.Goldfish, false);
            if (kind == 2)
                foreach (KeyValuePair<InsectType, InsectData> d in InsectData.sData) if (CtkBeetle(d.Key) != null) return Terrarium.Create(d.Key);
            return null;
        }

        static GameObject CtkFind(Inventory i, int kind)
        {
            return kind == 0 ? i.Find<MinorPet>() : kind == 1 ? (GameObject)i.Find<Fish>() : i.Find<Terrarium>();
        }

        static string CtkTrip(Sim me, Sim s, bool caught, bool map, string want, ref int good, ref int bad, ref string not)
        {
            string line = "";
            s.Inventory.DestroyItems();
            for (int k = 0; k < 3; k++)
            {
                GameObject o = CtkMake(k);
                if (o == null || o.CatHuntingComponent == null) { not = (k == 0 ? "small animal" : k == 1 ? "fish" : "beetle") + (o == null ? " not made" : " without the hunting part"); return ""; }
                if (caught) o.CatHuntingComponent.SetCatcher(me);
                if (!s.Inventory.TryToAddTemporary(o)) { o.Destroy(); not = o.GetType().Name + " does not go into the pocket"; return ""; }
            }
            Dictionary<ulong, SimDescription> was = Household.sOldIdToNewSimDescriptionMap;
            try
            {
                Household.sOldIdToNewSimDescriptionMap = map ? new Dictionary<ulong, SimDescription>() : null;
                if (map) Household.sOldIdToNewSimDescriptionMap[me.SimDescription.SimDescriptionId] = s.SimDescription;
                if (!PhkRound(s.Inventory)) { not = "the pocket was not stored or not read"; return ""; }
            }
            finally { Household.sOldIdToNewSimDescriptionMap = was; }
            for (int k = 0; k < 3; k++)
            {
                string w = CtkWho(CtkFind(s.Inventory, k), me, s);
                if (w == want) good++; else if (w == "nobody") bad++;
                line += (k == 0 ? "small animal " : k == 1 ? ", fish " : ", beetle ") + w;
            }
            return line;
        }

        static string CtkForceAll(Sim me, Sim s)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets (EP5) is not installed; verdict: SETUP";
            int good = 0, bad = 0, free = 0, x = 0;
            string not = null;
            string line = "caught by, after a trip: " + CtkTrip(me, s, true, false, "same id", ref good, ref bad, ref not);
            if (not == null) line += "; after a move where the cat got a new id: " + CtkTrip(me, s, true, true, "new id", ref good, ref bad, ref not);
            if (not == null) line += "; never caught: " + CtkTrip(me, s, false, false, "nobody", ref free, ref x, ref not);
            if (not != null) return line + not + "; verdict: SETUP";
            return line + "; verdict: " + (free != 3 ? "WRONG" : good == 6 ? "FIXED" : bad == 6 ? "BROKEN" : "WRONG");
        }

        public static object PhoneKeepsCheck(string what) { return PhkCheck("phonekeeps", what, kPhk, PhkForceAll); }
        public static object HerbKeepsCheck(string what) { return PhkCheck("herbkeeps", what, kHbk, HbkForceAll); }
        public static object CatchKeepsCheck(string what) { return PhkCheck("catchkeeps", what, kCtk, CtkForceAll); }
    }
}
