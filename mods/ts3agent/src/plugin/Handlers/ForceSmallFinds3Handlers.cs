using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12333, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds3()
        {
            Dispatcher.Register("nectarracksale_force", SfqfNectarRack);
            Dispatcher.Register("altarelixir_force", SfqfAltar);
            Dispatcher.Register("golfmood_force", SfqfGolf);
            Dispatcher.Register("artvalue_force", SfqfArt);
            Dispatcher.Register("harvestbest_force", SfqfHarvest);
        }

        const BindingFlags kSfqfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SfqfCond();
        delegate bool SfqfWant(Sim s);
        delegate void SfqfBack();
        static IEnumerator<string> sSfqfRun;
        static string sSfqfSwitch, sSfqfState, sSfqfError, sSfqfWhat;
        static bool sSfqfDone, sSfqfBug, sSfqfGood;
        static int[] sSfqfBase;
        static int sSfqfWould, sSfqfFixed;
        static readonly List<SfqfBack> sSfqfBack = new List<SfqfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSfqfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SfqfNectarRack(Args a)
        {
            RequireLive();
            return SfqfOp(a, "nectarracksale");
        }

        static object SfqfAltar(Args a)
        {
            RequireLive();
            return SfqfOp(a, "altarelixir");
        }

        static object SfqfGolf(Args a)
        {
            RequireLive();
            return SfqfOp(a, "golfmood");
        }

        static object SfqfArt(Args a)
        {
            RequireLive();
            return SfqfOp(a, "artvalue");
        }

        static object SfqfHarvest(Args a)
        {
            RequireLive();
            return SfqfOp(a, "harvestbest");
        }

        static object SfqfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SfqfUndo(); return r; }
            if (op == "start")
            {
                SfqfUndo();
                sSfqfSwitch = sw;
                sSfqfRun = SfqfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSfqfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSfqfRun != null)
                {
                    try
                    {
                        if (sSfqfRun.MoveNext()) sSfqfState = sSfqfRun.Current;
                        else { sSfqfRun = null; sSfqfDone = true; sSfqfState = "done"; }
                    }
                    catch (Exception e) { sSfqfRun = null; sSfqfError = sSfqfState + ": " + e.Message; }
                }
                r["done"] = sSfqfDone; r["state"] = sSfqfState;
                if (sSfqfError != null) r["error"] = sSfqfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSfqfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSfqfError ?? sSfqfState));
            string verdict = sSfqfBug && !sSfqfGood && sSfqfWould > 0 && sSfqfFixed == 0 ? "BROKEN" : sSfqfGood && !sSfqfBug && sSfqfFixed > 0 && sSfqfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSfqfWhat + "; controls ok; would " + sSfqfWould + ", fixed " + sSfqfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SfqfRunOf(string sw)
        {
            switch (sw)
            {
                case "nectarracksale": return SfqfRackRun();
                case "altarelixir": return SfqfAltarRun();
                case "golfmood": return SfqfGolfRun();
                case "artvalue": return SfqfArtRun();
                default: return SfqfHarvestRun();
            }
        }

        static int SfqfUndo()
        {
            int n = sSfqfBack.Count;
            sSfqfRun = null; sSfqfSwitch = null; sSfqfState = null; sSfqfError = null; sSfqfWhat = null; sSfqfBase = null;
            sSfqfDone = sSfqfBug = sSfqfGood = false; sSfqfWould = sSfqfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSfqfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds 3 undo: " + e.Message); }
            sSfqfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SfqfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117355) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SfqfMark() { sSfqfBase = (int[])SfqfCounters().Clone(); }

        static int SfqfMoved(int which)
        {
            string sw = sSfqfSwitch;
            int slot = (sw == "nectarracksale" ? 117341 : sw == "altarelixir" ? 117344 : sw == "golfmood" ? 117347 : sw == "artvalue" ? 117350 : 117353) + which;
            return SfqfCounters()[slot] - sSfqfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SfqfTake()
        {
            sSfqfWould = SfqfMoved(0); sSfqfFixed = SfqfMoved(1);
            if (SfqfMoved(2) != 0) throw new McpException("errors counted: " + SfqfMoved(2));
        }

        static void SfqfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SfqfMoved(0) != 0 || SfqfMoved(1) != 0 || SfqfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SfqfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object SfqfGet(object o, Type t, string f) { return t.GetField(f, kSfqfAll).GetValue(o); }

        static IEnumerable<string> SfqfUntil(string what, float minutes, SfqfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance SfqfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SfqfPick(SfqfWant want)
        {
            if (sSfqfPicked.Count == 0) sSfqfBack.Add(delegate { sSfqfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSfqfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSfqfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSfqfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void SfqfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("setup: no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void SfqfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // The Sim the player leads.
        static Sim SfqfMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.Household == null || me.LotHome == null) throw new McpException("setup: no selected Sim with a home");
            return me;
        }

        // ---- nectarracksale ------------------------------------------------------------------------------------------------

        // One of the rack's three orders of the build and buy mode, run at once as from the menu there.
        static void SfqfRackOrder(NectarRack rack, Sim me, string order)
        {
            InteractionDefinition def = (InteractionDefinition)SfqfGet(null, typeof(NectarRack).GetNestedType(order, kSfqfAll), "Singleton");
            Simulator.AddObject(new ImmediateInteractionTask(me, def.CreateInstance(rack, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)));
        }

        static IEnumerable<string> SfqfRackRun()
        {
            Sim me = SfqfMe();
            NectarRack rack = null;
            foreach (NectarRack r in Sims3.Gameplay.Queries.GetObjects<NectarRack>()) if (r.LotCurrent == me.LotHome && r.InWorld && r.Inventory != null && r.Inventory.NumItemsStored == 0 && !r.Buyable && !r.Tasteable) rack = r;
            if (rack == null) throw new McpException("setup: no empty nectar rack at the selected Sim's home (the repro's buy_object step buys one)");
            Inventory family = me.Household.SharedFamilyInventory.Inventory;
            sSfqfBack.Add(delegate { if (!rack.HasBeenDestroyed) { rack.Buyable = false; rack.Tasteable = false; rack.Inventory.DestroyItems(); rack.UpdateVisualState(); } });

            // control: an empty rack for sale, then for tasting: EA's first bottles make room for new ones, none reaches the family
            int had = family.NumItemsStored;
            SfqfMark();
            SfqfRackOrder(rack, me, "MakeBuyable");
            foreach (string w in SfqfUntil("an empty rack is set for sale", 30f, delegate { return rack.Buyable; })) yield return w;
            foreach (string w in SfqfRest("EA fills the rack", 2)) yield return w;
            int shop = rack.Inventory.NumItemsStored;
            SfqfRackOrder(rack, me, "MakeTasteable");
            foreach (string w in SfqfUntil("the rack for sale is set for tasting", 30f, delegate { return rack.Tasteable; })) yield return w;
            foreach (string w in SfqfRest("EA fills the rack again", 2)) yield return w;
            SfqfControl("empty rack for sale, then for tasting: the family inventory went from " + had + " to " + family.NumItemsStored, family.NumItemsStored == had && !rack.Buyable);

            SfqfRackOrder(rack, me, "MakeNormal");
            foreach (string w in SfqfUntil("the rack is normal again", 30f, delegate { return !rack.Buyable && !rack.Tasteable; })) yield return w;
            rack.Inventory.DestroyItems();
            List<NectarBottle> own = new List<NectarBottle>();
            sSfqfBack.Add(delegate { foreach (NectarBottle b in own) SfqfDestroy(b); });
            for (int i = 0; i < 3; i++)
            {
                NectarBottle b = GlobalFunctions.CreateObjectOutOfWorld("NectarBottle", ProductVersion.EP1, null, new NectarBottleObjectInitParams(0u, "Test nectar", new List<NectarMaker.IngredientNameCount>(), "Gameplay/Objects/HobbiesSkills/NectarMaker:Weeks", 1, 50f, 50f, me.SimDescription, false)) as NectarBottle;
                if (b == null) throw new McpException("setup: no nectar bottle (expansion pack not installed)");
                own.Add(b);
                if (!rack.Inventory.TryToAdd(b)) throw new McpException("setup: the rack took only " + i + " bottles");
            }
            had = family.NumItemsStored;
            SfqfMark();
            SfqfRackOrder(rack, me, "MakeBuyable");
            foreach (string w in SfqfUntil("a rack with three bottles of the Sim is set for sale", 30f, delegate { return rack.Buyable; })) yield return w;
            foreach (string w in SfqfRest("EA fills the rack", 2)) yield return w;
            SfqfTake();
            int gone = own.FindAll(delegate (NectarBottle b) { return b.HasBeenDestroyed; }).Count, kept = own.FindAll(delegate (NectarBottle b) { return !b.HasBeenDestroyed && family.Contains(b) && !rack.Inventory.Contains(b); }).Count;
            int more = family.NumItemsStored - had;
            sSfqfBug = gone == 3 && more == 0;
            sSfqfGood = kept == 3 && gone == 0 && more == 3;
            sSfqfWhat = "three bottles of the Sim in the rack: destroyed " + gone + ", in the family inventory " + kept + " (its count " + (more < 0 ? "" : "+") + more + "), the rack is for sale with " + rack.Inventory.NumItemsStored + " bottles of EA (as an empty one: " + shop + ")";
        }

        // ---- altarelixir ---------------------------------------------------------------------------------------------------

        static float SfqfEnergyFactor(InteractionInstance sleep)
        {
            foreach (CommodityChange c in (List<CommodityChange>)SfqfGet(sleep, typeof(InteractionInstance), "mActiveCommodityChanges")) if (c.Commodity == CommodityKind.Energy) return c.mMultiplier;
            return 0f;
        }

        static InteractionInstance SfqfAltarSleep(Altar altar, Sim s)
        {
            Type sleep = typeof(Altar).GetNestedType("Sleep", kSfqfAll);
            s.Motives.SetValue(CommodityKind.Energy, -50f);
            return SfqfOrder((InteractionDefinition)SfqfGet(null, sleep, "Singleton"), altar, s);
        }

        static bool SfqfAwake(Sim s, InteractionInstance sleep) { return !s.IsSleeping && s.CurrentInteraction != sleep; }

        static bool SfqfEnergyRuns(InteractionInstance sleep) { return ((IList)SfqfGet(sleep, typeof(InteractionInstance), "mActiveCommodityUpdates")).Contains(CommodityKind.Energy); }

        static IEnumerable<string> SfqfAltarRun()
        {
            Altar altar = null;
            foreach (Altar x in Sims3.Gameplay.Queries.GetObjects<Altar>()) if (x.InWorld && !x.InUse) altar = x;
            if (altar == null) throw new McpException("setup: no free altar bed (the repro's buy_object step buys one)");
            Sim s = SfqfPick(delegate (Sim x) { return !x.OccultManager.HasAnyOccultType() && !x.BuffManager.HasElement(BuffNames.TurboSleep) && !x.BuffManager.HasElement(BuffNames.HerbLavender); });
            if (!s.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) throw new McpException("setup: the game refused to make a vampire");
            sSfqfBack.Add(delegate { if (!s.HasBeenDestroyed) { s.BuffManager.RemoveElement(BuffNames.TurboSleep); s.OccultManager.RemoveOccultType(OccultTypes.Vampire); } });
            SfqfStand(s, altar, 3f);
            s.GreetSimOnLot(altar.LotCurrent);

            // control: no elixir
            SfqfMark();
            InteractionInstance sleep = SfqfAltarSleep(altar, s);
            foreach (string w in SfqfUntil("the vampire goes to sleep without the elixir", 90f, delegate { return s.IsSleeping && s.CurrentInteraction == sleep; })) yield return w;
            float plain = SfqfEnergyFactor(sleep), from = s.Motives.GetValue(CommodityKind.Energy);
            DateAndTime t = SimClock.CurrentTime();
            foreach (string w in SfqfUntil("sleep without the elixir", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, t) >= 20f; })) yield return w;
            float won = s.Motives.GetValue(CommodityKind.Energy) - from;
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfqfUntil("the vampire gets up", 60f, delegate { return SfqfAwake(s, sleep); })) yield return w;
            SfqfControl("sleep without the elixir: energy x" + plain, plain > 0f);

            s.BuffManager.AddElement(BuffNames.TurboSleep, Origin.FromChemistryPotion);
            if (!s.BuffManager.HasElement(BuffNames.TurboSleep)) throw new McpException("setup: the Sim does not get the elixir's moodlet");
            sleep = SfqfAltarSleep(altar, s);
            foreach (string w in SfqfUntil("the vampire goes to sleep with the elixir", 90f, delegate { return s.IsSleeping && s.CurrentInteraction == sleep; })) yield return w;
            float with = SfqfEnergyFactor(sleep), from2 = s.Motives.GetValue(CommodityKind.Energy);
            DateAndTime t2 = SimClock.CurrentTime();
            foreach (string w in SfqfUntil("sleep with the elixir", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, t2) >= 20f; })) yield return w;
            float won2 = s.Motives.GetValue(CommodityKind.Energy) - from2, still = SfqfEnergyFactor(sleep);
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfqfUntil("the vampire gets up again", 60f, delegate { return SfqfAwake(s, sleep); })) yield return w;
            foreach (string w in SfqfRest("the order ends", 2)) yield return w;
            SfqfTake();
            if (SfqfEnergyRuns(sleep)) throw new McpException("control failed: the energy gain goes on after the cancelled sleep");
            if (sSfqfWould + sSfqfFixed > 1) throw new McpException("control failed: counted " + (sSfqfWould + sSfqfFixed) + " times for one sleep");
            float factor = SleepingElixirPotion.kSleepPotionEnergyGainMultiplier;
            sSfqfBug = Math.Abs(with - plain) < 0.01f;
            sSfqfGood = Math.Abs(with - plain * factor) < 0.01f && Math.Abs(still - with) < 0.01f;
            sSfqfWhat = "energy in the altar bed x" + plain + " without the elixir, x" + with + " with it (the elixir's factor is " + factor + "); won in 20 minutes " + Math.Round(won, 1) + " and " + Math.Round(won2, 1) + "; ended with the cancelled sleep";
        }

        // ---- golfmood ------------------------------------------------------------------------------------------------------

        static IEnumerable<string> SfqfGolfRun()
        {
            GolfingSkill.GolfSkillData[] rows = GolfingSkill.mGolfData;
            if (rows == null || rows.Length < 11) throw new McpException("setup: no golf table (expansion pack not installed)");
            int[] moods = { -100, 0, 50, 100 }, levels = { 0, 5, 10 };
            SfqfMark();
            uint miss = 0;
            foreach (int m in moods) miss += rows[0].GetShotDistance(GolfingSkill.GolfShotQuality.Miss, m, false, false, false);
            uint top = rows[10].GetShotDistance(GolfingSkill.GolfShotQuality.Normal, 100, false, false, false);
            SfqfControl("a miss flies " + miss + ", a best player in the best mood " + top, miss == 0 && top >= rows[10].DistanceRandomMin + rows[10].DistanceMoodPositive);
            yield return "misses";
            bool ea = true, step = true;
            string text = "";
            foreach (int level in levels)
            {
                GolfingSkill.GolfSkillData r = rows[level];
                int low = r.DistanceMoodNegative, high = r.DistanceMoodPositive;
                text += (text.Length == 0 ? "" : "; ") + "level " + level + ":";
                foreach (int m in moods)
                {
                    uint least = uint.MaxValue;
                    for (int i = 0; i < 3000; i++) least = Math.Min(least, r.GetShotDistance(GolfingSkill.GolfShotQuality.Normal, m, false, false, false));
                    int more = (int)least - r.DistanceRandomMin;
                    text += " mood " + m + " " + more;
                    ea &= more == (m == 100 ? high - low - low : -low);  // whole numbers: nothing below mood 100, and the low value taken away
                    step &= more == low + (m + 100) * (high - low) / 200;
                    yield return "shots of level " + level;
                }
            }
            SfqfTake();
            sSfqfBug = ea; sSfqfGood = step;
            sSfqfWhat = "yards the mood adds, " + text;
        }

        // ---- artvalue ------------------------------------------------------------------------------------------------------

        // The largest change of 1500 days, each from the same value.
        static int SfqfArtDays(GameObject art, FieldInfo modifier)
        {
            int most = 0;
            for (int i = 0; i < 1500; i++)
            {
                modifier.SetValue(art, 0);
                art.AppreciateDepreciateDailyUpdate();
                most = Math.Max(most, Math.Abs((int)modifier.GetValue(art)));
            }
            return most;
        }

        static IEnumerable<string> SfqfArtRun()
        {
            // a painting of the base game's catalogue, by its key in the game's packages; it stays out of the world and is gone after undo
            AbstractArtObject art = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x6E7uL, 0x319E4F1Du, 0u)) as AbstractArtObject;
            if (art == null) throw new McpException("setup: the game makes no painting of the catalogue");
            sSfqfBack.Add(delegate { if (!art.HasBeenDestroyed) art.Destroy(); });
            if (art.SculptureComponent != null || art is IHasCustomPrice || art.GetType().GetMethod("AppreciateDepreciateDailyUpdate", Type.EmptyTypes).DeclaringType != typeof(AbstractArtObject))
                throw new McpException("setup: EA counts the value of this painting in another way");
            FieldInfo price = typeof(GameObject).GetField("mPurchasedPrice", kSfqfAll), modifier = typeof(GameObject).GetField("mValueModifier", kSfqfAll), least = typeof(GameObject).GetField("mMinValueModifier", kSfqfAll);
            least.SetValue(art, -100000);
            int low = (int)SfqfGet(null, typeof(AbstractArtObject), "kLowValueMaximumDailyChange"), medium = (int)SfqfGet(null, typeof(AbstractArtObject), "kMediumValueMaximumDailyChange"), high = (int)SfqfGet(null, typeof(AbstractArtObject), "kHighValueMaximumDailyChange");

            SfqfMark();
            price.SetValue(art, 20);
            int cheap = SfqfArtDays(art, modifier);
            yield return "art for 20";
            price.SetValue(art, 500);
            int fair = SfqfArtDays(art, modifier);
            SfqfControl("art for 20 changed by up to " + cheap + ", for 500 by up to " + fair, cheap <= low && fair > low && fair <= medium);
            yield return "art for 500";
            SfqfMark();
            price.SetValue(art, 5000);
            int dear = SfqfArtDays(art, modifier);
            SfqfTake();
            if ((int)SfqfGet(null, typeof(AbstractArtObject), "kMediumValueMaximumDailyChange") != medium) throw new McpException("control failed: EA's step for medium value was not put back");
            sSfqfBug = dear <= medium;
            sSfqfGood = dear > medium && dear <= high;
            sSfqfWhat = "SIMULATED, largest change of a day in 1500: " + art.GetType().Name + " for 20 " + cheap + " (EA's step " + low + "), for 500 " + fair + " (" + medium + "), for 5000 " + dear + " (" + high + ")";
        }

        // ---- harvestbest ---------------------------------------------------------------------------------------------------

        static IEnumerable<string> SfqfHarvestRun()
        {
            IngredientData apple;
            if (!IngredientData.NameToDataMap.TryGetValue("Apple", out apple)) throw new McpException("setup: no apple in the ingredient table");
            Sim s = SfqfPick(delegate (Sim x) { return !x.SkillManager.HasElement(SkillNames.Collecting); });
            s.SkillManager.AddElement(SkillNames.Collecting);
            sSfqfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.Collecting); });
            Collecting c = s.SkillManager.GetElement(SkillNames.Collecting) as Collecting;
            IDictionary all = c == null ? null : SfqfGet(c, typeof(Collecting), "mHarvestData") as IDictionary;
            if (all == null) throw new McpException("setup: no record of harvested things");

            SfqfMark();
            int nice = SfqfHarvestOne(c, all, apple, Quality.Nice), perfect = SfqfHarvestOne(c, all, apple, Quality.Perfect);
            SfqfControl("a better harvest is written down: " + (Quality)nice + ", then " + (Quality)perfect, nice == (int)Quality.Nice && perfect == (int)Quality.Perfect);
            yield return "a nice and a perfect apple";
            SfqfMark();
            int last = SfqfHarvestOne(c, all, apple, Quality.Neutral);
            SfqfTake();
            sSfqfBug = last == (int)Quality.Neutral;
            sSfqfGood = last == (int)Quality.Perfect;
            sSfqfWhat = "best quality grown after a perfect and then a normal apple: " + (Quality)last;
        }

        // One harvested thing, by the call of EA's harvest order. Returns the quality in the record.
        static int SfqfHarvestOne(Collecting c, IDictionary all, IngredientData data, Quality q)
        {
            Ingredient i = Ingredient.Create(data, q, false, Sims3.Gameplay.Objects.Gardening.PlayerDisclosure.Exposed);
            if (i == null || i.GetQuality() != q) throw new McpException("setup: no apple of the quality " + q);
            List<GameObject> one = new List<GameObject>();
            one.Add(i);
            c.CollectedFromHarvest(one);
            SfqfDestroy(i);
            object r = all[data.mStringKey];
            if (r == null) throw new McpException("setup: EA wrote no record");
            return (int)SfqfGet(r, r.GetType(), "quality");
        }
    }
}
