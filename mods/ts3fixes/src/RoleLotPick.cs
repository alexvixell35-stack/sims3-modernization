using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rolelotpick (tuning kRoleLotPick, ON by default, restores EA intent; docs/5901).
    //
    // [verified, decompiled Sim.GoToLotThatSatisfiesMyRole.Run] An explorer rolls RoleExplorer.kChanceToGoToLandmarkTomb (0.4,
    // "Chance go to landmark tomb"), a future hobo FutureHobo.kChanceToGoToWasteland (0.5), a time traveler
    // TimeTravelerRole.kChanceToGoToWasteland (0.4) and kChanceToGoToRecreationPark (0.3). A passed roll only adds those lots
    // to the list; the loop after it adds every public venue that serves one of the role's motives, and one lot of the whole
    // list is picked with equal weight. The real chance is the tuned one x T / (T + V), far below the tuned one in a world with few
    // tombs and many venues.
    // Fix: after a passed roll the rolled lots are tried first, in EA's random order, and the venues only when none of them can
    // be pushed. A failed roll, the other roles, roles with a role object, the pushes and the tuning values are EA's.
    // Role Sims are NPCs; no player order is touched.
    //
    // Counters: [49010] would (switch off: roll passed, a venue was picked first), [49011] fixed (roll passed, the venues were
    // kept out of the first pick), [49012] errors (EA's body ran).
    public static partial class Fixes
    {
        const int kRlpWould = 49010, kRlpFixed = 49011, kRlpErrors = 49012;

        static void ApplyRoleLotPick()
        {
            if (!ShortcutOn("rolelotpick")) return;
            Patch(typeof(Sim.GoToLotThatSatisfiesMyRole), "Run", new Type[0], typeof(RlpHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): does this role's roll pick this kind of lot? EA's own tests.
        internal static bool RlpRolled(Role.RoleType role, CommercialLotSubType lot, float roll)
        {
            switch (role)
            {
                case Role.RoleType.Explorer: return lot == CommercialLotSubType.kEP1_LandmarkTomb && roll < RoleExplorer.kChanceToGoToLandmarkTomb;
                case Role.RoleType.FutureHobo: return lot == CommercialLotSubType.kEP11_Wasteland && roll < FutureHobo.kChanceToGoToWasteland;
                case Role.RoleType.TimeTraveler:
                    return lot == CommercialLotSubType.kEP11_Wasteland && roll < TimeTravelerRole.kChanceToGoToWasteland
                        || lot == CommercialLotSubType.kEP11_RecreationPark && roll < TimeTravelerRole.kChanceToGoToRecreationPark;
            }
            return false;
        }

        internal static bool RlpRole(Role.RoleType t) { return t == Role.RoleType.Explorer || t == Role.RoleType.FutureHobo || t == Role.RoleType.TimeTraveler; }

        // Pure: the lots of the first pick and those left for later (null: none). Off: EA's one list.
        internal static List<T> RlpFirst<T>(List<T> rolled, List<T> venues, bool fix, out List<T> later)
        {
            later = null;
            if (fix && rolled.Count > 0)
            {
                if (venues.Count > 0) later = venues;
                return rolled;
            }
            List<T> all = new List<T>(rolled);
            all.AddRange(venues);
            return all;
        }

        // EA's venue loop: the public lots, other than the Sim's own, whose venue serves one of the role's motives.
        static List<Lot> RlpVenues(Sim actor, Role role)
        {
            List<Lot> r = new List<Lot>();
            IEnumerable<CommodityKind> motives = role.Data.Motives;
            foreach (IMetaObject mo in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
            {
                Lot lot = mo as Lot;
                if (lot == null || lot == actor.LotCurrent) continue;
                MetaAutonomyTuning tuning = MetaAutonomyManager.GetTuning(lot.GetMetaAutonomyVenueType());
                if (tuning == null) continue;
                foreach (CommodityKind motive in motives)
                    if (tuning.OneShotMotives.Contains(motive)) { r.Add(lot); break; }
            }
            return r;
        }

        // EA's push for a picked lot: a random tomb / wasteland shell for an explorer or a hobo, else the lot visit.
        static InteractionInstance RlpVisit(Lot lot, Sim actor, Role.RoleType type, InteractionPriority priority)
        {
            Shell[] shells = type == Role.RoleType.TimeTraveler ? null : lot.GetObjects<Shell>();
            if (shells != null && shells.Length > 0)
                return Shell.VisitShell.Singleton.CreateInstance(shells[shells.Length > 1 ? RandomUtil.GetInt(0, shells.Length - 1) : 0], actor, priority, false, false);
            InteractionDefinition def = lot.IsCommunityLot ? VisitCommunityLot.Singleton : GoToLot.Singleton;
            return def.CreateInstance(lot, actor, priority, false, false);
        }

        public class RlpHook : Sim.GoToLotThatSatisfiesMyRole
        {
            public bool RunHook()
            {
                Role role = Actor.SimDescription.AssignedRole;
                if (role == null || !role.IsActive || role.RoleGivingObject != null || !RlpRole(role.Type)) return RunOrig();
                int[] c = PatchCounters();
                List<Lot> rolled = new List<Lot>(), venues, list, later;
                bool on;
                try
                {
                    on = ShortcutOn("rolelotpick");
                    float roll = RandomUtil.GetFloat(1f);
                    foreach (Lot lot in LotManager.AllLots)
                        if (RlpRolled(role.Type, lot.CommercialLotSubType, roll)) rolled.Add(lot);
                    venues = RlpVenues(Actor, role);
                    list = RlpFirst(rolled, venues, on, out later);
                    if (later != null) c[kRlpFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRlpErrors]++; return RunOrig(); }
                bool first = true;
                while (list.Count > 0)
                {
                    Lot lot = RandomUtil.GetRandomObjectFromList(list);
                    if (first && !on && rolled.Count > 0 && !rolled.Contains(lot)) c[kRlpWould]++;
                    first = false;
                    if (TryPushAsContinuation(RlpVisit(lot, Actor, role.Type, GetPriority())))
                    {
                        role.UpdateFulfillingLot(lot.LotId);
                        return true;
                    }
                    list.Remove(lot);
                    if (list.Count == 0 && later != null) { list = later; later = null; }
                }
                role.UpdateFulfillingLot(0uL);
                return false;
            }

            public bool RunOrig() { return false; }  // receives GoToLotThatSatisfiesMyRole.Run's body
        }

        // RoleLotPickCheck run|result (read-only): the roll and first-pick rows, the swap, the counters. result: one line, also logged.
        public static object RoleLotPickCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rolelotpick");
            if (what == "result")
            {
                string line = "rolelotpick result (switch " + (on ? "on" : "off") + "): would " + kRlpWould + "=" + c[kRlpWould]
                    + ", fixed " + kRlpFixed + "=" + c[kRlpFixed] + ", errors " + kRlpErrors + "=" + c[kRlpErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "rolelotpick <run|result>";
            List<string> t = new List<string>(new string[] { "tomb" }), v = new List<string>(new string[] { "v1", "v2" }), none = new List<string>(), later;
            bool rows = RlpFirst(t, v, false, out later).Count == 3 && later == null
                && RlpFirst(t, v, true, out later).Count == 1 && later == v
                && RlpFirst(none, v, true, out later).Count == 2 && later == null
                && RlpFirst(t, none, true, out later).Count == 1 && later == null
                && !RlpRolled(Role.RoleType.Explorer, CommercialLotSubType.kEP11_Wasteland, 0f)
                && !RlpRolled(Role.RoleType.Explorer, CommercialLotSubType.kEP1_LandmarkTomb, 1f)
                && !RlpRolled(Role.RoleType.Tourist, CommercialLotSubType.kEP1_LandmarkTomb, 0f);
            int swaps = EpSwapCount(typeof(RlpHook));
            return "rolelotpick check: rows=" + rows + "; swaps=" + swaps + "/1; verdict: " + (rows && swaps == 1 ? "OK" : "UNEXPECTED");
        }
    }
}
