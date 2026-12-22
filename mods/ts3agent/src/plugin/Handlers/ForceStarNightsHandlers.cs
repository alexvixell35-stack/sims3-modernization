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
            Dispatcher.Register("impressnew_force", delegate (Args a) { return FstRun(a, 0); });
            Dispatcher.Register("papstreet_force", delegate (Args a) { return FstRun(a, 1); });
            Dispatcher.Register("barsvisited_force", delegate (Args a) { return FstRun(a, 2); });
            Dispatcher.Register("impresson_force", delegate (Args a) { return FstRun(a, 3); });
        }

        static readonly string[] kFstSwitch = { "impressnew", "papstreet", "barsvisited", "impresson" };
        static readonly int[] kFstWould = { 96030, 96033, 96036, 96039 };
        const BindingFlags kFstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFstBase;
        static bool sFstSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FstPick(params Sim[] not)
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
        static T FstObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFstMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFstMade = new List<GameObject>();
        delegate void FstVoidFn();
        static object FstGet(object o, Type t, string f) { return t.GetField(f, kFstAll).GetValue(o); }
        static void FstSet(object o, Type t, string f, object v) { t.GetField(f, kFstAll).SetValue(o, v); }
        static Delegate FstFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFstAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FstMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFstAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFstSims = new Sim[2];
        static int sFstLevel = -1;
        static object[] sFstWas;
        static bool sFstSkill;
        static Vector3 sFstBack;
        static bool sFstBug;
        static string sFstWhat;
        delegate float FstLotFn(Lot lot);
        delegate void FstVisitFn(Sim actor);

        static Type FstMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        // This NPC counts as a Sim of the player.
        static void FstTest(Sim s) { FstMod().GetField("sStrTest", kFstAll).SetValue(null, s); }

        // Two strangers from different households, the first one counts as a Sim of the player.
        static void FstPair()
        {
            sFstSims[0] = FstPick();
            List<Sim> no = new List<Sim>();
            no.Add(sFstSims[0]);
            while (sFstSims[1] == null)
            {
                Sim s = FstPick(no.ToArray());  // throws when there is none left
                no.Add(s);
                if (s.Household != sFstSims[0].Household && Relationship.Get(sFstSims[0], s, false) == null) sFstSims[1] = s;
            }
            FstTest(sFstSims[0]);
        }

        static void FstStar(Sim s, uint level)
        {
            sFstLevel = (int)s.CelebrityManager.Level;
            s.CelebrityManager.ForceSetLevel(level);
            if (s.CelebrityManager.Level != level) throw new McpException("the game does not make him a star");
        }

        static object FstRun(Args a, int part)
        {
            RequireLive();
            string sw = kFstSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FstUndo(); sFstSet = true; FstSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFstSet; FstUndo(); return r; }
            if (!sFstSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 96041) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFstBase = (int[])c.Clone(); FstTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFstBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFstWould[part];
            int would = c[ws] - sFstBase[ws], fixd = c[ws + 1] - sFstBase[ws + 1], err = c[ws + 2] - sFstBase[ws + 2];
            bool bug;
            string detail = FstRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FstSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFstSwitch[part];
            switch (sw)
            {
                case "impressnew":
                {
                    FstPair();
                    FstStar(sFstSims[1], 3);
                    break;
                }
                case "papstreet":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotCurrent != null && s.LotCurrent.IsWorldLot && !RolePaparazzi.IsSimPaparazzi(s)) { sFstSims[1] = s; break; }
                    if (sFstSims[1] == null) throw new McpException("papstreet_force: nobody is in the street (try another hour)");
                    FstStar(sFstSims[1], 5);
                    break;
                }
                case "barsvisited":
                {
                    sFstSims[0] = FstPick();
                    sFstBack = sFstSims[0].Position;
                    FstTest(sFstSims[0]);
                    break;
                }
                case "impresson":
                {
                    FstPair();
                    FstStar(sFstSims[1], 1);
                    sFstSims[0].InteractionQueue.CancelAllInteractions();
                    break;
                }
            }
        }

        static void FstTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFstSwitch[part];
            switch (sw)
            {
                case "impressnew":
                {
                    Sim a = sFstSims[0], star = sFstSims[1];
                    if (Relationship.Get(a, star, false) != null) throw new McpException("impressnew_force: they know each other");
                    CelebrityManager.AddImpressCelebrityPoints(a, star, 50);  // a round for the room
                    Relationship rel = Relationship.Get(a, star, false);
                    sFstBug = rel == null;
                    sFstWhat = "a round of drinks for a star who is a stranger, points " + (rel == null ? 0u : rel.LTR.ImpressCelebrityPoints) + ", lost " + sFstBug;
                    if (rel != null) Relationship.RemoveRelationship(rel);
                    break;
                }
                case "papstreet":
                {
                    RolePaparazzi pap = (RolePaparazzi)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(RolePaparazzi));
                    if (!sFstSims[1].LotCurrent.IsWorldLot) throw new McpException("papstreet_force: the star left the street");
                    float w = 0f;
                    for (int i = 0; i < 20 && w == 0f; i++) w = ((FstLotFn)FstFn(typeof(FstLotFn), pap, typeof(RolePaparazzi), "CalculateLotCelebrityLevel"))(sFstSims[1].LotCurrent);  // EA gives 0 by chance when a colleague is there
                    sFstBug = w > 0f;
                    sFstWhat = "a star walks in the street, the paparazzo may choose the street as his lot " + sFstBug + ", weight " + w.ToString("F1");
                    break;
                }
                case "barsvisited":
                {
                    Sim a = sFstSims[0];
                    CelebrityManager m = a.CelebrityManager;
                    sFstWas = new object[] { FstGet(m, typeof(CelebrityManager), "mBarsVisitedCount"), FstGet(m, typeof(CelebrityManager), "mLastBarVisited"), FstGet(m, typeof(CelebrityManager), "mLastTrackedBarVisit") };
                    FstSet(m, typeof(CelebrityManager), "mLastBarVisited", null);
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
                    ((FstVisitFn)Delegate.CreateDelegate(typeof(FstVisitFn), typeof(CelebrityManager).GetMethod("PerformCelebritySystemUpdates", kFstAll)))(a);  // bind-ok: static; EA's call when a Sim comes to another lot
                    sFstBug = m.BarsVisitedCount == n;
                    sFstWhat = "a visit to a lounge or a dance club, the fame journal leaves it out " + sFstBug;
                    break;
                }
                case "impresson":
                {
                    Sim a = sFstSims[0], star = sFstSims[1];
                    if (star.CelebrityManager.IsImpressCooldownInProgress(a.SimDescription)) throw new McpException("impresson_force: the star has heard enough");
                    sFstSkill = !a.SkillManager.HasElement(SkillNames.Painting);
                    Skill k = a.SkillManager.AddElement(SkillNames.Painting);
                    while (k.SkillLevel < 10) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    FstMod().GetMethod("StrGoOn", kFstAll).Invoke(null, new object[] { a, star });  // the step after the star has taken a topic
                    string next = null;
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (!i.Cancelled && i.Target == star && i is Sims3.Gameplay.CelebritySystem.ICelebrityImpressInteraction) next = i.GetType().Name;
                    sFstBug = next == null;
                    sFstWhat = "the star liked what he said, he goes on with " + (next ?? "nothing");
                    break;
                }
            }
        }

        static string FstRead(int part, out bool bug)
        {
            bug = sFstBug;
            return sFstWhat;
        }

        static void FstUndo()
        {
            FstTest(null);
            Sim a = sFstSims[0], b = sFstSims[1];
            if (b != null && !b.HasBeenDestroyed && sFstLevel >= 0) b.CelebrityManager.ForceSetLevel((uint)sFstLevel);
            if (a != null && !a.HasBeenDestroyed)
            {
                a.InteractionQueue.CancelAllInteractions();
                if (sFstSkill) a.SkillManager.RemoveElement(SkillNames.Painting);
                if (sFstWas != null)
                {
                    FstSet(a.CelebrityManager, typeof(CelebrityManager), "mBarsVisitedCount", sFstWas[0]);
                    FstSet(a.CelebrityManager, typeof(CelebrityManager), "mLastBarVisited", sFstWas[1]);
                    FstSet(a.CelebrityManager, typeof(CelebrityManager), "mLastTrackedBarVisit", sFstWas[2]);
                    a.SetPosition(sFstBack);
                }
            }
            sFstSims[0] = null; sFstSims[1] = null; sFstLevel = -1; sFstWas = null; sFstSkill = false; sFstWhat = null; sFstBug = false;
            sFstSet = false; sFstBase = null;
        }
    }
}
