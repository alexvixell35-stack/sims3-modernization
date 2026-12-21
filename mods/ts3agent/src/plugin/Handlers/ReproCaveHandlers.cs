using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro step for Island Paradise's underwater caves (repros cavesurfaceshow-forced, cavetentacle-forced; docs/2152,
    // docs/2153). Real game state only: EA's own Explore interaction on a real cave of a dive lot, run by the active Sim while
    // it scuba-dives (scuba_dive first). The fix switches are flipped by the repro's `patches` steps, never here.
    //   repro_cave {op:"pick", prefer:"surface"|"cave"}: the free cave of a dive lot nearest the active Sim whose linked
    //     destination (EA's GetNamedDestination) is a surface marker or another cave. Answer: picked, kind, caves (first 30).
    //   repro_cave {op:"push"}: EA's UnderwaterCave.Explore pushed on the picked cave (user-directed); the harness autopilot is
    //     told to leave the tunnel dialog to this step (dialog_expect, accept false).
    //   repro_cave {op:"state"}: exploring (the current interaction is EA's Explore), dialog_open, posture, flags, interaction
    //     (for `until` polls).
    //   repro_cave {op:"hurry"}: EA's explore time of the running Explore cut to 1 sim-minute, so Run reaches the tunnel
    //     dialog at once (throws when the Sim is not exploring).
    //   repro_cave {op:"answer", answer:"yes"|"no"}: clicks EA's tunnel dialog button (first-time or repeat dialog).
    //   repro_cave {op:"check"}: the reading after Run: flags (Model = left hidden by EA), dest_lists_sim (the destination cave
    //     still lists the Sim in mActorsReferencingMe), then tidies both for the next arm (flags Nothing, Sim off the list).
    //     Answer line: "repro_cave check flags=<HiddenFlags> dest_lists_sim=<bool> dest_refs=<n> ia=<name>".
    public static partial class Handlers
    {
        static void RegisterReproCave() { Dispatcher.Register("repro_cave", ReproCave); }

        const BindingFlags kRcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static UnderwaterCave sRcCave;
        static IUnderwaterCaveDestination sRcDest;

        static object ReproCave(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Sim sim = Util.ActiveSim();
            if (sim == null) throw new McpException("repro_cave: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            Type exT = typeof(UnderwaterCave).GetNestedType("Explore", kRcAll);
            FieldInfo fRefs = typeof(UnderwaterCave).GetField("mActorsReferencingMe", kRcAll);
            MethodInfo mDest = typeof(UnderwaterCave).GetMethod("GetNamedDestination", kRcAll, null, Type.EmptyTypes, null);
            if (exT == null || fRefs == null || mDest == null) throw new McpException("repro_cave: UnderwaterCave members not found");
            if (op == "pick")
            {
                string prefer = a.Str("prefer", "surface");
                List<string> l = new List<string>();
                sRcCave = null; sRcDest = null;
                float best = float.MaxValue;
                foreach (UnderwaterCave c in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>())
                {
                    if (c == null || !c.InWorld) continue;
                    IUnderwaterCaveDestination d = mDest.Invoke(c, null) as IUnderwaterCaveDestination;
                    string kind = d == null ? "none" : d.IsCave ? "cave" : "surface";
                    bool dive = c.LotCurrent != null && c.LotCurrent.IsDivingLot;
                    if (l.Count < 30) l.Add((c.LotCurrent != null ? c.LotCurrent.Name + (dive ? "[dive]" : "") : "?") + " -> " + kind + (c.InUse ? " in use" : ""));
                    if (d == null || kind != prefer || c.InUse || d.InUse || !dive) continue;
                    float dd = (c.Position - sim.Position).LengthSqr();
                    if (dd < best) { best = dd; sRcCave = c; sRcDest = d; }
                }
                r["caves"] = string.Join("; ", l.ToArray());
                if (sRcCave == null) throw new McpException("repro_cave pick: no free cave with a " + prefer + " destination on a dive lot (" + r["caves"] + ")");
                r["picked"] = sRcCave.LotCurrent.Name + " -> " + prefer;
                r["kind"] = prefer;
                return r;
            }
            if (sRcCave == null) throw new McpException("repro_cave: pick first");
            InteractionInstance cur = sim.CurrentInteraction;
            bool exploring = cur != null && cur.GetType() == exT && cur.Target == sRcCave;
            if (op == "push")
            {
                Dictionary<string, object> q = Util.Obj();
                q["seconds"] = 600L; q["accept"] = false;
                DialogExpect(new Args(q));
                InteractionDefinition def = (InteractionDefinition)exT.GetField("Singleton", kRcAll).GetValue(null);
                r["posture"] = sim.Posture != null ? sim.Posture.GetType().Name : "none";
                r["queued"] = sim.InteractionQueue.Add(def.CreateInstance(sRcCave, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                return r;
            }
            if (op == "state")
            {
                r["exploring"] = exploring;
                r["dialog_open"] = UIManager.GetModalWindow() != null;
                r["posture"] = sim.Posture != null ? sim.Posture.GetType().Name : "none";
                r["flags"] = sim.GetHiddenFlags().ToString();
                r["interaction"] = cur != null ? cur.GetType().Name : "none";
                return r;
            }
            if (op == "hurry")
            {
                if (!exploring) throw new McpException("repro_cave hurry: not exploring (" + (cur != null ? cur.GetType().Name : "none") + ")");
                exT.GetField("mTotalTimeToExplore", kRcAll).SetValue(cur, 1f);
                r["hurried"] = true;
                return r;
            }
            if (op == "answer")
            {
                string key = "Gameplay/Objects/Miscellaneous/UnderwaterCave/Explore:";
                List<string> want = new List<string>();
                foreach (string k in a.Str("answer", "no") == "yes" ? new string[] { "FirstTimePortalChoiceYes", "PortalChoiceYes" } : new string[] { "FirstTimePortalChoiceNo", "PortalChoiceNo" })
                    want.Add(Localization.LocalizeString(key + k));
                WindowBase modal = UIManager.GetModalWindow();
                if (modal == null) throw new McpException("repro_cave answer: no dialog open");
                List<string> caps = new List<string>();
                foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(modal))
                {
                    string cap = kv.Key.Caption ?? "";
                    caps.Add(cap);
                    if (!want.Contains(cap)) continue;
                    Dictionary<string, object> q = Util.Obj();
                    q["button"] = cap;
                    r["clicked"] = RespondDialog(new Args(q));
                    Dictionary<string, object> q0 = Util.Obj();
                    q0["seconds"] = 0L;
                    DialogExpect(new Args(q0));
                    return r;
                }
                throw new McpException("repro_cave answer: no button among " + string.Join("|", caps.ToArray()) + " is " + string.Join("|", want.ToArray()));
            }
            if (op == "check")
            {
                HiddenFlags f = sim.GetHiddenFlags();
                UnderwaterCave dc = sRcDest as UnderwaterCave;
                List<Sim> refs = dc != null ? fRefs.GetValue(dc) as List<Sim> : null;
                bool listed = refs != null && refs.Contains(sim);
                r["line"] = "repro_cave check flags=" + f + " dest_lists_sim=" + listed + " dest_refs=" + (refs != null ? refs.Count : -1)
                    + " ia=" + (cur != null ? cur.GetType().Name : "none");
                if (f != HiddenFlags.Nothing) sim.SetHiddenFlags(HiddenFlags.Nothing);  // tidy after the reading, for the next arm
                if (listed) while (refs.Remove(sim)) { }
                return r;
            }
            throw new McpException("repro_cave: op pick|push|state|hurry|answer|check");
        }
    }
}
