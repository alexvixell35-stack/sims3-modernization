using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repro emigratekin-force (docs/12397). SIMULATED: EA's own method is called on test houses.
    //   {op: "trigger"} builds, calls and undoes in one command; {op: "read"} the verdict line; {op: "undo"} test Sims gone.
    // Makes test Sims named "Made Emf"; run them on a save that is not kept.
    public static partial class Handlers
    {
        static void RegisterForceEmigrateTown()
        {
            Dispatcher.Register("emigratekin_force", ForceEmigrateKin);
        }

        static object ForceEmigrateKin(Args a) { RequireLive(); return EmgtRun(a, "emigratekin", 119521, EmgtKin); }

        const BindingFlags kEmgtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sEmfSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sEmfLines = new Dictionary<string, string>();
        static string sEmfStep;
        static Genealogy sEmfParent, sEmfChild;  // the test child in a played Sim's family tree, until undone

        // The text of a trigger: what happened, whether the control held, and the verdict.
        delegate string EmgtBody(out bool control, out bool good, out bool bad);

        static object EmgtRun(Args a, string name, int wouldAt, EmgtBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { EmgtUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sEmfLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            sEmfLines.Remove(name);  // a trigger that throws leaves no old verdict
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119530) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[wouldAt], f0 = c[wouldAt + 1], e0 = c[wouldAt + 2];
            bool control, good, bad, on = EmgtSwitch(name);
            string text;
            sEmfStep = "set-up";
            try { text = body(out control, out good, out bad); }
            catch (NullReferenceException) { throw new McpException("setup: null in the step " + sEmfStep); }
            finally { EmgtUndo(); }
            int would = c[wouldAt] - w0, done = c[wouldAt + 1] - f0, errors = c[wouldAt + 2] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sEmfLines[name] = line;
            res["line"] = line;
            return res;
        }

        static bool EmgtSwitch(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ShortcutOn", kEmgtAll);
                if (m != null) return (bool)m.Invoke(null, new object[] { name });
            }
            throw new McpException("setup: Ts3Fixes.Fixes.ShortcutOn not found");
        }

        // Test Sims, their travel records and the test child's place in the played family tree: all gone.
        static void EmgtUndo()
        {
            if (sEmfChild != null)
            {
                try { sEmfParent.RemoveDirectRelation(sEmfChild); } catch (Exception) { }
                sEmfParent = sEmfChild = null;
            }
            foreach (SimDescription d in sEmfSims)
            {
                ulong id = d.SimDescriptionId;
                if (d.IsValidDescription)
                {
                    try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                    try { d.Dispose(); } catch (Exception) { }
                }
                try { MiniSimDescription.RemoveMSD(id); } catch (Exception) { }
            }
            sEmfSims.Clear();
        }

        static Household EmgtHouse() { Household h = Household.Create(); h.Name = "Emf"; return h; }

        // The game goes on while it makes a Sim, and in that time an earlier test Sim can be disposed (r44-new01: EA's SetPartner got
        // no relationship for the couple). So all of them are made first, and the houses follow without a wait.
        static SimDescription[] EmgtMakeAll(params bool[] male)
        {
            for (int round = 0; round < 3; round++)
            {
                SimDescription[] all = new SimDescription[male.Length];
                for (int i = 0; i < male.Length; i++) all[i] = EmgtMake(male[i]);
                if (Array.TrueForAll(all, delegate (SimDescription d) { return d.IsValidDescription && d.Genealogy != null; })) return all;
                EmgtUndo();
            }
            throw new McpException("setup: the game disposed a test Sim three times while the others were made");
        }

        static SimDescription EmgtMake(bool male)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = CASAgeGenderFlags.Adult; s.Gender = male ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sEmfSims.Count; s.FamilyName = "Emf";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sEmfSims.Add(d);
            return d;
        }

        // EA's Emigrate Household action for this house instead of the one it drew.
        static StoryAction EmgtAction(Household h)
        {
            StoryAction a = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams("Emigrate Household"));
            FieldInfo house = a == null ? null : a.GetType().GetField("mHouseholdId", kEmgtAll);
            if (house == null) throw new McpException("setup: this world has no story action Emigrate Household");
            house.SetValue(a, h.HouseholdId);
            return a;
        }

        static string EmgtKin(out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            SimDescription parent = null;
            if (player != null && player.Household != null)
                foreach (SimDescription d in player.Household.SimDescriptions) if (d.IsHuman && d.Genealogy != null) { parent = d; break; }
            if (parent == null) throw new McpException("setup: no human in the played family");
            SimDescription[] all = EmgtMakeAll(false, true);
            SimDescription child = all[0];
            Household kin = EmgtHouse(), strangers = EmgtHouse();
            kin.Add(child); strangers.Add(all[1]);
            StoryAction ofKin = EmgtAction(kin), ofStrangers = EmgtAction(strangers);
            float factor = (float)ofKin.GetType().GetField("kMultiplierForEmigratingKnownHousehold", kEmgtAll).GetValue(null);
            if (factor <= 0f || factor >= 0.99f) throw new McpException("setup: the factor for known households is " + factor + " in this game");
            // the lists directly: AddChild would send the played Sim a birth event
            sEmfParent = parent.Genealogy; sEmfChild = child.Genealogy;
            sEmfChild.RemoveDirectRelation(sEmfParent);  // nothing to remove yet: clears EA's cached lists of both
            sEmfChild.Parents.Add(sEmfParent);
            sEmfParent.Children.Add(sEmfChild);
            if (!sEmfParent.IsBloodRelated(sEmfChild)) throw new McpException("setup: the test child does not count as a relative");
            float weight = ofKin.Multiplier(), other = ofStrangers.Multiplier();
            control = Math.Abs(other - 1f) < 0.001f;
            good = Math.Abs(weight - factor) < 0.001f;
            bad = Math.Abs(weight - 1f) < 0.001f;
            return "weight of the relatives " + weight + ", EA's factor for known households " + factor + "; weight of strangers " + other;
        }
    }
}
