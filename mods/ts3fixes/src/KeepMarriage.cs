using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using LtrBits = Sims3.Gameplay.Socializing.LongTermRelationship.InteractionBits;
using Ltr = Sims3.UI.Controller.LongTermRelationshipTypes;

namespace Ts3Fixes
{
    // keepmarriage (kKeepMarriage, docs/2090). A couple of a played family stood as "Friend", with no "ex" mark, though nobody had
    // broken up. EA's own ways out of a couple (break-up, divorce, a split household, death) always leave the BreakUp or Divorce mark
    // [verified, decompiled]. What can write "Friend" over a couple without one is a copy or a calculation:
    //
    // 1. The way home from a trip. PostTravelingFixUp gives every Sim who stayed at home the state in the Sim's travel record
    //    (SimDescription.MergeTravelInformation), Sim.Instantiate does it for one who came back (UpdateFromMiniRelationship), and a
    //    couple who travelled together gets a copy of the relationship from there (CopyLtr). None of them asks which side is older. A
    //    record from before the wedding makes the couple friends: no break-up, no mark, and both still name each other as partner.
    //    Now such a record is brought up to date first. A record with a Divorce, BreakUp, BreakEngagement or HaveBeenPartners mark
    //    is news from the trip and counts as in EA's code. On the way out nothing changes: there the home world is the newer side.
    // 2. CalculateLTRState answers "Stranger" in simler90's core when one side's family record has no Sim (EA's code crashes there).
    //    ChangeState then ends the couple although their marks still say married. For two adults that answer is now ignored.
    // 3. A save that already lost it: at a world load, two living Sims who name each other as partner but are no couple get the state
    //    back that their family record holds (married, engaged, going steady), without events, wishes or moodlets.
    //
    // 4. The lifetime reward Clean Slate. RomanceVisibilityState.ExecuteCleanSlateBehavior spares the partner, but finds him through his
    //    SimDescription, which is not loaded when he stayed at home during a trip (or lives in another world). It then makes the
    //    partner's travel record a plain "Friend" too, and the way home brings that to the couple. Now that record is left alone.
    //
    // Every other end of a couple without a mark is EA's to do, but it is written to the log with its caller.
    public static partial class Fixes
    {
        static readonly int kSwKeepMarriage = SwSlot("keepmarriage");
        const LtrBits kKmrOver = LtrBits.Divorce | LtrBits.BreakUp | LtrBits.BreakEngagement;
        const LtrBits kKmrCouple = LtrBits.Marry | LtrBits.Propose | LtrBits.MakeCommitment;
        static readonly FieldInfo sKmrState = typeof(LongTermRelationship).GetField("mCurrentLtr", kInstAll), sKmrBits = typeof(LongTermRelationship).GetField("mInteraction", kInstAll),
            sKmrParent = typeof(LongTermRelationship).GetField("mParent", kInstAll);
        static int sKmrKept, sKmrWould, sKmrMended, sKmrLines;

        static void ApplyKeepMarriage()
        {
            if (sKmrState == null || sKmrBits == null || sKmrParent == null) { AppliedLog().Add("keepmarriage: LongTermRelationship fields not found, not patched"); return; }
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(MiniSimDescription) }, typeof(KmrSimHook), "MergeHook", "MergeOrig");
            Patch(typeof(LongTermRelationship), "UpdateFromMiniRelationship", new Type[] { typeof(MiniRelationship) }, typeof(KmrHook), "MiniHook", "MiniOrig");
            Patch(typeof(LongTermRelationship), "CopyLtr", new Type[] { typeof(LongTermRelationship) }, typeof(KmrHook), "CopyHook", "CopyOrig");
            Patch(typeof(LongTermRelationship), "ChangeState", new Type[] { typeof(Ltr) }, typeof(KmrHook), "StateHook", "StateOrig");
            Patch(typeof(MiniRelationship), "CleanSlate", new Type[] { typeof(ulong) }, typeof(KmrSlateHook), "SlateHook", "SlateOrig");
            World.OnWorldLoadFinishedEventHandler -= KmrWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += KmrWorldLoaded;
        }

        static bool KmrIsCouple(Ltr s) { return s == Ltr.Spouse || s == Ltr.Fiancee || s == Ltr.Partner; }

        // A record that makes a couple anything else and holds no mark of an end is older than the couple.
        static bool KmrOld(Ltr home, Ltr record, LtrBits marks)
        {
            return KmrIsCouple(home) && !KmrIsCouple(record) && record != Ltr.Ex && record != Ltr.ExSpouse && (marks & (kKmrOver | LtrBits.HaveBeenPartners)) == 0;
        }

        static void KmrLine(LongTermRelationship l, string what)
        {
            if (sKmrLines++ >= 20) return;
            Relationship r = sKmrParent.GetValue(l) as Relationship;
            DiagLine("keepmarriage: " + (r == null ? "?" : r.SimDescriptionA.FullName + " + " + r.SimDescriptionB.FullName) + ": " + what);
        }

        // true: the travel record was brought up to date (switch on)
        static bool KmrRecord(LongTermRelationship l, MiniRelationship m)
        {
            if (m == null || !GameStates.TravellingHome || !KmrOld(l.CurrentLTR, m.CurrentLtr, m.InteractionBits)) return false;
            bool on = SwOn(kSwKeepMarriage);
            KmrLine(l, l.CurrentLTR + " at home, " + m.CurrentLtr + " in the travel record: " + (on ? "kept" : "left to EA"));
            if (!on) { sKmrWould++; return false; }
            sKmrKept++;
            m.CurrentLtr = l.CurrentLTR;
            m.InteractionBits |= l.LTRInteractionBits;
            return true;
        }

        public class KmrSimHook
        {
            public void MergeHook(MiniSimDescription msd)
            {
                try
                {
                    SimDescription me = (SimDescription)(object)this;
                    if (msd != null && me.Partner != null)
                    {
                        MiniRelationship m = msd.GetMiniRelationship(me.Partner) as MiniRelationship;
                        Relationship r = m == null ? null : Relationship.Get(me, me.Partner, false);
                        if (r != null) KmrRecord(r.LTR, m);
                    }
                }
                catch (Exception e) { DiagLine("keepmarriage: record: " + e.GetType().Name); }
                MergeOrig(msd);
            }
            public void MergeOrig(MiniSimDescription msd) { }
        }

        public class KmrHook
        {
            public void MiniHook(MiniRelationship mr)
            {
                try { KmrRecord((LongTermRelationship)(object)this, mr); }
                catch (Exception e) { DiagLine("keepmarriage: mini: " + e.GetType().Name); }
                MiniOrig(mr);
            }
            public void MiniOrig(MiniRelationship mr) { }

            public void CopyHook(LongTermRelationship ltr)
            {
                LongTermRelationship me = (LongTermRelationship)(object)this;
                Ltr was = me.CurrentLTR;
                if (!KmrIsCouple(was) || !GameStates.TravellingHome || !KmrOld(was, ltr.CurrentLTR, ltr.LTRInteractionBits)) { CopyOrig(ltr); return; }
                LtrBits marks = me.LTRInteractionBits;
                bool on = SwOn(kSwKeepMarriage);
                KmrLine(me, was + " at home, " + ltr.CurrentLTR + " on the trip: " + (on ? "kept" : "left to EA"));
                CopyOrig(ltr);
                if (!on) { sKmrWould++; return; }
                sKmrKept++;
                sKmrState.SetValue(me, was);
                sKmrBits.SetValue(me, me.LTRInteractionBits | marks);
            }
            public void CopyOrig(LongTermRelationship ltr) { }

            public void StateHook(Ltr newState)
            {
                LongTermRelationship me = (LongTermRelationship)(object)this;
                Ltr was = me.CurrentLTR;
                if (newState != was && KmrIsCouple(was) && !KmrIsCouple(newState) && newState != Ltr.Ex && newState != Ltr.ExSpouse && (me.LTRInteractionBits & kKmrOver) == 0)
                {
                    bool keep = false;
                    try { keep = KmrEnd(me, was, newState); }
                    catch (Exception e) { DiagLine("keepmarriage: state: " + e.GetType().Name); }
                    if (keep) return;
                }
                StateOrig(newState);
            }
            public void StateOrig(Ltr newState) { }
        }

        public class KmrSlateHook
        {
            public void SlateHook(ulong simCleaningSlate)
            {
                bool spare = false;
                try { spare = KmrSpare((MiniRelationship)(object)this, simCleaningSlate); }
                catch (Exception e) { DiagLine("keepmarriage: clean slate: " + e.GetType().Name); }
                if (!spare) SlateOrig(simCleaningSlate);
            }
            public void SlateOrig(ulong simCleaningSlate) { }
        }

        // The record of the partner who is not in this world. true: Clean Slate leaves it alone, as EA does for a partner who is here.
        static bool KmrSpare(MiniRelationship m, ulong id)
        {
            SimDescription me = SimDescription.Find(id);
            Genealogy g = me == null ? null : me.Genealogy;
            IMiniSimDescription p = g == null || g.Spouse == null ? null : g.Spouse.IMiniSimDescription;
            if (p == null || p.SimDescriptionId != m.SimDescriptionId) return false;
            bool on = SwOn(kSwKeepMarriage);
            if (sKmrLines++ < 20) DiagLine("keepmarriage: " + me.FullName + " + " + p.FullName + ": Clean Slate, " + m.CurrentLtr + " in the record: " + (on ? "kept" : "left to EA"));
            if (on) sKmrKept++; else sKmrWould++;
            return on;
        }

        // A couple is about to end without a mark. true: refuse it.
        static bool KmrEnd(LongTermRelationship l, Ltr was, Ltr to)
        {
            Relationship r = (Relationship)sKmrParent.GetValue(l);
            SimDescription a = r.SimDescriptionA, b = r.SimDescriptionB;
            if ((l.LTRInteractionBits & kKmrCouple) == 0 || !a.IsHuman || !b.IsHuman || !a.YoungAdultOrAbove || !b.YoungAdultOrAbove)
            {
                string from = HcCallers();
                if (from.IndexOf("RemoveInteractionBit") < 0) KmrLine(l, was + " became " + to + " without a break-up, from " + from);  // EA takes the marks off first and adds Divorce or BreakUp a line later
                return false;
            }
            bool on = SwOn(kSwKeepMarriage);
            KmrLine(l, was + " was to become " + to + " though their marks say couple: " + (on ? "kept" : "left to EA") + ", from " + HcCallers());
            if (on) sKmrKept++; else sKmrWould++;
            return on;
        }

        static void KmrWorldLoaded(object sender, EventArgs e)
        {
            try { if (SwOn(kSwKeepMarriage) && !GameStates.IsTravelling) KmrMend(); }
            catch (Exception x) { DiagLine("keepmarriage: at load: " + x); }
        }

        static int KmrMend()
        {
            int n = 0;
            foreach (SimDescription a in Household.EverySimDescription())
            {
                SimDescription b = a == null ? null : a.Partner;
                if (b == null || b.Partner != a || a.SimDescriptionId >= b.SimDescriptionId || !a.IsHuman || !b.IsHuman || !a.IsValidDescription || !b.IsValidDescription
                    || a.IsDead || b.IsDead || a.YoungAdultOrAbove != b.YoungAdultOrAbove || a.ChildOrBelow || b.ChildOrBelow) continue;
                LongTermRelationship l = Relationship.Get(a, b, true).LTR;
                if (KmrIsCouple(l.CurrentLTR) || (l.LTRInteractionBits & kKmrOver) != 0) continue;
                PartnerType t = a.Genealogy != null && b.Genealogy != null && a.Genealogy.Spouse == b.Genealogy ? a.Genealogy.PartnerType : PartnerType.None;
                Ltr was = l.CurrentLTR, to = t == PartnerType.Marriage ? Ltr.Spouse : t == PartnerType.Fiance ? Ltr.Fiancee : Ltr.Partner;
                sKmrState.SetValue(l, to);
                sKmrBits.SetValue(l, l.LTRInteractionBits | LtrBits.HaveBeenPartners | (to == Ltr.Spouse ? LtrBits.Marry : to == Ltr.Fiancee ? LtrBits.Propose : LtrBits.MakeCommitment));
                KmrLine(l, was + ", but both name each other as partner: " + to + " again");
                sKmrMended++; n++;
            }
            return n;
        }
    }
}
