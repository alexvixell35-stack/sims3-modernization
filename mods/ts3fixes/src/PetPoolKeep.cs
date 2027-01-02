using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12791: a family can adopt back the pet the social worker took. Two switches, both on.
    // The worker puts the animal into the adoption pool of its kind (PetAdoption.PutPetBackToPool). The adults may not adopt for 5 days
    // (SocialComponent.kDaysSimCannotAdopt), and in that time the game throws it out again in two ways:
    //   petpoolkeep   the pool is full (6 a kind, 8 in Appaloosa Plains): the game drops any pet of it, also the one taken a minute before. Now another one
    //                 makes room: a pet without relatives, else one with them, else the one that has been kept longest.
    //   petpoolnight  PetPoolManager.RefreshPool, every midnight: 1 to 3 pets of each kind go, and all of them when there are no more than that. Now a taken pet
    //                 is not among them until the 5 days and 3 more are over.
    // Kept is a pet that came in through PutPetBackToPool within those days (also one the player gave away). That is in memory only; after a load the save tells it:
    // the pool's own pets know nobody. A pet that knows a Sim who may not adopt yet (SocialComponent.CanAdoptPets, saved with its alarm) is a taken one, whenever they
    // last talked; the alarm gives the day, and the note is written again for the 3 days more. Without a ban: it has talked to people with a home within those days.
    // The dropping itself stays the game's RandomRemovePet and ClearAllPets, with petpoolghost (docs/588) and petpoolorphan (docs/534) on them: they are only
    // shown the pets that may go. Nothing new in a save; its lists hold other animals than without the fix.
    public static partial class Fixes
    {
        const int kPkpRoom = 126140, kPkpNight = 126150;
        const float kPkpExtraDays = 3f;

        static readonly FieldInfo sPkpIds = typeof(PetPool).GetField("mSimDescriptionIds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPkpBan = typeof(SocialComponent).GetField("kDaysSimCannotAdopt", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPkpBanAlarm = typeof(SocialComponent).GetField("mPetAdoptionAlarm", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Dictionary<ulong, DateAndTime> sPkpTaken = new Dictionary<ulong, DateAndTime>();

        static void ApplyPetPoolKeep()
        {
            if (sPkpIds == null || sPkpIds.FieldType != typeof(List<ulong>)) { AppliedLog().Add("petpoolkeep, petpoolnight: PetPool.mSimDescriptionIds not found, off"); return; }
            Patch(typeof(PetAdoption), "PutPetBackToPool", new Type[] { typeof(SimDescription) }, typeof(PkpTakenHook), "TakenHook", "TakenOrig");
            Patch(typeof(PetPoolManager), "RefreshPool", new Type[] { typeof(PetPoolType), typeof(int) }, typeof(PkpNightHook), "NightHook", "NightOrig");
        }

        // ---- who is kept ----

        static bool PkpAdoptKind(PetPoolType t) { return t == PetPoolType.AdoptCat || t == PetPoolType.AdoptDog || t == PetPoolType.AdoptHorse; }

        static float PkpDays() { return (sPkpBan == null ? 5f : (float)sPkpBan.GetValue(null)) + kPkpExtraDays; }

        // Days since it came in: -1 = not seen by us in this town (loaded since, or the note is of another save).
        static float PkpSince(ulong id)
        {
            DateAndTime t;
            return sPkpTaken.TryGetValue(id, out t) ? SimClock.ElapsedTime(TimeUnit.Days, t) : -1f;
        }

        static bool PkpKept(SimDescription d)
        {
            float days = PkpSince(d.SimDescriptionId);
            return days >= 0f ? days < PkpDays() : PkpHadFamily(d);
        }

        static DateAndTime PkpAgo(float days) { return new DateAndTime(SimClock.CurrentTime().Ticks - SimClock.ConvertToTicks(days, TimeUnit.Days)); }

        // Days since the worker forbade this human to adopt, by the saved alarm that ends it (0 when the alarm cannot be read); -1 = may adopt.
        static float PkpBanned(SimDescription human)
        {
            Sim s = human.CreatedSim;
            if (s == null || s.SocialComponent == null || s.SocialComponent.CanAdoptPets) return -1f;
            float ban = PkpDays() - kPkpExtraDays;
            float left = sPkpBanAlarm == null ? 0f : s.GetTimeLeft((AlarmHandle)sPkpBanAlarm.GetValue(s.SocialComponent), TimeUnit.Days);
            return left > 0f && left < ban ? ban - left : 0f;
        }

        static bool PkpHadFamily(SimDescription d)
        {
            Dictionary<SimDescription, Relationship> all;
            if (Relationship.sAllRelationships == null || !Relationship.sAllRelationships.TryGetValue(d, out all) || all == null) return false;
            bool met = false;
            foreach (KeyValuePair<SimDescription, Relationship> p in all)
            {
                if (p.Key == null || p.Value == null || !p.Key.IsHuman || p.Key.Household == null || p.Key.Household.IsSpecialHousehold) continue;
                float banned = PkpBanned(p.Key);
                if (banned >= 0f)
                {
                    sPkpTaken[d.SimDescriptionId] = PkpAgo(banned);
                    PatchCounters()[kPkpNight + 4]++;
                    return true;
                }
                DateAndTime talked = p.Value.WhenLastTalked;
                if (talked.Ticks == 0) continue;
                float days = SimClock.ElapsedTime(TimeUnit.Days, talked);
                if (days >= 0f && days < PkpDays()) met = true;
            }
            return met;
        }

        static SimDescription PkpPet(ulong id)
        {
            Household h = Household.PetHousehold;
            return h == null ? null : h.CurrentMembers.GetSimDescriptionFromId(id);
        }

        static List<ulong> PkpKeptOf(PetPool pool)
        {
            List<ulong> kept = new List<ulong>();
            if (pool.SimDescriptionIds == null) return kept;
            foreach (ulong id in pool.SimDescriptionIds)
            {
                SimDescription d = PkpPet(id);
                if (d != null && PkpKept(d)) kept.Add(id);
            }
            return kept;
        }

        // ---- the pool's list while the game drops pets: out of sight, and back ----

        static void PkpHide(PetPool pool, List<ulong> away)
        {
            List<ulong> ids = (List<ulong>)sPkpIds.GetValue(pool);
            foreach (ulong id in away) ids.Remove(id);
        }

        static void PkpBack(PetPool pool, List<ulong> away)
        {
            if (away.Count == 0) return;
            List<ulong> ids = (List<ulong>)sPkpIds.GetValue(pool);  // null after the last one went
            if (ids == null) { ids = new List<ulong>(); sPkpIds.SetValue(pool, ids); }
            foreach (ulong id in away) if (!ids.Contains(id)) ids.Add(id);
        }

        // ---- petpoolkeep ----

        // Who makes room. 0 = nobody left to ask.
        static ulong PkpPick(PetPool pool, List<ulong> kept, out bool relative, out bool longest)
        {
            List<ulong> free = new List<ulong>(), others = new List<ulong>();
            foreach (ulong id in pool.SimDescriptionIds)
            {
                SimDescription d = PkpPet(id);
                if (d == null || kept.Contains(id)) continue;
                if (d.CreatedSim == null && (d.Genealogy == null || !d.Genealogy.HasAnyGenealogyRelations())) free.Add(id); else others.Add(id);
            }
            relative = free.Count == 0 && others.Count > 0;
            longest = free.Count == 0 && others.Count == 0;
            if (free.Count > 0) return RandomUtil.GetRandomObjectFromList(free);
            if (others.Count > 0) return RandomUtil.GetRandomObjectFromList(others);
            ulong oldest = 0; float most = -1f;
            foreach (ulong id in kept)
            {
                float days = PkpSince(id);
                if (days < 0f) days = PkpDays();  // from before the load, and no ban tells the day
                if (days > most) { most = days; oldest = id; }
            }
            return oldest;
        }

        static void PkpMakeRoom(PetPool pool)
        {
            List<ulong> kept = PkpKeptOf(pool);
            if (kept.Count == 0) return;  // the game's own pets only: as the game does it
            int[] c = PatchCounters();
            c[kPkpRoom]++;
            if (!ShortcutOn("petpoolkeep")) return;
            foreach (ulong id in new List<ulong>(pool.SimDescriptionIds))
                if (PkpPet(id) == null) { pool.RemoveId(id); c[kPkpRoom + 5]++; }  // a pet that is gone takes the room of a live one
            if (!pool.IsFull()) { c[kPkpRoom + 1]++; return; }
            bool relative, longest;
            ulong go = PkpPick(pool, kept, out relative, out longest);
            if (go == 0) return;
            List<ulong> stay = new List<ulong>(pool.SimDescriptionIds);
            stay.Remove(go);
            PkpHide(pool, stay);
            try { pool.RandomRemovePet(); }  // finds only the chosen one
            finally { PkpBack(pool, stay); }
            if (pool.IsFull()) return;  // the game's own way follows
            c[kPkpRoom + 1]++;
            if (relative) c[kPkpRoom + 3]++;
            if (longest) c[kPkpRoom + 4]++;
        }

        public class PkpTakenHook
        {
            public static void TakenHook(SimDescription pet)
            {
                try
                {
                    PetPoolType t = pet == null ? PetPoolType.None : PetAdoption.GetTypeBySpecies(pet.Species);
                    PetPool pool;
                    if (PkpAdoptKind(t))
                    {
                        sPkpTaken[pet.SimDescriptionId] = SimClock.CurrentTime();
                        if (PetPoolManager.IsPoolFull(t) && PetPoolManager.TryGetPetPool(t, out pool)) PkpMakeRoom(pool);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPkpRoom + 2]++; }
                TakenOrig(pet);
            }
            public static void TakenOrig(SimDescription pet) { }
        }

        // ---- petpoolnight ----

        // The kept pets of the pool, taken out of its list; null when there are none or the switch is off.
        static List<ulong> PkpNightHide(PetPoolType type, out PetPool pool)
        {
            pool = null;
            if (!PkpAdoptKind(type) || !PetPoolManager.TryGetPetPool(type, out pool) || pool == null) return null;
            List<ulong> kept = PkpKeptOf(pool);
            if (kept.Count == 0) return null;
            int[] c = PatchCounters();
            c[kPkpNight] += kept.Count;
            if (!ShortcutOn("petpoolnight")) return null;
            foreach (ulong id in kept) if (PkpSince(id) < 0f) c[kPkpNight + 3]++;
            PkpHide(pool, kept);
            return kept;
        }

        static void PkpNightBack(PetPool pool, List<ulong> kept)
        {
            if (kept == null) return;
            PkpBack(pool, kept);
            PatchCounters()[kPkpNight + 1] += kept.Count;
        }

        public class PkpNightHook
        {
            public static void NightHook(PetPoolType type, int number)
            {
                PetPool pool = null;
                List<ulong> kept = null;
                try { kept = PkpNightHide(type, out pool); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPkpNight + 2]++; }
                try { NightOrig(type, number); }
                finally { PkpNightBack(pool, kept); }
            }
            public static void NightOrig(PetPoolType type, int number) { }
        }
    }
}
