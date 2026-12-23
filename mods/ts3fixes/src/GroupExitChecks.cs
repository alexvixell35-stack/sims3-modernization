using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using RelUpdate = Sims3.Gameplay.Socializing.SocialComponent.RelationshipUpdate;

namespace Ts3Fixes
{
    // docs/12334 harness checks and forced repros. Never save after a repro, but for groupexit-saveload's own scratch save.
    public static partial class Fixes
    {
        static readonly string[] kGxNames = { "tagfriendsleft", "designerfriends", "tagwaitall", "firepitexit", "fightlockleft", "gigleaderreset" };

        // GroupExitCheck run: every hook is in, and the tuned amounts still tell the two kinds of entries apart.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        //   force:<switch>  a small case made by hand with its controls; tagwaitall needs start:tagwaitall some seconds before
        //   old:add, old:read  leftover entries before a save, and what is left of them after the load
        public static object GroupExitCheck(string what)
        {
            if (what != null && (what.StartsWith("force:") || what.StartsWith("start:") || what.StartsWith("old:"))) return GxTest(what);
            if (what == "result")
            {
                string all = "";
                int[] c = PatchCounters();
                for (int i = 0; i < kGxNames.Length; i++)
                {
                    int slot = kGxTag + 3 * i;
                    string line = kGxNames[i] + " result (switch " + (ShortcutOn(kGxNames[i]) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                    DiagLine(line);
                    all += (i == 0 ? "" : "\n") + line;
                }
                return all;
            }
            if (what != "run") return "groupexit <run|result|force:SWITCH|start:tagwaitall|old:add|old:read>";
            string gone = "";
            foreach (System.Type t in new System.Type[] { typeof(GxTagLeaveHook), typeof(GxTagReportHook), typeof(GxJobHook), typeof(GxFirePitHook), typeof(GxFightHook), typeof(GxGigHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            bool apart = false;
            if (sGxTagStc != null && sGxTagLtr != null && sGxJobStc != null && sGxJobLtr != null)
                apart = (float)sGxTagStc.GetValue(null) != (float)sGxJobStc.GetValue(null) || (float)sGxTagLtr.GetValue(null) != (float)sGxJobLtr.GetValue(null);
            return "groupexit check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; amounts apart " + apart + "; verdict: " + (gone.Length == 0 && apart ? "OK" : "UNEXPECTED");
        }

        static List<Sim> sGxSims;
        static PlayTagSituation sGxGame;
        static ulong sGxOldA, sGxOldB;

        static object GxTest(string what)
        {
            string op = what.Substring(0, what.IndexOf(':')), sw = what.Substring(what.IndexOf(':') + 1);
            string at = "";
            try
            {
                if (op == "old") return GxOld(sw);
                int slot = kGxTag + 3 * Array.IndexOf(kGxNames, sw);
                if (slot < kGxTag) return "groupexit: no such switch";
                int[] was = (int[])PatchCounters().Clone();
                bool bug, controls;
                if (sw == "tagfriendsleft") at = GxTestTag(out bug, out controls);
                else if (sw == "designerfriends") at = GxTestJob(out bug, out controls);
                else if (sw == "tagwaitall")
                {
                    if (op == "start") return GxStartWait();
                    at = GxTestWait(out bug, out controls);
                }
                else if (sw == "firepitexit") at = GxTestPit(out bug, out controls);
                else if (sw == "fightlockleft") at = GxTestFight(out bug, out controls);
                else at = GxTestGig(out bug, out controls);
                int[] c = PatchCounters();
                int would = c[slot] - was[slot], done = c[slot + 1] - was[slot + 1], errors = c[slot + 2] - was[slot + 2];
                string v = errors != 0 || !controls ? "error" : bug && would > 0 && done == 0 ? "BROKEN" : !bug && done > 0 && would == 0 ? "FIXED" : "NOBUG";
                return sw + " force (switch " + (ShortcutOn(sw) ? "on" : "off") + "): " + at + "; controls " + (controls ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors + "; verdict: " + v;
            }
            catch (Exception e) { return sw + " force: setup: " + e.GetType().Name + ": " + e.Message; }
        }

        // Grown-up residents nobody plays, one of each family.
        static List<Sim> GxPick(int n)
        {
            List<Sim> list = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (list.Count == n) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                if (!list.Exists(delegate (Sim x) { return x.Household == s.Household; })) list.Add(s);
            }
            if (list.Count < n) throw new InvalidOperationException("not enough residents in the world");
            return list;
        }

        static int GxCount(Sim of, Sim to, float stc, float ltr)
        {
            return GxEntries(of).FindAll(delegate (RelUpdate u) { return u.Target == to && u.STCIncrement == stc && u.LTRIncrement == ltr; }).Count;
        }

        static float GxVal(FieldInfo f) { return (float)f.GetValue(null); }

        static void GxAdd(Sim of, Sim to, float stc, float ltr) { of.SocialComponent.AddRelationshipUpdate(to, CommodityTypes.Friendly, stc, ltr); }

        // EA's game of two; the one who started leaves. Controls: entries while it runs, and an entry of another activity of the two (30 and 8, as the homework help).
        static string GxTestTag(out bool bug, out bool controls)
        {
            List<Sim> p = GxPick(2);
            Sim a = p[0], b = p[1];
            float stc = GxVal(sGxTagStc), ltr = GxVal(sGxTagLtr);
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            GxAdd(b, a, 30f, 8f);
            PlayTagSituation game = PlayTagSituation.Create(a, b, a.LotCurrent, pr, pr);
            int during = GxCount(b, a, stc, ltr);
            game.RemovePlayer(a);
            int after = GxCount(b, a, stc, ltr), other = GxCount(b, a, 30f, 8f);
            GxEntries(b).RemoveAll(delegate (RelUpdate u) { return u.Target == a; });
            foreach (Sim s in p) s.InteractionQueue.CancelAllInteractions();
            bug = after > 0;
            controls = during == 1 && other == 1 && game.HasExited;
            return "entries of the one who stays: during the game " + during + ", after it " + after + ", of another activity " + other;
        }

        // EA's entry with EA's amounts, then our step after EA's "accept", then two of EA's hours. The window and the job itself are not part of it.
        static string GxTestJob(out bool bug, out bool controls)
        {
            List<Sim> p = GxPick(3);
            Sim a = p[0], b = p[1], other = p[2];
            float stc = GxVal(sGxJobStc), ltr = GxVal(sGxJobLtr);
            GxAdd(a, other, 30f, 8f);
            GxAdd(a, b, stc, ltr);
            float was = Sims3.Gameplay.Socializing.Relationship.Get(a, b, true).LTR.Liking;
            GxJobAccepted(a, b);
            float once = Sims3.Gameplay.Socializing.Relationship.Get(a, b, true).LTR.Liking;
            a.SocialComponent.UpdateRelationships(120f);
            float later = Sims3.Gameplay.Socializing.Relationship.Get(a, b, true).LTR.Liking;
            int left = GxCount(a, b, stc, ltr), kept = GxCount(a, other, 30f, 8f);
            GxEntries(a).RemoveAll(delegate (RelUpdate u) { return u.Target == b || u.Target == other; });
            bug = left > 0;
            controls = kept == 1 && (left > 0 ? once == was : later == once);
            return "liking before " + was + ", at accepting " + once + ", two hours later " + later + "; entries left " + left + ", of another activity " + kept;
        }

        static string GxStartWait()
        {
            sGxSims = GxPick(3);
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            foreach (Sim s in sGxSims) s.InteractionQueue.CancelAllInteractions();
            for (int i = 1; i < 3; i++) sGxSims[i].SetPosition(sGxSims[0].Position + new Vector3(i, 0f, 0f));
            sGxGame = PlayTagSituation.Create(sGxSims[0], sGxSims[1], sGxSims[0].LotCurrent, pr, pr);
            sGxGame.AddPlayer(sGxSims[2], pr, false);
            return "tagwaitall start: three players, wait until their orders run";
        }

        // Two of EA's reports "round done", then the third player, neither hunter nor prey, reports that he gives up.
        static string GxTestWait(out bool bug, out bool controls)
        {
            PlayTagSituation g = sGxGame;
            if (g == null || g.HasExited || g.Players.Count != 3) throw new InvalidOperationException("the game of three is not running");
            Sim out3 = null;
            // the third joined after EA had ordered the first round: he has no order of his own yet, and none is needed to give up
            foreach (Sim s in sGxSims)
            {
                if (s != g.Hunter && s != g.Prey) out3 = s;
                else if (!g.IsPlaying(s)) throw new InvalidOperationException("a player's order has not begun");
            }
            int[] c = PatchCounters();
            int moved = c[kGxWait] + c[kGxWait + 1];
            object round = g.Child;
            foreach (Sim s in sGxSims)
                if (s != out3)
                {
                    // EA's report throws everybody out whose order is not a tag order: so by the round's own count, and our note of who is done
                    sGxReported.SetValue(round, (int)sGxReported.GetValue(round) + 1);
                    GxRoundOf(g, true).Done.Add(s);
                }
            bool quiet = g.Child == round && c[kGxWait] + c[kGxWait + 1] == moved;
            g.RemovePlayer(out3);
            bug = g.Child == round;
            controls = quiet && !g.HasExited && g.Players.Count == 2;
            foreach (Sim s in sGxSims) { s.InteractionQueue.CancelAllInteractions(); }
            foreach (Sim s in sGxSims) g.RemovePlayer(s);
            string line = "players left 2, a new round " + (!bug) + ", none before the third had left " + quiet;
            sGxGame = null; sGxSims = null;
            return line;
        }

        // EA's posture with only its seat and its Sim filled in; the seat is no fire pit's, so EA's own line finds no pit and does nothing.
        static string GxTestPit(out bool bug, out bool controls)
        {
            Sim s = GxPick(1)[0];
            FirePitPosture sit = (FirePitPosture)Activator.CreateInstance(typeof(FirePitPosture), true);
            typeof(SittingPosture).GetField("mSim", kGxAll).SetValue(sit, s);
            typeof(SittingPosture).GetField("mContainer", kGxAll).SetValue(sit, s);
            FieldInfo print = typeof(Sims3.Gameplay.Actors.SimRoutingComponent).GetField("mDynamicFootprint", kGxAll);
            s.SimRoutingComponent.EnableDynamicFootprint();
            object fp = print.GetValue(s.SimRoutingComponent);
            PropertyInfo on = fp.GetType().GetProperty("Enabled");
            bool before = (bool)on.GetValue(fp, null);
            s.SimRoutingComponent.DisableDynamicFootprint();
            bool seated = (bool)on.GetValue(fp, null);
            sit.OnExitPosture();
            bool after = (bool)on.GetValue(fp, null);
            s.SimRoutingComponent.EnableDynamicFootprint();
            bug = !after;
            controls = before && !seated;
            return "other Sims plan around him: seated " + seated + ", after getting up " + after;
        }

        // EA's fight area, three residents put on its list by hand: one marked with no thrower, one with a throw of the third on its way.
        static string GxTestFight(out bool bug, out bool controls)
        {
            List<Sim> p = GxPick(3);
            foreach (Sim s in p) s.InteractionQueue.CancelAllInteractions();
            SnowWaterFight f = SnowWaterFight.CreateAndPlaceFightArea(p[0].Position, SnowWaterFight.BallFightType.Waterballoon);
            if (f == null) throw new InvalidOperationException("no room for the fight area");
            Sim[] slots = (Sim[])sGxSlots.GetValue(f);
            List<Sim> locked = (List<Sim>)sGxLocked.GetValue(f);
            for (int i = 0; i < 3; i++) slots[i] = p[i];
            locked.Add(p[0]); locked.Add(p[1]);
            InteractionInstance t = new SnowWaterFight.SnowWaterFightThrow.Definition(p[1], default(SnowWaterFight.ThrowDirection), null).CreateInstance(f, p[2], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool queued = p[2].InteractionQueue.Add(t);
            GxFightPass(f);
            bool early = !locked.Contains(p[0]);
            GxFightPass(f);
            bug = locked.Contains(p[0]);
            bool third = locked.Contains(p[1]);
            // now he walks to his place: EA's wait order without a state machine, his mark stays
            bool walks = p[0].InteractionQueue.Add(SnowWaterFight.SnowWaterFightWait.JoinSingleton.CreateInstance(f, p[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            if (!locked.Contains(p[0])) locked.Add(p[0]);
            GxFightPass(f); GxFightPass(f); GxFightPass(f);
            bool walking = locked.Contains(p[0]);
            controls = queued && !early && third && walks && walking;
            string line = "marked without a thrower: after one minute " + !early + ", after two " + bug + "; marked with a throw on its way " + third + "; marked on the walk to his place " + walking;
            sGxStale.Remove(f);
            p[0].InteractionQueue.CancelAllInteractions();
            p[2].InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < slots.Length; i++) slots[i] = null;
            locked.Clear();
            f.Destroy();
            return line;
        }

        static bool GxGigEnds(List<Sim> p, JamInfo.PlayState first, JamInfo.PlayState next)
        {
            JamController band = new JamController();
            List<JamInfo> list = new List<JamInfo>();
            for (int i = 0; i < 2; i++)
            {
                JamInfo j = new JamInfo();
                j.Actor = p[i]; j.CurrentPlayState = i == 0 ? first : next;
                list.Add(j);
            }
            sGxJammers.SetValue(band, list);
            band.IsGigSession = true;
            band.RemoveJammer(p[0], false);
            return (bool)sGxGigOver.GetValue(band);
        }

        // EA's band controller with two players filled in by hand; EA's RemoveJammer as from the first one's clean-up.
        static string GxTestGig(out bool bug, out bool controls)
        {
            List<Sim> p = GxPick(2);
            bool playing = GxGigEnds(p, JamInfo.PlayState.Playing, JamInfo.PlayState.Playing), later = GxGigEnds(p, JamInfo.PlayState.WarmingUp, JamInfo.PlayState.Routing);
            bool over = GxGigEnds(p, JamInfo.PlayState.WarmingUp, JamInfo.PlayState.WarmingUp);
            bug = !over;
            controls = !playing && !later;
            return "gig over for the waiting player: in the warm-up " + over + ", while playing " + playing + ", when he is still on his way " + later;
        }

        static string GxOld(string op)
        {
            if (op == "add")
            {
                List<Sim> p = GxPick(2);
                GxAdd(p[0], p[1], GxVal(sGxTagStc), GxVal(sGxTagLtr));
                GxAdd(p[0], p[1], GxVal(sGxJobStc), GxVal(sGxJobLtr));
                GxAdd(p[0], p[1], 30f, 8f);
                sGxOldA = p[0].SimDescription.SimDescriptionId; sGxOldB = p[1].SimDescription.SimDescriptionId;
            }
            Sim a = null, b = null;
            foreach (Sim s in Sims3.Gameplay.Core.LotManager.Actors)
            {
                if (s.SimDescription.SimDescriptionId == sGxOldA) a = s;
                if (s.SimDescription.SimDescriptionId == sGxOldB) b = s;
            }
            if (a == null || b == null) return "groupexit old: setup: the two Sims are not in the world";
            int tag = GxCount(a, b, GxVal(sGxTagStc), GxVal(sGxTagLtr)), job = GxCount(a, b, GxVal(sGxJobStc), GxVal(sGxJobLtr)), other = GxCount(a, b, 30f, 8f);
            return "groupexit old entries " + (op == "add" ? "before the save" : "after the load") + ": tag " + tag + ", job " + job + ", of another activity " + other
                + "; verdict: " + (other != 1 ? "LOST" : tag == 1 && job == 1 ? "BROKEN" : tag == 0 && job == 0 ? "CLEANED" : "PARTLY");
        }
    }
}
