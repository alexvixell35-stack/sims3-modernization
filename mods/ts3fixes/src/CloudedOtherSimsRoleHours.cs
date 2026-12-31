// Clouded lots, package RH: role Sims in role hours, tourist, bartender. EA ends the role, the body fades, the role stays; EA's own
// StartRole makes the body again. Handoff: docs/handoff/clouded-held-rh-1228.md. EA line numbers: 1.69 Sims3GameplaySystems.il.
// EndRole can sleep (RoleSpecialMerchant, outfit switch), so it never runs under a frame of ours: EA's OneShotFunction calls it.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        sealed class OsRhHere { public ulong Lot; public double T0; }
        static readonly Dictionary<ulong, OsRhHere> sOsRhHere = new Dictionary<ulong, OsRhHere>();   // Sim: the lot it is asked on, since when
        static readonly Dictionary<Role, double> sOsRhLeft = new Dictionary<Role, double>();         // role: when we last ended it
        static readonly Dictionary<Role, Sim> sOsRhEnding = new Dictionary<Role, Sim>();             // EA's end asked for, body not faded yet
        static readonly Dictionary<Role, bool> sOsRhOwnPost = new Dictionary<Role, bool>();       // left from the lot of its own post, that lot not out yet
        static bool sOsRhStartSafe; static long sOsRhNext;

        // private or protected in EA's Role on 1.67 and 1.69. Not IsTryingToStartRole: our hook answers true there for a kept role
        static readonly FieldInfo sOsRhSim = typeof(Role).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sOsRhShot = typeof(Role).GetField("mStartRoleOneShot", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sOsRhStart = typeof(Role).GetMethod("StartRoleAlarmHandler", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
        static SimDescription OsRhSim(Role r) { return (SimDescription)sOsRhSim.GetValue(r); }
        static bool OsRhStarting(Role r) { return sOsRhShot.GetValue(r) != null; }
        static bool OsRhShotLive(Role r) { OneShotFunction f = (OneShotFunction)sOsRhShot.GetValue(r); return f != null && f.ObjectId.IsValid; }   // EA's IsTryingToStartRole without our hook
        static int sOsRhSaved, sOsRhSaveFailed;   // the last OsRhBeforeSave: roles with a pending start, roles that got none

        // world load and unload (the join: OsReset)
        static void OsRhReset() { sOsRhHere.Clear(); sOsRhLeft.Clear(); sOsRhEnding.Clear(); sOsRhOwnPost.Clear(); sOsRhNext = 0; }

        static double OsRhMin() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static double OsRhSince(Role r) { double t; return sOsRhLeft.TryGetValue(r, out t) ? OsRhMin() - t : -1; }
        static bool OsRhTravel(Role r) { return r.Type == Role.RoleType.Explorer || r.Type == Role.RoleType.TimeTraveler || r.Type == Role.RoleType.FutureHobo; }
        static string OsRhName(Role r)
        {
            return OtherSimsRoleHoursCore.Name(r.Type == Role.RoleType.Tourist, OsRhTravel(r), r.Type == Role.RoleType.Bartender || r.Type == Role.RoleType.BaristaBarTender);
        }
        static bool OsRhOn(Role r) { return Instantiator.kCloudedOtherSims && OtherSimsRoleHoursCore.Open(r.Type == Role.RoleType.Tourist, r.Type.ToString(), Instantiator.kCloudedOtherSimsHold); }
        static bool OsRhExcluded(Role r) { return r is NPCAnimal || OsRhTravel(r) || r.Type == Role.RoleType.Tourist || r.Type == Role.RoleType.SpecialMerchant; }

        // a role without a body has no Sim to ask about: no household and the player's household count as the player
        static bool OsRhHousehold(Role r)
        {
            string why;
            SimDescription d = OsRhSim(r);
            if (d == null || d.Household == null || d.Household == Household.ActiveHousehold) return true;
            return d.CreatedSim != null && CqHousehold(d.CreatedSim, out why);
        }

        static bool OsRhInHours(Role r)
        {
            RoleData data = r.Data;
            if (data != null && data.IsValidTimeForRole()) return true;
            IRoleGiverExtended own = r.RoleGivingObject as IRoleGiverExtended;
            if (own == null) return false;
            float a, b;
            own.GetRoleTimes(out a, out b);
            return SimClock.IsTimeBetweenTimes(a, b);
        }

        static void OsRhLog(Role r, string act, string why)
        {
            SimDescription d = OsRhSim(r);
            DiagLine("other-sims: type=" + OsRhName(r) + " role=" + r.Type + " sim=" + OtherSimsCore.OneLine(d == null ? null : d.FullName) + " act=" + act + " why=" + why);
        }

        // startSafe: package R's StartRole hook is in (the body is made on a loaded lot). Asked from OsAsk only: household and seen are done
        internal static OsAnswer OsRhAsk(Sim s, Lot lot, int type, bool startSafe)
        {
            if (sOsRhSim == null || sOsRhShot == null || sOsRhStart == null) startSafe = false;   // no way back: every type holds
            sOsRhStartSafe = startSafe;
            Role r = s.SimDescription.AssignedRole;
            if (r == null) return OsHold(type, "no role");
            string name = OsRhName(r);
            if (!OtherSimsRoleHoursCore.Open(r.Type == Role.RoleType.Tourist, r.Type.ToString(), Instantiator.kCloudedOtherSimsHold)) return OsHold(type, name + ": held back");
            string no;
            if (r.Type == Role.RoleType.Tourist) no = OtherSimsRoleHoursCore.Tourist(s.LotHome != null, !OsOnlyInitialItems(s), ScPlayerBusy(s));
            else
            {
                IRoleGiver g = r.RoleGivingObject;
                no = OtherSimsRoleHoursCore.Role(startSafe, r.Type == Role.RoleType.SpecialMerchant, r is NPCAnimal, OsRhTravel(r), r.IsActive, OsRhStarting(r),
                    r.IsSimGood(), g != null, g != null && g.InWorld, OsPostOn(g, lot), OsRhMinutesHere(s, lot), OsRhSince(r), !OsOnlyInitialItems(s), ScPlayerBusy(s));
            }
            if (no != null) return OsHold(type, name + ": " + no);
            OsAnswer a = new OsAnswer(); a.Type = type; a.Act = OtherSimsCore.kLeave; a.Why = name;
            return a;
        }

        static bool OsPostOn(IRoleGiver g, Lot lot) { return g != null && lot != null && g.LotCurrent == lot; }

        // shared with package R: the post stands on a clouded lot (never paged in, or out again). The giver itself stays live and InWorld
        internal static bool OsPostLotOut(IRoleGiver g)
        {
            Lot l = g == null ? null : g.LotCurrent;
            return l != null && !l.IsWorldLot && (CbIndex(l.LotId) >= 0 || RcIsOut(l.LotId));
        }

        static double OsRhMinutesHere(Sim s, Lot lot)
        {
            ulong id = s.SimDescription.SimDescriptionId;
            OsRhHere h;
            if (!sOsRhHere.TryGetValue(id, out h) || h.Lot != lot.LotId)
            {
                if (sOsRhHere.Count >= kCqMemoMax) sOsRhHere.Clear();
                sOsRhHere[id] = h = new OsRhHere(); h.Lot = lot.LotId; h.T0 = OsRhMin();
            }
            return OsRhMin() - h.T0;
        }

        internal static bool OsRhLeave(Sim s, Lot lot, int type)
        {
            if (OsRhAsk(s, lot, type, sOsRhStartSafe).Act != OtherSimsCore.kLeave) return false;   // the clock may have moved since the ask
            Role r = s.SimDescription.AssignedRole;
            if (r.Type == Role.RoleType.Tourist) { Sim.MakeSimGoHome(s, false); return true; }   // EA's end of the visit: SendTouristHome 200302
            sOsRhLeft[r] = OsRhMin();
            sOsRhEnding[r] = s;
            if (OsPostOn(r.RoleGivingObject, lot)) sOsRhOwnPost[r] = true; else sOsRhOwnPost.Remove(r);
            MethodInfo end = typeof(Role).GetMethod("EndRole", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            Simulator.AddObject(new OneShotFunction((Function)Fixes.Bind(typeof(Function), r, BodyOn(r.GetType(), end))));   // EA types only: a save that catches it names nothing of ours
            return true;
        }

        // the join: first line of OsStep, before its switch test (the switch turned off gives the roles back)
        static void OsRhStep()
        {
            if (sOsRhEnding.Count == 0 && sOsRhLeft.Count == 0 && !Instantiator.kCloudedOtherSims) return;
            try
            {
                OsRhFinish();
                long now = CbNowUs();
                if (now < sOsRhNext) return;
                sOsRhNext = now + kOsRoundUs;
                OsRhStartAll(false);
            }
            catch (Exception x) { DiagLine("other-sims: type=rolehours act=failed why=step threw " + x.GetType().Name); }
        }

        static void OsRhFinish()
        {
            if (sOsRhEnding.Count == 0) return;
            Dictionary<Sim, bool> carriers = OsCarriers(Sims3.Gameplay.Queries.GetObjects<Sim>());
            foreach (KeyValuePair<Role, Sim> e in new List<KeyValuePair<Role, Sim>>(sOsRhEnding))
            {
                Role r = e.Key; Sim s = e.Value;
                if (s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.AssignedRole != r) { sOsRhEnding.Remove(r); continue; }
                int act = OtherSimsRoleHoursCore.AfterEnd(r.IsActive, r.IsSimGood() && OsRhOn(r), OsRhHousehold(r), TownieUnseen(s, null), OsInSlot(s, carriers));
                if (act == OtherSimsRoleHoursCore.kWait) continue;
                sOsRhEnding.Remove(r);
                if (act == OtherSimsRoleHoursCore.kBack) { sOsRhStart.Invoke(r, null); OsRhLog(r, "back", "not free to leave after the end"); continue; }
                s.SetObjectToReset();   // as UdFade: reset, then fade and destroy
                s.FadeOut(false, true);
                OsRhLog(r, "fade", "role ended, role kept");
            }
        }

        // EA's own start for roles without a body. saving: every one of them, so a save holds EA's pending start and not a bare role
        static void OsRhStartAll(bool saving)
        {
            RoleManager m = RoleManager.sRoleManager;
            if (m == null || m.mRoles == null) return;
            foreach (List<Role> l in new List<List<Role>>(m.mRoles.Values))
            {
                if (l == null) continue;
                foreach (Role r in new List<Role>(l))
                {
                    try { OsRhStartOne(r, saving); }
                    catch (Exception x)
                    {   // one bad role costs its own start, not that of the others
                        if (saving) sOsRhSaveFailed++;
                        DiagLine("other-sims: type=rolehours act=failed why=" + (saving ? "presave start" : "start") + " threw " + (x.InnerException ?? x).GetType().Name);
                    }
                }
            }
        }

        static void OsRhStartOne(Role r, bool saving)
        {
            if (r == null) return;
            int start = OtherSimsRoleHoursCore.SaveStart(OsRhStarting(r), OsRhShotLive(r));
            if (start == OtherSimsRoleHoursCore.kSavePending || (start == OtherSimsRoleHoursCore.kSaveRearm && !saving) || r.IsActive || OsRhExcluded(r) || OsRhSim(r) == null || OsRhSim(r).CreatedSim != null || OsRhHousehold(r)) return;
            bool ours = sOsRhLeft.ContainsKey(r), on = OsRhOn(r) && sOsRhStartSafe;
            if (!on && !ours) return;
            IRoleGiver g = r.RoleGivingObject;
            bool now = saving || !on;   // the rest time does not count then
            bool lotOut = OsPostLotOut(g);
            if (lotOut) sOsRhOwnPost.Remove(r);   // it did go out: the post is filled as soon as the lot is back
            if (OtherSimsRoleHoursCore.PostWaits(lotOut, now)) return;
            if (!OtherSimsRoleHoursCore.RestartDue(OsRhInHours(r), r.IsSimGood(), g == null || g.InWorld, now || (g != null && !sOsRhOwnPost.ContainsKey(r)), OsRhSince(r))) return;
            if (start == OtherSimsRoleHoursCore.kSaveRearm) sOsRhShot.SetValue(r, null);   // EA's handler does nothing while the field is set
            sOsRhStart.Invoke(r, null);   // only queues EA's one-shot: no sleep, no body, no frame of ours in the file
            if (saving && !OsRhShotLive(r)) { sOsRhSaveFailed++; OsRhLog(r, "failed", "presave start"); return; }
            if (saving) sOsRhSaved++;
            OsRhLog(r, "back", saving ? "save" : on ? "start asked" : "switch off");
        }

        // the join: the step before a save, on the sim thread before EA writes. Never stops the save
        internal static void OsRhBeforeSave()
        {
            if (sOsRhLeft.Count == 0 && !Instantiator.kCloudedOtherSims) return;
            long t0 = CbNowUs();
            sOsRhSaved = sOsRhSaveFailed = 0;
            try { OsRhStartAll(true); }
            catch (Exception x) { DiagLine("other-sims: type=rolehours act=failed why=save threw " + x.GetType().Name); }
            if (sOsRhSaved + sOsRhSaveFailed > 0) DiagLine("other-sims: type=rolehours act=presave roles=" + sOsRhSaved + " failed=" + sOsRhSaveFailed + " us=" + (CbNowUs() - t0));
        }

        static bool OsRhKeeps(Role r)
        {
            try
            {
                return Instantiator.kCloudedOtherSims && OtherSimsRoleHoursCore.Keep(Instantiator.kCloudedOtherSims, sOsRhStartSafe, OsRhOn(r), OsRhSim(r) == null || OsRhSim(r).CreatedSim != null, r.IsActive, OsRhHousehold(r) || CloudScopeCore.Household(CqCode(OsRhSim(r), null)), OsRhExcluded(r));
            }
            catch (Exception) { return false; }   // EA's own answer
        }

        // Role.IsTryingToStartRole has one EA caller, the manager pass (2621391): true there skips only "no body in role hours".
        // A getter that cannot sleep: this frame is never in a save
        public class OsRhTryingHook
        {
            public bool TryingHook() { return TryingOrig() || OsRhKeeps((Role)(object)this); }
            public bool TryingOrig() { return false; } // Role.get_IsTryingToStartRole
        }
    }
}
