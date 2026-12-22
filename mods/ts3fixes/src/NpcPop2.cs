using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/997 §5-§7: the sibling round of NpcPop.cs. All default off.
    //
    // instnullguard: the Instantiate-null shape (tools/static/npcpop-siblings.semgrep.yml) at the two sites where the
    // NullReferenceException ends a task or alarm pass rather than one player-started interaction [verified, decompiled]:
    //   AddRoommate.Execute (story progression: Household.Add(null) when SimCreationSpec.Instantiate made no Sim, then
    //     SendSimHome; sendhomenull covers the latter) and Urnstone.GhostSpawn (19 call sites, the night ghost alarm among them:
    //     SetOpacity on a null Sim). The hook runs EA's method; a NullReferenceException is swallowed only when a
    //     SimDescription.Instantiate inside that very call returned null (NpcPop.cs counts them) or, for AddRoommate, the
    //     description it made is null; GhostSpawn then answers false (no ghost, EA's own failure answer). Both are NPC-only
    //     paths (a ghost in the NPC household, a roommate in an NPC household), so there is no hh variant.
    //   Counters [6880] roommate actions ended cleanly, [6881] ghost spawns answered false, [6882] other NREs passed on,
    //   [6883] would (switch off), [6884] errors.
    //
    // servicesloopguard (extends PR #905's taskloopguard family): Services.Simulate (one task runs every service: maid,
    // repair, pizza, babysitter, ...) catches only ResetException, so one exception from one Service.Simulate ends every
    // service for the session. Hook: EA's loop runs; on another exception the failing service's turn is skipped (the
    // loop's own index moves on), the task sleeps 1 sim-minute and runs EA's loop again; a service that has thrown
    // kServicesLoopMax times gives up (rethrow: EA's end). ResetException is never caught.
    //   Counters [6834] caught and resumed, [6835] gave up, [6838] errors.
    //
    // servicerobotnull (root cause of one such exception): Service.CreateOrUpdateServiceNpc for a new NPC calls
    // FindSuitableVirtualHome on CreateRobotSim's result (null when the servobot uniform is not a valid outfit or there is
    // no NPC household) or on CreateSimDescription's (null with no NPC household). The hook answers null there (the pool
    // refill's own "no Sim" answer) when the NPC household did not grow; anything else goes on.
    //   Counters [6836] null answered, [6837] passed on (a Sim was made before the exception).
    //
    // doorbumpdedup, occult and fire buffs (DoorGen.cs hooks): [6900] occult bumps skipped, [6901] would, [6902] fire-buff
    // bumps skipped, [6903] would, [6904] errors.
    public static partial class Fixes
    {
        static int sNpInstNullSeq;  // SimDescription.Instantiate calls that returned null (NpcPopInstHook)

        static readonly Type sNpRoommateType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddRoommate");
        static FieldInfo sNpSvcIndex;

        static void ApplyNpcPop2()
        {
            if (Instantiator.kInstNullGuard && sNpRoommateType != null) Patch(sNpRoommateType, "Execute", Type.EmptyTypes, typeof(NpcPopRoommateHook), "ExecHook", "ExecOrig");
            else if (Instantiator.kInstNullGuard) AppliedLog().Add("instnullguard: AddRoommate not found");
            if (Instantiator.kInstNullGuard) Patch(typeof(Urnstone), "GhostSpawn", new Type[] { typeof(bool), typeof(Vector3), typeof(Lot), typeof(bool), typeof(float) }, typeof(NpcPopGhostHook), "SpawnHook", "SpawnOrig");
            sNpSvcIndex = typeof(Services).GetField("mServiceIndex", BindingFlags.Instance | BindingFlags.NonPublic);
            if (Instantiator.kServicesLoopGuard) Patch(typeof(Services), "Simulate", Type.EmptyTypes, typeof(NpcPopServicesHook), "LoopHook", "LoopOrig");
            if (Instantiator.kServiceRobotNull) Patch(typeof(Service), "CreateOrUpdateServiceNpc", new Type[] { typeof(SimDescription), typeof(Lot) }, typeof(NpcPopServiceNpcHook), "CreateHook", "CreateOrig");
            if (Instantiator.kInstNullGuard) TunedLog("kInstNullGuard", EpSwapCount(typeof(NpcPopRoommateHook)) > 0 && EpSwapCount(typeof(NpcPopGhostHook)) > 0 && EpSwapCount(typeof(NpcPopInstHook)) > 0, "instnullguard hooks");
            if (Instantiator.kServicesLoopGuard) TunedLog("kServicesLoopGuard", EpSwapCount(typeof(NpcPopServicesHook)) > 0, "servicesloopguard hook");
            if (Instantiator.kServiceRobotNull) TunedLog("kServiceRobotNull", EpSwapCount(typeof(NpcPopServiceNpcHook)) > 0, "servicerobotnull hook");
        }

        // true = swallow
        static bool NpInstNullCaught(int seqBefore, bool extraNull, int slot)
        {
            int d = NpcPopCore.InstNullGuard(ShortcutOn("instnullguard"), sNpInstNullSeq != seqBefore || extraNull);
            int[] c = PatchCounters();
            if (d == NpcPopCore.kGuardSwallow) { c[slot]++; return true; }
            if (d == NpcPopCore.kGuardWould) c[6883]++; else c[6882]++;
            return false;
        }

        // A method of its own: a try inside the hook's catch would make its `throw;` raise ExecutionEngineException (docs/8100).
        static bool NpDescNull(object job)
        {
            try { return sRjSd != null && sRjSd.GetValue(job) == null; }
            catch (Exception) { PatchCounters()[6884]++; return false; }
        }

        public class NpcPopRoommateHook
        {
            public void ExecHook()
            {
                int seq = sNpInstNullSeq;
                try { ExecOrig(); }
                catch (NullReferenceException)
                {
                    if (!NpInstNullCaught(seq, NpDescNull(this), 6880)) throw;
                }
            }
            // ExecHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public void ExecHook_v036()
            {
                int seq = sNpInstNullSeq;
                try { ExecOrig(); }
                catch (NullReferenceException)
                {
                    bool descNull = false;
                    try { descNull = sRjSd != null && sRjSd.GetValue(this) == null; } catch (Exception) { PatchCounters()[6884]++; }
                    if (!NpInstNullCaught(seq, descNull, 6880)) throw;
                }
            }
            public void ExecOrig() { }
        }

        public class NpcPopGhostHook
        {
            public bool SpawnHook(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration)
            {
                int seq = sNpInstNullSeq;
                try { return SpawnOrig(creatingForBurialGround, position, lot, isAngry, spawnDuration); }
                catch (NullReferenceException)
                {
                    if (!NpInstNullCaught(seq, false, 6881)) throw;
                    return false;
                }
            }
            public bool SpawnOrig(bool creatingForBurialGround, Vector3 position, Lot lot, bool isAngry, float spawnDuration) { return false; }
        }

        static readonly Dictionary<string, int> sNpSvcThrows = new Dictionary<string, int>();

        // sim-minutes to sleep, -1 = give up / switch off
        static int NpServicesCaught(object task, Exception e)
        {
            if (!ShortcutOn("servicesloopguard")) return -1;
            int[] c = PatchCounters();
            string name = "?";
            try
            {
                int i = sNpSvcIndex != null ? (int)sNpSvcIndex.GetValue(task) : -1;
                List<Service> all = Services.AllServices;
                if (i >= 0 && i < all.Count && all[i] != null) name = all[i].ServiceType.ToString();
                if (sNpSvcIndex != null) sNpSvcIndex.SetValue(task, i + 1);  // the throwing service's turn is over; EA wraps the index itself
            }
            catch (Exception) { c[6838]++; }
            int n;
            sNpSvcThrows.TryGetValue(name, out n);
            sNpSvcThrows[name] = ++n;
            int min = NpcPopCore.ServicesLoopSleep(n);
            if (min < 0) c[6835]++; else c[6834]++;
            DiagLine("ts3fixes: servicesloopguard: " + name + " " + e.GetType().Name + ": " + e.Message + ", throw " + n + ", "
                + (min < 0 ? "gave up (EA's end of the task)" : "runs again in " + min + " sim-min"));
            return min;
        }

        public class NpcPopServicesHook
        {
            public void LoopHook()
            {
                while (true)
                {
                    try { LoopOrig(); return; }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        int min = NpServicesCaught(this, e);
                        if (min < 0) throw;  // switch off or given up: EA's end of the task
                        Simulator.Sleep((uint)SimClock.ConvertToTicks(min, TimeUnit.Minutes));
                    }
                }
            }
            public void LoopOrig() { }
        }

        static int NpNpcMembers()
        {
            Household h = Household.NpcHousehold;
            return h == null ? -1 : h.NumMembers;
        }

        public class NpcPopServiceNpcHook
        {
            public SimDescription CreateHook(SimDescription preCreatedSim, Lot lot)
            {
                if (preCreatedSim != null || !ShortcutOn("servicerobotnull")) return CreateOrig(preCreatedSim, lot);
                int before = NpNpcMembers();
                try { return CreateOrig(preCreatedSim, lot); }
                catch (NullReferenceException)
                {
                    if (!NpcPopCore.RobotNullRoot(false, before, NpNpcMembers())) { PatchCounters()[6837]++; throw; }
                    PatchCounters()[6836]++;
                    return null;
                }
            }
            public SimDescription CreateOrig(SimDescription preCreatedSim, Lot lot) { return null; }
        }

        // ---- doorbumpdedup, occult and fire buffs (DoorGen.cs) ----

        static bool sNpOccultKnown;
        static OccultTypes NpOccultMask(object om)
        {
            try { sNpOccultKnown = true; return ((OccultManager)om).CurrentOccultTypes; }
            catch (Exception) { sNpOccultKnown = false; PatchCounters()[6904]++; return OccultTypes.None; }
        }

        // after NpOccultMask(after): sNpOccultKnown covers the second read; a failed first read gave None and may differ
        static bool NpOccultBump(OccultTypes before, OccultTypes after)
        {
            bool changed = NpcPopCore.OccultChanged(sNpOccultKnown, (uint)before, (uint)after);
            int d = NpcPopCore.Bump(ShortcutOn("doorbumpdedup"), changed);
            if (d == NpcPopCore.kSkip) { PatchCounters()[6900]++; return false; }
            if (d == NpcPopCore.kWould) PatchCounters()[6901]++;
            return true;
        }

        static bool NpFireBuffBump(BuffManager bm)
        {
            bool changed = true;
            try
            {
                Sim s = bm != null ? bm.Actor : null;
                Lot lot = s != null ? s.LotCurrent : null;
                if (lot != null)
                {
                    bool lotFire = lot.FireManager != null && !lot.FireManager.NoFire, other = false;
                    if (!lotFire)
                        foreach (Sim o in lot.GetSims())
                            if (o != null && o != s && o.BuffManager != null && FirefighterSituation.IsSimOnFire(o)) { other = true; break; }
                    changed = NpcPopCore.FireBuffChanged(lotFire, other);
                }
            }
            catch (Exception) { changed = true; PatchCounters()[6904]++; }
            int d = NpcPopCore.Bump(ShortcutOn("doorbumpdedup"), changed);
            if (d == NpcPopCore.kSkip) { PatchCounters()[6902]++; return false; }
            if (d == NpcPopCore.kWould) PatchCounters()[6903]++;
            return true;
        }
    }
}
