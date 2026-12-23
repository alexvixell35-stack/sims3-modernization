using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;

namespace Ts3Agent
{
    // Forced repros for docs/12350, one agent step per switch: ops run, read, undo. "run" does the whole case in one step and keeps the line,
    // "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". An error that begins with "setup:" says nothing
    // about the fix, "control failed" does. Undo gives the resident his traits, skills and sums back. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceTraitSkill1223()
        {
            Dispatcher.Register("bandtraitskill_force", BtsfBandCmd);
            Dispatcher.Register("avantgardeskill_force", BtsfArtCmd);
            Dispatcher.Register("traitskill1223_saved", BtsfSaved);
        }

        delegate void BtsfBack();
        static readonly List<BtsfBack> sBtsfBack = new List<BtsfBack>();  // what undo has to take back, the newest first
        static string sBtsfLine;
        static int[] sBtsfBase;

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object BtsfBandCmd(Args a) { RequireLive(); return BtsfOp(a, "bandtraitskill"); }
        static object BtsfArtCmd(Args a) { RequireLive(); return BtsfOp(a, "avantgardeskill"); }

        static object BtsfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = BtsfUndo(); return r; }
            if (op == "run")
            {
                BtsfUndo();
                sBtsfLine = sw == "bandtraitskill" ? BtsfBand() : BtsfArt();
                r["done"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op run|read|undo");
            if (sBtsfLine == null || !sBtsfLine.StartsWith(sw)) throw new McpException(sw + "_force: no finished run");
            r["line"] = sBtsfLine;
            return r;
        }

        static int BtsfUndo()
        {
            int n = sBtsfBack.Count;
            sBtsfLine = null;
            for (int i = n - 1; i >= 0; i--)
                try { sBtsfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("trait skill undo: " + e.Message); }
            sBtsfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors

        static int[] BtsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117997) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void BtsfMark() { sBtsfBase = (int[])BtsfCounters().Clone(); }
        static int BtsfMoved(int slot) { return BtsfCounters()[slot] - sBtsfBase[slot]; }

        static void BtsfControl(string name, bool ok) { if (!ok) throw new McpException("control failed: " + name); }

        static string BtsfVerdict(string sw, int slot, string what, bool bug, bool good)
        {
            int would = BtsfMoved(slot), did = BtsfMoved(slot + 1);
            if (BtsfMoved(slot + 2) != 0) throw new McpException("errors counted: " + BtsfMoved(slot + 2));
            string verdict = bug && !good && would > 0 && did == 0 ? "BROKEN" : good && !bug && did > 0 && would == 0 ? "FIXED" : "NOBUG";
            return sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; controls ok; would " + would + ", fixed " + did + "; verdict: " + verdict;
        }

        // ---- the Sim, traits, skills

        static bool BtsfIs(float a, float b) { return Math.Abs(a - b) < 1e-3f; }
        static float BtsfSum(SimDescription d, SkillNames n) { return d.SkillManager.GetSkillGainModifier(n); }

        static readonly SkillNames[] kBtsfAll = { SkillNames.Piano, SkillNames.BassGuitar, SkillNames.Drums, SkillNames.LaserHarp, SkillNames.Guitar, SkillNames.Xylophone, SkillNames.StreetArt };

        // A grown-up resident nobody plays, without the trait and without any of the skills, whose sums for them are 0. Undo gives him back
        // what he had: a trait taken for a free place, and the sums; skills learned here go.
        static SimDescription BtsfPick(TraitNames trait, SkillNames[] none, SimDescription not)
        {
            Trait t = TraitManager.GetTraitFromDictionary(trait);
            if (t == null) throw new McpException("setup: no trait " + trait + " (pack missing?)");
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || !s.SimDescription.YoungAdultOrAbove
                    || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                SimDescription d = s.SimDescription;
                Trait clash;
                if (d == not || d.TraitManager.HasElement(TraitNames.Artistic) || d.TraitManager.HasElement(TraitNames.Virtuoso) || d.TraitManager.HasElement(trait) || d.TraitManager.IsConflictingTrait(trait, out clash)) continue;
                bool clean = true;
                foreach (SkillNames n in none) if (d.SkillManager.HasElement(n) || BtsfSum(d, n) != 0f) clean = false;
                if (!clean) continue;
                Trait gone = null;
                if (d.TraitManager.TraitsMaxed())
                {
                    foreach (Trait x in d.TraitManager.List) if (x.IsVisible && !x.IsReward && !d.TraitManager.IsAcademicTrait(x.Guid)) gone = x;
                    if (gone == null) continue;
                }
                float[] was = new float[kBtsfAll.Length];
                bool[] had = new bool[kBtsfAll.Length];
                for (int i = 0; i < was.Length; i++) { was[i] = BtsfSum(d, kBtsfAll[i]); had[i] = d.SkillManager.HasElement(kBtsfAll[i]); }
                if (gone != null) d.RemoveTrait(gone);
                sBtsfBack.Add(delegate
                {
                    foreach (TraitNames x in new TraitNames[] { TraitNames.Artistic, TraitNames.Virtuoso, TraitNames.AvantGarde })
                        if (d.TraitManager.HasElement(x)) d.TraitManager.RemoveElement(x);
                    if (gone != null && !d.TraitManager.HasElement(gone.Guid)) d.AddTrait(gone);
                    for (int i = 0; i < was.Length; i++)
                    {
                        if (!had[i] && d.SkillManager.HasElement(kBtsfAll[i])) d.SkillManager.RemoveElement(kBtsfAll[i]);
                        d.SkillManager.DebugSetSkillGainModifier(kBtsfAll[i], was[i]);
                    }
                });
                return d;
            }
            throw new McpException("setup: no grown-up resident without the trait and the skills");
        }

        static void BtsfGain(SimDescription d, TraitNames t) { if (!d.AddTrait(TraitManager.GetTraitFromDictionary(t))) throw new McpException("setup: EA did not add " + t); }
        static void BtsfLose(SimDescription d, TraitNames t) { d.RemoveTrait(TraitManager.GetTraitFromDictionary(t)); if (d.TraitManager.HasElement(t)) throw new McpException("setup: EA did not take " + t); }

        static void BtsfLearn(SimDescription d, SkillNames n)
        {
            if (SkillManager.GetStaticSkill(n) == null || d.SkillManager.AddElement(n) == null) throw new McpException("setup: no skill " + n + " (pack missing?)");
        }

        // ---- bandtraitskill: a Sim who plays the piano becomes a Virtuoso, learns the bass and loses the trait

        static string BtsfBand()
        {
            const SkillNames piano = SkillNames.Piano, bass = SkillNames.BassGuitar, drums = SkillNames.Drums, guitar = SkillNames.Guitar;
            const TraitNames virtuoso = TraitNames.Virtuoso;
            float share = TraitTuning.VirtuosoTraitSimGuitarSkillMultiplier - 1f;
            SimDescription d = BtsfPick(virtuoso, new SkillNames[] { piano, bass, drums, guitar }, null);

            BtsfMark();
            BtsfLearn(d, piano);
            BtsfControl("a Sim without the trait learns the piano without a bonus", BtsfSum(d, piano) == 0f && BtsfMoved(117991) + BtsfMoved(117992) == 0);

            BtsfGain(d, virtuoso);
            float gained = BtsfSum(d, piano);
            BtsfControl("EA gives the guitar the bonus, once", BtsfIs(BtsfSum(d, guitar), share));
            BtsfControl("the drums, not learned, get none", BtsfSum(d, drums) == 0f);
            BtsfLearn(d, bass);
            BtsfControl("EA gives the bass the bonus when it is learned, once", BtsfIs(BtsfSum(d, bass), share));

            BtsfLose(d, virtuoso);
            float lost = BtsfSum(d, bass), pianoLost = BtsfSum(d, piano);
            BtsfControl("EA takes the bonus from the guitar", BtsfIs(BtsfSum(d, guitar), 0f));
            BtsfControl("the piano is back to 0", BtsfIs(pianoLost, 0f));

            bool good = BtsfIs(gained, share) && BtsfIs(lost, 0f), bug = BtsfIs(gained, 0f) && BtsfIs(lost, share);
            if (ModOn("bandtraitskill") == true)
            {
                BtsfGain(d, virtuoso);
                BtsfControl("given again, each has it once", BtsfIs(BtsfSum(d, piano), share) && BtsfIs(BtsfSum(d, bass), share) && BtsfIs(BtsfSum(d, guitar), share));
                // NRaas's reset of a Sim: all sums to 0, every trait's step, then the learning step of every skill he has
                foreach (SkillNames n in new SkillNames[] { piano, bass, drums, guitar }) d.SkillManager.DebugSetSkillGainModifier(n, 0f);
                d.TraitManager.AddTraitSkillGainModifiers(d, virtuoso);
                foreach (SkillNames n in new SkillNames[] { piano, bass }) d.SkillManager.GetElement(n).OnSkillAddition(true);
                BtsfControl("sums built anew, piano and bass have it once", BtsfIs(BtsfSum(d, piano), share) && BtsfIs(BtsfSum(d, bass), share) && BtsfSum(d, drums) == 0f);
                BtsfLose(d, virtuoso);
                BtsfControl("taken again, the sums are as before", BtsfIs(BtsfSum(d, piano), 0f) && BtsfIs(BtsfSum(d, bass), 0f) && BtsfIs(BtsfSum(d, guitar), 0f) && BtsfIs(BtsfSum(d, drums), 0f));
            }
            return BtsfVerdict("bandtraitskill", 117991, "piano after gaining Virtuoso +" + gained.ToString("0.##") + ", bass after losing it +" + lost.ToString("0.##") + " (the trait's share is " + share.ToString("0.##") + ")", bug, good);
        }

        // ---- avantgardeskill: what one point of street art practice gives with and without the trait

        static float BtsfPoint(SimDescription d, SkillNames n)
        {
            Skill k = d.SkillManager.GetElement(n);
            float was = k.SkillPoints;
            k.AddPoints(1f, false, false);
            return k.SkillPoints - was;
        }

        static string BtsfArt()
        {
            const SkillNames art = SkillNames.StreetArt, piano = SkillNames.Piano;
            const TraitNames avant = TraitNames.AvantGarde;
            float tuned = TraitTuning.BoostEarningStreetArtSkillWithAvantGardeTrait;
            SimDescription d = BtsfPick(avant, new SkillNames[] { art, piano }, null);
            BtsfLearn(d, art);
            BtsfLearn(d, piano);
            BtsfMark();
            float plain = BtsfPoint(d, art), other = BtsfPoint(d, piano);
            BtsfControl("a Sim without the trait", plain > 0f && BtsfMoved(117995) + BtsfMoved(117996) == 0);

            // EA's two steps of AddTrait that matter; the whole of it would also give him a bag of paint cans
            if (!d.TraitManager.AddElement(avant)) throw new McpException("setup: EA did not add the trait");
            d.TraitManager.AddTraitSkillGainModifiers(d, avant);
            float with = BtsfPoint(d, art);
            BtsfControl("another skill is as before", BtsfIs(BtsfPoint(d, piano), other));
            d.TraitManager.RemoveTraitSkillGainModifiers(d, avant);
            d.TraitManager.RemoveElement(avant);
            BtsfControl("without the trait again, as before", BtsfIs(BtsfPoint(d, art), plain));

            bool bug = Math.Abs(with - plain - (tuned - 1f)) < 0.01f, good = Math.Abs(with - plain - tuned / 100f) < 0.01f;
            return BtsfVerdict("avantgardeskill", 117995, "one point of practice gives " + plain.ToString("0.##") + " without the trait and " + with.ToString("0.##") + " with it (tuning value " + tuned.ToString("0.##") + ")", bug, good);
        }

        // ---- a real save and load: sums as EA leaves them, one missing, one left over, one that nobody can tell

        static ulong sBtsfGained, sBtsfLost;

        static object BtsfSaved(Args a)
        {
            RequireLive();
            const SkillNames piano = SkillNames.Piano, bass = SkillNames.BassGuitar, drums = SkillNames.Drums, harp = SkillNames.LaserHarp;
            bool harps = SkillManager.GetStaticSkill(harp) != null;
            Dictionary<string, object> r = Util.Obj();
            float share = TraitTuning.VirtuosoTraitSimGuitarSkillMultiplier - 1f;
            string op = a.Str("op", "");
            if (op == "setup")
            {
                if (ModOn("bandtraitskill") == true) throw new McpException("setup: the switch must be off, so that EA's code makes the sums");
                BtsfUndo();
                SkillNames[] none = { piano, bass, drums, harp };
                SimDescription g = BtsfPick(TraitNames.Virtuoso, none, null), l = BtsfPick(TraitNames.Virtuoso, none, g);
                BtsfLearn(g, piano);
                BtsfLearn(g, bass);
                BtsfGain(g, TraitNames.Virtuoso);
                g.SkillManager.ChangeSkillGainModifier(bass, 0.7f);  // something else on it: must stay
                float steps = 3 * LogicSkill.SkillGainModPerLevelUp;  // what three levels of Logic leave: close to Artistic's share, must stay
                BtsfGain(l, TraitNames.Virtuoso);
                BtsfLearn(l, piano);
                BtsfLose(l, TraitNames.Virtuoso);
                BtsfLearn(l, bass);
                l.SkillManager.ChangeSkillGainModifier(bass, steps);
                if (harps) BtsfLearn(g, harp);  // EA gives the share once: right, must stay
                if (BtsfSum(g, piano) != 0f || !BtsfIs(BtsfSum(l, piano), share)) throw new McpException("setup: EA's sums are not wrong");
                sBtsfGained = g.SimDescriptionId; sBtsfLost = l.SimDescriptionId;
                sBtsfBack.Clear();  // the world is loaded anew: nothing to take back
                r["line"] = "before the save: one piano without the bonus, one with a bonus too many";
                return r;
            }
            if (op != "loaded") throw new McpException("traitskill1223_saved: op setup|loaded");
            SimDescription x = SimDescription.Find(sBtsfGained), y = SimDescription.Find(sBtsfLost);
            if (x == null || y == null || x.CreatedSim == null || y.CreatedSim == null) throw new McpException("setup: the Sims of the test are not there");
            float p = BtsfSum(x, piano) - BtsfSum(x, drums), b = BtsfSum(x, bass) - BtsfSum(x, drums), q = BtsfSum(y, piano) - BtsfSum(y, drums);
            float h = harps ? BtsfSum(x, harp) - BtsfSum(x, drums) : share, c = BtsfSum(y, bass) - BtsfSum(y, drums);
            string verdict = !x.TraitManager.HasElement(TraitNames.Virtuoso) || y.TraitManager.HasElement(TraitNames.Virtuoso) ? "UNCLEAR" : !BtsfIs(b, 0.7f) || !BtsfIs(h, share) || !BtsfIs(c, 3 * LogicSkill.SkillGainModPerLevelUp) ? "WRONG SUM CHANGED" : BtsfIs(p, share) && BtsfIs(q, 0f) ? "HEALED" : "NOT HEALED";
            r["line"] = "after the load: Virtuoso's piano +" + p.ToString("0.##") + ", his bass with something else on it +" + b.ToString("0.##") + ", his laser harp " + (harps ? "+" + h.ToString("0.##") : "not there") + ", the bass of the other with three levels of Logic +" + c.ToString("0.###") + ", the piano of the one who lost the trait +" + q.ToString("0.##") + "; verdict: " + verdict;
            return r;
        }
    }
}
