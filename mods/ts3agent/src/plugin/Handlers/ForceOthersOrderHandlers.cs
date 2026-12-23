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

namespace Ts3Agent
{
    // Forced repros for docs/12401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the objects are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceOthersOrder()
        {
            Dispatcher.Register("telescopequeued_force", delegate (Args a) { return FboRun(a, 0); });
            Dispatcher.Register("photoboothstay_force", delegate (Args a) { return FboRun(a, 1); });
            Dispatcher.Register("dominoqueued_force", delegate (Args a) { return FboRun(a, 2); });
            Dispatcher.Register("portaluselist_force", delegate (Args a) { return FboRun(a, 3); });
            Dispatcher.Register("pethouseline_force", delegate (Args a) { return FboRun(a, 4); });
            Dispatcher.Register("queuedwork_force", delegate (Args a) { return FboRun(a, 5); });
        }

        static readonly string[] kFboSwitch = { "telescopequeued", "photoboothstay", "dominoqueued", "portaluselist", "pethouseline", "queuedwork" };
        static readonly int[] kFboWould = { 111010, 111013, 111016, 111019, 111022, 111025 };
        const BindingFlags kFboAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFboBase;
        static bool sFboSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FboPick(params Sim[] not)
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

        static readonly List<GameObject> sFboMade = new List<GameObject>();
        delegate void FboVoidFn();
        static object FboGet(object o, Type t, string f) { return t.GetField(f, kFboAll).GetValue(o); }
        static void FboSet(object o, Type t, string f, object v) { t.GetField(f, kFboAll).SetValue(o, v); }
        static Delegate FboFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFboAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FboMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFboAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFboSims = new Sim[2];
        static readonly List<string> sFboLeft = new List<string>();

        static GameObject FboNew(string cls)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, cls, null) as GameObject;  // any model will do
            if (o == null || o.GetType().FullName != cls) throw new McpException("no " + cls + " (pack missing?)");
            sFboMade.Add(o);
            return o;
        }

        static Type FboKind(GameObject o, string kind)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType) { Type k = t.GetNestedType(kind, kFboAll); if (k != null) return k; }
            throw new McpException(kind + " not found");
        }

        // Sim 1 is at work on the object (walking: still on his way), the order of Sim 0 for the same work is cancelled while it waits.
        static void FboCase(GameObject o, string kind, bool walking, FboDo mark, FboIs kept)
        {
            FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kFboAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kFboAll);
            InteractionInstance busy = FboMake(FboKind(o, kind), o, sFboSims[1]), waits = FboMake(FboKind(o, kind), o, sFboSims[0]);
            System.Collections.IList line = (System.Collections.IList)typeof(InteractionQueue).GetField("mInteractionList", kFboAll).GetValue(sFboSims[1].InteractionQueue);
            object was = active.GetValue(sFboSims[1].InteractionQueue);
            if (!walking) state.SetValue(busy, Enum.ToObject(state.FieldType, 1));  // StandardEntry
            line.Insert(0, busy);
            active.SetValue(sFboSims[1].InteractionQueue, true);
            try
            {
                mark();
                if (!kept()) throw new McpException(kind + ": the mark of the test did not take");
                waits.Cleanup();
                if (!kept()) sFboLeft.Add(kind);
            }
            finally
            {
                line.Remove(busy);
                active.SetValue(sFboSims[1].InteractionQueue, was);
            }
        }
        delegate void FboDo();
        delegate bool FboIs();

        static object FboRun(Args a, int part)
        {
            RequireLive();
            string sw = kFboSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FboUndo(); sFboSet = true; FboSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFboSet; FboUndo(); return r; }
            if (!sFboSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 111027) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFboBase = (int[])c.Clone(); FboTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFboBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFboWould[part];
            int would = c[ws] - sFboBase[ws], fixd = c[ws + 1] - sFboBase[ws + 1], err = c[ws + 2] - sFboBase[ws + 2];
            bool bug;
            string detail = FboRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FboSetup(int part, Dictionary<string, object> r)
        {
            sFboSims[0] = FboPick(); sFboSims[1] = FboPick(sFboSims);
        }

        static void FboTrigger(int part, Dictionary<string, object> r)
        {
            sFboLeft.Clear();
            string sw = kFboSwitch[part];
            switch (sw)
            {
                case "telescopequeued":
                {
                    GameObject o = FboNew("Sims3.Gameplay.Objects.HobbiesSkills.Telescope");
                    FieldInfo f = o.GetType().GetField("mRunTelescopeAlarmCallback", kFboAll);  // EA clears it together with the three alarms
                    foreach (string kind in new string[] { "LookThroughOrStargaze", "SearchGalaxyInteraction" })
                        FboCase(o, kind, false, delegate { f.SetValue(o, true); }, delegate { return (bool)f.GetValue(o); });
                    break;
                }
                case "photoboothstay":
                {
                    GameObject o = FboNew("Sims3.Gameplay.Objects.Entertainment.PhotoBooth");
                    FieldInfo l = o.GetType().GetField("mEnterLine", kFboAll);
                    if (l.GetValue(o) == null) l.SetValue(o, new SimQueue(SimQueue.WaitLocation.HangAroundNearObject, 4));
                    o.AddToUseList(sFboSims[1]);
                    FboMake(FboKind(o, "WooHoo"), o, sFboSims[0]).Cleanup();
                    foreach (InteractionInstance i in new List<InteractionInstance>(sFboSims[1].InteractionQueue.InteractionList))
                        if (i is Sims3.Gameplay.Objects.Entertainment.PhotoBooth.Exit && i.Target == o) { sFboLeft.Add("sent out of the booth"); ((System.Collections.IList)typeof(InteractionQueue).GetField("mInteractionList", kFboAll).GetValue(sFboSims[1].InteractionQueue)).Remove(i); }
                    o.RemoveFromUseList(sFboSims[1]);
                    break;
                }
                case "dominoqueued":
                {
                    Sims3.Gameplay.Objects.HobbiesSkills.DominoTable o = (Sims3.Gameplay.Objects.HobbiesSkills.DominoTable)FboNew("Sims3.Gameplay.Objects.HobbiesSkills.DominoTable");
                    FboCase(o, "PlayDominoes", false, delegate { o.GameState = Sims3.Gameplay.Objects.HobbiesSkills.DominoTable.DominoGameState.InGame; }, delegate { return o.GameState == Sims3.Gameplay.Objects.HobbiesSkills.DominoTable.DominoGameState.InGame; });
                    break;
                }
                case "portaluselist":
                {
                    GameObject from = FboNew("Sims3.Gameplay.Objects.Miscellaneous.AncientPortal"), to = FboNew("Sims3.Gameplay.Objects.Miscellaneous.AncientPortal");
                    to.AddToUseList(sFboSims[1]);
                    to.AddToUseList(sFboSims[0]);
                    Type k = FboKind(from, "CatchABeam");
                    InteractionInstance i = FboMake(k, from, sFboSims[0]);
                    FboSet(i, k, "mTargetPortal", to);
                    i.Cleanup();
                    if (to.ActorsUsingMe.Contains(sFboSims[0])) throw new McpException("the traveller himself is still on the list");
                    if (!to.ActorsUsingMe.Contains(sFboSims[1])) sFboLeft.Add("the Sim in the arrival portal");
                    to.RemoveFromUseList(sFboSims[1]);
                    break;
                }
                case "pethouseline":
                {
                    GameObject o = FboNew("Sims3.Gameplay.Objects.Pets.PetHouse");
                    Type k = FboKind(o, "WoohooPetHouse"), rec = typeof(SimQueue).GetNestedType("QueueRecord", kFboAll);
                    System.Collections.IList line = (System.Collections.IList)FboGet(o.SimLine, typeof(SimQueue), "mQueue");
                    ConstructorInfo make = rec.GetConstructor(kFboAll, null, new Type[] { typeof(Sim), typeof(float), typeof(SimQueue.WaitBehavior) }, null);
                    foreach (Sim s in sFboSims) line.Add(make.Invoke(new object[] { s, 1000f, SimQueue.WaitBehavior.BasicWaiting }));
                    InteractionInstance i = FboMake(k, sFboSims[0], sFboSims[0]);
                    i.InteractionStartedAt = SimClock.CurrentTime();
                    FboSet(i, k, "WoohooHouse", o);
                    i.Cleanup();
                    bool own = false, other = false;
                    foreach (object q in line) { object s = FboGet(q, rec, "Sim"); own |= s == sFboSims[0]; other |= s == sFboSims[1]; }
                    line.Clear();
                    if (own) throw new McpException("the one who is done still stands in the line");
                    if (!other) sFboLeft.Add("the one who waits in the line");
                    break;
                }
                case "queuedwork":
                {
                    GameObject lane = FboNew("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane"), pit = FboNew("Sims3.Gameplay.Objects.Environment.Mimics.FirePitPatioSquare"), miner = FboNew("Sims3.Gameplay.Objects.HobbiesSkills.Inventing.Miner");
                    FieldInfo up = lane.GetType().GetField("IsBeingUpgraded", kFboAll), put = typeof(Sims3.Gameplay.Objects.Environment.FirePit).GetField("BeingPutOut", kFboAll), noise = miner.GetType().GetField("mDrillNoiseBroadcaster", kFboAll);
                    FboCase(lane, "UpgradeCosmicBowling", true, delegate { up.SetValue(lane, true); }, delegate { return (bool)up.GetValue(lane); });
                    FboCase(pit, "PutOutFire", true, delegate { put.SetValue(pit, true); }, delegate { return (bool)put.GetValue(pit); });
                    try { FboCase(miner, "Drill", false, delegate { ((Sims3.Gameplay.Objects.HobbiesSkills.Inventing.Miner)miner).StartDrillBroadcasters(); }, delegate { return noise.GetValue(miner) != null; }); }
                    finally { ((Sims3.Gameplay.Objects.HobbiesSkills.Inventing.Miner)miner).StopDrillBroadcasters(); }
                    break;
                }
            }
        }

        static string FboRead(int part, out bool bug)
        {
            bug = sFboLeft.Count > 0;
            return bug ? "taken from the other Sim by an order that is not his: " + string.Join(", ", sFboLeft.ToArray()) : "the other Sim keeps what is his";
        }

        static void FboUndo()
        {
            foreach (GameObject o in sFboMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFboMade.Clear(); sFboLeft.Clear();
            sFboSims[0] = sFboSims[1] = null;
            sFboSet = false; sFboBase = null;
        }
    }
}
