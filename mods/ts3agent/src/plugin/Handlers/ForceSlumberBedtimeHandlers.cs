using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for ts3fixes slumberbedtime (docs/2541, repro slumberbedtime-force). EA's SlumberParty.OnHappening sets the
    // bedtime alarm at Clamp((22 - Hours24) * 60 - Minutes60, 0, 1440) minutes; after midnight that is the next evening.
    // slumberbedtime_force {op: "setup"}: an NPC child or teen with a home lot (not of the active household, not selectable)
    //   hosts a new SlumberParty on that lot (EA's constructor, no guests, no invitations), counters noted.
    // {op: "trigger"}: needs the clock before 07:00 (repro step clock_hour 0); runs EA's OnHappening (the ts3fixes hook runs
    //   with it), reads the minutes left on the party's kBedTimeAlarm, then exits the party (EA's CleanUp removes the alarm).
    // {op: "read"}: line "slumberbedtime force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" plus counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceSlumberBedtime() { Dispatcher.Register("slumberbedtime_force", ForceSlumberBedtime); }

        static SlumberParty sSbfParty;
        static Sim sSbfHost;
        static int[] sSbfBase;
        static float sSbfLeft = -1f;
        static int sSbfHour = -1;

        static int[] SbfCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static object ForceSlumberBedtime(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            int[] c = SbfCounters();
            if (c == null || c.Length <= 14160) throw new McpException("slumberbedtime_force: ts3fixes counters missing (mod not loaded or too old)");
            if (op == "setup")
            {
                if (sSbfParty != null) { try { sSbfParty.Exit(); } catch (Exception) { } sSbfParty = null; }
                Household active = Household.ActiveHousehold;
                Sim host = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.IsSelectable || s.LotHome == null) continue;
                    if (!(s.SimDescription.Child || s.SimDescription.Teen)) continue;
                    if (active != null && s.Household == active) continue;
                    host = s;
                    break;
                }
                if (host == null) throw new McpException("slumberbedtime_force setup: no NPC child or teen with a home lot in the world");
                sSbfHost = host;
                sSbfParty = new SlumberParty(host.LotHome, host, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.CurrentTime());
                sSbfBase = (int[])c.Clone();
                sSbfLeft = -1f;
                sSbfHour = -1;
                r["host"] = host.FullName;
                r["lot"] = host.LotHome.Name;
                return r;
            }
            if (op == "trigger")
            {
                if (sSbfParty == null) throw new McpException("slumberbedtime_force trigger: no party (run op setup first)");
                sSbfHour = SimClock.Hours24;
                if (sSbfHour >= 7) throw new McpException("slumberbedtime_force trigger: clock is " + sSbfHour + ":00, needs 00:00-06:59 (clock_hour 0 first)");
                FieldInfo f = typeof(SlumberParty).GetField("kBedTimeAlarm", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f == null) throw new McpException("slumberbedtime_force trigger: SlumberParty.kBedTimeAlarm not found");
                try
                {
                    sSbfParty.OnHappening();
                    AlarmHandle h = (AlarmHandle)f.GetValue(sSbfParty);
                    sSbfLeft = h == AlarmHandle.kInvalidHandle ? -1f : AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes);
                }
                finally
                {
                    try { sSbfParty.Exit(); } catch (Exception) { }
                    sSbfParty = null;
                }
                r["hour"] = sSbfHour;
                r["minutes_left"] = sSbfLeft;
                return r;
            }
            if (sSbfBase == null) throw new McpException("slumberbedtime_force read: no setup ran");
            if (sSbfLeft < 0f) throw new McpException("slumberbedtime_force read: no bedtime alarm was read (trigger did not run or EA added none)");
            bool on = ModOn("slumberbedtime") == true;
            int would = c[14160] - sSbfBase[14160], fixedN = c[13410] - sSbfBase[13410], errors = c[13411] - sSbfBase[13411];
            // BROKEN: EA's alarm lands the next evening (more than 12 h away); FIXED: bedtime now (under 1 min)
            string verdict = sSbfLeft > 720f ? "BROKEN" : sSbfLeft < 1f ? "FIXED" : "NOBUG";
            string line = "slumberbedtime force (switch " + (on ? "on" : "off") + "): host " + (sSbfHost != null ? sSbfHost.FullName : "?") + ", happening at hour "
                + sSbfHour + ", bedtime alarm in " + ((int)sSbfLeft) + " min; would +" + would + ", fixed +" + fixedN + ", errors +" + errors + "; verdict: " + verdict;
            r["line"] = line;
            r["would"] = would;
            r["fixed"] = fixedN;
            r["errors"] = errors;
            return r;
        }
    }
}
