using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of GenFix1214.cs (docs/2053), each a synchronous call into EA's own code with the counters taken around it.
    // {op: "trigger"} builds the case and calls EA; {op: "read"} returns "<sw> force (switch off|on): <facts>; verdict:
    // BROKEN|FIXED|NOBUG" plus the call's counter deltas. The repro flips each hh twin with its switch.
    // bodyhairmom_force: Genetics.MakeDescendant calls InheritBodyHairstyle(baby, mom) and then, because its second test is
    //   true whenever mom's branch ran, InheritBodyHairstyle(baby, dad). The step makes that pair of calls on a fresh baby
    //   description, with the two parents' GeneticBodyhairStyleKeys swapped for marked keys (instance 0x1111 mom, 0x2222 dad)
    //   for the call and put back. BROKEN = the baby ends with dad's keys; FIXED = mom's.
    // magicairoccult_force: a non-pregnant, non-occult woman gets a fresh Pregnancy (EA's public constructor, never started)
    //   with mChanceOfRandomOccultMutation = 1 as her Pregnancy for one Genetics.MakeBaby call with a non-occult man, then it
    //   is set back. EA never reads that chance for a human baby (BROKEN = no occult); the fix rolls it (FIXED = an occult).
    //   The baby description stays in the parents' genealogy for the session (the harness does not save).
    public static partial class Handlers
    {
        static void RegisterForceGenFix1214()
        {
            Dispatcher.Register("bodyhairmom_force", ForceBodyHairMom);
            Dispatcher.Register("magicairoccult_force", ForceMagicAirOccult);
        }

        const int kGffLast = 23649;
        static int[] sGffBase, sGffAfter;
        static string sGffWhich, sGffFacts;
        static bool sGffBroken, sGffFixed;

        static int[] GffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGffLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A young-adult-or-older human of a normal household, no occult (an occult parent can pass one on), not pregnant.
        static SimDescription GffParent(bool female, string why)
        {
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsPreviousTravelerHousehold || h.SimDescriptions == null) continue;
                foreach (SimDescription sd in h.SimDescriptions)
                {
                    if (sd == null || !sd.IsHuman || !sd.YoungAdultOrAbove || sd.IsFemale != female || sd.IsGhost || sd.Pregnancy != null) continue;
                    if (sd.OccultManager == null || sd.OccultManager.CurrentOccultTypes != OccultTypes.None) continue;
                    if (sd.GeneticBodyhairStyleKeys == null) continue;
                    return sd;
                }
            }
            throw new McpException(why + ": no " + (female ? "woman" : "man") + " (young adult or older, human, no occult, not pregnant) in any household");
        }

        static Dictionary<string, object> GffRead(string sw, string which, int would, int fix, int err)
        {
            if (sGffWhich != which || sGffAfter == null) throw new McpException(sw + "_force: run op trigger first");
            int dw = sGffAfter[would] - sGffBase[would], df = sGffAfter[fix] - sGffBase[fix], de = sGffAfter[err] - sGffBase[err];
            bool? on = ModOn(sw);
            string verdict = de > 0 ? "NOBUG" : dw > 0 && df == 0 && sGffBroken ? "BROKEN" : df > 0 && dw == 0 && sGffFixed ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sGffFacts + "; would " + dw + ", fixed " + df + ", errors " + de + "; verdict: " + verdict;
            res["would_" + would] = dw; res["fixed_" + fix] = df; res["errors_" + err] = de;
            return res;
        }

        static ResourceKey[] GffMarked(ResourceKey[] like, ulong inst)
        {
            ResourceKey[] k = new ResourceKey[like.Length];
            for (int i = 0; i < k.Length; i++) k[i] = new ResourceKey(inst, 0x034AEECBu, 0u);
            return k;
        }

        static object ForceBodyHairMom(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return GffRead("bodyhairmom", "body", 23640, 23641, 23642);
            if (op != "trigger") throw new McpException("bodyhairmom_force: op trigger|read");
            SimDescription mom = GffParent(true, "bodyhairmom_force"), dad = GffParent(false, "bodyhairmom_force");
            SimDescription baby = new SimDescription();  // fresh, never added to a household; not female, so EA copies body hair
            if (baby.IsFemale || baby.GeneticBodyhairStyleKeys == null || baby.GeneticBodyhairStyleKeys.Length == 0)
                throw new McpException("bodyhairmom_force: the fresh baby description reads female or has no body hair key array");
            ResourceKey[] momOld = mom.GeneticBodyhairStyleKeys, dadOld = dad.GeneticBodyhairStyleKeys;
            bool first, second;
            try
            {
                mom.GeneticBodyhairStyleKeys = GffMarked(baby.GeneticBodyhairStyleKeys, 0x1111);
                dad.GeneticBodyhairStyleKeys = GffMarked(baby.GeneticBodyhairStyleKeys, 0x2222);
                sGffBase = (int[])GffCounters().Clone();
                first = Genetics.InheritBodyHairstyle(baby, mom);   // MakeDescendant's mom branch
                second = Genetics.InheritBodyHairstyle(baby, dad);  // its second test is true once mom's branch ran
                sGffAfter = (int[])GffCounters().Clone();
            }
            finally { mom.GeneticBodyhairStyleKeys = momOld; dad.GeneticBodyhairStyleKeys = dadOld; }
            ulong got = baby.GeneticBodyhairStyleKeys[0].InstanceId;
            sGffWhich = "body";
            sGffBroken = got == 0x2222; sGffFixed = got == 0x1111;
            sGffFacts = "InheritBodyHairstyle(baby, mom) = " + first + " then (baby, dad) = " + second + ", baby key 0x" + got.ToString("X") + " (mom 0x1111, dad 0x2222)";
            Dictionary<string, object> r = Util.Obj();
            r["key"] = "0x" + got.ToString("X"); r["mom"] = mom.FullName; r["dad"] = dad.FullName;
            return r;
        }

        static object ForceMagicAirOccult(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "read") return GffRead("magicairoccult", "occult", 23643, 23644, 23645);
            if (op != "trigger") throw new McpException("magicairoccult_force: op trigger|read");
            List<OccultTypes> allowed = Pregnancy.GetAllowedOccultsForRandomOccultMutation();
            if (allowed == null || allowed.Count == 0) throw new McpException("magicairoccult_force: EA's random occult mutation list is empty here (no occult EP), the fix cannot add one");
            FieldInfo chance = typeof(Pregnancy).GetField("mChanceOfRandomOccultMutation", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (chance == null || chance.FieldType != typeof(float)) throw new McpException("magicairoccult_force: Pregnancy.mChanceOfRandomOccultMutation not found");
            SimDescription mom = GffParent(true, "magicairoccult_force"), dad = GffParent(false, "magicairoccult_force");
            Pregnancy p = new Pregnancy();
            chance.SetValue(p, 1f);
            SimDescription baby = null;
            // EA's allowed list keeps OccultTypes.None (kOccultsDisallowedForRandomOccultBaby leaves it out), so the fix's
            // ChooseARandomOccultMutation can draw None and touch no counter (p1221c on arm: would 0, fixed 0, occult None),
            // and m1221a's on arm counted fixed 1 with the baby still None (an occult EA's CanAdd refuses for a newborn).
            // Up to 8 births: stop at the first baby with an occult, or when the would / errors counter moves (off arm).
            // "fixed without occult" counts births where the fixed counter rose but the baby has no occult (must stay 0 since the
            // fix counts an AddOccultType refusal as refused, 23649).
            int births = 0, hollow = 0;
            try
            {
                mom.Pregnancy = p;
                sGffBase = (int[])GffCounters().Clone();
                for (births = 1; births <= 8; births++)
                {
                    int fx0 = GffCounters()[23644];
                    baby = Genetics.MakeBaby(dad, mom, CASAgeGenderFlags.Male, 0f, new Random(1221 + births), false);
                    sGffAfter = (int[])GffCounters().Clone();
                    bool occ = baby != null && baby.OccultManager != null && baby.OccultManager.CurrentOccultTypes != OccultTypes.None;
                    if (!occ && sGffAfter[23644] != fx0) hollow++;
                    if (occ || sGffAfter[23643] != sGffBase[23643] || sGffAfter[23645] != sGffBase[23645]) break;
                }
                if (births > 8) births = 8;
            }
            finally { mom.Pregnancy = null; }
            if (baby == null || baby.OccultManager == null) throw new McpException("magicairoccult_force: Genetics.MakeBaby made no baby");
            OccultTypes got = baby.OccultManager.CurrentOccultTypes;
            sGffWhich = "occult";
            sGffBroken = got == OccultTypes.None; sGffFixed = got != OccultTypes.None;
            sGffFacts = "Genetics.MakeBaby with the mother's mutation chance 1 (" + allowed.Count + " occults allowed), births " + births + ", fixed without occult " + hollow + ", refused " + (sGffAfter[23649] - sGffBase[23649]) + ", last baby occult " + got;
            Dictionary<string, object> r = Util.Obj();
            r["occult"] = got.ToString(); r["mom"] = mom.FullName; r["dad"] = dad.FullName;
            return r;
        }
    }
}
