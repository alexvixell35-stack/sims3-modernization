using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // role_orphans {"expect":"more"|"none"}: Sims whose role stands in no list of the RoleManager (docs/2310, ts3fixes RegisterRoles.cs), for all but the active household.
    //   {"seed":N} first makes N homeless town Sims who can take a role: EA takes paparazzi from them. Without "expect" it notes the number. "more" wants a higher number than noted, "none" wants 0 and no type above the number the game wants.
    public static partial class Handlers
    {
        static int sRoleOrphansNoted;

        static void RegisterForceRegisterRoles()
        {
            Dispatcher.Register("role_orphans", RoleOrphans);
        }

        static object RoleOrphans(Args a)
        {
            RequireLive();
            RoleManager rm = RoleManager.sRoleManager;
            if (a.Has("seed"))
                for (long i = a.Long("seed"); i > 0; i--) SimUtils.HouseholdCreationSpec.MakeFamilyForRoles(1, RoleData.GetDataForCurrentWorld(Role.RoleType.Paparazzi, true)).Instantiate(GameUtils.GetCurrentWorld());
            SortedDictionary<string, int> listed = new SortedDictionary<string, int>(), lost = new SortedDictionary<string, int>();
            bool over = false;
            foreach (KeyValuePair<Role.RoleType, List<Role>> kv in rm.mRoles)
            {
                listed[kv.Key.ToString()] = kv.Value == null ? -1 : kv.Value.Count;
                RoleData d = RoleData.GetDataForCurrentWorld(kv.Key, true);
                if (kv.Key == Role.RoleType.Paparazzi && kv.Value != null && kv.Value.Count > d.Number) over = true;
            }
            int n = 0, all = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == Household.ActiveHousehold) continue;
                foreach (SimDescription sd in h.AllSimDescriptions)
                {
                    all++;
                    Role r = sd.AssignedRole;
                    List<Role> l;
                    if (r == null || rm.mRoles.TryGetValue(r.Type, out l) && l != null && l.Contains(r)) continue;
                    string t = r.Type.ToString();
                    int k;
                    lost.TryGetValue(t, out k);
                    lost[t] = k + 1;
                    n++;
                }
            }
            string line = "roles: " + n + " in no list, " + all + " town Sims (noted " + sRoleOrphansNoted + "):";
            foreach (KeyValuePair<string, int> kv in lost) line += " " + kv.Key + " " + kv.Value;
            line += "; listed:";
            foreach (KeyValuePair<string, int> kv in listed) line += " " + kv.Key + " " + kv.Value;
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["line"] = line + "; EA's task " + (rm.mRoleTask.IsValid ? "runs" : "gone");
            string want = a.Has("expect") ? a.Str("expect") : "";
            if (want == "more") res["verdict"] = n > sRoleOrphansNoted ? "verdict: BROKEN" : "verdict: NOBUG";
            else if (want == "none") res["verdict"] = n == 0 && !over ? "verdict: FIXED" : "verdict: BROKEN";
            sRoleOrphansNoted = n;
            return res;
        }
    }
}
