using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Second part of WaitCancel.cs (docs/12324): more orders that never started and still clean up after a running one.
    // All switches ON by default, read at every call. No tuning value changes. [decompiled]. Counters: would / fixed / errors.
    //
    //   poolkeep     [116996-116998] cancelling a player's second pool order no longer takes him out of the running game; a waiting one no longer
    //                takes the cup and the other props from a Sim doing trick shots
    //   sparkeep     [116999-117001] cancelling a waiting spar order no longer stops the Athletic and Martial Arts gain of either Sim
    //   pingpongkeep [117002-117004] cancelling a waiting ping pong order no longer frees the place of a player or ends the score display
    //   boardkeep    [117005-117007] cancelling a waiting board breaking order no longer destroys the boards in use and the call to watchers
    //   djsocialkeep [117008-117010] a DJ social cancelled while it waited no longer starts the wait time for the next one
    //   icecreamkeep [117011-117013] cancelling a waiting ice cream order no longer destroys the ice cream already bought, nor lets the truck leave a customer
    //   fortuneodds  [117014-117016] the "always good fortune" upgrade no longer gives an unlucky Sim nothing but bad fortunes (not a Cleanup)
    //
    // Same rule as the first part: EA's Cleanup is skipped only when the order never started and there is something of another order to lose.
    // The base Cleanup always runs. What is kept belongs to an order that is still there and frees it in its own Cleanup.
    public static partial class Fixes
    {
        const int kWc2Poolkeep = 116996, kWc2Sparkeep = 116999, kWc2Pingpongkeep = 117002, kWc2Boardkeep = 117005, kWc2Djsocialkeep = 117008, kWc2Icecreamkeep = 117011, kWc2Fortuneodds = 117014;
        static readonly Type sWc2Pool = typeof(PoolTable).GetNestedType("PlayPool", kWcnAll);
        static readonly Type sWc2Spar = typeof(MartialArts).GetNestedType("Spar", kWcnAll);
        static readonly Type sWc2Ping = typeof(PingPongTable).GetNestedType("PlayPingPong", kWcnAll);
        static readonly Type sWc2Board = typeof(BoardBreaker).GetNestedType("Practice", kWcnAll);
        static readonly Type sWc2Ice = typeof(IceCreamTruck).GetNestedType("OrderIceCream", kWcnAll);
        static readonly Type sWc2Cookie = typeof(FortuneCookieMaker).GetNestedType("EatCookie", kWcnAll);
        // a field that is missing: nothing counts as lost, EA's body runs
        static readonly FieldInfo sWc2PoolPlayers = typeof(PoolTable).GetField("mPlayers", kWcnAll);
        static readonly FieldInfo sWc2PoolExpected = typeof(PoolTable).GetField("mExpectedPlayers", kWcnAll);
        static readonly FieldInfo sWc2PoolState = typeof(PoolTable).GetField("mCurrentGameState", kWcnAll);
        static readonly FieldInfo sWc2PingX = sWc2Ping != null ? sWc2Ping.GetField("mSimX", kWcnAll) : null;
        static readonly FieldInfo sWc2PingScore = typeof(PingPongTable).GetField("mXScoreVfxBack", kWcnAll);
        static readonly FieldInfo sWc2MixTimes = typeof(Sim.GiveTrackMix).GetField("mLastGiveTrackMixTimes", kWcnAll);
        static readonly FieldInfo sWc2AlbumTimes = typeof(Sim.SellRemixAlbum).GetField("mLastSellRemixAlbumTimes", kWcnAll);
        static readonly FieldInfo sWc2TalkTimes = typeof(Sim.TalkAboutDJSkill).GetField("mLastTalkAboutDJSkillTimes", kWcnAll);
        static readonly FieldInfo sWc2Bad = typeof(FortuneCookieMaker).GetField("kChanceToGetBadFortune", kWcnAll);
        static readonly FieldInfo sWc2Neutral = typeof(FortuneCookieMaker).GetField("kChanceToGetNeutralFortune", kWcnAll);

        static void ApplyWaitCancelTwo()
        {
            Patch(typeof(PoolTable).GetNestedType("PlayPool", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(Wc2PoolHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(MartialArts).GetNestedType("Spar", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(Wc2SparHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PingPongTable).GetNestedType("PlayPingPong", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(Wc2PingHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(BoardBreaker).GetNestedType("Practice", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(Wc2BoardHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sim.GiveTrackMix), "Cleanup", Type.EmptyTypes, typeof(Wc2MixHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sim.SellRemixAlbum), "Cleanup", Type.EmptyTypes, typeof(Wc2AlbumHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sim.TalkAboutDJSkill), "Cleanup", Type.EmptyTypes, typeof(Wc2TalkHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(IceCreamTruck).GetNestedType("OrderIceCream", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(Wc2IceHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(FortuneCookieMaker).GetNestedType("EatCookie", kWcnAll), "GetFortuneOutcome", new Type[] { typeof(string).MakeByRefType() }, typeof(Wc2CookieHook), "OutcomeHook", "OutcomeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The player's place in the game: kept while his other order is playing. A Sim still expected must be taken off that list by EA's body,
        // else the others wait for him for ever.
        internal static bool Wc2KeepPlayer(bool isPlayer, bool expected, bool otherPlays) { return isPlayer && !expected && otherPlays; }

        // Only bad is left when good and neutral are both ruled out: unlucky, not lucky, and the upgrade is there.
        internal static bool Wc2OnlyBad(bool unlucky, bool lucky, bool upgrade) { return unlucky && !lucky && upgrade; }

        // ---- shared --------------------------------------------------------------------------------------------------------

        // Is this Sim busy with another order of this class for the same object?
        static bool Wc2Runs(Sim a, InteractionInstance me, Type kind)
        {
            InteractionInstance c = a != null && a.InteractionQueue != null ? a.InteractionQueue.GetCurrentInteraction() : null;
            return c != null && c != me && kind.IsInstanceOfType(c) && c.Target == me.Target;
        }

        static bool Wc2InUse(InteractionInstance me, Type kind)
        {
            GameObject t = me.Target as GameObject;
            if (t == null || t.ActorsUsingMe == null) return false;
            foreach (Sim s in t.ActorsUsingMe) if (Wc2Runs(s, me, kind)) return true;
            return false;
        }

        // Called by WcnHarm (WaitCancel.cs) for the switches of this file: does EA's body undo something of another order?
        static bool Wc2Harm(string sw, InteractionInstance i)
        {
            Sim a = i.InstanceActor;
            if (a == null || i.Target == null) return false;
            switch (sw)
            {
                case "poolkeep": return Wc2PoolHarm(i, a);
                case "sparkeep": return Wc2Learns(a, i) || Wc2Learns(i.Target as Sim, i);
                case "pingpongkeep": return Wc2PingHarm(i, a);
                case "boardkeep": return Wc2InUse(i, sWc2Board);
                case "djsocialkeep": return Wc2DjHarm(i, a);
                case "icecreamkeep": return Wc2IceHarm(i, a);
                default: return false;
            }
        }

        // ---- poolkeep ------------------------------------------------------------------------------------------------------

        static bool Wc2PoolHarm(InteractionInstance i, Sim a)
        {
            if (sWc2PoolPlayers == null || sWc2PoolExpected == null || sWc2PoolState == null) return false;
            switch ((PoolTable.GameState)sWc2PoolState.GetValue(i.Target))
            {
                case PoolTable.GameState.None: return false;
                case PoolTable.GameState.PerformingForTips:
                case PoolTable.GameState.PracticingTricks:
                case PoolTable.GameState.PerformingTrick:
                    // EA's body only destroys the cue, the cup and the other props of the Sim at the table; his own order does that when it ends
                    return Wc2InUse(i, typeof(InteractionInstance));
            }
            List<Sim> players = (List<Sim>)sWc2PoolPlayers.GetValue(i.Target), expected = (List<Sim>)sWc2PoolExpected.GetValue(i.Target);
            return players != null && expected != null && Wc2KeepPlayer(players.Contains(a), expected.Contains(a), Wc2Runs(a, i, sWc2Pool));
        }

        // ---- sparkeep ------------------------------------------------------------------------------------------------------

        // The Sim is at work on something else and one of the two skills is being gained.
        static bool Wc2Learns(Sim s, InteractionInstance me)
        {
            if (s == null || s.SkillManager == null || s.InteractionQueue == null) return false;
            InteractionInstance c = s.InteractionQueue.GetCurrentInteraction();
            if (c == null || c == me) return false;
            Skill ath = s.SkillManager.GetElement(SkillNames.Athletic), art = s.SkillManager.GetElement(SkillNames.MartialArts);
            return (ath != null && ath.SkillGainRate > 0f) || (art != null && art.SkillGainRate > 0f);
        }

        // ---- pingpongkeep --------------------------------------------------------------------------------------------------

        // The first player's order puts both players on the use list. The second player's waiting order is the one that takes him off again, so EA's
        // body must run for it. An order of a first player that never started has taken nothing.
        static bool Wc2PingHarm(InteractionInstance i, Sim a)
        {
            if (sWc2PingX == null || sWc2PingScore == null || sWc2PingX.GetValue(i) != null) return false;
            if (!i.Target.IsActorUsingMe(a)) return sWc2PingScore.GetValue(i.Target) != null && Wc2InUse(i, sWc2Ping);
            foreach (InteractionInstance o in a.InteractionQueue.InteractionList)
                if (o != null && o != i && o.Target == i.Target && sWc2Ping.IsInstanceOfType(o) && sWc2PingX.GetValue(o) != null) return true;  // that one takes him off the list
            return false;
        }

        // ---- djsocialkeep --------------------------------------------------------------------------------------------------

        // EA's body writes the time only when the pair has none. That is what an order that never ran must not do.
        static bool Wc2DjHarm(InteractionInstance i, Sim a)
        {
            FieldInfo f = i is Sim.GiveTrackMix ? sWc2MixTimes : i is Sim.SellRemixAlbum ? sWc2AlbumTimes : sWc2TalkTimes;
            Sim b = i.Target as Sim;
            if (f == null || b == null || a.SimDescription == null || b.SimDescription == null) return false;
            Dictionary<ulong, Dictionary<ulong, DateAndTime>> all = f.GetValue(null) as Dictionary<ulong, Dictionary<ulong, DateAndTime>>;
            Dictionary<ulong, DateAndTime> mine;
            return all != null && !(all.TryGetValue(a.SimDescription.SimDescriptionId, out mine) && mine.ContainsKey(b.SimDescription.SimDescriptionId));
        }

        // ---- icecreamkeep --------------------------------------------------------------------------------------------------

        static bool Wc2IceHarm(InteractionInstance i, Sim a)
        {
            if (i.Cancelled && a.InteractionQueue != null && a.InteractionQueue.HasInteractionOfType(IceCreamItem.EatIceCreamMorsel.Singleton) && a.GetObjectInRightHand() != null) return true;
            IceCreamTruck t = i.Target as IceCreamTruck;
            if (t == null || !t.Flagged) return false;
            foreach (Sim s in LotManager.Actors) if (Wc2Runs(s, i, sWc2Ice)) return true;  // the truck has no use list; his order clears the flag when it ends
            return false;
        }

        public class Wc2PoolHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWc2Pool, "poolkeep", kWc2Poolkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2SparHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWc2Spar, "sparkeep", kWc2Sparkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2PingHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWc2Ping, "pingpongkeep", kWc2Pingpongkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2BoardHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWc2Board, "boardkeep", kWc2Boardkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2MixHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Sim.GiveTrackMix), "djsocialkeep", kWc2Djsocialkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2AlbumHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Sim.SellRemixAlbum), "djsocialkeep", kWc2Djsocialkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2TalkHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Sim.TalkAboutDJSkill), "djsocialkeep", kWc2Djsocialkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class Wc2IceHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWc2Ice, "icecreamkeep", kWc2Icecreamkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }

        // ---- fortuneodds ---------------------------------------------------------------------------------------------------

        // Would only bad fortunes be left for this Sim? Then bad and neutral get the weights they have on a machine without the upgrade.
        static float[] Wc2Weights(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                FortuneCookieMaker t = i.Target as FortuneCookieMaker;
                Sim a = i.InstanceActor;
                if (sWc2Bad == null || sWc2Neutral == null || t == null || t.Upgradable == null || a == null || a.BuffManager == null) return null;
                if (!Wc2OnlyBad(a.BuffManager.HasUnluckyBuff() || a.HasTrait(TraitNames.Loser), a.BuffManager.HasLuckyBuff(), t.Upgradable.AlwaysGoodFortune)) return null;
                if (!ShortcutOn("fortuneodds")) { PatchCounters()[kWc2Fortuneodds]++; return null; }
                return new float[] { 0f, (float)sWc2Bad.GetValue(null), (float)sWc2Neutral.GetValue(null) };
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWc2Fortuneodds + 2]++; }
            return null;
        }

        public class Wc2CookieHook
        {
            // EA's body for this one case, with the neutral fortune left in. The machine itself is not touched: AddElement can wait, and a save may fall into it.
            public FortuneCookieMaker.FortuneType OutcomeHook(out string fortune)
            {
                float[] w = Wc2Weights(this);
                if (w == null) return OutcomeOrig(out fortune);
                PatchCounters()[kWc2Fortuneodds + 1]++;
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim a = i.InstanceActor;
                FortuneCookieMaker.FortuneType r = (FortuneCookieMaker.FortuneType)RandomUtil.GetWeightedIndex(w);
                if (r == FortuneCookieMaker.FortuneType.Bad) a.BuffManager.AddElement(BuffNames.ForebodingFortune, Origin.FromFortuneCookie);
                fortune = ((FortuneCookieMaker)i.Target).GetRandomFortuneOfType(r);
                return a.HasTrait(TraitNames.Insane) ? (FortuneCookieMaker.FortuneType)RandomUtil.GetInt(2) : r;  // the face an Insane Sim makes is EA's own draw
            }
            public FortuneCookieMaker.FortuneType OutcomeOrig(out string fortune) { fortune = null; return FortuneCookieMaker.FortuneType.Neutral; }
        }

        // ---- harness checks (read-only) --------------------------------------------------------------------------------------

        public static object PoolkeepCheck(string what) { return Wc2Check("poolkeep", what, kWc2Poolkeep); }
        public static object SparkeepCheck(string what) { return Wc2Check("sparkeep", what, kWc2Sparkeep); }
        public static object PingpongkeepCheck(string what) { return Wc2Check("pingpongkeep", what, kWc2Pingpongkeep); }
        public static object BoardkeepCheck(string what) { return Wc2Check("boardkeep", what, kWc2Boardkeep); }
        public static object DjsocialkeepCheck(string what) { return Wc2Check("djsocialkeep", what, kWc2Djsocialkeep); }
        public static object IcecreamkeepCheck(string what) { return Wc2Check("icecreamkeep", what, kWc2Icecreamkeep); }
        public static object FortuneoddsCheck(string what) { return Wc2Check("fortuneodds", what, kWc2Fortuneodds); }

        // <Name>Check run: the pure rows of this file; result: the line of WcnCheck
        static object Wc2Check(string sw, string what, int would)
        {
            if (what != "run") return WcnCheck(sw, what, would);
            bool rows = WcnNeverStarted(0) && !WcnNeverStarted(1)
                && Wc2KeepPlayer(true, false, true) && !Wc2KeepPlayer(false, false, true) && !Wc2KeepPlayer(true, true, true) && !Wc2KeepPlayer(true, false, false)
                && Wc2OnlyBad(true, false, true) && !Wc2OnlyBad(false, false, true) && !Wc2OnlyBad(true, true, true) && !Wc2OnlyBad(true, false, false);
            bool on = ShortcutOn(sw);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
