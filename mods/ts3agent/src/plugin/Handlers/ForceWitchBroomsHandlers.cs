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
            Dispatcher.Register("broomstandlink_force", delegate (Args a) { return WbfRun(a, 0); });
            Dispatcher.Register("arenabroomowner_force", delegate (Args a) { return WbfRun(a, 1); });
            Dispatcher.Register("arenatipowner_force", delegate (Args a) { return WbfRun(a, 2); });
            Dispatcher.Register("arenaswitchwatch_force", delegate (Args a) { return WbfRun(a, 3); });
            Dispatcher.Register("broomlotcount_force", delegate (Args a) { return WbfRun(a, 4); });
            Dispatcher.Register("witchcureclean_force", delegate (Args a) { return WbfRun(a, 5); });
        }

        static readonly string[] kWbfSwitch = { "broomstandlink", "arenabroomowner", "arenatipowner", "arenaswitchwatch", "broomlotcount", "witchcureclean" };
        static readonly int[] kWbfWould = { 51000, 51003, 51006, 51009, 51012, 51015 };
        const BindingFlags kWbfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWbfBase;
        static bool sWbfSet;
        static readonly FieldInfo sWbfJar = typeof(MagicBroomArena).GetField("mTipJar", kWbfAll);
        static readonly FieldInfo sWbfPerf = typeof(MagicBroomArena).GetField("mCurrentPerformer", kWbfAll);
        static readonly FieldInfo sWbfRider = typeof(MagicBroomArena).GetField("mCurrentRider", kWbfAll);
        static readonly FieldInfo sWbfLots = typeof(BroomRidingSkill).GetField("mLotsVisited", kWbfAll);
        static readonly FieldInfo sWbfStart = typeof(MagicBroom).GetField("mSkillStartTime", kWbfAll);
        static Sim sWbfA, sWbfB;
        static MagicBroom sWbfB1, sWbfB2, sWbfHidden, sWbfGot;
        static BroomStand sWbfStand;
        static MagicBroomArena sWbfArena;
        static bool sWbfSkill, sWbfWitch, sWbfReserved, sWbfHeld;
        static InteractionInstance sWbfRiding;
        static int sWbfLotsBefore;

        static bool WbfHas<T>(Sim s) where T : class, IGameObject { return s.Inventory != null && s.Inventory.AmountIn<T>() > 0; }

        // An adult NPC on a lot without an occult, a broom, a wand or a reserved vehicle.
        static Sim WbfNpc(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && !s.IsSleeping && !s.SimInRabbitHolePosture && s.Parent == null && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && s.Service == null && s.SimDescription.AssignedRole == null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && s.GetReservedVehicle() == null && !WbfHas<MagicBroom>(s) && !WbfHas<MagicWand>(s) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) return s;
            throw new McpException("no adult NPC without an occult, a broom and a reserved vehicle on a lot");
        }

        static MagicBroom WbfBroom()
        {
            MagicBroom b = GlobalFunctions.CreateObjectOutOfWorld("magicBroomVacuum", ProductVersion.EP7, null, null) as MagicBroom;
            if (b == null) throw new McpException("force: magicBroomVacuum could not be created (EP7 needed)");
            return b;
        }

        static InteractionInstance WbfRide(InteractionDefinition def, Sim s)
        {
            return def.CreateInstance(sWbfArena, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true);
        }

        static object WbfRun(Args a, int part)
        {
            RequireLive();
            string sw = kWbfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WbfUndo(); sWbfSet = true; WbfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWbfSet; WbfUndo(); return r; }
            if (!sWbfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 51017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "ready") { r["ready"] = part != 2 && part != 3 || WbfRides(part); r["doing"] = "" + sWbfA.CurrentInteraction; return r; }
            if (op == "trigger") { sWbfBase = (int[])c.Clone(); WbfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|read|undo");
            if (sWbfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWbfWould[part];
            int would = c[ws] - sWbfBase[ws], fixd = c[ws + 1] - sWbfBase[ws + 1], err = c[ws + 2] - sWbfBase[ws + 2];
            bool bug;
            string detail = WbfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WbfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWbfSwitch[part];
            if (part == 0)
            {
                foreach (BroomStand s in Sims3.Gameplay.Queries.GetObjects<BroomStand>()) if (s != null && s.InWorld && s.ReservedBroom == null) { sWbfStand = s; break; }
                if (sWbfStand == null) throw new McpException(sw + "_force: no empty broom stand (the repro's buy_object step buys one)");
                sWbfA = WbfNpc(null);
                sWbfB1 = WbfBroom(); sWbfB2 = WbfBroom();
                sWbfStand.ParkBroom(sWbfB1, false);  // in the slot, and nothing in the stand's field
                sWbfB1.AddToWorld();
                if (sWbfStand.GetContainedObject(BroomStand.GetContainmentSlot(sWbfB1)) != sWbfB1) throw new McpException(sw + "_force: the broom is not in the stand's slot");
                r["lot"] = sWbfStand.LotCurrent.Name;
                return;
            }
            if (part >= 1 && part <= 3)
            {
                foreach (MagicBroomArena s in Sims3.Gameplay.Queries.GetObjects<MagicBroomArena>()) if (s != null && s.InWorld && !s.InUse) { sWbfArena = s; break; }
                if (sWbfArena == null) throw new McpException(sw + "_force: no free Magic Broom Arena (the repro's buy_object step buys one)");
            }
            sWbfA = WbfNpc(null);
            r["sim"] = sWbfA.FullName;
            if (part == 5)
            {
                if (!sWbfA.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false)) throw new McpException(sw + "_force: could not make " + sWbfA.FullName + " a witch for the test");
                sWbfWitch = true;
                sWbfHidden = sWbfA.Inventory.Find<HiddenAdultBroom>();
                sWbfA.BuffManager.AddElement(BuffNames.AnimalFamiliar, Origin.FromFamiliar);
                if (sWbfHidden == null || !sWbfA.BuffManager.HasElement(BuffNames.AnimalFamiliar)) throw new McpException(sw + "_force: no hidden broom or no Animal Familiar moodlet");
                return;
            }
            sWbfB1 = WbfBroom();
            if (part == 1)
            {
                sWbfB = WbfNpc(sWbfA);
                // EA skips brooms that cost nothing, and this one (a reward) may
                if (sWbfB1.Cost == 0) typeof(GameObject).GetField("mIntPrice", kWbfAll).SetValue(sWbfB1, 1000);
                sWbfB1.SetPosition(sWbfArena.Position + new Vector3(0f, 0f, 3f)); sWbfB1.AddToWorld();
                sWbfB.SetReservedVehicle(sWbfB1); sWbfB1.mReservingSim = sWbfB; sWbfReserved = true;
                if (!sWbfB1.Reserved || sWbfB1.LotCurrent != sWbfArena.LotCurrent) throw new McpException(sw + "_force: the broom is not reserved, or not on the arena's lot");
                return;
            }
            sWbfSkill = !sWbfA.SkillManager.HasElement(SkillNames.BroomRiding);
            if (sWbfSkill) sWbfA.SkillManager.AddElement(SkillNames.BroomRiding);
            if (part == 4)
            {
                BroomRidingSkill k = sWbfA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding);
                if (k == null || sWbfLots == null || sWbfStart == null) throw new McpException(sw + "_force: no broom skill");
                sWbfLotsBefore = k.GetNumLotsVisited();
                return;
            }
            sWbfA.SkillManager.GetElement(SkillNames.BroomRiding).ForceSkillLevelUp(Math.Max(MagicBroomArena.kMinLevelForStunts, MagicBroomArena.kMinLevelForTips));
            if (!sWbfA.Inventory.TryToAdd(sWbfB1)) throw new McpException(sw + "_force: the broom does not fit in the inventory");
            if (part == 2) sWbfB = WbfNpc(sWbfA);
            sWbfA.Autonomy.IncrementAutonomyDisabled(); sWbfHeld = true;
            sWbfA.InteractionQueue.CancelAllInteractions();  // op ready orders the ride when he is free
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason
        static void WbfPush(Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i)) throw new McpException("force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why);
        }

        // the ride has begun; ordered when the Sim is free, and again when it was dropped
        static bool WbfRides(int part)
        {
            if (sWbfRider.GetValue(sWbfArena) == (object)sWbfA) return true;
            if (sWbfA.InteractionQueue.Count > 0) return false;
            sWbfA.SetPosition(sWbfArena.GetPositionOfSlot(Slot.RoutingSlot_1));
            sWbfRiding = WbfRide(part == 2 ? sWbfArena.TipRideDef() : sWbfArena.JoyRideDef(), sWbfA);
            WbfPush(sWbfA, sWbfRiding);
            return false;
        }

        static void WbfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0) { sWbfB2.Park(sWbfStand.LotCurrent, sWbfA); return; }
            if (part == 1) { bool inv; sWbfGot = sWbfArena.GetMagicBroomToUse(sWbfA, out inv); r["fromInventory"] = inv; return; }
            if (part == 2 || part == 3)
            {
                if (sWbfRider.GetValue(sWbfArena) != (object)sWbfA) throw new McpException(kWbfSwitch[part] + "_force: the ride has not started (rider " + sWbfRider.GetValue(sWbfArena) + ")");
            }
            if (part == 2)
            {
                if (sWbfJar.GetValue(sWbfArena) == null) throw new McpException("arenatipowner_force: no tip jar");
                WbfRide(sWbfArena.JoyRideDef(), sWbfB).Cleanup();
                return;
            }
            if (part == 3)
            {
                const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
                MethodInfo get = typeof(MagicBroomArena).GetNestedType("ChangeRideType", nb).GetMethod("GetDefinition", kWbfAll);
                InteractionDefinition def = (InteractionDefinition)get.Invoke(null, new object[] { Enum.ToObject(typeof(MagicBroomArena).GetNestedType("BroomRideType", nb), 2), false });
                r["ran"] = def.CreateInstance(sWbfArena, sWbfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true).RunInteraction();
                return;
            }
            if (part == 4)
            {
                sWbfB1.Driver = sWbfA;
                sWbfStart.SetValue(sWbfB1, Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Minutes));
                try { sWbfB1.OnRouteFinished(null, false, false); }  // a flight that failed: EA reads no route then
                finally { sWbfB1.Driver = null; }
                return;
            }
            sWbfA.OccultManager.RemoveOccultType(OccultTypes.Witch); sWbfWitch = false;
        }

        static string WbfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = sWbfStand.ReservedBroom != sWbfB1;
                return "stand linked to " + (sWbfStand.ReservedBroom == sWbfB1 ? "its broom" : sWbfStand.ReservedBroom == sWbfB2 ? "the second broom" : "none") + ", second broom " + (sWbfB2.Parent == sWbfStand ? "in the taken stand" : sWbfA.Inventory.Contains(sWbfB2) ? "in the inventory" : "elsewhere");
            }
            if (part == 1)
            {
                bug = sWbfGot == sWbfB1;
                return sWbfA.FullName + " gets " + (bug ? "the broom " + sWbfB.FullName + " reserved" : sWbfGot == null ? "no broom" : sWbfGot.GetType().Name);
            }
            if (part == 2)
            {
                GameObject jar = sWbfJar.GetValue(sWbfArena) as GameObject;
                bug = jar == null || jar.HasBeenDestroyed;
                return sWbfA.FullName + " performs, tip jar " + (bug ? "destroyed" : "kept");
            }
            if (part == 3)
            {
                bug = sWbfPerf.GetValue(sWbfArena) == null;
                return sWbfA.FullName + " on a stunt ride, performer " + (bug ? "none" : "set");
            }
            if (part == 4)
            {
                int n = sWbfA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding).GetNumLotsVisited();
                bug = n > sWbfLotsBefore;
                return sWbfA.FullName + ", lots visited " + sWbfLotsBefore + " -> " + n + " after a failed flight";
            }
            bool fam = sWbfA.BuffManager.HasElement(BuffNames.AnimalFamiliar), left = !sWbfHidden.HasBeenDestroyed;
            bug = fam || left;
            return sWbfA.FullName + " cured, Animal Familiar " + (fam ? "kept" : "gone") + ", hidden broom object " + (left ? "left over" : "destroyed");
        }

        static void WbfUndo()
        {
            if (sWbfA != null && !sWbfA.HasBeenDestroyed)
            {
                if (sWbfHeld) sWbfA.Autonomy.DecrementAutonomyDisabled();
                if (sWbfRiding != null) sWbfA.InteractionQueue.CancelAllInteractions();
                if (sWbfWitch) sWbfA.OccultManager.RemoveOccultType(OccultTypes.Witch);
                if (sWbfHidden != null)
                {
                    sWbfA.BuffManager.RemoveElement(BuffNames.AnimalFamiliar);
                    foreach (MagicWand w in sWbfA.Inventory.FindAll<MagicWand>(false)) { sWbfA.Inventory.RemoveByForce(w); w.Destroy(); }  // it had none before
                }
                if (sWbfSkill) sWbfA.SkillManager.RemoveElement(SkillNames.BroomRiding);
                else if (sWbfLots != null && sWbfB1 != null && sWbfA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding) != null)
                    ((List<Lot>)sWbfLots.GetValue(sWbfA.SkillManager.GetSkill<BroomRidingSkill>(SkillNames.BroomRiding))).RemoveAll(delegate (Lot l) { return l == null; });
            }
            if (sWbfReserved && sWbfB != null && !sWbfB.HasBeenDestroyed && sWbfB.GetReservedVehicle() == sWbfB1) sWbfB.SetReservedVehicle(null);
            if (sWbfStand != null) sWbfStand.ReservedBroom = null;
            foreach (MagicBroom b in new MagicBroom[] { sWbfB1, sWbfB2, sWbfHidden })
                if (b != null && !b.HasBeenDestroyed)
                {
                    if (b.InInventory && b.ItemComp != null && b.ItemComp.InventoryParent != null) b.ItemComp.InventoryParent.RemoveByForce(b);
                    b.UnParent();
                    b.Destroy();
                }
            sWbfA = sWbfB = null; sWbfB1 = sWbfB2 = sWbfHidden = sWbfGot = null; sWbfStand = null; sWbfArena = null;
            sWbfSkill = sWbfWitch = sWbfReserved = sWbfHeld = false; sWbfRiding = null;
            sWbfSet = false; sWbfBase = null;
        }
    }
}
