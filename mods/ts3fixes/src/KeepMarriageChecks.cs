using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Controller;
using LtrBits = Sims3.Gameplay.Socializing.LongTermRelationship.InteractionBits;
using Ltr = Sims3.UI.Controller.LongTermRelationshipTypes;

namespace Ts3Fixes
{
    // Harness check of keepmarriage (repro keepmarriage-check, docs/2090): a married couple of the town goes through EA's own methods.
    //   record    the travel record of the first one says Friend, from before the wedding; EA's MergeTravelInformation on the way home
    //   divorced  the record says Ex Spouse with the Divorce mark: news from the trip, both switch settings take it
    //   back      the same old record through UpdateFromMiniRelationship (a Sim who came back)
    //   together  both travelled and the relationship made there says Friend; CopyLtr on the way home
    //   out       the same on the way out: the copy always wins
    //   answer    ChangeState(Stranger) while the marks say married
    //   load      the couple stands as Friend, both name each other as partner; the pass of a world load
    // Everything is put back after each case.
    //
    // KeepMarriageTrip (repro keepmarriage-trip) is the whole way of the lifetime reward Clean Slate with a real trip; the town is not saved:
    //   wed       the active Sim is married to somebody who stays at home
    //   slate     on the trip: EA's Clean Slate; what the partner's travel record says. With the switch on it runs first on the good record
    //   home      back home: what the couple and the record of the one who stayed are after Clean Slate ran without the fix
    //   merge     EA's MergeTravelInformation for the one who stayed, as EA's homecoming calls it. NRaas Traveler, if installed, brings the Sims
    //             home with its own code, which leaves this step out
    //   load      the pass of a world load over it
    public static partial class Fixes
    {
        delegate void KmrMergeFn(MiniSimDescription msd);
        delegate void KmrMiniFn(MiniRelationship mr);
        delegate void KmrCopyFn(LongTermRelationship ltr);
        delegate void KmrStateFn(Ltr s);

        static ulong sKmtMe, sKmtMate;

        public static object KeepMarriageTrip(string what)
        {
            string arm = "(switch " + (SwOn(kSwKeepMarriage) ? "on" : "off") + ")";
            SimDescription me = what == "wed" ? Sim.ActiveActor.SimDescription : SimDescription.Find(sKmtMe);
            if (me == null) throw new InvalidOperationException("keepmarriage: wed first");
            string line;
            if (what == "wed")
            {
                SimDescription mate = me.Partner;
                if (mate == null)
                    foreach (SimDescription d in Household.EverySimDescription())
                        if (d != me && d.IsHuman && d.YoungAdultOrAbove && !d.IsDead && d.IsValidDescription && d.Partner == null && d.Household != me.Household && d.Household != null
                            && !d.Household.IsSpecialHousehold && d.LotHome != null && d.Genealogy != null && !me.IsBloodRelated(d)) { mate = d; break; }
                if (mate == null) throw new InvalidOperationException("keepmarriage: nobody to marry in this town");
                Relationship.Get(me, mate, true).ForceChangeState(Ltr.Spouse);
                me.Genealogy.Marry(mate.Genealogy);
                sKmtMe = me.SimDescriptionId; sKmtMate = mate.SimDescriptionId;
                line = "keepmarriage wed: " + KmtState(me, mate);
            }
            else if (what == "slate")
            {
                if (SimDescription.Find(sKmtMate) != null) throw new InvalidOperationException("keepmarriage: the partner is in this world");
                MiniRelationship m = null;
                foreach (MiniRelationship x in MiniSimDescription.Find(sKmtMe).MiniRelationships) if (x.SimDescriptionId == sKmtMate) m = x;
                if (m == null) throw new InvalidOperationException("keepmarriage: no travel record of the partner");
                Ltr was = m.CurrentLtr;
                bool romance = m.AreRomantic();
                RomanceVisibilityState.ExecuteCleanSlateBehavior(me.CreatedSim);
                bool good = was == Ltr.Spouse && m.CurrentLtr == Ltr.Spouse;
                line = "keepmarriage slate " + arm + ": the partner at home was " + was + (romance ? "" : " (no romance: Clean Slate skips it)") + " in the travel record and is " + m.CurrentLtr
                    + " after Clean Slate, bits " + m.InteractionBits + "; verdict: " + (!romance ? "NOBUG" : good ? "FIXED" : "BROKEN");
            }
            else if (what == "home" || what == "merge" || what == "load")
            {
                SimDescription mate = SimDescription.Find(sKmtMate);
                MiniSimDescription stayed = MiniSimDescription.Find(sKmtMate);
                MiniRelationship m = stayed == null ? null : stayed.GetMiniRelationship(me) as MiniRelationship;
                if (what == "load") KmrWorldLoaded(null, null);
                if (what == "merge")
                {
                    FieldInfo data = typeof(GameStates).GetField("sTravelData", kStaticAll), changing = typeof(GameStates).GetField("sIsChangingWorlds", kStaticAll);
                    object dataWas = data.GetValue(null), changingWas = changing.GetValue(null);
                    try
                    {
                        object t = Activator.CreateInstance(data.FieldType, true);
                        FieldInfo st = data.FieldType.GetField("mState", kInstAll);
                        st.SetValue(t, Enum.Parse(st.FieldType, "EndVacation"));
                        data.SetValue(null, t);
                        changing.SetValue(null, true);
                        ((KmrMergeFn)Bind(typeof(KmrMergeFn), mate, typeof(SimDescription).GetMethod("MergeTravelInformation", kInstAll, null, new Type[] { typeof(MiniSimDescription) }, null)))(stayed);
                    }
                    finally { data.SetValue(null, dataWas); changing.SetValue(null, changingWas); }
                }
                bool good = Relationship.Get(me, mate, true).CurrentLTR == Ltr.Spouse;
                line = "keepmarriage " + what + (what == "home" ? " result" : " " + arm) + ": " + KmtState(me, mate) + ", travel record " + (m == null ? "none" : m.CurrentLtr.ToString())
                    + (what == "home" ? "" : "; verdict: " + (good ? "FIXED" : "BROKEN"));
            }
            else throw new ArgumentException("keepmarriage trip <wed|slate|home|merge|load>");
            DiagLine(line);
            return line;
        }

        static string KmtState(SimDescription a, SimDescription b)
        {
            LongTermRelationship l = Relationship.Get(a, b, true).LTR;
            return "the couple is " + l.CurrentLTR + ((l.LTRInteractionBits & kKmrOver) != 0 ? ", with an ex mark" : ", no ex mark") + (a.Partner == b && b.Partner == a ? ", still each other's partner" : ", partner gone")
                + ", family record " + (a.Genealogy.Spouse == b.Genealogy ? a.Genealogy.PartnerType.ToString() : "apart");
        }

        public static object KeepMarriageCheck(string what)
        {
            SimDescription a = null, b = null;
            foreach (SimDescription d in Household.EverySimDescription())
            {
                SimDescription p = d == null ? null : d.Partner;
                if (p == null || p.Partner != d || !d.IsHuman || !p.IsHuman || !d.YoungAdultOrAbove || !p.YoungAdultOrAbove || d.IsDead || p.IsDead) continue;
                Relationship x = Relationship.Get(d, p, false);
                if (x == null || x.CurrentLTR != Ltr.Spouse || (x.LTR.LTRInteractionBits & LtrBits.Marry) == 0) continue;
                a = d; b = p; break;
            }
            if (a == null) throw new InvalidOperationException("keepmarriage: no married couple in this town");
            LongTermRelationship l = Relationship.Get(a, b, false).LTR;
            LtrBits marks = l.LTRInteractionBits;
            float liking = l.Liking;
            if (MiniSimDescription.Find(a.SimDescriptionId) == null) MiniSimDescription.AddMiniSim(a);
            if (MiniSimDescription.Find(b.SimDescriptionId) == null) MiniSimDescription.AddMiniSim(b);
            MiniSimDescription am = MiniSimDescription.Find(a.SimDescriptionId);
            am.AddMiniRelationship(a, Relationship.Get(a, b, false), true);
            MiniRelationship m = (MiniRelationship)am.GetMiniRelationship(b);
            Ltr mState = m.CurrentLtr;
            LtrBits mBits = m.InteractionBits;
            float mValue = m.Value;
            FieldInfo data = typeof(GameStates).GetField("sTravelData", kStaticAll), changing = typeof(GameStates).GetField("sIsChangingWorlds", kStaticAll);
            object dataWas = data.GetValue(null), changingWas = changing.GetValue(null);
            int linesWas = sKmrLines;
            string end;
            bool still;
            try
            {
                if (what != "answer" && what != "load")
                {
                    object t = Activator.CreateInstance(data.FieldType, true);
                    FieldInfo st = data.FieldType.GetField("mState", kInstAll);
                    st.SetValue(t, Enum.Parse(st.FieldType, what == "out" ? "StartVacation" : "EndVacation"));
                    data.SetValue(null, t);
                    changing.SetValue(null, true);
                }
                LtrBits old = LtrBits.HasMet | LtrBits.HaveBeenFriends;
                if (what == "record" || what == "back") { m.CurrentLtr = Ltr.Friend; m.InteractionBits = old; m.Value = 60f; }
                if (what == "divorced") { m.CurrentLtr = Ltr.ExSpouse; m.InteractionBits = old | LtrBits.Divorce; m.Value = -30f; }
                if (what == "record" || what == "divorced") ((KmrMergeFn)Bind(typeof(KmrMergeFn), a, typeof(SimDescription).GetMethod("MergeTravelInformation", kInstAll, null, new Type[] { typeof(MiniSimDescription) }, null)))(am);
                else if (what == "back") ((KmrMiniFn)Bind(typeof(KmrMiniFn), l, typeof(LongTermRelationship).GetMethod("UpdateFromMiniRelationship", kInstAll)))(m);
                else if (what == "together" || what == "out")
                {
                    LongTermRelationship trip = new LongTermRelationship(l);
                    sKmrState.SetValue(trip, Ltr.Friend);
                    sKmrBits.SetValue(trip, old);
                    ((KmrCopyFn)Bind(typeof(KmrCopyFn), l, typeof(LongTermRelationship).GetMethod("CopyLtr", kInstAll)))(trip);
                }
                else if (what == "answer") ((KmrStateFn)Bind(typeof(KmrStateFn), l, typeof(LongTermRelationship).GetMethod("ChangeState", kInstAll)))(Ltr.Stranger);
                else if (what == "load")
                {
                    sKmrState.SetValue(l, Ltr.Friend);
                    sKmrBits.SetValue(l, old);
                    KmrWorldLoaded(null, null);
                }
                else throw new ArgumentException("keepmarriage <record|divorced|back|together|out|answer|load>");
                end = l.CurrentLTR.ToString();
                still = (l.LTRInteractionBits & LtrBits.Marry) != 0;
                end += still ? ", marked as married" : ", no marriage mark";
                end += a.Partner == b && b.Partner == a ? ", still each other's partner" : ", partner gone";
                end += (l.LTRInteractionBits & kKmrOver) != 0 ? ", with an ex mark" : ", no ex mark";
                still = still && l.CurrentLTR == Ltr.Spouse && a.Partner == b && b.Partner == a;
            }
            finally
            {
                data.SetValue(null, dataWas);
                changing.SetValue(null, changingWas);
                m.CurrentLtr = mState; m.InteractionBits = mBits; m.Value = mValue;
                sKmrState.SetValue(l, Ltr.Spouse);
                sKmrBits.SetValue(l, marks);
                if (a.Partner != b || b.Partner != a) a.SetPartner(b);
                if (a.Genealogy.Spouse != b.Genealogy) a.Genealogy.Marry(b.Genealogy);
                l.SetLiking(liking);
                sKmrLines = linesWas;
            }
            bool on = SwOn(kSwKeepMarriage);
            bool taken = what == "divorced" || what == "out";
            string verdict = taken ? "news from the trip taken: " + !still : "verdict: " + (still ? "FIXED" : "BROKEN");
            string line = "keepmarriage " + what + (taken ? " result (switch " : " (switch ") + (on ? "on" : "off") + "): a married couple is now " + end + "; " + verdict;
            DiagLine(line);
            return line;
        }
    }
}
