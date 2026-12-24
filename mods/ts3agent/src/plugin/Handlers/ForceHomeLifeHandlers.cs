using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12277 (one agent step per switch; ops setup|trigger|read|undo, for the save test census; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The Sims and the cat are made by the setup and deleted by the undo. The repro's buy_object steps put a stereo or a computer on
    // the home lot; the fireplace is made by the setup.
    public static partial class Handlers
    {
        static void RegisterForceHomeLife()
        {
            Dispatcher.Register("putdownherefirst_force", delegate (Args a) { return FhlfRun(a, 0); });
            Dispatcher.Register("petputdownfirst_force", delegate (Args a) { return FhlfRun(a, 1); });
            Dispatcher.Register("coldfireplace_force", delegate (Args a) { return FhlfRun(a, 2); });
            Dispatcher.Register("hackcancel_force", delegate (Args a) { return FhlfRun(a, 3); });
            Dispatcher.Register("forumreplyfirst_force", delegate (Args a) { return FhlfRun(a, 4); });
        }

        static readonly string[] kFhlfSwitch = { "putdownherefirst", "petputdownfirst", "coldfireplace", "hackcancel", "forumreplyfirst" };
        const int kFhlfFirstSlot = 115943;
        const float kFhlfFar = 2.5f;  // the test's own limit: this far from the chosen spot is somewhere else
        const BindingFlags kFhlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void FhlfVoidFn();
        static int[] sFhlfBase;
        static bool sFhlfSet, sFhlfBug;
        static string sFhlfWhat;
        static readonly List<Sim> sFhlfSims = new List<Sim>();  // the grown Sim, then the toddler or the cat
        static Vector3 sFhlfSpot;
        static InteractionInstance sFhlfWaits;
        static bool sFhlfWaitsRan;
        static Stereo sFhlfStereo;
        static Fireplace sFhlfFire;
        static Computer sFhlfComputer;
        static Lot sFhlfClub;
        static DateAndTime sFhlfLast;
        static bool sFhlfCancelled, sFhlfMine;  // sFhlfMine: the fireplace was made by the setup
        static string sFhlfHackLine;  // what the hack left, read in the minute it was over
        static int sFhlfPicks;

        static T FhlfHome<T>() where T : GameObject
        {
            foreach (T t in Household.ActiveHousehold.LotHome.GetObjects<T>()) if (t.InWorld && !t.HasBeenDestroyed) return t;
            throw new McpException("setup: no " + typeof(T).Name + " on the home lot (the repro's buy_object step buys one)");
        }

        static void FhlfTo(Sim s, Vector3 near)
        {
            Vector3 at = near, to = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) throw new McpException("setup: no room for " + s.FirstName);
            s.SetPosition(at); s.SetForward(to);
        }

        static Sim FhlfMember(SimDescription d, string name, Vector3 near)
        {
            if (d == null) throw new McpException("setup: the game made no " + name);
            d.FirstName = name;
            d.LastName = Household.ActiveHousehold.Name;
            Household.ActiveHousehold.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) { Household.ActiveHousehold.RemoveSimKeepHousehold(d); d.Dispose(); throw new McpException("setup: " + name + " did not appear"); }
            sFhlfSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            FhlfTo(s, near);
            return s;
        }

        static Sim FhlfHuman(CASAgeGenderFlags age, string name, Vector3 near)
        {
            return FhlfMember(Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), name, near);
        }

        static readonly InteractionPriority kFhlfUser = new InteractionPriority(InteractionPriorityLevel.UserDirected);

        static InteractionInstance FhlfAt(InteractionDefinition d, Sim a, Vector3 at)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, Terrain.Singleton), a, kFhlfUser, false, true, InteractionInstance.CreateFakeGameObjectHit(at));
            return d.CreateInstanceFromParameters(ref p);
        }

        // A free spot that the Sim can walk to, 5 to 8 m away.
        static Vector3 FhlfFindSpot(Sim a, Sim held)
        {
            for (int i = 0; i < 16; i++)
            {
                float turn = i * (float)Math.PI / 4f, far = i < 8 ? 6f : 8f;
                Vector3 at = a.Position + new Vector3(far * (float)Math.Sin(turn), 0f, far * (float)Math.Cos(turn)), to = Vector3.UnitZ;
                at = World.SnapToFloor(at);
                if (!GlobalFunctions.FindGoodLocationNearby(held, ref at, ref to)) continue;
                float d = (at - a.Position).Length();
                if (d > 5f && d < 10f && LotManager.GetLotAtPoint(at) == a.LotCurrent && a.CreateRoute().IsPointRoutable(at)) return at;
            }
            throw new McpException("setup: no free spot 5 to 10 m from the Sim");
        }

        // "Turn on" at the stereo: an order of EA's that needs free hands (its tuning allows nothing in the arms).
        static InteractionInstance FhlfTurnOn(Sim a)
        {
            Type t = typeof(Stereo).GetNestedType("TurnOnInteraction", BindingFlags.NonPublic | BindingFlags.Public).GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(t, new object[] { FavoriteMusicType.Pop, false });
            return d.CreateInstanceWithCallbacks(sFhlfStereo, a, kFhlfUser, false, true, null, delegate (Sim s, float f) { sFhlfWaitsRan = true; }, null);
        }

        // All fireplaces and fire pits of the town, for the save test: without room at home the test's own stands on another lot.
        static string FhlfCensus()
        {
            int all = 0, lit = 0, cold = 0;
            foreach (Fireplace f in Sims3.Gameplay.Queries.GetObjects<Fireplace>())
            {
                if (f == null || !f.InWorld || f.HasBeenDestroyed) continue;
                all++;
                if (f.IsLit) lit++; else if (FhlfAlarm(f)) cold++;
            }
            if (all == 0) throw new McpException("setup: no fireplace in the world");
            return "fireplaces " + all + ", lit " + lit + ", out with a fire-danger alarm " + cold;
        }

        static bool FhlfAlarm(Fireplace f) { return (AlarmHandle)typeof(Fireplace).GetField("mCatchOnFireHandle", kFhlfAll).GetValue(f) != AlarmHandle.kInvalidHandle; }

        static void FhlfFire(string what)
        {
            ((FhlfVoidFn)Delegate.CreateDelegate(typeof(FhlfVoidFn), sFhlfFire, typeof(Fireplace).GetMethod(what, kFhlfAll)))();  // bind-ok: EA's concrete method, not swapped by us
        }

        static object FhlfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFhlfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FhlfUndo(); sFhlfSet = true; FhlfSetup(part); return r; }
            if (op == "census") { FhlfForget(); r["line"] = sw + " census: " + FhlfCensus(); return r; }  // another world after a load: nothing is undone
            if (op == "undo") { r["undone"] = sFhlfSet; FhlfUndo(); return r; }
            if (!sFhlfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int ws = kFhlfFirstSlot + 3 * part;
            if (c == null || c.Length <= ws + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFhlfBase = (int[])c.Clone(); FhlfTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo|census");
            if (sFhlfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            FhlfRead(part);
            int would = c[ws] - sFhlfBase[ws], fixd = c[ws + 1] - sFhlfBase[ws + 1], err = c[ws + 2] - sFhlfBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || would == 0 ? "NOBUG" : fixd == 0 && sFhlfBug ? "BROKEN" : fixd > 0 && !sFhlfBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFhlfWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FhlfSetup(int part)
        {
            if (part < 2)
            {
                sFhlfStereo = FhlfHome<Stereo>();
                if (sFhlfStereo.Repairable.Broken) sFhlfStereo.Repairable.ForceRepaired(null);
                foreach (Stereo s in Household.ActiveHousehold.LotHome.GetObjects<Stereo>()) if (s.IsTurnedOn()) s.TurnOff();
                Sim a = FhlfHuman(CASAgeGenderFlags.YoungAdult, "Carrier", sFhlfStereo.Position);
                Sim held = part == 0 ? FhlfHuman(CASAgeGenderFlags.Toddler, "Toddler", a.Position)
                    : FhlfMember(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat), "Cat", a.Position);
                InteractionDefinition up = part == 0 ? PickUpChild.Singleton : Sim.PickUpPet.Singleton;
                if (part == 1) Relationship.Get(a, held, true).LTR.SetLiking(80f);  // our number: a cat that does not know her refuses to be picked up
                if (!a.InteractionQueue.Add(up.CreateInstance(held, a, kFhlfUser, false, true))) throw new McpException("setup: the Sim can't pick up the " + held.FirstName);
            }
            else if (part == 2)
            {
                Lot home = Household.ActiveHousehold.LotHome;
                foreach (Fireplace f in home.GetObjects<Fireplace>()) if (f.InWorld && !f.HasBeenDestroyed && f.Upgradable != null) { sFhlfFire = f; break; }
                if (sFhlfFire == null)
                {
                    // a base game fireplace by its resource key: the buy catalogue does not sell it, build mode does
                    sFhlfFire = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x3CD, 0x319E4F1D, 0)) as Fireplace;
                    if (sFhlfFire == null)  // or one like another in town
                        foreach (Fireplace f in Sims3.Gameplay.Queries.GetObjects<Fireplace>())
                        {
                            if (f == null || f.HasBeenDestroyed || !f.InWorld || f.Upgradable == null) continue;
                            sFhlfFire = GlobalFunctions.CreateObjectOutOfWorld(f.GetResourceKey()) as Fireplace;
                            if (sFhlfFire != null) break;
                        }
                    if (sFhlfFire != null)
                    {
                        sFhlfMine = true;
                        FrspPlace(sFhlfFire, home.GetCenterPosition(), true);
                        sFhlfFire.AddToWorld();
                        if (!sFhlfFire.InWorld) throw new McpException("setup: the new fireplace is not in the world");
                    }
                    else  // one that stands somewhere in town, cold and without an upgrade; undo leaves it so
                        foreach (Fireplace f in Sims3.Gameplay.Queries.GetObjects<Fireplace>())
                            if (f.InWorld && !f.HasBeenDestroyed && !f.InUse && !f.IsLit && f.Upgradable != null && f.Upgradable.CurrentUpgrade == Upgrade.None) { sFhlfFire = f; break; }
                    if (sFhlfFire == null) throw new McpException("setup: the game made no fireplace, and no lot in town has a cold one without an upgrade");
                }
                if (sFhlfFire.IsLit) FhlfFire("StopFire");
                if (sFhlfFire.Upgradable == null) throw new McpException("setup: the fireplace has no upgrades");
                sFhlfFire.Upgradable.CurrentUpgrade = Upgrade.None;
            }
            else if (part == 3)
            {
                sFhlfComputer = FhlfHome<Computer>();
                if (sFhlfComputer.Repairable != null && sFhlfComputer.Repairable.Broken) sFhlfComputer.Repairable.ForceRepaired(null);
                Sim a = FhlfHuman(CASAgeGenderFlags.YoungAdult, "Hacker", sFhlfComputer.Position);
                a.TraitManager.AddElement(TraitNames.ComputerWhiz);
                if (!a.HasTrait(TraitNames.ComputerWhiz)) throw new McpException("setup: the Sim is no Computer Whiz");
                foreach (VelvetRopes v in Sims3.Gameplay.Queries.GetObjects<VelvetRopes>())
                    if (v.GetIntoVeneuTest() && !v.CanSimEnter(a.SimDescription, false) && !v.LotCurrent.IsWorldLot) { sFhlfClub = v.LotCurrent; break; }
                if (sFhlfClub == null) throw new McpException("setup: no club in this world that refuses the Sim");
            }
            else FhlfHuman(CASAgeGenderFlags.YoungAdult, "Poster", Household.ActiveHousehold.LotHome.GetCenterPosition());
        }

        // SIMULATED: nobody walks and the queue never gets to work. "Put down here" stands on the empty list as the running order, one order waits
        // behind it, EA's own order is run by a direct call, and the place where the real put-down went is read. The list is empty again before
        // this step ends.
        static void FhlfPetPlace(Sim a, Sim cat)
        {
            InteractionQueue q = a.InteractionQueue;
            List<InteractionInstance> list = (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kFhlfAll).GetValue(q);
            FieldInfo locked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kFhlfAll);
            object was = locked.GetValue(q);
            InteractionInstance here = FhlfAt(Sim.PutDownPetHere.Singleton, a, sFhlfSpot);
            int down = -1, waits = -1, n;
            bool right = false;
            try
            {
                list.Add(here);
                list.Add(sFhlfWaits);
                locked.SetValue(q, true);  // as while an order runs
                here.RunInteractionWithoutCleanup();
                n = list.Count;
                for (int i = 0; i < n; i++)
                {
                    Sim.PutDownPet p = list[i] as Sim.PutDownPet;
                    if (p != null) { down = i; right = p.Target == cat && (p.Destination - here.GetTargetPosition()).Length() < 0.1f; }
                    if (object.ReferenceEquals(list[i], sFhlfWaits)) waits = i;
                }
            }
            finally { list.Clear(); locked.SetValue(q, was); }
            if (down < 0 || waits < 0 || n != 3 || !right) throw new McpException("control: an order is missing (put down at " + down + " for the cat and the spot " + right + ", the waiting one at " + waits + ", " + n + " orders)");
            sFhlfBug = down > waits;
            sFhlfWhat = "SIMULATED: EA's \"put down here\" run directly, the real put-down is number " + down + " on the list, the waiting order number " + waits;
        }

        static void FhlfTrigger(int part)
        {
            switch (part)
            {
                case 0:
                {
                    Sim a = sFhlfSims[0], child = sFhlfSims[1];
                    CarryingChildPosture arms = a.CarryingChildPosture;
                    if (arms == null || a.InteractionQueue.Count > 0) throw new McpException("setup: the Sim does not stand with the toddler yet (carrying " + (arms != null) + ", orders " + a.InteractionQueue.Count + ")");
                    sFhlfSpot = FhlfFindSpot(a, child);
                    // snuggles first: a running order that is done with the child in the arms. Not "Go here": EA drops that for any later order.
                    InteractionDefinition hug = (InteractionDefinition)typeof(PutDownChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.Snuggle").GetField("Singleton", kFhlfAll).GetValue(null);
                    InteractionInstance go = hug.CreateInstance(child, a, kFhlfUser, false, true);
                    sFhlfWaits = FhlfTurnOn(a);
                    if (!arms.Satisfies(go.PosturePreconditions, go.Target, arms.GetRequiredCheck()) || arms.Satisfies(sFhlfWaits.PosturePreconditions, sFhlfWaits.Target, arms.GetRequiredCheck()))
                        throw new McpException("setup: this game's tuning asks other things of the two orders");
                    if (!a.InteractionQueue.Add(go)) throw new McpException("setup: the order to snuggle is refused" + FrspWhy(go, a));
                    if (!a.InteractionQueue.Add(sFhlfWaits)) throw new McpException("setup: the order to turn on the stereo is refused" + FrspWhy(sFhlfWaits, a));
                    InteractionDefinition here = (InteractionDefinition)typeof(PutDownChild).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutDownChildHere").GetField("Singleton", kFhlfAll).GetValue(null);
                    InteractionInstance click = FhlfAt(here, a, sFhlfSpot);
                    if (!click.Test()) throw new McpException("setup: \"put down here\" is refused at that spot");
                    click.RunInteraction();  // an immediate order runs at the click
                    int down = -1, waits = -1, n = 0;
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList)
                    {
                        if (i is PutDownChild) down = n;
                        if (object.ReferenceEquals(i, sFhlfWaits)) waits = n;
                        n++;
                    }
                    if (down < 0 || waits < 0 || n != 3) throw new McpException("control: an order is missing (put down at " + down + ", the waiting one at " + waits + ", " + n + " orders)");
                    sFhlfBug = down > waits;
                    break;
                }
                case 1:
                {
                    Sim a = sFhlfSims[0], cat = sFhlfSims[1];
                    if (a.CarryingPetPosture == null && a.InteractionQueue.Count == 0 && sFhlfPicks < 4)  // our number
                    {
                        // the pick-up is over and the cat is on the floor (she refused, or the two did not meet): asked again
                        sFhlfPicks++;
                        cat.InteractionQueue.CancelAllInteractions();
                        a.InteractionQueue.Add(Sim.PickUpPet.Singleton.CreateInstance(cat, a, kFhlfUser, false, true));
                    }
                    if (a.CarryingPetPosture == null || a.InteractionQueue.Count > 0) throw new McpException("setup: the Sim does not stand with the cat yet (carrying " + (a.CarryingPetPosture != null) + ", orders " + a.InteractionQueue.Count + ", asked again " + sFhlfPicks + " times, cat: " + (cat.CurrentInteraction == null ? "no order" : cat.CurrentInteraction.GetType().Name) + ")");
                    sFhlfSpot = FhlfFindSpot(a, cat);
                    sFhlfWaits = FhlfTurnOn(a);
                    FhlfPetPlace(a, cat);
                    break;
                }
                case 2:
                {
                    Fireplace f = sFhlfFire;
                    bool on = ModOn("coldfireplace") == true;
                    // control: a fire that burns gets the alarm with the upgrade, in both arms, and loses it when it is put out
                    f.Upgradable.CurrentUpgrade = Upgrade.Fireproof;
                    FhlfFire("StartFire");
                    if (!f.IsLit || FhlfAlarm(f)) throw new McpException("setup: the fireproof fireplace does not burn, or has the alarm");
                    f.Upgradable.CurrentUpgrade = Upgrade.AutoLight;
                    if (!FhlfAlarm(f)) throw new McpException("control: the burning fireplace has no fire-danger alarm");
                    FhlfFire("StopFire");
                    if (f.IsLit || FhlfAlarm(f)) throw new McpException("control: the alarm goes on after the fire is out");
                    // the case
                    f.Upgradable.CurrentUpgrade = Upgrade.Fireproof;
                    f.Upgradable.CurrentUpgrade = Upgrade.AutoLight;
                    sFhlfBug = FhlfAlarm(f);
                    sFhlfWhat = "upgrade changed from fireproof while the fire is out: fire-danger alarm " + sFhlfBug;
                    if (!on) break;  // EA's check could start a fire
                    // the same out of an old save
                    typeof(Fireplace).GetField("mCatchOnFireHandle", kFhlfAll).SetValue(f, f.AddAlarmRepeating(15f, TimeUnit.Minutes, f.CheckForObjectsToCatchOnFire, 15f, TimeUnit.Minutes, "Check For Objects To Catch On Fire", AlarmType.AlwaysPersisted));
                    f.CheckForObjectsToCatchOnFire();
                    bool old = FhlfAlarm(f);
                    if (old != sFhlfBug) throw new McpException("only one of the two: alarm after the upgrade " + sFhlfBug + ", an old one after its first check " + old);
                    sFhlfWhat += ", an old one after its first check " + old;
                    break;
                }
                case 3:
                {
                    Sim a = sFhlfSims[0];
                    sFhlfLast = a.TraitManager.LastTimeHackIntoClubListings;
                    InteractionInstance hack = Computer.HackOntoClubListing.Singleton.CreateInstance(sFhlfComputer, a, kFhlfUser, false, true);
                    List<object> picked = new List<object>();
                    picked.Add(sFhlfClub);
                    hack.SelectedObjects = picked;
                    if (!a.InteractionQueue.Add(hack)) throw new McpException("setup: the hack is refused");
                    sFhlfWaits = hack;
                    a.AddAlarmRepeating(1f, TimeUnit.Minutes, FhlfCancelHack, 1f, TimeUnit.Minutes, "ts3agent hackcancel", AlarmType.DeleteOnReset);
                    break;
                }
                case 4:
                {
                    Sim a = sFhlfSims[0];
                    if (Computer.ForumPosting.ForumPostings.ContainsKey(a.ObjectId)) throw new McpException("setup: the new Sim has posts");
                    for (int i = 0; i < 2; i++) Computer.ForumPosting.PostMessage(a, Computer.ForumPosting.PostingStyle.Troll, 0f);
                    List<Computer.ForumPosting> posts = Computer.ForumPosting.ForumPostings[a.ObjectId];
                    Computer.ForumPosting shown;
                    if (!Computer.ForumPosting.TryGetPosting(a, out shown) || shown != posts[0]) throw new McpException("control: with two waiting posts the first is not shown");
                    posts[1].HasResponses = true;
                    Computer.ForumPosting.TryGetPosting(a, out shown);
                    sFhlfBug = shown != posts[1];
                    posts[0].HasResponses = true;
                    Computer.ForumPosting.TryGetPosting(a, out shown);
                    if (shown != posts[0]) throw new McpException("control: with two replies the first is not shown");
                    sFhlfWhat = "two posts, the second has a reply: the reply is shown " + !sFhlfBug;
                    break;
                }
            }
        }

        // The player's cancel, once the Sim hacks (EA's order lasts 30 Sim minutes).
        static void FhlfCancelHack()
        {
            if (sFhlfWaits == null || sFhlfComputer == null || sFhlfSims.Count == 0) return;
            Sim a = sFhlfSims[0];
            if (sFhlfCancelled)
            {
                if (sFhlfHackLine != null || a.InteractionQueue.HasInteraction(sFhlfWaits)) return;
                // read at once. The list is asked itself: by day no bouncer stands there and CanSimEnter refuses everybody.
                bool cool = a.TraitManager.LastTimeHackIntoClubListings != sFhlfLast, opens = false;
                FieldInfo temp = typeof(VelvetRopes).GetField("mTempSimDescriptionIDs", kFhlfAll);
                foreach (VelvetRopes v in sFhlfClub.GetObjects<VelvetRopes>())
                {
                    List<ulong> ids = temp.GetValue(v) as List<ulong>;
                    if (ids != null && ids.Contains(a.SimDescription.SimDescriptionId)) opens = true;
                }
                sFhlfBug = cool;
                sFhlfHackLine = (cool == opens ? "" : "ONLY ONE ") + "cooldown " + cool + ", on the club's list " + opens + ", moodlet " + a.BuffManager.HasElement(BuffNames.FightThePower);
                return;
            }
            if (!object.ReferenceEquals(a.CurrentInteraction, sFhlfWaits) || Convert.ToInt32(typeof(Computer).GetField("mCurrentVideo", kFhlfAll).GetValue(sFhlfComputer)) != (int)Computer.VideoType.Hacking) return;
            sFhlfCancelled = true;
            a.InteractionQueue.CancelNthInteraction(0, false, ExitReason.UserCanceled);
        }

        static void FhlfRead(int part)
        {
            if (part == 0)
            {
                Sim a = sFhlfSims[0], held = sFhlfSims[1];
                if (a.CarryingChildPosture != null || a.CarryingPetPosture != null || held.Parent != null) throw new McpException("control: the " + held.FirstName + " is still in the arms (orders " + a.InteractionQueue.Count + ")");
                if (!sFhlfWaitsRan) throw new McpException("control: the waiting order has not run (still on the list " + a.InteractionQueue.HasInteraction(sFhlfWaits) + ")");
                float far = (held.Position - sFhlfSpot).Length();
                bool bug = far > kFhlfFar;
                if (bug != sFhlfBug) throw new McpException("only one of the two: put down behind the waiting order " + sFhlfBug + ", " + far.ToString("F1") + " m from the chosen spot");
                sFhlfBug = bug;
                sFhlfWhat = "the " + held.FirstName + " sits " + far.ToString("F1") + " m from the chosen spot, the waiting order has run";
            }
            if (part == 3)
            {
                Sim a = sFhlfSims[0];
                if (!sFhlfCancelled || a.InteractionQueue.HasInteraction(sFhlfWaits)) throw new McpException("setup: the hack was not cancelled (cancelled " + sFhlfCancelled + ", still on the list " + a.InteractionQueue.HasInteraction(sFhlfWaits) + ")");
                if (sFhlfHackLine == null) throw new McpException("setup: what the hack left is not read yet");
                if (sFhlfHackLine.StartsWith("ONLY ONE ")) throw new McpException("only one of them: " + sFhlfHackLine.Substring(9));
                sFhlfWhat = "hack cancelled at its start: " + sFhlfHackLine;
            }
        }

        static void FhlfUndo()
        {
            if (sFhlfStereo != null && !sFhlfStereo.HasBeenDestroyed && sFhlfStereo.IsTurnedOn()) sFhlfStereo.TurnOff();
            if (sFhlfFire != null && !sFhlfFire.HasBeenDestroyed)
            {
                if (sFhlfFire.IsLit) FhlfFire("StopFire");
                FieldInfo h = typeof(Fireplace).GetField("mCatchOnFireHandle", kFhlfAll);
                sFhlfFire.RemoveAlarm((AlarmHandle)h.GetValue(sFhlfFire));  // the off arm's: it could start a fire
                h.SetValue(sFhlfFire, AlarmHandle.kInvalidHandle);
                if (sFhlfFire.Upgradable != null) sFhlfFire.Upgradable.CurrentUpgrade = Upgrade.None;
                if (sFhlfMine) sFhlfFire.Destroy();
            }
            // the held one first
            for (int i = sFhlfSims.Count - 1; i >= 0; i--)
            {
                Sim s = sFhlfSims[i];
                if (s == null || s.HasBeenDestroyed) continue;
                SimDescription d = s.SimDescription;
                List<Computer.ForumPosting> posts;
                if (Computer.ForumPosting.ForumPostings.TryGetValue(s.ObjectId, out posts)) foreach (Computer.ForumPosting p in posts.ToArray()) p.Delete();
                if (sFhlfClub != null) foreach (VelvetRopes v in sFhlfClub.GetObjects<VelvetRopes>()) v.RemoveSimFromTempList(d.SimDescriptionId);
                s.InteractionQueue.CancelAllInteractions();
                s.Destroy();
                if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            FhlfForget();
        }

        static void FhlfForget()
        {
            sFhlfSims.Clear();
            sFhlfWaits = null; sFhlfStereo = null; sFhlfFire = null; sFhlfComputer = null; sFhlfClub = null; sFhlfWhat = null; sFhlfBase = null; sFhlfHackLine = null; sFhlfPicks = 0;
            sFhlfSet = sFhlfBug = sFhlfWaitsRan = sFhlfCancelled = sFhlfMine = false;
        }
    }
}
