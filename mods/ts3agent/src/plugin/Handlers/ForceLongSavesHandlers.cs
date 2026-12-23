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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.CAS.Locale;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12302 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Each case is made by hand. op do is for the repro through a save and a load.
    public static partial class Handlers
    {
        static void RegisterForceLongSaves()
        {
            Dispatcher.Register("teddylimit_force", delegate (Args a) { return FlnRun(a, 0); });
            Dispatcher.Register("unicornfoalkeep_force", delegate (Args a) { return FlnRun(a, 1); });
            Dispatcher.Register("elderoffworld_force", delegate (Args a) { return FlnRun(a, 2); });
            Dispatcher.Register("elderservice_force", delegate (Args a) { return FlnRun(a, 3); });
            Dispatcher.Register("nomausoleumdead_force", delegate (Args a) { return FlnRun(a, 4); });
            Dispatcher.Register("minisimhome_force", delegate (Args a) { return FlnRun(a, 5); });
        }

        static readonly string[] kFlnSwitch = { "teddylimit", "unicornfoalkeep", "elderoffworld", "elderservice", "nomausoleumdead", "minisimhome" };
        static readonly int[] kFlnWould = { 110060, 110063, 110066, 110069, 110072, 110075 };
        const BindingFlags kFlnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlnBase;
        static bool sFlnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FlnPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FlnObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFlnMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFlnMade = new List<GameObject>();
        delegate void FlnVoidFn();
        static object FlnGet(object o, Type t, string f) { return t.GetField(f, kFlnAll).GetValue(o); }
        static void FlnSet(object o, Type t, string f, object v) { t.GetField(f, kFlnAll).SetValue(o, v); }
        static Delegate FlnFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFlnAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FlnMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFlnAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate IGameObject FlnMetalFn();
        delegate OccultTypes FlnOccultFn();
        delegate void FlnElderFn(AgingState a, bool viaInteraction);
        delegate string FlnPassFn();
        static readonly FieldInfo sFlnMadeField = typeof(CollectionDisplayMultiItem).GetField("sNumberOfMummyTeddyBearsProduced", kFlnAll);
        static CollectionDisplayMultiItem sFlnDisplay;
        static SimDescription sFlnSim;
        static ulong sFlnId, sFlnElderId, sFlnServiceId, sFlnDeadId, sFlnRecordId, sFlnMareId;
        static int sFlnBears, sFlnUnicorns;
        static bool sFlnTouched, sFlnSame;
        static string sFlnOut, sFlnCount;
        static List<ulong> sFlnTown;  // every Sim before the save, for the town line only

        // A display that can transfigure, with Mummitomium and iron in it.
        static void FlnCase()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                string n = ((p.ObjectInstanceName ?? "") + (p.CatalogName ?? "")).ToLowerInvariant();
                if (n.IndexOf("display") < 0 && n.IndexOf("collect") < 0 && n.IndexOf("transfig") < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                sFlnDisplay = g as CollectionDisplayMultiItem;
                if (sFlnDisplay != null) break;
                if (g != null) g.Destroy();
            }
            if (sFlnDisplay == null) throw new McpException("no display that transfigures in the catalogue (World Adventures is needed)");
            sFlnMade.Add(sFlnDisplay);
            Vector3 pos = Household.ActiveHousehold.LotHome.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(sFlnDisplay, ref pos, ref fwd)) throw new McpException("no spot for the display");
            sFlnDisplay.SetPosition(pos);
            sFlnDisplay.SetForward(fwd);
            sFlnDisplay.AddToWorld();
            foreach (RockGemMetal m in new RockGemMetal[] { RockGemMetal.Mummitomium, RockGemMetal.Iron })
            {
                Metal metal = Metal.MakeSmeltedMetal(m, false);
                sFlnMade.Add(metal);
                if (!sFlnDisplay.AddDisplayedObject(null, metal)) throw new McpException("the metal does not fit into the display");
            }
        }

        static SimDescription FlnHorse(bool unicorn)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, unicorn ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
            if (d == null) throw new McpException("no horse (Pets is needed)");
            d.HomeWorld = GameUtils.GetCurrentWorld();
            if (unicorn) FlnSet(d.OccultManager, typeof(OccultManager), "mCurrentOccultTypes", OccultTypes.Unicorn);
            return d;
        }

        // The pregnancy of a mare by a unicorn, as EA's constructor fills it in; no random mutation, so that only the parents count.
        static PetPregnancy FlnPregnancy(ulong dad)
        {
            PetPregnancy p = new PetPregnancy();
            p.DadDescriptionId = dad;
            FlnSet(p, typeof(Pregnancy), "mDadOccultType", OccultTypes.Unicorn);
            FlnSet(p, typeof(Pregnancy), "mChanceOfRandomOccultMutation", 0f);
            FlnSet(p, typeof(Pregnancy), "mRandomGenSeed", 4711);
            FlnSet(p, typeof(Pregnancy), "mHourOfPregnancy", 12);
            return p;
        }

        // Packed and unpacked with EA's own stream classes. True = EA's values came through.
        static bool FlnCopy(PetPregnancy from, PetPregnancy to)
        {
            System.IO.MemoryStream m = new System.IO.MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new System.IO.BinaryWriter(m));
            from.ExportContent(null, null, w);
            w.Close();
            m.Position = 0;
            PropertyStreamReader rd = new PropertyStreamReader();
            rd.Open(new System.IO.BinaryReader(m));
            to.ImportContent(null, null, rd);
            return to.DadDescriptionId == from.DadDescriptionId && (int)FlnGet(to, typeof(Pregnancy), "mRandomGenSeed") == 4711 && (int)FlnGet(to, typeof(Pregnancy), "mHourOfPregnancy") == 12;
        }

        static SimDescription FlnMake(CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no Sim made");
            d.FirstName = "Test"; d.LastName = "Longsaves";
            return d;
        }

        static SimDescription FlnElder(Household h)
        {
            SimDescription d = FlnMake(CASAgeGenderFlags.Elder);
            h.Add(d);
            if (d.AgingState == null) throw new McpException("the elder has no aging state");
            return d;
        }

        // What EA's death alarm calls for an elder.
        static void FlnBirthday(SimDescription d)
        {
            // AgingManager has a second AgeTransitionWithoutCake, for a Sim in the world: named by its parameters.
            MethodInfo m = typeof(AgingManager).GetMethod("AgeTransitionWithoutCake", kFlnAll, null, new Type[] { typeof(AgingState), typeof(bool) }, null);
            ((FlnElderFn)Delegate.CreateDelegate(typeof(FlnElderFn), AgingManager.Singleton, m))(d.AgingState, false);  // bind-ok: EA's concrete method
        }

        // As KillSim leaves a known Sim in a town without a mausoleum: dead, no household, no grave; only an NPC still knows him.
        static SimDescription FlnDead()
        {
            Sim npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && !s.IsSelectable && s.Service != null && s.Household == Household.NpcHousehold && !s.SimDescription.IsDead) npc = s;
            SimDescription other = npc != null ? npc.SimDescription : null;
            if (other == null) foreach (SimDescription o in Household.NpcHousehold.AllSimDescriptions) if (o.IsHuman && !o.IsDead) { other = o; break; }
            if (other == null) throw new McpException("no service Sim in town");
            SimDescription d = FlnMake(CASAgeGenderFlags.Adult);
            d.SetDeathStyle(SimDescription.DeathType.Starve, false);
            Sims3.Gameplay.Socializing.Relationship.Get(d, other, true);
            return d;
        }

        // The record of a Sim who has left the town, as EA's Dispose writes it.
        static ulong FlnRecord()
        {
            SimDescription d = FlnMake(CASAgeGenderFlags.Adult);
            d.HomeWorld = GameUtils.GetCurrentWorld();
            d.Dispose(true, false, true);
            if (MiniSimDescription.Find(d.SimDescriptionId) == null) throw new McpException("no record was written");
            return d.SimDescriptionId;
        }

        static string FlnPass()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("LongSavesRun", kFlnAll);
                if (m != null) return ((FlnPassFn)Delegate.CreateDelegate(typeof(FlnPassFn), m))();  // bind-ok: static
            }
            throw new McpException("Ts3Fixes.Fixes.LongSavesRun not found");
        }

        static int FlnRecords() { return ((System.Collections.IDictionary)FlnGet(null, typeof(MiniSimDescription), "sMiniSims")).Count; }

        static string FlnCounts()
        {
            int pairs = 0;
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Sims3.Gameplay.Socializing.Relationship>> p in Sims3.Gameplay.Socializing.Relationship.sAllRelationships) pairs += p.Value.Count;
            int links = 0;
            foreach (SimDescription d in Household.EverySimDescription()) if (d.Genealogy != null) links += d.Genealogy.Parents.Count + d.Genealogy.Children.Count + (d.Genealogy.Spouse != null ? 1 : 0);
            return "households " + Household.sHouseholdList.Count + ", Sims " + Household.EverySimDescription().Count + ", relationships " + pairs + ", family links " + links + ", urns " + Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Urnstone>().Length + ", records " + FlnRecords();
        }

        static string FlnThere()
        {
            MiniSimDescription mare = MiniSimDescription.Find(sFlnMareId);
            string foal = "no mare";
            if (mare != null)
            {
                SimDescription d = mare.UnpackSim(false);
                foal = d == null || d.Pregnancy == null ? "no pregnancy" : (OccultTypes)FlnGet(d.Pregnancy, typeof(Pregnancy), "mDadOccultType") == OccultTypes.Unicorn ? "unicorn" : "lost";
                if (d != null) d.Dispose(false);
            }
            return "alien elder " + (SimDescription.Find(sFlnElderId) != null) + ", service elder " + (SimDescription.Find(sFlnServiceId) != null) + ", dead Sim " + (SimDescription.Find(sFlnDeadId) != null)
                + ", record " + (MiniSimDescription.Find(sFlnRecordId) != null) + ", foal " + foal;
        }

        // For the repro through a save and a load. do clean: what is in the save already goes first; do make: one case of each
        // switch, then what the switches do with it; do count: the numbers before the save; do after: what the load has made of it.
        // Only our five cases are judged. The town goes on after a load (Sims arrive, get to know each other), so its numbers are only printed.
        static object FlnDo(string what, Dictionary<string, object> r)
        {
            if (what == "clean") { r["run"] = FlnPass(); return r; }
            if (what == "make")
            {
                SimDescription alien = FlnElder(Household.AlienHousehold), service = FlnElder(Household.NpcHousehold), dead = FlnDead();
                sFlnElderId = alien.SimDescriptionId; sFlnServiceId = service.SimDescriptionId; sFlnDeadId = dead.SimDescriptionId;
                sFlnRecordId = FlnRecord();
                FlnBirthday(alien); FlnBirthday(service);
                r["run"] = FlnPass();
                SimDescription mare = FlnHorse(false);
                mare.Pregnancy = FlnPregnancy(0);
                sFlnMareId = mare.SimDescriptionId;
                MiniSimDescription.AddMiniSim(mare);
                MiniSimDescription.PackSim(mare);
                return r;
            }
            if (what == "count")
            {
                sFlnCount = FlnCounts(); r["count"] = sFlnCount;
                sFlnTown = new List<ulong>();
                foreach (SimDescription d in Household.EverySimDescription()) sFlnTown.Add(d.SimDescriptionId);
                return r;
            }
            if (what != "after") throw new McpException("do clean|make|count|after");
            if (sFlnTown == null) throw new McpException("run do count before the save, in the same session");
            string there = FlnThere(), now = FlnCounts();
            int gone = 0;
            foreach (ulong id in sFlnTown) if (id != sFlnElderId && id != sFlnServiceId && id != sFlnDeadId && id != sFlnMareId && SimDescription.Find(id) == null) gone++;
            bool on = ModOn("elderoffworld") == true;
            r["line"] = "longsaves load (switches " + (on ? "on" : "off") + "): " + there + "; verdict: "
                + (there == "alien elder True, service elder True, dead Sim True, record True, foal lost" ? "BROKEN" : there == "alien elder False, service elder False, dead Sim False, record False, foal unicorn" ? "FIXED" : "NOBUG")
                + "; town, not judged: other Sims gone " + gone + ", before " + sFlnCount + "; now " + now;
            return r;
        }

        static object FlnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlnUndo(); sFlnSet = true; FlnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFlnSet; FlnUndo(); return r; }
            if (op == "do") return FlnDo(a.Str("what"), r);  // also after a load
            if (!sFlnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 110077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFlnBase = (int[])c.Clone(); FlnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFlnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFlnWould[part];
            int would = c[ws] - sFlnBase[ws], fixd = c[ws + 1] - sFlnBase[ws + 1], err = c[ws + 2] - sFlnBase[ws + 2];
            bool bug;
            string detail = FlnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FlnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFlnSwitch[part];
            switch (sw)
            {
                case "teddylimit":
                {
                    FlnCase();
                    sFlnBears = (int)sFlnMadeField.GetValue(null);
                    sFlnMadeField.SetValue(null, ((int[])FlnGet(null, typeof(CollectionDisplayMultiItem), "kMummyTeddyBearThresholds")).Length);
                    sFlnTouched = true;
                    break;
                }
                case "unicornfoalkeep":
                {
                    SimDescription stallion = FlnHorse(true);
                    MiniSimDescription.AddMiniSim(stallion);
                    sFlnId = stallion.SimDescriptionId;
                    stallion.Dispose(true);
                    break;
                }
                case "elderoffworld":
                {
                    if (Household.AlienHousehold == null) throw new McpException("no alien household (Seasons is needed)");
                    sFlnSim = FlnElder(Household.AlienHousehold);
                    break;
                }
                case "elderservice":
                {
                    sFlnSim = FlnElder(Household.NpcHousehold);
                    break;
                }
                case "nomausoleumdead":
                {
                    sFlnSim = FlnDead();
                    break;
                }
                case "minisimhome":
                {
                    sFlnId = FlnRecord();
                    break;
                }
            }
        }

        static void FlnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFlnSwitch[part];
            switch (sw)
            {
                case "teddylimit":
                {
                    IGameObject got = null;
                    try { got = ((FlnMetalFn)FlnFn(typeof(FlnMetalFn), sFlnDisplay, typeof(CollectionDisplayMultiItem), "CreateTransfigurificatedMetal"))(); }
                    catch (IndexOutOfRangeException) { sFlnOut = "script error"; }
                    if (got != null) { sFlnOut = got.GetType().Name; got.Destroy(); }
                    break;
                }
                case "unicornfoalkeep":
                {
                    PetPregnancy was = FlnPregnancy(sFlnId), now = new PetPregnancy();
                    sFlnSame = FlnCopy(was, now);
                    FlnOccultFn ask = (FlnOccultFn)FlnFn(typeof(FlnOccultFn), now, typeof(Pregnancy), "OccultToInherit");
                    for (int i = 0; i < 60; i++) if (ask() == OccultTypes.Unicorn) sFlnUnicorns++;
                    break;
                }
                case "elderoffworld":
                {
                    FlnBirthday(sFlnSim);
                    break;
                }
                case "elderservice":
                {
                    FlnBirthday(sFlnSim);
                    break;
                }
                case "nomausoleumdead":
                {
                    r["run"] = FlnPass();
                    break;
                }
                case "minisimhome":
                {
                    r["run"] = FlnPass();
                    break;
                }
            }
        }

        static string FlnRead(int part, out bool bug)
        {
            switch (kFlnSwitch[part])
            {
                case "teddylimit":
                    bug = sFlnOut == "script error";
                    return "Mummitomium after the last bear: " + (sFlnOut ?? "nothing");
                case "unicornfoalkeep":
                    bug = sFlnUnicorns == 0;
                    return "a packed mare in foal by a unicorn: " + sFlnUnicorns + " of 60 draws a unicorn, EA's values kept " + sFlnSame;
                case "minisimhome":
                    bug = MiniSimDescription.Find(sFlnId) != null;
                    return "the record of a gone Sim nobody knows: still there " + bug;
                case "nomausoleumdead":
                    bug = sFlnSim.IsValidDescription;
                    return "a dead Sim without a grave: still there " + bug;
                default:
                    bug = sFlnSim.Household != null && !sFlnSim.IsDead;
                    return "an elder without a body reaches his last day: still alive " + bug;
            }
        }

        static void FlnUndo()
        {
            if (sFlnTouched) sFlnMadeField.SetValue(null, sFlnBears);
            for (int i = sFlnMade.Count - 1; i >= 0; i--) if (sFlnMade[i] != null && !sFlnMade[i].HasBeenDestroyed) sFlnMade[i].Destroy();
            sFlnMade.Clear();
            if (sFlnSim != null && sFlnSim.IsValidDescription) sFlnSim.Dispose(true, false, false);
            if (sFlnSim != null) MiniSimDescription.RemoveMSD(sFlnSim.SimDescriptionId);
            if (sFlnId != 0) MiniSimDescription.RemoveMSD(sFlnId);
            sFlnDisplay = null; sFlnSim = null; sFlnId = 0; sFlnUnicorns = 0; sFlnTouched = false; sFlnSame = false; sFlnOut = null;
            sFlnSet = false; sFlnBase = null;
        }
    }
}
