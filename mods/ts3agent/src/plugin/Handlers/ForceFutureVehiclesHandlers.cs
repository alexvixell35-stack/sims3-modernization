using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // Forced repros for docs/8400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the test board is made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceFutureVehicles()
        {
            Dispatcher.Register("hoverboardlotmode_force", delegate (Args a) { return FfvRun(a, 0); });
            Dispatcher.Register("jetpacksocialran_force", delegate (Args a) { return FfvRun(a, 1); });
            Dispatcher.Register("skillgainqueued_force", delegate (Args a) { return FfvRun(a, 2); });
            Dispatcher.Register("jetpackspotmemo_force", delegate (Args a) { return FfvRun(a, 3); });
        }

        static readonly string[] kFfvSwitch = { "hoverboardlotmode", "jetpacksocialran", "skillgainqueued", "jetpackspotmemo" };
        static readonly int[] kFfvWould = { 71000, 71003, 71006, 71009 };
        const BindingFlags kFfvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFfvBase;
        static bool sFfvSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FfvPick(params Sim[] not)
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
        static T FfvObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFfvMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFfvMade = new List<GameObject>();
        delegate void FfvVoidFn();
        static object FfvGet(object o, Type t, string f) { return t.GetField(f, kFfvAll).GetValue(o); }
        static void FfvSet(object o, Type t, string f, object v) { t.GetField(f, kFfvAll).SetValue(o, v); }
        static Delegate FfvFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFfvAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FfvMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFfvAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFfvSims = new Sim[2];
        static bool sFfvBug;
        static string sFfvWhat;

        static object FfvRun(Args a, int part)
        {
            RequireLive();
            string sw = kFfvSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FfvUndo(); sFfvSet = true; FfvSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFfvSet; FfvUndo(); return r; }
            if (!sFfvSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 71011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFfvBase = (int[])c.Clone(); FfvTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFfvBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFfvWould[part];
            int would = c[ws] - sFfvBase[ws], fixd = c[ws + 1] - sFfvBase[ws + 1], err = c[ws + 2] - sFfvBase[ws + 2];
            bool bug;
            string detail = FfvRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FfvSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFfvSwitch[part];
            switch (sw)
            {
                case "hoverboardlotmode":
                {
                    sFfvSims[0] = FfvPick();
                    Hoverboard b = FfvObj<Hoverboard>("hoverboard");
                    b.UsingHoverboardOnLot = true;  // as Sim.GrantFutureObjects gives it to an NPC
                    if (!sFfvSims[0].Inventory.TryToAdd(b)) throw new McpException("hoverboardlotmode_force: the board does not fit the inventory");
                    break;
                }
                case "jetpacksocialran":
                {
                    sFfvSims[0] = FfvPick(); sFfvSims[1] = FfvPick(sFfvSims);
                    break;
                }
                case "skillgainqueued":
                {
                    sFfvSims[0] = FfvPick(); sFfvSims[1] = FfvPick(sFfvSims);
                    break;
                }
                case "jetpackspotmemo":
                {
                    sFfvSims[0] = FfvPick(); sFfvSims[1] = FfvPick(sFfvSims);
                    break;
                }
            }
        }

        static void FfvTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFfvSwitch[part];
            switch (sw)
            {
                case "hoverboardlotmode":
                {
                    Sim s = sFfvSims[0];
                    Hoverboard b = s.Inventory.Find<Hoverboard>();
                    if (b == null) throw new McpException("hoverboardlotmode_force: no board in the inventory");
                    StateMachineClient smc = StateMachineClient.Acquire(s, "Hoverboard");
                    smc.SetParameter("skillLevel", Hoverboard.GetSkillLevel(s));
                    Hoverboard.RidingHoverboardPosture ride = new Hoverboard.RidingHoverboardPosture(s, b, smc);
                    ride.OnReset(null);  // the ride ends (EA's own CleanUpPosture)
                    s.UnrequestWalkStyle(Sim.WalkStyle.RideHoverboard);
                    bool back = s.Inventory.Contains(b);
                    sFfvBug = b.UsingHoverboardAlways;
                    sFfvWhat = "after one ride: board back in the inventory " + back + ", still in lot mode " + b.UsingHoverboardOnLot + ", every route without cars " + b.UsingHoverboardAlways;
                    break;
                }
                case "jetpacksocialran":
                {
                    Sim a = sFfvSims[0], t = sFfvSims[1];
                    FutureSkill f = a.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
                    int n = f.JetPackTravel;
                    a.SkillManager.StartSkillGain(SkillNames.Future, 1f);  // what he is doing now teaches the skill
                    InteractionInstance i = Jetpack.JetPackShowOffFlyingSkills.Singleton.CreateInstance(t, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.Cleanup();  // the waiting order is cancelled
                    float rate = f.SkillGainRate;
                    int flights = f.JetPackTravel - n;
                    a.SkillManager.StopSkillGain(SkillNames.Future);
                    f.JetPackTravel = n;
                    sFfvBug = rate <= 0f || flights != 0;
                    sFfvWhat = "after cancelling a waiting trick: flights counted " + flights + ", the running skill gain goes on " + (rate > 0f);
                    break;
                }
                case "skillgainqueued":
                {
                    Sim a = sFfvSims[0], t = sFfvSims[1];
                    Skill k = t.SkillManager.AddElement(SkillNames.Athletic);
                    t.SkillManager.StartSkillGain(SkillNames.Athletic, 1f);  // the other Sim is working out
                    Type spar = typeof(MartialArts).GetNestedType("Spar", kFfvAll);
                    InteractionInstance i = FfvMake(spar, t, a);
                    i.Cleanup();  // the waiting order is cancelled
                    float rate = k.SkillGainRate;
                    t.SkillManager.StopSkillGain(SkillNames.Athletic);
                    sFfvBug = rate <= 0f;
                    sFfvWhat = "after cancelling a waiting Spar: the workout of the other Sim still teaches " + (rate > 0f);
                    break;
                }
                case "jetpackspotmemo":
                {
                    Sim a = sFfvSims[0], t = sFfvSims[1];
                    SocialJig jig = null;
                    Jetpack.CheckSpaceForFlyAroundJig(a, t, ref jig, true, true);
                    Jetpack.CheckSpaceForFlyAroundJig(t, a, ref jig, true, true);  // a second flyer opens his menu
                    Vector3 mark = Jetpack.mJigStartLocation;
                    Jetpack.CheckSpaceForFlyAroundJig(a, t, ref jig, true, true);  // the first one again, nobody moved
                    bool again = Jetpack.mJigStartLocation != mark;
                    sFfvBug = again;
                    sFfvWhat = "the second menu of the same Sim on the same spot searches the ground again " + again;
                    break;
                }
            }
        }

        static string FfvRead(int part, out bool bug)
        {
            bug = sFfvBug;
            return sFfvWhat;
        }

        static void FfvUndo()
        {
            foreach (GameObject g in sFfvMade) if (g != null && !g.HasBeenDestroyed) { if (g.InInventory && sFfvSims[0] != null) sFfvSims[0].Inventory.RemoveByForce(g); g.Destroy(); }
            sFfvMade.Clear();
            sFfvSims[0] = null; sFfvSims[1] = null;
            sFfvWhat = null; sFfvBug = false;
            sFfvSet = false; sFfvBase = null;
        }
    }
}
