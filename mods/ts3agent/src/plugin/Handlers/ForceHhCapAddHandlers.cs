using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // hhcapadd_force (repro hhcapadd-force, docs/3802): EA's Bind Ghost test (PhilosopherStone.BindGhost.Definition.Test) lets
    // a ghost into a household of 7 humans and 3 pets (10 in all: EA's cap), because it reads only the human count.
    //   {op: "setup"}   makes a household with EA's Household.Create: 6 humans (SimCreationSpec, never instantiated) and 3 cats
    //                   (GeneticsPet.MakeRandomPet, never instantiated), then moves one instantiated NPC Sim into it (EA's
    //                   RemoveSimKeepHousehold from its own household of 2+, Household.Add): 7 humans + 3 pets.
    //   {op: "trigger"} EA's BindGhost Definition.Test for that NPC (the target is not read by the test). Counters around it.
    //   {op: "read"}    "hhcapadd force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = test true over the cap
    //                   (would 36420 up); FIXED = test false (fixed 36421 up).
    //   {op: "undo"}    moves the NPC back to its household and removes and disposes the made household and descriptions.
    public static partial class Handlers
    {
        delegate bool HcfTestFn(Sim a, PhilosopherStone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback);
        static void RegisterForceHhCapAdd() { Dispatcher.Register("hhcapadd_force", ForceHhCapAdd); }

        static Household sHcfTmp, sHcfHome;
        static Sim sHcfNpc;
        static List<SimDescription> sHcfMade = new List<SimDescription>();
        static int[] sHcfBase, sHcfAfter;
        static bool sHcfAllowed;
        const int kHcfWould = 36420, kHcfFixed = 36421, kHcfErr = 36422;

        static int[] HcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhCapAdd(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HcfUndo();
                Sim npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                        && s.SimDescription.YoungAdultOrAbove && s.Household != null && !s.Household.IsSpecialHousehold && s.Household != Household.ActiveHousehold
                        && s.Household.AllSimDescriptions.Count >= 2) { npc = s; break; }
                if (npc == null) throw new McpException("hhcapadd_force: no NPC adult in a household of 2+ in the world");
                Household tmp = Household.Create();
                sHcfTmp = tmp;
                for (int i = 0; i < 6; i++)
                {
                    SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                    spec.Age = CASAgeGenderFlags.Adult;
                    spec.Normalize();
                    SimDescription d = spec.Instantiate();
                    if (d == null) throw new McpException("hhcapadd_force: SimCreationSpec.Instantiate gave null");
                    sHcfMade.Add(d); tmp.Add(d);
                }
                for (int i = 0; i < 3; i++)
                {
                    SimDescription p = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                    if (p == null) throw new McpException("hhcapadd_force: GeneticsPet.MakeRandomPet gave null (Pets not installed?)");
                    sHcfMade.Add(p); tmp.Add(p);
                }
                sHcfHome = npc.Household; sHcfNpc = npc;
                sHcfHome.RemoveSimKeepHousehold(npc.SimDescription);
                tmp.Add(npc.SimDescription);
                int humans, pets;
                tmp.GetNumberOfSimsAndPets(true, out humans, out pets);
                sHcfBase = (int[])HcfCounters().Clone(); sHcfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["npc"] = npc.FullName; r["humans"] = humans; r["pets"] = pets;
                return r;
            }
            if (op == "undo") { bool had = sHcfTmp != null; HcfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHcfTmp == null || sHcfBase == null) throw new McpException("hhcapadd_force: run op setup first");
            if (op == "trigger")
            {
                const BindingFlags np = BindingFlags.Public | BindingFlags.NonPublic;
                Type bind = typeof(PhilosopherStone).GetNestedType("BindGhost", np);
                object def = bind.GetField("Singleton", np | BindingFlags.Static).GetValue(null);
                MethodInfo test = def.GetType().GetMethod("Test", np | BindingFlags.Instance | BindingFlags.DeclaredOnly, null,
                    new Type[] { typeof(Sim), typeof(PhilosopherStone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                GreyedOutTooltipCallback tip = null;
                sHcfBase = (int[])HcfCounters().Clone();
                sHcfAllowed = ((HcfTestFn)Delegate.CreateDelegate(typeof(HcfTestFn), def, test))(sHcfNpc, null, false, ref tip);  // bind-ok: EA's concrete BindGhost Definition.Test (hooked: Invoke threw TargetException in the 12-22 load)
                sHcfAfter = (int[])HcfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["allowed"] = sHcfAllowed;
                return t;
            }
            if (op != "read") throw new McpException("hhcapadd_force: op setup|trigger|read|undo");
            if (sHcfAfter == null) throw new McpException("hhcapadd_force: run op trigger before read");
            int would = sHcfAfter[kHcfWould] - sHcfBase[kHcfWould], fixd = sHcfAfter[kHcfFixed] - sHcfBase[kHcfFixed], err = sHcfAfter[kHcfErr] - sHcfBase[kHcfErr];
            bool? on = ModOn("hhcapadd");
            string verdict = err > 0 ? "NOBUG" : sHcfAllowed && would > 0 && fixd == 0 ? "BROKEN" : !sHcfAllowed && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhcapadd force (switch " + (on == true ? "on" : "off") + "): Bind Ghost test for " + sHcfNpc.FullName
                + " in a household of 7 humans + 3 pets: allowed " + sHcfAllowed + "; over the cap let through " + would + ", refused " + fixd
                + ", errors " + err + "; verdict: " + verdict;
            res["would_36420"] = would; res["fixed_36421"] = fixd; res["errors_36422"] = err;
            return res;
        }

        static void HcfUndo()
        {
            try
            {
                if (sHcfNpc != null && sHcfHome != null && sHcfNpc.SimDescription != null && sHcfNpc.SimDescription.Household != sHcfHome)
                {
                    if (sHcfNpc.SimDescription.Household != null) sHcfNpc.SimDescription.Household.RemoveSimKeepHousehold(sHcfNpc.SimDescription);
                    sHcfHome.Add(sHcfNpc.SimDescription);
                }
                foreach (SimDescription d in sHcfMade)
                {
                    if (d == null) continue;
                    if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                    d.Dispose();
                }
                if (sHcfTmp != null && sHcfTmp.AllSimDescriptions.Count == 0) sHcfTmp.Dispose();
            }
            finally { sHcfMade.Clear(); sHcfTmp = null; sHcfHome = null; sHcfNpc = null; }
        }
    }
}
