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
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Rewards;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/7502 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   nectarmixtrip_force:  a nectar skill with five mixes and nobody served, written to travel data and read back; BROKEN = no mixes.
    //   nectarpredict_force:  a full nectar maker whose fruit EA's formula judges wrongly, and a Mix Master who predicts; BROKEN = EA's way ran.
    //   nectarmixbadge_force: the Mix Master badge is cleared; BROKEN = the Nectar Master badge is cleared instead.
    //   nectarmenufast_force: the menu test for three recipes (enough fruit, one short, none), by EA's way and by ours; the line has both
    //                         times. Off = BROKEN by definition (EA's way ran); FIXED = the same three answers.
    //   visarandom_force:     thirty "random country" rewards of 0 points; BROKEN = always the same country.
    // undo removes the objects; the nectar skill stays with the NPC (the save is not kept).
    public static partial class Handlers
    {
        static void RegisterForceNectar()
        {
            Dispatcher.Register("nectarmixtrip_force", delegate (Args a) { return NqfRun(a, 0); });
            Dispatcher.Register("nectarpredict_force", delegate (Args a) { return NqfRun(a, 1); });
            Dispatcher.Register("nectarmixbadge_force", delegate (Args a) { return NqfRun(a, 2); });
            Dispatcher.Register("nectarmenufast_force", delegate (Args a) { return NqfRun(a, 3); });
            Dispatcher.Register("visarandom_force", delegate (Args a) { return NqfRun(a, 4); });
        }

        static readonly string[] kNqfSwitch = { "nectarmixtrip", "nectarpredict", "nectarmixbadge", "nectarmenufast", "visarandom" };
        static readonly int[] kNqfWould = { 64080, 64083, 64086, 64092, 64098 };
        const BindingFlags kNqfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sNqfBase;
        static bool sNqfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim NqfPick(params Sim[] not)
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

        // An object of this class: a new one out of the world, else one that is in town already.
        static T NqfObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sNqfMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sNqfMade = new List<GameObject>();
        delegate void NqfVoidFn();
        static object NqfGet(object o, Type t, string f) { return t.GetField(f, kNqfAll).GetValue(o); }
        static void NqfSet(object o, Type t, string f, object v) { t.GetField(f, kNqfAll).SetValue(o, v); }
        static Delegate NqfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kNqfAll | BindingFlags.DeclaredOnly)); }  // bind-ok: EA's concrete methods; the base class has a second Test
        static InteractionInstance NqfMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kNqfAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate bool NqfTestFn(Sim a, NectarMaker m, bool auto, ref GreyedOutTooltipCallback cb);
        delegate float NqfMultFn(uint h);
        static readonly Type sNqfSk = typeof(NectarSkill);
        static Sim sNqfSim;
        static InteractionInstance sNqfInst;
        static bool sNqfBug;
        static string sNqfWhat;

        static NectarSkill NqfSkill(Sim s)
        {
            NectarSkill n = s.SkillManager.AddElement(SkillNames.Nectar) as NectarSkill;
            if (n == null) throw new McpException("no nectar skill (World Adventures is not installed)");
            return n;
        }

        static List<IngredientData> NqfFruit()
        {
            List<IngredientData> l = new List<IngredientData>();
            foreach (IngredientData d in IngredientData.IngredientDataList) if (d != null && !d.IsAbstract && ItemTypes.IsOfType(d.Key, "Fruit")) l.Add(d);
            if (l.Count < 3) throw new McpException("fewer than three kinds of fruit");
            return l;
        }

        static void NqfGive(Inventory v, IngredientData d, int n)
        {
            for (int i = 0; i < n; i++)
            {
                Ingredient g = Ingredient.Create(d);
                // a test Sim's bag and the machine refuse or destroy things that were not picked in the world
                bool was = v.IgnoreInventoryValidation, ok = false;
                v.IgnoreInventoryValidation = true;
                try { ok = g != null && v.TryToAddTemporary(g); }
                finally { v.IgnoreInventoryValidation = was; }
                if (!ok) { if (g != null) g.Destroy(); throw new McpException("the fruit did not fit: " + d.Key); }
                sNqfMade.Add(g);
            }
        }

        static int NqfBand(float x)
        {
            return x < (float)NqfGet(null, typeof(NectarMaker), "kAvgTNSThreshold") ? 0 : x < (float)NqfGet(null, typeof(NectarMaker), "kGoodTNSThreshold") ? 1 : 2;
        }

        static object NqfRun(Args a, int part)
        {
            RequireLive();
            string sw = kNqfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { NqfUndo(); sNqfSet = true; NqfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sNqfSet; NqfUndo(); return r; }
            if (!sNqfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 64100) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sNqfBase = (int[])c.Clone(); NqfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sNqfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kNqfWould[part];
            int would = c[ws] - sNqfBase[ws], fixd = c[ws + 1] - sNqfBase[ws + 1], err = c[ws + 2] - sNqfBase[ws + 2];
            bool bug;
            string detail = NqfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void NqfSetup(int part, Dictionary<string, object> r)
        {
            sNqfSim = NqfPick();
            r["sim"] = sNqfSim.FullName;
        }

        static void NqfTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sNqfSim;
            switch (kNqfSwitch[part])
            {
                case "nectarmixtrip":
                {
                    NectarSkill n = NqfSkill(s);
                    NqfSet(n, sNqfSk, "mSimIDsServed", new List<ulong>());
                    NqfSet(n, sNqfSk, "mHashesMade", new List<uint>(new uint[] { 1u, 2u, 3u, 4u, 5u }));
                    System.IO.MemoryStream ms = new System.IO.MemoryStream();
                    PropertyStreamWriter pw = new PropertyStreamWriter();
                    pw.Open(new System.IO.BinaryWriter(ms));
                    n.ExportContent(pw);
                    pw.Close();
                    ms = new System.IO.MemoryStream(ms.ToArray());
                    PropertyStreamReader pr = new PropertyStreamReader();
                    pr.Open(new System.IO.BinaryReader(ms));
                    n.ImportContent(pr);
                    pr.Close();
                    int left = ((List<uint>)NqfGet(n, sNqfSk, "mHashesMade")).Count;
                    sNqfBug = left != 5;
                    sNqfWhat = "mixes before the trip 5, after " + left;
                    break;
                }
                case "nectarpredict":
                {
                    NectarSkill n = NqfSkill(s);
                    List<uint> made = new List<uint>();
                    for (uint i = 0; i < NectarSkill.kMixesForMixMaster + 10; i++) made.Add(i);
                    NqfSet(n, sNqfSk, "mHashesMade", made);
                    NectarMaker m = NqfObj<NectarMaker>("NectarMaker");
                    if (!sNqfMade.Contains(m)) throw new McpException("nectarpredict_force: no nectar maker could be made");
                    Vector3 pos, fwd;
                    bool room = GlobalFunctions.FindGoodLocation(m, new World.FindGoodLocationParams(s.Position), out pos, out fwd);
                    if (!room)
                        foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                            if (o != null && o.InWorld && !o.HasBeenDestroyed && (room = GlobalFunctions.FindGoodLocation(m, new World.FindGoodLocationParams(o.Position), out pos, out fwd))) break;
                    if (!room) throw new McpException("no room for the nectar maker");
                    m.SetPosition(pos); m.SetForward(fwd); m.AddToWorld();
                    m.CurrentState = NectarMaker.NectarMakerState.FruitAddable;
                    List<IngredientData> fruit = NqfFruit();
                    NqfMultFn mult = (NqfMultFn)Delegate.CreateDelegate(typeof(NqfMultFn), typeof(NectarMaker).GetMethod("CalculateHashMultiplier", kNqfAll));  // bind-ok: static
                    bool found = false;
                    for (int t = 0; t < 40 && !found; t++)
                    {
                        foreach (Ingredient g in m.Inventory.FindAll<Ingredient>(false)) { m.Inventory.TryToRemove(g); sNqfMade.Remove(g); g.Destroy(); }
                        for (int i = 0; i < 100 && !m.Inventory.IsFull(); i++) NqfGive(m.Inventory, fruit[(t + (i % 2) * (1 + t / 3)) % fruit.Count], 1);
                        List<Ingredient> l = m.Inventory.FindAll<Ingredient>(false);
                        l.Sort();
                        string text = "";
                        foreach (Ingredient g in l) text += g.Data.Key;
                        uint seed = ResourceUtils.HashString32(text);
                        float ea = NectarMaker.kMinComboMultiplier + (float)new Random((int)seed).NextDouble() * (NectarMaker.kMaxComboMultiplier - NectarMaker.kMinComboMultiplier);
                        found = l[0].Data.Key != l[l.Count - 1].Data.Key && NqfBand(ea) != NqfBand(mult(seed));
                        if (found) sNqfWhat = "prediction by EA's formula " + ea.ToString("0.00") + ", real multiplier " + mult(seed).ToString("0.00");
                    }
                    if (!found) throw new McpException("nectarpredict_force: no mix with a wrong prediction found");
                    sNqfInst = NqfMake(typeof(NectarMaker.PredictComboEffectiveness), m, s);
                    if (!s.InteractionQueue.Add(sNqfInst)) throw new McpException("nectarpredict_force: the NPC's queue refused the prediction (Mix Master " + n.IsMixMaster() + ", fruit " + m.Inventory.NumItemsStored + ", full " + m.Inventory.IsFull() + ", state " + m.CurrentState + ", in the queue " + s.InteractionQueue.Count + ")");
                    break;
                }
                case "nectarmixbadge":
                {
                    NectarSkill n = NqfSkill(s);
                    NqfSet(n, sNqfSk, "mNectarMasterIsNew", true);
                    NqfSet(n, sNqfSk, "mMixMasterIsNew", true);
                    ILifetimeOpportunity o = (ILifetimeOpportunity)sNqfSk.GetNestedType("MixMaster", kNqfAll).GetConstructor(kNqfAll, null, new Type[] { sNqfSk }, null).Invoke(new object[] { n });
                    o.IsNew = false;
                    sNqfBug = !(bool)NqfGet(n, sNqfSk, "mNectarMasterIsNew") || o.IsNew;
                    sNqfWhat = "looked at Mix Master: Nectar Master still new " + NqfGet(n, sNqfSk, "mNectarMasterIsNew") + ", Mix Master still new " + o.IsNew;
                    break;
                }
                case "nectarmenufast":
                {
                    NectarMaker m = NqfObj<NectarMaker>("NectarMaker");
                    m.CurrentState = NectarMaker.NectarMakerState.FruitAddable;
                    List<IngredientData> f = NqfFruit();
                    Type def = typeof(NectarMaker.PlaceGrapesFor).GetNestedType("Definition", kNqfAll);
                    int had = 0;
                    foreach (Ingredient g in s.Inventory.FindAll<Ingredient>(true)) if (g.Data.Key == f[0].Key || g.Data.Key == f[1].Key || g.Data.Key == f[2].Key) had++;
                    if (had > 0) throw new McpException("nectarmenufast_force: the NPC carries fruit already");
                    NqfGive(s.Inventory, f[0], 4);
                    NqfGive(s.Inventory, f[1], 2);
                    int[][] need = { new int[] { 4, 2, 0 }, new int[] { 4, 3, 0 }, new int[] { 1, 0, 1 } };
                    Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
                    bool on = ModOn("nectarmenufast") == true;
                    string[] says = { "", "" };
                    long[] ms = new long[2];
                    for (int way = 0; way < (on ? 2 : 1); way++)
                    {
                        sw["nectarmenufast"] = way == 1; Util.SwitchesChanged();
                        long t0 = DateTime.Now.Ticks;
                        foreach (int[] w in need)
                        {
                            Dictionary<string, int> d = new Dictionary<string, int>();
                            for (int k = 0; k < 3; k++) if (w[k] > 0) d[f[k].Key] = w[k];
                            object o = def.GetConstructor(new Type[] { typeof(string), typeof(NectarSkill.NectarBottleInfo), typeof(string[]) }).Invoke(new object[] { "", new NectarSkill.NectarBottleInfo(0u, "", d, 0), new string[0] });
                            NqfTestFn test = (NqfTestFn)NqfFn(typeof(NqfTestFn), o, def, "Test");
                            for (int n = 0; n < 100; n++) { GreyedOutTooltipCallback cb = null; bool ok = test(s, m, false, ref cb); if (n == 0) says[way] += ok ? "yes " : cb != null ? "short " : "no "; }
                        }
                        ms[way] = (DateTime.Now.Ticks - t0) / 10000L;
                        if (way == 0 && on) sNqfBase = (int[])(AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]).Clone();  // EA's pass is only the comparison
                    }
                    sw["nectarmenufast"] = on; Util.SwitchesChanged();
                    sNqfBug = !on || says[0] != says[1];
                    sNqfWhat = "three recipes, 300 tests: EA " + says[0] + ms[0] + " ms" + (on ? ", fast " + says[1] + ms[1] + " ms" : "");
                    break;
                }
                case "visarandom":
                {
                    RewardInfo i = new RewardInfo();
                    i.mType = RewardType.VisaPoints;
                    i.mAmount = 0;
                    i.mGuid = 0uL;
                    System.Collections.ArrayList l = new System.Collections.ArrayList();
                    l.Add(i);
                    int[] got = new int[3];
                    for (int n = 0; n < 30; n++) { RewardsManager.GiveRewards(l, s, Origin.None); got[(int)i.mGuid]++; }
                    sNqfBug = got[0] == 30;
                    sNqfWhat = "30 rewards: China " + got[0] + ", Egypt " + got[1] + ", France " + got[2];
                    break;
                }
            }
        }

        static string NqfRead(int part, out bool bug)
        {
            if (kNqfSwitch[part] == "nectarpredict")
            {
                foreach (InteractionInstance q in sNqfSim.InteractionQueue.InteractionList) if (q == sNqfInst) throw new McpException("nectarpredict_force: the prediction is still running");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sNqfBug = c[kNqfWould[part]] > sNqfBase[kNqfWould[part]];
            }
            bug = sNqfBug;
            return sNqfWhat;
        }

        static void NqfUndo()
        {
            if (sNqfSim != null && !sNqfSim.HasBeenDestroyed) sNqfSim.InteractionQueue.CancelAllInteractions();
            foreach (GameObject g in sNqfMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sNqfMade.Clear();
            sNqfSim = null; sNqfInst = null; sNqfBug = false; sNqfWhat = null;
            sNqfSet = false; sNqfBase = null;
        }
    }
}
