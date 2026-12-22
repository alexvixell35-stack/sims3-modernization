using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.UI;

namespace Ts3Agent
{
    // phonelistfast_force (repro phonelistfast-force, docs/3608): EA's phone callee and random-caller lists, built EA's way
    //   (switch off) and relationship first (switch on); the on arm must return the same rows in the same order.
    //   {op: "trigger"} Phone.Call.GetAllValidCallees(active, -101, ...) and GetAppropriateCallers(active, -101, false); the
    //                   rows are kept per arm.
    //   {op: "read"}    "phonelistfast force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG": BROKEN = EA's full walk (would
    //                   counted); FIXED = relationship-first walk (fixed and skipped counted) with rows equal to the off arm's.
    // partyinviteeset_force (repro partyinviteeset-force): the "invite more guests" list for a party whose guest list holds
    //   the first row of the party callee list (a HouseParty object made without its constructor: never started or
    //   registered). FIXED = the set path ran and the rows equal the off arm's (the guest left out both times).
    public static partial class Handlers
    {
        static void RegisterForcePhoneListFast()
        {
            Dispatcher.Register("phonelistfast_force", ForcePhoneListFast);
            Dispatcher.Register("partyinviteeset_force", ForcePartyInviteeSet);
        }

        static readonly Dictionary<string, string> sPlffRows = new Dictionary<string, string>();
        static int[] sPlffBase, sPlffAfter;
        static string sPlffArm;
        static long sPlffTicks;

        static int[] PlffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 35293) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string PlffIds(IEnumerable rows)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (object o in rows)
            {
                object d = o is PhoneSimPicker.SimPickerInfo ? ((PhoneSimPicker.SimPickerInfo)o).SimDescription : o;
                SimDescription sd = d as SimDescription;
                sb.Append(sd != null ? sd.SimDescriptionId.ToString() : "?").Append(',');
            }
            return sb.ToString();
        }

        static object PlffRead(string name, string sw, int would, int fixedSlot, int extraSlot, int errSlot)
        {
            if (sPlffAfter == null) throw new McpException(name + "_force: run op trigger before read");
            int w = sPlffAfter[would] - sPlffBase[would], f = sPlffAfter[fixedSlot] - sPlffBase[fixedSlot], x = sPlffAfter[extraSlot] - sPlffBase[extraSlot], e = sPlffAfter[errSlot] - sPlffBase[errSlot];
            string off, on;
            sPlffRows.TryGetValue(name + ":off", out off); sPlffRows.TryGetValue(name + ":on", out on);
            bool same = off != null && on != null && off == on;
            string verdict = e > 0 ? "NOBUG" : sPlffArm == "off" && w > 0 ? "BROKEN" : sPlffArm == "on" && f > 0 && same ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = name + " force (switch " + sPlffArm + "): rows " + (sPlffArm == "off" ? off : on).Split(',').Length + ", same as off arm " + same
                + ", ticks " + sPlffTicks + "; would " + w + ", fast " + f + ", extra " + x + ", errors " + e + "; verdict: " + verdict;
            return res;
        }

        static object ForcePhoneListFast(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("phonelistfast_force: no active Sim");
                sPlffArm = ModOn("phonelistfast") == true ? "on" : "off";
                sPlffBase = (int[])PlffCounters().Clone();
                long t0 = DateTime.Now.Ticks;
                List<PhoneSimPicker.SimPickerInfo> callees = Phone.Call.GetAllValidCallees(active, -101f, false, false, false, false, false, true);
                ArrayList callers = Phone.Call.GetAppropriateCallers(active, -101f, false);
                sPlffTicks = DateTime.Now.Ticks - t0;
                sPlffAfter = (int[])PlffCounters().Clone();
                sPlffRows["phonelistfast:" + sPlffArm] = PlffIds(callees) + "|" + PlffIds(callers);
                Dictionary<string, object> r = Util.Obj(); r["callees"] = callees.Count; r["callers"] = callers.Count; return r;
            }
            if (op != "read") throw new McpException("phonelistfast_force: op trigger|read");
            return PlffRead("phonelistfast", "phonelistfast", 35280, 35281, 35282, 35283);
        }

        static object ForcePartyInviteeSet(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("partyinviteeset_force: no active Sim");
                List<PhoneSimPicker.SimPickerInfo> all = Phone.Call.GetAllValidCalleesForParty(active, -101f, false);
                SimDescription guest = all.Count > 0 ? all[0].SimDescription as SimDescription : null;
                if (guest == null) { Dictionary<string, object> n = Util.Obj(); n["case"] = false; return n; }
                HouseParty party = (HouseParty)FormatterServices.GetUninitializedObject(typeof(HouseParty));
                FieldInfo gd = typeof(HostedSituation).GetField("GuestDescriptions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (gd == null) throw new McpException("partyinviteeset_force: HostedSituation.GuestDescriptions not found");
                gd.SetValue(party, new List<SimDescription> { guest });
                sPlffArm = ModOn("partyinviteeset") == true ? "on" : "off";
                sPlffBase = (int[])PlffCounters().Clone();
                long t0 = DateTime.Now.Ticks;
                List<PhoneSimPicker.SimPickerInfo> rows = Phone.Call.GetAllValidInviteesForPartyAlreadyCreated(party, active, -101f, false);
                sPlffTicks = DateTime.Now.Ticks - t0;
                sPlffAfter = (int[])PlffCounters().Clone();
                bool guestListed = false;
                foreach (PhoneSimPicker.SimPickerInfo i in rows) if (i.SimDescription == guest) guestListed = true;
                sPlffRows["partyinviteeset:" + sPlffArm] = PlffIds(rows) + (guestListed ? "|guest listed" : "|guest left out");
                Dictionary<string, object> r = Util.Obj(); r["case"] = true; r["rows"] = rows.Count; r["candidates"] = all.Count; return r;
            }
            if (op != "read") throw new McpException("partyinviteeset_force: op trigger|read");
            return PlffRead("partyinviteeset", "partyinviteeset", 35290, 35291, 35292, 35293);
        }
    }
}
