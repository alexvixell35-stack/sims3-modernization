using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12360. Read per call; the hooks always go in. [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   catfishpresent [118301-118303] ON: a cat sent to fish by a Sim brings the fish by EA's own PresentTo, and learns with EA's Cat Person factor
    //   alphafish      [118304-118306] ON: EA's Alpha Pet hunting factor counts in the fishing roll too
    //   loyaldog       [118307-118309] ON: EA's "friendly or loyal" step of the best-friend limit counts for Loyal pets
    //   catfishmeal    [118310-118312] ON: a hungry cat that eats its catch at the water gets EA's moodlet for an eaten fish
    //   petsingmore    [118313-118315] ON: a fairy house offers EA's sing-along to pets; it only shows while a party runs
    //
    // Terrain.CatFishHere.GetCaughtFishType is left alone: felinefisher (docs/12226) hooks it.
    public static partial class Fixes
    {
        const int kPtlPresent = 118301, kPtlAlpha = 118304, kPtlLoyal = 118307, kPtlMeal = 118310, kPtlSing = 118313;
        const BindingFlags kPtlStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        sealed class PtlTrip  // one running CatFishHere
        {
            public InteractionInstance Order;
            public Sim Cat;
            public ulong For;  // who asked for the fish, 0: nobody
            public bool Caught, Ate;
        }
        struct PtlNote { public InteractionInstance Order; public ulong For; }
        delegate List<Sim> PtlNear(Sim cat, Lot lot);

        // Both are emptied when a world ends: an order loaded from a save has no note and ends the way EA wrote it.
        static readonly List<PtlNote> sPtlNotes = new List<PtlNote>();                       // orders not started yet
        static readonly Dictionary<ulong, PtlTrip> sPtlTrips = new Dictionary<ulong, PtlTrip>();  // by the task that runs the order
        static readonly FieldInfo sPtlChance = typeof(Terrain.CatFishHere).GetField("kMinMaxSuccesChance", kPtlStatic);
        static readonly FieldInfo sPtlHungry = typeof(Terrain.CatFishHere).GetField("kEatFishHungerThreshold", kPtlStatic);
        static readonly FieldInfo sPtlBase = typeof(LongTermRelationship).GetField("kPetBaseBFFLtrValueThreshold", kPtlStatic);
        static readonly FieldInfo sPtlDelta = typeof(LongTermRelationship).GetField("kPetFriendlyLoyalDeltaLtr", kPtlStatic);
        static readonly FieldInfo sPtlAlone = typeof(LongTermRelationship).GetField("kPetRequireHigherLtrThreshold", kPtlStatic);
        static InteractionDefinition sPtlPresentDef;
        static FieldInfo sPtlPresentSim;
        static PtlNear sPtlNear;

        // The case is there: count it. True: the switch is on, do it.
        static bool PtlCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void PtlError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyPetLife()
        {
            try
            {
                Type present = typeof(CatHuntingComponent).GetNestedType("PresentTo", BindingFlags.NonPublic | BindingFlags.Public);
                sPtlPresentSim = present.GetField("mSimToPresent", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                sPtlPresentDef = present.GetField("Singleton", kPtlStatic).GetValue(null) as InteractionDefinition;
                sPtlNear = (PtlNear)Delegate.CreateDelegate(typeof(PtlNear), present.GetMethod("GetValidSims", kPtlStatic));
            }
            catch (Exception e) { sPtlNear = null; AppliedLog().Add("catfishpresent: PresentTo not found, not patched: " + e.Message); }
            if (sPtlChance == null || sPtlHungry == null) AppliedLog().Add("alphafish, catfishmeal, catfishpresent: CatFishHere tunables not found, not patched");
            else if (Patch(typeof(RandomUtil), "InterpolatedChance", new Type[] { typeof(float), typeof(float), typeof(float), typeof(float), typeof(float) }, typeof(PtlRollHook), "Hook", "Orig"))
            {
                Patch(typeof(Terrain.CatFishHere), "Run", Type.EmptyTypes, typeof(PtlFishHook), "Hook", "Orig");
                if (sPtlNear != null && sPtlPresentDef != null && sPtlPresentSim != null)
                    Patch(typeof(CatHuntingComponent.GoCatchPrey), "PushStalkForPrey", new Type[] { typeof(CatHuntingSkill.PreyType), typeof(bool) }, typeof(PtlAskHook), "Hook", "Orig");
            }
            if (sSreLtrParent == null || sPtlBase == null || sPtlDelta == null || sPtlAlone == null) AppliedLog().Add("loyaldog: LongTermRelationship fields not found, not patched");
            else Patch(typeof(LongTermRelationship), "ShouldChangeStateToBFF", Type.EmptyTypes, typeof(PtlLoyalHook), "Hook", "Orig");
            Patch(typeof(FairyHouse), "OnStartup", Type.EmptyTypes, typeof(PtlHouseHook), "Hook", "Orig");
            World.OnWorldQuitEventHandler += delegate { sPtlNotes.Clear(); sPtlTrips.Clear(); };
        }

        // ---- the order: who asked

        static List<InteractionInstance> PtlQueue(Sim cat)
        {
            return cat == null || cat.InteractionQueue == null ? new List<InteractionInstance>() : new List<InteractionInstance>(cat.InteractionQueue.InteractionList);
        }

        static void PtlAsked(Sim human, Sim cat, List<InteractionInstance> before)
        {
            if (human == null || cat == null) return;
            for (int i = sPtlNotes.Count - 1; i >= 0; i--)  // orders that were dropped before they began
            {
                Sim of = sPtlNotes[i].Order.InstanceActor;
                if (of == null || of.HasBeenDestroyed || of.InteractionQueue == null || !of.InteractionQueue.HasInteraction(sPtlNotes[i].Order)) sPtlNotes.RemoveAt(i);
            }
            foreach (InteractionInstance i in PtlQueue(cat))
            {
                if (!(i is Terrain.CatFishHere) || before.Contains(i)) continue;
                PtlNote n = new PtlNote();
                n.Order = i;
                n.For = human.SimDescription.SimDescriptionId;
                sPtlNotes.Add(n);
            }
        }

        public class PtlAskHook  // `this` is the GoCatchPrey
        {
            protected void Hook(CatHuntingSkill.PreyType preyType, bool forceFailureObj)
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim cat = me.Target as Sim;
                List<InteractionInstance> before = preyType == CatHuntingSkill.PreyType.Fish && !forceFailureObj ? PtlQueue(cat) : null;
                Orig(preyType, forceFailureObj);
                if (before == null) return;
                try { PtlAsked(me.InstanceActor, cat, before); }
                catch (ResetException) { throw; }
                catch (Exception e) { PtlError("catfishpresent", kPtlPresent, e); }
            }
            protected void Orig(CatHuntingSkill.PreyType preyType, bool forceFailureObj) { }  // receives GoCatchPrey.PushStalkForPrey's original body
        }

        // ---- the trip

        // The hook around CatFishHere.Run holds nothing of ours while the cat fishes: a save could not write it. The trip is found again
        // by its task; after a load there is none, and the order ends the way EA wrote it. Returns the fish the cat had, if somebody asked.
        static List<Fish> PtlBegin(InteractionInstance order)
        {
            PtlTrip t = PtlStart(order);
            return t.For != 0 ? PtlFish(t.Cat) : null;
        }

        // The trip is over: did the cat catch a fish, ate it, and who asked for it?
        static bool PtlEnded(out bool ate, out ulong who)
        {
            PtlTrip t;
            if (!sPtlTrips.TryGetValue(Simulator.CurrentTask.Value, out t)) { ate = false; who = 0; return false; }
            ate = t.Ate; who = t.For;
            return t.Caught;
        }

        static PtlTrip PtlStart(InteractionInstance order)
        {
            PtlTrip t = new PtlTrip();
            t.Order = order;
            t.Cat = order.InstanceActor;
            for (int i = sPtlNotes.Count - 1; i >= 0; i--)
                if (sPtlNotes[i].Order == order) { t.For = sPtlNotes[i].For; sPtlNotes.RemoveAt(i); }
            sPtlTrips[Simulator.CurrentTask.Value] = t;
            return t;
        }

        // Called at the end of every BeginCommodityUpdates (FacilityPlan.cs has the hook). As StalkForPrey and CatchPrey do it.
        static void PtlLearn(InteractionInstance order)
        {
            if (sPtlTrips.Count == 0 || !(order is Terrain.CatFishHere)) return;
            try
            {
                PtlTrip t;
                if (!sPtlTrips.TryGetValue(Simulator.CurrentTask.Value, out t) || t.Order != order || t.For == 0) return;
                SimDescription human = SimDescription.Find(t.For);
                if (human == null || !human.TraitManager.HasElement(TraitNames.CatPerson) || !ShortcutOn("catfishpresent")) return;
                order.ModifyCommodityUpdate(CommodityKind.SkillCatHunting, TraitTuning.kPreferredPetSkillGainBoost);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PtlError("catfishpresent", kPtlPresent, e); }
        }

        // The roll of a running CatFishHere: null for every other roll.
        static PtlTrip PtlRoll(float a, float b)
        {
            PtlTrip t;
            if (!sPtlTrips.TryGetValue(Simulator.CurrentTask.Value, out t)) return null;
            float[] ea = (float[])sPtlChance.GetValue(null);
            return ea != null && ea.Length > 1 && ea[0] == a && ea[1] == b ? t : null;
        }

        // True: the roll of a running CatFishHere, with the chances of an Alpha pet if the cat is one.
        static bool PtlAlpha(ref float chanceAtMin, ref float chanceAtMax)
        {
            PtlTrip t = null;
            try
            {
                t = PtlRoll(chanceAtMin, chanceAtMax);
                if (t != null && t.Cat.TraitManager.HasElement(TraitNames.AlphaPet) && PtlCase("alphafish", kPtlAlpha))
                {
                    chanceAtMin *= TraitTuning.AlphaPetTraitHuntingSkillMultiplier;
                    chanceAtMax *= TraitTuning.AlphaPetTraitHuntingSkillMultiplier;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PtlError("alphafish", kPtlAlpha, e); }
            return t != null;
        }

        static void PtlCaught()
        {
            PtlTrip t;
            if (!sPtlTrips.TryGetValue(Simulator.CurrentTask.Value, out t)) return;
            // EA asks for the hunger right after this roll, without a pause in between.
            t.Caught = true;
            t.Ate = t.Cat.Motives.GetValue(CommodityKind.Hunger) <= (float)sPtlHungry.GetValue(null);
        }

        public class PtlRollHook
        {
            public static bool Hook(float min, float max, float chanceAtMin, float chanceAtMax, float value)
            {
                bool mine = sPtlTrips.Count > 0 && PtlAlpha(ref chanceAtMin, ref chanceAtMax);
                bool caught = Orig(min, max, chanceAtMin, chanceAtMax, value);
                if (mine && caught) PtlCaught();
                return caught;
            }
            public static bool Orig(float min, float max, float chanceAtMin, float chanceAtMax, float value) { return false; }  // receives RandomUtil.InterpolatedChance's original body
        }

        static List<Fish> PtlFish(Sim cat)
        {
            return cat == null || cat.Inventory == null ? new List<Fish>() : cat.Inventory.FindAll<Fish>(false);
        }

        // CatchPrey.TryPushPresentTo for a fish. EA's own list for "Present to..." says who is near enough: a pond can be on another lot.
        static void PtlBring(InteractionInstance order, Sim cat, ulong who, List<Fish> before)
        {
            SimDescription human = SimDescription.Find(who);
            Sim to = human == null ? null : human.CreatedSim;
            if (to == null || to.HasBeenDestroyed || cat.LotCurrent == null) return;
            Fish fish = null;
            foreach (Fish f in PtlFish(cat))
                if (!before.Contains(f) && f.CatHuntingComponent != null) fish = f;
            if (fish == null) return;
            List<Sim> near = sPtlNear(cat, cat.LotCurrent);
            if (near == null || !near.Contains(to) || !PtlCase("catfishpresent", kPtlPresent)) return;
            InteractionInstance bring = sPtlPresentDef.CreateInstance(fish, cat, cat.InheritedPriority(), order.Autonomous, true);
            if (bring == null) return;
            sPtlPresentSim.SetValue(bring, to);
            cat.InteractionQueue.TryPushAsContinuation(order, bring);
        }

        public class PtlFishHook  // `this` is the CatFishHere
        {
            protected bool Hook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim cat = me.InstanceActor;
                List<Fish> before = null;
                try { before = PtlBegin(me); }
                catch (ResetException) { throw; }
                catch (Exception e) { PtlError("catfishpresent", kPtlPresent, e); }
                bool done, caught, ate;
                ulong who;
                try
                {
                    done = Orig();
                    caught = PtlEnded(out ate, out who);
                }
                finally { sPtlTrips.Remove(Simulator.CurrentTask.Value); }
                if (!caught) return done;
                if (ate)
                {
                    try { if (PtlCase("catfishmeal", kPtlMeal)) cat.BuffManager.AddElement(BuffNames.Tasty, Origin.FromEatingFish); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { PtlError("catfishmeal", kPtlMeal, e); }
                }
                else if (before != null)
                {
                    try { PtlBring(me, cat, who, before); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { PtlError("catfishpresent", kPtlPresent, e); }
                }
                return done;
            }
            protected bool Orig() { return false; }  // receives CatFishHere.Run's original body
        }

        // ---- loyaldog

        // How much lower the limit has to be for this pair, 0: nothing to do. EA's bonus is one step for "friendly or loyal", so a Friendly pet has it.
        static float PtlLoyalStep(LongTermRelationship ltr)
        {
            Relationship r = (Relationship)sSreLtrParent.GetValue(ltr);
            if (r == null || !r.IsPetRelationship || r.IsPetToPetRelationship || ltr.HasInteractionBit(LongTermRelationship.InteractionBits.BFF)) return 0f;
            SimDescription pet = r.SimDescriptionA.IsPet ? r.SimDescriptionA : r.SimDescriptionB;
            TraitManager traits = pet.TraitManager;
            if (traits == null || !traits.HasElement(TraitNames.LoyalPet) || traits.HasElement(TraitNames.FriendlyPet)) return 0f;
            if (pet.PetManager != null && pet.PetManager.HasABFFThroughInteraction) return 0f;
            float step = (float)sPtlDelta.GetValue(null), limit = (float)sPtlBase.GetValue(null);
            if (traits.HasElement(TraitNames.IndependentPet)) limit += (float)sPtlAlone.GetValue(null);
            return ltr.Liking > limit + step && ltr.Liking <= limit ? step : 0f;  // only where the step decides
        }

        public class PtlLoyalHook  // `this` is the LongTermRelationship
        {
            protected void Hook()
            {
                float step = 0f;
                try
                {
                    step = PtlLoyalStep((LongTermRelationship)(object)this);
                    if (step != 0f && !PtlCase("loyaldog", kPtlLoyal)) step = 0f;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { step = 0f; PtlError("loyaldog", kPtlLoyal, e); }
                if (step == 0f) { Orig(); return; }
                object ea = sPtlBase.GetValue(null);
                sPtlBase.SetValue(null, (float)ea + step);
                try { Orig(); }
                finally { sPtlBase.SetValue(null, ea); }
            }
            protected void Orig() { }  // receives LongTermRelationship.ShouldChangeStateToBFF's original body
        }

        // ---- petsingmore

        public class PtlHouseHook  // `this` is the FairyHouse
        {
            public void Hook()
            {
                Orig();
                try
                {
                    FairyHouse h = (FairyHouse)(object)this;
                    List<InteractionObjectPair> all = h.Interactions;
                    for (int i = 0; i < all.Count; i++)
                        if (all[i].InteractionDefinition == PetSingAlong.Singleton) return;
                    if (PtlCase("petsingmore", kPtlSing)) h.AddInteraction(PetSingAlong.Singleton);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { PtlError("petsingmore", kPtlSing, e); }
            }
            public void Orig() { }  // receives FairyHouse.OnStartup's original body
        }

        // ---- harness check

        // PetLifeCheck run: every hook is in. result: one counter line per switch (also to ts3native.log).
        public static object PetLifeCheck(string what)
        {
            string r = "";
            if (what == "result")
            {
                string[] names = { "catfishpresent", "alphafish", "loyaldog", "catfishmeal", "petsingmore" };
                int[] c = PatchCounters();
                for (int i = 0; i < names.Length; i++)
                {
                    int s = kPtlPresent + 3 * i;
                    string line = names[i] + " result (switch " + (ShortcutOn(names[i]) ? "on" : "off") + "): would " + s + "=" + c[s] + ", fixed " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 2) + "=" + c[s + 2];
                    DiagLine(line);
                    r += (i == 0 ? "" : "\n") + line;
                }
                return r;
            }
            if (what != "run") return "petlife <run|result>";
            foreach (Type t in new Type[] { typeof(PtlAskHook), typeof(PtlFishHook), typeof(PtlRollHook), typeof(PtlLoyalHook), typeof(PtlHouseHook), typeof(FpUseHook) })
                if (EpSwapCount(t) == 0) r += " " + t.Name;
            return "petlife check: hooks missing:" + (r.Length == 0 ? " none" : r) + "; verdict: " + (r.Length == 0 ? "OK" : "UNEXPECTED");
        }
    }
}
