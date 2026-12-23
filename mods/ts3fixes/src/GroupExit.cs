using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using RelUpdate = Sims3.Gameplay.Socializing.SocialComponent.RelationshipUpdate;

namespace Ts3Fixes
{
    // docs/12334: ways out of group activities. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //   tagfriendsleft   [117381-117383] a game of tag that is over makes no more friends (EA clears only the entries of the one who leaves)
    //   designerfriends  [117384-117386] accepting a renovation pays its friendship once, not every hour for good
    //   tagwaitall       [117387-117389] tag goes on when the last player still running drops out, instead of all the others waiting for him
    //   firepitexit      [117390-117392] getting up at a fire pit does what getting up from any other seat does
    //   fightlockleft    [117393-117395] a fighter picked as target by a thrower who has left can throw and be thrown at again
    //   gigleaderreset   [117396-117398] a gig whose first player is reset before the first note ends for the others too
    // The entries of the first two are saved with the Sim: one pass a sim-minute after every world load takes away those whose game or job
    // is over (docs/12334 "Old saves").
    public static partial class Fixes
    {
        const int kGxTag = 117381, kGxDesigner = 117384, kGxWait = 117387, kGxPit = 117390, kGxFight = 117393, kGxGig = 117396;
        const BindingFlags kGxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sGxUpdates = typeof(SocialComponent).GetField("mUpdates", kGxAll);
        static readonly FieldInfo sGxTagStc = typeof(PlayTagSituation).GetField("kRelationshipSTCDelta", kGxAll);
        static readonly FieldInfo sGxTagLtr = typeof(PlayTagSituation).GetField("kRelationshipLTRDelta", kGxAll);
        static readonly Type sGxDialog = typeof(InteriorDesigner).GetNestedType("ShowOpportunityDialog", kGxAll);
        static readonly FieldInfo sGxJob = sGxDialog == null ? null : sGxDialog.GetField("renovation", kGxAll);
        static readonly FieldInfo sGxJobStc = sGxDialog == null ? null : sGxDialog.GetField("kRelationshipDeltaSTC", kGxAll);
        static readonly FieldInfo sGxJobLtr = sGxDialog == null ? null : sGxDialog.GetField("kRelationshipDeltaLTR", kGxAll);
        static readonly Type sGxPlaying = typeof(PlayTagSituation).GetNestedType("Playing", kGxAll);
        static readonly FieldInfo sGxReported = sGxPlaying == null ? null : sGxPlaying.GetField("mCompletedPlayers", kGxAll);
        static readonly FieldInfo sGxLocked = typeof(SnowWaterFight).GetField("LockedPlayers", kGxAll);
        static readonly FieldInfo sGxSlots = typeof(SnowWaterFight).GetField("PlayerSlots", kGxAll);
        static readonly FieldInfo sGxJammers = typeof(JamController).GetField("mJammers", kGxAll);
        static readonly FieldInfo sGxGigOver = typeof(JamController).GetField("mbEndedGigSession", kGxAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool GxCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void GxError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static bool GxHave(string sw, params object[] members)
        {
            foreach (object m in members)
                if (m == null) { AppliedLog().Add(sw + ": a member of EA's class was not found, not patched"); return false; }
            return true;
        }

        static void ApplyGroupExit()
        {
            bool tag = GxHave("tagfriendsleft", sGxUpdates, sGxTagStc, sGxTagLtr), wait = GxHave("tagwaitall", sGxReported);
            if (tag || wait) Patch(typeof(PlayTagSituation), "RemovePlayer", new Type[] { typeof(Sim) }, typeof(GxTagLeaveHook), "Hook", "Orig");
            if (wait) Patch(typeof(PlayTagSituation), "ReportJoinedPlayerCompleted", new Type[] { typeof(Sim), typeof(bool) }, typeof(GxTagReportHook), "Hook", "Orig");
            if (GxHave("designerfriends", sGxUpdates, sGxJob, sGxJobStc, sGxJobLtr)) Patch(sGxDialog, "Run", Type.EmptyTypes, typeof(GxJobHook), "Hook", "Orig");
            Patch(typeof(FirePitPosture), "OnExitPosture", Type.EmptyTypes, typeof(GxFirePitHook), "Hook", "Orig");
            if (GxHave("fightlockleft", sGxLocked, sGxSlots)) Patch(typeof(SnowWaterFight), "ControllerCallback", Type.EmptyTypes, typeof(GxFightHook), "Hook", "Orig");
            if (GxHave("gigleaderreset", sGxJammers, sGxGigOver)) Patch(typeof(JamController), "RemoveJammer", new Type[] { typeof(Sim), typeof(bool) }, typeof(GxGigHook), "Hook", "Orig");
        }

        // ---- friendship entries: tagfriendsleft, designerfriends -----------------------------------------------------------

        static List<RelUpdate> GxEntries(Sim s)
        {
            return s == null || s.SocialComponent == null ? null : (List<RelUpdate>)sGxUpdates.GetValue(s.SocialComponent);
        }

        // An entry carries no mark of who made it. Commodity and both amounts together are one of a kind in the shipped tuning:
        // tag 70 and 5, the designer's job 50 and 1; none of the other 17 places has either pair (docs/12334, table).
        internal static bool GxIs(RelUpdate u, FieldInfo stc, FieldInfo ltr)
        {
            return u != null && u.Commodity == CommodityTypes.Friendly && u.STCIncrement == (float)stc.GetValue(null) && u.LTRIncrement == (float)ltr.GetValue(null);
        }

        static bool GxAre(FieldInfo stc, float s, FieldInfo ltr, float l)
        {
            return stc != null && ltr != null && (float)stc.GetValue(null) == s && (float)ltr.GetValue(null) == l;
        }

        // Takes the tag entries of `of` towards `to` away; counts one case for the pair.
        static void GxDropTag(Sim of, Sim to)
        {
            List<RelUpdate> list = GxEntries(of);
            if (list == null || !list.Exists(delegate (RelUpdate u) { return u.Target == to && GxIs(u, sGxTagStc, sGxTagLtr); }) || !GxCase("tagfriendsleft", kGxTag)) return;
            list.RemoveAll(delegate (RelUpdate u) { return u.Target == to && GxIs(u, sGxTagStc, sGxTagLtr); });
        }

        static bool GxStillTag(Sim a, Sim b)
        {
            foreach (Situation s in Situation.sAllSituations)
            {
                PlayTagSituation t = s as PlayTagSituation;
                if (t != null && !t.HasExited && t.Players.ContainsKey(a) && t.Players.ContainsKey(b)) return true;
            }
            return false;
        }

        static bool GxStillJob(Sim designer, Sim client)
        {
            Occupation o = designer.Occupation;
            if (o == null || o.Jobs == null) return false;
            foreach (Job j in o.Jobs)
            {
                InteriorDesigner.Renovation r = j as InteriorDesigner.Renovation;
                if (r != null && r.Accepted && r.Client == client) return true;
            }
            return false;
        }

        static readonly List<GxRound> sGxRounds = new List<GxRound>();
        static readonly Dictionary<SnowWaterFight, Dictionary<Sim, int>> sGxStale = new Dictionary<SnowWaterFight, Dictionary<Sim, int>>();

        // every world load (from UfTpCleanupWorldLoad)
        static void GroupExitWorldLoad()
        {
            sGxRounds.Clear();
            sGxStale.Clear();
            if (AlarmManager.Global != null)
                AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate { GroupExitOldEntries(); }, "Ts3Fixes.GroupExit", AlarmType.NeverPersisted, null);
        }

        // Entries left by games and jobs of before the fix. What they have already paid stays. Returns "tag n, job m" (seen, switch on or off).
        internal static string GroupExitOldEntries()
        {
            int tags = 0, jobs = 0;
            if (sGxUpdates == null) return "not run";
            // only with the shipped amounts: changed ones can be those of another activity (75 and 2 are also playing catch's)
            bool tagKind = GxAre(sGxTagStc, 70f, sGxTagLtr, 5f), jobKind = GxAre(sGxJobStc, 50f, sGxJobLtr, 1f);
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try
                {
                    List<RelUpdate> list = GxEntries(s);
                    if (list == null) continue;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        RelUpdate u = list[i];
                        if (u == null || u.Target == null || u.Target.HasBeenDestroyed) continue;  // EA drops these itself
                        if (tagKind && GxIs(u, sGxTagStc, sGxTagLtr))
                        {
                            if (GxStillTag(s, u.Target)) continue;
                            tags++;
                            if (GxCase("tagfriendsleft", kGxTag)) list.RemoveAt(i);
                        }
                        else if (jobKind && GxIs(u, sGxJobStc, sGxJobLtr))
                        {
                            if (GxStillJob(s, u.Target)) continue;
                            jobs++;
                            if (GxCase("designerfriends", kGxDesigner)) list.RemoveAt(i);
                        }
                    }
                }
                catch (Exception e) { GxError("tagfriendsleft", kGxTag, e); }
            }
            if (tags + jobs > 0) DiagLine("groupexit: friendship entries without a running game or job after the load: tag " + tags + " (switch " + (ShortcutOn("tagfriendsleft") ? "on" : "off")
                + "), designer " + jobs + " (switch " + (ShortcutOn("designerfriends") ? "on" : "off") + ")");
            return "tag " + tags + ", job " + jobs;
        }

        // Right after EA has added the entry (no wait in between, so it is the last one): it goes, and its amounts are paid once.
        static void GxJobAccepted(Sim designer, Sim client)
        {
            List<RelUpdate> list = GxEntries(designer);
            if (list == null || client == null) return;
            int at = list.FindLastIndex(delegate (RelUpdate u) { return u.Target == client && GxIs(u, sGxJobStc, sGxJobLtr); });
            if (at < 0 || !GxCase("designerfriends", kGxDesigner)) return;
            RelUpdate job = list[at];
            list.RemoveAt(at);
            // EA's own lines for one entry and one whole hour (SocialComponent.UpdateRelationships)
            Relationship rel = Relationship.Get(designer, client, true);
            if (rel == null) return;
            rel.MakeAcquaintances();
            rel.STC.Update(designer, client, job.Commodity, job.STCIncrement);
            rel.STC.Update(client, designer, job.Commodity, job.STCIncrement);
            rel.LTR.UpdateLiking(job.LTRIncrement);
        }

        public class GxJobHook  // InteriorDesigner.ShowOpportunityDialog; EA's window waits inside Orig
        {
            protected bool Hook()
            {
                bool accepted = Orig();
                try
                {
                    InteriorDesigner.Renovation r = accepted ? (InteriorDesigner.Renovation)sGxJob.GetValue(this) : null;
                    if (r != null) GxJobAccepted(r.Occupation.OwnerDescription.CreatedSim, r.Client);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("designerfriends", kGxDesigner, e); }
                return accepted;
            }
            protected bool Orig() { return false; }
        }

        // ---- tag: tagfriendsleft, tagwaitall -------------------------------------------------------------------------------

        // Who has finished this round and waits for the others. Not saved: after a load the round in progress is left to EA's own count.
        class GxRound
        {
            public PlayTagSituation Game;
            public object State;  // EA's Playing, a new one every round
            public readonly List<Sim> Done = new List<Sim>();
        }

        static GxRound GxRoundOf(PlayTagSituation game, bool add)
        {
            object state = game.Child;
            sGxRounds.RemoveAll(delegate (GxRound r) { return r.Game.HasExited || r.Game == game && r.State != state; });
            GxRound now = sGxRounds.Find(delegate (GxRound r) { return r.Game == game; });
            if (now == null && add && state != null && sGxPlaying.IsInstanceOfType(state))
            {
                now = new GxRound();
                now.Game = game; now.State = state;
                sGxRounds.Add(now);
            }
            return now;
        }

        // Everybody still in the game has finished the round and stands in the order's wait: only a report could start the next one, and none will come.
        static bool GxAllWait(PlayTagSituation game, GxRound round)
        {
            if (game.HasExited || game.Players.Count < 2 || round == null) return false;
            foreach (Sim s in game.Players.Keys)
                if (!round.Done.Contains(s) || !game.IsPlaying(s) || s.HasExitReason(ExitReason.Default)) return false;
            return true;
        }

        static bool sGxInLeave;

        public class GxTagLeaveHook  // PlayTagSituation
        {
            public void Hook(Sim player)
            {
                PlayTagSituation game = (PlayTagSituation)(object)this;
                List<Sim> others = null;
                bool bystander = false;
                try
                {
                    if (player != null && game.Players.ContainsKey(player))
                    {
                        others = game.GetPlayers();
                        others.Remove(player);
                        bystander = player != game.Hunter;  // for him EA ends the round itself; for the prey it only picks another
                    }
                }
                catch (Exception e) { GxError("tagfriendsleft", kGxTag, e); }
                Orig(player);
                if (others == null) return;
                try { if (sGxUpdates != null && sGxTagStc != null && sGxTagLtr != null) foreach (Sim s in others) GxDropTag(s, player); }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("tagfriendsleft", kGxTag, e); }
                if (sGxReported == null || sGxInLeave || !bystander) return;
                try
                {
                    GxRound round = GxRoundOf(game, false);
                    if (round != null) round.Done.Remove(player);
                    if (!GxAllWait(game, round) || !GxCase("tagwaitall", kGxWait)) return;
                    // EA's own report of the last one: it counts him, sees the round is full and starts the next (SwitchHunter)
                    sGxReported.SetValue(round.State, game.Players.Count - 1);
                    sGxInLeave = true;
                    try { game.ReportJoinedPlayerCompleted(others[0], true); }
                    finally { sGxInLeave = false; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("tagwaitall", kGxWait, e); }
            }
            public void Orig(Sim player) { }
        }

        public class GxTagReportHook  // PlayTagSituation
        {
            public void Hook(Sim sim, bool success)
            {
                PlayTagSituation game = (PlayTagSituation)(object)this;
                object state = game.Child;
                Orig(sim, success);
                try
                {
                    if (!success || sim == null || game.HasExited || game.Child != state || !game.Players.ContainsKey(sim)) return;  // the round is over, or he is out
                    GxRound round = GxRoundOf(game, true);
                    if (round != null && !round.Done.Contains(sim)) round.Done.Add(sim);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("tagwaitall", kGxWait, e); }
            }
            public void Orig(Sim sim, bool success) { }
        }

        // ---- firepitexit: postures whose OnExitPosture leaves out what the class below does ----------------------------------

        // SittingPosture.OnExitPosture, all three lines (Posture's own is empty). One more class of this kind: a hook class like
        // GxFirePitHook (each needs its own, the Orig stub holds one body), its Patch line in ApplyGroupExit, its own switch and slot.
        static void GxSeatLeft(Sim s, string sw, int slot)
        {
            if (s == null || s.HasBeenDestroyed || !GxCase(sw, slot)) return;
            IntroTutorial.StateComplete(TutorialStates.ActionCancelled);
            s.SimRoutingComponent.EnableDynamicFootprint();
            s.BuffManager.UnpauseBuff(BuffNames.Chilly);
        }

        public class GxFirePitHook
        {
            public void Hook()
            {
                Orig();
                try { GxSeatLeft(((SittingPosture)(object)this).Sim, "firepitexit", kGxPit); }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("firepitexit", kGxPit, e); }
            }
            public void Orig() { }
        }

        // ---- fightlockleft -------------------------------------------------------------------------------------------------

        // True while somebody will still take this lock off: he throws or catches himself (running or next), a throw at him is on its way,
        // or he is still walking to his place (EA locks him for the walk; his wait order has no state machine until he is there).
        static bool GxLockLive(SnowWaterFight fight, Sim[] slots, Sim locked)
        {
            if (locked == null || locked.HasBeenDestroyed || locked.InteractionQueue == null || Array.IndexOf(slots, locked) < 0) return true;  // not in the fight: nothing to win here
            foreach (InteractionInstance i in locked.InteractionQueue.InteractionList)
                if (i.Target == fight && (i is SnowWaterFight.SnowWaterFightThrow || i is SnowWaterFight.SnowWaterFightCatch
                    || i is SnowWaterFight.SnowWaterFightWait && i.mCurrentStateMachine == null)) return true;
            foreach (Sim s in slots)
            {
                if (s == null || s == locked || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    SnowWaterFight.SnowWaterFightThrow.Definition d = i.Target == fight ? i.InteractionDefinition as SnowWaterFight.SnowWaterFightThrow.Definition : null;
                    if (d != null && d.TargetSim == locked) return true;
                }
            }
            return false;
        }

        // Seen without an owner at two rounds of EA's own one-minute alarm: a catch that has just ended is freed by EA's wait within that time.
        internal static void GxFightPass(SnowWaterFight fight)
        {
            List<Sim> locked = (List<Sim>)sGxLocked.GetValue(fight);
            Sim[] slots = (Sim[])sGxSlots.GetValue(fight);
            Dictionary<Sim, int> was, now = null;
            sGxStale.TryGetValue(fight, out was);
            if (locked != null && slots != null)
                foreach (Sim s in new List<Sim>(locked))
                {
                    if (GxLockLive(fight, slots, s)) continue;
                    int seen = 0;
                    if (was != null) was.TryGetValue(s, out seen);
                    if (seen == 1 && GxCase("fightlockleft", kGxFight) || seen > 1 && ShortcutOn("fightlockleft"))
                    {
                        locked.RemoveAll(delegate (Sim x) { return x == s; });
                        continue;
                    }
                    if (now == null) now = new Dictionary<Sim, int>();
                    now[s] = seen + 1;
                }
            if (now == null) sGxStale.Remove(fight);
            else sGxStale[fight] = now;
        }

        public class GxFightHook  // SnowWaterFight, its alarm of every minute
        {
            void Hook()
            {
                try { GxFightPass((SnowWaterFight)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("fightlockleft", kGxFight, e); }
                Orig();
            }
            void Orig() { }
        }

        // ---- gigleaderreset ------------------------------------------------------------------------------------------------

        // Players who have come to their instrument and wait for the first one's sign (StartGigSession).
        internal static bool GxWaitsForSign(JamInfo.PlayState s)
        {
            return s == JamInfo.PlayState.WarmingUp || s == JamInfo.PlayState.RequstIdleState || s == JamInfo.PlayState.ReadyToPlay;
        }

        public class GxGigHook  // JamController
        {
            public void Hook(Sim actor, bool playExitAnim)
            {
                JamController band = (JamController)(object)this;
                bool leader = false;
                try
                {
                    List<JamInfo> list = (List<JamInfo>)sGxJammers.GetValue(band);
                    leader = !playExitAnim && band.IsGigSession && list != null && list.Count > 1 && list[0].Actor == actor
                        && (GxWaitsForSign(list[0].CurrentPlayState) || list[0].CurrentPlayState == JamInfo.PlayState.Routing);
                }
                catch (Exception e) { GxError("gigleaderreset", kGxGig, e); }
                Orig(actor, playExitAnim);
                if (!leader) return;
                try
                {
                    // the next in the list leads when he comes to his instrument later; one who is there already waits for a sign nobody gives
                    List<JamInfo> list = (List<JamInfo>)sGxJammers.GetValue(band);
                    if (list.Count == 0 || (bool)sGxGigOver.GetValue(band) || !GxWaitsForSign(list[0].CurrentPlayState)) return;
                    if (GxCase("gigleaderreset", kGxGig)) band.EndGigSession(actor);  // as EA does when the first player is cancelled
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GxError("gigleaderreset", kGxGig, e); }
            }
            public void Orig(Sim actor, bool playExitAnim) { }
        }
    }
}
