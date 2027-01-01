using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Six small slips of the game (docs/12681), all ON by default (EA bugs). No tuning file change, nothing new in a save.
    // onceding: a saved Sound is started again at every load as long as it has a number, and only Stop takes the number away. The "food is done" ding of an
    //   expensive stove and the last phrase of a talking bird are never stopped. They are silenced when the world has loaded.
    // admiredone: Admire Self gives its moodlet without asking whether the loop came to its end. Gussy Up in the same class asks.
    // overmaxpay: the pay loop over the levels beyond the top one starts at 1 and ends before the level; the goal loop of the same number counts it.
    // dartcheer: a "break" inside the loop over the Sims at the board where the rest of the loop should be skipped for one Sim only.
    // letterpartner: "the receiver has a partner" is counted against the writer also when the writer is that partner.
    // comedytip: the answer of the walk to the tip spot is not looked at.
    public static partial class Fixes
    {
        const int kQsDing = 122190, kQsAdmire = 122200, kQsPay = 122210, kQsDart = 122220, kQsLetter = 122230, kQsTip = 122240;
        const BindingFlags kQsNest = BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sQsDing = typeof(StoveExpensiveV2).GetField("mSound", kInstAll), sQsPhrase = typeof(MinorPetBirdLarge).GetField("mSpeechSoundHandle", kInstAll);
        static readonly FieldInfo sQsOver = typeof(XpBasedCareer).GetField("mOvermaxLevel", kInstAll);
        static readonly FieldInfo sQsHasPartner = typeof(LoveLetter).GetField("kLTRModIfTargetHasPartner", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sQsWatch = typeof(Sim).GetNestedType("WatchComedyShow", kQsNest);
        static readonly FieldInfo sQsTipSpot = sQsWatch == null ? null : sQsWatch.GetField("mTipPosition", kInstAll), sQsNext = sQsWatch == null ? null : sQsWatch.GetField("mWatchReaction", kInstAll);

        static bool QsHave(string sw, bool all)
        {
            if (!all) AppliedLog().Add(sw + ": not found: a member of the game's class");
            return all;
        }

        static void ApplyQuietSlips()
        {
            if (QsHave("onceding", sQsDing != null && sQsPhrase != null))
            {
                World.OnWorldLoadFinishedEventHandler -= QsLoaded;
                World.OnWorldLoadFinishedEventHandler += QsLoaded;
            }
            Type mirror = typeof(Mirror).GetNestedType("AdmireSelf", kQsNest), dresser = typeof(VanityDresser).GetNestedType("AdmireSelf", kQsNest);
            if (QsHave("admiredone", mirror != null && dresser != null))
            {
                Patch(mirror, "Run", Type.EmptyTypes, typeof(QsMirrorHook), "RunHook", "RunOrig");
                Patch(dresser, "Run", Type.EmptyTypes, typeof(QsDresserHook), "RunHook", "RunOrig");
            }
            if (QsHave("overmaxpay", sQsOver != null))
                Patch(typeof(Occupation), "TryGetXpAndCash", new Type[] { typeof(JobId), typeof(float).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(QsPayHook), "PayHook", "PayOrig");
            Patch(typeof(Dartboard), "DoReactionsToThrow", new Type[] { typeof(Sim), typeof(Dartboard.ThrowResult) }, typeof(QsDartHook), "ReactHook", "ReactOrig");
            if (QsHave("letterpartner", sQsHasPartner != null))
                Patch(typeof(LoveLetter), "DecideAcceptReject", new Type[] { typeof(IMiniSimDescription).MakeByRefType(), typeof(IMiniSimDescription).MakeByRefType() }, typeof(QsLetterHook), "DecideHook", "DecideOrig");
            if (QsHave("comedytip", sQsTipSpot != null && sQsNext != null))
                Patch(sQsWatch, "SetWatchStates", new Type[] { typeof(Sim), typeof(StateMachineClient), typeof(WatchReactions) }, typeof(QsTipHook), "StateHook", "StateOrig");
        }

        // ---- onceding

        // Both sounds are played once and are long over in the save. The load has just started them again with a new number, so that stopping stops the right one.
        static void QsLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (StoveExpensiveV2 s in Sims3.Gameplay.Queries.GetObjects<StoveExpensiveV2>()) QsSilence((Sound)sQsDing.GetValue(s));
                foreach (MinorPetBirdLarge b in Sims3.Gameplay.Queries.GetObjects<MinorPetBirdLarge>()) QsSilence((Sound)sQsPhrase.GetValue(b));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kQsDing + 2]++; }
        }

        static void QsSilence(Sound s)
        {
            if (s == null || !s.IsPlaying()) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("onceding")) { c[kQsDing]++; return; }
            s.Stop();
            c[kQsDing + 1]++;
        }

        // ---- admiredone

        // EA's action with the moodlet only for a finished one. What counts as finished is the answer of EA's own loop: the stage of 10 minutes is over, or the loop
        // ended by itself (a Sim far from the camera stops earlier). Cancelled, sent away or called to something more urgent is not finished.
        static bool QsAdmire(Interaction<Sim, IMirror> i)
        {
            if (!i.Target.Route(i)) return false;
            i.StandardEntry();
            i.AcquireStateMachine("Mirror");
            i.UseAutoParameter(TraitNames.Insane);
            i.SetActorAndEnter("x", i.Actor, "StepInFrontOfMirror");
            i.SetActor("Mirror", i.Target);
            i.SetParameter("IsFaceMirror", i.Target.FaceMirror);
            i.BeginCommodityUpdates();
            i.AnimateSim("AdmireSelf");
            i.StartStages();
            bool done = i.DoLoop(ExitReason.Default);
            if (done) i.Actor.BuffManager.AddElement(BuffNames.IAmBeautiful, Origin.FromAdmiringSelf);
            else PatchCounters()[kQsAdmire + 1]++;
            i.EndCommodityUpdates(done);
            i.AnimateSim("LeaveMirror");
            i.StandardExit();
            return done;
        }

        static bool QsAdmireOff(InteractionInstance i, bool done)
        {
            if (!done && i.StandardEntryCalled) PatchCounters()[kQsAdmire]++;
            return done;
        }

        public abstract class QsMirrorHook : Interaction<Sim, IMirror>
        {
            public bool RunHook() { return ShortcutOn("admiredone") ? QsAdmire(this) : QsAdmireOff(this, RunOrig()); }
            public bool RunOrig() { return false; } // receives Mirror.AdmireSelf.Run
        }

        public abstract class QsDresserHook : Interaction<Sim, IMirror>
        {
            public bool RunHook() { return ShortcutOn("admiredone") ? QsAdmire(this) : QsAdmireOff(this, RunOrig()); }
            public bool RunOrig() { return false; } // receives VanityDresser.AdmireSelf.Run
        }

        // ---- overmaxpay

        // EA's own sum with the level counted one higher for the length of this call (it asks nothing else and waits for nothing), so that it rounds as EA does.
        public class QsPayHook
        {
            public bool PayHook(JobId jobId, out float xp, out int cash)
            {
                XpBasedCareer o = (object)this as XpBasedCareer;
                if (o == null || o.OvermaxLevel < 1) return PayOrig(jobId, out xp, out cash);
                if (!ShortcutOn("overmaxpay"))
                {
                    bool r = PayOrig(jobId, out xp, out cash);
                    if (r && cash > 0) PatchCounters()[kQsPay]++;
                    return r;
                }
                int level = o.OvermaxLevel;
                try
                {
                    sQsOver.SetValue(o, level + 1);
                    bool r = PayOrig(jobId, out xp, out cash);
                    if (r && cash > 0) PatchCounters()[kQsPay + 1]++;
                    return r;
                }
                finally { sQsOver.SetValue(o, level); }
            }
            public bool PayOrig(JobId jobId, out float xp, out int cash) { xp = 0f; cash = 0; return false; } // receives Occupation.TryGetXpAndCash(JobId, ...)
        }

        // ---- dartcheer

        static bool QsMean(Dartboard d, Sim s)
        {
            return (s.HasTrait(TraitNames.Evil) || s.HasTrait(TraitNames.MeanSpirited)) && (d.CurrentTeam == null || !d.CurrentTeam.TeamPlayers.Contains(s));
        }

        static bool QsCheers(Sim s) { return s.HasTrait(TraitNames.PartyAnimal) || s.HasTrait(TraitNames.Excitable) || s.BuffManager.HasElement(BuffNames.Blizzard); }

        // True when a Sim who may laugh stands before another one in the list: EA's loop can end too early only then.
        static bool QsCanSilence(Dartboard d, Sim thrower)
        {
            bool mean = false;
            foreach (Sim s in d.ReferenceList)
            {
                if (s == null || s == thrower) continue;
                if (mean) return true;
                mean = !QsCheers(s) && QsMean(d, s);
            }
            return false;
        }

        // EA's choice for one Sim, with EA's draws and lists.
        static void QsReact(Dartboard d, Sim s, Dartboard.ThrowResult result)
        {
            List<ReactionTypes> list;
            if (QsCheers(s)) list = Dartboard.GoodReactions;
            else if (!RandomUtil.CoinFlip()) return;
            else if (QsMean(d, s) && RandomUtil.CoinFlip()) list = Dartboard.MeanReactions;
            else if (result == Dartboard.ThrowResult.Good) list = Dartboard.GoodReactions;
            else if (result == Dartboard.ThrowResult.Ok) list = Dartboard.OkReactions;
            else
            {
                if (result == Dartboard.ThrowResult.Bad) s.PlayReaction(ReactionTypes.LaughAt, ReactionSpeed.Immediate);
                return;
            }
            s.PlayReaction(RandomUtil.GetRandomObjectFromList(list), ReactionSpeed.Immediate);
        }

        public class QsDartHook
        {
            public void ReactHook(Sim thrower, Dartboard.ThrowResult result)
            {
                Dartboard d = (Dartboard)(object)this;
                int[] c = PatchCounters();
                bool mine = false;
                try { mine = QsCanSilence(d, thrower); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kQsDart + 2]++; }
                if (!mine) { ReactOrig(thrower, result); return; }
                if (!ShortcutOn("dartcheer")) { c[kQsDart]++; ReactOrig(thrower, result); return; }
                c[kQsDart + 1]++;
                List<Sim> all = new List<Sim>(d.ReferenceList);
                for (int i = 0; i < all.Count; i++)
                {
                    Sim s = all[i];
                    if (s == null || s == thrower) continue;
                    try { QsReact(d, s, result); }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kQsDart + 2]++; }
                }
            }
            public void ReactOrig(Sim thrower, Dartboard.ThrowResult result) { } // receives Dartboard.DoReactionsToThrow
        }

        // ---- letterpartner

        // The writer is the partner of the receiver, and not both are here (with both here EA asks the rules of the social instead, which may draw).
        static bool QsCouple(LoveLetter l, IMiniSimDescription writer, IMiniSimDescription receiver)
        {
            if (writer == null || receiver == null || receiver.PartnerId == 0 || receiver.PartnerId != l.ActorSimID) return false;
            SimDescription a = writer as SimDescription, b = receiver as SimDescription;
            return a == null || b == null || a.CreatedSim == null || b.CreatedSim == null;
        }

        public class QsLetterHook
        {
            public bool DecideHook(out IMiniSimDescription writer, out IMiniSimDescription receiver)
            {
                bool yes = DecideOrig(out writer, out receiver);
                if (yes) return true;
                int[] c = PatchCounters();
                try
                {
                    if (!QsCouple((LoveLetter)(object)this, writer, receiver)) return false;
                    // EA's sum again without the amount for "the receiver has a partner"; the sum draws nothing and changes nothing
                    object was = sQsHasPartner.GetValue(null);
                    try
                    {
                        sQsHasPartner.SetValue(null, 0f);
                        yes = DecideOrig(out writer, out receiver);
                    }
                    finally { sQsHasPartner.SetValue(null, was); }
                    if (!yes) return false;
                    bool on = ShortcutOn("letterpartner");
                    c[on ? kQsLetter + 1 : kQsLetter]++;
                    return on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kQsLetter + 2]++; return false; }
            }
            public bool DecideOrig(out IMiniSimDescription writer, out IMiniSimDescription receiver) { writer = null; receiver = null; return false; } // receives LoveLetter.DecideAcceptReject
        }

        // ---- comedytip

        public class QsTipHook
        {
            public void StateHook(Sim actor, StateMachineClient smc, WatchReactions reaction)
            {
                if (reaction != WatchReactions.GiveTip || actor == null) { StateOrig(actor, smc, reaction); return; }
                int[] c = PatchCounters();
                Vector3 spot = (Vector3)sQsTipSpot.GetValue(this), from = actor.Position;
                if (!ShortcutOn("comedytip"))
                {
                    bool way = actor.CreateRoute().PlanToPointRadius(spot, 0.5f).Succeeded(), called = actor.HasExitReason(ExitReason.Canceled);
                    StateOrig(actor, smc, reaction);
                    if (!way || !called && actor.HasExitReason(ExitReason.Canceled)) c[kQsTip]++;
                    return;
                }
                bool failed = actor.HasExitReason(ExitReason.RouteFailed), there = actor.RouteToPointRadius(spot, 0.5f);
                if (there) StateOrig(actor, smc, reaction);  // EA's walk ends at once, the Sim is there; EA then goes back to where it began, which is the tip spot
                else
                {
                    c[kQsTip + 1]++;
                    sQsNext.SetValue(this, WatchReactions.WatchNatural);
                    if (!failed) actor.RemoveExitReason(ExitReason.RouteFailed);  // he watches on; a cancelled order still ends the watching
                }
                if (actor.HasExitReason(ExitReason.Canceled) || (actor.Position - from).Length() < 0.5f) return;
                actor.RouteToPoint(from);
                actor.RouteTurnToFace(((InteractionInstance)(object)this).Target.Position);
            }
            public void StateOrig(Sim actor, StateMachineClient smc, WatchReactions reaction) { } // receives Sim.WatchComedyShow.SetWatchStates
        }
    }
}
