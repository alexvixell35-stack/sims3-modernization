using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Fixes
{
    // Whose body does this game run in a method: EA's, or that of the widely used gameplay core mod (simler90's Gameplay Core
    // Mod, a replacement of Sims3GameplaySystems and Sims3GameplayObjects)? docs/11900. A hook that copies EA's body, or that
    // corrects its result, is wrong on a body that already does it another way: it has to ask here first.
    //
    // The answer comes from the content of the body: AutShadowCore.IlHash with names only (BodyName), so one hash fits every
    // compile of the same source. EA's two builds (Steam 1.67, EA app 1.69) have the same source in every method we hook
    // (docs/235 sections 2 and 3), so they share the hash; an MVID or a file version would tell them apart for no reason.
    // Patch() asks for every method of kBodies before its swap (BodyNote), so the order of the Apply calls does not matter.
    // A body that is neither: Other, one line in the applied log; the fix stands down.
    // New row: add the key with 0UL, 0UL, then `node tools/body-owner.ts --write` (hashes only, no game code).
    internal enum BodyOf { Ea, CoreMod, Other }

    public static partial class Fixes
    {
        sealed class BodyRow { public string Key; public ulong Ea, CoreMod; public BodyRow(string k, ulong e, ulong m) { Key = k; Ea = e; CoreMod = m; } }

        static readonly BodyRow[] kBodies = {
            new BodyRow("Sims3.Gameplay.ActorSystems.Children.CaregiverRoutingMonitor::CountBabiesToddlersAndCaregivers(Sims3.Gameplay.CAS.Household,Sims3.Gameplay.Core.Lot,System.Collections.Generic.Dictionary`2<Sims3.Gameplay.Actors.Sim,Sims3.SimIFace.Vector3>,int&,int&,int&,Sims3.Gameplay.Actors.Sim&,bool)", 0x61249f7968b9cc25UL, 0x2554668afca5268aUL),
            new BodyRow("Sims3.Gameplay.Autonomy.MetaAutonomyTuning::GetIntensity(Sims3.Gameplay.Interfaces.IMetaObject,Sims3.Gameplay.Actors.Sim)", 0xf06f4faca54ba77eUL, 0x7d63988a29a3a721UL),
            new BodyRow("Sims3.Gameplay.CAS.CASLogic::PropagatePhysicalProperties(bool)", 0x37de590f2a5dac67UL, 0x8fdf1defbe5eb462UL),
            new BodyRow("Sims3.Gameplay.ChildAndTeenUpdates.PlayDateManager::OnDailyPlayDateCheckAlarm()", 0xfb90687138e8bdcfUL, 0xbf361e74579fa5b7UL),
            new BodyRow("Sims3.Gameplay.Objects.Electronics.Phone::FindCallParticipants(float,Sims3.Gameplay.Actors.Sim&,Sims3.Gameplay.CAS.SimDescription&,Sims3.Gameplay.Objects.Electronics.Phone+RandomCallType)", 0x57b32597cff6fc71UL, 0xd446291c3cb78839UL),
            new BodyRow("Sims3.Gameplay.Objects.Urnstone::FinalizeSimDeathRelationships(Sims3.Gameplay.CAS.SimDescription,float)", 0x10c063a00c1c3866UL, 0x76830125f7e89448UL),
            new BodyRow("Sims3.Gameplay.Situations.ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice::Init(Sims3.Gameplay.Situations.ImprovedProtestSituation)", 0x444230d548efb19aUL, 0x453fa5f277c71663UL),
            new BodyRow("Sims3.Gameplay.Socializing.SocialCallback::OnKissMakeup(Sims3.Gameplay.Actors.Sim,Sims3.Gameplay.Actors.Sim,string,Sims3.Gameplay.Socializing.ActiveTopic,Sims3.Gameplay.Interactions.InteractionInstance)", 0x78704d89870c5200UL, 0x92271015c0aeea4eUL),
            new BodyRow("Sims3.Gameplay.Socializing.SocialCallback::OnReboundKiss(Sims3.Gameplay.Actors.Sim,Sims3.Gameplay.Actors.Sim,string,Sims3.Gameplay.Socializing.ActiveTopic,Sims3.Gameplay.Interactions.InteractionInstance)", 0x76de027197804088UL, 0xd890e2969bf80766UL),
            new BodyRow("Sims3.Gameplay.StoryProgression.AddSim::CanParticipateInPregnancy(Sims3.Gameplay.CAS.SimDescription,bool,bool)", 0x3094d4e16d84e12fUL, 0x9b0f03649999356dUL),
            new BodyRow("Sims3.Gameplay.StoryProgression.KillRoommate::SelectTarget(Sims3.Gameplay.StoryProgression.StoryProgressionService+StoryActionCreationParams)", 0xe47bd737d8e55c08UL, 0x9a6c589165b2afbbUL),
        };

        static Dictionary<string, BodyRow> sBodyRows;                                                   // key -> row
        static readonly Dictionary<string, bool> sBodyNames = new Dictionary<string, bool>();           // method names of the rows: Patch's cheap first test
        static readonly Dictionary<IntPtr, BodyOf> sBodyOf = new Dictionary<IntPtr, BodyOf>();          // by MonoMethod, answered once

        // A token's name for the hash: no raw token numbers (generic instances, arrays) and no compiler-made names ('<' in them),
        // both change with a recompile of the same source.
        internal static string BodyName(string name) { return name == null || name.IndexOf('<') >= 0 ? "?" : name; }

        internal static ulong BodyHash(MethodBase m)
        {
            string key = AutShadowCore.SigKey(m);
            MethodBody b = m.GetMethodBody();
            if (b == null) return AutShadowCore.IlHash(key, null, null, null, null);
            IList<ExceptionHandlingClause> cl = b.ExceptionHandlingClauses;
            int[] eh = new int[cl.Count * 6];
            string[] ec = new string[cl.Count];
            for (int i = 0; i < cl.Count; i++)
            {
                ExceptionHandlingClause c = cl[i];
                int f = (int)c.Flags;
                eh[i * 6] = f; eh[i * 6 + 1] = c.TryOffset; eh[i * 6 + 2] = c.TryLength; eh[i * 6 + 3] = c.HandlerOffset; eh[i * 6 + 4] = c.HandlerLength;
                if (f == 1) eh[i * 6 + 5] = c.FilterOffset;
                if (f == 0 && c.CatchType != null) ec[i] = AutShadowCore.MemberName(c.CatchType);
            }
            Module mod = m.Module;
            return AutShadowCore.IlHash(key, b.GetILAsByteArray(), eh, ec, delegate(int tok) { return BodyName(AutShadowCore.ResolveName(mod, tok)); });
        }

        // Pure (also used by the check).
        internal static BodyOf BodyMatch(ulong hash, ulong ea, ulong coreMod)
        {
            return hash == 0UL ? BodyOf.Other : hash == ea ? BodyOf.Ea : hash == coreMod ? BodyOf.CoreMod : BodyOf.Other;
        }

        // Called by Patch before the swap, with every method it is about to swap: afterwards the method carries our body.
        static void BodyNote(MethodBase m)
        {
            if (sBodyRows == null)
            {
                sBodyRows = new Dictionary<string, BodyRow>();
                foreach (BodyRow r in kBodies) { sBodyRows[r.Key] = r; int c = r.Key.IndexOf("::"); sBodyNames[r.Key.Substring(c + 2, r.Key.IndexOf('(', c) - c - 2)] = true; }
            }
            if (m == null || !sBodyNames.ContainsKey(m.Name) || sBodyOf.ContainsKey(m.MethodHandle.Value)) return;
            BodyRow row;
            string key = AutShadowCore.SigKey(m);
            if (!sBodyRows.TryGetValue(key, out row)) return;
            BodyOf who = BodyOf.Other;
            string what = "";
            try { ulong h = BodyHash(m); who = BodyMatch(h, row.Ea, row.CoreMod); what = " (hash " + h.ToString("x16") + ")"; }
            catch (Exception e) { what = " (not read: " + e.GetType().Name + ")"; }
            sBodyOf[m.MethodHandle.Value] = who;
            if (who != BodyOf.Ea)
                AppliedLog().Add("body: " + key.Substring(0, key.IndexOf('(')) + " is " + (who == BodyOf.CoreMod ? "the gameplay core mod's" : "neither EA's nor the gameplay core mod's: its fixes stand down") + what);
        }

        // Whose body the game runs in this method. Other also when the method has no row in kBodies.
        internal static BodyOf BodyOwner(Type t, string method, Type[] args)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            MethodInfo m = t == null ? null : args == null ? t.GetMethod(method, all) : t.GetMethod(method, all, null, args, null);
            if (m == null) return BodyOf.Other;
            BodyNote(m);
            BodyOf who;
            return sBodyOf.TryGetValue(m.MethodHandle.Value, out who) ? who : BodyOf.Other;
        }

        // For the check lines: "EA", "core mod" or "other".
        internal static string BodyWord(BodyOf who) { return who == BodyOf.Ea ? "EA" : who == BodyOf.CoreMod ? "core mod" : "other"; }

        // BodyOwnerCheck: every row of kBodies as this session answered it (methods that nothing asked for or swapped are asked now).
        public static object BodyOwnerCheck(string what)
        {
            bool rows = BodyMatch(1UL, 1UL, 2UL) == BodyOf.Ea && BodyMatch(2UL, 1UL, 2UL) == BodyOf.CoreMod && BodyMatch(3UL, 1UL, 2UL) == BodyOf.Other
                && BodyMatch(0UL, 0UL, 0UL) == BodyOf.Other && BodyName(null) == "?" && BodyName("A::<B>b__1") == "?" && BodyName("A::B()") == "A::B()";
            string line = "";
            int[] n = new int[3];
            foreach (BodyRow r in kBodies)
            {
                int c = r.Key.IndexOf("::");
                Type t = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { t = a.GetType(r.Key.Substring(0, c)); if (t != null) break; }
                BodyOf who = BodyOf.Other;
                if (t != null)
                {
                    const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                    string name = r.Key.Substring(c + 2, r.Key.IndexOf('(', c) - c - 2);
                    BodyOf got;
                    // a swapped method's own key names the hook, so the row is matched by name and the recorded answer is read
                    foreach (MethodInfo m in t.GetMethods(all))
                    {
                        if (m.Name != name) continue;
                        if (!sBodyOf.ContainsKey(m.MethodHandle.Value)) BodyNote(m);
                        if (sBodyOf.TryGetValue(m.MethodHandle.Value, out got)) who = got;
                    }
                }
                n[(int)who]++;
                line += "; " + r.Key.Substring(r.Key.LastIndexOf('.', c) + 1, r.Key.IndexOf('(', c) - r.Key.LastIndexOf('.', c) - 1) + "=" + BodyWord(who);
            }
            string res = "bodyowner check: rows=" + rows + ", EA " + n[0] + ", core mod " + n[1] + ", other " + n[2] + line + "; verdict: " + (rows && n[2] == 0 ? "OK" : "UNEXPECTED");
            DiagLine(res);
            return res;
        }
    }
}
