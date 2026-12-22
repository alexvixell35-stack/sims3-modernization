using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/7402 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // One NPC (or a Sim made for the test) is marked as a playable ghost for the length of the test: EA's ghost flag and a death type,
    // no urn and no ghost look. Each step first asks EA's method with the Sim alive, where it has to work, then with the ghost.
    //   oppghosttarget_force:    is an opportunity with the ghost as its target dead? BROKEN = yes.
    //   ghostplayableaway_force: a ghost of a household that is not in the world: is it a playable ghost? BROKEN = no.
    //   ghostanniversary_force:  a couple's wedding day with one ghost (Seasons needed). BROKEN = no anniversary.
    //   ghostlookats_force:      one pass of EA's idle look-ats for the ghost. BROKEN = EA stops at the first line.
    //   ghostinvest_force:       may the ghost invest in a rabbit hole? BROKEN = no.
    //   ghostromance_force:      may a love letter go to the ghost? BROKEN = no. The other four places share the code and are not forced.
    //   ghostplaydate_force:     a child of the selected Sim and a ghost child who are friends (both made for the test); EA's weekend alarm is
    //                            run up to 40 times. BROKEN = the ghost child's parent is never the one who calls.
    //   ghostnpcparty_force:     may the ghost be a guest at an NPC party? BROKEN = no.
    //   ghostwork_force:         a police partner who is a ghost (two career objects that belong to nobody). BROKEN = no valid partner.
    //   ghosturnkeep_force:      an urn that is in no inventory and not in the world, then the step after EA's binding. BROKEN = still lost.
    // undo takes every mark back and removes what was made.
    public static partial class Handlers
    {
        static void RegisterForceGhostAlive()
        {
            Dispatcher.Register("oppghosttarget_force", delegate (Args a) { return GafRun(a, 0); });
            Dispatcher.Register("ghostplayableaway_force", delegate (Args a) { return GafRun(a, 1); });
            Dispatcher.Register("ghostanniversary_force", delegate (Args a) { return GafRun(a, 2); });
            Dispatcher.Register("ghostlookats_force", delegate (Args a) { return GafRun(a, 3); });
            Dispatcher.Register("ghostinvest_force", delegate (Args a) { return GafRun(a, 4); });
            Dispatcher.Register("ghostromance_force", delegate (Args a) { return GafRun(a, 5); });
            Dispatcher.Register("ghostplaydate_force", delegate (Args a) { return GafRun(a, 6); });
            Dispatcher.Register("ghostnpcparty_force", delegate (Args a) { return GafRun(a, 7); });
            Dispatcher.Register("ghostwork_force", delegate (Args a) { return GafRun(a, 8); });
            Dispatcher.Register("ghosturnkeep_force", delegate (Args a) { return GafRun(a, 9); });
        }

        static readonly string[] kGafSwitch = { "oppghosttarget", "ghostplayableaway", "ghostanniversary", "ghostlookats", "ghostinvest", "ghostromance", "ghostplaydate", "ghostnpcparty", "ghostwork", "ghosturnkeep" };
        static readonly int[] kGafWould = { 63060, 63063, 63066, 63069, 63072, 63075, 63078, 63081, 63084, 63087 };
        const BindingFlags kGafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGafBase;
        static bool sGafSet;
        delegate bool GafAskInvest(Sim a, RabbitHole t, bool auto, ref GreyedOutTooltipCallback tip);
        delegate bool GafAskLetter(SimDescription a, IMiniSimDescription b);
        delegate bool GafAskGuest(SimDescription a, SimDescription b, Relationship r);
        delegate bool GafAskPartner();
        delegate void GafStep(Urnstone u, Sim s, string e);
        static Sim sGafSim, sGafOther;
        static SimDescription sGafGhost, sGafMadeA, sGafMadeB;
        static Household sGafHome;
        static Urnstone sGafUrn;
        static SimDescription.DeathType sGafWas;
        static bool sGafBug, sGafRel;
        static string sGafWhat;

        static bool GafFits(Sim s, Sim not)
        {
            return s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsPregnant
                && !s.SimDescription.IsNeverSelectable && s.Service == null && s.SimDescription.AssignedRole == null && s.LotHome != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping
                && s.SimInRabbitHolePosture == false && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager.CurrentOccultTypes == Sims3.UI.Hud.OccultTypes.None && s.Household != null && !s.Household.IsSpecialHousehold;
        }

        static Sim GafPick(Dictionary<string, object> r, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (GafFits(s, not) && (not == null || (s.Household != not.Household && !s.Genealogy.IsBloodRelated(not.Genealogy) && Relationship.Get(s, not, false) == null)))
                {
                    r["sim" + (not == null ? "" : "2")] = s.FullName;
                    return s;
                }
            throw new McpException("no adult NPC with a home for the test" + (not == null ? "" : " who has never met the first one"));
        }

        static FieldInfo GafField(Type t, string name)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                FieldInfo f = b.GetField(name, kGafAll | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            throw new McpException("not found: " + t.Name + "." + name);
        }

        static void GafMark(SimDescription d)
        {
            sGafGhost = d;
            sGafWas = d.DeathStyle;
            d.IsGhost = true;
            GafField(typeof(SimDescription), "mDeathStyle").SetValue(d, SimDescription.DeathType.OldAge);
        }

        static void GafUnmark()
        {
            if (sGafGhost == null) return;
            sGafGhost.IsGhost = false;
            GafField(typeof(SimDescription), "mDeathStyle").SetValue(sGafGhost, sGafWas);
            sGafGhost = null;
        }

        static object GafEmpty(Type t) { return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(t); }

        static SimDescription GafChild(Sim parent)
        {
            SimDescription c = Genetics.MakeSim(CASAgeGenderFlags.Child);
            if (c == null) throw new McpException("EA made no child");
            c.FirstName = "Test";
            c.LastName = parent.SimDescription.LastName;
            parent.Household.Add(c);
            parent.Genealogy.AddChild(c.Genealogy);
            if (c.Instantiate(parent.Position) == null) throw new McpException("the child was not placed");
            return c;
        }

        static void GafExpect(bool ok, string what) { if (!ok) throw new McpException("EA's method does not say yes for the living Sim either: " + what); }

        // One pass of EA's idle look-ats; true = it got past the test for a death type. The mark is a current look-at that no object has:
        // the end of EA's pass always replaces it, with a new object or with none. (mCurrentObjectIsInvalid, the mark before, is set again by
        // EA whenever nothing is looked at yet, so it said "stopped" for every living Sim: 12-22 load.)
        static bool GafLooked(Sim s)
        {
            LookAtManager m = s.LookAtManager;
            if (m == null) return false;
            FieldInfo at = GafField(typeof(LookAtManager), "mEnvironmentLookAt");
            ObjectGuid mark = new ObjectGuid(0xFFFFFFFFFFFFFFF1uL);
            m.ClearAllLookAts(true);
            at.SetValue(m, mark);
            m.ProcessEnvironmentLookAts();
            bool ran = (ObjectGuid)at.GetValue(m) != mark;
            if (!ran) at.SetValue(m, ObjectGuid.InvalidObjectGuid);
            return ran;
        }

        static object GafRun(Args a, int part)
        {
            RequireLive();
            string sw = kGafSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GafUndo(); sGafSet = true; GafSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGafSet; GafUndo(); return r; }
            if (!sGafSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 63089) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGafBase = (int[])c.Clone(); GafTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGafBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGafWould[part];
            int would = c[ws] - sGafBase[ws], fixd = c[ws + 1] - sGafBase[ws + 1], err = c[ws + 2] - sGafBase[ws + 2];
            bool bug;
            string detail = GafRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GafSetup(int part, Dictionary<string, object> r)
        {
            if (part == 1)
            {
                sGafHome = Household.Create();
                sGafHome.SetName("Ghost test");
                sGafMadeA = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                if (sGafMadeA == null) throw new McpException("EA made no Sim");
                sGafHome.Add(sGafMadeA);
                return;
            }
            sGafSim = GafPick(r, null);
            if (part == 2 || part == 5 || part == 7) sGafOther = GafPick(r, sGafSim);
            if (part == 2 && !GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("ghostanniversary_force: Seasons is not installed");
            if (part == 6)
            {
                Sim me = PlumbBob.SelectedActor;
                if (me == null || !me.IsHuman || !me.SimDescription.TeenOrAbove || me.LotHome == null) throw new McpException("ghostplaydate_force: the selected Sim must be a teen or older human with a home");
                sGafMadeA = GafChild(me);
                sGafMadeB = GafChild(sGafSim);
                Relationship.Get(sGafMadeA, sGafMadeB, true).LTR.UpdateLiking(80f);
            }
        }

        static void GafTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                Opportunity o = (Opportunity)GafEmpty(typeof(Opportunity));
                o.TargetObject = sGafSim;
                GafExpect(!o.IsTargetDeleted(), "Opportunity.IsTargetDeleted");
                GafMark(sGafSim.SimDescription);
                sGafBug = o.IsTargetDeleted();
                sGafWhat = "opportunity target counts as deleted " + sGafBug;
            }
            else if (part == 1)
            {
                GafMark(sGafMadeA);
                sGafBug = !sGafMadeA.IsPlayableGhost;
                sGafWhat = "ghost outside the world is a playable ghost " + !sGafBug;
            }
            else if (part == 2)
            {
                Relationship rel = Relationship.Get(sGafSim, sGafOther, true);
                sGafRel = true;
                rel.LTR.ForceChangeState(LongTermRelationshipTypes.Spouse);
                WeddingAnniversary w = new WeddingAnniversary(SeasonsManager.CurrentSeason, (int)SeasonsManager.DaysElapsed);
                w.SimA = sGafSim.SimDescription;
                w.SimB = sGafOther.SimDescription;
                GafField(typeof(WeddingAnniversary), "mTimeWhenMarried").SetValue(w, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 5f));
                w.CheckForWeddingAnniversary();
                GafExpect(w.AnniversaryCount == 1, "WeddingAnniversary.CheckForWeddingAnniversary");
                GafMark(sGafSim.SimDescription);
                w.CheckForWeddingAnniversary();
                sGafBug = w.AnniversaryCount == 1;
                sGafWhat = "anniversary of a ghost and a living Sim was held " + !sGafBug;
            }
            else if (part == 3)
            {
                // The first Sim for whom EA's pass gets past its first test alive (an object to look at in his room, look-ats not switched off).
                if (!GafLooked(sGafSim))
                {
                    Sim found = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (GafFits(s, null) && GafLooked(s)) { found = s; break; }
                    GafExpect(found != null, "LookAtManager.ProcessEnvironmentLookAts, for every NPC in town");
                    sGafSim = found;
                    r["sim"] = found.FullName;
                }
                sGafBase = (int[])((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters")).Clone();
                GafMark(sGafSim.SimDescription);
                sGafBug = !GafLooked(sGafSim);
                sGafWhat = "idle look-ats of the ghost ran " + !sGafBug;
            }
            else if (part == 4)
            {
                sGafSim.ModifyFunds(200000);
                GafAskInvest ask = (GafAskInvest)Delegate.CreateDelegate(typeof(GafAskInvest), RabbitHole.InvestInRabbithole.InvestSingleton, typeof(RabbitHole.InvestInRabbithole.Definition).GetMethod("Test", kGafAll | BindingFlags.DeclaredOnly));  // bind-ok: EA's concrete method
                RabbitHole place = null;
                GreyedOutTooltipCallback tip = null;
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (h != null && h.InWorld && ask(sGafSim, h, false, ref tip)) { place = h; break; }
                try
                {
                    GafExpect(place != null, "InvestInRabbithole");
                    GafMark(sGafSim.SimDescription);
                    sGafBug = !ask(sGafSim, place, false, ref tip);
                }
                finally { sGafSim.ModifyFunds(-200000); }
                sGafWhat = "ghost may invest " + !sGafBug;
            }
            else if (part == 5)
            {
                GafAskLetter ask = (GafAskLetter)Delegate.CreateDelegate(typeof(GafAskLetter), typeof(Sims3.Gameplay.Core.Mailbox.WriteLoveLetterMailboxInteraction.Definition).GetMethod("CanWriteLetterTo", kGafAll));  // bind-ok: EA's concrete static method
                GafExpect(ask(sGafOther.SimDescription, sGafSim.SimDescription), "CanWriteLetterTo");
                GafMark(sGafSim.SimDescription);
                sGafBug = !ask(sGafOther.SimDescription, sGafSim.SimDescription);
                sGafWhat = "love letter to the ghost allowed " + !sGafBug;
            }
            else if (part == 6)
            {
                GafMark(sGafMadeB);
                FieldInfo who = GafField(typeof(PlayDateManager), "mPlayDateVisitors");
                bool called = false;
                for (int i = 0; i < 40 && !called; i++)
                {
                    PlayDateManager.ClearStatics();
                    PlayDateManager.OnDailyPlayDateCheckAlarm();
                    List<Sim> v = who.GetValue(null) as List<Sim>;
                    called = v != null && v.Contains(sGafSim);
                }
                sGafBug = !called;
                sGafWhat = "the ghost child's parent called about a play date " + called;
            }
            else if (part == 7)
            {
                GafAskGuest ask = (GafAskGuest)Delegate.CreateDelegate(typeof(GafAskGuest), typeof(NpcParty).GetMethod("NpcGuestTest", kGafAll, null, new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(Relationship) }, null));  // bind-ok: EA's concrete static method
                GafExpect(ask(sGafSim.SimDescription, sGafOther.SimDescription, null), "NpcGuestTest");
                GafMark(sGafSim.SimDescription);
                sGafBug = !ask(sGafSim.SimDescription, sGafOther.SimDescription, null);
                sGafWhat = "ghost may be a party guest " + !sGafBug;
            }
            else if (part == 8)
            {
                SimDescription d = sGafSim.SimDescription, me = PlumbBob.SelectedActor.SimDescription;
                LawEnforcement mine = (LawEnforcement)GafEmpty(typeof(LawEnforcement)), theirs = (LawEnforcement)GafEmpty(typeof(LawEnforcement));
                FieldInfo partner = GafField(typeof(LawEnforcement), "mPartner"), job = GafField(d.CareerManager.GetType(), "mJob");
                mine.OwnerDescription = me; partner.SetValue(mine, d);
                theirs.OwnerDescription = d; partner.SetValue(theirs, me);
                GafAskPartner ask = (GafAskPartner)Delegate.CreateDelegate(typeof(GafAskPartner), mine, typeof(LawEnforcement).GetMethod("HasValidPartner", kGafAll));  // bind-ok: EA's concrete private method
                object own = job.GetValue(d.CareerManager);
                job.SetValue(d.CareerManager, theirs);
                try
                {
                    GafExpect(ask(), "HasValidPartner");
                    GafMark(d);
                    sGafBug = !ask();
                }
                finally { job.SetValue(d.CareerManager, own); }
                sGafWhat = "ghost is a valid police partner " + !sGafBug;
            }
            else
            {
                GafMark(sGafSim.SimDescription);
                sGafUrn = Urnstone.CreateGrave(sGafSim.SimDescription, false, false);
                if (sGafUrn == null) throw new McpException("ghosturnkeep_force: EA made no urn");
                sGafUrn.RemoveFromWorld();
                System.Reflection.MethodInfo step = null;
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = a.GetType("Ts3Fixes.Fixes");
                    if (t != null) step = t.GetMethod("GafKeepUrn", kGafAll);
                    if (step != null) break;
                }
                if (step == null) throw new McpException("Ts3Fixes.Fixes.GafKeepUrn not found (an older ts3fixes package)");
                ((GafStep)Delegate.CreateDelegate(typeof(GafStep), step))(sGafUrn, sGafSim, null);  // bind-ok: ts3fixes' public static method
                sGafBug = !sGafUrn.InInventory;
                sGafWhat = "urn is in an inventory " + !sGafBug;
            }
            GafUnmark();
        }

        static string GafRead(int part, out bool bug)
        {
            bug = sGafBug;
            return sGafWhat;
        }

        static void GafUndo()
        {
            GafUnmark();
            if (sGafUrn != null && !sGafUrn.HasBeenDestroyed)
            {
                sGafUrn.DeadSimsDescription = null;  // EA's Dispose removes the dead Sim with its urn; this one lives
                if (sGafSim != null && !sGafSim.HasBeenDestroyed && sGafUrn.InInventory) sGafSim.Inventory.TryToRemove(sGafUrn);
                sGafUrn.Destroy();
            }
            if (sGafRel && sGafSim != null && sGafOther != null)
            {
                Relationship rel = Relationship.Get(sGafSim, sGafOther, false);
                if (rel != null) Relationship.RemoveRelationship(rel);  // they had never met
                sGafSim.BuffManager.RemoveElement(BuffNames.AnniversaryTime);
                sGafOther.BuffManager.RemoveElement(BuffNames.AnniversaryTime);
            }
            if (sGafMadeB != null) PlayDateManager.ClearStatics();
            foreach (SimDescription d in new SimDescription[] { sGafMadeA, sGafMadeB }) if (d != null && d.IsValidDescription) d.Dispose();
            if (sGafHome != null) sGafHome.Dispose();
            sGafSim = null; sGafOther = null; sGafMadeA = null; sGafMadeB = null; sGafHome = null; sGafUrn = null; sGafBug = false; sGafRel = false; sGafWhat = null;
            sGafSet = false; sGafBase = null;
        }
    }
}
