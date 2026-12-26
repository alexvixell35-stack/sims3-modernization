using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repro for ts3fixes lettermailnull (docs/2529, repro lettermailnull-force). EA's LoveLetter.CreateLetterAndPlaceInMailbox
    // makes the letter, then calls receiver.LotHome.FindMailbox().AddMail(...) with no null check, so a receiver with no home
    // throws NullReferenceException; KrakenInsuranceLetter (EP10) has the same line. setup picks a human NPC with no home lot (an instantiated one, else it instantiates one of
    // a homeless household, e.g. a service Sim, and cleanup takes it out again); trigger calls both EA methods for it, as
    // AttractionNPCBehaviorController.AttractionLoveLetterAlarm and KrakenManager.KrakenHelper.DoKrakenAttack do; read reports whether it threw and the counter deltas.
    // NPCs only: the fix applies to any receiver, and a homeless household Sim cannot be made without changing the save.
    public static partial class Handlers
    {
        static void RegisterForceLetterMailNull() { Dispatcher.Register("lettermailnull_force", ForceLetterMailNull); }

        static readonly int[] kLmnfSlots = { 14130, 13360, 13362, 14131, 13361 };
        static readonly string[] kLmnfNames = { "would 14130", "fixed 13360", "errors 13362", "kraken would 14131", "kraken fixed 13361" };
        static int[] sLmnfBase;
        static Sim sLmnfSim;
        static bool sLmnfMade;
        static string sLmnfOutcome;

        static int[] LmnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14131) throw new McpException("lettermailnull_force: ts3fixes counters missing or too short (old ts3fixes package?)");
            return c;
        }

        // lettermailnull_force {op: "setup" | "trigger" | "read" | "cleanup"}
        static object ForceLetterMailNull(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            bool? on = ModOn("lettermailnull");
            string arm = on == true ? "on" : "off";
            if (op == "setup")
            {
                int[] c = LmnfCounters();
                sLmnfBase = new int[kLmnfSlots.Length];
                for (int i = 0; i < kLmnfSlots.Length; i++) sLmnfBase[i] = c[kLmnfSlots[i]];
                sLmnfOutcome = null;
                if (sLmnfSim == null || sLmnfSim.HasBeenDestroyed || sLmnfSim.LotHome != null) { sLmnfSim = LmnfPick(); }
                if (sLmnfSim == null) throw new McpException("lettermailnull_force: setup: no human NPC without a home lot, instantiated or instantiable");
                r["receiver"] = sLmnfSim.FullName;
                r["instantiated_by_us"] = sLmnfMade;
                return r;
            }
            if (op == "trigger")
            {
                if (sLmnfSim == null || sLmnfBase == null) throw new McpException("lettermailnull_force: trigger before setup");
                if (sLmnfSim.LotHome != null) throw new McpException("lettermailnull_force: trigger: " + sLmnfSim.FullName + " has a home lot now");
                Sim me = Util.ActiveSim();
                ulong target = me != null ? me.SimDescription.SimDescriptionId : sLmnfSim.SimDescription.SimDescriptionId;
                List<IGameObject> before = LmnfLetters();
                string love, kraken;
                try { LoveLetter.CreateLetterAndPlaceInMailbox(sLmnfSim, target, false); love = "returned"; }
                catch (Exception e) { love = "threw " + e.GetType().Name; }
                try { KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox(sLmnfSim, 1000); kraken = "returned"; }
                catch (Exception e) { kraken = "threw " + e.GetType().Name; }
                sLmnfOutcome = "love " + love + ", kraken " + kraken;
                // the off arm's letters are made before EA throws: take any new one away again
                int removed = 0;
                foreach (IGameObject l in LmnfLetters())
                    if (!before.Contains(l)) { try { l.Destroy(); removed++; } catch (Exception) { } }
                r["outcome"] = sLmnfOutcome;
                r["stray_letters_removed"] = removed;
                return r;
            }
            if (op == "cleanup")
            {
                if (sLmnfMade && sLmnfSim != null && !sLmnfSim.HasBeenDestroyed) { sLmnfSim.Destroy(); r["removed"] = true; }
                sLmnfSim = null; sLmnfMade = false;
                return r;
            }
            if (op != "read") throw new McpException("lettermailnull_force: op setup|trigger|read|cleanup");
            if (sLmnfBase == null || sLmnfOutcome == null) throw new McpException("lettermailnull_force: read before setup and trigger");
            int[] now = LmnfCounters();
            List<string> deltas = new List<string>();
            int[] d = new int[kLmnfSlots.Length];
            for (int i = 0; i < kLmnfSlots.Length; i++) { d[i] = now[kLmnfSlots[i]] - sLmnfBase[i]; deltas.Add(kLmnfNames[i] + " +" + d[i]); }
            bool threw = sLmnfOutcome.StartsWith("love threw NullReferenceException");
            string verdict = threw ? "BROKEN" : sLmnfOutcome.StartsWith("love returned") && d[1] > 0 ? "FIXED" : "NOBUG";
            string line = "lettermailnull force (switch " + arm + "): receiver " + sLmnfSim.FullName + " has no home lot; CreateLetterAndPlaceInMailbox: "
                + sLmnfOutcome + "; verdict: " + verdict + "; " + string.Join(", ", deltas.ToArray());
            r["line"] = line;
            r["verdict"] = verdict;
            return r;
        }

        // love and kraken letters out of the world (the off arm's letter is made before EA throws)
        static List<IGameObject> LmnfLetters()
        {
            List<IGameObject> l = new List<IGameObject>();
            foreach (LoveLetter o in Sims3.Gameplay.Queries.GetObjects<LoveLetter>()) if (o != null && !o.InWorld) l.Add(o);
            foreach (KrakenInsuranceLetter o in Sims3.Gameplay.Queries.GetObjects<KrakenInsuranceLetter>()) if (o != null && !o.InWorld) l.Add(o);
            return l;
        }

        // a human, non-household NPC with no home lot: an instantiated one first, else one instantiated next to the selected Sim
        static Sim LmnfPick()
        {
            sLmnfMade = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.LotHome != null || s.SimDescription == null) continue;
                if (s.Household != null && s.Household.IsActive) continue;
                return s;
            }
            Sim me = Util.ActiveSim();
            if (me == null) return null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsActive || h.LotHome != null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (d == null || d.CreatedSim != null || !d.IsHuman || !d.YoungAdultOrAbove) continue;
                    Sim s = d.Instantiate(me.Position);
                    if (s != null && s.LotHome == null) { sLmnfMade = true; return s; }
                }
            }
            return null;
        }
    }
}
