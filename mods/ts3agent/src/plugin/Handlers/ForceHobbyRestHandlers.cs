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
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;

namespace Ts3Agent
{
    // Forced repros for docs/8206 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs; a skill added for the test is removed and EA's list is put back.
    public static partial class Handlers
    {
        static void RegisterForceHobbyRest()
        {
            Dispatcher.Register("dancegainstop_force", delegate (Args a) { return FhrRun(a, 0); });
            Dispatcher.Register("drillgnome_force", delegate (Args a) { return FhrRun(a, 1); });
        }

        static readonly string[] kFhrSwitch = { "dancegainstop", "drillgnome" };
        static readonly int[] kFhrWould = { 69160, 69163 };
        const BindingFlags kFhrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFhrBase1721;
        static bool sFhrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FhrPick(params Sim[] not)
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
        static T FhrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFhrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFhrMade = new List<GameObject>();
        delegate void FhrVoidFn();
        static object FhrGet(object o, Type t, string f) { return t.GetField(f, kFhrAll).GetValue(o); }
        static void FhrSet(object o, Type t, string f, object v) { t.GetField(f, kFhrAll).SetValue(o, v); }
        static Delegate FhrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFhrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FhrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFhrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFhrSim, sFhrB;
        static string[] sFhrNames;
        static bool sFhrBug, sFhrAdded;
        static string sFhrWhat;
        static readonly List<Sim> sFhrNot = new List<Sim>();

        static object FhrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhrUndo(); sFhrSet = true; FhrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFhrSet; FhrUndo(); return r; }
            if (!sFhrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 69165) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhrBase1721 = (int[])c.Clone(); FhrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFhrBase1721 == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFhrWould[part];
            int would = c[ws] - sFhrBase1721[ws], fixd = c[ws + 1] - sFhrBase1721[ws + 1], err = c[ws + 2] - sFhrBase1721[ws + 2];
            bool bug;
            string detail = FhrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhrSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "dancegainstop":
                {
                    sFhrSim = FhrPick();
                    sFhrB = FhrPick(sFhrSim);
                    for (int i = 0; i < 40 && sFhrB.SkillManager.HasElement(SkillNames.Dancing); i++) { sFhrNot.Add(sFhrB); sFhrNot.Add(sFhrSim); sFhrB = FhrPick(sFhrNot.ToArray()); }
                    sFhrB.SkillManager.AddElement(SkillNames.Dancing);
                    sFhrAdded = true;
                    break;
                }
                case "drillgnome":
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP1)) throw new McpException("drillgnome_force: needs World Adventures (EP1)");
                    sFhrSim = FhrPick();
                    Type t = typeof(DrillHole).GetNestedType("Investigate", kFhrAll);
                    sFhrNames = (string[])((string[])FhrGet(null, t, "kGnomeList")).Clone();
                    break;
                }
            }
        }

        static void FhrTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFhrSwitch[part];
            switch (sw)
            {
                case "dancegainstop":
                {
                    Stereo.DanceTogetherA dance = new Stereo.DanceTogetherA();
                    dance.InteractionObjectPair = new InteractionObjectPair(new Stereo.DanceTogetherA.Definition(), sFhrB);
                    dance.Actor = sFhrSim; dance.Target = sFhrB; dance.InstanceActor = sFhrSim;
                    sFhrB.SkillManager.StartGainAndAddSkillIfNeeded(SkillNames.Dancing, 1f);  // as while the two dance
                    Stereo.DanceTogetherA waiting = new Stereo.DanceTogetherA();
                    waiting.InteractionObjectPair = new InteractionObjectPair(new Stereo.DanceTogetherA.Definition(), sFhrB);
                    waiting.Actor = sFhrSim; waiting.Target = sFhrB; waiting.InstanceActor = sFhrSim;
                    waiting.Cleanup();  // a second order that waited and is cancelled
                    if (sFhrB.SkillManager.GetElement(SkillNames.Dancing).SkillGainRate <= 0f) throw new McpException("dancegainstop_force: a waiting order that was cancelled stopped the partner's learning");
                    ((List<CommodityKind>)typeof(InteractionInstance).GetField("mActiveCommodityUpdates", kFhrAll).GetValue(dance)).Add(CommodityKind.Fun);  // the one who dances
                    dance.Cleanup();  // a reset of the one who asked
                    sFhrBug = sFhrB.SkillManager.GetElement(SkillNames.Dancing).SkillGainRate > 0f;
                    sFhrWhat = "partner still learns to dance after the dance was cut off " + sFhrBug;
                    break;
                }
                case "drillgnome":
                {
                    Type t = typeof(DrillHole).GetNestedType("Investigate", kFhrAll);
                    DrillHole hole = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.HobbiesSkills.Inventing.DrillHole", null) as DrillHole;  // any model will do
                    if (hole == null) hole = FhrObj<DrillHole>("drillHole", "DrillHole");
                    else sFhrMade.Add(hole);
                    InteractionInstance look = FhrMake(t, hole, sFhrSim);
                    ((FhrVoidFn)FhrFn(typeof(FhrVoidFn), look, t, "HandleInvestigateOutcome"))();  // one outcome of EA's
                    int made = 0, all = 0;
                    string missing = "";
                    string[] names = (string[])FhrGet(null, t, "kGnomeList");
                    ProductVersion[] packs = (ProductVersion[])FhrGet(null, t, "kGnomeProductVersions");
                    for (int i = 0; i < names.Length && i < packs.Length; i++)
                    {
                        if (packs[i] != ProductVersion.EP1) continue;
                        all++;
                        GameObject g = GlobalFunctions.CreateObjectOutOfWorld(names[i], packs[i], null, null) as GameObject;
                        if (g is Sims3.Gameplay.Objects.Environment.MagicGnomeBase) made++; else missing += names[i];
                        if (g != null) g.Destroy();
                    }
                    sFhrBug = made < all;
                    sFhrWhat = "travel gnomes a drill hole can make " + made + " of " + all + (missing != "" ? ", no object named " + missing : "");
                    break;
                }
            }
        }

        static string FhrRead(int part, out bool bug)
        {
            bug = sFhrBug;
            return sFhrWhat;
        }

        static void FhrUndo()
        {
            if (sFhrNames != null) FhrSet(null, typeof(DrillHole).GetNestedType("Investigate", kFhrAll), "kGnomeList", sFhrNames);
            if (sFhrAdded && sFhrB != null && sFhrB.SkillManager != null) sFhrB.SkillManager.RemoveElement(SkillNames.Dancing);
            foreach (GameObject g in sFhrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFhrMade.Clear(); sFhrNot.Clear();
            sFhrSim = null; sFhrB = null; sFhrNames = null; sFhrWhat = null; sFhrBug = false; sFhrAdded = false;
            sFhrSet = false; sFhrBase1721 = null;
        }
    }
}
