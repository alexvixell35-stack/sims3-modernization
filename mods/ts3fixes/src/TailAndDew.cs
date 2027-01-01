using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/12716. Three EA bugs where two packs meet. All ON by default. No tuning change, nothing new in a save. [verified, decompiled] each.
    //   specialoutfits: a special outfit (snorkel, scuba, beekeeping) made during a visible pregnancy goes into the maternity list, but is always looked for in the
    //     normal one. The Sim wears another outfit or none, and after the birth the name stays and the outfit is never made again. Here EA's own code works on the
    //     normal list, also when a body part (grown hair, PlantSim looks) is put on all outfits and when she puts one on by its key. At load, names that point to nothing or share one place are dropped, so that EA makes the outfit again. Waxed body hair exists only there and is kept.
    //   tailcolour: while a colour moodlet lasts, a change of clothes shows the coloured copy. EA makes that copy anew before every change but the one to the tail:
    //     the mermaid keeps her legs and land clothes in the water. Here the copy is made of the tail first.
    //   thunderonce: thunder asks every animal to startle the animals of its lot, and the startle check already goes through all of them. With six pets each rolls
    //     six times. Here one check per lot and thunder.
    public static partial class Fixes
    {
        const int kWso = 123510;  // special outfits put in the wrong list (off) / kept in the normal one (on) / errors / names found wrong at load
        const int kTlc = 123520;  // tails not shown (off) / shown in colour (on) / errors
        const int kTho = 123530;  // repeated startle checks (off) / left out (on) / errors
        const string kWsoTail = "MermaidTail";

        static readonly FieldInfo sWsoNormal = typeof(SimDescriptionCore).GetField("mOutfits", kInstAll), sWsoMaternity = typeof(SimDescriptionCore).GetField("mMaternityOutfits", kInstAll),
            sWsoNames = typeof(SimDescriptionCore).GetField("mSpecialOutfitIndices", kInstAll);
        static readonly Type sTlcHelper = typeof(OccultMermaid).GetNestedType("TailSwapHelper", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sTlcDesc = TlcField("mSimDesc"), sTlcPutOn = TlcField("mIsPutOn"), sTlcOutfit = TlcField("mOutfit"), sTlcHad = TlcField("mAlreadyHad");
        static readonly List<Lot> sThoSeen = new List<Lot>();  // the lots asked in the thunder that runs now
        static bool sThoOpen;
        static Sim sWsoWatch;       // for the check: count this Sim's changes of clothes by key
        static int sWsoAsked;
        static Lot sThoWatch;       // for the check: count EA's startle checks of this lot
        static int sThoRuns;

        static FieldInfo TlcField(string name) { return sTlcHelper == null ? null : sTlcHelper.GetField(name, kInstAll); }

        static void ApplyTailAndDew()
        {
            if (sWsoNormal == null || sWsoMaternity == null || sWsoNames == null) AppliedLog().Add("specialoutfits: not found: the outfit lists of SimDescriptionCore");
            else
            {
                Patch(typeof(SimDescriptionCore), "AddSpecialOutfit", new Type[] { typeof(SimOutfit), typeof(uint), typeof(bool) }, typeof(WsoHook), "AddHook", "AddOrig");
                Patch(typeof(SimDescriptionCore), "RemoveSpecialOutfit", new Type[] { typeof(uint) }, typeof(WsoHook), "RemoveHook", "RemoveOrig");
                Patch(typeof(SimDescriptionCore), "RemoveSpecialOutfitAtIndex", new Type[] { typeof(int) }, typeof(WsoHook), "PlaceHook", "PlaceOrig");
                Patch(typeof(SimDescriptionCore), "ApplyBodyTypeToAllOutfits", new Type[] { typeof(SimOutfit), typeof(ulong), typeof(string), typeof(SimBuilder), typeof(OutfitCategories) }, typeof(WsoHook), "BodyHook", "BodyOrig");
                Patch(typeof(Sim), "SwitchToOutfitWithSpin", new Type[] { typeof(ResourceKey), typeof(bool) }, typeof(WsoSimHook), "KeyHook", "KeyOrig");
                World.OnWorldLoadFinishedEventHandler -= WsoLoaded;
                World.OnWorldLoadFinishedEventHandler += WsoLoaded;
            }
            if (sTlcDesc == null || sTlcPutOn == null || sTlcOutfit == null || sTlcHad == null) AppliedLog().Add("tailcolour: not found: OccultMermaid.TailSwapHelper");
            else Patch(sTlcHelper, "DoSwap", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(TlcHook), "SwapHook", "SwapOrig");
            string layout = RfLayout();
            if (sLwRain == null || layout.Length > 0) AppliedLog().Add("thunderonce: not found: RainEvent " + layout);
            else if (Patch(sLwRain, "UpdateLightningAndThunder", new Type[] { sRfUpdateData }, typeof(ThoRainHook), "UpdateHook", "UpdateOrig"))
                Patch(typeof(PetStartleBehavior), "CheckForStartle", new Type[] { typeof(GameObject), typeof(StartleType) }, typeof(ThoCheckHook), "CheckHook", "CheckOrig");
        }

        // ---- specialoutfits ---------------------------------------------------------------------------------------------------------------------------------
        // While a Sim is visibly pregnant EA's code counts and changes the maternity list. For the length of the call that list is the normal one (no yield inside).
        // The maternity list to put back, or null when EA's code may run as it is.
        static object WsoSwitch(SimDescriptionCore d, bool changes)
        {
            try
            {
                if (!changes || !d.IsUsingMaternityOutfits) return null;
                if (!ShortcutOn("specialoutfits")) { PatchCounters()[kWso]++; return null; }
                object normal = sWsoNormal.GetValue(d), old = sWsoMaternity.GetValue(d);
                if (normal == null || old == null || ReferenceEquals(normal, old)) return null;
                sWsoMaternity.SetValue(d, normal);
                PatchCounters()[kWso + 1]++;
                return old;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWso + 2]++; return null; }
        }

        public class WsoHook
        {
            public int AddHook(SimOutfit outfit, uint key, bool ignoreInvalid)
            {
                SimDescriptionCore d = (SimDescriptionCore)(object)this;
                object old = WsoSwitch(d, !d.HasSpecialOutfit(key));
                if (old == null) return AddOrig(outfit, key, ignoreInvalid);
                try { return AddOrig(outfit, key, ignoreInvalid); }
                finally { sWsoMaternity.SetValue(d, old); }
            }
            public int AddOrig(SimOutfit outfit, uint key, bool ignoreInvalid) { return 0; } // receives SimDescriptionCore.AddSpecialOutfit

            public void RemoveHook(uint key)
            {
                SimDescriptionCore d = (SimDescriptionCore)(object)this;
                object old = WsoSwitch(d, d.HasSpecialOutfit(key));
                if (old == null) { RemoveOrig(key); return; }
                try { RemoveOrig(key); }
                finally { sWsoMaternity.SetValue(d, old); }
            }
            public void RemoveOrig(uint key) { } // receives SimDescriptionCore.RemoveSpecialOutfit

            public void PlaceHook(int index)
            {
                SimDescriptionCore d = (SimDescriptionCore)(object)this;
                object old = WsoSwitch(d, true);
                if (old == null) { PlaceOrig(index); return; }
                try { PlaceOrig(index); }
                finally { sWsoMaternity.SetValue(d, old); }
            }
            public void PlaceOrig(int index) { } // receives SimDescriptionCore.RemoveSpecialOutfitAtIndex

            public void BodyHook(SimOutfit uniformToApply, ulong uniformComponents, string uniformTag, SimBuilder builder, OutfitCategories categoriesToSkipOver)
            {
                SimDescriptionCore d = (SimDescriptionCore)(object)this;
                List<uint> names = WsoBodyNames(d, categoriesToSkipOver);
                if (names == null) { BodyOrig(uniformToApply, uniformComponents, uniformTag, builder, categoriesToSkipOver); return; }
                BodyOrig(uniformToApply, uniformComponents, uniformTag, builder, categoriesToSkipOver | OutfitCategories.Special);
                WsoBody(d, names, uniformToApply, uniformComponents, uniformTag, builder);
            }
            public void BodyOrig(SimOutfit uniformToApply, ulong uniformComponents, string uniformTag, SimBuilder builder, OutfitCategories categoriesToSkipOver) { } // receives SimDescriptionCore.ApplyBodyTypeToAllOutfits
        }

        // EA walks the normal list here but changes the maternity one: with two special outfits or more Insert throws, and a SimUpdate that called it ends. The names to
        // do by EA's own way for mermaids (by name), or null when EA's code may run as it is. The list is not swapped here: this code can yield.
        static List<uint> WsoBodyNames(SimDescriptionCore d, OutfitCategories skip)
        {
            try
            {
                if (!d.IsUsingMaternityOutfits || (skip & OutfitCategories.Special) != 0) return null;
                SimDescription full = d as SimDescription;
                int count = d.GetOutfits(OutfitCategories.Special, false).Count;
                if (count == 0 || (full != null && full.IsMermaid)) return null;
                if (!ShortcutOn("specialoutfits")) { PatchCounters()[kWso]++; return null; }
                List<uint> names = new List<uint>();
                for (int i = 0; i < count; i++)
                {
                    uint k = d.GetSpecialOutfitKeyForIndex(i);
                    if (k != 0u) names.Add(k);
                }
                return names;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWso + 2]++; return null; }
        }

        static void WsoBody(SimDescriptionCore d, List<uint> names, SimOutfit uniform, ulong components, string tag, SimBuilder builder)
        {
            for (int i = 0; i < names.Count; i++)  // by index: no enumerator in a frame that can be saved asleep
                try
                {
                    uint k = names[i];
                    SimOutfit old = d.GetSpecialOutfit(k);
                    if (old == null) continue;
                    SimOutfit made = new SimOutfit(OutfitUtils.ApplyUniformToOutfit(old, uniform, d, components, "ApplyBodyTypeToAllOutfits_Special_" + k + "_" + tag, builder));
                    if (!made.IsValid || made.Key == old.Key) continue;
                    d.RemoveSpecialOutfit(k);
                    d.AddSpecialOutfit(made, k);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWso + 2]++; }
        }

        static int WsoFind(ArrayList list, ResourceKey key)
        {
            for (int i = 0; i < list.Count; i++)
            {
                SimOutfit o = list[i] as SimOutfit;
                if (o != null && o.Key.InstanceId == key.InstanceId) return i;
            }
            return -1;
        }

        // SwitchOutfitHelper(Sim, ResourceKey) looks for the key only in the lists in use. A special outfit from before the pregnancy is not found there and she does not
        // change. One made in the pregnancy is found in the maternity list, but the outfit at that place of the normal list is put on, or the game throws.
        // The helper for its place in the normal list, or null when EA's code may run as it is.
        static Sim.SwitchOutfitHelper WsoByKey(Sim s, ResourceKey key)
        {
            try
            {
                SimDescription d = s.SimDescription;
                if (d == null || !d.IsUsingMaternityOutfits || key == ResourceKey.kInvalidResourceKey || key == CASUtils.GetOutfitInGameObject(s.Proxy.ObjectId)) return null;
                bool on = ShortcutOn("specialoutfits");
                int place = WsoFind(d.GetOutfits(OutfitCategories.Special, false), key);
                if (place < 0 && (on || WsoFind(d.GetOutfits(OutfitCategories.Special, true), key) < 0)) return null;
                foreach (OutfitCategories c in Enum.GetValues(typeof(OutfitCategories)))
                    if (c != OutfitCategories.Special && WsoFind(d.GetOutfits(c), key) >= 0) return null;  // EA finds it there
                if (!on) { PatchCounters()[kWso]++; return null; }
                Sim.SwitchOutfitHelper helper = new Sim.SwitchOutfitHelper(s, OutfitCategories.Special, place);
                PatchCounters()[kWso + 1]++;
                return helper;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWso + 2]++; return null; }
        }

        public class WsoSimHook
        {
            public void KeyHook(ResourceKey targetOutfitKey, bool mirrored)
            {
                Sim s = (Sim)(object)this;
                if (sWsoWatch != null && ReferenceEquals(sWsoWatch, s)) sWsoAsked++;
                Sim.SwitchOutfitHelper helper = WsoByKey(s, targetOutfitKey);
                if (helper == null) KeyOrig(targetOutfitKey, mirrored);
                else s.SwitchToOutfitWithSpin(helper, mirrored);
            }
            public void KeyOrig(ResourceKey targetOutfitKey, bool mirrored) { } // receives Sim.SwitchToOutfitWithSpin(ResourceKey, bool)
        }

        static void WsoLoaded(object sender, EventArgs e)
        {
            try { WsoRepair(Household.EverySimDescription()); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWso + 2]++; }
        }

        static void WsoRepair(List<SimDescription> all)
        {
            foreach (SimDescription d in all)
                try { if (d != null) WsoRepairOne(d); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWso + 2]++; }
        }

        // Pure: the names whose place is outside the list (far), and those that share a place with another name (twice).
        static void WsoWrong(Dictionary<uint, int> names, int count, List<uint> far, List<uint> twice)
        {
            foreach (KeyValuePair<uint, int> a in names)
            {
                if (a.Value < 0 || a.Value >= count) { far.Add(a.Key); continue; }
                foreach (KeyValuePair<uint, int> b in names)
                    if (b.Key != a.Key && b.Value == a.Value) { twice.Add(a.Key); break; }
            }
        }

        static void WsoRepairOne(SimDescription d)
        {
            Dictionary<uint, int> names = sWsoNames.GetValue(d) as Dictionary<uint, int>;
            if (names == null || names.Count == 0) return;
            List<uint> far = new List<uint>(), twice = new List<uint>();
            WsoWrong(names, d.GetOutfits(OutfitCategories.Special, false).Count, far, twice);
            if (far.Count + twice.Count == 0) return;
            Sim s = d.CreatedSim;
            // worn by its place right now, or a change is on its way (CurrentOutfitCategory does not tell then, and the change goes on by its saved place): the next load does it
            if (s != null && (s.IsOutfitPending() || s.CurrentOutfitCategory == OutfitCategories.Special)) return;
            // the only store of a waxed Sim's body hair, which SimUpdate gives back after a day: this name keeps the place and the outfit, the others there go
            twice.Remove(ResourceUtils.HashString32(Sim.kGrowingHairOutfitName));
            PatchCounters()[kWso + 3] += far.Count + twice.Count;
            if (!ShortcutOn("specialoutfits")) return;
            bool tail = names.ContainsKey(ResourceUtils.HashString32(kWsoTail));
            foreach (uint k in far) names.Remove(k);  // nothing of theirs is in the list: not by EA's method, it would take out the last outfit
            foreach (uint k in twice)
            {
                int place;
                if (!names.TryGetValue(k, out place)) continue;
                bool last = true;
                foreach (KeyValuePair<uint, int> n in names) if (n.Key != k && n.Value == place) { last = false; break; }
                if (last) d.RemoveSpecialOutfit(k);  // the outfit itself goes with its last name, and the places behind it move up
                else names.Remove(k);
            }
            // EA makes costumes and gear again at their next use, but the tail only on a birthday (or when a tattoo changes)
            if (tail && !d.HasSpecialOutfit(kWsoTail) && d.IsMatureMermaid)
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { WsoTail(d); }));
        }

        static void WsoTail(SimDescription d)
        {
            try { if (!d.HasSpecialOutfit(kWsoTail) && d.IsMatureMermaid && !OccultMermaid.CreateTailOutfit(d)) PatchCounters()[kWso + 2]++; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWso + 2]++; }
        }

        // ---- tailcolour -------------------------------------------------------------------------------------------------------------------------------------
        static void TlcBefore(object helper)
        {
            try
            {
                if (!(bool)sTlcPutOn.GetValue(helper) || !(bool)sTlcHad.GetValue(helper)) return;
                SimDescription d = sTlcDesc.GetValue(helper) as SimDescription;
                SimOutfit tail = sTlcOutfit.GetValue(helper) as SimOutfit;
                Sim s = d == null ? null : d.CreatedSim;
                if (s == null || s.BuffManager == null || tail == null || !tail.IsValid) return;
                // pregnant: her copies are in the other list. Pending: the first coloured copy is still on its way to her
                if (s.BuffManager.TransformBuffInst == null || !d.IsSupernaturalForm || d.IsUsingMaternityOutfits || s.IsOutfitPending()) return;
                if (!ShortcutOn("tailcolour")) { PatchCounters()[kTlc]++; return; }
                // as Sim.GetCategoryAndIndexToUse and SwitchOutfitHelper.Init do it. transformbakeonce leaves out only bakes inside GetCategoryAndIndexToUse
                if (s.BuffManager.TransformBuffInst.GenerateTransformOutfit(tail)) PatchCounters()[kTlc + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTlc + 2]++; }
        }

        public class TlcHook
        {
            public void SwapHook(StateMachineClient sender, IEvent evt) { TlcBefore(this); SwapOrig(sender, evt); }
            public void SwapOrig(StateMachineClient sender, IEvent evt) { } // receives OccultMermaid.TailSwapHelper.DoSwap
        }

        // ---- thunderonce ------------------------------------------------------------------------------------------------------------------------------------
        public class ThoRainHook
        {
            public void UpdateHook(RfUpdateData ud)  // at most one thunder in a call; DoThunder itself takes a private struct
            {
                sThoOpen = true;
                try { UpdateOrig(ud); }
                finally { sThoOpen = false; if (sThoSeen.Count > 0) sThoSeen.Clear(); }
            }
            public void UpdateOrig(RfUpdateData ud) { } // receives RainEvent.UpdateLightningAndThunder
        }

        // True: this lot had its check in this thunder.
        static bool ThoAgain(GameObject o, StartleType type)
        {
            if (type != StartleType.DistantLightning || !sThoOpen) return false;
            Lot lot = o as Lot;
            if (lot == null) return false;
            if (!sThoSeen.Contains(lot)) { sThoSeen.Add(lot); return false; }
            bool on = ShortcutOn("thunderonce");
            PatchCounters()[on ? kTho + 1 : kTho]++;
            return on;
        }

        public class ThoCheckHook
        {
            public static void CheckHook(GameObject objThatIsStartling, StartleType startleType)
            {
                if (ThoAgain(objThatIsStartling, startleType)) return;
                if (sThoWatch != null && ReferenceEquals(sThoWatch, objThatIsStartling)) sThoRuns++;
                CheckOrig(objThatIsStartling, startleType);
            }
            public static void CheckOrig(GameObject objThatIsStartling, StartleType startleType) { } // receives PetStartleBehavior.CheckForStartle
        }
    }
}
