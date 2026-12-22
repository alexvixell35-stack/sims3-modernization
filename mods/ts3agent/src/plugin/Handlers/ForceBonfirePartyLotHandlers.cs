using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // bonfirepartylot_force (repro bonfirepartylot-force, docs/5402): a bonfire party away from the host's home sends the
    // Sims at the host's HOME home when the bonfire is missing or out (EA's BonfireParty uses Host.LotHome), not the guests
    // on the party lot.
    //   {op: "setup"}   picks a townie (a human teen or older of another household, with a home) who already stands on a
    //                   community lot: that lot is the party lot. None there: an idle townie is teleported to the farthest
    //                   community lot. Autonomy off either way (cleanup: autonomy on).
    //   {op: "ready"}   {ready: the townie is on the party lot}, plus what it is doing; a dropped teleport is queued again.
    //                   Poll it after setup (12-22: a teleport behind a busy townie's running interaction took over 30 s).
    //   {op: "trigger"} builds a bare BonfireParty (no constructor: no guests, alarms or invitations) with Host = the active
    //                   Sim (at home) and the party lot = "far", and runs its NoBonfireReaction (the "no bonfire, guests
    //                   leave" path). Counters taken around the call. The townie's queue is read for a go-home interaction.
    //   {op: "read"}    line "bonfirepartylot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = the townie on the party lot not sent home (would 46020 up); FIXED = sent (fixed 46021, sent 46023 up).
    public static partial class Handlers
    {
        delegate void BflNoneFn();
        static void RegisterForceBonfirePartyLot() { Dispatcher.Register("bonfirepartylot_force", ForceBonfirePartyLot); }

        static Sim sBflGuest;
        static Lot sBflLot;
        static int[] sBflBase, sBflAfter;
        static bool sBflQueued;
        const int kBflWouldA = 46020, kBflFixedA = 46021, kBflErrA = 46022, kBflSentA = 46023;

        static int[] BflCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBflSentA + 1) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool BflGoingHome(Sim s)
        {
            if (s == null || s.InteractionQueue == null) return false;
            foreach (Sims3.Gameplay.Interactions.InteractionInstance ii in s.InteractionQueue.InteractionList)
                if (ii != null && ii.GetType().Name.IndexOf("GoHome", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static object ForceBonfirePartyLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim me = Util.ActiveSim();
                Sim pick = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.Household == null || s.IsSelectable
                        || s.Household == Sims3.Gameplay.CAS.Household.ActiveHousehold || s.LotHome == null || s.Service != null || s.InteractionQueue == null) continue;
                    Lot l = s.LotCurrent;
                    if (l != null && l.IsCommunityLot && !l.IsWorldLot && l != me.LotHome) { pick = s; if (s.IsStandingIdle) break; }
                    else if (spare == null || (!spare.IsStandingIdle && s.IsStandingIdle)) spare = s;
                }
                bool there = pick != null;
                if (!there) pick = spare;
                if (pick == null) throw new McpException("bonfirepartylot_force: no townie with a home instantiated");
                Lot far = there ? pick.LotCurrent : FarLot(me);
                if (far == null) throw new McpException("bonfirepartylot_force: no community lot in this world");
                sBflGuest = pick; sBflLot = far; sBflAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["guest"] = pick.FullName; r["far"] = far.Name;
                r["sims"] = SetupSimsAt(new List<Sim> { pick }, far, there ? pick.Position : far.GetCenterPosition(), !there, true, true, false);
                return r;
            }
            if (sBflGuest == null) throw new McpException("bonfirepartylot_force: run op setup first");
            if (op == "ready")
            {
                bool on = sBflGuest.LotCurrent == sBflLot;
                Dictionary<string, object> q = Util.Obj();
                q["ready"] = on; q["guest"] = sBflGuest.FullName; q["lot"] = sBflGuest.LotCurrent == null ? "none" : sBflGuest.LotCurrent.Name;
                Sims3.Gameplay.Interactions.InteractionInstance head = sBflGuest.InteractionQueue.GetHeadInteraction();
                q["doing"] = head == null ? "none" : head.GetType().Name;
                if (!on && sBflGuest.InteractionQueue.IsInteractionQueueEmpty()) q["again"] = SetupSimsAt(new List<Sim> { sBflGuest }, sBflLot, sBflLot.GetCenterPosition(), true, true, true, false);
                return q;
            }
            if (op == "trigger")
            {
                Sim me = Util.ActiveSim();
                if (sBflGuest.LotCurrent != sBflLot) throw new McpException("bonfirepartylot_force: the townie is not on the party lot yet (poll op ready after setup)");
                if (me.LotHome == null || me.LotHome == sBflLot) throw new McpException("bonfirepartylot_force: the active Sim needs a home lot other than the party lot");
                sBflGuest.InteractionQueue.CancelAllInteractions();
                BonfireParty p = (BonfireParty)FormatterServices.GetUninitializedObject(typeof(BonfireParty));
                p.Host = me;
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo lf = typeof(Sims3.Gameplay.Autonomy.RootSituation).GetField("mLot", all);
                MethodInfo none = typeof(BonfireParty).GetMethod("NoBonfireReaction", all, null, Type.EmptyTypes, null);
                if (lf == null || none == null) throw new McpException("bonfirepartylot_force: RootSituation.mLot / NoBonfireReaction not found");
                lf.SetValue(p, sBflLot);
                sBflBase = (int[])BflCounters().Clone();
                ((BflNoneFn)Delegate.CreateDelegate(typeof(BflNoneFn), p, none))();  // bind-ok: EA's concrete private NoBonfireReaction (hooked: Invoke throws TargetException)
                sBflAfter = (int[])BflCounters().Clone();
                sBflQueued = BflGoingHome(sBflGuest);
                Dictionary<string, object> t = Util.Obj();
                t["guest_going_home"] = sBflQueued;
                return t;
            }
            if (op == "read")
            {
                if (sBflAfter == null) throw new McpException("bonfirepartylot_force: run op trigger before read");
                int would = sBflAfter[kBflWouldA] - sBflBase[kBflWouldA], fixd = sBflAfter[kBflFixedA] - sBflBase[kBflFixedA],
                    err = sBflAfter[kBflErrA] - sBflBase[kBflErrA], sent = sBflAfter[kBflSentA] - sBflBase[kBflSentA];
                bool? on = ModOn("bonfirepartylot");
                string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sent == 0 ? "BROKEN" : fixd > 0 && sent > 0 && would == 0 ? "FIXED" : "NOBUG";
                Dictionary<string, object> res = Util.Obj();
                res["line"] = "bonfirepartylot force (switch " + (on == true ? "on" : "off") + "): party on " + sBflLot.Name + ", guest " + sBflGuest.FullName
                    + (sBflQueued ? " sent home" : " left at the party") + ", would " + would + ", fixed " + fixd + ", sent " + sent + ", errors " + err + "; verdict: " + verdict;
                res["would_46020"] = would; res["fixed_46021"] = fixd; res["errors_46022"] = err;
                return res;
            }
            throw new McpException("bonfirepartylot_force: op setup|ready|trigger|read");
        }
    }
}
