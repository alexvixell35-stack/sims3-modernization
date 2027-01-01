using System.Collections.Generic;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of CarSeats.cs (docs/9300). Read-only, except for "newer", which takes back what it adds.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GroupcarseatsCheck(string what) { return CstCheck("groupcarseats", what, kCstSeats); }
        public static object GroupcarsecondCheck(string what) { return CstCheck("groupcarsecond", what, kCstSecond); }
        public static object VehrespecttripCheck(string what) { return CstCheck("vehrespecttrip", what, kCstTrip); }
        public static object GroupfollowbackCheck(string what) { return what == "newer" ? CstNewerCheck() : CstCheck("groupfollowback", what, kCstBack); }

        // would / fixed / errors are three slots in a row
        static object CstCheck(string sw, string what, int would)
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
            bool rows = CstRank(3, 2, true) > CstRank(1, 2, false) && CstRank(3, 2, false) > CstRank(3, 2, true) && CstRank(3, 0, false) > CstRank(1, 0, true)
                && CstIs(CstSplit(1, new int[] { 3, 0, -1 }, 3), 0, 0, -1) && CstIs(CstSplit(3, new int[] { 3, 0, -1 }, 3), -1, -1, -1) && CstIs(CstSplit(1, new int[] { 0, 0, 0, 0 }, 3), 0, 0, 0, -1)
                && CstIs(CstSplit(1, new int[] { -1, -1 }, 3), -1, 1) && CstIs(CstSplit(0, new int[] { 1, 0, -1 }, 3), 0, 0, 2)
                && CstLostStep(true, false, true, false, false, false, false, 0, 3) == 1 && CstLostStep(true, false, false, true, false, false, false, 2, 3) == 1 && CstLostStep(true, false, false, false, false, false, false, 0, 3) == 2
                && CstLostStep(true, true, true, true, false, false, false, 0, 3) == 2 && CstLostStep(true, false, true, false, false, true, false, 1, 3) == 0 && CstLostStep(true, false, true, false, false, false, true, 0, 3) == 0
                && CstLostStep(true, false, true, false, false, false, false, 3, 3) == 2 && CstLostStep(true, false, true, false, true, false, false, 0, 3) == 2 && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        // ---- groupfollowback newer: a lost rider with and without a newer order of the player ------------------------------

        sealed class CstSeen { public bool Queued, Waits, Free, Sent; }

        static InteractionInstance CstGo(Sim s) { return CstGo(s, 0f, InteractionFlags.UserDirected); }

        // With InteractionFlags.UserDirected: an order as the pie menu makes it (PieMenu.OnMenuItemSelect). Without: one of EA's own.
        static InteractionInstance CstGo(Sim s, float value, InteractionFlags flags)
        {
            GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);  // EA's test of the order reads the clicked place
            hit.mPoint = s.Position;
            hit.mId = s.LotCurrent != null ? s.LotCurrent.LotId : 0UL;
            InteractionObjectPair pair = new InteractionObjectPair(Terrain.GoHere.GetSingleton(s, s.Position), Terrain.Singleton);
            InteractionInstanceParameters p = new InteractionInstanceParameters(pair, s, new InteractionPriority(InteractionPriorityLevel.UserDirected, value), AutonomySearchType.None, flags, hit, null, false);
            Terrain.GoHere go = (Terrain.GoHere)pair.InteractionDefinition.CreateInstanceFromParameters(ref p);
            go.SetDestination(s.Position, false);
            go.Hit = hit;
            return go;
        }

        static bool CstHas(Sim s, InteractionInstance i)
        {
            if (i != null) foreach (InteractionInstance o in s.InteractionQueue.InteractionList) if (o == i) return true;
            return false;
        }

        // SIMULATED: the note of a trip that is over while its leader stays at the goal. The looks, the orders and the queue are the real ones.
        // kind: none; older = an order given before the trip; fright = after it, with the priority and flags of EA's CowardTraitRunAway (that one itself needs a coward);
        // meteor = after it, as EA makes ReactToMeteor (not autonomous, the level of the trip's order, he can click it away, without the flag of a click);
        // newer = the player's from the pie menu, after it; button = after it, the order of the home button, which has no such flag
        static CstSeen CstCase(Sim who, Sim leader, string kind)
        {
            CstSeen r = new CstSeen();
            InteractionInstance other = kind == "older" ? CstGo(who) : null;
            CstLost l = new CstLost();
            l.Who = who; l.Leader = leader; l.To = leader.LotCurrent;
            l.Sit = (GoHereWithSituation)FormatterServices.GetUninitializedObject(typeof(GoHereWithSituation));
            l.Trip = CstGo(leader);  // never queued, it only has the number of the trip's order
            l.Since = l.Trip.GroupId;
            if (kind == "fright") other = CstGo(who, 1f, InteractionFlags.Uncancellable);
            if (kind == "meteor") other = CstGo(who, 0f, InteractionFlags.None);
            if (kind == "button") other = Sims3.Gameplay.Core.GoHome.Singleton.CreateInstance(who.LotHome, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (kind == "newer") other = CstGo(who);
            sCstLost.Add(l);
            if (other != null)
            {
                r.Queued = who.InteractionQueue.Add(other) && CstHas(who, other);
                CstLook();
                r.Waits = sCstLost.Contains(l) && l.Order == null;
                who.InteractionQueue.RemoveInteractionByRef(other);
                l.Next = 0f;  // SIMULATED: five minutes later
            }
            r.Free = !CstBusy(who) && who.LotCurrent != l.To && leader.LotCurrent == l.To;
            CstLook();
            r.Sent = CstHas(who, l.Order);
            if (l.Order != null) who.InteractionQueue.RemoveInteractionByRef(l.Order);
            sCstLost.Clear();
            return r;
        }

        static object CstNewerCheck()
        {
            bool on = ShortcutOn("groupfollowback");
            string head = "groupfollowback newer (switch " + (on ? "on" : "off") + "): ";
            Sim who = null, leader = null;
            int seen = 0;
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            for (int round = 0; round < 2 && leader == null; round++)  // the household first
                foreach (Sim s in all)
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription == null || !s.SimDescription.ChildOrAbove || s.IsDying() || s.InteractionQueue == null || round == 0 != s.IsSelectable) continue;
                    seen++;
                    if (s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.InteractionQueue.Count > 2 || CstBusy(s) || !CstGo(s).Test()) continue;
                    foreach (Sim o in all)
                        if (o != null && o != s && !o.HasBeenDestroyed && o.InWorld && o.IsHuman && o.LotCurrent != null && !o.LotCurrent.IsWorldLot && o.LotCurrent != s.LotCurrent && o.LotCurrent != s.LotHome && !o.IsDying() && CstCome(s, o.LotCurrent).Test()) { who = s; leader = o; break; }
                    if (leader != null) break;
                }
            if (leader == null) return CstLine(head + "no Sim on a lot without an order, who may be told to go where he stands, and a second one on another lot EA lets him visit now, looked at " + seen + "; verdict: NO CASE");
            int[] c = PatchCounters();
            int would = c[kCstBack], err = c[kCstBack + 2];
            CstSeen none, older, fright, meteor, newer, button = null;
            List<CstLost> keep = new List<CstLost>(sCstLost);
            AlarmHandle alarm = sCstLook;
            sCstLost.Clear();
            sCstLook = AlarmHandle.kInvalidHandle;  // an empty list ends the alarm; that one belongs to the real riders
            try { none = CstCase(who, leader, "none"); older = CstCase(who, leader, "older"); fright = CstCase(who, leader, "fright"); meteor = CstCase(who, leader, "meteor"); newer = CstCase(who, leader, "newer");
                if (who.LotHome != null && Sims3.Gameplay.Core.GoHome.Singleton.CreateInstance(who.LotHome, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).Test()) button = CstCase(who, leader, "button"); }
            finally { sCstLost.Clear(); sCstLost.AddRange(keep); sCstLook = alarm; }
            would = c[kCstBack] - would; err = c[kCstBack + 2] - err;
            bool premise = older.Queued && fright.Queued && meteor.Queued && newer.Queued && none.Free && older.Free && fright.Free && meteor.Free && newer.Free && (button == null || button.Queued && button.Free) && err == 0;
            string line = head + CstName(who) + " lost the trip of " + CstName(leader) + ", who is at the goal; told to come: without another order " + none.Sent
                + ", after an older order " + older.Sent + " (waited for it " + older.Waits + "), after an order like EA's fright " + fright.Sent + " (waited for it " + fright.Waits + "), after one like EA's meteor " + meteor.Sent + " (waited for it " + meteor.Waits + "), after a newer order of the player "
                + newer.Sent + " (still looked after during it " + newer.Waits + "), after the home button " + (button == null ? "not tried, he is at home" : button.Sent + " (still looked after " + button.Waits + ")") + "; orders in his queue " + older.Queued + "/" + fright.Queued + "/" + meteor.Queued + "/" + newer.Queued + (button == null ? "" : "/" + button.Queued) + ", free at the last look "
                + none.Free + "/" + older.Free + "/" + fright.Free + "/" + meteor.Free + "/" + newer.Free + (button == null ? "" : "/" + button.Free) + ", would " + would + ", errors " + err;
            string verdict = !premise ? "NO CASE" : !on ? (would > 0 && !none.Sent ? "BROKEN" : "UNEXPECTED")
                : none.Sent && older.Waits && older.Sent && fright.Waits && fright.Sent && meteor.Waits && meteor.Sent ? (newer.Sent || newer.Waits || button != null && (button.Sent || button.Waits) ? "BROKEN" : "FIXED") : "UNEXPECTED";
            return CstLine(line + "; verdict: " + verdict);
        }

        static string CstLine(string line) { DiagLine(line); return line; }
    }
}
