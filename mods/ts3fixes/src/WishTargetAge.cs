using System;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // wishtargetage (docs/12410, default ON): no wish about a Sim whose age makes it impossible ("Sing Karaoke With <baby>").
    // EA bug: ActiveDreamNode.RunCheckFunction tests the age of the wish's owner, but of the named Sim only self, contactable, species
    // and dead. Some check functions test the age themselves (Play Catch, Invite Over, every social through ActionData.Test);
    // 85 wishes (255 visible nodes in EA's trees) have no check function or one that leaves an age out.
    // Where: WlNode.TestHook (WishListenerFixes.cs, the one swap of ActiveDreamNode.Test). EA asks Test when a wish is offered
    // (ScoreChildren, ActivateTreeForSim) and at its two-hour retest of shown and promised wishes (RetestNode), so wishes in
    // old saves are covered too. Only EA's answer "becomes active" is changed:
    //   too young (can still grow into it)  kBecomeActiveButNonVisible, EA's own answer in its age tests
    //   too old, or the wish is promised    kThrowAway, EA's answer for a named Sim who died: the promise slot is freed. (The
    //                                       other answer would leave a promised wish in its slot: CancelDream skips the slots.)
    // Wishes exist for Sims of the player's household only, so there is no hh twin.
    public static partial class Fixes
    {
        const int kWtaWould = 119871, kWtaHidden = 119872, kWtaThrown = 119873, kWtaPromised = 119874, kWtaErrors = 119875;

        // Bits of CASAgeGenderFlags; CASAGSAvailabilityFlags has the same seven for humans.
        const uint kWtaChildUp = 0x7C, kWtaTeenUp = 0x78, kWtaAdultUp = 0x70, kWtaTeen = 0x08, kWtaSchool = 0x0C, kWtaBedtime = 0x06, kWtaAll = 0x7F;

        // The ages the named Sim may have, from EA's test of the interaction that fulfils the wish. 0 = no rule here.
        internal static uint WtaAges(uint id)
        {
            switch (id)
            {
                // The partner takes part himself: EA lets nobody below child do so.
                case 203586761:  // Sing Karaoke With: KaraokeMachine.SingWith
                case 3910153237: // Beat in a ranked chess match: ChessTable
                case 203586841:  // Play Domino With: DominoTable
                case 202590073:  // Horseshoes: HorseshoeCourt
                case 153251757:  // Sim Kubb: GnubbField
                case 202590019:  // Do a Spin with: SkatingRink
                case 202590129:  // Skating on a Pond With: SkatingRink
                case 182619878:  // Water Slide: SlippySlide
                case 181672942:  // Play in Treehouse: Treehouse.IsValidTarget
                case 203586821:  // Photo in photobooth: PhotoBooth
                case 203587278:  // Look Up On Holo Computer: HoloComputer
                case 160061165:  // Style: Styling
                case 203586747:  // Ensorcel: OccultGenie
                case 203586750:  // Remove: OccultGenie
                case 704491678: case 2066557843:  // Call, Call at home: Phone.CanCallSim
                case 2045182524: // Be invited over by: Phone.CanCallSim, the caller
                case 1494523416: // Invite to party: Party.CanInviteToParty
                // EA leaves the age to the tuning of the partner's interaction; no baby or toddler can stand, play or read.
                case 171384830:  // Jam with
                case 203587229:  // Throw Flying Disc with
                case 153251763:  // Play on a Trampoline
                case 204000011:  // Play In The Ocean With
                case 203586844:  // Challenge to Simfest Duel
                case 203586934:  // Challenge to Spellcasting Duel
                case 186847933:  // Be Read to Sleep by
                case 2969071852: // Have do homework for me
                case 171540818: case 171540819: case 171540820:  // Tell to Joke / Dance / Kiss someone
                    return kWtaChildUp;

                case 3778177688: // Athletically train: AthleticGameObject, TrainingDummy
                case 202590114:  // Slow Dance With: Stereo.DanceTogether
                case 203587239:  // Send a Text to: SimCanTextWithActor
                case 203587081:  // Ping Pong: PingPongTable
                case 202590121:  // Abduct with UFO: CarUFO
                case 203586914: case 203586918: case 203586916: case 203586909: case 203586910: case 203586912: case 203586911:  // Cast ... on: CastSpell.CommonSpellTests
                case 231592591:  // Cast Reanimation: CastReanimate
                    return kWtaTeenUp;

                // Dates: EA's CanGoOnDateCheckFunction rejects a child, not a toddler or a baby.
                case 1466009180: case 1214309986: case 757290510: case 616209645: case 2247907216: case 3156717533:
                    return kWtaTeenUp;

                // WooHoo wishes without EA's WooHooWithSimCheckFunction (bed and hot tub have it).
                case 202590013:  // Igloo
                case 202590103:  // Leaf Pile
                case 181672946:  // Treehouse
                case 2660693952: // Tent
                case 202586856:  // Hay Stack
                    return kWtaAdultUp;

                case 191068869:  // Finish Teaching to Drive: LearnToDriveSkill
                case 186506585:  // Go To Prom with: PromSituation
                    return kWtaTeen;

                case 491174647:  // Work on homework with
                case 3512359224: // Help with homework: Homework.OwningSimDescription
                case 1542439519: // Copy homework
                case 4245925905: // Tutor for school: social Tutor Sim, TutorObject
                case 189715109:  // See stop failing
                    return kWtaSchool;

                case 186847931:  // Read to Sleep: Crib (toddler) and Bed (child) TestReadToSleep
                    return kWtaBedtime;
                default: return 0;
            }
        }

        // Wishes that a social fulfils without EA asking the social's own test: the ages come from the loaded social data.
        internal static string WtaSocial(uint id)
        {
            switch (id)
            {
                case 171384832: return "Ask To Form Band";
                case 203587154: return "FlowerKiss";
                case 203587061: return "Ask for DNA Sample";
                case 203586778: return "Give Track Mix";
                case 203586779: return "Talk About DJ Skill";
                case 203587254: return "High Five";
                case 203586867: return "Werewolf Cursed Bite";
                case 183816893: return "Harass Sim With Cane";
                case 203587059: return "Ink Blot Test";
                case 203587060: return "Stimulus Response Test";
                case 160061199: return "Give Fashion Advice";
                case 160061202: return "Discuss Fashion";
                case 203587292: case 203587296: return "Use Happiness Beam";
                case 203586901: return "Perform Private Reading";
                case 203587152: return "Mind Meld";
                case 203587150: return "Trivia Challenge";
                case 4053152458: case 355250510: return "Spar";
                case 889899397: case 173895826: case 173895827: case 173895828: case 203587248: return "Guitar Serenade";  // EA's one social for all instruments
                default: return null;
            }
        }

        // Dates: teens with teens, grown-ups with grown-ups, as in EA's check function, which "Have a great date" lacks.
        internal static bool WtaSameStage(uint id, uint owner, uint named)
        {
            return id != 3156717533 || (owner == kWtaTeen) == (named == kWtaTeen);
        }

        // 0 = the age is right, 1 = too young, 2 = too old.
        internal static int WtaJudge(uint ages, uint named)
        {
            if (ages == 0 || named == 0 || (ages & named) != 0) return 0;
            return ages > named ? 1 : 2;  // an allowed age above this one is still to come
        }

        static uint WtaSocialAges(string social, bool namedActs)
        {
            ActionData d = ActionData.Get(social);
            return d == null ? 0 : (uint)((ulong)(namedActs ? d.ActorAgeSpeciesAllowed : d.TargetAgeSpeciesAllowed) & kWtaAll);
        }

        static uint WtaRule(ActiveDreamNode n)
        {
            uint id = n.PrimitiveId;
            uint ages = WtaAges(id);
            if (ages != 0) return ages;
            string social = WtaSocial(id);
            if (social != null) return WtaSocialAges(social, false);
            // Every other wish for a social: EA names the wish after the social. SocialCore skips the age of a Sim who is not in town.
            SocialNodeInstance s = n.NodeInstance as SocialNodeInstance;
            if (s == null || s.TriggerEvent != EventTypeId.kSocialInteraction || s.Primitive.Name == null) return 0;
            return WtaSocialAges(s.Primitive.Name, s.Action == SocialNodeInstance.SocialAction.kReciever);
        }

        // From WlNode.TestHook, after EA's answer.
        static ActiveNodeBase.CheckResult WtaAfter(object self, ActiveNodeBase.CheckResult ea)
        {
            if (ea != ActiveNodeBase.CheckResult.kBecomeActive) return ea;
            try
            {
                ActiveDreamNode n = self as ActiveDreamNode;
                if (n == null || n.NodeInstance.SubjectType != DreamNodePrimitive.InputSubjectType.Sim || n.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return ea;
                if (!n.IsVisible && !n.IsOneOffNode || n.IsMajorWish) return ea;
                uint ages = WtaRule(n);
                if (ages == 0) return ea;
                IMiniSimDescription named = n.Subject.SimDescription;
                if (named == null || !named.IsHuman) return ea;
                uint age = (uint)named.Age & kWtaAll;
                int wrong = WtaJudge(ages, age);
                if (wrong == 0 && !WtaSameStage(n.PrimitiveId, (uint)n.Owner.SimDescription.Age & kWtaAll, age)) wrong = 1;
                if (wrong == 0) return ea;
                int[] c = PatchCounters();
                if (!ShortcutOn("wishtargetage")) { c[kWtaWould]++; return ea; }
                if (n.IsPromised) { c[kWtaPromised]++; return ActiveNodeBase.CheckResult.kThrowAway; }
                c[wrong == 1 ? kWtaHidden : kWtaThrown]++;
                return wrong == 1 ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : ActiveNodeBase.CheckResult.kThrowAway;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWtaErrors]++; return ea; }
        }

        // Harness check, read-only. "run": the rules and the hook; "result": the counters.
        public static object WishTargetAgeCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 119871=" + c[kWtaWould] + ", hidden 119872=" + c[kWtaHidden] + ", thrown 119873=" + c[kWtaThrown] + ", promised 119874=" + c[kWtaPromised] + ", errors 119875=" + c[kWtaErrors];
            string head = "wishtargetage " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn("wishtargetage") ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return "wishtargetage <run|result>";
            bool ok = WtaJudge(WtaAges(203586761), 1) == 1 && WtaJudge(WtaAges(203586761), 2) == 1 && WtaJudge(WtaAges(203586761), 4) == 0 && WtaJudge(WtaAges(203586761), 0x40) == 0
                && WtaJudge(WtaAges(186847931), 1) == 1 && WtaJudge(WtaAges(186847931), 2) == 0 && WtaJudge(WtaAges(186847931), 0x20) == 2 && WtaJudge(WtaAges(186506585), 0x10) == 2
                && WtaAges(1050580314) == 0 && WtaSocial(1050580314) == null && WtaJudge(0, 1) == 0
                && !WtaSameStage(3156717533, 0x20, 8) && WtaSameStage(3156717533, 8, 8) && EpSwapCount(typeof(WlNode)) >= 1;
            return head + "rules and hook " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
