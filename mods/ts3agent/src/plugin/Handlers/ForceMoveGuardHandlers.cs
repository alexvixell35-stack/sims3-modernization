using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of the move fixes (docs/2022, ts3fixes MoveApplyGuard.cs). No move is made: nothing of the world changes.
    // moveapplyguard_force (repro moveapplyguard-force)
    //   {op: "setup"}   an NPC Sim of an NPC household and EA's GameplayMovingModel for it (the Move dialog's model); its
    //                   mSourceHousehold is cleared by reflection, so EA's Apply throws right after it opened ProgressDialog
    //                   ("Processing"), before any change: the shape of every throw inside Apply.
    //   {op: "trigger"} EA's Apply in a task of its own (as MoveDialog.DialogTask runs it).
    //   {op: "read"}    BROKEN = the exception left Apply and ProgressDialog is still open (would 22000); FIXED = the guard
    //                   caught it and closed the dialog (fixed 22001). Then the dialog is closed, the save block the guard
    //                   set for the caught throw is cleared (no move happened) and the model's temp household is dropped.
    // moveoutfitskip_force (repro moveoutfitskip-force)
    //   {op: "setup"}   an NPC Sim (not the active household).
    //   {op: "trigger"} for one call, the Sim's mInteractionQueue is null (the moving Sim of fall-1213a) and the guard's
    //                   "Apply runs" depth is 1, then EA's Sim.PushSwitchToOutfitInteraction(Move, Everyday); both are put back.
    //   {op: "read"}    BROKEN = EA's push threw (the Hidden setter's FireQueueChanged) and would 22005 up; FIXED = skipped,
    //                   no throw, fixed 22006 up.
    public static partial class Handlers
    {
        static void RegisterForceMoveGuard()
        {
            Dispatcher.Register("moveapplyguard_force", ForceMoveApplyGuard);
            Dispatcher.Register("moveoutfitskip_force", ForceMoveOutfitSkip);
        }

        const BindingFlags kMgfAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMgfB, sMgfA;
        static Sim sMgfSim;
        static GameplayMovingModel sMgfModel;
        static string sMgfFacts;
        static bool sMgfBroken, sMgfFixed, sMgfDone;

        static int[] MgfC()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22007) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type MgfFixes()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("Ts3Fixes.Fixes not loaded");
        }

        static FieldInfo MgfField(Type t, string name)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                FieldInfo f = b.GetField(name, kMgfAll | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            throw new McpException(t.Name + "." + name + " not found");
        }

        static bool MgfProgressOpen() { return MgfField(typeof(ProgressDialog), "sDialog").GetValue(null) != null; }

        // an NPC Sim with a queue; one on its own home lot first: a walker on a community lot or the street can leave the
        // world (and lose its queue) between two steps (p1221h on arm: picked at setup, no queue 1 s later at the trigger)
        static Sim MgfNpc(bool needHousehold)
        {
            Sim away = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                    && s.InteractionQueue != null && s.Household != Household.ActiveHousehold && (!needHousehold || s.Household != null))
                {
                    if (s.LotHome != null && s.LotCurrent == s.LotHome) return s;
                    if (away == null) away = s;
                }
            return away;
        }

        static Dictionary<string, object> MgfRead(string sw, int w)
        {
            if (sMgfA == null || sMgfB == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int would = sMgfA[w] - sMgfB[w], fx = sMgfA[w + 1] - sMgfB[w + 1], err = sMgfA[w + 2] - sMgfB[w + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : sMgfBroken && would > 0 && fx == 0 ? "BROKEN" : sMgfFixed && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sMgfFacts + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            r["would_" + w] = would; r["fixed_" + (w + 1)] = fx; r["errors_" + (w + 2)] = err;
            sMgfA = null; sMgfB = null;
            return r;
        }

        static object ForceMoveApplyGuard(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (MovingSituation.MovingInProgress || GameplayMovingModel.MovingCurrentlyInProgress) throw new McpException("moveapplyguard_force: a move is in progress");
                if (MgfProgressOpen()) throw new McpException("moveapplyguard_force: a ProgressDialog is open already");
                sMgfSim = MgfNpc(true);
                if (sMgfSim == null) throw new McpException("moveapplyguard_force: no NPC Sim of an NPC household in the world");
                sMgfModel = new GameplayMovingModel(sMgfSim);
                MgfField(typeof(GameplayMovingModel), "mSourceHousehold").SetValue(sMgfModel, null);
                sMgfA = null; sMgfB = null; sMgfDone = false; sMgfFacts = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sMgfSim.FullName;
                return r;
            }
            if (sMgfModel == null) throw new McpException("moveapplyguard_force: run op setup first");
            if (op == "trigger")
            {
                GameplayMovingModel model = sMgfModel;
                sMgfB = (int[])MgfC().Clone();
                RunAsync("moveapplyguard_force", delegate
                {
                    string threw = null;
                    try { model.Apply(); }
                    catch (Exception e) { threw = e.GetType().Name; }
                    bool open = MgfProgressOpen();
                    sMgfA = (int[])MgfC().Clone();
                    sMgfFacts = "EA's GameplayMovingModel.Apply for " + sMgfSim.FullName + "'s household model with no source household: "
                        + (threw == null ? "returned" : "threw " + threw + " to its caller") + ", ProgressDialog " + (open ? "still open" : "closed");
                    sMgfBroken = threw != null && open;
                    sMgfFixed = threw == null && !open;
                    sMgfDone = true;
                });
                Dictionary<string, object> t = Util.Obj();
                t["queued"] = true;
                return t;
            }
            if (op != "read") throw new McpException("moveapplyguard_force: op setup|trigger|read");
            if (!sMgfDone) throw new McpException("moveapplyguard_force: the Apply task has not run yet");
            Dictionary<string, object> res = MgfRead("moveapplyguard", 22000);
            // put the game back: no move was made
            FieldInfo failed = MgfField(MgfFixes(), "sMagFailed");
            res["save_block_set"] = failed.GetValue(null);
            failed.SetValue(null, false);
            try { if (MgfProgressOpen()) ProgressDialog.Close(); } catch (Exception) { }
            try { sMgfModel.OnDialogCancelled(); } catch (Exception) { }
            sMgfModel = null;
            return res;
        }

        static object ForceMoveOutfitSkip(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sMgfSim = MgfNpc(false);
                if (sMgfSim == null) throw new McpException("moveoutfitskip_force: no NPC Sim with an interaction queue in the world");
                sMgfA = null; sMgfB = null; sMgfFacts = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sMgfSim.FullName;
                return r;
            }
            if (sMgfSim == null) throw new McpException("moveoutfitskip_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo q = MgfField(typeof(Sim), "mInteractionQueue");
                FieldInfo depth = MgfField(MgfFixes(), "sMagDepth");
                object queue = q.GetValue(sMgfSim);
                if (queue == null || sMgfSim.HasBeenDestroyed || !sMgfSim.InWorld)
                {
                    // the setup's Sim left the world (or was reset) since: another one (the counters are taken around EA's call)
                    sMgfSim = MgfNpc(false);
                    queue = sMgfSim == null ? null : q.GetValue(sMgfSim);
                    if (queue == null) throw new McpException("moveoutfitskip_force: no NPC Sim with an interaction queue left in the world");
                }
                int d0 = (int)depth.GetValue(null);
                string threw = null;
                sMgfB = (int[])MgfC().Clone();
                try
                {
                    q.SetValue(sMgfSim, null);
                    depth.SetValue(null, d0 + 1);
                    try { sMgfSim.PushSwitchToOutfitInteraction(Sim.ClothesChangeReason.Force, OutfitCategories.Everyday); }
                    catch (Exception e) { threw = e.GetType().Name; }
                }
                finally
                {
                    q.SetValue(sMgfSim, queue);
                    depth.SetValue(null, d0);
                }
                sMgfA = (int[])MgfC().Clone();
                sMgfFacts = "EA's Sim.PushSwitchToOutfitInteraction for " + sMgfSim.FullName + " with no InteractionQueue during a move's Apply: "
                    + (threw == null ? "returned" : "threw " + threw);
                sMgfBroken = threw != null;
                sMgfFixed = threw == null;
                Dictionary<string, object> t = Util.Obj();
                t["threw"] = threw;
                return t;
            }
            if (op != "read") throw new McpException("moveoutfitskip_force: op setup|trigger|read");
            return MgfRead("moveoutfitskip", 22005);
        }
    }
}
