using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12542. A scratch guest away from the home lot; three visits without foreign Sims (no booking, nobody
    // unpacked) are put into the state after EA's sending, each gets one EA pulse and is ended: guest on the way, booked for today
    // 9:00; no guest left; guest on the way, booked for yesterday. Only the first may stay open. One command, clean-up included.
    // The line: "foreignlate force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kFvlAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFvlWould = 120503;
        delegate void FvlFn();

        static void RegisterForceForeignLate() { Dispatcher.Register("foreignlate_force", ForeignLateForce); }

        // True when the visit is still open after one pulse.
        static bool FvlOpenAfterPulse(Sim host, Sim guest, long start, long hour)
        {
            ForeignVisitorsSituation v = new ForeignVisitorsSituation(host.LotHome, host, new List<MiniSimDescription>(), SimClock.CurrentTime() + new DateAndTime(24 * hour));
            try
            {
                typeof(HostedSituation).GetField("StartTime", kFvlAll).SetValue(v, new DateAndTime(start));
                typeof(HostedSituation).GetField("EarliestPossibleEndTime", kFvlAll).SetValue(v, new DateAndTime(start + 2 * hour));
                v.SetState(new ForeignVisitorsSituation.FailedToStart(v));  // EA's state after sending, too
                if (guest != null) { v.Guests.Add(guest); guest.AssignRole(v); }
                ((FvlFn)Delegate.CreateDelegate(typeof(FvlFn), v, typeof(ForeignVisitorsSituation).GetMethod("Pulse", kFvlAll)))();  // bind-ok: EA's concrete method
                return !v.SituationExited;
            }
            finally { if (!v.SituationExited) v.Exit(); }
        }

        static object ForeignLateForce(Args a)
        {
            RequireLive();
            Sim host = PlumbBob.SelectedActor;
            if (host == null || host.LotHome == null || GameUtils.IsAnyTravelBasedWorld()) throw new McpException("foreignlate_force: no selected Sim with a home lot in a home world");
            if (ForeignVisitorsSituation.TryGetForeignVisitorsSituation(host) != null) throw new McpException("foreignlate_force: this household has a visit from abroad booked");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFvlWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            long hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours), now = SimClock.CurrentTime().Ticks, today = now - now % (24 * hour);
            if (now < today + 11 * hour || now >= today + 23 * hour || today < 24 * hour) throw new McpException("foreignlate_force: needs 11:00-23:00, not on the first day (clock_hour first)");
            int w = c[kFvlWould], f = c[kFvlWould + 1], x = c[kFvlWould + 2];
            bool onWay, none, late, away;
            Household home = null;
            SimDescription d = null;
            try
            {
                home = Household.Create();
                home.SetName("Test Abroad");
                d = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                if (d == null) throw new McpException("foreignlate_force: the game made no Sim");
                d.FirstName = "Test"; d.LastName = "Abroad";
                home.Add(d);
                Sim guest = d.Instantiate(Service.GetPositionInRandomLot(null));
                if (guest == null) throw new McpException("foreignlate_force: the guest got no body");
                away = guest.LotCurrent != host.LotHome;
                onWay = FvlOpenAfterPulse(host, guest, today + 9 * hour, hour);
                none = FvlOpenAfterPulse(host, null, today + 9 * hour, hour);
                late = FvlOpenAfterPulse(host, guest, today - 15 * hour, hour);
            }
            finally
            {
                if (d != null)
                {
                    try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (ResetException) { throw; } catch (Exception) { }
                    try { if (d.Household != null) d.Household.Remove(d); } catch (ResetException) { throw; } catch (Exception) { }
                    try { d.Dispose(); } catch (ResetException) { throw; } catch (Exception) { }
                }
                try { if (home != null && Household.sHouseholdList.Contains(home)) home.Destroy(); } catch (ResetException) { throw; } catch (Exception) { }
            }
            w = c[kFvlWould] - w; f = c[kFvlWould + 1] - f; x = c[kFvlWould + 2] - x;
            bool clean = ForeignVisitorsSituation.TryGetForeignVisitorsSituation(host) == null;
            bool ends = away && clean && !none && !late && x == 0;
            bool? on = ModOn("foreignlate");
            string verdict = ends && on != true && !onWay && w == 1 && f == 0 ? "BROKEN" : ends && on == true && onWay && f == 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "foreignlate force (switch " + (on == true ? "on" : "off") + "): after the pulse: guest on the way " + (onWay ? "open" : "called off")
                + ", no guest left " + (none ? "open" : "called off") + ", past the give-up hour " + (late ? "open" : "called off") + "; guest off the lot " + away
                + ", roles cleared " + clean + "; would " + w + ", fixed " + f + ", errors " + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }
    }
}
