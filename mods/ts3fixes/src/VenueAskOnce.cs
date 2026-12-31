using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // venueaskonce (docs/12651), ON by default (speed, same answers). Nothing in a save.
    // A Sim's search for a place to go asks for every venue whether somebody of the active household is there or on the way
    // (MetaAutonomyTuning.IsSomeActiveHouseholdSimAtTheVenueInternal). Each question makes the household's actor list and reads every member's lot.
    // EA keeps the answers only in its hourly count (sVenueToPlayerSimAtVenueMap).
    // Here: the household is walked once, into the lots its members are on and the lots they go to; each venue then looks itself up.
    // Exact: the set answers only inside Autonomy.ScoreInteractionsForMetaObject, which never waits and only scores. It is dropped at the start of every
    // search and holds for one task, one tick and one household; a search that gives way (Sleep(0)) goes on in the next tick, so it makes a new one.
    // Lot and RabbitHole have EA's test of the lots; other venues, the worker threads, pause and errors: EA's own body.
    public static partial class Fixes
    {
        const int kVao = 121260;  // answers from the set / sets made / walks by the game / verify compared / verify differences / errors
        static readonly RefSet sVaoAt = new RefSet(), sVaoTo = new RefSet();  // lots the members are on; lots (of) their interactions' targets
        static bool sVaoAtNull, sVaoToNull;  // a member / a target on no lot: EA's compare finds null equal to null
        static bool sVaoArm, sVaoValid, sVaoVerify;
        static ulong sVaoTask;
        static long sVaoTick;
        static Household sVaoOwner;

        static void ApplyVenueAskOnce()
        {
            if (!Patch(typeof(Sim), "CalculateNumSimsAtHomeOrGoingHome", Type.EmptyTypes, typeof(VaoStartHook), "StartHook", "StartOrig")) return;  // no drop at a search's start: no set
            Patch(typeof(MetaAutonomyTuning), "IsSomeActiveHouseholdSimAtTheVenueInternal", new Type[] { typeof(IMetaObject) }, typeof(VaoAskHook), "AskHook", "AskOrig");
            Patch(typeof(AutonomyT), "ScoreInteractionsForMetaObject", new Type[] { typeof(IMetaObject), typeof(CommodityKind) }, typeof(VaoScopeHook), "ScopeHook", "ScopeOrig");
        }

        static void VaoDrop() { sVaoValid = false; sVaoOwner = null; }

        static void VaoBuild(Household hh)
        {
            VaoDrop();
            sVaoAt.Clear(); sVaoTo.Clear();
            sVaoAtNull = sVaoToNull = false;
            foreach (Sim s in hh.AllActors)
            {
                Lot at = s.LotCurrent;
                if (at == null) sVaoAtNull = true; else sVaoAt.Add(at);
                InteractionInstance now = s.CurrentInteraction;
                IGameObject target = now == null ? null : now.Target;
                if (target == null) continue;
                sVaoTo.Add(target as Lot);
                Lot to = target.LotCurrent;
                if (to == null) sVaoToNull = true; else sVaoTo.Add(to);
            }
            sVaoOwner = hh;
            sVaoTask = Simulator.CurrentTask.Value;
            sVaoTick = Simulator.TicksElapsed();
            sVaoVerify = ShortcutOn("venueaskonceverify");
            sVaoValid = true;
            PatchCounters()[kVao + 1]++;
        }

        // Lot.IsActorHereOrComingHere and RabbitHole.IsActorHereOrComingHere for any member of the set.
        static bool VaoLook(IMetaObject venue)
        {
            Lot self = venue as Lot, on = venue.LotCurrent;
            if (sVaoTo.Contains(on) || on == null && sVaoToNull) return true;
            return self != null ? sVaoAt.Contains(self) : on == null ? sVaoAtNull : sVaoAt.Contains(on);
        }

        static bool VaoKnows(IMetaObject venue)
        {
            if (!sVaoArm || !(venue is Lot) && !(venue is RabbitHole) || Paused()) return false;
            Household hh = Household.ActiveHousehold;
            if (hh == null) return false;
            if (!sVaoValid || !ReferenceEquals(hh, sVaoOwner) || Simulator.TicksElapsed() != sVaoTick || Simulator.CurrentTask.Value != sVaoTask) VaoBuild(hh);
            return true;
        }

        public class VaoAskHook
        {
            public static bool AskHook(IMetaObject venue)
            {
                if (OnWorker()) return AskOrig(venue);
                bool known = false, r = false;
                try { known = VaoKnows(venue); if (known) r = VaoLook(venue); }
                catch (ResetException) { throw; }
                catch (Exception) { VaoDrop(); known = false; PatchCounters()[kVao + 5]++; }
                if (!known) { PatchCounters()[kVao + 2]++; return AskOrig(venue); }
                PatchCounters()[kVao]++;
                if (!sVaoVerify) return r;
                bool ea = AskOrig(venue);
                PatchCounters()[kVao + 3]++;
                if (ea != r) { PatchCounters()[kVao + 4]++; DiagLine("venueaskonce difference: " + venue.GetType().Name + " " + venue.ObjectId.Value.ToString("X") + ", game " + ea + ", set " + r); }
                return ea;
            }
            public static bool AskOrig(IMetaObject venue) { return false; }  // receives MetaAutonomyTuning.IsSomeActiveHouseholdSimAtTheVenueInternal
        }

        public class VaoScopeHook
        {
            public void ScopeHook(IMetaObject metaObject, CommodityKind c)
            {
                if (OnWorker() || !ShortcutOn("venueaskonce")) { ScopeOrig(metaObject, c); return; }
                bool was = sVaoArm;
                sVaoArm = true;
                try { ScopeOrig(metaObject, c); }
                finally { sVaoArm = was; }
            }
            public void ScopeOrig(IMetaObject metaObject, CommodityKind c) { }  // receives Autonomy.ScoreInteractionsForMetaObject
        }

        // EA calls this at the start of every search for a place.
        public class VaoStartHook
        {
            public static void StartHook()
            {
                if (!OnWorker()) VaoDrop();
                StartOrig();
            }
            public static void StartOrig() { }  // receives Sim.CalculateNumSimsAtHomeOrGoingHome
        }
    }
}
