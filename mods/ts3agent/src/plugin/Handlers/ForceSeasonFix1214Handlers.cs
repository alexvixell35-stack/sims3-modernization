using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // <switch>_force (repros <switch>-force, docs/2045, SeasonFix1214.cs): one step per Seasons fix. Each call of EA's
    // patched method is synchronous inside "trigger", so the counter deltas are that call's only.
    //   {op: "setup"}   picks the Sims (NPCs: not selectable, not in the active household; kissboothpay: the attendant is a
    //                   Sim of the active household, as EA's bug needs a selectable attendant). McpException when none fits.
    //   {op: "trigger"} builds the bug state and calls EA's method (the hooked one):
    //     kissboothpay       an AskToBeKissed made by EA's own Singleton.CreateInstance (attendant target, NPC customer) is put
    //                        at the head of the customer's queue and the attendant's posture is EA's AttendingKissingBooth
    //                        (both put back in a finally); then EA's Sim.ModifyFunds(+25) on the customer, the call
    //                        AskToBeKissed.Run makes. Who got the 25 is read, then taken back.
    //     lovetesteroccult   an NPC's OccultManager reads Vampire for the call (put back in a finally); EA's
    //                        LoveTesterMachine.UseWith.IsOccultWithHighChemistry with that NPC and a human NPC.
    //     giftodds           EA's GiftPile.CreateGift for an NPC (the gift object it makes is destroyed).
    //     giftpileempty      EA's GiftPile.OpenNextGift with mSimsReady empty, no current Sim, no start alarm.
    //     snowdayoff         an NPC child's School.IsSnowDay set, then EA's School.RegularWorkDayEndAlarmHandler.
    //     snowballhitchance  EA's SnowWaterFightThrow.DetermineHitChance, NPC thrower, NPC target with one more negative
    //                        buff (added by setup with EA's BuffManager.AddElement when needed, removed by "undo").
    //     insideoutsidespam  EA's HealthManager.OnSimInsideOutside twice for one NPC (same state both times).
    //     vaccinationfill    setup picks a community lot and makes up to four NPCs Germy whom EA's BringRandomSimTest accepts for it
    //                        (not at work, on screen or there already; EA's buff, removed by "undo"). EA's
    //                        BringRandomSimsToSession(6) of a session on that lot, up to ten sessions until a sick pass brought some but not all. The Sims
    //                        sent are counted in their queues and called back in the same step.
    //   {op: "read"}    line "<switch> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG"
    //                   BROKEN = the bug showed and the would counter rose; FIXED = the fixed outcome and the fixed counter rose.
    //   {op: "undo"}    removes what setup added (snowballhitchance buff).
    // The session, pile, UseWith and SnowWaterFightThrow objects are made without a constructor (FormatterServices): EA's methods
    // read only the fields set here, and none of them is put in the world.
    public static partial class Handlers
    {
        const BindingFlags kSffInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kSffStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        // EA's non-public instance methods called through bound delegates like the game calls them, so the swapped hook runs
        delegate void SffVoidFn();
        delegate bool SffBoolFn();
        delegate float SffHitFn(Sim targetSim);
        delegate bool SffVacFn(Sim sim, Lot lot);
        delegate IGameObject SffGiftFn(Sim actor, out bool isGoodGift);
        const int kSffCost = 25, kSffVacAsk = 6;
        static readonly List<Sim> sSffGermy = new List<Sim>();
        static Lot sSffLot;  // the vaccination session's lot, the same in setup and trigger
        static string sSffSw;
        static Sim sSffA, sSffB;
        static BuffNames sSffBuff;
        static bool sSffBuffAdded, sSffBug, sSffFix;
        static int[] sSffBase, sSffAfter;
        static string sSffFacts;

        static void RegisterForceSeasonFix1214()
        {
            Dispatcher.Register("kissboothpay_force", delegate(Args a) { return ForceSeasonFix("kissboothpay", a); });
            Dispatcher.Register("lovetesteroccult_force", delegate(Args a) { return ForceSeasonFix("lovetesteroccult", a); });
            Dispatcher.Register("giftodds_force", delegate(Args a) { return ForceSeasonFix("giftodds", a); });
            Dispatcher.Register("giftpileempty_force", delegate(Args a) { return ForceSeasonFix("giftpileempty", a); });
            Dispatcher.Register("snowdayoff_force", delegate(Args a) { return ForceSeasonFix("snowdayoff", a); });
            Dispatcher.Register("snowballhitchance_force", delegate(Args a) { return ForceSeasonFix("snowballhitchance", a); });
            Dispatcher.Register("insideoutsidespam_force", delegate(Args a) { return ForceSeasonFix("insideoutsidespam", a); });
            Dispatcher.Register("vaccinationfill_force", delegate(Args a) { return ForceSeasonFix("vaccinationfill", a); });
        }

        // would slot, errors slot, fixed slots (SeasonFix1214.cs counters)
        static int[] SffSlots(string sw)
        {
            switch (sw)
            {
                case "kissboothpay": return new int[] { 23160, 23162, 23161 };
                case "lovetesteroccult": return new int[] { 23163, 23165, 23164 };
                case "giftodds": return new int[] { 23166, 23168, 23167 };
                case "giftpileempty": return new int[] { 23169, 23171, 23170 };
                case "snowdayoff": return new int[] { 23172, 23174, 23173, 23175 };
                case "snowballhitchance": return new int[] { 23176, 23178, 23177 };
                case "vaccinationfill": return new int[] { 23182, 23184, 23183 };
                default: return new int[] { 23179, 23181, 23180 };
            }
        }

        static int[] SffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23184) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim SffNpc(Predicate<Sim> ok, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s == not || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (ok(s)) return s;
            }
            return null;
        }

        // Sets every field of that name from the object's type up its base types (Interaction<,>.Actor and mInstanceActor).
        static void SffSet(object o, string name, object v)
        {
            bool any = false;
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kSffInst | BindingFlags.DeclaredOnly);
                if (f != null && f.FieldType.IsInstanceOfType(v)) { f.SetValue(o, v); any = true; }
            }
            if (!any) throw new McpException("seasonfix force: no field " + name + " on " + o.GetType().Name);
        }

        static MethodInfo SffMethod(Type t, string name, BindingFlags f, Type[] args)
        {
            MethodInfo m = t == null ? null : t.GetMethod(name, f, null, args, null);
            if (m == null) throw new McpException("seasonfix force: EA method not found: " + (t == null ? "?" : t.Name) + "." + name);
            return m;
        }

        static int SffNegBuffs(Sim s, BuffNames[] list)
        {
            int n = 0;
            if (s.BuffManager != null) foreach (BuffNames b in list) if (s.BuffManager.HasElement(b)) n++;
            return n;
        }

        static object ForceSeasonFix(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SffUndo();
                sSffSw = sw; sSffA = null; sSffB = null; sSffBase = null; sSffAfter = null; sSffFacts = null;
                if (sw == "kissboothpay")
                {
                    Household h = Household.ActiveHousehold;
                    if (h != null) foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman) { sSffB = s; break; }
                    sSffA = SffNpc(delegate(Sim s) { return s.Household != null && s.InteractionQueue != null; }, null);
                    if (sSffA == null || sSffB == null) throw new McpException("kissboothpay_force: needs an NPC with a household (customer) and a selectable human Sim (attendant)");
                }
                else if (sw == "lovetesteroccult")
                {
                    Predicate<Sim> human = delegate(Sim s) { return s.SimDescription.OccultManager != null && s.SimDescription.OccultManager.CurrentOccultTypes == OccultTypes.None; };
                    sSffA = SffNpc(human, null);
                    sSffB = SffNpc(human, sSffA);
                    if (sSffA == null || sSffB == null) throw new McpException("lovetesteroccult_force: needs two human NPCs with no occult type");
                }
                else if (sw == "giftodds" || sw == "insideoutsidespam")
                {
                    sSffA = SffNpc(delegate(Sim s) { return s.TraitManager != null && s.SimDescription.HealthManager != null; }, null);
                    if (sSffA == null) throw new McpException(sw + "_force: no NPC Sim with a trait and health manager");
                }
                else if (sw == "snowdayoff")
                {
                    sSffA = SffNpc(delegate(Sim s) { return s.CareerManager != null && s.CareerManager.School != null && s.CareerManager.School.OwnerDescription == s.SimDescription; }, null);
                    if (sSffA == null) throw new McpException("snowdayoff_force: no NPC child or teen with a School");
                }
                else if (sw == "snowballhitchance")
                {
                    FieldInfo fb = typeof(SnowWaterFight).GetField("kNegativeBuffs", kSffStatic);
                    BuffNames[] neg = fb == null ? null : fb.GetValue(null) as BuffNames[];
                    if (neg == null || neg.Length == 0) throw new McpException("snowballhitchance_force: SnowWaterFight.kNegativeBuffs not found");
                    sSffA = SffNpc(delegate(Sim s) { return s.TraitManager != null && s.BuffManager != null && s.SkillManager != null; }, null);
                    sSffB = SffNpc(delegate(Sim s) { return s.TraitManager != null && s.BuffManager != null && s.SkillManager != null; }, sSffA);
                    if (sSffA == null || sSffB == null) throw new McpException("snowballhitchance_force: needs two NPC Sims");
                    if (SffNegBuffs(sSffA, neg) >= SffNegBuffs(sSffB, neg))
                    {
                        foreach (BuffNames b in neg)
                        {
                            if (sSffB.BuffManager.HasElement(b)) continue;
                            if (sSffB.BuffManager.AddElement(b, Origin.None) && sSffB.BuffManager.HasElement(b)) { sSffBuff = b; sSffBuffAdded = true; break; }
                        }
                    }
                    if (SffNegBuffs(sSffA, neg) >= SffNegBuffs(sSffB, neg)) throw new McpException("snowballhitchance_force: could not give the target more negative buffs than the thrower");
                }
                else if (sw == "vaccinationfill") SffVacSetup();
                else if (sw != "giftpileempty") throw new McpException("seasonfix force: unknown switch " + sw);
                Dictionary<string, object> r = Util.Obj();
                r["a"] = sSffA == null ? "" : sSffA.FullName; r["b"] = sSffB == null ? "" : sSffB.FullName; r["buff_added"] = sSffBuffAdded;
                return r;
            }
            if (op == "undo") { bool had = sSffBuffAdded || sSffGermy.Count != 0; SffUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sSffSw != sw) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sSffBug = false; sSffFix = false;
                sSffBase = (int[])SffCounters().Clone();
                if (sw == "kissboothpay") SffKiss();
                else if (sw == "lovetesteroccult") SffLove();
                else if (sw == "giftodds") SffGift();
                else if (sw == "giftpileempty") SffOpen();
                else if (sw == "snowdayoff") SffSnow();
                else if (sw == "snowballhitchance") SffBall();
                else if (sw == "vaccinationfill") SffVac();
                else SffIo();
                if (sSffAfter == null) sSffAfter = (int[])SffCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sSffFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sSffAfter == null || sSffBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int[] sl = SffSlots(sw);
            int would = sSffAfter[sl[0]] - sSffBase[sl[0]], err = sSffAfter[sl[1]] - sSffBase[sl[1]], fix = 0;
            for (int i = 2; i < sl.Length; i++) fix += sSffAfter[sl[i]] - sSffBase[sl[i]];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sSffBug ? "BROKEN" : fix > 0 && would == 0 && sSffFix ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sSffFacts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_" + sl[0]] = would; res["errors_" + sl[1]] = err; res["fixed"] = fix;
            return res;
        }

        static void SffUndo()
        {
            if (sSffBuffAdded && sSffB != null && !sSffB.HasBeenDestroyed && sSffB.BuffManager != null) sSffB.BuffManager.RemoveElement(sSffBuff);
            sSffBuffAdded = false;
            foreach (Sim s in sSffGermy) if (!s.HasBeenDestroyed && s.BuffManager != null) s.BuffManager.RemoveElement(BuffNames.Germy);
            sSffGermy.Clear();
        }

        static void SffVacSetup()
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (Sim s in h.Sims) if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman) { sSffA = s; break; }
            if (sSffA == null) throw new McpException("vaccinationfill_force: no human Sim in the active household (vaccinator)");
            sSffLot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot && l != sSffA.LotCurrent) { sSffLot = l; break; }
            if (sSffLot == null) throw new McpException("vaccinationfill_force: no community lot");
            SffVacFn ea = SffVacTest(SffVacSession(), "BringRandomSimTest");
            SffNpc(delegate(Sim s)
            {
                if (s.SimDescription.ToddlerOrBelow || s.BuffManager == null || s.InteractionQueue == null || s.BuffManager.HasElement(BuffNames.Germy) || !ea(s, sSffLot)) return false;
                s.BuffManager.AddElement(BuffNames.Germy, Origin.None);  // EA refuses an immune Sim
                if (s.BuffManager.HasElement(BuffNames.Germy)) sSffGermy.Add(s);
                return sSffGermy.Count == 4;
            }, null);
            if (sSffGermy.Count == 0) throw new McpException("vaccinationfill_force: no NPC EA would send could be made Germy (needs Seasons, and NPCs not at work and out of sight)");
        }

        static VaccinationSessionSituation SffVacSession()
        {
            VaccinationSessionSituation v = (VaccinationSessionSituation)FormatterServices.GetUninitializedObject(typeof(VaccinationSessionSituation));
            SffSet(v, "mLot", sSffLot);
            SffSet(v, "Vaccinator", sSffA);
            return v;
        }

        // EA's own test of a pass: who may be sent to the lot
        static SffVacFn SffVacTest(VaccinationSessionSituation v, string name)
        {
            MethodInfo m = SffMethod(typeof(VaccinationSessionSituation), name, kSffInst, new Type[] { typeof(Sim), typeof(Lot) });
            return (SffVacFn)Delegate.CreateDelegate(typeof(SffVacFn), v, m);  // bind-ok: private concrete method, called like EA's route pass calls it
        }

        static int SffVacCount(string name)
        {
            SffVacFn ea = SffVacTest(SffVacSession(), name);
            int n = 0;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && s.BuffManager != null && ea(s, sSffLot)) n++;
            return n;
        }

        // The interactions EA's route pass puts in a queue: GoToCommunityLot to that lot.
        static List<InteractionInstance> SffVacSent(Lot lot)
        {
            List<InteractionInstance> sent = new List<InteractionInstance>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GoToCommunityLot && i.Target == lot) sent.Add(i);
            }
            return sent;
        }

        static void SffVac()
        {
            Lot lot = sSffLot;
            int sick = SffVacCount("BringRandomSickSimTest"), any = SffVacCount("BringRandomSimTest");
            int sentNow = 0, tries = 0;
            bool acted = false;
            while (tries < 10 && !acted)
            {
                tries++;
                VaccinationSessionSituation v = SffVacSession();
                List<InteractionInstance> before = SffVacSent(lot);
                try { v.BringRandomSimsToSession(kSffVacAsk); }
                finally
                {
                    sSffAfter = (int[])SffCounters().Clone();
                    List<Sim> full = new List<Sim>();  // a full session asks for nobody when a Sim is called back
                    for (int i = 0; i < v.MaxSimsInSessionAtAnyOneTime; i++) full.Add(sSffA);
                    SffSet(v, "mVaccinationSeekers", full);
                    sentNow = 0;
                    foreach (InteractionInstance i in SffVacSent(lot))
                    {
                        if (before.Contains(i)) continue;
                        sentNow++;
                        i.InstanceActor.InteractionQueue.CancelInteraction(i, false);
                    }
                }
                acted = sSffAfter[23182] + sSffAfter[23183] + sSffAfter[23184] != sSffBase[23182] + sSffBase[23183] + sSffBase[23184];
            }
            sSffBug = sentNow > kSffVacAsk;
            sSffFix = sentNow > 0 && sentNow <= kSffVacAsk;
            sSffFacts = "session " + tries + " asks for " + kSffVacAsk + " Sims, " + sSffGermy.Count + " made sick, EA's tests accept " + sick + " sick and " + any + " in all: " + sentNow + " sent; audiencehuman "
                + (ModOn("audiencehuman") == true ? "on" : "off or not in this build");
        }

        static void SffKiss()
        {
            Sim customer = sSffA, attendant = sSffB;
            Type askT = typeof(KissingBooth).GetNestedType("AskToBeKissed", BindingFlags.Public | BindingFlags.NonPublic);
            Type postT = typeof(KissingBooth).GetNestedType("AttendingKissingBooth", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo single = askT == null ? null : askT.GetField("Singleton", kSffStatic);
            InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
            FieldInfo fPost = typeof(Sim).GetField("mPosture", kSffInst);
            FieldInfo fList = typeof(InteractionQueue).GetField("mInteractionList", kSffInst);
            FieldInfo fHead = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kSffInst);
            if (def == null || postT == null || fPost == null || fList == null || fHead == null) throw new McpException("kissboothpay_force: KissingBooth.AskToBeKissed / AttendingKissingBooth / Sim.mPosture / InteractionQueue fields not found");
            InteractionInstance ask = def.CreateInstance(attendant, customer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ask == null) throw new McpException("kissboothpay_force: AskToBeKissed.CreateInstance returned null");
            InteractionQueue q = customer.InteractionQueue;
            List<InteractionInstance> list = fList.GetValue(q) as List<InteractionInstance>;
            if (list == null) throw new McpException("kissboothpay_force: customer has no interaction list");
            object oldPost = fPost.GetValue(attendant);
            bool oldHead = (bool)fHead.GetValue(q);
            int cf = customer.FamilyFunds, af = attendant.FamilyFunds;
            try
            {
                fPost.SetValue(attendant, FormatterServices.GetUninitializedObject(postT));
                list.Insert(0, ask);
                fHead.SetValue(q, true);
                customer.ModifyFunds(kSffCost);  // AskToBeKissed.Run: Actor.ModifyFunds(interactionCost) for a selectable attendant
            }
            finally
            {
                list.Remove(ask);
                fHead.SetValue(q, oldHead);
                fPost.SetValue(attendant, oldPost);
            }
            sSffAfter = (int[])SffCounters().Clone();
            int cd = customer.FamilyFunds - cf, ad = attendant.FamilyFunds - af;
            if (cd > 0) customer.ModifyFunds(-cd);  // the test money taken back (negative deltas are never redirected)
            if (ad > 0) attendant.ModifyFunds(-ad);
            sSffBug = cd == kSffCost && ad == 0;
            sSffFix = ad == kSffCost && cd == 0;
            sSffFacts = "booth pay " + kSffCost + ": NPC customer " + customer.FullName + " +" + cd + ", selectable attendant " + attendant.FullName + " +" + ad;
        }

        static void SffLove()
        {
            Type uwT = typeof(LoveTesterMachine).GetNestedType("UseWith", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo hi = SffMethod(uwT, "IsOccultWithHighChemistry", kSffInst, Type.EmptyTypes);
            FieldInfo fOcc = typeof(OccultManager).GetField("mCurrentOccultTypes", kSffInst);
            if (fOcc == null) throw new McpException("lovetesteroccult_force: OccultManager.mCurrentOccultTypes not found");
            object uw = FormatterServices.GetUninitializedObject(uwT);
            SffSet(uw, "Actor", sSffA);
            SffSet(uw, "mInstanceActor", sSffA);
            SffSet(uw, "mOtherSim", sSffB);
            OccultManager om = sSffA.SimDescription.OccultManager;
            object old = fOcc.GetValue(om);
            bool high;
            try
            {
                fOcc.SetValue(om, OccultTypes.Vampire);
                high = ((SffBoolFn)Delegate.CreateDelegate(typeof(SffBoolFn), uw, hi))();  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            }
            finally { fOcc.SetValue(om, old); }
            sSffAfter = (int[])SffCounters().Clone();
            sSffBug = !high; sSffFix = high;
            sSffFacts = "vampire " + sSffA.FullName + " + human " + sSffB.FullName + ": IsOccultWithHighChemistry = " + high;
        }

        static void SffGift()
        {
            MethodInfo cg = SffMethod(typeof(GiftPile), "CreateGift", kSffInst, new Type[] { typeof(Sim), typeof(bool).MakeByRefType() });
            FieldInfo b = typeof(GiftPile).GetField("kBadGiftOdds", kSffStatic), g = typeof(GiftPile).GetField("kAgeGiftOdds", kSffStatic), t = typeof(GiftPile).GetField("kTraitGiftOdds", kSffStatic);
            if (b == null || g == null || t == null) throw new McpException("giftodds_force: GiftPile.k*GiftOdds not found");
            float sum = (float)b.GetValue(null) + (float)g.GetValue(null) + (float)t.GetValue(null);
            bool good;
            object gift = ((SffGiftFn)Delegate.CreateDelegate(typeof(SffGiftFn), FormatterServices.GetUninitializedObject(typeof(GiftPile)), cg))(sSffA, out good);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            sSffAfter = (int[])SffCounters().Clone();
            float after = (float)b.GetValue(null) + (float)g.GetValue(null) + (float)t.GetValue(null);
            GameObject go = gift as GameObject;
            string name = go == null ? "none" : go.GetType().Name;
            if (go != null && !go.HasBeenDestroyed) go.Destroy();
            sSffBug = Math.Abs(sum - 1f) > 0.001f;
            sSffFix = sSffBug && Math.Abs(after - sum) < 0.001f;  // scaled for the roll only, put back after it
            sSffFacts = "GiftPile.CreateGift for " + sSffA.FullName + ": shipped shares bad+age+trait = " + sum + " (after the call " + after + "), gift " + name;
        }

        static void SffOpen()
        {
            MethodInfo open = SffMethod(typeof(GiftPile), "OpenNextGift", kSffInst, Type.EmptyTypes);
            object pile = FormatterServices.GetUninitializedObject(typeof(GiftPile));
            SffSet(pile, "mSimsReady", new List<Sim>());
            SffSet(pile, "mSimsBeenSorted", true);
            SffSet(pile, "mStartOpeningAlarm", AlarmHandle.kInvalidHandle);
            string ex = "none";
            try { ((SffVoidFn)Delegate.CreateDelegate(typeof(SffVoidFn), pile, open))(); }  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            catch (Exception e) { ex = e.GetType().Name; }  // the delegate call throws EA's exception unwrapped
            sSffAfter = (int[])SffCounters().Clone();
            sSffBug = ex == "ArgumentOutOfRangeException";
            sSffFix = ex == "none";
            sSffFacts = "GiftPile.OpenNextGift with no Sim ready: exception " + ex;
        }

        static void SffSnow()
        {
            School sc = sSffA.CareerManager.School;
            if (SimClock.HoursPassedOfDay < sc.FinishTime + AfterschoolActivity.kAfterschoolActivityLength) throw new McpException("snowdayoff_force: EA's snow day text still runs (until " + (sc.FinishTime + AfterschoolActivity.kAfterschoolActivityLength) + "); set the clock to 18");
            MethodInfo end = SffMethod(typeof(School), "RegularWorkDayEndAlarmHandler", kSffInst, Type.EmptyTypes);
            bool old = sc.IsSnowDay, after;
            sc.IsSnowDay = true;
            try
            {
                ((SffVoidFn)Delegate.CreateDelegate(typeof(SffVoidFn), sc, end))();  // bind-ok: School's own concrete override; MethodInfo.Invoke on the swapped body throws TargetException
                after = sc.IsSnowDay;
            }
            finally { sc.IsSnowDay = old; }
            sSffAfter = (int[])SffCounters().Clone();
            sSffBug = after; sSffFix = !after;
            sSffFacts = "School.RegularWorkDayEndAlarmHandler for " + sSffA.FullName + " in the evening of a snow day (EA's text has ended): IsSnowDay after = " + after;
        }

        static void SffBall()
        {
            MethodInfo dh = SffMethod(typeof(SnowWaterFight.SnowWaterFightThrow), "DetermineHitChance", kSffInst, new Type[] { typeof(Sim) });
            object th = FormatterServices.GetUninitializedObject(typeof(SnowWaterFight.SnowWaterFightThrow));
            SffSet(th, "Actor", sSffA);
            SffSet(th, "mInstanceActor", sSffA);
            float v = ((SffHitFn)Delegate.CreateDelegate(typeof(SffHitFn), th, dh))(sSffB);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            sSffAfter = (int[])SffCounters().Clone();
            FieldInfo fb = typeof(SnowWaterFight).GetField("kNegativeBuffs", kSffStatic);
            BuffNames[] neg = fb.GetValue(null) as BuffNames[];
            int ba = SffNegBuffs(sSffA, neg), bt = SffNegBuffs(sSffB, neg);
            sSffBug = bt != ba; sSffFix = bt != ba;  // the counters tell EA's reading from the moved one
            sSffFacts = "DetermineHitChance thrower " + sSffA.FullName + " (negative buffs " + ba + ") at " + sSffB.FullName + " (negative buffs " + bt
                + (sSffBuffAdded ? ", " + sSffBuff + " added" : "") + ") = " + v;
        }

        static void SffIo()
        {
            MethodInfo m = SffMethod(typeof(HealthManager), "OnSimInsideOutside", kSffStatic, new Type[] { typeof(Sims3.Gameplay.EventSystem.Event) });
            Sims3.Gameplay.EventSystem.Event e = new Sims3.Gameplay.EventSystem.Event(EventTypeId.kChangedInsideOutsideStatus, sSffA);
            m.Invoke(null, new object[] { e });
            m.Invoke(null, new object[] { e });
            sSffAfter = (int[])SffCounters().Clone();
            sSffBug = true; sSffFix = true;  // the second event finds the Sim in the same state: the counters say who handled it
            sSffFacts = "HealthManager.OnSimInsideOutside twice for " + sSffA.FullName + " (room " + sSffA.RoomId + ")";
        }
    }
}
