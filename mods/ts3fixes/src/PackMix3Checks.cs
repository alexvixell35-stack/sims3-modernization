using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of PackMix3.cs (docs/12738). Each makes its own Sims on a community lot ("make"), runs EA's own code ("force", "look") and takes everything away ("clean").
    // Stand-ins: a resort manager and a home for the length of one step (resortcurfew), the kinds of some lots for the length of one step (caselots), and the change into
    // the coat on the way to the rink, which EA makes in the cold (skatecoat). No clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string PkmStep(string what);
        delegate void PkmChildCurfew();
        delegate void PkmFind(Sim actor, Opportunity toAdd, Opportunity.OpportunitySharedData.InteractionCompleteEventInfo intei, int numTimesRequired, List<IGameObject> targets, bool lotsOnly);

        static readonly List<SimDescription> sPkmMade = new List<SimDescription>();
        static Household sPkmFamily;
        static string sPkmSaid = "";
        static ObjectGuid sPkmRinkId = ObjectGuid.InvalidObjectGuid;  // the rink the check made
        static int sPkmAt, sPkmPhase;     // skatecoat: 0 on the way, 1 on skates and told to stop
        static OutfitCategories sPkmCoat, sPkmHouse;
        static string sPkmSkates = "";
        static readonly FieldInfo sPkmKind = typeof(Lot).GetField("mCommercialSubType", kPkmAll);

        static object PkmCheck(string sw, string what, int slot, PkmStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                // the switch on is the second and last arm: the rink goes too
                else if (what == "clean") line += PkmClean() + (slot == kPkmSkate && ShortcutOn(sw) ? "; " + PkmGone() : "");
                else if (what == "gone") line += PkmGone();
                else if (what == "rink") line += PkmPutRink();
                else if (what != "make" && sPkmSaid.Length > 0) line += sPkmSaid;  // asked again: the same answer
                else
                {
                    if (what == "make") PkmClean();
                    if (what == "force") for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    string r = step(what);
                    if (r.IndexOf("verdict: ", StringComparison.Ordinal) >= 0 && r.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) sPkmSaid = r;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Sim PkmMake(CASAgeGenderFlags age, string first, Vector3 at)
        {
            if (sPkmFamily == null) { sPkmFamily = Household.Create(); sPkmFamily.Name = "Pkmix"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Pkmix";
            sPkmFamily.Add(d);
            sPkmMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string PkmClean()
        {
            string bad = "";
            foreach (SimDescription d in sPkmMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPkmMade.Count;
            sPkmMade.Clear();
            sPkmFamily = null; sPkmSaid = ""; sPkmPhase = 0; sPkmSkates = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static SkatingRink PkmRink() { return sPkmRinkId == ObjectGuid.InvalidObjectGuid ? null : GameObject.GetObject(sPkmRinkId) as SkatingRink; }

        static string PkmGone()
        {
            SkatingRink r = PkmRink();
            sPkmRinkId = ObjectGuid.InvalidObjectGuid;
            if (r == null) return "no rink of the check, failed 0";
            try { r.Destroy(); return "rink taken away, failed 0"; }
            catch (ResetException) { throw; }
            catch (Exception e) { return "rink taken away, failed 1 " + e.GetType().Name; }
        }

        // Ordinary community lots without a resort: open ones first, then by the number of people there.
        static List<Lot> PkmPlaces()
        {
            List<Lot> lots = new List<Lot>();
            List<int> ranks = new List<int>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial || l.ResortManager != null || !PkmLotOk(l) || l == LotManager.ActiveLot) continue;
                int n = l.IsOpenVenue() ? 0 : 1000, at = 0;
                foreach (Sim s in l.GetSims()) n++;
                while (at < ranks.Count && ranks[at] <= n) at++;
                lots.Insert(at, l);
                ranks.Insert(at, n);
            }
            return lots;
        }

        // A free spot near this point, on this very lot and not on the street beside it.
        static bool PkmSpot(GameObject o, Lot lot, Vector3 near, bool outside, out Vector3 pos, out Vector3 fwd)
        {
            pos = near;
            fwd = Vector3.UnitZ;
            return LotManager.GetLotAtPoint(near) == lot && GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == lot && (!outside || World.IsPositionOutside(pos));
        }

        static Vector3 PkmGround(Vector3 v) { v.y = World.GetTerrainHeight(v.x, v.z); return v; }

        static bool PkmPut(Sim s, Lot lot, Vector3 near, bool outside)
        {
            Vector3 pos, fwd;
            if (!PkmSpot(s, lot, near, outside, out pos, out fwd)) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return LotManager.GetLotAtPoint(s.Position) == lot;
        }

        // Makes an ice rink and puts it outdoors on the first community lot with room for it. EA's searches find it from the next step on.
        static string PkmPutRink()
        {
            PkmGone();
            SkatingRink rink = null;
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null || ((p.ObjectInstanceName ?? "") + (p.CatalogName ?? "")).Replace(" ", "").ToLowerInvariant().IndexOf("skatingrink", StringComparison.Ordinal) < 0) continue;
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                SkatingRink r = g as SkatingRink;
                if (r != null && (rink == null || r is SkatingRinkIceSmall)) { if (rink != null) rink.Destroy(); rink = r; }  // the small one fits best
                else if (g != null) g.Destroy();
                if (rink is SkatingRinkIceSmall) break;
            }
            if (rink == null) return "no product makes a rink (Seasons installed?); rink placed False";
            sPkmRinkId = rink.ObjectId;
            int tried = 0;
            foreach (Lot l in PkmPlaces())
            {
                tried++;
                Vector3 mid = l.GetCenterPosition(), pos = mid, fwd = Vector3.UnitZ;
                bool fits = PkmSpot(rink, l, mid, true, out pos, out fwd);
                for (int i = 0; i < 4 && !fits; i++) fits = PkmSpot(rink, l, PkmGround((mid + l.Corners[i]) * 0.5f), true, out pos, out fwd);  // a building in the middle
                if (!fits) continue;
                rink.SetPosition(pos);
                rink.SetForward(fwd);
                rink.AddToWorld();
                return rink.GetType().Name + " on lot " + tried + " of those tried; rink placed " + (LotManager.GetLotAtPoint(rink.Position) == l);
            }
            PkmGone();
            return "no room on " + tried + " community lots; rink placed False";
        }

        static Sim PkmSim(int i) { return i < sPkmMade.Count ? sPkmMade[i].CreatedSim : null; }

        // Puts all test Sims on one lot. false = no lot has a free spot for them.
        static bool PkmPutAll()
        {
            foreach (Lot l in PkmPlaces())
            {
                bool all = true;
                for (int i = 0; i < sPkmMade.Count && all; i++) all = PkmPut(PkmSim(i), l, l.GetCenterPosition(), false);
                if (all) return true;
            }
            return false;
        }

        static Vector3 PkmStart()
        {
            List<Lot> lots = PkmPlaces();
            return lots.Count > 0 ? lots[0].GetCenterPosition() : Vector3.OutOfWorld;
        }

        static string PkmMakeOne(CASAgeGenderFlags age, string first)
        {
            return "test Sim " + first + " on a community lot; ready " + (PkmMake(age, first, PkmStart()) != null && PkmPutAll());
        }

        // ---- mascotspot ----

        static string PkmMascotStep(string what)
        {
            if (what == "make") return PkmMakeOne(CASAgeGenderFlags.YoungAdult, "Mascot");
            Sim sim = PkmSim(0);
            if (sim == null) return "no test Sim; verdict: SETUP";
            SimDescription d = sim.SimDescription;
            string key = UniversityMascot.MascotOutfitKey;
            int other = -1;
            SkatingRink.Skate.CreateSkateOutfit(sim, true, ref other);
            ResourceKey mascot = UniversityMascot.AddMascotUniform(d, MascotOutfitType.Llama);
            SimOutfit first = d.GetSpecialOutfit("SkatingOutfit"), second = d.GetSpecialOutfit(key);
            if (other != 0 || first == null || second == null || second.Key != mascot || first.Key == mascot)
                return "another special outfit at place " + other + ", the mascot's made " + (mascot != ResourceKey.kInvalidResourceKey) + " and in the list " + (second != null) + ", different " + (first != null && first.Key != mascot) + "; verdict: SETUP";
            ResourceKey one = first.Key;
            bool worn = sim.SwitchToOutfitWithoutSpin(OutfitCategories.Special, d.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32(key)));
            if (!worn || sim.CurrentOutfitCategory != OutfitCategories.Special || sim.CurrentOutfitIndex != 1 || sim.SimDescription.IsSupernaturalForm)
                return "the mascot's outfit worn " + worn + ", at place " + sim.CurrentOutfitCategory + " " + sim.CurrentOutfitIndex + "; verdict: SETUP";
            sPkmClothesTime.SetValue(sim, new DateAndTime(0L));
            sim.MarkUserDirectedClothingChange();  // as the dresser does after the spin
            bool stamped = ((DateAndTime)sPkmClothesTime.GetValue(sim)).Ticks == SimClock.CurrentTicks;
            bool names = d.GetSpecialOutfit("SkatingOutfit").Key == one && d.GetSpecialOutfit(key).Key == mascot, wears = sim.IsWearingSpecialOutfit(key);
            sim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            d.RemoveSpecialOutfit(key);  // as the next mascot's outfit does
            SimOutfit left = d.GetSpecialOutfit("SkatingOutfit");
            bool kept = left != null && left.Key == one;
            return "two special outfits, the second one picked: each name has its own outfit " + names + ", knows it is worn " + wears + ", choice of the player noted " + stamped
                + "; the picked one taken away: the other is still there " + kept + "; verdict: " + (!stamped ? "WRONG" : names && wears && kept ? "FIXED" : !names && !wears && !kept ? "BROKEN" : "WRONG");
        }

        // ---- skatecoat ----

        static ResourceKey PkmTop(SimOutfit o)
        {
            if (o != null) foreach (CASPart p in o.Parts) if (p.BodyType == BodyTypes.UpperBody || p.BodyType == BodyTypes.FullBody) return p.Key;
            return ResourceKey.kInvalidResourceKey;
        }

        // Puts the coat on as soon as EA has made the skating clothes, while the Sim waits for her turn or walks.
        static void PkmCoatOn()
        {
            for (int i = 0; i < 3000; i++)
            {
                Sim sim = PkmSim(0);
                if (sim == null || sim.HasBeenDestroyed) return;
                SkatingRink.Skate skate = sim.CurrentInteraction as SkatingRink.Skate;
                if (skate != null && (int)sPkmSkateIndex.GetValue(skate) != -1)
                {
                    if (sim.CurrentOutfitCategory == sPkmHouse && sim.SwitchToOutfitWithoutSpin(sPkmCoat, 0)) sPkmSkates = "coat put on on the way True";
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static string PkmSkateStep(string what)
        {
            SkatingRink rink = PkmRink();
            if (what == "make")
            {
                if (rink == null || !rink.InWorld) return "no rink of the check; ready False";
                Lot l = LotManager.GetLotAtPoint(rink.Position);
                Sim skater = PkmMake(CASAgeGenderFlags.YoungAdult, "Skater", rink.Position);
                // some metres off, so that there is a way to walk; else as near as there is room
                bool put = false;
                for (int i = 0; i < 9 && skater != null && !put; i++)
                {
                    double turn = i * Math.PI / 4;
                    put = PkmPut(skater, l, PkmGround(rink.Position + new Vector3((float)Math.Cos(turn), 0f, (float)Math.Sin(turn)) * (i < 8 ? 9f : 0f)), true);
                }
                return "test Sim on the lot of the rink; ready " + put;
            }
            Sim sim = PkmSim(0);
            if (sim == null || rink == null) return "test Sim " + (sim != null) + ", rink of the check " + (rink != null) + "; verdict: SETUP";
            if (what == "force")
            {
                sPkmHouse = OutfitCategories.Everyday;
                sPkmCoat = sim.SimDescription.GetOutfitCount(OutfitCategories.Outerwear) > 0 ? OutfitCategories.Outerwear : OutfitCategories.Formalwear;
                sim.SwitchToOutfitWithoutSpin(sPkmHouse, 0);
                bool ready = sim.CurrentOutfitCategory == sPkmHouse && sim.SimDescription.GetOutfitCount(sPkmCoat) > 0 && rink.AnimateGetIntoAndOutOfSkates && !SkatingRink.Skate.CalculateIfActorIsOccultSkater(sim);
                sPkmPhase = 0; sPkmSkates = "";
                sPkmAt = System.Environment.TickCount;
                bool added = ready && sim.InteractionQueue.Add(SkatingRink.Skate.Singleton.CreateInstance(rink, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                if (added) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(PkmCoatOn));
                return "sent to the rink " + (int)sim.GetDistanceToObject(rink) + " m away in " + sim.CurrentOutfitCategory + "; started " + added;
            }
            int ms = unchecked(System.Environment.TickCount - sPkmAt);
            SkatingRink.Skate skate = sim.CurrentInteraction as SkatingRink.Skate;
            if (sPkmPhase == 0)
            {
                if (skate == null || sPkmSkates.Length == 0 || sim.CurrentOutfitCategory != OutfitCategories.Special)
                    return "on the way: skating order runs " + (skate != null) + ", coat put on " + (sPkmSkates.Length > 0) + ", wears " + sim.CurrentOutfitCategory + "; verdict: " + (ms < 200000 && (skate != null || ms < 20000) ? "WAIT" : "SETUP");
                ResourceKey coat = PkmTop(sim.SimDescription.GetOutfit(sPkmCoat, 0)), house = PkmTop(sim.SimDescription.GetOutfit(sPkmHouse, 0)), now = PkmTop(sim.CurrentOutfit);
                sPkmSkates += ", on skates in " + (coat == house ? "either" : now == coat ? "the coat" : now == house ? "the house clothes" : "something else");
                sPkmPhase = 1;
                sim.InteractionQueue.CancelAllInteractions();
                return sPkmSkates + "; told to stop; verdict: WAIT";
            }
            if (skate != null) return sPkmSkates + ", leaving the rink; verdict: " + (ms < 400000 ? "WAIT" : "SETUP");
            OutfitCategories after = sim.CurrentOutfitCategory;
            return sPkmSkates + "; afterwards in " + (after == sPkmCoat ? "the coat" : after == sPkmHouse ? "the house clothes" : after.ToString()) + "; verdict: " + (after == sPkmCoat ? "FIXED" : after == sPkmHouse ? "BROKEN" : "WRONG");
        }

        // ---- resortcurfew ----

        // EA's own curfew for the child: how many orders it gets. They are taken back at once.
        static int PkmSentAway(Sim child, PkmChildCurfew curfew)
        {
            int before = child.InteractionQueue.Count;
            curfew();
            int n = child.InteractionQueue.Count - before;
            if (n > 0) child.InteractionQueue.CancelAllInteractions();
            return n;
        }

        static string PkmResortStep(string what)
        {
            if (what == "make")
            {
                Vector3 start = PkmStart();
                bool all = PkmMake(CASAgeGenderFlags.Teen, "Teen", start) != null && PkmMake(CASAgeGenderFlags.Child, "Child", start) != null;
                return "test teen and child on a community lot; ready " + (all && PkmPutAll());
            }
            Sim teen = PkmSim(0), child = PkmSim(1);
            if (teen == null || child == null) return "no test family; verdict: SETUP";
            Lot lot = teen.LotCurrent, home = null;
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.IsResidentialLot && l != lot && !l.IsHouseboatLot()) { home = l; if (l.Household == null) break; }
            if (lot == null || lot.IsWorldLot || child.LotCurrent != lot || lot.ResortManager != null || home == null || child.InteractionQueue.Count != 0)
                return "both on one lot " + (lot != null && !lot.IsWorldLot && child.LotCurrent == lot) + ", without a resort " + (lot != null && lot.ResortManager == null) + ", a house for them " + (home != null) + ", orders of the child " + child.InteractionQueue.Count + "; verdict: SETUP";
            FieldInfo at = typeof(Household).GetField("mLotHome", kPkmAll);
            PkmChildCurfew curfew = (PkmChildCurfew)Bind(typeof(PkmChildCurfew), child, typeof(Sim).GetMethod("EnforceChildCurfew", kPkmAll));
            bool t0, t1, t2, w0, w1;
            int c0, c1, c2;
            try
            {
                at.SetValue(sPkmFamily, home);
                lot.ResortManager = new ResortManager(lot);
                t0 = teen.IsSupervised(); w0 = child.IsSupervised(); c0 = PkmSentAway(child, curfew);
                List<Sim> group = new List<Sim>();
                group.Add(teen); group.Add(child);
                foreach (Sim s in group) lot.ResortManager.CheckInSim(s, 2, ObjectGuid.InvalidObjectGuid, group);
                t1 = teen.IsSupervised(); w1 = child.IsSupervised(); c1 = PkmSentAway(child, curfew);
                foreach (Sim s in group) lot.ResortManager.CheckOutSim(s);
                t2 = teen.IsSupervised(); c2 = PkmSentAway(child, curfew);
            }
            finally
            {
                lot.ResortManager = null;
                at.SetValue(sPkmFamily, null);
            }
            bool well = !t0 && !w0 && c0 == 1 && !t2 && c2 == 1;
            return "no guests: teen in order " + t0 + ", child sent away " + c0 + "; guests: teen in order " + t1 + ", child in order " + w1 + ", sent away " + c1 + "; checked out: teen in order " + t2 + ", child sent away " + c2
                + "; verdict: " + (!well ? "WRONG" : t1 && w1 && c1 == 0 ? "FIXED" : !t1 && !w1 && c1 == 1 ? "BROKEN" : "WRONG");
        }

        // ---- caselots ----

        // One draw with EA's own method: three lots to snoop on. bad = lots of it nobody can go to; whole = three different ones, the right one first.
        static void PkmDraw(Sim eye, Lot main, PkmFind find, ref int bad, ref int whole)
        {
            Opportunity opp = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP2_Case_Spa4).Clone();
            opp.TargetObject = main;
            opp.MapTagTargetsList = new List<PrivateEyeCaseMaptag>();
            Opportunity.OpportunitySharedData.InteractionCompleteEventInfo what = new Opportunity.OpportunitySharedData.InteractionCompleteEventInfo();
            what.mInteractionDefinitionType = PrivateEyeInteractions.SnoopForClues.Singleton.GetType();
            List<IGameObject> got = new List<IGameObject>();
            find(eye, opp, what, 3, got, true);
            foreach (PrivateEyeCaseMaptag tag in opp.MapTagTargetsList) eye.MapTagManager.RemovePrivateEyeCaseMaptag(tag);
            bool hit = false;
            foreach (IGameObject o in got) if (o != main && !PkmLotOk((Lot)o)) hit = true;
            if (hit) bad++;
            if (got.Count == 3 && got[0] == main && got[1] != main && got[2] != main && got[1] != got[2]) whole++;
        }

        static string PkmCaseStep(string what)
        {
            if (what == "make") return PkmMakeOne(CASAgeGenderFlags.YoungAdult, "Eye");
            Sim eye = PkmSim(0);
            System.Reflection.FieldInfo map = typeof(Sim).GetField("mMapTagManager", kPkmAll);
            if (eye == null || map == null) return "test Sim " + (eye != null) + ", a map for her " + (map != null) + "; verdict: SETUP";
            // only a Sim of the family being played has a map, and a case puts its marks there: she gets one for this step
            object before = map.GetValue(eye);
            if (before == null) map.SetValue(eye, new MapTagManager(eye));
            try { return PkmCaseDraw(eye); }
            finally { if (before == null) map.SetValue(eye, null); }
        }

        static string PkmCaseDraw(Sim eye)
        {
            List<Lot> good = new List<Lot>();
            int real = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial) continue;
                if (PkmLotOk(l)) good.Add(l); else real++;
            }
            bool spa = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP2_Case_Spa4) != null;
            if (good.Count < 6 || sPkmKind == null || !spa) return "community lots " + good.Count + " (6 needed), the case " + spa + ", lot kind " + (sPkmKind != null) + "; verdict: SETUP";
            CommercialLotSubType[] kinds = { CommercialLotSubType.kEP10_Port, CommercialLotSubType.kEP10_Diving, CommercialLotSubType.kEP1_HiddenTomb };
            PkmFind find = (PkmFind)Bind(typeof(PkmFind), null, typeof(OpportunityManager).GetMethod("FindValidTargets", kPkmAll));
            object[] was = new object[good.Count];
            for (int i = 0; i < was.Length; i++) was[i] = sPkmKind.GetValue(good[i]);
            int bad = 0, whole = 0, allBad = 0, allWhole = 0;
            try
            {
                // the target and three more stay as they are, the others stand in for a port, a dive site and a hidden tomb
                for (int i = 4; i < was.Length; i++) sPkmKind.SetValue(good[i], kinds[i % 3]);
                for (int i = 0; i < 40; i++) PkmDraw(eye, good[0], find, ref bad, ref whole);
                for (int i = 1; i < 4; i++) sPkmKind.SetValue(good[i], kinds[i % 3]);
                for (int i = 0; i < 5; i++) PkmDraw(eye, good[0], find, ref allBad, ref allWhole);
            }
            finally { for (int i = 0; i < was.Length; i++) sPkmKind.SetValue(good[i], was[i]); }
            return "town with " + (real > 0 ? "" : "no ") + "such lots of its own; 40 cases: with a lot nobody can go to " + (bad > 0 ? "some" : "none") + ", three lots and the right one first " + whole
                + "; no other lot left, 5 cases: three lots " + allWhole + "; verdict: " + (whole != 40 || allWhole != 5 || allBad != 5 ? "WRONG" : bad == 0 ? "FIXED" : "BROKEN") + " (" + bad + " of 40, lots " + good.Count + " and " + real + ")";
        }

        public static object MascotSpotCheck(string what) { return PkmCheck("mascotspot", what, kPkmMascot, PkmMascotStep); }
        public static object SkateCoatCheck(string what) { return PkmCheck("skatecoat", what, kPkmSkate, PkmSkateStep); }
        public static object ResortCurfewCheck(string what) { return PkmCheck("resortcurfew", what, kPkmResort, PkmResortStep); }
        public static object CaseLotsCheck(string what) { return PkmCheck("caselots", what, kPkmCase, PkmCaseStep); }
    }
}
