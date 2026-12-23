using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros of ts3fixes missingkeyremove, emptylistguard and emptypickend / emptypickendhh (docs/929; repros
    // missingkeyremove-force, emptylistguard-force, emptypickend-force). Test set-up only. Each step takes
    // {op: "setup", who: "npc"|"hh"} (picks Sims and snapshots the counters), {op: "trigger"} (builds the bug state with EA's
    // objects and runs EA's method through reflection, so the ts3fixes hook on it runs), {op: "read"} ("line" =
    // "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + the counter deltas since setup).
    //   missingkeyremove_force: Relationship.RemoveRelationship on a pair of NPCs whose first Sim has no table in
    //     sAllRelationships (taken out for the call, put back after): EA's first indexer throws KeyNotFoundException and
    //     the second Sim keeps the stale entry (BROKEN); the guard removes it from the side that has a table (FIXED).
    //   emptylistguard_force: Telescope.GetReacionIndex with kReactionTypeChances = 20/20/20/20 for the call (a tuning
    //     under 100) and a seed whose roll is >= 80: EA's fallback returns 20, an index past the 4-entry jazz-name table
    //     (BROKEN); with the pad the index is 3 (FIXED). The method reads only the static table, so it runs on a bare
    //     Telescope instance; the shipped table is put back.
    //   emptypickend_force: GhostHunter.GhostHunterJob.GetRandomRoomWithHiddenGhost with mJigs present and empty, the job
    //     owned by an NPC (who npc) or a household Sim (who hh): EA throws ArgumentException "The list is empty." (BROKEN);
    //     the fix returns the method's own "no room" value 36863 (FIXED). The job is a bare instance carrying only what the
    //     method and the hook read (mJigs, Specification.mOccupation.OwnerDescription).
    public static partial class Handlers
    {
        delegate int FlfReactionFn(Sim s, int seed);
        delegate int FlfRoomFn();

        static void RegisterForceLeadfix()
        {
            Dispatcher.Register("missingkeyremove_force", ForceMissingKeyRemove);
            Dispatcher.Register("emptylistguard_force", ForceEmptyListGuard);
            Dispatcher.Register("emptypickend_force", ForceEmptyPickEnd);
        }

        static int[] sFlfC0;
        static SimDescription sFlfA, sFlfB;
        static string sFlfWho = "", sFlfFacts = "", sFlfVerdict = "";
        const BindingFlags kFlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FlfCounters(string step)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7630) throw new McpException(step + ": ts3fixes counters 7600-7630 missing (ts3fixes without docs/929 loaded?)");
            return c;
        }

        static bool FlfNpc(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.SimDescription != null && x.SimDescription.IsHuman && x.SimDescription.TeenOrAbove
                && x.Household != null && Household.ActiveHousehold != null && x.Household != Household.ActiveHousehold
                && !x.IsSelectable && x != PlumbBob.SelectedActor;
        }

        static bool FlfHh(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.SimDescription != null && x.SimDescription.IsHuman
                && x.Household != null && x.Household == Household.ActiveHousehold;
        }

        // picks n distinct Sims of the scope; throws when there are not enough (a setup failure fails the job)
        static List<Sim> FlfPick(string step, bool hh, int n)
        {
            List<Sim> got = new List<Sim>();
            foreach (Sim x in new List<Sim>(LotManager.Actors))
            {
                if (hh ? FlfHh(x) : FlfNpc(x)) got.Add(x);
                if (got.Count == n) return got;
            }
            throw new McpException(step + " setup: " + n + " " + (hh ? "household" : "NPC") + " Sim(s) needed in the world, found " + got.Count);
        }

        static Dictionary<string, object> FlfSetup(string step, Args a, int n)
        {
            RequireLive();
            int[] c = FlfCounters(step);
            bool hh = a.Str("who", "npc") == "hh";
            List<Sim> s = FlfPick(step, hh, n);
            sFlfA = s[0].SimDescription; sFlfB = n > 1 ? s[1].SimDescription : null;
            sFlfWho = hh ? "household" : "npc";
            sFlfC0 = (int[])c.Clone(); sFlfFacts = ""; sFlfVerdict = "";
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = sFlfA.FullName; r["who"] = sFlfWho;
            return r;
        }

        static Dictionary<string, object> FlfRead(string step, string sw, string extra, int would, int[] fixedSlots, int errors)
        {
            int[] c = FlfCounters(step);
            if (sFlfC0 == null) throw new McpException(step + " read: run setup and trigger first");
            int dW = c[would] - sFlfC0[would], dE = c[errors] - sFlfC0[errors], dF = 0;
            foreach (int k in fixedSlots) dF += c[k] - sFlfC0[k];
            bool on = ModOn(sw) == true;
            // NOBUG when nothing was triggered or the hook did not see the case (no counter moved)
            string verdict = sFlfVerdict.Length == 0 || dW + dF == 0 ? "NOBUG" : sFlfVerdict;
            string line = sw + " force (switch " + (on ? "on" : "off") + "): " + extra + (sFlfFacts.Length > 0 ? sFlfFacts : "not triggered")
                + ", counters would +" + dW + " fixed +" + dF + " errors +" + dE + "; verdict: " + verdict;
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["errors"] = dE;
            return r;
        }

        static string FlfThrown(Exception e)
        {
            Exception x = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            return x.GetType().Name + (x is ArgumentException ? " \"" + x.Message + "\"" : "");
        }

        static object ForceMissingKeyRemove(Args a)
        {
            const string step = "missingkeyremove_force";
            string op = a.Str("op", "read");
            if (op == "setup") return FlfSetup(step, a, 2);
            if (op == "trigger")
            {
                RequireLive();
                SimDescription da = sFlfA, db = sFlfB;
                if (da == null || db == null) throw new McpException(step + " trigger: run setup first");
                Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = Relationship.sAllRelationships;
                Relationship rel = Relationship.Get(da, db, true);
                Dictionary<SimDescription, Relationship> ta, tb;
                if (rel == null || all == null || !all.TryGetValue(da, out ta) || !all.TryGetValue(db, out tb) || !tb.ContainsKey(da))
                    throw new McpException(step + " trigger: the relationship of " + da.FullName + " and " + db.FullName + " could not be made");
                string outcome;
                all.Remove(da);  // the first Sim's table gone (as after its description left), no yield until it is put back
                try
                {
                    try { Relationship.RemoveRelationship(rel); outcome = "returned"; }
                    catch (Exception e) { outcome = "EA threw " + FlfThrown(e); }
                }
                finally { all[da] = ta; }
                bool stale = tb.ContainsKey(da);
                ta.Remove(db);  // test restore: the pair is gone on both sides either way
                tb.Remove(da);
                sFlfFacts = "RemoveRelationship(" + da.FullName + ", " + db.FullName + ") with the first table missing: " + outcome
                    + ", second Sim's entry " + (stale ? "left stale" : "removed");
                sFlfVerdict = stale ? "BROKEN" : "FIXED";
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sFlfFacts;
                return r;
            }
            return FlfRead(step, "missingkeyremove", "", 7608, new int[] { 7605, 7606, 7607 }, 7609);
        }

        static object ForceEmptyListGuard(Args a)
        {
            const string step = "emptylistguard_force";
            string op = a.Str("op", "read");
            if (op == "setup") return FlfSetup(step, a, 1);
            if (op == "trigger")
            {
                RequireLive();
                if (sFlfC0 == null) throw new McpException(step + " trigger: run setup first");
                FieldInfo fc = typeof(Telescope).GetField("kReactionTypeChances", kFlfAll);
                MethodInfo m = typeof(Telescope).GetMethod("GetReacionIndex", kFlfAll, null, new Type[] { typeof(Sim), typeof(int) }, null);
                if (fc == null || m == null) throw new McpException(step + " trigger: Telescope.kReactionTypeChances / GetReacionIndex not found");
                int seed = -1;
                for (int i = 0; i < 1000 && seed < 0; i++) if (new Random(i).Next(0, 100) >= 80) seed = i;
                if (seed < 0) throw new McpException(step + " trigger: no seed with a roll >= 80");
                object shipped = fc.GetValue(null);
                Telescope scope = (Telescope)FormatterServices.GetUninitializedObject(typeof(Telescope));
                GC.SuppressFinalize(scope);
                string outcome; int idx = -1;
                fc.SetValue(null, new int[] { 20, 20, 20, 20 });
                try
                {
                    try { idx = ((FlfReactionFn)Delegate.CreateDelegate(typeof(FlfReactionFn), scope, m))(null, seed); outcome = "index " + idx; }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    catch (Exception e) { outcome = "EA threw " + FlfThrown(e); }
                }
                finally { fc.SetValue(null, shipped); }
                bool bad = idx < 0 || idx >= Telescope.mReactionTypeJazzName.Length;
                sFlfFacts = "GetReacionIndex with chances 20/20/20/20, roll >= 80 (seed " + seed + "): " + outcome
                    + (bad ? " (outside the 4 reactions)" : " (a reaction)");
                sFlfVerdict = bad ? "BROKEN" : "FIXED";
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sFlfFacts;
                return r;
            }
            return FlfRead(step, "emptylistguard", "", 7617, new int[] { 7612, 7613, 7614, 7615, 7616 }, 7618);
        }

        static object ForceEmptyPickEnd(Args a)
        {
            const string step = "emptypickend_force";
            string op = a.Str("op", "read");
            if (op == "setup") return FlfSetup(step, a, 1);
            if (op == "trigger")
            {
                RequireLive();
                SimDescription owner = sFlfA;
                if (owner == null) throw new McpException(step + " trigger: run setup first");
                FieldInfo fJigs = typeof(GhostHunter.GhostHunterJob).GetField("mJigs", kFlfAll);
                FieldInfo fSpec = typeof(Job).GetField("Specification", kFlfAll);
                FieldInfo fOcc = typeof(JobCreationSpec).GetField("mOccupation", kFlfAll);
                MethodInfo m = typeof(GhostHunter.GhostHunterJob).GetMethod("GetRandomRoomWithHiddenGhost", kFlfAll, null, Type.EmptyTypes, null);
                if (fJigs == null || fSpec == null || fOcc == null || m == null) throw new McpException(step + " trigger: GhostHunterJob members not found");
                GhostHunter occ = (GhostHunter)FormatterServices.GetUninitializedObject(typeof(GhostHunter));
                JobCreationSpec spec = (JobCreationSpec)FormatterServices.GetUninitializedObject(typeof(JobCreationSpec));
                GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)FormatterServices.GetUninitializedObject(typeof(GhostHunter.GhostHunterJob));
                GC.SuppressFinalize(occ); GC.SuppressFinalize(spec); GC.SuppressFinalize(job);
                occ.OwnerDescription = owner;
                fOcc.SetValue(spec, occ);
                fSpec.SetValue(job, spec);
                fJigs.SetValue(job, new PairedListDictionary<int, List<IGameObject>>());
                string outcome; int room = int.MinValue;
                try { room = ((FlfRoomFn)Delegate.CreateDelegate(typeof(FlfRoomFn), job, m))(); outcome = "returned room " + room; }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { outcome = "EA threw " + FlfThrown(e); }
                sFlfFacts = "GetRandomRoomWithHiddenGhost with no jigs, owner " + owner.FullName + " (" + sFlfWho + "): " + outcome;
                sFlfVerdict = room == 36863 ? "FIXED" : "BROKEN";
                Dictionary<string, object> r = Util.Obj();
                r["facts"] = sFlfFacts;
                return r;
            }
            return FlfRead(step, "emptypickend", "hh " + (ModOn("emptypickendhh") == true ? "on" : "off") + ", ", 7621, new int[] { 7620 }, 7622);
        }
    }
}
