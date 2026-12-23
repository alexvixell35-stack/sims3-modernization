using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // loadleftovers (docs/12289, default ON): no alarm number of ours outlives the world it was issued in.
    //
    // Alarm numbers are counted per world. A starter of ours that removes "its" alarm at the next world load, with the number from the
    // world before, ends whatever alarm has that number there. alarmquitremove (AlarmQuit.cs, docs/909 §7) handles this from a list of
    // names; a file that is not in the list is missed. Here the fields are found by their type instead: every static of this assembly
    // that is an AlarmHandle, or an array, list or table of them. At world quit each alarm is removed from the manager that is still the
    // old world's, and the number is forgotten. Removing first matters: the game may carry alarms without an owner into the next world
    // (docs/909 §7, not proven), where a forgotten one would run beside the new one.
    // All alarms behind these fields are NeverPersisted: the save does not know them, before or after the quit.
    // Not covered: numbers inside objects of our own (a class, a struct, a pair in a table).
    // Counters: [116283] numbers a quit would leave behind (switch off, forced check only), [116284] forgotten, [116285] errors,
    // [116286] world quits handled.
    public static partial class Fixes
    {
        const int kLloWould = 116283, kLloDone = 116284, kLloErrors = 116285, kLloQuits = 116286;

        static List<FieldInfo> sLloFields;  // found at the first quit

        // The first world-quit handler Instantiator adds: a later one that only forgets would leave the alarm itself behind.
        public static void LoadLeftoversWorldQuit()
        {
            if (!ShortcutOn("loadleftovers")) return;
            int n = LloSweep(true, null);
            PatchCounters()[kLloQuits]++;
            DiagLine("loadleftovers: world quit: " + n + " alarm numbers forgotten, " + sLloFields.Count + " fields");
        }

        static List<FieldInfo> LloFields()
        {
            if (sLloFields != null) return sLloFields;
            List<FieldInfo> found = new List<FieldInfo>();
            Type[] types;
            try { types = typeof(Fixes).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; PatchCounters()[kLloErrors]++; }
            foreach (Type t in types)
            {
                if (t == null || t.IsEnum || t.IsInterface || t.ContainsGenericParameters) continue;
                try
                {
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (LloHolds(f)) found.Add(f);
                }
                catch (Exception) { PatchCounters()[kLloErrors]++; }
            }
            return sLloFields = found;
        }

        // A readonly table is emptied like any other; a readonly single handle is a constant.
        static bool LloHolds(FieldInfo f)
        {
            Type t = f.FieldType;
            if (t == typeof(AlarmHandle)) return !f.IsInitOnly && !f.IsLiteral;
            if (t == typeof(AlarmHandle[]) || t == typeof(List<AlarmHandle>)) return true;
            return t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Dictionary<,>) && t.GetGenericArguments()[1] == typeof(AlarmHandle);
        }

        // on: remove and forget; off: count only. only: one field (forced check), null = all. Returns the numbers held.
        static int LloSweep(bool on, string only)
        {
            int[] c = PatchCounters();
            AlarmManager am = AlarmManager.Global;
            int n = 0;
            foreach (FieldInfo f in LloFields())
            {
                if (only != null && f.Name != only) continue;
                try
                {
                    object v = f.GetValue(null);
                    if (v == null) continue;
                    IDictionary table = v as IDictionary;
                    IEnumerable many = table != null ? table.Values : v as IEnumerable;
                    if (many == null) many = new object[] { v };
                    foreach (object o in many)
                    {
                        AlarmHandle h = (AlarmHandle)o;
                        if (h == AlarmHandle.kInvalidHandle) continue;
                        n++;
                        if (on && am != null) am.RemoveAlarm(h);  // no manager left: the alarm went with it
                    }
                    if (!on) continue;
                    AlarmHandle[] row = v as AlarmHandle[];
                    if (table != null) table.Clear();
                    else if (row != null) for (int i = 0; i < row.Length; i++) row[i] = AlarmHandle.kInvalidHandle;
                    else if (v is AlarmHandle) f.SetValue(null, AlarmHandle.kInvalidHandle);
                    else ((IList)v).Clear();
                }
                catch (Exception) { c[kLloErrors]++; }
            }
            c[on ? kLloDone : kLloWould] += n;
            return n;
        }

        // Repro loadleftovers-force. run: the search finds the fields (nothing is changed). force: the quit step for one starter
        // (MoveHang) and one table, then "the next world": an alarm of somebody else that has the starter's old number, and the starter's
        // world load. Off: that alarm is gone. On: it lives. result: the counter line, also in ts3native.log.
        public static object LoadleftoversCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("loadleftovers");
            string sw = " (switch " + (on ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = "loadleftovers result" + sw + "would 116283=" + c[kLloWould] + ", fixed 116284=" + c[kLloDone] + ", errors 116285=" + c[kLloErrors];
                DiagLine(line);
                return line;
            }
            AlarmManager am = AlarmManager.Global;
            if (am == null) return "loadleftovers" + sw + "setup: no world";
            if (what == "run")
            {
                int one = 0, many = 0;
                bool hang = false, table = false;
                foreach (FieldInfo f in LloFields())
                {
                    if (f.FieldType == typeof(AlarmHandle)) one++; else many++;
                    hang |= f.Name == "sMvhAlarm";
                    table |= f.Name == "sSfwAlarms";
                }
                return "loadleftovers check" + sw + "single " + one + ", tables " + many + ", errors " + c[kLloErrors] + "; verdict: " + (hang && table && c[kLloErrors] == 0 ? on ? "FIXED" : "BROKEN" : "UNEXPECTED");
            }
            if (what != "force") return "loadleftovers <run|force|result>";
            const ulong nobody = ulong.MaxValue;  // no Sim has this id
            if (sMvhAlarm == AlarmHandle.kInvalidHandle) return "loadleftovers force" + sw + "setup: the starter's alarm does not run";
            if (sSfwAlarms.Count > 0) return "loadleftovers force" + sw + "setup: the service walk table is in use, try again";
            AlarmHandle old = sMvhAlarm, row = am.AddAlarm(5f, TimeUnit.Hours, delegate { }, "ts3fixes loadleftovers check", AlarmType.NeverPersisted, null);
            sSfwAlarms[nobody] = row;
            LloSweep(on, "sMvhAlarm");
            LloSweep(on, "sSfwAlarms");
            bool kept = sMvhAlarm == old, rowKept = sSfwAlarms.ContainsKey(nobody), rowRuns = am.GetTimeLeft(row, TimeUnit.Minutes) > 0f;
            sSfwAlarms.Remove(nobody);
            am.RemoveAlarm(row);
            // The next world gives the old number to somebody else.
            AlarmHandle other = am.AddAlarm(5f, TimeUnit.Hours, delegate { }, "ts3fixes loadleftovers check", AlarmType.NeverPersisted, null);
            if (kept) { am.RemoveAlarm(old); sMvhAlarm = other; }
            MoveHangWorldLoad();  // the real starter; its own alarm runs again afterwards
            bool lives = am.GetTimeLeft(other, TimeUnit.Minutes) > 0f;
            am.RemoveAlarm(other);
            bool runs = am.GetTimeLeft(sMvhAlarm, TimeUnit.Minutes) > 0f;
            string v = !runs ? "UNEXPECTED" : !kept && !rowKept && !rowRuns && lives ? "FIXED" : kept && rowKept && rowRuns && !lives ? "BROKEN" : "UNEXPECTED";
            string r = "loadleftovers force" + sw + "old number kept " + kept + ", in the table " + rowKept + ", its alarm runs on " + rowRuns
                + "; the other alarm with the old number lives " + lives + "; our own runs again " + runs + "; verdict: " + v;
            DiagLine(r);
            return r;
        }
    }
}
