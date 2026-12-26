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
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12001 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two single NPCs who are strangers get a new relationship; undo takes everything away again. Nobody moves, dies or ages.
    public static partial class Handlers
    {
        static void RegisterForceRomanceYears()
        {
            Dispatcher.Register("betrayalsaved_force", delegate (Args a) { return GryRun(a, 0); });
            Dispatcher.Register("betrayalover_force", delegate (Args a) { return GryRun(a, 1); });
            Dispatcher.Register("betrayalclock_force", delegate (Args a) { return GryRun(a, 2); });
            Dispatcher.Register("romancefirstnight_force", delegate (Args a) { return GryRun(a, 3); });
            Dispatcher.Register("romancestarttrip_force", delegate (Args a) { return GryRun(a, 4); });
            Dispatcher.Register("reputationtext_force", delegate (Args a) { return GryRun(a, 5); });
            Dispatcher.Register("datinglist_force", delegate (Args a) { return GryRun(a, 6); });
            Dispatcher.Register("gonepartner_force", delegate (Args a) { return GryRun(a, 7); });
            Dispatcher.Register("gonepartnerload_force", delegate (Args a) { return GryRun(a, 8); });
            Dispatcher.Register("admirerswitch_force", delegate (Args a) { return GryRun(a, 9); });
            Dispatcher.Register("admirerreturn_force", delegate (Args a) { return GryRun(a, 10); });
            Dispatcher.Register("teenbffpet_force", delegate (Args a) { return GryRun(a, 11); });
            Dispatcher.Register("attractivemet_force", delegate (Args a) { return GryRun(a, 12); });
        }

        static readonly string[] kGrySwitch = { "betrayalsaved", "betrayalover", "betrayalclock", "romancefirstnight", "romancestarttrip", "reputationtext", "datinglist", "gonepartner", "gonepartnerload", "admirerswitch", "admirerreturn", "teenbffpet", "attractivemet" };
        static readonly int[] kGryWould = { 107030, 107033, 107036, 107039, 107042, 107045, 107048, 107051, 107054, 107057, 107060, 107063, 107066 };
        const BindingFlags kGryAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sGryBase;
        static bool sGrySet;
        delegate void GryVoidFn();
        static object GryGet(object o, Type t, string f) { return t.GetField(f, kGryAll).GetValue(o); }
        static void GrySet(object o, Type t, string f, object v) { t.GetField(f, kGryAll).SetValue(o, v); }
        static Delegate GryFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kGryAll)); }  // bind-ok: EA's concrete methods

        static SimDescription sGryA, sGryB, sGryC;
        static Relationship sGryRel;
        static bool sGryBug;
        static string sGryWhat;
        delegate void GryUndoFn();
        static readonly List<GryUndoFn> sGryBack = new List<GryUndoFn>();

        // Strangers from different homes in the world, NPCs, single, no job in common; a new relationship, taken away by undo.
        static void GryPair(bool withThird)
        {
            List<Sim> met = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.SimDescription.IsValidDescription
                    && s.Household != null && s.SimDescription.Partner == null && s.SimDescription.Genealogy != null && s.SimDescription.Genealogy.Spouse == null && !s.HasTrait(TraitNames.LongDistanceFriend) && !s.HasTrait(TraitNames.BroodingTrait)) met.Add(s);
            for (int i = 0; i < met.Count && sGryRel == null; i++)
                for (int j = 0; j < met.Count && sGryRel == null; j++)
                {
                    SimDescription a = met[i].SimDescription, b = met[j].SimDescription;
                    if (i == j || a.Household == b.Household || a.Age != b.Age || Relationship.Get(a, b, false) != null || a.Genealogy.IsBloodRelated(b.Genealogy) || Sims3.Gameplay.Careers.Occupation.HaveWorkingRelation(a, b)) continue;
                    sGryA = a; sGryB = b;
                    if (withThird)
                    {
                        sGryC = null;
                        foreach (Sim s in met) if (s.SimDescription != a && s.SimDescription != b && s.Household != a.Household && s.Household != b.Household) sGryC = s.SimDescription;
                        if (sGryC == null) throw new McpException("no third NPC");
                    }
                    sGryRel = Relationship.Get(a, b, true);
                }
            if (sGryRel == null) throw new McpException("no two single NPCs who are strangers");
        }

        static void GryStarted(float days) { GrySet(sGryRel.LTR, typeof(LongTermRelationship), "mWhenStateStarted", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, days)); }

        // EA's midnight fade for this pair only: for the length of the call the town's list of relationships holds just this one.
        static void GryFade()
        {
            Dictionary<SimDescription, Dictionary<SimDescription, Relationship>> all = Relationship.sAllRelationships, one = new Dictionary<SimDescription, Dictionary<SimDescription, Relationship>>();
            one[sGryA] = new Dictionary<SimDescription, Relationship>(); one[sGryB] = new Dictionary<SimDescription, Relationship>();
            one[sGryA][sGryB] = sGryRel; one[sGryB][sGryA] = sGryRel;
            Relationship.sAllRelationships = one;
            try { Relationship.DecayAll(); sGryKept = one[sGryA].ContainsKey(sGryB); }
            finally { Relationship.sAllRelationships = all; }
        }
        static bool sGryKept;

        delegate Reputation GryTextFn(int count, ref TNSNames id);
        delegate bool GryLiarFn(SimDescription d);
        delegate void GryRomanceFn(RomanceVisibilityState r);
        static readonly string[] kGryEnd = { "Break Up", "Lets Just Be Friends", "Divorce" };
        static MiniSimDescription sGryGone, sGryLeft;

        // The victim's order to end it, if there is one; it is taken away again.
        static string GryEnding(Sim victim)
        {
            foreach (string k in kGryEnd)
            {
                InteractionInstance i = null;
                if (victim.InteractionQueue.HasInteractionOfSocialActionKey(k, ref i)) { victim.InteractionQueue.RemoveInteractionByRef(i); return k; }
            }
            return "none";
        }

        // A steady couple at this liking, and B is betrayed by A, with EA's own methods.
        static BuffBetrayed.BuffInstanceBetrayed GryBetrayed(float liking)
        {
            GryPair(false);
            sGryRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic | LongTermRelationship.InteractionBits.MakeCommitment);
            sGryRel.LTR.SetLiking(liking);
            if (sGryRel.LTR.CurrentLTR != LongTermRelationshipTypes.Partner) throw new McpException("the pair is " + sGryRel.LTR.CurrentLTR + ", not partners");
            SimDescription a = sGryA, b = sGryB;
            sGryBack.Add(delegate { if (a.Partner == b) a.ClearPartner(); });
            BuffBetrayed.AddBuff(b.CreatedSim, a, LongTermRelationshipTypes.Partner, Origin.FromBFFBetrayal);
            BuffBetrayed.BuffInstanceBetrayed i = b.CreatedSim.BuffManager.GetElement(BuffNames.Betrayed) as BuffBetrayed.BuffInstanceBetrayed;
            if (i == null) throw new McpException("this NPC cannot feel betrayed (Stone Hearted?), run setup again later");
            return i;
        }

        static object GryFirst(BuffBetrayed.BuffInstanceBetrayed i, ulong id)
        {
            foreach (object o in (System.Collections.IEnumerable)GryGet(i, typeof(BuffBetrayed.BuffInstanceBetrayed), "mAllBetrayers"))
                if ((ulong)GryGet(o, o.GetType(), "SimDescriptionId") == id) return o;
            return null;
        }

        static RomanceVisibilityState GryRomance(Relationship r)
        {
            RomanceVisibilityState v = GryGet(r, typeof(Relationship), "RomanceVisibilityState") as RomanceVisibilityState;
            if (v == null) throw new McpException("no romance was made");
            return v;
        }

        // The travel records of a couple: one partner is dead or gone (made up, not in this world), the other is an NPC of the town.
        static void GryCouple()
        {
            GryPair(false);
            Dictionary<ulong, MiniSimDescription> all = GryGet(null, typeof(MiniSimDescription), "sMiniSims") as Dictionary<ulong, MiniSimDescription>;
            ulong id = sGryB.SimDescriptionId, other = 0xD0E0000000000000uL + (ulong)RandomUtil.GetInt(1, int.MaxValue - 1);
            bool made = MiniSimDescription.Find(id) == null;
            if (made) MiniSimDescription.AddMiniSimLite(sGryB);
            if (all == null) all = GryGet(null, typeof(MiniSimDescription), "sMiniSims") as Dictionary<ulong, MiniSimDescription>;
            sGryLeft = MiniSimDescription.Find(id);
            ulong was = sGryLeft.PartnerSimDescriptionId;
            sGryGone = (MiniSimDescription)typeof(MiniSimDescription).GetConstructor(kGryAll, null, new Type[] { typeof(ulong), typeof(Genealogy), typeof(bool) }, null).Invoke(new object[] { other, null, false });
            all.Add(other, sGryGone);
            sGryGone.PartnerSimDescriptionId = id;
            sGryLeft.PartnerSimDescriptionId = other;
            MiniSimDescription left = sGryLeft;
            sGryBack.Add(delegate { all.Remove(other); left.PartnerSimDescriptionId = was; if (made) all.Remove(id); });
        }

        static Type GryMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static object GryRun(Args a, int part)
        {
            RequireLive();
            string sw = kGrySwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { GryUndo(); sGrySet = true; GrySetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sGrySet; GryUndo(); return r; }
            if (!sGrySet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 107068) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sGryBase = (int[])c.Clone(); GryTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sGryBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kGryWould[part];
            int would = c[ws] - sGryBase[ws], fixd = c[ws + 1] - sGryBase[ws + 1], err = c[ws + 2] - sGryBase[ws + 2];
            bool bug;
            string detail = GryRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void GrySetup(int part, Dictionary<string, object> r)
        {
            string sw = kGrySwitch[part];
            switch (sw)
            {
                case "betrayalsaved":
                {
                    GryBetrayed(70f);
                    r["pair"] = sGryRel.LTR.ToString();
                    break;
                }
                case "betrayalover":
                {
                    GryBetrayed(70f);
                    sGryRel.SetInteractionBitsAfterBreakup();  // the player ends it the same day
                    r["pair"] = sGryRel.LTR.ToString();
                    break;
                }
                case "betrayalclock":
                {
                    BuffBetrayed.BuffInstanceBetrayed i = GryBetrayed(70f);
                    i.OnTimeOutUpdated();  // one tick: EA notes the reading
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sGryC == null && s.IsHuman && !s.IsSelectable && s.SimDescription != sGryA && s.SimDescription != sGryB && s.SimDescription.YoungAdultOrAbove) sGryC = s.SimDescription;
                    r["left"] = GryGet(GryFirst(i, sGryA.SimDescriptionId), GryFirst(i, sGryA.SimDescriptionId).GetType(), "TimeoutCount");
                    break;
                }
                case "romancefirstnight":
                {
                    if (SimClock.ElapsedTime(TimeUnit.Hours, new DateAndTime(0L)) < 72f) throw new McpException("this world is younger than three days, nothing to see");
                    GryPair(false);
                    sGryRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
                    sGryRel.LTR.SetLiking(50f);
                    GrySet(GryRomance(sGryRel), typeof(RomanceVisibilityState), "mVisibilityPoints", 90f);
                    r["pair"] = sGryRel.LTR.ToString();
                    break;
                }
                case "romancestarttrip":
                {
                    GryPair(false);
                    sGryRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.Romantic);
                    sGryRel.LTR.SetLiking(50f);
                    GrySet(GryRomance(sGryRel), typeof(RomanceVisibilityState), "mStartTime", SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, 12f));
                    r["pair"] = sGryRel.LTR.ToString();
                    break;
                }
                case "datinglist":
                {
                    foreach (Household h in Household.sHouseholdList) if (h != null && !h.IsActive && !h.IsSpecialHousehold) foreach (SimDescription d in h.SimDescriptions) if (sGryC == null && d.CreatedSim == null && d.YoungAdultOrAbove) sGryC = d;
                    if (sGryC == null)
                    {
                        GryPair(false);
                        SimDescription d = sGryB;
                        Sim body = d.CreatedSim;
                        d.CreatedSim = null;  // everybody is in the world: for the test this one is not
                        sGryBack.Add(delegate { d.CreatedSim = body; });
                        sGryC = d;
                    }
                    break;
                }
                case "gonepartner":
                {
                    GryCouple();
                    break;
                }
                case "gonepartnerload":
                {
                    GryCouple();
                    sGryGone.mDeathStyle = SimDescription.DeathType.OldAge;  // long ago
                    break;
                }
                case "admirerswitch":
                {
                    GryPair(false);
                    AttractionNPCBehaviorController c = (AttractionNPCBehaviorController)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(AttractionNPCBehaviorController));
                    GrySet(c, typeof(AttractionNPCBehaviorController), "mParentRelationship", sGryRel);  // its constructor needs a Sim of the player; here the player is away
                    foreach (string h in new string[] { "mDateAlarmHandle", "mGiftAlarmHandle", "mLoveLetterAlarmHandle" }) GrySet(c, typeof(AttractionNPCBehaviorController), h, AlarmHandle.kInvalidHandle);
                    sGryRel.AttractionNPCController = c;
                    Relationship rel = sGryRel;
                    sGryBack.Add(delegate { if (rel.AttractionNPCController != null) rel.AttractionNPCController.Dispose(); });
                    break;
                }
                case "admirerreturn":
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("needs Seasons");
                    Sim me = Util.ActiveSim();
                    if (me == null) throw new McpException("no active Sim");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (sGryRel == null && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Household != null && !s.Household.IsSpecialHousehold && s.SimDescription.IsValidDescription && !s.SimDescription.IsDead && Relationship.Get(me.SimDescription, s.SimDescription, false) == null)
                        { sGryA = me.SimDescription; sGryB = s.SimDescription; sGryRel = Relationship.Get(sGryA, sGryB, true); }
                    if (sGryRel == null) throw new McpException("this Sim knows everybody");
                    if (sGryRel.AttractionNPCController != null) sGryRel.AttractionNPCController.Dispose();
                    sGryRel.AttractionScore = 1000;
                    if (!sGryRel.AreAttracted) throw new McpException("not attracted at score 1000");
                    Relationship rel = sGryRel;
                    sGryBack.Add(delegate { if (rel.AttractionNPCController != null) rel.AttractionNPCController.Dispose(); });
                    break;
                }
                case "teenbffpet":
                {
                    GryPair(false);
                    SimDescription pet = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (pet == null) throw new McpException("no dog (Pets is not installed)");
                    Household.PetHousehold.Add(pet);
                    sGryC = pet;
                    Relationship dog = Relationship.Get(sGryA, pet, true);
                    sGryBack.Add(delegate { Relationship.RemoveRelationship(dog); Household.PetHousehold.Remove(pet); pet.Dispose(); });
                    sGryRel.LTR.SetLiking(85f); dog.LTR.SetLiking(85f);
                    sGryRel.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    dog.LTR.AddInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    break;
                }
                case "attractivemet":
                {
                    GryPair(false);
                    Relationship.RemoveRelationship(sGryRel);  // strangers again
                    sGryRel = null;
                    TraitManager t = sGryA.TraitManager;
                    if (!t.HasElement(TraitNames.Attractive) && !t.AddElement(TraitNames.Attractive))
                    {
                        TraitNames gave = TraitNames.Unknown;
                        foreach (Trait x in new List<Trait>(t.List)) if (gave == TraitNames.Unknown && x.IsVisible && !x.IsReward) gave = x.Guid;
                        t.RemoveElement(gave);
                        if (!t.AddElement(TraitNames.Attractive)) { t.AddElement(gave); throw new McpException("the trait Attractive was not taken"); }
                        sGryBack.Add(delegate { t.RemoveElement(TraitNames.Attractive); t.AddElement(gave); });
                    }
                    break;
                }
            }
        }

        static void GryTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kGrySwitch[part];
            switch (sw)
            {
                case "betrayalsaved":
                {
                    sGryRel.LTR.SetLiking(90f);  // the two make up
                    BuffBetrayed.BuffInstanceBetrayed i = (BuffBetrayed.BuffInstanceBetrayed)sGryB.CreatedSim.BuffManager.GetElement(BuffNames.Betrayed);
                    i.mTimeoutCount = -1f;
                    i.OnTimeOutUpdated();
                    string end = GryEnding(sGryB.CreatedSim);
                    bool couple = sGryRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);  // EA parts them itself when the order is refused
                    sGryBug = end != "none" || !couple;
                    sGryWhat = "70 at the betrayal, 90 when the time is up: the victim is ordered to " + end + ", still a couple " + couple;
                    break;
                }
                case "betrayalover":
                {
                    BuffBetrayed.BuffInstanceBetrayed i = (BuffBetrayed.BuffInstanceBetrayed)sGryB.CreatedSim.BuffManager.GetElement(BuffNames.Betrayed);
                    i.mTimeoutCount = -1f;
                    i.OnTimeOutUpdated();
                    string end = GryEnding(sGryB.CreatedSim);
                    sGryBug = end != "none";
                    sGryWhat = "already " + sGryRel.LTR.CurrentLTR + " when the time is up: the victim is ordered to " + end;
                    break;
                }
                case "betrayalclock":
                {
                    BuffBetrayed.BuffInstanceBetrayed i = (BuffBetrayed.BuffInstanceBetrayed)sGryB.CreatedSim.BuffManager.GetElement(BuffNames.Betrayed);
                    object first = GryFirst(i, sGryA.SimDescriptionId);
                    float before = (float)GryGet(first, first.GetType(), "TimeoutCount");
                    BuffBetrayed.AddBuff(sGryB.CreatedSim, sGryC, LongTermRelationshipTypes.RomanticInterest, Origin.FromBFFBetrayal);
                    i.OnTimeOutUpdated();  // the next tick
                    float after = (float)GryGet(first, first.GetType(), "TimeoutCount");
                    sGryBug = after < before - 60f;
                    sGryWhat = "hours left to make up for the first betrayal " + (before / 60f).ToString("0") + ", after a second one " + (after / 60f).ToString("0");
                    break;
                }
                case "romancefirstnight":
                {
                    RomanceVisibilityState v = GryRomance(sGryRel);
                    ((GryVoidFn)GryFn(typeof(GryVoidFn), v, typeof(RomanceVisibilityState), "DecayVisibility"))();
                    float points = (float)GryGet(v, typeof(RomanceVisibilityState), "mVisibilityPoints");
                    sGryBug = points < 89f;
                    sGryWhat = "a romance of today with 90 points, after the first midnight " + points.ToString("0");
                    break;
                }
                case "romancestarttrip":
                {
                    RomanceVisibilityState there = (RomanceVisibilityState)typeof(RomanceVisibilityState).GetConstructor(kGryAll, null, new Type[] { typeof(Relationship) }, null).Invoke(new object[] { sGryRel });  // as a trip makes it
                    ((GryRomanceFn)GryFn(typeof(GryRomanceFn), there, typeof(RomanceVisibilityState), "CopyRomanceVisibilityState"))(GryRomance(sGryRel));
                    float days = SimClock.ElapsedTime(TimeUnit.Days, (DateAndTime)GryGet(there, typeof(RomanceVisibilityState), "mStartTime"));
                    sGryBug = days < 11f;
                    sGryWhat = "a romance of 12 days at home, on the trip it is " + days.ToString("0.0") + " days old";
                    break;
                }
                case "reputationtext":
                {
                    TNSNames id = TNSNames.Invalid;
                    Reputation rep = ((GryTextFn)GryFn(typeof(GryTextFn), null, typeof(RomanceVisibilityState), "GetExperiencedReputation"))(1000, ref id);
                    sGryBug = id == TNSNames.SimHasCasanovaReputation;
                    sGryWhat = "reputation " + rep + ", announced with " + id;
                    break;
                }
                case "datinglist":
                {
                    string error = "none";
                    try { OnlineDatingManager.Instance.GetLiarStatus(sGryC); }
                    catch (NullReferenceException) { error = "NullReferenceException"; }
                    sGryBug = error != "none";
                    sGryWhat = "a resident who is out of the world comes on the dating list, error " + error;
                    break;
                }
                case "gonepartner":
                {
                    Type died = typeof(AgingManager).GetNestedType("MiniSimDescriptionDeathHelper", kGryAll);
                    object helper = died.GetConstructor(kGryAll, null, new Type[] { typeof(MiniSimDescription) }, null).Invoke(new object[] { sGryGone });
                    ((GryVoidFn)GryFn(typeof(GryVoidFn), helper, died, "Callback"))();  // old age, in another world
                    sGryBug = sGryLeft.HasPartner;
                    sGryWhat = "the partner dies abroad " + sGryGone.IsDead + ", the record of the one who is left still names a partner " + sGryLeft.HasPartner;
                    break;
                }
                case "gonepartnerload":
                {
                    GryMod().GetMethod("RyeGonePartners").Invoke(null, null);  // what runs after a load
                    sGryBug = sGryLeft.HasPartner;
                    sGryWhat = "a partner who died abroad long ago, after a load the record still names a partner " + sGryLeft.HasPartner;
                    break;
                }
                case "admirerswitch":
                {
                    ((GryVoidFn)GryFn(typeof(GryVoidFn), sGryRel.AttractionNPCController, typeof(AttractionNPCBehaviorController), "AttractionGiftAlarm"))();
                    sGryBug = sGryRel.AttractionNPCController == null;
                    sGryWhat = "a night while neither of the two is played, the admirer is still one " + !sGryBug;
                    break;
                }
                case "admirerreturn":
                {
                    GryMod().GetMethod("RyeAdmirersOf").Invoke(null, new object[] { sGryA });  // what runs after a load
                    sGryBug = sGryRel.AttractionNPCController == null;
                    sGryWhat = "attracted, the admirer was lost earlier, after a load he is one again " + !sGryBug;
                    break;
                }
                case "teenbffpet":
                {
                    FieldInfo turns = GryMod().GetField("sRyeTurns");
                    Relationship dog = Relationship.Get(sGryA, sGryC, false);
                    turns.SetValue(null, sGryA);
                    try { dog.LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.BFF); }  // what the birthday does with the first best friend it finds
                    finally { turns.SetValue(null, null); }
                    sGryBug = !dog.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    sGryWhat = "after the birthday the dog is the best friend " + !sGryBug + ", the human one " + sGryRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.BFF);
                    break;
                }
                case "attractivemet":
                {
                    sGryRel = Relationship.Get(sGryA, sGryB, true);  // any code that asks for the pair
                    bool met = sGryRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HasMet);
                    float liking = sGryRel.LTR.Liking;
                    sGryRel.LTR.UpdateLiking(1f);  // the first talk
                    sGryBug = met;
                    sGryWhat = "a pair with an Attractive Sim, liking " + liking.ToString("0") + ", counts as met without a word " + met + ", after a talk " + sGryRel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HasMet);
                    break;
                }
            }
        }

        static string GryRead(int part, out bool bug)
        {
            bug = sGryBug;
            return sGryWhat;
        }

        static void GryUndo()
        {
            for (int i = sGryBack.Count - 1; i >= 0; i--) sGryBack[i]();
            sGryBack.Clear();
            if (sGryRel != null)
            {
                foreach (SimDescription d in new SimDescription[] { sGryA, sGryB })
                    if (d.CreatedSim != null)
                        foreach (BuffNames n in new BuffNames[] { BuffNames.LostAFriend, BuffNames.NewFriend, BuffNames.Betrayed, BuffNames.HeartBroken, BuffNames.FirstRomance }) d.CreatedSim.BuffManager.RemoveElement(n);
                Relationship.RemoveRelationship(sGryRel);
            }
            sGryRel = null; sGryA = null; sGryB = null; sGryC = null; sGryWhat = null; sGryBug = false;
            sGryGone = null; sGryLeft = null;
            sGrySet = false; sGryBase = null;
        }
    }
}
