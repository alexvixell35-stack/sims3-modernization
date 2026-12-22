using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // skillmeterleak_force (repro skillmeterleak-force, docs/4501): a second visible skill gain overwrites the current skill
    // meter without hiding it (SkillManager.ShowSkillMeter).
    //   {op: "setup"}   picks a selectable human Sim in the world with two visible skills below max level (adds Charisma /
    //                   Logic / Athletic / Writing with EA's AddElement when it has fewer; "undo" removes them); hides a
    //                   meter already up (EA's HideSkillMeter) so the arm starts from none.
    //   {op: "trigger"} EA's Skill.StartSkillGain on skill A, then on skill B (as an interaction that flows two visible
    //                   skills does). The meter that is current after A is kept by reference (EA makes meters out of the
    //                   world, GetObjects does not list them). A game task looks at it three script ticks later: EA's
    //                   HideMeter ends in Destroy, and the game takes a destroyed object away only at its next tick, so a look
    //                   in the same call saw the hidden meter as still there (12-22 load, on arm: hidden 1, orphaned 1). It is
    //                   an orphan when it is neither current nor gone then. The task ends with EA's StopSkillGain on both
    //                   (hides the current meter) and EA's HideMeter on a meter left over. Three ticks are far less than the
    //                   five sim-minutes after which a meter can hide itself.
    //   {op: "read"}    line "skillmeterleak force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas.
    //                   BROKEN = a meter was left orphaned and the would counter rose; FIXED = none left, the old meter hidden.
    //   {op: "undo"}    removes skills setup added.
    public static partial class Handlers
    {
        static void RegisterForceSkillMeterLeak() { Dispatcher.Register("skillmeterleak_force", ForceSkillMeterLeak); }

        static readonly FieldInfo sSmfSim = typeof(SkillMeter).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
        static Sim sSmfSimPick;
        static Skill sSmfA, sSmfB;
        static List<SkillNames> sSmfAdded = new List<SkillNames>();
        static int[] sSmfBase, sSmfAfter;
        static int sSmfOrphans = -1;
        static bool sSmfCurrent;
        const int kSmfHidden = 40610, kSmfKept = 40611, kSmfWould = 40612, kSmfErr = 40613;
        const float kSmfRate = 0.001f;

        static int[] SmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SmfUsable(Skill k) { return k != null && !k.IsHiddenSkill() && !k.ReachedMaxLevel() && k.OwnerCanAcquireSkill(); }

        static List<SkillMeter> SmfOrphans(Sim s)
        {
            List<SkillMeter> r = new List<SkillMeter>();
            foreach (SkillMeter m in Sims3.Gameplay.Queries.GetObjects<SkillMeter>())
                if (m != null && !m.HasBeenDestroyed && ReferenceEquals(sSmfSim.GetValue(m), s) && !ReferenceEquals(s.SkillManager.SkillMeter, m)) r.Add(m);
            return r;
        }

        static object ForceSkillMeterLeak(Args a)
        {
            RequireLive();
            if (sSmfSim == null) throw new McpException("skillmeterleak_force: SkillMeter.mSim not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SmfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSelectable && !s.IsNPC && s.SimDescription != null && s.SimDescription.IsHuman
                        && s.SimDescription.TeenOrAbove && s.SkillManager != null) { pick = s; break; }
                if (pick == null) throw new McpException("skillmeterleak_force: no selectable teen-or-older human Sim in the world");
                SkillManager sm = pick.SkillManager;
                List<Skill> ok = new List<Skill>();
                foreach (Skill k in sm.List) if (SmfUsable(k) && ok.Count < 2) ok.Add(k);
                foreach (SkillNames g in new SkillNames[] { SkillNames.Charisma, SkillNames.Logic, SkillNames.Athletic, SkillNames.Writing })
                {
                    if (ok.Count >= 2) break;
                    if (sm.HasElement(g)) continue;
                    Skill k = sm.AddElement(g);
                    if (k == null) continue;
                    sSmfAdded.Add(g);
                    if (SmfUsable(k)) ok.Add(k);
                }
                if (ok.Count < 2) throw new McpException("skillmeterleak_force: no two visible skills below max level");
                MethodInfo hide = typeof(SkillManager).GetMethod("HideSkillMeter", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (hide != null) hide.Invoke(sm, null);  // EA's HideSkillMeter (internal)
                foreach (SkillMeter m in SmfOrphans(pick)) m.HideMeter();
                sSmfSimPick = pick; sSmfA = ok[0]; sSmfB = ok[1];
                sSmfBase = null; sSmfAfter = null; sSmfOrphans = -1;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["skill_a"] = sSmfA.Guid.ToString(); r["skill_b"] = sSmfB.Guid.ToString(); r["added"] = sSmfAdded.Count;
                return r;
            }
            if (op == "undo") { int n = sSmfAdded.Count; SmfUndo(); Dictionary<string, object> u = Util.Obj(); u["removed"] = n; return u; }
            if (sSmfSimPick == null) throw new McpException("skillmeterleak_force: run op setup first");
            if (op == "trigger")
            {
                sSmfBase = (int[])SmfCounters().Clone();
                sSmfA.StartSkillGain(kSmfRate);
                SkillMeter first = sSmfSimPick.SkillManager.SkillMeter;
                sSmfB.StartSkillGain(kSmfRate);
                sSmfAfter = (int[])SmfCounters().Clone();
                sSmfOrphans = -1;
                Skill skillA = sSmfA, skillB = sSmfB;
                Sim sim = sSmfSimPick;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    for (int n = 0; n < 3; n++) Simulator.Sleep(0u);
                    SkillMeter now = sim.SkillManager.SkillMeter;
                    bool lost = first != null && !first.HasBeenDestroyed && !ReferenceEquals(first, now);
                    sSmfCurrent = now != null;
                    skillB.StopSkillGain(kSmfRate);
                    skillA.StopSkillGain(kSmfRate);
                    if (lost && !first.HasBeenDestroyed) first.HideMeter();  // the off arm leaves nothing behind
                    sSmfOrphans = lost ? 1 : 0;
                }));
                Dictionary<string, object> t = Util.Obj();
                t["first_meter"] = first != null;
                if (first == null) throw new McpException("skillmeterleak_force: EA showed no meter for " + sSmfA.Guid + " (headline effects hidden?)");
                return t;
            }
            if (op != "read") throw new McpException("skillmeterleak_force: op setup|trigger|read|undo");
            if (sSmfAfter == null) throw new McpException("skillmeterleak_force: run op trigger before read");
            if (sSmfOrphans < 0) throw new McpException("skillmeterleak_force: the look at the meter has not run yet, read again");
            int[] c = sSmfAfter, b = sSmfBase;
            int would = c[kSmfWould] - b[kSmfWould], hid = c[kSmfHidden] - b[kSmfHidden], kept = c[kSmfKept] - b[kSmfKept], err = c[kSmfErr] - b[kSmfErr];
            bool? on = ModOn("skillmeterleak");
            string verdict = err > 0 ? "NOBUG" : sSmfOrphans >= 1 && would > 0 && hid == 0 ? "BROKEN" : sSmfOrphans == 0 && hid > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "skillmeterleak force (switch " + (on == true ? "on" : "off") + "): " + sSmfSimPick.FullName + ", StartSkillGain " + sSmfA.Guid + " then " + sSmfB.Guid
                + "; meters left orphaned " + sSmfOrphans + ", a meter is current " + sSmfCurrent + "; would " + would + ", hidden " + hid + ", kept " + kept + ", errors " + err + "; verdict: " + verdict;
            res["would_40612"] = would; res["hidden_40610"] = hid; res["errors_40613"] = err;
            return res;
        }

        static void SmfUndo()
        {
            if (sSmfSimPick != null && !sSmfSimPick.HasBeenDestroyed && sSmfSimPick.SkillManager != null)
                foreach (SkillNames g in sSmfAdded) sSmfSimPick.SkillManager.RemoveElement(g);
            sSmfAdded.Clear();
        }
    }
}
