using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repros of the docs/984 fixes (2026-12-21, built from code, not yet run in game). Each <Sw>Check has
    // "result": one log line `<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>[, ...]`
    // (DiagLine, read by the queue's logRequire) and "force": builds the bug case with EA's own methods and returns
    // `<sw> force (switch on|off): <facts>; verdict: BROKEN|FIXED|NOBUG|UNEXPECTED`. A setup that cannot be made says
    // UNEXPECTED (missing: ...), so the repro's mustMatch fails the job. Repros: tools/harness/repros.json <sw>-force.
    public static partial class Fixes
    {
        delegate void RwLeaderFn(Sim newLeader, Route r);
        static string RwResult(string sw, bool on, int would, int fixd, int err, string extra)
        {
            int[] c = PatchCounters();
            string s = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                + ", errors " + err + "=" + c[err] + (extra ?? "");
            DiagLine(s);
            return s;
        }

        static string RwForceLine(string sw, bool on, string facts, bool broken, bool fixedNow, string missing)
        {
            string v;
            if (missing.Length > 0) v = "UNEXPECTED (missing: " + missing + ")";
            else if (!on) v = fixedNow ? "UNEXPECTED" : (broken ? "BROKEN" : "NOBUG");
            else v = fixedNow ? "FIXED" : (broken ? "UNEXPECTED" : "NOBUG");
            string s = sw + " force (switch " + (on ? "on" : "off") + "): " + facts + "; verdict: " + v;
            DiagLine(s);
            return s;
        }

        // an NPC: human, teen or older, not household / selectable, optionally with a home lot
        static Sim RwNpc(bool needHome, Sim not)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == not || s.SimDescription == null || !s.IsHuman || !s.SimDescription.TeenOrAbove || IsPlayerSim(s) || s.HasBeenDestroyed) continue;
                if (needHome && s.LotHome == null) continue;
                return s;
            }
            return null;
        }

        // ---- islandmemo -------------------------------------------------------------------------------------------------
        // force: every lot asked twice through the hooked DoesLotHaveUnchartedIslandMarker; off: no hits (EA counts the lot's
        // objects on each ask: BROKEN); on: the second pass hits and every answer equals EA's count (FIXED).
        public static object IslandMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("islandmemo");
            if (what == "result") return RwResult("islandmemo", on, 26221, 6654, 6657, ", calls 6652=" + c[6652] + ", EA calls 6653=" + c[6653]);
            if (what != "force") return "islandmemo <force|result>";
            string missing = sIslandReady ? "" : "islandmemo swaps";
            int lots = 0, diff = 0, hits0 = c[6654], would0 = c[26221];
            try
            {
                if (!GameStates.IsLiveState) missing = EpJoin(missing, "live mode");
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot) continue;
                    lots++;
                    bool a = UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l);
                    bool b = UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l);
                    if (a != b || b != IslandMemoHook.HasOrig(l)) diff++;
                }
                if (lots == 0) missing = EpJoin(missing, "lots");
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            int hits = c[6654] - hits0, would = c[26221] - would0;
            return RwForceLine("islandmemo", on, lots + " lots asked twice: hits +" + hits + ", would +" + would + ", answers that differ from EA " + diff,
                hits == 0 && would > 0, hits > 0 && diff == 0, diff > 0 ? EpJoin(missing, "answers equal to EA") : missing);
        }

        // ---- mailroute ---------------------------------------------------------------------------------------------------
        // force: an NPC and the active (household) Sim each ask Lot.RouteToMailbox(doRoute false) of a lot with no mailbox.
        // EA: PlanToMailbox fails, r stays the unplanned route the VisitLot / Door callers then run (BROKEN); fixed: r null.
        public static object MailRouteCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("mailroute") && ShortcutOn("mailroutehh");
            if (what == "result") return RwResult("mailroute", ShortcutOn("mailroute"), 6642, 6640, 6643, ", household left 6641=" + c[6641]);
            if (what != "force") return "mailroute <force|result>";
            string missing = sMailReady ? "" : "Lot.RouteToMailbox swap";
            int kept = 0, nulls = 0;
            string facts = "";
            try
            {
                Sim hh = Sim.ActiveActor, npc = RwNpc(false, hh);
                if (hh == null) missing = EpJoin(missing, "active Sim");
                if (npc == null) missing = EpJoin(missing, "an NPC");
                Lot lot = null;
                if (hh != null && npc != null)
                    foreach (Lot l in LotManager.AllLots)
                        if (!l.IsWorldLot && l != hh.LotCurrent && l != npc.LotCurrent && l.FindMailbox() == null) { lot = l; break; }
                if (lot == null) missing = EpJoin(missing, "a lot without a mailbox");
                if (missing.Length == 0)
                    foreach (Sim s in new Sim[] { npc, hh })
                    {
                        Route r = null;
                        lot.RouteToMailbox(s, Lot.kMailboxRouteMin, Lot.kMailboxRouteMax, ref r, false);
                        if (r == null) nulls++; else if (!r.PlanResult.Succeeded()) kept++;
                        facts += (facts.Length == 0 ? "" : ", ") + (s == hh ? "household " : "NPC ") + s.FullName + " route " + (r == null ? "null" : (r.PlanResult.Succeeded() ? "planned" : "unplanned kept"));
                    }
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            return RwForceLine("mailroute", on, "lot without a mailbox: " + facts, kept == 2, nulls == 2, missing);
        }

        // ---- lockvisit ---------------------------------------------------------------------------------------------------
        // force: every door of a residential lot nobody of the two lives on is locked to everybody (EA's SetLockType, put back
        // after). For an NPC and the active Sim an autonomous GoToLot to it is built; EA's failed Run on such a lot (route
        // result 18, DestinationPortalLocked) is passed to LockVisitAfter as false, exactly what GoToLotHook does after
        // RunOrig; then LockVisitBefore is asked for the same trip. EA plans it again (BROKEN); fixed: refused at once.
        public static object LockVisitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lockvisit") && ShortcutOn("lockvisithh");
            if (what == "result") return RwResult("lockvisit", ShortcutOn("lockvisit"), 6648, 6646, 6650, ", recorded 6645=" + c[6645] + ", household left 6647=" + c[6647]);
            if (what != "force") return "lockvisit <force|result>";
            string missing = "";
            int refused = 0, planned = 0, rec0 = c[6645];
            List<CommonDoor> locked = new List<CommonDoor>();
            Sim hh = null, npc = null;
            try
            {
                hh = Sim.ActiveActor; npc = RwNpc(false, hh);
                if (hh == null) missing = EpJoin(missing, "active Sim");
                if (npc == null) missing = EpJoin(missing, "an NPC");
                Lot lot = null;
                if (hh != null && npc != null)
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l.IsWorldLot || !l.IsResidentialLot || l == hh.LotHome || l == npc.LotHome || l == hh.LotCurrent || l == npc.LotCurrent) continue;
                        if (l.GetObjects<CommonDoor>().Length == 0) continue;
                        lot = l; break;
                    }
                if (lot == null) missing = EpJoin(missing, "a residential lot with doors");
                if (missing.Length == 0)
                {
                    foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                        if (d.LockType == CommonDoor.tLock.Anybody) { d.SetLockType(CommonDoor.tLock.Nobody); locked.Add(d); }  // EA names who may pass, not who is kept out
                    foreach (Sim s in new Sim[] { npc, hh })
                    {
                        GoToLot g = GoToLot.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true) as GoToLot;
                        if (g == null) { missing = EpJoin(missing, "GoToLot instance"); break; }
                        LockVisitAfter(g, false);
                        if (LockVisitBefore(g)) refused++; else planned++;
                    }
                }
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            finally
            {
                foreach (CommonDoor d in locked) { try { d.SetLockType(CommonDoor.tLock.Anybody); } catch (Exception) { } }
                if (hh != null && hh.SimDescription != null) sLockVisit.Remove(hh.SimDescription.SimDescriptionId);
                if (npc != null && npc.SimDescription != null) sLockVisit.Remove(npc.SimDescription.SimDescriptionId);
            }
            return RwForceLine("lockvisit", on, locked.Count + " doors locked; NPC and household trip after a locked-lot failure: recorded +" + (c[6645] - rec0) + ", refused " + refused + ", planned again " + planned,
                planned == 2, refused == 2, missing);
        }

        // ---- limoleak ----------------------------------------------------------------------------------------------------
        // force: an NPC gets a copy of EA's FortuneTeller career at the ScamArtist limo level (the career's own SetLevelBasic with
        // SharedData's level row; not hired, since a town without the gypsy wagon has no work place for it), then EA's leak site
        // SimRoutingComponent.UpdateRoutingOptionsFromLeader runs for it: GetOwnedAndUsableVehicle builds an out-of-world CarLimo
        // that the site only type-tests. Off: the limo is left (would, BROKEN); on: destroyed when the site returns (FIXED).
        // The career is taken back.
        public static object LimoLeakCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("limoleak");
            if (what == "result") return RwResult("limoleak", on, 6637, 6635, 6638, ", left 6636=" + c[6636]);
            if (what != "force") return "limoleak <force|result>";
            string missing = sLimoReady ? "" : "limoleak swaps";
            int d0 = c[6635], w0 = c[6637];
            string who = "";
            FieldInfo job = typeof(CareerManager).GetField("mJob", BindingFlags.Instance | BindingFlags.NonPublic);
            Sim npc = null;
            bool made = false;
            try
            {
                foreach (Sim s in LotManager.Actors)
                    if (s != null && !IsPlayerSim(s) && LimoScam(s)) { npc = s; break; }
                if (npc == null)
                    foreach (Sim s in LotManager.Actors)
                    {
                        if (s == null || s.SimDescription == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAdult || IsPlayerSim(s) || s.CareerManager == null || s.CareerManager.Occupation != null) continue;
                        if (s.GetReservedVehicle() != null || s.CurrentInteraction is Sim.ISelectVehicleInteraction) continue;  // EA answers with that car first
                        Occupation ea = CareerManager.GetStaticOccupation(OccupationNames.FortuneTeller);
                        Career car = ea != null ? ea.Clone() as Career : null;
                        Dictionary<int, CareerLevel> rows;
                        CareerLevel lvl;
                        if (car == null || car.CareerLevels == null || !car.CareerLevels.TryGetValue("ScamArtist", out rows) || !rows.TryGetValue(FortuneTellerCareer.kLevelNeededForLimoRide, out lvl)) { missing = EpJoin(missing, "FortuneTeller career"); break; }
                        MethodInfo set = typeof(Career).GetMethod("SetLevelBasic", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (set == null || job == null) { missing = EpJoin(missing, "Career.SetLevelBasic, CareerManager.mJob"); break; }
                        car.OwnerDescription = s.SimDescription;
                        set.Invoke(car, new object[] { lvl });
                        job.SetValue(s.CareerManager, car);
                        npc = s; made = true;
                        if (!LimoScam(s)) missing = EpJoin(missing, "a scam artist with a limo");
                        break;
                    }
                if (npc == null) missing = EpJoin(missing, "an NPC as ScamArtist level " + FortuneTellerCareer.kLevelNeededForLimoRide);
                MethodInfo site = typeof(SimRoutingComponent).GetMethod("UpdateRoutingOptionsFromLeader", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Sim), typeof(Route) }, null);
                if (site == null) missing = EpJoin(missing, "SimRoutingComponent.UpdateRoutingOptionsFromLeader");
                if (missing.Length == 0)
                {
                    int left = c[6636], err = c[6638];
                    ((RwLeaderFn)Bind(typeof(RwLeaderFn), npc.SimRoutingComponent, site))(npc, npc.CreateRoute());  // not Invoke: RworldLeads.cs hooks it
                    left = c[6636] - left; err = c[6638] - err;
                    Vehicle own = npc.GetOwnedAndUsableVehicle(npc.LotHome, false, false, false, true);
                    who = npc.FullName + " (in use after all " + left + ", errors " + err + ", his vehicle " + (own == null ? "none" : own.GetType().Name + ", in the world " + own.InWorld + ", goes with its user " + own.DestroyOnRelease + ", driver " + (own.Driver != null)) + ")";
                    if (own is CarLimo && !own.InWorld) own.Destroy();
                }
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + (e.InnerException != null ? e.InnerException.GetType().Name : e.GetType().Name)); }
            finally { if (made) job.SetValue(npc.CareerManager, null); }
            int destroyed = c[6635] - d0, would = c[6637] - w0;
            return RwForceLine("limoleak", on, "scam artist " + who + " leader route options: limos left (would) +" + would + ", destroyed +" + destroyed,
                would > 0, destroyed > 0, missing);
        }

        // ---- vehpick (VehPickCheck force) --------------------------------------------------------------------------------
        // force: an NPC with a home lot and the active Sim each get a new AdultBicycle (EA's street-bike resource with the
        // ownable class, owner lot = the Sim's home, in its inventory) as preferred vehicle, then GetOwnedAndUsableVehicle
        // with bAllowBikes false. EA's preferred branch tests the bike rule on reservedVehicle (null), so it answers the bike
        // (BROKEN); fixed: another vehicle or none. Preferred vehicle put back, bikes destroyed.
        // Control in the same call: with bAllowBikes true the same bike must be the answer, so every test of
        // Sim.CanUseVehicleRightNow passes; else the next NPC is tried, and for the household Sim (or when no NPC is left) the
        // setup is refused and the line names the failing test. simler90's core
        // mod replaces this method and tests preferredVehicle there [verified, decompiled], so with it loaded the off arm
        // reads NOBUG and says so: EA's bug shows only in a load without that mod.
        static string VpRefusal(Sim s, Bicycle bike)
        {
            IOwnableVehicle v = (IOwnableVehicle)bike;
            if (!v.CanBeUsedBy(s, false)) return "CanBeUsedBy (age or owner lot)";
            if (v.InUse) return "InUse";
            if (v.InteractionsDisabled) return "InteractionsDisabled";
            if (s.IsNPC && !v.IsPermittedForNPCUseInCurrentWorld()) return "not permitted for NPCs in this world";
            if (v.PendingUse) return "PendingUse";
            if (v.GetOwnerLot() != s.LotHome) return "owner lot";
            if (v.InInventory && (v.ItemComp == null || v.ItemComp.InventoryParent != s.Inventory)) return "another inventory";
            return "an earlier branch answered";
        }

        static object VehPickForce()
        {
            bool on = ShortcutOn("vehpick") && ShortcutOn("vehpickhh");
            string missing = sVehPickReady ? "" : "Sim.GetOwnedAndUsableVehicle swap";
            int bikeAnswers = 0, asked = 0;
            string facts = "";
            try
            {
                Sim hh = Sim.ActiveActor;
                if (hh == null || hh.LotHome == null || !hh.SimDescription.TeenOrAbove) missing = EpJoin(missing, "active teen-or-older Sim with a home");
                List<Sim> who = new List<Sim> { hh };
                foreach (Sim s in LotManager.Actors)
                    if (s != null && s != hh && s.SimDescription != null && s.IsHuman && s.SimDescription.TeenOrAbove && !IsPlayerSim(s) && !s.HasBeenDestroyed && s.LotHome != null && s.Inventory != null) who.Add(s);
                string refused = "an NPC with a home";
                if (missing.Length == 0)
                    foreach (Sim s in who)
                    {
                        if (asked == 2) break;
                        Bicycle bike = GlobalFunctions.CreateObjectOutOfWorld("BicycleAdultStreet", "Sims3.Gameplay.Objects.Vehicles.AdultBicycle", null) as Bicycle;
                        if (bike == null || !(bike is IOwnableVehicle)) { missing = EpJoin(missing, "AdultBicycle"); if (bike != null) bike.Destroy(); break; }
                        IOwnableVehicle old = s.GetPreferredVehicle();
                        bool answered = false;
                        try
                        {
                            bike.SetOwnerLot(s.LotHome);
                            if (!s.Inventory.TryToAdd(bike)) { missing = EpJoin(missing, "room for the bike in the inventory"); break; }
                            s.SetPreferredVehicle(bike as IOwnableVehicle);
                            Vehicle ctl = s.GetOwnedAndUsableVehicle(s.LotCurrent, false, true, false, false);
                            if (!ReferenceEquals(ctl, bike))
                            {
                                refused = (s == hh ? "household" : "NPC") + " bike usable with bikes allowed, refused by " + VpRefusal(s, bike);
                                if (ctl != null && ctl.DestroyOnRelease && !ctl.InWorld) ctl.Destroy();
                                if (s != hh) continue;
                                break;
                            }
                            Vehicle v = s.GetOwnedAndUsableVehicle(s.LotCurrent, false, false, false, false);
                            answered = ReferenceEquals(v, bike);
                            if (v != null && !answered && v.DestroyOnRelease && !v.InWorld) v.Destroy();
                        }
                        finally
                        {
                            s.SetPreferredVehicle(old);
                            if (bike.InInventory) s.Inventory.TryToRemove(bike);
                            bike.Destroy();
                        }
                        asked++;
                        if (answered) bikeAnswers++;
                        facts += (facts.Length == 0 ? "" : ", ") + (s == hh ? "household" : "NPC") + " bikes-allowed ask answered it True, no-bike ask answered the preferred bike " + answered;
                    }
                if (missing.Length == 0 && asked < 2) missing = refused;
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            if (TwmSimler()) facts += (facts.Length == 0 ? "" : ", ") + "simler90 core mod loaded (its method already tests the preferred vehicle, EA's bug cannot show)";
            return RwForceLine("vehpick", on, facts, asked == 2 && bikeAnswers == 2, asked == 2 && bikeAnswers == 0, missing);
        }
    }
}
