using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6200 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   broomstandlink_force:  a broom stands in the stand but the stand's own field is empty, as after a lot was placed from the
    //                          library; trigger parks a second broom on that lot (EA's Park). BROKEN = the second broom goes into the
    //                          taken stand (would up); FIXED = the stand knows its broom, the second one goes to the Sim's inventory.
    //   arenabroomowner_force: a broom on the arena's lot that another Sim reserved; trigger asks EA's GetMagicBroomToUse for a
    //                          Sim without a broom. BROKEN = it returns the reserved broom.
    //   arenatipowner_force:   a Sim performs at the arena for tips; trigger runs the Cleanup of a second Sim's ride that never
    //                          started, as the queue does when it is cancelled. BROKEN = the tip jar is gone.
    //                          EA wants level 5 for tips in the shipped tuning (kMinLevelForTips; 2 stands in the code): the step had 3.
    //   arenaswitchwatch_force: a Sim rides (Joy Ride); trigger runs EA's switch to Stunt Ride. BROKEN = the arena has no performer.
    //   broomlotcount_force:   trigger ends a broom flight with routeSuccess false. BROKEN = the skill counts one more lot.
    //   witchcureclean_force:  an NPC made a witch for the test with the Animal Familiar moodlet; trigger cures it.
    //                          BROKEN = the moodlet stays and the hidden broom object still exists.
    // The rides are ordered by op ready, once the Sim is free; it answers ready when he sits on the broom and orders again when the ride was
    // dropped. Before (run r22-q4) the ride was put behind what the Sim was doing, and a refusal went unseen.
    // undo destroys what the test made and gives back reservations, occults and skills.
    public static partial class Handlers
    {
        static void RegisterForceWitchBrooms()
        {
            Dispatcher.Register("broomstandlink_force", delegate (Args a) { return WtbRun(a, 0); });
            Dispatcher.Register("arenabroomowner_force", delegate (Args a) { return WtbRun(a, 1); });
            Dispatcher.Register("arenatipowner_force", delegate (Args a) { return WtbRun(a, 2); });
            Dispatcher.Register("arenaswitchwatch_force", delegate (Args a) { return WtbRun(a, 3); });
            Dispatcher.Register("broomlotcount_force", delegate (Args a) { return WtbRun(a, 4); });
            Dispatcher.Register("witchcureclean_force", delegate (Args a) { return WtbRun(a, 5); });
        }

        static readonly string[] kWtbSwitch = { "broomstandlink", "arenabroomowner", "arenatipowner", "arenaswitchwatch", "broomlotcount", "witchcureclean" };
        static readonly int[] kWtbWould = { 51000, 51003, 51006, 51009, 51012, 51015 };
        const BindingFlags kWtbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWtbBase;
        static bool sWtbSet;
        static readonly FieldInfo sWtbJar = typeof(MagicBroomArena).GetField("mTipJar", kWtbAll);
        static readonly FieldInfo sWtbPerf = typeof(MagicBroomArena).GetField("mCurrentPerformer", kWtbAll);
        static readonly FieldInfo sWtbRider = typeof(MagicBroomArena).GetField("mCurrentRider", kWtbAll);
        static readonly FieldInfo sWtbLots = typeof(BroomRidingSkill).GetField("mLotsVisited", kWtbAll);
        static readonly FieldInfo sWtbStart = typeof(MagicBroom).GetField("mSkillStartTime", kWtbAll);
        static Sim sWtbA, sWtbB;
        static MagicBroom sWtbB1, sWtbB2, sWtbHidden, sWtbGot;
        static BroomStand sWtbStand;
        static MagicBroomArena sWtbArena;
        static bool sWtbSkill, sWtbWitch, sWtbReserved, sWtbHeld;
        static InteractionInstance sWtbRiding;
        static int sWtbLotsBefore;

        static bool WtbHas<T>(Sim s) where T : class, IGameObject { return s.Inventory != null && s.Inventory.AmountIn<T>() > 0; }

        // An adult NPC on a lot without an occult, a broom, a wand or a reserved vehicle.
        static Sim WtbNpc(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Parent == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.GetReservedVehicle() == null && !WtbHas<MagicBroom>(s) && !WtbHas<MagicWand>(s) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) return s;
            throw new McpException("no adult NPC without an occult, a broom and a reserved vehicle on a lot");
        }

        static MagicBroom WtbBroom()
        {
            MagicBroom b = GlobalFunctions.CreateObjectOutOfWorld("magicBroomVacuum", ProductVersion.EP7, null, null) as MagicBroom;
            if (b == null) throw new McpException("force: magicBroomVacuum could not be created (EP7 needed)");
            return b;
        }

        static InteractionInstance WtbRide(InteractionDefinition def, Sim s)
        {
            return def.CreateInstance(sWtbArena, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true);
        }

        static object WtbRun(Args a, int part)
        {
            RequireLive();
            string sw = kWtbSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WtbUndo(); sWtbSet = true; WtbSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWtbSet; WtbUndo(); return r; }
            if (!sWtbSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "ready") { r["ready"] = part != 2 && part != 3 || WtbRides(part); r["doing"] = "" + sWtbA.CurrentInteraction; return r; }
            if (op == "trigger") { sWtbBase = (int[])c.Clone(); WtbTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|read|undo");
            if (sWtbBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWtbWould[part];
            int would = c[ws] - sWtbBase[ws], fixd = c[ws + 1] - sWtbBase[ws + 1], err = c[ws + 2] - sWtbBase[ws + 2];
            bool bug;
            string detail = WtbRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WtbSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWtbSwitch[part];
            if (part == 0)
            {
                foreach (BroomStand s in Sims3.Gameplay.Queries.GetObjects<BroomStand>()) if (s != null && s.InWorld && s.ReservedBroom == null) { sWtbStand = s; break; }
                if (sWtbStand == null) throw new McpException(sw + "_force: no empty broom stand (the repro's buy_object step buys one)");
                sWtbA = WtbNpc(null);
                sWtbB1 = WtbBroom(); sWtbB2 = WtbBroom();
                sWtbStand.ParkBroom(sWtbB1, false);  // in the slot, and nothing in the stand's field
                sWtbB1.AddToWorld();
                if (sWtbStand.GetContainedObject(BroomStand.GetContainmentSlot(sWtbB1)) != sWtbB1) throw new McpException(sw + "_force: the broom is not in the stand's slot");
                r["lot"] = sWtbStand.LotCurrent.Name;
                return;
            }
            if (part >= 1 && part <= 3)
            {
                foreach (MagicBroomArena s in Sims3.Gameplay.Queries.GetObjects<MagicBroomArena>()) if (s != null && s.InWorld && !s.InUse) { sWtbArena = s; break; }
                if (sWtbArena == null) throw new McpException(sw + "_force: no free Magic Broom Arena (the repro's buy_object step buys one)");
            }
            sWtbA = WtbNpc(null);
            r["sim"] = sWtbA.FullName;
            if (part == 5)
            {
                if (!sWtbA.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException(sw + "_force: could not make " + sWtbA.FullName + " a witch for the test");
                sWtbWitch = true;
                sWtbHidden = sWtbA.Inventory.Find<HiddenAdultBroom>();
                sWtbA.BuffManager.AddElement(BuffNames.AnimalFamiliar, Origin.FromFamiliar);
                if (sWtbHidden == null || !sWtbA.BuffManager.HasElement(BuffNames.AnimalFamiliar)) throw new McpException(sw + "_force: no hidden broom or no Animal Familiar moodlet");
                return;
            }
            sWtbB1 = WtbBroom();
            if (part == 1)
            {
                sWtbB = WtbNpc(sWtbA);
                // EA skips brooms that cost nothing, and this one (a reward) may
                if (sWtbB1.Cost == 0) typeof(GameObject).GetField("mIntPrice", kWtbAll).SetValue(sWtbB1, 1000);
                sWtbB1.SetPosition(sWtbArena.Position + new Vector3(0f, 0f, 3f)); sWtbB1.AddToWorld();
                sWtbB.SetReservedVehicle(sWtbB1); sWtbB1.mReservingSim = sWtbB; sWtbReserved = true;
                if (!sWtbB1.Reserved || sWtbB1.LotCurrent != sWtbArena.LotCurrent) throw new McpException(sw + "_force: the broom is not reserved, or not on the arena's lot");
                return;
            }
            sWtbSkill = !sWtbA.SkillManager.HasElement(SkillNames.BroomRiding);
            if (sWtbSkill) sWtbA.SkillManager.AddElement(SkillNames.BroomRiding);
            if (part == 4)
            {
                BroomRidingSkill k = sWtbA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding);
                if (k == null || sWtbLots == null || sWtbStart == null) throw new McpException(sw + "_force: no broom skill");
                sWtbLotsBefore = k.GetNumLotsVisited();
                return;
            }
            sWtbA.SkillManager.GetElement(SkillNames.BroomRiding).ForceSkillLevelUp(Math.Max(MagicBroomArena.kMinLevelForStunts, MagicBroomArena.kMinLevelForTips));
            if (!sWtbA.Inventory.TryToAdd(sWtbB1)) throw new McpException(sw + "_force: the broom does not fit in the inventory");
            if (part == 2) sWtbB = WtbNpc(sWtbA);
            sWtbA.Autonomy.IncrementAutonomyDisabled(); sWtbHeld = true;
            sWtbA.InteractionQueue.CancelAllInteractions();  // op ready orders the ride when he is free
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason
        static void WtbPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i)) throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why);
        }

        // the ride has begun; ordered when the Sim is free, and again when it was dropped
        static bool WtbRides(int part)
        {
            if (sWtbRider.GetValue(sWtbArena) == (object)sWtbA) return true;
            if (sWtbA.InteractionQueue.Count > 0) return false;
            sWtbA.SetPosition(sWtbArena.GetPositionOfSlot(Slot.RoutingSlot_1));
            sWtbRiding = WtbRide(part == 2 ? sWtbArena.TipRideDef() : sWtbArena.JoyRideDef(), sWtbA);
            WtbPush(sWtbA, sWtbRiding);
            return false;
        }

        static void WtbTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0) { sWtbB2.Park(sWtbStand.LotCurrent, sWtbA); return; }
            if (part == 1) { bool inv; sWtbGot = sWtbArena.GetMagicBroomToUse(sWtbA, out inv); r["fromInventory"] = inv; return; }
            if (part == 2 || part == 3)
            {
                if (sWtbRider.GetValue(sWtbArena) != (object)sWtbA) throw new McpException(kWtbSwitch[part] + "_force: the ride has not started (rider " + sWtbRider.GetValue(sWtbArena) + ")");
            }
            if (part == 2)
            {
                if (sWtbJar.GetValue(sWtbArena) == null) throw new McpException("arenatipowner_force: no tip jar");
                WtbRide(sWtbArena.JoyRideDef(), sWtbB).Cleanup();
                return;
            }
            if (part == 3)
            {
                const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo get = typeof(MagicBroomArena).GetNestedType("ChangeRideType", nb).GetMethod("GetDefinition", kWtbAll);
                InteractionDefinition def = (InteractionDefinition)get.Invoke(null, new object[] { Enum.ToObject(typeof(MagicBroomArena).GetNestedType("BroomRideType", nb), 2), false });
                r["ran"] = def.CreateInstance(sWtbArena, sWtbA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).RunInteraction();
                return;
            }
            if (part == 4)
            {
                sWtbB1.Driver = sWtbA;
                sWtbStart.SetValue(sWtbB1, Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes));
                try { sWtbB1.OnRouteFinished(null, false, false); }  // a flight that failed: EA reads no route then
                finally { sWtbB1.Driver = null; }
                return;
            }
            sWtbA.OccultManager.RemoveOccultType(OccultTypes.Witch); sWtbWitch = false;
        }

        // What the broom stand step needs and no longer has.
        static string WtbGone()
        {
            List<string> l = new List<string>();
            if (sWtbStand == null) l.Add("the stand"); else if (sWtbStand.HasBeenDestroyed) l.Add("the stand (destroyed)");
            if (sWtbB1 == null) l.Add("the first broom"); else if (sWtbB1.HasBeenDestroyed) l.Add("the first broom (destroyed)");
            if (sWtbB2 == null) l.Add("the second broom"); else if (sWtbB2.HasBeenDestroyed) l.Add("the second broom (destroyed)");
            if (sWtbA == null) l.Add("the NPC"); else if (sWtbA.HasBeenDestroyed) l.Add("the NPC (destroyed)"); else if (sWtbA.Inventory == null) l.Add("the NPC's inventory");
            return string.Join(", ", l.ToArray());
        }

        static string WtbRead(int part, out bool bug)
        {
            if (part == 0)
            {
                string gone = WtbGone();  // seen once in the second round (r22-asn5): a null here between trigger and read
                if (sWtbStand == null || sWtbB1 == null || sWtbB2 == null) throw new McpException("broomstandlink_force: gone before the read: " + gone);
                bug = sWtbStand.ReservedBroom != sWtbB1;
                return "stand linked to " + (sWtbStand.ReservedBroom == sWtbB1 ? "its broom" : sWtbStand.ReservedBroom == sWtbB2 ? "the second broom" : "none") + ", second broom " + (sWtbB2.Parent == sWtbStand ? "in the taken stand" : sWtbA != null && sWtbA.Inventory != null && sWtbA.Inventory.Contains(sWtbB2) ? "in the inventory" : "elsewhere")
                    + (gone.Length > 0 ? ", gone: " + gone : "");
            }
            if (part == 1)
            {
                bug = sWtbGot == sWtbB1;
                return sWtbA.FullName + " gets " + (bug ? "the broom " + sWtbB.FullName + " reserved" : sWtbGot == null ? "no broom" : sWtbGot.GetType().Name);
            }
            if (part == 2)
            {
                GameObject jar = sWtbJar.GetValue(sWtbArena) as GameObject;
                bug = jar == null || jar.HasBeenDestroyed;
                return sWtbA.FullName + " performs, tip jar " + (bug ? "destroyed" : "kept");
            }
            if (part == 3)
            {
                bug = sWtbPerf.GetValue(sWtbArena) == null;
                return sWtbA.FullName + " on a stunt ride, performer " + (bug ? "none" : "set");
            }
            if (part == 4)
            {
                int n = sWtbA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding).GetNumLotsVisited();
                bug = n > sWtbLotsBefore;
                return sWtbA.FullName + ", lots visited " + sWtbLotsBefore + " -> " + n + " after a failed flight";
            }
            bool fam = sWtbA.BuffManager.HasElement(BuffNames.AnimalFamiliar), left = !sWtbHidden.HasBeenDestroyed;
            bug = fam || left;
            return sWtbA.FullName + " cured, Animal Familiar " + (fam ? "kept" : "gone") + ", hidden broom object " + (left ? "left over" : "destroyed");
        }

        static void WtbUndo()
        {
            if (sWtbA != null && !sWtbA.HasBeenDestroyed)
            {
                if (sWtbHeld) sWtbA.Autonomy.DecrementAutonomyDisabled();
                if (sWtbRiding != null) sWtbA.InteractionQueue.CancelAllInteractions();
                if (sWtbWitch) sWtbA.OccultManager.RemoveOccultType(OccultTypes.Witch);
                if (sWtbHidden != null)
                {
                    sWtbA.BuffManager.RemoveElement(BuffNames.AnimalFamiliar);
                    foreach (MagicWand w in sWtbA.Inventory.FindAll<MagicWand>(false)) { sWtbA.Inventory.RemoveByForce(w); w.Destroy(); }  // it had none before
                }
                if (sWtbSkill) sWtbA.SkillManager.RemoveElement(SkillNames.BroomRiding);
                else if (sWtbLots != null && sWtbB1 != null && sWtbA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding) != null)
                    ((List<Lot>)sWtbLots.GetValue(sWtbA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding))).RemoveAll(delegate (Lot l) { return l == null; });
            }
            if (sWtbReserved && sWtbB != null && !sWtbB.HasBeenDestroyed && sWtbB.GetReservedVehicle() == sWtbB1) sWtbB.SetReservedVehicle(null);
            if (sWtbStand != null) sWtbStand.ReservedBroom = null;
            foreach (MagicBroom b in new MagicBroom[] { sWtbB1, sWtbB2, sWtbHidden })
                if (b != null && !b.HasBeenDestroyed)
                {
                    if (b.InInventory && b.ItemComp != null && b.ItemComp.InventoryParent != null) b.ItemComp.InventoryParent.RemoveByForce(b);
                    b.UnParent();
                    b.Destroy();
                }
            sWtbA = sWtbB = null; sWtbB1 = sWtbB2 = sWtbHidden = sWtbGot = null; sWtbStand = null; sWtbArena = null;
            sWtbSkill = sWtbWitch = sWtbReserved = sWtbHeld = false; sWtbRiding = null;
            sWtbSet = false; sWtbBase = null;
        }
    }
}
