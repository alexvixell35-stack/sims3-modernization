using System;
using System.Reflection;
using Sims3.Gameplay;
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
    public static partial class Fixes
    {
        delegate void KmrMergeFn(MiniSimDescription msd);
        delegate void KmrMiniFn(MiniRelationship mr);
        delegate void KmrCopyFn(LongTermRelationship ltr);
        delegate void KmrStateFn(Ltr s);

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
