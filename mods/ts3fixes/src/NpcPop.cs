using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/997: NPC population and role churn. Three switches, all default off.
    //
    // doorbumpdedup (DoorGen.cs hooks call the helpers here): DoorGen sends a door-input bump after Household
    // .AddGreetedLotToHousehold / RemoveGreetedLotForHousehold, Household.Add and RoleManagerTask.FillInWorldRole whatever
    // the call did. A bump clears ts3native's DoorMemoX / DoorShare rows and (PR #920, replanmemo) every replan memo. With
    // the switch on, a bump is skipped when the call changed nothing a door reads [verified, decompiled]:
    //   greeting: the household's greeted-lot count and the lot's per-Sim list count are equal before and after (Add only
    //     adds, Remove only removes; the rest of both bodies is rich-info learning and the active lot's display level);
    //   Household.Add of a Sim already in the household (Members.Add answers false: EA's body does nothing else);
    //   FillInWorldRole that returned no role (its no-role paths only shorten its own candidate lists and the preferred-Sim
    //     list; the one path that clears a role, the Future servobot pick, always ends in Role.CreateRole, which bumps).
    //   OccultManager.AddOccultType / RemoveOccultType that left the occult mask as it was, and an OnFire / Torched buff
    //     added or removed while the lot stays on fire anyway (NpcPop2.cs helpers, counters 6900-6904).
    // Counters: [6800] greeting bumps skipped, [6801] greeting no-ops seen with the switch off, [6802] greeting bumps kept
    // (state changed), [6803] FillInWorldRole bumps skipped, [6804] would (off), [6805] Household.Add bumps skipped,
    // [6806] would (off), [6807] errors.
    //
    // sendhomenull / sendhomenullhh: SimDescription.SendSimHome, for a Sim with a home lot and no Sim object, does
    // `Instantiate(lotHome.EntryPoint()).MoveToRoutablePointInsideNearFrontDoor(lotHome)` with no null check; Instantiate
    // returns null when the engine refuses the object (GlobalFunctions.CreateObjectWithOverrides). On the role task
    // (RoleManagerTask.AddMoreInWorldSims moves a new resident household in and sends each member home) the
    // NullReferenceException ends RoleManagerTask.Simulate, which catches only ResetException: no role is filled again
    // until the next load. With the switch on, that branch runs here with the check: the same calls, and no move when no
    // Sim came back. NPC descriptions only; sendhomenullhh lets household ones (IsPlayerDesc) through too.
    // Counters: [6810] null Sims caught, [6811] household exempt (sendhomenullhh off), [6812] guarded calls, [6813] errors.
    //
    // npcpopcensus (log only): role made / removed (and why), short-lived roles, households the role task made, Sim
    // instantiations by scope, null instantiations and re-instantiations of the same Sim, one line per sim day.
    // Counters: [6820] roles made, [6821] roles removed, [6822] removed within 2 sim-h of being made, [6823] removed with
    // no Sim in the world, [6824] removed with the Sim no longer good for it, [6825] households made while the role task
    // added Sims, [6826] instantiations, [6827] instantiations that returned null, [6828] re-instantiations within 3 sim-h,
    // [6829] of them household-scope, [6830] role Sims, [6831] service Sims, [6832] errors, [6833] day lines.
    public static partial class Fixes
    {
        static void ApplyNpcPop()
        {
            // Each swap goes in only when one of its own switches is True in the package (as portalask / handoffwake): with
            // every switch off nothing here is patched and the DoorGen hooks do no dedup reads (sNpDedupWork false).
            // tools/selftest/npcpop checks this source gate. Called from ApplyTuned: in Apply (static constructor) every
            // switch still reads its C# default, so an --on package patched nothing (docs/124 17.8).
            sNpDedupWork = Instantiator.kDoorBumpDedup || Instantiator.kNpcPopCensus;
            if (Instantiator.kSendHomeNull || Instantiator.kSendHomeNullHousehold) Patch(typeof(SimDescription), "SendSimHome", Type.EmptyTypes, typeof(NpcPopSendHook), "SendHook", "SendOrig");
            if (Instantiator.kNpcPopCensus) Patch(typeof(Role), "CreateRole", new Type[] { typeof(RoleData), typeof(SimDescription), typeof(Sims3.Gameplay.Interfaces.IRoleGiver) }, typeof(NpcPopRoleHook), "CreateHook", "CreateOrig");
            if (Instantiator.kNpcPopCensus) Patch(typeof(Role), "RemoveSimFromRole", Type.EmptyTypes, typeof(NpcPopRoleHook), "RemoveHook", "RemoveOrig");
            if (Instantiator.kNpcPopCensus) Patch(typeof(RoleManagerTask), "AddMoreInWorldSims", Type.EmptyTypes, typeof(NpcPopTaskHook), "AddHook", "AddOrig");
            if (Instantiator.kNpcPopCensus || Instantiator.kInstNullGuard) Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Vector3), typeof(ResourceKey), typeof(bool), typeof(bool) }, typeof(NpcPopInstHook), "InstHook", "InstOrig");
            if (Instantiator.kSendHomeNull || Instantiator.kSendHomeNullHousehold) TunedLog("kSendHomeNull", EpSwapCount(typeof(NpcPopSendHook)) > 0, "sendhomenull hook");
            if (Instantiator.kNpcPopCensus) TunedLog("kNpcPopCensus", EpSwapCount(typeof(NpcPopRoleHook)) > 1 && EpSwapCount(typeof(NpcPopTaskHook)) > 0 && EpSwapCount(typeof(NpcPopInstHook)) > 0, "npcpopcensus hooks");
            ApplyNpcPop2();  // NpcPop2.cs: instnullguard, servicesloopguard, servicerobotnull
        }

        // ---- doorbumpdedup helpers (called from DoorGen.cs) ----

        static FieldInfo sNpSimsGreeted;
        static bool sNpDedupWork;  // kDoorBumpDedup or kNpcPopCensus True in the package: DoorGen hooks read before / after state

        // greeted-lot count and the lot's per-Sim list count (-1: none); lots -1 when unreadable (then never skipped)
        static void NpGreetState(Household h, Lot lot, out int lots, out int sims)
        {
            lots = -1; sims = -1;
            try
            {
                if (h == null || lot == null) return;
                ICollection<Lot> gl = h.GreetedLots as ICollection<Lot>;
                if (gl == null) return;
                if (sNpSimsGreeted == null) sNpSimsGreeted = typeof(Household).GetField("mSimsGreetedOnLot", BindingFlags.Instance | BindingFlags.NonPublic);
                Dictionary<ulong, List<ObjectGuid>> d = sNpSimsGreeted != null ? sNpSimsGreeted.GetValue(h) as Dictionary<ulong, List<ObjectGuid>> : null;
                if (d == null) return;
                List<ObjectGuid> l;
                sims = d.TryGetValue(lot.LotId, out l) && l != null ? l.Count : -1;
                lots = gl.Count;
            }
            catch (Exception) { lots = -1; PatchCounters()[6807]++; }
        }

        // true = send the bump
        static bool NpGreetBump(int lotsBefore, int simsBefore, int lotsAfter, int simsAfter)
        {
            if (lotsBefore < 0 || lotsAfter < 0) return true;
            int d = NpcPopCore.Bump(ShortcutOn("doorbumpdedup"), NpcPopCore.GreetChanged(lotsBefore, simsBefore, lotsAfter, simsAfter));
            if (d == NpcPopCore.kBump) { PatchCounters()[6802]++; return true; }
            if (d == NpcPopCore.kSkip) { PatchCounters()[6800]++; return false; }
            PatchCounters()[6801]++;
            return true;
        }

        static bool NpFillBump(Role made)
        {
            int d = NpcPopCore.Bump(ShortcutOn("doorbumpdedup"), made != null);
            if (d == NpcPopCore.kSkip) { PatchCounters()[6803]++; return false; }
            if (d == NpcPopCore.kWould) PatchCounters()[6804]++;
            return true;
        }

        static bool NpAddBump(bool wasMember)
        {
            int d = NpcPopCore.Bump(ShortcutOn("doorbumpdedup"), !wasMember);
            if (d == NpcPopCore.kSkip) { PatchCounters()[6805]++; return false; }
            if (d == NpcPopCore.kWould) PatchCounters()[6806]++;
            return true;
        }

        // ---- sendhomenull ----

        public class NpcPopSendHook
        {
            public void SendHook()
            {
                SimDescription d = (SimDescription)(object)this;
                Lot home = null;
                int k = NpcPopCore.kSendEa;
                try
                {
                    bool on = ShortcutOn("sendhomenull");
                    if (on)
                    {
                        home = d.LotHome;
                        k = NpcPopCore.SendHome(true, !IsPlayerDesc(d) || ShortcutOn("sendhomenullhh"), home != null, d.CreatedSim != null);
                    }
                }
                catch (Exception) { PatchCounters()[6813]++; k = NpcPopCore.kSendEa; }
                if (k == NpcPopCore.kSendExempt) PatchCounters()[6811]++;
                if (k != NpcPopCore.kSendGuard) { SendOrig(); return; }
                PatchCounters()[6812]++;
                // EA's branch for a home lot and no Sim, with the null check; EA's calls, in EA's order
                Sim sim = d.Instantiate(home.EntryPoint());
                if (sim == null) { PatchCounters()[6810]++; return; }
                sim.MoveToRoutablePointInsideNearFrontDoor(home);
            }
            public void SendOrig() { }
        }

        // ---- npcpopcensus ----

        static readonly Dictionary<Role, float> sNpRoleMade = new Dictionary<Role, float>();

        // world load (Instantiator): roles of the old world, and the service-throw budget of the old world
        public static void NpcPopWorldLoad() { FixGateCore.Forget(sNpRoleMade); FixGateCore.Forget(sNpSvcThrows); }
        static readonly Dictionary<ulong, float> sNpLastInst = new Dictionary<ulong, float>();
        static int sNpDay = -1;
        static int[] sNpDayBase;

        static float NpPopNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        // one line per sim day with the day's deltas; called from the census hooks
        static void NpDayLine()
        {
            int day = SimClock.ElapsedCalendarDays();
            int[] c = PatchCounters();
            if (sNpDayBase == null) { sNpDayBase = new int[14]; for (int i = 0; i < 14; i++) sNpDayBase[i] = c[6820 + i]; sNpDay = day; return; }
            if (day == sNpDay) return;
            int[] v = new int[14];
            for (int i = 0; i < 14; i++) { v[i] = c[6820 + i] - sNpDayBase[i]; sNpDayBase[i] = c[6820 + i]; }
            c[6833]++;
            DiagLine("ts3fixes: npcpopcensus: day " + sNpDay + ": roles made " + v[0] + " removed " + v[1] + " (short " + v[2]
                + ", no Sim " + v[3] + ", not good " + v[4] + "), role-task households " + v[5] + ", instantiations " + v[6]
                + " (null " + v[7] + ", again within 3 h " + v[8] + ", household " + v[9] + ", role " + v[10] + ", service " + v[11]
                + "), live roles " + sNpRoleMade.Count + ", door bumps skipped " + (c[6800] + c[6803] + c[6805])
                + " would " + (c[6801] + c[6804] + c[6806]) + " kept greet " + c[6802]);
            sNpDay = day;
        }

        public class NpcPopRoleHook
        {
            public static Role CreateHook(RoleData data, SimDescription s, Sims3.Gameplay.Interfaces.IRoleGiver g)
            {
                Role r = CreateOrig(data, s, g);
                if (r != null && ShortcutOn("npcpopcensus"))
                {
                    try
                    {
                        PatchCounters()[6820]++;
                        if (sNpRoleMade.Count > 4096) sNpRoleMade.Clear();  // bound: roles made before a reset are forgotten
                        sNpRoleMade[r] = NpPopNow();
                        NpDayLine();
                    }
                    catch (Exception) { PatchCounters()[6832]++; }
                }
                return r;
            }
            public static Role CreateOrig(RoleData data, SimDescription s, Sims3.Gameplay.Interfaces.IRoleGiver g) { return null; }

            public void RemoveHook()
            {
                Role r = (Role)(object)this;
                bool census = ShortcutOn("npcpopcensus");
                if (census)
                {
                    try
                    {
                        int[] c = PatchCounters();
                        c[6821]++;
                        float made;
                        if (sNpRoleMade.TryGetValue(r, out made)) { sNpRoleMade.Remove(r); if (NpcPopCore.ShortRole(made, NpPopNow())) c[6822]++; }
                        if (r.SimInRole == null) c[6823]++;
                        else if (!r.IsSimGood()) c[6824]++;
                        NpDayLine();
                    }
                    catch (Exception) { PatchCounters()[6832]++; }
                }
                RemoveOrig();
            }
            public void RemoveOrig() { }
        }

        public class NpcPopTaskHook
        {
            public bool AddHook()
            {
                int before = -1;
                if (ShortcutOn("npcpopcensus")) { try { before = Household.sHouseholdList.Count; } catch (Exception) { PatchCounters()[6832]++; } }
                bool r = AddOrig();
                if (before >= 0)
                {
                    try { int n = Household.sHouseholdList.Count - before; if (n > 0) PatchCounters()[6825] += n; NpDayLine(); }
                    catch (Exception) { PatchCounters()[6832]++; }
                }
                return r;
            }
            public bool AddOrig() { return false; }
        }

        public class NpcPopInstHook
        {
            public Sim InstHook(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate)
            {
                SimDescription d = (SimDescription)(object)this;
                bool census = d.CreatedSim == null && ShortcutOn("npcpopcensus");
                Sim s = InstOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate);
                if (s == null) sNpInstNullSeq++;  // instnullguard (NpcPop2.cs) reads it; patched only with npcpopcensus or instnullguard in the package
                if (census)
                {
                    try
                    {
                        int[] c = PatchCounters();
                        if (s == null) c[6827]++;
                        else
                        {
                            c[6826]++;
                            float now = NpPopNow(), last;
                            ulong id = d.SimDescriptionId;
                            if (sNpLastInst.TryGetValue(id, out last) && NpcPopCore.Reinstantiated(last, now)) c[6828]++;
                            if (sNpLastInst.Count > 8192) sNpLastInst.Clear();
                            sNpLastInst[id] = now;
                            if (IsPlayerDesc(d)) c[6829]++;
                            else if (d.AssignedRole != null) c[6830]++;
                            else if (d.Service != null || (d.Household != null && d.Household.IsServiceNpcHousehold)) c[6831]++;
                        }
                        NpDayLine();
                    }
                    catch (Exception) { PatchCounters()[6832]++; }
                }
                return s;
            }
            public Sim InstOrig(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate) { return null; }
        }
    }
}
