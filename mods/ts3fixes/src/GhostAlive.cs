using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Playable ghosts are treated as living Sims where EA forgot them (docs/7402). Ten switches, all ON by default (EA bug fixes), every
    // Sim (docs/1024). EA's rule in about 75 places is "dead AND NOT a playable ghost"; the places below ask only the first half.
    // Ghosts from graves are never touched. All causes [verified, decompiled].
    // How: EA's own method runs while the ghost's death type reads None (GafHide / GafShow), so EA's other conditions all stay. Only
    // for methods that do not sleep; the play date alarm, which calls the phone, puts it back before the call.
    //   oppghosttarget (Opportunity.IsTargetDeleted), ghostplayableaway (SimDescription.IsPlayableGhost without a Sim object),
    //   ghostanniversary (WeddingAnniversary.CheckForWeddingAnniversary), ghostlookats (LookAtManager.ProcessEnvironmentLookAts, ReactToSim),
    //   ghostinvest (RabbitHole.InvestInRabbithole), ghostromance (prom date, admirer calls and gifts, love letters, WooHoo in the Box of
    //   Mystery and the underwater cave), ghostplaydate (PlayDateManager), ghostnpcparty (NpcParty hosts and guests), ghostwork
    //   (LawEnforcement partner, a magician's lost boxes), ghosturnkeep (the urn of a playable ghost is not lost).
    // Counters: would / fixed / errors each, in that order, from 63060. 63090-63099 spare.
    public static partial class Fixes
    {
        const int kGafOpp = 63060, kGafAway = 63063, kGafAnni = 63066, kGafLook = 63069, kGafInvest = 63072, kGafLove = 63075, kGafPlay = 63078, kGafParty = 63081, kGafWork = 63084, kGafUrn = 63087;
        static readonly FieldInfo sGafDeath = typeof(SimDescription).GetField("mDeathStyle", kInstAll);
        static readonly FieldInfo sGafDeleted = typeof(Opportunity).GetField("mbTargetDeleted", kInstAll);
        static readonly FieldInfo sGafWaiting = typeof(Opportunity).GetField("mSuspendedSim", kInstAll);
        static readonly FieldInfo sGafOwner = typeof(LookAtManager).GetField("mOwner", kInstAll);
        static readonly FieldInfo sGafParent = typeof(AttractionNPCBehaviorController).GetField("mParentRelationship", kInstAll);
        static readonly FieldInfo sGafProm = typeof(PromSituation).GetField("sInstance", kStaticAll);
        static readonly FieldInfo sGafDates = typeof(PromSituation).GetField("mDates", kInstAll);
        static readonly FieldInfo sGafPartner = typeof(LawEnforcement).GetField("mPartner", kInstAll);
        static readonly FieldInfo sGafBoxOwner = typeof(GenericPerformanceObject).GetField("mSimOwner", kInstAll);
        static readonly FieldInfo sGafEpitaph = typeof(Urnstone).GetField("mEpitaph", kInstAll);

        static void ApplyGhostAlive()
        {
            Type[] none = Type.EmptyTypes;
            if (sGafDeath == null) { AppliedLog().Add("ghost fixes: not found: SimDescription.mDeathStyle"); return; }
            if (GafOn("oppghosttarget", sGafDeleted, sGafWaiting)) Patch(typeof(Opportunity), "IsTargetDeleted", none, typeof(GafOppHook), "DelHook", "DelOrig");
            if (ShortcutOn("ghostplayableaway")) Patch(typeof(SimDescription), "get_IsPlayableGhost", none, typeof(GafAwayHook), "GetHook", "GetOrig");
            if (ShortcutOn("ghostanniversary")) Patch(typeof(WeddingAnniversary), "CheckForWeddingAnniversary", none, typeof(GafAnniHook), "CheckHook", "CheckOrig");
            if (GafOn("ghostlookats", sGafOwner))
            {
                Patch(typeof(LookAtManager), "ProcessEnvironmentLookAts", none, typeof(GafLookHook), "LookHook", "LookOrig");
                Patch(typeof(LookAtManager), "ReactToSim", new Type[] { typeof(SimDescription), typeof(ReactionTypes), typeof(ThoughtBalloonAxis), typeof(int), typeof(ReactionSpeed), typeof(bool) },
                    typeof(GafLookHook), "ReactHook", "ReactOrig");
            }
            if (ShortcutOn("ghostinvest"))
                Patch(typeof(RabbitHole.InvestInRabbithole.Definition), "Test", new Type[] { typeof(Sim), typeof(RabbitHole), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                    typeof(GafInvestHook), "TestHook", "TestOrig");
            if (GafOn("ghostromance", sGafParent, sGafProm, sGafDates))
            {
                Patch(typeof(PromSituation), "GetPromDate", new Type[] { typeof(SimDescription) }, typeof(GafPromHook), "DateHook", "DateOrig");
                Patch(typeof(AttractionNPCBehaviorController), "IsValidRelationship", none, typeof(GafAdmirerHook), "ValidHook", "ValidOrig");
                Patch(typeof(Mailbox.WriteLoveLetterMailboxInteraction.Definition), "CanWriteLetterTo", new Type[] { typeof(SimDescription), typeof(IMiniSimDescription) }, typeof(GafLetterHook), "CanHook", "CanOrig");
                Type[] lovers = new Type[] { typeof(Sim), typeof(Lot), typeof(bool) };
                Patch(typeof(BoxOfMystery), "GetPotentialLovers", lovers, typeof(GafBoxHook), "ListHook", "ListOrig");
                Patch(typeof(UnderwaterCave), "GetPotentialLovers", lovers, typeof(GafCaveHook), "ListHook", "ListOrig");
            }
            if (ShortcutOn("ghostplaydate"))
            {
                Patch(typeof(PlayDateManager), "OnDailyPlayDateCheckAlarm", none, typeof(GafPlayHook), "AlarmHook", "AlarmOrig");
                Patch(typeof(PhoneService), "PlaceCall", new Type[] { typeof(PhoneCall), typeof(float) }, typeof(GafCallHook), "CallHook", "CallOrig");
            }
            if (ShortcutOn("ghostnpcparty"))
            {
                Patch(typeof(NpcParty), "RemoveInvalidHosts", new Type[] { typeof(List<SimDescription>), typeof(Party.PartyType) }, typeof(GafPartyHook), "HostHook", "HostOrig");
                Patch(typeof(NpcParty), "NpcGuestTest", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(Relationship) }, typeof(GafPartyHook), "GuestHook", "GuestOrig");
            }
            if (GafOn("ghostwork", sGafPartner, sGafBoxOwner))
            {
                Patch(typeof(LawEnforcement), "HasValidPartner", none, typeof(GafCopHook), "PartnerHook", "PartnerOrig");
                Patch(typeof(GenericPerformanceObject), "CheckIfLost", none, typeof(GafLostHook), "LostHook", "LostOrig");
            }
            if (ShortcutOn("ghosturnkeep"))
            {
                Patch(typeof(Urnstone), "GhostToPlayableGhost", new Type[] { typeof(Household), typeof(Vector3) }, typeof(GafBindHook), "BindHook", "BindOrig");
                Patch(typeof(Urnstone.ReturnToGrave), "RunFromInventory", none, typeof(GafReturnHook), "RunHook", "RunOrig");
            }
        }

        static bool GafOn(string sw, params FieldInfo[] need)
        {
            if (!ShortcutOn(sw)) return false;
            foreach (FieldInfo f in need) if (f == null) { AppliedLog().Add(sw + ": an EA field was not found"); return false; }
            return true;
        }

        // Only for an answer the hook gives itself; a change that can fail counts with GafTry and GafDone.
        static void GafCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // Counts "would" when the switch is off. True: on, the caller acts and then says with GafDone if the changed state is there.
        static bool GafTry(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void GafDone(bool there, int slot) { PatchCounters()[there ? slot + 1 : slot + 2]++; }

        // Do these read as living now?
        static bool GafHidden(List<GafMask> l) { return l != null && l.TrueForAll(delegate(GafMask m) { return m.Desc.DeathStyle == SimDescription.DeathType.None; }); }

        // ---- shared ------------------------------------------------------------------------------------------------------

        // Pure (also used by the check): EA's IsPlayableGhost, read from the description.
        internal static bool GafPlayable(bool ghost, bool hasHousehold, bool serviceHousehold, bool neverSelectable) { return ghost && hasHousehold && !serviceHousehold && !neverSelectable; }

        static bool GafAlive(SimDescription d)
        {
            return d != null && d.IsGhost && d.DeathStyle != SimDescription.DeathType.None && GafPlayable(true, d.Household != null, d.Household != null && d.Household.IsServiceNpcHousehold, d.IsNeverSelectable);
        }

        struct GafMask { public SimDescription Desc; public SimDescription.DeathType Death; }

        // The playable ghosts among these read as living until GafShow. Never across a sleep.
        static List<GafMask> GafHide(params SimDescription[] all) { return GafHide((IEnumerable<SimDescription>)all); }

        static List<GafMask> GafHide(IEnumerable<SimDescription> all)
        {
            List<GafMask> l = null;
            foreach (SimDescription d in all)
            {
                if (!GafAlive(d)) continue;
                if (l == null) l = new List<GafMask>();
                GafMask m; m.Desc = d; m.Death = d.DeathStyle;
                l.Add(m);
                sGafDeath.SetValue(d, SimDescription.DeathType.None);
            }
            return l;
        }

        static void GafShow(List<GafMask> l)
        {
            if (l != null) foreach (GafMask m in l) sGafDeath.SetValue(m.Desc, m.Death);
        }

        static List<SimDescription> GafDescs(List<Sim> sims)
        {
            List<SimDescription> l = new List<SimDescription>();
            foreach (Sim s in sims) if (s != null && s.SimDescription != null) l.Add(s.SimDescription);
            return l;
        }

        // One of EA's yes/no questions said no and, with the ghosts read as living, says yes: count it, and answer for the switch.
        static bool GafSays(string sw, int slot, bool yes)
        {
            if (!yes) return false;
            GafCount(sw, slot);
            return ShortcutOn(sw);
        }

        // ---- oppghosttarget ---------------------------------------------------------------------------------------------

        public class GafOppHook
        {
            // EA marks a target that dies or goes with mbTargetDeleted; the death type alone says only that it is a ghost.
            public bool DelHook()
            {
                if (!DelOrig()) return false;
                if ((bool)sGafDeleted.GetValue(this)) return true;
                Sim t = ((Opportunity)(object)this).TargetObject as Sim;
                SimDescription d = t != null ? t.SimDescription : null, w = sGafWaiting.GetValue(this) as SimDescription;
                if ((d != null && d.IsDead && !GafAlive(d)) || (w != null && w.IsDead && !GafAlive(w))) return true;
                GafCount("oppghosttarget", kGafOpp);
                return !ShortcutOn("oppghosttarget");
            }
            public bool DelOrig() { return false; }
        }

        // ---- ghostplayableaway ------------------------------------------------------------------------------------------

        public class GafAwayHook
        {
            public bool GetHook()
            {
                if (GetOrig()) return true;
                SimDescription d = (SimDescription)(object)this;
                if (!d.IsGhost || d.CreatedSim != null || !GafAlive(d)) return false;
                GafCount("ghostplayableaway", kGafAway);
                return ShortcutOn("ghostplayableaway");
            }
            public bool GetOrig() { return false; }
        }

        // ---- ghostanniversary -------------------------------------------------------------------------------------------

        public class GafAnniHook
        {
            public void CheckHook()
            {
                WeddingAnniversary a = (WeddingAnniversary)(object)this;
                List<GafMask> l = null;
                if ((GafAlive(a.SimA) || GafAlive(a.SimB)) && a.SimA.CreatedSim != null && a.SimB.CreatedSim != null)
                {
                    if (GafTry("ghostanniversary", kGafAnni)) { l = GafHide(a.SimA, a.SimB); GafDone(GafHidden(l), kGafAnni); }
                }
                try { CheckOrig(); }
                finally { GafShow(l); }
            }
            public void CheckOrig() { }
        }

        // ---- ghostlookats -----------------------------------------------------------------------------------------------

        public class GafLookHook
        {
            public void LookHook()
            {
                Sim s = (Sim)sGafOwner.GetValue(this);
                List<GafMask> l = null;
                if (s != null && s.SimDescription != null && s.SimDescription.IsGhost && GafAlive(s.SimDescription))
                {
                    if (GafTry("ghostlookats", kGafLook)) { l = GafHide(s.SimDescription); GafDone(GafHidden(l), kGafLook); }
                }
                if (l == null) { LookOrig(); return; }
                try { LookOrig(); }
                finally { GafShow(l); }
            }
            public void LookOrig() { }

            public void ReactHook(SimDescription person, ReactionTypes reaction, ThoughtBalloonAxis axis, int priority, ReactionSpeed speed, bool pushOnOther)
            {
                List<GafMask> l = null;
                if (person != null && person.IsGhost && GafAlive(person))
                {
                    if (GafTry("ghostlookats", kGafLook)) { l = GafHide(person); GafDone(GafHidden(l), kGafLook); }
                }
                try { ReactOrig(person, reaction, axis, priority, speed, pushOnOther); }
                finally { GafShow(l); }
            }
            public void ReactOrig(SimDescription person, ReactionTypes reaction, ThoughtBalloonAxis axis, int priority, ReactionSpeed speed, bool pushOnOther) { }
        }

        // ---- ghostinvest ------------------------------------------------------------------------------------------------

        public class GafInvestHook
        {
            public bool TestHook(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                List<GafMask> l = GafHide(a.SimDescription);
                if (l == null) return false;
                bool yes;
                try { yes = TestOrig(a, target, isAutonomous, ref tip); }
                finally { GafShow(l); }
                return GafSays("ghostinvest", kGafInvest, yes);
            }
            public bool TestOrig(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- ghostromance -----------------------------------------------------------------------------------------------

        public class GafPromHook
        {
            public static SimDescription DateHook(SimDescription sim)
            {
                SimDescription d = DateOrig(sim);
                if (d != null) return d;
                object prom = sGafProm.GetValue(null);
                PairedListDictionary<SimDescription, SimDescription> dates = prom != null ? sGafDates.GetValue(prom) as PairedListDictionary<SimDescription, SimDescription> : null;
                if (dates == null || sim == null || !dates.TryGetValue(sim, out d) || !GafAlive(d)) return null;
                GafCount("ghostromance", kGafLove);
                return ShortcutOn("ghostromance") ? d : null;
            }
            public static SimDescription DateOrig(SimDescription sim) { return null; }
        }

        public class GafAdmirerHook
        {
            public bool ValidHook()
            {
                if (ValidOrig()) return true;
                Relationship r = sGafParent.GetValue(this) as Relationship;
                List<GafMask> l = r != null ? GafHide(r.SimDescriptionA, r.SimDescriptionB) : null;
                if (l == null) return false;
                bool yes;
                try { yes = ValidOrig(); }
                finally { GafShow(l); }
                return GafSays("ghostromance", kGafLove, yes);
            }
            public bool ValidOrig() { return false; }
        }

        public class GafLetterHook
        {
            public static bool CanHook(SimDescription actorSD, IMiniSimDescription targetMSD)
            {
                if (CanOrig(actorSD, targetMSD)) return true;
                List<GafMask> l = GafHide(targetMSD as SimDescription);
                if (l == null) return false;
                bool yes;
                try { yes = CanOrig(actorSD, targetMSD); }
                finally { GafShow(l); }
                return GafSays("ghostromance", kGafLove, yes);
            }
            public static bool CanOrig(SimDescription actorSD, IMiniSimDescription targetMSD) { return false; }
        }

        public class GafBoxHook
        {
            public static List<Sim> ListHook(Sim actor, Lot lot, bool baby)
            {
                List<Sim> plain = ListOrig(actor, lot, baby);
                List<GafMask> l = GafHide(GafDescs(new List<Sim>(lot.GetSims())));
                if (l == null) return plain;
                List<Sim> all;
                try { all = ListOrig(actor, lot, baby); }
                finally { GafShow(l); }
                return GafSays("ghostromance", kGafLove, all.Count > plain.Count) ? all : plain;
            }
            public static List<Sim> ListOrig(Sim actor, Lot lot, bool baby) { return null; }
        }

        public class GafCaveHook
        {
            public static List<Sim> ListHook(Sim actor, Lot lot, bool baby)
            {
                List<Sim> plain = ListOrig(actor, lot, baby);
                List<GafMask> l = GafHide(GafDescs(new List<Sim>(lot.GetSims())));
                if (l == null) return plain;
                List<Sim> all;
                try { all = ListOrig(actor, lot, baby); }
                finally { GafShow(l); }
                return GafSays("ghostromance", kGafLove, all.Count > plain.Count) ? all : plain;
            }
            public static List<Sim> ListOrig(Sim actor, Lot lot, bool baby) { return null; }
        }

        // ---- ghostplaydate ----------------------------------------------------------------------------------------------

        static List<GafMask> sGafPlayMask;

        static void GafPlayEnd() { List<GafMask> l = sGafPlayMask; sGafPlayMask = null; GafShow(l); }

        static bool GafFamily(SimDescription d) { return GafAlive(d) && (d.Child || (d.Genealogy != null && d.Genealogy.Children.Count > 0)); }

        public class GafPlayHook
        {
            public static void AlarmHook()
            {
                List<SimDescription> ghosts = GafDescs(new List<Sim>(LotManager.Actors)).FindAll(GafFamily);
                if (ghosts.Count > 0)
                {
                    if (GafTry("ghostplaydate", kGafPlay)) { GafPlayEnd(); sGafPlayMask = GafHide(ghosts); GafDone(GafHidden(sGafPlayMask), kGafPlay); }
                }
                try { AlarmOrig(); }
                finally { GafPlayEnd(); }
            }
            public static void AlarmOrig() { }
        }

        public class GafCallHook
        {
            // The call may take time: EA has made its choice by now.
            public static void CallHook(PhoneCall call, float timeoutInMinutes) { GafPlayEnd(); CallOrig(call, timeoutInMinutes); }
            public static void CallOrig(PhoneCall call, float timeoutInMinutes) { }
        }

        // ---- ghostnpcparty ----------------------------------------------------------------------------------------------

        public class GafPartyHook
        {
            public static void HostHook(List<SimDescription> hosts, Party.PartyType type)
            {
                List<SimDescription> all = new List<SimDescription>(hosts);
                HostOrig(hosts, type);
                List<GafMask> l = GafHide(all);
                if (l == null) return;
                try { HostOrig(all, type); }
                finally { GafShow(l); }
                if (all.Count <= hosts.Count) return;
                GafCount("ghostnpcparty", kGafParty);
                if (!ShortcutOn("ghostnpcparty")) return;
                hosts.Clear();
                hosts.AddRange(all);
            }
            public static void HostOrig(List<SimDescription> hosts, Party.PartyType type) { }

            public static bool GuestHook(SimDescription guest, SimDescription host, Relationship rel)
            {
                if (GuestOrig(guest, host, rel)) return true;
                List<GafMask> l = GafHide(guest);
                if (l == null) return false;
                bool yes;
                try { yes = GuestOrig(guest, host, rel); }
                finally { GafShow(l); }
                return GafSays("ghostnpcparty", kGafParty, yes);
            }
            public static bool GuestOrig(SimDescription guest, SimDescription host, Relationship rel) { return false; }
        }

        // ---- ghostwork --------------------------------------------------------------------------------------------------

        public class GafCopHook
        {
            public bool PartnerHook()
            {
                if (PartnerOrig()) return true;
                List<GafMask> l = GafHide(sGafPartner.GetValue(this) as SimDescription);
                if (l == null) return false;
                bool yes;
                try { yes = PartnerOrig(); }
                finally { GafShow(l); }
                return GafSays("ghostwork", kGafWork, yes);
            }
            public bool PartnerOrig() { return false; }
        }

        public class GafLostHook
        {
            // A dead owner's box stops looking for its owner; a playable ghost still performs.
            public void LostHook()
            {
                SimDescription d = sGafBoxOwner.GetValue(this) as SimDescription;
                List<GafMask> l = null;
                if (GafAlive(d) && d.CreatedSim != null)
                {
                    if (GafTry("ghostwork", kGafWork)) { l = GafHide(d); GafDone(GafHidden(l), kGafWork); }
                }
                try { LostOrig(); }
                finally { GafShow(l); }
            }
            public void LostOrig() { }
        }

        // ---- ghosturnkeep -----------------------------------------------------------------------------------------------

        // After EA's two steps (the repro calls this one): the urn of a playable ghost is in no inventory and not in the world, or gone.
        public static void GafKeepUrn(Urnstone urn, Sim ghost, string epitaph)
        {
            if (ghost == null || ghost.HasBeenDestroyed || ghost.Inventory == null || !GafAlive(ghost.SimDescription)) return;
            bool gone = urn == null || urn.HasBeenDestroyed;
            if (!gone && (urn.InWorld || urn.InInventory)) return;
            if (!GafTry("ghosturnkeep", kGafUrn)) return;
            if (!gone)
            {
                if (!ghost.Inventory.TryToAdd(urn) && ghost.Household.SharedFamilyInventory != null) ghost.Household.SharedFamilyInventory.Inventory.TryToAdd(urn);
                GafDone(!urn.HasBeenDestroyed && urn.InInventory, kGafUrn);
                return;
            }
            Urnstone.SimToPlayableGhost(ghost);  // EA's own way to give a ghost its urn
            // It is in the ghost's inventory. FindGhostsGrave lists a new object only from the next script tick on.
            Urnstone made = null;
            foreach (Urnstone u in ghost.Inventory.FindAll<Urnstone>(false)) if (u != null && !u.HasBeenDestroyed && u.DeadSimsDescription == ghost.SimDescription) { made = u; break; }
            if (made == null) made = Urnstone.FindGhostsGrave(ghost);
            if (made != null && !string.IsNullOrEmpty(epitaph)) sGafEpitaph.SetValue(made, epitaph);
            GafDone(made != null && (made.InInventory || made.InWorld), kGafUrn);
        }

        public class GafBindHook
        {
            public bool BindHook(Household newHousehold, Vector3 ghostPosition)
            {
                Urnstone u = (Urnstone)(object)this;
                bool ok = BindOrig(newHousehold, ghostPosition);
                try { if (ok && u.DeadSimsDescription != null) GafKeepUrn(u, u.DeadSimsDescription.CreatedSim, null); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGafUrn + 2]++; }
                return ok;
            }
            public bool BindOrig(Household newHousehold, Vector3 ghostPosition) { return false; }
        }

        public class GafReturnHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Urnstone u = i.Target as Urnstone;
                string words = u != null && sGafEpitaph != null ? sGafEpitaph.GetValue(u) as string : null;
                bool ok = RunOrig();
                try { if (!ok && u != null && u.HasBeenDestroyed) GafKeepUrn(u, i.InstanceActor as Sim, words); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGafUrn + 2]++; }
                return ok;
            }
            public bool RunOrig() { return false; }
        }
    }
}
