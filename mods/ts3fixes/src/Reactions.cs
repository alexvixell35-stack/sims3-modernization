using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Reaction and behaviour fixes (docs/2029). Seven EA defects, each behind a base switch (default on, never a household,
    // selected or unknown-scope Sim) and an `...hh` switch (default on: each is an EA bug and the fix keeps EA's own
    // path) that widens it to those Sims; vampiredangeronenter and its hh switch default OFF (EA intent unclear).
    // simler90's core has the same code in every place [verified, decompiled]. Rules: ReactionsCore.cs,
    // tools/selftest/reactions. Nothing saved.
    //
    // Counters (PatchCounters, block 22560-22599): per fix would (the case seen with the base switch off at runtime: EA's
    // code ran; the detection is read-only and runs the same way on and off, behind the on path's own pre-filter),
    // fixed (the fix acted) and errors.
    //   22560-22562 vampiredangeronenter, 22563-22565 shycountfilter (pre-filter: Shy trait, as the on path),
    //   22566-22568 evilfirelaugh, 22569-22571 dancetargetexit, 22572-22574 interviewanims, 22575-22577 mournguard,
    //   22578 heartbrokentravel would, 22579 fixed (on the ex), 22580 fixed (none made), 22581 errors.
    //
    // 1. vampiredangeronenter: OccultVampire's enter callback adds Hunted; its exit callback removes it and then calls
    //    TraitFunctions.TraitReactionToDanger, so a Sim freaks out when the vampire is gone (and every Sim the
    //    broadcaster saw does when it is disposed). With the switch the reaction runs when Hunted is newly added.
    // 2. shycountfilter: SimUpdate.CalculateSimEnvironmentBuffs counts every non-pet within kAmongFriendsDistance that is
    //    not a friend toward Feeling Shy: babies, toddlers, other rooms and floors. A non-friend counts only as EA's
    //    Loner test counts a Sim (child or older, human, same room); when that count misses the threshold EA's method
    //    runs with kFeelingShySimCount out of reach, so its own else branch removes the moodlet.
    // 3. evilfirelaugh: FireSource.ShouldReactToFire lets an Evil Sim away from home laugh once (Fiendishly Delighted),
    //    then the buff check fails and the next pulse panics. Such a Sim with the buff is not sent to the panic.
    // 4. dancetargetexit: MusicalInstrument.RemoveEnjoyingMusicCallback ends any DanceBase dance of a Sim in range, so one
    //    musician who stops ends dances to other instruments. Such a dance (target another instrument) is left alone.
    // 5. interviewanims: Sim.Interview.LoopDel plays the AskQuestion animations only when WaitForExitReason saw an exit
    //    reason (a cancel). After EA's not-interrupted branch the same three animation calls run.
    // 6. mournguard: Urnstone.UrnstoneHeartBrokenReaction compares CurrentInteraction with Mourn.Singleton (an instance
    //    with a definition): never equal. A Sim whose interaction is a Mourn is skipped, as the guard means.
    // 7. heartbrokentravel: BuffHeartBroken.OnAddition re-creates the HeartBroken broadcaster after travel on the
    //    heartbroken Sim; SocialCallback.AddHeartBroken puts it on the ex, as HeartBrokenReaction expects. On a travel
    //    re-add it goes on the ex when the ex is instantiated, otherwise none is made.
    public static partial class Fixes
    {
        static int sRxErrors;  // of v0.3.6, used only by the kept released bodies
        static int sRxHbEx;  // of v0.3.6, used only by the kept released bodies
        static int sRxHbNone;  // of v0.3.6, used only by the kept released bodies
        static int sRxVamp;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sRxUpdSim = typeof(SimUpdate).GetField("mSim", kInstAll);
        static readonly FieldInfo sRxShyCount = typeof(BuffFeelingShy).GetField("kFeelingShySimCount", kStaticAll);
        static readonly Type sRxMournType = typeof(Urnstone).GetNestedType("Mourn", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sRxMournDef = sRxMournType == null ? null : sRxMournType.GetField("Singleton", kStaticAll);
        static object sRxMourn;  // Urnstone+Mourn.Singleton, read on first use
        const int kRxVamp = 22560, kRxShy = 22563, kRxFire = 22566, kRxDance = 22569, kRxInterview = 22572, kRxMourn = 22575;  // +0 would, +1 fixed, +2 errors
        const int kRxHbWould = 22578, kRxHbEx = 22579, kRxHbNone = 22580, kRxHbErrors = 22581;
        static void RxCount(int slot) { PatchCounters()[slot]++; }

        static void ApplyReactions()
        {
            if (sRxUpdSim == null) AppliedLog().Add("shycountfilter: not found: SimUpdate.mSim");
            if (sRxShyCount == null) AppliedLog().Add("shycountfilter: not found: BuffFeelingShy.kFeelingShySimCount");
            if (sRxMournDef == null) AppliedLog().Add("mournguard: not found: Urnstone+Mourn.Singleton");
            Type[] cb = new Type[] { typeof(Sim), typeof(ReactionBroadcaster) };
            Patch(typeof(OccultVampire), "VampireOnEnterCallback", cb, typeof(RxVampHook), "EnterHook", "EnterOrig");
            Patch(typeof(OccultVampire), "VampireOnExitCallback", cb, typeof(RxVampHook), "ExitHook", "ExitOrig");
            if (sRxUpdSim != null && sRxShyCount != null) Patch(typeof(SimUpdate), "CalculateSimEnvironmentBuffs", Type.EmptyTypes, typeof(RxShyHook), "EnvHook", "EnvOrig");
            Patch(typeof(FireSource), "ShouldReactToFire", cb, typeof(RxFireHook), "ShouldHook", "ShouldOrig");
            Patch(typeof(MusicalInstrument), "RemoveEnjoyingMusicCallback", cb, typeof(RxDanceHook), "ExitHook", "ExitOrig");
            Patch(typeof(Sim.Interview), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(RxInterviewHook), "LoopHook", "LoopOrig");
            if (sRxMournDef != null) Patch(typeof(Urnstone), "UrnstoneHeartBrokenReaction", cb, typeof(RxMournHook), "ReactHook", "ReactOrig");
            Patch(typeof(BuffHeartBroken), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(RxHbTravelHook), "AddHook", "AddOrig");
        }

        // ---- 1. vampiredangeronenter -------------------------------------------------------------------------------
        // the callback's Sims are valid for the check (read-only, switch not read)
        static bool RxVampCase(Sim s, ReactionBroadcaster rb)
        {
            if (s == null || rb == null || s.BuffManager == null) return false;
            Sim v = rb.BroadcastingObject as Sim;
            return v != null && v.SimDescription != null;
        }

        static bool RxVampOn(Sim s, ReactionBroadcaster rb)
        {
            if (!RxVampCase(s, rb) || !ShortcutOn("vampiredangeronenter")) return false;
            Sim v = (Sim)rb.BroadcastingObject;
            return ReactionsCore.Applies(ShortcutOn("vampiredangeronenter"), ShortcutOn("vampiredangeronenterhh"), IsPlayerSim(s) || IsPlayerSim(v));
        }

        public class RxVampHook
        {
            public void EnterHook(Sim s, ReactionBroadcaster rb)
            {
                bool cand = false, had = true;
                try { cand = RxVampCase(s, rb); had = !cand || s.BuffManager.HasElement(BuffNames.Hunted); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxVamp + 2); cand = false; had = true; }
                EnterOrig(s, rb);
                if (!cand || had) return;
                try
                {
                    if (!ReactionsCore.VampReact(had, s.BuffManager.HasElement(BuffNames.Hunted))) return;
                    if (!ShortcutOn("vampiredangeronenter")) { RxCount(kRxVamp); return; }  // would: Hunted added, EA reacts only on exit
                    if (!RxVampOn(s, rb)) return;
                    RxCount(kRxVamp + 1);
                    TraitFunctions.TraitReactionToDanger(s, ReactionSpeed.Immediate);  // EA's exit-callback line, at the moment Hunted is added
                }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxVamp + 2); }
            }

            // EnterHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void EnterHook_v036(Sim s, ReactionBroadcaster rb)
            {
                bool on = false, had = true;
                try { on = RxVampOn(s, rb); had = !on || s.BuffManager.HasElement(BuffNames.Hunted); } catch (Exception) { sRxErrors++; on = false; had = true; }
                EnterOrig(s, rb);
                if (!on || had) return;
                try
                {
                    if (!ReactionsCore.VampReact(had, s.BuffManager.HasElement(BuffNames.Hunted))) return;
                    sRxVamp++;
                    TraitFunctions.TraitReactionToDanger(s, ReactionSpeed.Immediate);  // EA's exit-callback line, at the moment Hunted is added
                }
                catch (ResetException) { throw; }
                catch (Exception) { sRxErrors++; }
            }
            public void EnterOrig(Sim s, ReactionBroadcaster rb) { } // receives OccultVampire.VampireOnEnterCallback's original header

            public void ExitHook(Sim s, ReactionBroadcaster rb)
            {
                bool on = false;
                try { on = RxVampOn(s, rb); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxVamp + 2); on = false; }
                if (!on) { ExitOrig(s, rb); return; }
                // EA's exit callback without TraitReactionToDanger (it ran on entry)
                Sim sim = rb.BroadcastingObject as Sim;
                if (s.BuffManager.HasElement(BuffNames.Hunted))
                {
                    s.BuffManager.RemoveElement(BuffNames.Hunted, sim.SimDescription.SimDescriptionId);
                }
            }

            // ExitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void ExitHook_v036(Sim s, ReactionBroadcaster rb)
            {
                bool on = false;
                try { on = RxVampOn(s, rb); } catch (Exception) { sRxErrors++; on = false; }
                if (!on) { ExitOrig(s, rb); return; }
                // EA's exit callback without TraitReactionToDanger (it ran on entry)
                Sim sim = rb.BroadcastingObject as Sim;
                if (s.BuffManager.HasElement(BuffNames.Hunted))
                {
                    s.BuffManager.RemoveElement(BuffNames.Hunted, sim.SimDescription.SimDescriptionId);
                }
            }
            public void ExitOrig(Sim s, ReactionBroadcaster rb) { } // receives OccultVampire.VampireOnExitCallback's original header
        }

        // ---- 2. shycountfilter -------------------------------------------------------------------------------------
        // EA's Shy loop of CalculateSimEnvironmentBuffs, run once more with the Loner filter on the non-friend count.
        static bool RxShyHold(SimUpdate su)
        {
            if (su == null) return false;
            Sim me = sRxUpdSim.GetValue(su) as Sim;
            if (me == null || me.HasBeenDestroyed || me.TraitManager == null || !me.TraitManager.HasElement(TraitNames.Shy)) return false;  // the on path's pre-filter
            Sim[] near = Sims3.Gameplay.Queries.GetObjects<Sim>(me.Position, BuffAmongFriends.AmongFriendsDistance);
            int need = BuffAmongFriends.AmongFriendsSimCount, friends = 0, others = 0, kept = 0, room = me.RoomId;
            bool among = false, player = IsPlayerSim(me);
            for (int i = 0; i < near.Length; i++)
            {
                Sim o = near[i];
                if (o == null || o == me || o.IsPet) continue;
                Relationship r = Relationship.Get(me, o, false);
                if (r != null && r.AreFriendsOrRomantic())
                {
                    friends++;
                    if (need <= friends) { among = true; break; }
                }
                else
                {
                    others++;
                    SimDescription d = o.SimDescription;
                    if (ReactionsCore.ShyCounts(d != null && d.ChildOrAbove, o.IsHuman, o.RoomId == room)) kept++;
                    else if (IsPlayerSim(o)) player = true;  // a Sim the fix stops counting
                }
            }
            if (!ReactionsCore.ShyHold(among, others, kept, BuffFeelingShy.FeelingShySimCount)) return false;
            if (!ShortcutOn("shycountfilter")) { RxCount(kRxShy); return false; }  // would: EA adds Feeling Shy on the unfiltered count
            if (!ReactionsCore.Applies(ShortcutOn("shycountfilter"), ShortcutOn("shycountfilterhh"), player)) return false;
            RxCount(kRxShy + 1);
            return true;
        }

        public class RxShyHook
        {
            public void EnvHook()
            {
                bool hold = false;
                try { hold = RxShyHold((SimUpdate)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxShy + 2); hold = false; }
                if (!hold) { EnvOrig(); return; }
                object count = sRxShyCount.GetValue(null);
                sRxShyCount.SetValue(null, int.MaxValue);  // EA's else branch: AmongFriends and FeelingShy removed
                try { EnvOrig(); }
                finally { sRxShyCount.SetValue(null, count); }
            }

            // EnvHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void EnvHook_v036()
            {
                bool hold = false;
                try { hold = RxShyHold((SimUpdate)(object)this); } catch (Exception) { sRxErrors++; hold = false; }
                if (!hold) { EnvOrig(); return; }
                object count = sRxShyCount.GetValue(null);
                sRxShyCount.SetValue(null, int.MaxValue);  // EA's else branch: AmongFriends and FeelingShy removed
                try { EnvOrig(); }
                finally { sRxShyCount.SetValue(null, count); }
            }
            public void EnvOrig() { } // receives SimUpdate.CalculateSimEnvironmentBuffs's original header
        }

        // ---- 3. evilfirelaugh --------------------------------------------------------------------------------------
        static bool RxFireSkip(Sim s)
        {
            if (s == null || s.TraitManager == null || s.BuffManager == null) return false;
            if (!ReactionsCore.EvilFireSkip(s.TraitManager.HasElement(TraitNames.Evil), s.BuffManager.HasElement(BuffNames.FiendishlyDelighted), s.IsAtHome)) return false;
            if (!ShortcutOn("evilfirelaugh")) { RxCount(kRxFire); return false; }  // would: EA's later tests send the Sim to the panic
            if (!ReactionsCore.Applies(ShortcutOn("evilfirelaugh"), ShortcutOn("evilfirelaughhh"), IsPlayerSim(s))) return false;
            RxCount(kRxFire + 1);
            return true;
        }

        public class RxFireHook
        {
            public static bool ShouldHook(Sim s, ReactionBroadcaster broadcaster)
            {
                bool skip = false;
                try { skip = RxFireSkip(s); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxFire + 2); skip = false; }
                if (skip) return false;  // EA's first test's answer, once the Sim has laughed
                return ShouldOrig(s, broadcaster);
            }

            // ShouldHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static bool ShouldHook_v036(Sim s, ReactionBroadcaster broadcaster)
            {
                bool skip = false;
                try { skip = RxFireSkip(s); } catch (Exception) { sRxErrors++; skip = false; }
                if (skip) return false;  // EA's first test's answer, once the Sim has laughed
                return ShouldOrig(s, broadcaster);
            }
            public static bool ShouldOrig(Sim s, ReactionBroadcaster broadcaster) { return false; } // receives FireSource.ShouldReactToFire's original header
        }

        // ---- 4. dancetargetexit ------------------------------------------------------------------------------------
        static bool RxDanceKeep(MusicalInstrument mi, Sim s, ReactionBroadcaster rb)
        {
            if (mi == null || s == null || s.IsPet || s.BuffManager == null) return false;
            MusicalInstrument.DanceBase db = s.CurrentInteraction as MusicalInstrument.DanceBase;
            if (!ReactionsCore.DanceKeep(db != null, db != null && ReferenceEquals(db.Target, mi))) return false;
            if (!ShortcutOn("dancetargetexit")) { RxCount(kRxDance); return false; }  // would: EA ends the dance to the other instrument
            Sim musician = rb == null ? null : rb.BroadcastingObject as Sim;
            if (!ReactionsCore.Applies(ShortcutOn("dancetargetexit"), ShortcutOn("dancetargetexithh"), IsPlayerSim(s) || IsPlayerSim(musician))) return false;
            RxCount(kRxDance + 1);
            return true;
        }

        public class RxDanceHook
        {
            public void ExitHook(Sim s, ReactionBroadcaster rb)
            {
                MusicalInstrument mi = (MusicalInstrument)(object)this;
                bool keep = false;
                try { keep = RxDanceKeep(mi, s, rb); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxDance + 2); keep = false; }
                if (!keep) { ExitOrig(s, rb); return; }
                // EA's callback for a human Sim without its last test: the dance is to another instrument
                s.RemoveInteractionByType(typeof(Stereo.DanceTogetherA.Definition));
                s.BuffManager.RemoveElement(BuffNames.EnjoyingMusic, mi.ObjectId.Value);
                Stereo.DanceTogetherA danceTogetherA = s.CurrentInteraction as Stereo.DanceTogetherA;
                if (!s.BuffManager.HasElement(BuffNames.EnjoyingMusic) && danceTogetherA != null)
                {
                    danceTogetherA.Actor.AddExitReason(ExitReason.Finished);
                    danceTogetherA.Target.AddExitReason(ExitReason.Finished);
                }
            }

            // ExitHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void ExitHook_v036(Sim s, ReactionBroadcaster rb)
            {
                MusicalInstrument mi = (MusicalInstrument)(object)this;
                bool keep = false;
                try { keep = RxDanceKeep(mi, s, rb); } catch (Exception) { sRxErrors++; keep = false; }
                if (!keep) { ExitOrig(s, rb); return; }
                // EA's callback for a human Sim without its last test: the dance is to another instrument
                s.RemoveInteractionByType(typeof(Stereo.DanceTogetherA.Definition));
                s.BuffManager.RemoveElement(BuffNames.EnjoyingMusic, mi.ObjectId.Value);
                Stereo.DanceTogetherA danceTogetherA = s.CurrentInteraction as Stereo.DanceTogetherA;
                if (!s.BuffManager.HasElement(BuffNames.EnjoyingMusic) && danceTogetherA != null)
                {
                    danceTogetherA.Actor.AddExitReason(ExitReason.Finished);
                    danceTogetherA.Target.AddExitReason(ExitReason.Finished);
                }
            }
            public void ExitOrig(Sim s, ReactionBroadcaster rb) { } // receives MusicalInstrument.RemoveEnjoyingMusicCallback's original header
        }

        // ---- 5. interviewanims -------------------------------------------------------------------------------------
        static bool RxInterviewAsk(Sim.Interview iv)
        {
            if (iv == null) return false;
            Sim a = iv.Actor, t = iv.Target;
            if (a == null || t == null || a.HasBeenDestroyed || t.HasBeenDestroyed) return false;
            if (!ReactionsCore.InterviewAsk(a.HasExitReason(ExitReason.Default))) return false;
            if (!ShortcutOn("interviewanims")) { RxCount(kRxInterview); return false; }  // would: a question asked with no animation
            if (!ReactionsCore.Applies(ShortcutOn("interviewanims"), ShortcutOn("interviewanimshh"), IsPlayerSim(a) || IsPlayerSim(t))) return false;
            RxCount(kRxInterview + 1);
            return true;
        }

        public class RxInterviewHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                Sim.Interview iv = (Sim.Interview)(object)this;
                bool ask = false;
                try { ask = RxInterviewAsk(iv); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxInterview + 2); ask = false; }
                if (!ask) return;
                // EA's AskQuestion lines (LoopDel's last branch), after the trait EA's not-interrupted branch learned
                iv.AnimateJoinSims("AskQuestion");
                iv.AnimateNoYield("x", "interviewee");
                iv.Animate("y", "interviewer");
            }

            // LoopHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LoopHook_v036(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                LoopOrig(smc, loopData);
                Sim.Interview iv = (Sim.Interview)(object)this;
                bool ask = false;
                try { ask = RxInterviewAsk(iv); } catch (Exception) { sRxErrors++; ask = false; }
                if (!ask) return;
                // EA's AskQuestion lines (LoopDel's last branch), after the trait EA's not-interrupted branch learned
                iv.AnimateJoinSims("AskQuestion");
                iv.AnimateNoYield("x", "interviewee");
                iv.Animate("y", "interviewer");
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives Sim+Interview.LoopDel's original header
        }

        // ---- 6. mournguard -----------------------------------------------------------------------------------------
        static bool RxMournSkip(Sim sim)
        {
            if (sim == null) return false;
            InteractionInstance cur = sim.CurrentInteraction;
            if (cur == null) return false;
            if (sRxMourn == null) sRxMourn = sRxMournDef.GetValue(null);
            if (sRxMourn == null || !ReferenceEquals(cur.InteractionDefinition, sRxMourn)) return false;
            if (!ShortcutOn("mournguard")) { RxCount(kRxMourn); return false; }  // would: EA's guard misses the mourner
            if (!ReactionsCore.Applies(ShortcutOn("mournguard"), ShortcutOn("mournguardhh"), IsPlayerSim(sim))) return false;
            RxCount(kRxMourn + 1);
            return true;
        }

        public class RxMournHook
        {
            public static void ReactHook(Sim sim, ReactionBroadcaster broadcaster)
            {
                bool skip = false;
                try { skip = RxMournSkip(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxMourn + 2); skip = false; }
                if (skip) return;  // EA's first line, with the definition compared
                ReactOrig(sim, broadcaster);
            }

            // ReactHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void ReactHook_v036(Sim sim, ReactionBroadcaster broadcaster)
            {
                bool skip = false;
                try { skip = RxMournSkip(sim); } catch (Exception) { sRxErrors++; skip = false; }
                if (skip) return;  // EA's first line, with the definition compared
                ReactOrig(sim, broadcaster);
            }
            public static void ReactOrig(Sim sim, ReactionBroadcaster broadcaster) { } // receives Urnstone.UrnstoneHeartBrokenReaction's original header
        }

        // ---- 7. heartbrokentravel ----------------------------------------------------------------------------------
        // 0 = EA's path, 1 = put the broadcaster on ex, 2 = none
        static int RxHbTravel(BuffManager bm, BuffInstance bi, bool travel, out Sim ex)
        {
            ex = null;
            if (!travel || bm == null) return 0;
            BuffHeartBroken.BuffInstanceHeartBroken hb = bi as BuffHeartBroken.BuffInstanceHeartBroken;
            if (hb == null) return 0;
            Sim me = bm.Actor;
            SimDescription d = hb.MissedSim as SimDescription;
            Sim c = d == null ? null : d.CreatedSim;
            bool here = c != null && !c.HasBeenDestroyed && c != me;
            int what = ReactionsCore.HbTravel(true, hb.AddBroadcaster, hb.HeartBrokenBroadcaster != null, here);
            if (what == 0) return 0;
            if (!ShortcutOn("heartbrokentravel")) { RxCount(kRxHbWould); return 0; }  // would: EA puts the broadcaster on the heartbroken Sim
            if (!ReactionsCore.Applies(ShortcutOn("heartbrokentravel"), ShortcutOn("heartbrokentravelhh"), IsPlayerSim(me) || IsPlayerDesc(d))) return 0;
            if (what == 1) ex = c;
            return what;
        }

        public class RxHbTravelHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                int what = 0;
                Sim ex = null;
                try { what = RxHbTravel(bm, bi, travelReaddition, out ex); }
                catch (ResetException) { throw; }
                catch (Exception) { RxCount(kRxHbErrors); what = 0; ex = null; }
                if (what != 0)
                {
                    try
                    {
                        BuffHeartBroken.BuffInstanceHeartBroken hb = (BuffHeartBroken.BuffInstanceHeartBroken)bi;
                        // EA's AddHeartBroken line (broadcaster on the ex); EA's re-add below then skips its own (AddBroadcaster false)
                        if (what == 1) { hb.HeartBrokenBroadcaster = new ReactionBroadcaster(ex, BuffHeartBroken.HeartBrokenParams, BuffHeartBroken.HeartBrokenReaction); RxCount(kRxHbEx); }
                        else RxCount(kRxHbNone);
                        hb.AddBroadcaster = false;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { RxCount(kRxHbErrors); }
                }
                AddOrig(bm, bi, travelReaddition);
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                int what = 0;
                Sim ex = null;
                try { what = RxHbTravel(bm, bi, travelReaddition, out ex); } catch (Exception) { sRxErrors++; what = 0; ex = null; }
                if (what != 0)
                {
                    try
                    {
                        BuffHeartBroken.BuffInstanceHeartBroken hb = (BuffHeartBroken.BuffInstanceHeartBroken)bi;
                        // EA's AddHeartBroken line (broadcaster on the ex); EA's re-add below then skips its own (AddBroadcaster false)
                        if (what == 1) { hb.HeartBrokenBroadcaster = new ReactionBroadcaster(ex, BuffHeartBroken.HeartBrokenParams, BuffHeartBroken.HeartBrokenReaction); sRxHbEx++; }
                        else sRxHbNone++;
                        hb.AddBroadcaster = false;
                    }
                    catch (Exception) { sRxErrors++; }
                }
                AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffHeartBroken.OnAddition's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string RxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        static readonly string[] sRxNames = { "vampiredangeronenter", "shycountfilter", "evilfirelaugh", "dancetargetexit", "interviewanims", "mournguard" };
        static readonly int[] sRxBase = { kRxVamp, kRxShy, kRxFire, kRxDance, kRxInterview, kRxMourn };

        // one fix's result line: "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>"
        static string RxResult(string sw)
        {
            int[] c = PatchCounters();
            string head = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            if (sw == "heartbrokentravel")
                return head + "would " + kRxHbWould + "=" + c[kRxHbWould] + ", fixed " + kRxHbEx + "=" + c[kRxHbEx] + ", fixed none " + kRxHbNone + "=" + c[kRxHbNone]
                    + ", errors " + kRxHbErrors + "=" + c[kRxHbErrors];
            int i = Array.IndexOf(sRxNames, sw);
            if (i < 0) return null;
            int b = sRxBase[i];
            return head + "would " + b + "=" + c[b] + ", fixed " + (b + 1) + "=" + c[b + 1] + ", errors " + (b + 2) + "=" + c[b + 2];
        }

        // 'status': hooks in place (8 on a full install) and, per fix, how often it acted this session (fixed counters):
        // danger reactions on entry, Feeling Shy held back, fire panics skipped, dances kept, interview questions animated,
        // mourner reactions skipped, travel broadcasters put on the ex / not made; errors summed over the fixes.
        // 'result' (or 'result <sw>'): one line per fix (or that fix's line), also written to ts3native.log.
        public static string ReactionsCheck(string op)
        {
            if (op != null && op.StartsWith("result"))
            {
                string one = op.Length > 7 ? op.Substring(7).Trim() : "";
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                foreach (string sw in new string[] { "vampiredangeronenter", "shycountfilter", "evilfirelaugh", "dancetargetexit", "interviewanims", "mournguard", "heartbrokentravel" })
                {
                    if (one.Length > 0 && one != sw) continue;
                    string line = RxResult(sw);
                    DiagLine(line);
                    if (sb.Length > 0) sb.Append(" | ");
                    sb.Append(line);
                }
                return sb.Length == 0 ? "reactions: result <" + string.Join("|", sRxNames) + "|heartbrokentravel>" : sb.ToString();
            }
            if (op != "status") return "reactions <status|result [sw]>";
            int[] c = PatchCounters();
            int errors = c[kRxHbErrors];
            for (int i = 0; i < sRxBase.Length; i++) errors += c[sRxBase[i] + 2];
            int hooks = EpSwapCount(typeof(RxVampHook)) + EpSwapCount(typeof(RxShyHook)) + EpSwapCount(typeof(RxFireHook)) + EpSwapCount(typeof(RxDanceHook))
                + EpSwapCount(typeof(RxInterviewHook)) + EpSwapCount(typeof(RxMournHook)) + EpSwapCount(typeof(RxHbTravelHook));
            string missing = (sRxUpdSim == null ? " SimUpdate.mSim" : "") + (sRxShyCount == null ? " BuffFeelingShy.kFeelingShySimCount" : "") + (sRxMournDef == null ? " Urnstone+Mourn.Singleton" : "");
            return "reactions: status hooks=" + hooks + "/8 vampiredangeronenter=" + c[kRxVamp + 1] + " shycountfilter=" + c[kRxShy + 1] + " evilfirelaugh=" + c[kRxFire + 1]
                + " dancetargetexit=" + c[kRxDance + 1] + " interviewanims=" + c[kRxInterview + 1] + " mournguard=" + c[kRxMourn + 1] + " heartbrokentravel=" + c[kRxHbEx] + "/" + c[kRxHbNone]
                + " errors=" + errors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + RxSw("vampiredangeronenter") + RxSw("shycountfilter") + RxSw("evilfirelaugh") + RxSw("dancetargetexit") + RxSw("interviewanims")
                + RxSw("mournguard") + RxSw("heartbrokentravel");
        }
    }
}
