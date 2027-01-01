using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // Forced repros for docs/9500 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs, the ceremony and the cakes are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceWeddingRules()
        {
            World.OnWorldLoadFinishedEventHandler += delegate { sFwdOwn.Clear(); };  // of the old world
            Dispatcher.Register("ringsretry_force", delegate (Args a) { return FwdRun(a, 0); });
            Dispatcher.Register("weddinggather_force", delegate (Args a) { return FwdRun(a, 1); });
            Dispatcher.Register("marryrefused_force", delegate (Args a) { return FwdRun(a, 2); });
            Dispatcher.Register("weddingguestpartner_force", delegate (Args a) { return FwdRun(a, 3); });
            Dispatcher.Register("weddingcakepick_force", delegate (Args a) { return FwdRun(a, 4); });
        }

        static readonly string[] kFwdSwitch = { "ringsretry", "weddinggather", "marryrefused", "weddingguestpartner", "weddingcakepick" };
        static readonly int[] kFwdWould = { 82000, 82003, 82006, 82012, 82015 };
        const BindingFlags kFwdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFwdBase;
        static readonly List<SimDescription> sFwdOwn = new List<SimDescription>();  // made for the test
        static bool sFwdSet;
        static bool FwdFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && !s.IsSleeping && s.Household != null && s.Parent == null;
        }

        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FwdPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (Array.IndexOf(not, s) < 0 && FwdFree(s))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // Two grown-ups made for the test, partners and not married, each with a family small enough for the wedding.
        static void FwdOwnPair()
        {
            sFwdSims[0] = sFwdSims[1] = null;
            List<Household> small = new List<Household>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null && h.LotHome.IsResidentialLot && h.AllSimDescriptions.Count > 0) small.Add(h);
            small.Sort(delegate (Household x, Household y) { return x.AllSimDescriptions.Count.CompareTo(y.AllSimDescriptions.Count); });
            if (small.Count < 2) throw new McpException("setup: no two families in town for the test Sims");
            for (int i = 0; i < 2; i++)
            {
                SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, i == 0 ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("setup: the game made no Sim");
                d.FirstName = i == 0 ? "One" : "Other"; d.LastName = "Weddingtest";
                small[i].Add(d);
                SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets them even when undo is not reached
                sFwdOwn.Add(d);
                sFwdSims[i] = d.Instantiate(small[0].LotHome.EntryPoint());
                if (sFwdSims[i] == null) throw new McpException("setup: a test Sim got no body");
                sFwdSims[i].Autonomy.IncrementAutonomyDisabled();
            }
            TstgCouple(sFwdSims[0], sFwdSims[1]);  // EA's test refuses two who live in this world and are no partners
            GreyedOutTooltipCallback tip = null;
            if (!SocialTest.CanGetMarriedNow(sFwdSims[0], sFwdSims[1], false, ref tip)) throw new McpException("setup: EA does not let the two test Sims marry (" + (tip == null ? "no reason given" : tip()) + "; families of " + small[0].AllSimDescriptions.Count + " and " + small[1].AllSimDescriptions.Count + ")");
        }

        static bool FwdMayMarry(Sim a, Sim b)
        {
            GreyedOutTooltipCallback tip = null;
            return SocialTest.CanGetMarriedNow(a, b, false, ref tip);
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FwdObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFwdMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFwdMade = new List<GameObject>();
        delegate void FwdVoidFn();
        static object FwdGet(object o, Type t, string f) { return t.GetField(f, kFwdAll).GetValue(o); }
        static void FwdSet(object o, Type t, string f, object v) { t.GetField(f, kFwdAll).SetValue(o, v); }
        static Delegate FwdFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFwdAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FwdMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwdAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly Sim[] sFwdSims = new Sim[3];
        static WeddingCeremony sFwdCeremony;
        static bool sFwdBug;
        static string sFwdWhat;
        delegate void FwdGuestsFn(Sim host, List<SimDescription> guests);

        static Type FwdMod()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { Type t = a.GetType("Ts3Fixes.Fixes"); if (t != null) return t; }
            throw new McpException("ts3fixes not loaded");
        }

        static void FwdFlag(string name, bool on) { FwdMod().GetField(name, kFwdAll).SetValue(null, on); }

        // Beside the first Sim, in his room.
        static void FwdBeside(Sim s, float metres)
        {
            Vector3 p = sFwdSims[0].Position;
            p.x += metres;
            s.SetPosition(p);
        }

        // A ceremony of the first two Sims, without EA's first steps (no arch is looked for, nobody is called over).
        static WeddingCeremony FwdCeremony(params Sim[] guests)
        {
            WeddingCeremony c = (WeddingCeremony)Activator.CreateInstance(typeof(WeddingCeremony), true);
            sFwdCeremony = c;
            Type root = typeof(WeddingCeremony).BaseType;
            FwdSet(c, root, "mLot", sFwdSims[0].LotCurrent);
            FieldInfo id = root.GetField("mLotId", kFwdAll);
            if (id != null) id.SetValue(c, sFwdSims[0].LotCurrent.LotId);
            FwdSet(c, typeof(WeddingCeremony), "RingGiver", sFwdSims[0].AssignRole(c));
            FwdSet(c, typeof(WeddingCeremony), "RingReceiver", sFwdSims[1].AssignRole(c));
            List<Sim> all = new List<Sim>(guests);
            foreach (Sim s in all) s.AssignRole(c);
            FwdSet(c, typeof(WeddingCeremony), "Audience", all);
            return c;
        }

        static object FwdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FwdUndo(); sFwdSet = true; FwdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFwdSet; FwdUndo(); return r; }
            if (!sFwdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 82017) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFwdBase = (int[])c.Clone(); FwdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFwdWould[part];
            int would = c[ws] - sFwdBase[ws], fixd = c[ws + 1] - sFwdBase[ws + 1], err = c[ws + 2] - sFwdBase[ws + 2];
            bool bug;
            string detail = FwdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FwdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFwdSwitch[part];
            switch (sw)
            {
                case "ringsretry":
                {
                    // partners, not married: for a married couple EA is right to celebrate, and two of this world who are no partners EA lets not marry
                    // and EA has to allow this wedding (not too many Sims for one household, not related): else our look rightly asks for nothing
                    List<Sim> first = new List<Sim>();
                    while (sFwdSims[1] == null)
                    {
                        // nobody in town whom EA lets marry now: two test Sims of our own, in two families
                        if (!Array.Exists(Sims3.Gameplay.Queries.GetObjects<Sim>(), delegate (Sim x) { return FwdFree(x) && !first.Contains(x); })) { FwdOwnPair(); break; }
                        sFwdSims[0] = FwdPick(first.ToArray());
                        first.Add(sFwdSims[0]);
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                            if (FwdFree(s) && s != sFwdSims[0] && s.Household != sFwdSims[0].Household && FwdMayMarry(sFwdSims[0], s)) { sFwdSims[1] = s; break; }
                    }
                    sFwdSims[1].InteractionQueue.CancelAllInteractions();
                    FwdBeside(sFwdSims[1], 1f);
                    break;
                }
                case "weddinggather":
                {
                    sFwdSims[0] = FwdPick(); sFwdSims[1] = FwdPick(sFwdSims); sFwdSims[2] = FwdPick(sFwdSims);
                    FwdBeside(sFwdSims[1], 1f); FwdBeside(sFwdSims[2], 2f);
                    break;
                }
                case "marryrefused":
                {
                    sFwdSims[0] = FwdPick(); sFwdSims[1] = FwdPick(sFwdSims);
                    FwdBeside(sFwdSims[1], 1f);
                    break;
                }
                case "weddingguestpartner":
                {
                    // EA's method and our hook only read the family, so anybody will do who shares a home; nobody there may be engaged already
                    // (with two couples the fix does nothing).
                    foreach (Household h in Household.sHouseholdList)
                    {
                        if (h == null || h.IsActive || h.IsSpecialHousehold || h.LotHome == null) continue;
                        Sim host = null, child = null;
                        bool engaged = false;
                        foreach (Sim s in h.Sims)
                        {
                            if (s == null || s.HasBeenDestroyed || !s.IsHuman) continue;
                            engaged |= s.SimDescription.IsEngaged;
                            if (!s.SimDescription.YoungAdultOrAbove) continue;
                            if (host == null) host = s; else if (child == null) child = s;
                        }
                        if (engaged || child == null) continue;
                        sFwdSims[0] = host; sFwdSims[1] = child;
                        break;
                    }
                    if (sFwdSims[1] == null) throw new McpException("weddingguestpartner_force: no other family with two adults in town and nobody engaged");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (sFwdSims[2] == null && s.IsHuman && !s.IsSelectable && s.Household != null && s.Household != sFwdSims[0].Household && s.SimDescription.YoungAdultOrAbove && s.SimDescription != sFwdSims[0].SimDescription.Partner) sFwdSims[2] = s;
                    if (sFwdSims[2] == null) throw new McpException("weddingguestpartner_force: nobody from another household in town");
                    break;
                }
                case "weddingcakepick":
                {
                    sFwdSims[0] = FwdPick(); sFwdSims[1] = FwdPick(sFwdSims);
                    FwdBeside(sFwdSims[1], 1f);

                    for (int n = 0; n < 2; n++)
                    {
                        WeddingCake k = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.CookingObjects.WeddingCake", null) as WeddingCake;  // any model will do
                        if (k == null) throw new McpException("no wedding cake");
                        sFwdMade.Add(k);
                        k.SetPosition(sFwdSims[0].Position); k.AddToWorld();
                    }
                    break;
                }
            }
        }

        // What our look found instead of a free couple.
        static string FwdWhyNot()
        {
            string w = " (asleep " + (sFwdSims[0].IsSleeping || sFwdSims[1].IsSleeping) + ", same lot " + (sFwdSims[0].LotCurrent == sFwdSims[1].LotCurrent) + ", EA allows it " + FwdMayMarry(sFwdSims[0], sFwdSims[1]) + ", orders";
            for (int n = 0; n < 2; n++) foreach (InteractionInstance i in sFwdSims[n].InteractionQueue.InteractionList) if (i != null) w += " " + i.GetType().Name + "/" + i.GetPriority().Level;
            return w + ")";
        }

        static bool FwdRings(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i == null ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && d.ActionKey == "Exchange Rings") return true;
            }
            return false;
        }

        static void FwdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFwdSwitch[part];
            switch (sw)
            {
                case "ringsretry":
                {
                    for (int n = 0; n < 2; n++)  // their old orders end first: our look never asks beside an order
                        foreach (InteractionInstance i in sFwdSims[n].InteractionQueue.InteractionList)
                            if (i != null && !i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected) { sFwdSims[n].InteractionQueue.CancelAllInteractions(); throw new McpException("not ready: one of the couple still ends " + i.GetType().FullName); }
                    if (!FwdMayMarry(sFwdSims[0], sFwdSims[1])) throw new McpException("setup: EA does not let these two marry any more");
                    string no = null;
                    Household h = Household.ActiveHousehold;
                    if (h != null && !InWorldSubState.IsEditTownValid(h.LotHome, ref no)) throw new McpException("setup: no household can move now, so EA refuses every wedding (" + no + ")");
                    WeddingCeremony c = FwdCeremony();
                    c.SetState(new WeddingCeremony.ExchangeRings(c));
                    Situation state = c.Child;
                    // first: EA's own cancel of the automatic exchange (UserCanceled without a click), then our 5-minute look, called at once
                    bool auto = FwdRings(sFwdSims[0]);
                    sFwdSims[0].InteractionQueue.CancelAllInteractions();
                    bool gone = !FwdRings(sFwdSims[0]);
                    object watch = FwdMod().GetMethod("WdfWatchOf", kFwdAll).Invoke(null, new object[] { state });  // none with the switch off
                    if (watch != null) watch.GetType().GetMethod("Again").Invoke(watch, null);
                    bool again = FwdRings(sFwdSims[0]), tested = auto && gone;
                    // then a reset of the ring giver: it takes EA's alarm for the end of the hour (DeleteOnReset), and our next look sets it again
                    FieldInfo hourF = typeof(WeddingCeremony.ExchangeRings).GetField("mAlarmHandle", kFwdAll);
                    bool hadHour = AlarmManager.Global.GetTimeLeft((AlarmHandle)hourF.GetValue(state), TimeUnit.Minutes) > 0f;
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)hourF.GetValue(state));
                    if (watch != null) watch.GetType().GetMethod("Again").Invoke(watch, null);
                    bool hour = AlarmManager.Global.GetTimeLeft((AlarmHandle)hourF.GetValue(state), TimeUnit.Minutes) > 0f;
                    bool married = sFwdSims[0].IsMarried && sFwdSims[0].Partner == sFwdSims[1].SimDescription;
                    ((Callback)FwdFn(typeof(Callback), state, typeof(WeddingCeremony.ExchangeRings), "RingsExchanged"))(sFwdSims[0], 0f);  // what EA calls when the exchange from the menu fails
                    sFwdBug = c.Child != state || tested && !again || hadHour && !hour;
                    sFwdWhat = "the ring exchange failed, the couple is married " + married + ", guests celebrate " + (c.Child is WeddingCeremony.AfterCeremony)
                        + (tested ? ", asked again after EA cancelled the automatic exchange " + again + (again ? "" : FwdWhyNot()) : ", EA's cancel NOT tested (automatic exchange queued " + auto + ", gone after the cancel " + gone + ")")
                        + (hadHour ? ", the end of the hour is set again after a reset " + hour : ", the hour NOT tested (EA's alarm not found)");
                    r["menu"] = FwdMod().GetMethod("RingsretryCheck", kFwdAll).Invoke(null, new object[] { "menu" });  // the player's own order; in this moment, before the couple starts
                    break;
                }
                case "weddinggather":
                {
                    WeddingCeremony c = FwdCeremony(sFwdSims[2]);
                    FieldInfo near = typeof(WeddingCeremony).GetField("sMaxDistanceBetweenAudienceAndCouple", kFwdAll);
                    float was = (float)near.GetValue(null);
                    near.SetValue(null, 0.1f);  // two metres are far away for this check
                    try
                    {
                        c.SetState(new WeddingCeremony.GatherRound(c));
                        ((AlarmTimerCallback)FwdFn(typeof(AlarmTimerCallback), c.Child, typeof(WeddingCeremony.GatherRound), "CheckIfAudienceIsGatheredRound"))();
                    }
                    finally { near.SetValue(null, was); }
                    bool wait = false;
                    foreach (InteractionInstance i in sFwdSims[0].InteractionQueue.InteractionList) if (i is Sims3.Gameplay.Opportunities.WaitForSim) wait = true;
                    bool gathering = c.Child is WeddingCeremony.GatherRound;
                    sFwdBug = !gathering || !wait;
                    sFwdWhat = "a guest is still on his way, the ceremony waits for him " + gathering + ", the couple waits together " + wait;
                    break;
                }
                case "marryrefused":
                {
                    FwdMod().GetField("sWdfNotice", kFwdAll).SetValue(null, null);
                    FwdFlag("sWdfNoMove", true);  // as with a fire at home
                    try { SocialCallback.OnMarried(sFwdSims[0], sFwdSims[1], "Exchange Rings", null, null); }
                    finally { FwdFlag("sWdfNoMove", false); }
                    string told = FwdMod().GetField("sWdfNotice", kFwdAll).GetValue(null) as string;
                    sFwdBug = told == null;
                    sFwdWhat = "the household cannot move, the marriage is refused, the player is told why " + (told != null);
                    break;
                }
                case "weddingguestpartner":
                {
                    FwdMod().GetField("sWdfEngaged", kFwdAll).SetValue(null, sFwdSims[1].SimDescription);  // the child of the host is engaged to somebody from outside
                    FwdMod().GetField("sWdfOutside", kFwdAll).SetValue(null, sFwdSims[2].SimDescription);
                    List<SimDescription> guests = new List<SimDescription>();
                    Phone.CallThrowParty call = (Phone.CallThrowParty)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Phone.CallThrowParty));
                    ((FwdGuestsFn)FwdFn(typeof(FwdGuestsFn), call, typeof(Phone.CallThrowParty), "EnsureFianceeIsInvitedToWeddingParty"))(sFwdSims[0], guests);
                    sFwdBug = !guests.Contains(sFwdSims[2].SimDescription);
                    sFwdWhat = "a parent hosts the wedding, the partner from outside is invited " + !sFwdBug;
                    break;
                }
                case "weddingcakepick":
                {
                    WeddingCeremony c = FwdCeremony();
                    c.SetState(new WeddingCeremony.AfterCeremony(c));
                    IWeddingCake[] all = c.Lot.GetObjects<IWeddingCake>();
                    if (all.Length < 2) throw new McpException("the two cakes are not on the lot");
                    WeddingCake first = all[0] as WeddingCake;
                    FwdSet(first, typeof(WeddingCake), "mbIsServed", true);
                    ((AlarmTimerCallback)FwdFn(typeof(AlarmTimerCallback), c.Child, typeof(WeddingCeremony.AfterCeremony), "AfterClap"))();
                    sFwdBug = c.WeddingCake == first;
                    sFwdWhat = "of two cakes the couple goes to the one that is eaten already " + sFwdBug;
                    break;
                }
            }
        }

        static string FwdRead(int part, out bool bug)
        {
            bug = sFwdBug;
            return sFwdWhat;
        }

        static void FwdUndo()
        {
            FwdFlag("sWdfNoMove", false);
            FwdMod().GetField("sWdfEngaged", kFwdAll).SetValue(null, null); FwdMod().GetField("sWdfOutside", kFwdAll).SetValue(null, null);
            if (sFwdCeremony != null && !sFwdCeremony.SituationExited) sFwdCeremony.Exit();
            sFwdCeremony = null;
            for (int i = 0; i < sFwdSims.Length; i++)
            {
                if (sFwdSims[i] != null && !sFwdSims[i].HasBeenDestroyed && !sFwdSims[i].IsSelectable) sFwdSims[i].InteractionQueue.CancelAllInteractions();
                sFwdSims[i] = null;
            }
            foreach (SimDescription d in sFwdOwn)
            {
                SpawnedSims().Remove(d.SimDescriptionId);
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, true);
            }
            sFwdOwn.Clear();
            foreach (GameObject g in sFwdMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFwdMade.Clear();
            sFwdWhat = null; sFwdBug = false;
            sFwdSet = false; sFwdBase = null;
        }
    }
}
