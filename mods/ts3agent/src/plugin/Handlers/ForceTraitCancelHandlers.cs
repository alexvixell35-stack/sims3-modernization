using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12246 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // traitcancel opens EA's trait dialog and answers it itself; it chooses no trait.
    public static partial class Handlers
    {
        static void RegisterForceTraitCancel()
        {
            Dispatcher.Register("traitcancel_force", delegate (Args a) { return FtcRun(a, 0); });
            Dispatcher.Register("fundraiserhost_force", delegate (Args a) { return FtcRun(a, 1); });
        }

        static readonly string[] kFtcSwitch = { "traitcancel", "fundraiserhost" };
        static readonly int[] kFtcWould = { 115080, 115083 };
        const BindingFlags kFtcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FtcEnd(uint id);
        static int[] sFtcBase1937;
        static bool sFtcSet, sFtcBug, sFtcTrait;
        static Sim sFtcSim, sFtcGuest;
        static float sFtcLiking;
        static int sFtcTraits;
        static string sFtcWhat, sFtcWhy;

        static object FtcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtcUndo(); sFtcSet = true; FtcSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtcSet; FtcUndo(); return r; }
            if (!sFtcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115085) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtcBase1937 = (int[])c.Clone(); sFtcWhat = null; sFtcWhy = "the dialog task did not end"; if (part == 0) FtcDialog(); else FtcGuestLeaves(); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtcBase1937 == null) throw new McpException(sw + "_force: run op trigger before read");
            if (sFtcWhat == null) throw new McpException(sw + "_force: no result: " + sFtcWhy);
            int ws = kFtcWould[part];
            int would = c[ws] - sFtcBase1937[ws], fixd = c[ws + 1] - sFtcBase1937[ws + 1], err = c[ws + 2] - sFtcBase1937[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFtcBug ? "BROKEN" : fixd > 0 && would == 0 && !sFtcBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFtcWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtcSetup(int part, Dictionary<string, object> r)
        {
            Sim a = PlumbBob.SelectedActor;
            if (a == null || !a.IsHuman) throw new McpException("no active human Sim");
            sFtcSim = a;
            if (part == 0) { sFtcTraits = a.TraitManager.CountVisibleTraits(); r["traits"] = sFtcTraits; return; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == a || !s.IsHuman || s.IsSelectable || !s.SimDescription.TeenOrAbove || s.BuffManager == null || s.BuffManager.HasElement(BuffNames.AwesomeParty)) continue;
                Relationship rel = Relationship.Get(a, s, true);
                if (rel == null || rel.LTR.Liking > 60f) continue;  // room for the gain of the trait
                sFtcGuest = s; sFtcLiking = rel.LTR.Liking;
                break;
            }
            if (sFtcGuest == null) throw new McpException("no guest: no Sim in the world that the active Sim can still get to like better");
            if (!a.HasTrait(TraitNames.LegendaryHost)) { sFtcTrait = a.TraitManager.AddElement(TraitNames.LegendaryHost); }
            if (!a.HasTrait(TraitNames.LegendaryHost)) throw new McpException("the trait Legendary Host was not taken");
        }

        // EA's call of a birthday in one task, the cancel key in a second one. The second task runs while the dialog is open.
        static void FtcDialog()
        {
            FieldInfo open = typeof(TraitsPickerDialog).GetField("sDialog", kFtcAll);
            if (open.GetValue(null) != null) throw new McpException("a trait dialog is open already");
            SimDescription d = sFtcSim.SimDescription;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { AgingManager.ChooseTraits(d, AgingManager.GetValidTraits(d, true, true, true)); }));
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { FtcPress(open); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFtcWhy = e.GetType().Name + ": " + e.Message; }
            }));
        }

        static void FtcPress(FieldInfo open)
        {
            TraitsPickerDialog d = null;
            for (int i = 0; i < 300 && (d == null || d.ModalDialogWindow == null || UIManager.GetModalWindow() != d.ModalDialogWindow); i++) { Simulator.Sleep(0u); d = open.GetValue(null) as TraitsPickerDialog; }
            if (d == null) { sFtcWhy = "EA's trait dialog did not open"; return; }
            WindowBase own = d.ModalDialogWindow;
            FtcEnd end = (FtcEnd)Delegate.CreateDelegate(typeof(FtcEnd), d, typeof(ModalDialog).GetMethod("EndDialog", kFtcAll));  // bind-ok: what the cancel key calls
            end(d.CancelID);
            bool closed = d.ModalDialogWindow == null, asked = false;
            if (!closed)
            {
                WindowBase q = null;
                for (int i = 0; i < 300 && !asked; i++) { Simulator.Sleep(0u); q = UIManager.GetModalWindow(); asked = q != null && q != own; }
                if (!asked) { sFtcWhy = "the dialog stayed open, but no question came"; end(2u); return; }
                Dictionary<string, object> press = Util.Obj();
                press["button"] = "#3";  // the button "Continue" of EA's question
                RespondDialog(new Args(press));
                for (int i = 0; i < 300 && d.ModalDialogWindow != null; i++) Simulator.Sleep(0u);
                if (d.ModalDialogWindow != null) { sFtcWhy = "Continue did not close the trait dialog"; return; }
            }
            int now = sFtcSim.TraitManager.CountVisibleTraits();
            sFtcBug = closed;
            sFtcWhat = "the cancel key in the trait dialog: closed at once " + closed + ", EA's question asked " + asked + ", traits before " + sFtcTraits + " and after Continue " + now;
        }

        static void FtcGuestLeaves()
        {
            CampaignFundraiser party = new CampaignFundraiser();  // not started: no invitations, no guests, no alarms
            party.Host = sFtcSim;
            party.OnSimGoingHome(sFtcGuest);
            bool buff = sFtcGuest.BuffManager.HasElement(BuffNames.AwesomeParty);
            float gain = Relationship.Get(sFtcSim, sFtcGuest, true).LTR.Liking - sFtcLiking;
            if (buff != gain > 0f) { sFtcWhy = "only one half worked: moodlet " + buff + ", liking " + gain; return; }
            sFtcBug = !buff;
            sFtcWhat = "a guest leaves the fundraiser of a Legendary Host: moodlet Awesome Party " + buff + ", likes the host more " + (gain > 0f);
        }

        static void FtcUndo()
        {
            if (sFtcGuest != null && !sFtcGuest.HasBeenDestroyed)
            {
                sFtcGuest.BuffManager.RemoveElement(BuffNames.AwesomeParty);
                Relationship.Get(sFtcSim, sFtcGuest, true).LTR.SetLiking(sFtcLiking);
            }
            if (sFtcTrait && sFtcSim != null) sFtcSim.TraitManager.RemoveElement(TraitNames.LegendaryHost);
            sFtcSim = null; sFtcGuest = null; sFtcTrait = false; sFtcWhat = null; sFtcBug = false; sFtcSet = false; sFtcBase1937 = null;
        }
    }
}
