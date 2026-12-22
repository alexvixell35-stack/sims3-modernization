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

        static List<SimDescription> sHpfPets = new List<SimDescription>();
        static SimDescription sHpfHuman;
        static string sHpfReason;
        static bool sHpfValid;
        static int[] sHpfBase, sHpfAfter;
        const int kHpfWould = 36470, kHpfFixed = 36471, kHpfErr = 36472;

        static int[] HpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhPetMsg(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HpfUndo();
                Sims3.Gameplay.Actors.Sim me = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
                sHpfHuman = me != null ? me.SimDescription : null;
                if (sHpfHuman == null || !sHpfHuman.IsHuman || sHpfHuman.IsPregnant) throw new McpException("hhpetmsg_force: need a selected human Sim, not pregnant");
                for (int i = 0; i < 7; i++)
                {
                    SimDescription p = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat);
                    if (p == null) throw new McpException("hhpetmsg_force: GeneticsPet.MakeRandomPet gave null (Pets not installed?)");
                    sHpfPets.Add(p);
                }
                sHpfBase = (int[])HpfCounters().Clone(); sHpfAfter = null;
                Dictionary<string, object> r = Util.Obj(); r["pets"] = sHpfPets.Count; return r;
            }
            if (op == "undo") { bool had = sHpfPets.Count > 0; HpfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHpfHuman == null || sHpfBase == null) throw new McpException("hhpetmsg_force: run op setup first");
            if (op == "trigger")
            {
                List<ISimDescription> all = new List<ISimDescription>();
                all.Add(sHpfHuman);
                foreach (SimDescription p in sHpfPets) all.Add(p);
                sHpfBase = (int[])HpfCounters().Clone();
                sHpfValid = Household.IsValidHousehold(all, out sHpfReason);
                sHpfAfter = (int[])HpfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["valid"] = sHpfValid; t["reason"] = sHpfReason; return t;
            }
            if (op != "read") throw new McpException("hhpetmsg_force: op setup|trigger|read|undo");
            if (sHpfAfter == null) throw new McpException("hhpetmsg_force: run op trigger before read");
            int would = sHpfAfter[kHpfWould] - sHpfBase[kHpfWould], fixd = sHpfAfter[kHpfFixed] - sHpfBase[kHpfFixed], err = sHpfAfter[kHpfErr] - sHpfBase[kHpfErr];
            bool? on = ModOn("hhpetmsg");
            string plain = Localization.LocalizeString("Ui/Caption/MovingDialog:TooManyPets");
            string preg = Localization.LocalizeString("Ui/Caption/MovingDialog:TooManyPets_Pregnant");
            string which = sHpfReason == plain ? "TooManyPets" : sHpfReason == preg ? "TooManyPets_Pregnant" : "other";
            string verdict = err > 0 || sHpfValid ? "NOBUG" : which == "TooManyPets_Pregnant" && would > 0 && fixd == 0 ? "BROKEN" : which == "TooManyPets" && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhpetmsg force (switch " + (on == true ? "on" : "off") + "): moving check for 1 human + 7 pets, no pregnancy: valid " + sHpfValid + ", text "
                + which + "; pregnancy text kept " + would + ", corrected " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36470"] = would; res["fixed_36471"] = fixd; res["errors_36472"] = err;
            return res;
        }

        static void HpfUndo()
        {
            try { foreach (SimDescription p in sHpfPets) if (p != null && p.Household == null) p.Dispose(); }
            finally { sHpfPets.Clear(); sHpfHuman = null; }
        }
    }
}
