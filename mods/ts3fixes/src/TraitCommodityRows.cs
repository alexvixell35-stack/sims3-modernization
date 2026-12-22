using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petloverdraw / culturedraw (tunings kPetLoverDraw / kCultureDraw, both ON by default, restore EA intent; docs/2907).
    //
    // [verified, decompiled TraitManager.ParseTraitData / Trait ctor / TraitManager.AddElement / Motives.CreateMotives; trait XML, motive
    // XML and ITUN read] A trait's autonomy draw is its motive: Trait.Commodity (the row's CommodityName) is the only input of the trait
    // motive (AddElement -> Motives.CreateMotive, AddDesires at instantiation), and the ITUN outputs of that commodity score nothing
    // without it. Five rows have no CommodityName although EA built the rest of the chain:
    //   petloverdraw: AnimalLover, CatPerson, DogPerson -> TraitAnimalLover / TraitCatPerson / TraitDogPerson: CommodityKind values in
    //     CommodityLists.AllMotives, motive tuning in the Motives XML, and 7 / 8 / 5 ITUN advertisers (MinorPet.PlayWith, Sim.Awwww,
    //     WatchWildHorse, BrushPet, CatToy.Nudge, WatchCatJungleGym, PraiseFor / ScoldFor, PlayFetch ...).
    //   culturedraw: CultureEgypt, CultureFrance (World Adventures locals) -> TraitEgyptianCulture (Sandbox PlayOn / HangOutOn,
    //     PlayInSand) and TraitFrenchCulture (BarAdvanced.OrderDrink), same shape. TraitAsianCulture has tuning but no advertiser: left out.
    // Fix: at app startup (and again at each world load) the dictionary master of each row (GetTraitFromDictionary returns a clone, so the
    // write goes to the TraitManager dictionary's own entry) gets the commodity, and Trait's commodity <-> trait maps get the pair, as EA's
    // ctor does for a filled row; only when the motive tuning exists. Trait copies Sims already hold (households' SimDescriptions) get it
    // too, and instantiated Sims with the trait get EA's motive (Motives.CreateMotive). No EA value changes: the commodity and its tuning
    // are EA's. With a switch turned off at runtime the rows this fix set go back to EA's empty commodity (the repro reads both arms).
    // All Sims (an EA bug fix; no teleport, fake or save change: the commodity is non-persisted trait data, the motive is EA's).
    //
    // Counters: petloverdraw [30610] rows set, [30611] Sims given the motive, [30612] would (switch off: rows left or put back empty), [30613] errors;
    // culturedraw [30614] rows set, [30615] Sims given the motive, [30616] would, [30617] errors. Check: TraitCommodityRowsChecks.cs.
    public static partial class Fixes
    {
        const int kTcrPetRows = 30610, kTcrPetSims = 30611, kTcrPetWould = 30612, kTcrPetErrors = 30613;
        const int kTcrCulRows = 30614, kTcrCulSims = 30615, kTcrCulWould = 30616, kTcrCulErrors = 30617;

        // row trait, its EA commodity, switch, base counter slot
        internal struct TcrRow { public TraitNames Trait; public CommodityKind Kind; public string Switch; public int Slot; }
        internal static readonly TcrRow[] kTcrRows = {
            new TcrRow { Trait = TraitNames.AnimalLover, Kind = CommodityKind.TraitAnimalLover, Switch = "petloverdraw", Slot = kTcrPetRows },
            new TcrRow { Trait = TraitNames.CatPerson, Kind = CommodityKind.TraitCatPerson, Switch = "petloverdraw", Slot = kTcrPetRows },
            new TcrRow { Trait = TraitNames.DogPerson, Kind = CommodityKind.TraitDogPerson, Switch = "petloverdraw", Slot = kTcrPetRows },
            new TcrRow { Trait = TraitNames.CultureEgypt, Kind = CommodityKind.TraitEgyptianCulture, Switch = "culturedraw", Slot = kTcrCulRows },
            new TcrRow { Trait = TraitNames.CultureFrance, Kind = CommodityKind.TraitFrenchCulture, Switch = "culturedraw", Slot = kTcrCulRows },
        };

        static readonly FieldInfo sTcrData = typeof(Trait).GetField("mNonPersistableData", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sTcrT2C = typeof(Trait).GetField("sTraitToCommodity", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sTcrC2T = typeof(Trait).GetField("sCommodityToTrait", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly Dictionary<TraitNames, bool> sTcrSetByUs = new Dictionary<TraitNames, bool>();
        static bool sTcrInstalled;

        static void ApplyTraitCommodityRows()
        {
            if (!ShortcutOn("petloverdraw") && !ShortcutOn("culturedraw")) return;
            if (sTcrData == null || sTcrT2C == null || sTcrC2T == null) { AppliedLog().Add("petloverdraw/culturedraw: Trait data or commodity maps not found, not applied"); return; }
            sTcrInstalled = true;
            TraitCommodityRowsSync();
            TraitCommodityRowsSweep();
            World.OnWorldLoadFinishedEventHandler += delegate { try { TraitCommodityRowsSync(); TraitCommodityRowsSweep(); } catch (Exception) { } };
        }

        // Pure (also used by the check): what to do with a row. 1 = set the commodity, -1 = restore EA's empty one, 2 = would (off, empty),
        // 0 = nothing (tuning missing, row filled by EA or by another mod, or already in the wanted state).
        internal static int TcrAction(bool on, bool hasTuning, CommodityKind current, CommodityKind wanted, bool setByUs)
        {
            if (!hasTuning) return 0;
            if (on) return current == CommodityKind.None ? 1 : 0;
            if (current == wanted && setByUs) return -1;
            return current == CommodityKind.None ? 2 : 0;
        }

        internal static Trait TcrMaster(TraitNames guid)
        {
            foreach (Trait t in TraitManager.GetDictionaryTraits) if (t != null && t.Guid == guid) return t;
            return null;
        }

        // Writes the commodity into a Trait object's own data (the struct is boxed, changed and stored back).
        static void TcrSetKind(Trait t, CommodityKind kind)
        {
            object data = sTcrData.GetValue(t);
            FieldInfo f = data.GetType().GetField("mCommodityKind", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            f.SetValue(data, kind);
            sTcrData.SetValue(t, data);
        }

        // The dictionary masters follow the runtime switches (also called by the forced repro). Returns rows changed.
        public static int TraitCommodityRowsSync()
        {
            if (!sTcrInstalled) return 0;
            int[] c = PatchCounters();
            int changed = 0;
            IDictionary t2c = sTcrT2C.GetValue(null) as IDictionary, c2t = sTcrC2T.GetValue(null) as IDictionary;
            foreach (TcrRow r in kTcrRows)
            {
                try
                {
                    Trait m = TcrMaster(r.Trait);
                    if (m == null) continue; // pack not installed
                    bool mine = sTcrSetByUs.ContainsKey(r.Trait);
                    int act = TcrAction(ShortcutOn(r.Switch), MotiveTuning.GetTuning(r.Kind) != null, m.Commodity, r.Kind, mine);
                    if (act == 1)
                    {
                        TcrSetKind(m, r.Kind);
                        if (t2c != null) t2c[(int)r.Trait] = r.Kind;
                        if (c2t != null && !c2t.Contains((int)r.Kind)) c2t[(int)r.Kind] = r.Trait;
                        sTcrSetByUs[r.Trait] = true;
                        c[r.Slot]++; changed++;
                    }
                    else if (act == -1)
                    {
                        TcrSetKind(m, CommodityKind.None);
                        if (t2c != null) t2c.Remove((int)r.Trait);
                        if (c2t != null && c2t.Contains((int)r.Kind) && (TraitNames)c2t[(int)r.Kind] == r.Trait) c2t.Remove((int)r.Kind);
                        sTcrSetByUs.Remove(r.Trait);
                        c[r.Slot + 2]++; changed++; // switch turned off: EA's empty row again, counted as would
                    }
                    else if (act == 2) c[r.Slot + 2]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[r.Slot + 3]++; }
            }
            return changed;
        }

        // Trait copies already held by household Sims get the commodity; instantiated Sims get EA's motive.
        public static int TraitCommodityRowsSweep()
        {
            if (!sTcrInstalled || Household.sHouseholdList == null) return 0;
            int[] c = PatchCounters();
            int given = 0;
            List<SimDescription> descs = new List<SimDescription>();
            foreach (Household h in new List<Household>(Household.sHouseholdList))
                if (h != null && h.AllSimDescriptions != null) descs.AddRange(h.AllSimDescriptions);
            foreach (SimDescription d in descs)
            {
                if (d == null || d.TraitManager == null) continue;
                foreach (TcrRow r in kTcrRows)
                {
                    if (!sTcrSetByUs.ContainsKey(r.Trait) || !ShortcutOn(r.Switch)) continue;
                    try
                    {
                        Trait copy = d.TraitManager.GetElement((ulong)r.Trait);
                        if (copy == null) continue;
                        if (copy.Commodity == CommodityKind.None) TcrSetKind(copy, r.Kind);
                        if (TcrGiveMotive(d.CreatedSim, r.Kind)) { c[r.Slot + 1]++; given++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[r.Slot + 3]++; }
                }
            }
            return given;
        }

        // EA's motive for an instantiated Sim that lacks it (per-Sim tunings refreshed first, as EA's OnTraitAddition does).
        static bool TcrGiveMotive(Sim sim, CommodityKind kind)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.Autonomy == null || sim.Motives == null || sim.Motives.HasMotive(kind)) return false;
            if (sim.GetMotiveTuning(kind) == null) sim.UpdateMotiveTunings();
            sim.Motives.CreateMotive(kind);
            return sim.Motives.HasMotive(kind);
        }
    }
}
