using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // The formatters every delegate in a save goes through (docs/1016 §5). Writer: a swapped method is named as EA's method,
        // so the save also loads without our package. Reader: a method EA's lookup does not find is looked up in SaveNames, which
        // knows our hook classes (saves of v0.3.0 to v0.3.4) and EA's parameter types. Both follow the switch swapdelegates.
        // Counts are fields of SaveNames (no free counter slot in our range); SwapDelegatesCheck result prints them.
        static void ApplySaveNames()
        {
            Assembly sc = typeof(ScriptCore.PersistWriter).Assembly;
            Type one = sc.GetType("ScriptCore.DelegateFormatter"), many = sc.GetType("ScriptCore.MulticastDelegateFormatter");
            if (one == null || many == null) { SaveNames.Refused = 4; AppliedLog().Add("savenames: formatter hook refused: delegate formatters not found"); return; }
            // plain Patch calls: the hook audits read them from the source
            if (!Patch(one, "Write", null, typeof(SnOneHook), "WriteHook", "WriteOrig")) SnRefused(one, "Write");
            if (!Patch(many, "Write", null, typeof(SnManyHook), "WriteHook", "WriteOrig")) SnRefused(many, "Write");
            if (!Patch(one, "Precreate", null, typeof(SnOneHook), "PrecreateHook", "PrecreateOrig")) SnRefused(one, "Precreate");
            if (!Patch(many, "Precreate", null, typeof(SnManyHook), "PrecreateHook", "PrecreateOrig")) SnRefused(many, "Precreate");
            // hooks of released builds that a later build merged or moved (tools/saved-hook-names.ts finds them)
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim), "LoopIdle", "LoopIdleBridgeHook");
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim), "LoopIdle", "NpIdleHook");
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim), "LoopIdle", "QwIdleHook");
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim), "LoopIdle", "RwIdleHook");
            SnRetired(typeof(Sims3.Gameplay.Abstracts.RabbitHole), "RouteNearEntranceAndEnterRabbitHole", "RabbitHoleHook");
            SnRetired(typeof(Sims3.Gameplay.DreamsAndPromises.ActiveTimerNode), "RemoveListenerFromTracker", "W86TimerHook");
            SnRetired(typeof(Sims3.Gameplay.Interactions.InteractionInstance), "RunInteractionWithoutCleanup", "VnInst");  // CloudedVenues.cs: class kept for saved stacks only
            // CloudedVenues.cs: in every build up to v0.3.4, since then only with kCloudedVenues on
            SnRetired(typeof(Sims3.Gameplay.ActorSystems.InteractionQueue), "InsertInteraction", "VnQueue");
            SnRetired(typeof(Sims3.Gameplay.Services.Service), "CreateSituation", "VnService");
            SnRetired(typeof(Sims3.Gameplay.Services.ServiceSituation), "DoRouteToLot", "VnServiceSit");
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim), "InternalOnSetLotCurrent", "VnSim");
            SnRetired(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale", "VnRealEstate");
            SnRetired(typeof(Sims3.Gameplay.Careers.Gig), "PrepareVenueForShow", "VnGig");
            // UnseenFallbackFinish.cs: in every build up to v0.3.5, since then only with unseenfbfinish on (docs/1016 §13.1)
            SnRetired(typeof(Sims3.Gameplay.Routing.FollowSubPathRouteAction), "PerformAction", "UfFinishActionHook");
            // BurntTileFloor.cs: released builds up to v0.3.5 hooked GetMoppableLocations, design 3 (docs/277 §8.5) moved to MopUnreachable's MopFloorHook
            SnRetired(typeof(Sims3.Gameplay.Actors.Sim.MopBurntTiles).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic), "GetMoppableLocations", "BurntTileHook");  // Definition is not public
        }

        // A game test fails on this line: without all four hooks a save can hold names only our package knows.
        static void SnRefused(Type formatter, string method)
        {
            SaveNames.Refused++;
            AppliedLog().Add("savenames: formatter hook refused: " + formatter.Name + "." + method);
        }

        static void SnRetired(Type owner, string method, string hook)
        {
            try
            {
                foreach (MethodInfo m in owner.GetMethods(kSnField | BindingFlags.Static | BindingFlags.DeclaredOnly))
                    if (m.Name == method) SaveNames.Record(m, owner, typeof(Fixes).FullName + "+" + hook);
            }
            catch (Exception e) { AppliedLog().Add("savenames: " + method + ": " + e.Message); }
        }

        // Both names a save can hold for a swapped method lead back to it: each hook's, and EA's.
        internal static bool SnNamesFind(MethodInfo live)
        {
            MethodInfo w = SaveNames.ForSave(live);
            if (w == live) return false;
            Type[] now = SaveNames.TypesOf(live);
            if (!SnGameFinds(w, live, now)) return false;
            foreach (SaveNames.Target t in SaveNames.All)
            {
                if (t.Saved != w) continue;
                foreach (string h in t.Hooks) if (!SnIs(SaveNames.Resolve(h, SaveNames.Written(t.Name), now), live)) return false;
                if (SaveNames.Written(w.Name) != w.Name) return true;  // a cut name is found by hook class only
                return SnIs(SaveNames.Resolve(w.DeclaringType.FullName, SaveNames.Written(w.Name), SaveNames.TypesOf(w)), live);
            }
            return false;
        }

        // The written class and name through the game's own lookup (PersistReader's MethodInst case, same IL in 1.67 and 1.69).
        // The types asked for are those the live method has now: a hook with other parameter types hides EA's from reflection.
        static bool SnGameFinds(MethodInfo w, MethodInfo live, Type[] now)
        {
            Type c = ScriptCore.Persist.GetTypeByUnqualifiedName(w.DeclaringType.FullName);
            if (c == null) return false;
            string name = SaveNames.Written(w.Name);
            if (name == w.Name) return SnIs(c.GetMethod(name, (BindingFlags)0x1007c, null, now, null), live);
            MethodInfo only = null;  // a cut name: EA takes the only method that starts with it, and none when two do (EA's own loss)
            foreach (MethodInfo m in c.GetMethods((BindingFlags)62))
            {
                if (!m.Name.StartsWith(name)) continue;
                if (only != null) return false;
                only = m;
            }
            return SnIs(only, live);
        }

        internal delegate string SnRead(MethodInfo m);  // null when a save of m was read back, else the name it was written under

        // The line of SwapDelegatesCheck. A method only our own table finds was not read from a save: its own number.
        internal static string SnReadBack(IEnumerable<MethodInfo> swapped, SnRead read)
        {
            int ok = 0, table = 0; List<string> lost = new List<string>();
            foreach (MethodInfo m in swapped)
            {
                string w = read(m);
                if (w == null) ok++;
                else if (SnNamesFind(m)) table++;
                else lost.Add(w);
            }
            return "all swapped targets: " + ok + " read back, " + table + " found by our name table only (not read from a save), " + lost.Count + " lost"
                + (lost.Count > 0 ? " (" + string.Join(", ", lost.GetRange(0, Math.Min(12, lost.Count)).ToArray()) + ")" : "");
        }

        static bool SnIs(MethodInfo a, MethodInfo b) { return a != null && a.MethodHandle.Value == b.MethodHandle.Value; }

        public class SnOneHook
        {
            public void WriteOrig(object obj, FastStreamWriter writer, IPersistWriter pw) { } // receives EA's Write (docs/242)
            public void WriteHook(object obj, FastStreamWriter writer, IPersistWriter pw)
            {
                Delegate d = (Delegate)obj;
                MethodInfo live = d.Method, m = SnForSave(live);
                if (ReferenceEquals(m, live)) { WriteOrig(obj, writer, pw); return; }  // not ours: EA's own bytes
                pw.WriteReference(d.Target);
                pw.WriteReference(m);
            }

            public object PrecreateHook(FastStreamReader reader, IPersistReader pr, Type type)
            {
                int at = reader.Position;
                object r = PrecreateOrig(reader, pr, type);
                return r != null ? r : SnReread(reader, pr, type, at, 1, null);
            }
            public object PrecreateOrig(FastStreamReader reader, IPersistReader pr, Type type) { return null; }
        }

        public class SnManyHook
        {
            public void WriteOrig(object obj, FastStreamWriter writer, IPersistWriter pw) { } // receives EA's Write (docs/242)
            public void WriteHook(object obj, FastStreamWriter writer, IPersistWriter pw)
            {
                Delegate[] list = ((MulticastDelegate)obj).GetInvocationList();
                MethodInfo[] saved = new MethodInfo[list.Length];
                bool ours = false;
                int errors = SaveNames.Errors, hits = SaveNames.Hits;
                for (int i = 0; i < list.Length; i++)
                {
                    MethodInfo live = list[i].Method;
                    saved[i] = SnForSave(live);
                    if (!ReferenceEquals(saved[i], live)) ours = true;
                }
                if (!ours || SaveNames.Errors != errors) { SaveNames.Hits = hits; WriteOrig(obj, writer, pw); return; }  // none is ours, or an error: EA's own bytes
                ScriptCore.Persist.WriteCompressedUint(writer, (uint)list.Length);
                for (int i = 0; i < list.Length; i++)
                {
                    pw.WriteReference(list[i].Target);
                    pw.WriteReference(saved[i]);
                }
            }

            public object PrecreateHook(FastStreamReader reader, IPersistReader pr, Type type)
            {
                int at = reader.Position;
                object r = PrecreateOrig(reader, pr, type);
                int end = reader.Position;
                try
                {
                    reader.Seek(at, 0);
                    int n = (int)ScriptCore.Persist.ReadCompressedUint(reader), first = reader.Position;
                    reader.Seek(end, 0);
                    if (n == (r == null ? 0 : ((Delegate)r).GetInvocationList().Length)) return r;
                    return SnReread(reader, pr, type, first, n, r);
                }
                catch (Exception) { SaveNames.Errors++; reader.Seek(end, 0); return r; }
            }
            public object PrecreateOrig(FastStreamReader reader, IPersistReader pr, Type type) { return null; }
        }

        // Runs inside the save: never throws, and an error gives m back, so EA's Write runs.
        static MethodInfo SnForSave(MethodInfo m)
        {
            try
            {
                int errors = SaveNames.Errors;
                MethodInfo r = ShortcutOn("swapdelegates") ? SaveNames.ForSave(m) : m;
                if (SaveNames.Errors != errors) SnLost(false, "write error", m == null ? "?" : m.Name);
                return r;
            }
            catch (Exception) { SaveNames.Errors++; return m; }
        }

        // Reads n (target, method) pairs again from `at`, with our names resolved. Returns `had` (EA's result) when nothing more
        // was found or anything fails. The stream ends where EA's read ended.
        static object SnReread(FastStreamReader reader, IPersistReader pr, Type type, int at, int n, object had)
        {
            int end = reader.Position;
            try
            {
                if (!ShortcutOn("swapdelegates")) return had;
                Delegate all = null;
                int got = 0;
                reader.Seek(at, 0);
                for (int i = 0; i < n; i++)
                {
                    object target = pr.ReadReference();
                    int mAt = reader.Position;
                    MethodInfo m = pr.ReadReference() as MethodInfo;
                    int next = reader.Position;
                    if (m == null) { reader.Seek(mAt, 0); m = SnResolve(reader, pr, reader.ReadInt32() - 1); reader.Seek(next, 0); }
                    if (m == null || (target == null && !m.IsStatic)) continue;
                    Delegate d;
                    try { d = Bind(type, target, m); }
                    catch (Exception) { SnLost(true, "signature", m.Name); continue; }
                    if (d == null) continue;
                    all = Delegate.Combine(all, d);
                    got++;
                }
                return got > (had == null ? 0 : ((Delegate)had).GetInvocationList().Length) ? all : had;
            }
            catch (Exception e) { SaveNames.Errors++; SnLost(false, "read error", e.GetType().Name); return had; }
            finally { reader.Seek(end, 0); }
        }

        const BindingFlags kSnField = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sSnOffsets = typeof(ScriptCore.PersistReader).GetField("mObjectOffsetTables", kSnField);
        static readonly FieldInfo sSnClasses = typeof(ScriptCore.PersistReader).GetField("mClasses", kSnField);
        static FieldInfo sSnFullName;

        // The start of object `index` in the save after its type code, or false (no such entry, read already, another type).
        static bool SnSeek(FastStreamReader reader, int[][] offsets, int index, byte code)
        {
            if (index < 0 || (index >> 8) >= offsets.Length) return false;
            int o = offsets[index >> 8][index & 255];
            if (o < 0) return false;
            reader.Seek(o, 0);
            return reader.ReadByte() == code;
        }

        // Object `index` is a method reference EA's lookup did not find: class, name and parameter types as the save has them.
        static MethodInfo SnResolve(FastStreamReader reader, IPersistReader pr, int index)
        {
            if (index < 0 || sSnOffsets == null || sSnClasses == null) return null;
            int[][] offsets = (int[][])sSnOffsets.GetValue(pr);
            if (!SnSeek(reader, offsets, index, 24)) return null;
            int clsIndex = reader.ReadInt32() - 1;
            string name = pr.ReadReference() as string;
            Type[] types = pr.ReadReferenceForceLive() as Type[];
            string cls = null;
            if (SnSeek(reader, offsets, clsIndex, 26))
            {
                int c = (int)ScriptCore.Persist.ReadCompressedUint(reader);  // one-based; 0: the save has no class here
                object pc = c == 0 ? null : ((Array)sSnClasses.GetValue(pr)).GetValue(c - 1);
                if (pc != null && sSnFullName == null) sSnFullName = pc.GetType().GetField("mFullName", kSnField);
                if (pc != null) cls = (string)sSnFullName.GetValue(pc);
            }
            MethodInfo m = SaveNames.Resolve(cls, name, types);
            if (m != null) SaveNames.Mapped++;
            else SnLost(true, "not resolved", (cls ?? "?") + "::" + (name ?? "?"));
            return m;
        }

        // One line per save and per world load that met a swapped method's name.
        public static void SaveNamesLog(string what)
        {
            // the save hooks call this before ScAfterSave, which must always run
            try
            {
                string line = SaveNames.Since(what);
                if (line != null) ShortcutLog(line);
            }
            catch (Exception) { SaveNames.Errors++; }
        }

        static readonly List<string> sSnLost = new List<string>();  // first 64 different lines

        static void SnLost(bool unresolved, string what, string name)
        {
            if (unresolved) SaveNames.Unresolved++;
            string line = "savenames: " + what + " " + name;
            if (sSnLost.Count >= 64 || sSnLost.Contains(line)) return;
            sSnLost.Add(line);
            AppliedLog().Add(line);
        }
    }
}
// tools/selftest/savenames/run.ts
// mutant: ["single not left to the game","if (ReferenceEquals(m, live)) { WriteOrig(obj, writer, pw); return; }",""]
// mutant: ["list not left to the game","if (!ours || SaveNames.Errors != errors) {","if (false) {"]
// mutant: ["a list with an error half ours","if (!ours || SaveNames.Errors != errors) {","if (!ours) {"]
// mutant: ["a mixed list left to the game","if (!ReferenceEquals(saved[i], live)) ours = true;",""]
// mutant: ["a throwing switch ends the save","catch (Exception) { SaveNames.Errors++; return m; }","catch (Exception) { throw; }"]
// mutant: ["a throwing log ends the save","catch (Exception) { SaveNames.Errors++; }","catch (Exception) { throw; }"]
// mutant: ["no class ends the reread","object pc = c == 0 ? null : ","object pc = "]
// mutant: ["the game's lookup not asked","if (!SnGameFinds(w, live, now)) return false;",""]
// mutant: ["any method of that name will do","null, now, null), live);","null, now, null), live) || true;"]
// mutant: ["a cut name of no method found","return SnIs(only, live);","return only == null || SnIs(only, live);"]
// mutant: ["reader drops the result of the game","return r != null ? r : SnReread(reader, pr, type, at, 1, null);","return SnReread(reader, pr, type, at, 1, null);"]
// mutant: ["venue hook of the switch forgotten","SnRetired(typeof(Sims3.Gameplay.ActorSystems.InteractionQueue), \"InsertInteraction\", \"VnQueue\");",""]
// mutant: ["old venue hook name forgotten","SnRetired(typeof(Sims3.Gameplay.Interactions.InteractionInstance), \"RunInteractionWithoutCleanup\", \"VnInst\");",""]
// mutant: ["single not read again","return r != null ? r : SnReread(reader, pr, type, at, 1, null);","return r;"]
// mutant: ["list not read again","if (n == (r == null ? 0 : ((Delegate)r).GetInvocationList().Length)) return r;","if (n >= 0) return r;"]
// mutant: ["partial list not completed","if (n == (r == null ? 0 : ((Delegate)r).GetInvocationList().Length)) return r;","if (r != null) return r;"]
// mutant: ["writer ignores the switch","ShortcutOn(\"swapdelegates\") ? SaveNames.ForSave(m) : m","SaveNames.ForSave(m)"]
// mutant: ["reader ignores the switch","if (!ShortcutOn(\"swapdelegates\")) return had;",""]
// mutant: ["stream left where our read ended","finally { reader.Seek(end, 0); }","finally { }"]
// mutant: ["static callbacks dropped","if (m == null || (target == null && !m.IsStatic)) continue;","if (m == null || target == null) continue;"]
// mutant: ["wrong signature not counted","SnLost(true, \"signature\", m.Name); continue;","continue;"]
// mutant: ["read error not counted","SaveNames.Errors++; SnLost(false, \"read error\"","SnLost(false, \"read error\""]
// mutant: ["unresolved not counted","if (unresolved) SaveNames.Unresolved++;",""]
// mutant: ["unresolved logged every time","if (sSnLost.Count >= 64 || sSnLost.Contains(line)) return;",""]
// mutant: ["mapped not counted","if (m != null) SaveNames.Mapped++;","if (m != null) { }"]
// mutant: ["retired hooks forgotten","if (m.Name == method) SaveNames.Record(","if (false) SaveNames.Record("]
// mutant: ["refused hook not logged","AppliedLog().Add(\"savenames: formatter hook refused: \" + formatter.Name + \".\" + method);",""]
// mutant: ["refused hook not counted","SaveNames.Refused++;",""]
// mutant: ["table hit called read back","else if (SnNamesFind(m)) table++;","else if (SnNamesFind(m)) ok++;"]
// mutant: ["table hit called lost","else if (SnNamesFind(m)) table++;",""]
// mutant: ["two methods share the cut name","if (only != null) return false;",""]
// mutant: ["a list that fell back counts as written","SaveNames.Hits = hits; ",""]
// mutant: ["cut name searched by the game's class","if (SaveNames.Written(w.Name) != w.Name) return true;",""]
// mutant: ["list written in one piece","ScriptCore.Persist.WriteCompressedUint(writer, (uint)list.Length);","ScriptCore.Persist.WriteCompressedUint(writer, 1);"]
