using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12232 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Parties are planned 12 hours ahead and ended at once with EA's own Exit; nobody goes there.
    public static partial class Handlers
    {
        static void RegisterForceEventRest()
        {
            Dispatcher.Register("promdateage_force", delegate (Args a) { return FerqRun(a, 0); });
            Dispatcher.Register("boothflirty_force", delegate (Args a) { return FerqRun(a, 1); });
            Dispatcher.Register("bachelorleft_force", delegate (Args a) { return FerqRun(a, 2); });
            Dispatcher.Register("bachelorretry_force", delegate (Args a) { return FerqRun(a, 3); });
            Dispatcher.Register("celebinvitelost_force", delegate (Args a) { return FerqRun(a, 4); });
        }

        static readonly string[] kFerqSwitch = { "promdateage", "boothflirty", "bachelorleft", "bachelorretry", "celebinvitelost" };
        static readonly int[] kFerqWould = { 114650, 114653, 114656, 114659, 114662 };
        const BindingFlags kFerqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFerqBase;
        static bool sFerqSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FerqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        const string kFerqTopic = "Bachelor Party", kFerqOutfit = "Bachelor Party Outfit";
        delegate void FerqSimFn(Sim s);
        delegate bool FerqReady(Party.PartyType type, List<SimDescription> hosts, out Sim host, out List<SimDescription> guests);
        static readonly FieldInfo sFerqLevelF = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kFerqAll);
        static readonly FieldInfo sFerqPartyF = typeof(NpcParty).GetField("sNpcParty", kFerqAll);
        static PromSituation sFerqProm;   // made by the test
        static SimDescription sFerqA, sFerqB;
        static Sim sFerqGuest;
        static KissingBooth sFerqBooth;
        static BachelorParty sFerqParty;
        static NpcParty sFerqNpc, sFerqTest;  // the party that was planned already, the party of the test
        static uint sFerqLevel;
        static ulong sFerqHostId;
        static bool sFerqMade, sFerqFlirty, sFerqAttractive, sFerqHad, sFerqStatics, sFerqForgot, sFerqBug;
        static string sFerqWhat;

        static Delegate FerqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFerqAll)); }  // bind-ok: EA's concrete method
        static void FerqSet(object o, Type t, string f, object v) { t.GetField(f, kFerqAll).SetValue(o, v); }
        static PromSituation FerqProm() { return (PromSituation)typeof(PromSituation).GetField("sInstance", kFerqAll).GetValue(null); }
        static DateAndTime FerqLater() { return SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(12f, TimeUnit.Hours)); }

        static Sim FerqHost()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null || !a.SimDescription.YoungAdultOrAbove) throw new McpException("no active adult Sim with a home");
            if (Party.IsGuestOrHostAtAParty(a)) throw new McpException("the active Sim has a party already");
            return a;
        }

        // A bachelor party of the active Sim, planned for 12 hours from now, as the phone does it.
        static BachelorParty FerqPlan(Sim guest)
        {
            Sim host = FerqHost();
            return new BachelorParty(host.LotHome, host, new List<SimDescription>(new SimDescription[] { guest.SimDescription }), OutfitCategories.Everyday, FerqLater());
        }

        // For the repros with a real save. forget: what a new session does to the static. loaded: what the save brought back.
        static object FerqDo(string what, Dictionary<string, object> r)
        {
            if (what == "note") { sFerqHostId = sFerqA.SimDescriptionId; r["ready"] = true; return r; }
            if (what == "forget")
            {
                // a load follows and links the party of the save itself: the undo must not write the party of before over it
                sFerqLevelF.SetValue(null, 0u);
                sFerqForgot = sFerqStatics;
                sFerqStatics = false;
                r["ready"] = true;
                return r;
            }
            if (what == "retry")
            {
                SimDescription d = SimDescription.Find(sFerqHostId);
                if (d == null) throw new McpException("the host is not in the save");
                r["line"] = "bachelorretry after the load: party used up " + d.HadBachelorParty + "; verdict: " + (d.HadBachelorParty ? "BROKEN" : "KEPT");
                return r;
            }
            if (what == "celeb")
            {
                uint level = (uint)sFerqLevelF.GetValue(null);
                sFerqLevelF.SetValue(null, 0u);
                r["line"] = "celebinvitelost after the load: invitation of level " + level + "; verdict: " + (level == 3u ? "KEPT" : "BROKEN") + "; EA's daily roll answers to class " + typeof(NpcParty).GetMethod("ScheduleTodaysParty", kFerqAll).DeclaringType.Name;
                return r;
            }
            throw new McpException("do: note|forget|retry|celeb");
        }

        static object FerqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFerqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FerqUndo(); sFerqSet = true; FerqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFerqSet; FerqUndo(); return r; }
            if (!sFerqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114664) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFerqBase = (int[])c.Clone(); FerqTrigger(part, r); return r; }
            if (op == "do") return FerqDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFerqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFerqWould[part];
            int would = c[ws] - sFerqBase[ws], fixd = c[ws + 1] - sFerqBase[ws + 1], err = c[ws + 2] - sFerqBase[ws + 2];
            bool bug;
            string detail = FerqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FerqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFerqSwitch[part];
            switch (sw)
            {
                case "promdateage":
                {
                    Sims3.Gameplay.Abstracts.RabbitHole school = PromSituation.FindValidLocation();
                    if (FerqProm() == null)
                    {
                        if (school == null) throw new McpException("no school in town");
                        PromSituation.Create();
                        sFerqProm = FerqProm();
                        if (sFerqProm == null) throw new McpException("EA announced no prom");
                    }
                    sFerqA = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.Teen && !PromSituation.HasPromDate(s)) { sFerqA = s.SimDescription; break; }
                    if (sFerqA == null) throw new McpException("no teen without a prom date in the world");
                    sFerqB = FerqPick().SimDescription;
                    if (PromSituation.HasPromDate(sFerqB)) throw new McpException("the adult has a prom date already");
                    break;
                }
                case "boothflirty":
                {
                    // By its key: the game's two booths (KissingBoothMale, KissingBoothFemale) have plain numbers, not the hash of a name.
                    sFerqBooth = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B095, 0x319E4F1D, 0x78000000)) as KissingBooth;
                    if (sFerqBooth != null) sFerqMade = true;
                    else foreach (KissingBooth b in Sims3.Gameplay.Queries.GetObjects<KissingBooth>()) if (b != null && !b.HasBeenDestroyed && !b.InUse) { sFerqBooth = b; break; }
                    if (sFerqBooth == null) throw new McpException("no kissing booth (Seasons is not installed, or none is free in town)");
                    sFerqFlirty = sFerqBooth.IsFlirty;
                    sFerqAttractive = sFerqBooth.IsAttractive;
                    break;
                }
                case "bachelorleft":
                {
                    sFerqGuest = FerqPick();
                    sFerqParty = FerqPlan(sFerqGuest);
                    sFerqParty.Guests.Add(sFerqGuest.AssignRole(sFerqParty));
                    FerqSimFn mood = (FerqSimFn)FerqFn(typeof(FerqSimFn), sFerqParty, typeof(BachelorParty), "AddBachelorPartyEffects");
                    mood(sFerqGuest);
                    string prefix = Sims3.Gameplay.CAS.OutfitUtils.GetAgePrefix(sFerqGuest.SimDescription.Age, true) + Sims3.Gameplay.CAS.OutfitUtils.GetGenderPrefix(sFerqGuest.SimDescription.Gender);
                    sFerqGuest.PushSwitchToSpecialOutfitInteraction(OutfitCategories.Everyday, 0, ResourceKey.CreateOutfitKeyFromProductVersion(prefix + "BachelorRandom1", ProductVersion.EP4), kFerqOutfit);
                    break;
                }
                case "bachelorretry":
                {
                    sFerqA = FerqHost().SimDescription;
                    sFerqHad = sFerqA.HadBachelorParty;
                    sFerqA.SetHadBachelorParty();
                    break;
                }
                case "celebinvitelost":
                {
                    if (sFerqLevelF == null || sFerqPartyF == null) throw new McpException("NpcParty fields not found");
                    sFerqNpc = (NpcParty)sFerqPartyF.GetValue(null);
                    sFerqPartyF.SetValue(null, null);
                    sFerqLevel = (uint)sFerqLevelF.GetValue(null);
                    sFerqLevelF.SetValue(null, 0u);
                    sFerqStatics = true;
                    // EA draws: one time in four only people the active family knows may be the host (for a new family nobody fits), and
                    // the order of hosts and a celebrity guest are random too. All residents are asked here, up to 20 draws.
                    FieldInfo known = typeof(NpcParty).GetField("kChanceForceKnownNpcPartyHost", BindingFlags.Static | BindingFlags.NonPublic);
                    object was = known == null ? null : known.GetValue(null);
                    bool begun = false;
                    try
                    {
                        if (known != null) known.SetValue(null, 0f);
                        for (int i = 0; i < 20 && !begun; i++) begun = NpcParty.StartNpcParty(FerqLater(), OutfitCategories.Everyday, Party.PartyType.NpcParty);
                    }
                    finally { if (known != null) known.SetValue(null, was); }
                    if (!begun) throw new McpException("EA found no host or guests for an NPC party in 20 draws among " + NpcParty.GetCandidateHosts(Party.PartyType.NpcParty).Count + " people");
                    sFerqTest = (NpcParty)sFerqPartyF.GetValue(null);
                    break;
                }
            }
        }

        static void FerqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFerqSwitch[part];
            switch (sw)
            {
                case "promdateage":
                {
                    PromSituation.AddPromDate(sFerqA, sFerqB);
                    bool teen = PromSituation.HasPromDate(sFerqA), adult = PromSituation.HasPromDate(sFerqB);
                    sFerqBug = teen && adult;
                    if (teen != adult) throw new McpException("only one of the two has a date");
                    sFerqWhat = "prom couple of a teen and an adult: the teen has a date " + teen + ", the adult has a date " + adult;
                    break;
                }
                case "boothflirty":
                {
                    InteractionObjectPair pair = new InteractionObjectPair(null, sFerqBooth);
                    sFerqBooth.IsFlirty = true; sFerqBooth.IsAttractive = false;
                    float flirty = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    sFerqBooth.IsAttractive = true;
                    float both = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    sFerqBooth.IsFlirty = false;
                    float attractive = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    if (!(flirty > attractive)) throw new McpException("the shipped values are not in place: flirting " + flirty + ", attractive " + attractive);
                    if (both > flirty) throw new McpException("more than the larger value: " + both);
                    sFerqBug = both < flirty;
                    sFerqWhat = "draw of the booth: flirting " + flirty + ", attractive " + attractive + ", both " + both;
                    break;
                }
                case "bachelorleft":
                {
                    if (!sFerqGuest.SocialComponent.HasActiveTopic(kFerqTopic)) throw new McpException("the guest is not in party mood before the end");
                    sFerqHad = sFerqGuest.SimDescription.HasSpecialOutfit(kFerqOutfit);
                    sFerqParty.Exit();
                    break;
                }
                case "bachelorretry":
                {
                    BachelorParty held = FerqPlan(FerqPick());
                    FerqSet(held, typeof(HostedSituation), "IsStarted", true);
                    held.Exit();
                    if (!sFerqA.HadBachelorParty) throw new McpException("a party that had begun was given back");
                    BachelorParty cancelled = FerqPlan(FerqPick());
                    cancelled.Exit();
                    sFerqBug = sFerqA.HadBachelorParty;
                    sFerqWhat = "party that began without guests: used up True; party cancelled 12 hours before: used up " + sFerqBug;
                    break;
                }
                case "celebinvitelost":
                {
                    NpcParty.ForceNpcPartyFromGreatHouseParty(3u);
                    sFerqTest.Exit();
                    sFerqTest = null;
                    uint after = (uint)sFerqLevelF.GetValue(null);
                    sFerqLevelF.SetValue(null, 3u);
                    Sim host;
                    List<SimDescription> guests;
                    FerqReady ready = (FerqReady)Delegate.CreateDelegate(typeof(FerqReady), typeof(NpcParty).GetMethod("ReadyNpcPartyHostAndGuests", kFerqAll));  // bind-ok: static
                    if (ready(Party.PartyType.NpcParty, new List<SimDescription>(), out host, out guests)) throw new McpException("a party without a possible host");
                    uint noHost = (uint)sFerqLevelF.GetValue(null);
                    if ((after == 0u) != (noHost == 0u)) throw new McpException("only one of the two was kept: " + after + ", " + noHost);
                    sFerqBug = after == 0u && noHost == 0u;
                    sFerqWhat = "invitation of level 3: after another party's end " + after + ", after a day without a host " + noHost;
                    break;
                }
            }
        }

        static string FerqRead(int part, out bool bug)
        {
            if (kFerqSwitch[part] == "bachelorleft")
            {
                sFerqBug = sFerqGuest.SocialComponent.HasActiveTopic(kFerqTopic);
                sFerqWhat = "guest of a bachelor party that was cut short: party mood " + sFerqBug + ", party outfit before " + sFerqHad + ", now " + sFerqGuest.SimDescription.HasSpecialOutfit(kFerqOutfit);
            }
            bug = sFerqBug;
            return sFerqWhat;
        }

        static void FerqUndo()
        {
            if (sFerqA != null && sFerqB != null && FerqProm() != null)
            {
                Sims3.Gameplay.Utilities.PairedListDictionary<SimDescription, SimDescription> dates = (Sims3.Gameplay.Utilities.PairedListDictionary<SimDescription, SimDescription>)typeof(PromSituation).GetField("mDates", kFerqAll).GetValue(FerqProm());
                dates.Remove(sFerqA);
                dates.Remove(sFerqB);
            }
            if (sFerqProm != null && FerqProm() == sFerqProm) sFerqProm.Exit();
            if (sFerqBooth != null)
            {
                sFerqBooth.IsFlirty = sFerqFlirty; sFerqBooth.IsAttractive = sFerqAttractive;
                if (sFerqMade) sFerqBooth.Destroy();
            }
            if (sFerqParty != null && Situation.sAllSituations.Contains(sFerqParty)) sFerqParty.Exit();
            if (sFerqGuest != null && sFerqParty != null && !sFerqGuest.HasBeenDestroyed && sFerqGuest.SocialComponent.HasActiveTopic(kFerqTopic))
                ((FerqSimFn)FerqFn(typeof(FerqSimFn), sFerqParty, typeof(BachelorParty), "RemoveBachelorPartyEffects"))(sFerqGuest);
            if (sFerqA != null && sFerqB == null && !sFerqHad && sFerqA.HadBachelorParty)
                typeof(SimDescription).GetProperty("HadBachelorParty", kFerqAll).SetValue(sFerqA, false, null);
            if (sFerqStatics)
            {
                if (sFerqTest != null) sFerqTest.Exit();
                sFerqPartyF.SetValue(null, sFerqNpc);
                sFerqLevelF.SetValue(null, sFerqLevel);
            }
            else if (sFerqForgot)
            {
                // without a load in between the planned party is still in EA's list, and is linked again; after a load it is not
                if (sFerqNpc != null && sFerqPartyF.GetValue(null) == null && Situation.sAllSituations.Contains(sFerqNpc)) sFerqPartyF.SetValue(null, sFerqNpc);
                sFerqLevelF.SetValue(null, sFerqLevel);
            }
            sFerqProm = null; sFerqA = null; sFerqB = null; sFerqGuest = null; sFerqBooth = null; sFerqParty = null; sFerqNpc = null; sFerqTest = null;
            sFerqLevel = 0u; sFerqMade = false; sFerqFlirty = false; sFerqAttractive = false; sFerqHad = false; sFerqStatics = false; sFerqForgot = false; sFerqBug = false; sFerqWhat = null;
            sFerqSet = false; sFerqBase = null;
        }
    }
}
