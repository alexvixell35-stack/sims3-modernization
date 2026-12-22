using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Bands, party games, hot tubs and dance floors (docs/7902). Fourteen switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters: would / fixed / errors.
    //   serenadepiano    [67100-67102] a serenade at a piano or keyboard throws instead of playing: it has no jig, and EA reads the jig's amp.
    //   jamownkeep       [67103-67105] a jam guest whose first try fails can later take an instrument of the house and destroy it.
    //   bandgone         [67106-67108] a band member who left town keeps the place in the band for good.
    //   resetusers       [67109-67111] a reset of a shuffleboard or gift pile leaves its users on the use list; they can never play again.
    //   gamespectator    [67112-67114] shuffleboard and gnubb count watchers as beaten opponents.
    //   pausedbuffreset  [67115-67117] the bubble bar's and the hot tub's paused moodlet stays paused when the Sim is reset there.
    //   arcadefreehome   [67118-67120] a household without money cannot use its own free arcade machine.
    //   dancefloornear   [67121-67123] EA's rule that a floor right next to the music goes first has no return.
    //   dancemusiconce   [67124-67126] every dancer searches the room for music on every tick. fixed = searches saved.
    //   bubblewatchend   [67127-67129] Sims go on watching a bubble bar nobody uses.
    //   lightsafterreset [67130-67132] a reset hot tub or half pipe loses its day and night light alarms for good.
    //   foosballstuck    [67133-67135] a Sim reset on the way to the foosball table blocks every later change of sides.
    //   kegstandself     [67136-67138] an autonomous keg stand can pick the Sim itself as the helper.
    //   kegstandreset    [67139-67141] a Sim reset in a keg stand leaves the keg marked as busy; its watchers cheer on without end.
    // 67142-67149 spare.
    public static partial class Fixes
    {
        const int kLnpPiano = 67100, kLnpJam = 67103, kLnpBand = 67106, kLnpUsers = 67109, kLnpWatch = 67112, kLnpBuff = 67115, kLnpArcade = 67118,
            kLnpNear = 67121, kLnpMusic = 67124, kLnpBubble = 67127, kLnpLights = 67130, kLnpFoos = 67133, kLnpKegSelf = 67136, kLnpKegReset = 67139;
        const BindingFlags kLnpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sLnpSerenade = typeof(BandInstrument).GetNestedType("Serenade", kLnpAll), sLnpJoin = typeof(BandInstrumentSituation).GetNestedType("JoinJammingSession", kLnpAll),
            sLnpReset = typeof(GameObject).GetNestedType("ResetInformation", kLnpAll), sLnpBlow = typeof(BubbleBar).GetNestedType("BlowBubbles", kLnpAll),
            sLnpWatch = typeof(BubbleBar).GetNestedType("Watch", kLnpAll), sLnpKeg = typeof(JuiceKeg).GetNestedType("KegStand", kLnpAll);
        static readonly FieldInfo sLnpJig = LnpField(sLnpSerenade, "mJig"), sLnpUse = LnpField(sLnpJoin, "mInstrumentToUse"), sLnpKill = LnpField(sLnpJoin, "mbDestroyInstrumentWhenDone"),
            sLnpFromInv = LnpField(sLnpJoin, "mbInstrumentFromInventory"), sLnpBand = LnpField(typeof(RockBand), "mBandInfo"), sLnpIds = LnpField(typeof(RockBandInfo), "mBandMemberIds"),
            sLnpBuff = LnpField(sLnpBlow, "mBuffName"), sLnpPosSim = LnpField(typeof(HotTubPosture), "mSim"), sLnpKegSim = LnpField(typeof(JuiceKeg), "mSimDescId"),
            sLnpKegOn = LnpField(typeof(JuiceKeg), "mIsKegStandActive"), sLnpKegTime = LnpField(sLnpKeg, "mTimePassed");
        static readonly MethodInfo sLnpAddReset = sLnpReset == null ? null : sLnpReset.GetMethod("AddObjectToReset", kLnpAll);

        static FieldInfo LnpField(Type t, string f) { return t == null ? null : t.GetField(f, kLnpAll); }

        static bool LnpAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool LnpHas(string sw, params MemberInfo[] m)
        {
            if (Array.IndexOf(m, null) < 0) return true;
            AppliedLog().Add(sw + ": a member of EA's class was not found, not patched");
            return false;
        }

        // ---- pure rules (rows in PlayFixesChecks.cs) ----
        // is this band member gone for good? full = the Sim is in this world; mini = EA still keeps a short record of it
        internal static bool LnpGone(bool full, bool mini, bool homeWorld, bool miniOfThisWorld) { return !full && (!mini || homeWorld && miniOfThisWorld); }
        // EA's order of two dance floors, with the first rule returning: 1 = the first goes later
        internal static int LnpFloorOrder(bool nearA, bool nearB, float distA, float distB, bool full, int overA, int overB)
        {
            if (nearA != nearB) return nearA ? -1 : 1;
            return nearA || !full ? distA.CompareTo(distB) : overA.CompareTo(overB);
        }

        static void ApplyPlayFixes()
        {
            if (ShortcutOn("serenadepiano") && LnpHas("serenadepiano", sLnpSerenade, sLnpJig))
                Patch(sLnpSerenade, "SoundControl", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(LnpSoundHook), "SoundHook", "SoundOrig");
            if (ShortcutOn("jamownkeep") && LnpHas("jamownkeep", sLnpJoin, sLnpUse, sLnpKill, sLnpFromInv))
                Patch(sLnpJoin, "TryToJoinJam", Type.EmptyTypes, typeof(LnpJamHook), "JoinHook", "JoinOrig");
            if (ShortcutOn("bandgone") && LnpHas("bandgone", sLnpBand, sLnpIds))
            {
                Patch(typeof(RockBand), "IsBandFull", Type.EmptyTypes, typeof(LnpFullHook), "FullHook", "FullOrig");
                Patch(typeof(RockBand), "GetBandMembers", Type.EmptyTypes, typeof(LnpMembersHook), "MembersHook", "MembersOrig");
            }
            if (ShortcutOn("resetusers") && LnpHas("resetusers", sLnpReset, sLnpAddReset))
            {
                Patch(typeof(Shuffleboard), "DoReset", new Type[] { sLnpReset }, typeof(LnpShuffleResetHook), "ResetHook", "ResetOrig");
                Patch(typeof(GiftPile), "DoReset", new Type[] { sLnpReset }, typeof(LnpGiftResetHook), "ResetHook", "ResetOrig");
                Patch(typeof(Shuffleboard), "Quit", new Type[] { typeof(Sim) }, typeof(LnpQuitHook), "QuitHook", "QuitOrig");
            }
            if (ShortcutOn("gamespectator"))
            {
                Patch(typeof(Shuffleboard), "SendGameEvents", null, typeof(LnpShuffleEventsHook), "EventsHook", "EventsOrig");
                Patch(typeof(GnubbField), "SendGameEvents", null, typeof(LnpGnubbEventsHook), "EventsHook", "EventsOrig");
            }
            if (ShortcutOn("pausedbuffreset") && LnpHas("pausedbuffreset", sLnpBlow, sLnpBuff, sLnpPosSim))
            {
                Patch(sLnpBlow, "Cleanup", Type.EmptyTypes, typeof(LnpBlowHook), "CleanHook", "CleanOrig");
                Patch(typeof(HotTubPosture), "OnExitPosture", Type.EmptyTypes, typeof(LnpTubHook), "ExitHook", "ExitOrig");
            }
            if (ShortcutOn("arcadefreehome"))
            {
                Type a = LnpDef(typeof(ArcadeMachineBase)), c = LnpDef(typeof(CocktailTableArcadeMachine));
                if (LnpHas("arcadefreehome", a, c))
                {
                    Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
                    Patch(a, "Test", new Type[] { typeof(Sim), typeof(ArcadeMachineBase), typeof(bool), tip }, typeof(LnpArcadeHook), "TestHook", "TestOrig");
                    Patch(c, "Test", new Type[] { typeof(Sim), typeof(CocktailTableArcadeMachine), typeof(bool), tip }, typeof(LnpTableHook), "TestHook", "TestOrig");
                }
            }
            if (ShortcutOn("dancefloornear")) Patch(typeof(DanceFloor), "GetDanceFloorsNearObject", new Type[] { typeof(IDanceable) }, typeof(LnpNearHook), "NearHook", "NearOrig");
            if (ShortcutOn("dancemusiconce")) Patch(typeof(DanceFloor), "GetCanDanceOnFloor", null, typeof(LnpMusicHook), "MusicHook", "MusicOrig");
            if (ShortcutOn("bubblewatchend") && LnpHas("bubblewatchend", sLnpWatch)) Patch(sLnpWatch, "Loop", null, typeof(LnpWatchHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("lightsafterreset") && LnpHas("lightsafterreset", sLnpReset))
            {
                Patch(typeof(HotTubBase), "DoReset", new Type[] { sLnpReset }, typeof(LnpTubLightHook), "ResetHook", "ResetOrig");
                Patch(typeof(HotTubBase), "OnStartup", Type.EmptyTypes, typeof(LnpTubLightHook), "StartHook", "StartOrig");
                Patch(typeof(HalfPipe), "DoReset", new Type[] { sLnpReset }, typeof(LnpPipeLightHook), "ResetHook", "ResetOrig");
                Patch(typeof(HalfPipe), "OnStartup", Type.EmptyTypes, typeof(LnpPipeLightHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("foosballstuck")) Patch(typeof(FoosballTable), "StopPlaying", new Type[] { typeof(Sim) }, typeof(LnpFoosHook), "StopHook", "StopOrig");
            if (ShortcutOn("kegstandself") && LnpHas("kegstandself", sLnpKeg, sLnpKegSim)) Patch(sLnpKeg, "ConfigureInteraction", Type.EmptyTypes, typeof(LnpKegPickHook), "PickHook", "PickOrig");
            if (ShortcutOn("kegstandreset") && LnpHas("kegstandreset", sLnpKeg, sLnpKegOn, sLnpKegTime)) Patch(sLnpKeg, "Cleanup", Type.EmptyTypes, typeof(LnpKegCleanHook), "CleanHook", "CleanOrig");
        }

        static Type LnpDef(Type machine)
        {
            Type play = machine.GetNestedType("PlayGame", kLnpAll);
            return play == null ? null : play.GetNestedType("Definition", kLnpAll);
        }

        // ---- serenadepiano ----
        static object sLnpNoAmp;  // a jig without an amp, for the length of EA's call; never placed, never drawn
        public class LnpSoundHook
        {
            public void SoundHook(StateMachineClient smc, IEvent evt)
            {
                object me = this;
                bool bare = sLnpJig.GetValue(me) == null && LnpAct("serenadepiano", kLnpPiano);
                if (!bare) { SoundOrig(smc, evt); return; }
                if (sLnpNoAmp == null) sLnpNoAmp = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(sLnpJig.FieldType);
                sLnpJig.SetValue(me, sLnpNoAmp);
                try { SoundOrig(smc, evt); }
                finally { sLnpJig.SetValue(me, null); }
            }
            public void SoundOrig(StateMachineClient smc, IEvent evt) { }
        }

        // ---- jamownkeep ----
        public class LnpJamHook
        {
            public bool JoinHook()
            {
                object me = this;
                bool lent = (bool)sLnpKill.GetValue(me);
                BandInstrument old = lent ? (BandInstrument)sLnpUse.GetValue(me) : null;  // the temporary instrument of an earlier try
                bool on = ShortcutOn("jamownkeep");
                if (on)
                {
                    // each try says anew what it has taken
                    sLnpKill.SetValue(me, false);
                    sLnpFromInv.SetValue(me, false);
                }
                bool r = JoinOrig();
                BandInstrument now = (BandInstrument)sLnpUse.GetValue(me);
                if (old == null) return r;
                if (now == old)
                {
                    if (on) { sLnpKill.SetValue(me, true); sLnpFromInv.SetValue(me, true); }
                    return r;
                }
                PatchCounters()[on ? kLnpJam + 1 : kLnpJam]++;
                if (on && !old.HasBeenDestroyed)
                {
                    Inventory inv = old.InInventory ? Inventory.ParentInventory(old) : null;
                    if (inv != null) inv.RemoveByForce(old);
                    old.Destroy();
                }
                return r;
            }
            public bool JoinOrig() { return false; }
        }

        // ---- bandgone ----
        static void LnpBandCheck(RockBand skill)
        {
            RockBandInfo band = (RockBandInfo)sLnpBand.GetValue(skill);
            List<ulong> ids = band == null ? null : (List<ulong>)sLnpIds.GetValue(band);
            if (ids == null) return;
            bool home = !GameStates.IsOnVacation && GameUtils.GetCurrentWorldType() == WorldType.Base;
            foreach (ulong id in ids.ToArray())
            {
                if (SimDescription.Find(id) != null) continue;
                MiniSimDescription mini = MiniSimDescription.Find(id);
                if (!LnpGone(false, mini != null, home, mini != null && mini.HomeWorld == GameUtils.GetCurrentWorld())) continue;
                if (LnpAct("bandgone", kLnpBand)) band.RemoveBandMember(id);  // EA's: a band of one breaks up
            }
        }
        public class LnpFullHook
        {
            public bool FullHook() { LnpBandCheck((RockBand)(object)this); return FullOrig(); }
            public bool FullOrig() { return false; }
        }
        public class LnpMembersHook
        {
            public List<SimDescription> MembersHook() { LnpBandCheck((RockBand)(object)this); return MembersOrig(); }
            public List<SimDescription> MembersOrig() { return null; }
        }

        // ---- resetusers ----
        // what GameObject.DoReset does with the Sims of an object; these classes do not call it
        static void LnpResetUsers(GameObject o, object info)
        {
            if (o.ActorsUsingMe.Count == 0 || !LnpAct("resetusers", kLnpUsers)) return;
            List<Sim> all = new List<Sim>(o.ActorsUsingMe);
            o.ActorsUsingMe.Clear();
            foreach (Sim s in new List<Sim>(o.ReferenceList))
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.PurgeInteractions(o);
                if (!all.Contains(s)) all.Add(s);
            }
            foreach (Sim s in all) if (s != null && !s.HasBeenDestroyed) sLnpAddReset.Invoke(info, new object[] { s });
        }
        public class LnpShuffleResetHook
        {
            public void ResetHook(object info) { ResetOrig(info); LnpResetUsers((GameObject)(object)this, info); }
            public void ResetOrig(object info) { }
        }
        public class LnpGiftResetHook
        {
            public void ResetHook(object info) { ResetOrig(info); LnpResetUsers((GameObject)(object)this, info); }
            public void ResetOrig(object info) { }
        }
        public class LnpQuitHook
        {
            public void QuitHook(Sim s)
            {
                QuitOrig(s);
                GameObject me = (GameObject)(object)this;
                if (me.ActorsUsingMe.Contains(s) && LnpAct("resetusers", kLnpUsers)) me.ActorsUsingMe.Remove(s);  // EA does this only for a Sim it finds in a team
            }
            public void QuitOrig(Sim s) { }
        }

        // ---- gamespectator ----
        // The Sims without a team, taken off the reference list for the length of EA's loop over it; null = nobody.
        static List<Sim> LnpHideWatchers(Type t, GameObject game)
        {
            List<Sim> players = new List<Sim>();
            System.Collections.IEnumerable teams = (System.Collections.IEnumerable)t.GetField("mTeams", kLnpAll).GetValue(game);
            if (teams == null) return null;
            foreach (object team in teams) players.AddRange((List<Sim>)team.GetType().GetField("Sims", kLnpAll).GetValue(team));
            List<Sim> all = new List<Sim>(game.ReferenceList);
            bool any = false;
            foreach (Sim s in all) if (!players.Contains(s)) any = true;
            if (!any || !LnpAct("gamespectator", kLnpWatch)) return null;
            for (int i = game.ReferenceList.Count - 1; i >= 0; i--) if (!players.Contains(game.ReferenceList[i])) game.ReferenceList.RemoveAt(i);
            return all;
        }
        static void LnpShowWatchers(GameObject game, List<Sim> all)
        {
            if (all == null) return;
            game.ReferenceList.Clear();
            game.ReferenceList.AddRange(all);
        }
        public class LnpShuffleEventsHook
        {
            public void EventsHook(Sim actor, object team, bool sting)
            {
                GameObject me = (GameObject)(object)this;
                List<Sim> all = LnpHideWatchers(typeof(Shuffleboard), me);
                try { EventsOrig(actor, team, sting); }
                finally { LnpShowWatchers(me, all); }
            }
            public void EventsOrig(Sim actor, object team, bool sting) { }
        }
        public class LnpGnubbEventsHook
        {
            public void EventsHook(Sim actor, object team, bool sting)
            {
                GameObject me = (GameObject)(object)this;
                List<Sim> all = LnpHideWatchers(typeof(GnubbField), me);
                try { EventsOrig(actor, team, sting); }
                finally { LnpShowWatchers(me, all); }
            }
            public void EventsOrig(Sim actor, object team, bool sting) { }
        }

        // ---- pausedbuffreset ----
        static void LnpUnpause(Sim s, BuffNames b)
        {
            BuffInstance i = s == null || s.BuffManager == null || b == BuffNames.Undefined ? null : s.BuffManager.GetElement(b);
            if (i != null && i.mTimeoutPaused && LnpAct("pausedbuffreset", kLnpBuff)) s.BuffManager.UnpauseBuff(b);
        }
        public class LnpBlowHook
        {
            public void CleanHook()
            {
                LnpUnpause(((Interaction<Sim, BubbleBar>)(object)this).Actor, (BuffNames)sLnpBuff.GetValue(this));  // EA does it at the end of Run only
                CleanOrig();
            }
            public void CleanOrig() { }
        }
        public class LnpTubHook
        {
            public void ExitHook()
            {
                Sim s = (Sim)sLnpPosSim.GetValue(this);
                // a change of seat is a new posture in the same water; Get Out does it itself
                if (s != null && !(s.CurrentInteraction is HotTubBase.ChangeSeat) && !(s.CurrentInteraction is HotTubBase.GetOut)) LnpUnpause(s, BuffNames.Hydrophobic);
                ExitOrig();
            }
            public void ExitOrig() { }
        }

        // ---- arcadefreehome ----
        static bool LnpFree(Sim a, GameObject machine, bool auto, int cost, ref GreyedOutTooltipCallback tip)
        {
            if (tip == null || a.FamilyFunds >= cost || !machine.LotCurrent.IsResidentialLot || !LnpAct("arcadefreehome", kLnpArcade)) return false;
            tip = null;
            return true;
        }
        static int LnpCost(Type t) { return Convert.ToInt32(t.GetField("kCostOfGame", kLnpAll).GetValue(null)); }
        public class LnpArcadeHook
        {
            // the money is EA's last question here
            public bool TestHook(Sim a, ArcadeMachineBase m, bool auto, ref GreyedOutTooltipCallback tip) { return TestOrig(a, m, auto, ref tip) || LnpFree(a, m, auto, LnpCost(typeof(ArcadeMachineBase)), ref tip); }
            public bool TestOrig(Sim a, ArcadeMachineBase m, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
        public class LnpTableHook
        {
            public bool TestHook(Sim a, CocktailTableArcadeMachine m, bool auto, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, m, auto, ref tip)) return true;
                int cost = LnpCost(typeof(CocktailTableArcadeMachine));
                if (!LnpFree(a, m, auto, cost, ref tip)) return false;
                // EA asks for a seat after the money: ask again with the price in the family's hands
                int lent = cost - a.FamilyFunds;
                a.Household.SetFamilyFunds(a.FamilyFunds + lent);
                try { return TestOrig(a, m, auto, ref tip); }
                finally { a.Household.SetFamilyFunds(a.FamilyFunds - lent); }
            }
            public bool TestOrig(Sim a, CocktailTableArcadeMachine m, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- dancefloornear ----
        class LnpFloor { public DanceFloor Floor; public float Dist; public bool Near, Full; public int Over; }
        public class LnpNearHook
        {
            public static List<DanceFloor> NearHook(IDanceable music)
            {
                List<DanceFloor> l = NearOrig(music);
                if (l == null || l.Count < 2) return l;
                List<LnpFloor> f = new List<LnpFloor>();
                MethodInfo full = typeof(DanceFloor).GetMethod("IsAtCapacity", kLnpAll), over = typeof(DanceFloor).GetMethod("OverCapacityAmount", kLnpAll);
                foreach (DanceFloor d in l)
                {
                    LnpFloor x = new LnpFloor();
                    x.Floor = d;
                    x.Dist = (d.Position - music.Position).LengthSqr();
                    float len = d.TuningDanceFloor.Length;
                    x.Near = x.Dist < len * len * 0.5f;
                    x.Full = (bool)full.Invoke(d, null);
                    x.Over = (int)over.Invoke(d, null);
                    f.Add(x);
                }
                f.Sort(delegate(LnpFloor a, LnpFloor b) { return LnpFloorOrder(a.Near, b.Near, a.Dist, b.Dist, a.Full || b.Full, a.Over, b.Over); });
                bool same = true;
                for (int i = 0; i < l.Count; i++) if (f[i].Floor != l[i]) same = false;
                if (same || !LnpAct("dancefloornear", kLnpNear)) return l;
                for (int i = 0; i < l.Count; i++) l[i] = f[i].Floor;
                return l;
            }
            public static List<DanceFloor> NearOrig(IDanceable music) { return null; }
        }

        // ---- dancemusiconce ----
        struct LnpMusic { public long Until; public bool Dance, Club, Slow; }
        static readonly Dictionary<ObjectGuid, LnpMusic> sLnpMusic = new Dictionary<ObjectGuid, LnpMusic>();
        public class LnpMusicHook
        {
            public void MusicHook(out bool dance, out bool club, out bool slow)
            {
                ObjectGuid id = ((GameObject)(object)this).ObjectId;
                long now = SimClock.CurrentTicks;
                LnpMusic m;
                // Only music that plays is remembered, for one sim-minute: a dance starts as soon as before and ends a minute later at most.
                if (sLnpMusic.TryGetValue(id, out m) && now < m.Until && m.Until - now <= SimClock.ConvertToTicks(1f, TimeUnit.Minutes) && LnpAct("dancemusiconce", kLnpMusic))
                {
                    dance = m.Dance; club = m.Club; slow = m.Slow;
                    return;
                }
                MusicOrig(out dance, out club, out slow);
                if (!dance || !club) { sLnpMusic.Remove(id); return; }
                if (sLnpMusic.Count > 64) sLnpMusic.Clear();
                m.Until = now + SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
                m.Dance = dance; m.Club = club; m.Slow = slow;
                sLnpMusic[id] = m;
            }
            public void MusicOrig(out bool dance, out bool club, out bool slow) { dance = club = slow = false; }
        }

        // ---- bubblewatchend ----
        public class LnpWatchHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                Interaction<Sim, BubbleBar> me = (Interaction<Sim, BubbleBar>)(object)this;
                // an order of the player goes on until the player ends it
                if (me.Autonomous && me.Target.ActorsUsingMe.Count == 0 && LnpAct("bubblewatchend", kLnpBubble)) me.Actor.AddExitReason(ExitReason.Finished);
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // ---- lightsafterreset ----
        static readonly string[] kLnpLightFields = { "mTurnOnLightsAlarm", "mTurnOffLightsAlarm" };
        // EA's reset removes both alarms and nothing sets them again. They are of the kind that outlives a reset, so they are put aside for its length.
        static AlarmHandle[] LnpHideLights(Type t, object o)
        {
            AlarmHandle[] h = new AlarmHandle[2];
            bool any = false;
            for (int i = 0; i < 2; i++) { h[i] = (AlarmHandle)t.GetField(kLnpLightFields[i], kLnpAll).GetValue(o); if (h[i] != AlarmHandle.kInvalidHandle) any = true; }
            if (!any || !LnpAct("lightsafterreset", kLnpLights)) return null;
            for (int i = 0; i < 2; i++) t.GetField(kLnpLightFields[i], kLnpAll).SetValue(o, AlarmHandle.kInvalidHandle);
            return h;
        }
        static void LnpShowLights(Type t, object o, AlarmHandle[] h)
        {
            if (h != null) for (int i = 0; i < 2; i++) t.GetField(kLnpLightFields[i], kLnpAll).SetValue(o, h[i]);
        }
        // a save in which they are lost already: the same alarms as in OnCreation
        static void LnpRearm(Type t, GameObject o, string on, string off)
        {
            FieldInfo a = t.GetField(kLnpLightFields[0], kLnpAll), b = t.GetField(kLnpLightFields[1], kLnpAll);
            if ((AlarmHandle)a.GetValue(o) != AlarmHandle.kInvalidHandle || (AlarmHandle)b.GetValue(o) != AlarmHandle.kInvalidHandle || !LnpAct("lightsafterreset", kLnpLights)) return;
            float dawn = World.GetSunriseTime() + (float)t.GetField("kTimeToTurnOffLightsDelta", kLnpAll).GetValue(null), dusk = World.GetSunsetTime() + (float)t.GetField("kTimeToTurnOnLightsDelta", kLnpAll).GetValue(null);
            a.SetValue(o, o.AddAlarmDay(dusk, DaysOfTheWeek.All, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), o, t.GetMethod(on, kLnpAll)), "Turn lights on", AlarmType.AlwaysPersisted));
            b.SetValue(o, o.AddAlarmDay(dawn, DaysOfTheWeek.All, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), o, t.GetMethod(off, kLnpAll)), "Turn lights off", AlarmType.AlwaysPersisted));
        }
        public class LnpTubLightHook
        {
            public void ResetHook(object info)
            {
                AlarmHandle[] h = LnpHideLights(typeof(HotTubBase), this);
                try { ResetOrig(info); }
                finally { LnpShowLights(typeof(HotTubBase), this, h); }
            }
            public void ResetOrig(object info) { }
            public void StartHook() { StartOrig(); LnpRearm(typeof(HotTubBase), (GameObject)(object)this, "TurnOnLightsAlarmCallback", "TurnOffLightsAlarmCallback"); }
            public void StartOrig() { }
        }
        public class LnpPipeLightHook
        {
            public void ResetHook(object info)
            {
                AlarmHandle[] h = LnpHideLights(typeof(HalfPipe), this);
                try { ResetOrig(info); }
                finally { LnpShowLights(typeof(HalfPipe), this, h); }
            }
            public void ResetOrig(object info) { }
            public void StartHook() { StartOrig(); LnpRearm(typeof(HalfPipe), (GameObject)(object)this, "TurnOnLights", "TurnOffLights"); }
            public void StartOrig() { }
        }

        // ---- foosballstuck ----
        public class LnpFoosHook
        {
            public void StopHook(Sim s)
            {
                StopOrig(s);
                FoosballTable me = (FoosballTable)(object)this;
                if (me.UseCount != 0) return;
                int coming = 0;
                foreach (Sim r in me.ReferenceList) if (r != s && r.CurrentInteraction is FoosballTable.PlayFoosballInteraction && r.CurrentInteraction.Target == me) coming++;
                // an empty table: nobody changes sides, and only Sims with a running game order can be on their way
                if (!me.SwitchTeamIsInProgress && me.NumSimsRoutingToTable <= coming || !LnpAct("foosballstuck", kLnpFoos)) return;
                me.SwitchTeamIsInProgress = false;
                me.NumSimsRoutingToTable = Math.Min(me.NumSimsRoutingToTable, coming);
            }
            public void StopOrig(Sim s) { }
        }

        // ---- kegstandself, kegstandreset ----
        public class LnpKegPickHook
        {
            public void PickHook()
            {
                PickOrig();
                Interaction<Sim, JuiceKeg> me = (Interaction<Sim, JuiceKeg>)(object)this;
                if (!me.Autonomous || (ulong)sLnpKegSim.GetValue(me.Target) != me.Actor.SimDescription.SimDescriptionId) return;
                List<Sim> l = JuiceKeg.GetSims(me.Actor, me.Target.LotCurrent);
                l.Remove(me.Actor);
                if (l.Count > 0 && LnpAct("kegstandself", kLnpKegSelf)) sLnpKegSim.SetValue(me.Target, l[RandomUtil.GetInt(l.Count - 1)].SimDescription.SimDescriptionId);
            }
            public void PickOrig() { }
        }
        public class LnpKegCleanHook
        {
            public void CleanHook()
            {
                Interaction<Sim, JuiceKeg> me = (Interaction<Sim, JuiceKeg>)(object)this;
                // this stand had begun, and Run did not get to the line that ends it
                if (me.Target != null && (float)sLnpKegTime.GetValue(me) > 0f && (bool)sLnpKegOn.GetValue(me.Target) && LnpAct("kegstandreset", kLnpKegReset)) sLnpKegOn.SetValue(me.Target, false);
                CleanOrig();
            }
            public void CleanOrig() { }
        }
    }
}
