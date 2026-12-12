using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Diagnostic (log only): who sends kSimInstantiated, and for which Sims. reflect_call Ts3Fixes.Fixes.SimInstWho "on" |
    // "top" | "off". "on" adds one Keep listener (once) and resets the tallies; each event adds its Sim (repeats per Sim)
    // and the first stack frame outside the event system (the sender). Changes no game state.
    // shortcut: the sender is read from a stack trace per event, slow but only while on; fine for a 10 min diagnostic.
    public static partial class Fixes
    {
        static bool sSiwOn, sSiwAdded;
        static readonly Dictionary<ulong, int> sSiwSims = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, string> sSiwNames = new Dictionary<ulong, string>();
        static readonly Dictionary<string, int> sSiwFrom = new Dictionary<string, int>();
        static int sSiwEvents, sSiwErrors;
        static readonly Dictionary<string, Dictionary<ulong, bool>> sSiwFromSims = new Dictionary<string, Dictionary<ulong, bool>>();
        static float sSiwStartH;

        public static string SimInstWho(string mode)
        {
            if (mode == "on")
            {
                sSiwSims.Clear(); sSiwNames.Clear(); sSiwFrom.Clear(); sSiwFromSims.Clear(); sSiwEvents = 0; sSiwErrors = 0; sSiwOn = true;
                sSiwStartH = Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Hours);
                if (!sSiwAdded) { EventTracker.AddListener(EventTypeId.kSimInstantiated, SiwListener); sSiwAdded = true; }
                return "siminstwho: on";
            }
            if (mode == "off") { sSiwOn = false; return "siminstwho: off"; }
            List<KeyValuePair<ulong, int>> l = new List<KeyValuePair<ulong, int>>(sSiwSims);
            l.Sort(delegate(KeyValuePair<ulong, int> x, KeyValuePair<ulong, int> y) { return y.Value.CompareTo(x.Value); });
            int once = 0;
            foreach (KeyValuePair<ulong, int> kv in l) if (kv.Value == 1) once++;
            StringBuilder b = new StringBuilder("siminstwho: game hours ").Append((Sims3.Gameplay.Utilities.SimClock.ElapsedTime(Sims3.Gameplay.Utilities.TimeUnit.Hours) - sSiwStartH).ToString("0.0")).Append(", events ").Append(sSiwEvents).Append(", Sims ").Append(l.Count)
                .Append(" (once ").Append(once).Append("), errors ").Append(sSiwErrors).Append(" | top Sims:");
            for (int i = 0; i < l.Count && i < 12; i++) b.Append(' ').Append(sSiwNames[l[i].Key]).Append(" x").Append(l[i].Value).Append(';');
            List<KeyValuePair<string, int>> f = new List<KeyValuePair<string, int>>(sSiwFrom);
            f.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return y.Value.CompareTo(x.Value); });
            b.Append(" | senders:");
            for (int i = 0; i < f.Count && i < 10; i++)
            {
                Dictionary<ulong, bool> ds;
                b.Append(' ').Append(f[i].Key).Append(" x").Append(f[i].Value)
                    .Append(" (Sims ").Append(sSiwFromSims.TryGetValue(f[i].Key, out ds) ? ds.Count : 0).Append(");");
            }
            return b.ToString();
        }

        static ListenerAction SiwListener(Event e)
        {
            if (!sSiwOn) return ListenerAction.Keep;
            try
            {
                sSiwEvents++;
                Sims3.Gameplay.CAS.SimDescription sd = e is SimDescriptionEvent ? ((SimDescriptionEvent)e).SimDescription : null;
                Sim s = e.TargetObject as Sim ?? e.Actor as Sim;  // EA: SendEvent(kSimInstantiated, null, sim)
                if (sd == null && s != null) sd = s.SimDescription;
                if (s == null && sd != null) s = sd.CreatedSim;
                ulong id = sd != null ? sd.SimDescriptionId : 0;
                int n;
                sSiwSims.TryGetValue(id, out n);
                sSiwSims[id] = n + 1;
                if (n == 0)
                    sSiwNames[id] = sd == null ? "(no Sim)" : sd.FullName + " (" + sd.Age
                        + (sd.Household == null ? ", no household" : sd.Household == Sims3.Gameplay.CAS.Household.ActiveHousehold ? ", active" : sd.Household.IsServiceNpcHousehold ? ", service" : "")
                        + (s != null && s.Service != null ? ", " + s.Service.ServiceType : "")
                        + (sd.AssignedRole != null ? ", role " + sd.AssignedRole.Type : "") + ")";
                string from = "";
                int got = 0;
                string[] lines = new System.Diagnostics.StackTrace(1, false).ToString().Split('\n');
                foreach (string ln in lines)
                {
                    string t = ln.Trim();
                    if (t.Length == 0 || t.IndexOf("EventSystem") >= 0 || t.IndexOf("Ts3Fixes") >= 0 || (got == 0 && t.IndexOf("SimDescription.Inst") >= 0)) continue;
                    if (t.StartsWith("at ")) t = t.Substring(3);
                    from += (got > 0 ? " < " : "") + (t.Length > 90 ? t.Substring(0, 90) : t);
                    if (++got == 3) break;
                }
                if (from.Length == 0) from = "?";
                int m;
                sSiwFrom.TryGetValue(from, out m);
                sSiwFrom[from] = m + 1;
                Dictionary<ulong, bool> fs;
                if (!sSiwFromSims.TryGetValue(from, out fs)) sSiwFromSims[from] = fs = new Dictionary<ulong, bool>();
                fs[id] = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { sSiwErrors++; }
            return ListenerAction.Keep;
        }
    }
}
