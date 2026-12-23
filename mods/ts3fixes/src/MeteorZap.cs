using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // docs/12322. Five switches, each read per call; all hooks go in from Apply(). [verified, decompiled]
    //
    // meteorindoors (on): shortly before the fall Meteor and MeteorShower throw out all orders of every Sim in the crater and make it stare
    //   up. The impact itself skips Sims that are not outside, so indoors that is for nothing. Fix: the same test (IsOutside) here.
    // meteorwalkaway (OFF, a change of play): in the same loop a Sim whose running order came from the player keeps it. EA's tuning text
    //   calls the standing still wanted, and the player can cancel it, so this is no clear bug.
    // zapwalkfirst (on): the Moodlet Manager's zap into the nude stops the target before the zapper walks, and the target waits 15 Sim minutes
    //   for all of the walk and the zap. Fix: walk first, then EA's own order of steps (its walk is then only a correction).
    // cloudraystay (on): the Cloud Ray's cloud is stopped by the target's panic order, or by the shooter only for the snow the target likes.
    //   Without a panic order that has the cloud, the shooter's Cleanup now stops it.
    // surgeryexact (on): plastic surgery is offered from exactly the price on but carried out only above it, and refused without a word.
    //   Fix: exactly the price is enough; a refusal for want of money shows EA's own text.
    // Counters (would / fixed / errors): 116936-938 meteorindoors, 116939-941 meteorwalkaway, 116942-944 zapwalkfirst,
    // 116945-947 cloudraystay, 116948-950 surgeryexact. Checks: MeteorZapChecks.cs.
    public static partial class Fixes
    {
        const int kMtzIndoors = 116936, kMtzAway = 116939, kMtzZap = 116942, kMtzCloud = 116945, kMtzSurgery = 116948;
        const BindingFlags kMtzInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kMtzStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate bool MtzStep();

        static FieldInfo sMtzMetAlarm, sMtzMetCringe, sMtzMetReact, sMtzShoAlarm, sMtzShoCringe, sMtzShoReact;
        static FieldInfo sMtzCloudFx, sMtzCloudStop, sMtzFxGone, sMtzReaction, sMtzBodyCost, sMtzFaceCost;
        static MethodInfo sMtzZapRoute, sMtzZapStart, sMtzZapFits, sMtzSurgeryType;

        static void ApplyMeteorZap()
        {
            try { MtzApplyMeteor(); } catch (Exception e) { MtzFailed("meteorindoors, meteorwalkaway", e); }
            try { MtzApplyZap(); } catch (Exception e) { MtzFailed("zapwalkfirst", e); }
            try { MtzApplyCloud(); } catch (Exception e) { MtzFailed("cloudraystay", e); }
            try { MtzApplySurgery(); } catch (Exception e) { MtzFailed("surgeryexact", e); }
        }

        static void MtzFailed(string sw, Exception e) { AppliedLog().Add("FAILED " + sw + ": " + e.GetType().Name + " " + e.Message); }
        static void MtzMissing(string sw) { AppliedLog().Add("FAILED " + sw + ": EA member not found, not patched"); }

        // ---- meteorindoors, meteorwalkaway -------------------------------------------------------------------------------

        static void MtzApplyMeteor()
        {
            Type react = typeof(Meteor).GetNestedType("ReactToMeteor", BindingFlags.Public | BindingFlags.NonPublic);
            sMtzMetAlarm = typeof(Meteor).GetField("mMeteorAlarmHandler", kMtzInst);
            sMtzMetCringe = typeof(Meteor).GetField("mSimsShouldCringe", kMtzInst);
            sMtzMetReact = react == null ? null : react.GetField("Singleton", kMtzStatic);
            if (sMtzMetAlarm == null || sMtzMetCringe == null || sMtzMetReact == null) MtzMissing("meteorindoors, meteorwalkaway (meteor)");
            else Patch(typeof(Meteor), "MeteorUpdateReactionsCallback", Type.EmptyTypes, typeof(MtzMeteorHook), "WarnHook", "WarnOrig");

            react = typeof(MeteorShower).GetNestedType("ReactToMeteorShower", BindingFlags.Public | BindingFlags.NonPublic);
            sMtzShoAlarm = typeof(MeteorShower).GetField("mMeteorShowerLifeAlarmHandler", kMtzInst);
            sMtzShoCringe = typeof(MeteorShower).GetField("mSimsShouldCringe", kMtzInst);
            sMtzShoReact = react == null ? null : react.GetField("Singleton", kMtzStatic);
            if (sMtzShoAlarm == null || sMtzShoCringe == null || sMtzShoReact == null) MtzMissing("meteorindoors, meteorwalkaway (meteor shower)");
            else Patch(typeof(MeteorShower), "MeteorShowerUpdateReactionsCallback", Type.EmptyTypes, typeof(MtzShowerHook), "WarnHook", "WarnOrig");
        }

        // Pure rule: 0 = as EA does, else the first counter of the switch that spares this Sim.
        internal static int MtzSpare(bool reacts, bool outside, bool playerOrder) { return reacts ? 0 : !outside ? kMtzIndoors : playerOrder ? kMtzAway : 0; }

        // The Sims EA's loop would stop, without the spared ones. null = nobody is spared: EA's own body runs.
        static List<Sim> MtzToStop(GameObject meteor, float radius, FieldInfo reactField)
        {
            int[] c = PatchCounters();
            try
            {
                Type react = reactField.DeclaringType;
                List<Sim> stop = new List<Sim>();
                bool spared = false;
                foreach (Sim s in new List<Sim>(Queries.GetObjects<Sim>(meteor.Position, radius)))
                {
                    if (s.InteractionQueue == null) continue;
                    InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
                    bool reacts = head != null && head.GetType() == react;
                    bool order = head != null && HhPlayerOrder(head) && head.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
                    int sw = MtzSpare(reacts, s.IsOutside, order);
                    if (sw != 0)
                    {
                        bool on = ShortcutOn(sw == kMtzIndoors ? "meteorindoors" : "meteorwalkaway");
                        c[on ? sw + 1 : sw]++;
                        if (on) { spared = true; continue; }
                    }
                    if (!reacts) stop.Add(s);
                }
                return spared ? stop : null;
            }
            catch (Exception) { c[kMtzIndoors + 2]++; return null; }
        }

        static void MtzStare(GameObject meteor, List<Sim> stop, FieldInfo reactField)
        {
            InteractionDefinition react = (InteractionDefinition)reactField.GetValue(null);
            foreach (Sim s in stop)
            {
                try
                {
                    s.InteractionQueue.CancelAllInteractions();
                    s.InteractionQueue.AddNext(react.CreateInstance(meteor, s, s.InheritedPriority(), false, true));
                }
                catch (Exception) { PatchCounters()[kMtzIndoors + 2]++; }
            }
        }

        public class MtzMeteorHook
        {
            public void WarnHook()
            {
                Meteor m = (Meteor)(object)this;
                List<Sim> stop = MtzToStop(m, Meteor.kMeteorCraterRadius, sMtzMetReact);
                if (stop == null) { WarnOrig(); return; }
                sMtzMetAlarm.SetValue(m, m.AddAlarm(Meteor.kCringeAnimationTime, TimeUnit.Minutes, m.MeteorFallToEarthCallback, "Meteor alarm", AlarmType.AlwaysPersisted));  // bind-ok
                sMtzMetCringe.SetValue(m, true);
                MtzStare(m, stop, sMtzMetReact);
            }
            public void WarnOrig() { }
        }

        public class MtzShowerHook
        {
            public void WarnHook()
            {
                MeteorShower m = (MeteorShower)(object)this;
                List<Sim> stop = MtzToStop(m, MeteorShower.kMeteorShowerCraterRadius, sMtzShoReact);
                if (stop == null) { WarnOrig(); return; }
                sMtzShoAlarm.SetValue(m, m.AddAlarm(MeteorShower.kCringeAnimationTime, TimeUnit.Minutes, m.MeteorShowerFallToEarthCallback, "MeteorShower alarm", AlarmType.AlwaysPersisted));  // bind-ok
                sMtzShoCringe.SetValue(m, true);
                MtzStare(m, stop, sMtzShoReact);
            }
            public void WarnOrig() { }
        }

        // ---- zapwalkfirst ------------------------------------------------------------------------------------------------

        const float kMtzZapWait = 15f;  // EA's wait in both halves, in Sim minutes; only for the count with the switch off

        static void MtzApplyZap()
        {
            Type zap = typeof(MoodModifier.CureZap);
            sMtzZapRoute = zap.GetMethod("DoRoute", kMtzInst, null, Type.EmptyTypes, null);
            sMtzZapStart = zap.GetMethod("RunFromInventory", kMtzInst, null, Type.EmptyTypes, null);
            sMtzZapFits = zap.GetMethod("TargetIsEligibleForZapToNaked", kMtzInst, null, Type.EmptyTypes, null);
            if (sMtzZapRoute == null || sMtzZapStart == null || sMtzZapFits == null) { MtzMissing("zapwalkfirst"); return; }
            Patch(zap, "RunZapToNaked", Type.EmptyTypes, typeof(MtzZapHook), "ZapHook", "ZapOrig");
        }

        // Pure rule after the walk: -1 end quietly, 0 EA's zap into the nude, 1 choose the zap again (the target sat down meanwhile).
        internal static int MtzAfterWalk(bool arrived, bool targetThere, bool stands) { return !arrived || !targetThere ? -1 : stands ? 0 : 1; }

        public class MtzZapHook
        {
            public bool ZapHook()
            {
                MoodModifier.CureZap z = (MoodModifier.CureZap)(object)this;
                Sim target = z.mTargetSim;
                if (target == null || target == z.Actor) return ZapOrig();
                int[] c = PatchCounters();
                if (!ShortcutOn("zapwalkfirst"))
                {
                    DateAndTime start = SimClock.CurrentTime();
                    bool r = ZapOrig();
                    if (!r && SimClock.ElapsedTime(TimeUnit.Minutes, start) >= kMtzZapWait) c[kMtzZap]++;
                    return r;
                }
                MtzStep walk, again, fits;
                try
                {
                    walk = (MtzStep)Bind(typeof(MtzStep), z, sMtzZapRoute);
                    again = (MtzStep)Bind(typeof(MtzStep), z, sMtzZapStart);
                    fits = (MtzStep)Bind(typeof(MtzStep), z, sMtzZapFits);
                }
                catch (Exception) { walk = again = fits = null; }
                if (walk == null || again == null || fits == null) { c[kMtzZap + 2]++; return ZapOrig(); }
                bool arrived = walk();
                bool there = !target.HasBeenDestroyed && target.InWorld && target.Posture != null;
                int next = MtzAfterWalk(arrived, there, arrived && there && fits());
                if (next < 0) return false;
                c[kMtzZap + 1]++;
                // Not standing any more: EA never zaps such a Sim into the nude, so its own choice is made again. No Sleep in between: no circle.
                return next == 0 ? ZapOrig() : again();
            }
            public bool ZapOrig() { return false; }
        }

        // ---- cloudraystay ------------------------------------------------------------------------------------------------

        static void MtzApplyCloud()
        {
            sMtzCloudFx = typeof(CloudRay.ShootCloud).GetField("mCloudEffect", kMtzInst);
            sMtzCloudStop = typeof(CloudRay.ShootCloud).GetField("mStopAndDisposeFX", kMtzInst);
            if (sMtzCloudFx == null || sMtzCloudStop == null) { MtzMissing("cloudraystay"); return; }
            Patch(typeof(CloudRay.ShootCloud), "Cleanup", Type.EmptyTypes, typeof(MtzCloudHook), "CleanupHook", "CleanupOrig");
        }

        // Pure rule: nobody else ends this cloud.
        internal static bool MtzOrphan(bool cloud, bool eaStops, bool panicHasIt, bool gone) { return cloud && !eaStops && !panicHasIt && !gone; }

        static bool MtzPanicHas(Sim target, VisualEffect fx)
        {
            if (target == null || target.HasBeenDestroyed || target.InteractionQueue == null) return false;
            foreach (InteractionInstance i in target.InteractionQueue.InteractionList)
            {
                CloudRay.PanicAboutCloud p = i as CloudRay.PanicAboutCloud;
                if (p != null && p.CloudEffect == fx) return true;
            }
            return false;
        }

        // The engine's effect object notes that it was disposed; it must not be stopped again then.
        static bool MtzFxGone(VisualEffect fx)
        {
            if (sMtzFxGone == null) sMtzFxGone = fx.GetType().GetField("mDisposed", kMtzInst);
            object v = sMtzFxGone == null ? null : sMtzFxGone.GetValue(fx);
            return v is bool && (bool)v;
        }

        static void MtzCloudEnd(CloudRay.ShootCloud shot)
        {
            int[] c = PatchCounters();
            try
            {
                VisualEffect fx = sMtzCloudFx.GetValue(shot) as VisualEffect;
                if (fx == null || !MtzOrphan(true, (bool)sMtzCloudStop.GetValue(shot), MtzPanicHas(shot.Target, fx), MtzFxGone(fx))) return;
                if (!ShortcutOn("cloudraystay")) { c[kMtzCloud]++; return; }
                sMtzCloudFx.SetValue(shot, null);
                fx.Stop();
                fx.Dispose();
                c[kMtzCloud + 1]++;
            }
            catch (Exception) { c[kMtzCloud + 2]++; }
        }

        public class MtzCloudHook
        {
            public void CleanupHook()
            {
                MtzCloudEnd((CloudRay.ShootCloud)(object)this);
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- surgeryexact ------------------------------------------------------------------------------------------------

        const int kMtzNoReaction = 2;  // PlasticSurgery.Reaction.None: nothing was done, or the money was given back

        static void MtzApplySurgery()
        {
            Type op = typeof(Hospital).GetNestedType("PlasticSurgery", BindingFlags.Public | BindingFlags.NonPublic);
            Type menu = op == null ? null : op.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            sMtzReaction = op == null ? null : op.GetField("mReaction", kMtzInst);
            sMtzSurgeryType = menu == null ? null : menu.GetMethod("GetSurgeryType", kMtzInst, null, Type.EmptyTypes, null);
            sMtzBodyCost = typeof(Hospital).GetField("kCorrectiveBodySurgeryCost", kMtzStatic);
            sMtzFaceCost = typeof(Hospital).GetField("kCorrectiveFaceSurgeryCost", kMtzStatic);
            if (sMtzReaction == null || sMtzSurgeryType == null || sMtzBodyCost == null || sMtzFaceCost == null) { MtzMissing("surgeryexact"); return; }
            Patch(op, "ApplySurgery", new Type[] { typeof(Hospital.SurgeryTypes), typeof(int), typeof(float), typeof(string), typeof(string) }, typeof(MtzSurgeryHook), "SurgeryHook", "SurgeryOrig");
            Patch(op, "OnDisplayCAS", Type.EmptyTypes, typeof(MtzCorrectHook), "ShowHook", "ShowOrig");
        }

        // Pure rule: 0 = as EA does, 1 = exactly the price: carry it out, -1 = too little: say so.
        internal static int MtzPay(int funds, int cost) { return funds < cost ? -1 : funds == cost ? 1 : 0; }

        static bool MtzNothingDone(object surgery) { return Convert.ToInt32(sMtzReaction.GetValue(surgery)) == kMtzNoReaction; }

        static void MtzNoMoney(Interaction<Sim, Hospital> i)
        {
            if (!i.Actor.IsSelectable) return;
            StyledNotification.Show(new StyledNotification.Format(LocalizationHelper.InsufficientFunds, i.Target.ObjectId, i.Actor.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
        }

        public class MtzSurgeryHook
        {
            public void SurgeryHook(Hospital.SurgeryTypes type, int cost, float failChance, string failKey, string successKey)
            {
                Interaction<Sim, Hospital> i = (Interaction<Sim, Hospital>)(object)this;
                int[] c = PatchCounters();
                int pay = MtzPay(i.Actor.FamilyFunds, cost);
                if (pay == 0) { SurgeryOrig(type, cost, failChance, failKey, successKey); return; }
                if (!ShortcutOn("surgeryexact")) { c[kMtzSurgery]++; SurgeryOrig(type, cost, failChance, failKey, successKey); return; }
                if (pay < 0)
                {
                    try { MtzNoMoney(i); c[kMtzSurgery + 1]++; } catch (Exception) { c[kMtzSurgery + 2]++; }
                    return;
                }
                // EA's body asks for more than the price it is told and gives back what it took when the editor is cancelled: tell it one less,
                // and take the last Simoleon once the surgery was done.
                SurgeryOrig(type, cost - 1, failChance, failKey, successKey);
                try
                {
                    if (!MtzNothingDone(i)) i.Actor.ModifyFunds(-1);
                    c[kMtzSurgery + 1]++;
                }
                catch (Exception) { c[kMtzSurgery + 2]++; }
            }
            public void SurgeryOrig(Hospital.SurgeryTypes type, int cost, float failChance, string failKey, string successKey) { }
        }

        // The two corrective surgeries take exactly the price already; only the word is missing.
        public class MtzCorrectHook
        {
            public void ShowHook()
            {
                ShowOrig();
                int[] c = PatchCounters();
                try
                {
                    Interaction<Sim, Hospital> i = (Interaction<Sim, Hospital>)(object)this;
                    if (!MtzNothingDone(i)) return;
                    Hospital.SurgeryTypes type = (Hospital.SurgeryTypes)sMtzSurgeryType.Invoke(i.InteractionDefinition, null);
                    bool body = type == Hospital.SurgeryTypes.PlasticSurgeryCorrectiveBody, face = type == Hospital.SurgeryTypes.PlasticSurgeryCorrectiveFace;
                    if (!body && !face || !i.Actor.IsSelectable) return;
                    if (body ? i.Actor.SimDescription.PreSurgeryBodyFitness == -1f : i.Actor.SimDescription.PreSurgeryFacialBlends == null) return;
                    if (MtzPay(i.Actor.FamilyFunds, (int)(body ? sMtzBodyCost : sMtzFaceCost).GetValue(null)) >= 0) return;
                    if (!ShortcutOn("surgeryexact")) { c[kMtzSurgery]++; return; }
                    MtzNoMoney(i);
                    c[kMtzSurgery + 1]++;
                }
                catch (Exception) { c[kMtzSurgery + 2]++; }
            }
            public void ShowOrig() { }
        }
    }
}
