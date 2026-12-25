using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Two losses when a Sim or a pet is changed from play (docs/12510). Each has its own switch, both ON. No tuning changed.
    //
    //   casagekeep    [120391-120393] A stylist, a tattoo or plastic surgery leaves the birthday where it was.
    //   petgearkeep   [120394-120396] A new collar or tack leaves a pet its training, trained traits and breed name.
    // Counters each: found while off / done / errors.
    public static partial class Fixes
    {
        const int kCplAge = 120391, kCplGear = 120394;
        const BindingFlags kCplAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sCplReal = typeof(CASLogic).GetField("mSimDescEditExisting", kCplAll);
        static readonly FieldInfo sCplCopy = typeof(CASLogic).GetField("mCurrentSimData", kCplAll);
        static readonly FieldInfo sCplTrained = typeof(TraitManager).GetField("mTrainedTraits", kCplAll);

        static void ApplyCasPlay()
        {
            if (sCplReal == null || sCplCopy == null || sCplTrained == null) { DiagLine("casagekeep, petgearkeep: a field of the game is missing, not installed"); return; }
            Patch(typeof(SimDescription), "Set", new Type[] { typeof(SimDescriptionCore) }, typeof(CplSetHook), "SetHook", "SetOrig");
        }

        static void CplError(int slot, string name, Exception e) { if (PatchCounters()[slot + 2]++ < 3) DiagLine(name + ": error " + e.GetType().Name + ": " + e.Message); }

        // Counts the case; true when the switch is on.
        static bool CplCase(string name, int slot)
        {
            bool on = ShortcutOn(name);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // What the Sim had before Create-a-Sim's copy is taken over.
        class CplNote
        {
            public CASAgeGenderFlags Age, Species;
            public float Years;
            public string Name;
            public PetManager Pet;
            public List<TraitNames> Trained;
        }

        public class CplSetHook
        {
            public void SetHook(SimDescriptionCore sdCore)
            {
                SimDescription me = (SimDescription)(object)this;
                CplNote had = null;
                try { if (CplFromPlay(me, sdCore)) had = CplBefore(me); }
                catch (Exception e) { CplError(kCplAge, "casagekeep", e); }
                SetOrig(sdCore);
                if (had == null || me.Species != had.Species) return;
                try { CplKeepAge(me, sdCore, had); }
                catch (Exception e) { CplError(kCplAge, "casagekeep", e); }
                try { CplKeepGear(me, had); }
                catch (Exception e) { CplError(kCplGear, "petgearkeep", e); }
            }
            public void SetOrig(SimDescriptionCore sdCore) { }
        }

        // True for a Sim of the town whose changed copy is accepted. The other caller puts a Sim into a household in Create-a-Sim: not ours.
        static bool CplFromPlay(SimDescription me, SimDescriptionCore copy)
        {
            CASLogic cas = CASLogic.Instance;
            return cas != null && ReferenceEquals(sCplReal.GetValue(cas), me) && ReferenceEquals(sCplCopy.GetValue(cas), copy);
        }

        static CplNote CplBefore(SimDescription me)
        {
            CplNote had = new CplNote();
            had.Age = me.Age;
            had.Species = me.Species;
            had.Years = me.AgingYearsSinceLastAgeTransition;
            had.Name = me.FirstNameUnlocalized;
            had.Pet = me.PetManager;
            if (me.TraitManager != null) had.Trained = (List<TraitNames>)sCplTrained.GetValue(me.TraitManager);
            return had;
        }

        // ---- casagekeep: a new SimDescription has no age yet, so the copy counts as "age changed" and gets a random progress ---------------------------
        static void CplKeepAge(SimDescription me, SimDescriptionCore copy, CplNote had)
        {
            // -1 = not set. In the copy: "clear identity" in Create-a-Sim, which stands for a new Sim.
            if (me.Age != had.Age || had.Years < 0f || copy.AgingYearsSinceLastAgeTransition < 0f || me.AgingYearsSinceLastAgeTransition == had.Years) return;
            if (CplCase("casagekeep", kCplAge)) me.AgingYearsSinceLastAgeTransition = had.Years;
        }

        // ---- petgearkeep: EA makes a new PetManager and copies only a horse's hair into it; the copied TraitManager leaves the trained traits out ------
        static void CplKeepGear(SimDescription me, CplNote had)
        {
            PetManager made = me.PetManager;
            if (had.Pet == null || made == null || made.GetType() != had.Pet.GetType() || !CplCase("petgearkeep", kCplGear)) return;
            HorseManager horse = had.Pet as HorseManager, look = made as HorseManager;
            if (horse != null)  // the same seven as in EA's CopyPetFields
            {
                horse.ManeHairColors = look.ManeHairColors;
                horse.TailHairColors = look.TailHairColors;
                horse.HoofHairColors = look.HoofHairColors;
                horse.UnicornBeardHairColors = look.UnicornBeardHairColors;
                horse.GeneticManeKey = look.GeneticManeKey;
                horse.GeneticTailKey = look.GeneticTailKey;
                horse.GeneticHoofKey = look.GeneticHoofKey;
            }
            if (me.FirstNameUnlocalized != had.Name) had.Pet.HasBeenNamed = true;  // named in Create-a-Sim just now
            me.PetManager = had.Pet;  // EA's Dispose only ends a cat's placing jig, which is made again when needed
            if (had.Trained == null) return;
            List<TraitNames> still = new List<TraitNames>();
            foreach (TraitNames t in had.Trained) if (me.TraitManager.HasElement(t)) still.Add(t);
            if (still.Count > 0) sCplTrained.SetValue(me.TraitManager, still);
        }
    }
}
