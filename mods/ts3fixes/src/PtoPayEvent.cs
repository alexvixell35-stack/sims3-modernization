using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ptopayevent (tuning kPtoPayEvent, ON by default, restores EA intent; docs/2812).
    //
    // [verified, decompiled Sims3.Gameplay.Careers.Occupation] PayOwnerSim(amount, type) pays the household and sends
    // GotPaidEvent(Sim, amount, type) when the owner has a household (the ActiveCareer and SkillBasedCareer overrides call
    // it first). PayPto (paid vacation and sick days) and RetirementAlarmCallback (the pension) call PayOwnerSim and then
    // send the same GotPaidEvent again themselves. Every other pay path sends it once. The "earn N simoleons" wish and
    // challenge listeners add GotPaidEvent.Amount for every pay type, so those two pays count twice.
    // Fix: while PayPto or RetirementAlarmCallback runs, the one PayOwnerSim call they make for this occupation and this
    // pay type pays the household as EA does but does not send its event; EA's own event right after it is the single
    // one left. With no household EA's PayOwnerSim does nothing and the explicit event is the only one; that case is
    // untouched. Money is unchanged either way. All Sims (an EA bug fix; the pays are household pays by design).
    //
    // Counters: [30220] would (a doubled pay event with the runtime switch off), [30221] fixed (the inner event
    // dropped), [30222] errors, [30223] spare. Check: Fixes.PtoPayEventCheck.
    public static partial class Fixes
    {
        const int kPpeWould = 30220, kPpeFixed = 30221, kPpeErrors = 30222;

        // the one PayOwnerSim call PayPto / RetirementAlarmCallback is about to make (EA's sim thread only)
        static Occupation sPpeOcc;
        static GotPaidEvent.PayType sPpeType;

        static void ApplyPtoPayEvent()
        {
            if (!ShortcutOn("ptopayevent")) return;
            Patch(typeof(Occupation), "PayOwnerSim", typeof(PpeHook), "PayHook", "PayOrig");
            Patch(typeof(Occupation), "PayPto", typeof(PpeHook), "PtoHook", "PtoOrig");
            Patch(typeof(Occupation), "RetirementAlarmCallback", typeof(PpeHook), "PensionHook", "PensionOrig");
        }

        // Pure (also used by the check): does the inner event go? It is dropped only for the marked call, when EA's
        // explicit event follows and the switch is on.
        internal static bool PpeSendInner(bool marked, bool hasHousehold, bool on)
        {
            return !(marked && hasHousehold && on);
        }

        public class PpeHook
        {
            public void PayHook(int amount, GotPaidEvent.PayType payType)
            {
                try
                {
                    Occupation o = (Occupation)(object)this;
                    bool marked = sPpeOcc != null && ReferenceEquals(sPpeOcc, o) && payType == sPpeType;
                    if (marked)
                    {
                        sPpeOcc = null;  // one call only
                        SimDescription d = o.OwnerDescription;
                        bool hh = d != null && d.Household != null;
                        int[] c = PatchCounters();
                        if (hh && !PpeSendInner(true, true, ShortcutOn("ptopayevent")))
                        {
                            d.ModifyFunds(amount);  // EA's PayOwnerSim body without its GotPaidEvent
                            c[kPpeFixed]++;
                            return;
                        }
                        if (hh) c[kPpeWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPpeErrors]++; }
                PayOrig(amount, payType);
            }
            public void PayOrig(int amount, GotPaidEvent.PayType payType) { } // receives Occupation.PayOwnerSim's original body

            public void PtoHook()
            {
                Occupation prev = sPpeOcc;
                GotPaidEvent.PayType prevType = sPpeType;
                sPpeOcc = (Occupation)(object)this;
                sPpeType = GotPaidEvent.PayType.kCareerVacationPay;
                try { PtoOrig(); }
                finally { sPpeOcc = prev; sPpeType = prevType; }
            }
            public void PtoOrig() { } // receives Occupation.PayPto's original body

            public void PensionHook()
            {
                Occupation prev = sPpeOcc;
                GotPaidEvent.PayType prevType = sPpeType;
                sPpeOcc = (Occupation)(object)this;
                sPpeType = GotPaidEvent.PayType.kCareerRetirementPay;
                try { PensionOrig(); }
                finally { sPpeOcc = prev; sPpeType = prevType; }
            }
            public void PensionOrig() { } // receives Occupation.RetirementAlarmCallback's original body
        }

        // ptopayevent harness check (docs/2812). Read-only.
        //   run     the rule rows; result  one line "ptopayevent result (switch on|off): would 30220=, fixed 30221=,
        //   errors 30222=" (also to ts3native.log for the queue's logRequire)
        public static object PtoPayEventCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("ptopayevent");
            string counters = "would 30220=" + c[kPpeWould] + ", fixed 30221=" + c[kPpeFixed] + ", errors 30222=" + c[kPpeErrors];
            if (what == "result")
            {
                string line = "ptopayevent result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "ptopayevent <run|result>";
            bool rows = PpeSendInner(false, true, true) && PpeSendInner(true, false, true) && PpeSendInner(true, true, false) && !PpeSendInner(true, true, true);
            return "ptopayevent check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
