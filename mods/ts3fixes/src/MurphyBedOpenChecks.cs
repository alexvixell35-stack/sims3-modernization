using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Fixes
{
    // Harness checks of MurphyBedOpen.cs (docs/12639). Real: a Murphy bed from the catalogue, the game's own Pull Down run by the Sim from start to end,
    // the footprint query. Forced: the chances of the fall and of the death roll, the "on his own" mark of the order; for murphybedclear one round of
    // shooing instead of three and a second Sim who does not leave his place under the bed. "force" reads, then puts everything back.
    public static partial class Fixes
    {
        static MurphyBed sMboBed; static Sim sMboWho, sMboOther; static InteractionInstance sMboRun; static Vector3 sMboSpot;
        static bool sMboHold, sMboFound, sMboAlone, sMboWay; static readonly Dictionary<FieldInfo, object> sMboTuned = new Dictionary<FieldInfo, object>();

        static void MboTune(Type t, string field, object v)
        {
            FieldInfo f = t.GetField(field, kMboAny);
            if (!sMboTuned.ContainsKey(f)) sMboTuned[f] = f.GetValue(null);
            f.SetValue(null, v);
        }

        static void MboBack()
        {
            foreach (KeyValuePair<FieldInfo, object> p in sMboTuned) p.Key.SetValue(null, p.Value);
            sMboTuned.Clear();
            sMboHold = false;
            if (sMboBed != null && !sMboBed.HasBeenDestroyed) sMboBed.Destroy();
            sMboBed = null; sMboRun = null; sMboOther = null;
        }

        static string MboPlace(Sim me)
        {
            MboBack();
            sMboWho = me; sMboFound = false; sMboWay = false;
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                string inst = (p.ObjectInstanceName ?? "").ToLowerInvariant(), name = (p.CatalogName ?? "").ToLowerInvariant();
                if (inst.IndexOf("murphy") < 0 && name.IndexOf("murphy") < 0) continue;
                GameObject go = null;
                try { go = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (Exception) { }
                sMboBed = go as MurphyBed;
                if (sMboBed != null) break;
                if (go != null) go.Destroy();
            }
            if (sMboBed == null) return "no Murphy bed in the catalogue";
            return MboPut(0) ? null : "no room for the bed";
        }

        // the bed near its puller, closed; k turns it and moves the search a little further away each time
        static bool MboPut(int k)
        {
            double a = k * Math.PI / 6;
            Vector3 fwd = new Vector3((float)Math.Sin(a), 0f, (float)Math.Cos(a)), pos = sMboWho.Position + fwd * (k % 3 * 2f);
            uint hash = (uint)sMboHash.GetValue(null);
            sMboBed.SetGeometryState("bedOpened"); sMboBed.EnableFootprint(hash); // open, so the search finds room for the whole of it
            if (!GlobalFunctions.FindGoodLocationNearby(sMboBed, ref pos, ref fwd)) return false;
            sMboBed.SetPosition(pos); sMboBed.SetForward(fwd); sMboBed.AddToWorld();
            sMboBed.IsOpen = false; sMboBed.SetGeometryState("bedClosed"); sMboBed.DisableFootprint(hash);
            return true;
        }

        static void MboOrder(bool alone)
        {
            InteractionDefinition d = (InteractionDefinition)sMboPull.GetField("Singleton", kMboAny).GetValue(null);
            sMboRun = d.CreateInstance(sMboBed, sMboWho, new InteractionPriority(InteractionPriorityLevel.UserDirected), alone, true);
            sMboWho.InteractionQueue.Add(sMboRun);
        }

        // The puller first looks for a place of the bed whose pulling spot he can walk to (the game's own question), then gets his order.
        [DoesntRequireTuning]
        public class MboFindWay : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, MboFindWay>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Find a way (test)"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            protected override bool Run()
            {
                for (int k = 0; k < 12 && !sMboWay; k++)
                {
                    if (sMboBed == null) return false;
                    bool room = MboPut(k);
                    Simulator.Sleep(10u);
                    if (sMboBed == null) return false;
                    string why = "no room";
                    if (room)
                    {
                        Route route = Actor.CreateRoute();
                        route.PlanToSlot(sMboBed, Slot.RoutingSlot_5);
                        sMboWay = route.PlanResult.Succeeded();
                        why = route.PlanResult.mType.ToString();
                    }
                    Vector3 at = sMboBed.GetPositionOfSlot(Slot.RoutingSlot_5);
                    DiagLine("murphybed way " + k + ": " + why + ", from the Sim " + (at - Actor.Position).Length() + " m, room of the spot " + sMboBed.RoomId + ", of the Sim " + Actor.RoomId);
                }
                if (!sMboWay) return true;
                if (sMboAlone) MboOrder(true);
                else if (sMboOther != null) sMboOther.InteractionQueue.Add(MboStand.Singleton.CreateInstance(sMboOther, sMboOther, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false));
                return true;
            }
        }

        static void MboSend(bool alone)
        {
            sMboAlone = alone;
            sMboWho.InteractionQueue.CancelAllInteractions();
            sMboWho.InteractionQueue.Add(MboFindWay.Singleton.CreateInstance(sMboWho, sMboWho, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        // null when the order is over, else why not
        static string MboEnded()
        {
            if (sMboBed != null && !sMboWay) return "no place found whose pulling spot can be reached";
            if (sMboBed == null || sMboRun == null || sMboWho == null || sMboWho.HasBeenDestroyed) return "nothing was started";
            foreach (InteractionInstance i in sMboWho.InteractionQueue.InteractionList) if (i == sMboRun) return "the order is still running";
            return null;
        }

        static string MboOpenForce()
        {
            string set = MboEnded();
            int[] c = PatchCounters();
            if (set != null) return set + "; verdict: SETUP";
            bool rolled = c[kMboOpen] + c[kMboOpen + 1] > 0, hurt = sMboWho.BuffManager.HasElement(BuffNames.MurphyClinophobia), open = sMboBed.IsOpen;
            return "pulled down on his own, death rolled: " + rolled + ", fell and lived: " + hurt + ", the bed counts as open: " + open
                + "; verdict: " + (!rolled || !hurt ? "SETUP" : open ? "FIXED" : "BROKEN");
        }

        static string MboClearForce()
        {
            string set = MboEnded();
            if (set != null) return set + "; verdict: SETUP";
            if (sMboOther == null || !sMboFound) return "nobody stood under the bed; verdict: SETUP";
            bool still = (sMboOther.Position - sMboSpot).Length() < 0.3f, open = sMboBed.IsOpen;
            bool there = (sMboWho.Position - sMboBed.GetPositionOfSlot(Slot.RoutingSlot_5)).Length() < 1f;  // got past the walk: the check that counts is the second one
            return "a Sim still under the bed: " + still + ", the puller reached it: " + there + ", the bed came down: " + open
                + "; verdict: " + (!still || !there ? "SETUP" : open ? "BROKEN" : "FIXED");
        }

        // The second Sim: looks for a place inside the footprint and away from the puller's, sends the puller, stays until released.
        [DoesntRequireTuning]
        public class MboStand : Interaction<Sim, Sim>
        {
            public static readonly InteractionDefinition Singleton = new Definition();

            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, MboStand>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Stand (test)"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            protected override bool Run()
            {
                MurphyBed bed = sMboBed;
                uint hash = (uint)sMboHash.GetValue(null);
                Vector3 slot = bed.GetPositionOfSlot(Slot.RoutingSlot_5), f = bed.ForwardVector, r = new Vector3(f.z, 0f, -f.x);
                bed.EnableFootprint(hash);
                for (int k = 0; k < 35 && !sMboFound && sMboHold; k++)
                {
                    sMboSpot = bed.Position + f * (2f - 0.5f * (k / 5)) + r * (0.5f * (k % 5) - 1f);
                    if ((sMboSpot - slot).Length() < 1f) continue;
                    Actor.SetPosition(sMboSpot);
                    Simulator.Sleep(5u);
                    sMboFound = MboUnder(bed, sMboWho).Contains(Actor);
                }
                bed.DisableFootprint(hash);
                DiagLine("murphybedclear numbers: place under the bed found " + sMboFound + ", from the puller's place " + (sMboSpot - slot).Length());
                if (sMboFound) MboOrder(false);
                DateAndTime since = SimClock.CurrentTime();
                while (sMboHold && SimClock.ElapsedTime(TimeUnit.Hours, since) < 4f) Simulator.Sleep(5u);
                return true;
            }
        }

        public static object MurphyBedOpenCheck(string what) { return MboCheck("murphybedopen", what, kMboOpen); }
        public static object MurphyBedClearCheck(string what) { return MboCheck("murphybedclear", what, kMboClear); }

        static string MboMake(Sim me, bool clear)
        {
            // the selected Sim can be a child, and the bed is for grown-ups
            foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && s.LotCurrent == s.LotHome) { me = s; break; }
            if (!me.SimDescription.YoungAdultOrAbove) return "no grown-up at home";
            if (me.SimDescription.IsPregnant) return "the Sim is pregnant, no roll";
            string no = MboPlace(me);
            if (no != null) { MboBack(); return no; }
            me.BuffManager.RemoveElement(BuffNames.MurphyClinophobia);
            // the traits of the Sim move these by a few points only
            MboTune(typeof(MurphyBed), "kChanceBedWillFall", clear ? -1000 : 1000);
            if (!clear)
            {
                MboTune(typeof(MurphyBed), "kChanceOfDeathWhenFalling", 1000);
                MboTune(typeof(MurphyBed), "kBaseChanceOfGettingClinophobiaBuff", 1000);
                MboSend(true);
                return "closed bed placed, Sim sent on his own: " + sMboAlone;
            }
            MboTune(sMboPull, "kShooRetries", 1);
            foreach (Sim s in me.Household.Sims) if (s != me && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == me.LotCurrent) sMboOther = s;
            if (sMboOther == null) { MboBack(); return "no second Sim at home"; }
            sMboHold = true;
            sMboOther.InteractionQueue.CancelAllInteractions();
            MboSend(false);
            return "closed bed placed, second Sim sent under it: True";
        }

        static object MboCheck(string sw, string what, int slot)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                bool clear = slot == kMboClear;
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no selected Sim";
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += MboMake(me, clear);
                }
                else
                {
                    try { line += clear ? MboClearForce() : MboOpenForce(); }
                    finally
                    {
                        if (sMboWho != null && !sMboWho.HasBeenDestroyed)
                        {
                            if (MboEnded() == "the order is still running") sMboWho.SetObjectToReset();
                            sMboWho.BuffManager.RemoveElement(BuffNames.MurphyClinophobia);
                        }
                        MboBack();
                    }
                }
            }
            catch (Exception ex) { line += "failed: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message; }
            DiagLine(line);
            return line;
        }
    }
}
