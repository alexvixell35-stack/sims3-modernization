using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // meteorindoors_force and meteorwalkaway_force (docs/12322; shared parts and op list: ForceMeteorZapHandlers.cs).
    // A meteor (or meteor shower) is made with EA's own trigger at an outside door of a house nobody lives in, and put on the exact spot 1.5 m
    // in front of it, so that its crater reaches into the room. EA's broadcaster is taken off it: it calls Sims too and is no part of the fix.
    // Half a Sim minute before EA's warning the test Sims are put back on their places and get their orders. The order that lets a Sim stand
    // there is the harness's own; the walk in meteorwalkaway is EA's Go Here with a player's priority.
    // The meteor is removed 2 Sim minutes after the warning, so nothing falls. Only the case hit lets it fall: then without fires and without small
    // stones (both arms), with every object in the blast marked for that moment as in use and as exploding already, so that EA neither
    // destroys, breaks nor blows it up; what it blackens is cleaned by undo. With any other Sim near, the meteor is removed instead (VOID). Undo
    // removes the big stone, fills the crater, takes the burnt ground back and puts out any fire.
    // meteorindoors: meteor|shower (one Sim indoors, one outside); hit (one indoors, one outside in the blast); outside (control: nobody indoors).
    // meteorwalkaway: walk (a test Sim of the played family with a player's order outside); own (control: with an order that is not the player's).
    public static partial class Handlers
    {
        // Stands where she is until somebody ends it
        public class MzfStand : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public class Definition : InteractionDefinition<Sim, Sim, MzfStand>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test stand"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool Run() { DoLoop(ExitReason.Default); return true; }
        }

        static object MzfIndoorsRun(Args a) { RequireLive(); return MzfOp("meteorindoors", 116936, a, "meteor|shower|hit|outside", MzfMeteorSetup); }
        static object MzfWalkRun(Args a) { RequireLive(); return MzfOp("meteorwalkaway", 116939, a, "walk|own", MzfMeteorSetup); }

        static bool MzfIn(Vector3 p) { return !World.IsPositionOutside(p) && World.GetRoomId(p) != 0; }

        // An outside door on the ground floor of a house without a family, else of a community lot: a point indoors, the point of the impact, a point
        // outside in the crater and one 8 m away in the blast only
        static void MzfDoor(out Vector3 room, out Vector3 hit, out Vector3 near, out Vector3 blast)
        {
            for (int pass = 0; pass < 2; pass++)
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot.IsWorldLot || lot.Household != null || lot.IsResidentialLot != (pass == 0)) continue;
                    foreach (Door door in lot.GetObjects<Door>())
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (door.Level != 0) continue;
                            Vector3 o = door.Position, f = door.ForwardVector * (float)side;
                            room = o - f * 1.3f; hit = o + f * 1.5f; near = o + f * 2.7f; blast = o + f * 9.5f;
                            if (!MzfIn(room) || !World.IsPositionOutside(hit) || !World.IsPositionOutside(near) || !World.IsPositionOutside(blast)) continue;
                            if (LotManager.GetLotAtPoint(near) != lot || !Meteor.IsValidMeteorPosition(hit.x, hit.y, hit.z, 0f)) continue;
                            bool played = false;
                            foreach (Sim s in Queries.GetObjects<Sim>(hit, 30f)) if (s.Household == Household.ActiveHousehold) played = true;
                            if (!played) return;
                        }
                }
            throw new McpException("setup: no empty house with a door to the outside, away from the played family");
        }

        static void MzfMeteorSetup()
        {
            bool walk = sMzfSwitch == "meteorwalkaway", indoors = !walk && sMzfCase != "outside";
            Vector3 room, hit, near, blast;
            MzfDoor(out room, out hit, out near, out blast);
            if (sMzfCase == "hit")
            {
                MzfTune(typeof(Meteor), "kFiresSpawned", new int[] { 0, 0 });
                MzfTune(typeof(Meteor), "kSmallMeteoritesSpawned", new int[] { 0, 0 });
                MzfTune(typeof(Meteor), "kMediumMeteoritesSpawned", new int[] { 0, 0 });
                MzfKeepGround(hit);
            }
            Sim a = indoors ? MzfSim("Indoors", room, false) : null;
            // the walk begins shortly before the warning: near the middle, so that she is still in the crater then
            Vector3 place = sMzfCase == "hit" ? blast : sMzfCase == "walk" ? hit + (near - hit) * 0.5f : near;
            Sim b = MzfSim("Outdoors", place, walk);
            sMzfControl = sMzfCase == "outside" || sMzfCase == "own";
            sMzfTrigger = delegate { MzfMeteorGo(a, room, b, place, hit); };
        }

        static List<GameObject> MzfFalling(Vector3 at)
        {
            List<GameObject> all = new List<GameObject>();
            foreach (Meteor m in Queries.GetObjects<Meteor>(at, 40f)) all.Add(m);
            foreach (MeteorShower m in Queries.GetObjects<MeteorShower>(at, 40f)) all.Add(m);
            return all;
        }

        static bool MzfReacts(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType().Name.StartsWith("ReactToMeteor")) return true;
            return false;
        }

        static string MzfHead(Sim s) { InteractionInstance i = s.InteractionQueue.GetHeadInteraction(); return i == null ? "nothing" : i.GetType().Name; }

        static void MzfMeteorGo(Sim a, Vector3 room, Sim b, Vector3 place, Vector3 hit)
        {
            Sims3.Gameplay.Core.Camera.FocusOnGivenPosition(hit, 0f);  // the house has to be loaded in full
            Simulator.Sleep(60u);
            List<GameObject> old = MzfFalling(hit);
            if (sMzfCase == "shower") MeteorShower.TriggerMeteorShowerEvent(hit); else Meteor.TriggerMeteorEvent(hit, false, false);
            GameObject rock = null;
            foreach (GameObject g in MzfFalling(hit)) if (!old.Contains(g)) rock = g;
            if (rock == null) { sMzfVoid = "EA's trigger made no meteor"; return; }
            sMzfUndo.Add(delegate { if (!rock.HasBeenDestroyed) rock.Destroy(); });
            string kind = rock is Meteor ? "mMeteor" : "mMeteorShower";
            FieldInfo caller = rock.GetType().GetField(kind + "ReactionBroadcaster", kMzfAll), warned = rock.GetType().GetField("mSimsShouldCringe", kMzfAll);
            ReactionBroadcaster calls = caller.GetValue(rock) as ReactionBroadcaster;
            if (calls != null) { calls.Dispose(); caller.SetValue(rock, null); }
            rock.SetPosition(hit);
            FieldInfo alarm = rock.GetType().GetField(rock is Meteor ? "mMeteorAlarmHandler" : "mMeteorShowerLifeAlarmHandler", kMzfAll);
            if (!MzfUntil(delegate { return rock.GetTimeLeft((AlarmHandle)alarm.GetValue(rock), TimeUnit.Minutes) <= 0.5f; }, 60f)) { sMzfVoid = "the warning never came"; return; }

            InteractionInstance orderA = a == null ? null : MzfStay(a, room), orderB;
            if (sMzfCase == "walk")
            {
                b.InteractionQueue.CancelAllInteractions(); b.SetPosition(place);
                Vector3 to = MzfFar(b, 25f);
                orderB = Terrain.GoHere.GetSingleton(b, to).CreateInstance(Terrain.Singleton, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                Terrain.GoHere go = orderB as Terrain.GoHere;
                if (go != null) go.SetDestination(to, false);
                SetClickHit(orderB, to);
                if (!b.InteractionQueue.Add(orderB)) { sMzfVoid = "the order to walk was refused"; return; }
            }
            else orderB = MzfStay(b, place);
            bool inside = false, outside = false;
            float da = 0f, db = 0f;
            string hadA = "", hadB = "";
            if (!MzfUntil(delegate
            {
                if ((bool)warned.GetValue(rock)) return true;
                if (a != null) { inside = !a.IsOutside; da = (a.Position - hit).Length(); hadA = MzfHead(a); }
                outside = b.IsOutside; db = (b.Position - hit).Length(); hadB = MzfHead(b);
                return false;
            }, 5f)) { sMzfVoid = "the warning never came"; return; }
            DateAndTime warning = SimClock.CurrentTime();
            MzfUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, warning) >= 1f; }, 5f);
            bool reactsA = a != null && (MzfReacts(a) || !MzfBusy(a, orderA)), reactsB = MzfReacts(b);
            sMzfFacts = (a == null ? "" : "Sim indoors (outside for EA: " + MzfYes(!inside) + ", " + da.ToString("0.0") + " m) had " + hadA + " and has " + MzfHead(a) + "; ")
                + "Sim outside (outside for EA: " + MzfYes(outside) + ", " + db.ToString("0.0") + " m) had " + hadB + " and has " + MzfHead(b);
            if (a != null && (!inside || da > 3.4f)) { sMzfVoid = "the first Sim wasn't indoors in the crater"; return; }
            if (!outside || (sMzfCase == "hit") != (db > 3.6f)) { sMzfVoid = "the second Sim wasn't at her place outside"; return; }
            if (sMzfCase != "hit")
            {
                MzfUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, warning) >= 2f; }, 5f);
                rock.Destroy();
                if (sMzfCase == "walk") { sMzfBad = reactsB; sMzfGood = !reactsB; }
                else if (sMzfControl) sMzfGood = reactsB;
                else { sMzfBad = reactsA && reactsB; sMzfGood = !reactsA && reactsB; }
                return;
            }
            // the impact: 13 Sim minutes after the warning
            FieldInfo fell = typeof(Meteor).GetField("mHasImpacted", kMzfAll);
            MzfUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, warning) >= 12.5f; }, 30f);
            // it may hit nobody but the two: no other Sim in the blast, nobody of the played family near it
            foreach (Sim s in Queries.GetObjects<Sim>(hit, 30f))
                if (s != a && s != b && (s.Household == Household.ActiveHousehold || (s.Position - hit).Length() < Meteor.kMeteorBlastZoneRadius + 5f))
                { rock.Destroy(); sMzfVoid = "another Sim came near, the meteor was taken away"; return; }
            List<GameObject> spared = new List<GameObject>(), clean = new List<GameObject>(), whole = new List<GameObject>();
            List<GameObject> exploding = Sims3.Gameplay.Skills.InventingSkill.sObjectsBeingDetonated;
            MzfDo free = delegate { foreach (GameObject g in spared) if (!g.HasBeenDestroyed && g.IsActorUsingMe(b)) g.RemoveFromUseList(b); spared.Clear(); foreach (GameObject g in whole) exploding.Remove(g); whole.Clear(); };
            sMzfUndo.Add(free);
            foreach (GameObject g in Queries.GetObjects<GameObject>(hit, Meteor.kMeteorBlastZoneRadius + 1f))
            {
                if (g is Sim || g == rock) continue;
                if (!g.Charred) clean.Add(g);
                if (!g.InUse) { g.AddToUseList(b); spared.Add(g); }
                if (!exploding.Contains(g)) { exploding.Add(g); whole.Add(g); }  // EA blows up only what isn't exploding already
            }
            sMzfUndo.Add(delegate { foreach (GameObject g in clean) if (!g.HasBeenDestroyed && g.Charred) g.Charred = false; });
            bool insideAtHit = !a.IsOutside, over = MzfUntil(delegate { if (!rock.HasBeenDestroyed && !(bool)fell.GetValue(rock)) insideAtHit = !a.IsOutside; return rock.HasBeenDestroyed; }, 10f);
            free();
            DateAndTime after = SimClock.CurrentTime();
            MzfUntil(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, after) >= 2f; }, 5f);
            bool dead = a.HasBeenDestroyed || a.SimDescription.IsDead || a.IsDying(), burntA = !dead && MzfHas(a, BuffNames.Singed), burntB = MzfHas(b, BuffNames.Singed);
            sMzfFacts += "; at the impact the first was indoors " + MzfYes(insideAtHit) + ", then singed " + MzfYes(burntA) + ", dead " + MzfYes(dead) + "; the second singed " + MzfYes(burntB);
            if (!over) { sMzfVoid = "the meteor never fell"; return; }
            sMzfBad = reactsA && burntB;
            sMzfGood = !reactsA && insideAtHit && !burntA && !dead && burntB;
        }

        static InteractionInstance MzfStay(Sim s, Vector3 at)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(at);
            InteractionInstance order = MzfStand.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (!s.InteractionQueue.Add(order)) throw new McpException("the order to stand was refused");
            return order;
        }

        // The ground, stones and burnt tiles around the impact as they are now; undo brings them back
        static void MzfKeepGround(Vector3 hit)
        {
            LotLocation mid = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(hit, ref mid);
            Dictionary<int, float> heights = new Dictionary<int, float>();
            for (int x = -8; x <= 8; x++)
                for (int z = -8; z <= 8; z++)
                {
                    // a corner of the grid lies between the middles of its two tiles
                    Vector3 p = Vector3.Empty, q = Vector3.Empty;
                    World.GetWorldPosition(lot, new LotLocation(mid.mX + x, mid.mZ + z, 0, 0), ref p);
                    World.GetWorldPosition(lot, new LotLocation(mid.mX + x - 1, mid.mZ + z - 1, 0, 0), ref q);
                    heights[(x + 8) * 17 + z + 8] = World.GetTerrainHeight((p.x + q.x) / 2f, (p.z + q.z) / 2f);
                }
            List<RockGemMetalBase> stones = new List<RockGemMetalBase>(Queries.GetObjects<RockGemMetalBase>(hit, 25f));
            sMzfUndo.Add(delegate
            {
                foreach (Sims3.Gameplay.Objects.Fire fire in Queries.GetObjects<Sims3.Gameplay.Objects.Fire>(hit, 25f)) fire.ExtinguishFireNow(true);
                foreach (RockGemMetalBase g in Queries.GetObjects<RockGemMetalBase>(hit, 25f)) if (!stones.Contains(g)) g.Destroy();
                foreach (KeyValuePair<int, float> h in heights)
                {
                    int x = h.Key / 17 - 8, z = h.Key % 17 - 8;
                    Vector3 p = Vector3.Empty, q = Vector3.Empty;
                    World.GetWorldPosition(lot, new LotLocation(mid.mX + x, mid.mZ + z, 0, 0), ref p);
                    World.GetWorldPosition(lot, new LotLocation(mid.mX + x - 1, mid.mZ + z - 1, 0, 0), ref q);
                    if (Math.Abs(World.GetTerrainHeight((p.x + q.x) / 2f, (p.z + q.z) / 2f) - h.Value) > 0.01f) World.LotSetTerrainHeight(lot, mid.mX + x, mid.mZ + z, h.Value);
                    World.SetBurnt(lot, new LotLocation(mid.mX + x, mid.mZ + z, 0, 0), false);
                }
            });
        }
    }
}
