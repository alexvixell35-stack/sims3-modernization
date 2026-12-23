using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // hhpetmsg_force (repro hhpetmsg-force, docs/3807): EA's moving check Household.IsValidHousehold for 1 human and 7 pets (no
    // pregnancy): the text should be TooManyPets, EA gives TooManyPets_Pregnant.
    //   {op: "setup"}   the selected Sim's description plus 7 cat descriptions (GeneticsPet.MakeRandomPet, in no household,
    //                   never instantiated).
    //   {op: "trigger"} EA's IsValidHousehold on those 8, counters around it.
    //   {op: "read"}    "hhpetmsg force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = the pregnancy text
    //                   (would 36470 up); FIXED = the plain pets text (fixed 36471 up).
    //   {op: "undo"}    disposes the 7 made descriptions.
    public static partial class Handlers
    {
        static void RegisterForceHhPetMsg() { Dispatcher.Register("hhpetmsg_force", ForceHhPetMsg); }

        static List<SimDescription> sHpfwPets = new List<SimDescription>();
        static SimDescription sHpfwHuman;
        static string sHpfwReason;
        static bool sHpfwValid;
        static int[] sHpfwBase, sHpfwAfter;
        const int kHpfwWould = 36470, kHpfwFixed = 36471, kHpfwErr = 36472;

        static int[] HpfwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHpfwErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhPetMsg(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HpfwUndo();
                Sims3.Gameplay.Actors.Sim me = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
                sHpfwHuman = me != null ? me.SimDescription : null;
                if (sHpfwHuman == null || !sHpfwHuman.IsHuman || sHpfwHuman.IsPregnant) throw new McpException("hhpetmsg_force: need a selected human Sim, not pregnant");
                for (int i = 0; i < 7; i++)
                {
                    SimDescription p = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat);
                    if (p == null) throw new McpException("hhpetmsg_force: GeneticsPet.MakeRandomPet gave null (Pets not installed?)");
                    sHpfwPets.Add(p);
                }
                sHpfwBase = (int[])HpfwCounters().Clone(); sHpfwAfter = null;
                Dictionary<string, object> r = Util.Obj(); r["pets"] = sHpfwPets.Count; return r;
            }
            if (op == "undo") { bool had = sHpfwPets.Count > 0; HpfwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHpfwHuman == null || sHpfwBase == null) throw new McpException("hhpetmsg_force: run op setup first");
            if (op == "trigger")
            {
                List<ISimDescription> all = new List<ISimDescription>();
                all.Add(sHpfwHuman);
                foreach (SimDescription p in sHpfwPets) all.Add(p);
                sHpfwBase = (int[])HpfwCounters().Clone();
                sHpfwValid = Household.IsValidHousehold(all, out sHpfwReason);
                sHpfwAfter = (int[])HpfwCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["valid"] = sHpfwValid; t["reason"] = sHpfwReason; return t;
            }
            if (op != "read") throw new McpException("hhpetmsg_force: op setup|trigger|read|undo");
            if (sHpfwAfter == null) throw new McpException("hhpetmsg_force: run op trigger before read");
            int would = sHpfwAfter[kHpfwWould] - sHpfwBase[kHpfwWould], fixd = sHpfwAfter[kHpfwFixed] - sHpfwBase[kHpfwFixed], err = sHpfwAfter[kHpfwErr] - sHpfwBase[kHpfwErr];
            bool? on = ModOn("hhpetmsg");
            string plain = Localization.LocalizeString("Ui/Caption/MovingDialog:TooManyPets");
            string preg = Localization.LocalizeString("Ui/Caption/MovingDialog:TooManyPets_Pregnant");
            string which = sHpfwReason == plain ? "TooManyPets" : sHpfwReason == preg ? "TooManyPets_Pregnant" : "other";
            string verdict = err > 0 || sHpfwValid ? "NOBUG" : which == "TooManyPets_Pregnant" && would > 0 && fixd == 0 ? "BROKEN" : which == "TooManyPets" && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhpetmsg force (switch " + (on == true ? "on" : "off") + "): moving check for 1 human + 7 pets, no pregnancy: valid " + sHpfwValid + ", text "
                + which + "; pregnancy text kept " + would + ", corrected " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36470"] = would; res["fixed_36471"] = fixd; res["errors_36472"] = err;
            return res;
        }

        static void HpfwUndo()
        {
            try { foreach (SimDescription p in sHpfwPets) if (p != null && p.Household == null) p.Dispose(); }
            finally { sHpfwPets.Clear(); sHpfwHuman = null; }
        }
    }
}
