using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // repsocialeff_force (docs/5300 forced repro): EA's own paths that drop the reputation / Comedian social bonus, on one
    // Sim whose traits do not list the tested entries. Test only.
    //   {op: "setup"}    picks a human Sim (an NPC first, teen or older), snapshots its reputation, joke count and
    //                    increased-effectiveness list, and the counters.
    //   {op: "trigger"}  four cases, each read on EA's list after EA's call:
    //                    tier   - EA's SimDescription.SetReputation(Manipulator) then (Casanova): Romance must stay;
    //                    buff   - Romance present, EA's SocialComponent.RemoveIncreasedEffectiveness(Romance) (what a
    //                             buff end or trait removal calls): Romance must stay (the Sim is still a Casanova);
    //                    build  - a new SocialComponent filled by EA's TraitManager.UpdateEffectiveness (what the
    //                             SocialComponent constructor runs at every re-instantiation): Romance must be there;
    //                    comedian - joke count at EA's kNumberOfJokesForComedian, a new component as in build: Humor.
    //   {op: "read"}     line "repsocialeff force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     puts the snapshot back (reputation field, joke count, list).
    // BROKEN = every case lost the entry (EA); FIXED = every case kept it.
    public static partial class Handlers
    {
        static void RegisterForceRepSocialEff() { Dispatcher.Register("repsocialeff_force", ForceRepSocialEff); }

        const BindingFlags kFrsInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int[] kFrsSlots = { 45402, 45400, 45401, 45403 };
        static readonly string[] kFrsNames = { "would", "removed", "build", "errors" };
        static readonly SocialManager.SocialEffectiveness[] kFrsTested = { SocialManager.SocialEffectiveness.Romance,
            SocialManager.SocialEffectiveness.RomanceWithTraitSpecificSims, SocialManager.SocialEffectiveness.Humor };
        static int[] sFrsBase;
        static Sim sFrsSim;
        static object sFrsRepStats;      // SimDescription.mReputation (ReputationStatistics or null)
        static object sFrsRepValue;      // ReputationStatistics.mReputation
        static int sFrsJokes;
        static List<SocialManager.SocialEffectiveness> sFrsList;
        static string sFrsDetail;
        static int sFrsKept, sFrsLost;

        static int[] FrsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFrsSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFrsSlots[i] ? c[kFrsSlots[i]] : 0;
            return r;
        }

        static List<SocialManager.SocialEffectiveness> FrsList(SocialComponent sc)
        {
            FieldInfo f = typeof(SocialComponent).GetField("IncreasedEffectiveness", kFrsInst);
            return f == null || sc == null ? null : f.GetValue(sc) as List<SocialManager.SocialEffectiveness>;
        }

        static bool FrsUsable(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || s.SocialComponent == null
                || !s.SimDescription.TeenOrAbove || s.TraitManager == null) return false;
            foreach (Trait t in s.TraitManager.List)
            {
                Trait d = t == null ? null : TraitManager.GetTraitFromDictionary(t.Guid);
                if (d == null || d.IncreasedEffectiveness == null) continue;
                foreach (SocialManager.SocialEffectiveness e in kFrsTested) if (d.IncreasedEffectiveness.Contains(e)) return false;
            }
            return true;
        }

        // A component the way EA's constructor fills its effectiveness lists (private constructor, mSim, UpdateEffectiveness).
        static List<SocialManager.SocialEffectiveness> FrsBuild(Sim s)
        {
            ConstructorInfo ci = typeof(SocialComponent).GetConstructor(kFrsInst, null, Type.EmptyTypes, null);
            FieldInfo fs = typeof(SocialComponent).GetField("mSim", kFrsInst), fl = typeof(SocialComponent).GetField("IncreasedEffectiveness", kFrsInst);
            if (ci == null || fs == null || fl == null) throw new McpException("repsocialeff_force: SocialComponent constructor / mSim / IncreasedEffectiveness not found");
            SocialComponent sc = (SocialComponent)ci.Invoke(null);
            fs.SetValue(sc, s);
            if (fl.GetValue(sc) == null) fl.SetValue(sc, new List<SocialManager.SocialEffectiveness>());
            s.SimDescription.TraitManager.UpdateEffectiveness(sc);
            return FrsList(sc);
        }

        static void FrsUndo()
        {
            Sim s = sFrsSim;
            sFrsSim = null; sFrsDetail = null;
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return;
            SimDescription sd = s.SimDescription;
            FieldInfo fr = typeof(SimDescription).GetField("mReputation", kFrsInst);
            if (fr != null)
            {
                fr.SetValue(sd, sFrsRepStats);
                FieldInfo fv = sFrsRepStats == null ? null : sFrsRepStats.GetType().GetField("mReputation", kFrsInst);
                if (fv != null) fv.SetValue(sFrsRepStats, sFrsRepValue);
            }
            sd.CharismaStats.JokesSuccesfullyTold = sFrsJokes;
            List<SocialManager.SocialEffectiveness> l = FrsList(s.SocialComponent);
            if (l != null && sFrsList != null) { l.Clear(); l.AddRange(sFrsList); }
        }

        static object ForceRepSocialEff(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFrsSim != null; FrsUndo(); r["undone"] = had; return r; }
            if (op == "setup")
            {
                FrsUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FrsUsable(s)) continue;
                    if (pick == null || (!s.IsSelectable && pick.IsSelectable)) pick = s;
                    if (!pick.IsSelectable) break;
                }
                if (pick == null) throw new McpException("repsocialeff_force: needs an instantiated human Sim (teen or older) whose traits list no Romance / Humor bonus");
                SimDescription sd = pick.SimDescription;
                FieldInfo fr = typeof(SimDescription).GetField("mReputation", kFrsInst);
                if (fr == null) throw new McpException("repsocialeff_force: SimDescription.mReputation not found");
                sFrsRepStats = fr.GetValue(sd);
                FieldInfo fv = sFrsRepStats == null ? null : sFrsRepStats.GetType().GetField("mReputation", kFrsInst);
                sFrsRepValue = fv == null ? null : fv.GetValue(sFrsRepStats);
                sFrsJokes = sd.CharismaStats.JokesSuccesfullyTold;
                List<SocialManager.SocialEffectiveness> l = FrsList(pick.SocialComponent);
                if (l == null) throw new McpException("repsocialeff_force: SocialComponent.IncreasedEffectiveness not found");
                sFrsList = new List<SocialManager.SocialEffectiveness>(l);
                sFrsSim = pick;
                sFrsBase = FrsCounters();
                r["sim"] = pick.FullName; r["reputation"] = sd.Reputation.ToString(); r["jokes"] = sFrsJokes;
                return r;
            }
            if (sFrsSim == null || sFrsBase == null) throw new McpException("repsocialeff_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sFrsSim;
                if (s.HasBeenDestroyed || s.SimDescription == null || s.SocialComponent == null) throw new McpException("repsocialeff_force: the Sim is gone");
                SimDescription sd = s.SimDescription;
                SocialManager.SocialEffectiveness rom = SocialManager.SocialEffectiveness.Romance;
                List<SocialManager.SocialEffectiveness> live = FrsList(s.SocialComponent);
                sFrsKept = 0; sFrsLost = 0;
                bool[] kept = new bool[4];
                // tier: Manipulator -> Casanova, EA's SetReputation (adds the new list, removes the old, the same entry)
                sd.SetReputation(Reputation.None);
                sd.SetReputation(Reputation.Manipulator);
                bool afterManip = live.Contains(rom);
                sd.SetReputation(Reputation.Casanova);
                kept[0] = live.Contains(rom);
                // buff: the entry present, then EA's Remove (what BuffManager calls when a buff with Romance ends)
                s.SocialComponent.AddIncreasedEffectiveness(rom);
                s.SocialComponent.RemoveIncreasedEffectiveness(rom);
                kept[1] = live.Contains(rom);
                // build: a new component filled by EA's TraitManager.UpdateEffectiveness
                kept[2] = FrsBuild(s).Contains(rom);
                // comedian: joke count at EA's tuned number, a new component
                int need = Sims3.Gameplay.Skills.Charisma.kNumberOfJokesForComedian;
                sd.CharismaStats.JokesSuccesfullyTold = need > 0 ? need : 1;
                kept[3] = need > 0 && FrsBuild(s).Contains(SocialManager.SocialEffectiveness.Humor);
                string[] names = { "tier", "buff", "build", "comedian" };
                string d = "Manipulator holds Romance: " + afterManip;
                for (int i = 0; i < kept.Length; i++)
                {
                    if (kept[i]) sFrsKept++; else sFrsLost++;
                    d += "; " + names[i] + ": " + (kept[i] ? "kept" : "lost");
                }
                if (!afterManip) sFrsLost = -1;   // EA's SetReputation did not add the entry at all: the case is not shown
                sFrsDetail = d;
                r["detail"] = d; r["kept"] = sFrsKept; r["lost"] = sFrsLost;
                return r;
            }
            if (op != "read") throw new McpException("repsocialeff_force: op setup|trigger|read|undo");
            bool? on = ModOn("repsocialeff");
            int[] now = FrsCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFrsBase[i];
                r[kFrsNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFrsNames[i] + " " + kFrsSlots[i] + " +" + dv;
            }
            string verdict = sFrsDetail == null || sFrsLost < 0 ? "NOBUG" : sFrsLost == 4 ? "BROKEN" : sFrsKept == 4 ? "FIXED" : "NOBUG";
            r["line"] = "repsocialeff force (switch " + (on == true ? "on" : "off") + "): " + sFrsSim.FullName + "; " + (sFrsDetail ?? "not triggered") + "; " + deltas
                + "; verdict: " + verdict;
            return r;
        }
    }
}
