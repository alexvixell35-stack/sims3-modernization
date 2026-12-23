using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro for docs/12361: ops start, step, read, undo. "start" prepares the run, every "step" carries it on until it has to wait
    // (done = true at the end), "read" prints "birdeatennotice force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". The controls are
    // made in every run and no counter may move in them: one that goes wrong ends the run with "error"; an error that begins with "setup:"
    // says nothing about the fix. Notices are only counted, never closed. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceBirdEaten() { Dispatcher.Register("birdeatennotice_force", PlffBird); }

        const BindingFlags kPlffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kPlffSlot = 118341;
        const ulong kPlffCage = 0x98AB52, kPlffTree = 0x98ABF3;  // OBJD instances in Pets' FullBuild0_p10, group 0x48000000 (read on disk)
        delegate void PlffBack();

        static IEnumerator<string> sPlffRun;
        static string sPlffState, sPlffError, sPlffWhat;
        static bool sPlffDone, sPlffBug, sPlffGood;
        static int sPlffWould, sPlffFixed;
        static int[] sPlffBase;
        static readonly List<PlffBack> sPlffBack = new List<PlffBack>();  // what undo has to take back, the newest first

        // The bird under test, the notices that show it and the large-bird events about it.
        static Bird sPlffPet;
        static ObjectGuid sPlffId;
        static readonly List<object> sPlffNotes = new List<object>();
        static int sPlffEvents;

        static object PlffBird(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = PlffUndo(); return r; }
            if (op == "start") { PlffUndo(); sPlffRun = PlffCases().GetEnumerator(); op = "step"; }
            if (op == "step")
            {
                if (sPlffRun != null)
                {
                    try
                    {
                        if (sPlffRun.MoveNext()) sPlffState = sPlffRun.Current;
                        else { sPlffRun = null; sPlffDone = true; sPlffState = "done"; }
                    }
                    catch (Exception e) { sPlffRun = null; sPlffError = sPlffState + ": " + e.Message; }
                }
                r["done"] = sPlffDone; r["state"] = sPlffState;
                if (sPlffError != null) r["error"] = sPlffError;
                return r;
            }
            if (op != "read") throw new McpException("birdeatennotice_force: op start|step|read|undo");
            if (!sPlffDone) throw new McpException("birdeatennotice_force: the run is not finished: " + (sPlffError ?? sPlffState));
            string verdict = sPlffBug && !sPlffGood && sPlffWould == 2 && sPlffFixed == 0 ? "BROKEN" : sPlffGood && !sPlffBug && sPlffFixed == 2 && sPlffWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = "birdeatennotice force (switch " + (ModOn("birdeatennotice") == true ? "on" : "off") + "): " + sPlffWhat + "; controls ok; would " + sPlffWould + ", fixed " + sPlffFixed + "; verdict: " + verdict;
            return r;
        }

        static int PlffUndo()
        {
            int n = sPlffBack.Count;
            for (int i = n - 1; i >= 0; i--)
                try { sPlffBack[i](); }
                catch (Exception e) { sAsyncLog.Add("bird eaten undo: " + e.Message); }
            sPlffBack.Clear();
            sPlffNotes.Clear();
            sPlffRun = null; sPlffState = "not started"; sPlffError = null; sPlffWhat = null; sPlffBase = null; sPlffPet = null;
            sPlffDone = sPlffBug = sPlffGood = false; sPlffWould = sPlffFixed = sPlffEvents = 0;
            return n;
        }

        static int PlffMoved(int which)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPlffSlot + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (sPlffBase == null) sPlffBase = (int[])c.Clone();
            return c[kPlffSlot + which] - sPlffBase[kPlffSlot + which];
        }

        static void PlffControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name + " (messages " + sPlffNotes.Count + ", events " + sPlffEvents + ")");
            if (PlffMoved(0) != 0 || PlffMoved(1) != 0 || PlffMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        static ListenerAction PlffHeard(Event e)
        {
            if (sPlffPet != null && e.TargetObject == sPlffPet) sPlffEvents++;
            return ListenerAction.Keep;
        }

        // Notes every notice with the bird's picture, each one once, also when it has gone from the screen by the next look.
        static void PlffLook()
        {
            FieldInfo two = typeof(StyledNotification).GetField("mIDTwo", kPlffAll), all = typeof(NotificationManager).GetField("mNotifications", kPlffAll);
            if (two == null || all == null || NotificationManager.Instance == null) throw new McpException("setup: the game's notices can't be read");
            foreach (IEnumerable list in ((IDictionary)all.GetValue(NotificationManager.Instance)).Values)
                foreach (object n in list)
                    if (n is StyledNotification && ((ObjectGuid)two.GetValue(n)).Value == sPlffId.Value && !sPlffNotes.Contains(n)) sPlffNotes.Add(n);
        }

        static IEnumerable<string> PlffRest(string what)
        {
            for (int i = 0; i < 4; i++) { PlffLook(); yield return what; }  // our number of looks, one second apart
            PlffLook();
        }

        static BirdCage PlffPlace(ulong objd, Lot home)
        {
            BirdCage c = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(objd, 0x319E4F1Du, 0x48000000u)) as BirdCage;
            if (c == null) throw new McpException("setup: the game makes no bird cage (Pets is not installed)");
            sPlffBack.Add(delegate { if (!c.HasBeenDestroyed) c.Destroy(); });
            FrspPlace(c, home.EntryPoint(), false);
            c.AddToWorld();
            return c;
        }

        // Puts a fresh bird of that size into the cage, as EA's inventory step does; it belongs to the played household.
        static void PlffPut(BirdCage cage, MinorPetTypes size, Lot home)
        {
            Bird b = null;
            foreach (KeyValuePair<MinorPetSpecies, MinorPetData> d in MinorPet.sData)
                if (d.Value.MinorPetType == size) { b = MinorPet.Make(d.Key, true, false) as Bird; if (b != null) break; }
            if (b == null) throw new McpException("setup: the game makes no bird of the size " + size);
            sPlffBack.Add(delegate { if (!b.HasBeenDestroyed) b.Destroy(); });
            b.SetOwnerLot(home);
            b.ParentToSlot(cage, cage.PetContainmentSlot);
            b.StartBehaviorSMC(false);
            if (cage.Pet != b || b.IsDead) throw new McpException("setup: the bird is not in the " + cage.GetType().Name);
            sPlffPet = b; sPlffId = b.ObjectId; sPlffNotes.Clear(); sPlffEvents = 0;
        }

        static void PlffChance(float chance)
        {
            FieldInfo f = typeof(BirdCage.Attack).GetField("kCatCatchesBirdInTreeChance", kPlffAll);
            if (f == null) throw new McpException("setup: EA's catch chance is not there");
            object ea = f.GetValue(null);
            f.SetValue(null, new float[] { chance, chance });
            sPlffBack.Add(delegate { f.SetValue(null, ea); });
        }

        // EA's order and the step its animation calls when the paw comes down.
        static void PlffSwipe(Sim cat, BirdCage cage)
        {
            BirdCage.Attack i = BirdCage.Attack.Singleton.CreateInstance(cage, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as BirdCage.Attack;
            if (i == null) throw new McpException("setup: EA makes no Attack order");
            i.CatSwipesAtBirdCallback(null, null);
            i.Cleanup();
        }

        static Sim PlffCat()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.LotHome == null || s.Household == null || s.Household.IsSpecialHousehold || s.Service != null) continue;
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (d == null) throw new McpException("setup: the game made no cat (Pets is not installed)");
                s.Household.Add(d);
                Sim cat = d.Instantiate(s.Position);
                sPlffBack.Add(delegate { if (cat != null && !cat.HasBeenDestroyed) cat.Destroy(); if (d.Household != null) d.Household.Remove(d); d.Dispose(); });
                if (cat == null) throw new McpException("setup: the cat did not appear");
                cat.InteractionQueue.CancelAllInteractions();
                cat.Autonomy.IncrementAutonomyDisabled();
                return cat;
            }
            throw new McpException("setup: no resident for the test cat");
        }

        static IEnumerable<string> PlffCases()
        {
            sPlffState = "setup";
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null || PlumbBob.SelectedActor == null) throw new McpException("setup: no played household with a home");
            int family = home.Household.Sims.Count;
            EventListener ear = EventTracker.AddListener(EventTypeId.kLargeBirdDied, PlffHeard);
            sPlffBack.Add(delegate { EventTracker.RemoveListener(ear); });
            Sim cat = PlffCat();
            BirdCage tree = PlffPlace(kPlffTree, home), cage = PlffPlace(kPlffCage, home);
            yield return "the tree, the cage and the cat are there";

            PlffMoved(0);
            PlffPut(tree, MinorPetTypes.BirdLarge, home);
            PlffChance(0f);
            PlffSwipe(cat, tree);
            foreach (string w in PlffRest("the cat misses")) yield return w;
            PlffControl("a bird the cat misses lives and nothing is said", !sPlffPet.IsDead && sPlffNotes.Count == 0 && sPlffEvents == 0);
            sPlffPet.Destroy();
            yield return "the first bird is taken away";

            PlffPut(cage, MinorPetTypes.BirdLarge, home);
            if (cage.DoorIsOpen) throw new McpException("setup: the new cage is open");
            sPlffPet.FinalizeDeath(false);  // EA's own case, in the order's loop at the closed cage
            foreach (string w in PlffRest("a bird died of fright in the closed cage")) yield return w;
            PlffControl("EA's own case at the closed cage: one message, one event for each of " + family, sPlffPet.IsDead && sPlffNotes.Count == 1 && sPlffEvents == family);
            sPlffPet.Destroy();
            yield return "the second bird is taken away";

            PlffChance(1f);
            PlffPut(tree, MinorPetTypes.BirdLarge, home);
            Bird large = sPlffPet;
            PlffSwipe(cat, tree);
            if (!large.IsDead) throw new McpException("setup: the cat did not catch the large bird");
            foreach (string w in PlffRest("the large bird is eaten")) yield return w;
            int notes = sPlffNotes.Count, events = sPlffEvents;
            bool gone = large.HasBeenDestroyed;

            cage.IsOpen = true;
            PlffPut(cage, MinorPetTypes.BirdSmall, home);
            Bird small = sPlffPet;
            PlffSwipe(cat, cage);
            if (!small.IsDead) throw new McpException("setup: the cat did not catch the small bird");
            foreach (string w in PlffRest("the small bird is eaten")) yield return w;
            int notes2 = sPlffNotes.Count, events2 = sPlffEvents;

            sPlffWould = PlffMoved(0); sPlffFixed = PlffMoved(1);
            if (PlffMoved(2) != 0) throw new McpException("errors counted: " + PlffMoved(2));
            if (events2 != 0) throw new McpException("control failed: a small bird sent " + events2 + " large-bird events");
            sPlffBug = notes == 0 && events == 0 && notes2 == 0;
            sPlffGood = notes == 1 && events == family && notes2 == 1;
            sPlffWhat = "large bird eaten in the tree: messages " + notes + ", events " + events + " for a family of " + family + ", bird gone " + gone + "; small bird eaten in the open cage: messages " + notes2 + ", large-bird events " + events2;
        }
    }
}
