// docs/handoff/clouded-situations-1228.md: which running situation (EA event) of a non-household Sim may hold a far, unseen lot.
// The table only (pure). A builder adds or changes a row here; an unknown name, a mod's class and a row not proven stay on hold.
using System;
using System.Collections;
using System.Reflection;

namespace Ts3Fixes
{
    public static class OsSituationCore
    {
        // groups of the events design, section 2.2
        public const int kUnread = 0, kFree = 1, kHouseParty = 2, kNpcParty = 3, kService = 4, kFarEvent = 5, kChat = 6;

        // EA class names (the root class or a class derived from it, never a child state). A class not listed is kUnread: it holds
        static readonly string[] sFree = { "GroupingSituation", "VisitSituation", "GoHereWithSituation", "InviteToLotSituation",
            "PrivacySituation", "GenericPrivacySituation", "BusyCrowd", "PaperBoySituation",
            "ShowerPrivacySituation", "BathtubPrivacySituation", "SpongeBathPrivacySituation", "ToiletSituation", "UrinalSituation", "WooHooPrivacySituation" };
        // the rows of sFree whose two gate questions are answered (1.67 and 1.69); the others hold. RecloudCore.NpcSituationOk is another
        // question (may EA's cancel be sent) and says nothing about a body that goes: its two classes are not read to the end yet
        static readonly string[] sFreeRead = { "GenericPrivacySituation", "InviteToLotSituation", "PaperBoySituation", "BusyCrowd",
            "PrivacySituation", "ShowerPrivacySituation", "BathtubPrivacySituation", "SpongeBathPrivacySituation", "ToiletSituation",
            "UrinalSituation", "WooHooPrivacySituation", "NpcParty", "NpcBonfireParty", "NpcCostumeParty", "NpcFeastParty", "NpcHouseParty",
            "NpcJuiceKeggerParty", "NpcMasqueradeBallParty", "NpcPoolParty", "NpcTailgatingParty", "NpcVictoryParty", "NpcVideoGameLANParty", "VisitSituation", "GroupingSituation", "GoHereWithSituation" };
        static readonly string[] sHouseParty = { "HouseParty", "BirthdayParty", "PoolParty", "FeastParty", "Funeral", "CostumeParty",
            "SlumberParty", "WildParty", "TeenParty", "JuiceKeggerParty", "BonfireParty", "GiftGivingParty", "VictoryParty",
            "MasqueradeBall", "TailgatingParty", "CampaignFundraiser", "VideoGameLANParty" };
        static readonly string[] sNpcParty = { "NpcParty", "NpcBonfireParty", "NpcCostumeParty", "NpcFeastParty", "NpcHouseParty",
            "NpcJuiceKeggerParty", "NpcMasqueradeBallParty", "NpcPoolParty", "NpcTailgatingParty", "NpcVictoryParty", "NpcVideoGameLANParty" };
        static readonly string[] sService = { "UniversityMascotSituation", "MascotIntroSituation", "TutorialNpcSituation", "BabysitterSituation",
            "BartenderServiceSituation", "BurglarSituation", "ButlerSituation", "DancerServiceSituation", "FakeMetaAutonomySituation",
            "FirefighterSituation", "GrimReaperSituation", "MaidSituation", "MailCarrierSituation", "NewspaperDeliverySituation",
            "PerformerSituation", "PizzaDeliverySituation", "PoliceSituation", "RepairmanSituation", "RepomanSituation",
            "ResortMaintenanceSituation", "ResortWorkerSituation", "SocialWorkerAdoptionSituation", "SocialWorkerChildAbuseSituation",
            "SocialWorkerPetAdoptionSituation", "SocialWorkerPetPutUpSituation", "TimeTravelerSituation" };
        static readonly string[] sFarEvent = { "WeddingParty", "WeddingCeremony", "BachelorParty", "PromSituation", "CollegeGraduation",
            "FieldTripSituation", "AcademicLectureSituation", "AcademicLabSituation", "OrientationSituation", "AutographSessionSituation",
            "FreeClinicSessionSituation", "VaccinationSessionSituation", "FilmCareerSituation", "HoldAuditionSituation",
            "PromoteMovieSituation", "ImprovedProtestSituation", "BarBrawlSituation", "TrickOrTreatSituation",
            "HolographicProjectionSituation", "ForeignVisitorsSituation" };
        // a chat: only who is in it counts (as RtNcSituations)
        static readonly string[] sChat = { "GroupInteractionSituation", "SocialGroupInteractionSituation" };

        static bool In(string[] l, string name) { return Array.IndexOf(l, name) >= 0; }

        // ea: the class is in EA's own assembly; a mod's class of the same name is unknown
        public static int Group(string name, bool ea)
        {
            if (!ea) return kUnread;
            if (In(sFree, name)) return kFree;
            if (In(sHouseParty, name)) return kHouseParty;
            if (In(sNpcParty, name)) return kNpcParty;
            if (In(sService, name)) return kService;
            if (In(sFarEvent, name)) return kFarEvent;
            if (In(sChat, name)) return kChat;
            return kUnread;
        }

        // the body may go and EA's participant-deleted path ends or thins the situation, with no result lost
        public static bool BodyMayGo(string name, bool ea) { return ea && In(sFreeRead, name); }

        // NPC party: nobody before the party has arrived and while the host has no body; NPC guests are taken off the party, then
        // their bodies may go; the host only once no party is left to name it
        public const int kNpcGo = 0, kNpcHold = 1, kNpcHost = 2, kNpcLeave = 3;
        public static int NpcPartyStep(bool isHost, bool hostBody, bool arrived, bool isGuest)
        {
            if (!hostBody || !arrived) return kNpcHold;
            if (isHost) return kNpcHost;
            return isGuest ? kNpcLeave : kNpcGo;
        }

        // a visit loses its guest first: hosts gone before the guest start GuestLeftAlone, which may teleport the guest outside
        public static bool VisitMayGo(bool isGuest, bool guestGone) { return isGuest || guestGone; }

        // go-here-with: followers first, then the owner, then the leader. When the leader or owner goes, EA tells the event about every
        // follower, and a live failed follower is teleported. ownerLive: an owner who is not also the leader
        public static bool GoHereMayGo(bool isLeader, bool isOwner, bool ownerLive, bool followerLive)
        {
            if (isLeader) return !ownerLive && !followerLive;
            return !isOwner || !followerLive;
        }

        // the privacy situation has no result, the interaction around it does (pregnancy, relationship, moodlets): wait for its end.
        // Matched by type name (bed, shower, hot tub, try-for-baby); another class of such a name only waits too
        public static bool IsWooHoo(string type) { return type != null && (type.Contains("WooHoo") || type.Contains("TryForBaby")); }
        // the wait must end: after this many sim-hours the interaction counts as stuck and the body goes
        public const float kWooHooWaitHours = 3f;
        public static bool WooHooWaitOver(float since, float now) { return now - since >= kWooHooWaitHours; }

        // one lot decision asks for each of the event's Sims in one go: the walk of the world's Sims is reused inside one sim tick, and
        // never longer than kWalkReuseUs (a paused game keeps its tick while the player changes the household)
        public const long kWalkReuseUs = 100000;
        public static bool WalkReuse(bool sameTick, long ageUs) { return sameTick && ageUs >= 0 && ageUs < kWalkReuseUs; }

        // the default for every other class
        public static string HoldWhy(string name) { return "situation:" + (string.IsNullOrEmpty(name) ? "?" : name); }
    }

    // Who a running situation names, read only: every field of it (private and base ones), the items of lists, arrays and maps, pairs,
    // helper objects and the targets of delegates. ask answers for one object. Unlike DesimRefsCore.Scrub, what cannot be read, is too
    // deep or too much is an answer that holds.
    // shortcut: a Sim named only by a number (description id, object id) is seen only in the fields of sIdFields; the read of a class must
    // name every such field before its row is added.
    public static class OsScopeCore
    {
        public const int kPass = 0, kWalk = 1, kHold = 2;   // nobody of the household and not read further / read its fields / holds
        public const int kDepth = 5, kObjects = 2000, kChain = 16;
        public delegate int Ask(object o);

        // EA fields that name a Sim by number: the value, or the keys of a map
        static readonly string[] sIdFields = { "BroughtOverPetId", "mRelationshipDictionary", "mExcellentGroupieId", "mNPCLeavingResult",
            "mFailureHandledSims", "mOpportunityPushedSims", "mTimeForSimToLeave" };
        // such a number, handed to ask: only kPass (it resolves to a Sim of no household) lets it through
        public sealed class IdRef { public readonly object Id; public IdRef(object id) { Id = id; } }

        // null = no household, selected or unknown-scope Sim and all of it read; else the field and the reason
        // NpcParty.mOpportunityPushedSims: household guests once offered the opportunity (an offer cooldown), not who is at the party
        static bool History(Type t, string field)
        {
            if (field != "mOpportunityPushedSims") return false;
            for (; t != null; t = t.BaseType) if (t.Name == "NpcParty") return true;
            return false;
        }

        public static string Named(object situation, Ask ask)
        {
            int left = kObjects;
            try { return Fields(situation, ask, 0, ref left); }
            catch (Exception x) { return "unreadable:" + x.GetType().Name; }
        }

        static string Fields(object o, Ask ask, int depth, ref int left)
        {
            foreach (FieldInfo f in DesimRefsCore.FieldsOf(o.GetType()))
            {
                if (History(o.GetType(), f.Name)) continue;
                string r;
                try { r = Array.IndexOf(sIdFields, f.Name) < 0 ? Value(f.GetValue(o), ask, depth, ref left) : Ids(f.GetValue(o), ask, depth, ref left); }
                catch (Exception x) { r = "unreadable:" + x.GetType().Name; }
                if (r != null) return f.Name + "." + r;
            }
            return null;
        }

        static string Ids(object v, Ask ask, int depth, ref int left)
        {
            if (v == null) return null;
            IDictionary d = v as IDictionary;
            if (d == null) return Id(v, ask, ref left);
            string r;
            foreach (DictionaryEntry x in d)
                if ((r = Id(x.Key, ask, ref left)) != null || (r = Value(x.Value, ask, depth + 1, ref left)) != null) return r;
            return null;
        }

        static string Id(object id, Ask ask, ref int left)
        {
            if (id is ulong && (ulong)id == 0UL) return null;   // unset: names nobody
            if (left-- <= 0) return "too-much";
            return ask(new IdRef(id)) == kPass ? null : "id";
        }

        static string Value(object v, Ask ask, int depth, ref int left)
        {
            if (v == null || v is string || v.GetType().IsPrimitive || v is Enum) return null;
            if (--left < 0) return "too-much";
            int a = ask(v);
            if (a == kPass) return null;
            if (a != kWalk) return "household";
            if (depth >= kDepth) return "too-deep";
            string r;
            Delegate g = v as Delegate;
            if (g != null)
            {
                foreach (Delegate x in g.GetInvocationList()) if ((r = Value(x.Target, ask, depth + 1, ref left)) != null) return r;
                return null;
            }
            IDictionary d = v as IDictionary;
            if (d != null)
            {
                foreach (DictionaryEntry e in d)
                    if ((r = Value(e.Key, ask, depth + 1, ref left)) != null || (r = Value(e.Value, ask, depth + 1, ref left)) != null) return r;
                return null;
            }
            IList l = v as IList;
            if (l != null)
            {
                foreach (object x in l) if ((r = Value(x, ask, depth + 1, ref left)) != null) return r;
                return null;
            }
            return Fields(v, ask, depth + 1, ref left);
        }

        // one Sim of the world and its own list of situations: a household Sim holds when the event is on its list or the list cannot be read
        public static bool SimHolds(bool household, bool listRead, bool onList) { return household && (!listRead || onList); }
    }
}
