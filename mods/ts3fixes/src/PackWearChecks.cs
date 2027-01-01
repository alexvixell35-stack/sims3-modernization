using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of PackWear.cs (docs/12742). Each makes its own Sims ("make"), runs the game's own code ("force", "look") and takes everything away ("clean").
    // Stand-ins: the belly without a pregnancy, the hunt without a vampire's walk, and a meeting with the trendsetter without the 20 m ring. The chance to follow a trend is
    // 100 % for one step and put back. No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string PwrStep(string what);
        delegate void PwrLoop(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate void PwrMeet(Sim s, ReactionBroadcaster b);

        static readonly List<SimDescription> sPwrMade = new List<SimDescription>();
        static Household sPwrFamily;
        static string sPwrSaid = "", sPwrAsked = "", sPwrSea1 = "";
        static ObjectGuid sPwrMakerId = ObjectGuid.InvalidObjectGuid;
        static int sPwrAt;
        static bool sPwrSwam;

        static bool sPwrBusy;

        // "make" and "force" run in a task of their own. SimBuilder.Clear only asks the main thread to empty the builder and lets the calling task wait. Called through
        // the harness (MethodInfo.Invoke) that wait is lost, and the builder is emptied while it is being filled. Ask the same step again until the answer is there.
        static object PwrCheck(string sw, string what, int slot, PwrStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPwrBusy) return head + "running";
            if (what != "result" && what != "clean" && sPwrSaid.Length > 0 && sPwrAsked == key) return head + sPwrSaid;  // asked again: the same answer
            if (what == "make" || what == "force")
            {
                sPwrBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { PwrRun(head, key, what, slot, step); }
                    finally { sPwrBusy = false; }
                }));
                return head + "running";
            }
            return PwrRun(head, key, what, slot, step);
        }

        static string PwrRun(string head, string key, string what, int slot, PwrStep step)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += PwrClean();
                else
                {
                    if (what == "make") PwrClean();
                    if (what == "force") for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    string r = step(what);
                    if (r.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) { sPwrSaid = r; sPwrAsked = key; }
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what == "make" || what == "force") { sPwrSaid = f; sPwrAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static SimDescription PwrPerson(string first)
        {
            if (sPwrFamily == null) { sPwrFamily = Household.Create(); sPwrFamily.Name = "Pwrwear"; }
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Pwrwear";
            sPwrFamily.Add(d);
            sPwrMade.Add(d);
            return d;
        }

        static Sim PwrBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim PwrSim(int i) { return i < sPwrMade.Count ? sPwrMade[i].CreatedSim : null; }
        static NectarMaker PwrMaker() { return sPwrMakerId == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(sPwrMakerId) as NectarMaker; }

        static string PwrClean()
        {
            string bad = "";
            foreach (SimDescription d in sPwrMade)
                try
                {
                    Sim s = d.CreatedSim;
                    FacePaintingBooth.RemoveTimer(d);
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPwrMade.Count;
            sPwrMade.Clear();
            try
            {
                NectarMaker m = PwrMaker();
                if (m != null) { m.Inventory.DestroyItems(); m.Destroy(); n++; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " nectar maker " + e.GetType().Name; }
            sPwrMakerId = ObjectGuid.InvalidObjectGuid;
            sPwrFamily = null; sPwrSaid = ""; sPwrAsked = ""; sPwrSea1 = ""; sPwrSwam = false;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // Ordinary community lots, the ones with few people first.
        static List<Lot> PwrPlaces()
        {
            List<Lot> lots = new List<Lot>();
            List<int> ranks = new List<int>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial || l.ResortManager != null || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot
                    || l.CommercialLotSubType == CommercialLotSubType.kEP1_HiddenTomb || UnchartedIslandMarker.IsUnchartedIsland(l)) continue;
                int n = l.IsOpenVenue() ? 0 : 1000, at = 0;
                foreach (Sim s in l.GetSims()) n++;
                while (at < ranks.Count && ranks[at] <= n) at++;
                lots.Insert(at, l);
                ranks.Insert(at, n);
            }
            return lots;
        }

        static Vector3 PwrGround(float x, float z) { return new Vector3(x, World.GetTerrainHeight(x, z), z); }

        static bool PwrPut(GameObject o, Lot lot, Vector3 near)
        {
            Vector3 pos = near, fwd = Vector3.UnitZ;
            if (LotManager.GetLotAtPoint(near) != lot || !GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return LotManager.GetLotAtPoint(o.Position) == lot;
        }

        // All test Sims on one community lot.
        static bool PwrPutAll()
        {
            foreach (Lot l in PwrPlaces())
            {
                bool all = true;
                for (int i = 0; i < sPwrMade.Count && all; i++)
                {
                    Vector3 mid = l.GetCenterPosition();
                    all = PwrSim(i) != null && PwrPut(PwrSim(i), l, mid);
                    for (int k = 0; k < 4 && !all && PwrSim(i) != null; k++) all = PwrPut(PwrSim(i), l, PwrGround((mid.x + l.Corners[k].x) * 0.5f, (mid.z + l.Corners[k].z) * 0.5f));
                }
                if (all) return true;
            }
            return false;
        }

        static Vector3 PwrStart()
        {
            List<Lot> lots = PwrPlaces();
            return lots.Count > 0 ? lots[0].GetCenterPosition() : Vector3.OutOfWorld;
        }

        static SimOutfit PwrFirst(SimDescription d, OutfitCategories c, bool belly)
        {
            ArrayList l = d.GetOutfits(c, belly);
            return l.Count > 0 ? l[0] as SimOutfit : null;
        }

        // ---- clothesback: the real order at a real nectar maker ----

        static ResourceKey sPwrMakerKey = ResourceKey.kInvalidResourceKey;

        // Catalogue names are in the player's language, so products that say "nectar" come first and then every other one.
        static NectarMaker PwrNewMaker()
        {
            if (sPwrMakerKey != ResourceKey.kInvalidResourceKey) return GlobalFunctions.CreateObjectOutOfWorld(sPwrMakerKey) as NectarMaker;
            List<ResourceKey> named = new List<ResourceKey>(), rest = new List<ResourceKey>();
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                bool says = ((p.ObjectInstanceName ?? "") + (p.CatalogName ?? "")).Replace(" ", "").ToLowerInvariant().IndexOf("nectar", StringComparison.Ordinal) >= 0;
                (says ? named : rest).Add(p.ProductResourceKey);
            }
            named.AddRange(rest);
            int tried = 0;
            foreach (ResourceKey key in named)
            {
                if (++tried % 20 == 0) Simulator.Sleep(0u);  // thousands of products: let the game go on in between
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject; }
                catch (ResetException) { throw; }
                catch (Exception) { }  // some products cannot be made this way
                NectarMaker m = g as NectarMaker;
                if (m != null) { sPwrMakerKey = key; return m; }
                if (g != null) g.Destroy();
            }
            return null;
        }

        static bool PwrFill(NectarMaker m)
        {
            foreach (string name in new List<string>(IngredientData.NameToDataMap.Keys))
            {
                string n = name.ToLowerInvariant();
                if (n.IndexOf("grape", StringComparison.Ordinal) < 0 && n.IndexOf("apple", StringComparison.Ordinal) < 0) continue;
                for (int i = 0; i < 40 && !m.Inventory.IsFull(); i++)
                {
                    Ingredient fruit = Ingredient.Create(IngredientData.NameToDataMap[name]);
                    if (fruit == null) break;
                    if (!m.Inventory.TryToAdd(fruit)) { fruit.Destroy(); break; }
                }
                if (m.Inventory.IsFull()) return true;
            }
            return m.Inventory.IsFull();
        }

        static string PwrMakeNectar()
        {
            NectarMaker m = PwrNewMaker();
            if (m == null) return "no product makes a nectar maker (World Adventures installed?); ready False";
            sPwrMakerId = m.ObjectId;
            Sim s = PwrBorn(PwrPerson("Nectar"), PwrStart());
            if (s == null) return "no test Sim; ready False";
            int tried = 0;
            foreach (Lot l in PwrPlaces())
            {
                tried++;
                Vector3 mid = l.GetCenterPosition();
                bool fits = PwrPut(m, l, mid);
                for (int i = 0; i < 4 && !fits; i++) fits = PwrPut(m, l, PwrGround((mid.x + l.Corners[i].x) * 0.5f, (mid.z + l.Corners[i].z) * 0.5f));
                if (!fits) continue;
                m.AddToWorld();
                bool near = false;
                for (int i = 0; i < 9 && !near; i++)
                {
                    double turn = i * Math.PI / 4;
                    near = PwrPut(s, l, PwrGround(m.Position.x + (float)Math.Cos(turn) * (i < 8 ? 5f : 0f), m.Position.z + (float)Math.Sin(turn) * (i < 8 ? 5f : 0f)));
                }
                if (!near) continue;
                bool full = PwrFill(m);
                return "nectar maker on lot " + tried + " of those tried, full of fruit " + full + ", test Sim beside it; ready " + full;
            }
            return "no room on " + tried + " community lots; ready False";
        }

        static void PwrWatch()
        {
            for (int i = 0; i < 6000; i++)
            {
                Sim s = PwrSim(0);
                if (s == null || s.HasBeenDestroyed) return;
                if (s.CurrentInteraction is NectarMaker.SquishGrapes && s.CurrentOutfitCategory == OutfitCategories.Swimwear) { sPwrSwam = true; return; }
                Simulator.Sleep(0u);
            }
        }

        static string PwrBackStep(string what)
        {
            if (what == "make") return PwrMakeNectar();
            Sim s = PwrSim(0);
            NectarMaker m = PwrMaker();
            if (s == null || m == null) return "test Sim " + (s != null) + ", nectar maker " + (m != null) + "; verdict: SETUP";
            if (what == "force")
            {
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Sleepwear, 0);
                bool sleep = s.CurrentOutfitCategory == OutfitCategories.Sleepwear;
                s.RefreshCurrentOutfit(false);  // as the hot tub does
                int i;
                bool noted = s.SimDescription.GetOutfitCategoryFromResKey(s.PreviousOutfitKey, out i) == OutfitCategories.Sleepwear;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Formalwear, 0);
                bool formal = s.CurrentOutfitCategory == OutfitCategories.Formalwear;
                m.mSquishAmountRemaining = 0.5f;
                sPwrSwam = false;
                sPwrAt = System.Environment.TickCount;
                bool added = sleep && noted && formal && s.InteractionQueue.Add(NectarMaker.SquishGrapes.Singleton.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                if (added) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(PwrWatch));
                return "sleepwear noted " + (sleep && noted) + ", now in formal wear " + formal + "; order started " + added;
            }
            int ms = unchecked(System.Environment.TickCount - sPwrAt);
            bool runs = s.InteractionQueue.HasInteractionOfType(NectarMaker.SquishGrapes.Singleton);
            if (runs || s.IsOutfitPending()) return "order runs, in swimwear seen " + sPwrSwam + ", wears " + s.CurrentOutfitCategory + "; verdict: " + (ms < 300000 ? "WAIT" : "SETUP");
            OutfitCategories after = s.CurrentOutfitCategory;
            if (!sPwrSwam) return "the order ended without the swimwear, wears " + after + "; verdict: SETUP";
            return "stomped in swimwear True; afterwards in " + after + "; verdict: " + (after == OutfitCategories.Formalwear ? "FIXED" : after == OutfitCategories.Sleepwear ? "BROKEN" : "WRONG");
        }

        // ---- maternitypaint ----

        static bool PwrHasPaint(SimOutfit o)
        {
            if (o != null) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.CostumeMakeup) return true;
            return false;
        }

        static ResourceKey PwrTop(SimOutfit o)
        {
            if (o != null) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.UpperBody || p.BodyType == BodyTypes.FullBody) return p.Key;
            return ResourceKey.kInvalidResourceKey;
        }

        // Some ordinary tops fit a belly and stay on; then nobody could tell the maternity clothes from the normal ones.
        static bool PwrTopsDiffer(SimDescription d)
        {
            ResourceKey normal = PwrTop(PwrFirst(d, OutfitCategories.Everyday, false)), belly = PwrTop(PwrFirst(d, OutfitCategories.Everyday, true));
            return normal != ResourceKey.kInvalidResourceKey && belly != ResourceKey.kInvalidResourceKey && normal != belly;
        }

        static string PwrMakeMother(string first)
        {
            int tried = 0;
            bool differ = false;
            while (!differ && tried < 12)
            {
                if (tried++ > 0) PwrClean();
                Sim s = PwrBorn(PwrPerson(first), PwrStart());
                if (s == null) return "no test Sim; ready False";
                SimDescription d = s.SimDescription;
                s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                d.SetPregnancy(0.5f);
                differ = PwrTopsDiffer(d);
                PwrEndBelly(s);
            }
            return "test Sim on a community lot, drawn " + tried + " times until the maternity top differs " + differ + "; ready " + (differ && PwrPutAll());
        }

        static void PwrEndBelly(Sim s)
        {
            s.SimDescription.SetPregnancy(0f);
            s.SimDescription.ClearMaternityOutfits();
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
        }

        static bool PwrFindPaint(SimDescription d, out CASPart paint)
        {
            foreach (object o in new PartSearch())
            {
                CASPart p = (CASPart)o;
                if (p.BodyType != BodyTypes.CostumeMakeup || (p.Age & d.Age) == CASAgeGenderFlags.None || (p.Gender & d.Gender) == CASAgeGenderFlags.None || (p.Species & d.Species) == CASAgeGenderFlags.None) continue;
                paint = p;
                return true;
            }
            paint = new CASPart();
            return false;
        }

        static string PwrPaintStep(string what)
        {
            if (what == "make") return PwrMakeMother("Paint");
            Sim s = PwrSim(0);
            if (s == null) return "no test Sim; verdict: SETUP";
            SimDescription d = s.SimDescription;
            CASPart paint;
            if (!PwrFindPaint(d, out paint)) return "no face paint in the game's parts; verdict: SETUP";
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            d.ApplyFacePaintToOutfits(paint);
            ((Dictionary<ulong, AlarmHandle>)sPwrTimers.GetValue(null))[d.SimDescriptionId] = s.AddAlarm(24f, TimeUnit.Hours, d.RemoveFacePaint, "Remove Facepaint Alarm", AlarmType.AlwaysPersisted);  // as the booth does
            bool painted = PwrHasPaint(PwrFirst(d, OutfitCategories.Everyday, false));
            d.SetPregnancy(0.5f);
            SimOutfit belly = PwrFirst(d, OutfitCategories.Everyday, true);
            bool shows = d.IsUsingMaternityOutfits && PwrHasPaint(belly);
            ResourceKey dress = PwrTop(belly);
            bool differ = PwrTopsDiffer(d);
            if (!painted || !shows || !differ)
            {
                PwrEndBelly(s);
                FacePaintingBooth.RemoveTimer(d);
                return "painted " + painted + ", paint on the maternity clothes " + shows + ", maternity top differs " + differ + "; verdict: SETUP";
            }
            d.RemoveFacePaint();
            belly = PwrFirst(d, OutfitCategories.Everyday, true);
            bool bellyClean = belly != null && !PwrHasPaint(belly), sameDress = PwrTop(belly) == dress;
            d.SetPregnancy(0f);
            d.ClearMaternityOutfits();
            bool clean = !PwrHasPaint(PwrFirst(d, OutfitCategories.Everyday, false)), timer = PwrPainted(d);
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            return "painted True, belly shows with the paint True, maternity top differs True; paint taken off: gone from the maternity clothes " + bellyClean + ", these are still the same " + sameDress + ", timer left " + timer
                + "; after the birth the face is clean " + clean + "; verdict: " + (timer || !bellyClean ? "WRONG" : clean && sameDress ? "FIXED" : !clean ? "BROKEN" : "WRONG");
        }

        // ---- pregnantskin ----

        static bool PwrTone(SimOutfit o, CASSkinTones tone) { return o != null && o.SkinToneKey.InstanceId == (ulong)tone; }

        static string PwrSkinStep(string what)
        {
            if (what == "make") return PwrMakeMother("Skin");
            Sim s = PwrSim(0);
            if (s == null) return "no test Sim; verdict: SETUP";
            SimDescription d = s.SimDescription;
            const CASSkinTones blue = CASSkinTones.BlueSkinTone, human = CASSkinTones.HumanSkinTone;
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            d.SetSkinToneForAllOutfits(d.Age, blue, 0.68f);  // as a genie is made
            bool was = PwrTone(PwrFirst(d, OutfitCategories.Everyday, false), blue) && PwrTone(PwrFirst(d, OutfitCategories.Formalwear, false), blue);
            int count = d.GetOutfits(OutfitCategories.Everyday, false).Count;
            d.SetPregnancy(0.5f);
            bool belly = d.IsUsingMaternityOutfits && PwrTone(PwrFirst(d, OutfitCategories.Everyday, true), blue);
            ResourceKey dress = PwrTop(PwrFirst(d, OutfitCategories.Everyday, true));
            bool differ = PwrTopsDiffer(d);
            if (!was || !belly || !differ)
            {
                PwrEndBelly(s);
                return "blue " + was + ", blue with the belly " + belly + ", maternity top differs " + differ + "; verdict: SETUP";
            }
            PatchCounters()[kPwrSkin] = 0; PatchCounters()[kPwrSkin + 1] = 0;
            d.SetSkinToneForAllOutfits(d.Age, human, 0.3f);  // as the cure of a genie does
            SimOutfit now = PwrFirst(d, OutfitCategories.Everyday, true);
            bool bellyOk = PwrTone(now, human), sameDress = PwrTop(now) == dress;
            d.SetPregnancy(0f);
            d.ClearMaternityOutfits();
            bool ok = PwrTone(PwrFirst(d, OutfitCategories.Everyday, false), human) && PwrTone(PwrFirst(d, OutfitCategories.Formalwear, false), human), sameCount = d.GetOutfits(OutfitCategories.Everyday, false).Count == count;
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            return "blue with the belly True, maternity top differs True; cured: human in the maternity clothes " + bellyOk + ", these are still the same " + sameDress + "; after the birth human " + ok + ", as many outfits as before " + sameCount
                + "; verdict: " + (!bellyOk || !sameCount ? "WRONG" : ok && sameDress ? "FIXED" : !ok ? "BROKEN" : "WRONG");
        }

        // ---- huntskin. The look itself cannot be read back from the engine. EA's colour step leaves a mark: it sets the progress of the change to 100. ----

        static OccultVampire.VampireHunt PwrHuntOf(Sim hunter, List<Sim> prey)
        {
            OccultVampire.VampireHunt h = (OccultVampire.VampireHunt)OccultVampire.VampireHunt.Singleton.CreateInstance(Terrain.Singleton, hunter, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sPwrHuntable.SetValue(h, prey);
            foreach (Sim p in prey) World.ObjectSetVisualOverride(p.ObjectId, eVisualOverrideTypes.HeatVision, null);  // as Run does
            return h;
        }

        static void PwrBurn(Sim s)
        {
            SimTemperature.SetSkinColoration(s, eSkinDiscolorations.SunBurnt, false);
            s.SkinColorTransitionPercentageComplete = 37f;
        }

        // The last look the fix set for this Sim: with two in a row the last one is what is seen.
        static string PwrLast(string first)
        {
            string last = "nothing";
            foreach (string l in sPwrLooks) if (l.StartsWith(first + "=", StringComparison.Ordinal)) last = l.Substring(first.Length + 1);
            return last;
        }

        static string PwrHuntStep(string what)
        {
            if (what == "make")
            {
                Vector3 at = PwrStart();
                PwrBorn(PwrPerson("Hunter"), at); PwrBorn(PwrPerson("Burnta"), at); PwrBorn(PwrPerson("Burntb"), at); PwrBorn(PwrPerson("Plain"), at);
                SimDescription w = PwrPerson("Wolf");
                w.OccultManager.AddOccultType(OccultTypes.Werewolf, true, false, false);
                PwrBorn(w, at);
                SimDescription r = PwrPerson("Redwolf");
                r.OccultManager.AddOccultType(OccultTypes.Werewolf, true, false, false);
                PwrBorn(r, at);
                SimDescription p = PwrPerson("Pink");
                p.SetSkinToneForAllOutfits(p.Age, CASSkinTones.PinkSkinTone, 0.5f);
                p.SkinToneKey = new ResourceKey((ulong)CASSkinTones.PinkSkinTone, 55867754u, 0u);
                PwrBorn(p, at);
                bool all = w.IsWerewolf && r.IsWerewolf;
                return "hunter, two for a sunburn, a plain one, two werewolves (" + all + ") and a pink one on a community lot; ready " + (all && PwrPutAll());
            }
            Sim hunter = PwrSim(0), a = PwrSim(1), b = PwrSim(2), plain = PwrSim(3), wolf = PwrSim(4), redwolf = PwrSim(5), pink = PwrSim(6);
            if (hunter == null || a == null || b == null || plain == null || wolf == null || redwolf == null || pink == null) return "a test Sim is missing; verdict: SETUP";
            if (a.LotCurrent != hunter.LotCurrent || b.LotCurrent != hunter.LotCurrent || plain.LotCurrent != hunter.LotCurrent || wolf.LotCurrent != hunter.LotCurrent || redwolf.LotCurrent != hunter.LotCurrent || pink.LotCurrent != hunter.LotCurrent) return "not all on one lot; verdict: SETUP";
            if (!wolf.SimDescription.IsWerewolf || wolf.CurrentSkinColoration != eSkinDiscolorations.None || plain.CurrentSkinColoration != eSkinDiscolorations.None) return "werewolf " + wolf.SimDescription.IsWerewolf + ", the two others without a tan False; verdict: SETUP";
            if (!redwolf.SimDescription.IsWerewolf || pink.SimDescription.SkinToneKey.InstanceId != (ulong)CASSkinTones.PinkSkinTone || pink.CurrentSkinColoration != eSkinDiscolorations.None)
                return "second werewolf " + redwolf.SimDescription.IsWerewolf + ", pink skin " + (pink.SimDescription.SkinToneKey.InstanceId == (ulong)CASSkinTones.PinkSkinTone) + ", without a tan " + (pink.CurrentSkinColoration == eSkinDiscolorations.None) + "; verdict: SETUP";
            MethodInfo loop = typeof(OccultVampire.VampireHunt).GetMethod("LoopDel", kPwrAll);
            int[] c = PatchCounters();
            int left;
            bool a1, b1, a2;
            string looks;
            try
            {
                sPwrLooks = new List<string>();
                PwrBurn(a); PwrBurn(b); PwrBurn(redwolf);
                List<Sim> prey = new List<Sim>();
                prey.Add(a); prey.Add(b); prey.Add(plain); prey.Add(wolf); prey.Add(redwolf); prey.Add(pink);
                OccultVampire.VampireHunt h = PwrHuntOf(hunter, prey);
                PwrLoop go = (PwrLoop)Bind(typeof(PwrLoop), h, loop);
                for (int i = 0; i < 6; i++) go(null, new InteractionInstance.LoopData());  // five drop out, the last one is the prey
                left = prey.Count;
                a1 = a.SkinColorTransitionPercentageComplete == 100f; b1 = b.SkinColorTransitionPercentageComplete == 100f;
                looks = "werewolf " + PwrLast("Wolf") + ", sunburnt werewolf " + PwrLast("Redwolf") + ", pink one " + PwrLast("Pink") + ", plain one " + PwrLast("Plain");
                PwrBurn(a);
                prey = new List<Sim>();
                prey.Add(a);
                h = PwrHuntOf(hunter, prey);
                h.Cleanup();  // broken off
                a2 = a.SkinColorTransitionPercentageComplete == 100f;
            }
            finally
            {
                sPwrLooks = null;
                SimTemperature.SetSkinColoration(redwolf, eSkinDiscolorations.None, false);
                World.ObjectSetVisualOverride(redwolf.ObjectId, eVisualOverrideTypes.Werewolf, null);
                World.ObjectSetVisualOverride(pink.ObjectId, eVisualOverrideTypes.Genie, null);
                SimTemperature.SetSkinColoration(a, eSkinDiscolorations.None, false);
                SimTemperature.SetSkinColoration(b, eSkinDiscolorations.None, false);
                World.ObjectSetVisualOverride(wolf.ObjectId, eVisualOverrideTypes.Werewolf, null);
                hunter.ClearExitReasons();
            }
            bool on = a1 && b1 && a2 && looks == "werewolf Werewolf, sunburnt werewolf Werewolf, pink one Genie, plain one nothing";
            bool off = !a1 && !b1 && !a2 && looks == "werewolf nothing, sunburnt werewolf nothing, pink one nothing, plain one nothing";
            int n = c[kPwrHunt] + c[kPwrHunt + 1];
            return "hunt over, Sims left in its list " + left + ": sunburn set again " + a1 + " " + b1 + ", hunt broken off: " + a2 + "; last look set again: " + looks + "; looks lost or given back " + n + "; verdict: "
                + (left != 1 || n != 6 ? "WRONG" : on ? "FIXED" : off ? "BROKEN" : "WRONG");
        }

        // ---- trendwho ----

        static int PwrOrders(Sim s)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && sPwrFollow.IsInstanceOfType(i)) n++;
            return n;
        }

        static void PwrNobody(Sim s, ReactionBroadcaster b) { }

        static bool PwrFollows(PwrMeet meet, ReactionBroadcaster ring, Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            int before = PwrOrders(s);
            meet(s, ring);
            bool got = PwrOrders(s) > before;
            s.InteractionQueue.CancelAllInteractions();
            return got;
        }

        static string PwrTrendStep(string what)
        {
            if (what == "make")
            {
                Vector3 at = PwrStart();
                PwrBorn(PwrPerson("Trend"), at); PwrBorn(PwrPerson("Normal"), at); PwrBorn(PwrPerson("Belly"), at);
                SimDescription m = PwrPerson("Mummy");
                m.OccultManager.AddOccultType(OccultTypes.Mummy, true, false, false);
                PwrBorn(m, at);
                return "trendsetter, a normal one, one with a belly and a mummy (" + m.IsMummy + ") on a community lot; ready " + (m.IsMummy && PwrPutAll());
            }
            Sim star = PwrSim(0), normal = PwrSim(1), belly = PwrSim(2), mummy = PwrSim(3);
            if (star == null || normal == null || belly == null || mummy == null) return "a test Sim is missing; verdict: SETUP";
            BuffInstance row;
            if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.Trendsetter, out row) || !(row.mBuff is BuffTrendsetter)) return "no Trendsetter moodlet in the game (Into the Future installed?); verdict: SETUP";
            star.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            bool fit = mummy.OccultManager.DisallowClothesChange() && mummy.SimDescription.AgeGenderSpecies == star.SimDescription.AgeGenderSpecies && normal.SimDescription.AgeGenderSpecies == star.SimDescription.AgeGenderSpecies
                && star.CurrentOutfitCategory == OutfitCategories.Everyday && !normal.BuffManager.HasTransformBuff();
            if (!fit) return "same age and sex, a mummy that may not change, everyday clothes: False; verdict: SETUP";
            object chance = sPwrChance.GetValue(null);
            ReactionBroadcaster ring = new ReactionBroadcaster(star, new ReactionBroadcasterParams(), new ReactionBroadcaster.BroadcastCallback(PwrNobody), null);
            bool n1, m1, b1, n2, bare;
            try
            {
                PwrMeet meet = (PwrMeet)Bind(typeof(PwrMeet), row.mBuff, typeof(BuffTrendsetter).GetMethod("OnHonoredReactionEnter", kPwrAll | BindingFlags.DeclaredOnly));
                belly.SimDescription.SetPregnancy(0.5f);
                sPwrChance.SetValue(null, 100.5f);
                n1 = PwrFollows(meet, ring, normal);
                m1 = PwrFollows(meet, ring, mummy);
                b1 = PwrFollows(meet, ring, belly);
                star.SwitchToOutfitWithoutSpin(OutfitCategories.Naked, 0);
                bare = star.CurrentOutfitCategory == OutfitCategories.Naked;
                n2 = PwrFollows(meet, ring, normal);
            }
            finally
            {
                sPwrChance.SetValue(null, chance);
                belly.SimDescription.SetPregnancy(0f);
                star.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
                ring.Dispose();
            }
            return "follows the trend: normal " + n1 + ", mummy " + m1 + ", with a belly " + b1 + "; trendsetter without clothes (" + bare + "): normal " + n2
                + "; verdict: " + (!n1 || !bare ? "WRONG" : !m1 && !b1 && !n2 ? "FIXED" : m1 && b1 && n2 ? "BROKEN" : "WRONG");
        }

        // ---- seaswim ----

        static float PwrToSea(Vector3 v)
        {
            Vector3 shore = Vector3.Zero, sea = Vector3.Zero;
            return World.GetNearestSwimmingPoint(v, ref shore, ref sea) ? (new Vector3(shore.x - v.x, 0f, shore.z - v.z)).Length() : float.MaxValue;
        }

        // A dry point of the world lot near the sea, or far from it; searched around the lots of the town.
        static bool PwrWorldSpot(bool near, out Vector3 spot)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l.IsHouseboatLot() || l.IsDivingLot) continue;
                Vector3 from = l.GetCenterPosition(), sea = Vector3.Zero;
                if (near && !World.GetNearestSwimmingPoint(from, ref from, ref sea)) continue;
                for (int ring = 1; ring <= 6; ring++)
                    for (int i = 0; i < 8; i++)
                    {
                        double turn = i * Math.PI / 4;
                        float far = ring * (near ? 2f : 10f);
                        spot = PwrGround(from.x + (float)Math.Cos(turn) * far, from.z + (float)Math.Sin(turn) * far);
                        if (!LotManager.GetLotAtPoint(spot).IsWorldLot || World.GetTerrainType(spot) == TerrainType.WorldSea) continue;
                        float d = PwrToSea(spot);
                        if (near ? d < kPwrShore - 3f : d > 60f) return true;
                    }
            }
            spot = Vector3.Zero;
            return false;
        }

        static string PwrDressed(Sim s, out bool bad)
        {
            s.ConsiderStartingClothingReactionBroadcaster();  // as every minute
            bad = (bool)sPwrBad.GetValue(s);
            return bad + ", people are told " + (sPwrCaster.GetValue(s) != null);
        }

        static string PwrSeaStep(string what)
        {
            Vector3 spot;
            if (what == "make")
            {
                if (!PwrWorldSpot(true, out spot)) return "no shore outside the lots in this town; ready False";
                Sim made = PwrBorn(PwrPerson("Shore"), spot);
                if (made == null) return "no test Sim; ready False";
                made.SetPosition(spot);
                made.SwitchToOutfitWithoutSpin(OutfitCategories.Swimwear, 0);
                return "test Sim in swimwear on the shore; ready " + (made.CurrentOutfitCategory == OutfitCategories.Swimwear);
            }
            Sim s = PwrSim(0);
            if (s == null) return "no test Sim; verdict: SETUP";
            bool bad, ready = s.LotCurrent != null && s.LotCurrent.IsWorldLot && s.CurrentOutfitCategory == OutfitCategories.Swimwear && !s.IsOutfitPending() && s.LotCurrent.CountObjects<Sims3.Gameplay.Pools.Pool>() == 0;
            float d = PwrToSea(s.Position);
            if (!ready) return "on the world lot, in swimwear, no pool: False; verdict: SETUP";
            if (what == "force")
            {
                if (d > kPwrShore) return "left the shore, " + (int)d + " m; verdict: SETUP";
                sPwrSea1 = PwrDressed(s, out bad);
                if (!PwrWorldSpot(false, out spot)) return "no place far from the sea; moved inland False";
                s.SetPosition(spot);
                return "on the shore badly dressed " + sPwrSea1 + "; moved inland True";
            }
            if (d < 50f || sPwrSea1.Length == 0) return "inland " + (d >= 50f) + ", shore asked " + (sPwrSea1.Length > 0) + "; verdict: SETUP";
            string far = PwrDressed(s, out bad);
            return "badly dressed on the shore " + sPwrSea1 + "; inland " + far + "; verdict: " + (!bad ? "WRONG" : sPwrSea1 == "False, people are told False" ? "FIXED" : sPwrSea1 == "True, people are told True" ? "BROKEN" : "WRONG");
        }

        public static object ClothesBackCheck(string what) { return PwrCheck("clothesback", what, kPwrBack, PwrBackStep); }
        public static object MaternityPaintCheck(string what) { return PwrCheck("maternitypaint", what, kPwrPaint, PwrPaintStep); }
        public static object HuntSkinCheck(string what) { return PwrCheck("huntskin", what, kPwrHunt, PwrHuntStep); }
        public static object TrendWhoCheck(string what) { return PwrCheck("trendwho", what, kPwrTrend, PwrTrendStep); }
        public static object SeaSwimCheck(string what) { return PwrCheck("seaswim", what, kPwrSea, PwrSeaStep); }
        public static object PregnantSkinCheck(string what) { return PwrCheck("pregnantskin", what, kPwrSkin, PwrSkinStep); }
    }
}
