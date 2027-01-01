using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of PortalMoves.cs (docs/12722), in an ordinary town, no time of day. "make" puts two women of our own beside the selected Sim, "force" does everything in one step and puts it
    // back, "clean" takes Sims and things away. A step asked again before the next "make" gives the same answer. Test game only, never saved.
    //   portalmoves     EA's two steps of a load, TimePortal.PostWorldInit and GameStates.SetupPostMoveData. Forced: the statics say "has come" and "moved here"; the step of the move itself is
    //                   asked directly, because EA's would change the season. Portals already in this town are left out of the count. No portal lands: the alarm is taken away again.
    //   portfoliokept   a woman with a real Stylist career and a portfolio. What Sim.Dispose calls on the career, the pocket emptied and filled again, then EA's step of a load and EA's return of
    //                   the parents. Forced: that step gets a neighbour's household and nobody to bring.
    //   robotbirthday   EA's AgeUp.Execute for a woman in robot form, and for one in another transformation.
    //   waxhair         EA's own werewolf outfit, then EA's question for Get Waxed.
    //   dollfuture      EA's ExportContent and ImportContent of a doll. Forced: its friend has a number nobody in this town has, as after the trip. Once more for a
    //                   child who is still a toddler when the doll is unpacked and grows up before live mode begins.
    public static partial class Fixes
    {
        delegate string PtmForceFn(Sim me);
        delegate bool PtmOut(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w);
        delegate void PtmVoid();

        static readonly List<Sim> sPtmSims = new List<Sim>();
        static readonly List<SimDescription> sPtmPeople = new List<SimDescription>();
        static readonly List<GameObject> sPtmThings = new List<GameObject>();
        static readonly Dictionary<string, string> sPtmSaid = new Dictionary<string, string>();

        static object PtmCheck(string sw, string what, int slot, int women, PtmForceFn force)
        {
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", said;
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { line += "taken away, failed " + PtmClean(); sPtmSaid.Clear(); }
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "make") { PtmClean(); sPtmSaid.Clear(); line += "test Sims ready " + (PtmWoman(me) && PtmWoman(me)); }
                else if (sPtmSaid.TryGetValue(sw + on, out said)) line = said;
                else if (women > 0 && (sPtmSims.Count < women || sPtmSims[0].HasBeenDestroyed || sPtmSims[women - 1].HasBeenDestroyed)) line += "no test Sims; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    try { line += force(me); }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                    sPtmSaid[sw + on] = line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static SimDescription PtmPerson(CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            sPtmPeople.Add(d);
            return d;
        }

        static bool PtmWoman(Sim near)
        {
            SimDescription d = PtmPerson(CASAgeGenderFlags.Adult);
            Sim s = d == null ? null : d.Instantiate(near.Position);
            if (s == null) return false;
            sPtmSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            Vector3 pos, fwd;
            if (GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near.Position), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return true;
        }

        static T PtmThing<T>(IGameObject o) where T : GameObject
        {
            if (o is GameObject) sPtmThings.Add((GameObject)o);
            return o as T;
        }

        static int PtmClean()
        {
            int bad = 0;
            sPtmIgnore = null;
            foreach (GameObject o in sPtmThings)
                try { if (o != null && !o.HasBeenDestroyed) { if (o.ItemComp != null && o.ItemComp.InventoryParent != null) o.ItemComp.InventoryParent.RemoveByForce(o); o.Destroy(); } }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sPtmThings.Clear();
            foreach (SimDescription d in sPtmPeople)
                try
                {
                    if (d == null) continue;
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                    ulong id = d.SimDescriptionId;
                    d.Dispose();
                    MiniSimDescription.RemoveMSD(id);
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sPtmPeople.Clear();
            sPtmSims.Clear();
            return bad;
        }

        // ---- portalmoves -------------------------------------------------------------------------------------------------

        // Is the arrival set up after a load (EA's two steps) or a move? prior = time played in the towns before.
        static bool PtmTry(FieldInfo alarm, bool moved, long prior)
        {
            sPtmDone.SetValue(null, true);
            alarm.SetValue(null, AlarmHandle.kInvalidHandle);
            if (prior >= 0) sPtmPrior.SetValue(null, prior);
            sPtmLooked = false;
            TimePortal.PostWorldInit();
            if (moved) PtmLive(true); else GameStates.SetupPostMoveData();
            AlarmHandle h = (AlarmHandle)alarm.GetValue(null);
            bool armed = h != AlarmHandle.kInvalidHandle && !TimePortal.IntroCompleted;
            if (h != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(h);
            return armed;
        }

        static string PtmForce(Sim me)
        {
            FieldInfo alarm = typeof(TimePortal).GetField("sRepeatUntilSpawnedAlarm", kPtmStat);
            Sim grown = null;
            foreach (Sim s in me.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.TeenOrAbove && s.Inventory != null) { grown = s; break; }
            bool ready = GameUtils.IsInstalled(ProductVersion.EP11) && !GameUtils.IsAnyTravelBasedWorld() && me.Household.LotHome != null;
            if (!ready || alarm == null || sPtmDone == null || sPtmMoving == null || sPtmPrior == null || sPtmMoving.GetValue(null) != null || grown == null || me.Household.SharedFamilyInventory == null)
                return "Into the Future, a town and a home " + ready + ", grown Sim " + (grown != null) + ", chest " + (me.Household.SharedFamilyInventory != null) + ", or a move runs; verdict: SETUP";
            object done = sPtmDone.GetValue(null), prior = sPtmPrior.GetValue(null), was = alarm.GetValue(null);
            bool looked = sPtmLooked;
            long days = SimClock.ConvertToTicks(3f, TimeUnit.Days);
            Inventory chest = me.Household.SharedFamilyInventory.Inventory, pocket = grown.Inventory;
            sPtmIgnore = new List<TimePortal>(Sims3.Gameplay.Queries.GetObjects<TimePortal>());
            foreach (Sim s in LotManager.Actors) if (s != null && s.Inventory != null) sPtmIgnore.AddRange(s.Inventory.FindAll<TimePortal>(false));
            foreach (Household h in Household.sHouseholdList) if (h != null && h.SharedFamilyInventory != null) sPtmIgnore.AddRange(h.SharedFamilyInventory.Inventory.FindAll<TimePortal>(false));
            try
            {
                if (PtmAny()) return "a portal is left over; verdict: SETUP";
                bool move = PtmTry(alarm, true, days), load = PtmTry(alarm, false, days), again = PtmTry(alarm, false, -1), stayed = PtmTry(alarm, false, 0);
                TimePortal p = PtmThing<TimePortal>(GlobalFunctions.CreateObjectOutOfWorld("portal", ProductVersion.EP11));
                if (p == null || !chest.TryToAdd(p)) return "a portal " + (p != null) + " goes into the chest False; verdict: SETUP";
                bool packed = PtmTry(alarm, true, days);
                chest.RemoveByForce(p);
                if (!pocket.TryToAdd(p)) return "the portal goes into a pocket False; verdict: SETUP";
                bool carried = PtmTry(alarm, true, days);
                pocket.RemoveByForce(p);
                // A parent on the free vacation has it: the game's store for those pockets.
                PairedListDictionary<ulong, List<InventoryItem>> store = ParentsLeavingTownSituation.sAdultsInventories;
                List<InventoryItem> kept = new List<InventoryItem>(new InventoryItem[] { new InventoryItem(p, 0u) });
                bool stored = PtmStored(kept) && !PtmStored(null), away;  // asked alone: the query for the world may find such a portal too
                try
                {
                    ParentsLeavingTownSituation.sAdultsInventories = new PairedListDictionary<ulong, List<InventoryItem>>();
                    ParentsLeavingTownSituation.sAdultsInventories.Add(1uL, null);  // one who has not left yet
                    ParentsLeavingTownSituation.sAdultsInventories.Add(2uL, kept);
                    away = PtmTry(alarm, true, days);
                }
                finally { ParentsLeavingTownSituation.sAdultsInventories = store; }
                p.Destroy();
                return "arrival set up: after a move " + move + ", after a load in the new town " + load + ", after a second load " + again + ", for a family that never moved " + stayed + ", with the portal in the chest " + packed + ", in a pocket " + carried + ", with a parent on vacation " + away + ", the store for vacations is read " + stored
                    + "; verdict: " + (again || stayed || packed || carried || away || !stored ? "WRONG" : !move && !load ? "BROKEN" : move && load ? "FIXED" : "WRONG");
            }
            finally
            {
                sPtmIgnore = null;
                sPtmDone.SetValue(null, done);
                sPtmPrior.SetValue(null, prior);
                alarm.SetValue(null, was);
                sPtmLooked = looked;
            }
        }

        public static object PortalMovesCheck(string what) { return PtmCheck("portalmoves", what, kPtm, 0, PtmForce); }

        // ---- portfoliokept -----------------------------------------------------------------------------------------------

        static bool PfkLinked(PortfolioActiveCareer job, PortfolioDigital item) { return ReferenceEquals(job.Portfolio, item) && ReferenceEquals(item.PortfolioCareer, job); }

        // The Sim goes and comes back: EA's own cut, and the pocket.
        static bool PfkAway(Sim her, PortfolioActiveCareer job, PortfolioDigital item)
        {
            job.OnDispose();
            her.Inventory.TryToRemove(item);
            return her.Inventory.TryToAddTemporary(item) && job.Portfolio == null && item.PortfolioCareer == null;
        }

        static string PfkForce(Sim me)
        {
            Sim her = sPtmSims[0];
            CareerManager m = her.CareerManager;
            Occupation fixedJob = CareerManager.GetStaticOccupation(OccupationNames.Stylist);
            PortfolioStylist item = PtmThing<PortfolioStylist>(GlobalFunctions.CreateObjectOutOfWorld("portfolioDigitalStylist", ProductVersion.EP2));
            FieldInfo field = typeof(CareerManager).GetField("mJob", kInstAll), parent = sPfkBack == null ? null : sPfkBack.BaseType.GetField("Parent", kInstAll), home = typeof(ParentsLeavingTownSituation).GetField("mHouseholdId", kInstAll),
                over = typeof(Situation).GetField("mbSituationExited", kInstAll);
            Household other = null;
            foreach (Household h in Household.sHouseholdList) if (h != me.Household && h.LotHome != null && h.LotHome.LotId != 0 && !h.IsActive) { other = h; break; }
            if (m == null || fixedJob == null || item == null || field == null || parent == null || home == null || over == null || other == null || ParentsLeavingTownSituation.sAdultsInventories != null)
                return "career " + (fixedJob != null) + " (Ambitions), portfolio " + (item != null) + ", fields " + (field != null && parent != null && home != null && over != null) + ", neighbours " + (other != null) + ", no vacation now " + (ParentsLeavingTownSituation.sAdultsInventories == null) + "; verdict: SETUP";
            object was = field.GetValue(m);
            bool looked = sPfkLooked;
            try
            {
                PortfolioActiveCareer job = (PortfolioActiveCareer)fixedJob.Clone();
                job.OwnerDescription = her.SimDescription;
                field.SetValue(m, job);
                if (!her.Inventory.TryToAddTemporary(item)) return "the portfolio goes into the pocket False; verdict: SETUP";
                job.Portfolio = item;
                item.PortfolioCareer = job;
                if (!PfkAway(her, job, item)) return "cut by the game False; verdict: SETUP";
                sPfkLooked = false;
                GameStates.SetupPostMoveData();  // EA's step of a load; no move is on
                bool load = PfkLinked(job, item);
                if (!PfkAway(her, job, item)) return "cut by the game the second time False; verdict: SETUP";
                object s = FormatterServices.GetUninitializedObject(typeof(ParentsLeavingTownSituation)), back = FormatterServices.GetUninitializedObject(sPfkBack);
                home.SetValue(s, other.HouseholdId);
                parent.SetValue(back, s);
                over.SetValue(s, true);  // no real situation: nobody may end it (vacreturnskip would, as nobody is brought back)
                GC.SuppressFinalize(s);
                GC.SuppressFinalize(back);
                ParentsLeavingTownSituation.sAdultsInventories = new PairedListDictionary<ulong, List<InventoryItem>>();
                try { ((PtmVoid)Bind(typeof(PtmVoid), back, sPfkBack.GetMethod("BringAdultsBackToWorld", kInstAll)))(); }
                finally { ParentsLeavingTownSituation.sAdultsInventories = null; }
                bool trip = PfkLinked(job, item);
                job.OnDispose();
                return "cut by the game True; linked again after a load " + load + ", after the vacation " + trip + "; verdict: " + (!load && !trip ? "BROKEN" : load && trip ? "FIXED" : "WRONG");
            }
            finally { field.SetValue(m, was); sPfkLooked = looked; }
        }

        public static object PortfolioKeptCheck(string what) { return PtmCheck("portfoliokept", what, kPfk, 1, PfkForce); }

        // ---- robotbirthday -----------------------------------------------------------------------------------------------

        static string RbdForce(Sim me)
        {
            Sim her = sPtmSims[0], clown = sPtmSims[1];
            her.InteractionQueue.CancelAllInteractions();
            clown.InteractionQueue.CancelAllInteractions();
            bool robot = her.BuffManager.AddTransformationElement(BuffNames.RobotForm, Origin.FromUnknown) && her.BuffManager.HasElement(BuffNames.RobotForm) && her.BuffManager.HasTransformBuff();
            foreach (BuffNames b in new BuffNames[] { BuffNames.TragicClown, BuffNames.PermaZombie })
                if (!clown.BuffManager.HasTransformBuff()) clown.BuffManager.AddTransformationElement(b, Origin.FromUnknown);
            bool other = clown.BuffManager.HasTransformBuff();
            if (!robot || !other) return "robot form (Into the Future) " + robot + ", another transformation " + other + "; verdict: SETUP";
            AgeUp.Execute(her.SimDescription, false, true, null);
            AgeUp.Execute(clown.SimDescription, false, true, null);
            bool queued = her.InteractionQueue.HasInteractionOfType(AgeUp.Singleton), form = her.BuffManager.HasElement(BuffNames.RobotForm);
            bool clownQueued = clown.InteractionQueue.HasInteractionOfType(AgeUp.Singleton), still = clown.BuffManager.HasTransformBuff();
            PtmClean();  // before the birthday begins
            return "birthday due in robot form: birthday ordered " + queued + ", robot form " + form + "; in another transformation: birthday ordered " + clownQueued + ", transformation " + still
                + "; verdict: " + (clownQueued || !still ? "WRONG" : !queued && form ? "BROKEN" : queued && !form ? "FIXED" : "WRONG");
        }

        public static object RobotBirthdayCheck(string what) { return PtmCheck("robotbirthday", what, kRbd, 2, RbdForce); }

        // ---- waxhair -----------------------------------------------------------------------------------------------------

        static string WxhForce(Sim me)
        {
            Sim her = sPtmSims[0];
            bool before = OutfitUtils.HasBodyHair(her);
            her.OccultManager.AddOccultType(OccultTypes.Werewolf, true, false, false);
            bool wolf = her.OccultManager.HasOccultType(OccultTypes.Werewolf);
            int parts = WxhParts(her, false), own = WxhParts(her, true);
            if (before || !wolf || parts == 0 || own != 0) return "hair before " + before + ", werewolf (Supernatural) " + wolf + ", hair parts in the wolf outfit " + parts + ", in her own " + own + "; verdict: SETUP";
            bool offered = OutfitUtils.HasBodyHair(her);
            // Real body hair goes on counting: whoever in town has some.
            int hairy = 0, wrong = 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.Outfits != null && WxhParts(s, true) > 0) { hairy++; if (!OutfitUtils.HasBodyHair(s)) wrong++; }
            return "Sims with real hair in town " + hairy + "; a werewolf without body hair of her own counts as hairy " + offered + "; Sims with real hair refused " + wrong
                + "; verdict: " + (wrong > 0 ? "WRONG" : offered ? "BROKEN" : "FIXED");
        }

        public static object WaxHairCheck(string what) { return PtmCheck("waxhair", what, kWxh, 1, WxhForce); }

        // ---- dollfuture --------------------------------------------------------------------------------------------------

        static ImaginaryDoll DfuDoll() { return PtmThing<ImaginaryDoll>(GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4)); }

        // EA packs one doll and unpacks it into another.
        static void DfuTrip(ImaginaryDoll from, ImaginaryDoll to)
        {
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            ids.AddId(from.ObjectId);
            BinaryWriter file = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            PropertyStreamReader r = new PropertyStreamReader();
            try
            {
                w.Open(file);
                from.ExportContent(keys, ids, w);
                w.Close();
                file.BaseStream.Position = 0L;
                r.Open(new BinaryReader(file.BaseStream));
                ids.RemapId(from.ObjectId, to.ObjectId);
                to.ImportContent(keys, ids, r);
            }
            finally { w.Close(); r.Close(); }
        }

        static string DfuForce(Sim me)
        {
            SimDescription child = PtmPerson(CASAgeGenderFlags.Child), child2 = PtmPerson(CASAgeGenderFlags.Child), small = PtmPerson(CASAgeGenderFlags.Toddler);
            ImaginaryDoll a = DfuDoll(), b = DfuDoll(), c = DfuDoll(), d = DfuDoll(), e = DfuDoll(), f = DfuDoll();
            FieldInfo bond = typeof(ImaginaryDoll).GetField("mRelationship", kInstAll);
            if (child == null || child2 == null || small == null || a == null || b == null || c == null || d == null || e == null || f == null || bond == null || sDfuState == null || sDfuFriend == null || sDfuMake == null || GameUtils.IsAnyTravelBasedWorld() || GameStates.IsTravelling)
                return "children " + (child != null && child2 != null && small != null) + ", dolls (Generations) " + (a != null && d != null && f != null) + ", at home " + !GameUtils.IsAnyTravelBasedWorld() + "; verdict: SETUP";
            a.SetOwner(child);
            bond.SetValue(a, 50f);
            sDfuFriend.SetValue(a, 1uL);  // nobody of this town
            sDfuState.SetValue(a, Enum.Parse(sDfuState.FieldType, "Live"));
            c.SetOwner(child2);
            SimDescription friend = ((DfuMakeFn)Bind(typeof(DfuMakeFn), c, sDfuMake))();  // one who lives here
            sPtmPeople.Add(friend);
            sDfuState.SetValue(c, Enum.Parse(sDfuState.FieldType, "Live"));
            if (friend == null || SimDescription.Find(1uL) != null || SimDescription.Find(child.SimDescriptionId) != child) return "friend " + (friend != null) + ", child found by number " + (SimDescription.Find(child.SimDescriptionId) == child) + "; verdict: SETUP";
            DfuTrip(a, b);
            DfuTrip(c, d);
            // The doll comes home in a parent's pocket, before the child has its new age.
            e.SetOwner(small);
            bond.SetValue(e, 50f);
            sDfuFriend.SetValue(e, 1uL);
            sDfuState.SetValue(e, Enum.Parse(sDfuState.FieldType, "Live"));
            bool young = small.Toddler;
            DfuTrip(e, f);
            bool waits = f.GetOwnerSimDescriptionId() == small.SimDescriptionId && f.GetLiveFormSimDescription() == null;
            small.Age = CASAgeGenderFlags.Child;
            GameStates.SetupPostMoveData();  // EA's step when live mode begins; no move is on
            SimDescription late = f.GetLiveFormSimDescription();
            if (late != null) sPtmPeople.Add(late);
            bool grown = late != null && late.Child && late.IsImaginaryFriend && f.GetOwnerSimDescriptionId() == small.SimDescriptionId && (float)bond.GetValue(f) == 50f;
            if (!young || !small.Child) return "a toddler " + young + " who grows up " + small.Child + "; verdict: SETUP";
            SimDescription made = b.GetLiveFormSimDescription();
            if (made != null) sPtmPeople.Add(made);
            bool mine = b.GetOwnerSimDescriptionId() == child.SimDescriptionId, kept = (float)bond.GetValue(b) == 50f;
            bool there = made != null && made != friend && made.IsImaginaryFriend && made.Age == child.Age;
            bool same = d.GetOwnerSimDescriptionId() == child2.SimDescriptionId && d.GetLiveFormSimDescription() == friend;
            return "friend from the future: the doll still belongs to the child " + mine + ", bond kept " + kept + ", friend exists here " + there + "; for one who grew up there: waits for the new age " + waits + ", then a friend of that age " + grown + "; a friend who lives here stays the same " + same
                + "; verdict: " + (!same ? "WRONG" : !mine && !kept && !there && !waits && !grown ? "BROKEN" : mine && kept && there && waits && grown ? "FIXED" : "WRONG");
        }

        public static object DollFutureCheck(string what) { return PtmCheck("dollfuture", what, kDfu, 0, DfuForce); }
    }
}
