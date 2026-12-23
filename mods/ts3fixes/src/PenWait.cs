using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // penwait / penwaithh (kPenWait / kPenWaitHh, default off; docs/939 §2). [verified, decompiled] Store toddler objects
    // PlaypenClassic and WalkerClassic: the toddler waits in a bare `while (field) Simulator.Sleep(1u);` on a field another
    // Sim's Run sets and clears. EA clears it only on that Run's own paths (no Cleanup), and the fields are saved:
    //   a PlaypenClassic.BeingPickedUp      `while (pen.IsBeingPickedUp(toddler))`   set/cleared by the adult's TakeOut.Run
    //   b PlaypenClassic.PlayingWithOutsideSim `while (pen.mPlayingWithOutsideSim)`  set/cleared by the adult's PlayWithOutsideSim.Run
    //   c PlaypenClassic.PlaySocial (slave)  `while (mPP.mSyncing)`                  set/cleared by the playmate's PlaySocial.Run (master)
    //   d WalkerClassic.BeingPickedUp        `while (walker.mToddlerBeingPickedUp)`  set/cleared by the adult's TakeOut.Run
    // A reset of the adult or playmate (stuck checker, a reset of ours or NRaas, an exception) between set and clear leaves
    // the toddler waiting for good, non-cancellable, and the field set after a save: the walker then refuses TakeOut,
    // LearnToWalk and Play forever (their Tests read the flag), a stale mSyncing makes the next two playmates wait on each
    // other in (c). Also (e) WalkerClassic.TakeOut's `do { route; CancelAll } while (busy || queued)` has no yield of its own
    // and no exit while the toddler keeps an interaction queued.
    // Fix: each hooked method is EA's body with the wait replaced by PenWaitCore.Step: EA's condition first (exactly EA while
    // the owner runs; no cap, no cancel), and when the Sim that set the field no longer runs the interaction that clears it
    // for kPenWaitGraceMinutes, the wait ends and the stale field is cleared the way EA's owner would have. (e) runs EA's
    // first PenWaitCore.kSpinPasses passes unchanged, then yields a tick per pass and ends at kPenWaitCapMinutes (flag
    // cleared, false as EA's other failure exits). (f) WalkerClassic.TakeOut's Test clears a stale flag (no Sim runs a
    // TakeOut on that walker) before EA's test reads it.
    // Scope (HhSharedCore.Scope on the toddler): penwait = Sims the player does not control, penwaithh = household and
    // selected toddlers. Only a dead owner's leftovers are acted on; nothing the player ordered is moved or cancelled.
    // Saved stacks: the wait hooks yield, so each keeps a stub and a swap-stack-audit row.
    // Counters: [6840] waits ended because the owner was gone, [6841..6844] per site a-d, [6845] walker take-out loops ended
    // by the cap, [6846] stale walker flags cleared at the Test, [6847] waits that ended as in EA, [6848] out of scope
    // (switch for that scope off), [6849] errors. Check: PenWaitCheck run|result.
    public static partial class Fixes
    {
        const BindingFlags kPenAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static FieldInfo sPenPick1, sPenPick2, sPenPlaying, sPenOutside, sPenSyncing, sPenChild1, sPenChild2, sPenBump, sPenSocialPP, sPenSocialSingleton;
        static FieldInfo sPenWkPicked, sPenWkSm, sPenWkBackup, sPenWkChildId, sPenWkAdultId, sPenWkPickedSingleton;
        static MethodInfo sPenStartIdle, sPenSocialLoop;
        static Type sPenTakeOut, sPenPwos, sPenSocial, sPenWkTakeOut;
        static bool sPenReady;
        static readonly Dictionary<ulong, InteractionInstance> sPenMaster = new Dictionary<ulong, InteractionInstance>();  // pen id -> master PlaySocial
        static readonly Dictionary<ulong, bool> sPenSlaves = new Dictionary<ulong, bool>();  // toddlers in the (c) wait

        // world quit (Instantiator): pen masters, toddlers in the wait and the flagwait watch list hold interactions and Sims of the world that ended (#927 review)
        public static void KidsWaitWorldQuit() { FixGateCore.Forget(sPenMaster); FixGateCore.Forget(sPenSlaves); sFwList.Clear(); sFwWatcher.Quit(); PshQuit(); }

        static void ApplyPenWait()
        {
            Type pp = typeof(PlaypenClassic), wk = typeof(WalkerClassic);
            sPenTakeOut = pp.GetNestedType("TakeOut", kPenAll); sPenPwos = pp.GetNestedType("PlayWithOutsideSim", kPenAll);
            sPenSocial = pp.GetNestedType("PlaySocial", kPenAll); sPenWkTakeOut = wk.GetNestedType("TakeOut", kPenAll);
            Type ppPick = pp.GetNestedType("BeingPickedUp", kPenAll), ppPlaying = pp.GetNestedType("PlayingWithOutsideSim", kPenAll);
            Type wkPick = wk.GetNestedType("BeingPickedUp", kPenAll);
            Type wkDef = sPenWkTakeOut != null ? sPenWkTakeOut.GetNestedType("Definition", kPenAll) : null;
            sPenPick1 = pp.GetField("mToddlerBeingPickedUp1", kPenAll); sPenPick2 = pp.GetField("mToddlerBeingPickedUp2", kPenAll);
            sPenPlaying = pp.GetField("mPlayingWithOutsideSim", kPenAll); sPenOutside = pp.GetField("mOutsideSim", kPenAll);
            sPenSyncing = pp.GetField("mSyncing", kPenAll); sPenChild1 = pp.GetField("mChildSimId1", kPenAll); sPenChild2 = pp.GetField("mChildSimId2", kPenAll);
            sPenBump = pp.GetField("kPlayTogetherRelationshipBump", kPenAll); sPenStartIdle = pp.GetMethod("StartToddlerPenIdle", kPenAll);
            sPenSocialPP = sPenSocial != null ? sPenSocial.GetField("mPP", kPenAll) : null;
            sPenSocialSingleton = sPenSocial != null ? sPenSocial.GetField("Singleton", kPenAll) : null;
            sPenSocialLoop = sPenSocial != null ? sPenSocial.GetMethod("PlayLoopDelegate", kPenAll) : null;
            sPenWkPicked = wk.GetField("mToddlerBeingPickedUp", kPenAll); sPenWkSm = wk.GetField("mWalkerStateMachine", kPenAll);
            sPenWkBackup = wk.GetField("mBackupGroupId", kPenAll); sPenWkChildId = wk.GetField("mChildSimId", kPenAll); sPenWkAdultId = wk.GetField("mAdultSimId", kPenAll);
            sPenWkPickedSingleton = wkPick != null ? wkPick.GetField("Singleton", kPenAll) : null;
            if (sPenTakeOut == null || sPenPwos == null || sPenSocial == null || sPenWkTakeOut == null || ppPick == null || ppPlaying == null || wkPick == null || wkDef == null
                || sPenPick1 == null || sPenPick2 == null || sPenPlaying == null || sPenOutside == null || sPenSyncing == null || sPenChild1 == null || sPenChild2 == null
                || sPenBump == null || sPenStartIdle == null || sPenSocialPP == null || sPenSocialSingleton == null || sPenSocialLoop == null
                || sPenWkPicked == null || sPenWkSm == null || sPenWkBackup == null || sPenWkChildId == null || sPenWkAdultId == null || sPenWkPickedSingleton == null)
            { AppliedLog().Add("penwait: EA members not found, not patched"); return; }
            Patch(typeof(PlaypenClassic).GetNestedType("BeingPickedUp", kPenAll), "Run", Type.EmptyTypes, typeof(PenPickHook), "Hook", "Orig");
            Patch(typeof(PlaypenClassic).GetNestedType("PlayingWithOutsideSim", kPenAll), "Run", Type.EmptyTypes, typeof(PenPlayingHook), "Hook", "Orig");
            Patch(typeof(PlaypenClassic).GetNestedType("PlaySocial", kPenAll), "Run", Type.EmptyTypes, typeof(PenSocialHook), "Hook", "Orig");
            Patch(typeof(WalkerClassic).GetNestedType("BeingPickedUp", kPenAll), "Run", Type.EmptyTypes, typeof(PenWkPickHook), "Hook", "Orig");
            Patch(typeof(WalkerClassic).GetNestedType("TakeOut", kPenAll), "Run", Type.EmptyTypes, typeof(PenWkTakeOutHook), "Hook", "Orig");
            Patch(wkDef, "Test", new Type[] { typeof(Sim), typeof(WalkerClassic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PenWkTestHook), "TestHook", "TestOrig");
            sPenReady = EpLive(typeof(PenPickHook), 1).Length == 0 && EpLive(typeof(PenPlayingHook), 1).Length == 0 && EpLive(typeof(PenSocialHook), 1).Length == 0
                && EpLive(typeof(PenWkPickHook), 1).Length == 0 && EpLive(typeof(PenWkTakeOutHook), 1).Length == 0 && EpLive(typeof(PenWkTestHook), 1).Length == 0;
        }

        // the toddler is in scope of a switch that is on (penwait: not player-controlled, penwaithh: household / selected)
        static bool PenScope(Sim toddler)
        {
            if (sPenPick1 == null) return false;
            bool on = ShortcutOn("penwait"), hh = ShortcutOn("penwaithh");
            if (!on && !hh) return false;
            if (HhSharedCore.Scope(true, true, false, on, hh) == HhSharedCore.kGo) return true;
            PatchCounters()[6848]++;
            return false;
        }

        static long PenGrace() { return SimClock.ConvertToTicks(Math.Max(0.1f, Instantiator.kPenWaitGraceMinutes), TimeUnit.Minutes); }
        static long PenCap() { return SimClock.ConvertToTicks(Math.Max(1f, Instantiator.kPenWaitCapMinutes), TimeUnit.Minutes); }
        static bool PenGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null; }

        // a Sim near the object whose current interaction is of type t and passes match (rare: only while a field is set)
        static bool PenAnyRuns(GameObject near, Type t, Predicate<InteractionInstance> match)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(near.Position, 8f))
            {
                if (PenGone(s)) continue;
                InteractionInstance ia = s.CurrentInteraction;
                if (ia != null && t.IsInstanceOfType(ia) && match(ia)) return true;
            }
            return false;
        }

        public delegate bool PenPred();

        // EA's `while (held()) Simulator.Sleep(sleep);` plus the owner test; true = EA's end, false = the owner was gone
        static bool PenWait(int site, PenPred held, PenPred ownerRuns, uint sleep, PenPred eachPass)
        {
            long missing = -1, grace = PenGrace();
            for (;;)
            {
                int v;
                try { v = PenWaitCore.Step(held(), ownerRuns(), SimClock.CurrentTicks, grace, ref missing); }
                catch (Exception) { PatchCounters()[6849]++; v = PenWaitCore.kWait; }  // on doubt wait as EA does
                if (v == PenWaitCore.kDone) { PatchCounters()[6847]++; return true; }
                if (v == PenWaitCore.kOwnerGone) { int[] c = PatchCounters(); c[6840]++; c[6840 + site]++; return false; }
                if (eachPass != null) eachPass();
                Simulator.Sleep(sleep);
            }
        }

        static void PenLog(string s) { if (PatchCounters()[6840] <= 20) DiagLine("penwait: " + s); }

        // Save-safe form of PenWait for the two pick-up hooks (SaveHold, docs/1016 §20): the delegates live in a PenCtx held in the table,
        // the sleeping frame keeps only the token. A token lost to a load is rebuilt from the interaction (a game object, saved with it).
        sealed class PenCtx { public int Site; public PenPred Held, Owner, EachPass; }

        // one pass of PenWait: 0 wait, 1 EA's end, 2 owner gone, -1 token lost
        static int PenStep(long t, ref long missing, long grace)
        {
            PenCtx c = SaveHold.Get<PenCtx>(t);
            if (c == null) return -1;
            int v;
            try { v = PenWaitCore.Step(c.Held(), c.Owner(), SimClock.CurrentTicks, grace, ref missing); }
            catch (Exception) { PatchCounters()[6849]++; v = PenWaitCore.kWait; }  // on doubt wait as EA does
            if (v == PenWaitCore.kDone) { PatchCounters()[6847]++; return 1; }
            if (v == PenWaitCore.kOwnerGone) { int[] k = PatchCounters(); k[6840]++; k[6840 + c.Site]++; return 2; }
            if (c.EachPass != null) c.EachPass();
            return 0;
        }

        static long PenPickBegin(Interaction<Sim, PlaypenClassic> ci)
        {
            Sim actor = ci != null ? ci.Actor : null;
            PlaypenClassic pen = ci != null ? ci.Target : null;
            if (actor == null || pen == null) return 0;
            ulong id = actor.SimDescription.SimDescriptionId;
            PenCtx c = new PenCtx(); c.Site = 1;
            c.Held = delegate { return (ulong)sPenPick1.GetValue(pen) == id || (ulong)sPenPick2.GetValue(pen) == id; };
            c.Owner = delegate { return PenAnyRuns(pen, sPenTakeOut, delegate(InteractionInstance ia) { Interaction<Sim, Sim> t = ia as Interaction<Sim, Sim>; return t != null && t.Target == actor; }); };
            c.EachPass = delegate
            {
                // EA's pass: a queued interaction behind this one is cancelled
                if (actor.InteractionQueue.Count > 1)
                {
                    InteractionInstance next = actor.InteractionQueue.GetNextInteraction();
                    if (next != null) actor.InteractionQueue.CancelInteraction(next, false);
                }
                return true;
            };
            return SaveHold.Put(c);
        }

        static void PenPickClear(Interaction<Sim, PlaypenClassic> ci)
        {
            Sim actor = ci.Actor; PlaypenClassic pen = ci.Target;
            if (actor == null || pen == null) return;
            ulong id = actor.SimDescription.SimDescriptionId;
            if ((ulong)sPenPick1.GetValue(pen) == id) sPenPick1.SetValue(pen, 0uL);
            if ((ulong)sPenPick2.GetValue(pen) == id) sPenPick2.SetValue(pen, 0uL);
            PenLog(actor.FullName + ": playpen pick-up flag left by a take-out that no longer runs, cleared");
        }

        // ---- a PlaypenClassic.BeingPickedUp.Run (Actor = toddler, Target = pen)
        public class PenPickHook
        {
            public bool Hook()
            {
                Interaction<Sim, PlaypenClassic> ci = (object)this as Interaction<Sim, PlaypenClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                long t = PenPickBegin(ci), missing = -1, grace = PenGrace();
                int r = 0;
                try
                {
                    for (;;)
                    {
                        r = PenStep(t, ref missing, grace);
                        if (r == -1) { t = PenPickBegin(ci); if (t == 0) return true; continue; }
                        if (r != 0) break;
                        Simulator.Sleep(1u);
                    }
                }
                finally { SaveHold.Drop(t); }
                if (r == 2) PenPickClear(ci);
                return true;
            }
            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                Interaction<Sim, PlaypenClassic> ci = (object)this as Interaction<Sim, PlaypenClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                PlaypenClassic pen = ci.Target;
                ulong id = actor.SimDescription.SimDescriptionId;
                PenPred held = delegate { return (ulong)sPenPick1.GetValue(pen) == id || (ulong)sPenPick2.GetValue(pen) == id; };
                PenPred owner = delegate { return PenAnyRuns(pen, sPenTakeOut, delegate(InteractionInstance ia) { Interaction<Sim, Sim> t = ia as Interaction<Sim, Sim>; return t != null && t.Target == actor; }); };
                bool ea = PenWait(1, held, owner, 1u, delegate
                {
                    // EA's pass: a queued interaction behind this one is cancelled
                    if (actor.InteractionQueue.Count > 1)
                    {
                        InteractionInstance next = actor.InteractionQueue.GetNextInteraction();
                        if (next != null) actor.InteractionQueue.CancelInteraction(next, false);
                    }
                    return true;
                });
                if (!ea)
                {
                    if ((ulong)sPenPick1.GetValue(pen) == id) sPenPick1.SetValue(pen, 0uL);
                    if ((ulong)sPenPick2.GetValue(pen) == id) sPenPick2.SetValue(pen, 0uL);
                    PenLog(actor.FullName + ": playpen pick-up flag left by a take-out that no longer runs, cleared");
                }
                return true;
            }
            public bool Orig() { return false; } // receives PlaypenClassic+BeingPickedUp.Run's original body
        }

        static long PenPlayBegin(PlaypenClassic pen)
        {
            if (pen == null) return 0;
            PenCtx c = new PenCtx(); c.Site = 2;
            c.Held = delegate { return (bool)sPenPlaying.GetValue(pen); };
            c.Owner = delegate
            {
                Sim outside = SimDescription.GetCreatedSim((ulong)sPenOutside.GetValue(pen));
                InteractionInstance ia = PenGone(outside) ? null : outside.CurrentInteraction;
                return ia != null && sPenPwos.IsInstanceOfType(ia);
            };
            return SaveHold.Put(c);
        }

        // site 3: the playmate wait of PlaySocial.Run; the frame keeps only the token (docs/1016 §20)
        static long PenSocialBegin(PlaypenClassic pp, Sim target, ulong penId)
        {
            if (pp == null) return 0;
            PenCtx c = new PenCtx(); c.Site = 3;
            c.Held = delegate { return (bool)sPenSyncing.GetValue(pp); };
            c.Owner = delegate
            {
                InteractionInstance m;
                bool reg = sPenMaster.TryGetValue(penId, out m);
                Sim ms = reg && m != null ? m.IInstanceActor as Sim : null;
                bool regCur = ms != null && !PenGone(ms) && ms.CurrentInteraction == m;
                Sim mate = PenGone(target) ? null : target;
                bool otherIn = mate != null && mate.CurrentInteraction != null && sPenSocial.IsInstanceOfType(mate.CurrentInteraction);
                return PenWaitCore.SocialOwnerRuns(reg, regCur, otherIn, mate != null && sPenSlaves.ContainsKey(mate.ObjectId.Value));
            };
            return SaveHold.Put(c);
        }

        // ---- b PlaypenClassic.PlayingWithOutsideSim.Run (Actor = toddler, Target = pen)
        public class PenPlayingHook
        {
            public bool Hook()
            {
                Interaction<Sim, PlaypenClassic> ci = (object)this as Interaction<Sim, PlaypenClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                PlaypenClassic pen = ci.Target;
                ci.BeginCommodityUpdates();
                long t = PenPlayBegin(pen), missing = -1, grace = PenGrace();
                int r = 1;
                try
                {
                    while (t != 0)
                    {
                        r = PenStep(t, ref missing, grace);
                        if (r == -1) { t = PenPlayBegin(pen); r = 1; continue; }  // token lost to a load: rebuilt from the pen
                        if (r != 0) break;
                        Simulator.Sleep(1u);
                    }
                }
                finally { SaveHold.Drop(t); }
                if (r == 2)
                {
                    sPenPlaying.SetValue(pen, false);
                    sPenOutside.SetValue(pen, 0uL);
                    PenLog(actor.FullName + ": playpen play flag left by an outside Sim that no longer plays, cleared");
                }
                sPenStartIdle.Invoke(pen, new object[] { actor });
                ci.EndCommodityUpdates(true);
                return true;
            }
            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                Interaction<Sim, PlaypenClassic> ci = (object)this as Interaction<Sim, PlaypenClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                PlaypenClassic pen = ci.Target;
                ci.BeginCommodityUpdates();
                bool ea = PenWait(2, delegate { return (bool)sPenPlaying.GetValue(pen); }, delegate
                {
                    Sim outside = SimDescription.GetCreatedSim((ulong)sPenOutside.GetValue(pen));
                    InteractionInstance ia = PenGone(outside) ? null : outside.CurrentInteraction;
                    return ia != null && sPenPwos.IsInstanceOfType(ia);
                }, 1u, null);
                if (!ea)
                {
                    sPenPlaying.SetValue(pen, false);
                    sPenOutside.SetValue(pen, 0uL);
                    PenLog(actor.FullName + ": playpen play flag left by an outside Sim that no longer plays, cleared");
                }
                sPenStartIdle.Invoke(pen, new object[] { actor });
                ci.EndCommodityUpdates(true);
                return true;
            }
            public bool Orig() { return false; } // receives PlaypenClassic+PlayingWithOutsideSim.Run's original body
        }

        // ---- c PlaypenClassic.PlaySocial.Run (Actor, Target = toddlers in the same pen)
        public class PenSocialHook
        {
            public bool Hook()
            {
                SocialInteraction ci = (object)this as SocialInteraction;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                Sim target = ci.Target;
                PlaypenClassic pp = (PlaypenClassic)sPenSocialPP.GetValue(ci);
                if (pp == null) return false;
                actor.SkillManager.AddElement(SkillNames.LearnToTalk);
                if ((ulong)sPenPick1.GetValue(pp) != 0 || (ulong)sPenPick2.GetValue(pp) != 0 || (ulong)sPenChild1.GetValue(pp) == 0 || (ulong)sPenChild2.GetValue(pp) == 0) return false;
                bool shouldBeMaster = false;
                if (ci.LinkedInteractionInstance == null)
                {
                    InteractionInstance other = ((InteractionDefinition)sPenSocialSingleton.GetValue(null)).CreateInstance(actor, target, ci.GetPriority(), ci.Autonomous, ci.CancellableByPlayer);
                    if (other == null || !sPenSocial.IsInstanceOfType(other))
                    {
                        sPenStartIdle.Invoke(pp, new object[] { actor });
                        sPenStartIdle.Invoke(pp, new object[] { target });
                        return false;
                    }
                    sPenSocialPP.SetValue(other, sPenSocialPP.GetValue(actor.CurrentInteraction));
                    ci.LinkedInteractionInstance = other;
                    target.InteractionQueue.AddNext(other);
                    shouldBeMaster = true;
                }
                actor.ClearExitReasons();
                if (!ci.StartSync(shouldBeMaster))
                {
                    sPenStartIdle.Invoke(pp, new object[] { actor });
                    sPenStartIdle.Invoke(pp, new object[] { target });
                    return false;
                }
                ulong penId = pp.ObjectId.Value, me = actor.ObjectId.Value;
                if ((bool)sPenSyncing.GetValue(pp))
                {
                    ci.BeginCommodityUpdates();
                    sPenSlaves[me] = true;
                    bool ea = true;
                    try
                    {
                        long t = PenSocialBegin(pp, target, penId), missing = -1, grace = PenGrace();
                        int r = 1;
                        try
                        {
                            while (t != 0)
                            {
                                r = PenStep(t, ref missing, grace);
                                if (r == -1) { t = PenSocialBegin(pp, target, penId); r = 1; continue; }  // token lost to a load: rebuilt
                                if (r != 0) break;
                                Simulator.Sleep(1u);
                            }
                        }
                        finally { SaveHold.Drop(t); }
                        ea = r != 2;
                    }
                    finally { sPenSlaves.Remove(me); }
                    if (!ea)
                    {
                        sPenSyncing.SetValue(pp, false);
                        sPenMaster.Remove(penId);
                        sPenStartIdle.Invoke(pp, new object[] { actor });  // the master's end would have restarted the idle
                        PenLog(actor.FullName + ": playpen play sync flag left by a playmate that no longer plays, cleared");
                    }
                    ci.EndCommodityUpdates(true);
                    return true;
                }
                sPenSyncing.SetValue(pp, true);
                sPenMaster[penId] = ci;
                try
                {
                    ci.StandardEntry();
                    ci.EnterStateMachine("playpen_store", "EnterSitting", "x", "y");
                    ci.SetActor("playpen", pp);
                    ci.AnimateJoinSims("PlayStart");
                    ci.BeginCommodityUpdates();
                    ci.AnimateJoinSims("PlayWithNeighbor");
                    ci.DoLoop(ExitReason.Default, (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), ci, sPenSocialLoop), ci.mCurrentStateMachine);
                    ci.AnimateJoinSims("PlayStop");
                    ci.AnimateJoinSims("ExitSitting");
                    ci.EndCommodityUpdates(true);
                    ci.FinishLinkedInteraction();
                    ci.StandardExit();
                    Relationship relationship = Relationship.Get(actor, target, true);
                    if (relationship != null)
                    {
                        relationship.LTR.UpdateLiking((float)sPenBump.GetValue(null));
                        SocialComponent.SetSocialFeedbackForActorAndTarget(CommodityTypes.Friendly, actor, target, true, 0, LongTermRelationshipTypes.Undefined, LongTermRelationshipTypes.Undefined);
                    }
                    sPenSyncing.SetValue(pp, false);
                }
                finally
                {
                    InteractionInstance m;
                    if (sPenMaster.TryGetValue(penId, out m) && m == (object)ci) sPenMaster.Remove(penId);
                }
                sPenStartIdle.Invoke(pp, new object[] { actor });
                sPenStartIdle.Invoke(pp, new object[] { target });
                return false;
            }

            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                SocialInteraction ci = (object)this as SocialInteraction;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                Sim target = ci.Target;
                PlaypenClassic pp = (PlaypenClassic)sPenSocialPP.GetValue(ci);
                if (pp == null) return false;
                actor.SkillManager.AddElement(SkillNames.LearnToTalk);
                if ((ulong)sPenPick1.GetValue(pp) != 0 || (ulong)sPenPick2.GetValue(pp) != 0 || (ulong)sPenChild1.GetValue(pp) == 0 || (ulong)sPenChild2.GetValue(pp) == 0) return false;
                bool shouldBeMaster = false;
                if (ci.LinkedInteractionInstance == null)
                {
                    InteractionInstance other = ((InteractionDefinition)sPenSocialSingleton.GetValue(null)).CreateInstance(actor, target, ci.GetPriority(), ci.Autonomous, ci.CancellableByPlayer);
                    if (other == null || !sPenSocial.IsInstanceOfType(other))
                    {
                        sPenStartIdle.Invoke(pp, new object[] { actor });
                        sPenStartIdle.Invoke(pp, new object[] { target });
                        return false;
                    }
                    sPenSocialPP.SetValue(other, sPenSocialPP.GetValue(actor.CurrentInteraction));
                    ci.LinkedInteractionInstance = other;
                    target.InteractionQueue.AddNext(other);
                    shouldBeMaster = true;
                }
                actor.ClearExitReasons();
                if (!ci.StartSync(shouldBeMaster))
                {
                    sPenStartIdle.Invoke(pp, new object[] { actor });
                    sPenStartIdle.Invoke(pp, new object[] { target });
                    return false;
                }
                ulong penId = pp.ObjectId.Value, me = actor.ObjectId.Value;
                if ((bool)sPenSyncing.GetValue(pp))
                {
                    ci.BeginCommodityUpdates();
                    sPenSlaves[me] = true;
                    bool ea;
                    try
                    {
                        ea = PenWait(3, delegate { return (bool)sPenSyncing.GetValue(pp); }, delegate
                        {
                            InteractionInstance m;
                            bool reg = sPenMaster.TryGetValue(penId, out m);
                            Sim ms = reg && m != null ? m.IInstanceActor as Sim : null;
                            bool regCur = ms != null && !PenGone(ms) && ms.CurrentInteraction == m;
                            Sim mate = PenGone(target) ? null : target;
                            bool otherIn = mate != null && mate.CurrentInteraction != null && sPenSocial.IsInstanceOfType(mate.CurrentInteraction);
                            return PenWaitCore.SocialOwnerRuns(reg, regCur, otherIn, mate != null && sPenSlaves.ContainsKey(mate.ObjectId.Value));
                        }, 1u, null);
                    }
                    finally { sPenSlaves.Remove(me); }
                    if (!ea)
                    {
                        sPenSyncing.SetValue(pp, false);
                        sPenMaster.Remove(penId);
                        sPenStartIdle.Invoke(pp, new object[] { actor });  // the master's end would have restarted the idle
                        PenLog(actor.FullName + ": playpen play sync flag left by a playmate that no longer plays, cleared");
                    }
                    ci.EndCommodityUpdates(true);
                    return true;
                }
                sPenSyncing.SetValue(pp, true);
                sPenMaster[penId] = ci;
                try
                {
                    ci.StandardEntry();
                    ci.EnterStateMachine("playpen_store", "EnterSitting", "x", "y");
                    ci.SetActor("playpen", pp);
                    ci.AnimateJoinSims("PlayStart");
                    ci.BeginCommodityUpdates();
                    ci.AnimateJoinSims("PlayWithNeighbor");
                    ci.DoLoop(ExitReason.Default, (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), ci, sPenSocialLoop), ci.mCurrentStateMachine);
                    ci.AnimateJoinSims("PlayStop");
                    ci.AnimateJoinSims("ExitSitting");
                    ci.EndCommodityUpdates(true);
                    ci.FinishLinkedInteraction();
                    ci.StandardExit();
                    Relationship relationship = Relationship.Get(actor, target, true);
                    if (relationship != null)
                    {
                        relationship.LTR.UpdateLiking((float)sPenBump.GetValue(null));
                        SocialComponent.SetSocialFeedbackForActorAndTarget(CommodityTypes.Friendly, actor, target, true, 0, LongTermRelationshipTypes.Undefined, LongTermRelationshipTypes.Undefined);
                    }
                    sPenSyncing.SetValue(pp, false);
                }
                finally
                {
                    InteractionInstance m;
                    if (sPenMaster.TryGetValue(penId, out m) && m == (object)ci) sPenMaster.Remove(penId);
                }
                sPenStartIdle.Invoke(pp, new object[] { actor });
                sPenStartIdle.Invoke(pp, new object[] { target });
                return false;
            }

            public bool Orig() { return false; } // receives PlaypenClassic+PlaySocial.Run's original body
        }

        static bool PenWkTakeOutRuns(WalkerClassic walker)
        {
            return PenAnyRuns(walker, sPenWkTakeOut, delegate(InteractionInstance ia) { Interaction<Sim, WalkerClassic> t = ia as Interaction<Sim, WalkerClassic>; return t != null && t.Target == walker; });
        }

        static long PenWkPickBegin(Interaction<Sim, WalkerClassic> ci)
        {
            WalkerClassic walker = ci != null ? ci.Target : null;
            if (walker == null) return 0;
            PenCtx c = new PenCtx(); c.Site = 4;
            c.Held = delegate { return (bool)sPenWkPicked.GetValue(walker); };
            c.Owner = delegate { return PenWkTakeOutRuns(walker); };
            return SaveHold.Put(c);
        }

        // ---- d WalkerClassic.BeingPickedUp.Run (Actor = toddler, Target = walker)
        public class PenWkPickHook
        {
            public bool Hook()
            {
                Interaction<Sim, WalkerClassic> ci = (object)this as Interaction<Sim, WalkerClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                long t = PenWkPickBegin(ci), missing = -1, grace = PenGrace();
                int r = 0;
                try
                {
                    for (;;)
                    {
                        r = PenStep(t, ref missing, grace);
                        if (r == -1) { t = PenWkPickBegin(ci); if (t == 0) return true; continue; }
                        if (r != 0) break;
                        Simulator.Sleep(1u);
                    }
                }
                finally { SaveHold.Drop(t); }
                if (r == 2) PenWkPickClear(ci);
                return true;
            }
            // Hook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool Hook_v035()
            {
                Interaction<Sim, WalkerClassic> ci = (object)this as Interaction<Sim, WalkerClassic>;
                Sim actor = ci != null ? ci.Actor : null;
                if (actor == null || !PenScope(actor)) return Orig();
                WalkerClassic walker = ci.Target;
                if (!PenWait(4, delegate { return (bool)sPenWkPicked.GetValue(walker); }, delegate { return PenWkTakeOutRuns(walker); }, 1u, null))
                {
                    sPenWkPicked.SetValue(walker, false);
                    PenLog(actor.FullName + ": walker pick-up flag left by a take-out that no longer runs, cleared");
                }
                return true;
            }
            public bool Orig() { return false; } // receives WalkerClassic+BeingPickedUp.Run's original body
        }

        static void PenWkPickClear(Interaction<Sim, WalkerClassic> ci)
        {
            sPenWkPicked.SetValue(ci.Target, false);
            PenLog(ci.Actor.FullName + ": walker pick-up flag left by a take-out that no longer runs, cleared");
        }

        // ---- e WalkerClassic.TakeOut.Run (Actor = adult, Target = walker): EA's body, the route/cancel loop yields and caps
        public class PenWkTakeOutHook
        {
            public bool Hook()
            {
                Interaction<Sim, WalkerClassic> ci = (object)this as Interaction<Sim, WalkerClassic>;
                WalkerClassic walker = ci != null ? ci.Target : null;
                Sim child0 = walker != null ? walker.Child : null;
                if (ci == null || child0 == null || !PenScope(child0)) return Orig();
                Sim actor = ci.Actor;
                if ((bool)sPenWkPicked.GetValue(walker)) return false;
                Sim child = walker.Child;
                sPenWkPicked.SetValue(walker, true);
                long start = SimClock.CurrentTicks, cap = PenCap();
                int pass = 0;
                do
                {
                    if (!actor.RouteToSlot(walker, Slot.RoutingSlot_0) && !actor.RouteToDynamicObjectRadius(walker, 1.5f, 2f, null, null))
                    {
                        sPenWkPicked.SetValue(walker, false);
                        return false;
                    }
                    child.InteractionQueue.CancelAllInteractions();
                    pass++;
                    if (PenWaitCore.SpinCap(pass, SimClock.CurrentTicks - start, cap))
                    {
                        PatchCounters()[6845]++;
                        sPenWkPicked.SetValue(walker, false);
                        PenLog(actor.FullName + ": walker take-out of " + child.FullName + " ended, the toddler kept an interaction queued for " + Instantiator.kPenWaitCapMinutes + " sim-min");
                        return false;
                    }
                    if (PenWaitCore.SpinYield(pass)) Simulator.Sleep(1u);
                }
                while (walker.ToddlerIsBusy(child) || child.InteractionQueue.Count > 0);
                Vector3 position = walker.Position;
                if (!actor.RouteToSlot(walker, Slot.RoutingSlot_0) || walker.ToddlerIsBusy(child) || walker.Position != position)
                {
                    sPenWkPicked.SetValue(walker, false);
                    return false;
                }
                InteractionInstance entry = ((InteractionDefinition)sPenWkPickedSingleton.GetValue(null)).CreateInstance(walker, child, new InteractionPriority(InteractionPriorityLevel.High), true, false);
                child.InteractionQueue.Add(entry);
                StateMachineClient sm = (StateMachineClient)sPenWkSm.GetValue(walker);
                if (sm != null)
                {
                    sm.SetActor("x", actor);
                    sm.SetActor("y", child);
                    sm.SetActor("walker", walker);
                    sm.EnterState("x", "EnterStanding");
                    sm.EnterState("y", "EnterStanding");
                    ci.BeginCommodityUpdates();
                    walker.UnParent();
                    Slots.DetachFromSlot(walker.ObjectId);
                    sm.RequestState(false, "x", "PickUp");
                    sm.RequestState(true, "y", "PickUp");
                    sm.RequestState(false, "x", "ExitCarrying");
                    sm.RequestState(true, "y", "ExitCarrying");
                    ci.EndCommodityUpdates(true);
                    ChildUtils.CarryChild(actor, child, false);
                    World.MoveObjectToObjectManager(walker.ObjectId, (ulong)sPenWkBackup.GetValue(walker));
                    sPenWkBackup.SetValue(walker, 0uL);
                    sPenWkSm.SetValue(walker, null);
                    sPenWkPicked.SetValue(walker, false);
                    child.DisablePieMenuOnSim = false;
                    sPenWkChildId.SetValue(walker, 0uL);
                    sPenWkAdultId.SetValue(walker, 0uL);
                    return true;
                }
                sPenWkPicked.SetValue(walker, false);
                return false;
            }
            public bool Orig() { return false; } // receives WalkerClassic+TakeOut.Run's original body
        }

        // ---- f WalkerClassic.TakeOut.Definition.Test: a flag no take-out runs for is cleared before EA reads it
        public class PenWkTestHook
        {
            public bool TestHook(Sim a, WalkerClassic target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    if (target != null && sPenWkPicked != null && (bool)sPenWkPicked.GetValue(target))
                    {
                        Sim child = target.Child;
                        if (child != null && PenScope(child) && !PenWkTakeOutRuns(target))
                        {
                            sPenWkPicked.SetValue(target, false);
                            PatchCounters()[6846]++;
                            PenLog(child.FullName + ": walker pick-up flag with no take-out running, cleared");
                        }
                    }
                }
                catch (Exception) { PatchCounters()[6849]++; }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, WalkerClassic target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives WalkerClassic+TakeOut+Definition.Test's original body
        }

        // ---- check: the hooks are live and the rule answers as the doc says (offline rule: tools/selftest/kids)
        public static string PenWaitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "owner gone " + c[6840] + " (pick " + c[6841] + ", outside play " + c[6842] + ", social " + c[6843] + ", walker pick " + c[6844]
                + "), walker loops capped " + c[6845] + ", stale walker flags " + c[6846] + ", as EA " + c[6847] + ", out of scope " + c[6848] + ", errors " + c[6849];
            long m = -1;
            bool rule = PenWaitCore.Step(false, false, 0, 10, ref m) == PenWaitCore.kDone
                && PenWaitCore.Step(true, true, 0, 10, ref m) == PenWaitCore.kWait
                && PenWaitCore.Step(true, false, 0, 10, ref m) == PenWaitCore.kWait && PenWaitCore.Step(true, false, 10, 10, ref m) == PenWaitCore.kOwnerGone
                && !PenWaitCore.SocialOwnerRuns(false, false, true, true);
            return "penwait check: hooks live " + sPenReady + ", rule " + (rule ? "ok" : "BROKEN") + ", penwait " + (ShortcutOn("penwait") ? "on" : "off")
                + ", penwaithh " + (ShortcutOn("penwaithh") ? "on" : "off") + "; " + counters;
        }
    }
}
