using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2310 registerroles: at a world load NRaas Register puts { LocationMerchant: null } in place of EA's role lists, so that EA's RoleManagerTask fails at
    //   its first pass; at the first clock tick Register puts the real lists back and runs roles by itself. rolenullpurge took that mark for save damage and
    //   removed it, so EA's task saw empty lists and hired paparazzi and animals again at each load. Those roles then stood in no list: nobody counted or ended them.
    // Here the mark stays and EA's task ends. Roles in no list are put back once per load, up to the number the game wants; the rest of them end. The Sims stay in town.
    public static partial class Fixes
    {
        static WeakReference sRgrDone = new WeakReference(null);   // the RoleManager that was repaired; every load makes a new one
        static int sRgrRegister = -1;

        static void ApplyRegisterRoles()
        {
            Patch(typeof(RoleManager), "VerifyRoleGivingObjectRoles", Type.EmptyTypes, typeof(RegisterRolesHook), "VerifyHook", "VerifyOrig");
        }

        // Register's mark, and not a damaged save: Register makes EA's task invalid when it takes over, and a save without Register has nobody who meant it.
        static bool RgrIsMark(Dictionary<Role.RoleType, List<Role>> roles)
        {
            List<Role> l;
            if (roles.Count != 1 || !roles.TryGetValue(Role.RoleType.LocationMerchant, out l) || l != null) return false;
            if (RoleManager.sRoleManager == null || roles != RoleManager.sRoleManager.mRoles || !RoleManager.sRoleManager.mRoleTask.IsValid || !ShortcutOn("registerroles")) return false;
            if (sRgrRegister < 0) sRgrRegister = GameAssembly("NRaasRegister") == null ? 0 : 1;
            return sRgrRegister == 1;
        }

        static void RgrAdopt(RoleManager rm)
        {
            int back = 0, ended = 0;
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                if (h == null || h == Household.ActiveHousehold) continue;
                foreach (SimDescription sd in new List<SimDescription>(h.AllSimDescriptions))
                {
                    Role r = sd == null ? null : sd.AssignedRole;
                    if (r == null || r.SimInRole != sd.CreatedSim || IsPlayerDesc(sd)) continue;
                    RoleData data = RoleData.GetDataForCurrentWorld(r.Type, true);
                    List<Role> l;
                    bool has = rm.mRoles.TryGetValue(r.Type, out l) && l != null;
                    if (data == null || has && l.Contains(r)) continue;
                    IRoleGiver g = r.RoleGivingObject;
                    Role now = g == null ? null : g.CurrentRole;
                    if (g != null ? now == r && !g.HasBeenDestroyed : (has ? l.Count : 0) < data.Number) { rm.AddRole(r); back++; continue; }
                    try { r.RemoveSimFromRole(); ended++; }
                    finally { if (now != null && now != r) g.CurrentRole = now; }   // RemoveSimFromRole empties the place, also when another Sim has it
                }
            }
            if (back + ended > 0) DiagLine("registerroles: " + back + " roles put back in the list, " + ended + " surplus roles ended");
        }

        public class RegisterRolesHook
        {
            public void VerifyHook()
            {
                object o = this;
                if (RgrIsMark(((RoleManager)o).mRoles))
                {
                    // EA's task catches this and stops without an error. It must not sleep here until Register removes it: after that removal nothing of this method
                    // runs any more, EA's pass goes on by itself and throws at its first pause.
                    DiagLine("registerroles: EA's role task ends, Register runs the roles");
                    throw new ResetException();
                }
                VerifyOrig();
                if (sRgrDone.Target == o || !ShortcutOn("registerroles")) return;
                sRgrDone = new WeakReference(o);
                try { RgrAdopt((RoleManager)o); }
                catch (Exception e) { DiagLine("registerroles: " + e.GetType().Name + " " + e.Message); }
            }

            public void VerifyOrig() { }   // receives EA's body
        }
    }
}
