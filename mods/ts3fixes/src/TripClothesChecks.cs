using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of TripClothes.cs (docs/12700). Real: EA's merge and disposal, end of the chess match, memory events, gossip callback and anniversary test.
    // Forced: the state before each of them. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string TcForce(Sim me);
        delegate void DchLoopCall(StateMachineClient smc, InteractionInstance.LoopData loopData);
        delegate void DchWinCall(Sim actor, Sim opponent);
        static readonly List<Sim> sTcSims = new List<Sim>();
        static readonly List<SimDescription> sTcDescs = new List<SimDescription>();
        static readonly List<GameObject> sTcThings = new List<GameObject>();
        static readonly List<Situation> sTcSits = new List<Situation>();
        static readonly List<Urnstone> sDchUrns = new List<Urnstone>();
        static ChessTable sDchTable;
        static Sim sLmyGuest;
        static Lot sLmyLot;
        static Vector3 sLmyFrom;

        static SimDescription TcDesc()
        {
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            if (d != null) sTcDescs.Add(d);
            return d;
        }

        static Sim TcNpc(Service service, Sim near)
        {
            SimDescription d = Service.CreateSimDescription(service, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = d == null ? null : service.CreateNpcSim(d, near.Position);
            if (d != null) sTcDescs.Add(d);
            if (s != null) sTcSims.Add(s);
            return s;
        }

        static object TcCheck(string sw, string what, int slot, params object[] words)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                TcForce run = null;
                for (int i = 0; i + 1 < words.Length; i += 2) if ((string)words[i] == what) run = (TcForce)words[i + 1];
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += TcClean();
                else if (run == null) line += "unknown word; verdict: SETUP";
                else if (me == null || me.Household == null || me.LotHome == null || PizzaDelivery.Instance == null) line += "no selected Sim with a home, or no pizza service; verdict: SETUP";
                else
                {
                    if (what != "look") for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += run(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string TcClean()
        {
            int n = 0, bad = 0;
            if (sLmyGuest != null && !sLmyGuest.HasBeenDestroyed) { sLmyGuest.SetPosition(sLmyFrom); sLmyGuest = null; }
            foreach (Situation s in sTcSits) try { if (!s.SituationExited) s.Exit(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (GameObject o in sTcThings) try { if (!o.HasBeenDestroyed) { o.Destroy(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sTcSims) try { if (!s.HasBeenDestroyed) { s.Destroy(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (SimDescription d in sTcDescs) try { if (d.IsValidDescription) { d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sTcSits.Clear(); sTcThings.Clear(); sTcSims.Clear(); sTcDescs.Clear(); sDchUrns.Clear();
            sDchTable = null;
            return "taken away " + n + ", failed " + bad;
        }

        // ---- tripclothes ---------------------------------------------------------------------------------------------
        // One trip: a copy with a job and work clothes, EA's merge into the Sim in the world, EA's disposal. Work clothes before and after; -1 = setup failed.
        static string TclTrip(Sim me, bool wayOut, out int before, out int after)
        {
            before = after = -1;
            Career c = CareerManager.GetStaticCareer(OccupationNames.Medical);
            if (c == null || c.Locations == null || c.Locations.Count == 0) return "no hospital in this town";
            Sim body = TcNpc(PizzaDelivery.Instance, me);
            SimDescription home = TcDesc();
            if (body == null || home == null) return "no test Sims";
            SimDescription copy = body.SimDescription;
            AcquireOccupationParameters job = new AcquireOccupationParameters(OccupationNames.Medical, c.Locations[0], false, false);
            job.ForceAutomaticChange = true;  // no question: this step may not wait
            body.AcquireOccupation(job);
            if (copy.Occupation == null) return "the copy has no job";
            copy.AddOutfit(new SimOutfit(copy.GetOutfit(OutfitCategories.Everyday, 0).Key), OutfitCategories.Career);
            body.Destroy();
            copy.CreatedSim = null;  // a travelling copy has no body
            home.MergeTravelInformation(copy);
            if (!object.ReferenceEquals(home.Outfits, copy.Outfits)) return "the two have no shared list";
            int n = home.GetOutfitCount(OutfitCategories.Career), every = home.GetOutfitCount(OutfitCategories.Everyday);
            if (wayOut) copy.DisposeTravelImportedSimDesc(); else copy.Dispose(false);
            before = n;
            after = home.GetOutfitCount(OutfitCategories.Career);
            int valid = 0;
            foreach (object o in home.GetOutfits(OutfitCategories.Career)) if (o is SimOutfit && ((SimOutfit)o).IsValid) valid++;
            return "work clothes left " + (after == 0 ? "none" : after == before && valid == after ? "all" : "some") + ", everyday kept " + (every > 0 && home.GetOutfitCount(OutfitCategories.Everyday) == every);
        }

        static string TclForce(Sim me)
        {
            int b1, a1, b2, a2;
            string line = "way home: " + TclTrip(me, false, out b1, out a1);
            line += "; way out: " + TclTrip(me, true, out b2, out a2);
            return line + "; verdict: " + (b1 < 1 || b2 < 1 ? "SETUP" : a1 == 0 && a2 == 0 ? "BROKEN" : a1 == b1 && a2 == b2 ? "FIXED" : "WRONG") + "; work clothes before and after " + b1 + "/" + a1 + ", " + b2 + "/" + a2;
        }

        public static object TripClothesCheck(string what) { return TcCheck("tripclothes", what, kTcl, "force", new TcForce(TclForce)); }

        // ---- deathchess ----------------------------------------------------------------------------------------------
        static string DchMake(Sim me)
        {
            sDchUrns.Clear();  // the dead of the arm before came back: three new ones
            for (int i = 0; i < 3; i++)
            {
                Sim s = TcNpc(PizzaDelivery.Instance, me);
                if (s == null) return "no test Sim; verdict: SETUP";
                s.SimDescription.SetDeathStyle(SimDescription.DeathType.Starve, false);
                Urnstone u = Urnstone.CreateGrave(s.SimDescription, false, true);
                if (u == null) return "no grave; verdict: SETUP";
                sTcThings.Add(u);
                sDchUrns.Add(u);
                u.SetPosition(me.LotHome.EntryPoint());
                u.AddToWorld();
                s.Destroy();
            }
            ChessTable[] tables = Sims3.Gameplay.Queries.GetObjects<ChessTable>();
            // a table of our own: somebody may sit at the ones in town
            sDchTable = null;
            if (tables.Length > 0)
            {
                ChessTable own = GlobalFunctions.CreateObjectOutOfWorld(tables[0].GetResourceKey()) as ChessTable;
                if (own != null)
                {
                    sTcThings.Add(own);
                    if (GlobalFunctions.PlaceAtGoodLocation(own, new World.FindGoodLocationParams(me.LotHome.EntryPoint()), false)) sDchTable = own;
                }
            }
            int chairs = 0;
            if (sDchTable != null)
            {
                ChairDining like = null;
                foreach (ChairDining h in Sims3.Gameplay.Queries.GetObjects<ChairDining>()) { like = h; break; }
                foreach (Slot slot in sDchTable.GetContainmentSlots())
                {
                    if (sDchTable.GetContainedObject(slot) == null && like != null)
                    {
                        GameObject h = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as GameObject;
                        if (h == null) continue;
                        sTcThings.Add(h);
                        h.SetPosition(sDchTable.Position);
                        h.AddToWorld();
                        h.ParentToSlot(sDchTable, slot);
                    }
                    if (sDchTable.GetContainedObject(slot) != null) chairs++;
                }
            }
            return "graves " + sDchUrns.Count + ", chess tables " + tables.Length + ", chairs at the table " + chairs + ", Death's service " + (GrimReaper.Instance != null) + ", ready " + (chairs > 0 && GrimReaper.Instance != null);
        }

        static bool DchBack(Urnstone u)
        {
            Sim s = u.DeadSimsDescription == null ? null : u.DeadSimsDescription.CreatedSim;
            return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(Urnstone.ResurrectSim.Singleton);
        }

        static void DchLook(DchLoopCall look, Sim death, float minutes)
        {
            death.ClearExitReasons();
            InteractionInstance.LoopData d = new InteractionInstance.LoopData();
            d.mLifeTime = minutes;
            look(null, d);
        }

        // which of EA's own tests says no
        static string DchWhy(InteractionDefinition d, ChessTable table, Sim a)
        {
            InteractionInstance i = d.CreateInstance(table, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return d.Test(ref p, ref tip).ToString() + (tip == null ? "" : " (" + tip() + ")");
        }

        static string DchForce(Sim me)
        {
            if (sDchUrns.Count < 3 || sDchTable == null || sDchTable.HasBeenDestroyed || GrimReaper.Instance == null) return "graves " + sDchUrns.Count + ", chess table " + (sDchTable != null) + "; verdict: SETUP";
            foreach (Urnstone u in sDchUrns) if (u.DeadSimsDescription == null || u.DeadSimsDescription.CreatedSim != null) return "a dead Sim is still there; verdict: SETUP";
            ChessTable table = sDchTable;
            Sim death = TcNpc(GrimReaper.Instance, me), rival = TcNpc(PizzaDelivery.Instance, me), stranger = TcNpc(PizzaDelivery.Instance, me);
            if (death == null || rival == null || stranger == null) return "no Death, no challenger or no third Sim; verdict: SETUP";
            foreach (Sim x in new Sim[] { death, rival, stranger }) { x.SetPosition(table.Position); x.Posture = x.Standing; }
            GrimReaperSituation s = new GrimReaperSituation(GrimReaper.Instance, me.LotHome, death, 0);
            sTcSits.Add(s);
            if (DchOf(death) != s) return "Death is not in his situation; verdict: SETUP";
            InteractionInstance game = table.GetPlayChessWithReaperDefinition().CreateInstance(table, death, new InteractionPriority(InteractionPriorityLevel.MaxDeath, 1f), false, true);

            // the chair: may somebody else sit down, before and after the challenge
            FieldInfo plain = sDchPractice.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            InteractionInstance sit = ((InteractionDefinition)plain.GetValue(null)).CreateInstance(table, stranger, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool free = sit.Test();

            // the wait: EA's own look once a minute, with nobody opposite
            s.ChessOpponent = rival; s.ChessTable = table; s.LastGraveCreated = sDchUrns[0];
            table.PushPlayChessWithReaper(rival);
            bool order = DchComing(s);
            bool taken = sit.Test();
            FieldInfo react = typeof(ChessTable).GetField("kChanceToReact", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (react == null || !order || !free) return "why: " + DchWhy(table.GetPlayChessWithReaperDefinition(), table, rival) + " and " + DchWhy((InteractionDefinition)plain.GetValue(null), table, stranger) + "; the challenger has his order " + order + ", a third Sim could sit down before " + free + ", kChanceToReact " + (react != null) + "; verdict: SETUP";
            object was = react.GetValue(null);
            DchLoopCall look = (DchLoopCall)Bind(typeof(DchLoopCall), game, sDchRun.GetMethod("PracticeChessDelegate", kInstAll));
            DchWinCall win = (DchWinCall)Bind(typeof(DchWinCall), game, sDchPractice.GetMethod("OnPlayerWin", kInstAll));
            bool gone, none, cleared, won, loaded;
            bool[] ends = new bool[3];
            react.SetValue(null, 0f);  // no animation outside the real match
            try
            {
                for (int i = 0; i < 3; i++)
                {
                    if (i == 2) rival.InteractionQueue.CancelAllInteractions();
                    if (i == 2 && DchComing(s)) rival.InteractionQueue.RemoveInteractionByRef(rival.InteractionQueue.GetHeadInteraction());
                    DchLook(look, death, i == 0 ? 1f : i == 1 ? 61f : 10f);
                    ends[i] = death.HasExitReason(ExitReason.Finished);
                }
                gone = !DchComing(s);

                // the end: nobody won, then a match the challenger won, then one without a winner that was loaded from a save (nothing is known of it: EA's rule)
                death.ClearExitReasons();
                new GrimReaperSituation.PostChessMatch(s).Init(s);
                none = DchBack(sDchUrns[0]);
                cleared = s.ChessOpponent == null && s.LastGraveCreated == null;
                s.ChessOpponent = rival; s.ChessTable = table; s.LastGraveCreated = sDchUrns[1];
                DchLook(look, death, 1f);
                win(rival, death);
                DchLook(look, death, 90f);
                new GrimReaperSituation.PostChessMatch(s).Init(s);
                won = DchBack(sDchUrns[1]);
                s.ChessOpponent = rival; s.ChessTable = table; s.LastGraveCreated = sDchUrns[2];
                DchLook(look, death, 1f);
                sDchOpen.Clear();
                DchLook(look, death, 90f);
                new GrimReaperSituation.PostChessMatch(s).Init(s);
                loaded = DchBack(sDchUrns[2]);
            }
            finally { react.SetValue(null, was); }
            string line = "a third Sim may take the chair " + taken + "; Death stops: challenger on his way " + ends[0] + ", after an hour " + ends[1] + ", order cancelled " + ends[2] + "; ";

            line += "the dead come back: nobody won " + none + ", challenger won " + won + ", after a load " + loaded + ", ended by EA's code " + cleared;
            return line + "; verdict: " + (!gone || !won || !loaded || !cleared || !ends[1] || !ends[2] ? "WRONG" : none && ends[0] && taken ? "BROKEN" : !none && !ends[0] && !taken ? "FIXED" : "WRONG");
        }

        public static object DeathChessCheck(string what) { return TcCheck("deathchess", what, kDch, "make", new TcForce(DchMake), "force", new TcForce(DchForce)); }

        // ---- lostmemories --------------------------------------------------------------------------------------------
        static int LmyPages(Sim s, uint id)
        {
            IDictionary all = (IDictionary)typeof(LifeEventManager).GetField("mLifeEvents", kInstAll).GetValue(s.SimDescription.LifeEventManager);
            return all.Contains(id) ? ((IList)all[id]).Count : 0;
        }

        static string LmyMake(Sim me)
        {
            sLmyGuest = null;
            foreach (Sim s in me.Household.Sims) if (s != me && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == me.LotHome) { sLmyGuest = s; break; }
            if (sLmyGuest == null) return "no second grown family Sim at home; verdict: SETUP";
            sLmyLot = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == me.Household || h.IsSpecialHousehold || h.LotHome == null || h.LotHome.IsWorldLot) continue;
                int grown = 0;
                foreach (SimDescription d in h.SimDescriptions) if (d.YoungAdultOrAbove && !TrcDead(d)) grown++;
                if (grown == 1) { sLmyLot = h.LotHome; break; }
            }
            if (sLmyLot == null) return "no home with just one grown person; verdict: SETUP";
            sLmyFrom = sLmyGuest.Position;
            sLmyGuest.SetPosition(sLmyLot.EntryPoint());
            return "ready True";
        }

        static string LmyForce(Sim me)
        {
            if (sLmyGuest == null || sLmyLot == null) return "make did not run; verdict: SETUP";
            Sim guest = sLmyGuest, child = null, other = null, parent = null;
            bool there = guest.LotCurrent == sLmyLot;
            foreach (Sim s in me.Household.Sims)
            {
                if (!s.IsHuman) continue;
                if (s.School != null && child == null) child = s;
                if (s != guest && s.SimDescription.YoungAdultOrAbove) { if (parent == null) parent = s; }
            }
            foreach (Sim s in me.Household.Sims) if (s.IsHuman && s != child && s != guest) { other = s; break; }
            Sim baby = TcNpc(PizzaDelivery.Instance, me);
            if (!there || child == null || other == null || parent == null || baby == null)
                return "guest at the other home " + there + ", pupil " + (child != null) + ", second Sim " + (other != null) + ", parent " + (parent != null) + ", baby " + (baby != null) + "; verdict: SETUP";

            // a new sibling: the guest's parent has a baby; both parents' events come, so it is sent twice
            IList parents = (IList)typeof(Genealogy).GetField("mNaturalParents", kInstAll).GetValue(guest.Genealogy);
            bool added = !parents.Contains(parent.Genealogy);
            if (added) parents.Add(parent.Genealogy);
            int sib = LmyPages(guest, kLmySibling), own = LmyPages(parent, 1372452958);
            try
            {
                List<Sim> babies = new List<Sim>();
                babies.Add(baby);
                for (int i = 0; i < 2; i++) LifeEventManager.SendLifeEvent(new PregnancyEvent(EventTypeId.kHadBaby, parent, null, null, babies));
            }
            finally { if (added) parents.Remove(parent.Genealogy); }
            sib = LmyPages(guest, kLmySibling) - sib;
            own = LmyPages(parent, 1372452958) - own;

            // copied homework, each minute of copying sends the event
            Homework work = GlobalFunctions.CreateObjectOutOfWorld("Homework") as Homework;
            if (work == null) return "no homework; verdict: SETUP";
            sTcThings.Add(work);
            work.OwningSimDescription = other.SimDescription;
            int copied = LmyPages(child, kLmyHomework);
            for (int i = 0; i < 3; i++) LifeEventManager.SendLifeEvent(new HomeworkEvent(EventTypeId.kCopiedHomework, child, null, work));
            copied = LmyPages(child, kLmyHomework) - copied;

            // a night at somebody's house, and one at home
            int night = LmyPages(guest, kLmyNight), bed = LmyPages(parent, kLmyNight);
            for (int i = 0; i < 2; i++) LifeEventManager.SendLifeEvent(new WokeUpEvent(guest, 8f));
            LifeEventManager.SendLifeEvent(new WokeUpEvent(parent, 8f));
            night = LmyPages(guest, kLmyNight) - night;
            bed = LmyPages(parent, kLmyNight) - bed;

            string line = "new pages: sibling " + sib + ", homework " + copied + ", night " + night + "; at home " + bed + ", the parent's own page " + own;
            return line + "; verdict: " + (own != 1 ? "SETUP" : bed != 0 ? "WRONG" : sib + copied + night == 0 ? "BROKEN" : sib == 1 && copied == 1 && night == 1 ? "FIXED" : "WRONG");
        }

        public static object LostMemoriesCheck(string what) { return TcCheck("lostmemories", what, kLmy, "make", new TcForce(LmyMake), "force", new TcForce(LmyForce)); }

        // ---- gossipquiet ---------------------------------------------------------------------------------------------
        static int GsqShown()
        {
            int n = 0;
            NotificationManager m = NotificationManager.Instance;
            if (m == null) return -1;
            IDictionary all = (IDictionary)typeof(NotificationManager).GetField("mNotifications", kInstAll).GetValue(m);
            foreach (object list in all.Values) n += ((ICollection)list).Count;
            return n;
        }

        static string GsqForce(Sim me)
        {
            Sim a = TcNpc(PizzaDelivery.Instance, me), b = TcNpc(PizzaDelivery.Instance, me), about = null;
            foreach (Sim s in me.Household.Sims) if (s != me && s.IsHuman && s.SimDescription.ChildOrAbove) { about = s; break; }
            if (a == null || b == null || about == null || GsqShown() < 0) return "two talkers " + (a != null && b != null) + ", third Sim " + (about != null) + ", notices " + GsqShown() + "; verdict: SETUP";
            ActiveTopic topic = new ActiveTopic("Talk About Third Party", about.SimDescription, a.SimDescription);
            if (topic.Parameter != about.SimDescription) return "the topic is not about the third Sim; verdict: SETUP";
            int n = GsqShown();
            SocialCallback.OnGossipAboutOther(a, b, "Gossip About Other", topic, null);
            int far = GsqShown() - n;
            n = GsqShown();
            SocialCallback.OnGossipAboutOther(a, me, "Gossip About Other", topic, null);
            int near = GsqShown() - n;

            // making up the text stays: a piece of news with words of its own for a family-minded speaker teaches the listener that trait
            a.TraitManager.RemoveAllElements();
            a.TraitManager.AddElement(TraitNames.FamilyOriented);
            if (!a.TraitManager.HasElement(TraitNames.FamilyOriented)) return "the speaker did not get the trait; verdict: SETUP";
            Relationship two = Relationship.Get(a.SimDescription, b.SimDescription, true);
            if (two.InformationAbout(a.SimDescription).KnowsTrait(TraitNames.FamilyOriented)) return "the listener knows the speaker's trait already; verdict: SETUP";
            for (int k = Gossip.CurrentGossip().Count - 1; k >= 0; k--)
            {
                GossipElement e = Gossip.CurrentGossip().GetElement(k);
                if (e.Arg1 == about.SimDescription || e.Arg2 == about.SimDescription) Gossip.CurrentGossip().Remove(e);
            }
            Gossip.AddGossip(GossipType.Twins, about.SimDescription);
            SocialCallback.OnGossipAboutOther(a, b, "Gossip About Other", topic, null);
            bool own = two.InformationAbout(a.SimDescription).KnowsTrait(TraitNames.FamilyOriented);

            // the learning stays: the speaker knows a trait, the listener does not
            bool had = false, learned = false;
            Relationship r = Relationship.Get(a.SimDescription, about.SimDescription, true);
            foreach (Trait t in about.TraitManager.List)
            {
                if (!t.IsVisible || !t.CanBeLearnedThroughConversation) continue;
                r.InformationAbout(about.SimDescription).LearnTrait(t.Guid, a.SimDescription, about.SimDescription);
                had = r.InformationAbout(about.SimDescription).KnowsTrait(t.Guid);
                if (!had) continue;
                SocialCallback.OnGossipAboutOther(a, b, "Gossip About Other", topic, null);
                Relationship q = Relationship.Get(b.SimDescription, about.SimDescription, false);
                learned = q != null && q.InformationAbout(about.SimDescription).KnowsTrait(t.Guid);
                break;
            }
            string line = "notices: two neighbours " + far + ", with the selected Sim " + near + "; speaker knows a trait " + had + ", listener learned it " + learned + ", learned the speaker's own trait " + own;
            return line + "; verdict: " + (near != 1 || !had ? "SETUP" : !learned || !own ? "WRONG" : far == 1 ? "BROKEN" : far == 0 ? "FIXED" : "WRONG");
        }

        public static object GossipQuietCheck(string what) { return TcCheck("gossipquiet", what, kGsq, "force", new TcForce(GsqForce)); }

        // ---- shortseason ---------------------------------------------------------------------------------------------
        // EA's own daily test, an hour into the days from..to of this season; the days on which it celebrates.
        static string ShsDays(int day, int from, int to) { return ShsDays(new Anniversary(SeasonsManager.CurrentSeason, day), from, to); }

        static string ShsDays(Anniversary a, int from, int to)
        {
            string days = "";
            long start = SeasonsManager.StartTime.Ticks;
            for (int d = from; d <= to; d++)
            {
                SimClock.TicksAdvanced += start + SimClock.ConvertToTicks(d * 24f + 1f, TimeUnit.Hours) - SimClock.CurrentTicks;
                if ((int)SeasonsManager.DaysElapsed != d) return "clock";
                if (a.CheckForAnniversary()) days += (days.Length == 0 ? "" : "+") + d;
            }
            return days.Length == 0 ? "never" : days;
        }

        static string ShsForce(Sim me)
        {
            if (!SeasonsManager.Enabled) return "no seasons; verdict: SETUP";
            object all = typeof(SeasonsManager).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            object progress = typeof(SeasonsManager).GetField("mProgressManager", kInstAll).GetValue(all);
            object box = progress.GetType().GetField("mDaysPerSeason", kInstAll).GetValue(progress);  // a private SeasonVariable<int>: one number per season
            FieldInfo values = box == null ? null : box.GetType().GetField("mValues", kInstAll);
            int[] lengths = values == null ? null : values.GetValue(box) as int[];
            Season now = SeasonsManager.CurrentSeason;
            int at = SeasonsManager.GetIndexFromSeason(now);
            if (lengths == null || at < 0 || at >= lengths.Length || !SeasonsManager.GetSeasonEnabled(now)) return "season lengths " + (lengths != null) + ", season on " + SeasonsManager.GetSeasonEnabled(now) + "; verdict: SETUP";
            long clock = SimClock.TicksAdvanced;
            int was = lengths[at];
            string fits, late, edge, running, twice, fresh;
            try
            {
                lengths[at] = 7;
                if ((int)SeasonsManager.GetSeasonLength(now) != 7) return "the season did not get 7 days; verdict: SETUP";
                fits = ShsDays(4, 0, 6);
                late = ShsDays(10, 0, 6);
                edge = ShsDays(7, 0, 6);
                running = ShsDays(12, 8, 10);
                // celebrated on day 4, then the season is cut to 3 days; and a couple who married on day 4 of this very season
                Anniversary old = new Anniversary(now, 4), young;
                twice = ShsDays(old, 4, 4);
                young = new WeddingAnniversary(now, 4);  // married now: the clock stands on day 4
                lengths[at] = 3;
                twice += " then " + ShsDays(old, 5, 6) + " (" + old.AnniversaryCount + ")";
                fresh = ShsDays(young, 5, 6) + " (" + young.AnniversaryCount + ")";
            }
            finally { lengths[at] = was; SimClock.TicksAdvanced = clock; }
            string line = "season of 7 days (0 to 6), celebrated on day: married on 4 " + fits + ", on 10 " + late + ", on 7 " + edge + "; season cut on day 8, married on 12: " + running + "; cut to 3 after day 4: celebrated on " + twice + ", just married " + fresh;
            return line + "; verdict: " + (fits != "4" ? "SETUP" : late == "never" && edge == "never" && twice == "4 then 5+6 (3)" && fresh == "5+6 (2)" ? "BROKEN" : late == "6" && edge == "6" && running == "8" && twice == "4 then never (1)" && fresh == "never (0)" ? "FIXED" : "WRONG");
        }

        public static object ShortSeasonCheck(string what) { return TcCheck("shortseason", what, kShs, "force", new TcForce(ShsForce)); }
    }
}
