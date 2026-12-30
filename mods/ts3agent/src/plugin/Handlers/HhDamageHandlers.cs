using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // TEST ONLY (docs/handoff/hhcleanup-keep-1229.md): makes the household damage that the cleanup fix must repair at load.
    // ts3agent is the harness package and is in no release. Refuses every loaded save except the harness base save and our
    // own Repro-hhcleanup-keep- copies, because it damages households, the played one included.
    public static partial class Handlers
    {
        static readonly BindingFlags kHidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        // count_sim {sim}: read only. Lists naming the Sim, distinct descriptions of its id, Sim objects in the world.
        static object CountSim(Args a)
        {
            RequireLive();
            string want = a.Str("sim", "");
            List<SimDescription> seen = new List<SimDescription>();
            int lists = 0, bodies = 0;
            foreach (Household hh in Household.sHouseholdList)
            {
                if (hh == null) continue;
                bool listed = false;
                foreach (SimDescription s in hh.AllSimDescriptions)
                {
                    if (s == null || Util.Id(s.SimDescriptionId).ToString() != want) continue;
                    listed = true;
                    if (!seen.Contains(s)) seen.Add(s);
                }
                if (listed) lists++;
            }
            foreach (Sims3.Gameplay.Actors.Sim sim in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
                if (sim.SimDescription != null && Util.Id(sim.SimDescription.SimDescriptionId).ToString() == want) bodies++;
            Dictionary<string, object> r = Util.Obj();
            r["lists"] = lists;
            r["descriptions"] = seen.Count;
            r["bodies"] = bodies;
            return r;
        }

        // damage_households {}: replies the ids the check needs
        static object DamageHouseholds(Args a)
        {
            RequireLive();
            string save = null;
            using (LoadSaveFileInfo info = LoadSaveManager.GetCurrentSaveGameInfo()) if (info != null) save = info.ID;
            string file = save == null ? "" : save.Substring(save.LastIndexOfAny(new char[] { '\\', '/' }) + 1);
            if (!file.StartsWith("Baseline-SV", StringComparison.OrdinalIgnoreCase) && !file.StartsWith("Repro-hhcleanup-keep-", StringComparison.OrdinalIgnoreCase))
                throw new McpException("refused: '" + file + "' is not a harness test save");

            Household played = Household.ActiveHousehold;
            if (played == null || played.AllSimDescriptions.Count < 2) throw new McpException("needs a played household of 2+");
            List<Household> normal = new List<Household>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h != played && !h.IsSpecialHousehold && !h.IsPreviousTravelerHousehold && h.AllSimDescriptions.Count > 0) normal.Add(h);
            // the largest takes the shared Sim: it beats the played household by size unless the played record is used
            normal.Sort(delegate (Household x, Household y)
            {
                int c = y.AllSimDescriptions.Count.CompareTo(x.AllSimDescriptions.Count);
                return c != 0 ? c : x.HouseholdId.CompareTo(y.HouseholdId);
            });
            if (normal.Count < 4) throw new McpException("needs 4 other households with Sims, found " + normal.Count);
            Household both = normal[0], dup = normal[1], nul = normal[2], old = normal[3];

            // no Proxy: a household built like Household.Create minus Simulator.AddObject, holding the Sims of `old`
            ConstructorInfo ctor = typeof(Household).GetConstructor(kHidden, null, new Type[] { typeof(bool) }, null);
            FieldInfo idField = typeof(Household).GetField("mHouseholdId", kHidden);
            FieldInfo counter = typeof(Household).GetField("sHouseholdIdCounter", kHidden);
            if (ctor == null || idField == null || counter == null) throw new McpException("Household internals not found");
            Household bare = (Household)ctor.Invoke(new object[] { true });
            ulong next = (ulong)counter.GetValue(null);
            idField.SetValue(bare, next);
            counter.SetValue(null, next + 1);
            if (!Household.sHouseholdList.Contains(bare)) Household.sHouseholdList.Add(bare);
            bare.Name = "hhkeep-noproxy";

            Household empty = Household.Create();
            empty.Name = "hhkeep-empty";

            SimDescription shared = played.AllSimDescriptions[0], stray = played.AllSimDescriptions[1];
            Dictionary<string, object> d = Util.Obj();
            d["played"] = Util.Id(played.HouseholdId);
            d["both"] = Util.Id(both.HouseholdId);
            d["shared_sim"] = Util.Id(shared.SimDescriptionId);
            d["stray_sim"] = Util.Id(stray.SimDescriptionId);
            d["dup"] = Util.Id(dup.HouseholdId);
            d["null"] = Util.Id(nul.HouseholdId);
            d["noproxy_old"] = Util.Id(old.HouseholdId);
            d["noproxy"] = Util.Id(bare.HouseholdId);
            d["empty"] = Util.Id(empty.HouseholdId);

            both.AllSimDescriptions.Add(shared);
            stray.OnHouseholdChanged(both, true);           // listed in the played household only, points elsewhere
            dup.AllSimDescriptions.Add(dup.AllSimDescriptions[0]);
            nul.AllSimDescriptions.Add(null);
            foreach (SimDescription s in new List<SimDescription>(old.AllSimDescriptions))
            {
                old.AllSimDescriptions.Remove(s);
                bare.AllSimDescriptions.Add(s);
                s.OnHouseholdChanged(bare, true);
            }
            bare.AllSimDescriptions.Add(bare.AllSimDescriptions[0]);   // no Proxy and a duplicate entry
            if (old.LotHome != null) old.MoveOut();
            Simulator.DestroyObject(old.ObjectId);
            Household.sHouseholdList.Remove(old);
            if (bare.Proxy != null) throw new McpException("the bare household has a Proxy");
            return d;
        }
    }
}
