using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Things that get lost without a word (docs/12216). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   genderprefkeep  [113900-113902] a trip or a move no longer wipes whom a Sim is attracted to, nor the marks "adopted",
    //                   "born in game" and "trained" (pet traits)
    //   selfregnohall   [113903-113905] registering as self-employed by phone, computer or newspaper works without a city hall
    //   dischold        [113906-113908] the discs in a sold or deleted disc holder go to the family inventory
    public static partial class Fixes
    {
        const int kTplPref = 113900;
        const int kTplReg = 113903;
        const int kTplDisc = 113906;
        const BindingFlags kTplAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TplDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TplTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TplDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TplHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // Keys of our own in EA's export of a Sim; a reader without this fix skips them.
        const uint kTplKeyWomen = 0x7E51A001u, kTplKeyMen = 0x7E51A002u, kTplKeyAdopted = 0x7E51A003u, kTplKeyCas = 0x7E51A004u, kTplKeyTrained = 0x7E51A005u;
        static readonly FieldInfo sTplWomen = typeof(SimDescription).GetField("mGenderPreferenceFemale", kTplAll);
        static readonly FieldInfo sTplMen = typeof(SimDescription).GetField("mGenderPreferenceMale", kTplAll);
        static readonly FieldInfo sTplTrained = typeof(TraitManager).GetField("mTrainedTraits", kTplAll);
        static int sTplOther = -1;
        delegate bool TplStep();

        static void ApplyTripLoss()
        {
            if (ShortcutOn("genderprefkeep") && TplHave("genderprefkeep", sTplWomen, "SimDescription.mGenderPreferenceFemale")
                && TplHave("genderprefkeep", sTplMen, "SimDescription.mGenderPreferenceMale") && TplHave("genderprefkeep", sTplTrained, "TraitManager.mTrainedTraits"))
            {
                Patch(typeof(SimDescription), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(TplExportHook), "ExportHook", "ExportOrig");
                Patch(typeof(SimDescription), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(TplImportHook), "ImportHook", "ImportOrig");
                Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(TplMergeHook), "MergeHook", "MergeOrig");
            }
            if (ShortcutOn("selfregnohall"))
            {
                Type call = typeof(Phone).GetNestedType("CallRegisterAsSelfEmployed", kTplAll);
                if (TplHave("selfregnohall", call, "Phone.CallRegisterAsSelfEmployed"))
                    Patch(call, "OnPhoneFinished", Type.EmptyTypes, typeof(TplPhoneHook), "PhoneHook", "PhoneOrig");
                Patch(typeof(Computer.RegisterAsSelfEmployedComputer), "Run", Type.EmptyTypes, typeof(TplComputerHook), "RunHook", "RunOrig");
                Patch(typeof(RegisterAsSelfEmployedNewspaper), "DoFindJob", new Type[] { typeof(bool) }, typeof(TplPaperHook), "PaperHook", "PaperOrig");
            }
            if (ShortcutOn("dischold"))
            {
                Patch(typeof(DataDiscStorage), "Dispose", Type.EmptyTypes, typeof(TplDiscHook), "DisposeHook", "DisposeOrig");
                Patch(typeof(GameObject), "SellBase", new Type[] { typeof(int) }, typeof(TplSellHook), "SellHook", "SellOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA changes the preference in steps only: +2 for the one, -1 for the other. Can "to" come from "from" by such steps?
        internal static bool TplSteps(int fromWomen, int fromMen, int toWomen, int toMen)
        {
            int w = toWomen - fromWomen, m = toMen - fromMen, a = 2 * w + m, b = w + 2 * m;
            return a >= 0 && b >= 0 && a % 3 == 0 && b % 3 == 0;
        }

        // The merged value. The travel copy sets out with the home value, so it comes back as home value plus trip and is taken.
        // When it cannot come from the home value (the trip began before this fix), it holds the trip only and is added.
        internal static int TplMerge(int homeWomen, int homeMen, int tripWomen, int tripMen, bool comingHome, bool women)
        {
            int home = women ? homeWomen : homeMen, trip = women ? tripWomen : tripMen;
            if (TplSteps(homeWomen, homeMen, tripWomen, tripMen)) return trip;
            if (tripWomen == 0 && tripMen == 0) return home;
            return comingHome ? home + trip : trip;
        }

        // ---- genderprefkeep ----------------------------------------------------------------------------------------------

        // simler90's core carries the preference and "adopted" itself; both are left to it then.
        static bool TplOther()
        {
            if (sTplOther >= 0) return sTplOther == 1;
            sTplOther = 0;
            foreach (AssemblyName n in typeof(SimDescription).Assembly.GetReferencedAssemblies()) if (n.Name == "simler90Extras") sTplOther = 1;
            if (sTplOther == 0) return false;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("simler90Extras.Other", false);
                if (t != null) { sTplOther = t.GetMethod("TravelExportSimDescriptionFix", kTplAll) != null ? 1 : 0; break; }
            }
            return sTplOther == 1;
        }

        static List<TraitNames> TplTrained(SimDescription d) { return d.TraitManager == null ? null : sTplTrained.GetValue(d.TraitManager) as List<TraitNames>; }

        public class TplExportHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool ok = ExportOrig(keys, ids, writer);
                try
                {
                    if (ok && ShortcutOn("genderprefkeep"))
                    {
                        SimDescription d = (SimDescription)(object)this;
                        if (!TplOther())
                        {
                            writer.WriteInt32(kTplKeyWomen, (int)sTplWomen.GetValue(d));
                            writer.WriteInt32(kTplKeyMen, (int)sTplMen.GetValue(d));
                            writer.WriteBool(kTplKeyAdopted, d.WasAdopted);
                        }
                        writer.WriteBool(kTplKeyCas, d.WasCasCreated);
                        List<TraitNames> list = TplTrained(d);
                        if (list != null && list.Count > 0)
                        {
                            ulong[] raw = new ulong[list.Count];
                            for (int i = 0; i < raw.Length; i++) raw[i] = (ulong)list[i];
                            writer.WriteUint64(kTplKeyTrained, raw);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplPref + 2]++; }
                return ok;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }
        }

        public class TplImportHook
        {
            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(keys, ids, reader);
                try
                {
                    if (ok && ShortcutOn("genderprefkeep"))
                    {
                        SimDescription d = (SimDescription)(object)this;
                        int n;
                        bool b;
                        if (!TplOther())
                        {
                            if (reader.ReadInt32(kTplKeyWomen, out n, 0)) sTplWomen.SetValue(d, n);
                            if (reader.ReadInt32(kTplKeyMen, out n, 0)) sTplMen.SetValue(d, n);
                            if (reader.ReadBool(kTplKeyAdopted, out b, false) && b) d.WasAdopted = true;
                        }
                        if (reader.ReadBool(kTplKeyCas, out b, true)) d.WasCasCreated = b;
                        ulong[] raw;
                        if (reader.ReadUint64(kTplKeyTrained, out raw) && raw != null) TplMark(d, raw);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplPref + 2]++; }
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // Marks these traits as trained, as far as the Sim (still) has them. True when all of those are marked.
        static bool TplMark(SimDescription d, IEnumerable<ulong> traits)
        {
            if (d.TraitManager == null) return false;
            List<TraitNames> list = TplTrained(d) ?? new List<TraitNames>();
            foreach (ulong t in traits) if (d.TraitManager.HasElement((TraitNames)t) && !list.Contains((TraitNames)t)) list.Add((TraitNames)t);
            if (list.Count > 0) sTplTrained.SetValue(d.TraitManager, list);
            foreach (ulong t in traits) if (d.TraitManager.HasElement((TraitNames)t) && !d.TraitManager.HasTraitBeenTrained((TraitNames)t)) return false;
            return true;
        }

        public class TplMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                SimDescription d = (SimDescription)(object)this;
                int women = 0, men = 0;
                bool adopted = false, born = false, pref = false;
                List<ulong> trained = new List<ulong>();
                try
                {
                    if (importedDescription != null)
                    {
                        if (!TplOther())
                        {
                            women = (int)sTplWomen.GetValue(d);
                            men = (int)sTplMen.GetValue(d);
                            pref = women != 0 || men != 0;
                            adopted = d.WasAdopted;
                        }
                        born = !d.WasCasCreated;
                        foreach (SimDescription x in new SimDescription[] { d, importedDescription })
                        {
                            List<TraitNames> list = TplTrained(x);
                            if (list != null) foreach (TraitNames t in list) if (!trained.Contains((ulong)t)) trained.Add((ulong)t);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplPref + 2]++; }
                MergeOrig(importedDescription);
                try
                {
                    if (!pref && !adopted && !born && trained.Count == 0) return;
                    if (!TplTry("genderprefkeep", kTplPref)) return;
                    bool ok = true;
                    if (pref)
                    {
                        // The raw values of the travel copy, whatever the installed merge made of them.
                        int w = (int)sTplWomen.GetValue(importedDescription), m = (int)sTplMen.GetValue(importedDescription);
                        bool home = !GameUtils.IsAnyTravelBasedWorld();
                        sTplWomen.SetValue(d, TplMerge(women, men, w, m, home, true));
                        sTplMen.SetValue(d, TplMerge(women, men, w, m, home, false));
                    }
                    if (adopted) { d.WasAdopted = true; ok &= d.WasAdopted; }
                    if (born) { d.WasCasCreated = false; ok &= !d.WasCasCreated; }
                    if (trained.Count > 0) ok &= TplMark(d, trained);
                    TplDone(ok, kTplPref);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplPref + 2]++; }
            }
            public void MergeOrig(SimDescription importedDescription) { }
        }

        // ---- selfregnohall -----------------------------------------------------------------------------------------------

        // The end of EA's own visit to the city hall, at once: the offer with its text, then the job. Not on a trip: a job taken
        // there does not come home.
        static void TplRegister(InteractionInstance i, Sim actor)
        {
            if (actor == null || actor.HasBeenDestroyed || Sims3.Gameplay.Queries.GetObjects<CityHall>().Length > 0 || GameUtils.IsAnyTravelBasedWorld()) return;
            FieldInfo entry = i.InteractionDefinition.GetType().GetField("OccupationEntry", kTplAll);
            if (entry == null) { PatchCounters()[kTplReg + 2]++; return; }
            OccupationNames job = ((SkillBasedCareer.ValidSkillBasedCareerEntry)entry.GetValue(i.InteractionDefinition)).Occupation;
            if (!TplTry("selfregnohall", kTplReg)) return;
            CityHall.RegisterAsSelfEmployed visit = new CityHall.RegisterAsSelfEmployed();
            visit.Actor = actor;
            visit.InstanceActor = actor;
            visit.CareerToSet = job;
            MethodInfo end = typeof(CityHall.RegisterAsSelfEmployed).GetMethod("InRabbitHole", kTplAll);
            ((TplStep)Bind(typeof(TplStep), visit, end))();  // false: the player said no
            PatchCounters()[kTplReg + 1]++;
        }

        public class TplPhoneHook
        {
            public void PhoneHook()
            {
                PhoneOrig();
                try { TplRegister((InteractionInstance)(object)this, ((InteractionInstance)(object)this).InstanceActor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplReg + 2]++; }
            }
            public void PhoneOrig() { }
        }

        public class TplComputerHook
        {
            public bool RunHook()
            {
                bool ok = RunOrig();
                try { if (ok) TplRegister((InteractionInstance)(object)this, ((InteractionInstance)(object)this).InstanceActor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplReg + 2]++; }
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        public class TplPaperHook
        {
            public bool PaperHook(bool bFromInventory)
            {
                bool ok = PaperOrig(bFromInventory);
                try { if (ok) TplRegister((InteractionInstance)(object)this, ((InteractionInstance)(object)this).InstanceActor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplReg + 2]++; }
                return ok;
            }
            public bool PaperOrig(bool bFromInventory) { return false; }
        }

        // ---- dischold ----------------------------------------------------------------------------------------------------

        // The lot belongs to the active household: its home, or a property it owns in full (the rule of containergiveback).
        static bool TplOwned(Lot lot, Household active)
        {
            if (lot == null || active == null || lot.IsWorldLot) return false;
            if (lot == active.LotHome) return true;
            PropertyData p = active.RealEstateManager == null ? null : active.RealEstateManager.FindProperty(lot);
            return p != null && p.IsFullOwner;
        }

        // EA's own move of its other containers.
        static void TplGiveBack(DataDiscStorage box, Household to)
        {
            if (box.Inventory == null || box.Inventory.NumItemsStored == 0 || to == null || to.SharedFamilyInventory == null) return;
            Sims3.Gameplay.Inventory family = to.SharedFamilyInventory.Inventory;
            if (family == null || !TplTry("dischold", kTplDisc)) return;
            int before = family.NumItemsStored, n = box.Inventory.NumItemsStored;
            box.Inventory.MoveObjectsTo(family);
            TplDone(family.NumItemsStored - before == n, kTplDisc);
        }

        public class TplDiscHook
        {
            public void DisposeHook()
            {
                try
                {
                    DataDiscStorage box = (DataDiscStorage)(object)this;
                    if (LotManager.sIsBuildBuyModeOn && TplOwned(box.GetOwnerLot() ?? box.LotCurrent, Household.ActiveHousehold)) TplGiveBack(box, Household.ActiveHousehold);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTplDisc + 2]++; }
                DisposeOrig();
            }
            public void DisposeOrig() { }
        }

        // The holder is a pocket item, so it can also be sold in live mode; EA pays the active household and then destroys it.
        public class TplSellHook
        {
            public void SellHook(int value)
            {
                DataDiscStorage box = (object)this as DataDiscStorage;
                if (box != null)
                {
                    try
                    {
                        Sim a = Sim.ActiveActor;
                        if (a != null && box.CanBeSold()) TplGiveBack(box, a.Household);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTplDisc + 2]++; }
                }
                SellOrig(value);
            }
            public void SellOrig(int value) { }
        }
    }
}
