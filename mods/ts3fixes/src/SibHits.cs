using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Utilities;
using System.Collections.Generic;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/967: confirmed bugs from the 2026-12-04 sibling-rule hits (listener-field-overwrite, global-listener-instance),
    // all default off. Pure decisions in SibHitsCore.cs (offline: tools/selftest/sibhits).
    //
    // tvdisclisten / tvdisclistenhh [verified, decompiled TV.SetHomeMovieDataDisc / SetDataDiscDisposedListener /
    //   DataDiscDisposedDelegate]: picking a home movie stores a new kEventObjectDisposed listener on that disc in
    //   mDataDiscDisposed without removing the one already there (only RemoveHomeMovieDataDisc removes). After disc A then
    //   disc B, A's listener stays; when A is later deleted (sold, trashed), the handler only asks whether the TV has some
    //   movie, so it clears mHomeMovie (disc B), orphans B's listener (field nulled, listener still registered) and turns
    //   the TV off mid-movie. The same disc picked twice adds a second listener on it. Each listener also keeps the TV
    //   reachable after the TV is gone. Fix: before EA's SetDataDiscDisposedListener, the earlier listener is removed
    //   (EA's EventTracker.RemoveListener) and the field cleared; EA then adds the one it means to have.
    //   Scope by the TV's lot: other lots with tvdisclisten, the active lot / active household's lot / no lot with the hh
    //   switch. Counters [6420] earlier listeners removed, [6421] household TV skipped (hh off), [6422] errors.
    // fryertarget / fryertargethh [verified, decompiled Sims3.Store.Objects.DeepFryerVegas.OnStartup /
    //   OnFritterGotIceCream, IceCreamMaker MakeIceCreamFritterEventHandler, EventTracker.ProcessEvent]: every
    //   DeepFryerVegas registers a global listener for the "fritter got its ice cream" event (287454023). The ice cream maker
    //   sends it with the closest fryer as the event target, but OnFritterGotIceCream never reads the target (its other
    //   handlers do): every fryer in the world destroys the food in its container and makes a fritter, and a fryer with no
    //   container throws a NullReferenceException. EventTracker.ProcessEvent catches a throwing handler by removing its
    //   listener, so that fryer never gets a fritter again this session when it is the closest one. Fix: the handler of a
    //   fryer that is not the event's target returns Keep at once; the target fryer (or every fryer when the event has no
    //   target, EA's path) runs EA's handler. Scope by the fryer's lot or the cooking Sim: household with the hh switch.
    //   Counters [6423] other fryers skipped, [6424] household skipped (hh off), [6425] errors.
    // lineswitchaio (LineSwitch.cs, docs/967 §4): lineswitch's free-twin rule for AllInOneBathroom and SonicShower lines.
    //   Counter [6426] future-bath waits tracked.
    // weatherstonestuck / weatherstonestuckhh [verified, decompiled WeatherStone.AnimateChangeWeatherStoneState /
    //   OnWeatherStarted / OnWeatherStopped / OnMidnightReset / DoReset, SeasonsManager.WeatherManager.ForceRequestWeather /
    //   UpdateCurrentWeather]: after a successful summon the stone asks for its weather as the weather manager's pending
    //   forced weather and waits (global kWeatherStarted listener) for that weather to start; only then does it wait for a
    //   stop and go to Resting, and only Resting becomes ReadyForSummoning at midnight. The pending forced weather is one
    //   field: a later forced request (reward weather machine, UFO, time-travel changes) before the current weather has
    //   stopped replaces it, the summoned weather never starts, and the stone stays after-summon (eyes glowing, every summon
    //   greyed out) with its listener for good; only a reset of the stone ends it. Fix: at the stone's own midnight check,
    //   after EA's, a stone that is after a successful summon, still waits on its listener, and whose summoned weather is
    //   neither the current weather nor the pending forced one has the listener removed and goes to Resting the way EA's
    //   OnWeatherStopped does (the next midnight makes it ready). Scope by the summoning Sim (unknown = household).
    //   Counters [6427] stones freed, [6428] household skipped (hh off), [6429] errors.
    // fertilitybuff / fertilitybuffhh [verified, decompiled Sims3.Store.Objects.MassageTable+HighFertilityStore, BuffManager
    //   (buff.CreateBuffInstance: one Buff object per buff type, shared by every Sim), Pregnancy (kNewBaby carries the baby,
    //   kNewOffspring each parent)]: the massage table's high-fertility buff gives the Fertility Treatment trait until the Sim
    //   has a baby, but keeps that state on the shared Buff object: one mPregoSim (a second Sim's buff replaces the first,
    //   who then keeps the trait for good), one mAlreadyHadTrait that is never set back to false (after one Sim that already
    //   had the trait, every later Sim keeps the granted trait for good), and a global kNewBaby listener that removes the
    //   trait from mPregoSim at any baby born anywhere. Fix: for Sims in scope EA's OnAddition is replaced by the same steps
    //   per Sim (grant the trait only when the Sim lacks it, record that Sim) and one listener on kNewOffspring removes it
    //   from a recorded Sim at its own new offspring. Not saved (EA keeps mPregoSim only in memory too). Scope by the buffed
    //   Sim. Counters [6430] trait granted, [6431] removed at own offspring, [6432] Sim already had it, [6433] errors,
    //   [6434] records dropped (description gone), [6435] household, selected or unknown-scope Sim left to EA's own code.
    //   Household rule (docs/967 §6.1, 2026-12-20): the trait is save data, so household, selected and unknown-scope Sims
    //   (IsPlayerSim: HouseholdExempt without its HouseholdToo lift, which never lifts a save change) keep EA's own
    //   OnAddition (AddOrig) and are never recorded; a recorded Sim that is in that scope at its offspring keeps the trait
    //   (EA's own listener decides, as for any Sim EA's body saw). fertilitybuffhh is no longer read. Only with buffstate
    //   off: buffstate on hands every Sim to BsFertHook (AddOrig) as before.
    public static partial class Fixes
    {
        const int kShWsFreed = 6427, kShWsHhSkip = 6428, kShWsErr = 6429, kShFbGrant = 6430, kShFbRemoved = 6431, kShFbHad = 6432, kShFbErr = 6433, kShFbPruned = 6434;
        const int kShFbPlayerEa = 6435;  // fertilitybuff: household, selected or unknown-scope Sim left to EA's own code (docs/967 §6.1)
        const int kShTvDropped = 6420, kShTvHhSkip = 6421, kShTvErr = 6422, kShFryerSkip = 6423, kShFryerHhSkip = 6424, kShFryerErr = 6425;
        internal const int kShAioWaits = 6426;

        static readonly FieldInfo sShTvL = typeof(TV).GetField("mDataDiscDisposed", kInstAll);
        static readonly FieldInfo sWsState = typeof(WeatherStone).GetField("mWeatherStoneState", kInstAll);
        static readonly FieldInfo sWsType = typeof(WeatherStone).GetField("mSummonWeatherType", kInstAll);
        static readonly FieldInfo sWsL = typeof(WeatherStone).GetField("mWeatherChangedEventListener", kInstAll);
        static readonly FieldInfo sWsWho = typeof(WeatherStone).GetField("mSummoningSimDescriptionId", kInstAll);
        static readonly MethodInfo sWsWeatherOf = typeof(WeatherStone).GetMethod("GetWeatherFromSummonWeatherType", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly MethodInfo sWsAnimate = typeof(WeatherStone).GetMethod("AnimateChangeWeatherStoneState", kInstAll);
        // weatherstonerelisten (Scan85.cs) swaps AnimateChangeWeatherStoneState, so MethodInfo.Invoke with a target throws
        // (EaFixes.cs PrefRemoveFn); a bound delegate runs the swapped body with `this` = the stone (private, non-virtual)
        delegate void WsAnimateFn(bool yield, WeatherStone.WeatherStoneState state);
        static readonly FieldInfo sWsInst = typeof(SeasonsManager).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sWsMgr = typeof(SeasonsManager).GetField("mWeatherManager", kInstAll);
        static readonly FieldInfo sWsForced = ShNested(typeof(SeasonsManager), "WeatherManager", "mForcedWeather");
        static readonly Dictionary<ulong, bool> sFbRec = new Dictionary<ulong, bool>();
        static EventListener sFbListener;
        static object sFbTracker;

        static FieldInfo ShNested(Type t, string nested, string field)
        {
            Type n = t.GetNestedType(nested, BindingFlags.NonPublic | BindingFlags.Public);
            return n == null ? null : n.GetField(field, kInstAll);
        }

        static void ApplySibHits()
        {
            string miss = sShTvL == null ? "TV.mDataDiscDisposed " : "";
            if (miss.Length > 0) AppliedLog().Add("sibhits (docs/967): not found, those parts not patched: " + miss.Trim());
            if (sShTvL != null) Patch(typeof(TV), "SetDataDiscDisposedListener", Type.EmptyTypes, typeof(ShTvHook), "SetHook", "SetOrig");
            Patch(typeof(DeepFryerVegas), "OnFritterGotIceCream", new Type[] { typeof(Event) }, typeof(ShFryerHook), "GotHook", "GotOrig");
            if (sWsState == null || sWsType == null || sWsL == null || sWsWho == null || sWsWeatherOf == null || sWsAnimate == null || sWsInst == null || sWsMgr == null || sWsForced == null)
                AppliedLog().Add("sibhits (docs/967): WeatherStone / WeatherManager members not found, weatherstonestuck not patched");
            else Patch(typeof(WeatherStone), "OnMidnightReset", Type.EmptyTypes, typeof(ShWsHook), "ResetHook", "ResetOrig");
            Patch(typeof(MassageTable.HighFertilityStore), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(ShFbHook), "AddHook", "AddOrig");
        }

        // Household scope of an object: no lot, the active lot, the active household's lot, or no active household.
        static bool ShObjHousehold(GameObject o)
        {
            try
            {
                Lot l = o == null ? null : o.LotCurrent;
                if (l == null || Household.ActiveHousehold == null || l == LotManager.ActiveLot) return true;
                return l.Household != null && l.Household == Household.ActiveHousehold;
            }
            catch (Exception) { return true; }
        }

        public class ShTvHook
        {
            public void SetHook()
            {
                try
                {
                    EventListener old = sShTvL.GetValue(this) as EventListener;
                    if (old != null)
                    {
                        bool hh = ShObjHousehold((GameObject)(object)this);
                        if (SibHitsCore.Free(ShortcutOn("tvdisclistener")) && SibHitsCore.TvDropOld(ShortcutOn("tvdisclisten"), ShortcutOn("tvdisclistenhh"), hh, true))
                        {
                            EventTracker.RemoveListener(old);
                            sShTvL.SetValue(this, null);
                            PatchCounters()[kShTvDropped]++;
                        }
                        else if (hh && ShortcutOn("tvdisclisten")) PatchCounters()[kShTvHhSkip]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShTvErr]++; }
                SetOrig();
            }
            public void SetOrig() { } // receives TV.SetDataDiscDisposedListener
        }

        public class ShFryerHook
        {
            public ListenerAction GotHook(Event e)
            {
                try
                {
                    GameObject t = e == null ? null : e.TargetObject as GameObject;
                    bool other = t is DeepFryerVegas && !object.ReferenceEquals(t, this);
                    if (other)
                    {
                        bool hh = false;  // docs/1024: EA bug fix for every Sim
                        if (SibHitsCore.FryerSkip(ShortcutOn("fryertarget"), ShortcutOn("fryertargethh"), hh, true))
                        {
                            PatchCounters()[kShFryerSkip]++;
                            return ListenerAction.Keep;
                        }
                        if (hh && ShortcutOn("fryertarget")) PatchCounters()[kShFryerHhSkip]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShFryerErr]++; }
                return GotOrig(e);
            }
            public ListenerAction GotOrig(Event e) { return ListenerAction.Keep; } // receives DeepFryerVegas.OnFritterGotIceCream
        }

        public class ShWsHook
        {
            public void ResetHook()
            {
                ResetOrig();
                try { ShWsCheck((WeatherStone)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShWsErr]++; }
            }
            public void ResetOrig() { } // receives WeatherStone.OnMidnightReset

            // weatherstonestuck: after EA's midnight check (Resting -> ready), free a stone whose summoned weather can no longer start.
            static void ShWsCheck(WeatherStone stone)
            {
                if (!SeasonsManager.Enabled) return;
                EventListener l = sWsL.GetValue(stone) as EventListener;
                bool after = sWsState.GetValue(stone).ToString() == "AfterSuccessfulSummon";
                if (!after || l == null) return;
                Weather summoned = (Weather)sWsWeatherOf.Invoke(null, new object[] { sWsType.GetValue(stone) });
                object mgr = sWsMgr.GetValue(sWsInst.GetValue(null));
                Weather pending = mgr == null ? summoned : (Weather)sWsForced.GetValue(mgr);  // no manager: treat as still coming
                bool stuck = SibHitsCore.WsStuck(after, true, SeasonsManager.CurrentWeather == summoned, pending == summoned);
                if (!stuck) return;
                ulong id = (ulong)sWsWho.GetValue(stone);
                SimDescription d = id == 0 ? null : SimDescription.Find(id);
                bool hh = false;  // docs/1024: EA bug fix for every Sim
                if (!SibHitsCore.WsAct(ShortcutOn("weatherstonestuck"), ShortcutOn("weatherstonestuckhh"), hh, stuck))
                {
                    if (hh && ShortcutOn("weatherstonestuck")) PatchCounters()[kShWsHhSkip]++;
                    return;
                }
                EventTracker.RemoveListener(l);
                sWsL.SetValue(stone, null);
                ((WsAnimateFn)Fixes.Bind(typeof(WsAnimateFn), stone, sWsAnimate))(false, WeatherStone.WeatherStoneState.Resting);  // as EA's OnWeatherStopped
                PatchCounters()[kShWsFreed]++;
            }
        }

        // fertilitybuff: one kNewOffspring listener per EventTracker (a new world has a new tracker; the records go with it).
        static void ShFbListen()
        {
            object tr = EventTracker.Instance;
            if (sFbListener != null && object.ReferenceEquals(tr, sFbTracker)) return;
            sFbRec.Clear();
            sFbTracker = tr;
            sFbListener = EventTracker.AddListener(EventTypeId.kNewOffspring, ShFbOffspring);
        }

        static ListenerAction ShFbOffspring(Event e)
        {
            try
            {
                Sim p = e == null ? null : e.Actor as Sim;
                SimDescription d = p == null ? null : p.SimDescription;
                if (d != null && sFbRec.ContainsKey(d.SimDescriptionId))
                {
                    sFbRec.Remove(d.SimDescriptionId);
                    // recorded as an NPC, household, selected or of unknown scope now: the trait is save data, EA's own code decides
                    if (IsPlayerSim(p)) PatchCounters()[kShFbPlayerEa]++;
                    else if (SibHitsCore.FbRemove(true, p.TraitManager != null && p.TraitManager.HasElement(TraitNames.FertilityTreatment)))
                    {
                        p.TraitManager.RemoveElement(TraitNames.FertilityTreatment);
                        PatchCounters()[kShFbRemoved]++;
                    }
                }
                if (sFbRec.Count > 64)
                {
                    List<ulong> gone = new List<ulong>();
                    foreach (ulong id in sFbRec.Keys) if (SimDescription.Find(id) == null) gone.Add(id);
                    foreach (ulong id in gone) sFbRec.Remove(id);
                    PatchCounters()[kShFbPruned] += gone.Count;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShFbErr]++; }
            return ListenerAction.Keep;
        }

        public class ShFbHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                bool ours = false;  // once our path started, EA's never runs too (no double grant on an error)
                try
                {
                    Sim a = bm == null ? null : bm.Actor;
                    if (a != null && a.TraitManager != null && a.SimDescription != null
                        && SibHitsCore.Free(ShortcutOn("buffstate")) && ShortcutOn("fertilitybuff"))
                    {
                        // docs/967 §6.1: the trait is save data; household, selected and unknown-scope Sims run EA's own body
                        // (IsPlayerSim, not HouseholdExempt: HouseholdToo never lifts a save change)
                        if (IsPlayerSim(a)) PatchCounters()[kShFbPlayerEa]++;
                        else
                        {
                            ours = true;
                            ShFbListen();
                            if (SibHitsCore.FbGrant(a.TraitManager.HasElement(TraitNames.FertilityTreatment)))
                            {
                                a.TraitManager.AddElement(TraitNames.FertilityTreatment);
                                sFbRec[a.SimDescription.SimDescriptionId] = true;
                                PatchCounters()[kShFbGrant]++;
                            }
                            else PatchCounters()[kShFbHad]++;
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShFbErr]++; }
                if (!ours) AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives MassageTable.HighFertilityStore.OnAddition
        }
    }
}

// Mutants of fertilitybuff (docs/967 §6.1): node tools/selftest/sibhits/run.ts runs ShFbHook, ShFbListen and ShFbOffspring from this
// text with PlayerSims.cs's scope tests and game stand-ins (EA's OnAddition is a stand-in).
//   TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/SibHits.cs --check "node tools/selftest/sibhits/run.ts"
// mutant: ["household Sim takes our path", "if (IsPlayerSim(a)) PatchCounters()[kShFbPlayerEa]++;\n                        else", "if (false) PatchCounters()[kShFbPlayerEa]++;\n                        else"]
// mutant: ["HouseholdToo lifts the save change", "if (IsPlayerSim(a)) PatchCounters()", "if (HouseholdExempt(a)) PatchCounters()"]
// mutant: ["fertilitybuffhh lifts the save change", "if (IsPlayerSim(a)) PatchCounters()", "if (IsPlayerSim(a) && !ShortcutOn(\"fertilitybuffhh\")) PatchCounters()"]
// mutant: ["Sim left to EA not counted", "if (IsPlayerSim(a)) PatchCounters()[kShFbPlayerEa]++;", "if (IsPlayerSim(a)) { }"]
// mutant: ["buffstate on not left to its owner", "&& SibHitsCore.Free(ShortcutOn(\"buffstate\")) && ShortcutOn(\"fertilitybuff\"))", "&& ShortcutOn(\"fertilitybuff\"))"]
// mutant: ["fertilitybuff off still acts", "SibHitsCore.Free(ShortcutOn(\"buffstate\")) && ShortcutOn(\"fertilitybuff\"))", "SibHitsCore.Free(ShortcutOn(\"buffstate\")))"]
// mutant: ["grant not recorded", "sFbRec[a.SimDescription.SimDescriptionId] = true;", ""]
// mutant: ["had-trait Sim granted again", "if (SibHitsCore.FbGrant(a.TraitManager.HasElement(TraitNames.FertilityTreatment)))", "if (true)"]
// mutant: ["household Sim loses the trait at its baby", "if (IsPlayerSim(p)) PatchCounters()[kShFbPlayerEa]++;\n                    else if", "if (false) PatchCounters()[kShFbPlayerEa]++;\n                    else if"]
// mutant: ["household at its baby not counted", "if (IsPlayerSim(p)) PatchCounters()[kShFbPlayerEa]++;", "if (IsPlayerSim(p)) { }"]
// mutant: ["record kept past the baby", "sFbRec.Remove(d.SimDescriptionId);\n                    // recorded", "// recorded"]
// mutant: ["old world's records kept", "sFbRec.Clear();\n            sFbTracker = tr;", "sFbTracker = tr;"]
// mutant: ["one listener for every world", "if (sFbListener != null && object.ReferenceEquals(tr, sFbTracker)) return;", "if (sFbListener != null) return;"]
// mutant: ["prune bound off", "if (sFbRec.Count > 64)", "if (sFbRec.Count > 640)"]
