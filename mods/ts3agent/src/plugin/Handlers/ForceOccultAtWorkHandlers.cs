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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/10800 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The NPC stays where he is; for the one call to EA his posture says that he is in a rabbit hole.
    public static partial class Handlers
    {
        static void RegisterForceOccultAtWork()
        {
            Dispatcher.Register("moonatwork_force", delegate (Args a) { return FoaRun(a, 0); });
            Dispatcher.Register("lunacyatwork_force", delegate (Args a) { return FoaRun(a, 1); });
            Dispatcher.Register("biteatwork_force", delegate (Args a) { return FoaRun(a, 2); });
            Dispatcher.Register("botinitusatwork_force", delegate (Args a) { return FoaRun(a, 3); });
            Dispatcher.Register("zombiepickbusy_force", delegate (Args a) { return FoaRun(a, 4); });
        }

        static readonly string[] kFoaSwitch = { "moonatwork", "lunacyatwork", "biteatwork", "botinitusatwork", "zombiepickbusy" };
        static readonly int[] kFoaWould = { 95000, 95003, 95006, 95009, 95012 };
        const BindingFlags kFoaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFoaBase;
        static bool sFoaSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FoaPick(params Sim[] not)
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
        static T FoaObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFoaMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFoaMade = new List<GameObject>();
        delegate void FoaVoidFn();
        static object FoaGet(object o, Type t, string f) { return t.GetField(f, kFoaAll).GetValue(o); }
        static void FoaSet(object o, Type t, string f, object v) { t.GetField(f, kFoaAll).SetValue(o, v); }
        static Delegate FoaFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFoaAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FoaMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFoaAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sFoaSim;
        // Sims of an earlier botinitusatwork case. With the switch on the fix still looks after them: such a Sim turns minutes later, whatever
        // the next case does, so he is never taken twice.
        static readonly List<Sim> sFoaUsed = new List<Sim>();
        static bool sFoaBug;
        static string sFoaWhat;
        static Posture sFoaPosture;
        static readonly FieldInfo sFoaField = typeof(Sim).GetField("mPosture", kFoaAll);
        delegate bool FoaPickFn(SimDescription d);

        // Why EA would not queue this order of the Sim with himself; null: it would.
        static string FoaWhy(Sim s, InteractionDefinition d)
        {
            InteractionInstanceParameters p = d.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false).GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = d.Test(ref p, ref tip);
            return InteractionDefinitionUtilities.IsPass(why) ? null : why.ToString();
        }

        // An idle NPC without an occult, a pregnancy or a role, whom EA allows this order: it refuses all orders of a Sim in a room
        // the household has not explored (a neighbour's flat).
        static Sim FoaNpc(InteractionDefinition order)
        {
            List<Sim> not = new List<Sim>(sFoaUsed);
            string no = "";
            for (int i = 0; i < 40; i++)
            {
                Sim s = null;
                try { s = FoaPick(not.ToArray()); }
                catch (McpException) { break; }
                if (!s.OccultManager.HasAnyOccultType() && !s.SimDescription.IsAlien && !s.SimDescription.HasActiveRole && !s.BuffManager.HasTransformBuff() && !s.BuffManager.HasAnyElement(BuffNames.Lunacy, BuffNames.VampireBite, BuffNames.BotinitusMinorous))
                {
                    string why = order != null ? FoaWhy(s, order) : null;
                    if (why == null) return s;
                    if (no.Length < 300) no += "; " + s.FullName + ": " + why;
                }
                not.Add(s);
            }
            throw new McpException("no idle NPC without an occult who may do it (" + not.Count + " NPCs asked" + no + ")");
        }

        // Only what EA asks: his posture says "in this rabbit hole". He stays where he is, and it is taken back in the same step.
        static void FoaInside(Sim s)
        {
            Sims3.Gameplay.Abstracts.RabbitHole hole = null;
            foreach (Sims3.Gameplay.Abstracts.RabbitHole h in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>()) if (h != null && !h.HasBeenDestroyed) { hole = h; break; }
            if (hole == null || sFoaField == null) throw new McpException("no rabbit hole in this world");
            sFoaPosture = s.Posture;
            sFoaField.SetValue(s, new InRabbitHolePosture(s, hole));
            if (s.RabbitHoleCurrent != hole) { FoaOutside(s); throw new McpException("the rabbit hole posture did not take"); }
        }

        static void FoaOutside(Sim s) { if (sFoaPosture != null) sFoaField.SetValue(s, sFoaPosture); sFoaPosture = null; }

        static object FoaRun(Args a, int part)
        {
            RequireLive();
            string sw = kFoaSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FoaUndo(); sFoaSet = true; FoaSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFoaSet; FoaUndo(); return r; }
            if (sw == "botinitusatwork" && op == "dive") { FoaDive(r); return r; }
            if (sw == "botinitusatwork" && op == "cure") { FoaCure(r); return r; }
            if (sw == "botinitusatwork" && (op == "surfaced" || op == "cured")) { FoaLater(r, op == "cured"); return r; }
            if (!sFoaSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 95014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFoaBase = (int[])c.Clone(); FoaTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFoaBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFoaWould[part];
            int would = c[ws] - sFoaBase[ws], fixd = c[ws + 1] - sFoaBase[ws + 1], err = c[ws + 2] - sFoaBase[ws + 2];
            bool bug;
            string detail = FoaRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FoaSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFoaSwitch[part];
            switch (sw)
            {
                case "moonatwork":
                {
                    sFoaSim = FoaNpc(null);
                    sFoaSim.OccultManager.AddOccultType(OccultTypes.Werewolf, false, false, false);
                    if (!sFoaSim.SimDescription.IsWerewolf) throw new McpException("moonatwork_force: the NPC did not become a werewolf");
                    break;
                }
                case "lunacyatwork":
                {
                    sFoaSim = FoaNpc((InteractionDefinition)Sim.LunacyFreakOut.Singleton);
                    break;
                }
                case "biteatwork":
                {
                    sFoaSim = FoaNpc(null);
                    break;
                }
                case "botinitusatwork":
                {
                    sFoaSim = FoaNpc(null);
                    break;
                }
                case "zombiepickbusy":
                {
                    sFoaSim = FoaNpc(null);
                    break;
                }
            }
        }

        static void FoaTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFoaSwitch[part];
            switch (sw)
            {
                case "moonatwork":
                {
                    Sim s = sFoaSim;
                    FoaInside(s);
                    try
                    {
                        OccultWerewolf.ForceTransformation(s);
                        sFoaBug = s.InteractionQueue.HasInteractionOfType((InteractionDefinition)OccultWerewolf.TransformationToWerewolf.Singleton);
                        sFoaWhat = "the change is in his queue and ends the shift " + sFoaBug;
                    }
                    finally { s.InteractionQueue.CancelAllInteractions(); FoaOutside(s); }
                    break;
                }
                case "lunacyatwork":
                {
                    Sim s = sFoaSim;
                    FoaInside(s);
                    try
                    {
                        s.BuffManager.AddElement(BuffNames.Lunacy, Origin.FromFullMoon);
                        if (!s.BuffManager.HasElement(BuffNames.Lunacy)) throw new McpException("lunacyatwork_force: no moodlet");
                        sFoaBug = s.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.LunacyFreakOut.Singleton);
                        string why = sFoaBug ? null : FoaWhy(s, (InteractionDefinition)Sim.LunacyFreakOut.Singleton);
                        sFoaWhat = "the freak-out is in his queue and ends the shift " + sFoaBug + (why != null ? " (EA's own test refuses it: " + why + ")" : "");
                    }
                    finally { s.InteractionQueue.CancelAllInteractions(); FoaOutside(s); }
                    break;
                }
                case "biteatwork":
                {
                    Sim s = sFoaSim;
                    FoaInside(s);
                    try
                    {
                        s.BuffManager.AddElement(BuffNames.VampireBite, Origin.None);
                        if (!s.BuffManager.HasElement(BuffNames.VampireBite)) throw new McpException("biteatwork_force: no bite");
                        s.BuffManager.RemoveElement(BuffNames.VampireBite);
                        bool queued = s.InteractionQueue.HasInteractionOfType((InteractionDefinition)OccultVampire.TurnIntoVampire.Singleton);
                        sFoaBug = queued || !s.SimDescription.IsVampire;
                        sFoaWhat = "the turn is in his queue and ends the shift " + queued + ", he is a vampire " + s.SimDescription.IsVampire;
                    }
                    finally { s.InteractionQueue.CancelAllInteractions(); FoaOutside(s); }
                    break;
                }
                case "botinitusatwork":
                {
                    Sim s = sFoaSim;
                    sFoaUsed.Add(s);
                    FoaInside(s);
                    try
                    {
                        s.BuffManager.AddElement(BuffNames.BotinitusMinorous, Origin.None);
                        if (!s.BuffManager.HasElement(BuffNames.BotinitusMinorous)) throw new McpException("botinitusatwork_force: no illness");
                        s.BuffManager.RemoveElement(BuffNames.BotinitusMinorous);
                        sFoaBug = s.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                        sFoaWhat = "the change is in his queue and ends the shift " + sFoaBug;
                    }
                    finally { s.InteractionQueue.CancelAllInteractions(); FoaOutside(s); }
                    break;
                }
                case "zombiepickbusy":
                {
                    Sim s = sFoaSim;
                    FoaInside(s);
                    try
                    {
                        FoaPickFn can = (FoaPickFn)Delegate.CreateDelegate(typeof(FoaPickFn), typeof(Sims3.Gameplay.Controllers.LunarCycleManager).GetMethod("IsZombifiable", kFoaAll));  // bind-ok: EA's static method
                        sFoaBug = can(s.SimDescription);
                        sFoaWhat = "EA picks a Sim who is at work " + sFoaBug;
                    }
                    finally { s.InteractionQueue.CancelAllInteractions(); FoaOutside(s); }
                    break;
                }
            }
        }

        // botinitusatwork under water. SIMULATED: the NPC's lot counts as a dive site and he as standing on its bed, for the one call to EA;
        // then both are as before, which is "he has surfaced". EA's own queue test has to refuse the change, or there is no case.
        static DateAndTime sFoaDive = DateAndTime.Invalid;
        static string sFoaNo;
        static bool sFoaCase;  // the counters of the dive, or the cure, were as they should be
        static int sFoaErr;
        static int[] FoaCount()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 95014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return new int[] { c[95009], c[95010], c[95011] };
        }

        static void FoaDive(Dictionary<string, object> r)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP10)) throw new McpException("setup: Island Paradise is not installed, no case");
            FoaUndo(); sFoaSet = true;
            Sim s = sFoaSim = FoaNpc((InteractionDefinition)Sim.BecomePlantSim.Singleton);  // on land EA lets him do it
            sFoaUsed.Add(s);
            int[] was = FoaCount();
            FieldInfo kind = typeof(Lot).GetField("mCommercialSubType", kFoaAll), level = typeof(GameObject).GetField("mLevel", kFoaAll);
            if (kind == null || level == null) throw new McpException("setup: Lot.mCommercialSubType or GameObject.mLevel not found");
            Lot lot = s.LotCurrent;
            object kindWas = kind.GetValue(lot), levelWas = level.GetValue(s);
            bool queued;
            try
            {
                kind.SetValue(lot, CommercialLotSubType.kEP10_Diving);
                level.SetValue(s, 0);
                if (!s.IsOnDivingFloor) throw new McpException("setup: the Sim does not count as diving");
                sFoaNo = FoaWhy(s, (InteractionDefinition)Sim.BecomePlantSim.Singleton);
                s.BuffManager.AddElement(BuffNames.BotinitusMinorous, Origin.None);
                if (!s.BuffManager.HasElement(BuffNames.BotinitusMinorous)) throw new McpException("setup: no illness");
                s.BuffManager.RemoveElement(BuffNames.BotinitusMinorous);
                queued = s.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
            }
            finally { level.SetValue(s, levelWas); kind.SetValue(lot, kindWas); }
            if (sFoaNo != InteractionTestResult.Special_ScubaTestsFailed.ToString() || queued) throw new McpException("setup: EA's queue does not refuse the change because of the water (refusal " + (sFoaNo ?? "none") + ", queued " + queued + "), no case");
            int[] now = FoaCount();
            bool off = ModOn("botinitusatwork") == false;
            sFoaErr = was[2];
            sFoaCase = now[0] - was[0] == (off ? 1 : 0) && now[1] - was[1] == (off ? 0 : 1) && now[2] == was[2];
            sFoaNo = "EA's refusal under water: " + sFoaNo + ", under water would +" + (now[0] - was[0]) + ", fixed +" + (now[1] - was[1]);
            sFoaDive = SimClock.CurrentTime();
            r["line"] = "botinitusatwork dive case: illness over under water (" + sFoaNo + "); he has surfaced";
        }

        // botinitusatwork and the paid cure in the science lab. SIMULATED: he counts as in a rabbit hole with EA's cure as the action that
        // runs, and then come the two calls EA's cure ends with. EA has to have queued the change in between, or there is no case.
        static void FoaCure(Dictionary<string, object> r)
        {
            FoaUndo(); sFoaSet = true;
            Sim s = sFoaSim = FoaNpc((InteractionDefinition)Sim.BecomePlantSim.Singleton);
            sFoaUsed.Add(s);
            Type q = typeof(InteractionQueue);
            FieldInfo list = q.GetField("mInteractionList", kFoaAll), locked = q.GetField("mIsHeadInteractionLocked", kFoaAll), active = q.GetField("mIsHeadInteractionActive", kFoaAll);
            if (list == null || locked == null || active == null) throw new McpException("setup: a field of InteractionQueue was not found");
            InteractionQueue iq = s.InteractionQueue;
            object listWas = list.GetValue(iq), lockedWas = locked.GetValue(iq), activeWas = active.GetValue(iq);
            int[] was = FoaCount();
            bool left;
            int changes = 0;
            InteractionQueue.QueueChangedCallback seen = delegate { if (iq.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton)) changes++; };
            FoaInside(s);
            try
            {
                List<InteractionInstance> cure = new List<InteractionInstance>();
                cure.Add(FoaMake(typeof(ScienceLab.CurePlantSim), s.RabbitHoleCurrent, s));
                list.SetValue(iq, cure); locked.SetValue(iq, true); active.SetValue(iq, true);
                if (!(s.CurrentInteraction is ScienceLab.CurePlantSim)) throw new McpException("setup: the cure does not count as his present action");
                s.BuffManager.AddElement(BuffNames.BotinitusMinorous, Origin.None);
                if (!s.BuffManager.HasElement(BuffNames.BotinitusMinorous)) throw new McpException("setup: no illness");
                iq.QueueChanged += seen;
                s.BuffManager.RemoveElement(BuffNames.BotinitusMinorous);
                iq.CancelAllInteractionsByType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
                left = iq.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton);
            }
            finally
            {
                iq.QueueChanged -= seen;
                list.SetValue(iq, listWas); locked.SetValue(iq, lockedWas); active.SetValue(iq, activeWas);
                FoaOutside(s);
            }
            int[] now = FoaCount();
            sFoaErr = was[2];
            sFoaCase = changes > 0 && !left && now[0] == was[0] && now[1] == was[1] && now[2] == was[2];
            sFoaNo = "EA queued the change " + (changes > 0) + ", left in the queue after the cure " + left + ", in the cure would +" + (now[0] - was[0]) + ", fixed +" + (now[1] - was[1]);
            sFoaDive = SimClock.CurrentTime();
            r["line"] = "botinitusatwork cure case: illness taken away by the cure (" + sFoaNo + ")";
        }

        // Minutes after the dive (he should turn) or the cure (he should not).
        static void FoaLater(Dictionary<string, object> r, bool cure)
        {
            if (sFoaSim == null || sFoaDive == DateAndTime.Invalid) throw new McpException("botinitusatwork_force: run op " + (cure ? "cure" : "dive") + " first");
            float min = SimClock.ElapsedTime(TimeUnit.Minutes, sFoaDive);
            bool gone = sFoaSim.HasBeenDestroyed;
            bool turns = !gone && (sFoaSim.SimDescription.IsPlantSim || sFoaSim.InteractionQueue.HasInteractionOfType((InteractionDefinition)Sim.BecomePlantSim.Singleton));
            int err = FoaCount()[2] - sFoaErr;
            bool off = ModOn("botinitusatwork") == false;
            string verdict;
            if (gone) verdict = "NOBUG, the Sim is gone";
            else if (min < 8f && (cure || !turns)) verdict = "WAIT";
            else if (err != 0) verdict = "NOBUG, errors";
            else if (cure) verdict = turns ? "BROKEN" : sFoaCase && !off ? "FIXED" : "NOBUG";
            else verdict = !sFoaCase ? "NOBUG, the counters do not fit" : turns ? (off ? "NOBUG" : "FIXED") : "BROKEN";
            r["minutes"] = min;
            r["line"] = "botinitusatwork " + (cure ? "cure" : "dive") + " case (switch " + (off ? "off" : "on") + "): " + (int)min + " minutes after " + (cure ? "the cure" : "surfacing") + " (" + sFoaNo + ", errors " + err
                + "), he turns into a PlantSim " + turns + "; verdict: " + verdict;
        }

        static string FoaRead(int part, out bool bug)
        {
            bug = sFoaBug;
            return sFoaWhat;
        }

        static void FoaUndo()
        {
            Sim s = sFoaSim;
            sFoaSim = null; sFoaWhat = null; sFoaBug = false; sFoaDive = DateAndTime.Invalid; sFoaNo = null;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.BuffManager.RemoveElement(BuffNames.Lunacy);
                foreach (OccultTypes t in new OccultTypes[] { OccultTypes.Werewolf, OccultTypes.Vampire, OccultTypes.PlantSim }) if (s.OccultManager.HasOccultType(t)) s.OccultManager.RemoveOccultType(t);
            }
            // Sims of earlier cases who have turned since (none of them had an occult before).
            foreach (Sim u in sFoaUsed) if (u != null && !u.HasBeenDestroyed && u.OccultManager != null && u.OccultManager.HasOccultType(OccultTypes.PlantSim)) u.OccultManager.RemoveOccultType(OccultTypes.PlantSim);
            sFoaSet = false; sFoaBase = null;
        }
    }
}
