using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Utilities;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12201 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // All test mail is made for the test and destroyed again. mailgonesender opens the real mail of the home mailbox too.
    public static partial class Handlers
    {
        static void RegisterForceMailStuck()
        {
            Dispatcher.Register("mailgonesender_force", delegate (Args a) { return FmsRun(a, 0); });
            Dispatcher.Register("mailleftover_force", delegate (Args a) { return FmsRun(a, 1); });
            Dispatcher.Register("thankyoulist_force", delegate (Args a) { return FmsRun(a, 2); });
        }

        static readonly string[] kFmsSwitch = { "mailgonesender", "mailleftover", "thankyoulist" };
        static readonly int[] kFmsWould = { 109030, 109033, 109036 };
        const BindingFlags kFmsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmsBase;
        static bool sFmsSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FmsPick(params Sim[] not)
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

        const ulong kFmsGone = 0x7E57000000000001;  // no Sim has this id
        delegate bool FmsGrab(IActor a);
        delegate void FmsVoid();
        static readonly List<GameObject> sFmsMade = new List<GameObject>();
        static Sim sFmsSim, sFmsOther, sFmsGiver;
        static Sims3.Gameplay.Core.Mailbox sFmsBox;
        static LoveLetter sFmsLetter;
        static Gift sFmsLast;
        static Relationship sFmsRel;
        static List<ulong> sFmsOld;
        static Inventory sFmsStock;
        static List<IGameObject> sFmsHad;
        static bool sFmsBug;
        static string sFmsWhat;

        static Delegate FmsFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmsAll)); }  // bind-ok: EA's concrete method

        // A love letter of this Sim to somebody who is gone, made the way EA makes it.
        static LoveLetter FmsLetter(Sim a)
        {
            if (SimDescription.GetIMiniSimDescription(kFmsGone) != null) throw new McpException("the test id belongs to a Sim");
            LoveLetter l = GlobalFunctions.CreateObjectOutOfWorld("LoveLetter", ProductVersion.EP8) as LoveLetter;
            if (l == null) throw new McpException("no love letter (Seasons is not installed)");
            sFmsMade.Add(l);
            l.ActorSimID = a.SimDescription.SimDescriptionId;
            l.TargetSimID = kFmsGone;
            return l;
        }

        static Gift FmsPackage(string cls)
        {
            Gift g = GlobalFunctions.CreateObjectOutOfWorld("Package", "Sims3.Gameplay.Objects.Misc." + cls, null) as Gift;
            if (g == null) throw new McpException("no package of class " + cls);
            sFmsMade.Add(g);
            return g;
        }

        // The pass of the fix, without the wait of one minute after a load.
        static void FmsSweep()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("MstSweep");
                if (m == null) continue;
                ((FmsVoid)Delegate.CreateDelegate(typeof(FmsVoid), m))();  // bind-ok: our own static method
                return;
            }
            throw new McpException("Fixes.MstSweep not found (older ts3fixes package)");
        }

        // The end of EA's Gift.OnRemovalFromMailbox: the giver was noted by the fix before, the list is empty by now. Returns the Sims to thank.
        static int FmsEmptied()
        {
            FieldInfo noted = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null && noted == null) noted = t.GetField("sMstGivers", kFmsAll);
            }
            if (noted == null) throw new McpException("Fixes.sMstGivers not found (older ts3fixes package)");
            WeddingGift g = (WeddingGift)FmsPackage("WeddingGift");
            g.SimADescID = sFmsSim.SimDescription.SimDescriptionId;
            g.SimBDescID = sFmsOther.SimDescription.SimDescriptionId;
            sFmsRel.SimsNeedingThankyouLetters = null;
            noted.SetValue(null, new List<ulong>(new ulong[] { sFmsGiver.SimDescription.SimDescriptionId }));
            try { g.PostGiftTransferToSim(new List<ulong>()); }
            finally { noted.SetValue(null, null); }
            return sFmsRel.SimsNeedingThankyouLetters == null ? 0 : sFmsRel.SimsNeedingThankyouLetters.Count;
        }

        static object FmsRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmsSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmsUndo(); sFmsSet = true; FmsSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmsSet; FmsUndo(); return r; }
            if (!sFmsSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109038) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmsBase = (int[])c.Clone(); FmsTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmsBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmsWould[part];
            int would = c[ws] - sFmsBase[ws], fixd = c[ws + 1] - sFmsBase[ws + 1], err = c[ws + 2] - sFmsBase[ws + 2];
            bool bug;
            string detail = FmsRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmsSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFmsSwitch[part];
            switch (sw)
            {
                case "mailgonesender":
                {
                    Sim a = Sim.ActiveActor;
                    if (a == null || a.LotHome == null || a.LotHome.FindMailbox() == null) throw new McpException("no active Sim with a mailbox at home");
                    sFmsSim = a;
                    sFmsBox = a.LotHome.FindMailbox();
                    LoveLetter l = FmsLetter(a);
                    l.IsResponse = true;
                    sFmsLast = FmsPackage("DaycareCustomerGift");
                    if (!sFmsBox.Inventory.TryToAdd(l) || !sFmsBox.Inventory.TryToAdd(sFmsLast)) throw new McpException("the mailbox did not take the test mail");
                    r["mail"] = sFmsBox.Inventory.FindAll<IGameObject>(false).Count;
                    break;
                }
                case "mailleftover":
                {
                    sFmsSim = Sim.ActiveActor;
                    if (sFmsSim == null) throw new McpException("no active Sim");
                    sFmsLetter = FmsLetter(sFmsSim);
                    sFmsLast = FmsPackage("DaycareCustomerGift");
                    if (!sFmsSim.Inventory.TryToAdd(sFmsLetter) || !sFmsSim.Inventory.TryToAdd(sFmsLast)) throw new McpException("the pocket did not take the test mail");
                    break;
                }
                case "thankyoulist":
                {
                    sFmsSim = FmsPick();
                    sFmsOther = FmsPick(sFmsSim);
                    sFmsGiver = FmsPick(sFmsSim, sFmsOther);
                    sFmsRel = Relationship.Get(sFmsSim, sFmsOther, true);
                    if (sFmsRel == null) throw new McpException("no relationship between the two");
                    sFmsOld = sFmsRel.SimsNeedingThankyouLetters;
                    sFmsRel.SimsNeedingThankyouLetters = null;
                    sFmsStock = sFmsSim.Household.SharedFamilyInventory.Inventory;
                    sFmsHad = sFmsStock.FindAll<IGameObject>(false);
                    break;
                }
            }
        }

        static void FmsTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmsSwitch[part];
            switch (sw)
            {
                case "mailgonesender":
                {
                    string mail = "none", gift = "none";
                    FmsGrab grab = (FmsGrab)FmsFn(typeof(FmsGrab), sFmsBox, typeof(Sims3.Gameplay.Core.Mailbox), "GrabMail");
                    try { grab(sFmsSim); } catch (NullReferenceException e) { mail = e.GetType().Name; }
                    bool stuck = !sFmsLast.HasBeenDestroyed && sFmsBox.Inventory.Contains(sFmsLast);
                    WeddingGift g = (WeddingGift)FmsPackage("WeddingGift");
                    g.SimADescID = sFmsSim.SimDescription.SimDescriptionId;
                    g.SimBDescID = kFmsGone;
                    try { g.PostGiftTransferToSim(new List<ulong>()); } catch (NullReferenceException e) { gift = e.GetType().Name; }
                    sFmsBug = stuck && mail != "none" && gift != "none";
                    sFmsWhat = "a reply from a Sim who is gone lies in front of a package: package still in the mailbox " + stuck + ", script error " + mail + "; wedding gift for a couple of whom one is gone: script error " + gift;
                    break;
                }
                case "mailleftover":
                {
                    FmsSweep();
                    break;
                }
                case "thankyoulist":
                {
                    WeddingGift g = (WeddingGift)FmsPackage("WeddingGift");
                    g.SimADescID = sFmsSim.SimDescription.SimDescriptionId;
                    g.SimBDescID = sFmsOther.SimDescription.SimDescriptionId;
                    g.GiftGiversList = new List<ulong>(new ulong[] { sFmsGiver.SimDescription.SimDescriptionId });
                    g.OnRemovalFromMailbox(sFmsSim);
                    List<ulong> list = sFmsRel.SimsNeedingThankyouLetters;
                    int n = list == null ? 0 : list.Count, gifts = sFmsStock.FindAll<IGameObject>(false).Count - sFmsHad.Count;
                    if (gifts != 1) throw new McpException("EA handed out " + gifts + " presents, 1 expected");
                    sFmsWhat = "a wedding gift from one giver is opened: presents 1, Sims to thank " + n;
                    int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                    if (n > 0 && c[kFmsWould[part] + 1] == sFmsBase[kFmsWould[part] + 1])
                    {
                        // simler90's core lists the giver itself (docs/12201). Then EA's last line is called as EA's own body calls it.
                        n = FmsEmptied();
                        sFmsWhat += " (the installed core lists him itself); SIMULATED: EA's last line with the list its own body has emptied: Sims to thank " + n;
                    }
                    sFmsBug = n == 0;
                    break;
                }
            }
        }

        static string FmsRead(int part, out bool bug)
        {
            if (kFmsSwitch[part] == "mailleftover")
            {
                // A step after the pass: HasBeenDestroyed turns true only after the call that destroys (docs/531).
                bool letter = !sFmsLetter.HasBeenDestroyed, package = !sFmsLast.HasBeenDestroyed;
                sFmsBug = letter && package;
                sFmsWhat = "after the pass that follows a load: letter still in the pocket " + letter + ", empty package " + package;
                if (letter != package) throw new McpException("only one of the two was cleared: " + sFmsWhat);
            }
            bug = sFmsBug;
            return sFmsWhat;
        }

        static void FmsUndo()
        {
            foreach (GameObject g in sFmsMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFmsMade.Clear();
            if (sFmsStock != null && sFmsHad != null)
                foreach (IGameObject g in sFmsStock.FindAll<IGameObject>(false)) if (!sFmsHad.Contains(g)) g.Destroy();
            if (sFmsRel != null) sFmsRel.SimsNeedingThankyouLetters = sFmsOld;
            sFmsSim = null; sFmsOther = null; sFmsGiver = null; sFmsBox = null; sFmsLetter = null; sFmsLast = null;
            sFmsRel = null; sFmsOld = null; sFmsStock = null; sFmsHad = null; sFmsWhat = null; sFmsBug = false;
            sFmsSet = false; sFmsBase = null;
        }
    }
}
