using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // wishdeadtriggers_force (repro wishdeadtriggers-force, docs/2902). Each op builds the state EA never delivers to a wish and calls
    // EA's own method, synchronously; the fix's hook runs inside it. Each returns a line
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the call's counter deltas and EA's answer.
    //   {op: "resurrect"}  an ActiveDreamNode of EA's "Resurrect $sim" (861743731) owned by the active Sim, subject an NPC; EA's
    //                      ResurrectSimFeedbackFunction with the event Urnstone+ResurrectSim sends (kResurrectedSim, the NPC as actor,
    //                      no target). BROKEN = EA's answer false (would 30421 up); FIXED = true (fixed 30420 up).
    //   {op: "betrayer_setup"} three NPCs (teen or older, not in the active household): victim A, betrayer B, lover C. EA's
    //                      LongTermRelationship.ForceChangeState(RomanticInterest) on A-B and B-C, EA's
    //                      EnsureRomanceVisibilityStatesForRomanticLtrs, and B-C's visibility points to EA's level-two threshold, so
    //                      EA's RomanceVisibilityState.TryGetBetrayer(A) is true. The old LTR states are kept for undo.
    //   {op: "betrayer"}   an ActiveDreamNode of EA's gate "Is $Sim being cheated on" (1877159280) owned by the active Sim, subject A;
    //                      EA's SimIsBeingCheatedOnFeedbackFunction with the event Autonomy sends (kSimHeartbeat, the owner, no target).
    //   {op: "arena"}      a SnowWaterFightArena in the world (the repro buys one): the active Sim in slot 0, its team one hit short of
    //                      EA's kPointsToWinBallFight, snowball type; EA's DoScoring(active Sim) ends the game. A listener counts the
    //                      kWinSnowballFight events the Sim gets. BROKEN = none (would 30427 up); FIXED = one (fixed 30426 up).
    //                      Slots, scores and the game-over flag are put back after the call.
    //   {op: "undo"}       the two LTRs back to their old states, the visibility points back.
    public static partial class Handlers
    {
        delegate void WdfScoreFn(Sim actor);
        static void RegisterForceWishDeadTriggers() { Dispatcher.Register("wishdeadtriggers_force", ForceWishDeadTriggers); }

        const BindingFlags kWdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static Relationship sWdfAB, sWdfBC;
        static LongTermRelationshipTypes sWdfAbOld, sWdfBcOld;
        static float sWdfBcPoints;
        static Sim sWdfVictim;
        static int sWdfArenaSeen;

        static int[] WdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30428) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static List<Sim> WdfNpcs(int n)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsGhost) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                r.Add(s);
                if (r.Count >= n) break;
            }
            if (r.Count < n) throw new McpException("wishdeadtriggers_force: need " + n + " young adult or adult NPCs in the world, found " + r.Count);
            return r;
        }

        // An instance of EA's primitive in the parsed trees (any tree).
        static DreamNodeInstance WdfInstance(uint primitive)
        {
            FieldInfo f = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kWdfAll);
            Dictionary<ulong, DreamTree> trees = f != null ? f.GetValue(null) as Dictionary<ulong, DreamTree> : null;
            if (trees == null) throw new McpException("wishdeadtriggers_force: DreamsAndPromisesManager.sDreamTrees not found");
            foreach (DreamTree t in trees.Values)
                foreach (DreamNodeInstanceBase n in t.Nodes)
                    if (n is DreamNodeInstance && n.PrimitiveId == primitive) return (DreamNodeInstance)n;
            throw new McpException("wishdeadtriggers_force: no tree node of primitive " + primitive + " (pack not installed?)");
        }

        // EA's feedback function through its (hooked) method, on a node built without a listener.
        static bool WdfFeedback(string fn, uint primitive, Sim owner, Sim subject, Event e)
        {
            ActiveDreamNode node = new ActiveDreamNode(owner, WdfInstance(primitive), null, false);
            try
            {
                node.SetSubject(subject);
                MethodInfo m = typeof(DreamsAndPromisesDelegateFunctions).GetMethod(fn, kWdfAll, null, new Type[] { typeof(Event), typeof(ActiveDreamNode) }, null);
                if (m == null) throw new McpException("wishdeadtriggers_force: " + fn + " not found");
                FeedbackResult r = m.Invoke(null, new object[] { e, node }) as FeedbackResult;
                return r != null && r.Result;
            }
            finally { node.RemoveListenerFromTracker(); }
        }

        static string WdfVerdict(int would, int fix, int err, bool answer)
        {
            return err > 0 ? "NOBUG" : would > 0 && fix == 0 && !answer ? "BROKEN" : fix > 0 && would == 0 && answer ? "FIXED" : "NOBUG";
        }

        // Is one of our hooks on EA's feedback function (Patch refuses a compiled method; then the off arm shows no "would")?
        static string WdfHook(string hook)
        {
            Type f = FindType("Ts3Fixes.Fixes");
            MethodInfo n = f == null ? null : f.GetMethod("EpSwapCount", kWdfAll);
            Type h = f == null ? null : f.GetNestedType(hook, kWdfAll);
            return n == null || h == null ? "?" : (int)n.Invoke(null, new object[] { h }) > 0 ? "in" : "REFUSED";
        }

        static object ForceWishDeadTriggers(Args a)
        {
            RequireLive();
            string op = a.Str("op", "resurrect");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("wishdeadtriggers_force: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            if (op == "resurrect")
            {
                Sim ghost = WdfNpcs(1)[0];
                int[] b = WdfCounters();
                bool ans = WdfFeedback("ResurrectSimFeedbackFunction", 861743731u, me, ghost, new Event(EventTypeId.kResurrectedSim, ghost));
                int[] c = WdfCounters();
                int would = c[30421] - b[30421], fix = c[30420] - b[30420], err = c[30422] - b[30422];
                r["line"] = "wishresurrect force (switch " + (ModOn("wishresurrect") == true ? "on" : "off") + "): owner " + me.FullName + ", subject " + ghost.FullName
                    + ", kResurrectedSim with the subject as actor and no target; EA's answer " + ans + "; would " + would + ", fixed " + fix + ", errors " + err
                    + ", hook " + WdfHook("WdtResHook") + "; verdict: " + WdfVerdict(would, fix, err, ans);
                return r;
            }
            if (op == "betrayer_setup")
            {
                WdfUndo();
                List<Sim> s = WdfNpcs(3);
                SimDescription va = s[0].SimDescription, vb = s[1].SimDescription, vc = s[2].SimDescription;
                Relationship ab = Relationship.Get(va, vb, true), bc = Relationship.Get(vb, vc, true);
                if (ab == null || bc == null) throw new McpException("wishdeadtriggers_force: Relationship.Get refused");
                sWdfAB = ab; sWdfBC = bc; sWdfAbOld = ab.LTR.CurrentLTR; sWdfBcOld = bc.LTR.CurrentLTR; sWdfVictim = s[0];
                ab.LTR.ForceChangeState(LongTermRelationshipTypes.RomanticInterest);
                bc.LTR.ForceChangeState(LongTermRelationshipTypes.RomanticInterest);
                RomanceVisibilityState.EnsureRomanceVisibilityStatesForRomanticLtrs();
                FieldInfo rvs = typeof(Relationship).GetField("RomanceVisibilityState", kWdfAll);
                object st = rvs != null ? rvs.GetValue(bc) : null;
                FieldInfo pts = typeof(RomanceVisibilityState).GetField("mVisibilityPoints", kWdfAll);
                FieldInfo thr = typeof(RomanceVisibilityState).GetField("kRomanceVisibilityLevelThresholds", kWdfAll);
                float[] th = thr != null ? thr.GetValue(null) as float[] : null;
                if (st == null || pts == null || th == null || th.Length < 2) throw new McpException("wishdeadtriggers_force: B-C romance state not made (inappropriate pair?) or fields not found");
                sWdfBcPoints = (float)pts.GetValue(st);
                pts.SetValue(st, th[1] + 1f);  // EA's level Two: B is seen in another romance
                SimDescription betrayer;
                bool yes = RomanceVisibilityState.TryGetBetrayer(s[0], out betrayer);
                r["victim"] = s[0].FullName; r["betrayer"] = betrayer != null ? betrayer.FullName : ""; r["betrayed"] = yes;
                if (!yes) throw new McpException("wishdeadtriggers_force: EA's TryGetBetrayer is false after setup (LTR refused as inappropriate?)");
                return r;
            }
            if (op == "betrayer")
            {
                if (sWdfVictim == null) throw new McpException("wishdeadtriggers_force: run op betrayer_setup first");
                int[] b = WdfCounters();
                bool ans = WdfFeedback("SimIsBeingCheatedOnFeedbackFunction", 1877159280u, me, sWdfVictim, new Event(EventTypeId.kSimHeartbeat, me));
                int[] c = WdfCounters();
                int would = c[30424] - b[30424], fix = c[30423] - b[30423], err = c[30425] - b[30425];
                r["line"] = "wishbetrayer force (switch " + (ModOn("wishbetrayer") == true ? "on" : "off") + "): owner " + me.FullName + ", subject " + sWdfVictim.FullName
                    + " (betrayed per EA's TryGetBetrayer), owner's kSimHeartbeat; EA's answer " + ans + "; would " + would + ", fixed " + fix + ", errors " + err
                    + ", hook " + WdfHook("WdtBetHook") + "; verdict: " + WdfVerdict(would, fix, err, ans);
                return r;
            }
            if (op == "arena")
            {
                SnowWaterFightArena arena = null;
                foreach (SnowWaterFightArena x in Sims3.Gameplay.Queries.GetObjects<SnowWaterFightArena>()) if (x != null && !x.HasBeenDestroyed && x.InWorld) { arena = x; break; }
                if (arena == null) throw new McpException("wishdeadtriggers_force: no SnowWaterFightArena in the world (buy_object step failed?)");
                FieldInfo slotsF = typeof(SnowWaterFight).GetField("PlayerSlots", kWdfAll), scoresF = typeof(SnowWaterFightArena).GetField("mScores", kWdfAll);
                FieldInfo overF = typeof(SnowWaterFightArena).GetField("mIsGameOver", kWdfAll);
                FieldInfo winF = typeof(SnowWaterFightArena).GetField("kPointsToWinBallFight", kWdfAll), hitF = typeof(SnowWaterFightArena).GetField("kPointsPerHitBallFight", kWdfAll);
                MethodInfo score = typeof(SnowWaterFightArena).GetMethod("DoScoring", kWdfAll, null, new Type[] { typeof(Sim) }, null);
                if (slotsF == null || scoresF == null || overF == null || winF == null || hitF == null || score == null) throw new McpException("wishdeadtriggers_force: arena members not found");
                Sim[] slots = slotsF.GetValue(arena) as Sim[];
                int[] scores = scoresF.GetValue(arena) as int[];
                if (slots == null || slots.Length != 4 || scores == null || scores.Length != 2) throw new McpException("wishdeadtriggers_force: arena slots/scores not as EA's 4/2");
                for (int i = 0; i < 4; i++) if (slots[i] != null) throw new McpException("wishdeadtriggers_force: arena in use");
                SnowWaterFight.BallFightType oldType = arena.CurrBallFightType;
                int win = (int)winF.GetValue(null), hit = (int)hitF.GetValue(null);
                slots[0] = me; scores[0] = Math.Max(0, win - hit); scores[1] = 0; overF.SetValue(arena, false);
                arena.CurrBallFightType = SnowWaterFight.BallFightType.Snowball;
                sWdfArenaSeen = 0;
                EventListener l = EventTracker.AddListener(EventTypeId.kWinSnowballFight, WdfArenaSeen, me);
                int[] b = WdfCounters();
                string call = "DoScoring ran";
                try { ((WdfScoreFn)Delegate.CreateDelegate(typeof(WdfScoreFn), arena, score))(me); }  // bind-ok: EA's concrete DoScoring (hooked by a fix: MethodInfo.Invoke throws TargetException)
                catch (Exception e) { call = "DoScoring threw " + e.GetType().Name; }
                finally
                {
                    EventTracker.RemoveListener(l);
                    for (int i = 0; i < 4; i++) slots[i] = null;
                    scores[0] = 0; scores[1] = 0; overF.SetValue(arena, false); arena.CurrBallFightType = oldType;
                }
                int[] c = WdfCounters();
                int would = c[30427] - b[30427], fix = c[30426] - b[30426], err = c[30428] - b[30428];
                bool got = sWdfArenaSeen > 0;
                r["line"] = "wisharenawin force (switch " + (ModOn("wisharenawin") == true ? "on" : "off") + "): " + me.FullName + " wins a snowball arena game, " + call
                    + "; kWinSnowballFight seen " + sWdfArenaSeen + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + WdfVerdict(would, fix, err, got);
                return r;
            }
            if (op == "undo") { bool had = sWdfAB != null; WdfUndo(); r["undone"] = had; return r; }
            throw new McpException("wishdeadtriggers_force: op resurrect|betrayer_setup|betrayer|arena|undo");
        }

        static ListenerAction WdfArenaSeen(Event e) { sWdfArenaSeen++; return ListenerAction.Keep; }

        static void WdfUndo()
        {
            try
            {
                if (sWdfBC != null)
                {
                    FieldInfo rvs = typeof(Relationship).GetField("RomanceVisibilityState", kWdfAll);
                    object st = rvs != null ? rvs.GetValue(sWdfBC) : null;
                    FieldInfo pts = typeof(RomanceVisibilityState).GetField("mVisibilityPoints", kWdfAll);
                    if (st != null && pts != null) pts.SetValue(st, sWdfBcPoints);
                    sWdfBC.LTR.ForceChangeState(sWdfBcOld);
                }
                if (sWdfAB != null) sWdfAB.LTR.ForceChangeState(sWdfAbOld);
            }
            finally { sWdfAB = null; sWdfBC = null; sWdfVictim = null; }
        }
    }
}
