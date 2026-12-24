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
    //   eggcancelkeep_force: SIMULATED, nobody walks: EA's own order Pick up egg is made (not queued) and EA's own steps after a walk that
    //                        failed are called on it, RemoveEggAndAreMoreEggsAvailable and DestroyObject: once with the reason a cancel leaves
    //                        on the Sim, once with the reason of a failed route. The second egg must go in both arms.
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
        const float kEegFarMin = 12f, kEegFarMax = 25f;
        const int kEegPatience = 60;
        static readonly FieldInfo sEegPlaced = typeof(EggHuntController).GetField("mPlacedEggs", kEegAny);
        static readonly FieldInfo sEegItems = typeof(SeasonalLotMarker).GetField("mSeasonalItems", kEegAny);
        static readonly string[] kEegSeasonFields = { "mPreviousSeason", "mCurrentSeason", "mNextSeason", "mIsEnding", "mStartTime", "mExpectedEndTime", "mProgress" };

        static int[] sEegBase;
        static bool sEegSet, sEegBug, sEegGood;
        static int sEegStage, sEegPolls;
        static string sEegWhat;
        static Lot sEegLot;
        // eggcancelkeep
        static Sim sEegSim;
        static EasterEgg sEegNear, sEegSealed;
        static bool sEegMadeHunt;
        static int sEegLeft, sEegLeftAfter;
        static bool sEegListed;
        static Vector3 sEegFrom;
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

            sEegSealed = EegMakeEgg();
            sEegSealed.SetPosition(sEegNear.Position);
            sEegSealed.AddToWorld();
            r["egg_m"] = Util.Round((sEegNear.Position - s.Position).Length());
            r["own_hunt"] = !sEegMadeHunt;
        }

        // EA's order as the pie menu gives it to the player, not queued; then what its Run does when the walk to the egg failed
        static void EegFailedWalk(EasterEgg egg, ExitReason why)
        {
            Type t = typeof(EasterEgg).GetNestedType("PickUpEgg", BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition def = t == null ? null : t.GetField("Singleton", kEegAny).GetValue(null) as InteractionDefinition;
            if (def == null) throw new McpException("EasterEgg.PickUpEgg not found");
            InteractionInstance order = def.CreateInstance(egg, sEegSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (order == null) throw new McpException("the game made no order Pick up egg");
            sEegSim.ClearExitReasons();
            sEegSim.AddExitReason(why);
            try
            {
                sEegLot.CurrEggHuntController.RemoveEggAndAreMoreEggsAvailable(egg);
                order.DestroyObject(egg);  // EA's method, with our hook
            }
            finally { sEegSim.ClearExitReasons(); }
        }

        static void EegPick()
        {
            if (sEegStage == 0)
            {
                if (sEegSim.CurrentInteraction != null && sEegPolls < kEegPatience) return;  // his exit reasons are used: no other order may run
                if (sEegSim.CurrentInteraction != null) throw new McpException("setup: the active Sim never got free");
                EggHuntController h = sEegLot.CurrEggHuntController;
                sEegLeft = h.NumEggsLeft;
                EegFailedWalk(sEegNear, ExitReason.UserCanceled);
                sEegListed = EegList(h).Contains(sEegNear); sEegLeftAfter = h.NumEggsLeft;
                EegFailedWalk(sEegSealed, ExitReason.RouteFailed);
                sEegStage = 1; sEegPolls = 0;
                return;
            }
            // The game takes a destroyed object away only after the command that asked for it. The second egg was asked for last: when
            // it is gone, the first one had its turn too.
            bool gone = sEegSealed.HasBeenDestroyed;
            if (!gone && sEegPolls < kEegPatience) return;
            bool there = !sEegNear.HasBeenDestroyed, used = there && sEegNear.InUse;
            sEegBug = gone && !there && !sEegListed && sEegLeftAfter == sEegLeft - 1;
            sEegGood = gone && there && sEegListed && !used && sEegLeftAfter == sEegLeft;
            sEegWhat = "SIMULATED, walk clicked away: the egg is still there " + there + ", on the hunt's list " + sEegListed + ", in use " + used + ", eggs of the hunt " + sEegLeft + " -> " + sEegLeftAfter
                + "; an egg nobody can reach, not cancelled: gone " + gone;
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
            sEegBase = null; sEegSet = sEegBug = sEegGood = false; sEegStage = sEegPolls = 0; sEegWhat = null; sEegLot = null;
            sEegSim = null; sEegNear = sEegSealed = null; sEegMadeHunt = false;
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
