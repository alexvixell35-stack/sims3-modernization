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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for docs/12319: plumbobkeep_force, ops setup|trigger|read|undo; setup takes case = rift|worm|ownrift|ownworm.
    // rift: a Sim made for the test gets EA's own order to explore a geyser rift put on the active family's lot; the plumbob is
    // watched for the whole order. worm: EA's two handlers of the stasis chamber's wormhole are called directly for that Sim, because
    // the real order first opens a map dialog. ownrift / ownworm (controls): the same with the Sim who is played.
    // read prints "plumbobkeep force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceHideouts() { Dispatcher.Register("plumbobkeep_force", HidPlumbRun); }

        delegate void HidWormHandler(StateMachineClient smc, IEvent evt);
        const BindingFlags kHidAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly BuffNames[] kHidRiftBuffs = { BuffNames.NotSoHealthyGlow, BuffNames.Cloudy, BuffNames.LightningMagnet, BuffNames.Giddy, BuffNames.Nauseous, BuffNames.Singed };  // what EA's rift can give
        static bool sHidSet, sHidStarted, sHidDone, sHidGone, sHidBack;
        static int sHidRun;  // number of the setup: a watcher of an older one stops
        static string sHidCase;
        static int[] sHidBase;
        static Sim sHidActive, sHidWho;
        static Household sHidFamily;
        static GeyserRift sHidRift;
        static InteractionInstance sHidOrder;
        static List<BuffNames> sHidHadBuffs;
        static List<RockGemMetalBase> sHidHadGems;

        static int[] HidCounters(int need)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= need) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // An adult nobody plays, in a family of her own without a house
        static Sim HidMakeSim(ref Household family, string first, Vector3 at)
        {
            if (family == null) { family = Household.Create(); family.SetName("Test"); }
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.Adult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = first; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Test";
            family.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets her even when undo is not reached
            Sim s = d.Instantiate(at);
            if (s == null) throw new McpException("setup: a test Sim got no body");
            s.InteractionQueue.CancelAllInteractions();
            Vector3 f = s.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref f)) throw new McpException("setup: no free place for a test Sim");
            s.SetPosition(at);
            return s;
        }

        static void HidRemoveFamily(ref Household family)
        {
            if (family == null) return;
            foreach (SimDescription d in new List<SimDescription>(family.AllSimDescriptions))
            {
                SpawnedSims().Remove(d.SimDescriptionId);
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                family.Remove(d);
                d.Dispose(true, false, true);
            }
            if (Household.sHouseholdList.Contains(family)) family.Dispose();
            family = null;
        }

        // Puts an object on a free outdoor place of the active family's lot, near `near`
        static void HidPlace(GameObject g, Lot lot, Vector3 near)
        {
            Vector3 at = near, f = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(g, ref at, ref f) || LotManager.GetLotAtPoint(at) != lot || !LotManager.RoomIdIsOutside(World.GetRoomId(at)))
            {
                g.Destroy();
                throw new McpException("setup: no free place outside for " + g.GetType().Name);
            }
            g.SetPosition(at); g.SetForward(f); g.AddToWorld();
        }

        static Lot HidHome()
        {
            Lot l = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (l == null) throw new McpException("setup: no active family with a house");
            return l;
        }

        static object HidPlumbRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sHidSet; HidPlumbUndo(); return r; }
            if (op == "setup") { HidPlumbUndo(); sHidSet = true; HidPlumbSetup(a.Str("case", "rift")); r["case"] = sHidCase; return r; }
            if (!sHidSet || sHidWho == null) throw new McpException("plumbobkeep_force: run op setup first");
            int[] c = HidCounters(116848);
            if (op == "trigger")
            {
                if (sHidStarted) throw new McpException("plumbobkeep_force: this case already ran, run op setup again");
                if (!PlumbBob.IsInWorld()) throw new McpException("VOID: no plumbob in the world before the test");
                if (PlumbBob.SelectedActor != sHidActive) throw new McpException("VOID: another Sim is played now");
                sHidBase = (int[])c.Clone(); sHidStarted = true;
                HidPlumbTrigger();
                return r;
            }
            if (op != "read") throw new McpException("plumbobkeep_force: op setup|trigger|read|undo");
            if (!sHidStarted) throw new McpException("plumbobkeep_force: run op trigger before read");
            bool on = ModOn("plumbobkeep") == true, own = sHidWho == sHidActive;
            int would = c[116846] - sHidBase[116846], fixd = c[116847] - sHidBase[116847], err = c[116848] - sHidBase[116848];
            string verdict = err > 0 || !sHidDone || !sHidBack || PlumbBob.SelectedActor != sHidActive ? "NOBUG"
                : own ? (sHidGone && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && sHidGone && would == 2 && fixd == 0 ? "BROKEN"
                : on && !sHidGone && would == 0 && fixd == 2 ? "FIXED" : "NOBUG";
            r["done"] = sHidDone;  // the repro waits for this before it reads the verdict
            r["line"] = "plumbobkeep force " + sHidCase + " (switch " + (on ? "on" : "off") + "): " + (own ? "the played Sim" : "another Sim") + ", finished " + (sHidDone ? "yes" : "no")
                + ", plumbob gone meanwhile " + (sHidGone ? "yes" : "no") + ", there at the end " + (sHidBack ? "yes" : "no")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static void HidPlumbSetup(string kind)
        {
            if (kind != "rift" && kind != "worm" && kind != "ownrift" && kind != "ownworm") throw new McpException("plumbobkeep_force: case rift|worm|ownrift|ownworm");
            sHidCase = kind;
            sHidActive = PlumbBob.SelectedActor;
            if (sHidActive == null || !sHidActive.IsHuman || !sHidActive.SimDescription.TeenOrAbove) throw new McpException("setup: the played Sim must be a teen or older");
            Lot home = HidHome();
            Vector3 at = home.EntryPoint();
            if (kind.EndsWith("rift"))
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DF07, 0x319E4F1D, 0xA0000000)) as GameObject;  // EP11's geyser rift
                sHidRift = g as GeyserRift;
                if (sHidRift == null) { if (g != null) g.Destroy(); throw new McpException("setup: the game made no geyser rift (Into the Future not installed?)"); }
                HidPlace(sHidRift, home, at);
                at = sHidRift.Position;
            }
            if (!kind.StartsWith("own")) { sHidWho = HidMakeSim(ref sHidFamily, "Rift", at); return; }
            sHidHadBuffs = new List<BuffNames>();
            foreach (BuffNames b in kHidRiftBuffs) if (sHidActive.BuffManager.HasElement(b)) sHidHadBuffs.Add(b);
            sHidHadGems = sHidActive.Inventory.FindAll<RockGemMetalBase>(false);
            sHidActive.InteractionQueue.CancelAllInteractions();
            sHidWho = sHidActive;
        }

        static void HidPlumbTrigger()
        {
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            if (sHidRift != null)
            {
                sHidOrder = GeyserRift.ExploreRift.Singleton.CreateInstance(sHidRift, sHidWho, p, false, true);
                if (!sHidWho.InteractionQueue.Add(sHidOrder)) throw new McpException("the order to explore the rift was refused");
                int run = sHidRun;
                RunAsync("plumbobkeep_force watch", delegate { HidWatch(run); });
                return;
            }
            Type worm = Type.GetType("Sims3.Store.Objects.StasisChamber+WormholeSelf, Sims3StoreObjects");
            if (worm == null) throw new McpException("no StasisChamber+WormholeSelf in this game");
            InteractionDefinition def = (InteractionDefinition)worm.GetField("Singleton", kHidAll).GetValue(null);
            InteractionInstance order = def.CreateInstance(sHidWho, sHidWho, p, false, true);
            HidWormHandler enter = (HidWormHandler)Delegate.CreateDelegate(typeof(HidWormHandler), order, worm.GetMethod("EnterWormhole", kHidAll));  // bind-ok: private, not virtual; the target is the order made above
            HidWormHandler leave = (HidWormHandler)Delegate.CreateDelegate(typeof(HidWormHandler), order, worm.GetMethod("ExitWormhole", kHidAll));  // bind-ok: private, not virtual; the target is the order made above
            enter(null, null);
            sHidGone = !PlumbBob.IsInWorld();
            leave(null, null);
            sHidBack = PlumbBob.IsInWorld();
            sHidDone = true;
        }

        // From the start of the order to its end: was the plumbob ever gone, is it there at the end
        static void HidWatch(int run)
        {
            Sim who = sHidWho; InteractionInstance order = sHidOrder;
            while (run == sHidRun && !who.HasBeenDestroyed && who.InteractionQueue.HasInteraction(order))
            {
                if (!PlumbBob.IsInWorld()) sHidGone = true;
                Simulator.Sleep(1u);
            }
            if (run != sHidRun) return;
            sHidBack = PlumbBob.IsInWorld();
            sHidDone = true;
        }

        static void HidPlumbUndo()
        {
            sHidRun++;
            if (sHidWho != null && !sHidWho.HasBeenDestroyed)
            {
                if (sHidOrder != null && sHidWho.InteractionQueue.HasInteraction(sHidOrder)) sHidWho.InteractionQueue.CancelAllInteractions();
                if (sHidWho == sHidActive)
                {
                    sHidWho.SetOpacity(1f, 0f);
                    if (sHidRift != null)
                    {
                        foreach (BuffNames b in kHidRiftBuffs) if (!sHidHadBuffs.Contains(b) && sHidWho.BuffManager.HasElement(b)) sHidWho.BuffManager.RemoveElement(b);
                        foreach (RockGemMetalBase g in sHidWho.Inventory.FindAll<RockGemMetalBase>(false)) if (!sHidHadGems.Contains(g)) { sHidWho.Inventory.TryToRemove(g); g.Destroy(); }
                    }
                }
            }
            HidRemoveFamily(ref sHidFamily);
            if (sHidRift != null && !sHidRift.HasBeenDestroyed) sHidRift.Destroy();
            if (sHidSet && !PlumbBob.IsInWorld()) PlumbBob.ShowPlumbBob();
            sHidRift = null; sHidWho = sHidActive = null; sHidOrder = null; sHidBase = null; sHidCase = null; sHidHadBuffs = null; sHidHadGems = null;
            sHidSet = sHidStarted = sHidDone = sHidGone = sHidBack = false;
        }
    }
}
