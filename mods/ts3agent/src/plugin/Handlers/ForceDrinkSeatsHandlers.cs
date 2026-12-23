using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of ts3fixes DrinkSeats.cs (one agent step per case; ops setup|trigger|next|look|read|undo; read prints
    // "<case> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A TV, a sofa for three, an armchair and a dining chair are set up on free ground of the home lot and removed in undo. A grown-up of the household
    // gets a glass that does not run dry. next writes down how the last case ended and gives the order of the next one.
    //   drinkgroup (switch drinksit): a second Sim, in a group with the first, sits on a loveseat; a professional bar with two stools stands nearer.
    //   drinkstools (switch drinksit): a bar with two stools as well, on a community lot, and the sofa is the nearer seat.
    //   look {seconds?: 20 with the switch on, 8 off}: normal speed, camera on the Sim from the front, near enough for hands and seat; it follows him.
    //     "PICTURE <case> <on|off> start|end <UTC time> <epoch ms>" in ts3native.log, so that pictures of the window can be matched.
    public static partial class Handlers
    {
        static void RegisterForceDrinkSeats()
        {
            Dispatcher.Register("carryseat_force", delegate (Args a) { return FdsRun(a, 0); });
            Dispatcher.Register("drinksit_force", delegate (Args a) { return FdsRun(a, 1); });
            Dispatcher.Register("tvsip_force", delegate (Args a) { return FdsRun(a, 2); });
            Dispatcher.Register("drinkgroup_force", delegate (Args a) { return FdsRun(a, 3); });
            Dispatcher.Register("glassrows_force", delegate (Args a) { return FdsRun(a, 4); });
            Dispatcher.Register("drinkstools_force", delegate (Args a) { return FdsRun(a, 5); });
        }

        static readonly string[] kFdsSwitch = { "carryseat", "drinksit", "tvsip", "drinksit", "glassrows", "drinksit" };
        static readonly string[] kFdsName = { "carryseat", "drinksit", "tvsip", "drinkgroup", "glassrows", "drinkstools" };
        static readonly int[] kFdsWould = { 90000, 90003, 90006, 90003, 90020, 90003 };
        const BindingFlags kFdsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdsBase;
        static Sim sFdsSim;
        static TV sFdsTv;
        static GameObject sFdsBar, sFdsStool, sFdsLove;
        static Sim sFdsMate;
        static readonly List<GameObject> sFdsSeats = new List<GameObject>();
        static Vector3 sFdsStand, sFdsAway;
        static Lot sFdsLot;
        static int sFdsCase, sFdsSips;
        static bool sFdsBug;
        static string sFdsWhat, sFdsWhatWas;
        static bool sFdsBugWas;
        static int sFdsReads, sFdsLogGen;
        static InteractionInstance sFdsWatch;

        // Runs a piece of code as an order of this Sim, in his own task.
        sealed class FdsJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            sealed class Definition : InteractionDefinition<Sim, Sim, FdsJob>
            {
                protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair iop) { return "Repro step"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return a == target; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public static Sims3.Gameplay.Function Todo;
            protected override bool Run() { if (Todo != null) Todo(); return true; }
        }

        // An object of this class from the catalogue, out of the world.
        static GameObject FdsNew(string type, string hint)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (IsOfTypeName(g.GetType(), type)) return g;
                g.Destroy();
            }
            throw new McpException("no object of class " + type + " in the catalogue");
        }

        static bool FdsPut(GameObject g, Vector3 at, float dx, float dz, float fz, bool test)
        {
            Vector3 p = new Vector3(at.x + dx, 0f, at.z + dz), f = new Vector3(0f, 0f, fz);
            p.y = World.GetTerrainHeight(p.x, p.z);
            if (test) return Math.Abs(p.y - at.y) < 0.1f && World.TestObjectPlacement(g.ObjectId, TestObjectPlacementBooleans.None, p, f);
            g.SetPosition(p);
            g.SetForward(f);
            g.AddToWorld();
            if (sFdsLot == sFdsSim.LotHome) g.SetOwnerLot(sFdsLot);
            return true;
        }

        // Two stools at the bar, where the player's Buy tool puts them.
        static void FdsStools()
        {
            foreach (Slot at in sFdsBar is Bar ? new Slot[] { Bar.kSlotStoolL, Bar.kSlotStoolR } : (Slot[])typeof(BarProfessional).GetField("kStoolSlots", kFdsAll).GetValue(null))
            {
                sFdsStool = FdsNew("ChairBarStool", "stool");
                sFdsStool.AddToWorld();
                sFdsStool.ParentToSlot(sFdsBar, at);
                sFdsSeats.Add(sFdsStool);
            }
        }

        static bool FdsSet(Lot lot)
        {
            float[] x = { 0f, 2.5f, -2.5f };
            for (int i = 0; i < (sFdsLot != sFdsSim.LotHome ? 60 : 400); i++)
            {
                Vector3 at = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (at == Vector3.Invalid || World.GetRoomId(at) != 0 || LotManager.GetLotAtPoint(at) != lot || LotManager.GetLotAtPoint(at + new Vector3(8f, 0f, 5f)) != lot || LotManager.GetLotAtPoint(at + new Vector3(-4f, 0f, 5f)) != lot) continue;
                at.y = World.GetTerrainHeight(at.x, at.z);
                bool ok = FdsPut(sFdsTv, at, 0f, 0f, 1f, true) && FdsPut(sFdsTv, at, 0f, 2f, 1f, true) && FdsPut(sFdsTv, at, 4f, 2f, 1f, true) && FdsPut(sFdsTv, at, 4f, 5f, 1f, true);
                for (int k = 0; ok && k < 3; k++) ok = FdsPut(sFdsSeats[k], at, x[k], 4f, -1f, true);
                float bar = sFdsLove != null ? -3.5f : 7f;  // with the group: right beside him
                if (ok && sFdsBar != null) ok = FdsPut(sFdsBar, at, bar, 1f, -1f, true) && FdsPut(sFdsTv, at, bar, -0.8f, 1f, true) && FdsPut(sFdsTv, at, bar, 2.8f, 1f, true);
                if (ok && sFdsLove != null) ok = FdsPut(sFdsLove, at, 7f, 4f, -1f, true) && FdsPut(sFdsTv, at, 7f, 2.5f, 1f, true);
                if (!ok) continue;
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(lot))  // no seat of the house within the reach of the test
                    if (g != null && g.InWorld && g.RoomId == 0 && SittingHelpers.CastToSittable(g) != null && g.GetDistanceToObjectSquared(sFdsSim) >= 0f && (g.Position - at).LengthSqr() < 18f * 18f) { ok = false; break; }
                if (!ok) continue;
                FdsPut(sFdsTv, at, 0f, 0f, 1f, false);
                for (int k = 0; k < 3; k++) FdsPut(sFdsSeats[k], at, x[k], 4f, -1f, false);
                sFdsStand = new Vector3(at.x, at.y, at.z + 2.2f);
                sFdsAway = new Vector3(at.x + 4f, at.y, at.z + 2f);
                if (sFdsBar != null) { FdsPut(sFdsBar, at, bar, 1f, -1f, false); FdsStools(); }
                if (sFdsLove != null) FdsPut(sFdsLove, at, 7f, 4f, -1f, false);
                return true;
            }
            return false;
        }

        static void FdsSetUp(int part)
        {
            sFdsTv = (TV)FdsNew("TVCheap", "tv");
            foreach (string t in new string[] { "Sofa", "ChairLiving", "ChairDining" }) sFdsSeats.Add(FdsNew(t, t.ToLowerInvariant()));
            if (part == 3)
            {
                sFdsBar = FdsNew("BarProfessional", "bar");
                sFdsLove = FdsNew("Loveseat", "loveseat");
                sFdsSeats.Add(sFdsLove);
                foreach (Sim m in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (m != sFdsSim && m.IsHuman && m.InWorld && m.SimDescription.TeenOrAbove && !m.IsSleeping && !m.SimInRabbitHolePosture && m.Parent == null && m.Service == null && m.SimDescription.AssignedRole == null && !m.SimDescription.IsGhost
                        && m.LotCurrent != null && !m.LotCurrent.IsWorldLot && m.GetObjectInRightHand() == null && (sFdsMate == null || m.Household == sFdsSim.Household) && GroupingSituation.CanStartGroupingSituation(sFdsSim, m)) sFdsMate = m;
                if (sFdsMate == null) throw new McpException("no adult Sim for the group");
            }
            if (part != 5)
            {
                sFdsLot = sFdsSim.LotHome;
                if (!FdsSet(sFdsLot)) throw new McpException("no free level ground for a living room on the home lot");
                return;
            }
            sFdsBar = FdsNew("Bar", "bar");
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsCommunityLot && !l.IsFireOnLot()) { sFdsLot = l; if (FdsSet(l)) return; }
            throw new McpException("no community lot with free level ground for a bar");
        }

        static void FdsJobNow(Sims3.Gameplay.Function f)
        {
            FdsJob.Todo = f;
            InteractionInstance i = FdsJob.Singleton.CreateInstance(sFdsSim, sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            // rows of no worth, as EA's sip has them: he does not get up for it
            PosturePreconditionOptionsData d = new PosturePreconditionOptionsData();
            foreach (CommodityKind k in new CommodityKind[] { CommodityKind.Standing, CommodityKind.Sitting, CommodityKind.CarryingObject }) d.AddOption(new PosturePreconditionSetData(k, 0f));
            i.PosturePreconditions = new PreconditionOptions(d);
            if (!sFdsSim.InteractionQueue.Add(i)) throw new McpException("the Sim takes no order");
        }

        static void FdsOrder(InteractionInstance i) { if (!sFdsSim.InteractionQueue.Add(i)) throw new McpException("the game refused the order " + i.GetType().Name); }

        // Enough for the whole test: a glass of the game holds 4 to 8 sips, one every 4 to 18 minutes.
        static Glass FdsFullGlass()
        {
            Glass g = Bartending.CreateGlassOutOfWorld() as Glass;
            if (g == null) return null;
            typeof(Glass).GetField("mTotalSips", kFdsAll).SetValue(g, 50);
            typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).SetValue(g, 50);
            return g;
        }

        // Needs full, no work within a day (EA's EnsureVacationDays); asked for at every step, so nobody passes out or drives off to work.
        static void FdsCare(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null) return;
            foreach (CommodityKind k in kShownMotives) if (s.Motives.HasMotive(k)) s.Motives.SetMax(k);
            if (s.Occupation != null) s.Occupation.EnsureVacationDays(24f);
        }

        // The family keeps still for the test: in r22-c1 their talks took the Sim off her seat.
        static void FdsFamily(bool free) { AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", "household" }, { "enabled", free } })); foreach (Sim s in Household.ActiveHousehold.Sims) if (!free && s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); }

        // A full glass in his hand, as after CarrySystem.PickUp from a bar.
        static void FdsGlass()
        {
            FdsJobNow(delegate
            {
                Glass g = FdsFullGlass();
                if (g == null) return;
                g.AddToWorld();
                g.ParentToSlot(sFdsSim, Sim.ContainmentSlots.RightHand);
                CarrySystem.EnterWhileHolding(sFdsSim, g);
                sFdsSim.Posture = new Glass.CarryingGlassPosture(sFdsSim, g);
            });
        }

        // A glass of the Into the Future bar or of a keg in his hand, and EA's push to drink it.
        static void FdsOtherGlass(bool keg)
        {
            FdsJobNow(delegate
            {
                GameObject g = (keg ? GlobalFunctions.CreateObjectOutOfWorld("accessoryCupEP09", ProductVersion.EP9) : GlobalFunctions.CreateObjectOutOfWorld("accessoryGlassEP11", ProductVersion.EP11)) as GameObject;
                FutureBar.FutureBarGlass f = g as FutureBar.FutureBarGlass;
                JuiceKeg.Glass k = g as JuiceKeg.Glass;
                if (f == null && k == null) return;
                g.SetGeometryState("full");
                if (f != null) f.Contents.mDrinkName = "ServoJuice";
                g.AddToWorld();
                g.ParentToSlot(sFdsSim, Sim.ContainmentSlots.RightHand);
                CarrySystem.EnterWhileHolding(sFdsSim, (ICarryable)g);
                if (f != null) f.PushDrinkAsContinuation(sFdsSim); else k.PushDrinkAsContinuation(sFdsSim);
            });
        }

        // The order at a bar ends with this: a new glass in the hand and EA's push to drink it.
        static void FdsServed()
        {
            FdsJobNow(delegate
            {
                Glass g = FdsFullGlass();
                if (g == null) return;
                g.AddToWorld();
                g.ParentToSlot(sFdsSim, Sim.ContainmentSlots.RightHand);
                CarrySystem.EnterWhileHolding(sFdsSim, g);
                g.PushDrinkAsContinuation(sFdsSim);
            });
        }

        static void FdsSitOn(GameObject seat) { FdsOrder(Sit.Singleton.CreateInstance(seat, sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); }

        // A stool of the bar he does not sit on: the game refuses the order to sit where a Sim sits already (Sit.Definition.Test, r22-sv2b).
        static GameObject FdsOtherStool()
        {
            foreach (GameObject g in sFdsSeats) if (g is Sims3.Gameplay.Objects.Seating.ChairBarStool && g.Parent == sFdsBar && !g.InUse && g != sFdsSim.Posture.Container) return g;
            throw new McpException("no free stool at the bar of the test");
        }

        static Glass FdsHeld() { return sFdsSim.GetObjectInRightHand() as Glass; }

        static void FdsWatchTv()
        {
            List<string> all = TVChannelData.GetChannelNames((TVChannelLevel)typeof(TV).GetField("mCurrenMaxSupportedChannelLevel", kFdsAll).GetValue(sFdsTv));
            FdsOrder(new TV.WatchTV.Definition("Watch TV", all[0]).CreateInstance(sFdsTv, sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        // Go Here to the spot away from the seats, as the player's click.
        static void FdsGoAway()
        {
            GoHere(new Args(new Dictionary<string, object> { { "sim", sFdsSim.SimDescription.SimDescriptionId.ToString() }, { "x", (double)sFdsAway.x }, { "y", (double)sFdsAway.y }, { "z", (double)sFdsAway.z }, { "exact", true } }));
        }

        static void FdsTaste() { if (FdsHeld() == null) { FdsServed(); return; } FdsOrder(Glass.DrinkAndReact.Singleton.CreateInstance(FdsHeld(), sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); }

        static void FdsTvOn()
        {
            List<string> all = TVChannelData.GetChannelNames((TVChannelLevel)typeof(TV).GetField("mCurrenMaxSupportedChannelLevel", kFdsAll).GetValue(sFdsTv));
            sFdsTv.TurnTvOn(all[0], sFdsSim);
        }

        static void FdsNoSeats()
        {
            foreach (GameObject g in new List<GameObject>(sFdsSeats))
            {
                if (g != null && !g.HasBeenDestroyed && g.InUse) { FdsNote("the " + g.GetType().Name + " is free", false); continue; }
                if (g != null && !g.HasBeenDestroyed) g.Destroy();
                sFdsSeats.Remove(g);
            }
        }

        static string FdsSeat()
        {
            SittingPosture p = sFdsSim.Posture as SittingPosture;
            return p == null ? null : p.Container != null ? p.Container.GetType().Name : "a seat";
        }

        // The watch that is going on: the head of the queue, begun and not over. RunningInteraction is the sip while he drinks inside the watch (r22-d1).
        static InteractionInstance FdsWatchNow()
        {
            InteractionInstance h = sFdsSim.InteractionQueue.GetHeadInteraction();
            return h is TV.WatchTV && h.StandardEntryCalled && !h.StandardExitCalled && !h.Cancelled ? h : null;
        }
        static bool FdsWatches() { return FdsWatchNow() != null; }

        static string FdsName(InteractionInstance i) { return i == null ? "none" : i.GetType().DeclaringType != null ? i.GetType().DeclaringType.Name + "." + i.GetType().Name : i.GetType().Name; }

        // One line a second to ts3native.log while a case runs (a line that did not change only every fifth second).
        static void FdsWatchLog(int part)
        {
            Sim s = sFdsSim;
            string arm = kFdsName[part] + " " + (ModOn(kFdsSwitch[part]) == true ? "on" : "off");
            int gen = ++sFdsLogGen;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                string last = null;
                for (int n = 0; n < 240 && gen == sFdsLogGen && s != null && !s.HasBeenDestroyed; n++)
                {
                    InteractionInstance h = s.InteractionQueue.GetHeadInteraction();
                    SittingPosture p = s.Posture as SittingPosture;
                    Glass g = s.GetObjectInRightHand() as Glass;
                    string now = "head " + FdsName(h) + (h != null ? (h.StandardEntryCalled ? " begun" : " waiting") + (h.StandardExitCalled ? " over" : "") + (h.Cancelled ? " cancelled" : "") : "") + ", running " + FdsName(s.InteractionQueue.RunningInteraction)
                        + ", next " + FdsName(s.InteractionQueue.GetNextInteraction()) + ", " + (p != null && p.Container != null ? "sits on " + p.Container.GetType().Name : s.Posture != null ? s.Posture.GetType().Name : "no posture") + ", exit " + s.ExitReason
                        + ", TV " + (sFdsTv != null && sFdsTv.TurnedOn ? "on" : "off") + ", sips " + (g != null ? typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).GetValue(g).ToString() : "-");
                    if (now != last || n % 5 == 0) DiagLine("STATE " + arm + " " + DateTime.UtcNow.ToString("HH:mm:ss") + "Z: " + now);
                    last = now;
                    int t0 = System.Environment.TickCount;
                    while (System.Environment.TickCount - t0 < 1000) Simulator.Sleep(0);
                }
            }));
        }

        // How the last case ended: ok is false when it is the bug (or an order was not kept).
        static void FdsNote(string what, bool ok) { sFdsWhat += (sFdsWhat.Length > 0 ? ", " : "") + what + " " + ok; if (!ok) sFdsBug = true; }

        static bool FdsThere() { return sFdsSim.Posture is Glass.CarryingGlassPosture && (sFdsSim.Position - sFdsAway).LengthSqr() < 2.25f; }

        static void FdsNext(int part)
        {
            sFdsCase++;
            if (part == 0)
                switch (sFdsCase)
                {
                    case 1: FdsNote("sits (" + (FdsSeat() ?? "stands") + "), watches " + FdsWatches() + ":", FdsSeat() != null && FdsWatches()); sFdsSim.InteractionQueue.CancelAllInteractions(); FdsGoAway(); return;
                    case 2: FdsNote("goes and stands where the player sends him", FdsThere()); FdsNoSeats(); FdsWatchTv(); return;
                    default: FdsNote("without seats " + (FdsSeat() == null ? "stands" : "sits") + ", watches " + FdsWatches() + ", " + (sFdsSim.Position - sFdsTv.Position).Length().ToString("0.0") + " m from the TV:", FdsSeat() == null && FdsWatches()); return;
                }
            if (part == 1)
                switch (sFdsCase)
                {
                    case 1: FdsNote("sits down with the drink (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null); FdsGoAway(); return;
                    case 2: FdsNote("goes and stands where the player sends him", FdsThere()); FdsTvOn(); FdsTaste(); return;
                    case 3: { IGameObject c = sFdsSim.Posture.Container; FdsNote("sits before the running TV (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && GameObject.MutuallyFacing(c, sFdsTv) > 0f); FdsGoAway(); return; }
                    case 4: FdsNote("again where the player sends him", FdsThere()); FdsNoSeats(); FdsTaste(); return;
                    default: FdsNote("without seats stands", FdsSeat() == null && FdsHeld() != null); return;
                }
            if (part == 3)
                switch (sFdsCase)
                {
                    case 1:
                        FdsNote("sits with the group (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && sFdsSim.Posture.Container == sFdsLove);
                        if (sFdsSim.GetSituationOfType<GroupingSituation>() != null) sFdsSim.GetSituationOfType<GroupingSituation>().LeaveGroup(sFdsMate);
                        FdsGoAway();
                        return;
                    case 2: GoHere(new Args(new Dictionary<string, object> { { "sim", sFdsSim.SimDescription.SimDescriptionId.ToString() }, { "x", (double)sFdsStand.x - 1.2 }, { "y", (double)sFdsStand.y }, { "z", (double)sFdsStand.z }, { "exact", true } })); FdsTaste(); return;
                    case 3: FdsNote("alone he leaves the stools for guests who order (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && sFdsSim.Posture.Container.Parent != sFdsBar); FdsGoAway(); FdsMateGone(); return;
                    case 4: foreach (GameObject g3 in new List<GameObject>(sFdsSeats)) if (g3.Parent != sFdsBar) { sFdsSeats.Remove(g3); g3.Destroy(); } FdsTaste(); return;
                    default: FdsNote("with no other seat he takes such a stool (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && sFdsSim.Posture.Container.Parent == sFdsBar); return;
                }
            if (part == 4)
                switch (sFdsCase)
                {
                    case 1: FdsNote("keeps the seat for a glass of the future bar (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null); sFdsSim.InteractionQueue.CancelAllInteractions(); FdsGoAway(); return;
                    case 2: FdsOtherGlass(true); return;
                    default: FdsNote("sits down with a glass from the keg (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null); return;
                }
            if (part == 5)
                switch (sFdsCase)
                {
                    case 1:
                        FdsNote("takes a stool at the bar before the nearer sofa (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && sFdsSim.Posture.Container.Parent == sFdsBar);
                        FdsGoAway();
                        FdsJobNow(delegate { Glass h = FdsHeld(); if (h != null) h.PutGlassAway(); });
                        FdsSitOn(FdsOtherStool());
                        return;
                    case 2: FdsServed(); return;
                    default: FdsNote("one who sits on a stool keeps it for his drink (" + (FdsSeat() ?? "stands") + ")", FdsSeat() != null && sFdsSim.Posture.Container.Parent == sFdsBar && FdsHeld() != null); return;
                }
            Glass g = FdsHeld();
            int left = g != null ? (int)typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).GetValue(g) : -1;
            FdsNote("drinks in the seat (" + (FdsSeat() ?? "stands") + ", sips " + sFdsSips + " > " + left + ")", FdsSeat() != null && left >= 0 && left < sFdsSips);
            FdsNote("the same watch goes on", FdsWatchNow() == sFdsWatch && sFdsWatch != null);
        }

        static string FdsNow() { return DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff") + "Z " + EpochMs(); }

        // The camera stands before the Sim, a little to the side, at the height of his head; it moves when he does. The second half of the time it
        // stands behind him and to the side when a TV is part of the case, so that he and the screen are in one picture.
        static object FdsLook(int part, Args a)
        {
            bool on = ModOn(kFdsSwitch[part]) == true;
            string arm = kFdsName[part] + " " + (on ? "on" : "off");
            int ms = (int)(a.Double("seconds", on ? 20 : 8) * 1000);
            Sim s = sFdsSim;
            SetSpeed(new Args(new Dictionary<string, object> { { "speed", "normal" } }));
            try { CameraController.DisableObjectFollow(); CameraController.Untether(); } catch (Exception) { }
            int gen = ++sPanGen;  // shared with camera_pan: one of them moves the camera
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                int t0 = System.Environment.TickCount;
                Vector3 at = Vector3.Invalid, way = Vector3.Invalid;
                bool tv = part <= 2, behind = false;
                DiagLine("PICTURE " + arm + " start " + FdsNow());
                while (sPanGen == gen && s != null && !s.HasBeenDestroyed && System.Environment.TickCount - t0 < ms)
                {
                    Vector3 p = s.Position, f = s.ForwardVector;
                    if (tv && !behind && System.Environment.TickCount - t0 > ms / 2) { behind = true; at = Vector3.Invalid; DiagLine("PICTURE " + arm + " from behind " + FdsNow()); }
                    if (at == Vector3.Invalid || (p - at).LengthSqr() > 0.04f || (f - way).LengthSqr() > 0.1f)
                    {
                        at = p; way = f;
                        Vector3 side = new Vector3(f.z, 0f, -f.x);
                        bool sits = s.Posture is SittingPosture;
                        Vector3 eye = behind ? p - f * 2.4f + side * 1.9f : p + f * (sits ? 1.9f : 2.5f) + side * 1.1f, see = behind ? p + f * 1.8f : p;
                        CameraController.SetPositionAndTarget(new Vector3(eye.x, p.y + (behind ? 2.3f : sits ? 1.5f : 1.8f), eye.z), new Vector3(see.x, p.y + (behind ? 0.6f : sits ? 0.7f : 1.1f), see.z));
                    }
                    Simulator.Sleep(0);
                }
                SittingPosture seat = s.Posture as SittingPosture;
                DiagLine("PICTURE " + arm + " end " + FdsNow() + ", " + (seat != null && seat.Container != null ? "sits on " + seat.Container.GetType().Name : "stands") + ", in the hand " + (s.GetObjectInRightHand() != null ? s.GetObjectInRightHand().GetType().Name : "nothing"));
            }));
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "PICTURE " + arm + ", " + ms / 1000 + " s from " + FdsNow();
            return r;
        }

        // The second Sim may go: he gets up and has his own will again.
        static void FdsMateGone()
        {
            Sim m = sFdsMate;
            sFdsMate = null;
            if (m == null || m.HasBeenDestroyed) return;
            if (m.GetSituationOfType<GroupingSituation>() != null) m.GetSituationOfType<GroupingSituation>().LeaveGroup(m);
            m.InteractionQueue.CancelAllInteractions();
            m.SetObjectToReset();
            AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", m.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
        }

        static object FdsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdsName[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFdsSim != null; FdsUndo(); return r; }
            if (op == "setup")
            {
                if (sFdsSim != null) throw new McpException(sw + "_force: the last test is still being cleared, run op undo");
                List<Sim> who = new List<Sim>(Household.ActiveHousehold.Sims);
                if (Sim.ActiveActor != null) who.Insert(0, Sim.ActiveActor);  // the selected one first: his lot is live
                foreach (Sim s in who) if (s.IsHuman && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.SimInRabbitHolePosture && s.LotHome != null && !s.IsSleeping && s.Parent == null && s.GetObjectInRightHand() == null) { sFdsSim = s; break; }
                if (sFdsSim == null) throw new McpException(sw + "_force: nobody awake at home");
                sFdsBase = null; sFdsCase = 0; sFdsBug = false; sFdsWhat = ""; sFdsWatch = null;
                FdsFamily(false);
                FdsCare(sFdsSim);
                sFdsReads = 0;
                try { FdsSetUp(part); } catch (McpException) { FdsUndo(); throw; }
                SetupSimsAt(new List<Sim>(new Sim[] { sFdsSim }), sFdsLot, sFdsStand, true, true, true, false);
                if (part != 4) FdsGlass();
                if (part == 2 || part == 4) FdsSitOn(sFdsSeats[0]);
                if (part == 2) FdsWatchTv();
                if (part == 3)
                {
                    SetupSimsAt(new List<Sim>(new Sim[] { sFdsMate }), sFdsLot, sFdsLove.Position + new Vector3(0f, 0f, -1.5f), true, true, true, false);
                    if (!sFdsMate.InteractionQueue.Add(Sit.Singleton.CreateInstance(sFdsLove, sFdsMate, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("the second Sim takes no order");
                    r["with"] = sFdsMate.FullName;
                }
                r["sim"] = sFdsSim.FullName;
                return r;
            }
            if (sFdsSim == null) throw new McpException(sw + "_force: run op setup first");
            FdsCare(sFdsSim); FdsCare(sFdsMate);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 90022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "look")
            {
                return FdsLook(part, a);
            }
            if (op == "trigger")
            {
                Glass g = FdsHeld();
                if (sFdsSim.InteractionQueue.Count == 0 && FdsSeat() == null && (part == 2 || part == 4)) { FdsSitOn(sFdsSeats[0]); if (part == 2) FdsWatchTv(); }  // something took him off it
                if ((g == null && part != 4) || (part == 4 && FdsSeat() == null) || (part == 3 && !(sFdsMate.Posture is SittingPosture)) || (part == 2 && (FdsSeat() == null || !FdsWatches()))) throw new McpException(sw + "_force: the Sim is still on the way");
                if (part == 3 && GroupingSituation.StartGroupingSituation(sFdsMate, sFdsSim, false) == null) throw new McpException("drinkgroup_force: the group was refused");
                sFdsBase = (int[])c.Clone();
                AppDomain.CurrentDomain.SetData("ts3fixes.drinksit.why", null);
                FdsWatchLog(part);
                if (part == 0) FdsWatchTv();
                else if (part == 1 || part == 3) FdsTaste();
                else if (part == 5) FdsTaste();
                else if (part == 4) FdsOtherGlass(false);
                else
                {
                    sFdsWatch = FdsWatchNow();
                    sFdsSips = (int)typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).GetValue(g);
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), g, typeof(Glass).GetMethod("OnDrink", kFdsAll)))();  // bind-ok: the alarm of the glass
                }
                return r;
            }
            if (sFdsBase == null) throw new McpException(sw + "_force: run op trigger before " + op);
            if (op == "next") { FdsNext(part); r["so far"] = sFdsWhat; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|next|look|read|undo");
            if (sFdsReads++ > 0) { sFdsWhat = sFdsWhatWas; sFdsBug = sFdsBugWas; sFdsCase--; }  // read again: the last case is looked at anew
            sFdsWhatWas = sFdsWhat; sFdsBugWas = sFdsBug;
            FdsNext(part);
            object why = AppDomain.CurrentDomain.GetData("ts3fixes.drinksit.why");
            string where = (kFdsSwitch[part] == "drinksit" ? "; last drink: " + (why ?? "free to sit") : "") + (sFdsSim.LotCurrent == sFdsLot ? "" : "; he is not on the lot of the test");
            int ws = kFdsWould[part];
            int would = c[ws] - sFdsBase[ws], fixd = c[ws + 1] - sFdsBase[ws + 1], err = c[ws + 2] - sFdsBase[ws + 2];
            bool? on = ModOn(kFdsSwitch[part]);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFdsBug ? "BROKEN" : fixd > 0 && would == 0 && !sFdsBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFdsWhat + where + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The Sim is reset first; the seats go when he has let go of them.
        static void FdsUndo()
        {
            Sim s = sFdsSim;
            List<GameObject> all = new List<GameObject>(sFdsSeats);
            if (sFdsTv != null) all.Add(sFdsTv);
            if (sFdsBar != null) all.Add(sFdsBar);
            if (s != null) FdsFamily(true);
            sFdsSeats.Clear(); sFdsTv = null; sFdsBar = null; sFdsStool = null; sFdsLove = null; sFdsLot = null; ++sPanGen; ++sFdsLogGen;
            FdsMateGone(); sFdsSim = null; sFdsBase = null; sFdsWatch = null;
            if (s != null && !s.HasBeenDestroyed)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
                AutonomyCmd(new Args(new Dictionary<string, object> { { "sim", s.SimDescription.SimDescriptionId.ToString() }, { "enabled", true } }));
            }
            if (all.Count == 0) return;
            RunAsync("drinkseats undo", delegate
            {
                Simulator.Sleep(60);
                foreach (GameObject g in all) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            });
        }
    }
}
