using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // docs/2062, three EA tomb bugs. disarmskill and canopicjars are default on with a ...hh twin on (EA bugs: household Sims
    // too); mummyleak is default on, no twin (the Sim it touches is the tomb's NPC mummy). Rules in TombFix1215Core.cs.
    //  disarmskill  TombTrap.Disarm.Run drops Skill.GetSkillLevel(Actor, Handiness) and interpolates the failure chance with the
    //               constant 2, so every Sim gets the level-2 chance (~0.40) instead of 0.5 (level 0) .. 0.01 (level 10).
    //               The two chances are private static tunables of Disarm; Run yields (route, animation) between its start and the
    //               read, so no swap around Run can be right for two Sims disarming at once. Instead: a pre-hook on Run only
    //               registers the Sim as "disarming"; a post-hook on Skill.GetSkillLevel(Sim, SkillNames) fires for that Sim's
    //               own Handiness read in Run (line 617, no yield between it and the interpolation at 619) and sets both
    //               tunables to the Sim's correct chance, so EA's interpolation returns exactly that for any x. Same thread,
    //               same stretch of code: no other Sim's Run can run in between. Registration is removed when Run ends
    //               (finally); the last one out puts EA's two numbers back. EA's Sands of Understanding multiplier still runs.
    //  canopicjars  Sarcophagus.GetMummyIngredients adds every canopic jar it finds, sets only the first five in use (when the
    //               list reaches exactly 5), the summon wants exactly 5. Post-hook: the list is cut to the first 5, which are
    //               the ones in use.
    //  mummyleak    Sarcophagus.CommonCleanup (Dispose, DoReset) destroys the tomb mummy without removing its description from
    //               Household.NpcHousehold (Sim.Destroy / Dispose do not); the sibling TombMummyDestroy removes it first.
    //               Pre-hook: do the same removal EA does there.
    // Counters (block 23960-23999, 23970-23999 spare): disarmskill 23960 would (a registered Sim's Handiness read with the
    // runtime switch off: EA's level-2 chance kept) / 23961 chance set / 23962 errors / 23963 Disarm.Run registrations;
    // canopicjars 23964 would / 23965 list trimmed / 23966 errors; mummyleak 23967 would / 23968 description removed /
    // 23969 errors. Each would is counted by the same read-only test the fix makes. TombFix1215Check status / result.
    public static partial class Fixes
    {
        const BindingFlags kTb15Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static Type sTb15DisarmType;
        static FieldInfo sTb15F0, sTb15F10, sTb15Mummy;
        static float sTb15Orig0, sTb15Orig10;
        static bool sTb15HaveOrig;
        static readonly List<Sim> sTb15Claims = new List<Sim>();
        static int sTb15LogFrom = -1, sTb15LogTo = -1;
        const int kTb15DisWould = 23960, kTb15DisSet = 23961, kTb15DisErr = 23962, kTb15DisClaim = 23963;
        const int kTb15JarWould = 23964, kTb15JarTrim = 23965, kTb15JarErr = 23966;
        const int kTb15MumWould = 23967, kTb15MumDesc = 23968, kTb15MumErr = 23969;
        static float sTb15LastChance = -1f;

        // The fix's scope for this Sim (the hh twin for household / selected Sims), whatever the base switch says
        static bool Tb15Scope(string hh, Sim a)
        {
            return hh == null || ShortcutOn(hh) || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplyTombFix1215()
        {
            sTb15LogFrom = AppliedLog().Count;
            sTb15DisarmType = typeof(TombTrap).GetNestedType("Disarm", BindingFlags.NonPublic | BindingFlags.Public);
            sTb15F0 = sTb15DisarmType == null ? null : sTb15DisarmType.GetField("kChanceToFailDisarmingForHandinessLevel0", kTb15Static);
            sTb15F10 = sTb15DisarmType == null ? null : sTb15DisarmType.GetField("kChanceToFailDisarmingForHandinessLevel10", kTb15Static);
            sTb15Mummy = typeof(Sarcophagus).GetField("mTombMummy", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Tb15Reset();
            if (sTb15DisarmType == null || sTb15F0 == null || sTb15F10 == null) AppliedLog().Add("disarmskill: Disarm tunables not found, not patched");
            else
            {
                Patch(sTb15DisarmType, "Run", Type.EmptyTypes, typeof(Tb15DisarmHook), "RunHook", "RunOrig");
                Patch(typeof(Skill), "GetSkillLevel", new Type[] { typeof(Sim), typeof(SkillNames) }, typeof(Tb15SkillHook), "LevelHook", "LevelOrig");
            }
            Patch(typeof(Sarcophagus), "GetMummyIngredients", new Type[] { typeof(Sim), typeof(bool) }, typeof(Tb15JarHook), "JarsHook", "JarsOrig");
            if (sTb15Mummy == null) AppliedLog().Add("mummyleak: Sarcophagus.mTombMummy not found, not patched");
            else Patch(typeof(Sarcophagus), "CommonCleanup", Type.EmptyTypes, typeof(Tb15MummyHook), "CleanHook", "CleanOrig");
            sTb15LogTo = AppliedLog().Count;
        }

        // world load: no Run of the old world is still registered, EA's numbers are back
        static void Tb15Reset()
        {
            sTb15Claims.Clear();
            Tb15Restore();
        }

        static void Tb15Restore()
        {
            try
            {
                if (sTb15HaveOrig && sTb15F0 != null && sTb15F10 != null)
                {
                    sTb15F0.SetValue(null, sTb15Orig0);
                    sTb15F10.SetValue(null, sTb15Orig10);
                }
            }
            catch (Exception) { PatchCounters()[kTb15DisErr]++; }
        }

        // Disarm.Run starts for this Sim: register it (true) when the fix covers it, switch on or off (off: the Handiness read
        // only counts "would"); Tb15Release ends it
        static bool Tb15Claim(Sim who)
        {
            if (who == null || sTb15F0 == null || sTb15F10 == null || !Tb15Scope("disarmskillhh", who)) return false;
            if (!sTb15HaveOrig)
            {
                sTb15Orig0 = (float)sTb15F0.GetValue(null);
                sTb15Orig10 = (float)sTb15F10.GetValue(null);
                sTb15HaveOrig = true;
            }
            sTb15Claims.Add(who);
            PatchCounters()[kTb15DisClaim]++;
            return true;
        }

        static void Tb15Release(Sim who)
        {
            sTb15Claims.Remove(who);
            if (sTb15Claims.Count == 0) Tb15Restore();
        }

        public class Tb15DisarmHook
        {
            public bool RunHook()
            {
                Sim who = null;
                bool claimed = false;
                try
                {
                    who = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    claimed = Tb15Claim(who);
                }
                catch (Exception) { PatchCounters()[kTb15DisErr]++; claimed = false; }
                try { return RunOrig(); }
                finally { if (claimed) Tb15Release(who); }
            }
            public bool RunOrig() { return false; } // receives TombTrap.Disarm.Run's original body
        }

        public static class Tb15SkillHook
        {
            public static uint LevelHook(Sim actor, SkillNames skillName)
            {
                uint level = LevelOrig(actor, skillName);
                if (sTb15Claims.Count != 0 && skillName == SkillNames.Handiness)
                {
                    try
                    {
                        if (sTb15Claims.Contains(actor) && !ShortcutOn("disarmskill"))
                        {
                            if (level != 2) PatchCounters()[kTb15DisWould]++;  // switch off: EA interpolates at 2 for this Sim
                        }
                        else if (sTb15Claims.Contains(actor))
                        {
                            float v = TombFix1215Core.FailChance(level, SkillManager.GetMaximumSupportedSkillLevel(SkillNames.Handiness), sTb15Orig0, sTb15Orig10);
                            sTb15F0.SetValue(null, v);
                            sTb15F10.SetValue(null, v);
                            sTb15LastChance = v;
                            PatchCounters()[kTb15DisSet]++;
                        }
                    }
                    catch (Exception) { PatchCounters()[kTb15DisErr]++; }
                }
                return level;
            }
            public static uint LevelOrig(Sim actor, SkillNames skillName) { return 0u; } // receives Skill.GetSkillLevel(Sim, SkillNames)'s original body
        }

        public class Tb15JarHook
        {
            public List<CollectableRelic> JarsHook(Sim sim, bool setInUse)
            {
                List<CollectableRelic> list = JarsOrig(sim, setInUse);
                try
                {
                    if (list != null && list.Count > 5 && Tb15Scope("canopicjarshh", sim) && !ShortcutOn("canopicjars")) PatchCounters()[kTb15JarWould]++;
                    else if (list != null && list.Count > 5 && Tb15Scope("canopicjarshh", sim))
                    {
                        int keep = TombFix1215Core.KeepJars(list.Count);
                        list.RemoveRange(keep, list.Count - keep);
                        PatchCounters()[kTb15JarTrim]++;
                    }
                }
                catch (Exception) { PatchCounters()[kTb15JarErr]++; }
                return list;
            }
            public List<CollectableRelic> JarsOrig(Sim sim, bool setInUse) { return null; } // receives Sarcophagus.GetMummyIngredients's original body
        }

        public class Tb15MummyHook
        {
            public void CleanHook()
            {
                try
                {
                    Sim mummy = sTb15Mummy.GetValue((Sarcophagus)(object)this) as Sim;
                    Household npc = Household.NpcHousehold;
                    SimDescription d = mummy == null ? null : mummy.SimDescription;
                    if (npc != null && d != null && TombFix1215Core.RemoveDesc(true, npc.Contains(d)))
                    {
                        if (!ShortcutOn("mummyleak")) PatchCounters()[kTb15MumWould]++;  // switch off: the description stays
                        else
                        {
                            npc.Remove(d);
                            PatchCounters()[kTb15MumDesc]++;
                        }
                    }
                }
                catch (Exception) { PatchCounters()[kTb15MumErr]++; }
                CleanOrig();
            }
            public void CleanOrig() { } // receives Sarcophagus.CommonCleanup's original body
        }

        static string Tb15Missed()
        {
            if (sTb15LogFrom < 0 || sTb15LogTo < sTb15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sTb15LogFrom; i < sTb15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (5 on a full install), refused ones, how often each fix changed EA's result this session.
        // 'result' / 'result <switch>': one line per fix, also written to ts3native.log for the queues' logRequire:
        //   "<switch> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n" (disarmskill adds the registrations).
        public static string TombFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result "))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "";
                string all = "";
                string[] sws = { "disarmskill", "canopicjars", "mummyleak" };
                int[] w = { kTb15DisWould, kTb15JarWould, kTb15MumWould };
                for (int i = 0; i < sws.Length; i++)
                {
                    if (only.Length != 0 && only != sws[i]) continue;
                    string line = sws[i] + " result (switch " + (ShortcutOn(sws[i]) ? "on" : "off") + "): would " + w[i] + "=" + c[w[i]]
                        + ", fixed " + (w[i] + 1) + "=" + c[w[i] + 1] + ", errors " + (w[i] + 2) + "=" + c[w[i] + 2]
                        + (i == 0 ? ", registered " + kTb15DisClaim + "=" + c[kTb15DisClaim] : "");
                    DiagLine(line);
                    all += (all.Length == 0 ? "" : "\n") + line;
                }
                return all.Length == 0 ? "tombfix1215: no switch " + only : all;
            }
            if (op != "status") return "tombfix1215 <status|result [switch]>";
            return "tombfix1215: status hooks=" + (EpSwapCount(typeof(Tb15DisarmHook)) + EpSwapCount(typeof(Tb15SkillHook)) + EpSwapCount(typeof(Tb15JarHook)) + EpSwapCount(typeof(Tb15MummyHook))) + "/5 missed=" + Tb15Missed()
                + " claimed=" + c[kTb15DisClaim] + " chanceset=" + c[kTb15DisSet] + " lastchance=" + sTb15LastChance + " claims-open=" + sTb15Claims.Count
                + " jarstrim=" + c[kTb15JarTrim] + " mummydesc=" + c[kTb15MumDesc] + " errors=" + (c[kTb15DisErr] + c[kTb15JarErr] + c[kTb15MumErr])
                + " switches=" + (ShortcutOn("disarmskill") ? "1" : "0") + (ShortcutOn("canopicjars") ? "1" : "0") + (ShortcutOn("mummyleak") ? "1" : "0");
        }
    }
}
