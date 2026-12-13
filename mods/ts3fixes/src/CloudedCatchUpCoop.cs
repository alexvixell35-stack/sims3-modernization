using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/403 §1b coop eggs catch-up (feature/coop-eggs-catchup-1210, switch kCloudedCatchUpCoopEggs under cloudedcatchup).
    // The run itself is the generic producer path (CloudedCore.kProducerItems / ProducerCount, CatchUpRun): a non-household coop
    // paged in after N missed 05:00 egg alarms gets min(5, N) AddEggs calls through EA's own callback, once, at the first due moment.
    // Here: counters 6498-6500, the log tail, and the harness ops (a coop placed on the picked lot, coop state in catchupstate).
    // Household / selected Sim / unknown scope: CxRun returns before any fire on the active household's lot and with no active
    // household (unknown scope = household); a household lot never clouds. Those coops are only counted (6500), never changed.
    // Coops are matched by type name: the Store repack (Store Updates 041-051) ships StoreObjectsChickenCoopClassic.dll next to
    // the Sims3StoreObjects copy of Sims3.Store.Objects.ChickenCoopClassic, so typeof() could name the other assembly's type.
    public static partial class Fixes
    {
        const int kCeBatches = 6498, kCeCoops = 6499, kCeExempt = 6500;   // registry fixes-6498
        internal const string kCoopType = "ChickenCoopClassic", kCoopEggsCb = "ChickenCoopClassic.AddEggs";
        // coop OBJD keys (0x319E4F1D, group 0) read from the Store repack's DBPF index; 0xF5B5E also has a group 0x1000000 fix override
        static readonly ulong[] kCoopObjd = { 0xF5B5AuL, 0xF5B5EuL };
        const BindingFlags kCeAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static bool IsCoop(object o)
        {
            for (Type t = o == null ? null : o.GetType(); t != null; t = t.BaseType) if (t.Name == kCoopType) return true;
            return false;
        }

        static int CoopsOn(Lot lot)
        {
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (IsCoop(g)) n++;
            return n;
        }

        // CxRun's household / unknown-scope exits: the coops there are left exactly as EA set them; counted only
        static void CeExempt(Lot lot)
        {
            if (!Instantiator.kCloudedCatchUpCoopEggs || lot == null) return;
            try { int n = CoopsOn(lot); if (n > 0) PatchCounters()[kCeExempt] += n; } catch (Exception) { }
        }

        // after CatchUpRun: coops = owners of an allowed AddEggs alarm, batches = AddEggs calls; empty when the lot had no coop
        static string CeTail(int coops, Dictionary<string, int> fired)
        {
            if (coops <= 0) return "";
            int b; fired.TryGetValue(kCoopEggsCb, out b);
            int[] c = PatchCounters();
            c[kCeCoops] += coops; c[kCeBatches] += b;
            return " coops=" + coops + " coop-eggs=" + b;
        }

        static FieldInfo CeField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kCeAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        // harness state: eggs = uncollected batches (mHasEggs, then 1 + mNumEggHarvestsSkipped), chicks = coops with chicks
        static string CeState(Lot lot)
        {
            int coops = 0, eggs = 0, chicks = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (!IsCoop(g)) continue;
                coops++;
                Type t = g.GetType();
                FieldInfo has = CeField(t, "mHasEggs"), skip = CeField(t, "mNumEggHarvestsSkipped"), ch = CeField(t, "mHasChicks");
                if (has != null && (bool)has.GetValue(g)) eggs += 1 + (skip != null ? (int)skip.GetValue(g) : 0);
                if (ch != null && (bool)ch.GetValue(g)) chicks++;
            }
            return " coops=" + coops + " eggs=" + eggs + " chicks=" + chicks;
        }

        // harness op catchupcoop: no shipped world has a coop, so the repro places one (Store OBJD) on the picked non-household lot
        // while it is paged in. OnStartup ran out of world (alarms on AlarmManager.Global); EA's RestartAlarms after AddToWorld moves
        // them to the lot's manager, as a coop bought on that lot would have them.
        static string CePlace()
        {
            Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string head = "clouded-catchup: coop lot=" + (l == null ? "none" : "0x" + sCxPick.ToString("X16"));
            if (l == null) { DiagLine(head); return head; }
            if (l.Household != null && l.Household == Household.ActiveHousehold) { DiagLine(head + " household"); return head + " household"; }
            GameObject o = null;
            string key = "none";
            foreach (ulong inst in kCoopObjd)
            {
                try { o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(inst, 0x319E4F1Du, 0u)) as GameObject; } catch (Exception) { o = null; }
                if (o != null) { key = "0x" + inst.ToString("X"); break; }
            }
            string r;
            if (o == null) r = head + " created=none (Store coop package not installed)";
            else if (!IsCoop(o)) { r = head + " created=" + o.GetType().FullName + " not-a-coop"; o.Destroy(); }
            else
            {
                try
                {
                    Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                    bool placed = GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == l;
                    if (placed)
                    {
                        o.SetPosition(pos); o.SetForward(fwd); o.AddToWorld();
                        MethodInfo ra = o.GetType().GetMethod("RestartAlarms", kCeAll, null, Type.EmptyTypes, null);
                        if (ra != null) ra.Invoke(o, null);
                    }
                    else o.Destroy();
                    r = head + " key=" + key + " asm=" + o.GetType().Assembly.GetName().Name + " placed=" + (placed && o.LotCurrent == l)
                        + " alarms=" + CxItemAlarms(l, "coopeggs") + CeState(l);
                }
                catch (Exception x) { r = head + " key=" + key + " threw " + x.GetType().Name; }
            }
            DiagLine(r);
            return r;
        }
    }
}
