using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/clouded-mutations-objtime.md §4.4. EA puts a ChildPlaceholder in place of a baby or toddler whose family is out; only the
    // placeholder's own 5-minute alarm makes the child again, and EA starts that alarm once, never at a load. Our builds before
    // 2026-12-13 lost it when the home was re-clouded, and a save keeps the placeholder without it: the child never came back.
    // Repair: such a placeholder gets EA's own alarm again, through EA's own StartAlarm. At the world start (every placeholder that is
    // in), at a lot's page-in (re-cloud, and a home the load had left out). With the alarm live it does nothing.
    // Household: NOT exempt, on purpose. The alarm is exactly the state EA gives the placeholder, for any household; leaving it out is
    // what differs from vanilla. No Sim is made, moved, reset or deleted here: EA's callback does that by EA's rule (a teen or older of the
    // household is on the lot). Needs kCloudedAlarmCarry (cloudedborn).
    public static partial class Fixes
    {
        static FieldInfo sCphAlarm; static MethodInfo sCphStart, sCphCheck;
        static readonly Dictionary<ulong, List<SimDescription>> sCphKids = new Dictionary<ulong, List<SimDescription>>();   // lot out -> its babies and toddlers without a body

        static bool CphReflect()
        {
            Type t = typeof(CaregiverRoutingMonitor.ChildPlaceholder);
            if (sCphAlarm == null) { sCphAlarm = t.GetField("mAlarm", kInstAll); sCphStart = t.GetMethod("StartAlarm", kInstAll); sCphCheck = t.GetMethod("CheckForCaregiver", kInstAll); }
            return sCphAlarm != null && sCphStart != null && sCphCheck != null && AcReflect();
        }

        static void CphRearm(IEnumerable<CaregiverRoutingMonitor.ChildPlaceholder> l, string why)
        {
            if (!AcOn()) return;
            if (!CphReflect()) { DiagLine("childplaceholder: " + why + " reflect-failed"); return; }
            int seen = 0, back = 0;
            foreach (CaregiverRoutingMonitor.ChildPlaceholder p in l)
            {
                if (p == null || p.HasBeenDestroyed) continue;
                seen++;
                SimDescription d = p.SimDescription;
                bool live = (p.LotCurrent != null && p.LotCurrent.AlarmManager != null && AcArmed(p.LotCurrent.AlarmManager, p, sCphCheck)) || (AlarmManager.Global != null && AcArmed(AlarmManager.Global, p, sCphCheck));
                if (!CloudedAlarmCarryCore.PlaceholderRearm(d == null, d != null && d.CreatedSim != null, live)) continue;
                sCphAlarm.SetValue(p, AlarmHandle.kInvalidHandle);   // a handle without its alarm: StartAlarm would do nothing
                sCphStart.Invoke(p, null);
                back++;
                DiagLine("childplaceholder: alarm back sim=" + d.FullName + " lot=0x" + (p.LotCurrent == null ? 0UL : p.LotCurrent.LotId).ToString("X16") + " why=" + why);
            }
            if (seen > 0) DiagLine("childplaceholder: " + why + " seen=" + seen + " rearmed=" + back);
        }

        static void CphWorldStart()
        {
            sCphKids.Clear();
            CphRearm(Sims3.Gameplay.Queries.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>(), "world-start");
        }

        static void CphPageIn(Lot lot, string why) { if (lot != null) CphRearm(lot.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>(), why); }

        // page-out, next to AcCapture: the NPC babies and toddlers of this home that have a placeholder on it or our claim
        static void CphNote(Lot lot, ulong id, List<ulong> vector)
        {
            sCphKids.Remove(id);
            if (!AcOn() || !AcScopeOk(lot)) return;
            List<SimDescription> l = new List<SimDescription>();
            foreach (ulong o in vector)
            {
                CaregiverRoutingMonitor.ChildPlaceholder p = RcObj(o) as CaregiverRoutingMonitor.ChildPlaceholder;
                if (p != null && p.SimDescription != null && !l.Contains(p.SimDescription)) l.Add(p.SimDescription);
            }
            foreach (DsRec r in sDs.Values) if (r.D != null && r.D.ToddlerOrBelow && KoLivesAt(r.D, lot) && !l.Contains(r.D)) l.Add(r.D);
            l.RemoveAll(d => IsPlayerDesc(d));
            if (l.Count > 0) sCphKids[id] = l;
        }

        // the end of the page-in: each of them still has a body, a placeholder, our claim, or a reason to be away. Only these: EA
        // itself leaves residents without a body (daycare, a save without their Sim).
        static void CphCheckKids(Lot lot, ulong id)
        {
            List<SimDescription> l;
            if (!sCphKids.TryGetValue(id, out l)) return;
            sCphKids.Remove(id);
            foreach (SimDescription d in l)
            {
                bool held = false;
                foreach (CaregiverRoutingMonitor.ChildPlaceholder p in lot.GetObjects<CaregiverRoutingMonitor.ChildPlaceholder>()) if (p.SimDescription == d) held = true;
                ulong sid = d.SimDescriptionId;
                if (CloudedAlarmCarryCore.ChildLost(d.IsValidDescription && !d.IsDead && KoLivesAt(d, lot), d.CreatedSim != null, held, sDs.ContainsKey(sid),
                    sUdRsLater.Exists(e => e.Key == d) || sUdRsRetry.Exists(e => e.Key == d), sFt4.Has(sid), UdAway(d, lot)))
                    DiagLine("childplaceholder: resident child without body and without placeholder sim=" + d.FullName + " home=0x" + id.ToString("X16"));   // NEVER_LOG
            }
        }
    }
}
