using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Camera = Sims3.Gameplay.Core.Camera;

namespace Ts3Agent
{
    // Forced repros for docs/12315: proclaimaway_force, proclaimwait_force and lecturelisten_force, ops setup|trigger|read|undo each.
    // Shared by the three: test Sims made for the run (they join families nobody plays, free will off) on a lot where nobody lives.
    // proclaimaway_force, case = away (one suitable Sim here, one elsewhere) | nobody (only the one elsewhere) | here (both on
    // the lot, one of them inside the house). trigger asks EA's own menu test and lets EA fill its own list; nothing is clicked.
    // lecturelisten_force, case = left (one of two watchers is reset and gets another order, SIMULATED by FplvHold) | stay (both keep watching): EA's lecture at a podium, the
    // chances of the microphone's feedback are 0 until the measured moment and then 1. setup needs time: wait until read says ready.
    // proclaimwait_force, case = late (the other Sim's own order is slow to end, SIMULATED by FplvHold) | near | cancel (as late; the player clicks the order away in the wait):
    // EA's order from the inventory to its end. For late and cancel EA's proclaiming time is shortened for the run (undo restores it).
    // read prints "<switch> force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceProclaim()
        {
            Dispatcher.Register("proclaimaway_force", FplvAwayRun);
            Dispatcher.Register("lecturelisten_force", FplvLectureRun);
            Dispatcher.Register("proclaimwait_force", FplvWaitRun);
        }

        delegate bool FplvTest(Sim a, Megaphone target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FplvMenu(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> listObjs, out List<ObjectPicker.HeaderInfo> headers, out int rows);
        const BindingFlags kFplvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static string sFplvOwner, sFplvCase, sFplvError;  // sFplvOwner = the command whose setup stands
        static int sFplvRound;     // a watching task of an older setup ends when this changes
        static bool sFplvDone;     // the trigger's result is complete
        static int[] sFplvBase;
        static Lot sFplvLot;
        static Sim sFplvActor, sFplvOther, sFplvFar;
        static Megaphone sFplvHorn;
        static readonly List<GameObject> sFplvObjects = new List<GameObject>();

        // ---- shared ------------------------------------------------------------------------------------------------------

        static int[] FplvCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116765) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int FplvDiff(int slot) { return FplvCounters()[slot] - sFplvBase[slot]; }

        static void FplvNeed(string owner, bool triggered)
        {
            if (sFplvOwner != owner) throw new McpException(owner + ": run op setup first");
            if (triggered && sFplvBase == null) throw new McpException(owner + ": run op trigger before read");
            if (!triggered && sFplvBase != null) throw new McpException(owner + ": already triggered, run op setup again");
        }

        static float FplvSize(Lot l) { return (l.Corners[0] - l.Corners[2]).Length(); }

        // The largest lot where nobody lives; house: a furnished one, else an empty one
        static Lot FplvFindLot(bool house)
        {
            Lot best = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household != null || l.IsApartmentLot || l.IsDormitoryLot || l.IsHouseboatLot() || l.IsPlayerHomeLot || l.IsReservedForPlayer || l.IsHomeLotOfVacationingFamily || l.IsFireOnLot()) continue;
                if (house != (l.GetObjects<GameObject>().Length >= 20)) continue;
                if (best == null || FplvSize(l) > FplvSize(best)) best = l;
            }
            if (best == null) throw new McpException("setup: no " + (house ? "furnished house" : "empty lot") + " where nobody lives");
            return best;
        }

        static Household sFplvAlone;  // the caller's own family in the menu test, without a house; undo removes it

        // alone: in a family of his own, so that nobody but the test Sims is on EA's list of whom he could love
        static Sim FplvMake(CASAgeGenderFlags gender, string first, bool alone = false)
        {
            List<Household> homes = new List<Household>();
            foreach (Household h in Household.sHouseholdList) if (!h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.LotHome != sFplvLot && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) homes.Add(h);
            if (!alone && homes.Count == 0) throw new McpException("setup: no family with room for a test Sim");
            if (alone) { sFplvAlone = Household.Create(); sFplvAlone.SetName("Test"); }
            Household home = alone ? sFplvAlone : RandomUtil.GetRandomObjectFromList(homes);
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.YoungAdult; spec.Gender = gender; spec.GivenName = first; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Test";
            home.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
            Sim s = d.CreatedSim ?? d.Instantiate((alone ? sFplvLot : home.LotHome).EntryPoint());
            if (s == null) throw new McpException("setup: a test Sim got no body");
            s.Autonomy.IncrementAutonomyDisabled();  // they are removed in undo, so it isn't taken back
            s.InteractionQueue.CancelAllInteractions();
            return s;
        }

        // Free outdoor points of the lot where a Sim can walk; the game's own routing test decides
        static List<Vector3> FplvPoints(Sim s, int tries)
        {
            List<Vector3> l = new List<Vector3>();
            for (int i = 0; i < tries; i++)
            {
                Vector3 p = sFplvLot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (p != Vector3.Invalid && s.IsPointInLotSafelyRoutable(sFplvLot, p)) l.Add(p);
            }
            if (l.Count < 2) throw new McpException("setup: no free ground on the lot");
            return l;
        }

        static Vector3 FplvPick(List<Vector3> l, Vector3 from, bool farthest)
        {
            Vector3 best = l[0];
            foreach (Vector3 p in l) if (farthest ? (p - from).Length() > (best - from).Length() : (p - from).Length() < (best - from).Length()) best = p;
            return best;
        }

        // The point whose distance to from is nearest to want
        static Vector3 FplvPickAt(List<Vector3> l, Vector3 from, float want)
        {
            Vector3 best = l[0];
            foreach (Vector3 p in l) if (Math.Abs((p - from).Length() - want) < Math.Abs((best - from).Length() - want)) best = p;
            return best;
        }

        static float FplvMinutes(DateAndTime from) { return SimClock.ElapsedTime(TimeUnit.Minutes, from); }

        // One look of a watching task per tick; false = undone or set up again meanwhile, the task must end without touching anything
        static bool FplvTick(int round) { Simulator.Sleep(0u); return round == sFplvRound; }

        static void FplvWatch(Action<int> body)
        {
            int round = sFplvRound;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { body(round); }
                catch (Exception e) { if (round == sFplvRound) { sFplvError = e.GetType().Name + " " + e.Message.Replace('\r', ' ').Replace('\n', ' '); sFplvDone = true; } }
            }));
        }

        // The order a test Sim is busy with. Deaf: goes on until the watching task lets it go, as an order that is slow to end (out of bed, out
        // of the shower). Else it lasts Minutes and ends early for the same exit reasons as EA's own loops.
        sealed class FplvHold : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, FplvHold>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "busy"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public bool Deaf, Runs, Over, Cut;
            public float Minutes;
            protected override bool Run()
            {
                int round = sFplvRound;
                DateAndTime from = SimClock.CurrentTime();
                Runs = true;
                while (round == sFplvRound && (Deaf ? !sFplvLet : FplvMinutes(from) < Minutes))
                {
                    if (!Deaf && Actor.HasExitReason(ExitReason.Default)) { Cut = FplvCancelled(Actor); return false; }
                    Simulator.Sleep(0u);
                }
                Over = true;
                return true;
            }
        }

        static bool sFplvLet;  // the deaf order may end

        static FplvHold FplvKeepBusy(Sim s, bool deaf, float minutes)
        {
            FplvHold h = (FplvHold)FplvHold.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            h.Deaf = deaf; h.Minutes = minutes;
            if (!s.InteractionQueue.Add(h)) throw new McpException("setup: the test Sim does not take the order that keeps them busy");
            return h;
        }

        static string FplvYes(bool b) { return b ? "yes" : "no"; }

        static void FplvLike(Sim a, Sim b, float liking) { Relationship.Get(a, b, true).LTR.SetLiking(liking); }

        static Megaphone FplvGiveHorn(Sim s)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("megaphone", ProductVersion.EP9) as GameObject;
            Megaphone m = g as Megaphone;
            if (m == null) { if (g != null) g.Destroy(); throw new McpException("setup: the game made no megaphone (University not installed?)"); }
            sFplvObjects.Add(m);
            if (!s.Inventory.TryToAddTemporary(m) || !s.Inventory.Contains(m)) throw new McpException("setup: the megaphone is not in the inventory");
            return m;
        }

        static InteractionDefinition FplvSingleton(Type owner, string name)
        {
            Type t = owner.GetNestedType(name, kFplvAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFplvAll);
            if (f == null) throw new McpException("setup: EA's " + name + " not found");
            return (InteractionDefinition)f.GetValue(null);
        }

        static void FplvUndo()
        {
            sFplvRound++;
            FplvChancesBack();
            FplvLoopBack();
            bool any = sFplvOwner != null;
            foreach (Sim s in new Sim[] { sFplvActor, sFplvOther, sFplvFar }) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue.Count > 0) s.SetObjectToReset();
            if (any) RemoveSims(new Args(Util.Obj()));
            if (sFplvAlone != null && sFplvAlone.AllSimDescriptions.Count == 0 && Household.sHouseholdList.Contains(sFplvAlone)) sFplvAlone.Dispose();
            sFplvAlone = null;
            foreach (GameObject g in sFplvObjects) if (!g.HasBeenDestroyed) g.Destroy();
            sFplvObjects.Clear();
            if (any && Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null) Camera.FocusOnLot(Household.ActiveHousehold.LotHome.LotId, 0f);
            sFplvLet = false; sFplvBusy = null;
            sFplvOwner = sFplvCase = sFplvError = null; sFplvBase = null; sFplvDone = false;
            sFplvLot = null; sFplvActor = sFplvOther = sFplvFar = null; sFplvHorn = null;
            sFplvOffered = false; sFplvListed = null;
            sFplvPodium = null; sFplvLectureOrder = null; sFplvReady = sFplvCutA = sFplvCutB = sFplvKept = sFplvOnList = false; sFplvWalk = 0f;
            sFplvOrder = sFplvListen = null; sFplvAnswer = -1; sFplvAnswerAt = sFplvClickAt = sFplvEndAt = -1f; sFplvClickTook = sFplvRomantic = sFplvHornBack = sFplvFree = false;
        }

        // ---- proclaimaway ------------------------------------------------------------------------------------------------

        static bool sFplvOffered;         // EA's menu test said yes
        static List<Sim> sFplvListed;     // the test Sims in EA's list

        static object FplvAwayRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFplvOwner != null; FplvUndo(); return r; }
            FplvCounters();
            if (op == "setup")
            {
                FplvUndo();
                string kind = a.Str("case", "away");
                if (kind != "away" && kind != "nobody" && kind != "here") throw new McpException("proclaimaway_force: case away|nobody|here");
                sFplvOwner = "proclaimaway_force"; sFplvCase = kind;
                sFplvLot = FplvFindLot(true);
                sFplvActor = FplvMake(CASAgeGenderFlags.Male, "Caller", true);
                sFplvHorn = FplvGiveHorn(sFplvActor);
                List<Vector3> free = FplvPoints(sFplvActor, 60);
                sFplvActor.SetPosition(free[0]);
                if (kind != "nobody")
                {
                    sFplvOther = FplvMake(CASAgeGenderFlags.Female, "Here");
                    sFplvOther.SetPosition(FplvPick(free, free[0], true));
                    FplvLike(sFplvActor, sFplvOther, 50f);
                }
                sFplvFar = FplvMake(CASAgeGenderFlags.Female, kind == "here" ? "Inside" : "Away");
                if (kind == "here") sFplvFar.SetPosition(FplvInside());
                FplvLike(sFplvActor, sFplvFar, 50f);
                r["case"] = kind;
                return r;
            }
            if (op == "trigger") { FplvNeed("proclaimaway_force", false); FplvAwayTrigger(); r["done"] = true; return r; }
            if (op != "read") throw new McpException("proclaimaway_force: op setup|trigger|read|undo");
            FplvNeed("proclaimaway_force", true);

            bool on = ModOn("proclaimaway") == true;
            int would = FplvDiff(116759), fixd = FplvDiff(116760), err = FplvDiff(116761);
            bool here = sFplvOther != null && sFplvListed.Contains(sFplvOther), far = sFplvListed.Contains(sFplvFar);
            string verdict = err > 0 || !sFplvDone ? "NOBUG"
                : sFplvCase == "here" ? (sFplvOffered && here && far && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && sFplvOffered && far && here == (sFplvCase == "away") && would == 1 && fixd == 0 ? "BROKEN"
                : on && !far && would == 0 && fixd == 1 && (sFplvCase == "away" ? sFplvOffered && here : !sFplvOffered) ? "FIXED" : "NOBUG";
            r["line"] = "proclaimaway force " + sFplvCase + " (switch " + (on ? "on" : "off") + "): order offered " + (sFplvOffered ? "yes" : "no") + ", Sim on the lot listed " + (sFplvOther == null ? "none there" : here ? "yes" : "no")
                + ", " + (sFplvCase == "here" ? "Sim inside the house" : "Sim elsewhere") + " listed " + (far ? "yes" : "no") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        // A point inside the house: where one of its things stands
        static Vector3 FplvInside()
        {
            foreach (GameObject g in sFplvLot.GetObjects<GameObject>())
                if (g.InWorld && g.Level == 0 && g.RoomId > 0 && !g.IsOutside && g.Parent == null) return g.Position;
            throw new McpException("setup: nothing stands inside the house");
        }

        static void FplvAwayTrigger()
        {
            if (sFplvActor.LotCurrent != sFplvLot || (sFplvOther != null && sFplvOther.LotCurrent != sFplvLot)) throw new McpException("setup: a test Sim is not on the lot");
            if ((sFplvFar.LotCurrent == sFplvLot) != (sFplvCase == "here")) throw new McpException("setup: the second Sim is on the wrong lot");
            if (sFplvCase == "here" && sFplvFar.IsOutside) throw new McpException("setup: the second Sim is not inside the house");
            InteractionDefinition def = FplvSingleton(typeof(Megaphone), "ProclaimLove");
            FplvTest test = (FplvTest)Delegate.CreateDelegate(typeof(FplvTest), def, def.GetType().GetMethod("Test", kFplvAll | BindingFlags.DeclaredOnly));  // bind-ok: the shipped Definition is sealed; Invoke throws on a hooked method
            FplvMenu menu = (FplvMenu)Delegate.CreateDelegate(typeof(FplvMenu), def, def.GetType().GetMethod("PopulatePieMenuPicker", kFplvAll | BindingFlags.DeclaredOnly));  // bind-ok: as above
            int[] was = (int[])FplvCounters().Clone();
            GreyedOutTooltipCallback tip = null;
            bool offered = test(sFplvActor, sFplvHorn, false, ref tip);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, sFplvHorn), sFplvActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ObjectPicker.TabInfo> tabs; List<ObjectPicker.HeaderInfo> heads; int rows;
            menu(ref p, out tabs, out heads, out rows);
            List<Sim> listed = new List<Sim>();
            foreach (ObjectPicker.TabInfo t in tabs)
                foreach (ObjectPicker.RowInfo row in t.RowInfo)
                {
                    Sim s = row.Item as Sim;
                    if (s == null && row.Item is SimDescription) s = ((SimDescription)row.Item).CreatedSim;
                    if (s != null && !listed.Contains(s)) listed.Add(s);
                }
            foreach (Relationship l in sFplvActor.SocialComponent.Relationships)
            {
                Sim s = l.GetOtherSimDescription(sFplvActor.SimDescription).CreatedSim;
                if (s != null && s != sFplvOther && s != sFplvFar) throw new McpException("setup: the caller knows somebody who is no part of the test");
            }
            sFplvOffered = offered; sFplvListed = listed; sFplvBase = was; sFplvDone = true;
        }

        // ---- lecturelisten -----------------------------------------------------------------------------------------------
        // sFplvActor = the lecturer, sFplvOther = the watcher who leaves (case left), sFplvFar = the watcher who stays

        static Podium sFplvPodium;
        static InteractionInstance sFplvLectureOrder;
        static bool sFplvReady;                      // the lecture runs and both are on EA's watcher list
        static bool sFplvCutA, sFplvCutB;            // EA's feedback gave this watcher a cancel reason
        static bool sFplvKept, sFplvOnList;          // the one who left: the new order lasted its whole time; still on the watcher list at the end
        static float[] sFplvMicWas;                  // EA's two chances as shipped, null = not changed
        static float sFplvFailWas;

        static FieldInfo FplvPodiumField(string name)
        {
            FieldInfo f = typeof(Podium).GetField(name, kFplvAll);
            if (f == null) throw new McpException("setup: EA's " + name + " not found");
            return f;
        }

        static void FplvChances(float all)
        {
            FieldInfo mic = FplvPodiumField("kMicrophoneFeedbackChance"), fail = FplvPodiumField("kFeedbackEpicFailChance");
            if (sFplvMicWas == null) { sFplvFailWas = (float)fail.GetValue(null); sFplvMicWas = (float[])mic.GetValue(null); }
            float[] m = new float[sFplvMicWas.Length];
            for (int i = 0; i < m.Length; i++) m[i] = all;
            mic.SetValue(null, m); fail.SetValue(null, all);
        }

        static void FplvChancesBack()
        {
            if (sFplvMicWas == null) return;
            FplvPodiumField("kMicrophoneFeedbackChance").SetValue(null, sFplvMicWas);
            FplvPodiumField("kFeedbackEpicFailChance").SetValue(null, sFplvFailWas);
            sFplvMicWas = null;
        }

        static object FplvLectureRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFplvOwner != null; FplvUndo(); return r; }
            FplvCounters();
            if (op == "setup")
            {
                FplvUndo();
                string kind = a.Str("case", "left");
                if (kind != "left" && kind != "stay") throw new McpException("lecturelisten_force: case left|stay");
                sFplvOwner = "lecturelisten_force"; sFplvCase = kind;
                FplvLectureSetup();
                r["case"] = kind;
                return r;
            }
            if (op == "trigger")
            {
                FplvNeed("lecturelisten_force", false);
                if (sFplvError != null) throw new McpException(sFplvError);
                if (!sFplvReady) throw new McpException("setup: the lecture is not ready yet, wait until read says ready");
                sFplvBase = (int[])FplvCounters().Clone();
                FplvWatch(FplvLectureWatch);
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("lecturelisten_force: op setup|trigger|read|undo");
            FplvNeed("lecturelisten_force", sFplvBase != null);
            r["ready"] = sFplvReady; r["done"] = sFplvDone; r["error"] = sFplvError ?? "none";
            if (sFplvBase == null) return r;

            bool on = ModOn("lecturelisten") == true, left = sFplvCase == "left";
            int would = FplvDiff(116762), fixd = FplvDiff(116763), err = FplvDiff(116764);
            string verdict = err > 0 || !sFplvDone || sFplvError != null || !sFplvCutB ? "NOBUG"
                : !left ? (sFplvCutA && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && would > 0 && fixd == 0 && sFplvCutA && !sFplvKept ? "BROKEN"
                : on && would == 0 && fixd > 0 && !sFplvCutA && sFplvKept && !sFplvOnList ? "FIXED" : "NOBUG";
            r["line"] = "lecturelisten force " + sFplvCase + " (switch " + (on ? "on" : "off") + "): " + (left
                    ? "watcher who left: new order cancelled by the lecture " + FplvYes(sFplvCutA) + ", new order (SIMULATED) lasted its whole time " + FplvYes(sFplvKept) + ", still on the watcher list " + FplvYes(sFplvOnList)
                    : "first watcher cancelled by the lecture " + FplvYes(sFplvCutA))
                + "; watcher who stayed cancelled by the lecture " + FplvYes(sFplvCutB) + "; error " + (sFplvError ?? "none") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static void FplvLectureSetup()
        {
            sFplvLot = FplvFindLot(false);
            sFplvActor = FplvMake(CASAgeGenderFlags.Male, "Speaker");
            sFplvOther = FplvMake(CASAgeGenderFlags.Female, "Leaver");
            sFplvFar = FplvMake(CASAgeGenderFlags.Female, "Stayer");
            List<Vector3> free = FplvPoints(sFplvActor, 100);
            Vector3 spot = FplvPick(free, sFplvLot.GetCenterPosition(), false), forward = new Vector3(0f, 0f, 1f);
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("PodiumClassic", ProductVersion.EP9) as GameObject;
            sFplvPodium = g as Podium;
            if (sFplvPodium == null) { if (g != null) g.Destroy(); throw new McpException("setup: the game made no podium (University not installed?)"); }
            sFplvObjects.Add(sFplvPodium);
            if (!GlobalFunctions.FindGoodLocationNearby(sFplvPodium, ref spot, ref forward)) throw new McpException("setup: no room for the podium");
            sFplvPodium.SetPosition(spot); sFplvPodium.SetForward(forward); sFplvPodium.AddToWorld();
            foreach (Sim s in new Sim[] { sFplvActor, sFplvOther, sFplvFar }) s.SetPosition(FplvPickAt(free, spot, s == sFplvActor ? 4f : 6f));
            Camera.FocusOnLot(sFplvLot.LotId, 0f);
            // EA's lecture ends at once when the lecturer knows no skill
            Skill cook = sFplvActor.SkillManager.AddElement(SkillNames.Cooking);
            if (cook == null) throw new McpException("setup: the lecturer got no skill");
            cook.ForceSkillLevelUp(3);
            FplvChances(0f);
            sFplvLectureOrder = FplvSingleton(typeof(Podium), "GiveLecture").CreateInstance(sFplvPodium, sFplvActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!sFplvActor.InteractionQueue.Add(sFplvLectureOrder)) throw new McpException("setup: the lecture was not accepted");
            FplvWatch(FplvLectureReady);
        }

        static bool FplvLectures() { return sFplvPodium.mCurrentLectureTopic != SkillNames.None && sFplvActor.InteractionQueue.HasInteraction(sFplvLectureOrder); }

        static InteractionInstance FplvWatchOrder(Sim s)
        {
            Type watching = FplvSingleton(typeof(Podium), "WatchLecture").GetType().DeclaringType;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (watching.IsInstanceOfType(i)) return i;
            return null;
        }

        // Setup's second half: wait for the lecture, send the two watchers there, wait until EA lists both
        static void FplvLectureReady(int round)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!FplvLectures())
            {
                if (!FplvTick(round)) return;
                if (FplvMinutes(from) > 60f) throw new McpException("setup: the lecture did not begin");
            }
            foreach (Sim s in new Sim[] { sFplvOther, sFplvFar })
                if (FplvWatchOrder(s) == null)  // EA's own lecture may have sent him already
                    s.InteractionQueue.Add(FplvSingleton(typeof(Podium), "WatchLecture").CreateInstance(sFplvPodium, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            while (!sFplvPodium.mWatchers.Contains(sFplvOther) || !sFplvPodium.mWatchers.Contains(sFplvFar))
            {
                if (!FplvTick(round)) return;
                if (!FplvLectures()) throw new McpException("setup: the lecture ended before both watched");
            }
            sFplvReady = true;
        }

        static bool FplvCancelled(Sim s) { return (s.ExitReason & ExitReason.Canceled) == ExitReason.Canceled; }

        static void FplvLectureWatch(int round)
        {
            FplvHold next = null;
            DateAndTime from = SimClock.CurrentTime();
            if (sFplvCase == "left")
            {
                sFplvOther.SetObjectToReset();
                while (FplvWatchOrder(sFplvOther) != null || sFplvOther.InteractionQueue.Count > 0) { if (!FplvTick(round)) return; if (FplvMinutes(from) > 20f) throw new McpException("the reset watcher keeps an order"); }
                for (int i = 0; i < 5; i++) if (!FplvTick(round)) return;
                next = FplvKeepBusy(sFplvOther, false, 45f);  // our number: longer than the 30 sim-minutes the feedback gets
                while (!next.Runs) { if (!FplvTick(round)) return; if (FplvMinutes(from) > 30f) throw new McpException("the new order does not begin"); }
                if (FplvCancelled(sFplvOther)) throw new McpException("the new order had a cancel reason before the feedback");
            }
            if (!FplvLectures()) throw new McpException("the lecture ended before the feedback");
            FplvChances(1f);
            from = SimClock.CurrentTime();
            // the one who stayed shows that the feedback came: his cancel is EA's normal effect
            while (!sFplvCutB || (next == null && !sFplvCutA))
            {
                if (!FplvTick(round)) return;
                if (FplvCancelled(sFplvFar)) sFplvCutB = true;
                if (next != null ? next.Cut : FplvCancelled(sFplvOther)) sFplvCutA = true;
                if (!FplvLectures() || FplvMinutes(from) > 30f) throw new McpException("no feedback reached the watchers");
            }
            FplvChances(0f);
            while (next != null && sFplvOther.InteractionQueue.HasInteraction(next))
            {
                if (!FplvTick(round)) return;
                if (FplvMinutes(from) > 120f) throw new McpException("the new order does not end");
            }
            if (next != null) { sFplvCutA = next.Cut; sFplvKept = next.Over; }
            sFplvOnList = sFplvPodium.mWatchers.Contains(sFplvOther);
            FplvChancesBack();
            sFplvDone = true;
        }

        // ---- proclaimwait ------------------------------------------------------------------------------------------------
        // sFplvActor = the proclaimer, sFplvOther = the Sim he picked. Times are sim-minutes since the proclaimer took the megaphone; -1 = never

        // Our numbers, sim-minutes since the proclaimer took the megaphone. In the first run EA read the answer after minute 14 and the order was over at 24,
        // with the proclaiming time cut to 2: by minute 25 EA's own code is past the reading, and the other Sim is free only after that.
        const float kFplvClick = 25f, kFplvFree = 30f;
        static FplvHold sFplvBusy;                   // cases late and cancel: what the other Sim is busy with
        static InteractionInstance sFplvOrder, sFplvListen;
        static int sFplvAnswer = -1;                 // EA's ProclaimationResponse, 0 and 1 = refused; -1 = the listener got no order
        static float sFplvAnswerAt = -1f, sFplvClickAt = -1f, sFplvEndAt = -1f;
        static float sFplvWalk;                      // metres between the two
        static bool sFplvClickTook, sFplvRomantic, sFplvHornBack, sFplvFree;
        static float sFplvLoopWas = -1f;             // EA's kLoopTime as shipped, below 0 = not changed

        static FieldInfo FplvLoopTime()
        {
            Type t = typeof(Megaphone).GetNestedType("ProclaimLove", kFplvAll);
            FieldInfo f = t == null ? null : t.GetField("kLoopTime", kFplvAll);
            if (f == null) throw new McpException("setup: EA's kLoopTime not found");
            return f;
        }

        static void FplvLoopBack()
        {
            if (sFplvLoopWas < 0f) return;
            FplvLoopTime().SetValue(null, sFplvLoopWas);
            sFplvLoopWas = -1f;
        }

        static object FplvWaitRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFplvOwner != null; FplvUndo(); return r; }
            FplvCounters();
            if (op == "setup")
            {
                FplvUndo();
                string kind = a.Str("case", "late");
                if (kind != "late" && kind != "near" && kind != "cancel") throw new McpException("proclaimwait_force: case late|near|cancel");
                sFplvOwner = "proclaimwait_force"; sFplvCase = kind;
                FplvWaitSetup();
                r["case"] = kind; r["metres"] = Math.Round(sFplvWalk);
                return r;
            }
            if (op == "trigger")
            {
                FplvNeed("proclaimwait_force", false);
                if (sFplvActor.LotCurrent != sFplvLot || sFplvOther.LotCurrent != sFplvLot) throw new McpException("setup: a test Sim is not on the lot");
                if (Relationship.Get(sFplvActor, sFplvOther, true).AreRomantic()) throw new McpException("setup: the two are romantic already");
                if (sFplvBusy != null && !sFplvBusy.Runs) throw new McpException("setup: the other Sim is not busy yet");
                InteractionInstance order = FplvSingleton(typeof(Megaphone), "ProclaimLove").CreateInstance(sFplvHorn, sFplvActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                order.SelectedObjects = new List<object> { sFplvOther };  // what the menu's list hands over
                int[] was = (int[])FplvCounters().Clone();
                if (!sFplvActor.InteractionQueue.Add(order)) throw new McpException("setup: the order was not accepted");
                sFplvOrder = order; sFplvBase = was;
                FplvWatch(FplvWaitWatch);
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("proclaimwait_force: op setup|trigger|read|undo");
            FplvNeed("proclaimwait_force", true);

            bool on = ModOn("proclaimwait") == true, yes = sFplvAnswer == 2 || sFplvAnswer == 3;
            int would = FplvDiff(116756), fixd = FplvDiff(116757), err = FplvDiff(116758), none = FplvDiff(116765);
            bool clean = err == 0 && sFplvDone && sFplvError == null && sFplvFree && sFplvHornBack;
            string verdict = !clean ? "NOBUG"
                : sFplvCase == "near" ? (yes && sFplvRomantic && would + fixd + none == 0 ? "CONTROL" : "NOBUG")
                : sFplvCase == "cancel" ? (on && sFplvClickTook && sFplvEndAt - sFplvClickAt < 15f && !sFplvRomantic && would == 0 && fixd == 0 && none == 1 ? "CANCELLED" : "NOBUG")
                : !on && yes && !sFplvRomantic && would == 1 && fixd + none == 0 ? "BROKEN"
                : on && yes && sFplvRomantic && fixd == 1 && would + none == 0 ? "FIXED" : "NOBUG";
            r["done"] = sFplvDone; r["error"] = sFplvError ?? "none";
            r["line"] = "proclaimwait force " + sFplvCase + " (switch " + (on ? "on" : "off") + "): " + Math.Round(sFplvWalk) + " m apart" + (sFplvCase == "near" ? "" : ", the other Sim busy until minute " + kFplvFree + (sFplvCase == "cancel" ? " and the end of the order" : "") + " (SIMULATED)") + ", proclaiming time " + Math.Round((float)FplvLoopTime().GetValue(null), 1)
                + "; answer " + (sFplvAnswer < 0 ? "none" : yes ? "yes" : "no") + " at " + Math.Round(sFplvAnswerAt, 1) + ", cancel click at " + Math.Round(sFplvClickAt, 1) + ", order over at " + Math.Round(sFplvEndAt, 1)
                + "; romantic " + FplvYes(sFplvRomantic) + ", megaphone back " + FplvYes(sFplvHornBack) + ", listener free " + FplvYes(sFplvFree) + "; error " + (sFplvError ?? "none")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + ", no answer " + none + "; verdict: " + verdict;
            return r;
        }

        static void FplvWaitSetup()
        {
            sFplvLot = FplvFindLot(false);
            sFplvActor = FplvMake(CASAgeGenderFlags.Male, "Caller");
            sFplvOther = FplvMake(CASAgeGenderFlags.Female, "Loved");
            sFplvHorn = FplvGiveHorn(sFplvActor);
            FplvLike(sFplvActor, sFplvOther, 90f);  // above EA's threshold for a yes (75)
            List<Vector3> free = FplvPoints(sFplvActor, 150);
            Vector3 at = FplvPick(free, sFplvLot.GetCenterPosition(), false), other = FplvPickAt(free, at, 4f);
            sFplvWalk = (other - at).Length();
            if (sFplvWalk > 10f || sFplvWalk < 1f) throw new McpException("setup: no two fitting points on the lot, best " + Math.Round(sFplvWalk) + " m apart");
            sFplvActor.SetPosition(at); sFplvOther.SetPosition(other);
            Camera.FocusOnLot(sFplvLot.LotId, 0f);
            if (sFplvCase == "near") return;  // EA's own time
            FieldInfo loop = FplvLoopTime();
            sFplvLoopWas = (float)loop.GetValue(null);
            loop.SetValue(null, 2f);
            sFplvBusy = FplvKeepBusy(sFplvOther, true, 0f);
        }

        // The click on the order in the queue on screen. EA's code works on the Sim the player has selected, so the test Sim is that one for this call.
        static bool FplvClickAway()
        {
            Sims3.Gameplay.UI.HudModel hud = Responder.Instance.HudModel as Sims3.Gameplay.UI.HudModel;
            FieldInfo one = typeof(PlumbBob).GetField("sSingleton", kFplvAll), sel = typeof(PlumbBob).GetField("mSelectedActor", kFplvAll);
            object bob = one == null ? null : one.GetValue(null);
            if (hud == null || bob == null || sel == null) throw new McpException("the queue on screen was not found");
            object was = sel.GetValue(bob);
            try { sel.SetValue(bob, sFplvActor); return hud.CancelInteraction(sFplvOrder.Id); }
            finally { sel.SetValue(bob, was); }
        }

        static void FplvWaitWatch(int round)
        {
            FieldInfo answer = null;
            DateAndTime from = SimClock.CurrentTime();
            while (!sFplvHorn.ActorsUsingMe.Contains(sFplvActor))
            {
                if (!FplvTick(round)) return;
                if (!sFplvActor.InteractionQueue.HasInteraction(sFplvOrder) || FplvMinutes(from) > 60f) throw new McpException("the proclaimer did not begin");
            }
            from = SimClock.CurrentTime();
            Type listening = typeof(Megaphone).GetNestedType("ListenToLoveProclaimation", kFplvAll);
            if (listening != null) answer = listening.GetField("mAcceptedProclaimation", kFplvAll);
            if (answer == null) throw new McpException("EA's listening order not found");
            while (true)
            {
                if (sFplvListen == null)
                    foreach (InteractionInstance i in sFplvOther.InteractionQueue.InteractionList) if (listening.IsInstanceOfType(i)) sFplvListen = i;
                float now = FplvMinutes(from);
                bool runs = sFplvActor.InteractionQueue.HasInteraction(sFplvOrder), listens = sFplvListen != null && sFplvOther.InteractionQueue.HasInteraction(sFplvListen);
                if (sFplvAnswerAt < 0f && listens && sFplvOther.SynchronizationTarget == sFplvActor && sFplvOther.SynchronizationRole == Sim.SyncRole.Receiver && sFplvOther.SynchronizationLevel >= Sim.SyncLevel.Routed) sFplvAnswerAt = now;
                if (sFplvCase == "cancel" && runs && sFplvClickAt < 0f && sFplvAnswerAt < 0f && now >= kFplvClick) { sFplvClickAt = now; sFplvClickTook = FplvClickAway(); }
                // EA reads the answer once more after the closing animation: in case cancel the other Sim stays busy until the proclaimer's order is over
                if (now >= kFplvFree && (sFplvCase != "cancel" || !runs)) sFplvLet = true;
                if (!runs && sFplvEndAt < 0f) sFplvEndAt = now;
                if (!runs && !listens) break;
                if (now > 200f) throw new McpException(runs ? "the order does not end" : "the listener stays bound");
                if (!FplvTick(round)) return;
            }
            sFplvFree = true;
            sFplvAnswer = sFplvListen == null ? -1 : Convert.ToInt32(answer.GetValue(sFplvListen));
            sFplvRomantic = Relationship.Get(sFplvActor, sFplvOther, true).AreRomantic();
            sFplvHornBack = sFplvActor.Inventory.Contains(sFplvHorn);
            sFplvDone = true;
        }
    }
}
