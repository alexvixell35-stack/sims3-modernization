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
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/7303 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   imfrmissedage_force:  a doll still "owned" by an NPC who is no toddler any more, as after a birthday while not played; trigger is
    //                         EA's "household came back". BROKEN = the doll is still only owned.
    //   imfrorphan_force:     an NPC's doll with a living friend is given away; trigger is the look for friends without an owner. BROKEN = the
    //                         friend's description is still there.
    //   imfrrareplants_force: trigger asks EA's test whether a friend who is not starving may eat a life fruit by himself. BROKEN = yes.
    //   imfrwarproom_force:   a doll on another lot than its owner, with things in the room of the same number; trigger is EA's choice of
    //                         where the doll goes at night. BROKEN = it found something.
    // undo removes the test doll, the friend with his description and the fruit.
    public static partial class Handlers
    {
        static void RegisterForceImaginaryRules()
        {
            Dispatcher.Register("imfrmissedage_force", delegate (Args a) { return IofRun(a, 0); });
            Dispatcher.Register("imfrorphan_force", delegate (Args a) { return IofRun(a, 1); });
            Dispatcher.Register("imfrrareplants_force", delegate (Args a) { return IofRun(a, 2); });
            Dispatcher.Register("imfrwarproom_force", delegate (Args a) { return IofRun(a, 3); });
        }

        static readonly string[] kIofSwitch = { "imfrmissedage", "imfrorphan", "imfrrareplants", "imfrwarproom" };
        static readonly int[] kIofWould = { 62060, 62063, 62066, 62069 };
        const BindingFlags kIofAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sIofBase;
        static bool sIofSet;
        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim IofPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }
        static readonly FieldInfo sIofState = typeof(ImaginaryDoll).GetField("mOwnershipState", kIofAll), sIofLived = typeof(ImaginaryDoll).GetField("mHasSuccessfullyTurnedLiveBefore", kIofAll);
        static Sim sIofOwner, sIofFriend;
        static ImaginaryDoll sIofDoll;
        static SimDescription sIofDesc;
        static bool sIofBug;
        static string sIofWhat;
        delegate SimDescription IofMakeFn();
        delegate void IofVoidFn();


        // EA's doll with EA's living friend for this owner; the friend stands beside him with the doll in his inventory.
        static void IofFriendOf(Sim owner, bool inWorld, Dictionary<string, object> r)
        {
            sIofOwner = owner;
            r["owner"] = owner.FullName;
            if (ImaginaryDoll.GetImaginaryDollForSim(owner.SimDescription) != null) throw new McpException("this Sim has a doll already");
            sIofDoll = GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4) as ImaginaryDoll;
            if (sIofDoll == null) throw new McpException("no imaginary friend doll (Generations is not installed)");
            sIofDoll.SetOwner(owner.SimDescription);
            sIofDesc = ((IofMakeFn)Delegate.CreateDelegate(typeof(IofMakeFn), sIofDoll, typeof(ImaginaryDoll).GetMethod("CreateLiveStateForm", kIofAll)))();  // bind-ok: EA's concrete private method
            if (sIofDesc == null) throw new McpException("EA made no living friend");
            sIofState.SetValue(sIofDoll, Enum.Parse(sIofState.FieldType, "Live"));
            sIofLived.SetValue(sIofDoll, true);
            if (!inWorld) return;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sIofDoll, new World.FindGoodLocationParams(owner.Position), out pos, out fwd)) throw new McpException("no room for the friend");
            sIofFriend = sIofDesc.Instantiate(pos);
            sIofFriend.InteractionQueue.CancelAllInteractions();
            sIofFriend.Inventory.ForceAdd(sIofDoll);
        }

        static void IofDrop()
        {
            Sim f = sIofDesc != null ? sIofDesc.CreatedSim : null;
            if (sIofDoll != null && !sIofDoll.HasBeenDestroyed) sIofDoll.Destroy();
            if (f != null && !f.HasBeenDestroyed) f.Destroy();
            if (sIofDesc != null && sIofDesc.IsValidDescription) sIofDesc.Dispose();
            sIofOwner = null; sIofFriend = null; sIofDoll = null; sIofDesc = null; sIofBug = false; sIofWhat = null;
        }

        delegate GameObject IofWarpFn();
        static Ingredient sIofFruit;

        static System.Reflection.MethodInfo IofStep(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod(name, kIofAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static object IofRun(Args a, int part)
        {
            RequireLive();
            string sw = kIofSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { IofUndo(); sIofSet = true; IofSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sIofSet; IofUndo(); return r; }
            if (!sIofSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 62071) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sIofBase = (int[])c.Clone(); IofTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sIofBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kIofWould[part];
            int would = c[ws] - sIofBase[ws], fixd = c[ws + 1] - sIofBase[ws + 1], err = c[ws + 2] - sIofBase[ws + 2];
            bool bug;
            string detail = IofRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void IofSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                Sim o = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.Child && !s.SimDescription.IsImaginaryFriend && ImaginaryDoll.GetImaginaryDollForSim(s.SimDescription) == null) { o = s; break; }
                if (o == null) o = IofPick(null);  // no child in the world now: an adult, whose doll has to end as a plain toy
                r["owner"] = o.FullName;
                sIofOwner = o;
                sIofDoll = GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4) as ImaginaryDoll;
                if (sIofDoll == null) throw new McpException("no imaginary friend doll (Generations is not installed)");
                sIofDoll.SetOwner(o.SimDescription);
                sIofState.SetValue(sIofDoll, Enum.Parse(sIofState.FieldType, "Owned"));
                typeof(ImaginaryDoll).GetField("mRelationship", kIofAll).SetValue(sIofDoll, 35f);
                return;
            }
            IofFriendOf(IofPick(null), part == 2, r);
            if (part == 2)
            {
                sIofFruit = Ingredient.Create(IngredientData.NameToDataMap["Lifefruit"]);
                sIofFriend.BuffManager.RemoveElement(BuffNames.Starving);
            }
            if (part == 3)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || !s.InWorld || !s.IsHuman || s.RoomId == 0 || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l == null || l.IsWorldLot || l == s.LotCurrent) continue;
                        foreach (GameObject g in l.GetObjectsInRoom<GameObject>(s.RoomId))
                        {
                            if (g is Sim || g.Parent != null) continue;
                            typeof(ImaginaryDoll).GetField("mOwner", kIofAll).SetValue(sIofDoll, s.SimDescription);
                            sIofDoll.SetPosition(g.Position);
                            sIofDoll.AddToWorld();
                            r["owner"] = s.FullName;
                            return;
                        }
                    }
                }
                throw new McpException("imfrwarproom_force: nobody stands in a room whose number another lot has too");
            }
        }

        static void IofTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                sIofDoll.OnOwnerBecameSelectable();
                string state = sIofState.GetValue(sIofDoll).ToString();
                sIofDesc = sIofDoll.GetLiveFormSimDescription();
                sIofBug = state == "Owned";
                sIofWhat = "doll of a " + (sIofOwner.SimDescription.Child ? "child" : "grown-up") + " after a missed birthday: " + state;
            }
            else if (part == 1)
            {
                sIofDoll.OnGiven(sIofOwner, IofPick(sIofOwner));
                IofStep("ImoSweep").Invoke(null, null);
                sIofBug = sIofDesc.IsValidDescription;
                sIofWhat = "friend of a doll that was given away still saved " + sIofBug;
            }
            else if (part == 2)
            {
                sIofBug = Ingredient.EatIngredientTest(sIofFruit, sIofFriend, true);
                sIofWhat = "friend may eat a life fruit by himself " + sIofBug;
            }
            else
            {
                if (sIofDoll.LotCurrent == null || SimDescription.Find(sIofDoll.GetOwnerSimDescriptionId()).CreatedSim.LotCurrent == sIofDoll.LotCurrent) throw new McpException("imfrwarproom_force: doll and owner are on the same lot");
                sIofBug = ((IofWarpFn)Delegate.CreateDelegate(typeof(IofWarpFn), sIofDoll, typeof(ImaginaryDoll).GetMethod("GetObjectToWarpTo", kIofAll)))() != null;  // bind-ok: EA's concrete private method
                sIofWhat = "doll goes to a room its owner is not in " + sIofBug;
            }
        }

        static string IofRead(int part, out bool bug)
        {
            bug = sIofBug;
            return sIofWhat;
        }

        static void IofUndo()
        {
            if (sIofFruit != null && !sIofFruit.HasBeenDestroyed) sIofFruit.Destroy();
            sIofFruit = null;
            IofDrop();
            sIofSet = false; sIofBase = null;
        }
    }
}
