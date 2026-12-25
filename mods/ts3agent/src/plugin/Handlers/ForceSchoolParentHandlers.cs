using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros of docs/2046 (SchoolParent.cs): boardingtraitswap-force, forgivedecay-force, recitalreoffer-force,
    // playdatepair-force, schoolwarnreset-force, dreammanagerfirst-force. Each step: {op: "setup"} builds the bug state with
    // EA's own methods (reflection for private fields); {op: "trigger"} runs EA's swapped method once and keeps the ts3fixes
    // counters around it; {op: "read"} returns "line" = "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" plus
    // the counter deltas; {op: "undo"} puts back what setup changed. NPCs for every fix but playdatepair (EA's alarm only
    // walks the active household's children; playdatepairhh is on in both arms, its default).
    //  boardingtraitswap_force  an NPC child or teen gets full trait slots with one offensive trait of a boarding school (traits
    //                           saved, put back by undo); a BoardingSchoolInfo for it (not enrolled, no alarm), then EA's
    //                           AlarmCallbackSchoolUpdates with kDailyChanceTraitChange 100 and both skill chances 0 (restored).
    //  forgivedecay_force       an NPC child's Punishment gets 80 trouble points stamped now, then EA's ForgiveSim(sim, 50).
    //  recitalreoffer_force     an NPC child gets one child activity whose recital and audition were already offered and its
    //                           skill at max (activity list and skill put back by undo), then EA's CheckForSpecialEvent in a
    //                           one-shot task (an offer may open a dialog; the repro answers it with auto_dialog).
    //  playdatepair_force       an active-household child (switches the active household when this one has none) and an
    //                           NPC-run family whose only child dislikes ours while our parent likes theirs; EA's
    //                           OnDailyPlayDateCheckAlarm until its 33% roll passes (max 40), then the call is stopped.
    //  schoolwarnreset_force    an NPC student whose failing and honor-roll flags are set although the grade is above F and the
    //                           A streak is short, then EA's School.RegularWorkDayEndAlarmHandler.
    //  dreammanagerfirst_force  an NPC whose SleepDreamManager is null, then EA's GetSleepDreamManagerForSim.
    public static partial class Handlers
    {
        static void RegisterForceSchoolParent()
        {
            Dispatcher.Register("boardingtraitswap_force", ForceBoarding);
            Dispatcher.Register("forgivedecay_force", ForceForgive);
            Dispatcher.Register("recitalreoffer_force", ForceRecital);
            Dispatcher.Register("playdatepair_force", ForcePlayDate);
            Dispatcher.Register("schoolwarnreset_force", ForceSchoolWarn);
            Dispatcher.Register("dreammanagerfirst_force", ForceDream);
        }

        const BindingFlags kScfInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        delegate void ScfVoidFn();  // EA's non-public alarm handlers called like the game calls them, so the swapped hook runs
        const BindingFlags kScfStat = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] ScfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23262) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static string ScfOnOff(string sw) { bool? on = ModOn(sw); return on == true ? "on" : "off"; }

        static bool ScfNpc(Sim s, bool childOnly)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) return false;
            if (s.Household != null && s.Household == Household.ActiveHousehold) return false;
            return childOnly ? s.SimDescription.Child : s.SimDescription.ChildOrAbove;
        }

        static List<Sim> ScfNpcs(bool childOnly)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (ScfNpc(s, childOnly)) l.Add(s);
            return l;
        }

        // "<sw> force (switch x): <facts>; would n, fixed n, errors n; verdict: V" plus the deltas
        static Dictionary<string, object> ScfRead(string sw, int[] b, int[] a, int would, int fixd, int err, string facts, bool broken, bool fixedOk)
        {
            int dw = a[would] - b[would], df = a[fixd] - b[fixd], de = a[err] - b[err];
            string verdict = de > 0 ? "NOBUG" : dw > 0 && df == 0 && broken ? "BROKEN" : df > 0 && dw == 0 && fixedOk ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + ScfOnOff(sw) + "): " + facts + "; would " + dw + ", fixed " + df + ", errors " + de + "; verdict: " + verdict;
            r["would_" + would] = dw; r["fixed_" + fixd] = df; r["errors_" + err] = de;
            return r;
        }

        static Dictionary<string, object> ScfUndone(bool had) { Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }

        // EA's CanBePunished and CanSleepDream are true only for a selectable child or teen (EP4), so these two cases take a
        // child or teen of the active household. With none there, EA's Sim.MakeRandomSim makes a child on the active Sim's
        // lot: it joins that household (selectable). The made child stays (a normal household member).
        static Sim ScfHouseKid(Predicate<Sim> ok, out bool made)
        {
            made = false;
            Household h = Household.ActiveHousehold;
            if (h != null)
                foreach (Sim s in h.AllActors)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                        && (s.SimDescription.Child || s.SimDescription.Teen) && ok(s)) return s;
            Sim me = Util.ActiveSim();
            if (me == null || h == null || h.LotHome == null || !h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) return null;
            // the point must be on the home lot: MakeRandomSim adds the Sim to the household of the lot under the point
            Vector3 at = me.LotCurrent == h.LotHome ? me.Position : Service.GetPositionInRandomLot(h.LotHome);
            Sim kid = Sim.MakeRandomSim(at, CASAgeGenderFlags.Child, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female);
            if (kid == null || kid.Household != h || !ok(kid)) return null;
            made = true;
            return kid;
        }

        // ---------------------------------------------------------------- boardingtraitswap
        static SimDescription sBsSd;
        static BoardingSchool.BoardingSchoolInfo sBsInfo;
        static List<TraitNames> sBsSaved;
        static TraitNames sBsOffensive;
        static List<TraitNames> sBsSchool;
        static int[] sBsBase, sBsAfter;

        static List<TraitNames> BsVisible(SimDescription sd)
        {
            List<TraitNames> l = new List<TraitNames>();
            foreach (Trait t in sd.TraitManager.List) if (t != null && !t.IsReward && !t.IsHidden) l.Add(t.Guid);
            return l;
        }

        static void BsClear(SimDescription sd) { foreach (TraitNames t in BsVisible(sd)) sd.TraitManager.RemoveElement(t); }

        static bool BsSchoolAddable(SimDescription sd)
        {
            foreach (TraitNames t in sBsSchool) if (sd.TraitManager.CanAddTrait((ulong)t)) return true;
            return false;
        }

        // Full slots, one offensive trait, EA's school list empty, and a school trait addable once the offensive one is off.
        static bool BsBuild(SimDescription sd, BoardingSchool.BoardingSchoolData data)
        {
            BsClear(sd);
            TraitNames off = TraitNames.Unknown;
            foreach (TraitNames t in data.OffensiveTraits)
                if (sd.TraitManager.CanAddTrait((ulong)t) && sd.TraitManager.AddElement(t)) { off = t; break; }
            if (off == TraitNames.Unknown) return false;
            int max = sd.TraitManager.NumTraitsForAge();
            foreach (Trait f in TraitManager.GetDictionaryTraits)
            {
                if (sd.TraitManager.CountVisibleTraits() >= max) break;
                if (f == null || f.IsReward || f.IsHidden || data.SchoolTraits.Contains(f.Guid) || data.OffensiveTraits.Contains(f.Guid)) continue;
                if (!sd.TraitManager.CanAddTrait((ulong)f.Guid) || !sd.TraitManager.AddElement(f.Guid)) continue;
                sd.TraitManager.RemoveElement(off);
                bool ok = BsSchoolAddable(sd);
                sd.TraitManager.AddElement(off);
                if (!ok) sd.TraitManager.RemoveElement(f.Guid);
            }
            sBsOffensive = off;
            return sd.TraitManager.CountVisibleTraits() >= max && sd.HasTrait((ulong)off) && !BsSchoolAddable(sd);
        }

        static void BsUndo()
        {
            if (sBsSd != null && sBsSaved != null)
            {
                BsClear(sBsSd);
                foreach (TraitNames t in sBsSaved) sBsSd.TraitManager.AddElement(t);
            }
            sBsSd = null; sBsInfo = null; sBsSaved = null; sBsBase = null; sBsAfter = null;
        }

        static object ForceBoarding(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sBsSd != null; BsUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                BsUndo();
                BoardingSchool.BoardingSchoolData data = null;
                if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList != null)
                    foreach (KeyValuePair<BoardingSchool.BoardingSchoolTypes, BoardingSchool.BoardingSchoolData> kv in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList)
                        if (kv.Value != null && kv.Value.OffensiveTraits != null && kv.Value.OffensiveTraits.Count > 0 && kv.Value.SchoolTraits != null && kv.Value.SchoolTraits.Count > 0) { data = kv.Value; break; }
                if (data == null) throw new McpException("boardingtraitswap_force: no boarding school data (expansion not loaded?)");
                sBsSchool = data.SchoolTraits;
                foreach (Sim s in ScfNpcs(false))
                {
                    SimDescription sd = s.SimDescription;
                    if (!sd.Child && !sd.Teen) continue;
                    sBsSd = sd; sBsSaved = BsVisible(sd);
                    if (BsBuild(sd, data)) break;
                    BsUndo();
                }
                if (sBsSd == null) throw new McpException("boardingtraitswap_force: no NPC child or teen whose slots could be filled around an offensive trait with a school trait left addable");
                sBsInfo = new BoardingSchool.BoardingSchoolInfo(sBsSd, data.SchoolType);
                sBsInfo.CurrentSchoolType = data.SchoolType;
                sBsBase = ScfCounters(); sBsAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sBsSd.FullName; r0["school"] = data.SchoolType.ToString(); r0["offensive"] = sBsOffensive.ToString(); r0["traits"] = BsVisible(sBsSd).Count;
                return r0;
            }
            if (sBsInfo == null) throw new McpException("boardingtraitswap_force: run op setup first");
            if (op == "trigger")
            {
                Type ti = typeof(BoardingSchool.BoardingSchoolInfo);
                FieldInfo ch = ti.GetField("kDailyChanceTraitChange", kScfStat), acq = ti.GetField("kDailyChanceAcquireSkill", kScfStat), imp = ti.GetField("kDailyChanceImproveSkill", kScfStat);
                MethodInfo m = ti.GetMethod("AlarmCallbackSchoolUpdates", kScfInst, null, Type.EmptyTypes, null);
                if (ch == null || acq == null || imp == null || m == null) throw new McpException("boardingtraitswap_force: BoardingSchoolInfo chances or AlarmCallbackSchoolUpdates not found");
                object c0 = ch.GetValue(null), a0 = acq.GetValue(null), i0 = imp.GetValue(null);
                try
                {
                    ch.SetValue(null, 100); acq.SetValue(null, 0); imp.SetValue(null, 0);  // the trait step always rolls, no skill steps
                    sBsBase = ScfCounters();
                    ((ScfVoidFn)Delegate.CreateDelegate(typeof(ScfVoidFn), sBsInfo, m))();  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    sBsAfter = ScfCounters();
                }
                finally { ch.SetValue(null, c0); acq.SetValue(null, a0); imp.SetValue(null, i0); }
                Dictionary<string, object> t = Util.Obj();
                t["offensive_kept"] = sBsSd.HasTrait((ulong)sBsOffensive);
                return t;
            }
            if (op != "read") throw new McpException("boardingtraitswap_force: op setup|trigger|read|undo");
            if (sBsAfter == null) throw new McpException("boardingtraitswap_force: run op trigger before read");
            bool kept = sBsSd.HasTrait((ulong)sBsOffensive);
            string gained = "none";
            foreach (TraitNames t in sBsSchool) if (sBsSd.HasTrait((ulong)t)) { gained = t.ToString(); break; }
            return ScfRead("boardingtraitswap", sBsBase, sBsAfter, 23240, 23241, 23242,
                sBsSd.FullName + " with full slots and " + sBsOffensive + ": after EA's daily update (trait chance 100) offensive kept " + kept + ", school trait " + gained,
                kept && gained == "none", !kept && gained != "none");
        }

        // ---------------------------------------------------------------- forgivedecay
        static Sim sFgSim;
        static object sFgPoints, sFgStamp;
        static float sFgLeft = float.NaN;
        static int[] sFgBase, sFgAfter;
        static readonly FieldInfo sFgTrouble = typeof(Punishment).GetField("mTroublePoints", kScfInst);
        static readonly FieldInfo sFgDecayAt = typeof(Punishment).GetField("mLastTimeDecayedTroublePoints", kScfInst);

        static void FgUndo()
        {
            if (sFgSim != null && sFgSim.Punishment != null && sFgPoints != null) { sFgTrouble.SetValue(sFgSim.Punishment, sFgPoints); sFgDecayAt.SetValue(sFgSim.Punishment, sFgStamp); }
            sFgSim = null; sFgPoints = null; sFgStamp = null; sFgBase = null; sFgAfter = null;
        }

        static object ForceForgive(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sFgSim != null; FgUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                FgUndo();
                if (sFgTrouble == null || sFgDecayAt == null) throw new McpException("forgivedecay_force: Punishment.mTroublePoints / mLastTimeDecayedTroublePoints not found");
                bool madeFg;
                sFgSim = ScfHouseKid(delegate(Sim s) { return s.CanBePunished; }, out madeFg);
                if (sFgSim == null) throw new McpException("forgivedecay_force: no household child or teen that can be punished, and no room to make one");
                Punishment p = Punishment.GetPunishmentManagerFromSim(sFgSim);  // EA makes one when missing
                if (p == null) throw new McpException("forgivedecay_force: no Punishment for " + sFgSim.FullName);
                sFgPoints = sFgTrouble.GetValue(p); sFgStamp = sFgDecayAt.GetValue(p);
                sFgTrouble.SetValue(p, 80f);
                sFgDecayAt.SetValue(p, SimClock.CurrentTime());
                sFgBase = ScfCounters(); sFgAfter = null; sFgLeft = float.NaN;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sFgSim.FullName; r0["points"] = 80; r0["made"] = madeFg;
                return r0;
            }
            if (sFgSim == null) throw new McpException("forgivedecay_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Punishment).GetMethod("ForgiveSim", kScfStat, null, new Type[] { typeof(Sim), typeof(float) }, null);
                if (m == null) throw new McpException("forgivedecay_force: Punishment.ForgiveSim not found");
                sFgBase = ScfCounters();
                m.Invoke(null, new object[] { sFgSim, 50f });
                sFgAfter = ScfCounters();
                sFgLeft = Punishment.GetTroublePointsForSim(sFgSim);  // EA's own read, with its decay since the stamp
                Dictionary<string, object> t = Util.Obj();
                t["points_left"] = sFgLeft;
                return t;
            }
            if (op != "read") throw new McpException("forgivedecay_force: op setup|trigger|read|undo");
            if (sFgAfter == null) throw new McpException("forgivedecay_force: run op trigger before read");
            return ScfRead("forgivedecay", sFgBase, sFgAfter, 23244, 23245, 23246,
                sFgSim.FullName + " forgiven 50 of 80 trouble points: GetTroublePoints right after = " + sFgLeft, sFgLeft <= 0f, sFgLeft > 0f);
        }

        // ---------------------------------------------------------------- recitalreoffer
        static Sim sRcSim;
        static List<AfterschoolActivity> sRcSavedList;
        static bool sRcHadList;
        static SkillNames sRcSkill;
        static OpportunityNames sRcOpp;
        static int[] sRcBase;
        static bool sRcRan;
        static WindowBase sRcModalBefore;  // a dialog already up at trigger time (e.g. the other arm's) is not this arm's offer
        static readonly FieldInfo sRcRecital = typeof(AfterschoolActivity).GetField("HasHadRecitalOffered", kScfInst);
        static readonly FieldInfo sRcAudition = typeof(AfterschoolActivity).GetField("HasHadAuditionOffered", kScfInst);

        static void RcUndo()
        {
            if (sRcSim != null && !sRcSim.HasBeenDestroyed)
            {
                OpportunityManager om = sRcSim.OpportunityManager;
                if (om != null) { Opportunity o = om.GetActiveOpportunity(OpportunityCategory.Special); if (o != null && o.Guid == sRcOpp) om.CancelOpportunity(sRcOpp); }
                if (sRcSim.SkillManager != null && sRcSim.SkillManager.GetElement(sRcSkill) != null) sRcSim.SkillManager.RemoveElement(sRcSkill);
                if (sRcHadList && sRcSim.School != null) sRcSim.School.AfterschoolActivities = sRcSavedList;
            }
            sRcSim = null; sRcSavedList = null; sRcHadList = false; sRcBase = null; sRcRan = false; sRcModalBefore = null;
        }

        static object ForceRecital(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sRcSim != null; RcUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                RcUndo();
                if (sRcRecital == null || sRcAudition == null) throw new McpException("recitalreoffer_force: AfterschoolActivity.HasHadRecitalOffered / HasHadAuditionOffered not found");
                AfterschoolActivity act = null;
                foreach (Sim s in ScfNpcs(true))
                {
                    if (s.School == null || s.OpportunityManager == null || s.SkillManager == null || s.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Special) != null) continue;
                    foreach (AfterschoolActivityType ty in new AfterschoolActivityType[] { AfterschoolActivityType.Ballet, AfterschoolActivityType.Scouts })
                    {
                        AfterschoolActivity x = new AfterschoolActivity(ty);
                        if (x.ActivitySkillNameList.Count == 0 || s.SkillManager.GetElement(x.ActivitySkillNameList[0]) != null) continue;
                        act = x; sRcSim = s; break;
                    }
                    if (act != null) break;
                }
                if (act == null) throw new McpException("recitalreoffer_force: no NPC child at school without a Ballet or Scouts skill and with no special opportunity");
                sRcSkill = act.ActivitySkillNameList[0];
                sRcOpp = AfterschoolActivity.GetRecitalOppNameForActivityType(act.CurrentActivityType);
                sRcHadList = true; sRcSavedList = sRcSim.School.AfterschoolActivities;
                Skill sk = sRcSim.SkillManager.AddElement(sRcSkill);
                if (sk == null) { RcUndo(); throw new McpException("recitalreoffer_force: the game refused to add skill " + sRcSkill); }
                sk.ForceSkillLevelUp(sk.MaxSkillLevel);
                sRcRecital.SetValue(act, true); sRcAudition.SetValue(act, true);  // offered before (EA: flag set on offer or reject)
                List<AfterschoolActivity> l = new List<AfterschoolActivity>();
                l.Add(act);
                sRcSim.School.AfterschoolActivities = l;
                sRcBase = ScfCounters(); sRcRan = false;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sRcSim.FullName; r0["activity"] = act.CurrentActivityType.ToString(); r0["skill_level"] = sk.SkillLevel; r0["max"] = sk.MaxSkillLevel;
                return r0;
            }
            if (sRcSim == null) throw new McpException("recitalreoffer_force: run op setup first");
            if (op == "trigger")
            {
                sRcBase = ScfCounters();
                sRcModalBefore = UIManager.GetModalWindow();
                Sim s = sRcSim;
                // EA's offer may open a modal dialog that waits on this task: run it in its own task, read after a short wait
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { AfterschoolActivity.CheckForSpecialEvent(s); sRcRan = true; }));
                Dictionary<string, object> t = Util.Obj();
                t["queued"] = true;
                return t;
            }
            if (op != "read") throw new McpException("recitalreoffer_force: op setup|trigger|read|undo");
            if (sRcBase == null) throw new McpException("recitalreoffer_force: run op trigger before read");
            int[] now = ScfCounters();
            WindowBase modal = UIManager.GetModalWindow();
            bool dialog = modal != null && modal != sRcModalBefore;
            Opportunity o = sRcSim.OpportunityManager == null ? null : sRcSim.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Special);
            bool reoffered = dialog || (o != null && o.Guid == sRcOpp);
            return ScfRead("recitalreoffer", sRcBase, now, 23247, 23248, 23249,
                sRcSim.FullName + " recital " + sRcOpp + " offered before, skill at max: EA's check ran " + (sRcRan || dialog) + ", offer dialog open " + dialog + ", recital active " + (o != null && o.Guid == sRcOpp),
                true, !reoffered);
        }

        // ---------------------------------------------------------------- playdatepair
        static SimDescription sPdChild, sPdParent, sPdOtherChild, sPdOtherParent;
        static List<KeyValuePair<Relationship, float>> sPdLikings;
        static List<Relationship> sPdCreated;
        static bool sPdSwitched;
        static object sPdVisitorsSaved, sPdLotSaved;
        static string sPdVisitors = "";
        static int sPdCalls;
        static int[] sPdBase, sPdAfter;
        static readonly FieldInfo sPdVisitorsF = typeof(PlayDateManager).GetField("mPlayDateVisitors", kScfStat);
        static readonly FieldInfo sPdLotF = typeof(PlayDateManager).GetField("mPlayDateLot", kScfStat);

        static SimDescription PdParentAtHome(SimDescription kid)
        {
            foreach (Genealogy g in kid.Genealogy.Parents)
            {
                SimDescription p = g.SimDescription;
                if (p != null && !p.IsDead && p.Household == kid.Household && p.LotHome == kid.LotHome) return p;
            }
            return null;
        }

        static bool PdFamily(Household h)
        {
            return h != null && h.LotHome != null && !h.IsSpecialHousehold && h != Household.NpcHousehold && !h.IsPreviousTravelerHousehold;
        }

        // our side: a human child of the active household with a parent at home, instantiated
        static bool PdPickOurs()
        {
            Household ah = Household.ActiveHousehold;
            if (ah == null) return false;
            foreach (Sim s in ah.Sims)
            {
                SimDescription sd = s.SimDescription;
                if (sd == null || !sd.Child || !sd.IsHuman) continue;
                SimDescription p = PdParentAtHome(sd);
                if (p != null && p.CreatedSim != null) { sPdChild = sd; sPdParent = p; return true; }
            }
            return false;
        }

        static void PdSetLiking(SimDescription x, SimDescription y, float value, bool onlyIfBelow)
        {
            Relationship r = Relationship.Get(x, y, false);
            if (r == null) { r = Relationship.Get(x, y, true); if (r == null) throw new McpException("playdatepair_force: no relationship for " + x.FullName + " / " + y.FullName); sPdCreated.Add(r); }
            else if (onlyIfBelow && r.LTR.Liking >= value) return;
            else sPdLikings.Add(new KeyValuePair<Relationship, float>(r, r.LTR.Liking));
            r.LTR.SetLiking(value);
        }

        static void PdUndo()
        {
            if (sPdLikings != null) foreach (KeyValuePair<Relationship, float> kv in sPdLikings) if (kv.Key.LTR != null) kv.Key.LTR.SetLiking(kv.Value);
            if (sPdCreated != null) foreach (Relationship r in sPdCreated) Relationship.RemoveRelationship(r);
            if (sPdChild != null && sPdVisitorsF != null) { sPdVisitorsF.SetValue(null, sPdVisitorsSaved); sPdLotF.SetValue(null, sPdLotSaved); }
            if (sPdSwitched)
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["household"] = "@previous";
                try { SwitchHousehold(new Args(d)); } catch (McpException) { }
            }
            sPdChild = null; sPdParent = null; sPdOtherChild = null; sPdOtherParent = null; sPdLikings = null; sPdCreated = null;
            sPdSwitched = false; sPdBase = null; sPdAfter = null; sPdVisitorsSaved = null; sPdLotSaved = null;
        }

        static object ForcePlayDate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sPdChild != null; PdUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                PdUndo();
                if (sPdVisitorsF == null || sPdLotF == null) throw new McpException("playdatepair_force: PlayDateManager.mPlayDateVisitors / mPlayDateLot not found");
                if (!PdPickOurs())
                {
                    Household pick = null;
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (!PdFamily(h) || h == Household.ActiveHousehold) continue;
                        foreach (SimDescription sd in h.CurrentMembers.SimDescriptionList)
                            if (sd.Child && sd.IsHuman && PdParentAtHome(sd) != null) { pick = h; break; }
                        if (pick != null) break;
                    }
                    if (pick == null) throw new McpException("playdatepair_force: no household with a human child and a parent at home to make active");
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["household"] = Util.Id(pick.HouseholdId);
                    SwitchHousehold(new Args(d));
                    sPdSwitched = true;
                    if (!PdPickOurs()) { PdUndo(); throw new McpException("playdatepair_force: no instantiated child with a parent at home after the household switch"); }
                }
                // their side: a family (not ours, not the NPC household) whose parent has exactly one child at home
                foreach (Household h in Household.sHouseholdList)
                {
                    if (!PdFamily(h) || h == sPdChild.Household) continue;
                    foreach (SimDescription kid in h.CurrentMembers.SimDescriptionList)
                    {
                        if (!kid.Child || !kid.IsHuman || kid.IsDead) continue;
                        foreach (Genealogy g in kid.Genealogy.Parents)
                        {
                            SimDescription p = g.SimDescription;
                            if (p == null || p.IsDead || p.Household != h) continue;
                            int kids = 0;
                            foreach (SimDescription k2 in h.CurrentMembers.SimDescriptionList) if (k2.Child && k2.Genealogy.Parents.Contains(p.Genealogy)) kids++;
                            if (kids == 1) { sPdOtherChild = kid; sPdOtherParent = p; break; }
                        }
                        if (sPdOtherChild != null) break;
                    }
                    if (sPdOtherChild != null) break;
                }
                if (sPdOtherChild == null) { PdUndo(); throw new McpException("playdatepair_force: no other family whose parent has exactly one child at home"); }
                sPdLikings = new List<KeyValuePair<Relationship, float>>(); sPdCreated = new List<Relationship>();
                PdSetLiking(sPdParent, sPdOtherParent, 20f, true);     // parents like each other (EA: >= kParentalLikingMinimumThreshold)
                PdSetLiking(sPdChild, sPdOtherChild, -50f, false);     // the children do not (below kChildLikingMinimumThreshold)
                Relationship cp = Relationship.Get(sPdChild, sPdOtherParent, false);
                if (cp != null && cp.LTR.Liking < PlayDateManager.kChildLikingMinimumThreshold) PdSetLiking(sPdChild, sPdOtherParent, 20f, false);  // EA's check on the parent passes
                sPdVisitorsSaved = sPdVisitorsF.GetValue(null); sPdLotSaved = sPdLotF.GetValue(null);
                sPdBase = ScfCounters(); sPdAfter = null; sPdVisitors = ""; sPdCalls = 0;
                Dictionary<string, object> r0 = Util.Obj();
                r0["child"] = sPdChild.FullName; r0["parent"] = sPdParent.FullName; r0["other_child"] = sPdOtherChild.FullName; r0["other_parent"] = sPdOtherParent.FullName; r0["switched"] = sPdSwitched;
                return r0;
            }
            if (sPdChild == null) throw new McpException("playdatepair_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(PlayDateManager).GetMethod("OnDailyPlayDateCheckAlarm", kScfStat, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("playdatepair_force: PlayDateManager.OnDailyPlayDateCheckAlarm not found");
                bool on = ModOn("playdatepair") == true;
                sPdVisitorsF.SetValue(null, null);
                sPdBase = ScfCounters();
                for (sPdCalls = 1; sPdCalls <= 40; sPdCalls++)
                {
                    m.Invoke(null, null);  // EA's 33% roll inside
                    int[] c = ScfCounters();
                    if (on ? c[23253] > sPdBase[23253] : sPdVisitorsF.GetValue(null) != null) break;
                }
                sPdAfter = ScfCounters();
                List<Sim> vis = sPdVisitorsF.GetValue(null) as List<Sim>;
                List<string> names = new List<string>();
                if (vis != null) foreach (Sim v in vis) if (v != null) names.Add(v.FullName);
                sPdVisitors = string.Join(", ", names.ToArray());
                PhoneService.StopAllCalls();  // the play-date call is not part of the case
                Dictionary<string, object> t = Util.Obj();
                t["calls"] = sPdCalls; t["visitors"] = sPdVisitors;
                return t;
            }
            if (op != "read") throw new McpException("playdatepair_force: op setup|trigger|read|undo");
            if (sPdAfter == null) throw new McpException("playdatepair_force: run op trigger before read");
            bool theirs = sPdVisitors.IndexOf(sPdOtherParent.FullName) >= 0;
            return ScfRead("playdatepair", sPdBase, sPdAfter, 23250, 23251, 23252,
                "our child " + sPdChild.FullName + " dislikes " + sPdOtherChild.FullName + ", parents like each other; alarm calls " + sPdCalls
                + ", play-date visitors [" + sPdVisitors + "], other parent invited " + theirs, true, !theirs);
        }

        // ---------------------------------------------------------------- schoolwarnreset
        static School sWrSchool;
        static string sWrName;
        static object sWrFailSaved, sWrHonorSaved;
        static int[] sWrBase, sWrAfter;
        static readonly FieldInfo sWrFail = typeof(School).GetField("mReceivedFailingWarning", kScfInst);
        static readonly FieldInfo sWrHonor = typeof(School).GetField("mReceivedHonorRollTNS", kScfInst);

        static void WrUndo()
        {
            if (sWrSchool != null && sWrFailSaved != null) { sWrFail.SetValue(sWrSchool, sWrFailSaved); sWrHonor.SetValue(sWrSchool, sWrHonorSaved); }
            sWrSchool = null; sWrFailSaved = null; sWrHonorSaved = null; sWrBase = null; sWrAfter = null;
        }

        static object ForceSchoolWarn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sWrSchool != null; WrUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                WrUndo();
                if (sWrFail == null || sWrHonor == null) throw new McpException("schoolwarnreset_force: School.mReceivedFailingWarning / mReceivedHonorRollTNS not found");
                foreach (Sim s in ScfNpcs(false))
                {
                    School sc = s.CareerManager == null ? null : s.CareerManager.School;
                    if (sc == null || sc.SchoolTuning == null) continue;
                    if (sc.Performance > sc.SchoolTuning.GradeThresholdF && sc.ConsecutiveDaysWithA < sc.SchoolTuning.DaysWithAForHonorRoll) { sWrSchool = sc; sWrName = s.FullName; break; }
                }
                if (sWrSchool == null) throw new McpException("schoolwarnreset_force: no NPC student above grade F with a short A streak");
                sWrFailSaved = sWrFail.GetValue(sWrSchool); sWrHonorSaved = sWrHonor.GetValue(sWrSchool);
                sWrFail.SetValue(sWrSchool, true); sWrHonor.SetValue(sWrSchool, true);  // both notices shown in an earlier spell
                sWrBase = ScfCounters(); sWrAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sWrName; r0["performance"] = sWrSchool.Performance;
                return r0;
            }
            if (sWrSchool == null) throw new McpException("schoolwarnreset_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(School).GetMethod("RegularWorkDayEndAlarmHandler", kScfInst, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("schoolwarnreset_force: School.RegularWorkDayEndAlarmHandler not found");
                sWrBase = ScfCounters();
                ((ScfVoidFn)Delegate.CreateDelegate(typeof(ScfVoidFn), sWrSchool, m))();  // bind-ok: School's own concrete override; MethodInfo.Invoke on the swapped body throws TargetException
                sWrAfter = ScfCounters();
                Dictionary<string, object> t = Util.Obj();
                t["failing_flag"] = sWrFail.GetValue(sWrSchool); t["honor_flag"] = sWrHonor.GetValue(sWrSchool);
                return t;
            }
            if (op != "read") throw new McpException("schoolwarnreset_force: op setup|trigger|read|undo");
            if (sWrAfter == null) throw new McpException("schoolwarnreset_force: run op trigger before read");
            bool f = (bool)sWrFail.GetValue(sWrSchool), h = (bool)sWrHonor.GetValue(sWrSchool);
            return ScfRead("schoolwarnreset", sWrBase, sWrAfter, 23256, 23257, 23259,
                sWrName + " grade above F, A streak short, both notices shown before: after EA's school-day end failing flag " + f + ", honor-roll flag " + h,
                f && h, !f && !h);
        }

        // ---------------------------------------------------------------- dreammanagerfirst
        static Sim sDrSim;
        static SleepDreamManager sDrSaved;
        static bool sDrEaNull, sDrTeen;
        static int[] sDrBase, sDrAfter;

        static void DrUndo()
        {
            if (sDrSim != null && !sDrSim.HasBeenDestroyed)
            {
                if (sDrSim.SleepDreamManager != null && sDrSim.SleepDreamManager != sDrSaved) sDrSim.SleepDreamManager.Shutdown();
                sDrSim.SleepDreamManager = sDrSaved;
            }
            sDrSim = null; sDrSaved = null; sDrBase = null; sDrAfter = null;
        }

        static object ForceDream(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sDrSim != null; DrUndo(); return ScfUndone(had); }
            if (op == "setup")
            {
                DrUndo();
                if (Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.AllActors)
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman && (sDrSim == null || s.CanSleepDream && !sDrSim.CanSleepDream)) sDrSim = s;
                if (sDrSim == null) throw new McpException("dreammanagerfirst_force: no household human Sim in the world");
                sDrTeen = !sDrSim.CanSleepDream;  // nobody of the right age: the trigger lets a grown one count as a teen for its one call
                sDrSaved = sDrSim.SleepDreamManager;
                sDrSim.SleepDreamManager = null;  // as before EA's first call for this Sim
                sDrBase = ScfCounters(); sDrAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sDrSim.FullName; r0["had_manager"] = sDrSaved != null; r0["counts_as_teen"] = sDrTeen;
                return r0;
            }
            if (sDrSim == null) throw new McpException("dreammanagerfirst_force: run op setup first");
            if (op == "trigger")
            {
                if (sDrSim.SleepDreamManager != null && sDrSim.SleepDreamManager != sDrSaved) sDrSim.SleepDreamManager.Shutdown();
                sDrSim.SleepDreamManager = null;
                FieldInfo flags = typeof(SimDescription).GetField("mSimFlags", kScfInst);
                object age = flags.GetValue(sDrSim.SimDescription);
                SleepDreamManager got;
                try
                {
                    if (sDrTeen) flags.SetValue(sDrSim.SimDescription, (CASAgeGenderFlags)((uint)(CASAgeGenderFlags)age & ~0x7Fu) | CASAgeGenderFlags.Teen);  // SIMULATED: the field only, no birthday
                    if (!sDrSim.CanSleepDream) throw new McpException("dreammanagerfirst_force: EA lets no Sim of the household dream (Generations missing?)");
                    sDrBase = ScfCounters();
                    got = SleepDreamManager.GetSleepDreamManagerForSim(sDrSim);
                    sDrAfter = ScfCounters();
                }
                finally { flags.SetValue(sDrSim.SimDescription, age); }
                sDrEaNull = got == null;
                Dictionary<string, object> t = Util.Obj();
                t["returned_null"] = sDrEaNull;
                return t;
            }
            if (op != "read") throw new McpException("dreammanagerfirst_force: op setup|trigger|read|undo");
            if (sDrAfter == null) throw new McpException("dreammanagerfirst_force: run op trigger before read");
            return ScfRead("dreammanagerfirst", sDrBase, sDrAfter, 23260, 23261, 23262,
                sDrSim.FullName + (sDrTeen ? " (SIMULATED: counts as a teen for the call)" : "") + " with no dream manager: first GetSleepDreamManagerForSim returned null " + sDrEaNull + ", manager made " + (sDrSim.SleepDreamManager != null),
                sDrEaNull, !sDrEaNull);
        }
    }
}
