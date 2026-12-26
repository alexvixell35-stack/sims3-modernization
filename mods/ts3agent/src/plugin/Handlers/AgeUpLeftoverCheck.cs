using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Test-only checks for docs/512 §6-7, an agent reflect_call (Ts3Agent.AgeUpChecks.AgeUpLeftoverCheck). ts3fixes is not
    // referenced: its internals are reached by reflection, and a missing one throws.
    public static class AgeUpChecks
    {
        const BindingFlags kInstAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kStaticAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sAuTask = typeof(AgingState).GetField("SimBuilderTask", kInstAll);
        static readonly FieldInfo sAuDeferred = typeof(AgingState).GetField("SimBuilderTaskDeferred", kInstAll);
        static readonly FieldInfo sAuState = typeof(SimDescription).GetField("AgingState", kInstAll);
        static readonly MethodInfo sAuAbort = typeof(AgingState).GetMethod("AbortSimBuilderTask", kInstAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sCancelAging = typeof(AgingManager).GetMethod("CancelAgingAlarmsForSim", kInstAll, null, new Type[] { typeof(AgingState) }, null);
        delegate void DrCancelAgingFn(AgingState state);

        static Type FxType(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType(name, false);
                if (t != null) return t;
            }
            throw new InvalidOperationException("hollow repro: " + name + " not loaded");
        }
        static object Fx(string method, params object[] args)
        {
            MethodInfo m = FxType("Ts3Fixes.Fixes").GetMethod(method, kStaticAll);
            if (m == null) throw new InvalidOperationException("hollow repro: Ts3Fixes.Fixes." + method + " not found");
            return m.Invoke(null, args);
        }
        static bool ShortcutOn(string name) { return (bool)Fx("ShortcutOn", name); }
        static void ShortcutLog(string line) { Fx("ShortcutLog", line); }
        static bool IsPlayerDesc(SimDescription d) { return (bool)Fx("IsPlayerDesc", d); }
        static int[] PatchCounters() { return (int[])Fx("PatchCounters"); }
        static Delegate Bind(Type t, object target, MethodInfo m) { return (Delegate)Fx("Bind", t, target, m); }
        static int CancelSlots() { return (int)FxType("Ts3Fixes.AgeUpAbortCore").GetField("kCancelSlots", kStaticAll).GetValue(null); }

        sealed class LoopTask : Task
        {
            readonly Sims3.Gameplay.Function mFunction;
            public LoopTask(Sims3.Gameplay.Function f) { mFunction = f; }
            public override void Simulate()
            {
                try { mFunction(); }
                catch (Exception) { }
                finally { Simulator.DestroyObject(ObjectId); }
            }
        }

        public static string AgeUpLeftoverCheck(string what)
        {
            if (what == "due young" || what == "due adult") return AuDueArm(what.Substring(4));
            if (what.StartsWith("after ")) return AuDueAfter(what.Substring(6));
            if (what.StartsWith("keep ")) return AuKeep(what.Substring(5).Split(' '));
            return "unknown check " + what + " (due, after, keep)";
        }

        // docs/512 §6 (repro ageup-leftover), test-only. "due young" (child, teen, young adult) | "due adult": under the
        // current ageupabort value, arms EA's aging alarm (12 h) on a bodiless townie whose age-up is marked deferred and
        // completes it through PreInstantiateSim. "after young|adult fix|nofix", one game day later, judges it.
        sealed class AuDue { public SimDescription Sim; public CASAgeGenderFlags Age; public bool Done, Armed, Still; public int Cancelled, Failed; public string Refused = ""; }
        static readonly Dictionary<string, AuDue> sAuDue = new Dictionary<string, AuDue>();

        static bool AuArmed(AgingState st)
        {
            return (AlarmHandle)typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", kInstAll).GetValue(st) != AlarmHandle.kInvalidHandle;
        }

        static void AuArm(AgingState st, SimDescription sd)
        {
            FieldInfo f = typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", kInstAll);
            AlarmHandle h = (AlarmHandle)f.GetValue(st);
            if (h != AlarmHandle.kInvalidHandle) { AlarmManager.Global.SetNewAlarmTime(h, 12f, TimeUnit.Hours); return; }
            AlarmTimerCallback cb = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), st, typeof(AgingState).GetMethod("AgeTransitionWithoutCakeCallback", kInstAll));
            h = AlarmManager.Global.AddAlarmRepeating(12f, TimeUnit.Hours, cb, 15f, TimeUnit.Minutes, "The Cake is a Lie", AlarmType.AlwaysPersisted, sd);  // as EA's day pass adds it
            f.SetValue(st, h);
            AlarmManager.Global.AlarmWillYield(h);
        }

        static string AuDueArm(string who)
        {
            if (AgingManager.Singleton == null || !AgingManager.Singleton.Enabled) throw new InvalidOperationException("hollow repro: aging is off");
            bool on = ShortcutOn("ageupabort");
            string key = who + (on ? " fix" : " nofix");
            AuDue r = new AuDue();
            sAuDue[key] = r;
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    foreach (Household h in new List<Household>(Household.sHouseholdList))
                    {
                        if (h == null) continue;
                        foreach (SimDescription sd in new List<SimDescription>(h.SimDescriptions))
                        {
                            if (sd == null || IsPlayerDesc(sd) || !sd.IsHuman || sd.CreatedSim != null || sd.GetOutfitCount(OutfitCategories.Everyday) == 0) continue;
                            bool adult = sd.Age == CASAgeGenderFlags.Adult;
                            if (who == "adult" ? !adult : sd.Age != CASAgeGenderFlags.Child && sd.Age != CASAgeGenderFlags.Teen && sd.Age != CASAgeGenderFlags.YoungAdult) continue;
                            bool used = false;
                            foreach (AuDue o in sAuDue.Values) used |= o.Sim == sd;
                            AgingState st = sAuState.GetValue(sd) as AgingState;
                            if (used || st == null || sAuTask.GetValue(st) != null || (bool)sAuDeferred.GetValue(st)) continue;
                            CASAgeGenderFlags age = sd.Age;
                            AuArm(st, sd);
                            if (!AuArmed(st)) { AuRefuse(r, sd, "alarm did not arm"); continue; }
                            int c0 = PatchCounters()[CancelSlots()], f0 = PatchCounters()[CancelSlots() + 1];
                            ResourceKey key0 = sd.GetOutfit(OutfitCategories.Everyday, 0).Key;
                            string threw = "";
                            sAuDeferred.SetValue(st, true);
                            try { st.PreInstantiateSim(ref key0); }
                            catch (Exception e) { threw = " (threw " + e.GetType().Name + ")"; sAuDeferred.SetValue(st, false); }
                            if ((int)sd.Age != (int)age << 1)
                            {
                                ((DrCancelAgingFn)Bind(typeof(DrCancelAgingFn), AgingManager.Singleton, sCancelAging))(st);
                                sAuDeferred.SetValue(st, false);
                                AuRefuse(r, sd, "no deferred age-up, age " + sd.Age + threw);
                                continue;
                            }
                            r.Sim = sd; r.Age = age; r.Armed = true; r.Still = AuArmed(st);
                            r.Cancelled = PatchCounters()[CancelSlots()] - c0;
                            r.Failed = PatchCounters()[CancelSlots() + 1] - f0;
                            return;
                        }
                    }
                }
                catch (Exception e) { AuRefuse(r, null, e.GetType().Name + ": " + e.Message); }
                finally { r.Done = true; }
            }));
            return "due " + key + ": started";
        }

        static void AuRefuse(AuDue r, SimDescription sd, string why)
        {
            string line = (sd != null ? sd.FullName : "search") + ": " + why;
            r.Refused += "; " + line;
            ShortcutLog("ageupleftover: refused " + line);
        }

        static string AuDueAfter(string key)
        {
            AuDue r;
            if (!sAuDue.TryGetValue(key, out r) || !r.Done) throw new InvalidOperationException("hollow repro: " + key + " was not armed (no finished \"due\" call)");
            if (r.Sim == null || !r.Armed) throw new InvalidOperationException("hollow repro: " + key + ": no townie with an armed alarm and a deferred age-up" + r.Refused);
            SimDescription sd = r.Sim;
            AgingState st = sd.AgingState;
            bool fix = key.EndsWith(" fix"), dead = sd.IsDead || sd.Household == null, armed = st != null && AuArmed(st);
            int stages = 0;
            for (int a = (int)r.Age; a != 0 && a < (int)sd.Age; a <<= 1) stages++;
            string left = armed ? AlarmManager.Global.GetTimeLeft((AlarmHandle)typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", kInstAll).GetValue(st), TimeUnit.Hours).ToString("0.00") + "h" : "clear";
            string s = key + ": " + sd.FullName + " age " + r.Age + " -> " + sd.Age + " (" + stages + " stage), dead " + dead + ", alarm before completion armed, after completion "
                + (r.Still ? "armed" : "clear") + ", now " + left + ", cancelled +" + r.Cancelled + ", failed +" + r.Failed;
            ShortcutLog("ageupleftover: " + s);
            if (fix)
            {
                if (r.Still || stages != 1 || dead || r.Cancelled != 1 || r.Failed != 0) throw new InvalidOperationException("ageupleftover: fix failed; " + s);
            }
            else
            {
                if (!r.Still) throw new InvalidOperationException("hollow repro: control alarm was not armed after the completion; " + s);
                if (stages < 2 && !dead) throw new InvalidOperationException("hollow repro: control saw no second age-up; " + s);
                if (r.Cancelled != 0) throw new InvalidOperationException("ageupleftover: the control cancelled an alarm; " + s);
            }
            return "as expected; " + s;
        }

        // docs/512 §7 (repros ageup-abort-save, ageup-abort-reload), test-only: one abort, a save, a new game process, one age-up.
        // Who: "fix", or "control" = the flag is put back after the caught abort, as the v0.3.6 hook left it.
        //   "arm <who>"           bodiless NPC townie that is not near a birthday: the abort race of "arm" with the flag left as the fix leaves it
        //   "armed <who>"         judges it and returns the token who:id:age; the harness keeps it in a side file, nothing goes into the save
        //   "loaded <token>"      same Sim by id, same age; flag clear (fix) or still set (control: proves that the save carries the flag)
        //   "state <token>"       only the line, for a wait on "age-up waiting True" (EA's birthday came)
        //   "due <token>"         old enough, as EA's DEBUG_MakeOldEnoughToAgeTomorrow; EA's day pass, alarm and callback do the rest
        //   "create <token>"      what Instantiate does with the age-up: PreInstantiateSim, when the Sim has no body
        //   "ages <token> <n>"    exactly n stages since the save, no age-up waiting
        sealed class AuKept { public SimDescription Sim; public CASAgeGenderFlags Age; public bool Done; public string Why = ""; }
        static readonly Dictionary<string, AuKept> sAuKept = new Dictionary<string, AuKept>();
        static string sAuCreate = "";
        static int sAuCreating;

        static string AuKeep(string[] a)
        {
            if (a.Length < 2) throw new InvalidOperationException("ageupabort keep: <arm|armed|loaded|state|due|create|ages> <who|token>");
            if (AgingManager.Singleton == null || !AgingManager.Singleton.Enabled) throw new InvalidOperationException("hollow repro: aging is off");
            if (!ShortcutOn("ageupabort") || !ShortcutOn("ageupkeepoutfits")) throw new InvalidOperationException("ageupabort keep: ageupabort and ageupkeepoutfits must be on");
            if (a[0] == "arm") return AuKeepArm(a[1]);
            if (a[0] == "armed")
            {
                AuKept k;
                if (!sAuKept.TryGetValue(a[1], out k) || !k.Done) throw new InvalidOperationException("hollow repro: " + a[1] + ": the armed call has not finished");
                if (k.Sim == null) throw new InvalidOperationException("hollow repro: " + a[1] + ": no bodiless NPC townie, young adult, teen or child, with an outfit and more than 4 days to its birthday");
                if (k.Why != "") throw new InvalidOperationException("ageupabort keep armed " + a[1] + ": " + k.Why);
                return a[1] + ":" + k.Sim.SimDescriptionId + ":" + (int)k.Age;
            }
            string[] p = a[1].Split(':');
            if (p.Length != 3) throw new InvalidOperationException("ageupabort keep: token who:id:age expected, got " + a[1]);
            bool fix = p[0] == "fix";
            SimDescription sd = null;
            foreach (Household h in new List<Household>(Household.sHouseholdList))
                if (h != null) foreach (SimDescription d in h.SimDescriptions) if (d != null && d.SimDescriptionId.ToString() == p[1]) sd = d;
            if (sd == null) throw new InvalidOperationException("hollow repro: " + p[0] + ": Sim " + p[1] + " is in no household");
            if (IsPlayerDesc(sd)) throw new InvalidOperationException("hollow repro: " + sd.FullName + " is a household Sim now");
            AgingState st = sd.AgingState;
            if (st == null) throw new InvalidOperationException("hollow repro: " + sd.FullName + " has no aging state");
            PropertyInfo years = typeof(AgingState).GetProperty("AgingYearsPassedSinceLastTransition", kInstAll);
            if (years == null) throw new InvalidOperationException("hollow repro: AgingState.AgingYearsPassedSinceLastTransition not found");
            int stages = 0;
            for (int g = int.Parse(p[2]); g < (int)sd.Age; g <<= 1) stages++;
            bool flag = (bool)sAuDeferred.GetValue(st), body = sd.CreatedSim != null;
            string s = a[0] + " " + p[0] + ": " + sd.FullName + " id " + p[1] + " age " + sd.Age + ", " + stages + " stage(s) since the save, age-up waiting " + flag
                + ", years " + ((float)years.GetValue(st, null)).ToString("0.0") + ", body " + body + ", dead " + sd.IsDead;
            if (a[0] == "state") return s;
            ShortcutLog("ageupkeep: " + s);
            if (a[0] == "loaded")
            {
                if (fix && (flag || (int)sd.Age != int.Parse(p[2]))) throw new InvalidOperationException("ageupkeep: fix failed; " + s);
                if (!fix && (!flag || (int)sd.Age != int.Parse(p[2]))) throw new InvalidOperationException("hollow repro: the control's waiting flag did not come back from the save; " + s);
            }
            else if (a[0] == "due") years.SetValue(st, 1000f, null);
            else if (a[0] == "create")
            {
                if (body) return "has a body, not created again; " + s;
                sAuCreating++;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { ResourceKey key = sd.GetOutfit(OutfitCategories.Everyday, 0).Key; st.PreInstantiateSim(ref key); }
                    catch (Exception e) { sAuCreate += "; " + sd.FullName + " threw " + e.GetType().Name; }
                    finally { sAuCreating--; }
                }));
            }
            else if (a[0] == "ages" && a.Length == 3)
            {
                if (sAuCreating != 0 || sAuCreate != "") throw new InvalidOperationException("hollow repro: creation not finished or failed" + sAuCreate + "; " + s);
                int want = int.Parse(a[2]);
                if (stages < want && body) throw new InvalidOperationException("hollow repro: the Sim has a body and EA holds its age-up; " + s);
                if (stages != want || flag || sd.IsDead) throw new InvalidOperationException((fix ? "ageupkeep: fix failed, wanted " : "hollow repro: control wanted ") + want + "; " + s);
                string outfits = AuOutfits(sd, p[0]);
                if (outfits.EndsWith(AgeUpCheckCore.kOutfitWrong)) throw new InvalidOperationException("ageupkeep: outfit of another age; " + outfits);
                if (outfits.EndsWith(AgeUpCheckCore.kOutfitUnread)) throw new InvalidOperationException("hollow repro: outfit age not readable; " + outfits);
                s += "; " + outfits;
            }
            else throw new InvalidOperationException("ageupabort keep: unknown check " + a[0]);
            return "as expected; " + s;
        }

        // The age is the outfit's own (SimOutfit.AgeGenderSpecies, from the outfit resource; needs no body), for every outfit
        // of the categories a human age-up builds. Logs one line.
        static string AuOutfits(SimDescription sd, string who)
        {
            List<int> ages = new List<int>();
            string odd = "", career = "";
            foreach (OutfitCategories c in new OutfitCategories[] { OutfitCategories.Everyday, OutfitCategories.Naked, OutfitCategories.Athletic,
                OutfitCategories.Formalwear, OutfitCategories.Sleepwear, OutfitCategories.Swimwear, OutfitCategories.Outerwear, OutfitCategories.Career })
                for (int i = 0; i < sd.GetOutfitCount(c); i++)
                {
                    int a = 0;
                    try { SimOutfit o = sd.GetOutfit(c, i); if (o != null && o.IsValid) a = (int)(o.AgeGenderSpecies & CASAgeGenderFlags.AgeMask); }
                    catch (Exception) { }
                    // EA rebuilds Career only for a Sim that still has an occupation with a uniform (ReconstructCareerOutfit), else the
                    // old one stays [verified, EA 1.69 IL]: logged, not judged.
                    if (c == OutfitCategories.Career && a != 0 && a != (int)sd.Age) { career += " " + i + "=" + (CASAgeGenderFlags)a; continue; }
                    ages.Add(a);
                    if (a != (int)sd.Age) odd += " " + c + " " + i + "=" + (a == 0 ? "unreadable" : ((CASAgeGenderFlags)a).ToString());
                }
            string line = "outfits " + who + ": " + sd.FullName + " age " + sd.Age + ", " + ages.Count + " outfit(s), outfit age "
                + (odd == "" && ages.Count > 0 ? sd.Age.ToString() : "differs:" + odd) + ", " + AgeUpCheckCore.OutfitVerdict((int)sd.Age, ages.ToArray());
            if (career != "") line = "career outfit kept by EA, not judged:" + career + "; " + line;
            ShortcutLog("ageupkeep: " + line);
            return line;
        }

        static string AuKeepArm(string who)
        {
            if (who != "fix" && who != "control") throw new InvalidOperationException("ageupabort keep arm: fix or control");
            AuKept k = new AuKept();
            sAuKept[who] = k;
            MethodInfo close = typeof(AgingManager).GetMethod("SimIsCloseToAging", kInstAll, null, new Type[] { typeof(AgingState), typeof(float) }, null);
            if (close == null) throw new InvalidOperationException("hollow repro: AgingManager.SimIsCloseToAging not found");
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                if (h == null || k.Sim != null) continue;
                foreach (SimDescription sd in h.SimDescriptions)
                {
                    if (sd == null || IsPlayerDesc(sd) || !sd.IsHuman || sd.IsDead || sd.CreatedSim != null || sd.GetOutfitCount(OutfitCategories.Everyday) == 0) continue;
                    if (sd.Age != CASAgeGenderFlags.YoungAdult && sd.Age != CASAgeGenderFlags.Teen && sd.Age != CASAgeGenderFlags.Child) continue;
                    AgingState s = sd.AgingState;
                    bool used = false;
                    foreach (AuKept o in sAuKept.Values) used |= o.Sim == sd;
                    if (used || s == null || sAuTask.GetValue(s) != null || (bool)sAuDeferred.GetValue(s) || AuArmed(s) || (bool)close.Invoke(AgingManager.Singleton, new object[] { s, 4f })) continue;
                    k.Sim = sd; k.Age = sd.Age;
                    break;
                }
            }
            if (k.Sim == null) { k.Done = true; return who + ": no candidate"; }
            AgingState st = k.Sim.AgingState;
            Simulator.AddObject(new LoopTask(delegate
            {
                int caught0 = PatchCounters()[2038];
                try
                {
                    ResourceKey key = k.Sim.GetOutfit(OutfitCategories.Everyday, 0).Key;
                    sAuDeferred.SetValue(st, true);
                    Simulator.AddObject(new LoopTask(delegate { sAuAbort.Invoke(st, null); }));
                    st.PreInstantiateSim(ref key);
                    int caught = PatchCounters()[2038] - caught0;
                    bool flag = (bool)sAuDeferred.GetValue(st);
                    if (caught != 1) k.Why = "hollow repro: the abort was not caught, caught +" + caught + ", age " + k.Age + " -> " + k.Sim.Age;
                    else if (flag || k.Sim.Age != k.Age) k.Why = "fix failed: age-up waiting " + flag + ", age " + k.Age + " -> " + k.Sim.Age;
                    else if (who == "control") sAuDeferred.SetValue(st, true);
                }
                catch (Exception e) { k.Why = "threw " + e.GetType().Name; sAuDeferred.SetValue(st, false); }
                finally
                {
                    k.Done = true;
                    ShortcutLog("ageupkeep: arm " + who + ": " + k.Sim.FullName + " id " + k.Sim.SimDescriptionId + " age " + k.Age + ", age-up waiting " + sAuDeferred.GetValue(st) + (k.Why == "" ? ", abort caught" : ", " + k.Why));
                }
            }));
            return who + ": " + k.Sim.FullName + " (" + k.Age + ") armed";
        }

    }
}
