using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of PlumbotTrip.cs (docs/12660). Real: EA's own Plumbots, EA's whole merge of the travel data, and EA's restore of the occult on arrival.
    // Forced: the trip itself. Two Plumbots stand for the one at home and its travel copy, and the list of occult objects is emptied as reading in a travel copy
    // leaves it. Test game only, never saved.
    public static partial class Fixes
    {
        delegate void BtrRestore(bool yield);
        static Sim sBtrSim;  // made by botwishtrip prepare, one step before force
        static readonly FieldInfo sBtrOccults = typeof(OccultManager).GetField("mOccultList", kInstAll);

        static SimDescription BtrBot(string name)
        {
            SimDescription d = OccultRobot.MakeRobot(OccultRobot.GetRobotRandomOutfitName(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid));
            d.FirstName = name;
            Household.NpcHousehold.Add(d);
            return d;
        }

        static bool BtrChip(SimDescription d, TraitChipName chip, int slot)
        {
            TraitChip t = TraitChipManager.CreateTraitChip(chip);
            return t != null && d.TraitChipManager.AddTraitChip(t, slot);
        }

        static string BtrWhere(SimDescription d, TraitChipName chip)
        {
            TraitChip t = d.TraitChipManager.GetElement(chip);
            return t == null ? "gone" : "in place " + (t.TraitChipSlot + 1);
        }

        // One Plumbot at home and its copy from the trip, merged and thrown away as GameStates.ImportTravellingHousehold does. step: first sets up what happened before and on the trip (null: fine), then reads the outcome.
        delegate string BtrRead(SimDescription home, SimDescription trip, bool merged);
        static string BtrMerge(BtrRead step)
        {
            SimDescription home = null, trip = null;
            try
            {
                home = BtrBot("Home");
                trip = BtrBot("Trip");
                string wrong = step(home, trip, false);
                if (wrong != null) return wrong + "; verdict: SETUP";
                home.Fixup();
                home.MergeTravelInformation(trip);
                return step(home, trip, true);
            }
            finally
            {
                try
                {
                    if (trip != null) { Household.NpcHousehold.RemoveSimKeepHousehold(trip); trip.DisposeTravelImportedSimDesc(); }
                    if (home != null) { Household.NpcHousehold.RemoveSimKeepHousehold(home); home.Dispose(); }
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { DiagLine("plumbottrip clean: " + ex.GetType().Name + " " + ex.Message); }
            }
        }

        static string BtrSlots(SimDescription home, SimDescription trip, bool merged)
        {
            if (!merged)
            {
                home.TraitChipManager.UpgradeNumTraitChips(3);
                trip.TraitChipManager.UpgradeNumTraitChips(5);
                int a = home.TraitChipManager.NumTraitSlots, b = trip.TraitChipManager.NumTraitSlots;
                bool chips = BtrChip(home, TraitChipName.Friendly, 0) && BtrChip(trip, TraitChipName.Friendly, 0) && BtrChip(trip, TraitChipName.Humor, 4);
                return a == 3 && b == 5 && chips ? null : "slots at home " + a + ", on the trip " + b + ", chips in " + chips;
            }
            int n = home.TraitChipManager.NumTraitSlots;
            string old = BtrWhere(home, TraitChipName.Friendly), high = BtrWhere(home, TraitChipName.Humor);
            return "3 slots at home, 5 on the trip with a chip in place 5; after the merge " + n + " slots, that chip " + high + ", the old chip " + old + "; verdict: "
                + (old != "in place 1" ? "WRONG" : n == 3 && high == "gone" ? "BROKEN" : n == 5 && high == "in place 5" ? "FIXED" : "WRONG");
        }

        static string BtrMade(SimDescription home, SimDescription trip, bool merged)
        {
            ulong me = Sim.ActiveActor.SimDescription.SimDescriptionId;
            CASRobotData h = home.SupernaturalData as CASRobotData, t = trip.SupernaturalData as CASRobotData;
            if (!merged)
            {
                if (h == null || t == null) return "no robot data";
                h.CreatorSim = t.CreatorSim = me;
                t.BotQualityLevel = 7;
                return null;
            }
            SimDescription twin = new SimDescription(home);  // as the clone potion does; nobody built it
            CASRobotData w = twin.SupernaturalData as CASRobotData;
            bool twinFree = w != null && w.CreatorSim == 0;
            twin.Dispose();
            bool made = h != null && h.CreatorSim == me, quality = h != null && h.BotQualityLevel == 7;
            return "built by the selected Sim before the trip; after the merge " + (made ? "still so" : h != null && h.CreatorSim == 0 ? "no maker" : "other maker") + ", quality came along " + quality
                + ", a clone has no maker " + twinFree + "; verdict: " + (!quality || !twinFree ? "WRONG" : made ? "FIXED" : h.CreatorSim == 0 ? "BROKEN" : "WRONG");
        }

        static ActiveDreamNode BtrNode(Sim s) { return ((ActiveDreamNode[])sBtrPromises.GetValue(s.DreamsAndPromisesManager))[0]; }

        // A lifetime wish that the Plumbot has not reached yet, in its place as EA puts it there.
        static ActiveDreamNode BtrGive(Sim s)
        {
            foreach (KeyValuePair<uint, DreamNodeInstance> w in DreamsAndPromisesManager.sMajorWishes)
            {
                s.SimDescription.LifetimeWish = w.Key;
                s.DreamsAndPromisesManager.TryAddLifetimeWish();
                if (BtrNode(s) != null) return BtrNode(s);
            }
            return null;
        }

        // EA's restore on arrival, for a Sim whose occult objects did not come along.
        static bool BtrArrive(Sim s)
        {
            List<OccultBaseClass> list = (List<OccultBaseClass>)sBtrOccults.GetValue(s.OccultManager);
            if (list == null || list.Count == 0) return false;
            list.Clear();
            ((BtrRestore)Bind(typeof(BtrRestore), s.OccultManager, typeof(OccultManager).GetMethod("RestoreOccultsOneShot", kInstAll, null, new Type[] { typeof(bool) }, null)))(false);
            return s.OccultManager.HasOccultInList(OccultTypes.Robot);
        }

        static string BtrPrepare(Sim me)
        {
            SimDescription d = BtrBot("Wish");
            sBtrSim = d.Instantiate(me.Position);
            if (sBtrSim != null) sBtrSim.Autonomy.IncrementAutonomyDisabled();
            return "Plumbot made: " + (sBtrSim != null);
        }

        static string BtrWishForce(Sim me)
        {
            Sim s = sBtrSim;
            if (s == null || s.HasBeenDestroyed || s.OccultManager == null || sBtrPromises == null || sBtrOccults == null) return "no Plumbot from the step before; verdict: SETUP";
            DreamsAndPromisesManager.CreateAndIntitForSim(s);
            ActiveDreamNode wish = BtrGive(s);
            if (wish == null) return "no lifetime wish could be given; verdict: SETUP";
            bool plain = BtrArrive(s);  // without the Sentience chip: EA ends the wish, on and off
            bool ended = BtrNode(s) == null;
            bool chip = BtrChip(s.SimDescription, TraitChipName.Sentience, 0);
            wish = BtrGive(s);
            if (!plain || !chip || wish == null) return "restored " + plain + ", chip " + chip + ", second wish " + (wish != null) + "; verdict: SETUP";
            uint number = s.SimDescription.LifetimeWish;
            bool again = BtrArrive(s), same = object.ReferenceEquals(BtrNode(s), wish), gone = BtrNode(s) == null, chosen = s.SimDescription.LifetimeWish == number;
            return "restored " + again + "; not sentient: wish ended " + ended + "; sentient: wish " + (same ? "still there" : gone ? "gone" : "another") + ", still chosen in the description " + chosen
                + "; verdict: " + (!again || !ended || !chosen ? "WRONG" : same ? "FIXED" : gone ? "BROKEN" : "WRONG");
        }

        static string BtrClean()
        {
            Sim s = sBtrSim;
            sBtrSim = null;
            if (s == null || s.HasBeenDestroyed) return "Plumbot taken away False";
            BtrQuiet(s);
            SimDescription d = s.SimDescription;
            s.Destroy();
            d.Dispose();
            return "Plumbot taken away True";
        }

        // EA never takes back the listeners of an occult object that was dropped; the ones of this test would run on after its Sim is gone.
        static void BtrQuiet(Sim s)
        {
            FieldInfo owner = typeof(OccultRobot).GetField("mOwningSim", kInstAll);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all =
                (Dictionary<ulong, Dictionary<ulong, List<EventListener>>>)typeof(EventTracker).GetField("mListeners", kInstAll).GetValue(EventTracker.Instance);
            Dictionary<ulong, List<EventListener>> byKey;
            if (!all.TryGetValue((ulong)EventTypeId.kLeftConversation, out byKey)) return;
            List<EventListener> old = new List<EventListener>();
            foreach (List<EventListener> l in byKey.Values)
                foreach (EventListener e in l)
                {
                    DelegateListener d = e as DelegateListener;
                    OccultRobot r = d == null || d.Delegate == null ? null : d.Delegate.Target as OccultRobot;
                    if (r != null && object.ReferenceEquals(owner.GetValue(r), s)) old.Add(e);
                }
            foreach (EventListener e in old) EventTracker.RemoveListener(e);
        }

        static object BtrCheck(string sw, string what, int slot, BtrForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (!GameUtils.IsInstalled(ProductVersion.EP11)) line += "Into the Future is not installed; verdict: SETUP";
                else if (what == "prepare") line += BtrPrepare(me);
                else if (what == "clean") line += BtrClean();
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        delegate string BtrForce(Sim me);

        public static object BotChipSlotsCheck(string what) { return BtrCheck("botchipslots", what, kBtrSlots, delegate(Sim me) { return BtrMerge(BtrSlots); }); }
        public static object BotMakerCheck(string what) { return BtrCheck("botmaker", what, kBtrMaker, delegate(Sim me) { return BtrMerge(BtrMade); }); }
        public static object BotWishTripCheck(string what) { return BtrCheck("botwishtrip", what, kBtrWish, BtrWishForce); }
    }
}
