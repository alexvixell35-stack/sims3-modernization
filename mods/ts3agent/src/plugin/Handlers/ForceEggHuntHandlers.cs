using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12311 (ops setup|trigger|act|read|undo; act is polled until "done"; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   eggcancelkeep_force: the active Sim is ordered to pick up an egg on the lot he is on; when he walks, the order is clicked away on
    //                        the queue on screen. Then a second egg where nobody can go, not cancelled: that one must go in both arms.
    //   egghuntlate_force:   a community lot is made a spring festival the way Edit Town does it, so it has no hunt; then EA's own daily
    //                        clean-up and EA's own refill run off the clock. More ops for the save repro: afterload, refill, season_end.
    // undo puts back the season with its dates, the lot type, the hunts and their alarms, and destroys the eggs and test objects. The
    // clock stays where it is.
    public static partial class Handlers
    {
        static void RegisterForceEggHunt()
        {
            Dispatcher.Register("eggcancelkeep_force", delegate (Args a) { return EegRun(a, 0); });
            Dispatcher.Register("egghuntlate_force", delegate (Args a) { return EegRun(a, 1); });
            World.OnWorldLoadFinishedEventHandler += delegate { EegDrop(); };  // the objects of the old world are gone; lot id and egg count stay
        }

        const BindingFlags kEegAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kEegSwitch = { "eggcancelkeep", "egghuntlate" };
        static readonly int[] kEegWould = { 116663, 116666 };
        // Our own numbers: how far the egg lies, how far he walks before the click, polls before a stage is given up
        const float kEegFarMin = 12f, kEegFarMax = 25f, kEegWalked = 2f;
        const int kEegPatience = 60;
        static readonly FieldInfo sEegPlaced = typeof(EggHuntController).GetField("mPlacedEggs", kEegAny);
        static readonly FieldInfo sEegItems = typeof(SeasonalLotMarker).GetField("mSeasonalItems", kEegAny);
        static readonly string[] kEegSeasonFields = { "mPreviousSeason", "mCurrentSeason", "mNextSeason", "mIsEnding", "mStartTime", "mExpectedEndTime", "mProgress" };

        static int[] sEegBase;
        static bool sEegSet, sEegBug, sEegGood;
        static int sEegStage, sEegPolls;
        static string sEegWhat, sEegFirst;
        static Lot sEegLot;
        // eggcancelkeep
        static Sim sEegSim;
        static EasterEgg sEegNear, sEegSealed;
        static bool sEegMadeHunt, sEegClicked, sEegFirstBug, sEegFirstGood;
        static int sEegLeft;
        static ulong sEegOrder;
        static Vector3 sEegFrom;
        static float sEegClosest;
        // egghuntlate
        static CommercialLotSubType sEegSubType;
        static SeasonalLotMarker sEegMarker;
        static GameObject sEegItem;
        static EggHuntController sEegHunt;
        static List<Lot> sEegNoHunt = new List<Lot>();  // lots without a hunt before the test: a hunt the test gives them goes again
        static object[] sEegSeason;
        static ulong sEegLotId;  // this one and the count survive a load of the same session: the lot of the save repro
        static int sEegEggs = -1;

        static object EegRun(Args a, int part)
        {
            RequireLive();
            string sw = kEegSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sEegSet; EegUndo(); return r; }
            if (sEegPlaced == null || sEegItems == null) throw new McpException(sw + "_force: a field of EA's egg hunt was not found");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116668) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                EegUndo();
                try { if (part == 0) EegSetupPick(r); else EegSetupLot(r); }
                catch (Exception) { EegUndo(); throw; }
                return r;
            }
            bool on = ModOn(sw) == true;
            if (part == 1 && op == "afterload") { r["line"] = EegAfterLoad(on, c); return r; }
            if (part == 1 && op == "refill")
            {
                Lot l = EegSavedLot();
                EegHour((int)Math.Ceiling(EegTuned("kHourForRespawn")));  // moves the clock on the first poll only
                r["eggs"] = sEegEggs = EegEggsOn(l); r["done"] = sEegEggs > 0;
                return r;
            }
            if (part == 1 && op == "season_end") { r["line"] = EegSeasonEnd(on, r); return r; }
            if (!sEegSet) throw new McpException(sw + "_force: run op setup first");
            if (part == 1 && op == "festival") { EegFestival(); r["festival"] = true; return r; }
            if (op == "trigger")
            {
                if (part == 1) EegFestival();
                sEegBase = (int[])c.Clone(); sEegStage = 0; sEegPolls = 0; sEegWhat = null; sEegBug = sEegGood = false;
                if (part == 0) sEegSim.InteractionQueue.CancelAllInteractions();
                else EegHour(2);  // the hour before EA's daily clean-up
                r["triggered"] = true;
                return r;
            }
            if (sEegBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (op == "act")
            {
                if (sEegWhat == null) { sEegPolls++; if (part == 0) EegPick(); else EegLate(c); }
                r["stage"] = sEegStage; r["done"] = sEegWhat != null;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|act|read|undo" + (part == 1 ? "|festival|afterload|refill|season_end" : ""));
            if (sEegWhat == null) throw new McpException(sw + "_force: nothing to read yet");
            int w = kEegWould[part], would = c[w] - sEegBase[w], fixd = c[w + 1] - sEegBase[w + 1], err = c[w + 2] - sEegBase[w + 2];
            string what = sEegWhat;
            if (part == 1 && sEegHunt != null)
            {
                // the pass has run once more by now (repro step EggHuntLatePass)
                bool same = sEegLot.CurrEggHuntController == sEegHunt;
                int alarms = EegAlarms(sEegLot);
                what += "; after one more pass: the same hunt " + same + ", refill alarms " + alarms;
                sEegGood = sEegGood && same && alarms == 1;
            }
            // one egg was clicked away; other lots of the town may have a missing hunt too
            bool count = part == 0 ? would + fixd == 1 : would + fixd > 0;
            string verdict = err > 0 || !count ? "NOBUG" : !on && fixd == 0 && sEegBug ? "BROKEN" : on && would == 0 && sEegGood ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + what + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static List<EasterEgg> EegList(EggHuntController h) { return (List<EasterEgg>)sEegPlaced.GetValue(h); }

        static EasterEgg EegMakeEgg()
        {
            EasterEgg e = GlobalFunctions.CreateObjectOutOfWorld("EasterEgg", ProductVersion.EP8) as EasterEgg;
            if (e == null) throw new McpException("the game made no Easter egg (Seasons missing?)");
            return e;
        }

        // ---- eggcancelkeep -----------------------------------------------------------------------------------------------

        static void EegSetupPick(Dictionary<string, object> r)
        {
            Sim s = Util.ActiveSim();
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot || !s.IsHuman || !s.SimDescription.TeenOrAbove) throw new McpException("eggcancelkeep_force: the active Sim must be a human teen or older, on a lot");
            sEegSet = true;
            sEegSim = s; sEegLot = lot; sEegFrom = s.Position;
            if (lot.CurrEggHuntController == null) { lot.CurrEggHuntController = new EggHuntController(lot); sEegMadeHunt = true; }

            sEegNear = EegMakeEgg();
            Route probe = s.CreateRoute();
            bool placed = false;
            for (int i = 0; i < 48 && !placed; i++)
            {
                float far = i < 24 ? 15f : 20f;
                double ang = i * Math.PI / 12;
                Vector3 p = s.Position + new Vector3((float)Math.Cos(ang), 0f, (float)Math.Sin(ang)) * far;
                if (LotManager.GetLotAtPoint(p) != lot) continue;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!World.IsPositionOutside(p) || !GlobalFunctions.PlaceAtGoodLocation(sEegNear, new World.FindGoodLocationParams(p), false)) continue;
                float d = (sEegNear.Position - s.Position).Length();
                placed = sEegNear.LotCurrent == lot && d >= kEegFarMin && d <= kEegFarMax && probe.IsPointRoutable(sEegNear.Position);
            }
            if (!placed) throw new McpException("eggcancelkeep_force: no free spot 12 to 25 m from the Sim on his lot");
            sEegNear.AddToWorld();
            EegList(lot.CurrEggHuntController).Add(sEegNear);

            Vector3 closed = SealedPoint(s);
            r["sealed"] = closed != Vector3.Invalid;
            if (closed == Vector3.Invalid) closed = SeaPoint(s);
            if (closed == Vector3.Invalid) throw new McpException("eggcancelkeep_force: no spot in this world where nobody can go");
            sEegSealed = EegMakeEgg();
            sEegSealed.SetPosition(closed);
            sEegSealed.AddToWorld();
            r["egg_m"] = Util.Round((sEegNear.Position - s.Position).Length());
            r["own_hunt"] = !sEegMadeHunt;
        }

        // EA's order as the pie menu gives it to the player
        static void EegGive(EasterEgg egg)
        {
            Type t = typeof(EasterEgg).GetNestedType("PickUpEgg", BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition def = t == null ? null : t.GetField("Singleton", kEegAny).GetValue(null) as InteractionDefinition;
            if (def == null) throw new McpException("EasterEgg.PickUpEgg not found");
            GameObjectHit hit = new GameObjectHit(GameObjectHitType.Object);
            hit.mPoint = egg.Position;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, egg), sEegSim,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected, hit, null, false);
            InteractionInstance i = def.CreateInstanceFromParameters(ref p);
            if (i == null || !sEegSim.InteractionQueue.Add(i)) throw new McpException("the game refused the order Pick up egg");
            sEegOrder = i.Id;
            sEegClosest = float.MaxValue;
        }

        static InteractionInstance EegOpen()
        {
            foreach (InteractionInstance i in sEegSim.InteractionQueue.InteractionList) if (i.Id == sEegOrder) return i;
            return null;
        }

        static void EegPick()
        {
            if (sEegStage == 0)
            {
                if (sEegSim.CurrentInteraction != null && sEegPolls < kEegPatience) return;
                sEegFrom = sEegSim.Position; sEegClicked = false;
                sEegLeft = sEegLot.CurrEggHuntController.NumEggsLeft;
                EegGive(sEegNear);
                sEegStage = 1; sEegPolls = 0;
                return;
            }
            InteractionInstance open = EegOpen();
            if (sEegStage == 1)
            {
                if (open != null)
                {
                    if (sEegClicked) { if (sEegPolls > kEegPatience) sEegWhat = "the order did not end after the click"; return; }
                    if (sEegSim.CurrentInteraction != open || !sEegSim.IsRouting || (sEegSim.Position - sEegFrom).Length() < kEegWalked)
                    {
                        if (sEegPolls > kEegPatience) sEegWhat = "the Sim never walked to the egg";
                        return;
                    }
                    if (Sim.ActiveActor != sEegSim || !Sims3.UI.Responder.Instance.HudModel.CancelInteraction(open.Id)) { sEegWhat = "the game refused the click"; return; }
                    sEegClicked = true; sEegPolls = 0;
                    return;
                }
                if (!sEegClicked) { sEegWhat = "the order ended before the click"; return; }
                bool there = !sEegNear.HasBeenDestroyed;
                EggHuntController h = sEegLot.CurrEggHuntController;
                int left = h == null ? -1 : h.NumEggsLeft;
                bool listed = h != null && EegList(h).Contains(sEegNear), used = there && sEegNear.InUse;
                sEegFirstBug = !there && left == sEegLeft - 1;
                sEegFirstGood = there && listed && !used && left == sEegLeft;
                sEegFirst = "walk clicked away: the egg is still there " + there + ", on the hunt's list " + listed + ", in use " + used + ", eggs of the hunt " + sEegLeft + " -> " + left;
                sEegStage = 2; sEegPolls = 0;
                return;
            }
            if (sEegStage == 2)
            {
                if (sEegSim.CurrentInteraction != null && sEegPolls < kEegPatience) return;
                EegGive(sEegSealed);
                sEegStage = 3; sEegPolls = 0;
                return;
            }
            if (!sEegSealed.HasBeenDestroyed) sEegClosest = Math.Min(sEegClosest, (sEegSim.Position - sEegSealed.Position).Length());
            if (open != null)
            {
                if (sEegPolls > kEegPatience) sEegWhat = sEegFirst + "; the order for the egg nobody can reach did not end";
                return;
            }
            bool gone = sEegSealed.HasBeenDestroyed, reached = sEegClosest < 1.5f;
            sEegBug = sEegFirstBug && gone && !reached;
            sEegGood = sEegFirstGood && gone && !reached;
            sEegWhat = sEegFirst + "; an egg nobody can reach, not cancelled: gone " + gone + ", the Sim got to it " + reached;
        }

        // ---- egghuntlate -------------------------------------------------------------------------------------------------

        static void EegHour(int hour)
        {
            for (int n = 0; SimClock.Hours24 != hour && n < 24; n++) SimClock.AddOneHour();
        }

        static float EegTuned(string field) { return (float)typeof(EggHuntController).GetField(field, kEegAny).GetValue(null); }

        static object EegProgress()
        {
            object sm = typeof(SeasonsManager).GetField("sInstance", kEegAny).GetValue(null);
            object p = sm == null ? null : sm.GetType().GetField("mProgressManager", kEegAny).GetValue(sm);
            if (p == null) throw new McpException("no seasons in this world");
            return p;
        }

        static void EegSetupLot(Dictionary<string, object> r)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP8) || !SeasonsManager.Enabled) throw new McpException("egghuntlate_force needs Seasons");
            Lot best = null;
            int fewest = int.MaxValue;
            Lot known = LotManager.GetLot(sEegLotId);  // the same lot in both arms
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.LotType != LotType.Commercial || l == LotManager.ActiveLot || l.IsBaseCampLotType || l.IsHouseboatLot()) continue;
                if (l.CommercialLotSubType == CommercialLotSubType.kEP10_Diving || l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort) continue;
                if (l.CurrEggHuntController != null || l.GetObjects<SeasonalLotMarker>().Length > 0 || l.GetObjects<EventLotMarker>().Length > 0 || l.GetAllActors().Count > 0) continue;
                int n = l == known ? -1 : l.GetObjects<GameObject>().Length;
                if (n < fewest) { fewest = n; best = l; }
            }
            if (best == null) throw new McpException("egghuntlate_force: no empty community lot without a season marker");
            sEegSet = true;
            sEegLot = best; sEegLotId = best.LotId; sEegSubType = best.CommercialLotSubType; sEegEggs = -1;
            foreach (Lot l in LotManager.AllLots) if (l != null && l.CurrEggHuntController == null) sEegNoHunt.Add(l);

            object pm = EegProgress();
            sEegSeason = new object[kEegSeasonFields.Length];
            for (int i = 0; i < sEegSeason.Length; i++) sEegSeason[i] = pm.GetType().GetField(kEegSeasonFields[i], kEegAny).GetValue(pm);
            bool forced = SeasonsManager.CurrentSeason != Season.Spring || SeasonsManager.ExpectedDaysUntilEndOfSeason < 3f;  // the test takes two mornings at most
            if (forced) SeasonsManager.ForceRequestSeason(Season.Spring);

            best.CommercialLotSubType = CommercialLotSubType.kEP8_Festival;
            best.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects();
            // a marker of a festival lot in town as the model; without one EA's class on the model of an egg
            SeasonalLotMarker[] others = Sims3.Gameplay.Queries.GetObjects<SeasonalLotMarker>();
            IGameObject made = others.Length > 0 ? GlobalFunctions.CreateObjectOutOfWorld(others[0].GetResourceKey())
                : GlobalFunctions.CreateObjectOutOfWorld("EasterEgg", ProductVersion.EP8, "Sims3.Gameplay.Objects.SeasonalLotMarker", null);
            sEegMarker = made as SeasonalLotMarker;
            if (sEegMarker == null) { if (made != null) made.Destroy(); throw new McpException("egghuntlate_force: no season marker could be made"); }
            EegPlace(sEegMarker);
            sEegItem = GlobalFunctions.CreateObjectOutOfWorld("FancyEasterEgg", ProductVersion.EP8) as GameObject;
            if (sEegItem == null) throw new McpException("egghuntlate_force: no spring object could be made");
            EegPlace(sEegItem);
            ((Dictionary<SeasonalLotMarker.LotSeason, List<ObjectGuid>>)sEegItems.GetValue(sEegMarker))[SeasonalLotMarker.LotSeason.Spring].Add(sEegItem.ObjectId);
            sEegMarker.InitialUpdate();  // EA's own last step when Edit Town has placed a lot
            r["lot"] = best.LotId.ToString("X16"); r["season_forced"] = forced; r["marker_model"] = others.Length > 0 ? "of a lot in town" : "of an egg";
        }

        // In a later command than setup: the game's object lists lack what was made in the same one, and EA looks the marker up there.
        static void EegFestival()
        {
            int markers = sEegLot.GetObjects<SeasonalLotMarker>().Length;
            if (sEegLot.GetMetaAutonomyVenueType() != MetaAutonomyVenueType.SpringFestival) throw new McpException("egghuntlate_force: the lot did not become a spring festival (it is " + sEegLot.GetMetaAutonomyVenueType() + ", markers on it " + markers + ", marker shows " + sEegMarker.MarkerSeason + ")");
            if (sEegLot.CurrEggHuntController != null) throw new McpException("egghuntlate_force: the lot has a hunt already");
        }

        static void EegPlace(GameObject o)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(sEegLot.GetCenterPosition()), false) || o.LotCurrent != sEegLot) throw new McpException("egghuntlate_force: no room on the lot");
            o.AddToWorld();
        }

        static int EegEggsOn(Lot l) { return l.GetObjects<EasterEgg>().Length; }

        // EA's refill alarms of this lot's hunts, also those of a hunt the lot no longer has
        static int EegAlarms(Lot l)
        {
            IDictionary all = (IDictionary)typeof(AlarmManager).GetField("mTimers", kEegAny).GetValue(AlarmManager.Global);
            FieldInfo call = null;
            int n = 0;
            foreach (object list in all.Values)
                foreach (object t in (IEnumerable)list)
                {
                    if (call == null) call = t.GetType().GetField("CallBack", kEegAny);
                    Delegate d = call.GetValue(t) as Delegate;
                    EggHuntController h = d == null ? null : d.Target as EggHuntController;
                    if (h != null && h.EggHuntLot == l) n++;
                }
            return n;
        }

        static void EegLate(int[] c)
        {
            if (sEegStage == 0) { EegHour(3); sEegStage = 1; sEegPolls = 0; return; }  // EA's daily clean-up is due now
            if (sEegStage == 1)
            {
                int w = kEegWould[1];
                if (c[w] == sEegBase[w] && c[w + 1] == sEegBase[w + 1] && c[w + 2] == sEegBase[w + 2])
                {
                    if (sEegPolls > kEegPatience) sEegWhat = "EA's daily clean-up passed without a word of the switch";
                    return;
                }
                sEegHunt = sEegLot.CurrEggHuntController;
                EegHour((int)Math.Ceiling(EegTuned("kHourForRespawn")));
                sEegStage = 2; sEegPolls = 0;
                return;
            }
            sEegEggs = EegEggsOn(sEegLot);
            if (sEegHunt != null && sEegEggs == 0 && sEegPolls < kEegPatience) return;
            if (sEegHunt == null && sEegPolls < 10) return;  // as many polls for EA's refill to show that it does not come
            int max = (int)typeof(EggHuntController).GetField("kNumberOfEggsToPlaceMax", kEegAny).GetValue(null);
            sEegBug = sEegHunt == null && sEegEggs == 0;
            sEegGood = sEegHunt != null && sEegEggs > 0 && sEegEggs <= max && sEegHunt.NumEggsLeft == sEegEggs;
            sEegWhat = "a lot made a spring festival in spring, after the daily clean-up and the hour of the refill: it has a hunt " + (sEegHunt != null) + ", eggs on it " + sEegEggs;
        }

        // ---- saves -------------------------------------------------------------------------------------------------------

        static Lot EegSavedLot()
        {
            Lot l = LotManager.GetLot(sEegLotId);
            if (l == null) throw new McpException("egghuntlate_force: the lot of the test is not in this save");
            return l;
        }

        static string EegAfterLoad(bool on, int[] c)
        {
            Lot l = EegSavedLot();
            EggHuntController h = l.CurrEggHuntController;
            int alarms = EegAlarms(l), eggs = EegEggsOn(l), listed = h == null ? 0 : h.NumEggsLeft;
            bool spring = l.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.SpringFestival;
            bool known = sEegEggs < 0 ? eggs == 0 : eggs == sEegEggs;  // before the first refill none, later as many as were saved
            string verdict = !spring || c[kEegWould[1] + 2] > 0 ? "NOBUG" : !on && h == null && alarms == 0 && eggs == 0 ? "BROKEN"
                : on && h != null && alarms == 1 && listed == eggs && known ? "FIXED" : "NOBUG";
            return "egghuntlate afterload (switch " + (on ? "on" : "off") + "): spring festival " + spring + ", it has a hunt " + (h != null) + ", refill alarms " + alarms + ", eggs " + eggs + " (before the save "
                + (sEegEggs < 0 ? "none" : sEegEggs.ToString()) + "), on the hunt's list " + listed + "; verdict: " + verdict;
        }

        // First call: summer, then EA's daily clean-up; polled until EA has ended the hunt.
        static string EegSeasonEnd(bool on, Dictionary<string, object> r)
        {
            Lot l = EegSavedLot();
            if (SeasonsManager.CurrentSeason == Season.Spring)
            {
                SeasonsManager.ForceRequestSeason(Season.Summer);
                EegHour(2); EegHour(3);
            }
            int alarms = EegAlarms(l), eggs = EegEggsOn(l);
            bool hunt = l.CurrEggHuntController != null, over = !hunt && alarms == 0 && eggs == 0;
            r["over"] = over;
            return "egghuntlate season end (switch " + (on ? "on" : "off") + "): season " + SeasonsManager.CurrentSeason + ", it has a hunt " + hunt + ", refill alarms " + alarms + ", eggs " + eggs + "; hunt over: " + (over ? "YES" : "NO");
        }

        // ---- undo --------------------------------------------------------------------------------------------------------

        static void EegDrop()
        {
            sEegBase = null; sEegSet = sEegBug = sEegGood = false; sEegStage = sEegPolls = 0; sEegWhat = sEegFirst = null; sEegLot = null;
            sEegSim = null; sEegNear = sEegSealed = null; sEegMadeHunt = sEegClicked = sEegFirstBug = sEegFirstGood = false; sEegOrder = 0;
            sEegMarker = null; sEegItem = null; sEegHunt = null; sEegSeason = null; sEegNoHunt.Clear();
        }

        static void EegEndHunt(Lot l)
        {
            if (l.CurrEggHuntController == null) return;
            l.CurrEggHuntController.StopAndCleanEggHunt();
            l.CurrEggHuntController = null;
        }

        static void EegUndo()
        {
            if (!sEegSet) { EegDrop(); return; }
            if (sEegSim != null)
            {
                if (!sEegSim.HasBeenDestroyed && sEegBase != null) { sEegSim.InteractionQueue.CancelAllInteractions(); sEegSim.SetPosition(sEegFrom); }
                foreach (EasterEgg e in new EasterEgg[] { sEegNear, sEegSealed }) if (e != null && !e.HasBeenDestroyed) e.Destroy();
                if (sEegMadeHunt) EegEndHunt(sEegLot);
            }
            else
            {
                foreach (Lot l in sEegNoHunt) if (!l.HasBeenDestroyed) EegEndHunt(l);
                if (sEegMarker != null && !sEegMarker.HasBeenDestroyed) sEegMarker.Destroy();
                if (sEegItem != null && !sEegItem.HasBeenDestroyed) sEegItem.Destroy();
                if (sEegSeason != null)
                {
                    object pm = EegProgress();
                    for (int i = 0; i < sEegSeason.Length; i++) pm.GetType().GetField(kEegSeasonFields[i], kEegAny).SetValue(pm, sEegSeason[i]);
                }
                sEegLot.CommercialLotSubType = sEegSubType;
                sEegLot.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects();
            }
            EegDrop();
        }
    }
}
