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
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Harness checks of TripGoesOn.cs (docs/12705). Test game only, never saved. No window opens and no trip ends, in either arm.
    //   tripgoeson      force: EA's DeathCheckForAbandonedChildren runs, in a made-up state "on a trip" that lasts for the call. The reaper has no Sim of his own here, so
    //                   EA's very last question before it ends the trip (FindClosestDeadSim: does another dead Sim wait?) stops with an error. The error with that method in
    //                   its trace = EA is about to end the trip. Two calls that must not get there show that nothing else gives it. The local family gets an empty house
    //                   for the call, so that the order of the social worker can be read; the order is taken back at once.
    //   djnotice        make: two townspeople, and a copy of the bought booth on the home lot. force: EA's AnimateSimsForRequest and WaitForLoop. The booth is "on" without its
    //                   animation, so EA's method stops with an error right after the notice and waits for nothing. Counted where EA asks for the notice.
    //   alienbabyquiet  force: EA's GetNewBorns with the game's windows shut, so a question answers itself with "no". A baby who goes to the aliens although there is
    //                   room at home = EA has asked; there is no other way to it.
    public static partial class Fixes
    {
        delegate void TgodpfCall(Sim sim);
        delegate void TgodpfVoid();
        static readonly List<SimDescription> sTgodpfMade = new List<SimDescription>();
        static readonly List<GameObject> sTgodpfThings = new List<GameObject>();

        static SimDescription TgodpfDesc(CASAgeGenderFlags age, CASAgeGenderFlags sex, Household h)
        {
            SimDescription d = Genetics.MakeSim(age, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = "Test";
            d.LastName = "Local";
            h.Add(d);
            sTgodpfMade.Add(d);
            return d;
        }

        static Sim TgodpfSim(CASAgeGenderFlags sex, Household h, Vector3 at)
        {
            SimDescription d = TgodpfDesc(CASAgeGenderFlags.YoungAdult, sex, h);
            Sim s = d == null ? null : d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string TgodpfClean()
        {
            int bad = 0;
            for (int i = sTgodpfMade.Count - 1; i >= 0; i--)  // children before their father
                try
                {
                    SimDescription d = sTgodpfMade[i];
                    if (d.Genealogy != null)
                    {
                        List<IGenealogy> kin = new List<IGenealogy>(d.Genealogy.IParents);
                        kin.AddRange(d.Genealogy.ISiblings);
                        foreach (IGenealogy g in kin) d.Genealogy.RemoveDirectRelation(g);
                    }
                    Sim s = d.CreatedSim;
                    if (d.Household == Household.NpcHousehold || d.Household == Household.AlienHousehold) d.Household.RemoveSimKeepHousehold(d);
                    else if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("tripgoeson clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            foreach (GameObject o in sTgodpfThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sTgodpfMade.Clear();
            sTgodpfThings.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        // ---- tripgoeson --------------------------------------------------------------------------------------------------

        // "True": EA reached its last question before the end of the trip. "False": it did not. Anything else is an error of another kind.
        static string TgodpfEnds(Sim dead)
        {
            GrimReaperSituation reaper = new GrimReaperSituation();
            TgodpfCall call = (TgodpfCall)Bind(typeof(TgodpfCall), reaper, typeof(GrimReaperSituation).GetMethod("DeathCheckForAbandonedChildren", kInstAll));
            try { call(dead); return "False"; }
            catch (ResetException) { throw; }
            catch (Exception e) { return e is NullReferenceException && (e.StackTrace ?? "").IndexOf("FindClosestDeadSim", StringComparison.Ordinal) >= 0 ? "True" : e.GetType().Name + " " + e.StackTrace; }
            finally
            {
                // the reaper without a Sim must not stay in the game's list
                Situation.sAllSituations.Remove(reaper);
                LoadSaveManager.ObjectGroupsPostLoad -= reaper.PostLoad;
                GC.SuppressFinalize(reaper);
            }
        }

        static Service TgodpfService()  // EA's class for him is internal
        {
            foreach (Service v in Services.AllServices) if (v != null && v.ServiceType == ServiceType.SocialWorkerChildProtection) return v;
            return null;
        }

        static bool TgodpfWorker(Service w, Lot lot)  // is he asked for? and takes the order back
        {
            bool asked = w.IsServiceRequested(lot);
            w.ClearServiceForLot(lot);
            return asked;
        }

        static string TgodpfForce()
        {
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            Household mine = Household.ActiveHousehold;
            FieldInfo trip = typeof(GameStates).GetField("sTravelData", st), style = typeof(SimDescription).GetField("mDeathStyle", kInstAll);
            if (trip == null || style == null) return "fields not found; verdict: SETUP";
            if (trip.GetValue(null) != null) return "a trip is going on; verdict: SETUP";
            Sim own = null;
            bool child = false;
            List<SimDescription> grown = new List<SimDescription>();
            foreach (SimDescription d in mine.AllSimDescriptions)
            {
                if (d.IsPet) continue;
                if (d.ChildOrBelow) child = true;
                else { grown.Add(d); if (own == null) own = d.CreatedSim; }
            }
            if (!child || own == null) return "family: child " + child + ", grown Sim in town " + (own != null) + "; verdict: SETUP";
            Lot house = null;
            foreach (Lot l in LotManager.AllLots)
                if (house == null && l != null && !l.IsWorldLot && l.IsResidentialLot && l.Household == null && (l.VirtualSlotHouseholds == null || l.VirtualSlotHouseholds.Count == 0)) house = l;
            Service worker = TgodpfService();
            if (house == null || worker == null || worker.IsServiceRequested(house))
                return "empty house " + (house != null) + ", social worker in this town " + (worker != null) + "; verdict: SETUP";
            Household h = Household.Create();
            h.Name = "Test Local";
            Sim dad = TgodpfSim(CASAgeGenderFlags.Male, h, own.Position);
            SimDescription kid = TgodpfDesc(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, h);
            if (dad == null || kid == null || dad.Household != h) return "no local family could be made; verdict: SETUP";
            object data = Activator.CreateInstance(trip.FieldType, true);
            FieldInfo state = trip.FieldType.GetField("mState", kInstAll);
            state.SetValue(data, Enum.Parse(state.FieldType, "OnVacation"));
            List<object> was = new List<object>();
            foreach (SimDescription d in grown) was.Add(style.GetValue(d));
            bool on, sent0, sent1, sent2;
            string alive, athome, local, played;
            try
            {
                house.MoveIn(h);
                if (h.LotHome != house) return "the test family got no home; verdict: SETUP";
                trip.SetValue(null, data);
                on = GameStates.IsOnVacation;
                alive = TgodpfEnds(dad);
                sent0 = TgodpfWorker(worker, house);
                style.SetValue(dad.SimDescription, SimDescription.DeathType.Burn);
                trip.SetValue(null, null);
                athome = TgodpfEnds(dad);
                sent1 = TgodpfWorker(worker, house);
                trip.SetValue(null, data);
                int[] c = PatchCounters();
                c[kTgodpf] = c[kTgodpf + 1] = c[kTgodpf + 2] = 0;
                local = TgodpfEnds(dad);  // no PetSavior, as when a pet has failed: nobody else orders the worker then
                sent2 = TgodpfWorker(worker, house);
                foreach (SimDescription d in grown) style.SetValue(d, SimDescription.DeathType.Burn);
                played = TgodpfEnds(own);
            }
            finally
            {
                trip.SetValue(null, null);
                for (int i = 0; i < grown.Count; i++) style.SetValue(grown[i], was[i]);
                style.SetValue(dad.SimDescription, SimDescription.DeathType.None);
                TgodpfWorker(worker, house);
                if (house.Household == h) house.MoveOut(h);
            }
            bool well = on && alive == "False" && athome == "False" && !sent0 && sent1 && played == "True";
            return "on a trip " + on + "; EA is about to end it: local parent still alive " + alive + ", no trip " + athome + ", local parent dead " + local + ", last grown Sim of the family dead " + played
                + "; social worker asked for: parent alive " + sent0 + ", no trip " + sent1 + ", on the trip " + sent2
                + "; verdict: " + (!well ? "WRONG" : local == "True" && !sent2 ? "BROKEN" : local == "False" && sent2 ? "FIXED" : "WRONG");
        }

        // ---- djnotice ----------------------------------------------------------------------------------------------------

        static DJTurntable DjnBooth(bool home)
        {
            foreach (DJTurntable t in Sims3.Gameplay.Queries.GetObjects<DJTurntable>())
            {
                if (t.HasBeenDestroyed || !t.InWorld || t.LotCurrent == null || t.DJOwnerSim != null || t.DJStateMachine != null) continue;
                if (home ? t.LotCurrent == Household.ActiveHouseholdLot : t.LotCurrent.IsCommunityLot) return t;
            }
            return null;
        }

        static string DjnMake()
        {
            DJTurntable club = DjnBooth(false);
            Lot home = Household.ActiveHouseholdLot;
            if (club == null || home == null) return "booth on a community lot " + (club != null) + ", home " + (home != null) + "; ready False";
            DJTurntable t = GlobalFunctions.CreateObjectOutOfWorld(club.GetResourceKey()) as DJTurntable;
            if (t == null) return "no second booth could be made; ready False";
            sTgodpfThings.Add(t);
            t.SetPosition(home.GetCenterPosition());  // Position is the corner
            t.AddToWorld();
            bool there = t.LotCurrent == home;
            Sim a = TgodpfSim(CASAgeGenderFlags.Female, Household.NpcHousehold, club.Position), b = TgodpfSim(CASAgeGenderFlags.Male, Household.NpcHousehold, club.Position);
            return "two townspeople " + (a != null && b != null) + ", second booth on the home lot " + there + "; ready " + (a != null && b != null && there);
        }

        // Notices that EA wants to show for one request. went: EA's method got past the place of the notice.
        static int DjnCount(Sim guest, Sim dj, DJTurntable t, bool thanks, ref string went)
        {
            bool on = t.TurnedOn, changed = t.ChangedGenre;
            Sim owner = t.DJOwnerSim;
            int asked = t.RequestedGenre;
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior);
            sDjnWatch = guest.ObjectId;
            sDjnShown = 0;
            try
            {
                t.DJOwnerSim = dj;
                if (thanks)
                {
                    DJTurntable.WaitForRequest w = (DJTurntable.WaitForRequest)DJTurntable.WaitForRequest.Singleton.CreateInstance(t, guest, p, true, true);
                    t.ChangedGenre = true;
                    t.RequestedGenre = t.CurrentGenre;
                    w.WaitForLoop(null, new InteractionInstance.LoopData());
                    went += !t.ChangedGenre ? " True" : " False";
                }
                else
                {
                    t.TurnedOn = true;  // and no state machine: EA stops right after the notice
                    DJTurntable.RequestMusic r = (DJTurntable.RequestMusic)DJTurntable.RequestMusic.Singleton.CreateInstance(t, guest, p, true, true);
                    sDjnGenre.SetValue(r, 1);
                    try { r.AnimateSimsForRequest(); went += " False"; }
                    catch (NullReferenceException) { went += (int)sDjnGenre.GetValue(r) == 1 ? " True" : " False"; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { went += " " + e.GetType().Name; DiagLine("djnotice check: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            finally
            {
                sDjnWatch = ObjectGuid.InvalidObjectGuid;
                t.TurnedOn = on;
                t.DJOwnerSim = owner;
                t.ChangedGenre = changed;
                t.RequestedGenre = asked;
            }
            return sDjnShown;
        }

        static string DjnForce(Sim me)
        {
            Sim a = sTgodpfMade.Count > 1 ? sTgodpfMade[0].CreatedSim : null, b = sTgodpfMade.Count > 1 ? sTgodpfMade[1].CreatedSim : null;
            DJTurntable club = DjnBooth(false), home = DjnBooth(true);
            int s1 = EpSwapCount(typeof(DjnAskHook)), s2 = EpSwapCount(typeof(DjnWaitHook)), s3 = EpSwapCount(typeof(DjnShowHook));
            if (a == null || b == null || club == null || home == null || a.IsSelectable || b.IsSelectable || s1 != 1 || s2 != 1 || s3 != 1)
                return "two townspeople " + (a != null && b != null) + ", booth on a community lot " + (club != null) + ", booth at home " + (home != null) + ", swaps (ask, wait, show) " + s1 + " " + s2 + " " + s3 + "; verdict: SETUP";
            string went = "";
            int played = DjnCount(me, b, club, false, ref went), party = DjnCount(a, b, home, false, ref went), ask, thanks;
            int[] c = PatchCounters();
            c[kDjn] = c[kDjn + 1] = c[kDjn + 2] = 0;
            ask = DjnCount(a, b, club, false, ref went);
            thanks = DjnCount(a, b, club, true, ref went);
            bool well = went == " True True True True" && played == 1 && party == 1;
            return "EA went past each notice" + went + "; notices: your Sim asks " + played + ", at your home " + party + "; between townspeople elsewhere: Hey DJ " + ask + ", Thanks DJ " + thanks
                + "; verdict: " + (!well ? "WRONG" : ask == 1 && thanks == 1 ? "BROKEN" : ask == 0 && thanks == 0 ? "FIXED" : "WRONG");
        }

        // ---- alienbabyquiet ----------------------------------------------------------------------------------------------

        static SimDescription AbqdpfBorn(Sim dad)
        {
            AlienUtils.MaleHaveBabyHome b = (AlienUtils.MaleHaveBabyHome)AlienUtils.MaleHaveBabyHome.MaleHaveBabyHomeSingleton.CreateInstance(dad.LotCurrent, dad, new InteractionPriority(InteractionPriorityLevel.Pregnancy), false, false);
            bool windows = ModalDialog.EnableModalDialogs;
            try
            {
                ModalDialog.EnableModalDialogs = false;
                ((TgodpfVoid)Bind(typeof(TgodpfVoid), b, typeof(AlienUtils.MaleHaveBabyHome).GetMethod("GetNewBorns", kInstAll)))();
            }
            finally
            {
                ModalDialog.EnableModalDialogs = windows;
                Sims3.Gameplay.Gameflow.Singleton.EnableSave(b);
                if (b.mNewborns != null) foreach (Sim s in b.mNewborns) sTgodpfMade.Add(s.SimDescription);
            }
            return b.mNewborns.Count == 1 ? b.mNewborns[0].SimDescription : null;
        }

        static string AbqdpfForce(Sim me)
        {
            if (Household.AlienHousehold == null) return "no alien household (Seasons); verdict: SETUP";
            Sim man = null;
            int people, pets;
            foreach (Sim s in me.Household.Sims) if (man == null && s.IsMale && s.SimDescription.YoungAdultOrAbove) man = s;
            me.Household.GetNumberOfSimsAndPets(true, out people, out pets);
            if (man == null || people >= 8) return "man in the family " + (man != null) + ", people " + people + "; verdict: SETUP";
            Household h = Household.Create();
            h.Name = "Test Local";
            Sim dad = TgodpfSim(CASAgeGenderFlags.Male, h, me.Position);
            if (dad == null || dad.Household != h || dad.IsSelectable) return "no father could be made; verdict: SETUP";
            SimDescription played = AbqdpfBorn(man), mate;
            bool never = man.SimDescription.IsNeverSelectable;
            try
            {
                man.SimDescription.IsNeverSelectable = true;  // what makes an NPC roommate of the family (RoommateManager.AddRoommate)
                if (man.IsSelectable) return "the roommate could not be made; verdict: SETUP";
                mate = AbqdpfBorn(man);
            }
            finally { man.SimDescription.IsNeverSelectable = never; }
            int[] c = PatchCounters();
            c[kAbqdpf] = c[kAbqdpf + 1] = c[kAbqdpf + 2] = 0;
            SimDescription baby = AbqdpfBorn(dad);
            int would = c[kAbqdpf], done = c[kAbqdpf + 1];
            h.GetNumberOfSimsAndPets(true, out people, out pets);
            for (; people < 8; people++)
            {
                SimDescription d = Genetics.MakeAlien(CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), 1f, false);
                h.Add(d);
                sTgodpfMade.Add(d);
            }
            SimDescription late = AbqdpfBorn(dad);
            c[kAbqdpf] = would;  // the line of the counters is about the first birth
            c[kAbqdpf + 1] = done;
            if (played == null || mate == null || baby == null || late == null) return "births " + (played != null) + " " + (mate != null) + " " + (baby != null) + " " + (late != null) + "; verdict: WRONG";
            bool asked = baby.Household == Household.AlienHousehold, home = baby.Household == h, full = late.Household == Household.AlienHousehold, mine = played.Household == Household.AlienHousehold, room = mate.Household == Household.AlienHousehold;
            bool named = !string.IsNullOrEmpty(baby.FirstName) && baby.LastName == dad.LastName;
            return "your own Sim has the baby: asked " + mine + "; a roommate of your family: asked " + room + "; a father you do not play, with room at home: asked " + asked + ", baby stays with him " + home + ", has a name " + named
                + "; with 8 at home: baby goes to the aliens " + full + "; verdict: " + (!mine || !room || !full || !named ? "WRONG" : asked ? "BROKEN" : home ? "FIXED" : "WRONG");
        }

        // ---- the commands ------------------------------------------------------------------------------------------------

        static object TgodpfCheck(string sw, string what, int slot)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += TgodpfClean();
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "make") line += DjnMake();
                else if (what != "force") line += "unknown word";
                else if (slot == kDjn) line += DjnForce(me);
                else
                    try { line += slot == kTgodpf ? TgodpfForce() : AbqdpfForce(me); }
                    finally { string s = TgodpfClean(); if (!s.EndsWith("failed 0", StringComparison.Ordinal)) line += s + "; "; }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object TripgoesonCheck(string what) { return TgodpfCheck("tripgoeson", what, kTgodpf); }
        public static object DjnoticeCheck(string what) { return TgodpfCheck("djnotice", what, kDjn); }
        public static object AlienbabyquietCheck(string what) { return TgodpfCheck("alienbabyquiet", what, kAbqdpf); }
    }
}
