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
            Dispatcher.Register("promdateage_force", delegate (Args a) { return FerRun(a, 0); });
            Dispatcher.Register("boothflirty_force", delegate (Args a) { return FerRun(a, 1); });
            Dispatcher.Register("bachelorleft_force", delegate (Args a) { return FerRun(a, 2); });
            Dispatcher.Register("bachelorretry_force", delegate (Args a) { return FerRun(a, 3); });
            Dispatcher.Register("celebinvitelost_force", delegate (Args a) { return FerRun(a, 4); });
        }

        static readonly string[] kFerSwitch = { "promdateage", "boothflirty", "bachelorleft", "bachelorretry", "celebinvitelost" };
        static readonly int[] kFerWould = { 114650, 114653, 114656, 114659, 114662 };
        const BindingFlags kFerAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFerBase;
        static bool sFerSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FerPick(params Sim[] not)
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

        const string kFerTopic = "Bachelor Party", kFerOutfit = "Bachelor Party Outfit";
        delegate void FerSimFn(Sim s);
        delegate bool FerReady(Party.PartyType type, List<SimDescription> hosts, out Sim host, out List<SimDescription> guests);
        static readonly FieldInfo sFerLevelF = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kFerAll);
        static readonly FieldInfo sFerPartyF = typeof(NpcParty).GetField("sNpcParty", kFerAll);
        static PromSituation sFerProm;   // made by the test
        static SimDescription sFerA, sFerB;
        static Sim sFerGuest;
        static KissingBooth sFerBooth;
        static BachelorParty sFerParty;
        static NpcParty sFerNpc, sFerTest;  // the party that was planned already, the party of the test
        static uint sFerLevel;
        static ulong sFerHostId;
        static bool sFerMade, sFerFlirty, sFerAttractive, sFerHad, sFerStatics, sFerBug;
        static string sFerWhat;

        static Delegate FerFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFerAll)); }  // bind-ok: EA's concrete method
        static void FerSet(object o, Type t, string f, object v) { t.GetField(f, kFerAll).SetValue(o, v); }
        static PromSituation FerProm() { return (PromSituation)typeof(PromSituation).GetField("sInstance", kFerAll).GetValue(null); }
        static DateAndTime FerLater() { return SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(12f, TimeUnit.Hours)); }

        static Sim FerHost()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null || !a.SimDescription.YoungAdultOrAbove) throw new McpException("no active adult Sim with a home");
            if (Party.IsGuestOrHostAtAParty(a)) throw new McpException("the active Sim has a party already");
            return a;
        }

        // A bachelor party of the active Sim, planned for 12 hours from now, as the phone does it.
        static BachelorParty FerPlan(Sim guest)
        {
            Sim host = FerHost();
            return new BachelorParty(host.LotHome, host, new List<SimDescription>(new SimDescription[] { guest.SimDescription }), OutfitCategories.Everyday, FerLater());
        }

        // For the repros with a real save. forget: what a new session does to the static. loaded: what the save brought back.
        static object FerDo(string what, Dictionary<string, object> r)
        {
            if (what == "note") { sFerHostId = sFerA.SimDescriptionId; r["ready"] = true; return r; }
            if (what == "forget") { sFerLevelF.SetValue(null, 0u); sFerNpc = null; sFerLevel = 0u; r["ready"] = true; return r; }
            if (what == "retry")
            {
                SimDescription d = SimDescription.Find(sFerHostId);
                if (d == null) throw new McpException("the host is not in the save");
                r["line"] = "bachelorretry after the load: party used up " + d.HadBachelorParty + "; verdict: " + (d.HadBachelorParty ? "BROKEN" : "KEPT");
                return r;
            }
            if (what == "celeb")
            {
                uint level = (uint)sFerLevelF.GetValue(null);
                sFerLevelF.SetValue(null, 0u);
                r["line"] = "celebinvitelost after the load: invitation of level " + level + "; verdict: " + (level == 3u ? "KEPT" : "BROKEN");
                return r;
            }
            throw new McpException("do: note|forget|retry|celeb");
        }

        static object FerRun(Args a, int part)
        {
            RequireLive();
            string sw = kFerSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FerUndo(); sFerSet = true; FerSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFerSet; FerUndo(); return r; }
            if (!sFerSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114664) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFerBase = (int[])c.Clone(); FerTrigger(part, r); return r; }
            if (op == "do") return FerDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFerBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFerWould[part];
            int would = c[ws] - sFerBase[ws], fixd = c[ws + 1] - sFerBase[ws + 1], err = c[ws + 2] - sFerBase[ws + 2];
            bool bug;
            string detail = FerRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FerSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFerSwitch[part];
            switch (sw)
            {
                case "promdateage":
                {
                    Sims3.Gameplay.Abstracts.RabbitHole school = PromSituation.FindValidLocation();
                    if (FerProm() == null)
                    {
                        if (school == null) throw new McpException("no school in town");
                        PromSituation.Create();
                        sFerProm = FerProm();
                        if (sFerProm == null) throw new McpException("EA announced no prom");
                    }
                    sFerA = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.Teen && !PromSituation.HasPromDate(s)) { sFerA = s.SimDescription; break; }
                    if (sFerA == null) throw new McpException("no teen without a prom date in the world");
                    sFerB = FerPick().SimDescription;
                    if (PromSituation.HasPromDate(sFerB)) throw new McpException("the adult has a prom date already");
                    break;
                }
                case "boothflirty":
                {
                    sFerBooth = GlobalFunctions.CreateObjectOutOfWorld("kissingBooth", ProductVersion.EP8) as KissingBooth;
                    if (sFerBooth != null) sFerMade = true;
                    else foreach (KissingBooth b in Sims3.Gameplay.Queries.GetObjects<KissingBooth>()) if (b != null && !b.HasBeenDestroyed && !b.InUse) { sFerBooth = b; break; }
                    if (sFerBooth == null) throw new McpException("no kissing booth (Seasons is not installed, or none is free in town)");
                    sFerFlirty = sFerBooth.IsFlirty;
                    sFerAttractive = sFerBooth.IsAttractive;
                    break;
                }
                case "bachelorleft":
                {
                    sFerGuest = FerPick();
                    sFerParty = FerPlan(sFerGuest);
                    sFerParty.Guests.Add(sFerGuest.AssignRole(sFerParty));
                    FerSimFn mood = (FerSimFn)FerFn(typeof(FerSimFn), sFerParty, typeof(BachelorParty), "AddBachelorPartyEffects");
                    mood(sFerGuest);
                    string prefix = Sims3.Gameplay.CAS.OutfitUtils.GetAgePrefix(sFerGuest.SimDescription.Age, true) + Sims3.Gameplay.CAS.OutfitUtils.GetGenderPrefix(sFerGuest.SimDescription.Gender);
                    sFerGuest.PushSwitchToSpecialOutfitInteraction(OutfitCategories.Everyday, 0, ResourceKey.CreateOutfitKeyFromProductVersion(prefix + "BachelorRandom1", ProductVersion.EP4), kFerOutfit);
                    break;
                }
                case "bachelorretry":
                {
                    sFerA = FerHost().SimDescription;
                    sFerHad = sFerA.HadBachelorParty;
                    sFerA.SetHadBachelorParty();
                    break;
                }
                case "celebinvitelost":
                {
                    if (sFerLevelF == null || sFerPartyF == null) throw new McpException("NpcParty fields not found");
                    sFerNpc = (NpcParty)sFerPartyF.GetValue(null);
                    sFerPartyF.SetValue(null, null);
                    sFerLevel = (uint)sFerLevelF.GetValue(null);
                    sFerLevelF.SetValue(null, 0u);
                    sFerStatics = true;
                    if (!NpcParty.StartNpcParty(FerLater(), OutfitCategories.Everyday, Party.PartyType.NpcParty)) throw new McpException("EA found no host or guests for an NPC party");
                    sFerTest = (NpcParty)sFerPartyF.GetValue(null);
                    break;
                }
            }
        }

        static void FerTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFerSwitch[part];
            switch (sw)
            {
                case "promdateage":
                {
                    PromSituation.AddPromDate(sFerA, sFerB);
                    bool teen = PromSituation.HasPromDate(sFerA), adult = PromSituation.HasPromDate(sFerB);
                    sFerBug = teen && adult;
                    if (teen != adult) throw new McpException("only one of the two has a date");
                    sFerWhat = "prom couple of a teen and an adult: the teen has a date " + teen + ", the adult has a date " + adult;
                    break;
                }
                case "boothflirty":
                {
                    InteractionObjectPair pair = new InteractionObjectPair(null, sFerBooth);
                    sFerBooth.IsFlirty = true; sFerBooth.IsAttractive = false;
                    float flirty = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    sFerBooth.IsAttractive = true;
                    float both = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    sFerBooth.IsFlirty = false;
                    float attractive = KissingBooth.BeFlirtyScoringFunction(Sim.ActiveActor, pair);
                    if (!(flirty > attractive)) throw new McpException("the shipped values are not in place: flirting " + flirty + ", attractive " + attractive);
                    if (both > flirty) throw new McpException("more than the larger value: " + both);
                    sFerBug = both < flirty;
                    sFerWhat = "draw of the booth: flirting " + flirty + ", attractive " + attractive + ", both " + both;
                    break;
                }
                case "bachelorleft":
                {
                    if (!sFerGuest.SocialComponent.HasActiveTopic(kFerTopic)) throw new McpException("the guest is not in party mood before the end");
                    sFerHad = sFerGuest.SimDescription.HasSpecialOutfit(kFerOutfit);
                    sFerParty.Exit();
                    break;
                }
                case "bachelorretry":
                {
                    BachelorParty held = FerPlan(FerPick());
                    FerSet(held, typeof(HostedSituation), "IsStarted", true);
                    held.Exit();
                    if (!sFerA.HadBachelorParty) throw new McpException("a party that had begun was given back");
                    BachelorParty cancelled = FerPlan(FerPick());
                    cancelled.Exit();
                    sFerBug = sFerA.HadBachelorParty;
                    sFerWhat = "party that began without guests: used up True; party cancelled 12 hours before: used up " + sFerBug;
                    break;
                }
                case "celebinvitelost":
                {
                    NpcParty.ForceNpcPartyFromGreatHouseParty(3u);
                    sFerTest.Exit();
                    sFerTest = null;
                    uint after = (uint)sFerLevelF.GetValue(null);
                    sFerLevelF.SetValue(null, 3u);
                    Sim host;
                    List<SimDescription> guests;
                    FerReady ready = (FerReady)Delegate.CreateDelegate(typeof(FerReady), typeof(NpcParty).GetMethod("ReadyNpcPartyHostAndGuests", kFerAll));  // bind-ok: static
                    if (ready(Party.PartyType.NpcParty, new List<SimDescription>(), out host, out guests)) throw new McpException("a party without a possible host");
                    uint noHost = (uint)sFerLevelF.GetValue(null);
                    if ((after == 0u) != (noHost == 0u)) throw new McpException("only one of the two was kept: " + after + ", " + noHost);
                    sFerBug = after == 0u && noHost == 0u;
                    sFerWhat = "invitation of level 3: after another party's end " + after + ", after a day without a host " + noHost;
                    break;
                }
            }
        }

        static string FerRead(int part, out bool bug)
        {
            if (kFerSwitch[part] == "bachelorleft")
            {
                sFerBug = sFerGuest.SocialComponent.HasActiveTopic(kFerTopic);
                sFerWhat = "guest of a bachelor party that was cut short: party mood " + sFerBug + ", party outfit before " + sFerHad + ", now " + sFerGuest.SimDescription.HasSpecialOutfit(kFerOutfit);
            }
            bug = sFerBug;
            return sFerWhat;
        }

        static void FerUndo()
        {
            if (sFerA != null && sFerB != null && FerProm() != null)
            {
                Sims3.Gameplay.Utilities.PairedListDictionary<SimDescription, SimDescription> dates = (Sims3.Gameplay.Utilities.PairedListDictionary<SimDescription, SimDescription>)typeof(PromSituation).GetField("mDates", kFerAll).GetValue(FerProm());
                dates.Remove(sFerA);
                dates.Remove(sFerB);
            }
            if (sFerProm != null && FerProm() == sFerProm) sFerProm.Exit();
            if (sFerBooth != null)
            {
                sFerBooth.IsFlirty = sFerFlirty; sFerBooth.IsAttractive = sFerAttractive;
                if (sFerMade) sFerBooth.Destroy();
            }
            if (sFerParty != null && Situation.sAllSituations.Contains(sFerParty)) sFerParty.Exit();
            if (sFerGuest != null && sFerParty != null && !sFerGuest.HasBeenDestroyed && sFerGuest.SocialComponent.HasActiveTopic(kFerTopic))
                ((FerSimFn)FerFn(typeof(FerSimFn), sFerParty, typeof(BachelorParty), "RemoveBachelorPartyEffects"))(sFerGuest);
            if (sFerA != null && sFerB == null && !sFerHad && sFerA.HadBachelorParty)
                typeof(SimDescription).GetProperty("HadBachelorParty", kFerAll).SetValue(sFerA, false, null);
            if (sFerStatics)
            {
                if (sFerTest != null) sFerTest.Exit();
                sFerPartyF.SetValue(null, sFerNpc);
                sFerLevelF.SetValue(null, sFerLevel);
            }
            sFerProm = null; sFerA = null; sFerB = null; sFerGuest = null; sFerBooth = null; sFerParty = null; sFerNpc = null; sFerTest = null;
            sFerLevel = 0u; sFerMade = false; sFerFlirty = false; sFerAttractive = false; sFerHad = false; sFerStatics = false; sFerBug = false; sFerWhat = null;
            sFerSet = false; sFerBase = null;
        }
    }
}
