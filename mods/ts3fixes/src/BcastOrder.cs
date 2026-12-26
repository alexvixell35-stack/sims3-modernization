using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Objects.Vehicles;
using QueriesG = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/3208 bcastorder (tuning kBcastOrder, ON, performance beyond EA, same set and order). ReactionBroadcaster.
    //   GetInRadiusSims (every fresh pulse of every broadcaster) copies SpeciesToEffect into a new List and, for every Sim in
    //   the range query, runs the line-of-sight and could-see raycasts (Sim.CanSeeObject / CouldSeeObject, both
    //   World.CanSeeObject) BEFORE the cheap rejects: the broadcaster itself, the room-only test, CanReact, a duplicate
    //   and SittingInVehicle; then the distance test. Every Sim in another room of a room-only broadcaster, every
    //   sleeping or busy Sim that cannot react, and the broadcasting Sim itself pay up to two raycasts for nothing.
    //   Fix: our own body for the base class: same query, same filters, same insertion order (the query's), the cheap tests
    //   first, the raycasts last, species tested against the array (no copy). All filters are side-effect free (raycasts and
    //   getters), so the set and its order equal EA's. Subclasses (PoolRoomCheckBroadcaster overrides RoomCheck) and any
    //   error take the chain. Installed before ApplyAutOffload, so AutOffload's AutBcastHook (autoffbcast*, bcposdry)
    //   wraps this one and its RadiusOrig gets the same set it got from EA. Sim thread only (PulseSims / the one-shot
    //   pulse). Not built: the exit-loop skip of lead C4 (it needs a field in the persisted BroadcastTargetRecord and
    //   changes how often exit callbacks run). Counters [32880] bodies ours, [32881] raycast pairs skipped, [32882] would
    //   (switch off), [32883] chained (subclass), [32884] errors.
    // Check: BcastOrderChecks.cs.
    public static partial class Fixes
    {
        const int kBoOurs = 32880, kBoSkipped = 32881, kBoWould = 32882, kBoChained = 32883, kBoErrors = 32884;
        static FieldInfo sBoReacting;
        static float sBoBuffer = 0.01f;
        static int sBoCalls;
        static bool sBoOn;
        internal static int sBoForce; // check only: -1 EA, +1 ours, 0 the switch

        static void ApplyBcastOrder()
        {
            // Installed always (Apply runs before ApplyTuned so AutOffload's later swap wraps this one); the switch is read at run time.
            try
            {
                sBoReacting = typeof(ReactionBroadcaster).GetField("mSimsReacting", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo buf = typeof(ReactionBroadcaster).GetField("kBroadcasterRadiusBuffer", BindingFlags.Static | BindingFlags.NonPublic);
                if (sBoReacting == null || buf == null) throw new MissingMemberException("ReactionBroadcaster member not found");
                sBoBuffer = (float)buf.GetValue(null);
            }
            catch (Exception e) { AppliedLog().Add("BcastOrder: off: " + e.Message); return; }
            sBoOn = ShortcutOn("bcastorder");
            Patch(typeof(ReactionBroadcaster), "GetInRadiusSims", new Type[] { typeof(float) }, typeof(BoHook), "RadiusHook", "RadiusOrig");
        }

        static bool BoSpecies(CASAgeGenderFlags[] list, CASAgeGenderFlags s)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Length; i++) if (list[i] == s) return true;
            return false;
        }

        // Our body. Returns null when the chain must run (caller counts).
        static Dictionary<ObjectGuid, Sim> BoRadius(ReactionBroadcaster rb, float pulseRadius, int[] c)
        {
            ReactionBroadcasterParams p = rb.BroadcasterParams;
            IGameObject b = rb.BroadcastingObject;
            if (p == null || b == null) return null;
            CASAgeGenderFlags[] species = p.SpeciesToEffect;
            Dictionary<ObjectGuid, Sim> d = new Dictionary<ObjectGuid, Sim>();
            Dictionary<Sim, Sim> reacting = null;
            bool lookedUp = false;
            Sim[] objs = QueriesG.GetObjects<Sim>(b.Position, pulseRadius + sBoBuffer);
            bool los = p.ReactorLineOfSight, could = p.ReactorCouldSeeCheck, roomOnly = p.AffectBroadcasterRoomOnly;
            foreach (Sim sim in objs)
            {
                if (!sim.InWorld || sim.RabbitHoleCurrent != null || sim.SimDescription.IsBonehilda || species == null || !BoSpecies(species, sim.SimDescription.Species)) continue;
                if (TombRoomManager.IsObjectInATombRoom(sim) && sim.LotCurrent == b.LotCurrent && b.RoomId != sim.RoomId) continue;
                bool cheapOk = sim != b && (!roomOnly || Lot.AreInSameRoom(sim, b)) && sim.CanReact(p.AutonomyLevelToReact)
                    && !d.ContainsKey(sim.ObjectId) && !(sim.Posture is SittingInVehicle);
                if (cheapOk)
                {
                    if (!lookedUp) { reacting = sBoReacting.GetValue(rb) as Dictionary<Sim, Sim>; lookedUp = true; }
                    cheapOk = (reacting != null && reacting.ContainsKey(sim)) || b.GetDistanceToObject(sim) <= pulseRadius;
                }
                if (!cheapOk) { if (los || could) c[kBoSkipped]++; continue; }
                if (los && !sim.CanSeeObject(b)) continue;
                if (could && !sim.CouldSeeObject(b, sim.Position)) continue;
                d.Add(sim.ObjectId, sim);
            }
            return d;
        }

        public class BoHook
        {
            public Dictionary<ObjectGuid, Sim> RadiusHook(float pulseRadius)
            {
                if ((sBoCalls++ & 63) == 0) sBoOn = ShortcutOn("bcastorder");
                int[] c = PatchCounters();
                bool on = sBoForce != 0 ? sBoForce > 0 : sBoOn;
                if (!on) { c[kBoWould]++; return RadiusOrig(pulseRadius); }
                ReactionBroadcaster rb = (ReactionBroadcaster)(object)this;
                if (rb.GetType() != typeof(ReactionBroadcaster)) { c[kBoChained]++; return RadiusOrig(pulseRadius); }
                Dictionary<ObjectGuid, Sim> d;
                try { d = BoRadius(rb, pulseRadius, c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBoErrors]++; d = null; }
                if (d == null) return RadiusOrig(pulseRadius);
                c[kBoOurs]++;
                return d;
            }
            public Dictionary<ObjectGuid, Sim> RadiusOrig(float pulseRadius) { return null; } // receives ReactionBroadcaster.GetInRadiusSims's original header
        }
    }
}
