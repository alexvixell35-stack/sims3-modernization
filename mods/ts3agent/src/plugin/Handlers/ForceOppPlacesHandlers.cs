using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12570. Each op is one step.
    // oppplaces_force: EA's own target choice (OpportunityManager.SetupHelper), 60 times on a copy of an opportunity that is never given.
    //   run = the places of EP9_GameDeveloperCareer_PromotingNewGame, control = one place (the hospital) and "Restaurant,Bistro".
    // Lines: "oppplaces force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "oppplaces control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFopSlot = 120597, kFopTimes = 60;
        delegate bool FopSetup(Opportunity toAdd, OpportunityTargetTypes setupType, string setupData, bool isSource, ref object setupCustomObject);  // OpportunityManager.SetupHelper

        static void RegisterForceOppPlaces()
        {
            Dispatcher.Register("oppplaces_force", ForceOppplaces);
        }

        static object ForceOppplaces(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFopSlot + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.OpportunityManager == null) throw new McpException("setup: no Sim is selected");
            Opportunity stat = OpportunityManager.GetStaticOpportunity(OpportunityNames.EP9_GameDeveloperCareer_PromotingNewGame);
            if (stat == null) throw new McpException("setup: the opportunity is not there (University Life needed)");
            MethodInfo m = typeof(OpportunityManager).GetMethod("SetupHelper", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new McpException("setup: SetupHelper not found");
            FopSetup ask = (FopSetup)Delegate.CreateDelegate(typeof(FopSetup), sim.OpportunityManager, m);  // bind-ok: typed delegate on the hooked method
            Opportunity copy = stat.Clone();
            copy.Actor = sim;
            bool control = op == "control", on = ModOn("oppplaces") == true;
            int would = c[kFopSlot], fix = c[kFopSlot + 1], err = c[kFopSlot + 2], none, noBistro;
            string line, tail;
            bool bug = false, right;
            if (!control)
            {
                List<string> kinds = FopKinds(ask, copy, stat.SharedData.mTargetData, out none);
                bug = kinds.Count == 1;
                right = kinds.Count > 2 && none == 0;
                tail = kinds.Count + " kinds of place in " + kFopTimes + " choices, no place " + none;
            }
            else
            {
                List<string> one = FopKinds(ask, copy, "Hospital", out none), rest = FopKinds(ask, copy, "Restaurant,Bistro", out noBistro);
                right = one.Count == 1 && one[0] == "Hospital" && none == 0 && (rest.Count == 0 || rest.Count == 1 && rest[0] == "Bistro");
                tail = "one place named: " + one.Count + " kind, a bistro named: " + (rest.Count == 0 ? "none in town" : rest.Count + " kind");
            }
            would = c[kFopSlot] - would; fix = c[kFopSlot + 1] - fix; err = c[kFopSlot + 2] - err;
            tail += "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            if (control) line = "oppplaces control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else line = "oppplaces force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == kFopTimes && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == kFopTimes ? "FIXED" : "NOBUG");
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            return r;
        }

        // The class names of the chosen buildings.
        static List<string> FopKinds(FopSetup ask, Opportunity copy, string data, out int none)
        {
            List<string> kinds = new List<string>();
            none = 0;
            for (int i = 0; i < kFopTimes; i++)
            {
                object custom = null;
                copy.TargetObject = null;
                ask(copy, OpportunityTargetTypes.RabbitHole, data, false, ref custom);
                RabbitHole rh = copy.TargetObject as RabbitHole;
                if (rh == null) { none++; continue; }
                string k = rh.GetType().Name;
                if (!kinds.Contains(k)) kinds.Add(k);
            }
            return kinds;
        }
    }
}
