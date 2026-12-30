using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Sailing from a live unit (docs/394 §15 option B; kCloudedHbSailLive, default OFF; needs kCloudedHbSail and native RecloudKeep=1 +
    // KeepObjects=1): the unit re-cloud of an NPC-owned boat keeps its hull, its gangway and what is slotted under them live, so EA's
    // autopilot can sail the hull while the deck and the dock are clouded. Off: the whole unit goes out and pages in before it departs.
    // Household, selected-Sim and unknown-scope boats, ports and passengers: refused by RcUnitGate (the re-cloud) and HsStandIn (the trip).
    public static partial class Fixes
    {
        sealed class HsKeep { public ulong Hull, Gangway, PortNow; public Dictionary<ulong, bool> Kept, Rh; public Vector3 Pos; }   // Rh: the kept rabbit-hole set of the port (docs/1003 sec. 11), null = none
        static readonly Dictionary<ulong, HsKeep> sHsKeepPort = new Dictionary<ulong, HsKeep>();   // port lot -> its live hull (memory only)

        static bool HsLiveOn() { return HsOn() && Instantiator.kCloudedHbSailLive && RkNativeOn(); }

        // slot parents up to a root (native-only effects have no script object, so no GameObject walk)
        static bool HsSlotUnder(ulong o, HsKeep k)
        {
            for (int i = 0; o != 0 && i < 16; i++, o = RcSlotParent(o))
                if (o == k.Hull || o == k.Gangway || RcObj(o) is Houseboat) return true;   // any live hull: a boat visiting the clouded dock
            return false;
        }

        // RcOutIter of a sail port: the ids that stay live; null = kept set ok, else the refusal
        static string HsKeepPlan(ulong port, List<ulong> vector, out Dictionary<ulong, bool> kept)
        {
            kept = new Dictionary<ulong, bool>();
            HsKeep k = sHsKeepPort[port];
            foreach (ulong o in vector)
            {
                if (!HsSlotUnder(o, k)) continue;
                var g = RcObj(o);
                if (g is Sims3.Gameplay.Actors.Sim) return "a Sim is on the hull or gangway";
                if (g != null && g.Inventory != null && g.Inventory.InventoryItems.Count > 0) return "kept " + g.GetType().Name + " holds an inventory";
                kept[o] = true;
            }
            if (kept.Count == 0 || kept.Count >= vector.Count) return "sail keep set empty or the whole lot";
            if (!sRvQuiet) { k.Kept = kept; k.Rh = RkOn(port) ? sRkKeep : null; }   // docs/12387: the visitor counter only asks
            return null;
        }

        // after RkRegister, before the page-out opens: name every kept id to native so that no record of it is written; null = ok.
        // A page-in of that page then creates no second hull or gangway, so EA's Dispose of one (it deletes the deck lot) cannot run
        static string HsRegisterOmit(ulong port, List<ulong> drop)
        {
            HsKeep k;
            if (!sHsKeepPort.TryGetValue(port, out k)) return null;
            int bad = 0;
            foreach (ulong o in drop)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
                object t = p == null ? null : p.Target;
                var g = t as GameObject;   // a destroyed object still counts: its record is in the lot vector
                if (HbSailCore.DropUnsafe(o, k.Hull, k.Gangway, p != null, t != null, t is Houseboat || t is Gangway, g == null ? o : g.ObjectId.Value)) bad++;
            }
            uint lo = Lo(port), hi = Hi(port);
            foreach (ulong o in k.Kept.Keys) CloudedIc.RcKeep(5, lo, hi, Lo(o), Hi(o));
            // a hull that is not in the lot's vector (docs/370 §206) is neither written nor dropped: as safe as a kept one
            int w = HbSailCore.PageOut(k.Kept.ContainsKey(k.Hull) || !drop.Contains(k.Hull), k.Kept.ContainsKey(k.Gangway), bad,
                k.Kept.Count, CloudedIc.RcKeep(6, lo, hi, 0, 0));
            HsLog("hbsail: page omit port=0x" + port.ToString("X16") + " kept=" + k.Kept.Count + " why=" + w);
            return w == HbSailCore.kPageOk ? null : "sail page would hold a hull or gangway (" + w + ")";
        }

        static List<ulong> HsLotKept(ulong port, HsKeep k)
        {
            List<ulong> r = new List<ulong>();
            int n = CloudedIc.LotCount(Lo(port), Hi(port));
            for (int i = 0; i < n; i++)
            {
                r.Add(CloudedIc.LotObject(Lo(port), Hi(port), i));
            }
            return CloudedRhCloudCore.KeptNow(r, delegate (ulong o) { return (k.Kept != null && k.Kept.ContainsKey(o)) || HsSlotUnder(o, k); }, k.Rh);
        }

        // RcBeforePageIn: the boat may have sailed (or another one docked), so native's kept count is read again (else it answers -7)
        static void HsBeforePageIn(ulong port)
        {
            HsKeep k;
            if (!sHsKeepPort.TryGetValue(port, out k)) return;
            Houseboat h = RcObj(k.Hull) as Houseboat;
            Gangway g = h == null ? null : h.GetPortGangway();
            k.PortNow = g == null ? 0UL : g.ObjectId.Value;
            int n = HsLotKept(port, k).Count;
            int rc = CloudedIc.RcKeep(4, Lo(port), Hi(port), (uint)n, 0);
            HsLog("hbsail: live page-in port=0x" + port.ToString("X16") + " kept=" + n + " rc=" + rc + (rc == n ? "" : " FAIL recount"));
        }

        // RcFinish of a sail port: the kept ids and whatever rides a live hull there are not the page's business
        static Dictionary<ulong, bool> HsSkip(ulong port)
        {
            HsKeep k;
            if (!sHsKeepPort.TryGetValue(port, out k)) return null;
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            if (k.Kept != null) foreach (ulong o in k.Kept.Keys) r[o] = true;
            if (k.Rh != null) foreach (ulong o in k.Rh.Keys) r[o] = true;
            foreach (ulong o in HsLotKept(port, k)) r[o] = true;
            return r;
        }

        // a port cleared by anything during the page-in is put back (the page holds no twin gangway: HsRegisterOmit)
        static void HsFinish(ulong port, int rc)
        {
            HsKeep k;
            if (!sHsKeepPort.TryGetValue(port, out k) || (rc != 0 && rc != -21)) return;
            sHsKeepPort.Remove(port);
            Houseboat h = RcObj(k.Hull) as Houseboat;
            if (h == null || k.PortNow == 0 || h.GetPortGangway() != null) return;
            Gangway g = RcObj(k.PortNow) as Gangway;
            if (g != null) h.SetPortGangway(g);
            HsLog("hbsail: live port put back hull=0x" + k.Hull.ToString("X16") + " ok=" + (h.GetPortGangway() != null));
        }

        // second layer: Houseboat.Dispose of any hull whose deck lot another live hull names must not delete that lot or unpair its gangway
        static bool HsTwinHull(Houseboat me)
        {
            ulong id = me.ObjectId.Value, lot = RcHullLotId(me);
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                if (h == null || h.HasBeenDestroyed || !HbSailCore.TwinHull(lot, id, h.ObjectId.Value, RcHullLotId(h))) continue;
                HsLog("hbsail: twin hull dispose kept deck lot=0x" + lot.ToString("X16"));
                if (sRcHullLotField != null) sRcHullLotField.SetValue(me, 0UL);
                FieldInfo f = typeof(Houseboat).GetField("mPortGangwayId", BindingFlags.NonPublic | BindingFlags.Instance);
                if (f != null) f.SetValue(me, ObjectGuid.InvalidObjectGuid);
                return true;
            }
            return false;
        }

        public class HsGangwayHook
        {
            public void DisposeHook()
            {
                Gangway me = (Gangway)(object)this;
                try
                {
                    Houseboat h = HsLiveOn() ? me.GetHouseboat() : null;
                    Gangway p = h == null ? null : h.GetPortGangway();
                    if (p != null && !HbSailCore.MayUnpair(p.ObjectId.Value, me.ObjectId.Value)) me.UnsetHouseboat();
                }
                catch (Exception x) { HsLog("hbsail: gangway dispose threw " + x.GetType().Name); }
                DisposeOrig();
            }
            public void DisposeOrig() { }   // receives Gangway.Dispose's original body (clears the named hull's port)
        }

        // harness (HbSailCheck "pairs", read-only): every hull's deck lot and port, total and broken
        static string HsPairs()
        {
            int n = 0, bad = 0; string all = "";
            foreach (Houseboat h in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
            {
                if (h == null || h.HasBeenDestroyed) continue;
                n++;
                ulong lot = RcHullLotId(h);
                Gangway g = h.GetPortGangway();
                if (lot != 0 && LotManager.GetLot(lot) != null && g != null && g.GetHouseboat() == h) continue;
                bad++; all += " [hull=0x" + h.ObjectId.Value.ToString("X16") + " lot=0x" + lot.ToString("X16") + " port=" + (g == null ? 0 : 1) + "]";
            }
            all = "hbsail: pairs hulls=" + n + " ok=" + (n - bad) + " bad=" + bad + all;
            HsLog(all);
            return all;
        }

        // HlStep: a sailed boat lies at another port; the deck's own lot is off the map, so the camera (or the household) at that port pages it in
        static void HsLiveStep()
        {
            foreach (ulong port in new List<ulong>(sHsKeepPort.Keys))
            {
                HsKeep k = sHsKeepPort[port];
                if (!RcIsOut(port) || sHsTrips.ContainsKey(k.Hull)) continue;
                Houseboat h = RcObj(k.Hull) as Houseboat;
                Lot at = h == null ? null : h.GetPortLot();
                if (at == null || at.LotId == port) continue;
                bool hh; try { hh = HbPortHousehold(at); } catch (Exception) { hh = true; }
                if (hh || HlCamNear(at)) CbPageIn(port, "hbsail port near");
            }
        }

        // harness (HbSailCheck "h0", read-only): does the clouded deck's renderer link follow the live hull while it moves
        static string HsH0Check()
        {
            string all = "hbsail: h0";
            foreach (KeyValuePair<ulong, HsKeep> e in sHsKeepPort)
            {
                Houseboat h = RcObj(e.Value.Hull) as Houseboat;
                if (h == null) { all += " hull=0x" + e.Value.Hull.ToString("X16") + " gone"; continue; }
                ulong lot = RcHullLotId(h);
                int bits = CloudedIc.Mark(14, Lo(lot), Hi(lot), Lo(e.Value.Hull), Hi(e.Value.Hull), 0, 0);
                int moved = (int)(h.Position - e.Value.Pos).Length();
                all += " hull=0x" + e.Value.Hull.ToString("X16") + " docked=" + (h.IsDocked ? 1 : 0) + " moved=" + moved + " bits=" + bits
                    + " deckout=" + (RcIsOut(lot) ? 1 : 0) + " follows=" + (HbSailCore.H0Follows(bits, moved) && RcIsOut(lot) ? 1 : 0);
            }
            HsLog(all);
            return all;
        }
    }
}
