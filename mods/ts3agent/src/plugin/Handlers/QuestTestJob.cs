using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Shared by the quest repros (docs/12395, docs/12396; the same file in both branches). A test that gave and cancelled a quest inside the
    // command's own task stopped the agent for good (2026-12-23). So: the work runs in a task of its own, a log line names each step before it
    // starts, the command answers at once, and QtjRead turns a job that is not done after kQtjLimitS real seconds into a FAIL with the step's name.
    // Also: the player's running quests are held out of their slots for the test and put back by the undo.
    public static partial class Handlers
    {
        const int kQtjLimitS = 30;  // our number: the work itself takes well under a second

        class QtjJob { public string Label, Step = "start", Line, Failed; public bool Done; public int T0; public ObjectGuid Task; }
        class QtjHeld { public OpportunityManager M; public ulong Key; public Opportunity Quest; public OpportunityHistory.OpportunityExportInfo Info; public OpportunityNames Last; }
        static QtjJob sQtj;
        static readonly List<QtjHeld> sQtjHeld = new List<QtjHeld>();

        delegate string QtjWork();

        // The name of what comes next; the last one in the log is where a job stopped.
        static void QtjStep(string step)
        {
            QtjJob j = sQtj;
            if (j == null || j.Done) return;
            j.Step = step;
            DiagLine(j.Label + ": step " + step);
        }

        static object QtjStart(string label, QtjWork work)
        {
            QtjStop();
            QtjJob j = new QtjJob(); j.Label = label; j.T0 = System.Environment.TickCount;
            sQtj = j;
            j.Task = Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                if (sQtj != j) return;
                try { j.Line = work(); }
                catch (ResetException) { if (!j.Done) j.Failed = "the task was reset at step \"" + j.Step + "\""; throw; }
                catch (Exception e)
                {
                    // the type's name first: when describing the error fails too, this much is left (a job ended without either, 2026-12-23)
                    if (!j.Done) j.Failed = "error at step \"" + j.Step + "\": " + e.GetType().Name;
                    DiagLine(label + ": caught " + e.GetType().Name);
                    if (!j.Done) j.Failed = e is McpException ? e.Message : "error at step \"" + j.Step + "\": " + DescribeError(e);
                }
                finally
                {
                    // seen 2026-12-23: neither a result nor an exception reached this task; that is a FAIL, not "done"
                    if (!j.Done && j.Failed == null && j.Line == null) j.Failed = "ended without a result at step \"" + j.Step + "\"";
                    if (!j.Done) { j.Done = true; DiagLine(label + ": " + (j.Failed ?? j.Line)); }
                }
            }));
            Dictionary<string, object> r = Util.Obj(); r["done"] = false; r["line"] = label + ": started";
            return r;
        }

        // A job that is still there is taken away.
        static void QtjStop()
        {
            QtjJob j = sQtj; sQtj = null;
            if (j == null || j.Done) return;
            j.Done = true;
            if (Simulator.GetProxy(j.Task) != null) Simulator.DestroyObject(j.Task);
        }

        // done, line, and failed when the job stopped or could not be set up. null: no job.
        static Dictionary<string, object> QtjRead()
        {
            QtjJob j = sQtj;
            if (j == null) return null;
            int s = unchecked(System.Environment.TickCount - j.T0) / 1000;
            if (!j.Done && s >= kQtjLimitS)
            {
                Sim me = Sim.ActiveActor;
                bool alive = Simulator.GetProxy(j.Task) != null;
                j.Failed = "stopped at step \"" + j.Step + "\" for " + s + " s, its task " + (alive ? "waits" : "is gone") + ", dialog open " + (UIManager.GetModalWindow() != null)
                    + ", quests of the Sim " + (me == null || me.OpportunityManager == null ? "?" : me.OpportunityManager.List.Count.ToString()) + "; verdict: FAIL";
                j.Done = true;
                DiagLine(j.Label + ": " + j.Failed);
                if (alive) Simulator.DestroyObject(j.Task);
            }
            Dictionary<string, object> r = Util.Obj();
            r["done"] = j.Done;
            r["line"] = !j.Done ? j.Label + ": running, step " + j.Step : j.Failed != null ? j.Label + ": " + j.Failed : j.Line;
            if (j.Failed != null) r["failed"] = j.Failed;
            return r;
        }

        static readonly FieldInfo sQtjValues = typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("mValues", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sQtjCurrent = typeof(OpportunityHistory).GetField("mCurrentOpportunities", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // Every slot free, and no quest "given last" (EA refuses that one and its parents). QtjGiveBack undoes it.
        static void QtjFreeSlots(Sim me)
        {
            QtjGiveBack(me);
            if (me.IsPet) throw new McpException("setup: the played Sim is a pet, pets get no quests");
            OpportunityHistory hist = me.SimDescription.OpportunityHistory;
            Dictionary<ulong, Opportunity> values = sQtjValues == null ? null : sQtjValues.GetValue(me.OpportunityManager) as Dictionary<ulong, Opportunity>;
            OpportunityHistory.OpportunityExportInfo[] now = sQtjCurrent == null ? null : sQtjCurrent.GetValue(hist) as OpportunityHistory.OpportunityExportInfo[];
            if (values == null || now == null) throw new McpException("setup: EA's quest slots were not found");
            for (int i = 0; i < now.Length; i++)
            {
                QtjHeld h = new QtjHeld(); h.M = me.OpportunityManager; h.Key = (ulong)i; h.Info = now[i]; h.Last = hist.GetLastOpportunity((OpportunityCategory)i);
                values.TryGetValue(h.Key, out h.Quest);
                sQtjHeld.Add(h);
                values.Remove(h.Key); now[i] = null;
                hist.SetLastOpportunityGiven(OpportunityNames.Undefined, (OpportunityCategory)i);
            }
        }

        // After a load the manager is another one: nothing of the old game goes into it.
        static void QtjGiveBack(Sim me)
        {
            if (me != null && me.OpportunityManager != null && sQtjHeld.Count > 0 && sQtjHeld[0].M == me.OpportunityManager)
            {
                OpportunityHistory hist = me.SimDescription.OpportunityHistory;
                Dictionary<ulong, Opportunity> values = (Dictionary<ulong, Opportunity>)sQtjValues.GetValue(me.OpportunityManager);
                OpportunityHistory.OpportunityExportInfo[] now = (OpportunityHistory.OpportunityExportInfo[])sQtjCurrent.GetValue(hist);
                foreach (QtjHeld h in sQtjHeld)
                {
                    if (h.Quest != null) values[h.Key] = h.Quest;
                    if (h.Info != null) now[(int)h.Key] = h.Info;
                    hist.SetLastOpportunityGiven(h.Last, (OpportunityCategory)(int)h.Key);
                }
            }
            sQtjHeld.Clear();
        }

        // How many quests failed at which condition.
        static bool QtjNo(Dictionary<string, int> why, string reason)
        {
            int n; why.TryGetValue(reason, out n); why[reason] = n + 1;
            return false;
        }

        static McpException QtjNone(Dictionary<string, int> why)
        {
            string s = "";
            foreach (KeyValuePair<string, int> k in why) s += (s.Length > 0 ? ", " : "") + k.Key + " " + k.Value;
            return new McpException("setup: no quest in the tables that this Sim could go on with; refused: " + (s.Length > 0 ? s : "none looked at"));
        }
    }
}
