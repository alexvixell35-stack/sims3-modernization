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
    // tools/selftest/reactions. No counters, nothing saved; the numbers are statics read by ReactionsCheck.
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
        static readonly FieldInfo sRxUpdSim = typeof(SimUpdate).GetField("mSim", kInstAll);
        static readonly FieldInfo sRxShyCount = typeof(BuffFeelingShy).GetField("kFeelingShySimCount", kStaticAll);
        static readonly Type sRxMournType = typeof(Urnstone).GetNestedType("Mourn", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sRxMournDef = sRxMournType == null ? null : sRxMournType.GetField("Singleton", kStaticAll);
        static object sRxMourn;  // Urnstone+Mourn.Singleton, read on first use
        static int sRxVamp, sRxShy, sRxFire, sRxDance, sRxInterview, sRxMournN, sRxHbEx, sRxHbNone, sRxErrors;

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
        static bool RxVampOn(Sim s, ReactionBroadcaster rb)
        {
            if (s == null || rb == null || s.BuffManager == null || !ShortcutOn("vampiredangeronenter")) return false;
            Sim v = rb.BroadcastingObject as Sim;
            if (v == null || v.SimDescription == null) return false;
            return ReactionsCore.Applies(ShortcutOn("vampiredangeronenter"), ShortcutOn("vampiredangeronenterhh"), IsPlayerSim(s) || IsPlayerSim(v));
        }

        public class RxVampHook
        {
            public void EnterHook(Sim s, ReactionBroadcaster rb)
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
            if (su == null || !ShortcutOn("shycountfilter")) return false;
            Sim me = sRxUpdSim.GetValue(su) as Sim;
            if (me == null || me.HasBeenDestroyed || me.TraitManager == null || !me.TraitManager.HasElement(TraitNames.Shy)) return false;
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
            if (!ReactionsCore.Applies(ShortcutOn("shycountfilter"), ShortcutOn("shycountfilterhh"), player)) return false;
            sRxShy++;
            return true;
        }

        public class RxShyHook
        {
            public void EnvHook()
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
            if (s == null || s.TraitManager == null || s.BuffManager == null || !ShortcutOn("evilfirelaugh")) return false;
            if (!ReactionsCore.EvilFireSkip(s.TraitManager.HasElement(TraitNames.Evil), s.BuffManager.HasElement(BuffNames.FiendishlyDelighted), s.IsAtHome)) return false;
            if (!ReactionsCore.Applies(ShortcutOn("evilfirelaugh"), ShortcutOn("evilfirelaughhh"), IsPlayerSim(s))) return false;
            sRxFire++;
            return true;
        }

        public class RxFireHook
        {
            public static bool ShouldHook(Sim s, ReactionBroadcaster broadcaster)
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
            if (mi == null || s == null || s.IsPet || s.BuffManager == null || !ShortcutOn("dancetargetexit")) return false;
            MusicalInstrument.DanceBase db = s.CurrentInteraction as MusicalInstrument.DanceBase;
            if (!ReactionsCore.DanceKeep(db != null, db != null && ReferenceEquals(db.Target, mi))) return false;
            Sim musician = rb == null ? null : rb.BroadcastingObject as Sim;
            if (!ReactionsCore.Applies(ShortcutOn("dancetargetexit"), ShortcutOn("dancetargetexithh"), IsPlayerSim(s) || IsPlayerSim(musician))) return false;
            sRxDance++;
            return true;
        }

        public class RxDanceHook
        {
            public void ExitHook(Sim s, ReactionBroadcaster rb)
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
            if (iv == null || !ShortcutOn("interviewanims")) return false;
            Sim a = iv.Actor, t = iv.Target;
            if (a == null || t == null || a.HasBeenDestroyed || t.HasBeenDestroyed) return false;
            if (!ReactionsCore.InterviewAsk(a.HasExitReason(ExitReason.Default))) return false;
            if (!ReactionsCore.Applies(ShortcutOn("interviewanims"), ShortcutOn("interviewanimshh"), IsPlayerSim(a) || IsPlayerSim(t))) return false;
            sRxInterview++;
            return true;
        }

        public class RxInterviewHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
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
            if (sim == null || !ShortcutOn("mournguard")) return false;
            InteractionInstance cur = sim.CurrentInteraction;
            if (cur == null) return false;
            if (sRxMourn == null) sRxMourn = sRxMournDef.GetValue(null);
            if (sRxMourn == null || !ReferenceEquals(cur.InteractionDefinition, sRxMourn)) return false;
            if (!ReactionsCore.Applies(ShortcutOn("mournguard"), ShortcutOn("mournguardhh"), IsPlayerSim(sim))) return false;
            sRxMournN++;
            return true;
        }

        public class RxMournHook
        {
            public static void ReactHook(Sim sim, ReactionBroadcaster broadcaster)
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
            if (!travel || bm == null || !ShortcutOn("heartbrokentravel")) return 0;
            BuffHeartBroken.BuffInstanceHeartBroken hb = bi as BuffHeartBroken.BuffInstanceHeartBroken;
            if (hb == null) return 0;
            Sim me = bm.Actor;
            SimDescription d = hb.MissedSim as SimDescription;
            Sim c = d == null ? null : d.CreatedSim;
            bool here = c != null && !c.HasBeenDestroyed && c != me;
            int what = ReactionsCore.HbTravel(true, hb.AddBroadcaster, hb.HeartBrokenBroadcaster != null, here);
            if (what == 0) return 0;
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

        // 'status': hooks in place (8 on a full install) and, per fix, how often it acted this session: danger reactions
        // on entry, Feeling Shy held back, fire panics skipped, dances kept, interview questions animated, mourner
        // reactions skipped, travel broadcasters put on the ex / not made.
        public static string ReactionsCheck(string op)
        {
            if (op != "status") return "reactions <status>";
            int hooks = EpSwapCount(typeof(RxVampHook)) + EpSwapCount(typeof(RxShyHook)) + EpSwapCount(typeof(RxFireHook)) + EpSwapCount(typeof(RxDanceHook))
                + EpSwapCount(typeof(RxInterviewHook)) + EpSwapCount(typeof(RxMournHook)) + EpSwapCount(typeof(RxHbTravelHook));
            string missing = (sRxUpdSim == null ? " SimUpdate.mSim" : "") + (sRxShyCount == null ? " BuffFeelingShy.kFeelingShySimCount" : "") + (sRxMournDef == null ? " Urnstone+Mourn.Singleton" : "");
            return "reactions: status hooks=" + hooks + "/8 vampiredangeronenter=" + sRxVamp + " shycountfilter=" + sRxShy + " evilfirelaugh=" + sRxFire
                + " dancetargetexit=" + sRxDance + " interviewanims=" + sRxInterview + " mournguard=" + sRxMournN + " heartbrokentravel=" + sRxHbEx + "/" + sRxHbNone
                + " errors=" + sRxErrors + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + RxSw("vampiredangeronenter") + RxSw("shycountfilter") + RxSw("evilfirelaugh") + RxSw("dancetargetexit") + RxSw("interviewanims")
                + RxSw("mournguard") + RxSw("heartbrokentravel");
        }
    }
}
