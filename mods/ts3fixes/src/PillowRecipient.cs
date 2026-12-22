using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pillowrecipient (tuning kPillowRecipient, ON by default; docs/5102 section "Sibling"). Pillow Fight reports both Sims as
    // the initiator.
    //
    // [verified, decompiled Sim.PillowFight.Run] at the end of the fight EA sends two SocialEvents: (Actor, Target,
    // "PillowFight", wasRecipient: false) and (Target, Actor, "PillowFight", wasRecipient: false). Every other paired social
    // site sends true for the second Sim (for example Sim.cs "Pet On Floor" and the generic pair sends), so listeners that check
    // WasRecipient (wish and memory feedback) never see the target's side of a pillow fight. Sibling of giftrejectevent (same
    // event family, found by the 12-22 shape sweep).
    // Fix: our copy of PillowFight.Run (EA's jig, props, state machine, loop, outcome and relationship code unchanged; private
    // members by reflection) sends the second event with wasRecipient true. The not-yet-accepted entry path runs EA's method.
    // Event data only: all Sims.
    //
    // Counters: [44224] fights that sent the target's event as recipient, [44225] would (switch off: EA's pair sent),
    // [44226] errors (EA's method then runs if nothing has started).
    // Check: PillowRecipientCheck (run | result | force).
    public static partial class Fixes
    {
        const int kPfrFixed = 44224, kPfrWould = 44225, kPfrErrors = 44226;
        static readonly FieldInfo sPfrExitNeg = typeof(Sim.PillowFight).GetField("mExitNegative", kInstAll);
        static readonly FieldInfo sPfrProp1 = typeof(Sim.PillowFight).GetField("mPillowProp1", kInstAll);
        static readonly FieldInfo sPfrProp2 = typeof(Sim.PillowFight).GetField("mPillowProp2", kInstAll);
        static readonly FieldInfo sPfrStarted = typeof(Sim.PillowFight).GetField("mFightStarted", kInstAll);
        static readonly MethodInfo sPfrJig = typeof(Sim.PillowFight).GetMethod("CreateAndPlaceJig", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
        static readonly MethodInfo sPfrWallop = typeof(Sim.PillowFight).GetMethod("DoesActorWallopTarget", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);

        static void ApplyPillowRecipient()
        {
            if (!ShortcutOn("pillowrecipient")) return;
            if (sPfrExitNeg == null || sPfrProp1 == null || sPfrProp2 == null || sPfrStarted == null || sPfrJig == null || sPfrWallop == null)
            { AppliedLog().Add("pillowrecipient: not found: Sim.PillowFight members"); return; }
            Patch(typeof(Sim.PillowFight), "Run", Type.EmptyTypes, typeof(PfrHook), "RunHook", "RunOrig");
        }

        // Pure: the WasRecipient flag of the target's event. EA (off): false; fix: true.
        internal static bool PfrTargetRecipient(bool on) { return on; }

        // The closing event pair of a pillow fight, EA's first event unchanged.
        static void PfrSendPair(Sim actor, Sim target, bool accepted, bool on, int[] c)
        {
            EventTracker.SendEvent(new SocialEvent(EventTypeId.kSocialInteraction, actor, target, "PillowFight", false, accepted, false, CommodityTypes.Undefined));
            EventTracker.SendEvent(new SocialEvent(EventTypeId.kSocialInteraction, target, actor, "PillowFight", PfrTargetRecipient(on), accepted, false, CommodityTypes.Undefined));
            c[on ? kPfrFixed : kPfrWould]++;
        }

        public abstract class PfrHook : SocialInteractionA
        {
            public bool RunHook()
            {
                Sim.PillowFight self = (Sim.PillowFight)(object)this;
                if (!ShortcutOn("pillowrecipient"))
                {
                    bool closing = self.PreviouslyAccepted || Sim.PillowFight.UseCloseToBedInteractionVersion(Actor, Target);
                    bool r = RunOrig();
                    // EA's pair is sent once a started fight reaches its end (Run returns after the sends)
                    try { if (closing && (bool)sPfrStarted.GetValue(self)) PatchCounters()[kPfrWould]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPfrErrors]++; }
                    return r;
                }
                if (!self.PreviouslyAccepted && !Sim.PillowFight.UseCloseToBedInteractionVersion(Actor, Target)) return RunOrig();  // EA: base.Run()
                if (!SafeToSync()) return false;
                if (!(bool)sPfrJig.Invoke(self, null)) return false;
                sPfrStarted.SetValue(self, true);
                Actor.InteractionQueue.FireQueueChanged();
                if (!BeginSocialInteraction(new SocialInteractionB.Definition(null, GetInteractionName(), false), true, false)) return false;
                Actor.PopCanePostureIfNecessary();
                Sims3.Gameplay.Objects.Umbrella.PopUmbrellaPostureIfNecessary(Actor, false);
                Actor.PopBackpackPostureIfNecessary();
                Actor.PopJetpackPostureIfNecessary();
                StandardEntry(false);
                StartSocial("PillowFight");
                ((SocialInteraction)LinkedInteractionInstance).Rejected = Rejected;
                ObjectGuid p1 = GlobalFunctions.CreateProp("accessoryPillow", ProductVersion.EP4, Vector3.OutOfWorld, 0, Vector3.UnitZ);
                ObjectGuid p2 = GlobalFunctions.CreateProp("accessoryPillow", ProductVersion.EP4, Vector3.OutOfWorld, 0, Vector3.UnitZ);
                sPfrProp1.SetValue(self, p1);
                sPfrProp2.SetValue(self, p2);
                EnterStateMachine("PillowFight", "Enter", "x");
                SetActor("y", Target);
                bool xProper = false, yProper = false;
                if (GameUtils.IsInstalled(ProductVersion.EP7))
                {
                    Trait t = TraitManager.GetTraitFromDictionary(TraitNames.Proper);
                    if (t.TraitValidForAgeSpecies(Actor.SimDescription.GetCASAGSAvailabilityFlags()) && t.TraitValidForAgeSpecies(Target.SimDescription.GetCASAGSAvailabilityFlags()))
                    {
                        xProper = Actor.HasTrait(TraitNames.Proper);
                        yProper = Target.HasTrait(TraitNames.Proper);
                    }
                }
                SetParameter("xIsProper", xProper);
                SetParameter("yIsProper", yProper);
                if (p1 != ObjectGuid.InvalidObjectGuid) mCurrentStateMachine.SetPropActor("accessorypillow", p1);
                if (p2 != ObjectGuid.InvalidObjectGuid) mCurrentStateMachine.SetPropActor("accessorypillow1", p2);
                bool flag = true;
                BeginCommodityUpdates();
                if (self.PreviouslyAccepted || !Rejected)
                {
                    AnimateSim("Accept");
                    AnimateSim("Loop Fight");
                    Genealogy g1 = Actor.SimDescription.Genealogy;
                    Genealogy g2 = Target.SimDescription.Genealogy;
                    flag = (!g1.IsParentOrStepParent(g2) && !g2.IsParentOrStepParent(g1))
                        ? DoLoop(ExitReason.Default, self.PillowFightLoopCallback, mCurrentStateMachine)
                        : DoTimedLoop(Sim.PillowFight.kPillowFightTime, ExitReason.Default);
                }
                else
                {
                    AnimateSim("Reject");
                }
                EndCommodityUpdates(flag);
                string state = "Exit";
                float change = Sim.PillowFight.kLTRGainForPositiveOutcome;
                bool exitNegative = (bool)sPfrExitNeg.GetValue(self);
                if (exitNegative)
                {
                    state = "Exit Negative";
                    if (!(bool)sPfrWallop.Invoke(self, null))
                    {
                        AnimateSim("Swap");
                        SetActor("x", Target);
                        SetActor("y", Actor);
                        if (p1 != ObjectGuid.InvalidObjectGuid) mCurrentStateMachine.SetPropActor("accessorypillow", p2);
                        if (p2 != ObjectGuid.InvalidObjectGuid) mCurrentStateMachine.SetPropActor("accessorypillow1", p1);
                    }
                    change = Sim.PillowFight.kLTRGainForNegativeOutcome;
                }
                AnimateSim(state);
                if (!Rejected)
                {
                    Relationship rel = Actor.GetRelationship(Target, true);
                    LongTermRelationshipTypes before = rel.CurrentLTR;
                    rel.LTR.UpdateLiking(change);
                    LongTermRelationshipTypes after = rel.CurrentLTR;
                    SocialComponent.SetSocialFeedback(CommodityTypes.Undefined, Actor, !exitNegative, 0, before, after);
                    SocialComponent.SetSocialFeedback(CommodityTypes.Undefined, Target, !exitNegative, 0, before, after);
                }
                FinishSocial("PillowFight", false);
                PfrSendPair(Actor, Target, !Rejected, true, PatchCounters());
                FinishLinkedInteraction();
                WaitForSyncComplete();
                StandardExit(false);
                return flag;
            }
            public bool RunOrig() { return false; } // Sim.PillowFight.Run
        }

        static List<string> sPfrSeen;
        static ListenerAction PfrListen(Event e)
        {
            SocialEvent s = e as SocialEvent;
            if (sPfrSeen != null && s != null && s.SocialName == "PillowFight") sPfrSeen.Add((s.Actor is Sim ? ((Sim)s.Actor).FullName : "?") + (s.WasRecipient ? " recipient" : " initiator"));
            return ListenerAction.Keep;
        }

        // PillowRecipientCheck run     pure rows
        //                      force   two NPC Sims: the closing event pair of a pillow fight is sent through EA's EventTracker
        //                              as the switch's Run sends it (off: EA's pair, on: the fix's pair); a listener on the
        //                              target reads WasRecipient. The fight itself (jig, animations) is not run.
        //                              "pillowrecipient force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                      result  "pillowrecipient result (switch on|off): would 44225=<n>, fixed 44224=<n>, errors 44226=<n>"
        public static object PillowRecipientCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("pillowrecipient");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "pillowrecipient result " + sw + ": would 44225=" + c[kPfrWould] + ", fixed 44224=" + c[kPfrFixed] + ", errors 44226=" + c[kPfrErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = !PfrTargetRecipient(false) && PfrTargetRecipient(true);
                bool members = sPfrExitNeg != null && sPfrProp1 != null && sPfrProp2 != null && sPfrStarted != null && sPfrJig != null && sPfrWallop != null;
                return "pillowrecipient check " + sw + ": rows=" + rows + ", members " + members + "; verdict: " + (rows && members ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "pillowrecipient <run|result|force>";
            Sim actor = null, target = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || !s.SimDescription.ChildOrAbove || IsPlayerSim(s)) continue;
                if (actor == null) actor = s; else { target = s; break; }
            }
            if (actor == null || target == null) return "pillowrecipient force " + sw + ": no two NPC Sims; verdict: NOBUG";
            int f0 = c[kPfrFixed], w0 = c[kPfrWould], e0 = c[kPfrErrors];
            sPfrSeen = new List<string>();
            EventListener l = null;
            string seen;
            bool targetRecipient = false;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kSocialInteraction, PfrListen, target);
                PfrSendPair(actor, target, true, on, c);
                seen = sPfrSeen.Count == 0 ? "none" : string.Join(", ", sPfrSeen.ToArray());
                targetRecipient = seen.IndexOf(target.FullName + " recipient") >= 0;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kPfrErrors]++; seen = "threw " + e.GetType().Name; }
            finally { if (l != null) EventTracker.RemoveListener(l); sPfrSeen = null; }
            int fixd = c[kPfrFixed] - f0, would = c[kPfrWould] - w0, err = c[kPfrErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 && targetRecipient ? "FIXED" : "NOBUG")
                : (would > 0 && fixd == 0 && !targetRecipient ? "BROKEN" : "NOBUG");
            string line2 = "pillowrecipient force " + sw + ": " + actor.FullName + " vs " + target.FullName + ", target saw: " + seen
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
