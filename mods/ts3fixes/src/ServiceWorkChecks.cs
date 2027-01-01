using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of ServiceWork.cs (docs/9401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SvcbirthdayjobCheck(string what) { return SwkCheck("svcbirthdayjob", what, kSwkBirth); }
        public static object SitterbutlerCheck(string what) { return SwkCheck("sitterbutler", what, kSwkSitter); }
        public static object ServicereorderCheck(string what) { return SwkCheck("servicereorder", what, kSwkAgain); }
        public static object DeliveryretryCheck(string what) { return what == "quit" ? SwkQuitCheck() : SwkCheck("deliveryretry", what, kSwkRetry); }
        public static object ServicesenterCheck(string what) { return SwkCheck("servicesenter", what, kSwkEnter); }
        public static object MailreachnoteCheck(string what) { return what == "reasons" ? SwkReasonsCheck() : what.StartsWith("blocked") ? SwkBlockedCheck(what) : SwkCheck("mailreachnote", what, kSwkMail); }
        public static object MaidchecklazyCheck(string what) { return SwkCheck("maidchecklazy", what, kSwkMaid); }

        // DeliveryretryCheck quit: a note of today's second try, then our step at the end of a world. It may not be there in the next one.
        static string SwkQuitCheck()
        {
            string head = "deliveryretry quit result (switch " + (ShortcutOn("deliveryretry") ? "on" : "off") + "): ";
            if (!sSwkQuitIn) return head + "skipped: our step at the end of a world is not in";
            sSwkRetried["check"] = SimClock.ElapsedCalendarDays();
            int before = sSwkRetried.Count;
            SwkWorldQuit(null, null);
            bool left = sSwkRetried.ContainsKey("check");
            string line = head + "notes of a second try today before the world ends " + before + ", after it " + sSwkRetried.Count + "; verdict: " + (left ? "BROKEN" : "FIXED");
            DiagLine(line);
            return line;
        }

        // MailreachnoteCheck reasons: a Sim of the family stands in for the carrier and gets the exit reasons of each kind of failure, as they are at
        // the moment the fix asks, one after the other, with the family's own mailbox. Only a walk that failed may bring the note. All is put back in
        // the same moment. Which moment that is in a real run (EA takes RouteFailed away at the start of a second walk): MailreachnoteCheck blocked.
        static string SwkReasonsCheck()
        {
            string head = "mailreachnote reasons result (switch " + (ShortcutOn("mailreachnote") ? "on" : "off") + "): ";
            if (!ShortcutOn("mailreachnote")) return head + "skipped: no note at all with the switch off";
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.Sims.Count < 2) return head + "skipped: no family of two at home";
            Mailbox m = null;
            foreach (Mailbox x in h.LotHome.GetObjects<Mailbox>()) if (!x.InUse) m = x;
            if (m == null) return head + "skipped: no free mailbox on the family's lot";
            FieldInfo f = typeof(Sim).GetField("mExitReason", kSwkAll);
            if (f == null) return head + "skipped: Sim.mExitReason not found";
            Sim a = h.Sims[0], other = h.Sims[1];
            object had = f.GetValue(a);
            bool walk, used, called, busy, taken;
            try
            {
                f.SetValue(a, ExitReason.RouteFailed); walk = SwkNoWay(a, m);
                f.SetValue(a, ExitReason.ObjectInUse); used = SwkNoWay(a, m);
                f.SetValue(a, ExitReason.HigherPriorityNext); called = SwkNoWay(a, m);
                f.SetValue(a, ExitReason.RouteFailed);
                m.AddToUseList(other);
                try { taken = m.InUse; busy = SwkNoWay(a, m); }
                finally { m.RemoveFromUseList(other); }
            }
            finally { f.SetValue(a, had); }
            string line = head + "note after a failed walk " + walk + ", somebody was faster " + used + ", called away " + called + ", no way while somebody uses it (in use " + taken + ") " + busy
                + "; verdict: " + (!taken ? "SKIPPED (the mailbox was not in use)" : walk && !used && !called && !busy ? "FIXED" : "BROKEN");
            DiagLine(line);
            return line;
        }

        // MailreachnoteCheck blocked, blockedgo, blockedread, blockedend: EA's real PutMail by a Sim of our own. A copy of the family's fridge stands
        // on the mailbox's slot, he stands more than 5 m away and the ground at 5 m is free. Either the first walk fails, EA's second one works and
        // takes RouteFailed away again, or he comes close on the first and there is no second. The note must come once in both. The answer says which it was.
        class SwkPutDef : InteractionDefinition<Sim, Mailbox, Mailbox.PutMail>
        {
            protected override bool Test(Sim a, Mailbox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
        }

        static SimDescription sSwkMan;
        static GameObject sSwkWall;
        static Mailbox sSwkBox;
        static InteractionInstance sSwkPut;
        static int sSwkNotes, sSwkErrs;

        static string SwkBlockedCheck(string what)
        {
            string line = "mailreachnote " + what + " result (switch " + (ShortcutOn("mailreachnote") ? "on" : "off") + "): ";
            if (what == "blocked") line += SwkBlock();
            else if (what == "blockedgo") line += SwkBlockGo();
            else if (what == "blockedread") line += SwkBlockRead();
            else { SwkBlockEnd(); line += "fridge and carrier are gone"; }
            DiagLine(line);
            return line;
        }

        static void SwkBlockEnd()
        {
            if (sSwkWall != null && !sSwkWall.HasBeenDestroyed) sSwkWall.Destroy();
            if (sSwkMan != null)
            {
                if (sSwkMan.CreatedSim != null) sSwkMan.CreatedSim.Destroy();
                sSwkMan.Dispose(true, false, false);
            }
            sSwkWall = null; sSwkMan = null; sSwkBox = null; sSwkPut = null;
        }

        static float SwkFar(Sim a, Mailbox m) { return (a.Position - m.Position).Length(); }

        static string SwkBlock()
        {
            SwkBlockEnd();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return "skipped: no family at home";
            foreach (Mailbox x in h.LotHome.GetObjects<Mailbox>()) if (!x.InUse && x.GetDoors().Length == 1) sSwkBox = x;
            if (sSwkBox == null) return "skipped: no free mailbox with one door on the family's lot";
            Fridge f = null;
            foreach (Fridge x in h.LotHome.GetObjects<Fridge>()) if (x.InWorld) f = x;
            if (f == null) return "skipped: no fridge on the lot to copy";
            Vector3 at = Vector3.Empty;
            bool found = false;
            for (int i = 0; i < 200 && !found; i++)
            {
                at = h.LotHome.GetRandomPosition(false, true);
                float d = (at - sSwkBox.Position).Length();
                found = d > 9f && d < 25f;
            }
            if (!found) return "skipped: no place outside 9 to 25 m from the mailbox";
            sSwkWall = GlobalFunctions.CreateObjectOutOfWorld(f.GetResourceKey()) as GameObject;
            if (!(sSwkWall is Fridge)) return "skipped: the copy of the fridge is no fridge";
            sSwkWall.SetPosition(sSwkBox.GetPositionOfSlot(sSwkBox.GetDoors()[0].Slot));
            sSwkWall.SetForward(sSwkBox.ForwardVector);
            sSwkWall.AddToWorld();
            sSwkMan = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
            sSwkMan.FirstName = "Mail";
            sSwkMan.LastName = "Test";
            Household.NpcHousehold.Add(sSwkMan);
            Sim a = sSwkMan.Instantiate(at);
            return a == null ? "skipped: no Sim made" : "ready: a fridge on the mailbox's slot, a carrier " + SwkFar(a, sSwkBox).ToString("0.0") + " m away";
        }

        static bool SwkNear(Sim a)
        {
            return a.CreateRoute().PlanToPointRadialRange(sSwkBox, sSwkBox.Position, 5f, -1f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, sSwkBox.LotCurrent.LotId, new int[] { sSwkBox.RoomId }).Succeeded();
        }

        static string SwkBlockGo()
        {
            Sim a = sSwkMan == null ? null : sSwkMan.CreatedSim;
            if (a == null || a.HasBeenDestroyed || a.InteractionQueue == null) return "skipped: the carrier is not there";
            if (sSwkBox == null || sSwkBox.HasBeenDestroyed || sSwkWall == null || sSwkWall.HasBeenDestroyed) return "skipped: the mailbox or the fridge is not there";
            // Some places of a lot have no way to the mailbox at all (a fenced yard): another place then.
            bool ring = SwkNear(a);
            int moved = 0;
            for (int i = 0; i < 200 && !ring && moved < 30; i++)
            {
                Vector3 at = sSwkBox.LotCurrent.GetRandomPosition(false, true);
                float d = (at - sSwkBox.Position).Length();
                if (d <= 9f || d >= 25f) continue;
                moved++;
                a.SetPosition(at);
                ring = SwkNear(a);
            }
            float far = SwkFar(a, sSwkBox);
            bool slot = a.CreateRoute().PlanToSlot(sSwkBox, sSwkBox.GetDoors()[0].Slot).Succeeded();
            string say = "carrier " + far.ToString("0.0") + " m away (place " + (moved + 1) + "), way to the slot " + slot + ", way to 5 m " + ring + ", one of the player's " + a.IsSelectable;
            if (far <= 6f || slot || !ring || a.IsSelectable) return say + "; skipped: these do not fit";
            sSwkMailSeen = "";
            sSwkNotes = PatchCounters()[kSwkMail + 1];
            sSwkErrs = PatchCounters()[kSwkMail + 2];
            a.InteractionQueue.CancelAllInteractions();
            sSwkPut = new SwkPutDef().CreateInstance(sSwkBox, a, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false);
            return say + (a.InteractionQueue.Add(sSwkPut) ? "; started" : "; skipped: the order was not taken");
        }

        static string SwkBlockRead()
        {
            Sim a = sSwkMan == null ? null : sSwkMan.CreatedSim;
            if (a == null || a.HasBeenDestroyed || sSwkPut == null || sSwkBox == null) return "skipped: no carrier on his way";
            int notes = PatchCounters()[kSwkMail + 1] - sSwkNotes, errs = PatchCounters()[kSwkMail + 2] - sSwkErrs;
            string say = "carrier " + SwkFar(a, sSwkBox).ToString("0.0") + " m away, " + (sSwkMailSeen.Length == 0 ? "the failed delivery was not seen" : sSwkMailSeen) + ", notes shown " + notes + ", errors " + errs + "; ";
            if (a.InteractionQueue.HasInteraction(sSwkPut)) return say + "skipped: he is not done yet";
            if (!sSwkMailSeen.StartsWith(sSwkMan.SimDescriptionId + ":")) return say + "skipped: his delivery did not fail, or another carrier came between";
            say += sSwkMailSeen.EndsWith("True") ? "one walk, told by the exit reasons at the end; " : "two walks, told by what was noted before the second; ";
            return say + "verdict: " + (notes == 1 && errs == 0 ? "FIXED" : "BROKEN");
        }

        // would / fixed / errors are three slots in a row
        static object SwkCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = SwkStay(0.5f, 1, true, false) == 1 && SwkStay(0f, 1, true, false) == 2 && SwkStay(-3f, 1, true, true) == 1 && SwkStay(0f, 1, false, false) == 1 && SwkStay(-1f, 1, false, true) == 0 && SwkNeverCame("RouteToLot`2") && !SwkNeverCame("LeaveLot`1");
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
