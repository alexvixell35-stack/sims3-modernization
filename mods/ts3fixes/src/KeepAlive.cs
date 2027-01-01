using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // keeptimers, newpetname, botdoctor (docs/12728), ON by default (EA bugs). No tuning file changes, nothing new in a save.
    //
    // keeptimers: a Sim who is reset inside a building or at an object resets that too (it is the container of his posture), and GameObject.DoReset then deletes every
    //   DeleteOnReset and NeverPersisted alarm the object owns. EA adds these only at startup, so the stadium's games keep the old score, fish are not fed, and the
    //   school bells are silent until the next load. Here: EA's own OnReset runs without seeing the alarms on the list below (they leave the manager's owner index
    //   for that one call, as simresetalarms does for Sims) and go back entry by entry. The timers themselves are not touched and none is added, so none can ring twice.
    //   The hook is SraHook (SimResetAlarms.cs): AlarmManager.OnReset is swapped only once.
    // newpetname: a bought horse, an invited unicorn and a pet from a neighbour's litter keep a stranger's surname; phone adoption, strays and wild horses get the
    //   adopter's. Same rule here, once the pet is in the household. Friendship stays as EA has it.
    // botdoctor: a Plumbot may use a talk only when it lists one of his chips. EA lists none for the four medical talks, although the medical career takes Plumbots
    //   with the Professional chip. That chip is added to the four talks in memory. A talk that has a list already (a tuning mod) is left alone.
    public static partial class Fixes
    {
        const int kKtm = 124010;  // daily timers deleted (off) / kept (on) / errors
        const int kNpn = 124020;  // pets with a stranger's surname (off) / given the family's (on) / errors
        const int kBtd = 124030;  // medical talks without the chip (off) / chip added (on) / errors

        static void ApplyKeepAlive()
        {
            Patch(typeof(PetAdoption), "PetAdoptionEnd", typeof(NpnHook), "EndHook", "EndOrig");  // ShortcutOn("newpetname"): hook class without its own switch
            Patch(typeof(PetAdoption), "BuyHorse", typeof(NpnHook), "BuyHook", "BuyOrig");  // ShortcutOn("newpetname"): hook class without its own switch
            if (EpSwapCount(typeof(SraHook)) == 0) AppliedLog().Add("keeptimers: AlarmManager.OnReset is not hooked (see simresetalarms), no timer is kept");
            if (sBtdNeeds == null) { AppliedLog().Add("botdoctor: not found: ActionDataBase.mActorTraitsRequired"); return; }
            World.OnWorldLoadFinishedEventHandler -= BtdLoaded;
            World.OnWorldLoadFinishedEventHandler += BtdLoaded;
            BtdPass();  // this may be the first world load itself; at app startup the talks may not be there yet
        }

        // ---- keeptimers ------------------------------------------------------------------------------------------------
        // The stadium's seven daily alarms, and those of a running show:
        //   GameScoreUpdate  kept: without it the score stands still for the rest of the game. StopScore and ResetScore take it away by its handle.
        //   StartConcert     kept: the search lights are on already, the concert is still to come.
        //   StopConcert      kept: nothing else ends the music, its effect and the lights of a concert that runs (the reset does not).
        static readonly string[] sKtmStadium = { "RollForConcert", "PrepareForConcert", "UpdateSandwichBoardsForShow", "UpdateSandwichBoardsForGame", "StartSearchLights",
            "ResetScore", "StopScore", "GameScoreUpdate", "StartConcert", "StopConcert" };
        static readonly string[] sKtmSchool = { "PlayStartBell", "PlayEndBell" }, sKtmHall = { "TestForProtest" }, sKtmHideout = { "StopSignFX", "StartSignFX" },
            sKtmArmy = { "PlayRevelry" }, sKtmBowl = { "StartFeedAutonomouslyBroadcaster" }, sKtmTank = { "OnShouldFeedAutonomously" }, sKtmBinDay = { "EmptyBin" },
            sKtmPedestal = { "OnMidnightReset" }, sKtmGnome = { "SpawnGhost" };
        static readonly Type sKtmBin = typeof(GameObject).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.RecycleBinOutdoor");  // internal

        // Callbacks to keep for this object, null for all others. Not on the list: what the object adds again itself after a reset (the look changes of every
        // building, Treehouse, StereoCommunity, Sprinkler, WeatherStone: they would ring twice) and timers of a single use (microwave, contests).
        static string[] KtmNames(GameObject o)
        {
            if (o == null || o is Sim) return null;
            if (o is RabbitHole)
                return o is Stadium ? sKtmStadium : o is SchoolRabbitHole ? sKtmSchool : o is CityHall ? sKtmHall : o is Hideout ? sKtmHideout : o is MilitaryBase ? sKtmArmy : null;
            if (o is FishBowlBase) return sKtmBowl;
            if (o is FishTank) return sKtmTank;
            if (o is HauntedGnome) return sKtmGnome;  // its DoReset takes the old alarm away and adds a new one just before EA deletes them all: one stays
            if (o is ServoBotPedestal) return sKtmPedestal;
            return sKtmBin != null && sKtmBin.IsInstanceOfType(o) ? sKtmBinDay : null;
        }

        // How many timers of this handle a reset would delete, when they are all on the list; else 0.
        static int KtmListed(object timers, string[] names)
        {
            int n = 0;
            foreach (object t in (IEnumerable)timers)
            {
                Delegate cb = (Delegate)sSraCallBack.GetValue(t);
                if (cb == null || (AlarmType)sSraType.GetValue(t, null) == AlarmType.AlwaysPersisted || Array.IndexOf(names, cb.Method.Name) < 0) return 0;
                n++;
            }
            return n;
        }

        // Before EA's OnReset: takes the listed alarms out of the owner index. null = nothing held back.
        // EA's index has one entry per timer, so a handle with five days is in it five times. All of them are held and put back: EA takes away one entry with each
        // timer that ends, and with a single one the timers of the other days would lose their owner.
        static List<AlarmHandle> KtmHold(AlarmManager m, GameObject o)
        {
            string[] names = KtmNames(o);
            if (names == null) return null;
            int[] c = PatchCounters();
            try
            {
                IDictionary idx = (IDictionary)sSraIndex.GetValue(m), tm = (IDictionary)sSraTimers.GetValue(m);
                if (!idx.Contains(o)) return null;
                List<AlarmHandle> keep = new List<AlarmHandle>(), rest = new List<AlarmHandle>();
                int timers = 0;
                foreach (AlarmHandle h in (IEnumerable)idx[o])
                {
                    int n = tm.Contains(h) ? KtmListed(tm[h], names) : 0;
                    if (n == 0) { rest.Add(h); continue; }
                    if (!keep.Contains(h)) timers += n;
                    keep.Add(h);
                }
                if (keep.Count == 0) return null;
                if (!ShortcutOn("keeptimers")) { c[kKtm] += timers; return null; }
                if (rest.Count > 0) idx[o] = rest; else idx.Remove(o);
                c[kKtm + 1] += timers;
                return keep;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKtm + 2]++; return null; }
        }

        // After it: back into the index, or away with the object when the reset has destroyed it.
        static void KtmBack(AlarmManager m, GameObject o, List<AlarmHandle> keep)
        {
            if (keep == null) return;
            try
            {
                if (o.HasBeenDestroyed) { foreach (AlarmHandle h in keep) m.RemoveAlarm(h); return; }
                IDictionary idx = (IDictionary)sSraIndex.GetValue(m), tm = (IDictionary)sSraTimers.GetValue(m);
                List<AlarmHandle> now = idx.Contains(o) ? (List<AlarmHandle>)idx[o] : new List<AlarmHandle>();
                List<AlarmHandle> there = new List<AlarmHandle>(now);
                foreach (AlarmHandle h in keep) if (tm.Contains(h) && !there.Contains(h)) now.Add(h);
                if (now.Count > 0) idx[o] = now;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKtm + 2]++; }
        }

        // ---- newpetname ------------------------------------------------------------------------------------------------
        // Does a human of this family have that surname? Then nothing is wrong (another adult may have made the adoption).
        static bool NpnFamily(Household h, string name)
        {
            foreach (SimDescription d in h.AllSimDescriptions)
                if (d.IsHuman && string.Equals(d.LastName, name, StringComparison.Ordinal)) return true;
            return false;
        }

        static void NpnName(Sim owner, SimDescription pet)
        {
            int[] c = PatchCounters();
            try
            {
                if (owner == null || owner.Household == null || pet == null || !pet.IsPet) return;
                string name = owner.SimDescription.LastName;
                if (string.IsNullOrEmpty(name) || NpnFamily(owner.Household, pet.LastName)) return;  // a Plumbot has no surname to give
                if (!ShortcutOn("newpetname")) { c[kNpn]++; return; }
                pet.LastName = name;
                c[kNpn + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kNpn + 2]++; }
        }

        public class NpnHook
        {
            // The last step of every adoption, with the pet in its new home: unicorn, neighbour's litter (and phone, stray, wild horse, which have the name already).
            public static bool EndHook(Sim pet, Sim adultToGetPet, bool wasStray)
            {
                if (pet != null && adultToGetPet != null && pet.Household != null && object.ReferenceEquals(pet.Household, adultToGetPet.Household)) NpnName(adultToGetPet, pet.SimDescription);
                return EndOrig(pet, adultToGetPet, wasStray);
            }
            public static bool EndOrig(Sim pet, Sim adultToGetPet, bool wasStray) { return false; } // receives PetAdoption.PetAdoptionEnd
            // True only when the player has chosen a horse and its name; the purchase puts it into the household in its next lines, without another condition.
            // (EquestrianCenter.BuyHorse.InRabbitHole itself is hooked by another fix.)
            public static bool BuyHook(Sim owner, GameObject obj, out SimDescription horseToBuy, out int horseCost)
            {
                bool bought = BuyOrig(owner, obj, out horseToBuy, out horseCost);
                if (bought) NpnName(owner, horseToBuy);
                return bought;
            }
            public static bool BuyOrig(Sim owner, GameObject obj, out SimDescription horseToBuy, out int horseCost) { horseToBuy = null; horseCost = 0; return false; } // receives PetAdoption.BuyHorse
        }

        // ---- botdoctor -------------------------------------------------------------------------------------------------
        static readonly FieldInfo sBtdNeeds = typeof(ActionData).BaseType.GetField("mActorTraitsRequired", kInstAll);
        static readonly string[] sBtdTalks = { "Vaccinate", "Diagnose", "Give Medical Attention", "Give Follow Up Exam" };
        static readonly Dictionary<string, List<TraitNames>> sBtdOurs = new Dictionary<string, List<TraitNames>>();  // the lists we have put in

        static void BtdLoaded(object sender, EventArgs e) { BtdPass(); }

        // Takes back what we have added. Lists of others stay.
        static void BtdUndo()
        {
            foreach (KeyValuePair<string, List<TraitNames>> k in sBtdOurs)
            {
                ActionData a = ActionData.Get(k.Key);
                if (a != null && object.ReferenceEquals(sBtdNeeds.GetValue(a), k.Value)) sBtdNeeds.SetValue(a, null);
            }
            sBtdOurs.Clear();
        }

        // Brings the four talks in line with the switch. Safe to repeat: after every load, and for the check.
        static void BtdPass() { BtdPass(ShortcutOn("botdoctor")); }

        static void BtdPass(bool on)
        {
            int[] c = PatchCounters();
            try
            {
                BtdUndo();
                foreach (string key in sBtdTalks)
                {
                    ActionData a = ActionData.Get(key);  // null without Ambitions
                    if (a == null) continue;
                    List<TraitNames> now = a.ActorTraitsRequired;
                    if (now != null && now.Count > 0) continue;  // not as shipped
                    if (!on) { c[kBtd]++; continue; }
                    // ActionData.Test asks a human only for the traits on the list that are not a Plumbot's, so people pass as before
                    List<TraitNames> chip = new List<TraitNames>();
                    chip.Add(TraitNames.ProfessionalChip);
                    sBtdNeeds.SetValue(a, chip);
                    sBtdOurs[key] = chip;
                    c[kBtd + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtd + 2]++; }
        }
    }
}
