// docs/12392: a non-household ghost goes back by the urn's own callback before its far unseen lot clouds. Rule slot of package I.
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        internal static bool OsIsGhost(SimDescription d)
        {
            return d != null && GhostReturnCore.IsGhost(d.IsDead, d.DeathStyle != SimDescription.DeathType.None, d.IsPlayableGhost);
        }

        internal static OsAnswer OsGhostAsk(Sim s, Lot lot, int type)
        {
            Urnstone u;
            int code = OgDecide(s, out u);
            OsAnswer a = OsHold(type, GhostReturnCore.Name(code));
            if (code == GhostReturnCore.kGo) a.Act = OtherSimsCore.kLeave;
            return a;
        }

        // everything is asked again: the grave can go between question and exit
        internal static bool OsGhostLeave(Sim s, Lot lot)
        {
            string why;
            Urnstone u = null;
            bool hh = CqHousehold(s, out why);
            int code = hh ? GhostReturnCore.kOwn : OgDecide(s, out u);
            bool ok = false;
            if (code == GhostReturnCore.kGo)
            {
                u.AlarmCallbackReturnToGrave();
                ok = OgReturning(s, u);   // the callback drops AddNext's answer
            }
            DiagLine("ghostreturn: sim=" + (s == null || s.SimDescription == null ? 0 : s.SimDescription.SimDescriptionId).ToString("X")
                + " lot=" + (lot == null ? 0 : lot.LotId).ToString("X") + " grave=" + (u == null ? 0 : u.ObjectId.Value).ToString("X")
                + " act=" + (ok ? "return" : "hold") + " why=" + (hh ? "household:" + why : code == GhostReturnCore.kGo && !ok ? "not-queued" : GhostReturnCore.Name(code)));
            return ok;
        }

        static int OgDecide(Sim s, out Urnstone u)
        {
            SimDescription d = s.SimDescription;
            bool ghost = OsIsGhost(d);
            u = ghost ? Urnstone.FindGhostsGrave(d) : null;
            bool found = u != null, gone = found && u.HasBeenDestroyed;
            Lot at = !found || gone ? null : u.LotCurrent;
            return GhostReturnCore.Decide(Instantiator.kCloudedGhostReturn, ghost,
                CloudScopeCore.Record(true, found, found && u.PlayerMoveable, found && BuOwnId(u.mOriginalHouseholdId), false),
                found, gone, found && !gone && u.InInventory, at != null && !HpClouded(at.LotId), found && !gone && u.MyGhost == s,
                s.Motives != null && s.Motives.HasMotive(CommodityKind.BeAngryGhost), s.InteractionQueue != null);
        }

        static bool OgReturning(Sim s, Urnstone u)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i is Urnstone.ReturnToGrave && i.Target == u) return true;
            return false;
        }
    }
}
