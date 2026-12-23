using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12372. <switch>_force op run: puts an empty house of the town on the family's property list for the length of the step, puts a
    // test Sim or object on it by EA's own "current lot" field (nobody walks), asks EA's own test and prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". Everything is taken back at the end. "setup:" errors say nothing about the fix,
    // "control failed" ends the run.
    public static partial class Handlers
    {
        static void RegisterForceSecondLife()
        {
            Dispatcher.Register("secondhomeclean_force", SlffCleanCmd);
            Dispatcher.Register("secondhomecurfew_force", SlffCurfewCmd);
            Dispatcher.Register("secondhomepizza_force", SlffPizzaCmd);
            Dispatcher.Register("secondhomepets_force", SlffPetsCmd);
            Dispatcher.Register("secondhomebutler_force", SlffButlerCmd);
        }

        const BindingFlags kSlffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate int SlffTest(out string text);  // -1: as EA's bug has it, 1: right, 0: neither
        delegate void SlffBack();
        delegate Sim SlffFindFn(Sim pizzaGuy);
        delegate bool SlffTestFn<T>(Sim a, T target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        static readonly List<SlffBack> sSlffBack = new List<SlffBack>();
        static Lot sSlffHome, sSlffSecond, sSlffOther, sSlffPark;
        static PropertyData sSlffDeed;
        static readonly FieldInfo sSlffLotField = typeof(GameObject).GetField("mLotCurrent", kSlffAll);

        static object SlffCleanCmd(Args a) { RequireLive(); return SlffRun(a, "secondhomeclean", 118691, SlffClean); }
        static object SlffCurfewCmd(Args a) { RequireLive(); return SlffRun(a, "secondhomecurfew", 118694, SlffCurfew); }
        static object SlffPizzaCmd(Args a) { RequireLive(); return SlffRun(a, "secondhomepizza", 118697, SlffPizza); }
        static object SlffPetsCmd(Args a) { RequireLive(); return SlffRun(a, "secondhomepets", 118700, SlffPets); }
        static object SlffButlerCmd(Args a) { RequireLive(); return SlffRun(a, "secondhomebutler", 118703, SlffButler); }

        static object SlffRun(Args a, string sw, int slot, SlffTest test)
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = SlffUndo();
            if (a.Str("op", "run") == "undo") return r;
            bool on = ModOn(sw) == true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int v, w, f, e;
            string text;
            try
            {
                SlffLots();
                w = c[slot]; f = c[slot + 1]; e = c[slot + 2];
                v = test(out text);
                w = c[slot] - w; f = c[slot + 1] - f; e = c[slot + 2] - e;
            }
            finally { SlffUndo(); }
            string verdict = v < 0 && w > 0 && f == 0 && e == 0 ? "BROKEN" : v > 0 && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + text + "; controls ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static int SlffUndo()
        {
            int n = sSlffBack.Count;
            for (int i = n - 1; i >= 0; i--)
                try { sSlffBack[i](); } catch (Exception e) { sAsyncLog.Add("secondlife undo: " + e.Message); }
            sSlffBack.Clear();
            sSlffHome = sSlffSecond = sSlffOther = sSlffPark = null;
            return n;
        }

        // The fix keeps the answer "is it theirs" for one tick of the clock, and a whole step is one tick.
        static void SlffForget()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod("SlfForget");
                if (m != null) { m.Invoke(null, null); return; }  // ours, never hooked
            }
            throw new McpException("setup: Ts3Fixes has no SlfForget");
        }

        static void SlffControl(bool ok, string text) { if (!ok) throw new McpException("control failed: " + text); }

        static void SlffLots()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("setup: no played household with a home");
            if (sSlffLotField == null) throw new McpException("setup: no field mLotCurrent");
            sSlffHome = h.LotHome;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l == sSlffHome) continue;
                if (l.IsCommunityLot) { if (sSlffPark == null) sSlffPark = l; }
                else if (l.IsResidentialLot && l.Household != null) { if (sSlffOther == null) sSlffOther = l; }
                else if (l.IsResidentialLot && sSlffSecond == null && h.RealEstateManager.FindProperty(l) == null && SlffEmpty(l)) sSlffSecond = l;
            }
            if (sSlffSecond == null || sSlffOther == null || sSlffPark == null) throw new McpException("setup: the town needs an empty house, a neighbour and a community lot");
            sSlffDeed = new PropertyData.VacationHome(sSlffSecond, h.RealEstateManager);
            h.RealEstateManager.AddToProperties(sSlffDeed);
            sSlffBack.Add(SlffSell);
            SlffForget();
            SlffControl(Sim.ActiveActor.HouseholdOwnsResidentialLot(sSlffSecond), "EA does not see the house as owned");
        }

        static bool SlffEmpty(Lot l) { foreach (Sim x in l.GetSims()) return false; return true; }

        // out of EA's list, as a sale does; no money moves
        static void SlffSell()
        {
            if (sSlffDeed == null) return;
            PropertyData d = sSlffDeed;
            sSlffDeed = null;
            Household.ActiveHousehold.RealEstateManager.RemoveFromProperties(d);
            SlffForget();
        }

        static void SlffPut(GameObject o, Lot lot) { sSlffLotField.SetValue(o, lot); }

        // A test Sim of the played household, or of a household of its own (a guest).
        static Sim SlffMake(CASAgeGenderFlags age, bool family)
        {
            Household h = Household.ActiveHousehold;
            if (family)
            {
                int humans = 0;
                foreach (SimDescription x in h.AllSimDescriptions) if (x.IsHuman) humans++;
                if (humans > 7) throw new McpException("setup: the household has no room for a test Sim");
            }
            else
            {
                h = Household.Create(true);
                h.Name = "SecondLifeTest";
                Household mine = h;
                sSlffBack.Add(delegate { mine.Destroy(); });
            }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("setup: no Sim was made");
            d.FirstName = family ? "Family" : "Guest"; d.LastName = "SecondLifeTest";
            h.Add(d);
            sSlffBack.Add(delegate { if (d.CreatedSim != null) d.CreatedSim.Destroy(); if (d.Household != null) d.Household.Remove(d); d.Dispose(); });
            Sim s = d.Instantiate(sSlffHome.EntryPoint());
            if (s == null) throw new McpException("setup: the test Sim got no body");
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            if (s.TraitManager.HasElement(TraitNames.Neat)) s.TraitManager.RemoveElement(TraitNames.Neat);
            return s;
        }

        // ---- secondhomeclean: the delegate the order tuning uses

        static int SlffClean(out string text)
        {
            ScoringFunctionDelegate score = Sims3.Gameplay.Autonomy.Autonomy.GetScoringFunction("CleaningScoringFunction");
            if (score == null) throw new McpException("setup: the cleaning score is not in EA's list");
            Sim s = SlffMake(CASAgeGenderFlags.YoungAdult, true), guest = SlffMake(CASAgeGenderFlags.YoungAdult, false);
            GameObject thing = SlffThing<PetBowl>();
            InteractionObjectPair p = new InteractionObjectPair(PetBowl.FillBowl.FillSingleton, thing);  // the score reads only where the thing is
            SlffPut(thing, sSlffHome); float home = score(s, p);
            SlffPut(thing, sSlffPark); float park = score(s, p);
            SlffPut(thing, sSlffOther); float other = score(s, p);
            SlffPut(thing, sSlffSecond); float own = score(s, p), visitor = score(guest, p);
            SlffSell(); float sold = score(s, p);
            SlffControl(home == 1f, "home " + home);
            SlffControl(park == 0f && other == 0f && visitor == 0f && sold == 0f, "park " + park + ", neighbour " + other + ", guest " + visitor + ", sold " + sold);
            text = "cleaning score in the own second home " + own + ", at home 1, park 0, neighbour 0, a guest there 0, after the sale 0";
            return own == 0f ? -1 : own == home ? 1 : 0;
        }

        // ---- secondhomecurfew

        static int SlffCurfew(out string text)
        {
            Sim teen = SlffMake(CASAgeGenderFlags.Teen, true);
            SlffPut(teen, sSlffHome); bool home = teen.IsSupervised();
            SlffPut(teen, sSlffPark); int n = 0; foreach (Sim x in sSlffPark.GetSims()) if (x.LotHome == sSlffHome && x.SimDescription.YoungAdultOrAbove) n++;
            if (n > 0) throw new McpException("setup: an adult of the family is on the community lot");
            bool park = teen.IsSupervised();
            SlffPut(teen, sSlffSecond); bool own = teen.IsSupervised();
            SlffPut(teen, sSlffHome);
            Sim child = null;
            string kid = "not tested, no room";
            int humans = 0;
            foreach (SimDescription x in Household.ActiveHousehold.AllSimDescriptions) if (x.IsHuman) humans++;
            if (humans <= 7)
            {
                child = SlffMake(CASAgeGenderFlags.Child, true);
                SlffPut(child, sSlffSecond);
                bool c = child.IsSupervised();
                SlffControl(!c, "a child alone there counts as supervised");
                kid = "False";
                SlffPut(child, sSlffHome);
            }
            SlffPut(teen, sSlffSecond); SlffSell(); bool sold = teen.IsSupervised();
            SlffPut(teen, sSlffHome);
            SlffControl(home && !park && !sold, "home " + home + ", park " + park + ", sold " + sold);
            text = "a teen alone in the own second home is supervised " + own + ", at home True, park False, after the sale False; a child alone there " + kid;
            return own ? 1 : -1;
        }

        // ---- secondhomepizza: EA's choice of who goes to the door

        static int SlffPizza(out string text)
        {
            Sim s = SlffMake(CASAgeGenderFlags.YoungAdult, true), courier = SlffMake(CASAgeGenderFlags.YoungAdult, false);
            MethodInfo m = typeof(PizzaDeliverySituation.PizzaDelivery_RouteToFrontDoor).GetMethod("FindSimForPizza", kSlffAll);
            if (m == null) throw new McpException("setup: no FindSimForPizza");
            SlffFindFn find = (SlffFindFn)Delegate.CreateDelegate(typeof(SlffFindFn), new PizzaDeliverySituation.PizzaDelivery_RouteToFrontDoor(), m);  // bind-ok: a private method with a body
            SlffPut(s, sSlffHome); SlffPut(courier, sSlffHome); Sim home = find(courier);
            SlffPut(courier, sSlffSecond); Sim nobody = find(courier);
            SlffPut(s, sSlffSecond); Sim own = find(courier);
            SlffPut(courier, sSlffOther); SlffPut(s, sSlffOther); Sim other = find(courier);
            SlffPut(courier, sSlffSecond); SlffPut(s, sSlffSecond); SlffSell(); Sim sold = find(courier);
            SlffPut(s, sSlffHome);
            SlffControl(home != null, "nobody opens at home");
            SlffControl(nobody == null && other != s && sold == null, "nobody there " + (nobody == null) + ", at the neighbour's not ours " + (other != s) + ", after the sale nobody " + (sold == null));
            text = "goes to the door of the own second home: " + (own == null ? "nobody" : own == s ? "the Sim who is there" : "another Sim") + "; at home somebody, with the family away nobody, at the neighbour's not ours, after the sale nobody";
            return own == null ? -1 : own == s ? 1 : 0;
        }

        // ---- secondhomepets: the Tests free will asks

        static T SlffThing<T>() where T : GameObject
        {
            string word = typeof(T) == typeof(PetBowl) ? "bowl" : typeof(T) == typeof(WaterTrough) ? "trough" : "stall";
            foreach (BuildBuyProduct p in Catalog())
            {
                if (p.ObjectInstanceName == null || p.ObjectInstanceName.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                T o = g as T;
                if (o != null && !(o is BoxStall && ((BoxStall)(object)o).IsSelfCleaning)) { sSlffBack.Add(delegate { if (!o.HasBeenDestroyed) o.Destroy(); }); return o; }
                if (g != null) g.Destroy();
            }
            throw new McpException("setup: no " + typeof(T).Name + " in the catalogue (Pets is needed)");
        }

        static SlffTestFn<T> SlffOrder<T>(string order, string singleton)
        {
            Type t = typeof(T).GetNestedType(order, kSlffAll);
            FieldInfo f = t == null ? null : t.GetField(singleton, kSlffAll);
            object def = f == null ? null : f.GetValue(null);
            MethodInfo m = def == null ? null : def.GetType().GetMethod("Test", kSlffAll | BindingFlags.DeclaredOnly);
            if (m == null) throw new McpException("setup: no Test of " + typeof(T).Name + "." + order);
            return (SlffTestFn<T>)Delegate.CreateDelegate(typeof(SlffTestFn<T>), def, m);  // bind-ok: a protected method with a body
        }

        static FieldInfo SlffField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kSlffAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static bool SlffAsk<T>(SlffTestFn<T> test, Sim s, T o, Lot lot, FieldInfo amount, int n) where T : GameObject
        {
            GreyedOutTooltipCallback tip = null;
            SlffPut(o, lot);
            amount.SetValue(o, n);
            return test(s, o, true, ref tip);
        }

        static int SlffPets(out string text)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("setup: Pets is not installed");
            Sim s = SlffMake(CASAgeGenderFlags.YoungAdult, true), guest = SlffMake(CASAgeGenderFlags.YoungAdult, false);
            PetBowl bowl = SlffThing<PetBowl>(); WaterTrough trough = SlffThing<WaterTrough>(); BoxStall stall = SlffThing<BoxStall>();
            SlffTestFn<PetBowl> fill = SlffOrder<PetBowl>("FillBowl", "FillSingleton");
            SlffTestFn<WaterTrough> water = SlffOrder<WaterTrough>("FillWater", "Singleton");
            SlffTestFn<BoxStall> muck = SlffOrder<BoxStall>("Clean", "Singleton");
            FieldInfo food = SlffField(typeof(PetBowl), "mFoodUnits"), drinks = SlffField(typeof(WaterTrough), "mDrinksLeft"), dirt = SlffField(typeof(BoxStall), "mPeeCountNormal");
            int bl = (int)SlffField(typeof(PetBowl), "kMinFoodUnitsForAutonomousFill").GetValue(null), tl = (int)SlffField(typeof(WaterTrough), "kDrinkCountLevelForAutonomousFill").GetValue(null),
                sl = (int)SlffField(typeof(BoxStall), "kPointsBeforeAutonomousClean").GetValue(null);

            SlffControl(SlffAsk(fill, s, bowl, sSlffHome, food, 0) && !SlffAsk(fill, s, bowl, sSlffHome, food, bl + 1), "bowl at home");
            SlffControl(SlffAsk(water, s, trough, sSlffHome, drinks, tl) && !SlffAsk(water, s, trough, sSlffHome, drinks, tl + 1), "trough at home");
            SlffControl(SlffAsk(muck, s, stall, sSlffHome, dirt, sl) && !SlffAsk(muck, s, stall, sSlffHome, dirt, sl - 1), "stall at home");
            SlffControl(!SlffAsk(fill, s, bowl, sSlffOther, food, 0) && !SlffAsk(muck, s, stall, sSlffOther, dirt, sl) && !SlffAsk(muck, s, stall, sSlffPark, dirt, sl), "bowl or stall away from home");
            SlffControl(!SlffAsk(fill, guest, bowl, sSlffSecond, food, 0) && !SlffAsk(muck, guest, stall, sSlffSecond, dirt, sl), "a guest looks after them");
            SlffControl(!SlffAsk(fill, s, bowl, sSlffSecond, food, bl + 1) && !SlffAsk(muck, s, stall, sSlffSecond, dirt, sl - 1) && SlffAsk(water, s, trough, sSlffSecond, drinks, tl), "the limits in the second home");

            bool b = SlffAsk(fill, s, bowl, sSlffSecond, food, 0), t = SlffAsk(water, s, trough, sSlffSecond, drinks, tl + 1), c = SlffAsk(muck, s, stall, sSlffSecond, dirt, sl);
            SlffSell();
            SlffControl(!SlffAsk(fill, s, bowl, sSlffSecond, food, 0) && !SlffAsk(muck, s, stall, sSlffSecond, dirt, sl), "after the sale");
            text = "by free will in the own second home: empty bowl filled " + b + ", trough that is not low filled " + t + ", dirty stall cleaned " + c + "; at home True, False, True; a guest and after the sale not";
            return !b && t && !c ? -1 : b && !t && c ? 1 : 0;
        }

        // ---- secondhomebutler: the answer the phone's list is built with

        static int SlffButler(out string text)
        {
            Butler b = Butler.Instance;
            if (b == null) throw new McpException("setup: no butler service (Late Night is needed)");
            if (GameUtils.GetCurrentWorldType() == WorldType.Vacation) throw new McpException("setup: no butler in a vacation world");
            if (b.IsServiceRequested(sSlffSecond) || b.IsAnySimAssignedToLot(sSlffSecond)) throw new McpException("setup: a butler is already on order there");
            bool home = b.CanRequestServiceFromPhone(sSlffHome), other = b.CanRequestServiceFromPhone(sSlffOther), own = b.CanRequestServiceFromPhone(sSlffSecond);
            // on order: he must stay on the list, or he could not be sent away. Taken back in the same tick, nobody sets out.
            bool ordered;
            b.MakeServiceRequest(sSlffSecond, true, Sim.ActiveActor.ObjectId);
            try { ordered = b.IsServiceRequested(sSlffSecond) && b.CanRequestServiceFromPhone(sSlffSecond); } finally { b.ClearServiceForLot(sSlffSecond); }
            SlffSell(); bool sold = b.CanRequestServiceFromPhone(sSlffSecond);
            SlffControl(home && other && ordered && sold, "home " + home + ", neighbour " + other + ", on order " + ordered + ", sold " + sold);
            text = "a butler is offered for the own second home " + own + ", at home True, when he is on order there True, after the sale True";
            return own ? -1 : 1;
        }
    }
}
