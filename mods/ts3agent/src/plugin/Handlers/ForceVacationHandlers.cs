using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // vacation_force (repro vacation-force, docs/210): the adults of the active household go on EA's free vacation and come back (vacexport,
    // vacimportfix), or the trip is cut off while they are away (vacexitreturn). The trip itself is driven by ts3fixes' VacationCheck.
    //   {"op":"teen"}   a teen in the household: EA starts no trip without one
    //   {"op":"give"}   an opportunity and two promised wishes for each adult, and a note of what they have
    //   {"op":"clean"}  what NRaas Overwatch does after a load: the travel export of a Sim who is not in the world is thrown away
    //   {"op":"check","what":"vacexport|vacimportfix|vacexitreturn"}   what is left of it: "<switch> force (switch on|off): ...; verdict: BROKEN|FIXED"
    public static partial class Handlers
    {
        const BindingFlags kVf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void VfAdd(ActiveNodeBase n);
        static readonly Dictionary<ulong, List<string>> sVfHad = new Dictionary<ulong, List<string>>();

        static void RegisterForceVacation() { Dispatcher.Register("vacation_force", VacationForce); }

        static object VacationForce(Args a)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            if (h == null || Sim.ActiveActor == null) throw new McpException("vacation_force: needs an active household");
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op"), what = a.Str("what", ""), text = "";
            if (op == "teen")
            {
                Sims3.Gameplay.Situations.ParentsLeavingTownSituation.kChanceForReturningEarly = 0f;  // EA's 10 percent would end a trip under test
                foreach (SimDescription d in h.SimDescriptions) if (d.Teen && d.CreatedSim != null) { r["line"] = "teen: there is one"; return r; }
                SimDescription t = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                t.FirstName = "Test"; t.LastName = h.Name;
                t.AgingEnabled = false;  // the trip ends when the teen grows up
                h.Add(t);
                r["line"] = "teen: made, in the world " + (t.Instantiate(Sim.ActiveActor.Position) != null);
                return r;
            }
            if (op == "clean")
            {
                int cleaned = 0;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d.CreatedSim != null) continue;
                    d.DnPExportData = null;
                    if (d.OpportunityHistory != null) Array.Clear(d.OpportunityHistory.GetCurrentOpportunities(), 0, d.OpportunityHistory.GetCurrentOpportunities().Length);
                    cleaned++;
                }
                if (cleaned == 0) throw new McpException("vacation_force: nobody of the household is away");
                r["line"] = "clean: " + cleaned + " Sims";
                return r;
            }
            if (op != "give" && (op != "check" || what != "vacexport" && what != "vacimportfix" && what != "vacexitreturn")) throw new McpException("vacation_force: op teen, give, clean or check (what: vacexport, vacimportfix, vacexitreturn)");
            bool gone = false, lost = false;
            int adults = 0;
            foreach (SimDescription d in new List<SimDescription>(h.SimDescriptions))
            {
                if (!d.YoungAdultOrAbove || !d.IsHuman) continue;
                Sim s = d.CreatedSim;
                if (op == "give")
                {
                    if (s == null) throw new McpException("vacation_force: an adult is not in the world");
                    VfGive(s);
                    sVfHad[d.SimDescriptionId] = VfHas(s);
                    text += (++adults > 1 ? "; " : "") + "adult " + adults + " has " + string.Join(", ", VfHas(s).ToArray());
                    continue;
                }
                List<string> had, now = VfHas(s), left = new List<string>();
                if (!sVfHad.TryGetValue(d.SimDescriptionId, out had)) continue;
                foreach (string x in had) if (!now.Remove(x)) left.Add(x);
                if (s == null) gone = true; else if (left.Count > 0) lost = true;
                text += (++adults > 1 ? "; " : "") + "adult " + adults + " had " + had.Count + " wishes and opportunities, "
                    + (s == null ? "is not in the world any more" : left.Count == 0 ? "all kept" : "lost " + string.Join(", ", left.ToArray()));
            }
            if (adults == 0) throw new McpException("vacation_force: no adult" + (op == "check" ? " that was given anything" : ""));
            if (op == "give") { r["line"] = "give: " + text; return r; }
            bool bug = gone || what != "vacexitreturn" && lost;
            r["line"] = what + " force (switch " + (ModOn(what) == true ? "on" : "off") + "): " + (what != "vacexitreturn" ? "back from the vacation: " : "the trip was cut off: ") + text + "; verdict: " + (bug ? "BROKEN" : "FIXED");
            return r;
        }

        static List<string> VfHas(Sim s)
        {
            List<string> l = new List<string>();
            if (s == null) return l;
            if (s.OpportunityManager != null) foreach (Opportunity o in s.OpportunityManager.List) l.Add("opportunity " + o.Guid);
            ActiveDreamNode[] p = s.DreamsAndPromisesManager == null ? null : s.DreamsAndPromisesManager.GetPromisedNodes();
            for (int i = 0; p != null && i < p.Length; i++) if (p[i] != null) l.Add((i == 0 ? "lifetime wish " : "wish ") + p[i].Name);
            return l;
        }

        // The first opportunity EA accepts for the Sim, and two wishes without a subject, promised.
        static void VfGive(Sim s)
        {
            if (s.DreamsAndPromisesManager == null) s.OnBecameSelectable();
            OpportunityManager om = s.OpportunityManager;
            if (om != null && om.Count == 0)
                foreach (Opportunity o in new List<Opportunity>(((Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("sDictionary", kVf).GetValue(null)).Values))
                {
                    Opportunity added = null;
                    bool ok = false;
                    try { ok = om.AddOpportunityNow(o.Guid, null, null, null, false, out added); } catch (Exception) { }
                    if (ok) break;
                }
            DreamsAndPromisesManager m = s.DreamsAndPromisesManager;
            if (m == null) return;
            VfAdd add = (VfAdd)Delegate.CreateDelegate(typeof(VfAdd), m, typeof(DreamsAndPromisesManager).GetMethod("AddActiveNode", kVf, null, new Type[] { typeof(ActiveNodeBase) }, null)); // bind-ok: EA's method, swapped or not
            int made = 0;
            foreach (object o in ((IDictionary)typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kVf).GetValue(null)).Values)
            {
                DreamTree t = o as DreamTree;
                if (t == null || t.Root == null) continue;
                foreach (DreamNodeInstanceBase b in t.Root.Children)
                {
                    DreamNodeInstance i = b as DreamNodeInstance;
                    if (i == null || !i.IsVisible || i.SubjectType != DreamNodePrimitive.InputSubjectType.None) continue;
                    ActiveDreamNode n = i.CreateNode(s, null, false) as ActiveDreamNode;
                    if (n == null || n.IsMajorWish) continue;
                    add(n);
                    m.PromiseDream(n, false);
                    if (++made >= 2) return;
                    break;
                }
            }
        }
    }
}
