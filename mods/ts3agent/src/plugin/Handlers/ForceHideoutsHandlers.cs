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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro for docs/12319: plumbobkeep_force, ops setup|trigger|read|undo; setup takes case = rift|worm|ownrift|ownworm.
    // rift: a Sim made for the test gets EA's own order to explore a geyser rift put on the active family's lot; the plumbob is
    // watched for the whole order. worm: EA's two handlers of the stasis chamber's wormhole are called directly for that Sim, because
    // the real order first opens a map dialog. ownrift / ownworm (controls): the same with the Sim who is played.
    // read prints "plumbobkeep force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG".
    //
    // gemcutown_force, same ops; setup takes case = two|one. Sims made for the test, each with an emerald and a gem cutter of her own on
    // the active family's lot, call EA's own cut picker and get the row chosen for them; then they get the order EA's code makes next.
    // two: the second Sim chooses another cut after the first one's order has started and before her gem is cut (else VOID).
    // one (control): a single Sim, who gets the cut she chose with the switch off too.
    // The dialog stops the game's clock, so op read presses its button: read must be repeated until "done" is true.
    // read prints "gemcutown force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG|VOID".
    public static partial class Handlers
    {
        static void RegisterForceHideouts() { Dispatcher.Register("plumbobkeep_force", HidPlumbRun); Dispatcher.Register("gemcutown_force", HidCutRun); }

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

        // ---- gemcutown_force ---------------------------------------------------------------------------------------------------

        delegate RockGemMetalBase.CutData HidCutPicker(Gem gem);

        // One Sim of the test
        class HidCutter
        {
            public Sim Who; public Gem Stone; public GemCuttingMachine Machine; public InteractionInstance Order;
            public RockGemMetalBase.CutData Want;  // the row to choose for her
            public string Got;  // the cut her gem got
        }

        static readonly FieldInfo sHidCutGems = typeof(Gem.CutWithMachine).GetField("mGemsToCut", kHidAll);  // set when the order starts
        static List<HidCutter> sHidCutters;
        static Household sHidCutFamily;
        static RockGemMetalBase.CutData sHidCutPick;  // what op read has to choose in the open picker; null: nothing
        static int sHidCutRun;  // number of the setup: a driver of an older one stops
        static bool sHidCutStarted, sHidCutDone;
        static string sHidCutWhy;  // why the test says nothing
        static int[] sHidCutBase;

        static object HidCutRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sHidCutters != null; HidCutUndo(); return r; }
            if (op == "setup") { HidCutUndo(); HidCutSetup(a.Str("case", "two")); r["sims"] = sHidCutters.Count; return r; }
            if (sHidCutters == null || sHidCutters.Count == 0) throw new McpException("gemcutown_force: run op setup first");
            int[] c = HidCounters(116851);
            if (op == "trigger")
            {
                if (sHidCutStarted) throw new McpException("gemcutown_force: this case already ran, run op setup again");
                foreach (HidCutter h in sHidCutters) if (h.Who.LotCurrent != h.Machine.LotCurrent) throw new McpException("VOID: a test Sim isn't on the lot of her gem cutter");
                sHidCutBase = (int[])c.Clone(); sHidCutStarted = true;
                int run = sHidCutRun;
                RunAsync("gemcutown_force", delegate { HidCutDrive(run); });
                return r;
            }
            if (op != "read") throw new McpException("gemcutown_force: op setup|trigger|read|undo");
            if (!sHidCutStarted) throw new McpException("gemcutown_force: run op trigger before read");
            HidCutAnswer();
            bool on = ModOn("gemcutown") == true, two = sHidCutters.Count == 2, own = true;
            int would = c[116849] - sHidCutBase[116849], fixd = c[116850] - sHidCutBase[116850], err = c[116851] - sHidCutBase[116851], n = sHidCutters.Count;
            string sims = "";
            for (int i = 0; i < n; i++)
            {
                HidCutter h = sHidCutters[i];
                if (h.Got != h.Want.CutName) own = false;
                sims += (i == 0 ? "first" : ", second") + " Sim chose " + h.Want.CutName + " and got " + (h.Got ?? "none");
            }
            bool counted = on ? would == 0 && fixd == n : would == n && fixd == 0;
            bool mixed = two && sHidCutters[0].Got == sHidCutters[1].Want.CutName && sHidCutters[1].Got == sHidCutters[1].Want.CutName;
            string verdict = sHidCutWhy != null ? "VOID" : !sHidCutDone || err > 0 || !counted ? "NOBUG"
                : !two ? (own ? "CONTROL" : "NOBUG")
                : !on && mixed ? "BROKEN" : on && own ? "FIXED" : "NOBUG";
            r["done"] = sHidCutDone;  // the repro waits for this before it reads the verdict
            r["line"] = "gemcutown force " + (two ? "two" : "one") + " (switch " + (on ? "on" : "off") + "): " + sims + ", finished " + (sHidCutDone ? "yes" : "no") + (sHidCutWhy == null ? "" : ", " + sHidCutWhy)
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        static void HidCutSetup(string kind)
        {
            if (kind != "two" && kind != "one") throw new McpException("gemcutown_force: case two|one");
            Lot home = HidHome();
            sHidCutters = new List<HidCutter>();
            for (int i = 0; i < (kind == "two" ? 2 : 1); i++)
            {
                HidCutter h = new HidCutter();
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D7DF, 0x319E4F1D, 0x70000000)) as GameObject;  // EP7's gem cutter
                h.Machine = g as GemCuttingMachine;
                if (h.Machine == null) { if (g != null) g.Destroy(); throw new McpException("setup: the game made no gem cutter (Supernatural not installed?)"); }
                sHidCutters.Add(h);
                HidPlace(h.Machine, home, home.EntryPoint());
                h.Who = HidMakeSim(ref sHidCutFamily, i == 0 ? "First" : "Second", HidCutStart(h.Machine, home));
                IGameObject stone = RockGemMetalBase.Make(RockGemMetal.Emerald, true);
                h.Stone = stone as Gem;
                if (h.Stone == null) { if (stone != null) stone.Destroy(); throw new McpException("setup: the game made no emerald"); }
                if (!h.Who.Inventory.TryToAddTemporary(h.Stone) || !h.Who.Inventory.Contains(h.Stone)) throw new McpException("setup: the gem didn't get into the test Sim's inventory");
                // the picker lists a cut only after so many cut gems: enough for the two easiest ones
                List<RockGemMetalBase.CutData> cuts = RockGemMetalBase.sCutData.FindAll(delegate(RockGemMetalBase.CutData d) { return h.Stone.ValidCut(d, h.Who); });
                cuts.Sort(delegate(RockGemMetalBase.CutData x, RockGemMetalBase.CutData y) { return x.NumberOfCuts.CompareTo(y.NumberOfCuts); });
                if (cuts.Count < 2) throw new McpException("setup: fewer than two cuts for an emerald");
                Collecting skill = h.Who.SkillManager.AddElement(SkillNames.Collecting) as Collecting;
                if (skill == null) throw new McpException("setup: the test Sim got no collecting skill");
                while (skill.GemsCut() < cuts[1].NumberOfCuts) skill.GemCut();
                h.Want = cuts[i];
            }
        }

        // A place outside on the lot some 8 m from the cutter: her walk leaves the second Sim time to choose
        static Vector3 HidCutStart(GameObject machine, Lot home)
        {
            for (int i = 0; i < 8; i++)
            {
                double w = i * Math.PI / 4;
                Vector3 at = machine.Position + new Vector3((float)(8 * Math.Cos(w)), 0f, (float)(8 * Math.Sin(w)));
                at.y = World.GetTerrainHeight(at.x, at.z);
                if (LotManager.GetLotAtPoint(at) == home && LotManager.RoomIdIsOutside(World.GetRoomId(at))) return at;
            }
            return machine.Position;
        }

        static void HidCutDrive(int run)
        {
            try { HidCutSteps(run); }
            catch (ResetException) { throw; }
            catch (Exception e) { if (run == sHidCutRun) sHidCutWhy = DescribeError(e); }
            finally { if (run == sHidCutRun) { sHidCutPick = null; sHidCutDone = true; OwnDialogs(false); } }
        }

        static void HidCutSteps(int run)
        {
            List<HidCutter> all = sHidCutters;
            for (int i = 0; i < all.Count; i++)
            {
                HidCutter h = all[i], before = i == 0 ? null : all[i - 1];
                if (before != null)
                {
                    // EA's order copies the list of gems when it starts; from then on only the cut can still change
                    while (run == sHidCutRun && before.Who.InteractionQueue.HasInteraction(before.Order) && sHidCutGems.GetValue(before.Order) == null) Simulator.Sleep(1u);
                    if (run != sHidCutRun) return;
                    if (sHidCutGems.GetValue(before.Order) == null) { sHidCutWhy = "the first Sim's order never started"; return; }
                }
                // the first half of what EA's order at the cutter does: its picker ...
                InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                Type picker = typeof(GemCuttingMachine).GetNestedType("CutGemWithMachine", kHidAll);
                InteractionInstance ask = ((InteractionDefinition)picker.GetField("Singleton", kHidAll).GetValue(null)).CreateInstance(h.Machine, h.Who, p, false, true);
                HidCutPicker show = (HidCutPicker)Delegate.CreateDelegate(typeof(HidCutPicker), ask, picker.GetMethod("ShowGemCutSelectionDialog", kHidAll));  // bind-ok: private, not virtual; the target is the order made above
                OwnDialogs(true);
                sHidCutPick = h.Want;
                RockGemMetalBase.CutData cut = show(h.Stone);  // sleeps until op read has pressed the button
                if (run != sHidCutRun) return;
                sHidCutPick = null;
                OwnDialogs(false);
                if (cut != h.Want) { sHidCutWhy = "the picker gave " + (cut == null ? "nothing" : cut.CutName); return; }
                if (before != null && before.Stone.CutName != null) { sHidCutWhy = "the first gem was cut before the second choice"; return; }
                // ... and the order it makes from the answer, without a yield in between; EA runs it inside its own, here it goes into the queue
                Gem.CutWithMachine order = (Gem.CutWithMachine)Gem.CutWithMachine.Singleton.CreateInstance(h.Stone, h.Who, p, false, true);
                order.mCuttingMachineToUse = h.Machine;
                Gem.CutWithMachine.Definition def = (Gem.CutWithMachine.Definition)order.InteractionDefinition;
                def.mGemCutData = cut;
                def.mGemsToCut = new List<IGameObject>(); def.mGemsToCut.Add(h.Stone);
                h.Order = order;
                if (!h.Who.InteractionQueue.Add(order)) { sHidCutWhy = "the order to cut was refused"; return; }
            }
            bool busy = true;
            while (busy)
            {
                busy = false;
                foreach (HidCutter h in all)
                {
                    if (h.Got == null) h.Got = h.Stone.CutName;
                    if (!h.Who.HasBeenDestroyed && h.Who.InteractionQueue.HasInteraction(h.Order)) busy = true;
                }
                if (busy) Simulator.Sleep(1u);
                if (run != sHidCutRun) return;
            }
        }

        // Chooses the wanted row in EA's picker and presses its OK button, if the picker is up
        static void HidCutAnswer()
        {
            if (sHidCutPick == null) return;
            WindowBase modal = UIManager.GetModalWindow();
            ItemGrid rows = modal == null ? null : modal.GetChildByID(1u, false) as ItemGrid;
            Button ok = modal == null ? null : modal.GetChildByID(2u, false) as Button;
            OwnDialogs(modal == null || rows != null && ok != null);  // another dialog in front of it: the harness answers that one
            if (rows == null || ok == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                rows.SelectedItem = i;
                if (rows.SelectedTag != sHidCutPick) continue;
                ok.Enabled = true;
                if (HidPress(modal, 2u)) sHidCutPick = null;
                return;
            }
            sHidCutWhy = "the picker doesn't list the wanted cut";
            if (HidPress(modal, 3u)) sHidCutPick = null;
        }

        static bool HidPress(WindowBase modal, uint id)
        {
            foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(modal))
            {
                if (kv.Key.ID != id) continue;
                WindowBase btn = kv.Key; object glue = kv.Value;
                MethodInfo invoke = glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) });
                UIButtonClickEventArgs args = new UIButtonClickEventArgs();
                args.Init(kButtonClick, btn, btn, (int)id, 0, 0, 0f, 0f, 0f, 0f, false, null);
                RunAsync("gemcutown_force #" + id, delegate { invoke.Invoke(glue, new object[] { btn, args }); });
                return true;
            }
            return false;
        }

        static void HidCutUndo()
        {
            sHidCutRun++;
            WindowBase modal = UIManager.GetModalWindow();
            if (modal != null && sHidCutStarted && !sHidCutDone)
            {
                ObjectListPickerDialog picker = DgOwner(modal) as ObjectListPickerDialog;
                if (picker != null) RunAsync("gemcutown_force cancel", delegate { picker.OnTriggerCancel(); });  // the picker is still up: EA's own cancel
            }
            sHidCutPick = null;
            if (sHidCutters != null)
            {
                OwnDialogs(false);
                foreach (HidCutter h in sHidCutters)
                {
                    if (h.Who != null && !h.Who.HasBeenDestroyed)
                    {
                        h.Who.InteractionQueue.CancelAllInteractions();
                        foreach (Gem g in h.Who.Inventory.FindAll<Gem>(false)) { h.Who.Inventory.TryToRemove(g); g.Destroy(); }  // her gem and the dust
                    }
                    if (h.Stone != null && !h.Stone.HasBeenDestroyed) h.Stone.Destroy();
                }
                HidRemoveFamily(ref sHidCutFamily);
                foreach (HidCutter h in sHidCutters) if (h.Machine != null && !h.Machine.HasBeenDestroyed) h.Machine.Destroy();
                // EA's shared Definition must not keep the gems that are gone now
                Gem.CutWithMachine.Definition def = Gem.CutWithMachine.Singleton as Gem.CutWithMachine.Definition;
                if (def != null) { def.mGemCutData = null; def.mGemsToCut = null; }
            }
            sHidCutters = null; sHidCutBase = null; sHidCutWhy = null;
            sHidCutStarted = sHidCutDone = false;
        }
    }
}
