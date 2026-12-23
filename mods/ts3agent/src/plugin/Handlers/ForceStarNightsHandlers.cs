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
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Agent
{
    // Forced repros for docs/10901 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // NPCs only; the first one counts as a Sim of the player. Undo takes the celebrity level, the skill and the journal back.
    public static partial class Handlers
    {
        static void RegisterForceStarNights()
        {
            Dispatcher.Register("impressnew_force", delegate (Args a) { return FstqRun(a, 0); });
            Dispatcher.Register("papstreet_force", delegate (Args a) { return FstqRun(a, 1); });
            Dispatcher.Register("barsvisited_force", delegate (Args a) { return FstqRun(a, 2); });
            Dispatcher.Register("impresson_force", delegate (Args a) { return FstqRun(a, 3); });
        }

        static readonly string[] kFstqSwitch = { "impressnew", "papstreet", "barsvisited", "impresson" };
        static readonly int[] kFstqWould = { 96030, 96033, 96036, 96039 };
        const BindingFlags kFstqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFstqBase;
        static bool sFstqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FstqPick(params Sim[] not)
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
        static T FstqObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFstqMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFstqMade = new List<GameObject>();
        delegate void FstqVoidFn();
        static object FstqGet(object o, Type t, string f) { return t.GetField(f, kFstqAll).GetValue(o); }
        static void FstqSet(object o, Type t, string f, object v) { t.GetField(f, kFstqAll).SetValue(o, v); }
        static Delegate FstqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFstqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FstqMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFstqAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFstqSims = new Sim[2];
        static int sFstqLevel = -1;
        static object[] sFstqWas;
        static bool sFstqSkill;
        static Vector3 sFstqBack;
        static bool sFstqBug;
        static string sFstqWhat;
        delegate float FstqLotFn(Lot lot);
        delegate void FstqVisitFn(Sim actor);

        static Type FstqMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        // This NPC counts as a Sim of the player.
        static void FstqTest(Sim s) { FstqMod().GetField("sStrTest", kFstqAll).SetValue(null, s); }

        // Two strangers from different households, the first one counts as a Sim of the player.
        static void FstqPair()
        {
            sFstqSims[0] = FstqPick();
            List<Sim> no = new List<Sim>();
            no.Add(sFstqSims[0]);
            while (sFstqSims[1] == null)
            {
                Sim s = FstqPick(no.ToArray());  // throws when there is none left
                no.Add(s);
                if (s.Household != sFstqSims[0].Household && Relationship.Get(sFstqSims[0], s, false) == null) sFstqSims[1] = s;
            }
            FstqTest(sFstqSims[0]);
        }

        static void FstqStar(Sim s, uint level)
        {
            sFstqLevel = (int)s.CelebrityManager.Level;
            s.CelebrityManager.ForceSetLevel(level);
            if (s.CelebrityManager.Level != level) throw new McpException("the game does not make him a star");
        }

        static object FstqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFstqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FstqUndo(); sFstqSet = true; FstqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFstqSet; FstqUndo(); return r; }
            if (!sFstqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFstqBase = (int[])c.Clone(); FstqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFstqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFstqWould[part];
            int would = c[ws] - sFstqBase[ws], fixd = c[ws + 1] - sFstqBase[ws + 1], err = c[ws + 2] - sFstqBase[ws + 2];
            bool bug;
            string detail = FstqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FstqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFstqSwitch[part];
            switch (sw)
            {
                case "impressnew":
                {
                    FstqPair();
                    FstqStar(sFstqSims[1], 3);
                    break;
                }
                case "papstreet":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotCurrent != null && s.LotCurrent.IsWorldLot && !RolePaparazzi.IsSimPaparazzi(s)) { sFstqSims[1] = s; break; }
                    if (sFstqSims[1] == null) throw new McpException("papstreet_force: nobody is in the street (try another hour)");
                    FstqStar(sFstqSims[1], 5);
                    break;
                }
                case "barsvisited":
                {
                    sFstqSims[0] = FstqPick();
                    sFstqBack = sFstqSims[0].Position;
                    FstqTest(sFstqSims[0]);
                    break;
                }
                case "impresson":
                {
                    FstqPair();
                    FstqStar(sFstqSims[1], 1);
                    sFstqSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static void FstqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFstqSwitch[part];
            switch (sw)
            {
                case "impressnew":
                {
                    Sim a = sFstqSims[0], star = sFstqSims[1];
                    if (Relationship.Get(a, star, false) != null) throw new McpException("impressnew_force: they know each other");
                    CelebrityManager.AddImpressCelebrityPoints(a, star, 50);  // a round for the room
                    Relationship rel = Relationship.Get(a, star, false);
                    sFstqBug = rel == null;
                    sFstqWhat = "a round of drinks for a star who is a stranger, points " + (rel == null ? 0u : rel.LTR.ImpressCelebrityPoints) + ", lost " + sFstqBug;
                    if (rel != null) Relationship.RemoveRelationship(rel);
                    break;
                }
                case "papstreet":
                {
                    RolePaparazzi pap = (RolePaparazzi)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(RolePaparazzi));
                    if (!sFstqSims[1].LotCurrent.IsWorldLot) throw new McpException("papstreet_force: the star left the street");
                    float w = 0f;
                    for (int i = 0; i < 20 && w == 0f; i++) w = ((FstqLotFn)FstqFn(typeof(FstqLotFn), pap, typeof(RolePaparazzi), "CalculateLotCelebrityLevel"))(sFstqSims[1].LotCurrent);  // EA gives 0 by chance when a colleague is there
                    sFstqBug = w > 0f;
                    sFstqWhat = "a star walks in the street, the paparazzo may choose the street as his lot " + sFstqBug + ", weight " + w.ToString("F1");
                    break;
                }
                case "barsvisited":
                {
                    Sim a = sFstqSims[0];
                    CelebrityManager m = a.CelebrityManager;
                    sFstqWas = new object[] { FstqGet(m, typeof(CelebrityManager), "mBarsVisitedCount"), FstqGet(m, typeof(CelebrityManager), "mLastBarVisited"), FstqGet(m, typeof(CelebrityManager), "mLastTrackedBarVisit") };
                    FstqSet(m, typeof(CelebrityManager), "mLastBarVisited", null);
                    uint n = m.BarsVisitedCount;
                    Lot club = null;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (!Bartending.IsVenueNightlifeVenue(l.GetMetaAutonomyType) || Bartending.IsVenueDiveBar(l.GetMetaAutonomyType)) continue;
                        bool enter = l.GetObjects<Sims3.Gameplay.Interfaces.IVelvetRopes>().Length == 0;
                        foreach (Sims3.Gameplay.Interfaces.IVelvetRopes v in l.GetObjects<Sims3.Gameplay.Interfaces.IVelvetRopes>()) if (v.IsOutside && v.CanSimEnter(a.SimDescription, false)) enter = true;
                        if (!enter) continue;
                        a.SetPosition(l.GetCenterPosition());
                        if (a.LotCurrent == l) { club = l; break; }
                    }
                    if (club == null) throw new McpException("barsvisited_force: no lounge or dance club here that he may enter");
                    ((FstqVisitFn)Delegate.CreateDelegate(typeof(FstqVisitFn), typeof(CelebrityManager).GetMethod("PerformCelebritySystemUpdates", kFstqAll)))(a);  // bind-ok: static; EA's call when a Sim comes to another lot
                    sFstqBug = m.BarsVisitedCount == n;
                    sFstqWhat = "a visit to a lounge or a dance club, the fame journal leaves it out " + sFstqBug;
                    break;
                }
                case "impresson":
                {
                    Sim a = sFstqSims[0], star = sFstqSims[1];
                    if (star.CelebrityManager.IsImpressCooldownInProgress(a.SimDescription)) throw new McpException("impresson_force: the star has heard enough");
                    sFstqSkill = !a.SkillManager.HasElement(SkillNames.Painting);
                    Skill k = a.SkillManager.AddElement(SkillNames.Painting);
                    while (k.SkillLevel < 10) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    FstqMod().GetMethod("StrGoOn", kFstqAll).Invoke(null, new object[] { a, star });  // the step after the star has taken a topic
                    string next = null;
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (!i.Cancelled && i.Target == star && i is Sims3.Gameplay.CelebritySystem.ICelebrityImpressInteraction) next = i.GetType().Name;
                    sFstqBug = next == null;
                    sFstqWhat = "the star liked what he said, he goes on with " + (next ?? "nothing");
                    break;
                }
            }
        }

        static string FstqRead(int part, out bool bug)
        {
            bug = sFstqBug;
            return sFstqWhat;
        }

        static void FstqUndo()
        {
            FstqTest(null);
            Sim a = sFstqSims[0], b = sFstqSims[1];
            if (b != null && !b.HasBeenDestroyed && sFstqLevel >= 0) b.CelebrityManager.ForceSetLevel((uint)sFstqLevel);
            if (a != null && !a.HasBeenDestroyed)
            {
                a.InteractionQueue.CancelAllInteractions();
                if (sFstqSkill) a.SkillManager.RemoveElement(SkillNames.Painting);
                if (sFstqWas != null)
                {
                    FstqSet(a.CelebrityManager, typeof(CelebrityManager), "mBarsVisitedCount", sFstqWas[0]);
                    FstqSet(a.CelebrityManager, typeof(CelebrityManager), "mLastBarVisited", sFstqWas[1]);
                    FstqSet(a.CelebrityManager, typeof(CelebrityManager), "mLastTrackedBarVisit", sFstqWas[2]);
                    a.SetPosition(sFstqBack);
                }
            }
            sFstqSims[0] = null; sFstqSims[1] = null; sFstqLevel = -1; sFstqWas = null; sFstqSkill = false; sFstqWhat = null; sFstqBug = false;
            sFstqSet = false; sFstqBase = null;
        }
    }
}
