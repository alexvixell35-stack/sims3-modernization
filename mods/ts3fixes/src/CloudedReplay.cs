using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Tables;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.WorldBuilderUtil;
using Sims3.SimIFace;
using Sims3.Gameplay.Interfaces;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // cloudedborn page-in replay of EA's world-start fixups (docs/370 §27, P6 / O3). A born lot misses the world-start
    // initializers that walk every object once; each step here is EA's own step, in EA's initializer order, restricted to the
    // objects of the lot paged in. Only lots the mark found cloudable come here, and those are never a household's lot at the
    // mark; a later move-in pages the lot in before EA reads it, so the objects are in their vanilla world-start state. No Sim
    // is touched. Pins replayed: Bed, Counter, ParkingSpace, MooringPost, TV, world builder data, Potion, SculptingStation,
    // SlidingBookcase, HorseJump, the §48 set (CloudedCore.PinLifted).
    public static partial class Fixes
    {
        // EA's HasData at this load's WorldBuilderData.StartupComplete: 1 yes, 0 no, -1 not seen (cloudedborn off, or no hook)
        static int sCbWbData = -1;
        static readonly ResourceKey CbWbdKey = GlobalFunctions.CreateProductKey("WorldBuilderDataObject");

        const BindingFlags kCbAny = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        // docs/370 §48 B1 (I-660-59): calls of EA's TreasureChestEP10.OnHouseholdChanged that passed its ActiveHousehold test this
        // session, counted inside the call itself, so the listener's registration time does not matter. Reset at world load (before
        // EA's StartUp adds the listener). sCbChestBase: the count when a lot left the world; born lots have none (= 0). Not saved:
        // a born lot reloads its chests from the world file and nobody can open a clouded chest. shortcut: a re-cloud (page-out of
        // a lot loaded from a save) must call CbChestLeft and keep the value in its sidecar; the recloud lane owns that.
        static int sCbChestSel;
        static readonly Dictionary<ulong, int> sCbChestBase = new Dictionary<ulong, int>();
        static void CbChestReset() { sCbChestSel = 0; sCbChestBase.Clear(); }
        internal static void CbChestLeft(ulong lotId) { sCbChestBase[lotId] = sCbChestSel; }

        // docs/370 §48 B2 (I-660-61): while an apartment lot is out (born, not paged in), EA's Lot.UpdateVirtualResidentialSlots
        // would read no PublicRoomMarker and clear the saved slots flag, and PlayFlowModel.Shutdown then evicts the lot's virtual
        // residents (Household.FindSuitableServiceAndTownieAccomodations walks AllHabitableShellLots), a saved change; AssignNPCDoors
        // would find no doors and drop every door mapping. Both keep the saved data while the lot is out; the page-in runs them.
        // GetAssociatedNPCDoor (virtual-home routes, Instantiate of a virtual resident at its door) pages the lot in first.
        static int sCbAptKept, sCbAptFlagLines;
        static bool CbOut(Lot lot) { return lot != null && CbCount() > 0 && CbIndex(lot.LotId) >= 0; }
        public class CbAptHooks
        {
            public void SlotsHook()
            {
                Lot lot = (Lot)(object)this;
                if (CbOut(lot)) { if (sCbAptKept++ < 3) DiagLine("cloudedborn: apartment-slots kept lot=0x" + lot.LotId.ToString("X16") + " flag=" + lot.HasVirtualResidentialSlots); return; }
                SlotsOrig();
            }
            public void SlotsOrig() { } // receives Lot.UpdateVirtualResidentialSlots
            public void DoorsHook()
            {
                if (CbOut((Lot)(object)this)) return;
                DoorsOrig();
            }
            public void DoorsOrig() { } // receives Lot.AssignNPCDoors
            public Sims3.Gameplay.Abstracts.Door DoorOfHook(object who)
            {
                try { Lot lot = (Lot)(object)this; if (CbOut(lot)) { DiagLine("cloudedborn: pagein-for apartment door lot=0x" + lot.LotId.ToString("X16")); CbFirst(lot, "apartment door"); } } catch (Exception) { }
                return DoorOfOrig(who);
            }
            public Sims3.Gameplay.Abstracts.Door DoorOfOrig(object who) { return null; } // receives Lot.GetAssociatedNPCDoor
        }

        public class CbChestHooks
        {
            public static Sims3.Gameplay.EventSystem.ListenerAction SelHook(Sims3.Gameplay.EventSystem.Event e)
            {
                if (Household.ActiveHousehold != null)
                {
                    sCbChestSel++;
                    if (sCbChestSel <= 3) DiagLine("cloudedborn: chest-select n=" + sCbChestSel + " born=" + CbCount());
                }
                return SelOrig(e);
            }
            public static Sims3.Gameplay.EventSystem.ListenerAction SelOrig(Sims3.Gameplay.EventSystem.Event e) { return Sims3.Gameplay.EventSystem.ListenerAction.Keep; } // receives TreasureChestEP10.OnHouseholdChanged's original body
        }

        static int CbWorldStartReplay(Lot lot, uint flags)
        {
            ulong id = lot.LotId;
            long t0 = CbNowUs();   // docs/389 R2: one cost line per replay (row 15 stays world queries, docs/390 §2)
            int fail = 0;
            CbReplayStep(id, "CleanupObjectsNotOnLot", ref fail, delegate
            {
                CbOowCleanup(lot);
            });
            // Bed.PostLoadFixup: an end table held in a bed's containment slot is unparented and set at the slot
            CbReplayStep(id, "Bed", ref fail, delegate
            {
                foreach (TableEnd t in Queries.GetObjects<TableEnd>())
                {
                    Bed bed = t == null || t.LotCurrent != lot ? null : t.Parent as Bed;
                    if (bed == null) continue;
                    foreach (Slot s in bed.GetContainmentSlots())
                        if (t == bed.GetContainedObject(s))
                        {
                            Vector3 p = bed.GetPositionOfSlot(s), fw = bed.GetForwardOfSlot(s);
                            t.UnParent(); t.SetPosition(p); t.SetForward(fw);
                            break;
                        }
                }
            });
            // Counter.PostWorldLoadFixup: a sink in the food-prep slot moves to the sink slot
            CbReplayStep(id, "Counter", ref fail, delegate
            {
                foreach (Counter c in Queries.GetObjects<Counter>())
                    if (c != null && c.LotCurrent == lot)
                    {
                        Sink sink = c.GetContainedObject(c.MapSlot(Cabinetry.kContainmentSlotFoodPrepBase)) as Sink;
                        if (sink != null) sink.ParentToSlot(c, c.MapSlot(Cabinetry.kSinkSlotBase));
                    }
            });
            // ParkingSpace.PostWorldLoadFixup: the parked vehicle becomes the reserved one
            CbReplayStep(id, "ParkingSpace", ref fail, delegate
            {
                FieldInfo psRes = typeof(ParkingSpace).GetField("mReservedVehicle", kCbAny);
                foreach (ParkingSpace ps in Queries.GetObjects<ParkingSpace>())
                    if (ps != null && ps.LotCurrent == lot)
                    {
                        IUsesParkingSpace v = ps.GetParkedVehicle();
                        if (v != null && v != ps.ReservedVehicle) psRes.SetValue(ps, v);
                    }
            });
            // MooringPost.PostWorldLoadFixup: reserve the moored boat, its idle, tether and water footprint; no boat: footprint off
            CbReplayStep(id, "MooringPost", ref fail, delegate
            {
                FieldInfo mpRes = typeof(MooringPost).GetField("mReservedVehicle", kCbAny);
                MethodInfo tether = typeof(MooringPost).GetMethod("StartTetherEffect", kCbAny), fpOn = typeof(MooringPost).GetMethod("EnableWaterFootprint", kCbAny),
                    fpOff = typeof(MooringPost).GetMethod("DisableWaterFootprint", kCbAny);
                foreach (MooringPost mp in Queries.GetObjects<MooringPost>())
                {
                    if (mp == null || mp.LotCurrent != lot) continue;
                    Boat b = mp.GetParkedBoat();
                    if (b != null)
                    {
                        if (b != mp.ReservedVehicle) mpRes.SetValue(mp, b);
                        b.StartBoatIdle(true);
                        tether.Invoke(mp, null);
                        fpOn.Invoke(mp, new object[] { false });
                    }
                    else fpOff.Invoke(mp, null);
                }
            });
            // docs/370 §41.8: the per-object H3 target initializers, on this lot's objects only (EA runs them world-wide at world
            // start: GameObject.ValidateDataDrivenObjects, CookingProcess.PostWorldRecipeCheck, UberBoxPedestal.AdoptObjects)
            CbReplayStep(id, "H3 targets", ref fail, delegate
            {
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g.HasBeenDestroyed) continue;
                    Sims3.Gameplay.Interfaces.IDataDrivenObject dd = g as Sims3.Gameplay.Interfaces.IDataDrivenObject;
                    if (dd != null && !dd.IsDataValid()) { GameObject x = dd.GetObjectToDeleteOnInvalidData(); if (x != null && !x.HasBeenDestroyed) x.Destroy(); continue; }
                    Sims3.Gameplay.Interfaces.IPartOfCookingProcess cp = g as Sims3.Gameplay.Interfaces.IPartOfCookingProcess;
                    if (cp != null && cp.CookingProcess != null && cp.CookingProcess.Recipe == null)
                    {
                        cp.OnRecipeUninstalled();
                        if (Sims3.SimIFace.Objects.IsValid(g.ObjectId)) g.SetObjectToReset();
                    }
                    Sims3.Gameplay.InteractionsShared.IArtPedestal ap = g as Sims3.Gameplay.InteractionsShared.IArtPedestal;
                    // a kept art object still holds the View pair of the pedestal instance that was paged out: EA would add a second one
                    var u = g as Sims3.Gameplay.Objects.Decorations.UberBoxPedestal;
                    if (u != null && ap.Art != null && ap.Art.Interactions != null)
                        ap.Art.Interactions.RemoveAll(delegate(Sims3.Gameplay.Autonomy.InteractionObjectPair p)
                        { return p.Target != u && p.Target is Sims3.Gameplay.Objects.Decorations.UberBoxPedestal && p.InteractionDefinition == Sims3.Gameplay.InteractionsShared.ViewObjects.Singleton; });
                    if (ap != null) ap.AddInteractionsToDisplayedObject();
                }
            });
            // docs/370 §41.8: three per-object world-start statics, on this lot's objects only. Each reads only the object and
            // its slots or lot (no season, alarm, random or household state), so page-in time gives vanilla's world-start result.
            // Potion.CheckVfxState: a potion held in a chemistry lab's slot 0 stops its visual effect
            CbReplayStep(id, "Potion", ref fail, delegate
            {
                foreach (ChemistryLab cl in Queries.GetObjects<ChemistryLab>())
                    if (cl != null && cl.LotCurrent == lot) { Potion po = cl.GetContainedObject(Slot.ContainmentSlot_0) as Potion; if (po != null) po.StopVisualFX(); }
            });
            // SculptingStation.StartUpInits: the sculpture on the station (slot 0, or a Sim sculpture's target) and the one in
            // slot 1 get the station's sell / continue / scrap interactions (OnAddedToStation is private)
            CbReplayStep(id, "SculptingStation", ref fail, delegate
            {
                MethodInfo curSc = typeof(SculptingStation).GetMethod("GetCurrentSculpture", kCbAny), onAdded = typeof(SculptingStation).GetMethod("OnAddedToStation", kCbAny);
                foreach (SculptingStation ss in Queries.GetObjects<SculptingStation>())
                {
                    if (ss == null || ss.LotCurrent != lot) continue;
                    GameObject s0 = curSc.Invoke(ss, null) as GameObject, s1 = ss.GetContainedObject(Slot.ContainmentSlot_1) as GameObject;
                    if (s0 != null && s0.SculptureComponent != null) onAdded.Invoke(ss, new object[] { s0 });
                    if (s1 != null && s1.SculptureComponent != null) onAdded.Invoke(ss, new object[] { s1 });
                }
            });
            // SlidingBookcase.PostWorldStartup: an unexplored bookcase fogs its back room (lights in it off). Before the world
            // builder step, as EA's StartupComplete is the last initializer (its light defaults run after the fog). The global fog
            // fade time it sets (1 s) is set again by every fog-marker writer before use (bookcase, TombRoomManager) [verified].
            CbReplayStep(id, "SlidingBookcase", ref fail, delegate
            {
                foreach (SlidingBookcase sb in Queries.GetObjects<SlidingBookcase>())
                    if (sb != null && sb.LotCurrent == lot) sb.FogIfUnexplored();
            });
            CbReplayStep(id, "world builder data", ref fail, delegate
            {
                if (CloudedCore.WbdReplayDue(flags)) CbWorldBuilderReplay(lot, (flags & CloudedCore.kFlagWbData) != 0); else CbWbdKeepPaged(lot);
            });
            // docs/370 §47 B2: tomb opacity cleanup + fog, keystone panels, treasure dedupe
            CbReplayStep(id, "tomb", ref fail, delegate
            {
                CbTombAfter(lot);
            });
            // TV.PostWorldInit (EP4 initializer): a TV left on the home-movie channel plays it again
            CbReplayStep(id, "TV", ref fail, delegate
            {
                if (GameUtils.IsInstalled(ProductVersion.EP4))
                {
                    FieldInfo chan = typeof(TV).GetField("mPlayingChannel", kCbAny);
                    MethodInfo play = typeof(TV).GetMethod("PlayGivenChannel", kCbAny, null, new Type[] { typeof(string) }, null);
                    const string kHome = "Gameplay/Excel/TV/TVChannel:HomeMovie";
                    foreach (TV tv in Queries.GetObjects<TV>())
                        if (tv != null && tv.LotCurrent == lot && tv.IsTurnedOn() && (chan.GetValue(tv) as string) == kHome) play.Invoke(tv, new object[] { kHome });
                }
            });
            // docs/370 §47: HorseJump.PostWorldLoadStartup (new game only) links jumps whose end and start slots meet, on the
            // jump's own lot. EA's CheckForConnectingJumps reads the active lot when one is set (none at a new game's world
            // start [inferred, I-660-53]); at page-in the active lot is the household's, so the link runs on LotCurrent here.
            CbReplayStep(id, "HorseJump", ref fail, delegate
            {
                if (CloudedCore.WorldStartLinkDue(CbHorseJumpOn(), GameStates.IsNewGame, flags)) CbLinkHorseJumps(lot);   // §63: save loads too
            });
            CbReplayStep(id, "future", ref fail, delegate
            {
                if (CloudedCore.FutureReplaysLift) CbFutureReplay(lot);
            });
            CbReplayStep(id, "small replays", ref fail, delegate
            {
                if (CloudedCore.SmallReplaysLift) CbSmallReplay(lot);
            });
            CbReplayStep(id, "shop stock line", ref fail, delegate
            {
                SwStockLine(lot);
            });
            CbReplayStep(id, "time portal", ref fail, delegate
            {
                CbTimePortalReplay(lot, flags);   // docs/370 §77 (kCloudedTimePortal)
            });
            CbReplayStep(id, "vacation pre-spawn", ref fail, delegate
            {
                if (CbSpawnersOn() && (flags & CloudedCore.kFlagPaged) == 0) CbVacationPreSpawn(lot);   // §63: born rows only, not re-cloud rows
            });
            // docs/370 §47 BuffetTable.PostLoadFixup runs once, inside CbReplayEpB (§48)
            CbReplayStep(id, "EP-B fixups", ref fail, delegate
            {
                CbReplayEpB(lot);
            });
            CbOwnablesReplay(lot, ref fail);
            CbSpecialReplay(lot, flags, ref fail);   // docs/370 sec. 70
            CiCost("replay", lot, 0, 0, CbNowUs() - t0);
            return fail;
        }


        // docs/370 §86: EA's world-start LotManager.CleanupObjectsNotOnLot on this lot's objects (CloudedCore.OowCleanup has the
        // branches); vanilla ran it on the world file's objects before the mark, so a page-in that skips it keeps strays EA destroys
        static void CbOowCleanup(Lot lot)
        {
            int stowed = 0, destroyed = 0;
            List<string> gone = new List<string>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g.HasBeenDestroyed) continue;
                try
                {
                    Vector3 floor = g.PositionOnFloor;
                    bool otherLot = false, simHolds = false;
                    if (floor != Vector3.OutOfWorld && floor != Vector3.Empty)
                    {
                        LotLocation loc = LotLocation.Invalid;
                        otherLot = World.GetLotLocation(floor, ref loc) != lot.LotId;
                    }
                    for (IGameObject p = g.Parent; p != null; p = p.Parent) if (p is Sims3.Gameplay.Actors.Sim) { simHolds = true; break; }
                    Sims3.Gameplay.Objects.Umbrella u = g as Sims3.Gameplay.Objects.Umbrella;
                    int kind = CloudedCore.OowCleanup(g is Sims3.Gameplay.Actors.Sim, g.ItemComp != null && g.ItemComp.InventoryParent != null, u != null && u.BeingHeld, g.Parent != null,
                        floor == Vector3.OutOfWorld, g is IDeletedIfOutOfWorldOnLoad, g.InteractionsDisabled, g.InInventory, floor == Vector3.Empty, otherLot, g is ICanExistNotOnLot, simHolds);
                    if (kind == CloudedCore.kOowStow)
                    {
                        g.UnParent(); g.RemoveFromWorld(); g.SetPosition(Vector3.OutOfWorld);
                        if (!g.InInventory) g.AddFlags(GameObject.FlagField.InInventory);
                        stowed++;
                    }
                    else if (kind == CloudedCore.kOowParented)
                    {
                        IChairDining cd = g as IChairDining;   // EA's private LotManager.ChairDiningFixup
                        if (cd != null && cd.IsParentedToSurface()) cd.EnableScootedOutPlacementFootprint();
                        Sims3.Gameplay.Objects.Gardening.Plant pl = g as Sims3.Gameplay.Objects.Gardening.Plant;
                        if (pl != null) pl.UpdateVisuals();
                    }
                    else if (kind == CloudedCore.kOowDestroy)
                    {
                        if (gone.Count < 8) gone.Add(g.GetType().Name);
                        g.Destroy();
                        destroyed++;
                    }
                }
                catch (Exception x) { DiagLine("cloudedborn: oow-cleanup lot=0x" + lot.LotId.ToString("X16") + " object threw " + x.GetType().Name); }
            }
            if (stowed + destroyed > 0)
                CbDiag("cloudedborn: oow-cleanup lot=0x" + lot.LotId.ToString("X16") + " stowed=" + stowed + " destroyed=" + destroyed + (gone.Count > 0 ? " [" + string.Join(", ", gone.ToArray()) + "]" : ""));
        }

        // docs/370 §63: EA's two EP11 per-object world-start steps on this lot's objects. TubeElevator.PostWorldInit runs its public
        // per-lot body (shaft geometry + tube portals) on every lot of a new game; a born lot's content is world-file content that
        // never had it. HoloGraphicPlantObject.PostLoadFixup runs the public per-object OnLoadFixup (a plant with no parent is
        // destroyed). Both read only the lot's own objects and slots, so page-in time gives vanilla's result.
        static void CbFutureReplay(Lot lot)
        {
            if (lot.GetObjects<Sims3.Gameplay.Objects.TubeElevator>().Length > 0) Sims3.Gameplay.Objects.TubeElevator.UpdateTubeElevatorsOnLot(lot);
            foreach (Sims3.Gameplay.Objects.Electronics.HoloGraphicPlantObject p in lot.GetObjects<Sims3.Gameplay.Objects.Electronics.HoloGraphicPlantObject>())
                if (p != null && !p.HasBeenDestroyed) p.OnLoadFixup();
        }

        // docs/370 §63 kCloudedSmallReplays: the per-object bodies of three world-start statics, on this lot's objects only.
        // DigitalFishTank.OnPostLoad (not in edit-in-game) -> each tank's PostLoadFixup (its own items); ClothingPedestal.PostLoadFixup
        // -> public OnLoadFixup (its own outfits); MinorPetBirdLarge.PostWorldInit -> ResetFromFlying (ResetException swallowed as EA).
        // No body reads another lot's objects [verified, decompiled 1.67]; page-in time gives vanilla's result [inferred, idempotent].
        static void CbSmallReplay(Lot lot)
        {
            int tanks = 0, pedestals = 0, birds = 0;
            if (!Sims3.SimIFace.Environment.HasEditInGameModeSwitch)
            {
                MethodInfo fix = typeof(Sims3.Gameplay.Objects.Decorations.DigitalFishTank).GetMethod("PostLoadFixup", kCbAny, null, Type.EmptyTypes, null);
                foreach (Sims3.Gameplay.Objects.Decorations.DigitalFishTank t in lot.GetObjects<Sims3.Gameplay.Objects.Decorations.DigitalFishTank>())
                    if (t != null && fix != null) { ((Sims3.Gameplay.Utilities.AlarmTimerCallback)Bind(typeof(Sims3.Gameplay.Utilities.AlarmTimerCallback), t, fix))(); tanks++; }   // void() delegate type   // a delegate, not Invoke: a same-named method is swapped elsewhere (swapinvoke)
            }
            foreach (Sims3.Gameplay.Objects.Miscellaneous.Shopping.ClothingPedestal p in lot.GetObjects<Sims3.Gameplay.Objects.Miscellaneous.Shopping.ClothingPedestal>())
                if (p != null) { p.OnLoadFixup(); pedestals++; }
            MethodInfo land = typeof(Sims3.Gameplay.Objects.MinorPets.MinorPetBirdLarge).GetMethod("ResetFromFlying", kCbAny, null, Type.EmptyTypes, null);
            foreach (Sims3.Gameplay.Objects.MinorPets.MinorPetBirdLarge b in lot.GetObjects<Sims3.Gameplay.Objects.MinorPets.MinorPetBirdLarge>())
            {
                if (b == null || land == null) continue;
                try { land.Invoke(b, null); }
                catch (TargetInvocationException x) { if (!(x.InnerException is ResetException)) throw; }
                birds++;
            }
            int n = tanks + pedestals + birds;
            if (n > 0) DiagLine("clouded-smallreplay: lot=0x" + lot.LotId.ToString("X16") + " n=" + n + " tank=" + tanks + " clothingpedestal=" + pedestals + " bird=" + birds);
        }

        // docs/370 §63 (kCloudedSpawners, random-equal by Rodney's call 2026-12-05): EA's ObjectSpawner.PostWorldInit body for this
        // lot's spawners: up to kInitialVacationRolls spawn attempts below MaxSpawnCapacity, then the spawn alarm. EA's own draws at
        // page-in time, not vanilla's sequence. The spawner's OnStartup skips its alarm during the arrival session; a later session
        // already set it (UpdateSpawnAlarm removes it first). Vacation lots are never household lots (rules 3-5).
        static void CbVacationPreSpawn(Lot lot)
        {
            Type t = typeof(ObjectSpawner);
            FieldInfo set = t.GetField("mObjectSet", kCbAny), rolls = t.GetField("kInitialVacationRolls", kCbAny);
            MethodInfo alarm = t.GetMethod("UpdateSpawnAlarm", kCbAny, null, Type.EmptyTypes, null);
            int n = rolls != null ? (int)rolls.GetValue(null) : 2, done = 0;
            foreach (ObjectSpawner s in lot.GetObjects<ObjectSpawner>())
            {
                if (s == null || s.HasBeenDestroyed || s.TuningObjectSpawner == null) continue;
                System.Collections.ICollection c = set.GetValue(s) as System.Collections.ICollection;
                Dictionary<ulong, bool> before = CbSpawnSetIds(c);
                for (int j = 0; j < n && c != null && c.Count < s.TuningObjectSpawner.MaxSpawnCapacity; j++) s.ForceAnUnscheduledSpawnAttempt();
                foreach (ulong m in CbSpawnSetIds(set.GetValue(s) as System.Collections.ICollection).Keys)   // §202: what these attempts made
                    if (!before.ContainsKey(m) && sSpMadeBy.Count < 256) sSpMadeBy[m] = s.ObjectId.Value;
                CbInvoke0(s, alarm);   // §165 C
                done++;
            }
            if (done > 0) DiagLine("cloudedborn: vacation pre-spawn lot=0x" + lot.LotId.ToString("X16") + " spawners=" + done);
        }

        // mObjectSet (Dictionary<IGameObject, SpawnedObjectData>) keys as ids
        static Dictionary<ulong, bool> CbSpawnSetIds(System.Collections.ICollection c)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            System.Collections.IDictionary d = c as System.Collections.IDictionary;
            if (d == null) return r;
            foreach (object k in d.Keys) { IGameObject g = k as IGameObject; if (g != null) r[g.ObjectId.Value] = true; }
            return r;
        }

        // EA's CheckForConnectingJumps loop for each jump of the lot, in lot order (first previous and first next match win)
        static void CbLinkHorseJumps(Lot lot)
        {
            Type hj = typeof(Sims3.Gameplay.Objects.HobbiesSkills.HorseJump);
            FieldInfo prev = hj.GetField("mPreviousConnectingJump", kCbAny), next = hj.GetField("mNextConnectingJump", kCbAny);
            PropertyInfo ss = hj.GetProperty("StartSlots", kCbAny), es = hj.GetProperty("EndSlots", kCbAny);
            Sims3.Gameplay.Objects.HobbiesSkills.HorseJump[] all = lot.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.HorseJump>();
            int links = 0;
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.HorseJump me in all)
            {
                if (me == null) continue;
                Vector3 meStart = me.GetSlotPosition(((Slot[])ss.GetValue(me, null))[0]), meEnd = me.GetSlotPosition(((Slot[])es.GetValue(me, null))[0]);
                foreach (Sims3.Gameplay.Objects.HobbiesSkills.HorseJump o in all)
                {
                    if (prev.GetValue(me) != null && next.GetValue(me) != null) break;
                    if (o == null || o == me || o.IsCavaletti != me.IsCavaletti) continue;
                    if (o.GetSlotPosition(((Slot[])es.GetValue(o, null))[0]).IsSimilarTo(meStart, 0.05f)) { prev.SetValue(me, o); next.SetValue(o, me); links++; }
                    else if (o.GetSlotPosition(((Slot[])ss.GetValue(o, null))[0]).IsSimilarTo(meEnd, 0.05f)) { next.SetValue(me, o); prev.SetValue(o, me); links++; }
                }
            }
            if (links > 0) DiagLine("cloudedborn: horsejump linked lot=0x" + lot.LotId.ToString("X16") + " links=" + links);
        }

        // docs/370 §48: the per-object world-start statics of StereoCommunity, BuffetTable, PoolBar, BarProfessional and
        // VelvetRopes (BikeRack, Crib, Vehicle: another lane), each EA's own body restricted to this lot's objects (EA walks every object of the type
        // once at world start, so a born lot's objects miss it). Each step only reads or resets the object's own state and its
        // contained children, which load with it. A throw is logged with its step and ends the remaining steps.
        static void CbReplayEpB(Lot lot)
        {
            List<GameObject> objs = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed) objs.Add(g);
            string step = "StereoCommunity";
            try
            {
                // StereoCommunity.PostWorldInit: timers restarted on the lot's bar hours (else the default hours), then on/off by time
                Type sc = typeof(StereoCommunity);
                MethodInfo stop = sc.GetMethod("StopTimers", kCbAny), start = sc.GetMethod("StartTimers", kCbAny),   // swapinvoke-ok: the swapped StopTimers is BowlingLane (Sib3Fix1205.cs), sc here is StereoCommunity   // swapinvoke-ok: the swapped StopTimers is BowlingLane (Sib3Fix1205.cs), sc here is StereoCommunity
                    auto = sc.GetMethod("AutoTurnOnOrOffDependingOnStateAndTime", kCbAny);
                FieldInfo onH = sc.GetField("mOnHour", kCbAny), offH = sc.GetField("mOffHour", kCbAny),
                    dOn = sc.GetField("kCommunityStereoTimeOfDayStart", kCbAny), dOff = sc.GetField("kCommunityStereoTimeOfDayStop", kCbAny);
                foreach (GameObject g in objs)
                {
                    StereoCommunity s = g as StereoCommunity;
                    if (s == null) continue;
                    RecloudCore.StereoOffMark(sRcStereoOff, s.ObjectId.Value, false);   // own entry only: another lot's compare may still be due
                    CbInvoke0(s, stop);
                    float on = (float)onH.GetValue(s), off = (float)offH.GetValue(s), on0 = on, off0 = off;   // EA passes the fields by ref
                    if (!Sims3.Gameplay.Skills.Bartending.TryGetHoursOfOperation(s.LotCurrent, ref on, ref off)) { on = (float)dOn.GetValue(null); off = (float)dOff.GetValue(null); }
                    onH.SetValue(s, on); offH.SetValue(s, off);
                    CbInvoke0(s, start);
                    // docs/405 §33 (kCloudedStereoState): a re-clouded stereo keeps the state it left with unless EA's own on or off alarm
                    // (AddAlarmDay) came due while the lot was out. Changed hours switch by time, as EA does at a build mode exit
                    double outH = 0, dtH = 0;
                    if (Instantiator.kCloudedStereoState && RcOutHours(lot.LotId, out outH, out dtH) && on == on0 && off == off0
                        && !RecloudCore.HourPassed(outH, dtH, on) && !RecloudCore.HourPassed(outH, dtH, off)) continue;
                    bool wasOn = s.TurnedOn;
                    CbInvoke0(s, auto);
                    if (!Instantiator.kCloudedStereoState || !wasOn || s.TurnedOn) continue;
                    RecloudCore.StereoOffMark(sRcStereoOff, s.ObjectId.Value, true);
                    DiagLine("recloud stereo-off lot=0x" + lot.LotId.ToString("X16") + " id=" + s.ObjectId.Value.ToString("X16") + " on=" + on.ToString("F1") + " off=" + off.ToString("F1") + " out-hour=" + outH.ToString("F2") + " dt=" + dtH.ToString("F1") + "h");
                }
                // BuffetTable.PostLoadFixup: served recipes and serving containers re-checked
                step = "BuffetTable";
                foreach (GameObject g in objs)
                {
                    Sims3.Gameplay.Objects.Miscellaneous.BuffetTable b = g as Sims3.Gameplay.Objects.Miscellaneous.BuffetTable;
                    if (b != null) b.OnLoadFixup();
                }
                // PoolBar.PostWorldLoad: Sims using the bar get their posture effects back (none on a lot the mark let be born)
                step = "PoolBar";
                foreach (GameObject g in objs)
                {
                    PoolBar pb = g as PoolBar;
                    if (pb == null) continue;
                    foreach (Sims3.Gameplay.Actors.Sim sim in pb.ActorsUsingMe)
                    {
                        object post = sim == null ? null : sim.Posture;
                        MethodInfo rv = post == null || post.GetType().Name != "PoolBarPosture" ? null : post.GetType().GetMethod("RestoreVfx", kCbAny);
                        if (rv != null) rv.Invoke(post, null);
                    }
                }
                // BarProfessional.PostWorldLoad: cabinetry list rebuilt, extenders found in their slots
                step = "BarProfessional";
                Type bp = typeof(BarProfessional);
                MethodInfo cab = bp.GetMethod("BuildContiguousCabinetryList", kCbAny);
                FieldInfo exE = bp.GetField("mExtenderEast", kCbAny), exW = bp.GetField("mExtenderWest", kCbAny);
                foreach (GameObject g in objs)
                {
                    BarProfessional b = g as BarProfessional;
                    if (b == null) continue;
                    cab.Invoke(b, null);
                    object e = b.GetContainedObject(BarProfessional.kExtenderSlotEast), w = b.GetContainedObject(BarProfessional.kExtenderSlotWest);   // EA: "as BarExtender"
                    if (exE.GetValue(b) == null) exE.SetValue(b, exE.FieldType.IsInstanceOfType(e) ? e : null);
                    if (exW.GetValue(b) == null) exW.SetValue(b, exW.FieldType.IsInstanceOfType(w) ? w : null);
                }
                // VelvetRopes.PostWorldLoad: the creation callback (rope placement, forced door visibility check on the lot)
                step = "VelvetRopes";
                MethodInfo vr = typeof(Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes).GetMethod("OnCreationAlarmCallback", kCbAny);
                foreach (GameObject g in objs)
                    if (g is Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes) CbInvoke0(g, vr);
                // docs/370 §48 B1: TreasureChestEP10's household-select listener resets every loaded chest; the lot's chests missed
                // every call since the lot left the world (born: this session's world load)
                step = "TreasureChestEP10";
                int bas, chests = 0;
                if (!sCbChestBase.TryGetValue(lot.LotId, out bas)) bas = 0;
                if (sCbChestSel > bas)
                {
                    MethodInfo reset = typeof(Sims3.Gameplay.Objects.Miscellaneous.TreasureChestEP10).GetMethod("ResetToUnopened", kCbAny);
                    foreach (GameObject g in objs)
                        if (g is Sims3.Gameplay.Objects.Miscellaneous.TreasureChestEP10) { CbInvoke0(g, reset); chests++; }
                    if (chests > 0) DiagLine("cloudedborn: chest-reset lot=0x" + lot.LotId.ToString("X16") + " chests=" + chests + " sel=" + sCbChestSel + " base=" + bas);
                }
                sCbChestBase.Remove(lot.LotId);
                // docs/370 §48 B2 (I-660-61): an apartment lot (virtual residential slots) paged in as one unit. EA's Lot.PostWorldLoad
                // steps that need the lot's objects (the slots flag is re-derived by CbFinish), the elevator portals
                // (ElevatorInterior.PostWorldLoadFixup's per-lot body), the wall mailbox of each virtual household (Lot.VirtualMoveIn's
                // call, idempotent) and the NPC doors (EA's Household.FindSuitableServiceAndTownieAccomodations step, skipped while out)
                step = "apartment";
                // CbFinish's re-derive comes after this step; a lot born at a new game's play-flow start never had its flag set (the
                // slots hook kept it while out), so the step read false and skipped (bp c1205c10 PublicRoomMarker lot). Same call, first.
                lot.UpdateVirtualResidentialSlots();
                if (lot.HasVirtualResidentialSlots)
                {
                    typeof(Lot).GetMethod("CacheRoomObjects", kCbAny).MakeGenericMethod(typeof(IPortalConnectionObject)).Invoke(lot, null);
                    Sims3.Gameplay.Objects.Elevator.ElevatorInterior.ElevatorPortalComponent.UpdateAllElevatorPortalsOnLot(lot);
                    Mailbox box = lot.FindMailbox();
                    int hh = 0;
                    if (box != null) foreach (Household h in lot.VirtualSlotHouseholds) if (h != null) { box.MoveIn(h, true); hh++; }
                    lot.AssignNPCDoors();
                    DiagLine("cloudedborn: apartment-replay lot=0x" + lot.LotId.ToString("X16") + " households=" + hh + " sims=" + lot.VirtualSlotsFilled);
                }
            }
            // to the step runner (CbReplayStep "EP-B fixups"): logged in its FAIL form with the sub-step, counted, census failed
            catch (Exception x) { throw new InvalidOperationException(step + ": " + x.GetType().Name + ": " + x.Message, x); }
        }

        // docs/370 §50 (kCloudedOwnables lifts these pins at the mark): EA's three per-object world-start statics, on this lot's objects.
        // Lots marked without the switch hold none of these objects, so the steps find nothing there.
        delegate void CbVoidFn();   // the game mscorlib (2.0) has no plain Action

        // one page-in replay step: its exception is logged and counted (the page-in's census is then failed, CbFinish), and the
        // next steps still run (c1205c8 0x6C11001AFEEEF710: a throw in "tomb" skipped TV..special replays)
        static void CbReplayStep(ulong id, string step, ref int fail, CbVoidFn f)
        {
            try { f(); }
            catch (Exception x)
            {
                fail++;
                DiagLine("cloudedborn: replay step " + step + " FAIL " + x.GetType().Name + ": " + x.Message + " lot=0x" + id.ToString("X16"));
            }
        }

        static void CbOwnablesReplay(Lot lot, ref int fail)
        {
            ulong id = lot.LotId;
            // Vehicle.PostWorldLoadFixup: map tags of the occupants' household, fog/snow look (EP8), hover effect of a vehicle in use (EP11)
            CbReplayStep(id, "Vehicle", ref fail, delegate
            {
            MethodInfo fog = typeof(Vehicle).GetMethod("OnStartupFogSnow", kCbAny), hover = typeof(Vehicle).GetMethod("CreateHoverEffectHelper", kCbAny);
            FieldInfo hoverHelper = typeof(Vehicle).GetField("mHoverEffectHelper", kCbAny);   // docs/990 §3.3: a kept vehicle already has its helper
            bool ep8 = GameUtils.IsInstalled(ProductVersion.EP8), ep11 = GameUtils.IsInstalled(ProductVersion.EP11);
            foreach (Vehicle v in Queries.GetObjects<Vehicle>())
            {
                if (v == null || v.LotCurrent != lot) continue;
                foreach (Sims3.Gameplay.Actors.Sim sim in v.Occupants)
                {
                    if (sim == null || sim.MapTagManager == null || sim.Household == null) continue;
                    foreach (Sims3.Gameplay.Actors.Sim a in sim.Household.AllActors)
                        if (a != null && a.MapTagManager != null && a.MapTagManager.HasTag(sim))
                        {
                            if (a.MapTagManager.HasTag(v)) a.MapTagManager.RefreshTag(v); else a.MapTagManager.AddTag(v);
                        }
                }
                // bound delegates, not Invoke: ts3fixes swaps CreateHoverEffectHelper (Batch582), and Invoke on a swapped method throws
                if (ep8) ((CbVoidFn)Bind(typeof(CbVoidFn), v, fog))();
                if (ep11 && v.InUse && (hoverHelper == null || hoverHelper.GetValue(v) == null)) ((CbVoidFn)Bind(typeof(CbVoidFn), v, hover))();
            }
            });
            // BikeRack.PostWorldLoadFixup: each bike slot's contained bicycle becomes the reserved one
            CbReplayStep(id, "BikeRack", ref fail, delegate
            {
            FieldInfo bikes = typeof(BikeRack).GetField("mReservedBikes", kCbAny), slots = typeof(BikeRack).GetField("kBikeSlots", kCbAny);
            foreach (BikeRack r in Queries.GetObjects<BikeRack>())
            {
                if (r == null || r.LotCurrent != lot) continue;
                Bicycle[] res = (Bicycle[])bikes.GetValue(r);
                Slot[] sl = (Slot[])slots.GetValue(null);
                for (int i = 0; i < sl.Length; i++) res[i] = r.GetContainedObject(sl[i]) as Bicycle;
            }
            });
            // Crib.PostWorldLoad: a held stuffed animal that is gone (or no stuffed animal) is cleared, else parented again without fade
            CbReplayStep(id, "Crib", ref fail, delegate
            {
            FieldInfo held = typeof(Crib).GetField("mContainedStuffedAnimal", kCbAny);
            MethodInfo parent = typeof(Crib).GetMethod("ParentStuffedAnimal", kCbAny);
            foreach (Crib c in Queries.GetObjects<Crib>())
            {
                if (c == null || c.LotCurrent != lot) continue;
                ObjectGuid g = (ObjectGuid)held.GetValue(c);
                if (g == ObjectGuid.InvalidObjectGuid) continue;
                IScriptProxy p = Simulator.GetProxy(g);
                IStuffedAnimal sa = p == null ? null : p.Target as IStuffedAnimal;
                if (sa == null) held.SetValue(c, ObjectGuid.InvalidObjectGuid);
                else parent.Invoke(c, new object[] { sa, false });
            }
            });
        }

        // WorldBuilderData.StartupBegin's per-lot steps, then (EA's HasData was true at the mark) the data readers between
        // StartupBegin and StartupComplete for this lot's objects, then StartupComplete's destroy. EA's world-start read window
        // (mode Read, fresh caches, key remap cleared after each object) is opened and closed around the reads, in one call with
        // no yield, so no other script reads data in it.
        static void CbWorldBuilderReplay(Lot lot, bool hasData)
        {
            Type wb = typeof(WorldBuilderData);
            // the world-builder data objects of this lot; any other one left in the world would join EA's data-keyed readers
            List<WorldBuilderData.WorldBuilderDataObject> mine = new List<WorldBuilderData.WorldBuilderDataObject>();
            int others = 0, adopted = 0;
            foreach (WorldBuilderData.WorldBuilderDataObject o in Queries.GetObjects<WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                if (o.LotCurrent == lot) { mine.Add(o); continue; }
                // §41.11: under play flow a data object can still sit on no lot (null or the world lot) at its lot's replay; EA's
                // reads would then find no data for the lot (Get goes through the object's lot). One standing on this lot is this lot's.
                if ((o.LotCurrent == null || o.LotCurrent.IsWorldLot) && LotManager.GetLotAtPoint(o.Position) == lot) { mine.Add(o); adopted++; continue; }
                others++;
            }
            // StartupBegin: destroy empty ones, all of them when the lot holds more than one, then replace wrong instances
            foreach (WorldBuilderData.WorldBuilderDataObject o in mine) o.DestroyIfEmpty();
            List<WorldBuilderData.WorldBuilderDataObject> left = new List<WorldBuilderData.WorldBuilderDataObject>();
            foreach (WorldBuilderData.WorldBuilderDataObject o in mine) if (o != null && !o.HasBeenDestroyed) left.Add(o);
            if (left.Count > 1) { foreach (WorldBuilderData.WorldBuilderDataObject o in left) Simulator.DestroyObject(o.ObjectId); left.Clear(); }
            // EA's replacement creates the new data object at LotCurrent: an adopted one off any lot is left as it is (logged)
            int oldInst = 0, replaced = 0;
            Dictionary<ObjectGuid, bool> pre = new Dictionary<ObjectGuid, bool>();
            foreach (WorldBuilderData.WorldBuilderDataObject o in Queries.GetObjects<WorldBuilderData.WorldBuilderDataObject>()) if (o != null) pre[o.ObjectId] = true;
            foreach (WorldBuilderData.WorldBuilderDataObject o in left)
                if (o.LotCurrent == lot) o.ReplaceWithCorrectInstanceIfNecessary(); else if (o.GetResourceKey() != CbWbdKey) oldInst++;
            left.RemoveAll(o => o == null || o.HasBeenDestroyed);
            // EA's replacement (new object at the lot's position, the data moved to it) gets its LotCurrent in a later pass: neither the
            // readers' lot lookup nor the destroy below saw it, so it settled on the lot after the replay (bp c1205c10: one per lot,
            // 11 lots wbd-pending rc=-21). It is this lot's data object from here on.
            foreach (WorldBuilderData.WorldBuilderDataObject o in Queries.GetObjects<WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !o.HasBeenDestroyed && !pre.ContainsKey(o.ObjectId)) { left.Add(o); mine.Add(o); replaced++; }
            if (adopted > 0 || oldInst > 0 || replaced > 0) DiagLine("cloudedborn: replay lot=0x" + lot.LotId.ToString("X16") + " wbd-adopted=" + adopted + " old-instance=" + oldInst + " replaced=" + replaced + " others=" + others);
            if (hasData)
            {
                FieldInfo mode = wb.GetField("sMode", kCbAny), c1 = wb.GetField("sWorldBuilderDataObjectCache", kCbAny),
                    c2 = wb.GetField("sWorldBuilderDataObjectLotCache", kCbAny), post = wb.GetField("PostLoadWorldBuilderData", kCbAny);
                object before = mode.GetValue(null);
                Delegate postBefore = post.GetValue(null) as Delegate;
                post.SetValue(null, null);
                mode.SetValue(null, WorldBuilderData.Mode.Read);
                c1.SetValue(null, null); c2.SetValue(null, null);
                // EA's lookup would cache this lot's one data object by LotCurrent; an adopted one is given to it directly
                if (left.Count == 1 && left[0].LotCurrent != lot)
                {
                    Dictionary<ulong, WorldBuilderData.WorldBuilderDataObject> lc = new Dictionary<ulong, WorldBuilderData.WorldBuilderDataObject>();
                    lc[lot.LotId] = left[0]; c2.SetValue(null, lc);
                }
                try
                {
                    WorldBuilderData.ClearKeyRemap();
                    // docs/370 §41.11: EA's data-keyed readers (Donatable, Treasure, Tomb) key off every data object in the world and
                    // run each object's own loader; here the same loaders run for the keys whose object is on this lot, whatever other
                    // data objects are still in the world, so play-flow page-ins (others > 0) no longer skip them
                    int keyed = CbReadKeyed(lot);
                    DiagLine("cloudedborn: replay lot=0x" + lot.LotId.ToString("X16") + " data-keyed readers ran: objects=" + keyed + " others=" + others);
                    // docs/370 §47 B2: TombRoomManager.PostWorldStartup's data step for this lot (markers per object, by LotCurrent)
                    CbTombWb(lot);
                    // AdventureComponent's reader walks every object: this lot's only
                    FieldInfo adv = typeof(AdventureComponent).GetField("mAdventureKey", kCbAny);
                    foreach (GameObject g in lot.GetObjects<GameObject>())
                        if (g != null && g.AdventureComponent != null)
                            adv.SetValue(g.AdventureComponent, WorldBuilderData.Get("AdventureComponent", g.ObjectId, "AdventureKey", string.Empty));
                    // StartupComplete: LoadWorldBuilderData on every IHasWorldBuilderData object (this lot's), remap cleared after each
                    WorldBuilderData.ClearKeyRemap();
                    foreach (IHasWorldBuilderData h in Queries.GetObjects<IHasWorldBuilderData>())
                    {
                        GameObject g = h as GameObject;
                        if (g == null || g.LotCurrent != lot) continue;
                        try { h.LoadWorldBuilderData(); } catch (Exception) { }
                        WorldBuilderData.ClearKeyRemap();
                    }
                }
                finally
                {
                    mode.SetValue(null, before);
                    c1.SetValue(null, null); c2.SetValue(null, null);
                }
                // StartupComplete's PostLoadWorldBuilderData: what this lot's objects subscribed runs once, as at world start
                Delegate added = post.GetValue(null) as Delegate;
                post.SetValue(null, postBefore);
                if (added != null)
                    foreach (Delegate d in added.GetInvocationList())
                        try { d.Method.Invoke(d.Target, new object[0]); } catch (Exception) { }
            }
            // StartupComplete destroys every data object (with or without data); the mark never saw them
            foreach (WorldBuilderData.WorldBuilderDataObject o in Queries.GetObjects<WorldBuilderData.WorldBuilderDataObject>())
                if (o != null && !o.HasBeenDestroyed && (o.LotCurrent == lot || mine.Contains(o))) o.Destroy();
        }

        // docs/370 §141: a re-cloud page row's data objects are the ones the lot had live (vanilla keeps a data object streamed after
        // StartupComplete; junkyard 0x6C11001C94514660 census=differs missing WorldBuilderDataObject, replay old-instance=1 = destroyed by
        // DestroyIfEmpty). They stay, and the §41.9 sweep (data objects first seen between a page-in and its replay) leaves them.
        static void CbWbdKeepPaged(Lot lot)
        {
            int kept = 0;
            foreach (WorldBuilderData.WorldBuilderDataObject o in Queries.GetObjects<WorldBuilderData.WorldBuilderDataObject>())
            {
                if (o == null || o.HasBeenDestroyed) continue;
                if (o.LotCurrent != lot && !((o.LotCurrent == null || o.LotCurrent.IsWorldLot) && LotManager.GetLotAtPoint(o.Position) == lot)) continue;
                sCbWbdOurs.Remove(o.ObjectId); sCbWbdForeign[o.ObjectId] = true; sCbWbdKept[o.ObjectId] = true; kept++;   // §168: never a late kill
            }
            if (kept > 0) DiagLine("cloudedborn: replay lot=0x" + lot.LotId.ToString("X16") + " wbd re-cloud page kept=" + kept);
        }

        // EA's three data-keyed readers in EA's order, each restricted to keys whose object is on this lot. Each key's loader is EA's
        // per-object one (Donatable / Treasure: Get through the object's own lot data object; Tomb: the root GetAllRoots returns,
        // first data object wins, the component added first when missing). Returns the objects loaded.
        static int CbReadKeyed(Lot lot)
        {
            int n = 0;
            MethodInfo don = typeof(DonatableComponent).GetMethod("LoadWorldBuilderData", kCbAny, null, Type.EmptyTypes, null);
            foreach (ObjectGuid k in WorldBuilderData.GetAllAttributes("DonatableComponent").Keys)
            {
                GameObject g = k.ObjectFromId<GameObject>();
                if (g != null && g.LotCurrent == lot && g.Donatable != null) { don.Invoke(g.Donatable, null); n++; }
            }
            MethodInfo tre = typeof(TreasureComponent).GetMethod("LoadWorldBuilderData", kCbAny, null, Type.EmptyTypes, null);
            foreach (ObjectGuid k in WorldBuilderData.GetAllAttributes("TreasureComponent").Keys)
            {
                GameObject g = k.ObjectFromId<GameObject>();
                if (g != null && g.LotCurrent == lot && g.TreasureComponent != null) { tre.Invoke(g.TreasureComponent, null); n++; }
            }
            MethodInfo tNew = null, tOld = null;
            foreach (MethodInfo m in typeof(TombObjectData).GetMethods(kCbAny))
            {
                ParameterInfo[] p = m.GetParameters();
                if (!m.IsStatic || p.Length != 2 || p[0].ParameterType != typeof(GameObject)) continue;
                if (m.Name == "LoadWorldBuilderDataForObject") tNew = m;
                else if (m.Name == "LoadOldWorldBuilderDataForObject") tOld = m;
            }
            foreach (KeyValuePair<ObjectGuid, IWorldBuilderData> kv in WorldBuilderData.GetAllRoots("TombObjectComponent"))
            {
                GameObject g = kv.Key.ObjectFromId<GameObject>();
                if (g == null || g.LotCurrent != lot) continue;
                if (TombObjectData.ComponentIsMissing(g) && g is ICanHasTombObjectComponent) g.AddComponent<TombObjectDynamicComponent>(new object[0]);
                MethodInfo m = tNew != null && tNew.GetParameters()[1].ParameterType.IsInstanceOfType(kv.Value) ? tNew
                    : tOld != null && tOld.GetParameters()[1].ParameterType.IsInstanceOfType(kv.Value) ? tOld : null;
                if (m != null) { m.Invoke(null, new object[] { g, kv.Value }); n++; }
            }
            return n;
        }

        // docs/370 §38 G1: before an architecture twin's layer copy (world-file id) is dropped, its world-builder data (EA keys it by
        // object id: Stairs mIsHidden, Pool) moves to the kept copy's id in the lot's data objects, so the replay's
        // LoadWorldBuilderData finds it as vanilla's world start does. Returns the entries moved, -1 when the kept id already
        // has data or the data cannot be read (the caller then keeps the layer copy: differs, fails closed).
        static int CbRekeyWbd(Lot lot, ObjectGuid from, ObjectGuid to)
        {
            try
            {
                FieldInfo fr = typeof(WorldBuilderData).GetField("mRoots", kCbAny), fa = typeof(WorldBuilderData).GetField("mAttributes", kCbAny);
                if (fr == null || fa == null) return -1;
                List<WorldBuilderData> data = new List<WorldBuilderData>();
                foreach (WorldBuilderData.WorldBuilderDataObject o in lot.GetObjects<WorldBuilderData.WorldBuilderDataObject>())
                    if (o != null && !o.HasBeenDestroyed && o.WorldBuilderData != null) data.Add(o.WorldBuilderData);
                int n = 0;
                for (int pass = 0; pass < 2; pass++)
                    foreach (WorldBuilderData d in data)
                    {
                        var roots = fr.GetValue(d) as Dictionary<string, Dictionary<ObjectGuid, IWorldBuilderData>>;
                        var attrs = fa.GetValue(d) as Dictionary<string, Dictionary<ObjectGuid, Dictionary<string, IWorldBuilderData>>>;
                        int a = CloudedCore.Rekey(roots, from, to, pass == 1), b = CloudedCore.Rekey(attrs, from, to, pass == 1);
                        if (a < 0 || b < 0) return -1;
                        if (pass == 1) n += a + b;
                    }
                return n;
            }
            catch (Exception) { return -1; }
        }
    }
}
