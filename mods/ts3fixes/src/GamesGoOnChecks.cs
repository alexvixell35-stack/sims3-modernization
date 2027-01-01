using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of GamesGoOn.cs (docs/12723). Real: EA's own cancel, lists of guests, meditation and first step of a trip. Forced: who takes part, the
    // trip data (taken away in the same call) and the bills. Own Sims and objects only; "result", the last step
    // of an arm, takes them away, and so do "clean" (the harness calls it only after a failure) and the next "make". Test game only, never saved.
    public static partial class Fixes
    {
        delegate string GgnStep(string what);
        delegate void GgnTrip(Household h);

        static readonly List<Sim> sGgnSims = new List<Sim>();
        static DollHouse sGgnHouse;  // our own, on the home lot
        static readonly List<Bill> sGgnBills = new List<Bill>();
        static InteractionInstance sGgnOrder;
        static DateAndTime sGgnFirst, sGgnLast;  // when the game began to count, and the last time she was seen sitting before her cancel
        static bool sGgnSeen, sGgnStopped;
        static string sGgnText;

        static object GgnCheck(string sw, string what, int slot, GgnStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += GgnClean();
                else if (GgnHome() == null) line += "no selected Sim of a family with a home; verdict: SETUP";
                else
                {
                    if (what == "make") GgnClean();
                    if (what == "make" || slot == kGgnWed) for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            if (what == "result") DiagLine(sw + " result: " + GgnClean());
            return line;
        }

        static Lot GgnHome() { Sim a = Sim.ActiveActor; return a == null || a.Household == null ? null : a.Household.LotHome; }

        static string GgnClean()
        {
            int n = 0, bad = 0;
            foreach (Bill b in sGgnBills) try { if (!b.HasBeenDestroyed) { GgnTakeOut(b); b.DestroyBill(false); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sGgnSims)
                try { if (!s.HasBeenDestroyed) { sGgnMeds.Remove(s.SimDescription.SimDescriptionId); SimDescription d = s.SimDescription; s.Destroy(); if (d != null) d.Dispose(); n++; } }
                catch (ResetException) { throw; } catch (Exception) { bad++; }
            try { if (sGgnHouse != null && !sGgnHouse.HasBeenDestroyed) { sGgnHouse.Destroy(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sGgnBills.Clear();
            sGgnSims.Clear();
            sGgnHouse = null;
            sGgnOrder = null;
            sGgnText = null;
            sGgnSeen = sGgnStopped = false;
            return "taken away " + n + ", failed " + bad;
        }

        // A woman of our own by the mailbox of the home lot, who does nothing by herself.
        static Sim GgnSim()
        {
            Mailbox box = Mailbox.GetMailboxOnLot(GgnHome());
            Service service = PizzaDelivery.Instance;
            Sim s = service.CreateNpcSim(Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), box != null ? box.Position : Sim.ActiveActor.Position);
            if (s == null) return null;
            sGgnSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static InteractionInstance GgnAsk(Type t, IGameObject target, Sim a)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kGgnAll).GetValue(null);
            return d.CreateInstance(target, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // ---- dollhousequeued ------------------------------------------------------------------------------------------------------------------------

        static DollHouse GgnHouseOf(ResourceKey key)
        {
            GameObject g = null;
            try { g = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject; } catch (ResetException) { throw; } catch (Exception) { }
            DollHouse d = g as DollHouse;
            if (g != null && d == null) g.Destroy();
            return d;
        }

        // A dollhouse of our own, like one that stands in the town or else one from the catalogue, on a free spot of the home lot.
        static DollHouse GgnMakeHouse(out string why)
        {
            DollHouse d = null;
            foreach (DollHouse o in Sims3.Gameplay.Queries.GetObjects<DollHouse>()) if (!o.Smashed && (d = GgnHouseOf(o.GetResourceKey())) != null) break;
            if (d == null)
                foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
                {
                    BuildBuyProduct p = o as BuildBuyProduct;
                    if (p != null && ((p.ObjectInstanceName ?? "") + " " + (p.CatalogName ?? "")).ToLowerInvariant().IndexOf("doll", StringComparison.Ordinal) >= 0 && (d = GgnHouseOf(p.ProductResourceKey)) != null) break;
                }
            why = "none in the catalogue";
            if (d == null) return null;
            Lot home = GgnHome();
            Mailbox box = Mailbox.GetMailboxOnLot(home);
            List<Vector3> near = new List<Vector3>();
            if (box != null) near.Add(box.Position);
            if (Sim.ActiveActor.LotCurrent == home) near.Add(Sim.ActiveActor.Position);
            near.Add(home.GetCenterPosition());
            foreach (Vector3 at in near)
            {
                Vector3 pos = at, fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(d, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != home) continue;
                d.SetPosition(pos);
                d.SetForward(fwd);
                d.AddToWorld();
                why = "made";
                return d;
            }
            d.Destroy();
            why = "no free spot";
            return null;
        }

        static string GgnDollStep(string what)
        {
            if (what == "make")
            {
                string why;
                sGgnHouse = GgnMakeHouse(out why);
                for (int i = 0; i < 3; i++) GgnSim();
                // EA lets grown people play there only with this trait. The list of traits can be full.
                bool may = sGgnSims.Count == 3;
                if (may) { TraitManager tm = sGgnSims[2].TraitManager; tm.RemoveAllElements(); tm.AddElement(TraitNames.Childish); may = sGgnSims[2].HasTrait(TraitNames.Childish); }
                return "ready " + (sGgnHouse != null && may) + ", third one may play " + may + ", dollhouse on the home lot " + why + ", Sims " + sGgnSims.Count;
            }
            if (sGgnText != null) return sGgnText;
            DollHouse d = sGgnHouse;
            if (d == null || d.HasBeenDestroyed || d.ActorsUsingMe.Count > 0 || sGgnSims.Count != 3) return "not made, or somebody plays there; verdict: SETUP";
            List<Slot> places = (List<Slot>)typeof(DollHouse).GetField("mAvailablePlaySlots", kGgnAll).GetValue(d), were = new List<Slot>(places);
            Sim a = sGgnSims[0], b = sGgnSims[1], late = sGgnSims[2];
            InteractionInstance order = GgnAsk(sGgnPlay, d, late);
            bool queued = late.InteractionQueue.Add(order) && late.InteractionQueue.HasInteraction(order);  // while there is room
            d.AddToUseList(a);
            d.AddToUseList(b);
            d.StartSocialPlay();
            bool before = d.IsBeingSociallyPlayed, began = order.StandardEntryCalled;
            late.InteractionQueue.CancelInteraction(order.Id);  // EA's cancel
            bool gone = !late.InteractionQueue.HasInteraction(order), after = d.IsBeingSociallyPlayed;
            // A player whose order had begun: her end must end it in both arms.
            if (!after) d.StartSocialPlay();
            InteractionInstance own = GgnAsk(sGgnPlay, d, a);
            FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kGgnAll);
            state.SetValue(own, Enum.Parse(state.FieldType, "StandardEntry"));
            own.Cleanup();
            bool ended = !d.IsBeingSociallyPlayed;
            if (!ended) d.StopSocialPlay();
            d.RemoveFromUseList(a);
            d.RemoveFromUseList(b);
            places.Clear();
            places.AddRange(were);
            bool set = queued && before && !began && gone;
            return sGgnText = "third order waits " + queued + ", two play together " + before + ", her order began " + began + ", cancelled " + gone + ": the two still play together " + after
                + "; a player who stops ends it " + ended + "; verdict: " + (!set ? "SETUP" : !ended ? "WRONG" : after ? "FIXED" : "BROKEN");
        }

        // ---- weddingguests --------------------------------------------------------------------------------------------------------------------------
        // Six people without a home, in one call: the bride, her small child, her teenage child, a shop worker on her shift, a friend on the family's lot, and one
        // who is free. With Pets also a dog. The lists are asked for with EA's own two questions, as TryHaveWedding does.

        static SimDescription GgnTownie(Household h, CASAgeGenderFlags age)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            d.FirstName = "Guest";
            d.LastName = "Gamesgoon";
            h.Add(d);
            return d;
        }

        static string GgnWedStep(string what)
        {
            Household h = Household.Create();
            List<SimDescription> all = new List<SimDescription>();
            Sim there = null;
            try
            {
                h.Name = "Gamesgoon";
                SimDescription bride = GgnTownie(h, CASAgeGenderFlags.YoungAdult), small = GgnTownie(h, CASAgeGenderFlags.Child), teen = GgnTownie(h, CASAgeGenderFlags.Teen),
                    shop = GgnTownie(h, CASAgeGenderFlags.YoungAdult), friend = GgnTownie(h, CASAgeGenderFlags.YoungAdult), free = GgnTownie(h, CASAgeGenderFlags.YoungAdult), dog = null;
                all.AddRange(new SimDescription[] { bride, small, teen, shop, friend, free });
                if (GameUtils.IsInstalled(ProductVersion.EP5))
                {
                    dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                    if (dog != null) { h.Add(dog); all.Add(dog); }
                }
                bride.Genealogy.AddChild(small.Genealogy);
                bride.Genealogy.AddChild(teen.Genealogy);
                Role shift = (Role)Activator.CreateInstance(typeof(RoleSpecialMerchant), true);
                typeof(Role).GetField("mIsActive", kGgnAll).SetValue(shift, true);
                shop.AssignedRole = shift;
                Mailbox box = Mailbox.GetMailboxOnLot(GgnHome());
                there = friend.Instantiate(box != null ? box.Position : Sim.ActiveActor.Position);
                bool visits = there != null && there.LotCurrent == GgnHome();
                object kin = Activator.CreateInstance(sGgnKin, bride);
                // The questions carry EA's own object and method, as in TryHaveWedding.
                List<SimDescription> related = Household.AllTownieSimDescriptions((Predicate<SimDescription>)Bind(typeof(Predicate<SimDescription>), kin, sGgnKin.GetMethod("IsBloodRelated", kGgnAll)));
                List<SimDescription> grown = Household.AllTownieSimDescriptions((Predicate<SimDescription>)Bind(typeof(Predicate<SimDescription>), null, typeof(ResortManager).GetMethod("IsYoungAdultOrOlder", kGgnAll)));
                List<SimDescription> other = Household.AllTownieSimDescriptions(GgnAnybody);
                bool rest = other.Contains(shop) && other.Contains(small) && other.Contains(friend);
                bool right = related.Contains(teen) && grown.Contains(free) && grown.Contains(bride) && rest;
                int asked = (related.Contains(small) ? 1 : 0) + (grown.Contains(shop) ? 1 : 0) + (grown.Contains(friend) ? 1 : 0), dogs = dog != null && grown.Contains(dog) ? 1 : 0;
                bool set = visits && shop.HasActiveRole && bride.Genealogy.IsBloodRelated(small.Genealogy);
                return "friend on the family's lot " + visits + ", shop worker on her shift " + shop.HasActiveRole + ", child related " + bride.Genealogy.IsBloodRelated(small.Genealogy)
                    + "; asked as guests: child " + related.Contains(small) + ", shop worker " + grown.Contains(shop) + ", friend " + grown.Contains(friend) + ", dog " + (dog == null ? "none" : grown.Contains(dog).ToString())
                    + "; teenage child " + related.Contains(teen) + ", free one " + grown.Contains(free) + ", other lists whole " + rest
                    + "; verdict: " + (!set ? "SETUP" : !right ? "WRONG" : asked == 3 ? "BROKEN" : asked + dogs == 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                foreach (SimDescription d in all) d.AssignedRole = null;
                if (there != null) there.Destroy();
                foreach (SimDescription d in all) d.Dispose();  // the last one takes the household with it
            }
        }

        static bool GgnAnybody(SimDescription d) { return d != null; }

        // ---- meditatehours --------------------------------------------------------------------------------------------------------------------------

        static string GgnMedStep(string what)
        {
            if (what == "make")
            {
                Sim n = GgnSim();
                if (n == null) return "ready False, no Sim";
                MartialArts k = n.SkillManager.AddElement(SkillNames.MartialArts) as MartialArts;
                if (k == null) return "ready False, no martial arts skill";
                typeof(MartialArts).GetField("mbCanMeditate", kGgnAll).SetValue(k, true);
                sGgnHours.SetValue(k, 0f);
                sGgnOrder = GgnAsk(sGgnMedit, n, n);
                return "ready " + n.InteractionQueue.Add(sGgnOrder);
            }
            if (sGgnText != null) return sGgnText;
            if (sGgnSims.Count != 1 || sGgnOrder == null || sGgnSims[0].HasBeenDestroyed) return "not made, or the Sim is gone; verdict: SETUP";
            Sim s = sGgnSims[0];
            MartialArts m = s.SkillManager.GetSkill<MartialArts>(SkillNames.MartialArts);
            ulong id = s.SimDescription.SimDescriptionId;
            // The fix notes, in both arms, when the game begins to count. She is stopped after 20 minutes: "least" runs to that moment, "most" to the
            // look that finds the number. Twice "least" has to be more than "most", or a doubled number could not be told from a right one.
            bool sits = s.CurrentInteraction == sGgnOrder && sGgnMeds.ContainsKey(id);
            if (sits && !sGgnSeen) { sGgnSeen = true; sGgnFirst = sGgnMeds[id].At; }
            if (sits && !sGgnStopped) sGgnLast = SimClock.CurrentTime();
            float min = (float)sGgnHours.GetValue(m) * 60f, least = sGgnSeen ? SimClock.ElapsedTime(TimeUnit.Minutes, sGgnFirst, sGgnLast) : 0f, most = sGgnSeen ? SimClock.ElapsedTime(TimeUnit.Minutes, sGgnFirst) : 0f;
            if (min > 0f)
                return sGgnText = "meditated at least " + least.ToString("0") + " and at most " + most.ToString("0") + " minutes, counted " + min.ToString("0")
                    + "; verdict: " + (!sGgnStopped || most > 59f || least * 2f <= most + 2f ? "SETUP" : min > most + 1f ? "BROKEN" : min >= least - 1f ? "FIXED" : "WRONG");
            if (sits && !sGgnStopped && least >= 20f) { sGgnStopped = true; s.AddExitReason(ExitReason.UserCanceled); }
            return "still at it: order there " + s.InteractionQueue.HasInteraction(sGgnOrder) + ", sits " + sits + ", for " + least.ToString("0") + " minutes; verdict: SETUP";
        }

        // ---- billstrip ------------------------------------------------------------------------------------------------------------------------------

        static void GgnTakeOut(Bill b)
        {
            Household h = b.OriginatingHousehold;
            if (h == null) return;
            foreach (Sim s in h.Sims) if (s.Inventory != null && s.Inventory.Contains(b)) s.Inventory.TryToRemove(b);
            Mailbox box = Mailbox.GetMailboxOnLot(h.LotHome);
            if (box != null) box.TryRemoveBill(b);
        }

        // Hours until the bill grows a day older, 0 when its alarm is gone. An object keeps its alarm with the whole town or with its lot.
        static float GgnAlarm(Bill b)
        {
            AlarmHandle h = (AlarmHandle)typeof(Bill).GetField("mBillsAgeHandle", kGgnAll).GetValue(b);
            float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours);
            if (left <= 0f && b.LotCurrent != null && b.LotCurrent.AlarmManager != null) left = b.LotCurrent.AlarmManager.GetTimeLeft(h, TimeUnit.Hours);
            return Math.Max(left, 0f);
        }

        // The two Sims of the family who take part: the first travels, the second stays at home.
        static List<Sim> GgnFamily()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sim.ActiveActor.Household.Sims) if (s != null && !s.HasBeenDestroyed && s.Inventory != null && s.SimDescription.ChildOrAbove && l.Count < 2) l.Add(s);
            return l;
        }

        static string GgnBillStep(string what)
        {
            Household h = Sim.ActiveActor.Household;
            List<Sim> who = GgnFamily();
            Mailbox box = Mailbox.GetMailboxOnLot(h.LotHome);
            if (who.Count < 2 || box == null) return "ready False, Sims " + who.Count + ", mailbox " + (box != null) + "; verdict: SETUP";
            if (what == "make")
            {
                for (int i = 0; i < 2; i++)
                {
                    Bill b = GlobalFunctions.CreateObjectOutOfWorld("Bill") as Bill;
                    if (b == null) return "ready False, no bill";
                    b.Amount = (uint)(101 + i);
                    b.OriginatingHousehold = h;
                    b.SetAlarmOnNewBill();
                    sGgnBills.Add(b);
                }
                return "ready True";
            }
            if (sGgnText != null) return sGgnText;
            if (sGgnBills.Count != 2) return "not made; verdict: SETUP";
            FieldInfo trip = typeof(GameStates).GetField("sTravelData", kGgnAll);
            int urns = h.SharedFamilyInventory != null ? h.SharedFamilyInventory.Inventory.AmountIn<Urnstone>() : 0;
            foreach (Sim s in h.Sims) if (s.Inventory != null) urns += s.Inventory.AmountIn<Urnstone>();
            if (trip.GetValue(null) != null || urns > 0) return "on a trip " + (trip.GetValue(null) != null) + ", graves in pockets " + urns + "; verdict: SETUP";
            Bill goes = sGgnBills[0], stays = sGgnBills[1];
            bool set = who[0].Inventory.TryToAdd(goes) & who[1].Inventory.TryToAdd(stays);
            bool packed = goes.ExportContent(null, null, null);  // EA: a bill is not packed
            int owed = h.UnpaidBills, letters = box.Inventory.AmountIn<Bill>();
            float left = GgnAlarm(goes);
            object data = Activator.CreateInstance(trip.FieldType, true);
            List<ulong> ids = new List<ulong>();
            ids.Add(who[0].SimDescription.SimDescriptionId);
            trip.FieldType.GetField("mTravelerIds", kGgnAll).SetValue(data, ids);
            try
            {
                trip.SetValue(null, data);
                ((GgnTrip)Bind(typeof(GgnTrip), null, typeof(GameStates).GetMethod("LeavePetUrnstonesAtHome", kGgnAll)))(h);  // EA's first step of a trip, before it saves the town
            }
            finally { trip.SetValue(null, null); }
            bool posted = box.Inventory.Contains(goes), pocket = who[0].Inventory.Contains(goes), kept = who[1].Inventory.Contains(stays);
            bool same = left > 0f && Math.Abs(GgnAlarm(goes) - left) < 0.01f;
            int more = box.Inventory.AmountIn<Bill>() - letters;
            bool right = set && !packed && kept && same && h.UnpaidBills == owed;
            return sGgnText = "two bills in two pockets " + set + ", packed for the trip " + packed + "; left in the traveller's pocket " + pocket + ", in the mailbox " + posted + ", more there " + more + "; who stays keeps hers " + kept + ", its day alarm runs on " + same + ", bills still to come unchanged " + (h.UnpaidBills == owed)
                + "; verdict: " + (!set ? "SETUP" : !right ? "WRONG" : pocket && !posted && more == 0 ? "BROKEN" : posted && !pocket && more == 1 ? "FIXED" : "WRONG");
        }

        public static object DollhouseQueuedCheck(string what) { return GgnCheck("dollhousequeued", what, kGgnDoll, GgnDollStep); }
        public static object WeddingGuestsCheck(string what) { return GgnCheck("weddingguests", what, kGgnWed, GgnWedStep); }
        public static object MeditateHoursCheck(string what) { return GgnCheck("meditatehours", what, kGgnMed, GgnMedStep); }
        public static object BillsTripCheck(string what) { return GgnCheck("billstrip", what, kGgnBill, GgnBillStep); }
    }
}
