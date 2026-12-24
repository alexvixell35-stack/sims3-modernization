using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Store.Objects;
using Sims3.UI;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/12225 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // menutestends gives an idle NPC the full-bladder moodlet for the length of one step. holodiscuser makes its own disc.
    public static partial class Handlers
    {
        static void RegisterForceMenuTest()
        {
            Dispatcher.Register("menutestends_force", delegate (Args a) { return FmnRun(a, 0); });
            Dispatcher.Register("holodiscuser_force", delegate (Args a) { return FmnRun(a, 1); });
        }

        static readonly string[] kFmnSwitch = { "menutestends", "holodiscuser" };
        static readonly int[] kFmnWould = { 114250, 114253 };
        const BindingFlags kFmnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmnBase;
        static bool sFmnSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmnPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.Motives.InMotiveDistress)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        const ulong kFmnGone = 0x7E57000000000001;  // no Sim has this id
        delegate bool FmnGrill(Sim a, TeppanyakiGrill t, bool auto, ref GreyedOutTooltipCallback cb);
        delegate bool FmnLemon(Sim a, LemonadeStand t, bool auto, ref GreyedOutTooltipCallback cb);
        delegate bool FmnReg(Sim a, FVShoppingRegister t, bool auto, ref GreyedOutTooltipCallback cb);
        delegate bool FmnForm(Sim a, HoloDisc t, bool auto, ref GreyedOutTooltipCallback cb);
        delegate void FmnInit(Sim s);
        static Sim sFmnSim, sFmnOther;
        static bool sFmnHad, sFmnExit, sFmnBug;
        static HoloDisc sFmnDisc;
        static HoloPetType sFmnForm;
        static readonly FutureSkill[] sFmnSkill = new FutureSkill[2];
        static readonly uint[] sFmnFlags = new uint[2];
        static readonly bool[] sFmnNew = new bool[2];
        static string sFmnWhat;

        static object FmnGet(object o, Type t, string f) { return t.GetField(f, kFmnAll).GetValue(o); }
        static void FmnSet(object o, Type t, string f, object v) { t.GetField(f, kFmnAll).SetValue(o, v); }
        // By the parameters of the delegate: the definitions have a second, inherited Test with other ones.
        static Delegate FmnFn(Type d, object o, Type t, string m)
        {
            ParameterInfo[] p = d.GetMethod("Invoke").GetParameters();
            Type[] want = new Type[p.Length];
            for (int i = 0; i < p.Length; i++) want[i] = p[i].ParameterType;
            MethodInfo f = t.GetMethod(m, kFmnAll | BindingFlags.DeclaredOnly, null, want, null);
            if (f == null) throw new McpException("setup: method not found: " + t.FullName + "." + m);
            return Delegate.CreateDelegate(d, o, f);  // bind-ok: EA's concrete methods
        }

        // The test of an interaction, called the way the menu does. The objects are bare script objects that are not in the world: these
        // three tests read only the Sim and who tends the stand.
        static Delegate FmnTest(Type d, Type owner, string interaction)
        {
            Type t = owner.GetNestedType(interaction, kFmnAll).GetNestedType("Definition", kFmnAll);
            return FmnFn(d, Activator.CreateInstance(t, true), t, "Test");
        }

        // The skill of this Sim with the test form unlocked or not; what was there is kept for undo.
        static FutureSkill FmnSkill(Sim s, bool unlocked, out uint flags, out bool added)
        {
            added = s.SkillManager.GetElement(SkillNames.Future) == null;
            FutureSkill k = s.SkillManager.AddElement(SkillNames.Future) as FutureSkill;
            if (k == null) throw new McpException("the test Sim cannot have the skill");
            flags = (uint)FmnGet(k, typeof(FutureSkill), "mUnlockedSpriteFlags");
            uint bit = 1u << (int)sFmnForm;
            FmnSet(k, typeof(FutureSkill), "mUnlockedSpriteFlags", unlocked ? flags | bit : flags & ~bit);
            return k;
        }

        static void FmnRestore()
        {
            if (!sFmnHad) sFmnSim.BuffManager.RemoveElement(BuffNames.HasToPee);
            if (sFmnExit) sFmnSim.AddExitReason(ExitReason.BuffFailureState);
            else sFmnSim.RemoveExitReason(ExitReason.BuffFailureState);
        }

        static object FmnRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmnSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmnUndo(); sFmnSet = true; FmnSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmnSet; FmnUndo(); return r; }
            if (!sFmnSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114255) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmnBase = (int[])c.Clone(); FmnTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmnBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmnWould[part];
            int would = c[ws] - sFmnBase[ws], fixd = c[ws + 1] - sFmnBase[ws + 1], err = c[ws + 2] - sFmnBase[ws + 2];
            bool bug;
            string detail = FmnRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmnSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmnSwitch[part];
            switch (sw)
            {
                case "menutestends":
                {
                    sFmnSim = FmnPick();
                    if (sFmnSim.Motives.InMotiveDistress) throw new McpException("the test Sim is in distress already");
                    sFmnHad = sFmnSim.BuffManager.HasElement(BuffNames.HasToPee);
                    sFmnExit = sFmnSim.HasExitReason(ExitReason.BuffFailureState);
                    break;
                }
                case "holodiscuser":
                {
                    sFmnDisc = GlobalFunctions.CreateObjectOutOfWorld("holoDisc", ProductVersion.EP11) as HoloDisc;
                    if (sFmnDisc == null) throw new McpException("no Holo Disc (Into the Future is not installed)");
                    break;
                }
            }
        }

        static void FmnTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmnSwitch[part];
            switch (sw)
            {
                case "menutestends":
                {
                    int ended = 0, mood = 0, bladder = 0, passed = 0;
                    string bad = Sims3.Gameplay.Utilities.Localization.LocalizeString("Gameplay/Actors/Sim:MoodFailureString", sFmnSim), full = Sims3.Gameplay.Utilities.Localization.LocalizeString(sFmnSim.IsFemale, "Gameplay/Actors/Sim:BladderFailureTooltip");
                    sFmnSim.BuffManager.AddElement(BuffNames.HasToPee, Origin.None);
                    if (!sFmnSim.BuffManager.HasElement(BuffNames.HasToPee)) throw new McpException("the test Sim did not take the full-bladder moodlet");
                    LemonadeStand lemon = new LemonadeStand();
                    FmnSet(lemon, typeof(LemonadeStand), "mTendingSimId", kFmnGone);
                    GreyedOutTooltipCallback[] why = new GreyedOutTooltipCallback[3];
                    for (int i = 0; i < 3; i++)
                    {
                        sFmnSim.RemoveExitReason(ExitReason.BuffFailureState);
                        bool ok = i == 0 ? ((FmnGrill)FmnTest(typeof(FmnGrill), typeof(TeppanyakiGrill), "JuggleEggTrick"))(sFmnSim, new TeppanyakiGrill(), false, ref why[i])
                            : i == 1 ? ((FmnLemon)FmnTest(typeof(FmnLemon), typeof(LemonadeStand), "GetPsychiatricHelp"))(sFmnSim, lemon, false, ref why[i])
                            : ((FmnReg)FmnTest(typeof(FmnReg), typeof(FVShoppingRegister), "TendRegister"))(sFmnSim, new FruitVeggieStand(), false, ref why[i]);
                        if (ok) passed++;
                        if (sFmnSim.HasExitReason(ExitReason.BuffFailureState)) ended++;
                        string t = why[i] == null ? "" : why[i]();
                        if (t == bad) mood++;
                        if (t == full) bladder++;
                    }
                    FmnRestore();
                    if (passed != 0) throw new McpException(passed + " of 3 tests let a Sim with a full bladder pass");
                    if (ended != 0 && ended != 3 || mood + bladder != 3) throw new McpException("half done: ended " + ended + ", bad mood " + mood + ", bladder " + bladder);
                    sFmnBug = ended == 3 && mood == 3;
                    sFmnWhat = "a Sim with a full bladder, menu of grill, lemonade stand and register: actions ended " + ended + ", reason bad mood " + mood + ", reason bladder " + bladder;
                    break;
                }
                case "holodiscuser":
                {
                    if (sFmnDisc.HasBeenDestroyed || sFmnDisc.ItemComp == null) throw new McpException("setup: the disc has not started up");
                    // The Sims are chosen and asked in the same moment: nobody can leave the town in between.
                    sFmnSim = FmnPick();
                    sFmnOther = FmnPick(sFmnSim);
                    sFmnForm = HoloPetType.PetJ;
                    sFmnSkill[0] = FmnSkill(sFmnSim, true, out sFmnFlags[0], out sFmnNew[0]);
                    sFmnSkill[1] = FmnSkill(sFmnOther, false, out sFmnFlags[1], out sFmnNew[1]);
                    HoloDisc.ChangeForm.Definition d = new HoloDisc.ChangeForm.Definition(sFmnForm);
                    FmnForm test = (FmnForm)FmnFn(typeof(FmnForm), d, typeof(HoloDisc.ChangeForm.Definition), "Test");
                    GreyedOutTooltipCallback why = null;
                    // EA gives a new disc a random form when it starts up, after the setup step. With the test form in it EA's test says no to everybody.
                    foreach (string f in new string[] { "mPreloadedForm", "mCurrentForm" }) FmnSet(sFmnDisc, typeof(HoloDisc), f, HoloPetType.PetA);
                    // EA's Update of the disc may have made its pet since the setup step; a disc with its pet out offers no form to anybody.
                    sFmnDisc.DestroyHoloPet();
                    // What EA's test asks before the unlocked forms has to be out of the way, or it says no to everybody.
                    if (sFmnDisc.MyHoloPet != null || !sFmnDisc.CommonTest(sFmnSim) || !sFmnDisc.CommonTest(sFmnOther))
                        throw new McpException("setup: EA's test refuses for another reason: pet out " + (sFmnDisc.MyHoloPet != null) + ", users " + sFmnDisc.UseCount + ", free for the skilled Sim " + sFmnDisc.CommonTest(sFmnSim) + ", for the beginner " + sFmnDisc.CommonTest(sFmnOther));
                    if (sFmnSim.ObjectId.ObjectFromId<Sim>() != sFmnSim || sFmnDisc.ItemComp.InventoryParent != null) throw new McpException("setup: EA does not find the last user, or the disc is in a pocket");
                    FmnSet(sFmnDisc, typeof(HoloDisc), "mLastUsed", sFmnOther.ObjectId);
                    bool skilled = test(sFmnSim, sFmnDisc, false, ref why);
                    FmnSet(sFmnDisc, typeof(HoloDisc), "mLastUsed", sFmnSim.ObjectId);
                    bool beginner = test(sFmnOther, sFmnDisc, false, ref why);
                    HoloPetType own = (HoloPetType)FmnGet(sFmnDisc, typeof(HoloDisc), "mCurrentForm");
                    FmnSet(sFmnDisc, typeof(HoloDisc), "mCurrentForm", sFmnForm);
                    ((FmnInit)FmnFn(typeof(FmnInit), sFmnDisc, typeof(HoloDisc), "InitializeWithSim"))(sFmnOther);
                    bool kept = (HoloPetType)FmnGet(sFmnDisc, typeof(HoloDisc), "mCurrentForm") == sFmnForm;
                    if ((ObjectGuid)FmnGet(sFmnDisc, typeof(HoloDisc), "mLastUsed") != sFmnSim.ObjectId) throw new McpException("the last user was not put back");
                    FmnSet(sFmnDisc, typeof(HoloDisc), "mCurrentForm", own);
                    if (skilled == beginner || beginner != kept) throw new McpException("half done: skilled " + skilled + ", beginner " + beginner + ", form kept " + kept + ", form unlocked for the skilled Sim " + sFmnSkill[0].SpriteUnlocked(sFmnForm) + ", for the beginner " + sFmnSkill[1].SpriteUnlocked(sFmnForm));
                    sFmnBug = beginner;
                    sFmnWhat = "SIMULATED, a disc in the world, last used by the other one: skilled Sim may pick the form " + skilled + ", beginner may " + beginner + ", beginner turns it on with that form " + kept;
                    break;
                }
            }
        }

        static string FmnRead(int part, out bool bug)
        {
            bug = sFmnBug;
            return sFmnWhat;
        }

        static void FmnUndo()
        {
            if (sFmnDisc != null && !sFmnDisc.HasBeenDestroyed) sFmnDisc.Destroy();
            for (int i = 0; i < 2; i++)
            {
                if (sFmnSkill[i] == null) continue;
                FmnSet(sFmnSkill[i], typeof(FutureSkill), "mUnlockedSpriteFlags", sFmnFlags[i]);
                Sim s = i == 0 ? sFmnSim : sFmnOther;
                if (sFmnNew[i] && s != null && !s.HasBeenDestroyed) s.SkillManager.RemoveElement(SkillNames.Future);
                sFmnSkill[i] = null;
            }
            sFmnSim = null; sFmnOther = null; sFmnDisc = null; sFmnWhat = null; sFmnBug = false;
            sFmnSet = false; sFmnBase = null;
        }
    }
}
