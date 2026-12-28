using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // eaon_force {what: <switch>}: small EA bugs of the default-on list (PR #1312), one call each. EA's own method runs once in the
    // state that shows its bug; what comes out is told apart by the outcome only, never by a counter of the fix:
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED". Everything changed is put back; made objects are destroyed.
    // A case that needs the next tick answers "... still ..." and is asked again.
    public static partial class Handlers
    {
        const BindingFlags kEof = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void EofVoid();
        delegate void EofLoop(StateMachineClient smc, InteractionInstance.LoopData d);
        delegate string EofRead(out bool bug);  // null: wait for a tick
        static readonly Dictionary<string, EofRead> sEofWait = new Dictionary<string, EofRead>();
        static string sEofAt;

        static void RegisterForceEaOn() { Dispatcher.Register("eaon_force", EaOnForce); }

        static object EaOnForce(Args a)
        {
            RequireLive();
            string sw = a.Str("what"), key = sw + ModOn(sw);  // an arm that ran out of time leaves nothing to the other one
            EofRead read;
            if (!sEofWait.TryGetValue(key, out read)) { sEofAt = "start"; sEofWait[key] = read = EofStart(sw); }
            bool bug;
            string text;
            try { text = read(out bug); }
            catch (Exception) { sEofWait.Remove(key); throw; }
            if (text == null) throw new McpException(sw + ": the test is still at: " + sEofAt);
            sEofWait.Remove(key);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + text + "; verdict: " + (bug ? "BROKEN" : "FIXED");
            return r;
        }

        static EofRead EofStart(string sw)
        {
            switch (sw)
            {
                case "trashpileimport": return EofTrash;
                case "gypsyfishpick": return EofFish;
                case "crowdendalarm": return EofCrowd;
                case "bowlcosmicalarm": return EofBowl;
                case "beehivealarm": return EofBee;
                case "alarmteardown2": return EofTeardown;
                case "disposebase2": return EofDispose("PetBowlBottomless", "ClothingPedestal");
                case "disposebase3": return EofDispose("PinballMachine", "BBallArcade");
                case "traitlistenerremove": return EofListener;
                case "traitremovenull": return EofTraitNull;
                case "portasknohome": return EofPort;
                case "lecturebroadcaster": return EofLecture;
                case "betrayednullsim": return EofBetrayed;
                case "topictestnull": return EofTopic;
                case "laundrymoodeach": return EofLaundry;
                case "midlifeuiending": return EofMidlife;
                case "homeworkcopyold": return EofHomework;
                case "overwatchresetgone": return EofGone();
            }
            EofRead more = EofStart2(sw) ?? EofStart3(sw) ?? EofStart4(sw);  // ForceEaOn2Handlers.cs to ForceEaOn4Handlers.cs
            if (more != null) return more;
            throw new McpException("eaon_force: unknown switch " + sw);
        }

        // ---- helpers ----
        static Type EofType(string name)
        {
            foreach (Assembly s in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!s.GetName().Name.StartsWith("Sims3")) continue;
                Type t = name.IndexOf('.') > 0 ? s.GetType(name) : null;
                if (t != null) return t;
                if (name.IndexOf('.') < 0) foreach (Type x in s.GetTypes()) if (x.Name == name && typeof(GameObject).IsAssignableFrom(x)) return x;
            }
            throw new McpException("no EA class " + name);
        }

        // An object of an EA class that stands on the home lot of the active household.
        static GameObject EofPlace(string cls)
        {
            string full = EofType(cls).FullName;
            GameObject g = GlobalFunctions.CreateObject("BookWritten", ProductVersion.BaseGame, EofHome().Position, 0, Vector3.UnitZ, full, null) as GameObject;
            if (g == null || g.GetType().FullName != full) throw new McpException("setup: no object of class " + full + ": " + (g == null ? "none" : g.GetType().FullName));
            return g;
        }

        // An object of an EA class, out of the world, that takes the home lot of the active household for its lot.
        static GameObject EofMake(string cls)
        {
            string full = EofType(cls).FullName;
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, full, null) as GameObject;
            if (g == null || g.GetType().FullName != full) throw new McpException("setup: no object of class " + full + ": " + (g == null ? "none" : g.GetType().FullName));
            EofLot(g);
            return g;
        }
        static Lot EofHome() { return Household.ActiveHousehold.LotHome; }
        static void EofLot(GameObject g) { typeof(GameObject).GetField("mLotCurrent", kEof).SetValue(g, EofHome()); }
        static void EofGoneNow(IGameObject g) { try { if (g != null && !g.HasBeenDestroyed) g.Destroy(); } catch (Exception) { } }
        static FieldInfo EofF(Type t, string name)
        {
            for (Type b = t; b != null; b = b.BaseType) { FieldInfo f = b.GetField(name, kEof); if (f != null) return f; }
            throw new McpException("no field " + t.Name + "." + name);
        }
        static EofVoid EofCall(object o, string method)
        {
            for (Type b = o.GetType(); b != null; b = b.BaseType)
            {
                MethodInfo m = b.GetMethod(method, kEof | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (m != null) return (EofVoid)Delegate.CreateDelegate(typeof(EofVoid), o, m);  // bind-ok: EA's method, swapped or not
            }
            throw new McpException("no method " + o.GetType().Name + "." + method);
        }
        static string EofTry(EofVoid f)
        {
            try { f(); return null; }
            catch (Exception x) { return (x.InnerException ?? x).GetType().Name; }
        }
        static void EofNothing() { }
        static Sim EofNpc()
        {
            Sim s = TbNpc(null);
            if (s == null) { sTbUsed.Clear(); s = TbNpc(null); }
            if (s == null) throw new McpException("setup: no townsperson in the world");
            return s;
        }

        // ---- cases ----

        // An imported pile runs its age setup a second time; an Ancient one has no smell to build on.
        static string EofTrash(out bool bug)
        {
            TrashPile p = null, old = null;
            try
            {
                Vector3 at = EofHome().Position;
                p = GlobalFunctions.CreateObject("TrashPileIndoor", at, 0, Vector3.UnitZ) as TrashPile;
                old = GlobalFunctions.CreateObject("TrashPileIndoor", at, 0, Vector3.UnitZ) as TrashPile;
                if (p == null || old == null) throw new McpException("setup: no trash pile");
                EofLot(p); EofLot(old);
                FieldInfo alarm = EofF(typeof(TrashPile), "mAgeAlarm");
                alarm.SetValue(p, p.AddAlarm(300f, TimeUnit.Minutes, EofNothing, "eaon", AlarmType.NeverPersisted));
                AlarmHandle first = (AlarmHandle)alarm.GetValue(p);
                EofCall(p, "CreateAlarmAndStartAgeEffects")();
                bool stale = p.GetTimeLeft(first, TimeUnit.Minutes) > 0f;
                if (stale) p.RemoveAlarm(first);
                old.TrashPileAge = TrashPile.PileAge.Ancient;
                string err = EofTry(EofCall(old, "CreateAlarmAndStartAgeEffects"));
                bug = stale || err != null;
                return "second age setup of a pile: the first alarm still runs " + stale + "; age setup of an Ancient pile: " + (err ?? "fine, age " + old.TrashPileAge);
            }
            finally { EofGoneNow(p); EofGoneNow(old); }
        }

        // 200 items from the fortune teller, all of them fish.
        static string EofFish(out bool bug)
        {
            Type t = EofType("GypsyCaravan");
            string[] n = { "kFortuneToldItemChanceRGM", "kFortuneToldItemChanceSeed", "kFortuneToldItemChanceBug", "kFortuneToldItemChanceFish" };
            object[] was = new object[4];
            Sim s = Sim.ActiveActor;
            List<Fish> had = s.Inventory.FindAll<Fish>(false) as List<Fish>;
            GameObject g = null;
            int threw = 0, got = 0;
            string err = null;
            try
            {
                g = EofMake(t.FullName);
                Converter<Sim, string> pick = (Converter<Sim, string>)Delegate.CreateDelegate(typeof(Converter<Sim, string>), g, t.GetMethod("GetRandomItem", kEof, null, new Type[] { typeof(Sim) }, null));  // bind-ok: EA's method, swapped or not
                for (int i = 0; i < 4; i++) { was[i] = EofF(t, n[i]).GetValue(null); EofF(t, n[i]).SetValue(null, i == 3 ? 100f : 0f); }
                for (int i = 0; i < 200; i++)
                {
                    try { if (pick(s) != null) got++; }
                    catch (Exception x) { threw++; err = x.GetType().Name; }
                    if (i % 20 == 19) EofEatFish(s, had);
                }
            }
            finally
            {
                for (int i = 0; i < 4; i++) if (was[i] != null) EofF(t, n[i]).SetValue(null, was[i]);
                EofEatFish(s, had);
                EofGoneNow(g);
            }
            if (got == 0) throw new McpException("setup: no fish at all: " + err);
            bug = threw > 0;
            return "200 fish from the fortune teller: " + got + " given, " + threw + " errors" + (err == null ? "" : " (" + err + ")");
        }
        static void EofEatFish(Sim s, List<Fish> had)
        {
            foreach (Fish f in new List<Fish>(s.Inventory.FindAll<Fish>(false)))
                if (had == null || !had.Contains(f)) { s.Inventory.TryToRemove(f); f.Destroy(); }
        }

        // Two show ends within the hour.
        static string EofCrowd(out bool bug)
        {
            CrowdMonster c = null;
            AlarmHandle first = AlarmHandle.kInvalidHandle, second = first;
            try
            {
                c = (CrowdMonster)EofMake(typeof(CrowdMonster).FullName);
                FieldInfo f = EofF(typeof(CrowdMonster), "mDestroyCrowdAlarm");
                c.ProcessEvent(ShowEventType.kShowEnd);
                first = (AlarmHandle)f.GetValue(c);
                if (AlarmManager.Global.GetTimeLeft(first, TimeUnit.Minutes) <= 0f) throw new McpException("setup: the show end set no alarm");
                c.ProcessEvent(ShowEventType.kShowEnd);
                second = (AlarmHandle)f.GetValue(c);
                bug = AlarmManager.Global.GetTimeLeft(first, TimeUnit.Minutes) > 0f;
                return "two show ends within the hour: the alarm of the first still runs " + bug;
            }
            finally { AlarmManager.Global.RemoveAlarm(first); AlarmManager.Global.RemoveAlarm(second); EofGoneNow(c); }
        }

        // The cosmic bowling alarms of a lane are stopped.
        static string EofBowl(out bool bug)
        {
            GameObject g = null;
            AlarmHandle h = AlarmHandle.kInvalidHandle;
            try
            {
                g = EofMake("BowlingLane");
                h = g.AddAlarm(300f, TimeUnit.Minutes, EofNothing, "eaon", AlarmType.NeverPersisted);
                EofF(g.GetType(), "mCosmicOnAlarm").SetValue(g, h);
                EofCall(g, "StopTimers")();
                bug = g.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                return "the lane stopped its timers, the alarm still runs " + bug;
            }
            finally { if (g != null) g.RemoveAlarm(h); EofGoneNow(g); }
        }

        // A hive makes honey until it is full.
        static string EofBee(out bool bug)
        {
            GameObject g = null;
            AlarmHandle h = AlarmHandle.kInvalidHandle;
            try
            {
                g = EofMake("BeekeepingBox");
                FieldInfo store = EofF(g.GetType(), "mStoredHoneyInfo"), alarm = EofF(g.GetType(), "mHoneyProductionAlarm");
                store.SetValue(g, Activator.CreateInstance(store.FieldType));
                g.RemoveAlarm((AlarmHandle)alarm.GetValue(g));
                h = g.AddAlarm(300f, TimeUnit.Minutes, EofNothing, "eaon", AlarmType.NeverPersisted);
                alarm.SetValue(g, h);
                EofVoid make = EofCall(g, "ProduceHoney");
                for (int i = 0; i < 40 && (AlarmHandle)alarm.GetValue(g) == h; i++) make();
                if ((AlarmHandle)alarm.GetValue(g) == h) throw new McpException("setup: the hive did not get full");
                bug = g.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                return "the hive is full with " + ((ICollection)store.GetValue(g)).Count + ", its honey alarm still runs " + bug;
            }
            finally { if (g != null) g.RemoveAlarm(h); EofGoneNow(g); }
        }

        // A visit to a rabbit hole and a play with a sprinkler end before their alarm.
        static string EofTeardown(out bool bug)
        {
            Sim npc = EofNpc();
            RabbitHole hole = null;
            foreach (RabbitHole x in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (x.LotCurrent != null && !x.LotCurrent.IsWorldLot) { hole = x; break; }
            if (hole == null) throw new McpException("setup: no rabbit hole in this town");
            GameObject spr = null;
            AlarmHandle h1 = AlarmHandle.kInvalidHandle, h2 = h1;
            try
            {
                InteractionInstance visit = RabbitHole.EnterAndExitRabbitHole.Singleton.CreateInstance(hole, npc, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                h1 = hole.AddAlarm(300f, TimeUnit.Minutes, EofNothing, "eaon", AlarmType.NeverPersisted);
                EofF(visit.GetType(), "mFinishedAlarm").SetValue(visit, h1);
                string e1 = EofTry(visit.Cleanup);

                spr = EofMake("Sprinkler");
                Type play = spr.GetType().GetNestedType("PlayWithSprinkler", kEof);
                InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(play.GetNestedType("Definition", kEof), true);
                InteractionInstance p = def.CreateInstance(spr, npc, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                h2 = EofHome().AlarmManager.AddAlarm(300f, TimeUnit.Minutes, EofNothing, "eaon", AlarmType.NeverPersisted, null);
                EofF(p.GetType(), "mJumpAlarm").SetValue(p, h2);
                string e2 = EofTry(p.Cleanup);

                bool a = hole.GetTimeLeft(h1, TimeUnit.Minutes) > 0f, b = EofHome().AlarmManager.GetTimeLeft(h2, TimeUnit.Minutes) > 0f;
                bug = a || b;
                return "the visit is over, its alarm still runs " + a + (e1 == null ? "" : " (" + e1 + ")") + "; the play with the sprinkler is over, its alarm still runs " + b + (e2 == null ? "" : " (" + e2 + ")");
            }
            finally { hole.RemoveAlarm(h1); EofHome().AlarmManager.RemoveAlarm(h2); EofGoneNow(spr); }
        }

        // Two objects are deleted; whoever follows an object is told by GameObject.Dispose, which also ends its alarms.
        static EofRead EofDispose(string n1, string n2)
        {
            GameObject[] g = new GameObject[2];
            int[] told = new int[2];
            g[0] = EofPlace(n1);
            g[1] = EofPlace(n2);
            g[0].ObjectDisposed += delegate { told[0]++; };
            g[1].ObjectDisposed += delegate { told[1]++; };
            g[0].Destroy();
            g[1].Destroy();
            return delegate(out bool bug)
            {
                bug = false;
                if (!g[0].HasBeenDestroyed || !g[1].HasBeenDestroyed) return null;
                bug = told[0] == 0 || told[1] == 0;
                return "deleted; those who follow the object were told: " + n1 + " " + (told[0] > 0) + ", " + n2 + " " + (told[1] > 0);
            };
        }

        static Dictionary<ulong, Trait> EofTraits(TraitManager tm) { return (Dictionary<ulong, Trait>)EofF(typeof(TraitManager), "mValues").GetValue(tm); }

        // A Sim loses a trait that listens to events.
        static string EofListener(out bool bug)
        {
            Sim s = EofNpc();
            TraitManager tm = s.TraitManager;
            Trait t = null;
            foreach (TraitNames n in new TraitNames[] { TraitNames.CouchPotato, TraitNames.Evil, TraitNames.AntiTV, TraitNames.Loser, TraitNames.ComputerWhiz })
            {
                if (tm.HasElement(n)) continue;
                Trait x = TraitManager.GetTraitFromDictionary(n);
                if (x != null && x.AddListenerFunction != null) { t = x; break; }
            }
            if (t == null) throw new McpException("setup: no trait with a listener is free for " + s.FullName);
            EofTraits(tm).Add((ulong)t.Guid, t);
            t.TraitListener = (TraitListener)t.AddListenerFunction.Invoke(null, new object[] { s });
            List<EventListener> ears = new List<EventListener>((IEnumerable<EventListener>)EofF(typeof(TraitListener), "mListeners").GetValue(t.TraitListener));
            if (ears.Count == 0) throw new McpException("setup: the trait " + t.Guid + " has no listener");
            tm.RemoveElement((ulong)t.Guid);
            int left = 0;
            foreach (EventListener e in ears) if (EventTracker.ContainsListener(e)) { left++; EventTracker.RemoveListener(e); }
            bug = left > 0;
            return "lost the trait " + t.Guid + " (has it now " + tm.HasElement(t.Guid) + "), " + left + " of its " + ears.Count + " listeners still listen";
        }

        // A Sim loses a trait of a pack that is not there.
        static string EofTraitNull(out bool bug)
        {
            Sim s = EofNpc();
            TraitManager tm = s.TraitManager;
            const ulong missing = 0xEA0E0E0E0E0E0001;
            Dictionary<ulong, Trait> v = EofTraits(tm);
            try
            {
                v[missing] = TraitManager.GetTraitFromDictionary(TraitNames.Evil);
                string err = EofTry(delegate { tm.RemoveElement(missing); });
                bug = err != null || v.ContainsKey(missing);
                return "an unknown trait is removed: " + (err ?? "no error") + ", the Sim still has it " + v.ContainsKey(missing);
            }
            finally { v.Remove(missing); }
        }

        // The houseboat question to a Sim at home, asked by one who has no home.
        static string EofPort(out bool bug)
        {
            Sim no = null, home = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!x.IsHuman) continue;
                if (no == null && x.LotHome == null) no = x;
                if (home == null && x.LotHome != null && x.LotCurrent == x.LotHome) home = x;
            }
            if (no == null || home == null) throw new McpException("setup: a Sim without a home " + (no != null) + ", a Sim at home " + (home != null));
            bool ans = false;
            GreyedOutTooltipCallback tip = null;
            string err = EofTry(delegate { ans = SocialTest.AskToChangePortTest(no, home, null, false, ref tip); });
            bug = err != null;
            return "a Sim without a home asks about the port: " + (err ?? "answer " + ans);
        }

        // Two great lectures by the same Sim.
        static string EofLecture(out bool bug)
        {
            Sim s = EofNpc();
            Lot lot = s.LotCurrent ?? LotManager.GetWorldLot();
            object saved = EofF(typeof(Lot), "mSavedData").GetValue(lot);
            List<ReactionBroadcaster> all = (List<ReactionBroadcaster>)EofF(saved.GetType(), "mReactions").GetValue(saved);
            List<ReactionBroadcaster> was = new List<ReactionBroadcaster>(all);
            Education.BeIntrigueing(s);
            int one = all.Count - was.Count;
            Education.BeIntrigueing(s);
            int two = all.Count - was.Count;
            foreach (ReactionBroadcaster b in new List<ReactionBroadcaster>(all)) if (!was.Contains(b)) b.Dispose();
            if (one < 1) throw new McpException("setup: the lecture started no broadcaster");
            bug = two > 1;
            return "broadcasters after one lecture " + one + ", after two " + two;
        }

        // A betrayal by somebody who is not in the world is told to a Sim of the player.
        static string EofBetrayed(out bool bug)
        {
            Sim victim = Sim.ActiveActor;
            SimDescription naughty = null;
            foreach (SimDescription d in Household.EverySimDescription())
                if (d.CreatedSim == null && d.IsHuman && d.YoungAdultOrAbove && d.Household != victim.Household && !d.IsDead) { naughty = d; break; }
            if (naughty == null) throw new McpException("setup: everybody of this town is in the world");
            BuffBetrayed.BuffInstanceBetrayed i = new BuffBetrayed.BuffInstanceBetrayed(BuffManager.BuffDictionary[(ulong)BuffNames.Betrayed].mBuff, BuffNames.Betrayed, 0, 100f);
            string err = EofTry(delegate { i.ShowTNSAndBreakUp(victim, naughty); });
            bug = err != null;
            return "betrayed by a Sim who is not in the world: " + (err ?? "told, the moodlet has " + i.mTimeoutCount + " minutes left");
        }

        // The topic tests, called the way EA's topics call them, for a Sim who is not in the world.
        static string EofTopic(out bool bug)
        {
            SimDescription gone = null, here = Sim.ActiveActor.SimDescription;
            foreach (SimDescription d in Household.EverySimDescription()) if (d.CreatedSim == null && d.IsHuman && d.YoungAdultOrAbove && !d.IsDead) { gone = d; break; }
            if (gone == null) throw new McpException("setup: everybody of this town is in the world");
            FieldInfo fn = EofF(typeof(ActiveTopicData), "TestFunction");
            List<string> done = new List<string>(), threw = new List<string>();
            foreach (ActiveTopicData d in ((IDictionary<string, ActiveTopicData>)EofF(typeof(ActiveTopicData), "sData").GetValue(null)).Values)
            {
                MethodInfo m = d == null ? null : fn.GetValue(d) as MethodInfo;
                if (m == null || done.Contains(m.Name) || m.Name != "HasGettingMarriedTopic" && m.Name != "HasJournalismCareer" && m.Name != "HasLawEnforcementCareer" && m.Name != "IsCurrentlyScuba") continue;
                done.Add(m.Name);
                object[] args = m.Name == "HasGettingMarriedTopic" ? new object[] { here, gone } : new object[] { gone, here };
                string err = EofTry(delegate { m.Invoke(null, args); });
                if (err != null) threw.Add(m.Name + " " + err);
            }
            if (done.Count == 0) throw new McpException("setup: no topic uses these tests");
            bug = threw.Count > 0;
            return done.Count + " topic tests for a Sim who is not in the world, errors: " + (threw.Count == 0 ? "none" : string.Join(", ", threw.ToArray()));
        }

        // Two Sims of one home put on clothes from an expensive washer.
        static string EofLaundry(out bool bug)
        {
            Sim a = null, b = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.IsHuman && s.SimDescription.ChildOrAbove) { if (a == null) a = s; else if (b == null) b = s; }
            if (b == null) throw new McpException("setup: the active household needs two Sims");
            LaundryManager lm = EofHome().LaundryManager;
            string[] n = { "mMoodMultiplier", "mIsMoodMultiplierApplied", "mWasExpensiveDryerUsed" };
            object[] was = new object[3];
            for (int i = 0; i < 3; i++) was[i] = EofF(typeof(LaundryManager), n[i]).GetValue(lm);
            PairedListDictionary<ulong, float> kept = EofF(typeof(LaundryManager), "mFreshClothingTimeouts").GetValue(lm) as PairedListDictionary<ulong, float>;
            try
            {
                foreach (Sim s in new Sim[] { a, b })
                {
                    s.BuffManager.RemoveElement(BuffNames.FreshClothing);
                    if (kept != null) kept.Remove(s.SimDescription.SimDescriptionId);  // the time left of an earlier washing
                }
                EofF(typeof(LaundryManager), n[0]).SetValue(lm, 2f);
                EofF(typeof(LaundryManager), n[1]).SetValue(lm, false);
                EofF(typeof(LaundryManager), n[2]).SetValue(lm, false);
                int basis = BuffManager.BuffDictionary[(ulong)BuffNames.FreshClothing].EffectValue;
                LaundryManager.AddLaundryBuff(a);
                LaundryManager.AddLaundryBuff(b);
                BuffInstance x = a.BuffManager.GetElement(BuffNames.FreshClothing), y = b.BuffManager.GetElement(BuffNames.FreshClothing);
                if (x == null || y == null || basis == 0) throw new McpException("setup: no moodlet " + (x != null) + " " + (y != null) + ", basis " + basis);
                bug = y.mEffectValue < basis * 2;
                return "Fresh Clothing is worth " + basis + ", from this washer twice that; first Sim " + x.mEffectValue + ", second Sim " + y.mEffectValue;
            }
            finally
            {
                foreach (Sim s in new Sim[] { a, b }) s.BuffManager.RemoveElement(BuffNames.FreshClothing);
                for (int i = 0; i < 3; i++) EofF(typeof(LaundryManager), n[i]).SetValue(lm, was[i]);
            }
        }

        // The mouse goes over the moodlet of a midlife crisis whose time is up.
        static string EofMidlife(out bool bug)
        {
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x.IsHuman && x.SimDescription.Adult && x.SimDescription.MidlifeCrisisManager == null && x.Household != Household.ActiveHousehold && !x.BuffManager.HasElement(BuffNames.HavingAMidlifeCrisis)) { s = x; break; }
            if (s == null) throw new McpException("setup: no adult in the world");
            FieldInfo len = EofF(typeof(MidlifeCrisisManager), "kCrisisLength");
            object was = len.GetValue(null);
            try
            {
                s.SimDescription.MidlifeCrisisManager = (MidlifeCrisisManager)Activator.CreateInstance(typeof(MidlifeCrisisManager), kEof, null, new object[] { s.SimDescription, true }, null);
                s.BuffManager.AddElement(BuffNames.HavingAMidlifeCrisis, Origin.None);
                if (!s.BuffManager.HasElement(BuffNames.HavingAMidlifeCrisis)) throw new McpException("setup: no crisis for " + s.FullName);
                len.SetValue(null, 0f);
                float left = 0f;
                string err = "";
                try { left = MidlifeCrisisManager.GetMinutesLeft(s.SimDescription); }
                catch (NullReferenceException e) { if (("" + e.StackTrace).IndexOf("SuccessfulEnding") < 0) throw; err = ", with an error in EA's code for the end of a crisis"; }
                bug = err.Length > 0 || !s.BuffManager.HasElement(BuffNames.HavingAMidlifeCrisis);
                return "the tooltip asked for the time left (" + left + "), and that ended the crisis " + bug + err;
            }
            finally { len.SetValue(null, was); s.BuffManager.ForceRemoveBuff(BuffNames.HavingAMidlifeCrisis); s.SimDescription.MidlifeCrisisManager = null; }
        }

        // One minute of copying from today's and from old homework.
        static string EofHomework(out bool bug)
        {
            Sim s = EofNpc();
            Homework mine = null, other = null;
            try
            {
                mine = (Homework)EofMake(typeof(Homework).FullName);
                other = (Homework)EofMake(typeof(Homework).FullName);
                mine.OwningSimDescription = s.SimDescription;
                other.OwningSimDescription = Sim.ActiveActor.SimDescription;
                Type copy = typeof(Homework).GetNestedType("CopyHomework", kEof);
                InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(copy.GetNestedType("Definition", kEof), true);
                InteractionInstance i = def.CreateInstance(other, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                EofF(copy, "mMyHomework").SetValue(i, mine);
                EofLoop loop = (EofLoop)Delegate.CreateDelegate(typeof(EofLoop), i, copy.GetMethod("LoopDel", kEof));  // bind-ok: EA's method, swapped or not
                InteractionInstance.LoopData d = new InteractionInstance.LoopData();
                d.mDeltaTime = 1f;
                float[] got = new float[2];
                for (int k = 0; k < 2; k++)
                {
                    other.IsOld = k == 1;
                    mine.PercentComplete = 0f;
                    loop(null, d);
                    got[k] = mine.PercentComplete;
                }
                if (got[0] <= 0f) throw new McpException("setup: copying made no progress");
                bug = got[1] > got[0] * 0.75f;
                return "a minute of copying: " + got[0].ToString("0.###") + " percent from today's homework, " + got[1].ToString("0.###") + " from old homework (tuned to x" + EofF(typeof(Homework), "kCopyingMultiplierOld").GetValue(null) + " against x" + EofF(typeof(Homework), "kCopyingMultiplier").GetValue(null) + ")";
            }
            finally { EofGoneNow(mine); EofGoneNow(other); }
        }

        // An object is reset that still lists a Sim who is gone.
        static EofRead EofGone()
        {
            Sim victim = EofNpc();
            string name = victim.FullName;
            GameObject g = EofMake("BookWritten");
            victim.Destroy();
            return delegate(out bool bug)
            {
                bug = false;
                if (!victim.HasBeenDestroyed) return null;
                ((IScriptLogic)victim).Proxy = null;  // as ScriptProxy leaves an object whose creation failed
                g.ReferenceList.Add(victim);
                string err = EofTry(g.SetObjectToReset);
                bug = err != null;
                EofGoneNow(g);
                return "an object that still lists a Sim who is gone is reset: " + (err ?? "no error");
            };
        }
    }
}
