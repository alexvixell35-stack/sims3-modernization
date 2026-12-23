using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12306: sauna and hot tub, four faults, and the partner's half of three WooHoo orders. All ON by default, all read per call. [verified, decompiled]
    //
    // saunaasker: the sauna's WooHoo starts the social for the Sim on the first seat, not for the one who asks (the hot tub asks for
    //   the master of the pair). Asked from the second seat, the two are swapped: the answer comes from the mood, traits and
    //   grudges of the ASKING Sim, and he turns himself down. Here the two Sims change places in the three steps of the
    //   conversation, and "Walk of Shame" goes to the one who asked. Animations and the walk to the stones stay with the seat.
    // saunawoohoofail: when the walk to the stones, the privacy step or sitting down again fails, EA skips the act but applies the
    //   social effect and marks both Sims as having had their first WooHoo. Without the act: no effect, the marks stay as they were.
    // tubboombox: the last Sim out of a hot tub puts the boom box in his inventory, whoever owns it (his Run asks for the owner,
    //   his Cleanup doesn't). One that isn't his household's is treated as when an NPC is the last one out: back to its owners if
    //   there are any, else it stays. EA leaves it there invisible (faded out first): it is shown again.
    // saunasteamcancel: "Make Steam" clears the exit reasons after sitting down, and a cancel given while the Sim sat down with
    //   them. The order knows that it was cancelled, so the reason is set again and the wait ends at once.
    // Counters: saunaasker [116573] would, [116574] steps with the right roles, [116575] errors, [116576] moodlet moved;
    //   saunawoohoofail [116580] would, [116581] effect left out, [116582] errors, [116583] first-WooHoo marks taken back, [116584] acts seen;
    //   tubboombox [116587] would, [116588] left alone, [116589] errors, [116590] shown again, [116591] back to its owners;
    // woohoopartnernext: in the all-in-one bathroom, a leaf pile or hay stack and the pet house the partner's half goes to the END of the
    //   partner's queue; bed, time machine and trailer put it next. The other Sim waits up to 30 minutes and gives up. Here it goes next as
    //   well, when the player ordered the WooHoo or no order of the player waits there. EA's own AddNext: nothing is taken out, the running
    //   order goes on. Never next in front of an order of higher priority: EA would throw the half out.
    //   saunasteamcancel [116594] would, [116595] ended, [116596] errors.
    //   woohoopartnernext [116597] would, [116598] put next, [116599] errors, [116600] left behind the player's orders, [116601] EA's AddNext said no.
    public static partial class Fixes
    {
        const int kSntAskWould = 116573, kSntAskFixed = 116574, kSntAskErr = 116575, kSntAskShame = 116576;
        const int kSntFailWould = 116580, kSntFailFixed = 116581, kSntFailErr = 116582, kSntFailFirst = 116583, kSntFailActs = 116584;
        const int kSntBoxWould = 116587, kSntBoxFixed = 116588, kSntBoxErr = 116589, kSntBoxShown = 116590, kSntBoxHome = 116591;
        const int kSntSteamWould = 116594, kSntSteamFixed = 116595, kSntSteamErr = 116596;
        const int kSntNextWould = 116597, kSntNextFixed = 116598, kSntNextErr = 116599, kSntNextKept = 116600, kSntNextRefused = 116601;
        static FieldInfo sSntEffect;
        static PropertyInfo sSntFirst;
        static MethodInfo sSntReturn;
        static Type sSntSteam;
        static Type sSntHalfBath, sSntHalfPile, sSntHalfPet;

        // One sauna WooHoo order that runs now. After a load the list is empty: EA's behaviour for that one order.
        sealed class SntRun { public SaunaClassic.CuddleSeatedWooHooSauna W; public bool Had, HadShame, Acted; }
        static readonly List<SntRun> sSntRuns = new List<SntRun>();
        internal static void SntQuit() { sSntRuns.Clear(); }

        static void ApplySaunaTub()
        {
            sSntEffect = typeof(Interaction<Sim, Sim>).GetField("SocialEffect", kInstAll);
            sSntFirst = typeof(SimDescription).GetProperty("HadFirstWooHoo", kInstAll);
            if (sSntEffect == null || sSntFirst == null || sSntFirst.GetSetMethod(true) == null) AppliedLog().Add("saunaasker / saunawoohoofail: EA members not found, not patched");
            else
            {
                Type[] upd = new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) };
                Patch(typeof(SaunaClassic.CuddleSeatedWooHooSauna), "Run", Type.EmptyTypes, typeof(SntWooHooHook), "Hook", "Orig");
                Patch(typeof(SocialCallback), "RunPostWoohoo", new Type[] { typeof(Sim), typeof(Sim), typeof(IGameObject) }, typeof(SntActHook), "Hook", "Orig");
                Patch(typeof(Conversation), "UpdateOnSelectingInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(string), typeof(ActiveTopic), typeof(SocialRule), typeof(Dictionary<Sim, SocialRule>) }, typeof(SntSelectHook), "Hook", "Orig");
                Patch(typeof(Conversation), "UpdateSimAfterInteraction", upd, typeof(SntEffectHook), "Hook", "Orig");
                Patch(typeof(Conversation), "UpdateConversationAfterInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(SocialRule), typeof(string), typeof(bool) }, typeof(SntTalkHook), "Hook", "Orig");
            }
            sSntReturn = typeof(HotTubBase).GetMethod("ReturnBoomboxToOwnerHousehold", kInstAll);
            if (sSntReturn == null) AppliedLog().Add("tubboombox: EA member not found, not patched");
            else Patch(typeof(HotTubBase.GetOut), "Cleanup", Type.EmptyTypes, typeof(SntOutHook), "Hook", "Orig");
            sSntSteam = typeof(SaunaClassic).GetNestedType("MakeSteam", BindingFlags.NonPublic | BindingFlags.Public);
            if (sSntSteam == null) AppliedLog().Add("saunasteamcancel: EA class not found, not patched");
            else Patch(typeof(Sim), "RegisterGroupTalk", Type.EmptyTypes, typeof(SntTalkInHook), "Hook", "Orig");
            sSntHalfBath = typeof(AllInOneBathroom).GetNestedType("WoohooInAllInOneBathroomB", BindingFlags.NonPublic | BindingFlags.Public);
            sSntHalfPile = typeof(LeafPile).GetNestedType("WoohooInPileOrStackB", BindingFlags.NonPublic | BindingFlags.Public);
            sSntHalfPet = typeof(PetHouse).GetNestedType("WoohooPetHouseB", BindingFlags.NonPublic | BindingFlags.Public);
            if (sSntHalfBath == null || sSntHalfPile == null || sSntHalfPet == null) AppliedLog().Add("woohoopartnernext: EA class not found, not patched");
            else Patch(typeof(InteractionQueue), "Add", new Type[] { typeof(InteractionInstance) }, typeof(SntAddHook), "Hook", "Orig");
        }

        // ---- the sauna's WooHoo
        static SaunaClassic.CuddleSeatedWooHooSauna SntOrder(Sim s, Sim t)
        {
            SaunaClassic.CuddleSeatedWooHooSauna w = s == null ? null : s.CurrentInteraction as SaunaClassic.CuddleSeatedWooHooSauna;
            return w != null && w.Actor == s && w.Target == t ? w : null;
        }

        static SntRun SntFind(SaunaClassic.CuddleSeatedWooHooSauna w)
        {
            for (int i = 0; i < sSntRuns.Count; i++) if (sSntRuns[i].W == w) return sSntRuns[i];
            return null;
        }

        static void SntBegin(SaunaClassic.CuddleSeatedWooHooSauna w)
        {
            for (int i = sSntRuns.Count - 1; i >= 0; i--) if (sSntRuns[i].W.Actor == w.Actor || sSntRuns[i].W.Actor == null || sSntRuns[i].W.Actor.HasBeenDestroyed) sSntRuns.RemoveAt(i); // ended by a reset
            SntRun r = new SntRun();
            r.W = w;
            r.Had = w.Actor.SimDescription.HadFirstWooHoo;
            r.HadShame = w.Actor.BuffManager.HasElement(BuffNames.WalkOfShame);
            sSntRuns.Add(r);
        }

        // the Sim on the first seat was asked, and does the asking in EA's code
        static bool SntSwapped(Sim s, Sim t)
        {
            SaunaClassic.CuddleSeatedWooHooSauna w = SntOrder(s, t);
            if (w == null || w.IsMaster) return false;
            if (!ShortcutOn("saunaasker")) { PatchCounters()[kSntAskWould]++; return false; }
            PatchCounters()[kSntAskFixed]++;
            return true;
        }

        // EA gives the moodlet to the asked Sim right after the conversation; one he had before stays with him
        internal static void SntShame(SaunaClassic.CuddleSeatedWooHooSauna w, bool had)
        {
            if (w == null || w.IsMaster || !w.Rejected || had || !ShortcutOn("saunaasker")) return;
            Sim asked = w.Actor, asker = w.Target;
            if (asked == null || asker == null || asked.BuffManager == null || asker.BuffManager == null) return;
            BuffInstance b = asked.BuffManager.GetElement(BuffNames.WalkOfShame);
            if (b == null || b.BuffOrigin != Origin.FromRejectedWooHooOffHome) return;
            asked.BuffManager.RemoveElement(BuffNames.WalkOfShame);
            asker.BuffManager.AddElement(BuffNames.WalkOfShame, Origin.FromRejectedWooHooOffHome);
            PatchCounters()[kSntAskShame]++;
        }

        static void SntShameSoon(Sim s, Sim t)
        {
            SaunaClassic.CuddleSeatedWooHooSauna w = SntOrder(s, t);
            SntRun r = w == null || !w.Rejected ? null : SntFind(w);
            if (r == null) return;
            bool had = r.HadShame;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try { SntShame(w, had); }
                catch (Exception) { PatchCounters()[kSntAskErr]++; }
            }));
        }

        // EA's FinishSocial reads the effect again after this step: without it nothing else is applied either
        static bool SntNoAct(Sim s, Sim t, SocialRule effect)
        {
            SaunaClassic.CuddleSeatedWooHooSauna w = SntOrder(s, t);
            if (w == null || w.Rejected || effect == null || sSntEffect.GetValue(w) != effect) return false;
            SntRun r = SntFind(w);
            if (r == null || r.Acted) return false;
            if (!ShortcutOn("saunawoohoofail")) { PatchCounters()[kSntFailWould]++; return false; }
            sSntEffect.SetValue(w, null);
            PatchCounters()[kSntFailFixed]++;
            return true;
        }

        static void SntEnd(SaunaClassic.CuddleSeatedWooHooSauna w)
        {
            SntRun r = SntFind(w);
            if (r == null) return;
            sSntRuns.Remove(r);
            if (r.Acted || r.Had || r.W.Rejected || !ShortcutOn("saunawoohoofail")) return;
            SimDescription d = r.W.Actor == null ? null : r.W.Actor.SimDescription;
            if (d == null || !d.HadFirstWooHoo) return;
            sSntFirst.SetValue(d, false, null);
            PatchCounters()[kSntFailFirst]++;
        }

        public class SntWooHooHook
        {
            public bool Hook()
            {
                // no note of ours stays in this frame: a save during EA's Run would write it. After a load the list is empty: EA's result stands
                try { SntBegin((SaunaClassic.CuddleSeatedWooHooSauna)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSntFailErr]++; }
                bool ok = Orig();
                try { SntEnd((SaunaClassic.CuddleSeatedWooHooSauna)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSntFailErr]++; }
                return ok;
            }
            public bool Orig() { return false; } // SaunaClassic+CuddleSeatedWooHooSauna.Run
        }

        public class SntActHook
        {
            public static void Hook(Sim actor, Sim target, IGameObject obj)
            {
                try
                {
                    if (obj is SaunaClassic)
                        for (int i = 0; i < sSntRuns.Count; i++)
                        {
                            Sim a = sSntRuns[i].W.Actor;
                            if (a != actor && a != target) continue;
                            sSntRuns[i].Acted = true;
                            PatchCounters()[kSntFailActs]++;
                        }
                }
                catch (Exception) { PatchCounters()[kSntFailErr]++; }
                Orig(actor, target, obj);
            }
            public static void Orig(Sim actor, Sim target, IGameObject obj) { } // SocialCallback.RunPostWoohoo(Sim, Sim, IGameObject)
        }

        public class SntSelectHook
        {
            public SocialRule Hook(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects)
            {
                try
                {
                    if (mActionType == "WooHoo" && SntSwapped(s, targetSim))
                    {
                        InteractionInstance asking = SntOrder(s, targetSim).LinkedInteractionInstance;
                        if (asking != null) isAutonomous = asking.Autonomous;
                        Sim x = s; s = targetSim; targetSim = x;
                    }
                }
                catch (Exception) { PatchCounters()[kSntAskErr]++; }
                return Orig(s, targetSim, isAutonomous, mActionType, mTopic, targetEffect, effects);
            }
            public SocialRule Orig(Sim s, Sim targetSim, bool isAutonomous, string mActionType, ActiveTopic mTopic, SocialRule targetEffect, Dictionary<Sim, SocialRule> effects) { return null; } // Conversation.UpdateOnSelectingInteraction
        }

        public class SntEffectHook
        {
            public static void Hook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                try { if (SntNoAct(sim, targetSim, bestEffect)) return; }
                catch (Exception) { PatchCounters()[kSntFailErr]++; }
                try { if (SntSwapped(sim, targetSim)) { Sim x = sim; sim = targetSim; targetSim = x; } }
                catch (Exception) { PatchCounters()[kSntAskErr]++; }
                Orig(sim, targetSim, bestEffect);
            }
            public static void Orig(Sim sim, Sim targetSim, SocialRule bestEffect) { } // Conversation.UpdateSimAfterInteraction
        }

        public class SntTalkHook
        {
            public void Hook(Sim actor, Sim target, string socialKey, ActiveTopic topic, SocialRule bestEffect, string interactionName, bool interactionAutonomous)
            {
                try
                {
                    if (socialKey == "WooHoo" && SntSwapped(actor, target))
                    {
                        SntShameSoon(actor, target);
                        InteractionInstance asking = SntOrder(actor, target).LinkedInteractionInstance;
                        if (asking != null) interactionAutonomous = asking.Autonomous;
                        Sim x = actor; actor = target; target = x;
                    }
                }
                catch (Exception) { PatchCounters()[kSntAskErr]++; }
                Orig(actor, target, socialKey, topic, bestEffect, interactionName, interactionAutonomous);
            }
            public void Orig(Sim actor, Sim target, string socialKey, ActiveTopic topic, SocialRule bestEffect, string interactionName, bool interactionAutonomous) { } // Conversation.UpdateConversationAfterInteraction
        }

        // ---- tubboombox
        // The box when nobody is in the tub any more: EA is about to fade it out
        static StereoCheap SntBox(HotTubBase.GetOut g)
        {
            HotTubBase tub = g.Target;
            if (tub == null || g.Actor == null || tub.HasBeenDestroyed || tub.ActorsUsingMe.Count >= 1) return null;
            return tub.GetContainedObject(tub.BoomboxSlot) as StereoCheap;
        }

        public class SntOutHook
        {
            public void Hook()
            {
                HotTubBase tub = null;
                StereoCheap box = null;
                bool aside = false;
                try
                {
                    HotTubBase.GetOut g = (HotTubBase.GetOut)(object)this;
                    box = SntBox(g);
                    if (box != null)
                    {
                        tub = g.Target;
                        bool foreign = !g.Actor.IsNPC && !box.SimIsInOwnerHousehold(g.Actor);
                        if (!ShortcutOn("tubboombox")) { if (foreign) PatchCounters()[kSntBoxWould]++; box = null; }
                        else if (foreign)
                        {
                            box.TurnOff();
                            box.UnParent();  // EA's Cleanup finds the slot empty
                            aside = true;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSntBoxErr]++; }
                try { Orig(); }
                finally { if (box != null) SntPutBack(tub, box, aside); }
            }
            public void Orig() { } // HotTubBase+GetOut.Cleanup
        }

        static void SntPutBack(HotTubBase tub, StereoCheap box, bool aside)
        {
            try
            {
                if (box.HasBeenDestroyed) return;
                if (aside)
                {
                    box.ParentToSlot(tub, tub.BoomboxSlot);
                    PatchCounters()[kSntBoxFixed]++;
                    ((SntVoid)Bind(typeof(SntVoid), tub, sSntReturn))();
                    if (box.InInventory) { PatchCounters()[kSntBoxHome]++; return; }
                }
                if (tub.GetContainedObject(tub.BoomboxSlot) != box) return;
                box.SetOpacity(1f, 0f);
                if (!aside) PatchCounters()[kSntBoxShown]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSntBoxErr]++; }
        }
        delegate void SntVoid();

        // ---- saunasteamcancel: EA registers the Sim for group talk right after it has cleared the exit reasons
        public class SntTalkInHook
        {
            public void Hook()
            {
                Orig();
                try
                {
                    Sim s = (Sim)(object)this;
                    InteractionInstance i = s.CurrentInteraction;
                    if (i == null || i.GetType() != sSntSteam || !i.Cancelled) return;
                    if (!ShortcutOn("saunasteamcancel")) { PatchCounters()[kSntSteamWould]++; return; }
                    s.AddExitReason(ExitReason.UserCanceled);
                    PatchCounters()[kSntSteamFixed]++;
                }
                catch (Exception) { PatchCounters()[kSntSteamErr]++; }
            }
            public void Orig() { } // Sim.RegisterGroupTalk
        }

        // ---- woohoopartnernext
        // 0 as EA does (nothing to overtake, or a waiting order of higher priority), 1 next, 2 stays behind the player's orders
        internal static int SntNextRule(InteractionQueue q, InteractionInstance half)
        {
            Sim partner = half.InstanceActor, asker = half.Target as Sim;
            bool clicked = !half.Autonomous && asker != null && asker.IsSelectable, waits = false, players = false, higher = false;
            foreach (InteractionInstance w in q.InteractionList)
            {
                if (q.IsRunning(w, true)) continue;
                waits = true;
                if (w.GetPriority().CompareTo(half.GetPriority()) > 0) { higher = true; break; }
                if (!w.Autonomous && partner != null && partner.IsSelectable) players = true;
            }
            return SntNextPick(clicked, players, waits, higher);
        }

        static int SntNextPick(bool clicked, bool players, bool waits, bool higher) { return !waits || higher ? 0 : clicked || !players ? 1 : 2; }

        static bool SntNext(InteractionQueue q, InteractionInstance entry)
        {
            try
            {
                Type t = entry == null ? null : entry.GetType();
                if (t == null || (t != sSntHalfBath && t != sSntHalfPile && t != sSntHalfPet)) return false;
                int rule = SntNextRule(q, entry);
                if (rule == 2) PatchCounters()[kSntNextKept]++;
                if (rule != 1) return false;
                if (ShortcutOn("woohoopartnernext")) return true;
                PatchCounters()[kSntNextWould]++;
            }
            catch (Exception) { PatchCounters()[kSntNextErr]++; }
            return false;
        }

        public class SntAddHook
        {
            public bool Hook(InteractionInstance entry)
            {
                if (SntNext((InteractionQueue)(object)this, entry))
                {
                    if (((InteractionQueue)(object)this).AddNext(entry)) { PatchCounters()[kSntNextFixed]++; return true; }
                    PatchCounters()[kSntNextRefused]++;
                }
                return Orig(entry);
            }
            public bool Orig(InteractionInstance entry) { return false; } // InteractionQueue.Add(InteractionInstance)
        }
    }
}
