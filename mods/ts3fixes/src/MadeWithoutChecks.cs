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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of MadeWithout.cs (docs/12747). "make" and "force" run in a task of their own: they make Sims and wait. Ask the same word again until the answer is there.
    // Every check has its own Sims and things and takes them away ("clean"). No clock, weather or played family is touched.
    // Stand-ins: a home lot for the salon, an empty household for the shared one of the mermaids, and the town counts as Oasis Landing only while a butler is made.
    public static partial class Fixes
    {
        delegate string MdwStep(string what);
        delegate bool MdwTest();
        delegate void MdwVoid();
        delegate SimDescription MdwNewNpc(Lot lot);

        static readonly List<SimDescription> sMdwMade = new List<SimDescription>();
        static readonly List<Vector3> sMdwWet = new List<Vector3>();
        static Household sMdwFamily;
        static HauntedHouse sMdwHouse;
        static string sMdwSaid = "", sMdwAsked = "";
        static bool sMdwBusy, sMdwStyled;

        static object MdwCheck(string sw, string what, int slot, MdwStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sMdwBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sMdwAsked == key) return head + sMdwSaid;  // asked again: the same answer
            sMdwBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { sMdwSaid = MdwRun(what, slot, step); sMdwAsked = key; DiagLine(head + sMdwSaid); }
                finally { sMdwBusy = false; }
            }));
            return head + "running";
        }

        static string MdwRun(string what, int slot, MdwStep step)
        {
            try
            {
                if (what == "clean" || what == "make")
                {
                    string gone = MdwClean();
                    if (what == "clean") return gone;
                }
                else for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                return step(what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { return "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
        }

        static string MdwClean()
        {
            string bad = "";
            int n = sMdwMade.Count;
            foreach (SimDescription d in sMdwMade)
                try
                {
                    if (d.AssignedRole != null) d.AssignedRole.RemoveSimFromRole();
                    Sim s = d.CreatedSim;
                    if (Butler.Instance != null && d.CreatedByService == Butler.Instance) Butler.Instance.EndService(d);
                    if (s != null && !s.HasBeenDestroyed) { s.UnParent(); s.Destroy(); }
                    if (d.Household != null) d.Household.Remove(d);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            try
            {
                foreach (Vector3 v in sMdwWet) PuddleManager.RemovePuddle(v);
                if (sMdwHouse != null) { n++; if (!sMdwHouse.HasBeenDestroyed) sMdwHouse.Destroy(); }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " house " + e.GetType().Name; }
            sMdwMade.Clear(); sMdwWet.Clear();
            sMdwFamily = null; sMdwHouse = null; sMdwSaid = ""; sMdwAsked = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // The Sims of this check only: a household of their own without a home, no free will.
        static SimDescription MdwJoin(SimDescription d, string first)
        {
            if (d == null) return null;
            if (sMdwFamily == null) { sMdwFamily = Household.Create(); sMdwFamily.Name = "Madewithout"; }
            d.FirstName = first;
            d.LastName = "Madewithout";
            sMdwFamily.Add(d);
            sMdwMade.Add(d);
            return d;
        }

        static SimDescription MdwPerson(string first) { return MdwJoin(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), first); }
        static SimDescription MdwBot(string first) { return MdwJoin(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid), first); }

        static Sim MdwBorn(SimDescription d, Vector3 near)
        {
            if (d == null) return null;
            Sim s = d.Instantiate(near);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            Vector3 pos = near, fwd = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return s;
        }

        static Sim MdwSim(string first)
        {
            foreach (SimDescription d in sMdwMade) if (d.FirstName == first) return d.CreatedSim;
            return null;
        }

        static Lot MdwHome() { Sim s = Sim.ActiveActor; return s == null ? null : s.LotHome; }
        static int MdwTraits(SimDescription d) { return d == null || d.TraitManager == null ? -1 : d.TraitManager.CountVisibleTraits(); }

        // Waits in this check's own task, at most so many seconds of the clock on the wall.
        static bool MdwWait(int seconds, MdwTest done)
        {
            int start = System.Environment.TickCount;
            while (!done())
            {
                if (System.Environment.TickCount - start > seconds * 1000) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        static bool MdwIdle(Sim s) { return s.HasBeenDestroyed || s.InteractionQueue == null || s.InteractionQueue.Count == 0; }

        static void MdwStop(Sim s)
        {
            if (s == null || s.HasBeenDestroyed) return;
            s.InteractionQueue.CancelAllInteractions();
            if (s.CurrentInteraction != null) s.AddExitReason(ExitReason.CanceledByScript);
            MdwWait(30, delegate { return MdwIdle(s); });
        }

        static InteractionInstance MdwOrder(Type of, IGameObject target, Sim actor)
        {
            InteractionDefinition d = of == null ? null : of.GetField("Singleton", kMdwAll).GetValue(null) as InteractionDefinition;
            return d == null ? null : d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // ---- robotstylist: EA's own start and end of the shift, and between them a real makeover at the station on the home lot ----

        static StylingStation MdwStation()
        {
            Lot home = MdwHome();
            StylingStation[] all = home == null ? new StylingStation[0] : home.GetObjects<StylingStation>();
            return all.Length == 0 ? null : all[all.Length - 1];
        }

        static readonly Type sMdwGive = typeof(StylingStation).GetNestedType("GiveMakeover", BindingFlags.Public | BindingFlags.NonPublic);

        static void MdwStyledNow(Sim stylee, Sim styler, SkillLevel reaction, Styling.MakeoverOutcome outcome, out float relationshipChange, out bool showedJobIncompleteTns)
        {
            relationshipChange = 0f;
            showedJobIncompleteTns = false;
            sMdwStyled = true;
        }

        static bool MdwTakes(StylingStation at, Sim bot)
        {
            InteractionInstance i = MdwOrder(sMdwGive, at, bot);
            bool taken = bot.InteractionQueue.Add(i);
            if (taken) MdwStop(bot);
            return taken;
        }

        static readonly Type sMdwHang = typeof(StylingStation).GetNestedType("HangAround", BindingFlags.Public | BindingFlags.NonPublic);

        // What the game answers when the robot itself wants to wait at the station. "False" only for the bar against robots; any other refusal by its name.
        static string MdwWaits(StylingStation at, Sim bot)
        {
            InteractionDefinition d = sMdwHang == null ? null : sMdwHang.GetField("Singleton", kMdwAll).GetValue(null) as InteractionDefinition;
            if (d == null) return "order unknown";
            InteractionInstanceParameters p = d.CreateInstance(at, bot, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true).GetInteractionParameters();
            GreyedOutTooltipCallback why = null;
            InteractionTestResult r = d.Test(ref p, ref why);
            return r == InteractionTestResult.Pass || r == InteractionTestResult.PassWithoutCustomTest ? "True" : r == InteractionTestResult.Tuning_HasTrait ? "False" : r.ToString();
        }

        static bool MdwQueued(Sim s, Type of)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i.GetType() == of) return true;
            return false;
        }

        static string sMdwFar = "";

        // One real makeover. sMdwFar says how far it came: both halves taken, each at the station, and why the customer's order ended.
        static bool MdwMakeover(StylingStation at, Sim ann, Sim by, out bool asked, out bool takes, out bool over)
        {
            StylingStation.GetMakeover order = (StylingStation.GetMakeover)MdwOrder(typeof(StylingStation.GetMakeover), at, ann);
            order.Styler = by;
            order.ShouldPushOtherHalf = true;
            order.OnMakeoverCompleted = MdwStyledNow;
            sMdwStyled = false;
            bool took = false, up = false, near = false;
            ExitReason why = ExitReason.None, his = ExitReason.None;
            asked = ann.InteractionQueue.Add(order);
            over = MdwWait(240, delegate
            {
                took |= MdwQueued(by, sMdwGive); up |= at.IsActorUsingMe(ann); near |= at.IsActorUsingMe(by);
                if (ann.ExitReason != ExitReason.None) why = ann.ExitReason;
                if (by.ExitReason != ExitReason.None) his = by.ExitReason;
                return MdwIdle(ann);
            });
            takes = took;
            sMdwFar = "customer at the station " + up + ", stylist there " + near + ", ends " + why + "/" + his;
            MdwStop(ann);
            MdwStop(by);
            return sMdwStyled;
        }

        static string MdwStylistStep(string what)
        {
            StylingStation at = MdwStation();
            if (what == "make")
            {
                if (at == null || sMdwGive == null) return "station " + (at != null) + ", order known " + (sMdwGive != null) + ", ready False";
                Sim c = MdwBorn(MdwPerson("Ann"), at.Position), b = MdwBorn(MdwBot("Cut"), at.Position), h = MdwBorn(MdwPerson("Hum"), at.Position);
                return "station True, customer " + (c != null) + ", robot " + (b != null && b.SimDescription.IsEP11Bot) + ", ready " + (c != null && h != null && b != null && b.SimDescription.IsEP11Bot);
            }
            Sim hum = MdwSim("Hum"), ann = MdwSim("Ann"), bot = MdwSim("Cut");
            RoleData data = RoleData.GetData(Role.RoleType.Stylist, GameUtils.GetCurrentWorld(), true);
            if (at == null || ann == null || hum == null || bot == null || data == null) return "station " + (at != null) + ", customer " + (ann != null) + ", robot " + (bot != null) + ", role data " + (data != null) + "; verdict: SETUP";
            bool before = MdwTakes(at, bot);
            Styling.StylistRole role = new Styling.StylistRole(data, bot.SimDescription, at);
            ((MdwVoid)Bind(typeof(MdwVoid), role, typeof(Styling.StylistRole).GetMethod("StartRole", kMdwAll)))();
            bool duty = role.IsActive;
            MdwStop(bot);  // the way to a salon: here the home lot stands for it
            string waits = MdwWaits(at, bot);
            bool free = MdwIdle(bot) && !at.InUse && Styling.CanSimReceiveMakeover(ann, bot, false);
            bool asked, takes, over, x, y, z;
            bool human = MdwMakeover(at, ann, hum, out x, out y, out z);  // the same with a human stylist: does a makeover come to its end here at all?
            string far = sMdwFar;
            bool made = MdwMakeover(at, ann, bot, out asked, out takes, out over);
            role.RemoveSimFromRole();
            bool cleared = bot.WorkMotive == CommodityKind.None, after = MdwTakes(at, bot), later = MdwWaits(at, bot) != "False";  // at once: the end of the shift sends the robot home
            MdwStop(bot);
            bool premise = human && !before && duty && free && asked && over && (waits == "True" || waits == "False");
            return "human stylist finishes one " + human + " (" + far + "); robot without the job refused " + !before + ", on duty " + duty + ", station and Sims free " + free + ", customer asks " + asked + ", order over " + over + "; robot takes the makeover " + takes + ", makeover done " + made + " (" + sMdwFar + "), may wait at the station " + waits
                + "; after the shift: work motive gone " + cleared + ", refused again " + !after + ", waiting refused again " + !later
                + "; verdict: " + (!premise ? "SETUP" : !cleared || after || later ? "MIXED" : takes && made && waits == "True" ? "FIXED" : !takes && !made && waits == "False" ? "BROKEN" : "MIXED");
        }

        // ---- mermaidtraits: EA's daily refill of the shared household, with a household of this check in its place for the call ----

        static readonly FieldInfo sMdwShared = typeof(Household).GetField("sMermaidHousehold", kMdwAll);

        const int kMdwDraws = 250;  // fear of water comes up in about one draw of five traits in sixty

        static void MdwRefill(Household standIn)
        {
            object real = sMdwShared.GetValue(null);
            sMdwShared.SetValue(null, standIn);
            try { NPCMermaidManager.RefreshMermaidHousehold(); }
            finally { sMdwShared.SetValue(null, real); }
        }

        static string MdwMermaidStep(string what)
        {
            bool sea = GameUtils.IsInstalled(ProductVersion.EP10);
            if (what == "make") return "Island Paradise " + sea + ", household known " + (sMdwShared != null) + ", ready " + (sea && sMdwShared != null);
            Household standIn = Household.Create();
            standIn.Name = "Madewithout Sea";
            SimDescription kin = MdwPerson("Kin");
            kin.OccultManager.AddOccultType(OccultTypes.Mermaid, true, false, false);
            kin.TraitManager.RemoveAllElements();
            MdwRefill(standIn);
            List<SimDescription> made = new List<SimDescription>(standIn.AllSimDescriptions);
            foreach (SimDescription d in made) { d.LastName = "Madewithout"; sMdwMade.Add(d); }
            if (made.Count == 0 || !made[0].IsMermaid) return "mermaids made " + made.Count + "; verdict: SETUP";
            int fresh = MdwTraits(made[0]);
            made[0].TraitManager.RemoveAllElements();  // one from an older save
            int bare = MdwTraits(made[0]);
            MdwRefill(standIn);  // the household is full: EA makes nobody
            int later = MdwTraits(made[0]), family = MdwTraits(kin), given = 0, unfit = 0;
            for (int i = 0; i < kMdwDraws; i++)
            {
                made[0].TraitManager.RemoveAllElements();
                MdwRefill(standIn);
                if (MdwTraits(made[0]) == made[0].TraitManager.NumTraitsForAge()) given++;
                foreach (Trait t in made[0].TraitManager.List) if (t.IsVisible && !t.TraitValidForSimOccultType(made[0])) unfit++;
            }
            SimDescription dry = MdwPerson("Dry");  // the rare draw itself, without waiting for chance
            dry.OccultManager.AddOccultType(OccultTypes.Mermaid, true, false, false);
            dry.TraitManager.RemoveAllElements();
            bool planted = dry.TraitManager.AddElement(TraitNames.Hydrophobic), barred = planted && !dry.TraitManager.GetElement((ulong)TraitNames.Hydrophobic).TraitValidForSimOccultType(dry);
            bool dropped = MdwUnsuited(dry) && !dry.TraitManager.HasElement(TraitNames.Hydrophobic);
            bool full = given == kMdwDraws;
            return "mermaids made " + made.Count + ", stripped for the second call " + (bare == 0) + "; new one has traits " + (fresh > 0) + ", one of an older save " + (later > 0) + ", one in a family " + (family > 0)
                + "; the game bars fear of water for her " + barred + ", such a draw is taken back " + dropped + "; each of " + kMdwDraws + " more draws filled up " + full + ", unfit traits " + unfit + "; verdict: "
                + (bare != 0 || !barred || standIn.NumMembers != made.Count ? "SETUP" : family != 0 || unfit != 0 || !dropped ? "MIXED" : fresh > 0 && later > 0 && full ? "FIXED" : fresh == 0 && later == 0 && given == 0 ? "BROKEN" : "MIXED") + " (traits " + fresh + ", " + later + ", " + family + ", draws taken back " + PatchCounters()[kMdwMermaid + 3] + ")";
        }

        // ---- straytraits: EA's makers of strays and of shelter pets, and EA's end of an adoption ----

        static bool MdwInRange(int n) { return n >= PetAdoption.PetTraitNum[0] && n <= PetAdoption.PetTraitNum[1]; }

        static string MdwStrayStep(string what)
        {
            Lot home = MdwHome();
            bool pets = GameUtils.IsInstalled(ProductVersion.EP5);
            if (what == "make")
            {
                Sim a = pets && home != null ? MdwBorn(MdwPerson("Ann"), home.EntryPoint()) : null;
                return "Pets " + pets + ", home lot " + (home != null) + ", Sim " + (a != null) + ", ready " + (a != null);
            }
            Sim ann = MdwSim("Ann");
            if (ann == null) return "Sim False; verdict: SETUP";
            SimDescription[] l = new SimDescription[7];
            string counts = "";
            int good = 0, none = 0;
            for (int i = 0; i < 7; i++)
            {
                PetPoolPetCreator maker = i == 6 ? new AdoptCatCreator() : i < 3 ? (PetPoolPetCreator)new StrayCatCreator() : new StrayDogCreator();
                l[i] = MdwJoin(maker.CreatePet(), "Pet" + i);
                int n = MdwTraits(l[i]);
                counts += " " + n;
                if (i == 6) break;
                if (MdwInRange(n)) good++; else if (n == 0) none++;
            }
            bool shelter = MdwInRange(MdwTraits(l[6]));
            l[0].TraitManager.RemoveAllElements();  // a stray that waited in the pool of an older save
            l[6].TraitManager.RemoveAllElements();  // and a pet that is no stray
            Sim stray = MdwBorn(l[0], ann.Position), other = MdwBorn(l[6], ann.Position);
            if (!shelter || stray == null || other == null || MdwTraits(l[0]) != 0 || MdwTraits(l[6]) != 0)
                return "shelter pet has traits " + shelter + ", stray there " + (stray != null) + ", shelter pet there " + (other != null) + ", both stripped " + (MdwTraits(l[0]) == 0 && MdwTraits(l[6]) == 0) + "; verdict: SETUP";
            bool ends = PetAdoption.PetAdoptionEnd(stray, ann, true) & PetAdoption.PetAdoptionEnd(other, ann, false);
            bool adopted = MdwInRange(MdwTraits(l[0])), left = MdwTraits(l[6]) == 0;
            return "shelter pet has traits True, adoptions end " + ends + "; strays with 1 to 3 traits " + good + " of 6, without any " + none + "; stray of an older save has traits once adopted " + adopted + ", other pet left alone " + left
                + "; verdict: " + (!ends ? "SETUP" : !left ? "MIXED" : good == 6 && adopted ? "FIXED" : none == 6 && !adopted ? "BROKEN" : "MIXED") + " (traits" + counts + ")";
        }

        // ---- robotbutler: EA's own making of butlers as in Oasis Landing, one of them stripped as from an older save ----

        static SimDescription MdwNewButler(int i)
        {
            MethodInfo make = typeof(Service).GetMethod("CreateNewNPCForPool", kMdwAll, null, new Type[] { typeof(Lot) }, null);
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            SimDescription d;
            GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
            try { d = ((MdwNewNpc)Bind(typeof(MdwNewNpc), Butler.Instance, make))(null); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
            if (d != null) { d.FirstName = "Jeeves" + i; d.LastName = "Madewithout"; sMdwMade.Add(d); }
            return d;
        }

        static bool MdwFitted(SimDescription d) { return !MdwLacksChip(d, TraitChipName.Cleaner) && !MdwLacksChip(d, TraitChipName.RoboNanny); }

        static void MdwUnfit(SimDescription d)
        {
            TraitChip[] all = (TraitChip[])d.TraitChipManager.GetAllTraitChips().Clone();
            foreach (TraitChip c in all)
                if (c != null && (c.TraitChipName == TraitChipName.Cleaner || c.TraitChipName == TraitChipName.RoboNanny)) d.TraitChipManager.RemoveTraitChip(c.TraitChipSlot).Destroy();
        }

        static Toilet MdwToilet()
        {
            Lot home = MdwHome();
            Toilet[] all = home == null ? new Toilet[0] : home.GetObjects<Toilet>();
            return all.Length == 0 ? null : all[all.Length - 1];
        }

        static string MdwButlerStep(string what)
        {
            Toilet loo = MdwToilet();
            bool service = Butler.Instance != null, bots = GameUtils.IsInstalled(ProductVersion.EP11);
            if (what == "make") return "butler service " + service + ", Into the Future " + bots + ", toilet " + (loo != null) + ", ready " + (service && bots && loo != null);
            if (!service || loo == null) return "butler service " + service + ", toilet " + (loo != null) + "; verdict: SETUP";
            SimDescription[] l = new SimDescription[6];
            int fitted = 0, pick = -1;
            for (int i = 0; i < l.Length; i++)
            {
                l[i] = MdwNewButler(i);
                if (l[i] == null || !l[i].IsEP11Bot || l[i].TraitChipManager == null) return "robot butler made " + (l[i] != null && l[i].IsEP11Bot) + "; verdict: SETUP";
                if (MdwFitted(l[i])) fitted++;
                else if (pick < 0 && MdwLacksChip(l[i], TraitChipName.Cleaner) && MdwLacksChip(l[i], TraitChipName.RoboNanny)) pick = i;
            }
            if (pick < 0) pick = 0;
            SimDescription old = l[pick == 1 ? 2 : 1];
            MdwUnfit(old);
            bool bare = MdwLacksChip(old, TraitChipName.Cleaner) && MdwLacksChip(old, TraitChipName.RoboNanny);
            Butler.Instance.AddSimToPool(old);
            MdwButlers();  // what the end of a load calls
            bool later = MdwFitted(old), learns = !MdwLacksChip(old, TraitChipName.AbilityToLearn);
            Sim bot = MdwBorn(l[pick], loo.Position);
            if (bot == null || !bare) return "robot butler in the world " + (bot != null) + ", chips taken away " + bare + "; verdict: SETUP";
            bot.WorkMotive = CommodityKind.BeButler;
            InteractionObjectPair clean = MdwOrder(typeof(Toilet.Clean), loo, bot).InteractionObjectPair;
            bool known = clean.Tuning != null && clean.Tuning.Availability.RequiredTraits != null;
            bool may = known && bot.Autonomy.CheckAvailability(false, clean.Tuning.Availability, clean) != InteractionTestResult.Tuning_MissingTrait;
            bool babies = bot.TraitManager.HasElement(TraitNames.RoboNannyChip);
            return "the toilet asks for a chip " + known + ", older one keeps Ability to Learn " + learns + "; new butlers all have both chips " + (fitted == 6) + ", may clean the toilet " + may + ", may look after babies " + babies
                + ", one of an older save has both after a load " + later + "; verdict: " + (!known ? "SETUP" : !learns ? "MIXED" : fitted == 6 && may && babies && later ? "FIXED" : fitted < 6 && !later && (!may || !babies) ? "BROKEN" : "MIXED")
                + " (" + fitted + " of 6)";
        }

        // ---- botnausea: real visits to a haunted house in a park; the draw at the exit is set for each visit and put back ----

        static readonly FieldInfo sMdwExit = typeof(HauntedHouse).GetField("kExitReactionChances", kMdwAll), sMdwScare = typeof(HauntedHouse).GetField("kHauntedHouseBuffWeights", kMdwAll);

        static HauntedHouse MdwBuild()
        {
            HauntedHouse h = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B061uL, 0x319E4F1Du, 0x78000000u)) as HauntedHouse;
            if (h == null) return null;
            sMdwHouse = h;
            foreach (object o in new List<object>(MdwParks()))
            {
                Lot lot = (Lot)o;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(lot.GetCenterPosition());
                if (!GlobalFunctions.PlaceAtGoodLocation(h, p, false)) continue;
                h.AddToWorld();
                if (h.LotCurrent == lot && h.IsOutside && h.Level == 0) return h;
            }
            return null;
        }

        static List<object> MdwParks()
        {
            List<object> parks = new List<object>();
            foreach (Lot l in LotManager.AllLots)
                if (l.IsCommunityLot && !l.IsWorldLot && !l.IsDivingLot && !l.IsPortLot() && (l.CommercialLotSubType == CommercialLotSubType.kBigPark || l.CommercialLotSubType == CommercialLotSubType.kSmallPark)) parks.Add(l);
            return parks;
        }

        // One visit with the given draw at the exit. 1 = threw up, 2 = wet itself, 4 = came out again, 8 = all over in time.
        static int MdwVisit(Sim s, HauntedHouse h, float[] draw)
        {
            object exit = sMdwExit.GetValue(null), scare = sMdwScare.GetValue(null);
            float[] calm = new float[((float[])scare).Length];
            calm[0] = 1f;  // no curse of the witch, which would answer first
            int seen = 0;
            InteractionInstance order = MdwOrder(sMdwEnter, h, s);
            sMdwExit.SetValue(null, draw);
            sMdwScare.SetValue(null, calm);
            EventListener outside = EventTracker.AddListener(EventTypeId.kBravedHauntedHouse, delegate(Event e) { seen |= 4; return ListenerAction.Keep; }, s);
            try
            {
                if (!s.InteractionQueue.Add(order)) return 0;
                if (MdwWait(150, delegate
                {
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                        if (i is BuffNauseous.ThrowUpOutside) { seen |= 1; sMdwWet.Add(s.Position); } else if (i is Sim.BladderFailure) { seen |= 2; sMdwWet.Add(s.Position); }
                    return MdwIdle(s);
                })) seen |= 8;
            }
            finally { EventTracker.RemoveListener(outside); sMdwExit.SetValue(null, exit); sMdwScare.SetValue(null, scare); }
            MdwStop(s);
            return seen;
        }

        static string MdwNauseaStep(string what)
        {
            if (what == "make")
            {
                if (sMdwEnter == null || sMdwExit == null || sMdwScare == null) return "house known False, ready False";
                HauntedHouse h = MdwBuild();
                if (h == null) return "haunted house made " + (sMdwHouse != null) + ", stands in a park False, ready False";
                Vector3 door = h.GetPositionOfSlot(Slot.RoutingSlot_0);
                SimDescription d = MdwPerson("Hal");
                d.TraitManager.RemoveAllElements();  // not Brave, not a Coward
                Sim m = MdwBorn(d, door), b = MdwBorn(MdwBot("Bolt"), door);
                return "haunted house in a park True, Sim " + (m != null) + ", Plumbot " + (b != null && b.SimDescription.IsEP11Bot) + ", ready " + (m != null && b != null && b.SimDescription.IsEP11Bot);
            }
            Sim man = MdwSim("Hal"), bot = MdwSim("Bolt");
            if (man == null || bot == null || sMdwHouse == null) return "Sim " + (man != null) + ", Plumbot " + (bot != null) + ", house " + (sMdwHouse != null) + "; verdict: SETUP";
            int m1 = MdwVisit(man, sMdwHouse, new float[] { 1f, 0f, 0f, 0f }), b1 = MdwVisit(bot, sMdwHouse, new float[] { 1f, 0f, 0f, 0f }), b2 = MdwVisit(bot, sMdwHouse, new float[] { 0f, 0f, 1f, 0f });
            bool can = MdwOrder(typeof(Sim.BladderFailure), bot, bot).Test();  // no where frightbladder (#2491) is on: then the game queues no accident for a Plumbot, and there is nothing to calm
            bool all = (m1 & b1 & b2 & 12) == 12, human = (m1 & 1) != 0;
            int calmed = PatchCounters()[kMdwNausea + 1];
            return "three visits went through " + all + ", human throws up " + human + "; Plumbot throws up " + ((b1 & 1) != 0) + ", wets itself " + ((b2 & 2) != 0) + " (allowed " + can + "), shivers each time " + (calmed == (can ? 2 : 1))
                + "; verdict: " + (!all || !human ? "SETUP" : (b1 & 1) == 0 && (b2 & 2) == 0 && calmed == (can ? 2 : 1) ? "FIXED" : (b1 & 1) != 0 && ((b2 & 2) != 0) == can ? "BROKEN" : "MIXED") + " (" + m1 + ", " + b1 + ", " + b2 + ")";
        }

        public static object RobotStylistCheck(string what) { return MdwCheck("robotstylist", what, kMdwStylist, MdwStylistStep); }
        public static object MermaidTraitsCheck(string what) { return MdwCheck("mermaidtraits", what, kMdwMermaid, MdwMermaidStep); }
        public static object StrayTraitsCheck(string what) { return MdwCheck("straytraits", what, kMdwStray, MdwStrayStep); }
        public static object RobotButlerCheck(string what) { return MdwCheck("robotbutler", what, kMdwButler, MdwButlerStep); }
        public static object BotNauseaCheck(string what) { return MdwCheck("botnausea", what, kMdwNausea, MdwNauseaStep); }
    }
}
