using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

// Random equivalence of the docs/389 cost-lane caches against the full computation they replaced (test audit 12-08, part C).
// run.ts pastes the cached code from the sources into Ts3Fixes.Host; the old full-scan answer is written out below. 300 rounds
// each, in the style of S4's model-world test:
//   S2 row 8   CldExplicitRequest (field read once, by-key lookup) + CldServiceRefers (ServiceCounts verdict per Service type)
//              = the per-call entry walk + ServiceCounts(chain, explicit, answer), over random services / requests / lots
//              (lots removed mid-session: requests for lots no longer asked about stay in the dictionaries)
//   S1a        SgVerdict (verdict per Type) = the three direct chain verdicts per object, over random object streams + resets
//   S3 row 16  RcRefFieldByName = the first RcRefFields entry named "Type.field" (same-named classes in a chain included)
//   S3 row 14  CiWalkTypeOf (fields minus leaf-only, keys, BCL verdict per type) = the per-node walk over RecloudCore.Fields:
//              the same (key, child) sequence for random objects (leaf-only fields hold null / delegates / Types)
// BOOLSHAPE (second compile): EA's field shape not matched (Dictionary<ulong, bool>): the walk is kept and must still agree.
namespace Ts3Fixes
{
    public class Lot { public ulong LotId; }
    public struct ServiceRequest { public int Hour; }
    public class Service
    {
#if BOOLSHAPE
        public Dictionary<ulong, bool> mLotsRequested = new Dictionary<ulong, bool>();
#else
        public Dictionary<ulong, ServiceRequest> mLotsRequested = new Dictionary<ulong, ServiceRequest>();
#endif
        public int Salt;
        public virtual bool IsServiceRequested(Lot lot) { Host.Reads++; return ((lot.LotId * 2654435761UL + (ulong)Salt) >> 7) % 3 == 0; }
    }
    public class MailCarrier : Service { }
    public class NewspaperDelivery : Service { }
    public class Repairman : Service { }
    public class Maid : Service { }
    public class NightMail : MailCarrier { }
    public class Maid2 : Maid { public override bool IsServiceRequested(Lot lot) { Host.Reads++; return lot.LotId % 2 == 0; } }
    public static class Services { public static List<Service> AllServices = new List<Service>(); }

    public class GameObject { }
    public class InsectJig : GameObject { }
    public class ScenarioMoth : InsectJig { }
    public class Spirit : GameObject { }
    public class TrashPile : GameObject { }
    public class NewspaperShreds : TrashPile { }
    public class HarvestableShreds : TrashPile { }
    public class Newspaper : GameObject { }
    public class Weeds : GameObject { }
    public class Snowman : GameObject { }
    public class SnowSpirit : Snowman { }
    public class Meteor : GameObject { }

    namespace A { public class Node { public object Next; public string Name; public Action Cb; public object Shared; } }
    namespace B { public class Node : A.Node { public new object Next; public List<object> Kids; public Type T; public MethodInfo M; } }
    public class Leafy : B.Node { public EventHandler E; public object Box; public int[] Arr; public int Count; }
    public class Plain { public object X, Y; public Plain Self; }

    static partial class Host
    {
        public static int Reads;
        static int fails;
        static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; if (fails < 20) Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

        // ---- old full computations (before docs/389) ----
        static bool OldExplicit(Service s, Lot lot)
        {
            FieldInfo fi = typeof(Service).GetField("mLotsRequested", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            IDictionary d = fi == null ? null : fi.GetValue(s) as IDictionary;
            if (d == null) return false;
            foreach (DictionaryEntry e in d)
            {
                bool match = e.Key is ulong ? (ulong)e.Key == lot.LotId : ReferenceEquals(e.Key, lot);
                if (match && !(e.Value is bool && !(bool)e.Value)) return true;
            }
            return false;
        }
        static int OldServiceRefers(Lot lot)
        {
            foreach (Service s in Services.AllServices)
            {
                if (s == null) continue;
                List<string> chain = new List<string>();
                for (Type t = s.GetType(); t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
                bool entry = OldExplicit(s, lot), answer = s.IsServiceRequested(lot);   // an entry that was switched off answers no
                if (CloudedCore.ServiceCounts(chain.ToArray(), entry && answer, answer)) return CloudedCore.kYes;
            }
            return CloudedCore.kNo;
        }
        static FieldInfo OldRefField(Type t, string key)
        {
            foreach (FieldInfo x in RcRefFields(t)) if (x.DeclaringType.Name + "." + x.Name == key) return x;
            return null;
        }
        // the walk before S3 row 14: every RecloudCore.Fields entry read, CiStep returned at once on a leaf value
        static List<string> OldWalk(object o, string via)
        {
            List<string> r = new List<string>();
            bool bcl = o is Array || o.GetType().Namespace != null && o.GetType().Namespace.StartsWith("System");
            foreach (FieldInfo f in RecloudCore.Fields(o.GetType()))
            {
                object v = null;
                try { v = f.GetValue(o); } catch (Exception) { }
                if (RecloudCore.Leaf(v)) continue;
                r.Add((bcl ? via : f.DeclaringType.Name + "." + f.Name) + "=" + RuntimeHelpersId(v));
            }
            return r;
        }
        static List<string> NewWalk(object o, string via)
        {
            List<string> r = new List<string>();
            CiWalkType wt = CiWalkTypeOf(o.GetType());
            for (int k = 0; k < wt.Fields.Length; k++)
            {
                object v = null;
                try { v = wt.Fields[k].GetValue(o); } catch (Exception) { }
                if (RecloudCore.Leaf(v)) continue;
                r.Add((wt.Bcl ? via : wt.Keys[k]) + "=" + RuntimeHelpersId(v));
            }
            return r;
        }
        static readonly Dictionary<object, int> sIds = new Dictionary<object, int>();
        static string RuntimeHelpersId(object v) { int k; if (!sIds.TryGetValue(v, out k)) sIds[v] = k = sIds.Count + 1; return v.GetType().Name + "#" + k; }

        static int Main()
        {
            // S2 row 8: services
            Type[] svcTypes = { typeof(MailCarrier), typeof(NewspaperDelivery), typeof(Repairman), typeof(Maid), typeof(NightMail), typeof(Maid2), typeof(Service) };
            int svcChecks = 0;
            for (int seed = 1; seed <= 300; seed++)
            {
                Random r = new Random(seed);
                Services.AllServices.Clear();
                int ns = r.Next(0, 7);
                for (int i = 0; i < ns; i++)
                {
                    Service s = r.Next(9) == 0 ? null : (Service)Activator.CreateInstance(svcTypes[r.Next(svcTypes.Length)]);
                    if (s != null) s.Salt = r.Next(1000);
                    Services.AllServices.Add(s);
                }
                List<Lot> lots = new List<Lot>();
                for (int i = 0; i < 6; i++) { Lot l = new Lot(); l.LotId = (ulong)(uint)r.Next(1, 12) | (r.Next(2) == 0 ? 0x6C11001C00000000UL : 0UL); lots.Add(l); }
                for (int step = 0; step < 30; step++)
                {
                    int op = r.Next(5);
                    Service s = Services.AllServices.Count > 0 ? Services.AllServices[r.Next(Services.AllServices.Count)] : null;
                    if (s != null && s.mLotsRequested != null && op == 0) {   // a request for a lot (also for a lot removed later)
#if BOOLSHAPE
                        s.mLotsRequested[lots[r.Next(lots.Count)].LotId] = r.Next(3) != 0;
#else
                        ServiceRequest q = new ServiceRequest(); q.Hour = r.Next(24); s.mLotsRequested[lots[r.Next(lots.Count)].LotId] = q;
#endif
                    }
                    else if (s != null && s.mLotsRequested != null && op == 1 && s.mLotsRequested.Count > 0) { foreach (ulong k in new List<ulong>(s.mLotsRequested.Keys)) { s.mLotsRequested.Remove(k); break; } }
                    else if (op == 2) { Lot l = new Lot(); l.LotId = (ulong)r.Next(1, 40); lots[r.Next(lots.Count)] = l; }   // lot removed mid-session, another comes
                    else if (op == 3 && s != null) s.mLotsRequested = null;   // field emptied by a mod: none
                    Lot probe = lots[r.Next(lots.Count)];
                    int rd0 = Reads; int got = CldServiceRefers(probe); int rdNew = Reads - rd0;
                    rd0 = Reads; int want = OldServiceRefers(probe); int rdOld = Reads - rd0;
                    Eq(want, got, "services seed " + seed + " step " + step + " lot " + probe.LotId.ToString("X"));
                    Eq(rdOld, rdNew, "services seed " + seed + " step " + step + ": IsServiceRequested reads in the same number");
                    foreach (Service x in Services.AllServices) if (x != null && x.mLotsRequested != null) Eq(OldExplicit(x, probe), CldExplicitRequest(x, probe), "explicit seed " + seed + " " + x.GetType().Name);
                    svcChecks++;
                }
            }
#if !BOOLSHAPE
            // S1a: verdict per Type
            Type[] objTypes = { typeof(GameObject), typeof(InsectJig), typeof(ScenarioMoth), typeof(Spirit), typeof(TrashPile), typeof(NewspaperShreds), typeof(HarvestableShreds),
                typeof(Newspaper), typeof(Weeds), typeof(Snowman), typeof(SnowSpirit), typeof(Meteor) };
            for (int seed = 1; seed <= 300; seed++)
            {
                Random r = new Random(seed);
                if (seed % 3 == 0) sSgVerdict.Clear();   // SgReset (quit / world load)
                for (int step = 0; step < 30; step++)
                {
                    GameObject g = (GameObject)Activator.CreateInstance(objTypes[r.Next(objTypes.Length)]);
                    List<string> ch = SgChain(g);
                    CloudedSpawnGateCore.Verdict v = SgVerdict(g);
                    Eq(CloudedSpawnGateCore.Excluded(ch), v.Excluded, "spawngate excluded " + g.GetType().Name);
                    Eq(CloudedSpawnGateCore.OneShot(ch), v.OneShot, "spawngate oneshot " + g.GetType().Name);
                    Eq(CloudedSpawnGateCore.MadeOnly(ch), v.MadeOnly, "spawngate madeonly " + g.GetType().Name);
                }
            }
            // S3 row 16: field by name
            Type[] refTypes = { typeof(A.Node), typeof(B.Node), typeof(Leafy), typeof(Plain), typeof(Service), typeof(MailCarrier) };
            for (int seed = 1; seed <= 300; seed++)
            {
                Random r = new Random(seed);
                Type t = refTypes[r.Next(refTypes.Length)];
                List<string> keys = new List<string>();
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) keys.Add(f.DeclaringType.Name + "." + f.Name);
                foreach (Type rt in refTypes) foreach (FieldInfo f in rt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) keys.Add(f.DeclaringType.Name + "." + f.Name);
                keys.Add("Node.Missing"); keys.Add("");
                for (int step = 0; step < 20; step++)
                {
                    string k = keys[r.Next(keys.Count)];
                    FieldInfo got; RcRefFieldByName(t).TryGetValue(k, out got);
                    Eq(OldRefField(t, k), got, "rcref " + t.Name + " " + k);
                }
            }
            // S3 row 14: walk per type
            for (int seed = 1; seed <= 300; seed++)
            {
                Random r = new Random(seed);
                object[] pool = { new Plain(), new A.Node(), new B.Node(), new Leafy(), new List<object>(), new object[2], "s", new Plain() };
                foreach (object o in pool)
                {
                    Plain p = o as Plain; if (p != null) { p.X = r.Next(2) == 0 ? null : pool[r.Next(pool.Length)]; p.Y = r.Next(3) == 0 ? (object)new Action(delegate { }) : pool[r.Next(pool.Length)]; p.Self = r.Next(2) == 0 ? p : null; }
                    A.Node a = o as A.Node; if (a != null) { a.Next = r.Next(2) == 0 ? null : pool[r.Next(pool.Length)]; a.Cb = r.Next(2) == 0 ? null : new Action(delegate { }); a.Shared = r.Next(4) == 0 ? (object)typeof(int) : pool[r.Next(pool.Length)]; }
                    B.Node b = o as B.Node; if (b != null) { b.Next = pool[r.Next(pool.Length)]; b.Kids = r.Next(2) == 0 ? null : new List<object>(); b.T = typeof(string); b.M = typeof(object).GetMethod("ToString"); }
                    Leafy lf = o as Leafy; if (lf != null) { lf.E = r.Next(2) == 0 ? null : new EventHandler(delegate { }); lf.Box = r.Next(2) == 0 ? (object)typeof(Leafy).GetMethod("ToString") : pool[r.Next(pool.Length)]; lf.Arr = new int[1]; }
                }
                for (int step = 0; step < 10; step++)
                {
                    object o = pool[r.Next(pool.Length)];
                    string ow = string.Join(",", OldWalk(o, "via").ToArray()), nw = string.Join(",", NewWalk(o, "via").ToArray());
                    Eq(ow, nw, "walk seed " + seed + " " + o.GetType().Name);
                }
            }
#endif
            Console.WriteLine(fails == 0 ? "cloudedcache: PASS (" + svcChecks + " service looks)" : "cloudedcache: " + fails + " FAIL");
            return fails == 0 ? 0 : 1;
        }
    }
}
