using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12237 (one agent step per switch; ops setup|trigger|read|undo, snowtogether also leave between trigger and read; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The snowman is put beside one of two idle residents and removed by undo; snowtogether gets snow on the ground for EA's check of the order
    // (the repro's test_env step makes it), snowhelper does not.
    // partychairs asks a party of the test's own without a host: EA's method ends at the missing host, right after the bonus.
    public static partial class Handlers
    {
        static void RegisterForceSnowman2()
        {
            Dispatcher.Register("snowtogether_force", delegate (Args a) { return FsnRun(a, 0); });
            Dispatcher.Register("snowhelper_force", delegate (Args a) { return FsnRun(a, 1); });
            Dispatcher.Register("partychairs_force", delegate (Args a) { return FsnRun(a, 2); });
        }

        static readonly string[] kFsnSwitch = { "snowtogether", "snowhelper", "partychairs" };
        static readonly int[] kFsnWould = { 114830, 114833, 114836 };
        const BindingFlags kFsnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsnBase;
        static bool sFsnSet, sFsnBug, sFsnLeft;
        static string sFsnWhat, sFsnLeave;
        static Sim sFsnMaker, sFsnHelper;
        static Snowman sFsnSnow;
        static Snowman.MakeSnowman sFsnMake, sFsnHelp;
        static Snowman.SnowmanFlagType sFsnKnewA, sFsnKnewB;
        static Lot sFsnLot;
        static readonly List<Sim> sFsnGreeted = new List<Sim>();

        delegate void FsnLoop(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate void FsnVoid();
        delegate void FsnAnim(StateMachineClient smc, IEvent e);

        sealed class FsnEvent : IEvent
        {
            public uint EventType { get { return 0; } }
            public uint EventSubType { get { return 0; } }
            public uint EventId { get { return 101; } }
            public string EventMessage { get { return ""; } }
        }

        static object FsnGet(object o, Type t, string f) { return t.GetField(f, kFsnAll).GetValue(o); }
        static void FsnSet(object o, Type t, string f, object v) { t.GetField(f, kFsnAll).SetValue(o, v); }
        static int FsnState() { return Convert.ToInt32(FsnGet(sFsnSnow, typeof(Snowman), "mCurrentState")); }  // 3 = top complete, 4 = finished

        static Delegate FsnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFsnAll)); }  // bind-ok: EA's concrete method

        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim FsnPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no two idle adult NPCs on a lot");
        }

        static Snowman.MakeSnowman FsnOrder(Sim s, bool helper)
        {
            Snowman.MakeSnowman m = (Snowman.MakeSnowman)Snowman.MakeSnowman.Singleton.CreateInstance(sFsnSnow, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            m.IsHelper = helper;
            m.PushedFromSocial = true;  // as Snowman.PushMakeSnowmanOnSims sets both
            return m;
        }

        static object FsnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FsnUndo(); sFsnSet = true; FsnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFsnSet; FsnUndo(); return r; }
            if (!sFsnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114838) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFsnBase = (int[])c.Clone(); sFsnWhat = sFsnLeave = null; sFsnLeft = false; if (part == 0) FsnTogether(); else if (part == 1) FsnHelper(); else FsnChairs(); return r; }
            if (op == "leave" && part == 0 && sFsnWhat != null) { FsnLeave(); r["left"] = sFsnLeft; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|leave|read|undo");
            if (sFsnBase == null || sFsnWhat == null) throw new McpException(sw + "_force: run op trigger before read");
            bool fits = true;
            string second = part == 0 ? FsnLeft(ref fits) : "";
            int ws = kFsnWould[part];
            int would = c[ws] - sFsnBase[ws], fixd = c[ws + 1] - sFsnBase[ws + 1], err = c[ws + 2] - sFsnBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || !fits ? "NOBUG" : would > 0 && fixd == 0 && sFsnBug ? "BROKEN" : fixd > 0 && would == 0 && !sFsnBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFsnWhat + second + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Beside the helper when he is outdoors, else before his lot's door: the one who asked has the longer way. Indoors there is often no
        // room, and under a roof EA's order never sees snow; then the next resident is tried.
        static void FsnPlace()
        {
            List<Sim> tried = new List<Sim>();
            tried.Add(sFsnMaker);
            for (int n = 0; n < 12; n++)
            {
                Sim s = FsnPick(tried.ToArray());
                tried.Add(s);
                foreach (Vector3 at in new Vector3[] { s.Position, s.LotCurrent.EntryPoint() })
                {
                    if (!World.IsPositionOutside(at)) continue;
                    Snowman m;
                    if (!Snowman.MakeSnowman.CreateAndPlaceSnowman(Snowman.SnowmanType.Hockey, at, s.ForwardVector, out m, false)) continue;
                    if (m.IsOutside && !SeasonsManager.IsShelteredFromPrecipitation(m)) { sFsnHelper = s; sFsnSnow = m; return; }
                    m.Destroy();
                }
            }
            throw new McpException("setup: no open place for a snowman beside 12 residents");
        }

        // EA takes the order on somebody else's lot only from a Sim who has been greeted there.
        static void FsnGreet(Sim s)
        {
            Lot l = sFsnSnow.LotCurrent;
            if (l == null || !l.IsResidentialLot || l == s.LotHome || s.IsGreetedOnLot(l)) return;
            s.GreetSimOnLot(l);
            sFsnGreeted.Add(s);
        }

        static string FsnWhy(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref p, ref tip) + ", snow " + SeasonsManager.CurrentSnowLevel;
        }

        static void FsnSetup(int part, Dictionary<string, object> r)
        {
            if (part == 2)
            {
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                    if (o.InWorld && o.LotCurrent != null && !o.LotCurrent.IsWorldLot && o.ObjectInstanceName.StartsWith("chair", StringComparison.OrdinalIgnoreCase)) { sFsnLot = o.LotCurrent; r["chair"] = o.ObjectInstanceName; break; }
                if (sFsnLot == null) throw new McpException("no chair on any lot");
                return;
            }
            sFsnMaker = FsnPick();
            sFsnKnewA = sFsnMaker.SimDescription.KnownSnowmanTypes;
            FsnPlace();
            sFsnKnewB = sFsnHelper.SimDescription.KnownSnowmanTypes;
            FsnGreet(sFsnMaker);
            FsnGreet(sFsnHelper);
            r["snow"] = SeasonsManager.CurrentSnowLevel.ToString();
            sFsnMake = FsnOrder(sFsnMaker, false);
            sFsnHelp = FsnOrder(sFsnHelper, true);
            FsnSet(sFsnHelp, typeof(Snowman.MakeSnowman), "mSnowman", sFsnSnow);  // what the start of Run does
        }

        // The invited Sim is there alone, the one who asked has only just got his order. One round of EA's callback for the invited Sim.
        static void FsnTogether()
        {
            Type t = typeof(Snowman.MakeSnowman);
            FsnLoop loop = (FsnLoop)FsnFn(typeof(FsnLoop), sFsnHelp, t, "LoopCallback");
            InteractionInstance.LoopData one = new InteractionInstance.LoopData();
            one.mLifeTime = 1f;
            sFsnSnow.AddToUseList(sFsnHelper);
            sFsnHelper.ClearExitReasons();
            // Control first: nobody is on the way, so EA's ending must stay.
            loop(null, one);
            bool alone = sFsnHelper.HasExitReason(ExitReason.Finished);
            sFsnHelper.InteractionQueue.CancelAllInteractions();
            sFsnHelper.ClearExitReasons();
            if (!alone) throw new McpException("the invited Sim waits although nobody is on the way");
            if (!sFsnMaker.InteractionQueue.AddNext(sFsnMake)) throw new McpException("setup: the order for the one who asked was refused: " + FsnWhy(sFsnMake));
            loop(null, one);
            sFsnBug = sFsnHelper.HasExitReason(ExitReason.Finished);
            if (sFsnBug) sFsnHelper.InteractionQueue.CancelAllInteractions();
            sFsnHelper.ClearExitReasons();
            sFsnWhat = "invited Sim alone at the snowman: gives up with nobody on the way True, gives up while the other one is on the way " + sFsnBug;
        }

        // Second part, some seconds later: the invited Sim leaves while the one who asked is walking.
        static void FsnLeave()
        {
            if (sFsnSnow == null || sFsnSnow.HasBeenDestroyed || FsnGet(sFsnHelp, typeof(Snowman.MakeSnowman), "mSnowman") == null) { sFsnLeave = "not checked, the snowman is gone"; return; }
            if (!FsnWalks()) { sFsnLeave = "not checked, the other one is not walking"; return; }
            sFsnHelp.Cleanup();
            sFsnLeft = true;
        }

        static bool FsnWalks() { return sFsnMaker.InteractionQueue.IsRunning(sFsnMake, true) && !sFsnMaker.HasExitReason(ExitReason.Default) && !sFsnSnow.ActorsUsingMe.Contains(sFsnMaker); }

        // Read in a later step: an object that EA destroys can still be found in the same moment.
        static string FsnLeft(ref bool fits)
        {
            if (!sFsnLeft) return "; leaving: " + (sFsnLeave ?? "not checked, op leave did not run");
            bool gone = sFsnSnow.HasBeenDestroyed;
            if (gone && !sFsnBug && !FsnWalks()) return "; leaving: not checked, the other one gave up himself";
            fits = gone == sFsnBug;
            return "; leaving: snowman removed under the walking Sim " + gone + (fits ? "" : " (Sims at the snowman " + sFsnSnow.ActorsUsingMe.Count + ", state " + FsnState() + ")");
        }

        static void FsnHelper()
        {
            Type t = typeof(Snowman.MakeSnowman);
            FsnSet(sFsnMake, t, "mSnowman", sFsnSnow);
            sFsnSnow.AddToUseList(sFsnMaker);
            sFsnSnow.AddToUseList(sFsnHelper);
            sFsnHelper.SimDescription.KnownSnowmanTypes = Snowman.SnowmanFlagType.None;
            FieldInfo state = typeof(Snowman).GetField("mCurrentState", kFsnAll);
            state.SetValue(sFsnSnow, Enum.ToObject(state.FieldType, 3));
            FsnSet(sFsnSnow, typeof(Snowman), "mMakerSimID", sFsnMaker.SimDescription.SimDescriptionId);  // EA's line before the call
            ((FsnVoid)FsnFn(typeof(FsnVoid), sFsnMake, t, "SendBuildEvents"))();
            ((FsnAnim)FsnFn(typeof(FsnAnim), sFsnMake, t, "OnAnimationEvent"))(null, new FsnEvent());
            bool rec = (ulong)FsnGet(sFsnSnow, typeof(Snowman), "mHelperSimID") == sFsnHelper.SimDescription.SimDescriptionId;
            bool knows = sFsnHelper.SimDescription.KnownSnowmanTypes == Snowman.SnowmanFlagType.Hockey;
            if (FsnState() != 4) throw new McpException("the snowman was not finished");
            if (rec != knows) throw new McpException("only one of the two: helper recorded " + rec + ", helper knows the kind " + knows);
            sFsnBug = !rec;
            sFsnWhat = "snowman finished by two: helper recorded " + rec + ", helper knows the kind " + knows;
        }

        static float FsnBonus(HouseParty p)
        {
            FsnSet(p, typeof(RootSituation), "mLot", sFsnLot);
            try { p.OnHappening(); }
            catch (NullReferenceException) { }  // no host: EA's method ends right after the bonus
            return (float)FsnGet(p, typeof(HouseParty), "mBonusPartyPoints");
        }

        static void FsnChairs()
        {
            float a = FsnBonus(new TailgatingParty()), b = FsnBonus(new VictoryParty()), c = FsnBonus(new MasqueradeBall());
            bool all = a > 0f && b > 0f && c > 0f;
            if (!all && (a > 0f || b > 0f || c > 0f)) throw new McpException("not all three: " + a + ", " + b + ", " + c);
            sFsnBug = !all;
            sFsnWhat = "bonus on a lot with chairs: tailgate " + a + ", victory " + b + ", masquerade " + c;
        }

        static void FsnUndo()
        {
            foreach (Sim s in new Sim[] { sFsnMaker, sFsnHelper })
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (sFsnSnow != null && !sFsnSnow.HasBeenDestroyed && sFsnSnow.ActorsUsingMe.Contains(s)) sFsnSnow.RemoveFromUseList(s);
                s.SimDescription.KnownSnowmanTypes = s == sFsnMaker ? sFsnKnewA : sFsnKnewB;
            }
            if (sFsnSnow != null && !sFsnSnow.HasBeenDestroyed)
            {
                foreach (Sim s in sFsnGreeted) if (!s.HasBeenDestroyed) s.RemoveSimGreetedOnLot(sFsnSnow.LotCurrent);
                sFsnSnow.Destroy();
            }
            sFsnGreeted.Clear();
            sFsnMaker = sFsnHelper = null; sFsnSnow = null; sFsnMake = sFsnHelp = null; sFsnLot = null;
            sFsnBase = null; sFsnWhat = sFsnLeave = null; sFsnBug = sFsnLeft = false; sFsnSet = false;
        }
    }
}
