using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of TailAndDew.cs (docs/12716). Real: EA's own outfit, tail and thunder code. Forced: the pregnant shape, the disorder of an old save, the time of
    // the thunder and the chance of its startle check. The Sims are made for the test and taken away by "clean". Test game only, never saved.
    public static partial class Fixes
    {
        delegate string TadWord(Sim me, string what);
        delegate void ThoUpdateFn(RfUpdateData ud);
        static readonly List<Sim> sTadSims = new List<Sim>();
        static readonly FieldInfo sThoList = sLwRain == null ? null : sLwRain.GetField("mThunderList", kInstAll);

        static object TadCheck(string sw, string what, int slot, TadWord word)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result")
                    line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += TadClean();
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else line += word(me, what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void TadZero(int slot) { for (int i = 0; i < 4; i++) PatchCounters()[slot + i] = 0; }

        static string TadClean()
        {
            int n = 0, bad = 0;
            foreach (Sim s in sTadSims)
                try { if (s != null && !s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); n++; } }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sTadSims.Clear();
            sWsoWatch = null;
            return "Sims taken away " + n + ", failed " + bad;
        }

        // ---- specialoutfits ---------------------------------------------------------------------------------------------------------------------------------
        static bool WsoIs(SimDescription d, string name, SimOutfit want)
        {
            SimOutfit o = d.GetSpecialOutfit(name);
            return o != null && o.Key == want.Key;
        }

        static bool WsoHas(SimOutfit o, ResourceKey part)
        {
            foreach (CASPart p in o.Parts) if (p.Key == part) return true;
            return false;
        }

        // The clothes of the body of "from" are all in "o".
        static bool WsoDressed(SimOutfit o, SimOutfit from)
        {
            if (o == null || !o.IsValid) return false;
            foreach (CASPart p in from.Parts)
                if ((p.BodyType == BodyTypes.UpperBody || p.BodyType == BodyTypes.LowerBody || p.BodyType == BodyTypes.FullBody) && !WsoHas(o, p.Key)) return false;
            return true;
        }

        // Shoes put on all outfits by EA's method for body hair and PlantSim looks, in a pregnancy, with two special outfits.
        static string WsoShoes(SimDescription d, SimOutfit a, SimOutfit b, SimOutfit uniform, ResourceKey shoes, bool before, out bool right)
        {
            d.ForceSetBodyShape(0f, 0f, 0f, 0f);
            d.ClearMaternityOutfits();
            d.GetOutfits(OutfitCategories.Special, false).Clear();
            d.ClearSpecialOutfitIndices();
            if (!before) d.ForceSetBodyShape(0f, 0f, 0f, 0.5f);
            d.AddSpecialOutfit(a, "SnorkelOutfit");
            d.AddSpecialOutfit(b, "ScubaDiveOutfit");
            d.ForceSetBodyShape(0f, 0f, 0f, 0.5f);
            string error = "none";
            try { d.ApplyBodyTypeToAllOutfits(uniform, BodyTypes.Shoes, "TadCheck"); }
            catch (ResetException) { throw; }
            catch (Exception ex) { error = ex.GetType().Name; }
            SimOutfit x = d.GetSpecialOutfit("SnorkelOutfit"), y = d.GetSpecialOutfit("ScubaDiveOutfit");
            right = error == "none" && WsoDressed(x, a) && WsoHas(x, shoes) && WsoDressed(y, b) && WsoHas(y, shoes);
            return "error " + error + ", both outfits right " + right;
        }

        // A Sim in the world puts on a special outfit by its key, as at a beekeeping box.
        static string WsoWear(Sim me, string what)
        {
            if (what == "make")
            {
                TadClean();  // the other arm's Sim
                SimDescription n = PizzaDelivery.Instance == null ? null : Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                Sim made = n == null ? null : PizzaDelivery.Instance.CreateNpcSim(n, me.Position);
                if (made == null) return "no Sim could be made; verdict: SETUP";
                sTadSims.Add(made);
                made.Autonomy.IncrementAutonomyDisabled();
                return "Sim made True";
            }
            Sim s = sTadSims.Count == 0 ? null : sTadSims[0];
            if (s == null || s.HasBeenDestroyed) return "the Sim is gone; verdict: SETUP";
            SimDescription d = s.SimDescription;
            ResourceKey worn = CASUtils.GetOutfitInGameObject(s.Proxy.ObjectId);
            if (what == "wear")
            {
                SimOutfit suit = d.GetOutfit(OutfitCategories.Swimwear, 0);
                if (suit == null || !suit.IsValid || suit.Key == worn || d.GetOutfits(OutfitCategories.Special, false).Count != 0)
                    return "suit there " + (suit != null && suit.IsValid) + ", worn already " + (suit != null && suit.Key == worn) + ", special outfits before " + d.GetOutfits(OutfitCategories.Special, false).Count + "; verdict: SETUP";
                TadZero(kWso);
                d.ForceSetBodyShape(0f, 0f, 0f, 0.5f);
                d.AddSpecialOutfit(suit, "TadSuit");
                sWsoSuit = suit.Key;
                sWsoWatch = s;
                sWsoAsked = 0;
                sWsoSaid = null;
                s.InteractionQueue.CancelAllInteractions();
                Sim.SwitchToOutfit i = (Sim.SwitchToOutfit)Sim.SwitchToOutfit.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                i.OutfitKey = suit.Key;
                return "pregnant shape " + d.IsUsingMaternityOutfits + ", change of clothes queued " + s.InteractionQueue.Add(i);
            }
            if (sWsoSaid != null) return sWsoSaid;  // asked again: the shape is taken off after the first answer
            bool busy = s.IsOutfitPending() || s.InteractionQueue.HasInteractionOfType(Sim.SwitchToOutfit.Singleton), pregnant = d.IsUsingMaternityOutfits, wears = worn == sWsoSuit;
            if (busy || sWsoAsked == 0 || !pregnant || !d.HasSpecialOutfit("TadSuit")) return "still changing " + busy + ", asked for by key " + sWsoAsked + ", pregnant shape " + pregnant + ", suit known " + d.HasSpecialOutfit("TadSuit") + "; verdict: SETUP";
            sWsoWatch = null;
            d.ForceSetBodyShape(0f, 0f, 0f, 0f);
            return sWsoSaid = "put on by its key while pregnant: change over True, suit worn " + wears + "; verdict: " + (wears ? "FIXED" : "BROKEN");
        }

        static ResourceKey sWsoSuit;
        static string sWsoSaid;

        static string WsoForce(Sim me, string what)
        {
            if (what != "force") return WsoWear(me, what);
            if (PizzaDelivery.Instance == null) return "no pizza service to make a Sim; verdict: SETUP";
            if (sWsoNormal == null || sWsoMaternity == null || sWsoNames == null) return "outfit lists not found; verdict: SETUP";
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            if (d == null) return "no Sim could be made; verdict: SETUP";
            try
            {
                List<SimOutfit> o = new List<SimOutfit>();
                foreach (OutfitCategories k in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Swimwear, OutfitCategories.Sleepwear, OutfitCategories.Formalwear, OutfitCategories.Athletic, OutfitCategories.Naked })
                {
                    SimOutfit x = d.GetOutfit(k, 0);
                    bool fresh = x != null && x.IsValid;
                    if (fresh) foreach (SimOutfit y in o) if (y.Key == x.Key) fresh = false;
                    if (fresh) o.Add(x);
                }
                int had = d.GetOutfits(OutfitCategories.Special, false).Count;
                if (o.Count < 3 || had != 0) return "different outfits " + o.Count + " (3 needed), special ones already there " + had + "; verdict: SETUP";
                TadZero(kWso);
                // as Sim.SwitchToOutfitWithSwimmingSpin does it: scuba before the pregnancy, the snorkel outfit during it
                d.AddSpecialOutfit(o[0], "ScubaDiveOutfit");
                d.ForceSetBodyShape(0f, 0f, 0f, 0.5f);
                if (!d.IsUsingMaternityOutfits || !WsoIs(d, "ScubaDiveOutfit", o[0])) return "pregnant shape " + d.IsUsingMaternityOutfits + ", scuba outfit right; verdict: SETUP";
                d.AddSpecialOutfit(o[1], "SnorkelOutfit");
                bool during = WsoIs(d, "SnorkelOutfit", o[1]), scubaInstead = WsoIs(d, "SnorkelOutfit", o[0]);
                d.ForceSetBodyShape(0f, 0f, 0f, 0f);
                d.ClearMaternityOutfits();  // Sim.PostOutfitSwap after the birth
                bool name = d.HasSpecialOutfit("SnorkelOutfit"), after = WsoIs(d, "SnorkelOutfit", o[1]), scuba = WsoIs(d, "ScubaDiveOutfit", o[0]);
                // taken out in the next pregnancy
                d.ForceSetBodyShape(0f, 0f, 0f, 0.5f);
                d.RemoveSpecialOutfit("SnorkelOutfit");
                d.ForceSetBodyShape(0f, 0f, 0f, 0f);
                bool removed = !d.HasSpecialOutfit("SnorkelOutfit") && WsoIs(d, "ScubaDiveOutfit", o[0]) && d.GetOutfits(OutfitCategories.Special, false).Count == 1;
                string line = "made while pregnant: right outfit then " + during + ", after the birth " + after + " (name there " + name + ", scuba gear instead " + scubaInstead + "), scuba gear right " + scuba
                    + ", taken out in a pregnancy, list right " + removed;
                int[] c = PatchCounters();
                int works = c[kWso + 1];

                // an old save: two names on place 0, a right one on place 1, one behind the end
                ArrayList list = d.GetOutfits(OutfitCategories.Special, false);
                while (list.Count > 1) list.RemoveAt(list.Count - 1);
                d.ClearSpecialOutfitIndices();
                d.AddSpecialOutfit(o[2], "SingAGramOutfit");
                Dictionary<uint, int> names = (Dictionary<uint, int>)sWsoNames.GetValue(d);
                names[ResourceUtils.HashString32("ScubaDiveOutfit")] = 0;
                names[ResourceUtils.HashString32("SnorkelOutfit")] = 0;
                names[ResourceUtils.HashString32("tfBeekeeping")] = 5;
                if (names.Count != 4 || list.Count != 2 || !WsoIs(d, "SingAGramOutfit", o[2])) return line + "; old save not made: names " + names.Count + ", outfits " + list.Count + "; verdict: SETUP";
                List<SimDescription> one = new List<SimDescription>();
                one.Add(d);
                WsoRepair(one);
                int left = names.Count;
                bool good = WsoIs(d, "SingAGramOutfit", o[2]);
                d.AddSpecialOutfit(o[1], "SnorkelOutfit");  // the next dive
                bool again = WsoIs(d, "SnorkelOutfit", o[1]);
                line += "; old save: wrong names found " + c[kWso + 3] + ", names left " + left + " of 4, the right one still right " + good + ", next dive right " + again;

                // another old save: a waxed Sim's body hair and a wrong name on its place
                while (list.Count > 0) list.RemoveAt(list.Count - 1);
                d.ClearSpecialOutfitIndices();
                d.AddSpecialOutfit(o[2], Sim.kGrowingHairOutfitName);
                names[ResourceUtils.HashString32("SnorkelOutfit")] = 0;
                if (names.Count != 2 || list.Count != 1 || !WsoIs(d, Sim.kGrowingHairOutfitName, o[2])) return line + "; waxed Sim not made: names " + names.Count + ", outfits " + list.Count + "; verdict: SETUP";
                WsoRepair(one);
                int waxed = names.Count;
                d.AddSpecialOutfit(o[1], "SnorkelOutfit");
                bool hair = WsoIs(d, Sim.kGrowingHairOutfitName, o[2]), gear = WsoIs(d, "SnorkelOutfit", o[1]);
                line += "; waxed Sim: names left " + waxed + " of 2, hair kept " + hair + ", next dive right " + gear;

                // body parts put on all outfits
                ResourceKey shoes = ResourceKey.kInvalidResourceKey;
                foreach (CASPart p in o[0].Parts) if (p.BodyType == BodyTypes.Shoes) shoes = p.Key;
                if (shoes == ResourceKey.kInvalidResourceKey || WsoDressed(o[1], o[2]) || WsoDressed(o[2], o[1]) || (WsoHas(o[1], shoes) && WsoHas(o[2], shoes)) || !o[1].IsValid || !o[2].IsValid)
                    return line + "; shoes known " + (shoes != ResourceKey.kInvalidResourceKey) + ", outfits alike " + (WsoDressed(o[1], o[2]) || WsoDressed(o[2], o[1])) + ", shoes there before " + (WsoHas(o[1], shoes) && WsoHas(o[2], shoes)) + ", outfits valid " + (o[1].IsValid && o[2].IsValid) + "; verdict: SETUP";
                bool madeIn, madeBefore;
                line += "; shoes put on all outfits while pregnant, two special ones made in the pregnancy: " + WsoShoes(d, o[1], o[2], o[0], shoes, false, out madeIn);
                line += "; made before it: " + WsoShoes(d, o[1], o[2], o[0], shoes, true, out madeBefore);
                bool ok = madeIn && madeBefore && during && after && scuba && removed && left == 1 && good && again && works == 2 && waxed == 1 && hair && gear,
                    broken = !madeIn && !madeBefore && !during && !after && name && left == 4 && good && !again && works == 0 && waxed == 2 && hair && !gear;
                return line + "; verdict: " + (ok ? "FIXED" : broken ? "BROKEN" : "WRONG");
            }
            finally { d.Dispose(); }
        }

        public static object SpecialOutfitsCheck(string what) { return TadCheck("specialoutfits", what, kWso, WsoForce); }

        // ---- tailcolour -------------------------------------------------------------------------------------------------------------------------------------
        static ResourceKey TlcLegs(SimOutfit o)
        {
            if (o != null && o.IsValid) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.LowerBody) return p.Key;
            return ResourceKey.kInvalidResourceKey;
        }

        static SimOutfit TlcWorn(Sim s) { return new SimOutfit(CASUtils.GetOutfitInGameObject(s.Proxy.ObjectId)); }

        static string TlcWords(Sim me, string what)
        {
            if (what == "make")
            {
                TadClean();  // the other arm's mermaid
                if (PizzaDelivery.Instance == null) return "no pizza service to make a Sim; verdict: SETUP";
                SimDescription n = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                Sim made = n == null ? null : PizzaDelivery.Instance.CreateNpcSim(n, me.Position);
                if (made == null) return "no Sim could be made; verdict: SETUP";
                sTadSims.Add(made);
                made.Autonomy.IncrementAutonomyDisabled();
                bool added = n.OccultManager.AddOccultType(OccultTypes.Mermaid, true, false, false);
                return "mermaid " + (added && n.IsMatureMermaid) + ", tail outfit there " + n.HasSpecialOutfit(kWsoTail);
            }
            Sim s = sTadSims.Count == 0 ? null : sTadSims[0];
            if (s == null || s.HasBeenDestroyed) return "the mermaid is gone; verdict: SETUP";
            SimDescription d = s.SimDescription;
            if (what == "colour")
            {
                bool pending = s.IsOutfitPending();
                return "outfit pending " + pending + ", moodlet given " + s.BuffManager.AddElement(BuffNames.Pinkified, Origin.None);
            }
            SimOutfit tail = d.GetSpecialOutfit(kWsoTail), before = TlcWorn(s);
            ResourceKey tailLegs = TlcLegs(tail), landLegs = TlcLegs(before), none = ResourceKey.kInvalidResourceKey;
            bool copy = d.IsSupernaturalForm && s.BuffManager.TransformBuffInst != null;
            if (!copy || tailLegs == none || landLegs == tailLegs || s.IsOutfitPending() || OccultMermaid.IsCurrentlyWearingTailOutfit(s))
                return "coloured " + copy + ", tail part known " + (tailLegs != none) + ", on land without it " + (landLegs != tailLegs) + ", outfit pending " + s.IsOutfitPending() + ", thought to wear it " + OccultMermaid.IsCurrentlyWearingTailOutfit(s) + "; verdict: SETUP";
            TadZero(kTlc);
            OccultMermaid.PutOnTailWithoutSpin(s);
            SimOutfit wet = TlcWorn(s);
            bool seen = TlcLegs(wet) == tailLegs, coloured = d.HasSupernaturalOutfit(wet.Key), thought = OccultMermaid.IsCurrentlyWearingTailOutfit(s);
            OccultMermaid.TakeOffTailWithoutSpin(s);
            SimOutfit dry = TlcWorn(s);
            bool off = TlcLegs(dry) != tailLegs && d.HasSupernaturalOutfit(dry.Key);
            bool rest = coloured && thought && off;
            return "in the water: the game thinks she wears the tail " + thought + ", tail seen " + seen + ", in the colour " + coloured + "; on land again without tail, in the colour " + off
                + "; verdict: " + (!rest ? "WRONG" : seen ? "FIXED" : "BROKEN");
        }

        public static object TailColourCheck(string what) { return TadCheck("tailcolour", what, kTlc, TlcWords); }

        // ---- thunderonce ------------------------------------------------------------------------------------------------------------------------------------
        static void ThoThunder(object rain, MethodInfo update)
        {
            Type item = sLwRain.GetNestedType("ThunderData", BindingFlags.Public | BindingFlags.NonPublic);
            DateAndTime now = SimClock.CurrentTime();
            ((IList)sThoList.GetValue(rain)).Add(Activator.CreateInstance(item, new object[] { Sim.ActiveActor.Position, now, "thunder_far" }));
            RfUpdateData ud = new RfUpdateData();
            ud.CurrentTime = now;
            ((ThoUpdateFn)Bind(typeof(ThoUpdateFn), rain, update))(ud);  // bind-ok: EA's concrete UpdateLightningAndThunder with our hook on it (Invoke throws TargetException); RfUpdateData has the fields of EA's private struct
        }

        static string ThoWords(Sim me, string what)
        {
            if (what == "make")
            {
                TadClean();  // the other arm's cats
                for (int i = 0; i < 3; i++)
                {
                    Sim cat = Sim.MakePet(me.LotHome.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                    if (cat != null) sTadSims.Add(cat);
                }
                return "cats made " + sTadSims.Count;
            }
            PetStartleBehaviorData data = null;
            MethodInfo update = sLwRain == null || sRfUpdateData == null ? null : sLwRain.GetMethod("UpdateLightningAndThunder", kInstAll);
            if (PetStartleBehavior.sPetStartleBehaviorData == null || !PetStartleBehavior.sPetStartleBehaviorData.TryGetValue(StartleType.DistantLightning, out data) || update == null || sThoList == null)
                return "startle data " + (data != null) + ", thunder code " + (update != null) + "; verdict: SETUP";
            List<Type> hooks;
            if (!sHooksOn.TryGetValue(update.MethodHandle.Value, out hooks) || !hooks.Contains(typeof(ThoRainHook))) return "our hook is not on the thunder code; verdict: SETUP";
            Lot home = me.LotHome;
            int animals = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (!s.IsHuman && ReferenceEquals(s.LotCurrent, home)) animals++;
            List<Sim> there = home.GetAnimalsOfType(data.SpeciesToStartle);
            if (animals < 2 || there.Count < 2) return "animals found at home " + animals + ", that can be startled " + there.Count + " (2 needed); verdict: SETUP";
            FieldInfo chance = typeof(PetStartleBehaviorData).GetField("ChanceToStartle", kInstAll);
            object was = chance.GetValue(data), rain = Activator.CreateInstance(sLwRain, true);
            const int thunders = 3;
            TadZero(kTho);
            int startled = 0;
            try
            {
                sThoWatch = home;
                sThoRuns = 0;
                chance.SetValue(data, -1000f);  // only count: nobody is startled, skittish ones neither
                for (int i = 0; i < thunders; i++) ThoThunder(rain, update);
                int runs = sThoRuns, waiting = ((IList)sThoList.GetValue(rain)).Count;
                if (waiting != 0 || runs == 0) return "thunders still waiting " + waiting + ", startle checks " + runs + "; verdict: SETUP";
                chance.SetValue(data, 1000f);  // one thunder that startles for sure
                foreach (Sim s in there) s.SimDescription.PetManager.LastStartleTime = new DateAndTime(0L);
                ThoThunder(rain, update);
                foreach (Sim s in there) if (s.SimDescription.PetManager.LastStartleTime.Ticks != 0) startled++;
                string per = (runs / (float)thunders).ToString("0.0");
                return "chance " + was + " %; animals at home " + animals + ": startle checks for the lot in one thunder " + per + ", as many as animals " + (runs == animals * thunders) + "; a sure thunder startles some " + (startled > 0)
                    + "; verdict: " + (startled == 0 ? "WRONG" : runs == thunders ? "FIXED" : runs == animals * thunders ? "BROKEN" : "WRONG");
            }
            finally { sThoWatch = null; chance.SetValue(data, was); }
        }

        public static object ThunderOnceCheck(string what) { return TadCheck("thunderonce", what, kTho, ThoWords); }
    }
}
