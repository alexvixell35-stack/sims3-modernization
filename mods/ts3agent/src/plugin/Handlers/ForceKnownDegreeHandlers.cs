using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12543. The selected Sim's relationship with another human Sim is used with scratch data: the other
    // Sim gets one finished degree (A) and one just begun (B), the known degrees and the school flag are swapped, and the entry EA
    // writes for a trip goes to a scratch MiniSimDescription that is in no list. Set-up, EA's own calls, reading and clean-up are
    // one command without a yield. The line: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const BindingFlags kKdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kKdfOnce = 120506, kKdfTravel = 120509;
        static readonly Type sKdfGm = typeof(GenericManager<AcademicDegreeNames, AcademicDegreeStaticData, AcademicDegree>), sKdfInfo = typeof(InformationLearnedAboutSim);
        static readonly FieldInfo sKdfValues = sKdfGm.GetField("mValues", kKdfAll), sKdfKnown = sKdfInfo.GetField("DegreesKnown", kKdfAll), sKdfSchool = sKdfInfo.GetField("mAlmaMaterKnown", kKdfAll);
        delegate void KdfLoadFn(MiniRelationship m);

        static void RegisterForceKnownDegree()
        {
            Dispatcher.Register("degreeonce_force", DegreeOnceForce);
            Dispatcher.Register("knowntravel_force", KnownTravelForce);
            Dispatcher.Register("knowntravel_trip", KnownTravelTrip);
        }

        static object DegreeOnceForce(Args a)
        {
            RequireLive();
            return KdfRun("degreeonce", kKdfOnce);
        }

        static object KnownTravelForce(Args a)
        {
            RequireLive();
            return KdfRun("knowntravel", kKdfTravel);
        }

        class KdfPair
        {
            public SimDescription Me, Other;
            public Relationship Rel;
            public InformationLearnedAboutSim Info;
            public MiniSimDescription Entry;
            public AcademicDegreeNames A, B;

            public List<AcademicDegreeNames> Know(params AcademicDegreeNames[] l)
            {
                List<AcademicDegreeNames> n = new List<AcademicDegreeNames>(l);
                sKdfKnown.SetValue(Info, n);
                return n;
            }

            // EA writes the entry for a trip.
            public MiniRelationship Write()
            {
                Entry.AddMiniRelationship(Me, Rel, false);
                return (MiniRelationship)Entry.GetMiniRelationship(Other);
            }

            // the tooltip's degree rows and the icons in them
            public void Rows(out int rows, out int icons)
            {
                rows = icons = 0;
                foreach (KnownInfo k in ((HudModel)Sims3.UI.Responder.Instance.HudModel).GetKnownInfoList(Other, Info))
                    if (k.mType == KnownInfoType.Degree) { rows++; icons += k.mDegreeIcons.Count; }
            }
        }

        static bool KdfFits(SimDescription d, SimDescription me)
        {
            return d != null && d != me && d.IsHuman && d.TeenOrAbove && d.CareerManager != null && d.CareerManager.DegreeManager != null;
        }

        // A Sim of the household, else any Sim the selected one knows.
        static Relationship KdfRelationship(SimDescription me)
        {
            Relationship other = null;
            foreach (Relationship r in Relationship.GetRelationships(me))
            {
                SimDescription d = r.GetOtherSimDescription(me);
                if (!KdfFits(d, me)) continue;
                if (d.Household == me.Household) return r;
                if (other == null) other = r;
            }
            return other;
        }

        static object KdfRun(string name, int slot)
        {
            Sim s = PlumbBob.SelectedActor;
            SimDescription me = s != null ? s.SimDescription : null;
            if (me == null || !me.IsHuman) throw new McpException(name + "_force: no selected human Sim");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kKdfTravel + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            List<AcademicDegreeStaticData> all = new List<AcademicDegreeStaticData>();
            foreach (DictionaryEntry kv in (IDictionary)sKdfGm.GetField("sDictionary", kKdfAll).GetValue(null))
                if (((AcademicDegreeStaticData)kv.Value).RequiredNumberOfCredit > 0) all.Add((AcademicDegreeStaticData)kv.Value);
            if (all.Count < 2) throw new McpException(name + "_force: no degrees (needs University Life)");
            KdfPair p = new KdfPair();
            p.Me = me;
            p.Rel = KdfRelationship(me);
            if (p.Rel == null) throw new McpException(name + "_force: the selected Sim knows no human teen or older (make_sim first)");
            p.Other = p.Rel.GetOtherSimDescription(me);
            p.Info = p.Rel.InformationAbout(p.Other);
            p.A = all[0].AcademicDegreeName;
            p.B = all[1].AcademicDegreeName;
            p.Entry = (MiniSimDescription)typeof(MiniSimDescription).GetConstructor(kKdfAll, null, new Type[] { typeof(ulong), typeof(Genealogy), typeof(bool) }, null)
                .Invoke(new object[] { me.SimDescriptionId, me.Genealogy, true });
            Dictionary<ulong, AcademicDegree> degrees = new Dictionary<ulong, AcademicDegree>();
            degrees[(ulong)p.A] = new AcademicDegree(p.A, all[0], all[0].RequiredNumberOfCredit);
            degrees[(ulong)p.B] = new AcademicDegree(p.B, all[1], 0);
            AcademicDegreeManager m = p.Other.CareerManager.DegreeManager;
            object values = sKdfValues.GetValue(m), known = sKdfKnown.GetValue(p.Info), school = sKdfSchool.GetValue(p.Info);
            int w = c[slot], f = c[slot + 1], x = c[slot + 2];
            bool bug, right;
            string text;
            try
            {
                sKdfValues.SetValue(m, degrees);
                text = slot == kKdfOnce ? KdfOnceRun(p, out bug, out right) : KdfTravelRun(p, out bug, out right);
            }
            finally
            {
                sKdfValues.SetValue(m, values);
                sKdfKnown.SetValue(p.Info, known);
                sKdfSchool.SetValue(p.Info, school);
            }
            p.Rel.UpdateSocializingUI();  // the panel may have read the scratch data
            w = c[slot] - w; f = c[slot + 1] - f; x = c[slot + 2] - x;
            bool? on = ModOn(name);
            string verdict = x > 0 ? "NOBUG" : on != true && bug && w > 0 && f == 0 ? "BROKEN" : on == true && right && f > 0 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = name + " force (switch " + (on == true ? "on" : "off") + "): " + text + "; w/f/e " + w + "/" + f + "/" + x + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = x;
            return r;
        }

        static string KdfOnceRun(KdfPair p, out bool bug, out bool right)
        {
            List<AcademicDegreeNames> l = p.Know();
            p.Info.LearnAboutDegree(p.A);
            p.Info.LearnAboutDegree(p.A);
            int learned = l.Count, rows, icons, empty, none;
            p.Know(p.A, p.A);
            p.Rows(out rows, out icons);
            p.Know(p.B);
            p.Rows(out empty, out none);
            p.Know(p.A);
            p.Write();
            int kept = p.Write().DegreesKnown.Count;
            bool setUp = rows == 1 && none == 0;
            bug = setUp && learned == 2 && icons == 2 && empty == 1;  // kept: 2 in EA's code, 1 with simler90's core (DegreeAddMiniRelFix)
            right = setUp && learned == 1 && icons == 1 && empty == 0 && kept == 1;
            return "learned " + learned + ", icons " + icons + ", empty rows " + empty + ", kept " + kept;
        }

        static string KdfTravelRun(KdfPair p, out bool bug, out bool right)
        {
            sKdfSchool.SetValue(p.Info, true);
            p.Know(p.A);
            MiniRelationship entry = p.Write();
            // the relationship made anew when the body comes back
            InformationLearnedAboutSim fresh = new InformationLearnedAboutSim(p.Me, p.Rel);
            KdfLoadFn load = (KdfLoadFn)Delegate.CreateDelegate(typeof(KdfLoadFn), fresh, sKdfInfo.GetMethod("UpdateFromMiniRelationship", kKdfAll));  // bind-ok: internal, swapped by the fix; MethodInfo.Invoke on it throws TargetException
            load(entry);
            bool school = (bool)sKdfSchool.GetValue(fresh), setUp = entry.DegreesKnown.Count == 1;
            int n = fresh.NumDegreesKnown();
            bug = setUp && !school && n == 0;
            right = setUp && school && n == 1 && fresh.KnowsDegree(p.A);
            return "after the trip: school " + (school ? "known" : "forgotten") + ", degrees " + n + " of 1";
        }

        // The pairs of the real trip: found again by id, every world load makes new objects. Home: somebody who stays in town; away: somebody met there.
        static ulong sKdtMe, sKdtHome, sKdtAway, sKdtDegree;
        static readonly List<ulong> sKdtUsed = new List<ulong>();

        // Real trip (repro knowntravel-trip). EA reads the entry written for a trip in two places, and only there: the relationship panel shows
        // those left behind from it (panel), and a Sim of another world who comes to town as a guest or moves in gets the relationship from it (guest).
        // home / away: the traveller gets to know the school and one finished degree of somebody in this town. The degrees stay: scratch save only.
        static object KnownTravelTrip(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            bool? on = ModOn("knowntravel");
            string arm = "knowntravel trip (switch " + (on == true ? "on" : "off") + "): ", text;
            bool school, degree;
            if (op == "home" || op == "away")
            {
                if (op == "home")
                {
                    if (PlumbBob.SelectedActor == null || !PlumbBob.SelectedActor.SimDescription.IsHuman) throw new McpException("knowntravel_trip: no selected human Sim");
                    sKdtMe = PlumbBob.SelectedActor.SimDescription.SimDescriptionId;
                }
                SimDescription who = KdtTeach(KdtMe());
                if (op == "home") sKdtHome = who.SimDescriptionId; else sKdtAway = who.SimDescriptionId;
                sKdtUsed.Add(who.SimDescriptionId);
                InformationLearnedAboutSim info = Relationship.Get(KdtMe(), who, false).InformationAbout(who);
                text = op + ", before: school " + KdtWord(info.AlmaMaterKnown) + ", degree " + KdtWord(info.KnowsDegree((AcademicDegreeNames)sKdtDegree));
                arm = "knowntravel trip, ";
            }
            else if (op == "panel")
            {
                MiniSimDescription mine = MiniSimDescription.Find(sKdtMe), his = MiniSimDescription.Find(sKdtHome);
                MiniRelationship entry = mine == null || his == null ? null : mine.GetMiniRelationship(his) as MiniRelationship;
                if (entry == null || SimDescription.Find(sKdtHome) != null) throw new McpException("knowntravel_trip: no entry of somebody left at home");
                school = degree = false;
                foreach (KnownInfo row in entry.GetKnownInfo(mine, his)) { school |= row.mType == KnownInfoType.AlmaMater; degree |= row.mType == KnownInfoType.Degree && row.mDegreeIcons.Count > 0; }
                text = "panel abroad: school " + (school ? "shown" : "missing") + ", degree " + (degree ? "shown" : "missing") + (his.AlmaMater == Sims3.SimIFace.CAS.AlmaMater.None ? " (he has no school)" : "")
                    + "; verdict: " + (on == true ? school && degree ? "FIXED" : "BROKEN" : !school ? "BROKEN" : "NOBUG");
            }
            else if (op == "guest")
            {
                MiniSimDescription his = MiniSimDescription.Find(sKdtAway);
                if (his == null || his.Instantiated) throw new McpException("knowntravel_trip: nobody of the other world to unpack");
                SimDescription guest = his.UnpackSimAndUpdateRel();  // what EA does for a guest from abroad
                Relationship r = guest == null ? null : Relationship.Get(KdtMe(), guest, false);
                if (r == null) throw new McpException("knowntravel_trip: the guest has no relationship with the traveller");
                InformationLearnedAboutSim info = r.InformationAbout(guest);
                school = info.AlmaMaterKnown;
                degree = info.KnowsDegree((AcademicDegreeNames)sKdtDegree);
                text = "guest from abroad: school " + KdtWord(school) + ", degree " + KdtWord(degree) + ", liking " + (int)r.LTR.Liking + "; verdict: " + (on == true ? school && degree ? "FIXED" : "BROKEN" : !school && !degree ? "BROKEN" : "NOBUG");
            }
            else throw new McpException("knowntravel_trip: op home|away|panel|guest");
            Dictionary<string, object> o = Util.Obj();
            o["line"] = arm + text;
            return o;
        }

        static string KdtWord(bool known) { return known ? "known" : "forgotten"; }

        static SimDescription KdtMe()
        {
            SimDescription me = SimDescription.Find(sKdtMe);
            if (me == null) throw new McpException("knowntravel_trip: the traveller is not here");
            return me;
        }

        static SimDescription KdtTeach(SimDescription me)
        {
            SimDescription who = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == me.Household || h.IsSpecialHousehold || h.LotHome == null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                    if (who == null && KdfFits(d, me) && d.YoungAdultOrAbove && d.AlmaMater != Sims3.SimIFace.CAS.AlmaMater.None && !sKdtUsed.Contains(d.SimDescriptionId)) who = d;
            }
            if (who == null) throw new McpException("knowntravel_trip: nobody in town fits");
            AcademicDegreeStaticData data = null;
            foreach (DictionaryEntry kv in (IDictionary)sKdfGm.GetField("sDictionary", kKdfAll).GetValue(null))
                if (data == null && ((AcademicDegreeStaticData)kv.Value).RequiredNumberOfCredit > 0) data = (AcademicDegreeStaticData)kv.Value;
            if (data == null) throw new McpException("knowntravel_trip: no degrees (needs University Life)");
            sKdtDegree = (ulong)data.AcademicDegreeName;
            ((IDictionary<ulong, AcademicDegree>)sKdfValues.GetValue(who.CareerManager.DegreeManager))[sKdtDegree] = new AcademicDegree(data.AcademicDegreeName, data, data.RequiredNumberOfCredit);
            Relationship made = Relationship.Get(me, who, true);
            made.LTR.UpdateLiking(40f);
            InformationLearnedAboutSim learned = made.InformationAbout(who);
            sKdfSchool.SetValue(learned, true);
            sKdfKnown.SetValue(learned, new List<AcademicDegreeNames>(new AcademicDegreeNames[] { data.AcademicDegreeName }));
            return who;
        }
    }
}
