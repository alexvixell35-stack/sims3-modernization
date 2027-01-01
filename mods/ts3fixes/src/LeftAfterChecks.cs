using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of LeftAfter.cs (docs/12685). A world can't be left in a check: what the game drops when it leaves is dropped by hand, then the quit or
    // load step itself is called, then EA's own next step. Everything is put back. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string LaStep(string what, Sim me);

        static object LaCheck(string sw, string what, int slot, LaStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = LaWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim in the selected family; verdict: SETUP";
                else line += step(what, me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The selected Sim may be a child.
        static Sim LaWho()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null) return null;
            if (a.IsHuman && a.SimDescription.YoungAdultOrAbove) return a;
            foreach (Sim s in a.Household.Sims)
                if (s != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove) return s;
            return null;
        }

        static void LaZero(int slot) { for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0; }

        static MethodInfo LaMethod(Type t, string name) { return t.GetMethod(name, kStaticAll | kInstAll); }

        // ---- scavengerage --------------------------------------------------------------------------------------------------
        static readonly FieldInfo sSvgFlags = typeof(SimDescription).GetField("mSimFlags", kInstAll);

        // Only the age bits, for the moment of one call: the Age property tells others about a birthday.
        static void SvgAge(SimDescription d, CASAgeGenderFlags age)
        {
            sSvgFlags.SetValue(d, ((CASAgeGenderFlags)sSvgFlags.GetValue(d) & ~CASAgeGenderFlags.AgeMask) | age);
        }

        static bool SvgOn(Sim s)
        {
            List<ScavengerManager> all = sSvgList.GetValue(null) as List<ScavengerManager>;
            if (all != null)
                foreach (ScavengerManager m in all) if ((ulong)sSvgOwner.GetValue(m) == s.SimDescription.SimDescriptionId) return true;
            return false;
        }

        delegate ListenerAction SvgHears(Event e);

        // A birthday reaches EA's own handler only when the game's event tracker knows the listener. It is called directly: no other listener is told of a birthday that is none.
        static bool SvgBirthday(Sim s, CASAgeGenderFlags to)
        {
            SvgAge(s.SimDescription, to);
            EventListener l = (EventListener)sSvgListener.GetValue(null);
            if (l != null && EventTracker.ContainsListener(l))
                ((SvgHears)Bind(typeof(SvgHears), null, LaMethod(typeof(ScavengerManager), "OnSimAgeTransition")))(new SimDescriptionEvent(EventTypeId.kSimAgeTransition, s.SimDescription));
            return SvgOn(s);
        }

        static ScavengerManager SvgEntry(Sim s)
        {
            foreach (ScavengerManager m in SvgAll()) if ((ulong)sSvgOwner.GetValue(m) == s.SimDescription.SimDescriptionId) return m;
            return null;
        }

        static bool SvgRuns(AlarmHandle h) { return h != AlarmHandle.kInvalidHandle && ((IDictionary)sSvgTimers.GetValue(AlarmManager.Global)).Contains(h); }

        // The entry of this Sim gets the number of somebody else's alarm, as in a world that is not its own. Its own alarm stays behind there.
        static AlarmHandle SvgStranger(Sim s)
        {
            ScavengerManager m = SvgEntry(s);
            if (SvgOwnAlarm(m)) s.RemoveAlarm((AlarmHandle)sSvgAlarm.GetValue(m));
            AlarmHandle h = AlarmManager.Global.AddAlarm(10f, TimeUnit.Days, delegate { }, "Ts3Fixes.LeftAfter test", AlarmType.NeverPersisted, null);
            sSvgAlarm.SetValue(m, h);
            return h;
        }

        static string SvgStep(string what, Sim me)
        {
            SimDescription d = me.SimDescription;
            CASAgeGenderFlags age = d.Age;
            AlarmHandle other = AlarmHandle.kInvalidHandle;
            if (!GameUtils.IsInstalled(ProductVersion.EP4) || !me.IsSelectable || SvgOn(me)) return "Generations " + GameUtils.IsInstalled(ProductVersion.EP4) + ", played " + me.IsSelectable + ", on the list already " + SvgOn(me) + "; verdict: SETUP";
            try
            {
                LaZero(kSvg);
                ScavengerManager.PostWorldInit();
                EventListener l = (EventListener)sSvgListener.GetValue(null);
                if (l == null) return "no birthday listener; verdict: SETUP";
                if (!EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                SvgAge(d, CASAgeGenderFlags.Child);
                ScavengerManager.AddSimToManager(me);
                bool child = SvgOn(me);
                if (what == "old")
                {
                    if (!child) return "on the list as a child False; verdict: SETUP";
                    AlarmHandle own = (AlarmHandle)sSvgAlarm.GetValue(SvgEntry(me));
                    bool had = SvgRuns(own);
                    SvgGrown();
                    bool stays = SvgOn(me) && SvgRuns(own) && SvgOwnAlarm(SvgEntry(me));
                    SvgAge(d, age);
                    SvgGrown();
                    bool left = !SvgOn(me) && !SvgRuns(own);
                    // Once more with an old number from another world that somebody else's alarm has here.
                    SvgAge(d, CASAgeGenderFlags.Child);
                    ScavengerManager.AddSimToManager(me);
                    other = SvgStranger(me);
                    bool ran = SvgRuns(other);
                    SvgAge(d, age);
                    SvgGrown();
                    bool left2 = !SvgOn(me), safe = ran && SvgRuns(other);
                    return "on the list as a child " + child + " with a hunt alarm " + had + ", a child stays with the alarm after the load step " + stays + ", a grown Sim is off it with the alarm " + left
                        + ", also with an old alarm number " + left2 + ", the alarm that has this number here still runs " + safe
                        + "; verdict: " + (!had || !stays || !ran ? "SETUP" : !safe ? "WRONG" : left && left2 ? "FIXED" : !left && !left2 ? "BROKEN" : "WRONG");
                }
                bool before = child && !SvgBirthday(me, CASAgeGenderFlags.Teen) && SvgBirthday(me, CASAgeGenderFlags.Child);
                if (!SvgOn(me)) return "birthdays followed before the trip " + before + ", not on the list any more; verdict: SETUP";
                other = SvgStranger(me);             // in the next world the entry's number belongs to another alarm
                bool runs = SvgRuns(other);
                SvgQuit();
                EventTracker.RemoveListener(l);      // a trip makes a new, empty tracker
                SvgListen();
                ScavengerManager.PostWorldInit();    // EA's own step after every load
                bool grown = !SvgBirthday(me, CASAgeGenderFlags.Teen), kept = runs && SvgRuns(other);
                SvgAge(d, CASAgeGenderFlags.Child);
                ScavengerManager.RemoveSimFromManager(me);
                bool joins = SvgBirthday(me, CASAgeGenderFlags.Child);
                return "birthdays followed before the trip " + before + "; after it a child who grows up leaves the list " + grown + ", a toddler who becomes a child gets on it " + joins
                    + ", an alarm with the old number still runs " + kept + "; verdict: " + (!before || !runs ? "SETUP" : !kept ? "WRONG" : grown && joins ? "FIXED" : !grown && !joins ? "BROKEN" : "WRONG");
            }
            finally
            {
                SvgAge(d, age);
                ScavengerManager.RemoveSimFromManager(me);
                AlarmManager.Global.RemoveAlarm(other);
                EventListener l = (EventListener)sSvgListener.GetValue(null);
                if (l != null && !EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
            }
        }

        public static object ScavengerAgeCheck(string what) { return LaCheck("scavengerage", what, kSvg, SvgStep); }

        // ---- deadlisteners -------------------------------------------------------------------------------------------------
        static InsectSpawnerMosquito sDlsMade;
        delegate void DlsPut(GameObject o);

        static int DlsInsects(InsectSpawnerMosquito s) { return ((ICollection)typeof(ObjectSpawner).GetField("mObjectSet", kInstAll).GetValue(s)).Count; }

        // One mosquito more on this spawner, by EA's own AddObjectToSpawner.
        static bool DlsMosquito(InsectSpawnerMosquito s)
        {
            GameObject o = InsectJig.Create(InsectType.MosquitoStandard) as GameObject;
            if (o == null) return false;
            int n = DlsInsects(s);
            ((DlsPut)Bind(typeof(DlsPut), s, typeof(ObjectSpawner).GetMethod("AddObjectToSpawner", kInstAll)))(o);
            return DlsInsects(s) == n + 1;
        }

        static EventListener DlsListen(FieldInfo f) { return (EventListener)f.GetValue(null); }

        static string DlsStep(string what, Sim me)
        {
            if (what == "make")
            {
                if (Sims3.Gameplay.Queries.GetObjects<InsectSpawnerMosquito>().Length > 0) return "ready True: a spawner stands in town";
                sDlsMade = GlobalFunctions.CreateObjectOutOfWorld("magicGnome", "Sims3.Gameplay.Objects.Spawners.InsectSpawnerMosquito", null) as InsectSpawnerMosquito;
                if (sDlsMade == null) return "ready False: no spawner can be made; verdict: SETUP";
                sDlsMade.SetPosition(me.Position);
                sDlsMade.AddToWorld();
                return "ready True: a spawner was made";
            }
            if (what == "mosquito")
            {
                InsectSpawnerMosquito[] all = Sims3.Gameplay.Queries.GetObjects<InsectSpawnerMosquito>();
                if (all.Length == 0) return "no spawner; verdict: SETUP";
                InsectSpawnerMosquito s = all[0];
                LaZero(kDls);
                EventListener l = DlsListen(sDlsFire);
                if (l == null)
                {
                    l = EventTracker.AddListener(EventTypeId.kFireOrSmokeEmission, InsectSpawnerMosquito.DestroyMosquitoesInRange);  // as EA's SpawnObject does
                    sDlsFire.SetValue(null, l);
                }
                else if (!EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                if (!DlsMosquito(s)) return "no mosquito can be put on the spawner; verdict: SETUP";
                EventTracker.SendEvent(EventTypeId.kFireOrSmokeEmission, null, s);  // what a fire pit or grill sends when it is lit, here right at the spawner
                int before = DlsInsects(s);
                if (!DlsMosquito(s)) return "no second mosquito can be put on the spawner; verdict: SETUP";
                EventTracker.RemoveListener(l);  // a trip makes a new, empty tracker
                DlsLoaded();
                EventTracker.SendEvent(EventTypeId.kFireOrSmokeEmission, null, s);
                int after = DlsInsects(s);
                if (!EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                EventTracker.SendEvent(EventTypeId.kFireOrSmokeEmission, null, s);  // none stays behind
                return "mosquitoes left after a fire is lit: before the trip " + before + ", after it " + after + "; verdict: " + (before != 0 ? "SETUP" : after == 0 ? "FIXED" : "BROKEN");
            }
            if (what == "gnome")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "Generations is not installed; verdict: SETUP";
                MagicGnome g = GlobalFunctions.CreateObjectOutOfWorld("magicGnome") as MagicGnome;
                if (g == null) return "no magic gnome can be made; verdict: SETUP";
                try
                {
                    LaZero(kDls);
                    Sims3.Gameplay.Function starts = (Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), g, LaMethod(typeof(MagicGnome), "InitializeAging"));
                    starts();
                    EventListener l = DlsListen(sDlsWedding);
                    if (l == null) return "the gnome did not listen for weddings; verdict: SETUP";
                    bool before = EventTracker.ContainsListener(l);
                    if (!before) EventTracker.AddListener(l);
                    EventTracker.RemoveListener(l);
                    starts();  // what EA runs for each magic gnome after a load
                    bool ea = EventTracker.ContainsListener(DlsListen(sDlsWedding));
                    DlsQuit();
                    starts();
                    bool now = EventTracker.ContainsListener(DlsListen(sDlsWedding));
                    return "weddings are heard: before the trip " + before + ", after it by itself " + ea + ", with the quit step " + now + "; verdict: " + (!before || ea ? "SETUP" : now ? "FIXED" : "BROKEN");
                }
                finally
                {
                    EventListener l = DlsListen(sDlsWedding);
                    if (l != null && !EventTracker.ContainsListener(l)) EventTracker.AddListener(l);
                    g.Destroy();
                }
            }
            if (sDlsMade != null && !sDlsMade.HasBeenDestroyed) sDlsMade.Destroy();
            sDlsMade = null;
            return "cleaned";
        }

        public static object DeadListenersCheck(string what) { return LaCheck("deadlisteners", what, kDls, DlsStep); }

        // ---- consigntrip ---------------------------------------------------------------------------------------------------
        static GameObject sCgtItem;
        static readonly string[] kCgtChance = { "kSaleProbabilitySkillWeight", "kSaleProbabilityValueWeight", "kSaleProbabilityFrequencyWeight", "kSaleProbabilityAgeWeight", "kSaleProbabilityQualityWeight" };

        static int CgtGoods(Type shop, ulong id)
        {
            IDictionary all = CgtField(shop, "sConsignedObjects").GetValue(null) as IDictionary;
            return all != null && all.Contains(id) ? ((ICollection)all[id]).Count : 0;
        }

        static string CgtAll(ulong id) { return CgtGoods(kCgtShops[0], id) + "/" + CgtGoods(kCgtShops[1], id) + "/" + CgtGoods(kCgtShops[2], id); }

        // Any chair of the buy catalogue that is worth something.
        static GameObject CgtChair()
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p == null || (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("chair") < 0) continue;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                catch (ResetException) { throw; }
                catch (Exception) { }
                if (g != null && !(g is FailureObject) && g.Value > 0) return g;
                if (g != null) g.Destroy();
            }
            return null;
        }

        static string CgtStep(string what, Sim me)
        {
            ulong id = me.SimDescription.SimDescriptionId;
            if (what == "make")
            {
                if (CgtAll(id) != "0/0/0") return "the Sim has goods on consignment already " + CgtAll(id) + "; verdict: SETUP";
                sCgtItem = CgtChair();
                if (sCgtItem == null) return "no chair to sell can be made; verdict: SETUP";
                foreach (Type t in kCgtShops)
                {
                    FieldInfo f = CgtField(t, "sConsignedObjects");
                    if (f.GetValue(null) == null) f.SetValue(null, Activator.CreateInstance(f.FieldType));
                    ((CgtPut)Bind(typeof(CgtPut), null, LaMethod(t, "OnConsignedItem")))(me, sCgtItem);  // what EA does when a Sim hands something in
                }
                string n = CgtAll(id);
                int value = sCgtItem.Value;
                sCgtItem.Destroy();  // the home world closes
                return "ready " + (n == "1/1/1" && value > 0) + ": handed in " + n + ", worth something " + (value > 0);
            }
            if (sCgtItem == null) return "no set-up step; verdict: SETUP";
            FieldInfo[] chance = new FieldInfo[kCgtChance.Length];
            object[] was = new object[kCgtChance.Length], goods = new object[kCgtShops.Length], tries = new object[kCgtShops.Length];
            for (int i = 0; i < chance.Length; i++)
            {
                chance[i] = CgtField(kCgtShops[0], kCgtChance[i]);
                was[i] = chance[i].GetValue(null);
            }
            for (int i = 0; i < kCgtShops.Length; i++)
            {
                goods[i] = CgtField(kCgtShops[i], "sConsignedObjects").GetValue(null);
                tries[i] = CgtField(kCgtShops[i], "sConsignAttempts").GetValue(null);
            }
            try
            {
                LaZero(kCgt);
                string before = CgtAll(id), threw = "nothing";
                bool gone = sCgtItem.HasBeenDestroyed;
                CgtQuit();
                string after = CgtAll(id);
                foreach (FieldInfo f in chance) f.SetValue(null, 100f);  // a sure sale
                int money = me.Household.FamilyFunds;
                try { ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), null, LaMethod(kCgtShops[0], "OnDailyAlarm")))(); }  // EA's sale at 17:00 in the next world
                catch (ResetException) { throw; }
                catch (Exception ex) { threw = ex.GetType().Name; }
                int paid = me.Household.FamilyFunds - money;
                bool ready = before == "1/1/1" && gone;
                // What the unchanged game does with goods that are gone is not known before the first run: it is printed after the verdict.
                return "goods from home " + before + ", gone " + gone + "; in the next world " + after + "; verdict: " + (!ready ? "SETUP" : after == "0/0/0" && paid == 0 && threw == "nothing" ? "FIXED" : after == "1/1/1" && (paid > 0 || threw != "nothing") ? "BROKEN" : "WRONG")
                    + "; the daily sale there paid " + paid + ", threw " + threw;
            }
            finally
            {
                for (int i = 0; i < chance.Length; i++) chance[i].SetValue(null, was[i]);
                for (int i = 0; i < kCgtShops.Length; i++)
                {
                    if (goods[i] != null) ((IDictionary)goods[i]).Remove(id);
                    if (tries[i] != null) ((IDictionary)tries[i]).Remove(sCgtItem.ObjectId);
                    CgtField(kCgtShops[i], "sConsignedObjects").SetValue(null, goods[i]);
                    CgtField(kCgtShops[i], "sConsignAttempts").SetValue(null, tries[i]);
                }
                sCgtItem = null;
            }
        }

        delegate void CgtPut(Sim actor, IGameObject obj);

        public static object ConsignTripCheck(string what) { return LaCheck("consigntrip", what, kCgt, CgtStep); }

        // ---- problemchildgone ----------------------------------------------------------------------------------------------
        static readonly FieldInfo sLpcJob = typeof(CareerManager).GetField("mJob", kInstAll), sLpcCares = typeof(Daycare).GetField("mDaycareChildManagers", kInstAll),
            sLpcChild = typeof(DaycareChildManager).GetField("mChildSimDescId", kInstAll);

        // Any resident of the town who is not of the played family. As in a new game of the same town, where he has the id he had in the last one.
        static SimDescription LpcResident(Sim me)
        {
            foreach (Household h in Household.GetHouseholdsLivingInWorld())
                if (h != null && h != me.Household)
                    foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && SimDescription.Find(d.SimDescriptionId) == d && !LpcInCare(d.SimDescriptionId)) return d;
            return null;
        }

        static string LpcStep(string what, Sim me)
        {
            const ulong nobody = 0x7EA0000000126850uL;
            if (sLpcJob == null || sLpcCares == null || sLpcChild == null) return "fields of the daycare job not found; verdict: SETUP";
            SimDescription town = LpcResident(me);
            if (GameUtils.IsAnyTravelBasedWorld() || LpcInCare(nobody) || SimDescription.Find(nobody) != null || town == null || me.CareerManager == null || me.Household != Household.ActiveHousehold)
                return "on a trip " + GameUtils.IsAnyTravelBasedWorld() + ", the made-up id is somebody's " + (LpcInCare(nobody) || SimDescription.Find(nobody) != null) + ", a resident is found " + (town != null)
                    + ", jobs " + (me.CareerManager != null) + ", played " + (me.Household == Household.ActiveHousehold) + "; verdict: SETUP";
            object was = sLpcId.GetValue(null), job = sLpcJob.GetValue(me.CareerManager);
            try
            {
                LaZero(kLpc);
                // A daycare that looks after this resident as its problem child, for the moment of these calls. Made without the game's constructors: a job puts itself
                // on a list of loaded jobs, and the entry changes the child.
                ulong id = town.SimDescriptionId;
                Daycare care = (Daycare)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Daycare));
                sLpcCares.SetValue(care, new Dictionary<ulong, DaycareChildManager>());
                DaycareChildManagerProblemChild c = (DaycareChildManagerProblemChild)Activator.CreateInstance(typeof(DaycareChildManagerProblemChild), true);
                sLpcChild.SetValue(c, id);
                ((IDictionary)sLpcCares.GetValue(care)).Add(id, c);
                sLpcJob.SetValue(me.CareerManager, care);
                sLpcId.SetValue(null, id);
                LpcLoaded();
                bool kept = DaycareChildManagerProblemChild.IsProblemChildStatic(id);
                sLpcJob.SetValue(me.CareerManager, job);
                sLpcId.SetValue(null, id);
                LpcQuit();
                bool left = DaycareChildManagerProblemChild.HasProblemChild();  // what the daycare asks before it takes a problem child
                sLpcId.SetValue(null, id);
                LpcLoaded();
                bool same = DaycareChildManagerProblemChild.HasProblemChild();
                sLpcId.SetValue(null, nobody);
                LpcLoaded();
                bool load = DaycareChildManagerProblemChild.HasProblemChild();
                return "a problem child in the family's daycare is kept after a load " + kept + "; the daycare is told there is a problem child already: after the world was left " + left
                    + ", for a resident nobody looks after " + same + ", for a Sim who does not exist " + load
                    + "; verdict: " + (!kept ? "SETUP" : !left && !same && !load ? "FIXED" : left && same && load ? "BROKEN" : "WRONG");
            }
            finally
            {
                sLpcJob.SetValue(me.CareerManager, job);
                sLpcId.SetValue(null, was);
            }
        }

        public static object ProblemChildGoneCheck(string what) { return LaCheck("problemchildgone", what, kLpc, LpcStep); }

        // ---- madethemost ---------------------------------------------------------------------------------------------------
        static Sim sMtmWho;
        static uint sMtmWas, sMtmWorlds;
        static bool sMtmHad;
        static ulong sMtmHolder;
        static readonly FieldInfo sMtmRecord = typeof(TimeStatueRecordData).GetField("mRecordHolderId", kInstAll), sMtmData = typeof(CauseEffectService).GetField("sPersistableData", kStaticAll);

        static FieldInfo MtmWorlds() { return sMtmData.FieldType.GetField("ExperiencedCauseEffectWorldStates", kInstAll); }

        static string MtmStep(string what, Sim me)
        {
            if (what == "look")
            {
                if (sMtmWho == null || sMtmWho.HasBeenDestroyed) return "no set-up step; verdict: SETUP";
                bool paid = sMtmWho.SimDescription.HasCompletedLifetimeWish;
                int done = PatchCounters()[kMtm + 1], errors = PatchCounters()[kMtm + 2];
                return "the lifetime wish is paid " + paid + ", counted as paid " + done + ", as errors " + errors + "; verdict: " + (paid ? (done >= 1 && errors == 0 ? "FIXED" : "WRONG") : MtmOpen(sMtmWho) == null ? "SETUP" : "BROKEN");
            }
            TimeStatueRecordData record = !GameUtils.IsInstalled(ProductVersion.EP11) || CauseEffectService.GetInstance() == null ? null : CauseEffectService.GetTimeStatueData(TimeStatueType.Philanthropist);
            if (what == "clean")
            {
                if (sMtmWho == null) return "cleaned";
                sMtmRecord.SetValue(record, sMtmHolder);
                MtmWorlds().SetValue(sMtmData.GetValue(null), sMtmWorlds);
                sMtmWho.SimDescription.LifetimeWish = sMtmWas;
                sMtmWho.SimDescription.HasCompletedLifetimeWish = sMtmHad;
                sMtmWho.DreamsAndPromisesManager.TryAddLifetimeWish();
                sMtmWho = null;
                return "cleaned";
            }
            if (record == null || TimeTraveler.Instance == null || me.DreamsAndPromisesManager == null)
                return "statue records " + (record != null) + ", time traveler service " + (TimeTraveler.Instance != null) + ", wishes " + (me.DreamsAndPromisesManager != null) + "; verdict: SETUP";
            if (sMtmWho == null)
            {
                sMtmWho = me;
                sMtmWas = me.SimDescription.LifetimeWish;
                sMtmHad = me.SimDescription.HasCompletedLifetimeWish;
                sMtmHolder = (ulong)sMtmRecord.GetValue(record);
                sMtmWorlds = (uint)MtmWorlds().GetValue(sMtmData.GetValue(null));
            }
            me = sMtmWho;
            LaZero(kMtm);
            sMtmRecord.SetValue(record, sMtmHolder);
            CauseEffectService.AddExperiencedCauseEffectWorld(CauseEffectWorldState.kDystopiaState);
            CauseEffectService.AddExperiencedCauseEffectWorld(CauseEffectWorldState.kUtopiaState);
            me.SimDescription.HasCompletedLifetimeWish = false;
            me.SimDescription.LifetimeWish = kMtmWish;
            me.DreamsAndPromisesManager.TryAddLifetimeWish();
            ActiveDreamNode n = MtmOpen(me);
            bool open = n != null, early = open && n.RunCheckFunction() == ActiveNodeBase.CheckResult.kMajorDreamComplete;
            if (!open || early) return "ready False: wish given and open " + open + ", fulfilled already " + early + "; verdict: SETUP";
            if (what == "load") sMtmRecord.SetValue(record, me.SimDescription.SimDescriptionId);  // a save from before the fix: the statue is there, the event is long gone
            else
            {
                string social = TimeTraveler.Instance.mTimeTravelerSocial;
                TimeTraveler.Instance.mTimeTravelerSocial = "ts3fixes";  // no visit of the time traveler for this statue
                try { record.MakeSimBreakTheRecord(me); }
                finally { TimeTraveler.Instance.mTimeTravelerSocial = social; }
            }
            bool all = n.RunCheckFunction() == ActiveNodeBase.CheckResult.kMajorDreamComplete;
            if (what == "load") MtmLoaded();
            return "ready " + all + ": everything the wish asks for is done " + all;
        }

        public static object MadeTheMostCheck(string what) { return LaCheck("madethemost", what, kMtm, MtmStep); }
    }
}
