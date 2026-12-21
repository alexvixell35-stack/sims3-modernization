using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for ts3fixes hostleftscore (docs/2542, repro hostleftscore-force). EA's HouseParty.AllHostsHaveLeft.Init
    // sends every Sim still in Guests home but never calls RemoveGuest, so mNumberOfGuests stays at the early leavers only.
    // hostleftscore_force {op: "setup"}: a townie host (not the active household) gets an EA HouseParty on its home lot with no
    //   invitations (EA's WaitForPreparations), and 3 instantiated townies of other households join as EA's Prepare does
    //   (Guests.Add + AssignRole). {op: "trigger"}: Parent.SetState(new AllHostsHaveLeft(party)), the state EA's Pulse sets when
    //   no host is on the lot. {op: "read"}: mNumberOfGuests against the guests listed at trigger, plus counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceHostLeftScore() { Dispatcher.Register("hostleftscore_force", ForceHostLeftScore); }

        static HouseParty sHlfParty;
        static int sHlfListed = -1;
        static int[] sHlfBase;
        static readonly int[] sHlfSlots = { 14170, 13420, 13421, 13422 };
        static readonly string[] sHlfNames = { "would 14170", "house 13420", "npc 13421", "errors 13422" };

        static int[] HlfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[sHlfSlots.Length];
            for (int i = 0; i < sHlfSlots.Length; i++) r[i] = c != null && c.Length > sHlfSlots[i] ? c[sHlfSlots[i]] : 0;
            return r;
        }

        static object ForceHostLeftScore(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "read");
            const CASAgeGenderFlags adult = CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult | CASAgeGenderFlags.Elder;
            const CASAgeGenderFlags teenUp = adult | CASAgeGenderFlags.Teen;
            Household act = Household.ActiveHousehold;
            if (op == "setup")
            {
                Sim host = null;
                List<Sim> all = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
                foreach (Sim s in all)
                {
                    SimDescription sd = s.SimDescription;
                    if (s.HasBeenDestroyed || sd == null || !sd.IsHuman || (sd.Age & adult) == 0) continue;
                    if (s.Household == null || s.Household == act || s.Household.LotHome == null || s.IsSelectable) continue;
                    if (sHlfParty != null && s == sHlfParty.Host) continue;  // a fresh host per arm
                    host = s;
                    break;
                }
                if (host == null) throw new McpException("hostleftscore_force: no townie host whose household has a home lot");
                HouseParty party = new HouseParty(host.Household.LotHome, host, new List<SimDescription>(), OutfitCategories.Everyday,
                    SimClock.CurrentTime(), false);  // no invitations: EA passes null keys
                foreach (Sim s in all)
                {
                    if (party.Guests.Count >= 3) break;
                    SimDescription sd = s.SimDescription;
                    if (s.HasBeenDestroyed || sd == null || !sd.IsHuman || (sd.Age & teenUp) == 0 || s.IsSelectable) continue;
                    if (s.Household == null || s.Household == act || s.Household == host.Household) continue;
                    party.Guests.Add(s);       // EA's HouseParty.Prepare order
                    s.AssignRole(party);
                }
                if (party.Guests.Count < 2) throw new McpException("hostleftscore_force: fewer than 2 townie guests in the world");
                sHlfParty = party;
                sHlfListed = -1;
                sHlfBase = HlfCounters();
                r["host"] = host.FullName;
                r["lot"] = party.Lot != null ? party.Lot.Name : "";
                r["guests"] = party.Guests.Count;
                return r;
            }
            if (sHlfParty == null) throw new McpException("hostleftscore_force: run op setup first");
            if (op == "trigger")
            {
                sHlfListed = sHlfParty.Guests.Count;
                if (sHlfListed == 0) throw new McpException("hostleftscore_force: the party has no guests left at trigger");
                sHlfParty.SetState(new HouseParty.AllHostsHaveLeft(sHlfParty));  // EA's Pulse: no host on the lot
                r["listed"] = sHlfListed;
                r["guests_after"] = sHlfParty.Guests.Count;
                return r;
            }
            FieldInfo f = typeof(HouseParty).GetField("mNumberOfGuests", BindingFlags.Instance | BindingFlags.NonPublic);
            int scored = f != null ? (int)f.GetValue(sHlfParty) : -1;
            bool? on = ModOn("hostleftscore");
            int[] now = HlfCounters();
            string deltas = "";
            for (int i = 0; i < sHlfSlots.Length; i++)
            {
                int d = now[i] - (sHlfBase != null ? sHlfBase[i] : 0);
                deltas += (i > 0 ? ", " : "") + sHlfNames[i] + " +" + d;
                r[sHlfNames[i].Replace(' ', '_')] = d;
            }
            string verdict = sHlfListed <= 0 || scored < 0 ? "NOBUG" : scored == 0 ? "BROKEN" : scored >= sHlfListed ? "FIXED" : "NOBUG";
            r["line"] = "hostleftscore force (switch " + (on == true ? "on" : "off") + "): " + sHlfListed + " guests listed at AllHostsHaveLeft, "
                + scored + " scored (mNumberOfGuests); verdict: " + verdict + "; deltas: " + deltas;
            r["listed"] = sHlfListed;
            r["scored"] = scored;
            return r;
        }
    }
}
