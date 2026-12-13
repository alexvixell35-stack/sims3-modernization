using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §145 kCloudedBornIdentity (default off; diagnostic, correctness queues only, never timing): the page-in census diff
    // explains a differing lot itself. At the mark and at the page-in check one fingerprint per object from BOTH sources (native lot
    // vector + script lot query), diffed by identity (CloudedCore.IdentityDiff). Memory only, never in a save; bounded by
    // CloudedCore.kFpLotMax / kFpTotalMax; a lot's set is freed at its page-in check, all sets at the next mark. Off = today's
    // count + classcount path only. The cost is logged once per lot ("cloudedborn: fp") and once for the whole mark pass.
    public static partial class Fixes
    {
        class FpLot { public List<CloudedCore.FpRec> R; public long Us; }
        static readonly Dictionary<ulong, FpLot> sFpMark = new Dictionary<ulong, FpLot>();
        static readonly Dictionary<string, string> sFpStr = new Dictionary<string, string>();   // one copy of each class / name text
        static int sFpHeld, sFpMarkLots, sFpMarkObjs, sFpMarkOver;
        static long sFpMarkUs;

        static bool FpOn() { return Instantiator.kCloudedBornIdentity; }
        static string FpStr(string s) { if (s == null) return null; string k; if (sFpStr.TryGetValue(s, out k)) return k; if (sFpStr.Count < 8192) sFpStr[s] = s; return s; }

        static void FpClear() { MrpBornClear(); sFpMark.Clear(); sFpRc.Clear(); sFpStr.Clear(); sFpHeld = sFpMarkLots = sFpMarkObjs = sFpMarkOver = sFpRcLogged = 0; sFpMarkUs = 0; }

        // the lot's objects as the check counts them: no Sims, no PlumbBob, no kept spawns, no random fruit, no effect type (§104 R1);
        // null when over kFpLotMax (the lot keeps the classcount diff). rc (re-cloud, §145.7): as the re-cloud census (RcCensus) counts
        // them instead: kept spawns and random fruit stay, a native-only effect slotted to an owner stays (parent = owner + slot), an
        // owner-less one is left out on both sides (it drops with the lot and is never paged, §98)
        static List<CloudedCore.FpRec> FpTake(Lot lot, ulong id, Dictionary<ulong, bool> spawned) { return FpTake(lot, id, spawned, false); }
        static List<CloudedCore.FpRec> FpTake(Lot lot, ulong id, Dictionary<ulong, bool> spawned, bool rc)
        {
            List<ObjectGuid> keep = null; if (!rc) sCbKept.TryGetValue(id, out keep);
            List<CloudedCore.FpRec> l = new List<CloudedCore.FpRec>();
            Dictionary<ulong, CloudedCore.FpRec> byId = new Dictionary<ulong, CloudedCore.FpRec>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || g is PlumbBob || (keep != null && keep.Contains(g.ObjectId)) || (!rc && CbRandomObj(g))) continue;
                CloudedCore.FpRec r = FpOf(g, lot, spawned); r.Src = 2;
                if (byId.ContainsKey(r.Id)) continue;
                byId[r.Id] = r; l.Add(r);
                if (l.Count > CloudedCore.kFpLotMax) return null;
            }
            int vn;
            ulong[] vids = CbLotIds(id, out vn);   // docs/389 S2: the loop below only reads (proxy, product key, FpOf / FpFx records)
            for (int i = 0; i < vn; i++)
            {
                ObjectGuid o = new ObjectGuid(vids[i]);
                CloudedCore.FpRec r;
                if (byId.TryGetValue(o.Value, out r)) { r.Src |= 1; continue; }
                IScriptProxy px = Simulator.GetProxy(o);
                GameObject g = px != null ? px.Target as GameObject : null;
                if (g is Sim || (px != null && GameObject.GetObject<Sim>(o) != null)) continue;
                if (g != null && ((keep != null && keep.Contains(g.ObjectId)) || (!rc && CbRandomObj(g)))) continue;
                ResourceKey k; try { k = World.ObjectGetProductKey(o); } catch (Exception) { k = ResourceKey.kInvalidResourceKey; }
                bool fx = CloudedCore.NativeOnlyOut(k.TypeId);
                if (fx && !rc) continue;
                if (fx && g == null) { r = FpFx(o, id, k); if (r == null) continue; }
                else if (g != null) r = FpOf(g, lot, spawned);
                else { r = new CloudedCore.FpRec(); r.Id = o.Value; r.Class = "NoScript"; r.HasKey = true; r.KT = k.TypeId; r.KG = k.GroupId; r.KI = k.InstanceId; r.Fl |= 2; }
                r.Src = 1; byId[r.Id] = r; l.Add(r);
                if (l.Count > CloudedCore.kFpLotMax) return null;
            }
            return l;
        }

        static CloudedCore.FpRec FpOf(GameObject g, Lot lot, Dictionary<ulong, bool> spawned)
        {
            CloudedCore.FpRec r = new CloudedCore.FpRec();
            r.Id = g.ObjectId.Value; r.Class = FpStr(g.GetType().FullName);
            try
            {
                ResourceKey rk = World.ObjectGetProductKey(g.ObjectId); r.HasKey = true; r.KT = rk.TypeId; r.KG = rk.GroupId; r.KI = rk.InstanceId;
                Vector3 p = g.Position; r.HasPos = true; r.PX = (int)Math.Round(p.x * 10); r.PY = (int)Math.Round(p.y * 10); r.PZ = (int)Math.Round(p.z * 10);
                r.Lv = g.Level; r.LotCur = g.LotCurrent != null ? g.LotCurrent.LotId : 0;
                if (g.HasBeenDestroyed) r.Fl |= 1;
                if (CbHeldKind(g) == CloudedCore.kHeldSim) r.Fl |= 4;
                Sims3.Gameplay.Interfaces.IGameObject par = g.Parent;
                if (par != null)
                {
                    r.OwnK = 1; r.OwnT = FpStr(par.GetType().Name); r.OwnId = par.ObjectId.Value;
                    try { r.ParKI = World.ObjectGetProductKey(par.ObjectId).InstanceId; bool bone = false; r.Slot = (uint)Slots.GetParentSlot(g.ObjectId, ref bone); } catch (Exception) { }
                }
                Inventory inv = g.ItemComp != null ? g.ItemComp.InventoryParent : null;
                if (g.InInventory && inv != null && inv.Owner != null)
                {
                    r.InvK = (byte)(inv.Owner is Sim ? 1 : 2); r.InvT = FpStr(inv.Owner.GetType().Name); r.InvId = inv.Owner.ObjectId.Value;
                    if (r.InvK == 2) try { r.InvKI = World.ObjectGetProductKey(inv.Owner.ObjectId).InstanceId; } catch (Exception) { }
                }
                r.Spawn = (byte)(g is ObjectSpawner ? 1 : spawned != null && spawned.ContainsKey(r.Id) ? 2 : CloudedSpawnGateCore.OneShot(SgChain(g)) ? 3 : 0);
                r.Name = FpStr(g.CatalogName);
            }
            catch (Exception) { }
            return r;
        }

        // §145.7 re-cloud: a native-only effect slotted to an owner (the census FX line): key = effect type + name hash, parent = owner
        // class:id + slot, lot = this; no script object and no position. null = owner-less (left out, §98)
        static CloudedCore.FpRec FpFx(ObjectGuid o, ulong lot, ResourceKey k)
        {
            ObjectGuid par = Slots.GetParentId(o);
            if (!par.IsValid) return null;
            CloudedCore.FpRec r = new CloudedCore.FpRec();
            r.Id = o.Value; r.Class = "NoScript"; r.HasKey = true; r.KT = k.TypeId; r.KG = k.GroupId; r.KI = k.InstanceId; r.Fl |= 2; r.LotCur = lot;
            IScriptProxy pp = Simulator.GetProxy(par);
            r.OwnK = 1; r.OwnId = par.Value; r.OwnT = FpStr(pp != null && pp.Target != null ? pp.Target.GetType().Name : "NoScript");
            try { r.ParKI = World.ObjectGetProductKey(par).InstanceId; bool bone = false; r.Slot = (uint)Slots.GetParentSlot(o, ref bone); } catch (Exception) { }
            return r;
        }

        // at the mark, after the lot's row is written
        static void FpMark(Lot lot, ulong id, Dictionary<ulong, bool> spawned)
        {
            MrpMark(lot, id, false);   // docs/370 §166: the dependent rows ride every born mark site (always with cloudedborn, before the identity switch)
            if (!FpOn()) return;
            long t0 = CbNowUs();
            List<CloudedCore.FpRec> l = null;
            try { l = FpTake(lot, id, spawned); } catch (Exception x) { DiagLine("cloudedborn: fp mark lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            long us = CbNowUs() - t0;
            sFpMarkUs += us; sFpMarkLots++;
            if (l == null || !CloudedCore.FpFits(l.Count, sFpHeld)) { sFpMarkOver++; return; }
            FpLot old; if (sFpMark.TryGetValue(id, out old)) sFpHeld -= old.R.Count;   // a save restages a lot still held from the last stage
            FpLot f = new FpLot(); f.R = l; f.Us = us; sFpMark[id] = f; sFpHeld += l.Count; sFpMarkObjs += l.Count;
        }

        // once after the mark pass: the whole capture's price
        static void FpMarkSum()
        {
            if (FpOn() && sFpMarkLots > 0) CbDiag("cloudedborn: fp mark lots=" + sFpMarkLots + " objects=" + sFpMarkObjs + " us=" + sFpMarkUs + " over=" + sFpMarkOver + " held=" + sFpHeld);
        }

        // at the page-in check: the page-in side of a lot with a mark set; logs its price once; null = no identity basis for this lot
        static List<CloudedCore.FpRec> FpPageIn(Lot lot, ulong id, out List<CloudedCore.FpRec> mark)
        {
            mark = null;
            FpLot f;
            if (!FpOn() || lot == null || !sFpMark.TryGetValue(id, out f)) return null;
            sFpMark.Remove(id); sFpHeld -= f.R.Count;
            long t0 = CbNowUs();
            List<CloudedCore.FpRec> l = null;
            try { l = FpTake(lot, id, CbSpawned()); } catch (Exception x) { DiagLine("cloudedborn: fp pagein lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            CbDiag("cloudedborn: fp lot=0x" + id.ToString("X16") + " at=pagein objects=" + (l == null ? -1 : l.Count) + " us=" + (CbNowUs() - t0) + " mark-objects=" + f.R.Count + " mark-us=" + f.Us);
            if (l != null) mark = f.R;
            return l;
        }
        // ---- §145.7 re-cloud (page-out on demand, then page-in; plain, sliced and houseboat-unit rows all pass RcOut / RcFinish) ----
        static readonly Dictionary<ulong, FpLot> sFpRc = new Dictionary<ulong, FpLot>();
        static int sFpRcLogged;   // identity lines this session (cap kFpRcLots, more = "objdiff more-lots=1 via=recloud")
        const int kFpRcLots = 20;

        // RcOut, after the refusals and before the native begin: the page-out side, as the census reads the lot; null when off
        static FpLot FpRcTake(Lot lot, ulong id)
        {
            if (!FpOn() || lot == null) return null;
            long t0 = CbNowUs();
            FpLot f = new FpLot();
            try { f.R = FpTake(lot, id, CbSpawned(), true); } catch (Exception x) { DiagLine("cloudedborn: fp recloud-out lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            f.Us = CbNowUs() - t0;
            return f;
        }

        // RcOut, once the row is written (the lot really goes out): held until its page-in check; the price logged per lot
        static void FpRcHold(ulong id, FpLot f)
        {
            if (f == null) return;
            FpLot old;
            if (sFpRc.TryGetValue(id, out old)) { sFpRc.Remove(id); sFpHeld -= old.R.Count; }
            bool fits = f.R != null && CloudedCore.FpFits(f.R.Count, sFpHeld);
            if (fits) { sFpRc[id] = f; sFpHeld += f.R.Count; }
            CbDiag("cloudedborn: fp lot=0x" + id.ToString("X16") + " at=recloud-out objects=" + (f.R == null ? -1 : f.R.Count) + " us=" + f.Us + (fits ? "" : " over") + " held=" + sFpHeld);
        }

        // RcFinish, after the fx restore and the census: frees the page-out set; when the census differs (want) the identity line,
        // else nothing. null = no identity basis for this lot (the caller logs the census rows instead)
        static string FpRcIn(Lot lot, ulong id, bool want)
        {
            FpLot f;
            if (!FpOn() || !sFpRc.TryGetValue(id, out f)) return null;
            sFpRc.Remove(id); sFpHeld -= f.R.Count;
            if (lot == null) return null;
            long t0 = CbNowUs();
            List<CloudedCore.FpRec> now = null;
            try { now = FpTake(lot, id, CbSpawned(), true); } catch (Exception x) { DiagLine("cloudedborn: fp recloud-in lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            CbDiag("cloudedborn: fp lot=0x" + id.ToString("X16") + " at=recloud-in objects=" + (now == null ? -1 : now.Count) + " us=" + (CbNowUs() - t0) + " out-objects=" + f.R.Count + " out-us=" + f.Us);
            if (now == null || !want) return null;
            if (sFpRcLogged >= kFpRcLots) { CbDiag("cloudedborn: objdiff more-lots=1 via=recloud"); return ""; }
            sFpRcLogged++;
            string l = CloudedCore.IdentityDiff(id, "recloud", f.R, now, 24);
            return l.Length > 0 ? l : "cloudedborn: objdiff lot=0x" + id.ToString("X16") + " via=recloud none identity-equal basis=identity";
        }
    }
}
