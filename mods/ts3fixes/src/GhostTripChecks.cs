using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of GhostTrip.cs (docs/12718). No trip and no load is made. Real: the game's Destroy of a body with its pocket, its turning, merge, restore and cure
    // of a vampire or mermaid, and its step before a trip. Forced: the travel data and the Sims. ghosthomecoming and foodbeforebite run in a task of their own
    // ("force" starts it, "look" says what came out), because they wait. Everything is put back at the end. Test game only.
    public static partial class Fixes
    {
        delegate string GtrWork(Sim me);
        delegate void GtrLeave(Household household);
        delegate void GtrRestore(bool yield);

        static string sGtrSaid;  // the answer of the task, without the head
        static readonly FieldInfo sGtrMoving = typeof(GameStates).GetField("sIsChangingWorlds", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void GtrStart(Sim me, GtrWork work)
        {
            sGtrSaid = null;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { sGtrSaid = work(me); }
                catch (ResetException) { sGtrSaid = "the task was reset; verdict: WRONG"; throw; }
                catch (Exception x) { sGtrSaid = "failed: " + x.GetType().Name + " " + x.Message + "; verdict: WRONG"; }
            }));
        }

        static object GtrCheck(string sw, string what, int slot, GtrWork work, bool task)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "look") line += sGtrSaid ?? "the task is not done; verdict: SETUP";
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (GameStates.IsTravelling || GameStates.HasTravelData) line += "a trip is going on; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    if (task) { GtrStart(me, work); line += "started True"; }
                    else line += work(me);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // A grown Sim with a body near this one.
        static SimDescription GtrMake(Household h, Sim near, string name)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = name;
            d.LastName = "Trip";
            h.Add(d);
            d.Instantiate(near.Position);
            return d;
        }

        static void GtrUnmake(SimDescription d)
        {
            if (d != null && d.IsValidDescription) d.Dispose(true, false, false);  // takes the body away too
        }

        // Travel data as in a trip with these travellers, in this state; the caller takes it away.
        // The list of travellers must be there: GameStates.IsIdTravelling reads it without a null test, also for other tasks.
        static object GtrTravelOn(string state, List<ulong> ids)
        {
            object data = Activator.CreateInstance(sGtrTravel.FieldType, true);
            sGtrTravel.FieldType.GetField("mTravelerIds", kInstAll).SetValue(data, ids);
            FieldInfo f = sGtrTravel.FieldType.GetField("mState", kInstAll);
            f.SetValue(data, Enum.Parse(f.FieldType, state));
            sGtrTravel.SetValue(null, data);
            sGtrMoving.SetValue(null, true);
            return data;
        }

        static void GtrTravelOff()
        {
            sGtrMoving.SetValue(null, false);
            sGtrTravel.SetValue(null, null);
        }

        // ---- ghosthomecoming ----

        // Makes this Sim a played ghost with the own gravestone in the pocket, as Urnstone.SimToPlayableGhost does (its TryToAdd destroys the stone of a Sim who is not played).
        static Urnstone GtrGhost(SimDescription d)
        {
            d.SetDeathStyle(SimDescription.DeathType.Drown, true);
            Urnstone u = Urnstone.CreateGrave(d, false, false);
            if (u == null) return null;
            u.GhostSetup(d.CreatedSim, true);
            d.CreatedSim.Inventory.TryToAddTemporary(u);
            return u;
        }

        static bool GtrReady(SimDescription d, Urnstone u)
        {
            return u != null && u.DeadSimsDescription == d && d.CreatedSim != null && d.CreatedSim.Inventory.Contains(u) && d.IsPlayableGhost && d.CareerManager != null && d.Household != null;
        }

        static string GtrGhostForce(Sim me)
        {
            Household h = Household.Create();
            SimDescription comes = null, gone = null;
            try
            {
                comes = GtrMake(h, me, "Comes");
                gone = GtrMake(h, me, "Gone");
                Simulator.Sleep(1u);
                Urnstone a = GtrGhost(comes), b = GtrGhost(gone);
                Simulator.Sleep(1u);
                bool ra = GtrReady(comes, a), rb = GtrReady(gone, b);
                if (!ra || !rb) return "played ghosts with their own stone in the pocket: " + ra + ", " + rb + "; verdict: SETUP";
                ObjectGuid sa = a.ObjectId, sb = b.ObjectId;
                try
                {
                    List<ulong> ids = new List<ulong>();
                    ids.Add(comes.SimDescriptionId);
                    ids.Add(gone.SimDescriptionId);
                    object data = GtrTravelOn("EndVacation", ids);
                    List<GameStates.SimRefreshData> list = new List<GameStates.SimRefreshData>();
                    list.Add(new GameStates.SimRefreshData(comes, comes, 0, me.Position, false));
                    sGtrAged.SetValue(data, list);
                    // what ImportTravellingHousehold does with the old body of a Sim whose age differs
                    Sim x = comes.CreatedSim, y = gone.CreatedSim;
                    x.Destroy();
                    comes.CreatedSim = null;
                    y.Destroy();
                    gone.CreatedSim = null;
                    for (int i = 0; i < 20 && (Simulator.GetProxy(sa) != null || Simulator.GetProxy(sb) != null); i++) Simulator.Sleep(0u);
                }
                finally { GtrTravelOff(); }
                bool stones = Simulator.GetProxy(sa) == null && Simulator.GetProxy(sb) == null;
                bool valid = comes.IsValidDescription, house = comes.Household == h, job = comes.CareerManager != null, left = gone.IsValidDescription;
                return "both stones thrown away with the old bodies " + stones + "; the ghost who comes home: still a Sim " + valid + ", in the family " + house + ", with a career " + job
                    + "; the other ghost deleted " + !left + "; verdict: " + (!stones ? "SETUP" : left ? "WRONG" : valid && house && job ? "FIXED" : !valid && !house && !job ? "BROKEN" : "WRONG");
            }
            finally
            {
                GtrUnmake(comes);
                GtrUnmake(gone);
                if (Household.sHouseholdList.Contains(h)) h.Destroy();  // the game does it itself when the last member goes
            }
        }

        public static object GhostHomecomingCheck(string what) { return GtrCheck("ghosthomecoming", what, kGtrGhost, GtrGhostForce, true); }

        // ---- foodbeforebite ----

        const FavoriteFoodType kGtrOld = FavoriteFoodType.Pancakes, kGtrOwn = FavoriteFoodType.FrenchToast;

        // Comes home as this kind, with this food on record at home, and is cured there. Returns the favourite food after the cure.
        static FavoriteFoodType GtrCure(SimDescription home, SimDescription trip, OccultTypes kind, FavoriteFoodType record, ref bool back)
        {
            home.OccultManager.PreviousFavoriteFood = record;
            home.FavoriteFood = trip.FavoriteFood;  // SimDescription.CopyCoreFileds
            home.OccultManager.MergeOccults(trip.OccultManager);
            ((GtrRestore)Bind(typeof(GtrRestore), home.OccultManager, typeof(OccultManager).GetMethod("RestoreOccultsOneShot", kInstAll, null, new Type[] { typeof(bool) }, null)))(false);
            back &= home.OccultManager.GetOccultType(kind) != null;
            home.OccultManager.RemoveOccultType(kind);
            return home.FavoriteFood;
        }

        // One kind: after the cure / with a food on record at home / the record at home after a trip with a cure on it.
        static string GtrKind(SimDescription home, SimDescription trip, OccultTypes kind, FavoriteFoodType food, ref bool premise, ref int lost, ref int kept, ref bool rest)
        {
            home.OccultManager.PreviousFavoriteFood = trip.OccultManager.PreviousFavoriteFood = FavoriteFoodType.None;
            home.FavoriteFood = trip.FavoriteFood = kGtrOld;
            trip.OccultManager.AddOccultType(kind, false, false, false);
            bool turned = trip.OccultManager.HasOccultType(kind) && trip.FavoriteFood == food && trip.OccultManager.PreviousFavoriteFood == kGtrOld, back = true;
            if (!turned) { premise = false; return kind + " turned on the trip False (" + trip.FavoriteFood + ", before " + trip.OccultManager.PreviousFavoriteFood + ")"; }
            FavoriteFoodType after = GtrCure(home, trip, kind, FavoriteFoodType.None, ref back), own = GtrCure(home, trip, kind, kGtrOwn, ref back);
            trip.OccultManager.RemoveOccultType(kind);
            bool stale = !trip.OccultManager.HasOccultType(kind) && trip.OccultManager.PreviousFavoriteFood == kGtrOld;
            home.OccultManager.PreviousFavoriteFood = FavoriteFoodType.None;
            home.FavoriteFood = trip.FavoriteFood;
            home.OccultManager.MergeOccults(trip.OccultManager);
            FavoriteFoodType cured = home.OccultManager.PreviousFavoriteFood;
            if (!back || !stale) premise = false;
            if (after == food) lost++;
            if (after == kGtrOld) kept++;
            rest &= own == kGtrOwn && cured == FavoriteFoodType.None;
            return kind + " came back " + back + ", cured at home likes " + after + ", with a food on record " + own + ", cured on the trip " + stale + " record " + cured;
        }

        static string GtrFoodForce(Sim me)
        {
            SimDescription home = null, trip = null;
            try
            {
                home = GtrMake(Household.NpcHousehold, me, "Home");
                trip = GtrMake(Household.NpcHousehold, me, "Abroad");
                Simulator.Sleep(1u);
                if (home.CreatedSim == null || trip.CreatedSim == null) return "two Sims with bodies: False; verdict: SETUP";
                bool premise = true, rest = true;
                int kinds = 0, lost = 0, kept = 0;
                string s = "";
                if (GameUtils.IsInstalled(ProductVersion.EP3) || GameUtils.IsInstalled(ProductVersion.EP7)) { kinds++; s += GtrKind(home, trip, OccultTypes.Vampire, FavoriteFoodType.VampireFood, ref premise, ref lost, ref kept, ref rest); }
                if (GameUtils.IsInstalled(ProductVersion.EP10)) { kinds++; s += (s.Length == 0 ? "" : "; ") + GtrKind(home, trip, OccultTypes.Mermaid, FavoriteFoodType.Kelp, ref premise, ref lost, ref kept, ref rest); }
                return (kinds == 0 ? "no vampires or mermaids installed" : s) + "; verdict: " + (kinds == 0 || !premise ? "SETUP" : !rest ? "WRONG" : lost == kinds ? "BROKEN" : kept == kinds ? "FIXED" : "WRONG");
            }
            finally
            {
                GtrUnmake(home);
                GtrUnmake(trip);
            }
        }

        public static object FoodBeforeBiteCheck(string what) { return GtrCheck("foodbeforebite", what, kGtrFood, GtrFoodForce, true); }

        // ---- dollstays ----

        static ImaginaryDoll GtrDoll(Sim carrier, SimDescription owner, List<ImaginaryDoll> made)
        {
            ImaginaryDoll d = GlobalFunctions.CreateObjectOutOfWorld("ImaginaryFriendDoll", ProductVersion.EP4) as ImaginaryDoll;
            if (d == null) return null;
            made.Add(d);
            if (owner != null)
            {
                d.SetOwner(owner);
                typeof(ImaginaryDoll).GetField("mRelationship", kInstAll).SetValue(d, 30f);
            }
            return carrier.Inventory.TryToAdd(d) && carrier.Inventory.Contains(d) ? d : null;
        }

        // The game's step before a trip, with these travellers.
        static void GtrLeaveHome(Household h, params Sim[] who)
        {
            List<ulong> ids = new List<ulong>();
            foreach (Sim s in who) ids.Add(s.SimDescription.SimDescriptionId);
            try
            {
                GtrTravelOn("StartVacation", ids);
                ((GtrLeave)Bind(typeof(GtrLeave), null, typeof(GameStates).GetMethod("LeavePetUrnstonesAtHome", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)))(h);
            }
            finally { GtrTravelOff(); }
        }

        static string GtrDollForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "Generations is not installed; verdict: SETUP";
            Household h = me.Household;
            Sim owner = null;
            int stones = h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null ? 0 : h.SharedFamilyInventory.Inventory.FindAll<Urnstone>(false).Count;
            foreach (Sim s in h.Sims)
            {
                stones += s.Inventory.FindAll<Urnstone>(false).Count;
                if (s != me && (owner == null || (s.SimDescription.ChildOrBelow && !owner.SimDescription.ChildOrBelow))) owner = s;
            }
            if (owner == null || stones > 0) return "a second Sim in the family " + (owner != null) + ", gravestones in pockets " + stones + "; verdict: SETUP";
            List<ImaginaryDoll> made = new List<ImaginaryDoll>();
            try
            {
                ulong id = owner.SimDescription.SimDescriptionId;
                ImaginaryDoll doll = GtrDoll(me, owner.SimDescription, made), nobody = GtrDoll(me, null, made);
                if (doll == null || nobody == null || doll.GetOwnerSimDescriptionId() != id || nobody.GetOwnerSimDescriptionId() != 0)
                    return "two dolls in the pocket " + (doll != null && nobody != null) + ", one with an owner " + (doll != null && doll.GetOwnerSimDescriptionId() == id) + "; verdict: SETUP";
                GtrLeaveHome(h, me, owner);
                bool both = me.Inventory.Contains(doll);
                GtrLeaveHome(h, me);
                bool away = me.Inventory.Contains(doll), home = owner.Inventory.Contains(doll), free = me.Inventory.Contains(nobody);
                bool bond = doll.GetOwnerSimDescriptionId() == id && (float)typeof(ImaginaryDoll).GetField("mRelationship", kInstAll).GetValue(doll) == 30f;
                return "both travel: with the carrier " + both + "; the owner stays: doll goes on the trip " + away + ", with its owner " + home + ", bond as before " + bond + "; a doll without an owner goes on the trip " + free
                    + "; verdict: " + (!both || !free || !bond || away == home ? "WRONG" : away ? "BROKEN" : "FIXED");
            }
            finally { foreach (ImaginaryDoll d in made) d.Destroy(); }
        }

        public static object DollStaysCheck(string what) { return GtrCheck("dollstays", what, kGtrDoll, GtrDollForce, false); }
    }
}
