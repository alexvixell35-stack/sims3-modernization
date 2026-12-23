using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // Forced repros for docs/12288 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    // petadoptcaller: EA's own step that hands the kitten over, 20 times. It is cut short where the car would open: there is no car.
    // roommatemarkgone: EA's own list, and a roommate who leaves the household. afterload reads the same two pairs after a load.
    // woohooresetend: EA's own start and clean-up of a tent and a trailer order. Nobody undresses.
    public static partial class Handlers
    {
        static void RegisterForceRoomiePets()
        {
            Dispatcher.Register("petadoptcaller_force", delegate (Args a) { return FrmpRun(a, 0); });
            Dispatcher.Register("roommatemarkgone_force", delegate (Args a) { return FrmpRun(a, 1); });
            Dispatcher.Register("woohooresetend_force", delegate (Args a) { return FrmpRun(a, 2); });
        }

        static readonly string[] kFrmpSwitch = { "petadoptcaller", "roommatemarkgone", "woohooresetend" };
        static readonly int[] kFrmpWould = { 116253, 116256, 116259 };
        const BindingFlags kFrmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFrmpDraws = 20;  // our number: with two at home EA's draw misses the caller at least once in all but one of a million runs
        delegate void FrmpDraw(Sim pet, float x);
        delegate bool FrmpRemove(SimDescription roommate);

        static int[] sFrmpBase;
        static bool sFrmpSet, sFrmpBad;
        static string sFrmpLine;
        static readonly List<Sim> sFrmpHome = new List<Sim>();
        static readonly List<Sims3.Gameplay.Function> sFrmpTraited = new List<Sims3.Gameplay.Function>();  // each takes a lent trait back
        static Sim sFrmpKitten, sFrmpStranger;
        static readonly List<GameObject> sFrmpMade = new List<GameObject>();
        static ulong[] sFrmpIds;  // roommate who leaves, his housemate, roommate who stays, his housemate: ids, so they may outlive a load
        static int sFrmpOldMax = -1;

        static object FrmpRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrmpSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FrmpUndo(); sFrmpSet = true;
                if (part == 0) FrmpPetSetup(); else if (part == 1) FrmpMateSetup(); else FrmpWooSetup();
                return r;
            }
            if (op == "undo") { r["undone"] = sFrmpSet; FrmpUndo(); return r; }
            if (!sFrmpSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116261) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFrmpBase = (int[])c.Clone(); sFrmpLine = null; sFrmpBad = false;
                if (part == 0) FrmpPet(c); else if (part == 1) FrmpMate(); else FrmpWoo();
                return r;
            }
            bool? on = ModOn(sw);
            if (op == "afterload" && part == 1)
            {
                bool stuck, real; string line = FrmpMarks(out stuck, out real);
                r["line"] = sw + " afterload (switch " + (on == true ? "on" : "off") + "): " + line + "; verdict: " + (!real ? "NOBUG" : stuck ? "BROKEN" : "FIXED");
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo" + (part == 1 ? "|afterload" : ""));
            if (sFrmpBase == null || sFrmpLine == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFrmpWould[part];
            int would = c[ws] - sFrmpBase[ws], fixd = c[ws + 1] - sFrmpBase[ws + 1], err = c[ws + 2] - sFrmpBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFrmpBad ? "BROKEN" : fixd > 0 && would == 0 && !sFrmpBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFrmpLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FrmpTeen(SimDescription d) { return d != null && d.IsHuman && d.TeenOrAbove && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed && d.CreatedSim.InWorld && d.DeathStyle == SimDescription.DeathType.None; }

        // NPC families with a house and at least two human teens or older who have a body
        static List<Household> FrmpFamilies()
        {
            List<Household> l = new List<Household>();
            foreach (Household h in Household.GetHouseholdsLivingInWorld())
            {
                if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null || !h.LotHome.IsResidentialLot || h.LotHome.IsApartmentLot) continue;
                int n = 0;
                foreach (SimDescription d in h.SimDescriptions) if (FrmpTeen(d) && d.CreatedSim.Parent == null) n++;
                if (n >= 2) l.Add(h);
            }
            return l;
        }

        // ---- petadoptcaller ---------------------------------------------------------------------------------------------------

        // A visible trait goes in the open way only (EA's AddHiddenElement refuses it), and one that bars it, or one of a full set, steps aside
        // until the returned undo runs. Null: refused (pack missing), and everything is as before.
        static Sims3.Gameplay.Function FrmpTrait(TraitManager m, TraitNames t)
        {
            List<TraitNames> own = new List<TraitNames>();
            Sims3.Gameplay.Function back = delegate
            {
                if (m.HasElement(t)) m.RemoveElement(t);
                foreach (TraitNames o in own) if (!m.HasElement(o) && !m.AddElement(o)) m.AddHiddenElement(o);
            };
            while (!m.AddElement(t))
            {
                Trait other;
                if (!m.IsConflictingTrait(t, out other)) foreach (Trait x in m.List) if (x.IsVisible) other = x;
                if (other == null || own.Count == 3) { back(); return null; }
                own.Add(other.Guid);
                m.RemoveElement(other.Guid);
            }
            return back;
        }

        static void FrmpPetSetup()
        {
            Household h = null;
            foreach (Household f in FrmpFamilies())
                if (h == null && f.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) h = f;
                else if (sFrmpStranger == null) foreach (SimDescription d in f.SimDescriptions) if (FrmpTeen(d)) { sFrmpStranger = d.CreatedSim; break; }
            if (h == null || sFrmpStranger == null) throw new McpException("setup: no NPC family with two teens or older and room for a cat, or no second family");
            foreach (SimDescription d in h.SimDescriptions)
            {
                if (!FrmpTeen(d) || d.CreatedSim.Parent != null) continue;
                Sim s = d.CreatedSim;
                sFrmpHome.Add(s);
                TstgHold(s, true);  // both arms use the same family: after the first one they are on their way again, some of them in a car
                if (s.TraitManager.HasElement(TraitNames.AnimalLover)) continue;
                Sims3.Gameplay.Function lent = FrmpTrait(s.TraitManager, TraitNames.AnimalLover);
                if (lent == null) throw new McpException("setup: the trait was refused");
                sFrmpTraited.Add(lent);
            }
            SimDescription cat = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (cat == null) throw new McpException("setup: the game made no kitten (Pets not installed?)");
            GeneticsPet.AssignRandomTraits(cat);
            h.Add(cat);
            SpawnedSims().Add(cat.SimDescriptionId);  // remove_sims gets it even when undo is not reached
            sFrmpKitten = cat.Instantiate(h.LotHome.EntryPoint());
            if (sFrmpKitten == null) throw new McpException("setup: the kitten was not instantiated");
        }

        // How often somebody else than the caller gets the kitten, and how often somebody else gets the parent mark.
        static void FrmpDrawPets(Sim caller, out int other, out int otherMark, out int callerMark)
        {
            other = otherMark = callerMark = 0;
            Lot lot = sFrmpHome[0].LotHome;
            SocialWorkerPetAdoptionSituation s = (SocialWorkerPetAdoptionSituation)typeof(SocialWorkerPetAdoptionSituation).GetConstructor(kFrmpAll, null, Type.EmptyTypes, null).Invoke(null);
            try
            {
                typeof(RootSituation).GetField("mLot", kFrmpAll).SetValue(s, lot);
                typeof(RootSituation).GetField("mLotId", kFrmpAll).SetValue(s, lot.LotId);
                typeof(SocialWorkerPetAdoptionSituation).GetField("mAdoptingOwner", kFrmpAll).SetValue(s, caller);
                SocialWorkerPetAdoptionSituation.AdoptPet step = new SocialWorkerPetAdoptionSituation.AdoptPet(s);
                Type t = typeof(SocialWorkerPetAdoptionSituation.AdoptPet);
                t.GetField("mPetToAdopt", kFrmpAll).SetValue(step, sFrmpKitten);
                t.GetField("mPetToAdoptDesc", kFrmpAll).SetValue(step, sFrmpKitten.SimDescription);
                FieldInfo who = t.GetField("mAdultToGetPet", kFrmpAll);
                // EA's hand-over step is not hooked; it calls the hooked test itself
                FrmpDraw draw = (FrmpDraw)Delegate.CreateDelegate(typeof(FrmpDraw), step, t.GetMethod("PostPetTeleportToLot", kFrmpAll)); // bind-ok
                for (int i = 0; i < kFrmpDraws; i++)
                {
                    FrmpClearParent();
                    who.SetValue(step, null);
                    try { draw(sFrmpKitten, 0f); } catch (NullReferenceException) { }  // no service car: EA's step ends where it opens the car, after the draw and the mark
                    Sim got = who.GetValue(step) as Sim;
                    if (got == null) throw new McpException("setup: EA's step drew nobody");
                    if (!sFrmpHome.Contains(got)) throw new McpException("setup: EA drew a Sim who is not of this family");
                    if (got != caller) other++;
                    foreach (Sim h in sFrmpHome) if (FrmpParent(h)) { if (h == caller) callerMark++; else otherMark++; }
                }
            }
            finally { s.Dispose(); }
        }

        static bool FrmpParent(Sim s)
        {
            Relationship r = Relationship.Get(s, sFrmpKitten, false);
            return r != null && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HumanParentPetRel);
        }

        static void FrmpClearParent()
        {
            foreach (Sim s in sFrmpHome) if (FrmpParent(s)) Relationship.Get(s, sFrmpKitten, false).LTR.RemoveInteractionBit(LongTermRelationship.InteractionBits.HumanParentPetRel);
        }

        static void FrmpPet(int[] c)
        {
            int home = 0, other, otherMark, callerMark;
            Lot lot = sFrmpHome[0].LotHome;
            // in the same tick as the draw: brought home a few seconds earlier, they walk off again to what they had planned
            string where = "";
            foreach (Sim s in sFrmpHome)
            {
                if (s.HasBeenDestroyed) { where += " gone"; continue; }
                if (s.LotCurrent != lot) TstgPlace(s, lot);
                if (s.LotCurrent == lot) home++;
                where += " " + (s.LotCurrent == lot);
            }
            // any of the family may be the one who called: one who is at home now
            int first = sFrmpHome.FindIndex(delegate (Sim s) { return !s.HasBeenDestroyed && s.LotCurrent == lot; });
            if (home < 2) throw new McpException("setup: fewer than two of the family are at home (" + where.Trim() + ")");
            Sim calls = sFrmpHome[first];
            sFrmpHome.RemoveAt(first);
            sFrmpHome.Insert(0, calls);
            // control: the caller lives elsewhere (moved out): the draw stays EA's, nobody is left out
            FrmpDrawPets(sFrmpStranger, out other, out otherMark, out callerMark);
            if (other != kFrmpDraws || c[116253] != sFrmpBase[116253] || c[116254] != sFrmpBase[116254]) throw new McpException("control: a caller who does not live here changed the draw");
            FrmpDrawPets(sFrmpHome[0], out other, out otherMark, out callerMark);
            sFrmpBad = other > 0;
            sFrmpLine = home + " at home, one of them ordered a kitten, " + kFrmpDraws + " arrivals: somebody else goes to the kitten " + other + " times, somebody else becomes its parent " + otherMark + " times, the caller " + callerMark;
        }

        // ---- roommatemarkgone -------------------------------------------------------------------------------------------------

        static void FrmpMateSetup()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("setup: roommates need University Life");
            List<ulong> ids = new List<ulong>();
            foreach (Household h in FrmpFamilies())
            {
                SimDescription mate = null, other = null;
                foreach (SimDescription d in h.SimDescriptions)
                {
                    if (!FrmpTeen(d) || Household.RoommateManager.IsNPCRoommate(d)) continue;
                    if (mate == null && d.YoungAdultOrAbove && !d.IsPregnant && !d.HasActiveRole) mate = d; else if (other == null) other = d;
                }
                if (mate == null || other == null) continue;
                ids.Add(mate.SimDescriptionId); ids.Add(other.SimDescriptionId);
                if (ids.Count == 4) break;
            }
            if (ids.Count < 4) throw new McpException("setup: no two NPC families with two teens or older");
            sFrmpIds = ids.ToArray();
        }

        static SimDescription FrmpSim(int i)
        {
            SimDescription d = SimDescription.Find(sFrmpIds[i]);
            if (d == null) throw new McpException("setup: a test Sim is gone");
            return d;
        }

        static bool FrmpMarked(int a, int b) { return Relationship.Get(FrmpSim(a), FrmpSim(b), true).AreRoommates(); }

        static string FrmpMarks(out bool stuck, out bool real)
        {
            RoommateManager m = Household.RoommateManager;
            if (m.IsNPCRoommate(FrmpSim(0))) throw new McpException("setup: the roommate who left is still on EA's list");
            stuck = FrmpMarked(0, 1);
            real = FrmpMarked(2, 3) && m.IsNPCRoommate(FrmpSim(2));
            return "a roommate left the household: the relationship panel still calls him a roommate " + stuck + "; the roommate who stayed is still one " + real;
        }

        static void FrmpMate()
        {
            RoommateManager m = Household.RoommateManager;
            SimDescription gone = FrmpSim(0), stays = FrmpSim(2);
            Household h = gone.Household;
            sFrmpOldMax = m.MaxNumRoommates;
            m.SetMaxRoommateNumber(100);
            bool ok = m.AddRoommate(gone, h) && m.AddRoommate(stays, stays.Household);
            m.SetMaxRoommateNumber(sFrmpOldMax);
            if (!ok || !FrmpMarked(0, 1) || !FrmpMarked(2, 3)) throw new McpException("setup: EA did not take the two roommates");
            try { h.Remove(gone); }  // EA's own way out: moved out or died, no dismissal
            finally { h.Add(gone); h.HouseholdSimsChanged -= m.HouseholdSimChanged; }
            bool stuck, real;
            sFrmpLine = FrmpMarks(out stuck, out real);
            if (!real) throw new McpException("control: the roommate who stayed lost his place or his mark");
            sFrmpBad = stuck;
        }

        static void FrmpMateUndo()
        {
            if (sFrmpIds == null) return;
            RoommateManager m = Household.RoommateManager;
            SimDescription stays = SimDescription.Find(sFrmpIds[2]), other = SimDescription.Find(sFrmpIds[3]), gone = SimDescription.Find(sFrmpIds[0]), first = SimDescription.Find(sFrmpIds[1]);
            if (stays != null && m.IsNPCRoommate(stays))
            {
                FrmpRemove rem = (FrmpRemove)Delegate.CreateDelegate(typeof(FrmpRemove), m, typeof(RoommateManager).GetMethod("RemoveRoommateInternal", kFrmpAll)); // bind-ok
                rem(stays);
                if (stays.Household != null) stays.Household.HouseholdSimsChanged -= m.HouseholdSimChanged;
            }
            if (stays != null && other != null) Relationship.Get(stays, other, true).Roommates = false;
            if (gone != null && first != null) Relationship.Get(gone, first, true).Roommates = false;
            sFrmpIds = null;
        }

        // ---- woohooresetend ---------------------------------------------------------------------------------------------------

        // Says only "this Sim lies in that tent", for the length of one agent step.
        class FrmpPosture : Posture
        {
            readonly IGameObject mIn;
            public FrmpPosture(IGameObject o) { mIn = o; }
            public override IGameObject Container { get { return mIn; } }
            public override string Name { get { return "agent test"; } }
            public override bool PerformIdleLogic { get { return false; } }
            protected override void PopulateInteractions() { }
            public override float Satisfaction(CommodityKind condition, IGameObject target) { return 0f; }
            public override InteractionInstance GetStandingTransition() { return null; }
            public override ScriptPosture GetSacsPostureParameter() { return default(ScriptPosture); }
            public override void Shoo(bool yield, List<Sim> shooedSims) { }
            public override Posture OnReset(IGameObject objectBeingReset) { return null; }
            public override bool AllowsReactionOverlay() { return false; }
            public override bool AllowsNormalSocials() { return false; }
            public override bool AllowsRouting() { return false; }
        }

        // By resource key, not by a search in the buy catalogue: the trailer is not sold there.
        static GameObject FrmpReal(Type t, uint id, uint group, Vector3 near)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(id, 0x319E4F1Du, group)) as GameObject;
            if (o == null || !t.IsInstanceOfType(o)) { if (o != null) o.Destroy(); throw new McpException("setup: the game makes no " + t.Name + " (pack missing?)"); }
            sFrmpMade.Add(o);
            FrspPlace(o, near, true);
            return o;
        }

        static void FrmpWooSetup()
        {
            foreach (Household h in FrmpFamilies())
            {
                sFrmpHome.Clear();
                foreach (SimDescription d in h.SimDescriptions) if (FrmpTeen(d) && d.YoungAdultOrAbove) sFrmpHome.Add(d.CreatedSim);
                if (sFrmpHome.Count < 2) continue;
                FrmpReal(typeof(Tent), 0x98972Au, 0x08000000u, h.LotHome.EntryPoint());  // World Adventures
                FrmpReal(typeof(ActorTrailer), 0x98A156u, 0x28000000u, h.LotHome.EntryPoint());  // Late Night
                return;
            }
            throw new McpException("setup: no NPC family with two adults");
        }

        // What EA lets passers-by react to, once a minute: the lot's own list.
        static bool FrmpLive(GameObject o)
        {
            object saved = typeof(Lot).GetField("mSavedData", kFrmpAll).GetValue(o.LotCurrent);
            foreach (ReactionBroadcaster b in (List<ReactionBroadcaster>)saved.GetType().GetField("mReactions", kFrmpAll).GetValue(saved))
                if (b != null && b.BroadcastingObject == o && !b.CheckEndCondition()) return true;
            return false;
        }

        static WooHoo FrmpOrder(Sim a, Sim b) { return (WooHoo)WooHoo.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true); }

        static void FrmpWoo()
        {
            Tent tent = null; ActorTrailer trailer = null;
            foreach (GameObject o in sFrmpMade) { if (o is Tent) tent = (Tent)o; if (o is ActorTrailer) trailer = (ActorTrailer)o; }
            Sim a = sFrmpHome[0], b = sFrmpHome[1];
            if (tent == null || trailer == null || tent.LotCurrent == null || trailer.LotCurrent == null || a.HasBeenDestroyed || b.HasBeenDestroyed) throw new McpException("setup: tent, trailer or test Sims are gone");
            if (FrmpLive(tent) || FrmpLive(trailer)) throw new McpException("setup: passers-by react already");
            FieldInfo posture = typeof(Sim).GetField("mPosture", kFrmpAll);
            object was = posture.GetValue(a);
            WooHoo act = FrmpOrder(a, b), waited = FrmpOrder(a, b);
            try
            {
                posture.SetValue(a, new FrmpPosture(tent));
                // the two lines of EA's act before the animation
                typeof(WooHoo).GetField("mJealousyAlarm", kFrmpAll).SetValue(act, AlarmManager.Global.AddAlarm(60f, TimeUnit.Minutes, delegate { }, "agent test", AlarmType.NeverPersisted, tent));
                tent.PreWooHooBehavior(a, b, act);
                if (!FrmpLive(tent)) throw new McpException("setup: the act did not start the reactions");
                // tentwoohooreset (docs/12356, another PR) goes by this mark and would end them first; without it only woohooresetend can act
                act.IsWooHooing = false;
                RockGemMetalBase.HandleNearbyWoohoo(a, RockGemMetalBase.HowMuchWooHoo.LessWoohoo);  // what EA's clean-up does with the mark
                waited.Cleanup();
                if (!FrmpLive(tent)) throw new McpException("control: an order that never began ended the reactions of another one");
                act.Cleanup();
            }
            finally { posture.SetValue(a, was); }
            Type t = typeof(ActorTrailer).GetNestedType("WooHoo", kFrmpAll);
            InteractionInstance inTrailer = ((InteractionDefinition)t.GetField("Singleton", kFrmpAll).GetValue(null)).CreateInstance(trailer, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ReactionBroadcasterParams p = (ReactionBroadcasterParams)typeof(ActorTrailer).GetField("kWooHooReactionBroadcastParams", kFrmpAll).GetValue(null);
            t.GetField("mWooHooReactionBroadcast", kFrmpAll).SetValue(inTrailer, new ReactionBroadcaster(trailer, p, delegate (Sim s, ReactionBroadcaster rb) { }));
            if (!FrmpLive(trailer)) throw new McpException("setup: the trailer's reactions did not start");
            inTrailer.Cleanup();
            bool one = FrmpLive(tent), two = FrmpLive(trailer);
            if (one != two) throw new McpException("setup: tent " + one + " and trailer " + two + " differ");
            sFrmpBad = one;
            sFrmpLine = "WooHoo broken off by a reset: passers-by still react to the empty tent " + one + ", to the empty trailer " + two;
        }

        static void FrmpUndo()
        {
            FrmpMateUndo();
            if (sFrmpKitten != null)
            {
                SimDescription sd = sFrmpKitten.SimDescription;
                if (sd != null && SpawnedSims().Remove(sd.SimDescriptionId))
                {
                    if (sd.Household != null) sd.Household.Remove(sd);
                    sd.Dispose(true, false, true);
                }
            }
            foreach (Sims3.Gameplay.Function lent in sFrmpTraited) lent();
            FrspBack();
            TstgBack();
            foreach (GameObject o in sFrmpMade)
            {
                if (o == null || o.HasBeenDestroyed) continue;
                FieldInfo f = o is Tent ? typeof(Tent).GetField("mWooHooBroadcaster", kFrmpAll) : null;
                ReactionBroadcaster b = f == null ? null : f.GetValue(o) as ReactionBroadcaster;
                if (b != null) { f.SetValue(o, null); b.Dispose(); }
                o.Destroy();  // EA drops the trailer's from the lot's list when the object is gone
            }
            sFrmpMade.Clear(); sFrmpHome.Clear(); sFrmpTraited.Clear();
            sFrmpKitten = sFrmpStranger = null;
            sFrmpSet = false; sFrmpBase = null; sFrmpLine = null;
        }
    }
}
