using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // Harness check of CalmNight.cs (docs/12759). Each makes its own Sims on the home lot ("make"), runs the game's own code ("force") and takes everything away ("clean"). Every step runs in
    // a task of its own: ask the same step again until the answer is there. Stand-ins: sleep is the mark of a sleeping Sim without a bed, and the makeover is a job the stylist never took.
    // No tuning value, clock, weather or setting of the game is touched.
    public static partial class Fixes
    {
        delegate string CmnStep();
        delegate void CmnPushFn();

        static readonly List<SimDescription> sCmnMade = new List<SimDescription>();
        static readonly List<ObjectGuid> sCmnThings = new List<ObjectGuid>();
        static Household sCmnFamily;
        static string sCmnSaid = "", sCmnAsked = "";
        static bool sCmnBusy;
        static readonly FieldInfo sCmnSleeping = typeof(Sim).GetField("mIsSleeping", kCmnAll), sCmnStop = typeof(InteractionInstance).GetField("mbOnStopCalled", kCmnAll);

        static object CmnCheck(string sw, string what, int slot, CmnStep make, CmnStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (sCmnBusy) return head + "running";
            if (sCmnAsked == key) return head + sCmnSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, result or clean";
            sCmnBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { CmnRun(head, key, what, slot, make, force); }
                finally { sCmnBusy = false; }
            }));
            return head + "running";
        }

        static void CmnRun(string head, string key, string what, int slot, CmnStep make, CmnStep force)
        {
            string r;
            try
            {
                if (what == "clean") r = CmnClean();
                else if (what == "make") { CmnClean(); Simulator.Sleep(1u); r = make(); }
                else
                {
                    for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                    r = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sCmnSaid = r;
            sCmnAsked = key;
            DiagLine(head + r);
        }

        static Lot CmnHome() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }
        static Sim CmnSim(int i) { return i < sCmnMade.Count ? sCmnMade[i].CreatedSim : null; }
        static PetBowl CmnBowl() { return sCmnThings.Count == 0 ? null : GameObject.GetObject(sCmnThings[0]) as PetBowl; }

        // played: one of the played family, so that the order given to this Sim is an order of the player.
        static Sim CmnBorn(SimDescription d, string first, bool played, Lot home)
        {
            if (!played && sCmnFamily == null) { sCmnFamily = Household.Create(); sCmnFamily.Name = "Cmnnight"; sCmnFamily.SetFamilyFunds(1000); }
            d.FirstName = first;
            d.LastName = "Cmnnight";
            (played ? Household.ActiveHousehold : sCmnFamily).Add(d);
            sCmnMade.Add(d);
            Sim s = d.Instantiate(home.GetCenterPosition());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            return CmnGarden(s, home) ? s : null;
        }

        static Sim CmnPerson(string first, bool played, Lot home)
        {
            return CmnBorn(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), first, played, home);
        }

        static string CmnClean()
        {
            string bad = "";
            int n = sCmnMade.Count + sCmnThings.Count;
            for (int i = sCmnMade.Count - 1; i >= 0; i--)
                try
                {
                    SimDescription d = sCmnMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null)
                    {
                        sCmnSleeping.SetValue(s, false);
                        if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.Lunacy)) s.BuffManager.RemoveElement(BuffNames.Lunacy);
                        LnCancel(s);
                        if (s.Inventory != null) foreach (PetFood f in s.Inventory.FindAll<PetFood>(false)) f.Destroy();
                    }
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + i + " " + e.GetType().Name; }
            sCmnMade.Clear();
            foreach (ObjectGuid id in sCmnThings)
                try
                {
                    GameObject o = GameObject.GetObject(id) as GameObject;
                    if (o != null && !o.HasBeenDestroyed) o.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sCmnThings.Clear();
            sCmnFamily = null;
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static bool CmnPut(GameObject o, Lot lot, Vector3 near)
        {
            Vector3 pos = near, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        // Somewhere in the garden of the lot: half way between the middle and a corner, then nearer to the corner.
        static bool CmnGarden(GameObject o, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = 0; k < 8; k++)
            {
                float f = k < 4 ? 0.5f : 0.75f, x = mid.x + (lot.Corners[k % 4].x - mid.x) * f, z = mid.z + (lot.Corners[k % 4].z - mid.z) * f;
                if (CmnPut(o, lot, new Vector3(x, World.GetTerrainHeight(x, z), z))) return true;
            }
            return false;
        }

        // ---- orders --------------------------------------------------------------------------------------------------------

        static Toilet CmnToilet(Lot home)
        {
            foreach (Toilet t in home.GetObjects<Toilet>()) if (!t.InUse && (t.Repairable == null || !t.Repairable.Broken)) return t;
            return null;
        }

        static InteractionInstance CmnToiletOrder(Sim s, Toilet t, bool autonomous)
        {
            InteractionDefinition d = (InteractionDefinition)typeof(Toilet).GetNestedType("UseToilet", kCmnAll).GetField("Singleton", kCmnAll).GetValue(null);
            return d.CreateInstance(t, s, new InteractionPriority(autonomous ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), autonomous, true);
        }

        // The same order as the pie menu makes it.
        static InteractionInstance CmnClickedOrder(Sim s, Toilet t)
        {
            InteractionDefinition d = (InteractionDefinition)typeof(Toilet).GetNestedType("UseToilet", kCmnAll).GetField("Singleton", kCmnAll).GetValue(null);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, t), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                InteractionFlags.UserDirected);
            return d.CreateInstanceFromParameters(ref p);
        }

        static bool CmnHas(Sim s, InteractionInstance order)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i == order) return true;
            return false;
        }

        // Gives the order and waits until the Sim walks for it.
        static bool CmnWalks(Sim s, InteractionInstance order)
        {
            if (!s.InteractionQueue.Add(order)) return false;
            DateAndTime start = SimClock.CurrentTime();
            while (SimClock.ElapsedTime(TimeUnit.Minutes, start) < 60f && CmnHas(s, order))
            {
                if (s.CurrentInteraction == order && s.IsRouting) return true;
                Simulator.Sleep(1u);
            }
            return false;
        }

        // Everything out of the queue. The waiting of the made-up makeover must not tell its job that it has failed.
        static void CmnDrop(Sim s)
        {
            List<InteractionInstance> all = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            foreach (InteractionInstance i in all)
            {
                if (i is WaitForSim) sCmnStop.SetValue(i, true);
                s.InteractionQueue.CancelInteraction(i.Id);
            }
        }

        static bool CmnEmpty(Sim s)
        {
            CmnDrop(s);
            DateAndTime start = SimClock.CurrentTime();
            while (s.InteractionQueue.Count > 0 && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 60f) { Simulator.Sleep(1u); CmnDrop(s); }
            if (s.InteractionQueue.Count > 0) { s.SetObjectToReset(); Simulator.Sleep(30u); }
            return s.InteractionQueue.Count == 0;
        }

        static string CmnPeopleMake(ProductVersion need, string pack, bool two)
        {
            Lot home = CmnHome();
            bool installed = GameUtils.IsInstalled(need);
            Toilet t = home == null ? null : CmnToilet(home);
            if (!installed || t == null || sCmnSleeping == null || sCmnStop == null)
                return pack + " " + installed + ", a played family with a home " + (home != null) + ", a free toilet there " + (t != null) + ", fields " + (sCmnSleeping != null && sCmnStop != null) + "; ready False";
            bool one = CmnPerson("Una", true, home) != null, both = !two || one && CmnPerson("Sty", true, home) != null;
            return "test Sims in the garden " + (one && both) + ", a free toilet on the lot True; ready " + (one && both);
        }

        // ---- lunacysleep ---------------------------------------------------------------------------------------------------

        // The Sim's own alarm of lunacysocials rings until it brings a freak-out (about every second ring does), at most 60 times. Other Sims' orders are not touched, a social with
        // somebody is taken back at once.
        static bool CmnRings(BuffLunacy buff, Sim s, InteractionInstance keep, ref bool anything)
        {
            for (int n = 0; n < 60; n++)
            {
                LnCancel(s);  // nothing rang here: take the last alarm away, or every round leaves one behind
                LnFire(buff, s);
                List<InteractionInstance> all = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
                bool freak = false;
                foreach (InteractionInstance i in all)
                {
                    if (i == keep) continue;
                    anything = true;
                    if (i is Sim.LunacyFreakOut) freak = true;
                    else s.InteractionQueue.CancelInteraction(i.Id);
                }
                if (freak) return true;
            }
            return false;
        }

        // Rings while she walks for an order of the player. locked: an order that has made itself uncancellable, as many do when they begin. False: the state was not reached.
        static bool CmnOrderRings(BuffLunacy buff, Sim s, Toilet toilet, bool locked, ref string t, out bool broken, out bool kept, out bool armed)
        {
            broken = kept = armed = false;
            InteractionInstance order = locked ? CmnClickedOrder(s, toilet) : CmnToiletOrder(s, toilet, false);
            bool walks = CmnWalks(s, order);
            if (locked) order.CancellableByPlayer = false;
            bool state = walks && !order.Autonomous && order.CancellableByPlayer != locked && order.GetInteractionParameters().UserDirected == locked;
            t += locked ? "; on the way for an order that cannot be cancelled now: " : "; on the way for an order of the player: ";
            if (!state) { t += "walks " + walks + ", marked as meant " + state; order.CancellableByPlayer = true; CmnEmpty(s); return false; }
            bool any = false, freak = CmnRings(buff, s, order, ref any), lost = !CmnHas(s, order) || s.HasExitReason(ExitReason.HigherPriorityNext);
            armed = sLnAlarms.ContainsKey(s.ObjectId.Value);
            order.CancellableByPlayer = true;
            broken = freak && lost;
            kept = !any && !lost;
            bool empty = CmnEmpty(s);
            t += "freak-out " + freak + ", order lost " + lost + ", next ring set " + armed + (empty ? "" : ", then her queue is empty False");
            return empty;
        }

        static string CmnSleepMake() { return CmnPeopleMake(ProductVersion.EP7, "Supernatural", false); }

        static string CmnSleepForce()
        {
            Sim s = CmnSim(0);
            Toilet toilet = CmnHome() == null ? null : CmnToilet(CmnHome());
            if (s == null || toilet == null || !ShortcutOn("lunacysocials")) return "test Sim " + (s != null) + ", free toilet " + (toilet != null) + ", lunacysocials on " + ShortcutOn("lunacysocials") + "; verdict: SETUP";
            if (!CmnEmpty(s)) return "her queue is empty False; verdict: SETUP";
            s.BuffManager.AddElement(BuffNames.Lunacy, Origin.None);
            BuffInstance bi = s.BuffManager.GetElement(BuffNames.Lunacy);
            BuffLunacy buff = bi == null ? null : bi.mBuff as BuffLunacy;
            bool sunset = false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is Sim.LunacyFreakOut) sunset = true;
            string t = "lunacy " + (buff != null) + ", freak-out at its start " + sunset;
            if (buff == null || !CmnEmpty(s)) return t + "; verdict: SETUP";

            bool any = false, free = CmnRings(buff, s, null, ref any);
            bool empty = CmnEmpty(s);
            t += "; awake and free: freak-out " + free;
            if (!empty) return t + ", her queue is empty False; verdict: SETUP";

            bool broken, kept, armed, broken2, kept2, armed3;
            if (!CmnOrderRings(buff, s, toilet, false, ref t, out broken, out kept, out armed) || !CmnOrderRings(buff, s, toilet, true, ref t, out broken2, out kept2, out armed3)) return t + "; verdict: SETUP";

            bool anyAsleep = false, asleep, armed2;
            sCmnSleeping.SetValue(s, true);
            try { asleep = CmnRings(buff, s, null, ref anyAsleep); armed2 = sLnAlarms.ContainsKey(s.ObjectId.Value); }
            finally { sCmnSleeping.SetValue(s, false); }
            CmnEmpty(s);
            s.BuffManager.RemoveElement(BuffNames.Lunacy);
            t += "; asleep: freak-out " + asleep + ", next ring set " + armed2 + "; verdict: ";
            if (!sunset || !free) return t + "SETUP";
            if (!armed || !armed2 || !armed3) return t + "WRONG";
            return t + (broken && broken2 && asleep ? "BROKEN" : kept && kept2 && !anyAsleep ? "FIXED" : "WRONG");
        }

        // ---- clientneeds ---------------------------------------------------------------------------------------------------

        static FieldInfo CmnField(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kCmnAll | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        static void CmnSet(object o, string name, object v)
        {
            FieldInfo f = CmnField(o.GetType(), name);
            if (f == null) throw new InvalidOperationException("no field " + o.GetType().Name + "." + name);
            f.SetValue(o, v);
        }

        static object CmnBlank(Type t)
        {
            object o = FormatterServices.GetUninitializedObject(t);
            GC.SuppressFinalize(o);
            return o;
        }

        // A makeover in the state where the client waits, without a job on the list: what the game's look reads, and nothing else.
        static object CmnWaitState(Sim stylist, Sim client, Lot lot)
        {
            Stylist career = (Stylist)CmnBlank(typeof(Stylist));
            career.OwnerDescription = stylist.SimDescription;
            Stylist.Makeover job = (Stylist.Makeover)CmnBlank(typeof(Stylist.Makeover));
            FieldInfo spec = CmnField(typeof(Stylist.Makeover), "Specification");
            object s = CmnBlank(spec.FieldType);
            CmnSet(s, "mOccupation", career);
            spec.SetValue(job, s);
            CmnSet(job, "mMakeoverTarget", client);
            Stylist.MakeoverSituation meet = (Stylist.MakeoverSituation)CmnBlank(typeof(Stylist.MakeoverSituation));
            meet.Job = job;
            CmnLotOf(meet, lot);
            object wait = sCmnWait.GetConstructor(kCmnAll, null, new Type[] { typeof(Stylist.MakeoverSituation) }, null).Invoke(new object[] { meet });
            GC.SuppressFinalize(wait);
            CmnSet(wait, "mInitTime", SimClock.CurrentTime());
            CmnSet(wait, "mWaitTime", SimClock.CurrentTime());
            return wait;
        }

        static void CmnLotOf(object meet, Lot lot) { CmnSet(meet, "mLot", lot); CmnSet(meet, "mLotId", lot.LotId); }

        static string CmnClientMake() { return CmnPeopleMake(ProductVersion.EP2, "Ambitions", true); }

        static string CmnClientForce()
        {
            Sim client = CmnSim(0), stylist = CmnSim(1);
            Lot home = CmnHome(), other = null;
            Toilet toilet = home == null ? null : CmnToilet(home);
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) { other = l; break; }
            if (client == null || stylist == null || toilet == null || other == null || sCmnAlarm == null || sCmnParent == null)
                return "test Sims " + (client != null && stylist != null) + ", free toilet " + (toilet != null) + ", another lot " + (other != null) + ", fields " + (sCmnAlarm != null && sCmnParent != null) + "; verdict: SETUP";
            if (!CmnEmpty(client)) return "the client's queue is empty False; verdict: SETUP";
            object wait = CmnWaitState(stylist, client, home), meet = sCmnParent.GetValue(wait);
            CmnPushFn push = (CmnPushFn)Bind(typeof(CmnPushFn), wait, sCmnWait.GetMethod("PushWaitIfNecessary", kCmnAll, null, Type.EmptyTypes, null));  // bind-ok: EA's own private look, or the hook on it
            AlarmHandle h = AlarmHandle.kInvalidHandle;
            try
            {
                // the game's own alarm of this state, but ten hours away: it must not ring, nor come near the second one below, however long the walks take
                h = AlarmManager.Global.AddAlarmRepeating(600f, TimeUnit.Minutes, delegate { }, 5f, TimeUnit.Minutes, "Ts3Fixes.clientneeds check", AlarmType.NeverPersisted, client);
                sCmnAlarm.SetValue(wait, h);
                push();
                bool first = CmnWaits(client);
                CmnDrop(client);
                push();
                bool idle = CmnWaits(client);
                string t = "first look: called " + first + "; nothing to do: called " + idle;
                if (!CmnEmpty(client)) return t + ", then the queue is empty False; verdict: SETUP";

                bool taken = client.InteractionQueue.Add(CmnToiletOrder(client, toilet, true));
                CmnLotOf(meet, other);
                push();
                bool away = CmnWaits(client);
                CmnLotOf(meet, home);
                t += "; busy on another lot: called " + away;
                if (!taken || !CmnEmpty(client)) return t + ", need taken " + taken + ", then the queue is empty " + (client.InteractionQueue.Count == 0) + "; verdict: SETUP";

                InteractionInstance need = CmnToiletOrder(client, toilet, true);
                bool walks = CmnWalks(client, need) && need.Autonomous;
                if (!walks) return t + "; on the way to the toilet False; verdict: SETUP";
                push();
                bool called = CmnWaits(client), lost = !CmnHas(client, need) || client.HasExitReason(ExitReason.HigherPriorityNext);
                t += "; on the way to the toilet: called " + called + ", the way broken off " + lost;
                if (!CmnEmpty(client)) return t + ", then the queue is empty False; verdict: SETUP";

                AlarmManager.Global.RemoveAlarm(h);
                bool rang = false, own = false, busy = client.InteractionQueue.Add(CmnToiletOrder(client, toilet, true));
                h = AlarmManager.Global.AddAlarmRepeating(0.2f, TimeUnit.Minutes, delegate
                {
                    if (rang) return;
                    busy &= client.InteractionQueue.Count > 0;
                    push();
                    own = CmnWaits(client);
                    rang = true;
                    CmnDrop(client);
                }, 5f, TimeUnit.Minutes, "Ts3Fixes.clientneeds check", AlarmType.NeverPersisted, client);
                sCmnAlarm.SetValue(wait, h);
                DateAndTime start = SimClock.CurrentTime();
                while (!rang && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 10f) Simulator.Sleep(1u);
                CmnEmpty(client);
                t += "; the game's own look while busy: rang " + rang + ", busy " + busy + ", called " + own + "; verdict: ";
                if (!first || !idle || !away || !rang || !busy) return t + "SETUP";
                if (!own) return t + "WRONG";
                return t + (called && lost ? "BROKEN" : !called && !lost ? "FIXED" : "WRONG");
            }
            finally
            {
                AlarmManager.Global.RemoveAlarm(h);
                sCmnDue.Remove(wait);
            }
        }

        // ---- petfoodfree ---------------------------------------------------------------------------------------------------

        static string CmnFoodMake()
        {
            Lot home = CmnHome();
            bool pack = GameUtils.IsInstalled(ProductVersion.EP5);
            if (home == null || !pack) return "a played family with a home " + (home != null) + ", Pets " + pack + "; ready False";
            GameObject bowl = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A4ADUL, 0x319E4F1D, 0x48000000)) as GameObject;  // petBowlCheap
            if (bowl == null) return "a pet bowl False; ready False";
            sCmnThings.Add(bowl.ObjectId);
            bool placed = CmnGarden(bowl, home);
            if (placed) bowl.AddToWorld();
            placed = placed && bowl.InWorld && CmnBowl() != null;
            Sim cook = CmnPerson("Cook", false, home), dog = CmnBorn(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog), "Rex", false, home);
            if (!placed || cook == null || dog == null) return "a bowl in the garden " + placed + ", a Sim " + (cook != null) + ", a dog " + (dog != null) + "; ready False";
            bool near = CmnPut(cook, home, bowl.Position);
            int foods = 0;
            foreach (Recipe r in Recipe.Recipes)
            {
                if (foods == 2) break;
                if (!r.IsPetFood) continue;
                GameObject o = r.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Nice) as GameObject;
                if (o is PetFood && cook.Inventory.TryToAddTemporary(o)) { foods++; sCmnThings.Add(o.ObjectId); }  // the used one is put back into the world, not destroyed
                else if (o != null) o.Destroy();
            }
            return "a bowl, a Sim beside it " + near + " and one dog in the garden, two kinds of pet food in her bag " + (foods == 2) + "; ready " + (near && foods == 2);
        }

        static string CmnFoodForce()
        {
            PetBowl bowl = CmnBowl();
            Sim cook = CmnSim(0), dog = CmnSim(1);
            if (bowl == null || cook == null || dog == null || sCmnFeed == null) return "bowl " + (bowl != null) + ", test Sims " + (cook != null && dog != null) + ", order " + (sCmnFeed != null) + "; verdict: SETUP";
            Inventory bag = cook.Inventory;
            PetFood first = bag.Find<PetFood>(), clicked = null;
            foreach (PetFood f in bag.FindAll<PetFood>(false)) if (f != first) clicked = f;
            int dogs = PetBowl.FeedPet.GetCatDogToFeed(cook).Count;
            if (first == null || clicked == null || bag.GetInUse(first) || bag.GetInUse(clicked) || dogs != 1 || bowl.HasFood)
                return "two foods " + (first != null && clicked != null) + ", none in use " + (first != null && clicked != null && !bag.GetInUse(first) && !bag.GetInUse(clicked)) + ", pets to feed " + dogs + ", bowl empty " + !bowl.HasFood + "; verdict: SETUP";
            InteractionDefinition d = (InteractionDefinition)sCmnFeed.GetField("Singleton", kCmnAll).GetValue(null);
            InteractionInstance order = d.CreateInstance(clicked, cook, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool taken = cook.InteractionQueue.Add(order), seen = false, grey1 = false, mark1 = false, keeps = false, ours = false;
            DateAndTime start = SimClock.CurrentTime();
            while (taken && SimClock.ElapsedTime(TimeUnit.Minutes, start) < 120f)
            {
                PetBowl.FeedPetGourmet feed = CmnFeedOrder(cook, clicked);
                if (feed != null && !seen)
                {
                    seen = true;
                    ours = feed.Target == bowl;
                    grey1 = bag.GetInUse(first);
                    mark1 = bag.GetInUse(clicked);
                    CmnFoodLoad();  // the step at load must leave the food of a waiting order alone
                    keeps = bag.GetInUse(clicked) == mark1;
                }
                if (feed == null && (seen || !CmnHas(cook, order))) break;
                Simulator.Sleep(1u);
            }
            bool over = CmnFeedOrder(cook, clicked) == null, grey2 = bag.GetInUse(first), fed = bowl.HasFood || !clicked.InInventory;
            string t = "order taken " + taken + ", to this bowl " + ours + "; while it waits: first food in use " + grey1 + ", clicked food in use " + mark1 + ", kept by the step at load " + keeps
                + "; over " + over + ", bowl filled " + fed + ": first food in use " + grey2;
            if (!taken || !seen || !ours || !over || !fed || !first.InInventory) return t + "; verdict: SETUP";
            CmnEmpty(cook);
            bag.SetInUse(first);  // as an older save has it
            CmnFoodLoad();
            bool old = bag.GetInUse(first);
            t += "; an older save after the load: first food in use " + old + "; verdict: ";
            return t + (!keeps ? "WRONG" : grey2 && old ? "BROKEN" : !grey1 && mark1 && !grey2 && !old ? "FIXED" : "WRONG");
        }

        public static object LunacySleepCheck(string what) { return CmnCheck("lunacysleep", what, kCmnSleep, CmnSleepMake, CmnSleepForce); }
        public static object ClientNeedsCheck(string what) { return CmnCheck("clientneeds", what, kCmnClient, CmnClientMake, CmnClientForce); }
        public static object PetFoodFreeCheck(string what) { return CmnCheck("petfoodfree", what, kCmnFood, CmnFoodMake, CmnFoodForce); }
    }
}
