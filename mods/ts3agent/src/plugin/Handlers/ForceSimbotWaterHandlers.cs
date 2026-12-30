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

        const BindingFlags kSbfbpxAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sSbfbpxB, sSbfbpxA;
        static SimDescription sSbfbpxSd;
        static List<KeyValuePair<TraitNames, bool>> sSbfbpxSnap;
        static GameObject sSbfbpxObj;
        static string sSbfbpxFacts;
        static bool sSbfbpxBroken, sSbfbpxFixed, sSbfbpxMermaid;

        static int[] SbfbpxC()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 21980) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SbfbpxNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.YoungAdultOrAbove && s.SimDescription.TraitManager != null && s.BuffManager != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static List<KeyValuePair<TraitNames, bool>> SbfbpxSnapshot(SimDescription sd)
        {
            List<KeyValuePair<TraitNames, bool>> l = new List<KeyValuePair<TraitNames, bool>>();
            foreach (Trait t in sd.TraitManager.List) l.Add(new KeyValuePair<TraitNames, bool>(t.Guid, t.IsHidden));
            return l;
        }

        // the Sim's traits back to the snapshot
        static void SbfbpxRestoreTraits()
        {
            if (sSbfbpxSd == null || sSbfbpxSnap == null || sSbfbpxSd.TraitManager == null) return;
            TraitManager tm = sSbfbpxSd.TraitManager;
            List<TraitNames> now = new List<TraitNames>();
            foreach (Trait t in tm.List) now.Add(t.Guid);
            foreach (TraitNames g in now)
            {
                bool keep = false;
                foreach (KeyValuePair<TraitNames, bool> kv in sSbfbpxSnap) if (kv.Key == g) { keep = true; break; }
                if (!keep) tm.RemoveElement(g);
            }
            foreach (KeyValuePair<TraitNames, bool> kv in sSbfbpxSnap) if (!tm.HasElement(kv.Key)) tm.AddElement(kv.Key, kv.Value);
        }

        // remove one visible, non-reward trait that is not in keep; false = none
        static bool SbfbpxDropOne(TraitManager tm, TraitNames[] keep)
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
        static bool SbfbpxGive(SimDescription sd, TraitNames g)
        {
            TraitManager tm = sd.TraitManager;
            if (tm.HasElement(g)) return true;
            foreach (Trait t in new List<Trait>(tm.List))
                if (t.Guid != g && TraitManager.DoTraitsConflict(t.Guid, g)) tm.RemoveElement(t.Guid);
            if (tm.TraitsMaxed()) SbfbpxDropOne(tm, new TraitNames[] { g });
            return tm.AddElement(g) && tm.HasElement(g);
        }

        static void SbfbpxBegin(SimDescription sd)
        {
            sSbfbpxSd = sd;
            sSbfbpxSnap = SbfbpxSnapshot(sd);
            sSbfbpxA = null; sSbfbpxB = null; sSbfbpxFacts = null; sSbfbpxBroken = false; sSbfbpxFixed = false; sSbfbpxMermaid = false;
        }

        static void SbfbpxUndo()
        {
            try
            {
                if (sSbfbpxObj != null && !sSbfbpxObj.HasBeenDestroyed) sSbfbpxObj.Destroy();
            }
            catch (Exception) { }
            sSbfbpxObj = null;
            try
            {
                if (sSbfbpxMermaid && sSbfbpxSd != null && sSbfbpxSd.OccultManager != null) sSbfbpxSd.OccultManager.RemoveOccultType(OccultTypes.Mermaid);
            }
            catch (Exception) { }
            sSbfbpxMermaid = false;
            try
            {
                Sim s = sSbfbpxSd == null ? null : sSbfbpxSd.CreatedSim;
                if (s != null && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.TraumatizedByTrash)) s.BuffManager.RemoveElement(BuffNames.TraumatizedByTrash);
            }
            catch (Exception) { }
            try { SbfbpxRestoreTraits(); } catch (Exception) { }
            sSbfbpxSnap = null;
        }

        static Dictionary<string, object> SbfbpxRead(string sw, int w)
        {
            if (sSbfbpxA == null || sSbfbpxB == null) throw new McpException(sw + "_force: run op setup and trigger before read");
            int would = sSbfbpxA[w] - sSbfbpxB[w], fx = sSbfbpxA[w + 1] - sSbfbpxB[w + 1] + sSbfbpxA[w + 2] - sSbfbpxB[w + 2], err = sSbfbpxA[w + 3] - sSbfbpxB[w + 3];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : sSbfbpxBroken && would > 0 && fx == 0 ? "BROKEN" : sSbfbpxFixed && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sSbfbpxFacts + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            r["would_" + w] = would; r["fixed_" + (w + 1)] = fx; r["errors_" + (w + 3)] = err;
            SbfbpxUndo();
            sSbfbpxSd = null; sSbfbpxA = null; sSbfbpxB = null;
            return r;
        }

        // the first NPC the filter accepts; setup failures throw
        delegate bool SbfbpxTry(Sim s);
        static Sim SbfbpxPick(string who, SbfbpxTry ok)
        {
            if (sSbfbpxSd != null) SbfbpxUndo();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!SbfbpxNpc(s)) continue;
                SbfbpxBegin(s.SimDescription);
                bool good = false;
                try { good = ok(s); } catch (Exception) { good = false; }
                if (good) return s;
                SbfbpxUndo();
                sSbfbpxSd = null;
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
                Sim s = SbfbpxPick("forcedtraitroom_force", delegate(Sim x)
                {
                    TraitManager tm = x.SimDescription.TraitManager;
                    if (x.SimDescription.IsFrankenstein || x.BuffManager.HasElement(BuffNames.TraumatizedByTrash)) return false;
                    if (tm.HasElement(TraitNames.Neat)) tm.RemoveElement(TraitNames.Neat);
                    if (!SbfbpxGive(x.SimDescription, TraitNames.Slob)) return false;
                    for (int i = 0; i < 6 && tm.TraitsMaxed(); i++) if (!SbfbpxDropOne(tm, new TraitNames[] { TraitNames.Slob })) break;
                    return !tm.TraitsMaxed() && tm.HasElement(TraitNames.Slob) && !tm.HasElement(TraitNames.Neat);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["traits"] = s.SimDescription.TraitManager.CountVisibleTraits(); r["cap"] = s.SimDescription.TraitManager.NumTraitsForAge();
                return r;
            }
            if (sSbfbpxSd == null || sSbfbpxSd.CreatedSim == null) throw new McpException("forcedtraitroom_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfbpxSd.CreatedSim;
                sSbfbpxB = (int[])SbfbpxC().Clone();
                bool added = s.BuffManager.AddElement(BuffNames.TraumatizedByTrash, Origin.None);
                sSbfbpxA = (int[])SbfbpxC().Clone();
                TraitManager tm = sSbfbpxSd.TraitManager;
                bool neat = tm.HasElement(TraitNames.Neat), slob = tm.HasElement(TraitNames.Slob);
                BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash bi = s.BuffManager.GetElement(BuffNames.TraumatizedByTrash) as BuffTraumatizedByTrash.BuffInstanceTraumatizedByTrash;
                string removed = bi == null ? "-" : bi.TraitRemoved.ToString();
                sSbfbpxFacts = s.FullName + " (Slob, under the cap) got Traumatized by Trash (added " + added + "): Neat " + neat + ", Slob " + slob + ", buff's TraitRemoved " + removed;
                sSbfbpxBroken = added && !neat;
                sSbfbpxFixed = added && neat && !slob;
                Dictionary<string, object> t = Util.Obj();
                t["neat"] = neat; t["slob"] = slob; t["traitRemoved"] = removed;
                return t;
            }
            if (op != "read") throw new McpException("forcedtraitroom_force: op setup|trigger|read");
            return SbfbpxRead("forcedtraitroom", 21960);
        }

        static Sink sSbfbpxSink;

        // EA's protected Definition.Test overrides (the methods the fixes hook), called through a bound delegate so the swapped
        // body runs: MethodInfo.Invoke on a swapped method throws TargetException, and a swapped method's DeclaringType is not
        // a safe filter, so the lookup names the exact signature on the Definition itself (DeclaredOnly).
        delegate bool SbfbpxSinkTestFn(Sim a, Sink target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool SbfbpxSprinklerTestFn(Sim a, Sprinkler target, bool isAutonomous, ref GreyedOutTooltipCallback cb);

        static void SbfbpxDef(Type outer, string nested, Type targetType, out object inst, out MethodInfo test)
        {
            Type it = outer.GetNestedType(nested, kSbfbpxAll);
            Type def = it == null ? null : it.GetNestedType("Definition", kSbfbpxAll);
            FieldInfo single = it == null ? null : it.GetField("Singleton", kSbfbpxAll);
            inst = single == null ? null : single.GetValue(null);
            test = def == null ? null : def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null,
                new Type[] { typeof(Sim), targetType, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            if (inst == null || test == null) throw new McpException(outer.Name + "." + nested + ".Definition.Test or its Singleton not found");
        }

        static bool SbfbpxTest(Sim actor, Sink target)
        {
            object inst; MethodInfo test; GreyedOutTooltipCallback cb = null;
            SbfbpxDef(typeof(Sink), "WashHands", typeof(Sink), out inst, out test);
            return ((SbfbpxSinkTestFn)Delegate.CreateDelegate(typeof(SbfbpxSinkTestFn), inst, test))(actor, target, true, ref cb);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
        }

        static bool SbfbpxTest(Sim actor, Sprinkler target)
        {
            object inst; MethodInfo test; GreyedOutTooltipCallback cb = null;
            SbfbpxDef(typeof(Sprinkler), "PlayWithSprinkler", typeof(Sprinkler), out inst, out test);
            return ((SbfbpxSprinklerTestFn)Delegate.CreateDelegate(typeof(SbfbpxSprinklerTestFn), inst, test))(actor, target, true, ref cb);  // bind-ok: the Definition's own (DeclaredOnly) concrete override; Invoke on the swapped body throws TargetException
        }

        static object ForceSbwGate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sSbfbpxSink = null;
                foreach (Sink k in Sims3.Gameplay.Queries.GetObjects<Sink>())
                    if (k != null && !k.HasBeenDestroyed && k.InWorld && k.Repairable != null && !k.Repairable.Broken) { sSbfbpxSink = k; break; }
                if (sSbfbpxSink == null) throw new McpException("simbotwatergate_force: no sink that is not broken in the world");
                Sim s = SbfbpxPick("simbotwatergate_force", delegate(Sim x)
                {
                    SimDescription d = x.SimDescription;
                    return d.OccultManager != null && !d.IsFrankenstein && !x.HasTrait(TraitNames.Hydrophobic);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["sink"] = sSbfbpxSink.ObjectId.Value;
                return r;
            }
            if (sSbfbpxSd == null || sSbfbpxSd.CreatedSim == null || sSbfbpxSink == null) throw new McpException("simbotwatergate_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfbpxSd.CreatedSim;
                FieldInfo bits = typeof(OccultManager).GetField("mCurrentOccultTypes", kSbfbpxAll);
                if (bits == null) throw new McpException("simbotwatergate_force: OccultManager.mCurrentOccultTypes not found");
                OccultTypes old = (OccultTypes)bits.GetValue(sSbfbpxSd.OccultManager);
                bool pass, bot;
                sSbfbpxB = (int[])SbfbpxC().Clone();
                try
                {
                    bits.SetValue(sSbfbpxSd.OccultManager, old | OccultTypes.Frankenstein);
                    bot = sSbfbpxSd.IsFrankenstein;
                    pass = SbfbpxTest(s, sSbfbpxSink);
                }
                finally { bits.SetValue(sSbfbpxSd.OccultManager, old); }
                sSbfbpxA = (int[])SbfbpxC().Clone();
                sSbfbpxFacts = s.FullName + " as a SimBot (IsFrankenstein " + bot + "), EA's autonomous Sink.WashHands test: " + (pass ? "passed" : "refused");
                sSbfbpxBroken = bot && pass;
                sSbfbpxFixed = bot && !pass;
                Dictionary<string, object> t = Util.Obj();
                t["passed"] = pass; t["simbot"] = bot;
                return t;
            }
            if (op != "read") throw new McpException("simbotwatergate_force: op setup|trigger|read");
            return SbfbpxRead("simbotwatergate", 21964);
        }

        static Sprinkler SbfbpxSprinkler()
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
                Sim s = SbfbpxPick("hydrophobicwaterplay_force", delegate(Sim x)
                {
                    return !x.SimDescription.IsFrankenstein && SbfbpxGive(x.SimDescription, TraitNames.Hydrophobic);
                });
                sSbfbpxObj = SbfbpxSprinkler();
                if (sSbfbpxObj == null) { SbfbpxUndo(); sSbfbpxSd = null; throw new McpException("hydrophobicwaterplay_force: no catalog sprinkler could be made"); }
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName; r["sprinkler"] = sSbfbpxObj.ObjectId.Value;
                return r;
            }
            Sprinkler sp = sSbfbpxObj as Sprinkler;
            if (sSbfbpxSd == null || sSbfbpxSd.CreatedSim == null || sp == null) throw new McpException("hydrophobicwaterplay_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sSbfbpxSd.CreatedSim;
                bool hydro = s.HasTrait(TraitNames.Hydrophobic);
                sSbfbpxB = (int[])SbfbpxC().Clone();
                bool pass = SbfbpxTest(s, sp);
                sSbfbpxA = (int[])SbfbpxC().Clone();
                sSbfbpxFacts = s.FullName + " (Hydrophobic " + hydro + "), EA's autonomous Sprinkler.PlayWithSprinkler test: " + (pass ? "passed" : "refused");
                sSbfbpxBroken = hydro && pass;
                sSbfbpxFixed = hydro && !pass;
                Dictionary<string, object> t = Util.Obj();
                t["passed"] = pass; t["hydrophobic"] = hydro;
                return t;
            }
            if (op != "read") throw new McpException("hydrophobicwaterplay_force: op setup|trigger|read");
            return SbfbpxRead("hydrophobicwaterplay", 21968);
        }

        static object ForceSbwMermaid(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP10)) throw new McpException("mermaidhydrophobic_force: Island Paradise (EP10) not installed");
                Sim s = SbfbpxPick("mermaidhydrophobic_force", delegate(Sim x)
                {
                    SimDescription d = x.SimDescription;
                    if (d.OccultManager == null || d.OccultManager.HasAnyOccultType() || d.TraitManager.HasElement(TraitNames.MermaidHiddenTrait)) return false;
                    return SbfbpxGive(d, TraitNames.Hydrophobic);
                });
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = s.FullName;
                return r;
            }
            if (sSbfbpxSd == null || (op != "read" && sSbfbpxSd.CreatedSim == null)) throw new McpException("mermaidhydrophobic_force: run op setup first");  // read needs the description only: run p1221e lost CreatedSim after AddOccultType
            if (op == "trigger")
            {
                bool hydroBefore = sSbfbpxSd.TraitManager.HasElement(TraitNames.Hydrophobic);
                sSbfbpxB = (int[])SbfbpxC().Clone();
                bool added = sSbfbpxSd.OccultManager.AddOccultType(OccultTypes.Mermaid, false, false, false);
                sSbfbpxA = (int[])SbfbpxC().Clone();
                sSbfbpxMermaid = added;
                bool mermaid = sSbfbpxSd.TraitManager.HasElement(TraitNames.MermaidHiddenTrait);
                bool hydro = sSbfbpxSd.TraitManager.HasElement(TraitNames.Hydrophobic);
                sSbfbpxFacts = sSbfbpxSd.FullName + " (Hydrophobic " + hydroBefore + ") became a mermaid with EA's AddOccultType (added " + added + ", mermaid trait " + mermaid + "): Hydrophobic now " + hydro;
                sSbfbpxBroken = hydroBefore && mermaid && hydro;
                sSbfbpxFixed = hydroBefore && mermaid && !hydro;
                Dictionary<string, object> t = Util.Obj();
                t["mermaid"] = mermaid; t["hydrophobic"] = hydro;
                return t;
            }
            if (op != "read") throw new McpException("mermaidhydrophobic_force: op setup|trigger|read");
            return SbfbpxRead("mermaidhydrophobic", 21972);
        }
    }
}
