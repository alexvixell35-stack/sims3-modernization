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
using Sims3.Gameplay.Socializing;
using Sims3.UI.Hud;
using System.Collections;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/7002 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   mermaidrefill_force:    the Mermaid household with nobody in it who is still a mermaid; trigger is EA's daily RefreshMermaidHousehold.
    //                           BROKEN = still no mermaid.
    //   mermaidteenalarm_force: an NPC mermaid gets the occult added again, as a teen birthday does. BROKEN = two Diving Deficiency alarms.
    //   mermaidreact_force:     {op: "run"} only, one command, SIMULATED: a mermaid occult object of its own, never added to the NPC, holds a
    //                           broadcaster that ended with the old Sim object; then EA's SetupInstantiatedSim(NPC). The NPC is no mermaid
    //                           at any time; her motives, topic and the alarm EA starts are put back in the same command.
    //                           BROKEN = no working broadcaster for her.
    // undo (the first two) removes the Sim that was made, gives the household its mermaids back and turns the NPC human again.
    public static partial class Handlers
    {
        static void RegisterForceMermaidAlarms()
        {
            Dispatcher.Register("mermaidrefill_force", delegate (Args a) { return MafRun(a, 0); });
            Dispatcher.Register("mermaidteenalarm_force", delegate (Args a) { return MafRun(a, 1); });
            Dispatcher.Register("mermaidreact_force", MafReact);
        }

        static readonly string[] kMafSwitch = { "mermaidrefill", "mermaidteenalarm" };
        static readonly int[] kMafWould = { 59040, 59043 };
        const BindingFlags kMafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sMafBase;
        static bool sMafSet;
        // An adult NPC on a lot without an occult; made a mermaid for the test (as a reward, so EA rolls no Evil trait; no outfits are made).
        static Sim MafPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.SimDescription.TraitManager.HasElement(TraitNames.BotFan) && !s.SimDescription.IsAlien && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsOutfitPending() && !s.IsSleeping
                    && s.Household != null && !s.DoesSimHaveTransformationBuff() && s.SimDescription.DeathStyle == SimDescription.DeathType.None)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (!s.OccultManager.AddOccultType(OccultTypes.Mermaid, false, true, false)) continue;
                    return s;
                }
            throw new McpException("no adult NPC without an occult on a lot (or Island Paradise is not installed)");
        }

        static void MafDrop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            MafHuman(s.SimDescription);
        }

        static readonly FieldInfo sMafList = typeof(OccultManager).GetField("mOccultList", kMafAll);
        static readonly FieldInfo sMafAlarm = typeof(OccultMermaid).GetField("mDivingDeficiencyAlarm", kMafAll);

        // EA's RemoveOccultType clears the type flag first and takes the object off the list last: when OnRemoval throws in between
        // (seen in the game, r43-ip21), the Sim keeps the object and the mermaid motive. Then the rest is done here.
        static void MafHuman(SimDescription d)
        {
            OccultBaseClass o = d.OccultManager.GetOccultType(OccultTypes.Mermaid);
            if (o == null) return;
            try { d.OccultManager.RemoveOccultType(OccultTypes.Mermaid); return; }
            catch (ResetException) { throw; }
            catch (Exception) { }
            List<OccultBaseClass> list = (List<OccultBaseClass>)sMafList.GetValue(d.OccultManager);
            if (list != null && list.Remove(o) && list.Count == 0) sMafList.SetValue(d.OccultManager, null);
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed) return;
            ActiveTopic.RemoveTopicFromSim(s, "Mermaid Topic");
            if (s.Motives == null) return;
            s.Motives.RemoveMotive(CommodityKind.MermaidDermalHydration);
            s.Motives.EnableMotive(CommodityKind.Hygiene);
        }

        static object MafReact(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") != "run") throw new McpException("mermaidreact_force: op run");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59048) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sMafAlarm == null) throw new McpException("mermaidreact_force: OccultMermaid.mDivingDeficiencyAlarm not found");
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.InWorld && x.IsHuman && !x.IsSelectable && x.SimDescription != null && x.SimDescription.YoungAdultOrAbove && x.LotCurrent != null
                    && x.Motives != null && x.Motives.HasMotive(CommodityKind.Hygiene) && !x.Motives.HasMotive(CommodityKind.MermaidDermalHydration)
                    && x.OccultManager != null && x.OccultManager.CurrentOccultTypes == OccultTypes.None) { s = x; break; }
            if (s == null) throw new McpException("mermaidreact_force: no adult NPC without an occult in the world");
            Dictionary<Motive, float> values = new Dictionary<Motive, float>();
            foreach (Motive m in s.Motives.AllMotives) values[m] = m.Value;
            bool hadTopic = ActiveTopic.HasTopic(s, "Mermaid Topic"), bug;
            int w0 = c[59046], f0 = c[59047], e0 = c[59048];
            OccultMermaid o = new OccultMermaid();
            try
            {
                o.FixUpOccult(s.SimDescription);
                o.StartMermaidReactionBroadcaster();
                if (o.ReactionBroadcaster == null) throw new McpException("mermaidreact_force: EA made no broadcaster");
                o.ReactionBroadcaster.Dispose();  // what is left when the old Sim object is gone
                if (o.ReactionBroadcaster.BroadcastingObject != null) throw new McpException("mermaidreact_force: the old broadcaster did not end");
                o.SetupInstantiatedSim(s);
                bug = o.ReactionBroadcaster == null || o.ReactionBroadcaster.BroadcastingObject != s;
            }
            finally
            {
                o.StopMermaidReactionBroadcaster();
                AlarmHandle h = (AlarmHandle)sMafAlarm.GetValue(o);
                if (h != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(h); sMafAlarm.SetValue(o, AlarmHandle.kInvalidHandle); }
                if (!hadTopic) ActiveTopic.RemoveTopicFromSim(s, "Mermaid Topic");
                s.Motives.RemoveMotive(CommodityKind.MermaidDermalHydration);
                s.Motives.EnableMotive(CommodityKind.Hygiene);
                foreach (KeyValuePair<Motive, float> v in values) v.Key.Value = v.Value;
            }
            int would = c[59046] - w0, fixd = c[59047] - f0, err = c[59048] - e0;
            bool restored = !s.Motives.HasMotive(CommodityKind.MermaidDermalHydration) && !s.SimDescription.IsMermaid && s.OccultManager.CurrentOccultTypes == OccultTypes.None;
            bool? on = ModOn("mermaidreact");
            string verdict = err > 0 || !restored ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "mermaidreact force (switch " + (on == true ? "on" : "off") + "): SIMULATED, returned mermaid without a working broadcaster " + bug + "; would " + would + ", fixed " + fixd
                + ", errors " + err + "; NPC as before " + restored + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static readonly FieldInfo sMafTimers = typeof(AlarmManager).GetField("mTimers", kMafAll);
        static readonly FieldInfo sMafDesc = typeof(OccultMermaid).GetField("mSimDescription", kMafAll);
        static Sim sMafSim;
        static List<SimDescription> sMafWere, sMafBefore;
        static bool sMafBug;
        static string sMafWhat;

        // Alarms that would give this Sim Diving Deficiency, whichever occult object owns them.
        static int MafAlarms(SimDescription d)
        {
            int n = 0;
            foreach (object list in ((IDictionary)sMafTimers.GetValue(AlarmManager.Global)).Values)
                foreach (object t in (IEnumerable)list)
                {
                    FieldInfo f = t.GetType().GetField("CallBack", kMafAll);
                    Delegate cb = f != null ? f.GetValue(t) as Delegate : null;
                    if (cb != null && cb.Target is OccultMermaid && sMafDesc.GetValue(cb.Target) == d) n++;
                }
            return n;
        }

        static int MafMermaids() { int n = 0; foreach (SimDescription d in Household.MermaidHousehold.AllSimDescriptions) if (d.IsMermaid) n++; return n; }

        static object MafRun(Args a, int part)
        {
            RequireLive();
            string sw = kMafSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { MafUndo(); sMafSet = true; MafSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sMafSet; MafUndo(); return r; }
            if (!sMafSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 59048) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sMafBase = (int[])c.Clone(); MafTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sMafBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kMafWould[part];
            int would = c[ws] - sMafBase[ws], fixd = c[ws + 1] - sMafBase[ws + 1], err = c[ws + 2] - sMafBase[ws + 2];
            bool bug;
            string detail = MafRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void MafSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (Household.MermaidHousehold == null) throw new McpException("mermaidrefill_force: no Mermaid household (Island Paradise is not installed)");
                NPCMermaidManager.RefreshMermaidHousehold();  // an empty household gets its first member
                foreach (SimDescription d in Household.MermaidHousehold.AllSimDescriptions) if (d.CreatedSim != null) throw new McpException("mermaidrefill_force: a member of the Mermaid household is in the world now");
                sMafWere = new List<SimDescription>();
                foreach (SimDescription d in new List<SimDescription>(Household.MermaidHousehold.AllSimDescriptions))
                    if (d.IsMermaid) { sMafWere.Add(d); MafHuman(d); }
                sMafBefore = new List<SimDescription>(Household.MermaidHousehold.AllSimDescriptions);
                r["members"] = sMafBefore.Count;
                return;
            }
            sMafSim = MafPick();
        }

        static void MafTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                NPCMermaidManager.RefreshMermaidHousehold();
                sMafBug = MafMermaids() == 0;
                sMafWhat = "full household without a mermaid, none after the daily refill " + sMafBug;
                return;
            }
            if (MafAlarms(sMafSim.SimDescription) != 1) throw new McpException("mermaidteenalarm_force: the NPC did not start with one alarm");
            sMafSim.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, true);  // EA's AgeUp
            int n = MafAlarms(sMafSim.SimDescription);
            sMafBug = n > 1;
            sMafWhat = "Diving Deficiency alarms after a birthday " + n;
        }

        static string MafRead(int part, out bool bug)
        {
            bug = sMafBug;
            return sMafWhat;
        }

        static void MafUndo()
        {
            if (sMafBefore != null)
                foreach (SimDescription d in new List<SimDescription>(Household.MermaidHousehold.AllSimDescriptions))
                    if (!sMafBefore.Contains(d)) { Household.MermaidHousehold.Remove(d); d.Dispose(); }
            if (sMafWere != null)
                foreach (SimDescription d in sMafWere) if (!d.IsMermaid) d.OccultManager.AddOccultType(OccultTypes.Mermaid, true, true, false);
            MafDrop(sMafSim);
            sMafSim = null; sMafWere = null; sMafBefore = null; sMafBug = false; sMafWhat = null;
            sMafSet = false; sMafBase = null;
        }
    }
}
