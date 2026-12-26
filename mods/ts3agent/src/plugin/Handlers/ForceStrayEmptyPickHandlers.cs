using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // strayemptypick_force (docs/5600 forced repro): {op: "trigger"|"read"}.
    //   trigger: the bad state, then EA's own pick. Every free stray (one stray cat made with EA's StrayCatCreator when the
    //            pools are empty) gets liking -60 with every member of the active household, so EA's GetStrayForLot on the
    //            home lot sorts them all into the low list; 40 calls (through a delegate: Invoke on a swapped method throws
    //            TargetException) then each throw on the 75 % failed low roll with the switch off. Likings are put back,
    //            relationships made for the call removed and the made cat disposed afterwards. Nothing is sent to the lot.
    //   read:    "strayemptypick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //            BROKEN = EA threw and would went up; FIXED = no throw, fixed went up.
    public static partial class Handlers
    {
        static void RegisterForceStrayEmptyPick() { Dispatcher.Register("strayemptypick_force", ForceStrayEmptyPick); }

        delegate SimDescription SepfStrayFn(Lot lot, out float visitLength);
        static int[] sSepfBase, sSepfAfter;
        static string sSepfFacts;
        static int sSepfThrows = -1, sSepfNulls, sSepfPicks;

        static int[] SepfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 47202) throw new McpException("ts3fixes counters missing or too short (need slot 47202)");
            return c;
        }

        static object ForceStrayEmptyPick(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Household hh = Household.ActiveHousehold;
                Lot home = hh != null ? hh.LotHome : null;
                if (home == null || home.Household == null) throw new McpException("strayemptypick_force: no active household with a home lot");
                MethodInfo m = typeof(StrayPets).GetMethod("GetStrayForLot", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new Type[] { typeof(Lot), typeof(float).MakeByRefType() }, null);
                if (m == null) throw new McpException("strayemptypick_force: StrayPets.GetStrayForLot not found");
                SepfStrayFn pick = (SepfStrayFn)Delegate.CreateDelegate(typeof(SepfStrayFn), m);  // bind-ok: static method, no target
                List<SimDescription> free = StrayPets.GetStrayPets(true);
                SimDescription made = null;
                if (free == null || free.Count == 0)
                {
                    made = new StrayCatCreator().CreatePet();
                    if (made == null) throw new McpException("strayemptypick_force: the stray pools are empty and EA's StrayCatCreator made no cat (Pets not installed?)");
                    if (!PetPoolManager.AddPet(PetPoolType.StrayCat, made)) { made.Dispose(true, false, true); throw new McpException("strayemptypick_force: EA's pool refused a new stray cat"); }
                    free = StrayPets.GetStrayPets(true);
                }
                List<Relationship> madeRel = new List<Relationship>();
                List<KeyValuePair<Relationship, float>> oldLiking = new List<KeyValuePair<Relationship, float>>();
                int[] c = SepfCounters();
                try
                {
                    if (free == null || free.Count == 0) throw new McpException("strayemptypick_force: no free stray");
                    foreach (SimDescription stray in free)
                        foreach (SimDescription member in home.Household.SimDescriptions)
                        {
                            if (member == null || member == stray) continue;
                            Relationship r = Relationship.Get(stray, member, false);
                            if (r == null) { r = Relationship.Get(stray, member, true); if (r == null) continue; madeRel.Add(r); }
                            else oldLiking.Add(new KeyValuePair<Relationship, float>(r, r.LTR.Liking));
                            r.LTR.SetLiking(-60f);
                        }
                    sSepfBase = (int[])c.Clone();
                    sSepfThrows = 0; sSepfNulls = 0; sSepfPicks = 0;
                    for (int i = 0; i < 40; i++)
                    {
                        float visit;
                        try { if (pick(home, out visit) == null) sSepfNulls++; else sSepfPicks++; }
                        catch (ArgumentException) { sSepfThrows++; }
                    }
                    sSepfAfter = (int[])c.Clone();
                }
                finally
                {
                    foreach (KeyValuePair<Relationship, float> kv in oldLiking) kv.Key.LTR.SetLiking(kv.Value);
                    foreach (Relationship r in madeRel) Relationship.RemoveRelationship(r);
                    if (made != null)
                    {
                        PetPoolManager.RemovePet(PetPoolType.StrayCat, made);
                        if (made.Household != null) made.Household.Remove(made);
                        made.Dispose(true, false, true);
                    }
                }
                sSepfFacts = "40 GetStrayForLot calls on " + home.Name + " with " + free.Count + " free strays all at liking -60"
                    + (made != null ? " (one stray cat made for the call)" : "") + ": " + sSepfThrows + " threw, " + sSepfNulls + " no visit, " + sSepfPicks + " picked";
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "strayemptypick force trigger: " + sSepfFacts;
                return r0;
            }
            if (op != "read") throw new McpException("strayemptypick_force: op trigger|read");
            if (sSepfThrows < 0 || sSepfAfter == null) throw new McpException("strayemptypick_force: run op trigger first");
            int would = sSepfAfter[47201] - sSepfBase[47201], fix = sSepfAfter[47200] - sSepfBase[47200], err = sSepfAfter[47202] - sSepfBase[47202];
            bool? on = ModOn("strayemptypick");
            string verdict = err > 0 ? "NOBUG" : sSepfThrows > 0 && would > 0 && fix == 0 ? "BROKEN" : on == true && sSepfThrows == 0 && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "strayemptypick force (switch " + (on == true ? "on" : "off") + "): " + sSepfFacts
                + "; deltas would 47201=" + would + ", fixed 47200=" + fix + ", errors 47202=" + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fix; res["errors"] = err; res["verdict"] = verdict;
            sSepfThrows = -1;
            return res;
        }
    }
}
