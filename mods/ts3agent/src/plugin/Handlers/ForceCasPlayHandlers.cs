using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros casplay-* (docs/12510). casplay_force {op: age | gear}: EA's own step that takes over the changed copy (SimDescription.Set) is called
    // on a Sim or pets made for the call. One command, they are gone again at its end. Create-a-Sim is not opened, no Sim is named.
    public static partial class Handlers
    {
        const BindingFlags kCplAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const float kCplAt = 0.9f;  // our number: how far through the life stage the test Sim is; EA's random value ends at 40 %
        const float kCplPoints = 7f, kCplRecord = 55f;  // our numbers: taming points of the horse, praise record of the dog

        static void RegisterForceCasPlay() { Dispatcher.Register("casplay_force", CplRun); }

        static object CplRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (op != "age" && op != "gear") throw new McpException("setup: op age | gear | undo");
            if (op == "gear" && !GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("setup: Pets is not installed");
            List<SimDescription> made = new List<SimDescription>();
            try
            {
                res["line"] = op == "age" ? CplAge(made) : CplGear(made);
                return res;
            }
            finally { foreach (SimDescription d in made) d.Dispose(false, false, false); }
        }

        static string CplLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static FieldInfo CplField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kCplAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        static SimDescription CplCopy(List<SimDescription> made, SimDescription d)
        {
            SimDescription copy = new SimDescription(d);  // as CASLogic.SetSimDescription does
            made.Add(copy);
            return copy;
        }

        // The accept as in CASLogic.SaveSimToWorld: Create-a-Sim knows the real Sim and the copy while Set runs.
        static void CplAccept(SimDescription d, SimDescription copy)
        {
            CASLogic cas = CASLogic.GetSingleton();
            FieldInfo real = CplField(typeof(CASLogic), "mSimDescEditExisting"), current = CplField(typeof(CASLogic), "mCurrentSimData");
            object wasReal = real.GetValue(cas), wasCurrent = current.GetValue(cas);
            try
            {
                real.SetValue(cas, d);
                current.SetValue(cas, copy);
                d.Set(copy);
            }
            finally
            {
                real.SetValue(cas, wasReal);
                current.SetValue(cas, wasCurrent);
            }
        }

        // ---- age ---------------------------------------------------------------------------------------------------------------------------------------
        static string CplAge(List<SimDescription> made)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: the game made no Sim");
            made.Add(d);
            d.FirstName = "Test";
            d.LastName = "Casplay";
            float stage = AgingManager.GetAgingStageLength(d.Species, d.Age), start = stage * kCplAt;
            if (stage <= 0f) throw new McpException("setup: the life stage has no length");
            d.AgingYearsSinceLastAgeTransition = start;
            SimDescription copy = CplCopy(made, d);
            float random = copy.AgingYearsSinceLastAgeTransition;
            CplAccept(d, copy);
            float after = d.AgingYearsSinceLastAgeTransition;
            // Control 1, the same in both arms: a Sim put into a household (Create-a-Sim's other call of Set) takes the progress it brings.
            d.AgingYearsSinceLastAgeTransition = start;
            copy = CplCopy(made, d);
            d.Set(copy);
            bool placed = d.AgingYearsSinceLastAgeTransition == copy.AgingYearsSinceLastAgeTransition;
            // Control 2, the same in both arms: an age changed on purpose stays changed and brings its own progress.
            d.AgingYearsSinceLastAgeTransition = start;
            copy = CplCopy(made, d);
            copy.Age = CASAgeGenderFlags.Elder;
            CplAccept(d, copy);
            bool aged = d.Age == CASAgeGenderFlags.Elder && d.AgingYearsSinceLastAgeTransition == copy.AgingYearsSinceLastAgeTransition;
            return CplLine("casagekeep", "progress in the life stage before " + CplPart(start, stage) + ", in the copy " + CplPart(random, stage) + ", after the accept " + CplPart(after, stage)
                + "; a Sim put into a household brings its own progress " + placed + "; an age changed on purpose stays with its own progress " + aged,
                placed && aged && random != start, after != start, after == start);
        }

        static string CplPart(float years, float stage) { return (100f * years / stage).ToString("0.0") + " %"; }

        // ---- gear --------------------------------------------------------------------------------------------------------------------------------------
        static SimDescription CplPet(List<SimDescription> made, CASAgeGenderFlags species)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) throw new McpException("setup: the game made no pet");
            made.Add(d);
            if (d.PetManager == null) throw new McpException("setup: the pet has no PetManager");
            foreach (Trait t in new List<Trait>(d.TraitManager.List)) d.RemoveTrait(t);
            return d;
        }

        // Read from the field: EA's getter would make a new one.
        static Dictionary<TraitReinforcementAxis, float> CplRecord(SimDescription d)
        {
            object training = CplField(typeof(PetManager), "mPetReinforcementManager").GetValue(d.PetManager);
            return training == null ? null : (Dictionary<TraitReinforcementAxis, float>)CplField(typeof(PetReinforcementManager), "mReinforcementRecord").GetValue(training);
        }

        static string CplGear(List<SimDescription> made)
        {
            // The dog: breed name, one praise record, two trained traits. One of them is taken away in the copy.
            SimDescription dog = CplPet(made, CASAgeGenderFlags.Dog);
            Trait kept = TraitManager.GetTraitFromDictionary(TraitNames.NonDestructivePet), gone = TraitManager.GetTraitFromDictionary(TraitNames.FriendlyPet);
            if (kept == null || gone == null || !dog.AddTrait(kept, true) || !dog.AddTrait(gone, true)) throw new McpException("setup: the dog does not take the two traits");
            dog.PetManager.BreedName = "Testbreed";
            CplField(typeof(PetManager), "mPetReinforcementManager").SetValue(dog.PetManager, new PetReinforcementManager(dog, dog.PetManager));
            Dictionary<TraitReinforcementAxis, float> record = CplRecord(dog);
            if (record == null) throw new McpException("setup: the dog has no praise record");
            record[kept.ReinforcementAxis] = kCplRecord;
            if (!dog.TraitManager.HasTraitBeenTrained(kept.Guid) || !dog.TraitManager.HasTraitBeenTrained(gone.Guid)) throw new McpException("setup: the traits do not count as trained");
            SimDescription copy = CplCopy(made, dog);
            copy.RemoveTrait(gone);
            CplAccept(dog, copy);
            float praised;
            record = CplRecord(dog);
            bool hasRecord = record != null && record.TryGetValue(kept.ReinforcementAxis, out praised) && praised == kCplRecord;
            bool breed = dog.PetManager.BreedName == "Testbreed", trained = dog.TraitManager.HasTraitBeenTrained(kept.Guid);
            bool away = !dog.HasTrait(gone.Guid) && !dog.TraitManager.HasTraitBeenTrained(gone.Guid), stays = dog.HasTrait(kept.Guid);
            // The horse: taming points stay, a new mane arrives.
            SimDescription horse = CplPet(made, CASAgeGenderFlags.Horse);
            horse.HorseManager.UntrainedHorseTrainingPoints = kCplPoints;
            ResourceKey mane = new ResourceKey(12510uL, 55242443u, 0u);  // a mark, no real part: it is only compared
            copy = CplCopy(made, horse);
            copy.HorseManager.GeneticManeKey = mane;
            CplAccept(horse, copy);
            bool points = horse.HorseManager.UntrainedHorseTrainingPoints == kCplPoints, newMane = horse.HorseManager.GeneticManeKey == mane;
            // Control: the dog turned into a cat starts anew in both arms.
            copy = CplCopy(made, dog);
            copy.Species = CASAgeGenderFlags.Cat;
            CplAccept(dog, copy);
            bool anew = dog.CatManager != null && dog.PetManager.BreedName == "";
            int left = (hasRecord ? 1 : 0) + (breed ? 1 : 0) + (trained ? 1 : 0) + (points ? 1 : 0);
            return CplLine("petgearkeep", "after the accept: dog's praise record " + hasRecord + ", breed name " + breed + ", trained trait " + trained + ", horse's taming points " + points
                + "; the horse's new mane arrives " + newMane + ", the trait stays " + stays + ", a trait taken away stays away " + away + ", another species starts anew " + anew,
                newMane && stays && away && anew, left < 4, left == 4);
        }
    }
}
