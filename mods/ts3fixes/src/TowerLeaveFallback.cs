using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // towerleavefallback (tuning kTowerLeaveFallback, ON by default: an improvement beyond EA's code, closer to its intent; docs/2809).
    //
    // [verified, decompiled Sim.GoToVirtualHome.Run] On a resort lot (CommercialLotSubType kEP10_Resort) a human child-or-
    // above Sim that is not a paparazzo leaves by EnterTower on a random IResortTower of the lot, pushed as a continuation
    // with a plain InteractionObjectPair (no callbacks); GoToVirtualHome.Run then returns true and pushes nothing else.
    // [verified, decompiled ResortTower.EnterTower.Run] Run = RouteOutside, then RouteNearEntranceAndEnterRabbitHole; on
    // success the Sim is destroyed, on a failed route Run returns false and nothing follows: no callback, no other tower,
    // no walk off the lot. The NPC stays on the resort with an empty queue (seen as resort guests that never leave).
    // The resort staff and fake-meta paths push the same EnterTower through ForceSituationSpecificInteraction with
    // callbacks (IopWithCallbacks) and handle the failure themselves; they are left alone.
    // Fix (switch on): after EA's EnterTower failed from that path (IOP not IopWithCallbacks, not cancelled, an NPC that is
    // not a player Sim, still on a resort lot): first failure -> EA's EnterTower on ANOTHER tower of the lot (random) as a
    // continuation; second failure (our retry) or no other tower -> EA's GoToVirtualHomeInternal to the lot EA's
    // GoToVirtualHome would pick (VirtualLotHome, else EA's random-lot rule) as a continuation: EA's normal walk off,
    // whose own route-fail FadeOut stays EA's. Bounded: one retry tower and one walk per EA push; no teleport.
    //
    // Counters: [30190] would (switch off: EA's EnterTower failed on that path and nothing follows), [30191] retried on
    // another tower, [30192] walked off (GoToVirtualHomeInternal pushed), [30193] errors, [30194] spare.
    // Check: TowerLeaveFallbackChecks.cs. Repro: towerleavefallback-force (agent towerleavefallback_force).
    public static partial class Fixes
    {
        const int kTlfWould = 30190, kTlfRetried = 30191, kTlfWalked = 30192, kTlfErrors = 30193;
        const int kTlfOursCap = 64;
        // repro only: AppDomain data ulong[] { sim ObjectId, runs left } set by the agent's towerleavefallback_force:
        // that many of the Sim's next EnterTower runs answer false without routing (EA's failed-route result)
        const string kTlfForceKey = "ts3fixes.towerleavefallback.forcefail";

        static readonly Dictionary<ulong, bool> sTlfOurs = new Dictionary<ulong, bool>();  // EnterTower instance ids we pushed
        static string sTlfLast = "";

        static void ApplyTowerLeaveFallback()
        {
            if (!ShortcutOn("towerleavefallback")) return;
            if (typeof(ResortTower).GetNestedType("EnterTower", BindingFlags.Public | BindingFlags.NonPublic) == null) { AppliedLog().Add("towerleavefallback: not found: ResortTower.EnterTower"); return; }
            Patch(typeof(ResortTower).GetNestedType("EnterTower", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(TlfHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): what follows EA's failed EnterTower. 0 = leave EA's result, 1 = count would (switch
        // off), 2 = retry on another tower, 3 = walk off (GoToVirtualHomeInternal).
        internal static int TlfAction(bool fromVhome, bool npc, bool onResort, bool cancelled, bool on, bool ours, bool otherTower)
        {
            if (!fromVhome || !npc || !onResort || cancelled) return 0;
            if (!on) return 1;
            return !ours && otherTower ? 2 : 3;
        }

        static bool TlfForced(Sim actor)
        {
            ulong[] f = AppDomain.CurrentDomain.GetData(kTlfForceKey) as ulong[];
            if (f == null || f.Length < 2 || f[1] == 0 || actor == null || actor.ObjectId.Value != f[0]) return false;
            f[1]--;
            return true;
        }

        // the lot EA's GoToVirtualHome.Run would pick: the virtual home, else a random lot by EA's own filter
        static Lot TlfHomeLot(Sim a)
        {
            Lot lot = a.SimDescription.VirtualLotHome;
            if (lot != null) return lot;
            List<Lot> list = new List<Lot>();
            Sim sel = PlumbBob.SelectedActor;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                if (l != null && l != a.LotCurrent && l.LotId != ulong.MaxValue && l != LotManager.ActiveLot && (sel == null || l != sel.LotHome) && !l.IsPartiallyInSea)
                    list.Add(l);
            return list.Count > 0 ? RandomUtil.GetRandomObjectFromList(list) : null;
        }

        static IResortTower TlfOtherTower(Lot lot, IGameObject failed)
        {
            List<IResortTower> other = new List<IResortTower>();
            foreach (IResortTower t in lot.GetObjects<IResortTower>())
                if (t != null && !ReferenceEquals(t, failed)) other.Add(t);
            return other.Count > 0 ? RandomUtil.GetRandomObjectFromList(other) : null;
        }

        static void TlfAfterFail(InteractionInstance me)
        {
            Sim a = me.InstanceActor;
            if (a == null || a.HasBeenDestroyed || !a.InWorld) return;
            Lot lot = a.LotCurrent;
            bool fromVhome = !(me.InteractionObjectPair is IopWithCallbacks);
            bool onResort = lot != null && lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort;
            bool npc = !IsPlayerSim(a);
            bool on = ShortcutOn("towerleavefallback");
            bool ours = sTlfOurs.Remove(me.Id);
            IResortTower other = fromVhome && npc && onResort && on && !ours ? TlfOtherTower(lot, me.Target) : null;
            int act = TlfAction(fromVhome, npc, onResort, me.Cancelled, on, ours, other != null);
            int[] c = PatchCounters();
            if (act == 0) return;
            if (act == 1) { c[kTlfWould]++; return; }
            if (act == 2)
            {
                InteractionInstance ia = other.GetEnterTowerDefinition().CreateInstance(other, a, me.GetPriority(), me.Autonomous, false);
                if (ia != null && a.InteractionQueue.PushAsContinuation(ia, false))
                {
                    if (sTlfOurs.Count >= kTlfOursCap) sTlfOurs.Clear();
                    sTlfOurs[ia.Id] = true;
                    c[kTlfRetried]++;
                    sTlfLast = "retry: " + a.FullName + " on another tower of " + lot.Name;
                    return;
                }
            }
            Lot dest = TlfHomeLot(a);
            if (dest == null) return;  // EA's own "no lot" case; nothing to walk to
            InteractionInstance go = Sim.GoToVirtualHome.GoToVirtualHomeInternal.Singleton.CreateInstance(dest, a, me.GetPriority(), me.Autonomous, me.CancellableByPlayer);
            if (go != null && a.InteractionQueue.PushAsContinuation(go, false))
            {
                c[kTlfWalked]++;
                sTlfLast = "walk: " + a.FullName + " from " + lot.Name + " to " + dest.Name;
            }
        }

        public class TlfHook
        {
            public bool RunHook()
            {
                InteractionInstance me = (object)this as InteractionInstance;
                bool ok = me != null && TlfForced(me.InstanceActor) ? false : RunOrig();
                if (ok || me == null) return ok;
                try { TlfAfterFail(me); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTlfErrors]++; }
                return false;
            }
            public bool RunOrig() { return false; } // receives ResortTower.EnterTower.Run's original body
        }
    }
}
