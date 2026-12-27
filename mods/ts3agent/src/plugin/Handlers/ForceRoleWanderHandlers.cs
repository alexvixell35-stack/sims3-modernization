using System;
using System.Collections.Generic;
using Sims3.Gameplay.Interfaces;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Roles;

namespace Ts3Agent
{
    // rolewander_force (repro rolewander-force, docs/4300): EA's RoleHangAround loop never counts its wanders, so a stylist or
    // tattoo-artist role Sim only wanders and never runs the "2 wanders, then back to the station" cycle.
    //   {op: "setup"}  picks a role Sim running RoleHangAround; if none does, an active Stylist / TattooArtist role whose Sim is
    //                  in the world gets EA's own role-start push (RoleGivingObject.PushRoleStartingInteraction). Remembers the
    //                  counters. Answer "case": false when the world has no such role (the job then fails at its mustMatch).
    //   {op: "kick"}   moves the running loop's mTimeOfLastAction far back, so EA's next loop pass acts at once (the wait the
    //                  tunables set is only skipped, EA's branch tests and walks run as they are).
    //   {op: "read"}   line "rolewander force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup.
    //                  BROKEN = EA wandered and the count stayed 0 (would up); FIXED = wanders counted (and a reset after the
    //                  second, when the arm kicked often enough).
    public static partial class Handlers
    {
        static void RegisterForceRoleWander() { Dispatcher.Register("rolewander_force", ForceRoleWander); }

        static Sim sRwfSim;
        static int[] sRwfBase;
        const int kRwfCounted = 39400, kRwfReset = 39401, kRwfWould = 39402, kRwfErr = 39403;
        static readonly FieldInfo sRwfLast = typeof(RoleHangAround).GetField("mTimeOfLastAction", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sRwfCount = typeof(RoleHangAround).GetField("mWanderAmounts", BindingFlags.Instance | BindingFlags.NonPublic);

        static int[] RwfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRwfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim sRwfMade;
        static bool sRwfAdded;
        static string sRwfTest;

        static string RwfTest(Sims3.Gameplay.Interactions.InteractionInstance i)
        {
            Sims3.Gameplay.Interactions.InteractionInstanceParameters p = i.GetInteractionParameters();
            Sims3.SimIFace.GreyedOutTooltipCallback c = null;
            return i.InteractionDefinition.Test(ref p, ref c).ToString();
        }

        // No salon in this town: a townie gets the role of a styling station or tattoo chair that the repro bought.
        static Sim RwfMake()
        {
            if (sRwfMade != null && !sRwfMade.HasBeenDestroyed) return RwfAtStation() ? RwfPush() : null;
            IRoleGiver giver = null;
            foreach (IRoleGiver g in Sims3.Gameplay.Queries.GetObjects<IRoleGiver>())
                if (g != null && g.InWorld && g.LotCurrent != null && !g.LotCurrent.IsWorldLot && (g.RoleType == Role.RoleType.Stylist || g.RoleType == Role.RoleType.TattooArtist)) { giver = g; break; }
            Sim who = giver == null ? null : TbNpc(delegate (Sim s) { return s.Occupation == null && s.School == null && (s.OccultManager == null || !s.OccultManager.HasAnyOccultType()); });  // a werewolf changes shape instead, a job calls the Sim away
            if (who == null) return null;
            RoleLocationMerchant r = new RoleLocationMerchant();  // any Role class: the loop asks only for type, active and giver
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            typeof(Role).GetField("mType", all).SetValue(r, giver.RoleType);
            typeof(Role).GetField("mSim", all).SetValue(r, who.SimDescription);
            typeof(Role).GetField("mRoleGivingObject", all).SetValue(r, giver);
            typeof(Role).GetField("mIsActive", all).SetValue(r, true);
            who.SimDescription.AssignedRole = r;
            sRwfMade = who;
            who.Autonomy.AllowedToRunMetaAutonomy = false;  // no trip to another lot
            return RwfAtStation() ? RwfPush() : null;
        }

        // The Sim of the first arm has wandered off: brought back, and the step is asked again.
        static bool RwfAtStation()
        {
            IRoleGiver at = sRwfMade.SimDescription.AssignedRole.RoleGivingObject;
            if (sRwfMade.LotCurrent == at.LotCurrent) return true;
            SetupSimsAt(new List<Sim> { sRwfMade }, at.LotCurrent, at.Position + at.ForwardVector * 2f, true, true, true, false);
            throw new McpException("rolewander_force: " + sRwfMade.FullName + " is not at the station yet");
        }

        static Sim RwfPush()
        {
            sRwfMade.InteractionQueue.CancelAllInteractions();
            RwfHang(sRwfMade);
            return sRwfMade;
        }

        // A styling station pushes nothing itself, a tattoo chair a visit to its lot: the hang-around order they both offer.
        static void RwfHang(Sim s)
        {
            if (s.InteractionQueue.Count == 0) s.ClearExitReasons();
            if (s.LotCurrent != null) s.GreetSimOnLot(s.LotCurrent);  // the bought station is at the player's home: EA refuses its orders to a stranger who was not asked in
            IRoleGiver at = s.SimDescription.AssignedRole.RoleGivingObject;
            Type d = at.GetType();
            while (d != null && d.GetNestedType("HangAround", BindingFlags.Public | BindingFlags.NonPublic) == null) d = d.BaseType;
            if (d == null) { at.PushRoleStartingInteraction(s); return; }
            Sims3.Gameplay.Interactions.InteractionDefinition def = (Sims3.Gameplay.Interactions.InteractionDefinition)Activator.CreateInstance(d.GetNestedType("HangAround", BindingFlags.Public | BindingFlags.NonPublic), true);
            Sims3.Gameplay.Interactions.InteractionInstance ord = def.CreateInstance(at, s, new Sims3.Gameplay.Interactions.InteractionPriority(Sims3.Gameplay.Interactions.InteractionPriorityLevel.ESRB), true, false);
            sRwfTest = RwfTest(ord);
            sRwfAdded = s.InteractionQueue.AddNext(ord);
        }

        static RoleHangAround RwfLoop(Sim s)
        {
            return s == null || s.HasBeenDestroyed ? null : s.CurrentInteraction as RoleHangAround;
        }

        static object ForceRoleWander(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null;
                string how = "running";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (RwfLoop(s) != null) { pick = s; break; }
                if (pick == null)
                {
                    foreach (Role.RoleType t in new Role.RoleType[] { Role.RoleType.Stylist, Role.RoleType.TattooArtist })
                    {
                        List<Role> roles = RoleManager.GetRolesOfType(t);
                        if (roles == null) continue;
                        foreach (Role r in roles)
                        {
                            Sim s = r == null || !r.IsActive || r.RoleGivingObject == null ? null : r.SimInRole;
                            if (s == null || s.HasBeenDestroyed || !s.InWorld) continue;
                            s.InteractionQueue.CancelAllInteractions();
                            r.RoleGivingObject.PushRoleStartingInteraction(s);
                            pick = s; how = "pushed " + t; break;
                        }
                        if (pick != null) break;
                    }
                }
                if (pick == null) { pick = RwfMake(); how = "role made for the test"; }
                Dictionary<string, object> res = Util.Obj();
                res["case"] = pick != null;
                if (pick == null) { res["line"] = "rolewander force: no role Sim with RoleHangAround and no active Stylist / TattooArtist role in this world: NOCASE"; return res; }
                sRwfSim = pick;
                sRwfBase = (int[])RwfCounters().Clone();
                res["sim"] = pick.FullName; res["how"] = how;
                return res;
            }
            if (sRwfSim == null || sRwfBase == null) throw new McpException("rolewander_force: run op setup first");
            if (op == "kick")
            {
                RoleHangAround h = RwfLoop(sRwfSim);
                if (h == null)
                {
                    Sims3.Gameplay.Interactions.InteractionInstance now = sRwfSim.CurrentInteraction;
                    Role role = sRwfSim.SimDescription.AssignedRole;
                    if (sRwfSim == sRwfMade && role != null) RwfAtStation();
                    if (sRwfSim.InteractionQueue.Count == 0 && role != null && role.RoleGivingObject != null) RwfHang(sRwfSim);
                    throw new McpException("rolewander_force: " + sRwfSim.FullName + " has not started to hang around yet (now " + (now == null ? "nothing" : now.GetType().FullName) + ", queued " + sRwfSim.InteractionQueue.Count + ", last order taken " + sRwfAdded + " (test " + sRwfTest + ")" + ", role " + (role == null ? "none" : role.Type + " active " + role.IsActive) + ", exit " + sRwfSim.ExitReason + ")");
                }
                Dictionary<string, object> k = Util.Obj();
                k["running"] = h != null;
                if (h != null && sRwfLast != null) { sRwfLast.SetValue(h, -100000f); k["count"] = sRwfCount == null ? -1 : (int)sRwfCount.GetValue(h); }
                return k;
            }
            if (op != "read") throw new McpException("rolewander_force: op setup|kick|read");
            int[] c = RwfCounters();
            int counted = c[kRwfCounted] - sRwfBase[kRwfCounted], reset = c[kRwfReset] - sRwfBase[kRwfReset], would = c[kRwfWould] - sRwfBase[kRwfWould], err = c[kRwfErr] - sRwfBase[kRwfErr];
            bool? on = ModOn("rolewander");
            string verdict = err > 0 ? "NOBUG" : would > 0 && counted == 0 ? "BROKEN" : counted > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "rolewander force (switch " + (on == true ? "on" : "off") + "): " + sRwfSim.FullName + "; wanders left uncounted " + would
                + ", wanders counted " + counted + ", cycles reset " + reset + ", errors " + err + "; verdict: " + verdict;
            o["would_39402"] = would; o["counted_39400"] = counted; o["reset_39401"] = reset; o["errors_39403"] = err;
            return o;
        }
    }
}
