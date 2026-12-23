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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/11603 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceTiesAndPools()
        {
            Dispatcher.Register("siblingsafterparents_force", delegate (Args a) { return FtpRun(a, 0); });
            Dispatcher.Register("stepfamilyrules_force", delegate (Args a) { return FtpRun(a, 1); });
            Dispatcher.Register("dipperlistnull_force", delegate (Args a) { return FtpRun(a, 2); });
            Dispatcher.Register("breathown_force", delegate (Args a) { return FtpRun(a, 3); });
        }

        static readonly string[] kFtpSwitch = { "siblingsafterparents", "stepfamilyrules", "dipperlistnull", "breathown" };
        static readonly int[] kFtpWould = { 103090, 103093, 103096, 103099 };
        const BindingFlags kFtpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtpBase;
        static bool sFtpSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FtpPick(params Sim[] not)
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
        static T FtpObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFtpMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFtpMade = new List<GameObject>();
        delegate void FtpVoidFn();
        static object FtpGet(object o, Type t, string f) { return t.GetField(f, kFtpAll).GetValue(o); }
        static void FtpSet(object o, Type t, string f, object v) { t.GetField(f, kFtpAll).SetValue(o, v); }
        static Delegate FtpFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFtpAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FtpMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFtpAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static readonly List<SimDescription> sFtpPeople = new List<SimDescription>();
        static Sim sFtpA, sFtpB;
        static bool sFtpBug;
        static string sFtpWhat;
        delegate int FtpLoopFn(Sim s);

        static object FtpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtpUndo(); sFtpSet = true; FtpSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtpSet; FtpUndo(); return r; }
            if (!sFtpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 103101) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtpBase = (int[])c.Clone(); FtpTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtpBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtpWould[part];
            int would = c[ws] - sFtpBase[ws], fixd = c[ws + 1] - sFtpBase[ws + 1], err = c[ws + 2] - sFtpBase[ws + 2];
            bool bug;
            string detail = FtpRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtpSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtpSwitch[part];
            switch (sw)
            {
                case "siblingsafterparents":
                {
                    SimDescription mother = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult); sFtpPeople.Add(mother);
                    SimDescription father = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult); sFtpPeople.Add(father);
                    SimDescription one = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult); sFtpPeople.Add(one);
                    SimDescription two = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult); sFtpPeople.Add(two);

                    foreach (SimDescription kid in new SimDescription[] { one, two }) { mother.Genealogy.AddChild(kid.Genealogy); father.Genealogy.AddChild(kid.Genealogy); }
                    if (!Sims3.Gameplay.Socializing.Genealogy.IsSibling(one.Genealogy, two.Genealogy)) throw new McpException("the two are no siblings to begin with");
                    break;
                }
                case "stepfamilyrules":
                {
                    Sim a = null, b = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Genealogy != null && s.Household != null)
                        {
                            if (a == null && s.Genealogy.Spouse == null) { a = s; continue; }
                            if (a != null && b == null && s.Household != a.Household && a.GetRelationship(s, false) == null && !a.Genealogy.IsBloodRelated(s.Genealogy) && ((List<Sims3.Gameplay.Socializing.Genealogy>)FtpGet(s.Genealogy, typeof(Sims3.Gameplay.Socializing.Genealogy), "mNaturalParents")).Count < 2) b = s;
                        }
                    if (a == null || b == null) throw new McpException("no two strangers in town");
                    sFtpA = a; sFtpB = b;
                    SimDescription parent = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.Adult);
                    sFtpPeople.Add(parent);
                    parent.Genealogy.AddChild(b.Genealogy);
                    parent.Genealogy.Marry(a.Genealogy);
                    if (!a.Genealogy.IsStepRelated(b.Genealogy)) throw new McpException("no step family was made");
                    break;
                }
                case "dipperlistnull":
                {
                    SimDescription gone = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult); sFtpPeople.Add(gone);
                    Sims3.Gameplay.CAS.Household.NpcHousehold.Add(gone);  // EA finds a Sim by his number only among the households
                    if (SimDescription.Find(gone.SimDescriptionId) != gone || gone.CreatedSim != null) throw new McpException("the made Sim is not a known Sim out of the world");
                    break;
                }
                case "breathown":
                {
                    sFtpA = FtpPick();
                    sFtpB = FtpPick(sFtpA);
                    sFtpA.BuffManager.AddElement(BuffNames.Blizzard, Origin.None);
                    if (!sFtpA.BuffManager.HasElement(BuffNames.Blizzard)) throw new McpException("the moodlet did not stick (Late Night is not installed?)");
                    sFtpB.BuffManager.RemoveElement(BuffNames.Blizzard);
                    break;
                }
            }
        }

        static void FtpTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtpSwitch[part];
            switch (sw)
            {
                case "siblingsafterparents":
                {
                    sFtpPeople[0].Genealogy.ClearAllGenealogyInformation();
                    sFtpPeople[1].Genealogy.ClearAllGenealogyInformation();
                    sFtpBug = !Sims3.Gameplay.Socializing.Genealogy.IsSibling(sFtpPeople[2].Genealogy, sFtpPeople[3].Genealogy) || !Sims3.Gameplay.Socializing.Genealogy.IsSibling(sFtpPeople[3].Genealogy, sFtpPeople[2].Genealogy);
                    break;
                }
                case "stepfamilyrules":
                {
                    GreyedOutTooltipCallback why = null;
                    sFtpBug = !Sims3.Gameplay.Socializing.SocialTest.IsActorInSameHouseholdOrHasLikingWithTarget(sFtpA, sFtpB, null, false, ref why);
                    break;
                }
                case "dipperlistnull":
                {
                    try { Sims3.Gameplay.Pools.Pool.SkinnyDippersReactToTeenOrBelow(new List<ulong>(new ulong[] { sFtpPeople[0].SimDescriptionId })); sFtpBug = false; }
                    catch (NullReferenceException) { sFtpBug = true; }
                    break;
                }
                case "breathown":
                {
                    Type game = typeof(Sims3.Gameplay.Pools.Pool.HoldBreathContest);
                    InteractionInstance ask = FtpMake(game, sFtpB, sFtpA), own = FtpMake(game, sFtpA, sFtpB);
                    int asked = ((FtpLoopFn)FtpFn(typeof(FtpLoopFn), ask, game, "GetNumberOfLoop"))(sFtpB), alone = ((FtpLoopFn)FtpFn(typeof(FtpLoopFn), own, game, "GetNumberOfLoop"))(sFtpB);
                    sFtpBug = asked > alone;
                    sFtpWhat = "rounds " + asked + " instead of " + alone;
                    break;
                }
            }
        }

        static string FtpRead(int part, out bool bug)
        {
            string sw = kFtpSwitch[part];
            bug = sFtpBug;
            if (sw == "siblingsafterparents") return "both parents were deleted; brother and sister are strangers now " + bug;
            if (sw == "stepfamilyrules") return "a stepmother who lives elsewhere; she may not send the child to bed " + bug;
            if (sw == "dipperlistnull") return "a skinny dipper is gone and a teen comes by; the pool throws an error " + bug;
            return "the one who asks is buzzed, the other one is not; " + sFtpWhat + "; the other one gets his extra rounds " + bug;
        }

        static void FtpUndo()
        {
            if (sFtpA != null && !sFtpA.HasBeenDestroyed && sFtpA.BuffManager != null) sFtpA.BuffManager.RemoveElement(BuffNames.Blizzard);
            foreach (SimDescription d in sFtpPeople) { if (d.Household != null) d.Household.RemoveSimKeepHousehold(d); d.Genealogy.ClearAllGenealogyInformation(); d.Dispose(); }
            sFtpPeople.Clear();
            sFtpA = null; sFtpB = null; sFtpWhat = null; sFtpBug = false;
            sFtpSet = false; sFtpBase = null;
        }
    }
}
