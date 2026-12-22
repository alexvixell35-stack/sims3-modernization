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
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/10300 (one agent step per switch; ops setup|trigger|next|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A TV, a sofa for three, an armchair and a dining chair are set up on free ground of the home lot and removed in undo. A grown-up of the
    // household gets a glass that does not run dry. next writes down how the last case ended and gives the order of the next one.
    public static partial class Handlers
    {
        static void RegisterForceDrinkSeats()
        {
            Dispatcher.Register("carryseat_force", delegate (Args a) { return FdsRun(a, 0); });
            Dispatcher.Register("drinksit_force", delegate (Args a) { return FdsRun(a, 1); });
            Dispatcher.Register("tvsip_force", delegate (Args a) { return FdsRun(a, 2); });
        }

        static readonly string[] kFdsSwitch = { "carryseat", "drinksit", "tvsip" };
        static readonly int[] kFdsWould = { 90000, 90003, 90006 };
        const BindingFlags kFdsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdsBase;
        static Sim sFdsSim;
        static TV sFdsTv;
        static readonly List<GameObject> sFdsSeats = new List<GameObject>();
        static Vector3 sFdsStand, sFdsAway;
        static int sFdsCase, sFdsSips;
        static bool sFdsBug;
        static string sFdsWhat;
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
            g.SetOwnerLot(sFdsSim.LotHome);
            return true;
        }

        static void FdsSet()
        {
            Lot lot = sFdsSim.LotHome;
            sFdsTv = (TV)FdsNew("TVCheap", "tv");
            foreach (string t in new string[] { "Sofa", "ChairLiving", "ChairDining" }) sFdsSeats.Add(FdsNew(t, t.ToLowerInvariant()));
            float[] x = { 0f, 2.5f, -2.5f };
            for (int i = 0; i < 400; i++)
            {
                Vector3 at = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (at == Vector3.Invalid || World.GetRoomId(at) != 0) continue;
                at.y = World.GetTerrainHeight(at.x, at.z);
                bool ok = FdsPut(sFdsTv, at, 0f, 0f, 1f, true) && FdsPut(sFdsTv, at, 0f, 2f, 1f, true) && FdsPut(sFdsTv, at, 4f, 2f, 1f, true) && FdsPut(sFdsTv, at, 4f, 5f, 1f, true);
                for (int k = 0; ok && k < 3; k++) ok = FdsPut(sFdsSeats[k], at, x[k], 4f, -1f, true);
                if (!ok) continue;
                foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(lot))  // no seat of the house within the reach of the test
                    if (g != null && g.InWorld && g.RoomId == 0 && SittingHelpers.CastToSittable(g) != null && g.GetDistanceToObjectSquared(sFdsSim) >= 0f && (g.Position - at).LengthSqr() < 18f * 18f) { ok = false; break; }
                if (!ok) continue;
                FdsPut(sFdsTv, at, 0f, 0f, 1f, false);
                for (int k = 0; k < 3; k++) FdsPut(sFdsSeats[k], at, x[k], 4f, -1f, false);
                sFdsStand = new Vector3(at.x, at.y, at.z + 2.2f);
                sFdsAway = new Vector3(at.x + 4f, at.y, at.z + 2f);
                return;
            }
            throw new McpException("no free level ground for a living room on the home lot");
        }

        static void FdsJobNow(Sims3.Gameplay.Function f)
        {
            FdsJob.Todo = f;
            InteractionInstance i = FdsJob.Singleton.CreateInstance(sFdsSim, sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            if (!sFdsSim.InteractionQueue.Add(i)) throw new McpException("the Sim takes no order");
        }

        static void FdsOrder(InteractionInstance i) { if (!sFdsSim.InteractionQueue.Add(i)) throw new McpException("the game refused the order " + i.GetType().Name); }

        // A full glass in his hand, as after CarrySystem.PickUp from a bar.
        static void FdsGlass()
        {
            FdsJobNow(delegate
            {
                Glass g = Bartending.CreateGlassOutOfWorld() as Glass;
                if (g == null) return;
                typeof(Glass).GetField("mTotalSips", kFdsAll).SetValue(g, 50);
                typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).SetValue(g, 50);
                g.AddToWorld();
                g.ParentToSlot(sFdsSim, Sim.ContainmentSlots.RightHand);
                CarrySystem.EnterWhileHolding(sFdsSim, g);
                sFdsSim.Posture = new Glass.CarryingGlassPosture(sFdsSim, g);
            });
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

        static void FdsTaste() { FdsOrder(Glass.DrinkAndReact.Singleton.CreateInstance(FdsHeld(), sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); }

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

        static bool FdsWatches() { return sFdsSim.InteractionQueue.RunningInteraction is TV.WatchTV; }

        // How the last case ended: ok is false when it is the bug (or an order was not kept).
        static void FdsNote(string what, bool ok) { sFdsWhat += (sFdsWhat.Length > 0 ? ", " : "") + what + " " + ok; if (!ok) sFdsBug = true; }

        static bool FdsThere() { return sFdsSim.Posture is Glass.CarryingGlassPosture && (sFdsSim.Position - sFdsAway).LengthSqr() < 2.25f; }

        static void FdsNext(int part)
        {
            sFdsCase++;
            if (part == 0)
                switch (sFdsCase)
                {
                    case 1: FdsNote("sits (" + (FdsSeat() ?? "stands") + ") and watches", FdsSeat() != null && FdsWatches()); sFdsSim.InteractionQueue.CancelAllInteractions(); FdsGoAway(); return;
                    case 2: FdsNote("goes and stands where the player sends him", FdsThere()); FdsNoSeats(); FdsWatchTv(); return;
                    default: FdsNote("without seats stands and watches", FdsSeat() == null && FdsWatches()); return;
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
            Glass g = FdsHeld();
            int left = g != null ? (int)typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).GetValue(g) : -1;
            FdsNote("drinks in the seat (" + (FdsSeat() ?? "stands") + ", sips " + sFdsSips + " > " + left + ")", FdsSeat() != null && left >= 0 && left < sFdsSips);
            FdsNote("the same watch goes on", sFdsSim.InteractionQueue.RunningInteraction == sFdsWatch);
        }

        static object FdsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFdsSim != null; FdsUndo(); return r; }
            if (op == "setup")
            {
                if (sFdsSim != null) throw new McpException(sw + "_force: the last test is still being cleared, run op undo");
                foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.InWorld && s.SimDescription.YoungAdultOrAbove && s.IsAtHome && !s.IsSleeping && s.Parent == null && s.GetObjectInRightHand() == null) { sFdsSim = s; break; }
                if (sFdsSim == null) throw new McpException(sw + "_force: nobody awake at home");
                sFdsBase = null; sFdsCase = 0; sFdsBug = false; sFdsWhat = ""; sFdsWatch = null;
                try { FdsSet(); } catch (McpException) { FdsUndo(); throw; }
                SetupSimsAt(new List<Sim>(new Sim[] { sFdsSim }), sFdsSim.LotHome, sFdsStand, true, true, true, false);
                FdsGlass();
                if (part == 2) { FdsOrder(Sit.Singleton.CreateInstance(sFdsSeats[0], sFdsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true)); FdsWatchTv(); }
                r["sim"] = sFdsSim.FullName;
                return r;
            }
            if (sFdsSim == null) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 90008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                Glass g = FdsHeld();
                if (g == null || (part == 2 && (FdsSeat() == null || !FdsWatches()))) throw new McpException(sw + "_force: the Sim is still on the way");
                sFdsBase = (int[])c.Clone();
                if (part == 0) FdsWatchTv();
                else if (part == 1) FdsTaste();
                else
                {
                    sFdsWatch = sFdsSim.InteractionQueue.RunningInteraction;
                    sFdsSips = (int)typeof(Glass).GetField("mAvailableSipsLeft", kFdsAll).GetValue(g);
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), g, typeof(Glass).GetMethod("OnDrink", kFdsAll)))();  // bind-ok: the alarm of the glass
                }
                return r;
            }
            if (sFdsBase == null) throw new McpException(sw + "_force: run op trigger before " + op);
            if (op == "next") { FdsNext(part); r["so far"] = sFdsWhat; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|next|read|undo");
            FdsNext(part);
            int ws = kFdsWould[part];
            int would = c[ws] - sFdsBase[ws], fixd = c[ws + 1] - sFdsBase[ws + 1], err = c[ws + 2] - sFdsBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFdsBug ? "BROKEN" : fixd > 0 && would == 0 && !sFdsBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFdsWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The Sim is reset first; the seats go when he has let go of them.
        static void FdsUndo()
        {
            Sim s = sFdsSim;
            List<GameObject> all = new List<GameObject>(sFdsSeats);
            if (sFdsTv != null) all.Add(sFdsTv);
            sFdsSeats.Clear(); sFdsTv = null; sFdsSim = null; sFdsBase = null; sFdsWatch = null;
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
