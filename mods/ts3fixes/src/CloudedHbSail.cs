using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Houseboat sailing on clouded units, option B (docs/394 §15, kCloudedHbSail, default ON per Rodney 12-10/12-11; needs
    // kCloudedHouseboats): an NPC houseboat's port lot clouds with its hull and gangway kept live (keep row), the hull's deck lot clouds.
    // EA's own sail alarm finds no crew on a born deck, so a stand-in rolls EA's odds and sails the hull driverless (EA's ReturnToPort
    // with no driver) to a live port. A save snaps a boat still under way onto its port's docking slot (Rodney 12-11). Household and
    // selected Sims get the helm's sail entries on the live hull (EA's own names); a pick waits for a trip to dock (<= 30 sim-min, then
    // snap), pages the unit in and pushes the real helm entry. Household boats, household ports and unknown scope never sail here.
    // kHbDockDoubleBookFix (EA bug, default ON, independent of clouding): Houseboat.SetPortGangway refuses a gangway another live hull
    // already names as its port; the refused boat keeps its old port, so EA's ReturnToPort continuation sails it home.
    public static partial class Fixes
    {
        const int kHsTrips = 6251, kHsRefused = 6252, kHsArrived = 6253, kHsFailed = 6254, kHsSaveSnap = 6255, kHsHhWait = 6256,
            kHsHhSnap = 6257, kHsRolls = 6258, kHsDoubleBook = 6259, kHsDisposePage = 6260, kHsHandPushed = 6261, kHsHandDropped = 6262,
            kHsH0 = 6263, kHsKept = 6264;

        static bool HsOn() { return HbOn() && Instantiator.kCloudedHbSail; }

        // mark time: unit -> {hull id, gangway id} of an NPC sailing unit (cleared with the other unit maps)
        static readonly Dictionary<int, ulong[]> sHsSail = new Dictionary<int, ulong[]>();
        sealed class HsTrip { public Houseboat Hull; public Gangway Dest; public bool Snapped; }
        static readonly Dictionary<ulong, HsTrip> sHsTrips = new Dictionary<ulong, HsTrip>();
        static int sHsLines;

        static void HsLog(string s) { if (sHsLines++ < 120) CbLogBoth(s); }

        static void ApplyHbSail()
        {
            if (Instantiator.kHbDockDoubleBookFix)
            {
                // ONE SetPortGangway swap: the check runs inside CloudedBorn.cs CbPortHook.PortHook (swap-stack-audit kOneSwap)
                TunedLog("kHbDockDoubleBookFix", true, "Houseboat.SetPortGangway (CbPortHook)");
            }
            if (!Instantiator.kCloudedHbSail || !Instantiator.kCloudedHouseboats) return;
            TunedLog("kCloudedHbSail", true, "Houseboat.NpcMovePortCallback, Houseboat.Dispose");
            if (Instantiator.kCloudedHbSailLive) TunedLog("kCloudedHbSailLive", true, "unit re-cloud keeps the hull live");
            Patch(typeof(Houseboat), "NpcMovePortCallback", typeof(HsHullHook), "NpcMoveHook", "NpcMoveOrig");
            Patch(typeof(Houseboat), "Dispose", typeof(HsHullHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(Gangway), "Dispose", typeof(HsGangwayHook), "DisposeHook", "DisposeOrig");
            World.OnWorldLoadFinishedEventHandler -= HsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += HsWorldLoaded;
        }

        // ---- keep row (HbBuildUnits / HbMarkUnits) ----
        static void HsMarkUnit(int unit, Houseboat hull, Gangway g, Lot hbLot, bool hullHh)
        {
            if (!HsOn() || hbLot == null || hbLot.Household == null) return;   // vacant boats stay whole (stand-in visual)
            int w = HbSailCore.Gate(true, hullHh, false, true, true, false, false, true, true);
            if (w != HbSailCore.kOk) { HsLog("hbsail: unit=" + unit + " not sailing: " + HbSailCore.Why(w)); return; }
            sHsSail[unit] = new ulong[] { hull.ObjectId.Value, g.ObjectId.Value };
        }

        // every dock object clouds except the hull, the gangway and what hangs under them (CloudedBorn keep-row Mark(6) pattern)
        static void HsKeepDock(Lot dock, ulong id, ulong[] sail)
        {
            int ok = 0, kept = 0;
            foreach (GameObject o in dock.GetObjects<GameObject>())
            {
                if (o == null || o is Sim) continue;
                if (HsUnder(o, sail)) { kept++; continue; }
                if (CloudedIc.Mark(6, Lo(id), Hi(id), Lo(o.ObjectId.Value), Hi(o.ObjectId.Value), 0, 0) > 0) ok++;
            }
            PatchCounters()[kHsKept]++;
            HsLog("hbsail: keep port lot=0x" + id.ToString("X16") + " clouded=" + ok + " kept=" + kept + " hull=0x" + sail[0].ToString("X16"));
        }

        static bool HsUnder(GameObject o, ulong[] sail)
        {
            GameObject p = o;
            for (int i = 0; p != null && i < 16; i++, p = p.Parent as GameObject)
                if (p.ObjectId.Value == sail[0] || p.ObjectId.Value == sail[1]) return true;
            return false;
        }

        // ---- world load: hand-off entry on live hulls, H0 probe per born deck ----
        static void HsWorldLoaded(object sender, EventArgs e)
        {
            sHsTrips.Clear(); sHsLines = 0;
            if (!HsOn()) return;
            try
            {
                foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                {
                    if (h == null) continue;
                    h.AddInteraction(HsHelmHandOff.Singleton, true);
                    ulong lot = h.GetHouseboatLotId();
                    if (CbIndex(lot) < 0) continue;
                    PatchCounters()[kHsH0]++;
                    ulong hid = h.ObjectId.Value;
                    HsLog("hbsail: H0 lot=0x" + lot.ToString("X16") + " hull=0x" + hid.ToString("X16") + " bits=" + CloudedIc.Mark(14, Lo(lot), Hi(lot), Lo(hid), Hi(hid), 0, 0));
                }
            }
            catch (Exception x) { HsLog("hbsail: world load threw " + x.GetType().Name); }
        }

        static bool HsDeckBorn(Houseboat h) { return h != null && CbIndex(h.GetHouseboatLotId()) >= 0; }

        // ---- stand-in sail alarm: EA's NpcMovePortCallback re-armed and returned (no crew on a born deck); mirror its odds ----
        static void HsStandIn(Houseboat h, bool force)
        {
            if (!HsOn() || !HsDeckBorn(h) || sHsTrips.ContainsKey(h.ObjectId.Value)) return;
            Lot l = h.GetHouseboatLot();
            Household hh = l == null ? null : l.Household;
            if (hh == null || HbHullHousehold(h)) return;
            bool atSea = h.CurrentStatus == Houseboat.Status.StationaryAtSea;
            bool fires = force || HbSailCore.Fires(RandomUtil.GetFloat(1f), HbSailCore.kDailyChance);
            if (!fires && !atSea) return;
            PatchCounters()[kHsRolls]++;
            Lot dest = fires ? Helm.GetRandomValidPortForHousehold(hh) : null;
            Gangway g = dest != null ? dest.GetGangway() : null;
            if (g == null) g = h.GetPortGangway();   // at sea with no pick: home
            int w = HbSailCore.Gate(true, false, HsHhInvolved(h, g), GameStates.IsLiveState, true, HsOddSim(h), false, true,
                g != null && HbSailCore.PortFree(HsGangwayHull(g), HsOtherClaims(h, g) ? 1 : 0, 0, h.ObjectId.Value));
            if (w != HbSailCore.kOk) { PatchCounters()[kHsRefused]++; HsLog("hbsail: hull=0x" + h.ObjectId.Value.ToString("X16") + " stays: " + HbSailCore.Why(w)); return; }
            HsStartTrip(h, g);
        }

        static ulong HsGangwayHull(Gangway g) { Houseboat b = g.GetHouseboat(); return b == null ? 0UL : b.ObjectId.Value; }

        // unreadable = involved (unknown scope counts as household)
        static bool HsHhInvolved(Houseboat h, Gangway dest)
        {
            try
            {
                if (dest != null && dest.LotCurrent != null && HbPortHousehold(dest.LotCurrent)) return true;
                Lot from = h.GetPortLot();
                if (from != null && HbPortHousehold(from)) return true;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && HouseholdExempt(s) && (s.LotCurrent == h.GetHouseboatLot() || s.Posture is Helm.HelmPosture)) return true;
                return false;
            }
            catch (Exception) { return true; }
        }

        // a Sim on the deck lot or with an interaction on the helm or hull (unreadable = odd)
        static bool HsOddSim(Houseboat h)
        {
            Lot l = h.GetHouseboatLot();
            if (l != null && l.GetObjects<Sim>().Length > 0) return true;
            Dictionary<ObjectGuid, bool> q = HbHelmQueued();
            return q == null || q.ContainsKey(h.ObjectId);
        }

        static bool HsOtherClaims(Houseboat me, Gangway g)
        {
            foreach (Houseboat b in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                if (b != null && b != me && !b.HasBeenDestroyed && b.GetPortGangway() == g) return true;
            return false;
        }

        // ---- test entry (reflect_call Ts3Fixes.Fixes.HbSailCheck), read-only except "sail" ----
        //   "status": the 6251-6264 counters and the running trips.  "sail": the stand-in roll forced on the first docked born-deck NPC
        //   hull (same gate as the alarm, one trip).  "helm": our hand-off label next to EA's own name from a live helm, per EA helm entry.
        public static string HbSailCheck(string op)
        {
            try
            {
                if (op == "status")
                {
                    int[] c = PatchCounters();
                    return "hbsail: status trips=" + c[kHsTrips] + " refused=" + c[kHsRefused] + " arrived=" + c[kHsArrived] + " failed=" + c[kHsFailed] + " savesnap=" + c[kHsSaveSnap]
                        + " rolls=" + c[kHsRolls] + " doublebook=" + c[kHsDoubleBook] + " disposepage=" + c[kHsDisposePage] + " handpushed=" + c[kHsHandPushed] + " handdropped=" + c[kHsHandDropped]
                        + " h0=" + c[kHsH0] + " kept=" + c[kHsKept] + " running=" + sHsTrips.Count;
                }
                if (op == "h0") return HsH0Check();
                if (op == "pairs") return HsPairs();
                if (op == "sail")
                {
                    if (!HsOn()) return "hbsail: sail REFUSED switch off";
                    foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    {
                        if (h == null || h.HasBeenDestroyed || !h.IsDocked || !HsDeckBorn(h) || HbHullHousehold(h)) continue;
                        int before = PatchCounters()[kHsTrips] + PatchCounters()[kHsRefused];
                        HsStandIn(h, true);
                        if (PatchCounters()[kHsTrips] + PatchCounters()[kHsRefused] == before) continue;   // no pick or no household on this deck
                        return "hbsail: sail forced hull=0x" + h.ObjectId.Value.ToString("X16") + " trips=" + PatchCounters()[kHsTrips] + " refused=" + PatchCounters()[kHsRefused];
                    }
                    return "hbsail: sail REFUSED no docked NPC hull with a born deck";
                }
                if (op == "helm")
                {
                    Sim a = Sim.ActiveActor;
                    Helm real = null;
                    foreach (Helm hm in Sims3.Gameplay.Queries.GetObjects<Helm>()) { real = hm; break; }
                    if (a == null || real == null) return "hbsail: helm REFUSED no active Sim or no live helm";
                    int n = 0, bad = 0; string all = "";
                    foreach (InteractionDefinition d in HsHelmDefs())
                    {
                        string ours = HsEaName(a, null, d);
                        string ea = null;
                        try { ea = d.GetInteractionName(a, real, new InteractionObjectPair(d, real)); } catch (Exception) { }
                        bool same = !string.IsNullOrEmpty(ours) && ours == ea;
                        n++; if (!same) bad++;
                        all += " [" + d.GetType().Name + " ours='" + ours + "' ea='" + ea + "']";
                    }
                    return "hbsail: helm labels defs=" + n + " differ=" + bad + all;
                }
                return "hbsail: unknown op " + op;
            }
            catch (Exception x) { return "hbsail: check " + op + " threw " + x.GetType().Name; }
        }

        // ---- trip: EA's own driverless LeavePort / ReturnToPort on a task fiber (both block on DoRoute) ----
        static void HsStartTrip(Houseboat h, Gangway dest)
        {
            HsTrip t = new HsTrip { Hull = h, Dest = dest };
            sHsTrips[h.ObjectId.Value] = t;
            PatchCounters()[kHsTrips]++;
            HsLog("hbsail: trip hull=0x" + h.ObjectId.Value.ToString("X16") + " to lot=0x" + (dest.LotCurrent == null ? 0UL : dest.LotCurrent.LotId).ToString("X16"));
            Simulator.AddObject(new LoopTask(delegate { HsRunTrip(t); }));
        }

        static void HsRunTrip(HsTrip t)
        {
            bool ok = false;
            Houseboat h = t.Hull;
            try
            {
                if (h.IsDocked && h.GetPortGangway() == t.Dest) { ok = true; return; }
                if (h.IsDocked && !h.LeavePort(null)) return;
                if (t.Dest != h.GetPortGangway()) h.SetPortGangway(t.Dest);   // through the double-book guard: refused = sails home
                ok = h.ReturnToPort(null);
            }
            catch (Exception x) { HsLog("hbsail: trip threw " + x.GetType().Name); }
            finally
            {
                sHsTrips.Remove(h.ObjectId.Value);
                if (t.Snapped) { }
                else if (ok) PatchCounters()[kHsArrived]++;
                else { PatchCounters()[kHsFailed]++; HsSnap(h); }   // a failed route never leaves a born deck at sea
                HsLog("hbsail: trip end hull=0x" + h.ObjectId.Value.ToString("X16") + (t.Snapped ? " snapped" : ok ? " docked" : " failed"));
            }
        }

        // put the hull on its port's docking slot (Gangway create pattern); false = no port
        static bool HsSnap(Houseboat h)
        {
            try
            {
                Gangway g = h.GetPortGangway();
                if (g == null || h.HasBeenDestroyed) return false;
                h.CancelAutopilot();
                if (h.CurrentRoute != null) h.CurrentRoute.Stop(StopMode.kStop_Soft);
                Slot s = HouseboatUtils.GetInfo(h.Size).DockingSlot;
                h.SetPosition(g.GetPositionOfSlot(s));
                h.SetForward(g.GetForwardOfSlot(s));
                h.SetDocked();
                return true;
            }
            catch (Exception x) { HsLog("hbsail: snap threw " + x.GetType().Name); return false; }
        }

        static bool HsSnapTrip(ulong hull)
        {
            HsTrip t;
            if (!sHsTrips.TryGetValue(hull, out t)) return false;
            t.Snapped = true;
            return HsSnap(t.Hull);
        }

        // CslBeforeSave, first: a save cannot advance sim time, so every boat still under way snaps to its port (Rodney 12-11)
        static void HsBeforeSave()
        {
            if (sHsTrips.Count == 0) return;
            foreach (ulong id in new List<ulong>(sHsTrips.Keys))
                if (HsSnapTrip(id)) PatchCounters()[kHsSaveSnap]++;
        }

        // ---- hooks ----
        public class HsHullHook
        {
            // kHbDockDoubleBookFix check, called from CbPortHook.PortHook (CloudedBorn.cs) before the original: true = refused
            public static bool DoubleBookRefused(Houseboat me, Gangway gangway)
            {
                if (gangway == null || me == null || !Instantiator.kHbDockDoubleBookFix) return false;
                ulong other = 0;
                foreach (Houseboat b in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    if (b != null && b != me && !b.HasBeenDestroyed && b.GetPortGangway() == gangway) { other = b.ObjectId.Value; break; }
                if (HbSailCore.MayClaimGangway(other, me.ObjectId.Value, false)) return false;
                PatchCounters()[kHsDoubleBook]++;
                HsLog("hbsail: double-book refused hull=0x" + me.ObjectId.Value.ToString("X16") + " gangway held by 0x" + other.ToString("X16"));
                return true;
            }

            public void NpcMoveHook()
            {
                NpcMoveOrig();
                try { HsStandIn((Houseboat)(object)this, false); } catch (Exception x) { HsLog("hbsail: stand-in threw " + x.GetType().Name); }
            }
            public void NpcMoveOrig() { }   // receives Houseboat.NpcMovePortCallback's original body

            public void DisposeHook()
            {
                Houseboat me = (Houseboat)(object)this;
                try
                {
                    ulong lot = HsLiveOn() && HsTwinHull(me) ? 0UL : me.GetHouseboatLotId();
                    if (HbOn() && CbIndex(lot) >= 0) { PatchCounters()[kHsDisposePage]++; HbPageUnit(lot, HbUnitBorn(lot), "hbsail hull dispose"); }
                }
                catch (Exception x) { HsLog("hbsail: dispose page-in threw " + x.GetType().Name); }
                DisposeOrig();
            }
            public void DisposeOrig() { }   // receives Houseboat.Dispose's original body (deletes the deck lot)
        }

        // ---- helm hand-off (household / selected / unknown-scope Sims, deck clouded) ----
        static InteractionDefinition[] sHsHelmDefs;
        static InteractionDefinition[] HsHelmDefs()
        {
            if (sHsHelmDefs != null) return sHsHelmDefs;
            List<InteractionDefinition> l = new List<InteractionDefinition>();
            l.Add(Helm.MoveToPort.Singleton);
            l.Add(Helm.ReturnToPort.Singleton);
            try   // GoCruising is a private nested class; its Singleton field is public
            {
                Type t = typeof(Helm).GetNestedType("GoCruising", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                InteractionDefinition d = f == null ? null : f.GetValue(null) as InteractionDefinition;
                if (d != null) l.Add(d);
            }
            catch (Exception) { }
            return sHsHelmDefs = l.ToArray();
        }

        // EA's own name for the helm entry (no target: the name keys on the Helm type); null = not listed
        static string HsEaName(Sim actor, Houseboat hull, InteractionDefinition ea)
        {
            try { return ea.GetInteractionName(actor, null, new InteractionObjectPair(ea, hull)); }
            catch (Exception) { return null; }
        }

        static bool HsHandOffRun(Sim actor, Houseboat hull, InteractionDefinition ea, InteractionInstance self)
        {
            ulong id = hull.ObjectId.Value;
            if (sHsTrips.ContainsKey(id))
            {
                PatchCounters()[kHsHhWait]++;
                float t0 = SimClock.ElapsedTime(TimeUnit.Minutes);
                while (sHsTrips.ContainsKey(id) && SimClock.ElapsedTime(TimeUnit.Minutes) - t0 < (float)HbSailCore.kSeenWaitCapMinutes)
                    Simulator.Sleep(10);
                if (sHsTrips.ContainsKey(id) && HsSnapTrip(id)) PatchCounters()[kHsHhSnap]++;
            }
            ulong lot = hull.GetHouseboatLotId();
            if (CbIndex(lot) >= 0) HbPageUnit(lot, HbUnitBorn(lot), "hbsail helm hand-off");
            Helm helm = Helm.GetPreferredHelm(actor, hull.GetHouseboatLot());
            if (helm != null)
            {
                string want = ea.GetType().FullName;
                foreach (InteractionObjectPair iop in helm.GetAllInteractionsForActor(actor))
                    if (iop != null && iop.InteractionDefinition != null && iop.InteractionDefinition.GetType().FullName == want
                        && self.TryPushAsContinuation(iop.InteractionDefinition, helm))
                    {
                        PatchCounters()[kHsHandPushed]++;
                        return true;
                    }
            }
            PatchCounters()[kHsHandDropped]++;
            HsLog("hbsail: hand-off dropped " + ea.GetType().FullName + (helm == null ? " (no helm)" : " (real Test refused)"));
            return false;
        }

        public sealed class HsHelmHandOff : Interaction<Sim, Houseboat>
        {
            public static readonly InteractionDefinition Singleton = new Definition(null);

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Houseboat, HsHelmHandOff>
            {
                public readonly InteractionDefinition Ea;   // null = the lister
                public Definition(InteractionDefinition ea) { Ea = ea; }

                protected override bool Test(Sim actor, Houseboat target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
                {
                    return !isAutonomous && HsOn() && actor != null && HouseholdExempt(actor) && HsDeckBorn(target);
                }

                protected override string GetInteractionName(Sim actor, Houseboat target, InteractionObjectPair iop)
                {
                    return Ea == null ? string.Empty : HsEaName(actor, target, Ea) ?? string.Empty;
                }

                protected override void AddInteractions(InteractionObjectPair iop, Sim actor, Houseboat target, List<InteractionObjectPair> results)
                {
                    if (Ea != null) { base.AddInteractions(iop, actor, target, results); return; }
                    foreach (InteractionDefinition d in HsHelmDefs())
                        if (!string.IsNullOrEmpty(HsEaName(actor, target, d))) results.Add(new InteractionObjectPair(new Definition(d), target));
                }
            }

            protected override bool Run()
            {
                Definition d = InteractionDefinition as Definition;
                return d != null && d.Ea != null && HsHandOffRun(Actor, Target, d.Ea, this);
            }
        }
    }
}
