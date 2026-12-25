using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros pettrain-* (docs/12490). pettrain_force {op: praise | age | bag | ball}: EA's own method is called on a pet made for the call.
    // One command, the pet is gone again at its end. No walk, no order, no Sim is named.
    public static partial class Handlers
    {
        const BindingFlags kPtnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const float kPtnBase = 200f, kPtnStart = 30f;  // the base value of EA's trainable orders; the number the test starts from, 30 on the trait's side
        const int kPtnMax = 40, kPtnAgeings = 30;  // our numbers: praises or scolds counted, ageings tried until the game picks a trainable trait
        delegate void PtnTrainFn(InteractionInstance hide);
        static string sPtnStep = "";  // where the test stands, named when the game answers with a null

        static void RegisterForcePetTrain() { Dispatcher.Register("pettrain_force", PtnRun); }

        static object PtnRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("setup: Pets is not installed");
            string line;
            sPtnStep = "start";
            try { line = op == "praise" ? PtnPraise() : op == "age" ? PtnAge() : op == "bag" ? PtnBag() : op == "ball" ? PtnBall() : null; }
            catch (NullReferenceException e) { throw new McpException("setup: a null at the step '" + sPtnStep + "': " + e.StackTrace); }
            if (line == null) throw new McpException("setup: op praise | age | bag | ball | undo");
            res["line"] = line;
            return res;
        }

        static string PtnLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static FieldInfo PtnField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kPtnAll);
            if (f == null) throw new McpException("setup: no field " + t.Name + "." + name);
            return f;
        }

        // The pet belongs to the game's household of ownerless animals: without a household its own pet data doesn't find it (PetManager.Owner searches the households)
        // and it can't be put into the world (Instantiate reads its household).
        static SimDescription PtnPet(CASAgeGenderFlags species)
        {
            sPtnStep = "make the pet";
            if (Household.PetHousehold == null) throw new McpException("setup: this town has no household for ownerless animals");
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null || d.PetManager == null) throw new McpException("setup: the game made no pet");
            foreach (Trait t in new List<Trait>(d.TraitManager.List)) d.RemoveTrait(t);
            sPtnStep = "give the pet a household";
            Household.PetHousehold.Add(d);
            sPtnStep = "the pet's training record";
            if (d.PetManager.Owner == null) { PtnDrop(d); throw new McpException("setup: the pet's data doesn't find the pet"); }
            d.PetManager.GetPetReinforcementManager();
            sPtnStep = "the test itself";
            return d;
        }

        static Sim PtnInWorld(SimDescription d)
        {
            sPtnStep = "put the pet into the world";
            Sim s = d.Instantiate(Util.ActiveSim().Position);
            if (s == null) throw new McpException("setup: the pet could not be put into the world");
            if (s.Motives == null || s.BuffManager == null || s.InteractionQueue == null) throw new McpException("setup: the pet in the world has no needs, moodlets or orders");
            sPtnStep = "the test itself";
            return s;
        }

        static void PtnDrop(SimDescription d)
        {
            if (d == null) return;
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            d.Dispose(false, false, false);
        }

        static float PtnNumber(PetReinforcementManager m, Trait t)
        {
            Dictionary<TraitReinforcementAxis, float> rec = (Dictionary<TraitReinforcementAxis, float>)PtnField(typeof(PetReinforcementManager), "mReinforcementRecord").GetValue(m);
            float v;
            return rec != null && rec.TryGetValue(t.ReinforcementAxis, out v) ? v : 0f;
        }

        // The trait is held and the number stands at `side` on the trait's own side (100 = as after a trait choice).
        static void PtnHold(SimDescription d, PetReinforcementManager m, Trait t, float side)
        {
            if (!d.HasTrait(t.Guid) && !d.AddTrait(t, true)) throw new McpException("setup: the pet does not take the trait " + t.Guid);
            m.ResetTrait(t, true);
            ((Dictionary<TraitReinforcementAxis, float>)PtnField(typeof(PetReinforcementManager), "mReinforcementRecord").GetValue(m))[t.ReinforcementAxis] = t.ReinforcementThreshold > 0f ? side : -side;
        }

        // One praise or scold as EA enters it: the behaviour is noted, then judged. The symbol over the pet is held back.
        static void PtnJudge(PetReinforcementManager m, TraitNames t, bool praise)
        {
            PtnField(typeof(PetReinforcementManager), "mLastTimeDisplayedEffect").SetValue(m, SimClock.CurrentTime());
            m.AddEvent(t, "test", kPtnBase, true, true);
            m.ReinforceTrait(null, t, praise, true);
        }

        // How many it takes until the pet has the trait (praise) or has lost it (scold); 0 = never.
        static int PtnCount(SimDescription d, PetReinforcementManager m, TraitNames t, bool praise)
        {
            for (int i = 1; i <= kPtnMax; i++) { PtnJudge(m, t, praise); if (d.HasTrait(t) == praise) return i; }
            return 0;
        }

        // ---- praise ------------------------------------------------------------------------------------------------------------------------------------
        static string PtnPraise()
        {
            SimDescription d = null;
            try
            {
                d = PtnPet(CASAgeGenderFlags.Dog);
                PetReinforcementManager m = d.PetManager.GetPetReinforcementManager();
                Trait good = TraitManager.GetTraitFromDictionary(TraitNames.NonDestructivePet), bad = TraitManager.GetTraitFromDictionary(TraitNames.DestructivePet);
                PtnHold(d, m, good, kPtnStart);
                PtnJudge(m, good.Guid, true);
                bool stays = d.HasTrait(good.Guid);
                float after = Math.Abs(PtnNumber(m, good));
                // Controls, the same in both arms: a scold from the same number ends the trait, a praise that reaches the threshold gives one and ends the opposite.
                PtnHold(d, m, good, kPtnStart);
                PtnJudge(m, good.Guid, false);
                bool scoldEnds = !d.HasTrait(good.Guid);
                PtnHold(d, m, good, 100f);
                int scolds = PtnCount(d, m, good.Guid, false);
                PtnHold(d, m, good, 100f);
                int praises = PtnCount(d, m, bad.Guid, true);
                bool swapped = d.HasTrait(bad.Guid) && !d.HasTrait(good.Guid);
                return PtnLine("praisekeeps", "a trait at " + kPtnStart + " is praised once: still there " + stays + ", number " + after + "; scolded once from " + kPtnStart + ": gone " + scoldEnds
                    + "; from 100, scolds until it is gone " + scolds + ", praises of the opposite until that takes its place " + praises, scoldEnds && scolds > 1 && praises > 1 && swapped,
                    !stays, stays && after > kPtnStart);
            }
            finally { PtnDrop(d); }
        }

        // ---- age: the step of the birthday that gives a neglected pet its bad trait ----------------------------------------------------------------------
        static string PtnAge()
        {
            SimDescription d = null;
            try
            {
                d = PtnPet(CASAgeGenderFlags.Cat);
                Sim s = PtnInWorld(d);
                PetReinforcementManager m = d.PetManager.GetPetReinforcementManager();
                Trait got = null;
                for (int i = 0; i < kPtnAgeings && got == null; i++)
                {
                    foreach (Trait t in new List<Trait>(d.TraitManager.List)) { d.RemoveTrait(t); m.ResetTrait(t, false); }
                    foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Energy, CommodityKind.Hunger, CommodityKind.Social, CommodityKind.Fun, CommodityKind.CatScratch })
                        s.Motives.SetValue(k, -90f);
                    AgingManager.Singleton.AssignNewTraitsAfterAgeUp(d, null);
                    foreach (Trait t in d.TraitManager.List) if (t.ReinforcementAxis != TraitReinforcementAxis.Undefined) got = t;
                }
                if (got == null) throw new McpException("setup: no trainable trait in " + kPtnAgeings + " ageings of a neglected pet, " + d.TraitManager.List.Count + " traits after the last one");
                float number = PtnNumber(m, got);
                int scolds = PtnCount(d, m, got.Guid, false);
                // Control, the same in both arms: the trait entered with the call the trait choice makes.
                if (!d.HasTrait(got.Guid) && !d.AddTrait(got)) throw new McpException("setup: the pet does not take the trait again");
                PetReinforcementManager.AddedOrRemovedTraitWithPicker(d, got, true);
                float chosen = PtnNumber(m, got);
                int chosenScolds = PtnCount(d, m, got.Guid, false);
                return PtnLine("agetraitrecord", "the bad trait of the birthday stands at " + number + ", scolds until it is gone " + scolds + "; the same trait chosen stands at " + chosen + ", scolds " + chosenScolds,
                    chosen != 0f && chosenScolds > 1, number == 0f && scolds == 1, number == chosen && scolds == chosenScolds);
            }
            finally { PtnDrop(d); }
        }

        // ---- bag: our step after EA's order, with the real order, bag and tuning. The cat doesn't walk to the bag. ----------------------------------------
        static KittyBag PtnMakeBag()
        {
            int tried = 0;
            foreach (BuildBuyProduct p in Catalog())
            {
                string name = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                if (name.IndexOf("bag") < 0) continue;
                tried++;
                GameObject g = null;
                try { g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                KittyBag bag = g as KittyBag;
                if (bag != null) return bag;
                if (g != null) g.Destroy();
            }
            throw new McpException("setup: no kitty bag in the catalog, " + tried + " bags tried");
        }

        static string PtnBag()
        {
            Type fixes = Type.GetType("Ts3Fixes.Fixes, ts3fixes", false);
            if (fixes == null) foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) if (fixes == null) fixes = x.GetType("Ts3Fixes.Fixes", false);
            MethodInfo step = fixes == null ? null : fixes.GetMethod("PtnTrained", kPtnAll);
            if (step == null) throw new McpException("setup: no step of ts3fixes to call");
            PtnTrainFn train = (PtnTrainFn)Delegate.CreateDelegate(typeof(PtnTrainFn), step);  // bind-ok: static method of ts3fixes
            SimDescription d = null;
            KittyBag bag = null;
            try
            {
                d = PtnPet(CASAgeGenderFlags.Cat);
                Sim s = PtnInWorld(d);
                sPtnStep = "make the bag";
                bag = PtnMakeBag();
                sPtnStep = "the order to hide in the bag";
                PetReinforcementManager m = d.PetManager.GetPetReinforcementManager();
                InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.Autonomous);
                Type order = typeof(KittyBag).GetNestedType("HideInKittyBag", kPtnAll);
                if (order == null) throw new McpException("setup: no order to hide in the bag");
                InteractionDefinition hide = (InteractionDefinition)PtnField(order, "Singleton").GetValue(null);
                bool before = m.GetEvent(TraitNames.SkittishPet) != null;
                train(hide.CreateInstance(bag, s, pr, true, true));
                Dictionary<TraitNames, ReinforcementEvent> can = m.GetReinforcementEvents();
                bool noted = can != null && can.ContainsKey(TraitNames.SkittishPet);
                // Control, the same in both arms: EA's own begin and end on another copy of the order, as its siblings call them.
                InteractionInstance own = hide.CreateInstance(bag, s, pr, true, true);
                own.BeginCommodityUpdates();
                own.EndCommodityUpdates(true);
                bool sibling = m.GetEvent(TraitNames.SkittishPet) != null;
                return PtnLine("kittybagtrain", "hiding in the bag can be praised or scolded as Skittish: before " + before + ", after the order's end " + noted + "; with the calls of its siblings " + sibling,
                    !before && sibling, !noted, noted);
            }
            finally { if (bag != null) bag.Destroy(); PtnDrop(d); }
        }

        // ---- ball: the two calls EA's moodlet clock makes when a moodlet has run out ----------------------------------------------------------------------
        static BuffInstance PtnHairball(Sim s, CatManager cat)
        {
            cat.SetHairballCount(BuffHairball.kCountToAddBuff);
            BuffInstance bi = s.BuffManager.GetElement(BuffNames.Hairball);
            if (bi == null) throw new McpException("setup: the cat got no hairball");
            return bi;
        }

        static string PtnBall()
        {
            SimDescription d = null;
            try
            {
                d = PtnPet(CASAgeGenderFlags.Cat);
                Sim s = PtnInWorld(d);
                CatManager cat = d.PetManager as CatManager;
                if (cat == null) throw new McpException("setup: the cat has no cat data");
                sPtnStep = "give the cat its hairball";
                BuffInstance bi = PtnHairball(s, cat);
                sPtnStep = "the hairball times out";
                int full = cat.HairballCount;
                bi.mBuff.OnTimeout(s.BuffManager, bi, Buff.OnTimeoutReasons.kBuffTimedOut);
                s.BuffManager.RemoveElement((ulong)bi.Guid, false);
                int left = cat.HairballCount;
                bool gone = !s.BuffManager.HasElement(BuffNames.Hairball);
                PtnHairball(s, cat);
                s.BuffManager.RemoveElement(BuffNames.Hairball);  // as after coughing it up
                int coughed = cat.HairballCount;
                int want = BuffHairball.kCountIfTimeout;
                return PtnLine("hairballtimeout", "count with a hairball " + full + ", after it timed out " + left + " (the game's own value " + want + "), after it was coughed up " + coughed,
                    gone && coughed == 0 && want > 0, left == 0, left == want);
            }
            finally { PtnDrop(d); }
        }
    }
}
