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
    // Forced repros for docs/11502 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // nearvenueplayer: the pull of the lot where the played Sim is, for a townie who has a nearer lot of the same kind.
    public static partial class Handlers
    {
        static void RegisterForceNearVenue()
        {
            Dispatcher.Register("nearvenueplayer_force", delegate (Args a) { return FnvRun(a, 0); });
        }

        static readonly string[] kFnvSwitch = { "nearvenueplayer" };
        static readonly int[] kFnvWould = { 102030 };
        const BindingFlags kFnvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFnvBase;
        static bool sFnvSet;
        static Sim sFnvNpc, sFnvMe;
        static Lot sFnvLot;
        static Vector3 sFnvAt;
        static string sFnvText;
        static bool sFnvBug;

        // The pull of a lot for a Sim, with nearvenue or as EA gives it.
        static float FnvAsk(Lot lot, Sim s, bool near) { return FnvAsk("nearvenue", near, lot, s); }
        static float FnvAsk(string name, bool near, Lot lot, Sim s)
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) throw new McpException("run patches first");
            bool had = sw.ContainsKey(name), was = had && sw[name];
            sw[name] = near; Util.SwitchesChanged();
            try { return lot.HowMuchItWantsSimToCome(s, SimClock.HoursPassedOfDay); }
            finally { if (had) sw[name] = was; else sw.Remove(name); Util.SwitchesChanged(); }
        }


        static object FnvRun(Args a, int part)
        {
            RequireLive();
            string sw = kFnvSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FnvUndo(); sFnvSet = true; FnvSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFnvSet; FnvUndo(); return r; }
            if (!sFnvSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 102032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFnvBase = (int[])c.Clone(); FnvTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFnvBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFnvWould[part];
            int would = c[ws] - sFnvBase[ws], fixd = c[ws + 1] - sFnvBase[ws + 1], err = c[ws + 2] - sFnvBase[ws + 2];
            bool bug;
            string detail = FnvRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FnvSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFnvSwitch[part];
            switch (sw)
            {
                case "nearvenueplayer":
                {
                    sFnvNpc = null; sFnvLot = null;
                    Sim me = PlumbBob.SelectedActor;
                    if (me == null) throw new McpException("no selected Sim");
                    sFnvMe = me; sFnvAt = me.Position;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (sFnvNpc != null) break;
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsHuman || s.Household == null || s.SimDescription.AssignedRole != null || s.SimDescription.IsVampire || !s.SimDescription.YoungAdultOrAbove
                            || s.Autonomy.SituationComponent.Situations.Count > 0) continue;
                        foreach (Lot far in LotManager.AllLots)
                        {
                            if (far == null || far.IsWorldLot || !far.IsCommunityLot || far.GetMetaAutonomyType == Lot.MetaAutonomyType.None || !far.IsOpenVenue() || far == s.LotCurrent || far == me.LotCurrent) continue;
                            bool nearer = false;
                            float d = (far.EntryPoint() - s.Position).Length();
                            foreach (Lot l in LotManager.AllLots)
                                nearer |= l != null && l != far && !l.IsWorldLot && l.IsCommunityLot && l.GetMetaAutonomyType == far.GetMetaAutonomyType && l.IsOpenVenue() && (l.EntryPoint() - s.Position).Length() * 2f < d;
                            if (!nearer) continue;
                            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFnvAll);
                            object was = at.GetValue(me);
                            bool wants;
                            me.SetPosition(far.GetCenterPosition());
                            at.SetValue(me, far);  // the engine tells the lot only after the tick
                            try { float ea = FnvAsk(far, s, false); wants = ea > 0f && FnvAsk("nearvenueplayer", false, far, s) < ea * 0.999f; }  // the rule lowers this one
                            finally { at.SetValue(me, was); }
                            if (wants) { sFnvNpc = s; sFnvLot = far; break; }
                            me.SetPosition(sFnvAt);
                        }
                    }
                    if (sFnvNpc == null) throw new McpException("no townie with a nearer lot of the same kind that EA would still send to the far one");
                    r["sim"] = sFnvNpc.FullName; r["lot"] = sFnvLot.Name;
                    break;
                }
            }
        }

        static void FnvTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFnvSwitch[part];
            switch (sw)
            {
                case "nearvenueplayer":
                {
                    FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kFnvAll);
                    object where = at.GetValue(sFnvMe);
                    at.SetValue(sFnvMe, sFnvLot);  // as in the setup: the engine may have put the Sim back
                    float with, ea;
                    try
                    {
                    with = FnvAsk(sFnvLot, sFnvNpc, true);
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    int[] was = (int[])c.Clone();
                    ea = FnvAsk(sFnvLot, sFnvNpc, false);
                    for (int i = 0; i < 3; i++) c[102030 + i] = was[102030 + i];
                    }
                    finally { at.SetValue(sFnvMe, where); }
                    sFnvBug = with < ea * 0.999f;
                    sFnvText = "the played Sim is at " + sFnvLot.GetMetaAutonomyVenueType() + ", a townie with a nearer one of that kind: pull " + with + ", EA " + ea;
                    break;
                }
            }
        }

        static string FnvRead(int part, out bool bug)
        {
            bug = sFnvBug;
            return sFnvText;
        }

        static void FnvUndo()
        {
            if (sFnvMe != null) sFnvMe.SetPosition(sFnvAt);
            sFnvMe = sFnvNpc = null; sFnvLot = null;
            sFnvSet = false; sFnvBase = null;
        }
    }
}
