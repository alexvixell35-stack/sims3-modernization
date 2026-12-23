using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12247 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // All moodlets go to three Sims made for the test, who are disposed of again.
    public static partial class Handlers
    {
        static void RegisterForceMoodlets3()
        {
            Dispatcher.Register("mosquitocount_force", delegate (Args a) { return Fm3Run(a, 0); });
            Dispatcher.Register("kelpplague_force", delegate (Args a) { return Fm3Run(a, 1); });
            Dispatcher.Register("plaguehoneychili_force", delegate (Args a) { return Fm3Run(a, 2); });
            Dispatcher.Register("plagueonecure_force", delegate (Args a) { return Fm3Run(a, 3); });
        }

        static readonly string[] kFm3Switch = { "mosquitocount", "kelpplague", "plaguehoneychili", "plagueonecure" };
        static readonly int[] kFm3Would = { 115110, 115113, 115116, 115119 };
        static readonly FieldInfo sFm3Times = typeof(BuffMosquitoBite).GetField("mTimesBitten", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly SimDescription[] sFm3Sims = new SimDescription[3];
        static int[] sFm3Base;
        static bool sFm3Set, sFm3Bug;
        static string sFm3What;
        static Buff sFm3Low;      // EA's one object for the lightest mosquito moodlet, and its count before the test
        static int sFm3LowTimes;

        static BuffManager Fm3Moods(int i)
        {
            Sim s = sFm3Sims[i] == null ? null : sFm3Sims[i].CreatedSim;
            if (s == null || s.BuffManager == null) throw new McpException("a test Sim is gone");
            return s.BuffManager;
        }

        static void Fm3Add(int i, BuffNames n)
        {
            if (n == BuffNames.LifeIsSweet) Fm3Moods(i).AddElement(n, 10, Origin.FromDrinkingHoney);  // the mood value of plain honey
            else Fm3Moods(i).AddElement(n, n == BuffNames.Spicy || n == BuffNames.TooSpicy ? Origin.FromEatingGhostChili : Origin.FromPestilenceCurse);
            if ((n == BuffNames.PestilencePlague || n == BuffNames.SickAndTired) && !Fm3Moods(i).HasElement(n)) throw new McpException("setup: the game refused " + n + " (Supernatural not installed?)");
        }

        static void Fm3Bite(int i, int times)
        {
            BuffManager bm = Fm3Moods(i);
            for (; times > 0; times--)  // the same question as in EA's mosquito interaction
                bm.AddElement(bm.HasElement(BuffNames.MosquitoBiteHigh) ? BuffNames.MosquitoBiteHigh : bm.HasElement(BuffNames.MosquitoBiteMid) ? BuffNames.MosquitoBiteMid : BuffNames.MosquitoBiteLow, Origin.FromEP10MosquitoBite);
        }

        static string Fm3Stage(int i)
        {
            BuffManager bm = Fm3Moods(i);
            return bm.HasElement(BuffNames.MosquitoBiteHigh) ? "high" : bm.HasElement(BuffNames.MosquitoBiteMid) ? "mid" : bm.HasElement(BuffNames.MosquitoBiteLow) ? "low" : "none";
        }

        static string Fm3Ill(int i)
        {
            BuffManager bm = Fm3Moods(i);
            return bm.HasElement(BuffNames.PestilencePlague) ? "plague" : bm.HasElement(BuffNames.SickAndTired) ? "sick" : bm.HasElement(BuffNames.Immunity) ? "immune" : "none";
        }

        static void Fm3Want(string what, string got, string want) { if (got != want) throw new McpException("control failed: " + what + ": " + got + ", should be " + want); }

        static object Fm3Run(Args a, int part)
        {
            RequireLive();
            string sw = kFm3Switch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { Fm3Undo(); sFm3Set = true; Fm3Setup(); return r; }
            if (op == "undo") { r["undone"] = sFm3Set; Fm3Undo(); return r; }
            if (!sFm3Set) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115121) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFm3What = null; sFm3Base = (int[])c.Clone(); Fm3Trigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFm3Base == null || sFm3What == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFm3Would[part];
            int would = c[ws] - sFm3Base[ws], fixd = c[ws + 1] - sFm3Base[ws + 1], err = c[ws + 2] - sFm3Base[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFm3Bug ? "BROKEN" : fixd > 0 && would == 0 && !sFm3Bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFm3What + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void Fm3Setup()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) throw new McpException("no active Sim with a home");
            for (int i = 0; i < 3; i++)
            {
                SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                if (d == null) throw new McpException("no Sim was made");
                sFm3Sims[i] = d;
                Household.NpcHousehold.Add(d);
                if (d.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(a.LotHome)) == null) throw new McpException("a test Sim was not placed");
            }
        }

        static void Fm3Trigger(int part)
        {
            switch (kFm3Switch[part])
            {
                case "mosquitocount":
                {
                    Fm3Bite(0, 1);
                    BuffInstance low = Fm3Moods(0).GetElement(BuffNames.MosquitoBiteLow);
                    if (low == null) throw new McpException("setup: the game refused the mosquito moodlet (Island Paradise not installed?)");
                    if (sFm3Low == null) { sFm3Low = low.mBuff; sFm3LowTimes = (int)sFm3Times.GetValue(low.mBuff); }
                    sFm3Times.SetValue(low.mBuff, 1);  // as after the start of the game, whatever the save has seen
                    Fm3Bite(0, 5);
                    Fm3Want("the first Sim after six bites", Fm3Stage(0), "mid");
                    Fm3Bite(1, 2);
                    string second = Fm3Stage(1);
                    sFm3Bug = second != "low";
                    if (!sFm3Bug) { Fm3Bite(1, 4); Fm3Want("the second Sim after six bites", Fm3Stage(1), "mid"); }
                    sFm3What = "one Sim is bitten six times, then another one twice: the second Sim's moodlet " + second;
                    break;
                }
                case "kelpplague":
                {
                    Fm3Add(0, BuffNames.SickAndTired);
                    Fm3Moods(0).RemoveNegativeBuffs(true);  // the call of the good kelp
                    Fm3Add(1, BuffNames.SickAndTired);
                    Fm3Moods(1).RemoveElement(BuffNames.SickAndTired);
                    Fm3Want("Sick and Tired that ends by itself", Fm3Ill(1), "plague");
                    sFm3Bug = Fm3Ill(0) != "immune";
                    sFm3What = "the kelp's cure for a Sim who is Sick and Tired: " + Fm3Ill(0);
                    break;
                }
                case "plaguehoneychili":
                {
                    Fm3Add(0, BuffNames.PestilencePlague); Fm3Add(0, BuffNames.LifeIsSweet); Fm3Add(0, BuffNames.Spicy);
                    Fm3Add(2, BuffNames.PestilencePlague); Fm3Add(2, BuffNames.LifeIsSweet); Fm3Add(2, BuffNames.TooSpicy);
                    Fm3Add(1, BuffNames.PestilencePlague); Fm3Add(1, BuffNames.Spicy); Fm3Add(1, BuffNames.LifeIsSweet);
                    Fm3Want("chili, then honey", Fm3Ill(1), "immune");
                    Fm3Want("honey, then a chili that is too spicy (as with a spicy one)", Fm3Ill(2), Fm3Ill(0));
                    sFm3Bug = Fm3Ill(0) != "immune";
                    sFm3What = "a Sim with the plague has honey, then chili: " + Fm3Ill(0);
                    break;
                }
                case "plagueonecure":
                {
                    Fm3Add(0, BuffNames.PestilencePlague); Fm3Add(0, BuffNames.LifeIsSweet);
                    Fm3Add(2, BuffNames.PestilencePlague); Fm3Add(2, BuffNames.TooSpicy);
                    Fm3Add(1, BuffNames.SickAndTired); Fm3Add(1, BuffNames.LifeIsSweet);
                    Fm3Want("Sick and Tired with honey only", Fm3Ill(1), "sick");
                    Fm3Want("chili alone (as with honey alone)", Fm3Ill(2), Fm3Ill(0));
                    sFm3Bug = Fm3Ill(0) != "immune";
                    sFm3What = "a Sim with the plague has honey only: " + Fm3Ill(0);
                    break;
                }
            }
        }

        static void Fm3Undo()
        {
            for (int i = 0; i < 3; i++)
            {
                SimDescription d = sFm3Sims[i];
                sFm3Sims[i] = null;
                if (d == null || !d.IsValidDescription) continue;
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, false);
            }
            if (sFm3Low != null) sFm3Times.SetValue(sFm3Low, sFm3LowTimes);
            sFm3Low = null; sFm3What = null; sFm3Bug = false; sFm3Set = false; sFm3Base = null;
        }
    }
}
