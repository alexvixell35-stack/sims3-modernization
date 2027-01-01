using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PartyRules.cs (docs/9502). Read-only, except InvitelateCheck count (plans a party and calls it off again).
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NpcpartycrashCheck(string what) { return PtyCheck("npcpartycrash", what, kPtyCrash); }
        public static object PartynexthostCheck(string what) { return PtyCheck("partynexthost", what, kPtyHost); }
        public static object SocialiteinviteCheck(string what) { return PtyCheck("socialiteinvite", what, kPtySocial); }
        public static object InvitelateCheck(string what) { return what == "count" ? PtyCountCheck() : PtyCheck("invitelate", what, kPtyLate); }
        public static object PoolpartylateCheck(string what) { return PtyCheck("poolpartylate", what, kPtyPool); }
        public static object PartyleavecancelCheck(string what) { return PtyCheck("partyleavecancel", what, kPtyLeave); }
        public static object FeastcancelCheck(string what) { return PtyCheck("feastcancel", what, kPtyFeast); }
        public static object SlumbervisitnullCheck(string what) { return PtyCheck("slumbervisitnull", what, kPtySlumber); }
        public static object GiftpilenodoorCheck(string what) { return PtyCheck("giftpilenodoor", what, kPtyGift); }
        public static object PromdatenullCheck(string what) { return PtyCheck("promdatenull", what, kPtyProm); }

        // invitelate count: a guest added to a planned party counts as one, also when another fix has counted him inside InviteNewSim.
        // The party is half a day away, so nobody is called and nobody sets out. All in one command; the party is called off at the end.
        static object PtyCountCheck()
        {
            string line = "invitelate count (switch " + (ShortcutOn("invitelate") ? "on" : "off") + "): ";
            try { line += PtyCountRun(); }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: UNKNOWN"; }
            DiagLine(line);
            return line;
        }

        static string PtyCountRun()
        {
            Sim host = PlumbBob.SelectedActor;
            if (host == null || host.LotHome == null) return "skipped, no selected Sim with a home; verdict: UNKNOWN";
            if (Party.GetPartyForSim(host) != null) return "skipped, " + host.FullName + " has a party planned already; verdict: UNKNOWN";
            List<SimDescription> who = new List<SimDescription>();
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            for (int i = 0; i < all.Length && who.Count < 4; i++)
                if (all[i].IsHuman && all[i].Household != host.Household && all[i].LotHome != null && !all[i].SimDescription.ChildOrBelow) who.Add(all[i].SimDescription);
            if (who.Count < 4) return "skipped, only " + who.Count + " of 4 guests found in town; verdict: UNKNOWN";

            FieldInfo latest = typeof(Party).GetField("sLatestPartyTime", kPtyAll);  // Party's constructor moves it
            object latestWas = latest == null ? null : latest.GetValue(null);
            FieldInfo other = typeof(Fixes).GetField("sPiTest", kPtyAll);  // partyinvite's own test flag, when that fix is in this build
            HouseParty p = null;
            try
            {
                List<SimDescription> first = new List<SimDescription>();
                first.Add(who[0]);
                p = new HouseParty(host.LotHome, host, first, OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 12f), false);
                List<SimDescription> list = (List<SimDescription>)sPtyList.GetValue(p);
                int listed = list.Count, start = Party.GetNumberOfInvitedGuests(host);

                // sPtyInner: what had been counted before invitelate looked. Without it a clash that never took place looks like a repaired one
                sPtyInner = -1;
                p.InviteNewSim(who[1]);
                int alone = Party.GetNumberOfInvitedGuests(host) - start, aloneInner = sPtyInner;

                // the other fix itself, and a stand-in that counts at the same place
                int real = -1, realInner = -1;
                if (other != null)
                {
                    int was = Party.GetNumberOfInvitedGuests(host);
                    other.SetValue(null, true);
                    sPtyInner = -1;
                    try { p.InviteNewSim(who[2]); }
                    finally { other.SetValue(null, false); }
                    real = Party.GetNumberOfInvitedGuests(host) - was;
                    realInner = sPtyInner;
                }
                int from = Party.GetNumberOfInvitedGuests(host);
                sPtyTestCounts = true;
                sPtyInner = -1;
                try { p.InviteNewSim(who[3]); }
                finally { sPtyTestCounts = false; }
                int counted = Party.GetNumberOfInvitedGuests(host) - from, countedInner = sPtyInner;

                string otherName = "partyinvite";  // a switch of #2241, asked for only when that fix is in this build
                bool otherOn = other != null && ShortcutOn(otherName);
                int added = list.Count - listed, want = other == null ? 2 : 3;
                string why = start != 1 ? "the party counts " + start + " guests at the start, not 1"
                    : added != want ? "only " + added + " of " + want + " guests were put on the list"
                    : aloneInner != 0 ? "the lone guest was counted " + aloneInner + " times before invitelate looked, not 0"
                    : countedInner != 1 ? "the stand-in counted " + countedInner + " guests, not 1"
                    : other != null && !otherOn ? "partyinvite is in this build but switched off"
                    : other != null && realInner != 1 && real != 2 ? "partyinvite counted " + realInner + " guests itself, not 1"
                    : null;
                bool one = counted == 1 && (other == null || real == 1);
                string v = why != null ? "UNKNOWN (" + why + ")" : alone == 1 && one ? "FIXED" : alone == 0 && one || counted == 2 || real == 2 ? "BROKEN" : "WRONG";
                return "party of " + host.FullName + " with " + start + " guest planned, " + added + " of " + want + " more put on the list; one more guest counts as " + alone
                    + ", when a stand-in has counted him first as " + counted + ", with partyinvite as "
                    + (other == null ? "(not in this build)" : real + " (switch " + (otherOn ? "on" : "off") + ", it counted " + realInner + " itself)")
                    + "; most guests allowed " + Party.GetMaxNumberOfGuestsAllowed() + "; verdict: " + v;
            }
            finally
            {
                if (p != null) p.Exit();
                if (latest != null) latest.SetValue(null, latestWas);
            }
        }

        // would / fixed / errors are three slots in a row
        static object PtyCheck(string sw, string what, int would)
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
            bool rows = PtyStopped(false, 3, 2, 10) && !PtyStopped(true, 3, 2, 10) && !PtyStopped(false, 0, 2, 10) && !PtyStopped(false, 3, 10, 10)
                && PtyTooSoon(false, 20.5f, 20, 5L, 9L) && PtyTooSoon(true, 1f, 20, 5L, 9L) && !PtyTooSoon(false, 19f, 20, 5L, 9L) && !PtyTooSoon(false, 20.5f, 20, 9L, 9L);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
