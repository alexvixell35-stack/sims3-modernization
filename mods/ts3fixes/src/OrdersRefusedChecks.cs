using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Harness checks of OrdersRefused.cs (docs/12683). "make" makes test Sims, "force" comes some seconds later, "clean" takes them away. Test game only, never saved.
    //   litterrefuse  three cats visit three real litter boxes by EA's own action. Forced: their traits and bladder, the state of the boxes, the 50 % draw of the scare (100 %,
    //                 put back). Two are in real need (-55, below EA's limit, so only the "autonomous" mark refuses), the third is a neat cat with none. look: the two have gone
    //                 beside the box, or both orders were refused and both bladders are still low; the third has turned away in both arms.
    //   sandplay      a child on the sand of a community lot. EA's own order, with its "autonomous" mark, goes through the fix in the same way as the game's Run does; that
    //                 makes the case also with simler90's core, which repairs this line. What the code of this game does by itself is run too and printed.
    //   meteorlook    EA's own meteor shower over a woman in the open on a community lot. look: her queue, after EA's own warning step if she has not reacted before it.
    //                 A second woman stands indoors within the 20 m of the shower's call and gets that call from EA's own method: the game lets her react, so she gets the order in both arms.
    //   waitercomes   EA's SimulateRole for a cafeteria waiter on another community lot. Forced: the role. look only says where she is.
    public static partial class Fixes
    {
        delegate bool OrfRun();
        delegate void OrfCall(Sim s, ReactionBroadcaster rb);
        static readonly List<Sim> sOrfSims = new List<Sim>();
        static readonly List<LitterBox> sLtrBoxes = new List<LitterBox>();
        static readonly FieldInfo sLtrScareChance = typeof(LitterBox).GetField("kSkittishTraitScaredChance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static object sLtrScareWas;
        static MeteorShower sMlkShower;
        static FutureFoodSynthesizer sWtcPlace;
        static Role sWtcRole, sWtcRoleWas;

        // A place on this lot in the open, on sand if asked for, off the water.
        static bool OrfPlace(Lot lot, bool sand, out Vector3 place)
        {
            Vector3 mid = lot.Position;
            for (int ring = 0; ring <= 16; ring++)
                for (int x = -ring; x <= ring; x++)
                    for (int z = -ring; z <= ring; z += Math.Abs(x) == ring || ring == 0 ? 1 : 2 * ring)
                    {
                        Vector3 p = new Vector3(mid.x + 2f * x, 0f, mid.z + 2f * z);
                        p.y = World.GetTerrainHeight(p.x, p.z);
                        if (World.GetTerrainType(p) != TerrainType.LotTerrain || sand && !World.SurfaceIs(p, World.SurfaceClass.Sand)) continue;
                        if (LotManager.GetLotAtPoint(p) != lot || !World.IsPositionOutside(p)) continue;
                        place = p;
                        return true;
                    }
            place = Vector3.Invalid;
            return false;
        }

        // A community lot with such a place: the beach first. Never this lot.
        static Lot OrfLot(Lot not, bool sand, out Vector3 place)
        {
            for (int pass = sand ? 0 : 1; pass < 2; pass++)
                foreach (Lot lot in LotManager.AllLots)
                    if (lot != null && lot != not && !lot.IsWorldLot && lot.IsCommunityLot && (pass == 1 || lot.CommercialLotSubType == CommercialLotSubType.kBeach) && OrfPlace(lot, sand, out place)) return lot;
            place = Vector3.Invalid;
            return null;
        }

        // A community lot with a place in the open and one in a room, 4 to 10 m apart.
        static bool MlkPlaces(out Vector3 open, out Vector3 room)
        {
            List<Vector3> rooms = new List<Vector3>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot) continue;
                rooms.Clear();
                for (int pass = 0; pass < 2; pass++)
                    for (int x = -16; x <= 16 && (pass == 0 || rooms.Count > 0); x++)
                        for (int z = -16; z <= 16; z++)
                        {
                            Vector3 p = new Vector3(lot.Position.x + 2f * x, 0f, lot.Position.z + 2f * z);
                            p.y = pass == 0 ? World.GetLevelHeight(p.x, p.z, 0) : World.GetTerrainHeight(p.x, p.z);
                            if (LotManager.GetLotAtPoint(p) != lot || World.IsPositionOutside(p) != (pass == 1)) continue;
                            if (pass == 0) { rooms.Add(p); continue; }
                            if (World.GetTerrainType(p) != TerrainType.LotTerrain) continue;
                            foreach (Vector3 r in rooms)
                            {
                                float d = (r - p).Length();
                                if (d < 4f || d > 10f) continue;
                                open = p;
                                room = r;
                                return true;
                            }
                        }
            }
            open = room = Vector3.Invalid;
            return false;
        }

        static Sim OrfSim(CASAgeGenderFlags age, Vector3 place)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(place);
            if (s == null) return null;
            sOrfSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string OrfClean()
        {
            int bad = 0;
            try
            {
                if (sLtrScareWas != null) sLtrScareChance.SetValue(null, sLtrScareWas);
                sLtrScareWas = null;
                sLtrSeen = null;
                LtrStill(false);
                foreach (LitterBox b in sLtrBoxes) if (!b.HasBeenDestroyed) b.Cleanable.ForceClean();
                sLtrBoxes.Clear();
                if (sWtcRole != null)
                {
                    typeof(Role).GetField("mIsActive", kInstAll).SetValue(sWtcRole, false);  // it was only set, never started: nothing to end, and nobody is sent home
                    sWtcRole.RemoveSimFromRole();  // takes its daily alarms with it
                    if (sWtcPlace != null && !sWtcPlace.HasBeenDestroyed) sWtcPlace.CurrentRole = sWtcRoleWas;
                }
                MlkStop();
            }
            catch (ResetException) { throw; }
            catch (Exception) { bad++; }
            sWtcRole = sWtcRoleWas = null;
            sWtcPlace = null;
            foreach (Sim s in sOrfSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sOrfSims.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        static int OrfCount(Sim s, Type order)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType() == order) n++;
            return n;
        }

        static string OrfHead(Sim s)
        {
            InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
            return i == null ? "nothing" : i.GetType().Name;
        }

        static string OrfMake(Sim me, int slot)
        {
            Vector3 place;
            if (slot == kLtr)
            {
                for (int i = 0; i < 3; i++)
                {
                    Sim cat = Sim.MakePet(me.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                    if (cat == null) return "no cat could be made (Pets installed?); verdict: SETUP";
                    sOrfSims.Add(cat);
                    cat.Autonomy.IncrementAutonomyDisabled();
                }
                return "test Sims ready True";
            }
            if (slot == kMlk)
            {
                Vector3 room;
                if (!MlkPlaces(out place, out room)) return "no community lot with a room near a place in the open; verdict: SETUP";
                bool her = OrfSim(CASAgeGenderFlags.YoungAdult, place) != null, other = OrfSim(CASAgeGenderFlags.YoungAdult, room) != null;
                return "test Sims ready " + (her && other);
            }
            Lot not = null;
            if (slot == kWtc)
            {
                foreach (FutureFoodSynthesizer f in Queries.GetObjects<FutureFoodSynthesizer>())
                    if (f.InWorld && f.LotCurrent != null && f.LotCurrent.IsCommunityLot && !f.LotCurrent.IsWorldLot) { sWtcPlace = f; not = f.LotCurrent; break; }
                if (sWtcPlace == null) return "no food synthesizer on a community lot; verdict: SETUP";
            }
            Lot lot = OrfLot(not, slot == kSpldog, out place);
            if (lot == null) return "no community lot with a place " + (slot == kSpldog ? "on sand" : "in the open") + "; verdict: SETUP";
            return "test Sims ready " + (OrfSim(slot == kSpldog ? CASAgeGenderFlags.Child : CASAgeGenderFlags.YoungAdult, place) != null) + " on a lot of kind " + lot.CommercialLotSubType;
        }

        // ---- litterrefuse --------------------------------------------------------------------------------------------------

        static string LtrSend(Sim cat, LitterBox box, TraitNames trait, float bladder)
        {
            cat.TraitManager.RemoveAllElements();  // a full list refuses the trait without a word
            cat.TraitManager.AddElement(trait);
            cat.Motives.SetValue(CommodityKind.Bladder, bladder);
            cat.InteractionQueue.CancelAllInteractions();
            InteractionInstance visit = ((InteractionDefinition)sLtrUse.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null))
                .CreateInstance(box, cat, new InteractionPriority(InteractionPriorityLevel.High), true, true);
            bool sent = cat.InteractionQueue.Add(visit);
            return !cat.HasTrait(trait) ? "no trait " + trait : !sent ? "the visit was refused" : null;
        }

        static readonly List<Sim> sLtrStill = new List<Sim>();

        // The family cleans the boxes and talks to the cats: during the test nobody else at home starts anything by himself.
        static void LtrStill(bool on)
        {
            foreach (Sim s in sLtrStill) if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sLtrStill.Clear();
            if (!on) return;
            foreach (Sim s in Sim.ActiveActor.LotHome.GetAllActors())
            {
                if (s == null || sOrfSims.Contains(s) || s.Autonomy == null) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
                sLtrStill.Add(s);
            }
        }

        static string LtrForce(Sim me)
        {
            LtrStill(true);
            sLtrBoxes.Clear();
            foreach (LitterBox b in me.LotHome.GetObjects<LitterBox>()) if (!(bool)b.GetType().GetProperty("IsUber", kInstAll).GetValue(b, null) && b.Cleanable != null && !b.InUse) sLtrBoxes.Add(b);
            if (sLtrBoxes.Count < 3 || sLtrScareChance == null) return "litter boxes at home " + sLtrBoxes.Count + " (3 needed), draw of the scare found " + (sLtrScareChance != null) + "; verdict: SETUP";
            if (sLtrScareWas == null) sLtrScareWas = sLtrScareChance.GetValue(null);
            sLtrScareChance.SetValue(null, 100f);
            sLtrBoxes[0].Cleanable.ForceDirty();
            sLtrBoxes[1].Cleanable.ForceClean();
            sLtrBoxes[2].Cleanable.ForceDirty();
            foreach (int i in new int[] { 0, 2 })
                if (sLtrBoxes[i].Cleanable.VisualDirtyState != Sims3.Gameplay.ObjectComponents.CleanableComponent.DirtyState.VeryDirty) return "box " + i + " is " + sLtrBoxes[i].Cleanable.VisualDirtyState + "; verdict: SETUP";
            sLtrSeen = new List<Sim>();
            sLtrTries[0] = sLtrTries[1] = sLtrTries[2] = 0;
            sLtrWhy = "";
            string a = LtrSend(sOrfSims[0], sLtrBoxes[0], TraitNames.ProudPet, -55f), d = LtrSend(sOrfSims[1], sLtrBoxes[1], TraitNames.SkittishPet, -55f), n = LtrSend(sOrfSims[2], sLtrBoxes[2], TraitNames.NeatPet, 80f);
            return "a proud cat sent to a very dirty box, a skittish one to a clean box, both in need, and a neat one without need to a very dirty box: " + (a == null && d == null && n == null ? "ready True" : (a ?? d ?? n) + "; verdict: SETUP");
        }

        static readonly int[] sLtrTries = new int[3];
        static string sLtrWhy = "";

        static string LtrLook(Sim me)
        {
            int[] c = PatchCounters();
            // a visit that ended on the way (no way to the box at that moment, a reaction to another pet) is sent again, three times at most
            for (int i = 0; i < 3 && sLtrSeen != null; i++)
            {
                Sim cat = sOrfSims[i];
                if (sLtrSeen.Contains(cat) || OrfCount(cat, sLtrUse) > 0 || sLtrTries[i] >= 3) continue;
                sLtrTries[i]++;
                sLtrWhy += "; cat " + i + " came back without a look (" + cat.ExitReason + ", bladder " + (int)cat.Motives.GetValue(CommodityKind.Bladder) + ", box in use " + sLtrBoxes[i].InUse + ", " + sLtrBoxes[i].Cleanable.VisualDirtyState + "), sent again";
                if (i != 1) sLtrBoxes[i].Cleanable.ForceDirty(); else sLtrBoxes[1].Cleanable.ForceClean();
                string no = LtrSend(cat, sLtrBoxes[i], i == 0 ? TraitNames.ProudPet : i == 1 ? TraitNames.SkittishPet : TraitNames.NeatPet, i == 2 ? 80f : -55f);
                if (no != null) sLtrWhy += ": " + no;
            }
            float a = sOrfSims[0].Motives.GetValue(CommodityKind.Bladder), b = sOrfSims[1].Motives.GetValue(CommodityKind.Bladder);
            bool relieved = a > 50f && b > 50f, waiting = a < -40f && b < -40f, away = c[kLtr + 3] == 1 && OrfCount(sOrfSims[2], typeof(Sim.CatPee)) == 0;
            string line = "refused orders " + c[kLtr] + ", orders made here " + c[kLtr + 1] + "; the proud cat has gone " + (a > 50f) + ", the skittish cat has gone " + (b > 50f) + ", the neat cat without need has turned away " + away;
            if (c[kLtr] > 2 || c[kLtr + 1] > 2) return line + "; verdict: WRONG";
            if (away && c[kLtr] == 2 && waiting) return line + "; verdict: BROKEN";
            if (away && c[kLtr + 1] == 2 && relieved) return line + "; verdict: FIXED";
            return line + "; they are at " + OrfHead(sOrfSims[0]) + ", " + OrfHead(sOrfSims[1]) + " and " + OrfHead(sOrfSims[2]) + ", bladders " + (int)a + ", " + (int)b + " and " + (int)sOrfSims[2].Motives.GetValue(CommodityKind.Bladder) + ", turned away without need " + c[kLtr + 3] + sLtrWhy + "; verdict: SETUP";
        }

        // ---- sandplay ------------------------------------------------------------------------------------------------------

        static string SpldogForce()
        {
            Sim child = sOrfSims[0];
            InteractionQueue q = child.InteractionQueue;
            InteractionInstance self = ((InteractionDefinition)Terrain.AutonomousPlayInSand.Singleton).CreateInstance(child, child, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            q.CancelAllInteractions();
            bool sand = World.SurfaceIs(child.Position, World.SurfaceClass.Sand), can = SpldogOrder(self, false).Test();
            if (!sand || !can || !self.Autonomous) return "child on sand " + sand + ", could play if told to " + can + ", doing so by herself " + self.Autonomous + "; verdict: SETUP";
            bool run = ((OrfRun)Bind(typeof(OrfRun), self, typeof(Terrain.AutonomousPlayInSand).GetMethod("Run", kInstAll)))();
            int byGame = OrfCount(child, typeof(Terrain.PlayInSand));
            q.CancelAllInteractions();
            if (OrfCount(child, typeof(Terrain.PlayInSand)) != 0) return "the queue could not be cleared; verdict: SETUP";
            bool ea = q.PushAsContinuation(SpldogOrder(self, true), false);  // EA's line
            bool now = SpldogStart(self, ea);
            int n = OrfCount(child, typeof(Terrain.PlayInSand));
            q.CancelAllInteractions();
            return "a child on sand: the game's own order taken " + ea + ", starts to play " + now + ", orders to play " + n + "; verdict: "
                + (ea || now != (n == 1) ? "WRONG" : now ? "FIXED" : "BROKEN") + "; (as this game runs it, core mods and fix together: " + run + ", orders " + byGame + ")";
        }

        // ---- meteorlook ----------------------------------------------------------------------------------------------------

        static void MlkStop()
        {
            if (sMlkShower != null && !sMlkShower.HasBeenDestroyed) { sMlkShower.StopBroadcasterAndAlarm(); sMlkShower.Destroy(); }
            sMlkShower = null;
        }

        static string MlkForce()
        {
            Sim her = sOrfSims[0];
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "Into the Future is not installed; verdict: SETUP";
            if (!her.IsOutside || her.LotCurrent == null || !her.LotCurrent.IsCommunityLot) return "woman in the open " + her.IsOutside + ", on a community lot " + (her.LotCurrent != null && her.LotCurrent.IsCommunityLot) + "; verdict: SETUP";
            if (EpSwapCount(typeof(MlkTestHook)) == 0 || EpSwapCount(typeof(MlkHook)) == 0) return "both hooks are in False; verdict: SETUP";
            if (sOrfSims[1].IsOutside) return "the second woman is indoors False; verdict: SETUP";
            her.InteractionQueue.CancelAllInteractions();
            MeteorShower.TriggerMeteorShowerEvent(her.Position);
            return "a meteor shower over a woman in the open on a community lot, another one indoors, ready True";
        }

        static string MlkLook()
        {
            int[] c = PatchCounters();
            Sim her = sOrfSims[0], inside = sOrfSims[1];
            sMlkShower = null;
            foreach (MeteorShower m in Queries.GetObjects<MeteorShower>(her.Position, 40f)) if (!m.mHasImpacted) sMlkShower = m;
            if (sMlkShower == null) return "no meteor shower near her; verdict: SETUP";
            bool lot = sMlkShower.LotCurrent != null && !sMlkShower.LotCurrent.IsWorldLot && sMlkShower.LotCurrent != her.LotHome;
            if (!lot || !her.IsOutside) { MlkStop(); return "shower on a lot that is not her home " + lot + ", she is in the open " + her.IsOutside + "; verdict: SETUP"; }
            bool flag = (MlkFlags(MlkTuning(sMlkShower)) & sMlkAll) != 0;
            ReactionBroadcaster call = typeof(MeteorShower).GetField("mMeteorShowerReactionBroadcaster", kInstAll).GetValue(sMlkShower) as ReactionBroadcaster;
            float far = (inside.Position - sMlkShower.Position).Length();
            if (call == null || inside.IsOutside || far >= 20f) { MlkStop(); return "the shower calls Sims " + (call != null) + ", the second woman is indoors " + !inside.IsOutside + ", " + (int)far + " m from it (below 20 needed); verdict: SETUP"; }
            ((OrfCall)Delegate.CreateDelegate(typeof(OrfCall), typeof(MeteorShower).GetMethod("MeteorShowerReactionCallback", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)))(inside, call);  // EA's call to everybody within 20 m
            bool runs = OrfCount(inside, sMlkReact) > 0;
            bool early = OrfCount(her, sMlkReact) > 0, near = true;
            if (!early)
            {
                her.SetPosition(sMlkShower.Position + new Vector3(1f, 0f, 0f));
                near = false;
                foreach (Sim s in Queries.GetObjects<Sim>(sMlkShower.Position, MeteorShower.kMeteorShowerCraterRadius)) near |= s == her;
                sMlkShower.MeteorShowerUpdateReactionsCallback();  // EA's warning step, as its alarm calls it
            }
            bool reacts = OrfCount(her, sMlkReact) > 0;
            MlkStop();
            if (!near) return "she is not below it; verdict: SETUP";
            return "allowed on other lots " + flag + ", she reacts to the shower " + reacts + ", the woman indoors on the same lot reacts as in the game " + runs + "; verdict: " + (reacts != flag || !runs ? "WRONG" : reacts ? "FIXED" : "BROKEN") + (early ? " (before the warning step)" : "") + "; indoors " + (int)far + " m from it, orders refused to Sims indoors on another lot " + c[kMlk + 3];
        }

        // ---- waitercomes ---------------------------------------------------------------------------------------------------

        static string WtcForce()
        {
            Sim her = sOrfSims[0];
            SimDescription d = her.SimDescription;
            RoleData data = RoleData.GetDataForCurrentWorld(Role.RoleType.CafeteriaWaiter, true) ?? RoleData.GetData(Role.RoleType.CafeteriaWaiter, WorldName.FutureWorld);
            if (data == null || sWtcPlace == null || sWtcPlace.HasBeenDestroyed) return "the role is known " + (data != null) + ", food synthesizer there " + (sWtcPlace != null) + "; verdict: SETUP";
            her.InteractionQueue.CancelAllInteractions();
            sWtcRoleWas = sWtcPlace.CurrentRole;
            sWtcRole = new CafeteriaWaiter(data, d, sWtcPlace);
            d.AssignedRole = sWtcRole;
            sWtcPlace.CurrentRole = sWtcRole;
            typeof(Role).GetField("mIsActive", kInstAll).SetValue(sWtcRole, true);
            Lot work = sWtcPlace.LotCurrent;
            bool away = her.LotCurrent != null && her.LotCurrent != work && her.LotCurrent.IsCommunityLot, active = d.HasActiveRole && sWtcRole.RoleGivingObject == sWtcPlace && sWtcRole.SimInRole == her;
            if (!away || !active) return "waiter on another community lot " + away + ", role active " + active + "; verdict: SETUP";
            sWtcRole.SimulateRole(30f);
            sWtcRole.SimulateRole(30f);  // the next round of the role, half an hour later: still one order
            int come = 0, all = 0;
            foreach (InteractionInstance i in her.InteractionQueue.InteractionList) { all++; if (i is VisitCommunityLot && i.Target == work) come++; }
            return "a cafeteria waiter on another community lot, two rounds of the role: orders " + all + ", to come to the cafeteria " + come + "; verdict: " + (all == 0 ? "BROKEN" : all == 1 && come == 1 ? "FIXED" : "WRONG");
        }

        static string WtcLook()
        {
            Sim her = sOrfSims[0];
            return "she is at the cafeteria " + (sWtcPlace != null && her.LotCurrent == sWtcPlace.LotCurrent) + ", doing " + OrfHead(her);
        }

        static object OrfCheck(string sw, string what, int slot, int sims)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += OrfClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "no selected Sim on its home lot; verdict: SETUP";
                else if (what == "make")
                {
                    OrfClean();
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += OrfMake(me, slot);
                }
                else if (sOrfSims.Count < sims) line += "\"make\" comes first; verdict: SETUP";
                else if (sOrfSims[0].HasBeenDestroyed || sOrfSims[sims - 1].HasBeenDestroyed) line += "the test Sim is gone; verdict: SETUP";
                else if (what == "force") line += slot == kLtr ? LtrForce(me) : slot == kSpldog ? SpldogForce() : slot == kMlk ? MlkForce() : WtcForce();
                else if (what == "look" && slot != kSpldog) line += slot == kLtr ? LtrLook(me) : slot == kMlk ? MlkLook() : WtcLook();
                else line += "unknown word; verdict: SETUP";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object LitterRefuseCheck(string what) { return OrfCheck("litterrefuse", what, kLtr, 3); }
        public static object SandPlayCheck(string what) { return OrfCheck("sandplay", what, kSpldog, 1); }
        public static object MeteorLookCheck(string what) { return OrfCheck("meteorlook", what, kMlk, 2); }
        public static object WaiterComesCheck(string what) { return OrfCheck("waitercomes", what, kWtc, 1); }
    }
}
