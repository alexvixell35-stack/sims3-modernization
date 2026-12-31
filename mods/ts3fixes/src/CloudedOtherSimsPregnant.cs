// docs/handoff/clouded-held-g-1228.md: a pregnant NPC or NPC pet may lose her body between EA's steps; her hours go on by the clock and the return
// brings her back before the next step. Rules: CloudedOtherSimsPregnantCore.cs. Off, or "tied.pregnant" in the hold list (default) = as before.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using PG = Ts3Fixes.OtherSimsPregnantCore;
using UD = Ts3Fixes.UnloadDesimCore;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // memory only. Out = without a body at the last look: AnchorStays is asked once each time she loses it
        sealed class OsPregAnchor { public SimDescription D; public long At; public int Hour; public bool Logged, Out; }
        static readonly Dictionary<ulong, OsPregAnchor> sOsPreg = new Dictionary<ulong, OsPregAnchor>();

        // no public getter; a missing field throws in the caller: she is held, or her count stands still
        static readonly FieldInfo sOsPregHour = typeof(Pregnancy).GetField("mHourOfPregnancy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static int OsPregHour(SimDescription d) { return (int)sOsPregHour.GetValue(d.Pregnancy); }

        static bool OsPregOn()
        {
            return Instantiator.kCloudedOtherSims && OtherSimsCore.HeldBy(OtherSimsCore.kTied, "pregnant", Instantiator.kCloudedOtherSimsHold) == null && DrOn();
        }

        // EA's hourly callback does nothing there
        static bool OsPregFrozen() { return GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld(); }

        static long OsPregWant(OsPregAnchor a) { return PG.Want(a.At, a.Hour, SimClock.CurrentTicks, SimClock.ConvertToTicks(1, TimeUnit.Hours)); }

        // asked by every caller that used to ask IsPregnant before a body may go
        internal static bool OsPregHolds(SimDescription d) { return d.IsPregnant && OsPregKeeps(d) != null; }

        // null = may leave
        static string OsPregKeeps(SimDescription d)
        {
            if (!OsPregOn()) return PG.Keeps(true, false, true, false, false, false, 0, PG.kLead);
            try
            {
                bool player = IsPlayerDesc(d), frozen = OsPregFrozen(), logged = true, log;
                int hour = OsPregHour(d);
                OsPregAnchor a;
                if (sOsPreg.TryGetValue(d.SimDescriptionId, out a) && PG.AnchorStays(hour, OsPregWant(a)))
                    hour = PG.Count(player, d.IsPet, frozen, hour, OsPregWant(a), ref logged, out log);
                return PG.Keeps(false, false, player, d.IsPet, DrReturnable(d), frozen, hour, PG.kLead);
            }
            catch (Exception) { return PG.Keeps(false, true, true, false, false, false, 0, PG.kLead); }
        }

        // from DrTick, and once more just before a body is made. An error = her count stands still
        static void OsPregCount(SimDescription d)
        {
            if (!OsPregOn()) return;
            try
            {
                if (!d.IsPregnant || d.CreatedSim != null) return;
                int hour = OsPregHour(d);
                OsPregAnchor a;
                if (!sOsPreg.TryGetValue(d.SimDescriptionId, out a) || (!a.Out && !PG.AnchorStays(hour, OsPregWant(a))))
                {
                    a = new OsPregAnchor(); a.D = d; a.At = SimClock.CurrentTicks; a.Hour = hour;
                    sOsPreg[d.SimDescriptionId] = a;
                }
                a.Out = true;
                bool log;
                int next = PG.Count(IsPlayerDesc(d), d.IsPet, OsPregFrozen(), hour, OsPregWant(a), ref a.Logged, out log);
                if (next != hour) d.Pregnancy.SetHourOfPregnancy(next);
                if (log) DrLog("pregnant sim=" + d.FullName + " hour=" + next + " waits for a body, the birth is later by that time");
            }
            catch (Exception) { }
        }

        static void OsPregTick()
        {
            if (!OsPregOn() || OsPregFrozen()) { sOsPreg.Clear(); return; }   // anew after it, or those hours are counted
            foreach (OsPregAnchor a in sOsPreg.Values) if (a.D.CreatedSim != null) a.Out = false;
            foreach (DsRec r in sDs.Values) OsPregCount(r.D);
            foreach (KeyValuePair<SimDescription, Lot> e in sUdRsLater) OsPregCount(e.Key);
        }

        static bool OsPregLate(SimDescription d)
        {
            try { return OsPregOn() && d.IsPregnant && PG.Late(IsPlayerDesc(d), d.IsPet, OsPregHour(d), PG.kLead); }
            catch (Exception) { return false; }
        }

        static int OsPregTries(SimDescription d, int tries)
        {
            try { return OsPregOn() && d.IsPregnant ? PG.Tries(IsPlayerDesc(d), tries, UD.kRetMaxTries) : tries; }
            catch (Exception) { return tries; }
        }
    }
}
