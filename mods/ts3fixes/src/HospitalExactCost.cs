using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // hospitalexactcost (tuning kHospitalExactCost, default off; docs/2105). EA bug fix, every Sim.
    //
    // Hospital+GetTherapy / +GetAllergyShot / +GetFluShot [verified, decompiled]: their Tests grey the interaction out only
    // when FamilyFunds < cost ("Can't afford"), but InRabbitHole charges only when FamilyFunds > cost. A Sim with exactly the
    // cost is let in, then after the stage gets EA's "not enough Simoleons" notice and UnpaidBills += cost instead of paying.
    // (Hospital+GetMedicalAdvice is consistent: its Test and its charge both use >; not touched.)
    // Fix: the hook runs the same steps as EA's InRabbitHole (therapy's confirm dialog, stage, commodity updates, the
    // stage-complete effect: end the midlife crisis / AllergyShot / Vaccinate) with the charge rule of the Tests:
    // funds >= cost pay. Every other case is EA's: less than the cost is billed with EA's notice, the future world is free.
    // Swaps only when the switch is on at load; switch off at run time: EA's own body, and an exact-cost Sim EA billed counts
    // would [16108] (UnpaidBills rose by the cost, funds still equal it).
    // Counters: [10059] exact-cost Sims charged instead of billed, [10060] finished runs (on), [10061] errors (EA body ran),
    // [10062] billed (funds below the cost), [16108] would (switch off: EA billed an exact-cost Sim). Check: HospitalExactCostCheck; self-check tools/selftest/hospitalexactcost.
    public static partial class Fixes
    {
        const int kHecTherapy = 0, kHecAllergy = 1, kHecFlu = 2;
        static readonly string[] sHecNames = { "GetTherapy", "GetAllergyShot", "GetFluShot" };
        static readonly string[] sHecCostFields = { "kCostOfTherapy", "kCostOfAllergyShot", "kCostOfFluShot" };
        static readonly FieldInfo[] sHecCost = new FieldInfo[3];

        static void ApplyHospitalExactCost()
        {
            if (!Instantiator.kHospitalExactCost) return;
            for (int i = 0; i < 3; i++)
            {
                Type t = typeof(Hospital).GetNestedType(sHecNames[i], BindingFlags.Public | BindingFlags.NonPublic);
                sHecCost[i] = t != null ? t.GetField(sHecCostFields[i], BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                if (sHecCost[i] == null) { AppliedLog().Add("hospitalexactcost: Hospital." + sHecNames[i] + "." + sHecCostFields[i] + " not found, not patched"); return; }
            }
            Patch(typeof(Hospital).GetNestedType("GetTherapy", BindingFlags.NonPublic), "InRabbitHole", typeof(HecHook), "TherapyHook", "TherapyOrig");
            Patch(typeof(Hospital).GetNestedType("GetAllergyShot", BindingFlags.NonPublic), "InRabbitHole", typeof(HecHook), "AllergyHook", "AllergyOrig");
            Patch(typeof(Hospital).GetNestedType("GetFluShot", BindingFlags.NonPublic), "InRabbitHole", typeof(HecHook), "FluHook", "FluOrig");
        }

        // Harness check (repro hospitalexactcost-check): the pure charge decision for a Sim with exactly the cost.
        public static object HospitalExactCostCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "hospitalexactcost: charged 10059=" + c[10059] + ", runs 10060=" + c[10060] + ", errors 10061=" + c[10061] + ", billed 10062=" + c[10062] + ", would 16108=" + c[16108];
            if (what == "result") return counters;
            if (what != "run") return "hospitalexactcost <run|result>";
            bool on = ShortcutOn("hospitalexactcost");
            int exact = HospitalExactCostCore.Decide(on, 200, 200, false), below = HospitalExactCostCore.Decide(on, 199, 200, false);
            bool ok = exact == HospitalExactCostCore.kCharge && below == HospitalExactCostCore.kBill;
            return "hospitalexactcost check (switch " + (on ? "on" : "off") + "): funds == cost -> " + (exact == HospitalExactCostCore.kCharge ? "charged" : "billed")
                + ", funds < cost -> " + (below == HospitalExactCostCore.kBill ? "billed (EA)" : "changed") + "; verdict: " + (ok ? "FIXED" : "BROKEN") + "; " + counters;
        }

        // EA's InRabbitHole steps with the Tests' charge rule. Returns null when the hook must fall back to EA's body.
        static bool? HecRun(object self, int kind)
        {
            Interaction<Sim, Hospital> ii;
            Sim actor;
            int cost;
            try
            {
                ii = (Interaction<Sim, Hospital>)self;
                actor = ii.Actor;
                cost = (int)sHecCost[kind].GetValue(null);
                if (actor == null) return null;
            }
            catch (Exception) { PatchCounters()[10061]++; return null; }
            if (kind == kHecTherapy)
            {
                const string k = "Gameplay/Objects/RabbitHoles/Hospital/GetTherapy:";
                if (!TwoButtonDialog.Show(Localization.LocalizeString(k + "TherapyDialogTitle"), Localization.LocalizeString(k + "TherapyDialogAccept"), Localization.LocalizeString(k + "TherapyDialogCancel"))) return false;
            }
            ii.StartStages();
            ii.BeginCommodityUpdates();
            bool flag = ii.DoLoop(ExitReason.Default);
            if (actor.HasExitReason(ExitReason.StageComplete))
            {
                int funds = actor.FamilyFunds;
                int d = HospitalExactCostCore.Decide(true, funds, cost, GameUtils.IsFutureWorld());
                if (d == HospitalExactCostCore.kCharge)
                {
                    actor.ModifyFunds(-cost);
                    if (funds == cost) PatchCounters()[10059]++;
                }
                else if (d == HospitalExactCostCore.kBill)
                {
                    PatchCounters()[10062]++;
                    if (kind == kHecTherapy)
                    {
                        string title = Localization.LocalizeString("Gameplay/Objects/RabbitHoles/Hospital/GetTherapy:UnpaidBills", actor);
                        StyledNotification.Show(new StyledNotification.Format(title, ii.Target.ObjectId, actor.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
                    }
                    else actor.ShowTNSIfSelectable(kind == kHecAllergy ? TNSNames.NotEnoughSimoleanssForAllergyShotTNS : TNSNames.NotEnoughSimoleanssForFluShotTNS);
                    actor.UnpaidBills += cost;
                }
                if (kind == kHecTherapy) { if (actor.SimDescription.MidlifeCrisisManager != null) actor.SimDescription.MidlifeCrisisManager.ForceEndCrisis(false); }
                else if (actor.SimDescription.HealthManager != null)
                {
                    if (kind == kHecAllergy) actor.SimDescription.HealthManager.AllergyShot();
                    else actor.SimDescription.HealthManager.Vaccinate();
                }
                PatchCounters()[10060]++;
            }
            else flag = false;
            ii.EndCommodityUpdates(flag);
            return flag;
        }

        // Off path (read-only): EA's body ran; it billed an exact-cost Sim when UnpaidBills rose by the cost while the funds
        // still equal the cost. pre = { UnpaidBills before, cost } or null.
        static int[] HecPre(object self, int kind)
        {
            try
            {
                Sim actor = ((Interaction<Sim, Hospital>)self).Actor;
                return actor == null ? null : new int[] { actor.UnpaidBills, (int)sHecCost[kind].GetValue(null) };
            }
            catch (Exception) { PatchCounters()[10061]++; return null; }
        }

        static void HecPost(object self, int[] pre)
        {
            if (pre == null) return;
            try
            {
                Sim actor = ((Interaction<Sim, Hospital>)self).Actor;
                if (actor != null && actor.UnpaidBills - pre[0] == pre[1] && actor.FamilyFunds == pre[1]) PatchCounters()[16108]++;
            }
            catch (Exception) { PatchCounters()[10061]++; }
        }

        public class HecHook
        {
            public bool TherapyHook()
            {
                if (ShortcutOn("hospitalexactcost"))
                {
                    bool? r = HecRun((object)this, kHecTherapy);
                    return r.HasValue ? r.Value : TherapyOrig();
                }
                int[] pre = HecPre((object)this, kHecTherapy);
                bool res = TherapyOrig();
                HecPost((object)this, pre);
                return res;
            }
            public bool TherapyOrig() { return false; } // receives Hospital+GetTherapy.InRabbitHole's original body
            public bool AllergyHook()
            {
                if (ShortcutOn("hospitalexactcost"))
                {
                    bool? r = HecRun((object)this, kHecAllergy);
                    return r.HasValue ? r.Value : AllergyOrig();
                }
                int[] pre = HecPre((object)this, kHecAllergy);
                bool res = AllergyOrig();
                HecPost((object)this, pre);
                return res;
            }
            public bool AllergyOrig() { return false; } // receives Hospital+GetAllergyShot.InRabbitHole's original body
            public bool FluHook()
            {
                if (ShortcutOn("hospitalexactcost"))
                {
                    bool? r = HecRun((object)this, kHecFlu);
                    return r.HasValue ? r.Value : FluOrig();
                }
                int[] pre = HecPre((object)this, kHecFlu);
                bool res = FluOrig();
                HecPost((object)this, pre);
                return res;
            }
            public bool FluOrig() { return false; } // receives Hospital+GetFluShot.InRabbitHole's original body
        }
    }
}
