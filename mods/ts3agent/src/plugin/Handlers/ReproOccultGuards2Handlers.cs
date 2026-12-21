using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for ts3fixes mummyjarcount and plumbotlistenerdup (docs/2098). Real game state; the switches are set by
    // the repros' patches steps, never here.
    // repro_mummyjarcount (repro mummyjarcount-forced, needs World Adventures):
    //   {op: "setup"} the selected Sim gets canopic jars up to six (EA's Relic.CreateCollectableRelic(ConopicJars, Egypt)),
    //       none marked in use.
    //   {op: "check"} runs EA's Sarcophagus.DoesSimHaveAllMummyIngredients(selected Sim), which calls GetMummyIngredients
    //       (the ts3fixes hook). Receiver: the nearest sarcophagus in the world, else an uninitialized Sarcophagus (neither
    //       method reads the object; no sarcophagus is sold in the catalog). Line "mummyjarcount repro: jars=N has_all=..."
    //   {op: "clear"} destroys the jars setup made.
    // repro_plumbotlistenerdup (repro plumbotlistenerdup-forced, needs Into the Future):
    //   {op: "make"} EA's OccultRobot.MakeRobot(Adult, Male, Humanoid) joins a non-active household with a home lot and is
    //       instantiated there (SimDescription.Instantiate -> OccultManager.SetupForInstantiatedSim ->
    //       OccultRobot.SetupInstantiatedSim, the hooked method). Line "plumbotlistenerdup repro: <name> face_vfx=...
    //       listeners=N mood=M": the robot's kLeftConversation listeners and RobotMoodChanged handlers. The Sim joins
    //       spawn_sims' list, so remove_sims removes it.
    public static partial class Handlers
    {
        static void RegisterReproOccultGuards2()
        {
            Dispatcher.Register("repro_mummyjarcount", ReproMummyJarCount);
            Dispatcher.Register("repro_plumbotlistenerdup", ReproPlumbotListenerDup);
        }

        static readonly List<ObjectGuid> sRogJars = new List<ObjectGuid>();

        static object ReproMummyJarCount(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.Inventory == null) throw new McpException("repro_mummyjarcount: no selected Sim with an inventory");
            Dictionary<string, object> r = Util.Obj();
            if (op == "clear")
            {
                int gone = 0;
                foreach (ObjectGuid g in sRogJars)
                {
                    CollectableRelic j = Sims3.Gameplay.Abstracts.GameObject.GetObject(g) as CollectableRelic;
                    if (j == null || j.HasBeenDestroyed) continue;
                    if (sim.Inventory.Contains(j)) sim.Inventory.TryToRemove(j);
                    j.Destroy();
                    gone++;
                }
                sRogJars.Clear();
                r["line"] = "mummyjarcount repro clear: " + gone + " jar(s) destroyed";
                return r;
            }
            if (!GameUtils.IsInstalled(ProductVersion.EP1)) throw new McpException("repro_mummyjarcount needs World Adventures (EP1)");
            int jars = 0;
            foreach (CollectableRelic j in sim.Inventory.FindAll<CollectableRelic>(false))
                if (j != null && j.RelicCollectionType == CollectableRelicType.ConopicJars)
                {
                    jars++;
                    if (op == "setup" && sim.Inventory.GetInUse(j)) sim.Inventory.SetNotInUse(j);
                }
            if (op == "setup")
            {
                for (int i = jars; i < 6; i++)
                {
                    CollectableRelic j = Relic.CreateCollectableRelic(CollectableRelicType.ConopicJars, RelicCultureType.Egypt, 1000 + i);
                    if (j == null) throw new McpException("repro_mummyjarcount: EA made no canopic jar");
                    if (!sim.TryAddObjectToInventory(j)) { j.Destroy(); throw new McpException("repro_mummyjarcount: jar not added to " + sim.FullName + "'s inventory"); }
                    sRogJars.Add(j.ObjectId);
                    jars++;
                }
                r["line"] = "mummyjarcount repro setup: " + sim.FullName + " jars=" + jars;
                return r;
            }
            if (op != "check") throw new McpException("repro_mummyjarcount: op must be setup, check or clear");
            Sarcophagus sarc = null;
            float best = float.MaxValue;
            foreach (Sarcophagus s in Sims3.Gameplay.Queries.GetObjects<Sarcophagus>())
            {
                if (s == null || !s.InWorld) continue;
                float d = (s.Position - sim.Position).LengthSqr();
                if (d < best) { best = d; sarc = s; }
            }
            string recv = sarc != null ? "world" : "uninit";
            if (sarc == null) sarc = (Sarcophagus)FormatterServices.GetUninitializedObject(typeof(Sarcophagus));
            MethodInfo m = typeof(Sarcophagus).GetMethod("DoesSimHaveAllMummyIngredients", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new McpException("repro_mummyjarcount: Sarcophagus.DoesSimHaveAllMummyIngredients not found");
            // m1221a: has_all=True with 6 jars but mummyjarcount_would stayed 0. The line now also gives the jars EA's
            // GetMummyIngredients can see (FindAll with checkInUse, as EA reads them) and the fix's counters around the call.
            int free = 0;
            foreach (CollectableRelic j in sim.Inventory.FindAll<CollectableRelic>(true))
                if (j != null && j.RelicCollectionType == CollectableRelicType.ConopicJars) free++;
            int[] cb = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] c0 = cb != null && cb.Length > 10033 ? new int[] { cb[10031], cb[10032], cb[10033] } : null;
            object hasAll;
            try { hasAll = m.Invoke(sarc, new object[] { sim }); }
            catch (TargetInvocationException tie) { throw tie.InnerException ?? tie; }
            string deltas = c0 == null ? "counters n/a" : "cut +" + (cb[10031] - c0[0]) + " would +" + (cb[10032] - c0[1]) + " errors +" + (cb[10033] - c0[2]);
            r["line"] = "mummyjarcount repro: jars=" + jars + " ea_free=" + free + " has_all=" + hasAll + " receiver=" + recv + " " + deltas;
            return r;
        }

        static object ReproPlumbotListenerDup(Args a)
        {
            RequireLive();
            if (a.Str("op", "make") != "make") throw new McpException("repro_plumbotlistenerdup: op must be make");
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) throw new McpException("repro_plumbotlistenerdup needs Into the Future (EP11)");
            List<Household> homes = new List<Household>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) homes.Add(h);
            if (homes.Count == 0) throw new McpException("repro_plumbotlistenerdup: no non-active household with a home lot and room");
            Household home = homes[0];
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null) throw new McpException("repro_plumbotlistenerdup: EA made no robot");
            home.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);
            Sim s = d.Instantiate(home.LotHome.Corners[0]);
            if (s == null) throw new McpException("repro_plumbotlistenerdup: robot not instantiated");
            OccultRobot robot = d.OccultManager != null ? d.OccultManager.GetOccultType(OccultTypes.Robot) as OccultRobot : null;
            if (robot == null) throw new McpException("repro_plumbotlistenerdup: " + s.FullName + " has no OccultRobot");
            int listeners = 0, mood = 0;
            FieldInfo lf = typeof(EventTracker).GetField("mListeners", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = lf != null ? lf.GetValue(EventTracker.Instance) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>> : null;
            Dictionary<ulong, List<EventListener>> byKey;
            if (all != null && all.TryGetValue((ulong)EventTypeId.kLeftConversation, out byKey))
                foreach (List<EventListener> l in byKey.Values)
                    foreach (EventListener e in l)
                    {
                        DelegateListener dl = e as DelegateListener;
                        if (dl != null && dl.Delegate != null && dl.Delegate.Target == (object)robot) listeners++;
                    }
            FieldInfo mf = typeof(MoodManager).GetField("RobotMoodChanged", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Delegate md = mf != null && s.MoodManager != null ? mf.GetValue(s.MoodManager) as Delegate : null;
            if (md != null) foreach (Delegate x in md.GetInvocationList()) if (x.Target == (object)robot) mood++;
            CASRobotData rd = d.SupernaturalData as CASRobotData;
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "plumbotlistenerdup repro: " + s.FullName + " face_vfx=" + (rd != null && !string.IsNullOrEmpty(rd.IdleFaceVFXName)) + " listeners=" + listeners + " mood=" + mood;
            res["id"] = Util.Id(d.SimDescriptionId);
            return res;
        }
    }
}
