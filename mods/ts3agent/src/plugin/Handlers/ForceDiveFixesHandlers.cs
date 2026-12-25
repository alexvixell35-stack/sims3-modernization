using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Controllers;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.MarineLife;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // Forced repros for docs/8301 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, boats, caves and sharks are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceDiveFixes()
        {
            Dispatcher.Register("surfacefallback_force", delegate (Args a) { return FdvRun(a, 0); });
            Dispatcher.Register("cavetunnelblocked_force", delegate (Args a) { return FdvRun(a, 1); });
            Dispatcher.Register("krakencooldownlate_force", delegate (Args a) { return FdvRun(a, 2); });
            Dispatcher.Register("sharkcallbackleak_force", delegate (Args a) { return FdvRun(a, 3); });
        }

        static readonly string[] kFdvSwitch = { "surfacefallback", "cavetunnelblocked", "krakencooldownlate", "sharkcallbackleak" };
        static readonly int[] kFdvWould = { 70030, 70033, 70036, 70039 };
        const BindingFlags kFdvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdvBase;
        static bool sFdvSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FdvPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FdvObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFdvMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFdvMade = new List<GameObject>();
        delegate void FdvVoidFn();
        static object FdvGet(object o, Type t, string f) { return t.GetField(f, kFdvAll).GetValue(o); }
        static void FdvSet(object o, Type t, string f, object v) { t.GetField(f, kFdvAll).SetValue(o, v); }
        static Delegate FdvFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFdvAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FdvMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFdvAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFdvSims = new Sim[2];
        static Boat sFdvBoat;
        static object sFdvState;
        static Vector3 sFdvWas;
        static bool sFdvBug;
        static string sFdvWhat;
        delegate bool FdvAskFn();

        // The nearest open water at least 30 m deep, in rings around the point.
        static Vector3 FdvSea(Vector3 from)
        {
            for (float d = 50f; d < 2000f; d += 25f)
                for (int n = 0; n < 32; n++)
                {
                    double a = n * Math.PI / 16.0;
                    Vector3 p = from + new Vector3((float)Math.Cos(a) * d, 0f, (float)Math.Sin(a) * d);
                    if ((TerrainType)World.GetTerrainType(p.x, p.z, 0) != TerrainType.WorldSea || World.GetSeaLevel() - World.GetTerrainHeight(p.x, p.z, false) < 30f) continue;
                    p.y = World.GetSeaLevel();
                    return p;
                }
            throw new McpException("krakencooldownlate_force: no deep sea in this world");
        }

        static bool FdvHears()
        {
            if (Route.PostPlanCallback != null) foreach (Delegate d in Route.PostPlanCallback.GetInvocationList()) if (d.Target == sFdvState) return true;
            return false;
        }

        static MethodInfo FdvFixes(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFdvAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found");
        }

        delegate void FdvAttackFn(Sim s, float x);
        static KrakenAttackParams sFdvAttack;

        static object FdvRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdvSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdvUndo(); sFdvSet = true; FdvSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFdvSet; FdvUndo(); return r; }
            if (!sFdvSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 70041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFdvBase = (int[])c.Clone(); FdvTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdvBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdvWould[part];
            int would = c[ws] - sFdvBase[ws], fixd = c[ws + 1] - sFdvBase[ws + 1], err = c[ws + 2] - sFdvBase[ws + 2];
            bool bug;
            string detail = FdvRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FdvSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFdvSwitch[part];
            switch (sw)
            {
                case "surfacefallback":
                {
                    sFdvSims[0] = FdvPick();
                    break;
                }
                case "cavetunnelblocked":
                {
                    sFdvSims[0] = FdvPick(); sFdvSims[1] = FdvPick(sFdvSims);
                    break;
                }
                case "krakencooldownlate":
                {
                    sFdvSims[0] = FdvPick();
                    sFdvSims[0].TraitManager.RemoveElement(TraitNames.KrakenCooldownHiddenTrait);
                    Boat b = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as Boat;
                    if (b == null) throw new McpException("krakencooldownlate_force: no speedboat (Island Paradise missing?)");
                    sFdvBoat = b;
                    b.SetPosition(FdvSea(sFdvSims[0].Position));
                    b.AddToWorld();
                    break;
                }
                case "sharkcallbackleak":
                {
                    sFdvSims[0] = FdvPick();
                    break;
                }
            }
        }

        static void FdvTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFdvSwitch[part];
            switch (sw)
            {
                case "surfacefallback":
                {
                    FdvFixes("DvfNextSearchFails").Invoke(null, null);  // the search for a spot at the surface fails once
                    Vector3 at = sFdvSims[0].Position, fwd = sFdvSims[0].ForwardVector;
                    bool up = GlobalFunctions.FindGoodLocationNearbyOnLevel(sFdvSims[0], 0, ref at, ref fwd, FindGoodLocationBooleans.TemporaryPlacement | FindGoodLocationBooleans.AllowInSea);
                    float d = (new Vector3(at.x, 0f, at.z) - new Vector3(sFdvSims[0].Position.x, 0f, sFdvSims[0].Position.z)).Length();
                    sFdvBug = !up || d > 1f;
                    sFdvWhat = "with no free spot at the surface the diver can go up " + up;
                    break;
                }
                case "cavetunnelblocked":
                {
                    GameObject here = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.UnderwaterCave", null) as GameObject;  // any model will do
                    if (here == null) throw new McpException("cavetunnelblocked_force: no UnderwaterCave (Island Paradise missing?)");
                    sFdvMade.Add(here);
                    GameObject there = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Miscellaneous.UnderwaterCave", null) as GameObject;  // any model will do
                    if (there == null) throw new McpException("cavetunnelblocked_force: no UnderwaterCave (Island Paradise missing?)");
                    sFdvMade.Add(there);
                    Type t = typeof(UnderwaterCave).GetNestedType("Explore", kFdvAll);
                    InteractionInstance i = FdvMake(t, here, sFdvSims[0]);
                    there.AddToUseList(sFdvSims[1]);  // another Sim explores the linked cave
                    FdvSet(i, t, "mDestinationToWarpTo", there);
                    bool went = ((FdvAskFn)FdvFn(typeof(FdvAskFn), i, t, "AttemptToWarpDestinations"))();
                    sFdvBug = !went && FdvGet(i, t, "mDestinationToWarpTo") != null;
                    there.RemoveFromUseList(sFdvSims[1]);
                    FdvSet(i, t, "mDestinationToWarpTo", null);
                    sFdvWhat = "tunnel blocked " + !went + ", the trip still counts as made " + sFdvBug;
                    break;
                }
                case "krakencooldownlate":
                {
                    // SIMULATED: the state after a release whose boat had to be moved first. EA's Run has answered "failed" and the
                    // attack waits for the driver; the fix has noted the release for this boat. No driver is needed: EA's own
                    // DoKrakenAttack, the call made when the boat has arrived, runs in a task (it waits for its animations).
                    Type t = typeof(Boat).GetNestedType("RewardReleaseTheKraken", kFdvAll), h = typeof(KrakenManager).GetNestedType("KrakenHelper", kFdvAll);
                    Type fx = FindType("Ts3Fixes.Fixes");
                    FieldInfo nf = fx == null ? null : fx.GetField("sDvfReleased", kFdvAll);
                    Dictionary<ulong, InteractionInstance> notes = nf == null ? null : nf.GetValue(null) as Dictionary<ulong, InteractionInstance>;
                    if (h == null || notes == null) throw new McpException("krakencooldownlate_force: KrakenHelper or the fix's table of releases was not found");
                    Jig jig = GlobalFunctions.CreateObjectOutOfWorld("kraken_jig", ProductVersion.EP10) as Jig;
                    GameObject kraken = GlobalFunctions.CreateObjectOutOfWorld("Kraken", ProductVersion.EP10) as GameObject;
                    if (jig != null) sFdvMade.Add(jig);
                    if (kraken != null) sFdvMade.Add(kraken);
                    if (jig == null || kraken == null) throw new McpException("krakencooldownlate_force: no Kraken (Island Paradise missing?)");
                    sFdvAttack = new KrakenAttackParams(sFdvBoat);
                    object helper = h.GetConstructor(kFdvAll, null, new Type[] { typeof(GameObject), typeof(Boat), typeof(Jig), typeof(KrakenAttackParams) }, null).Invoke(new object[] { kraken, sFdvBoat, jig, sFdvAttack });
                    notes[sFdvBoat.ObjectId.Value] = FdvMake(t, sFdvBoat, sFdvSims[0]);
                    FdvAttackFn attack = (FdvAttackFn)FdvFn(typeof(FdvAttackFn), helper, h, "DoKrakenAttack");
                    Simulator.AddObject(new OneShotFunctionTask(delegate { attack(null, 0f); }));
                    break;
                }
                case "sharkcallbackleak":
                {
                    GameObject shark = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.MarineLife.Shark", null) as GameObject;  // any model will do
                    if (shark == null) throw new McpException("sharkcallbackleak_force: no Shark (Island Paradise missing?)");
                    sFdvMade.Add(shark);
                    Type t = typeof(Shark.SharkStateAttack);
                    object state = t.GetConstructor(new Type[] { typeof(MarineLifeBase), typeof(SimDescription) }).Invoke(new object[] { shark, sFdvSims[0].SimDescription });
                    sFdvState = state;
                    Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Combine(Route.PostPlanCallback, FdvFn(typeof(Route.PostPlanDelegate), state, t, "PostPlanDelegate"));  // as Run does before an attack route that then fails
                    try { ((Shark.SharkStateAttack)state).Run(); } catch (Exception e) { r["run"] = e.GetType().Name; }
                    sFdvBug = FdvHears();
                    sFdvWhat = "after a failed attack the shark still listens to every route plan " + sFdvBug;
                    break;
                }
            }
        }

        static string FdvRead(int part, out bool bug)
        {
            if (kFdvSwitch[part] == "krakencooldownlate")
            {
                bool sunk = sFdvAttack != null && sFdvAttack.AttackSucceeded;
                if (!sunk) throw new McpException("krakencooldownlate_force: EA's attack has not come to its end");
                sFdvBug = !sFdvSims[0].TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait);
                sFdvWhat = "SIMULATED, the Kraken took the moved boat " + sunk + ", a second release is possible at once " + sFdvBug;
            }
            bug = sFdvBug;
            return sFdvWhat;
        }

        static void FdvUndo()
        {
            if (sFdvState != null)
            {
                if (Route.PostPlanCallback != null) foreach (Delegate d in Route.PostPlanCallback.GetInvocationList()) if (d.Target == sFdvState) Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Remove(Route.PostPlanCallback, d);
                sFdvState = null;
            }
            sFdvAttack = null;
            if (sFdvBoat != null)
            {
                if (sFdvSims[0] != null) sFdvSims[0].TraitManager.RemoveElement(TraitNames.KrakenCooldownHiddenTrait);
                if (sFdvSims[1] != null && !sFdvSims[1].HasBeenDestroyed) { sFdvSims[1].SetObjectToReset(); sFdvSims[1].SetPosition(sFdvWas); }
                if (!sFdvBoat.HasBeenDestroyed) sFdvBoat.Destroy();
                sFdvBoat = null;
            }
            foreach (GameObject g in sFdvMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFdvMade.Clear();
            sFdvSims[0] = null; sFdvSims[1] = null; sFdvWhat = null; sFdvBug = false;
            sFdvSet = false; sFdvBase = null;
        }
    }
}
