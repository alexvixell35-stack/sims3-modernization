using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of the SimBot, water and forced-trait fixes (docs/2025, ts3fixes SimbotWater.cs). Each step picks an
    // adult human NPC (never the active household), reads the counters right before the one EA call it makes, and "read"
    // puts the Sim (traits, occult flag, buff) and any object it made back.
    // forcedtraitroom_force (repro forcedtraitroom-force)
    //   {op: "setup"}   an NPC with Slob and room for one more trait, without Neat (EA's TraitManager Remove/AddElement).
    //   {op: "trigger"} EA's BuffManager.AddElement(TraumatizedByTrash): its OnAddition, under the cap, asks AddElement(Neat),
    //                   which Slob refuses.
    //   {op: "read"}    BROKEN = no Neat and would 21960 up; FIXED = Neat, Slob gone (the buff's TraitRemoved), fixed 21961 up.
    // simbotwatergate_force (repro simbotwatergate-force)
    //   {op: "setup"}   an NPC without Hydrophobic and a sink that is not broken.
    //   {op: "trigger"} the NPC's OccultManager gets the SimBot bit (what SimDescription.IsFrankenstein reads) for one call of
    //                   EA's Sink.WashHands.Definition.Test(npc, sink, autonomous), then the bit is cleared.
    //   {op: "read"}    BROKEN = the test passed and would 21964 up; FIXED = refused and fixed 21965 up.
    // hydrophobicwaterplay_force (repro hydrophobicwaterplay-force)
    //   {op: "setup"}   an NPC with Hydrophobic (conflicts and one visible trait at the cap make room) and a catalog
    //                   sprinkler made out of world (turned off: EA's CanBePlayedOn passes).
    //   {op: "trigger"} EA's Sprinkler.PlayWithSprinkler.Definition.Test(npc, sprinkler, autonomous).
    //   {op: "read"}    BROKEN = passed and would 21968 up; FIXED = refused and fixed 21969 up.
    // mermaidhydrophobic_force (repro mermaidhydrophobic-force)
    //   {op: "setup"}   an NPC with Hydrophobic that is not a mermaid.
    //   {op: "trigger"} EA's OccultManager.AddOccultType(Mermaid) (it runs OccultMermaid.OnAddition).
    //   {op: "read"}    BROKEN = the new mermaid keeps Hydrophobic and would 21972 up; FIXED = lost it, fixed 21973 up.
    //                   The mermaid is removed again with EA's RemoveOccultType.
    public static partial class Handlers
    {
        static void RegisterForceSimbotWater()
        {
            Dispatcher.Register("forcedtraitroom_force", ForceSbwTrash);
            Dispatcher.Register("simbotwatergate_force", ForceSbwGate);
            Dispatcher.Register("hydrophobicwaterplay_force", ForceSbwHydro);
            Dispatcher.Register("mermaidhydrophobic_force", ForceSbwMermaid);
        }

        const BindingFlags kSbfAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbfB, sSbfA;
        static SimDescription sSbfSd;
        static List<KeyValuePair<TraitNames, bool>> sSbfSnap;
        static GameObject sSbfObj;
        static string sSbfFacts;
        static bool sSbfBroken, sSbfFixed, sSbfMermaid;

        static int[] SbfC()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 21980) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SbfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.YoungAdultOrAbove && s.SimDescription.TraitManager != null && s.BuffManager != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static List<KeyValuePair<TraitNames, bool>> SbfSnapshot(SimDescription sd)
        {
            List<KeyValuePair<TraitNames, bool>> l = new List<KeyValuePair<TraitNames, bool>>();
            foreach (Trait t in sd.TraitManager.List) l.Add(new KeyValuePair<TraitNames, bool>(t.Guid, t.IsHidden));
            return l;
        }

        // the Sim's traits back to the snapshot
        static void SbfRestoreTraits()
        {
            if (sSbfSd == null || sSbfSnap == null || sSbfSd.TraitManager == null) return;
            TraitManager tm = sSbfSd.TraitManager;
            List<TraitNames> now = new List<TraitNames>();
            foreach (Trait t in tm.List) now.Add(t.Guid);
            foreach (TraitNames g in now)
            {
                bool keep = false;
                foreach (KeyValuePair<TraitNames, bool> kv in sSbfSnap) if (kv.Key == g) { keep = true; break; }
                if (!keep) tm.RemoveElement(g);
            }
            foreach (KeyValuePair<TraitNames, bool> kv in sSbfSnap) if (!tm.HasElement(kv.Key)) tm.AddElement(kv.Key, kv.Value);
        }

        // remove one visible, non-reward trait that is not in keep; false = none
        static bool SbfDropOne(TraitManager tm, TraitNames[] keep)
        {
            foreach (Trait t in new List<Trait>(tm.List))
            {
                if (!t.IsVisible || t.IsReward || Array.IndexOf(keep, t.Guid) >= 0) continue;
                tm.RemoveElement(t.Guid);
                return true;
            }
            return false;
        }

        // gives the Sim the trait with EA's own TraitManager calls (conflicts out, one visible trait out at the cap)
        static bool SbfGive(SimDescription sd, TraitNames g)
        {
            TraitManager tm = sd.TraitManager;
            if (tm.HasElement(g)) return true;
            foreach (Trait t in new List<Trait>(tm.List))
                if (t.Guid != g && TraitManager.DoTraitsConflict(t.Guid, g)) tm.RemoveElement(t.Guid);
            if (tm.TraitsMaxed()) SbfDropOne(tm, new TraitNames[] { g });
            return tm.AddElement(g) && tm.HasElement(g);
        }

        static void SbfBegin(SimDescription sd)
        {
            sSbfSd = sd;
            sSbfSnap = SbfSnapshot(sd);
            sSbfA = null; sSbfB = null; sSbfFacts = null; sSbfBroken = false; sSbfFixed = false; sSbfMermaid = false;
        }

        static void SbfUndo()
        {
            try
            {
                if (sSbfObj != null && !sSbfObj.HasBeenDestroyed) sSbfObj.Destroy();
            }
            catch (Exception) { }
            sSbfObj = null;
            try
            {
                if (sSbfMermaid && sSbfSd != null && sSbfSd.OccultManager != null) sSbfSd.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
            }
            catch (Exception) { }
            sSbfMermaid = false;
            try
            {
                Sim s = sSbfSd == null ? null : sSbfSd.CreatedSim;
                if (s != null && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.TraumatizedByTrash)) s.BuffManager.RemoveElement(BuffNames.TraumatizedByTrash);
            }
            catch (Exception) { }
            try { SbfRestoreTraits(); } catch (Exception) { }
            sSbfSnap = null;
        }

        static Dictionary<string, object> SbfRead(string sw, int w)
        {
            if (sSbfA == null || sSbfB == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int would = sSbfA[w] - sSbfB[w], fx = sSbfA[w + 1] - sSbfB[w + 1] + sSbfA[w + 2] - sSbfB[w + 2], err = sSbfA[w + 3] - sSbfB[w + 3];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : sSbfBroken && would > 0 && fx == 0 ? "BROKEN" : sSbfFixed && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sSbfFacts + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            r["would_" + w] = would; r["fixed_" + (w + 1)] = fx; r["errors_" + (w + 3)] = err;
            SbfUndo();
            sSbfSd = null; sSbfA = null; sSbfB = null;
            return r;
        }

        // the first NPC the filter accepts; setup failures throw
        delegate bool SbfTry(Sim s);
        static Sim SbfPick(string who, SbfTry ok)
        {
            if (sSbfSd != null) SbfUndo();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!SbfNpc(s)) continue;
                SbfBegin(s.SimDescription);
                bool good = false;
                try { good = ok(s); } catch (Exception) { good = false; }
                if (good) return s;
                SbfUndo();
                sSbfSd = null;
            }
            throw new McpException(who + ": no adult human NPC Sim in the world that the setup could prepare");
        }

        static object ForceSbwTrash(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (TraitManager.GetTraitFromDictionary(TraitNames.Neat) == null || TraitManager.GetTraitFromDictionary(TraitNames.Slob) == null)
                    throw new McpException("forcedtraitroom_force: Neat or Slob trait missing");
                Sim s = SbfPick("forcedtraitroom_force", delegate(Sim x)
                {
                    TraitManager tm = x.SimDescription.TraitManager;
                    if (x.SimDescription.IsFrankenstein || x.BuffManager.HasElement(BuffNames.TraumatizedByTrash)) return false;
                    if (tm.HasElement(TraitNames.Neat)) tm.RemoveElement(TraitNames.Neat);
                    if (!SbfGive(x.SimDescription, TraitNames.Slob)) return false;
                    for (int i = 0; i < 6 && tm.TraitsMaxed(); i++) if (!SbfDropOne(tm, new TraitNames[] { TraitNames.Slob })) break;
                    return !tm.TraitsMaxed() && tm.HasElement(TraitNames.Slob) && !tm.HasElement(TraitNames.Neat);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["traits"] = s.SimDescription.TraitManager.CountVisibleTraits(); r["cap"] = s.SimDescription.TraitManager.NumTraitsForAge();
                return r;
            }
            if (sSbfSd == null || sSbfSd.CreatedSim == null) throw new McpException("forcedtraitroom_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfSd.CreatedSim;
                sSbfB = (int[])SbfC().Clone();
                bool added = s.BuffManager.AddElement(BuffNames.TraumatizedByTrash, Origin.None);
                sSbfA = (int[])SbfC().Clone();
                TraitManager tm = sSbfSd.TraitManager;
                bool neat = tm.HasElement(TraitNames.Neat), slob = tm.HasElement(TraitNames.Slob);
                BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash bi = s.BuffManager.GetElement(BuffNames.TraumatizedByTrash) as BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash;
                string removed = bi == null ? "-" : bi.TraitRemoved.ToString();
                sSbfFacts = s.FullName + " (Slob, under the cap) got Traumatized by Trash (added " + added + "): Neat " + neat + ", Slob " + slob + ", buff's TraitRemoved " + removed;
                sSbfBroken = added && !neat;
                sSbfFixed = added && neat && !slob;
                Dictionary<string, object> t = Util.Obj();
                t["neat"] = neat; t["slob"] = slob; t["traitRemoved"] = removed;
                return t;
            }
            if (op != "read") throw new McpException("forcedtraitroom_force: op setup|trigger|read");
            return SbfRead("forcedtraitroom", 21960);
        }

        static Sink sSbfSink;

        // EA's protected Definition.Test overrides (the methods the fixes hook), called through a bound delegate so the swapped
        // body runs: MethodInfo.Invoke on a swapped method throws TargetException, and a swapped method's DeclaringType is not
        // a safe filter, so the lookup names the exact signature on the Definition itself (DeclaredOnly).
        delegate bool SbfSinkTestFn(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool SbfSprinklerTestFn(Sim a, Sprinkler target, bool isAutonomous, ref GreyedOutTooltipCallback cb);

        static void SbfDef(Type outer, string nested, Type targetType, out object inst, out MethodInfo test)
        {
            Type it = outer.GetNestedType(nested, kSbfAll);
            Type def = it == null ? null : it.GetNestedType("Definition", kSbfAll);
            FieldInfo single = it == null ? null : it.GetField("Singleton", kSbfAll);
            inst = single == null ? null : single.GetValue(null);
            test = def == null ? null : def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null,
                new Type[] { typeof(Sim), targetType, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (inst == null || test == null) throw new McpException(outer.Name + "." + nested + ".Definition.Test or its Singleton not found");
        }

        static bool SbfTest(Sim actor, Sink target)
        {
            object inst; MethodInfo test; GreyedOutTooltipCallback cb = null;
            SbfDef(typeof(Sink), "WashHands", typeof(Sink), out inst, out test);
            return ((SbfSinkTestFn)Delegate.CreateDelegate(typeof(SbfSinkTestFn), inst, test))(actor, target, true, ref cb);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
        }

        static bool SbfTest(Sim actor, Sprinkler target)
        {
            object inst; MethodInfo test; GreyedOutTooltipCallback cb = null;
            SbfDef(typeof(Sprinkler), "PlayWithSprinkler", typeof(Sprinkler), out inst, out test);
            return ((SbfSprinklerTestFn)Delegate.CreateDelegate(typeof(SbfSprinklerTestFn), inst, test))(actor, target, true, ref cb);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
        }

        static object ForceSbwGate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sSbfSink = null;
                foreach (Sink k in Sims3.Gameplay.Queries.GetObjects<Sink>())
                    if (k != null && !k.HasBeenDestroyed && k.InWorld && k.Repairable != null && !k.Repairable.Broken) { sSbfSink = k; break; }
                if (sSbfSink == null) throw new McpException("simbotwatergate_force: no sink that is not broken in the world");
                Sim s = SbfPick("simbotwatergate_force", delegate(Sim x)
                {
                    SimDescription d = x.SimDescription;
                    return d.OccultManager != null && !d.IsFrankenstein && !x.HasTrait(TraitNames.Hydrophobic);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["sink"] = sSbfSink.ObjectId.Value;
                return r;
            }
            if (sSbfSd == null || sSbfSd.CreatedSim == null || sSbfSink == null) throw new McpException("simbotwatergate_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfSd.CreatedSim;
                FieldInfo bits = typeof(OccultManager).GetField("mCurrentOccultTypes", kSbfAll);
                if (bits == null) throw new McpException("simbotwatergate_force: OccultManager.mCurrentOccultTypes not found");
                OccultTypes old = (OccultTypes)bits.GetValue(sSbfSd.OccultManager);
                bool pass, bot;
                sSbfB = (int[])SbfC().Clone();
                try
                {
                    bits.SetValue(sSbfSd.OccultManager, old | OccultTypes.Frankenstein);
                    bot = sSbfSd.IsFrankenstein;
                    pass = SbfTest(s, sSbfSink);
                }
                finally { bits.SetValue(sSbfSd.OccultManager, old); }
                sSbfA = (int[])SbfC().Clone();
                sSbfFacts = s.FullName + " as a SimBot (IsFrankenstein " + bot + "), EA's autonomous Sink.WashHands test: " + (pass ? "passed" : "refused");
                sSbfBroken = bot && pass;
                sSbfFixed = bot && !pass;
                Dictionary<string, object> t = Util.Obj();
                t["passed"] = pass; t["simbot"] = bot;
                return t;
            }
            if (op != "read") throw new McpException("simbotwatergate_force: op setup|trigger|read");
            return SbfRead("simbotwatergate", 21964);
        }

        static Sprinkler SbfSprinkler()
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null) continue;
                string n = p.ObjectInstanceName;
                if (n == null || n.ToLowerInvariant().IndexOf("sprinkler") < 0) continue;
                IGameObject g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey);
                Sprinkler s = g as Sprinkler;
                if (s != null) return s;
                if (g != null) g.Destroy();
            }
            return null;
        }

        static object ForceSbwHydro(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = SbfPick("hydrophobicwaterplay_force", delegate(Sim x)
                {
                    return !x.SimDescription.IsFrankenstein && SbfGive(x.SimDescription, TraitNames.Hydrophobic);
                });
                sSbfObj = SbfSprinkler();
                if (sSbfObj == null) { SbfUndo(); sSbfSd = null; throw new McpException("hydrophobicwaterplay_force: no catalog sprinkler could be made"); }
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["sprinkler"] = sSbfObj.ObjectId.Value;
                return r;
            }
            Sprinkler sp = sSbfObj as Sprinkler;
            if (sSbfSd == null || sSbfSd.CreatedSim == null || sp == null) throw new McpException("hydrophobicwaterplay_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfSd.CreatedSim;
                bool hydro = s.HasTrait(TraitNames.Hydrophobic);
                sSbfB = (int[])SbfC().Clone();
                bool pass = SbfTest(s, sp);
                sSbfA = (int[])SbfC().Clone();
                sSbfFacts = s.FullName + " (Hydrophobic " + hydro + "), EA's autonomous Sprinkler.PlayWithSprinkler test: " + (pass ? "passed" : "refused");
                sSbfBroken = hydro && pass;
                sSbfFixed = hydro && !pass;
                Dictionary<string, object> t = Util.Obj();
                t["passed"] = pass; t["hydrophobic"] = hydro;
                return t;
            }
            if (op != "read") throw new McpException("hydrophobicwaterplay_force: op setup|trigger|read");
            return SbfRead("hydrophobicwaterplay", 21968);
        }

        static object ForceSbwMermaid(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP10)) throw new McpException("mermaidhydrophobic_force: Island Paradise (EP10) not installed");
                Sim s = SbfPick("mermaidhydrophobic_force", delegate(Sim x)
                {
                    SimDescription d = x.SimDescription;
                    if (d.OccultManager == null || d.OccultManager.HasAnyOccultType() || d.TraitManager.HasElement(TraitNames.MermaidHiddenTrait)) return false;
                    return SbfGive(d, TraitNames.Hydrophobic);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName;
                return r;
            }
            if (sSbfSd == null || (op != "read" && sSbfSd.CreatedSim == null)) throw new McpException("mermaidhydrophobic_force: run op setup first");  // read needs the description only: run p1221e lost CreatedSim after AddOccultType
            if (op == "trigger")
            {
                bool hydroBefore = sSbfSd.TraitManager.HasElement(TraitNames.Hydrophobic);
                sSbfB = (int[])SbfC().Clone();
                bool added = sSbfSd.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, false);
                sSbfA = (int[])SbfC().Clone();
                sSbfMermaid = added;
                bool mermaid = sSbfSd.TraitManager.HasElement(TraitNames.MermaidHiddenTrait);
                bool hydro = sSbfSd.TraitManager.HasElement(TraitNames.Hydrophobic);
                sSbfFacts = sSbfSd.FullName + " (Hydrophobic " + hydroBefore + ") became a mermaid with EA's AddOccultType (added " + added + ", mermaid trait " + mermaid + "): Hydrophobic now " + hydro;
                sSbfBroken = hydroBefore && mermaid && hydro;
                sSbfFixed = hydroBefore && mermaid && !hydro;
                Dictionary<string, object> t = Util.Obj();
                t["mermaid"] = mermaid; t["hydrophobic"] = hydro;
                return t;
            }
            if (op != "read") throw new McpException("mermaidhydrophobic_force: op setup|trigger|read");
            return SbfRead("mermaidhydrophobic", 21972);
        }
    }
}
