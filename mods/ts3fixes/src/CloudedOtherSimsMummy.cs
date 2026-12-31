// Package MU (tomb mummy), game side. Needs SimRows.cs (feature/clouded-sim-rows-1228) to compile.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const string kMuOwner = "mummy";

        // false = not stored: the lot stays loaded
        static bool MuRowPut(ulong sarcId, ulong descId, ulong lotId, int tries)
        {
            return RowsReady() && RowPut(kMuOwner, sarcId, OtherSimsMummyCore.MuPack(descId, lotId, tries));
        }

        // anything but Ok and Missing: not known, the lot stays loaded. Values of the wrong shape are Damaged
        static RowState MuRowGet(ulong sarcId, out ulong descId, out ulong lotId, out int tries)
        {
            ulong[] values;
            RowState state = RowGet(kMuOwner, sarcId, out values);
            bool read = OtherSimsMummyCore.MuUnpack(values, out descId, out lotId, out tries);
            return state == RowState.Ok && !read ? RowState.Damaged : state;
        }

        static FieldInfo sMuMummy, sMuTarget;
        static MethodInfo sMuNoBroadcaster, sMuExit;
        static bool sMuGuard;   // false = no take: without the create guard a row can end in two mummies
        static readonly Dictionary<ulong, float> sMuChase = new Dictionary<ulong, float>();   // sarcophagus id: sim minute the chase was first seen

        // join: beside ApplySarcMummyNpc() in Fixes.cs
        static void ApplyMuCreateGuard()
        {
            sMuMummy = typeof(Sarcophagus).GetField("mTombMummy", kInstAll);
            sMuTarget = typeof(Sarcophagus).GetField("mTombMummysTarget", kInstAll);
            sMuNoBroadcaster = typeof(Sarcophagus).GetMethod("TombMummyRemoveBroadcaster", kInstAll, null, Type.EmptyTypes, null);
            sMuExit = typeof(Sarcophagus).GetMethod("TombMummyPushExitSarcophagus", kInstAll, null, new Type[] { typeof(Sim) }, null);
            sMuGuard = sMuMummy != null && sMuTarget != null && sMuNoBroadcaster != null && sMuExit != null   // no take without a way back
                && Patch(typeof(Sarcophagus), "TombMummyCreate", Type.EmptyTypes, typeof(MuHook), "CreateHook", "CreateOrig");
        }

        // join: world load and unload. Due stays set: a row of the loaded save is looked at without a page-in
        static void MuReset() { sMuChase.Clear(); sMuBad.Clear(); sMuSaid.Clear(); MuDue(); }

        static bool sMuDue = true;
        static float sMuNext;
        static readonly Dictionary<ulong, float> sMuBad = new Dictionary<ulong, float>();    // sarcophagus id: first damaged read
        static readonly Dictionary<ulong, float> sMuSaid = new Dictionary<ulong, float>();   // lot id: last hold line

        // join: beside every SmLateRun(k.Id, "finish")
        static void MuDue() { sMuDue = true; sMuNext = 0; }

        // may leave as far as the type goes: the hold list, the view and MuTake decide
        static OsAnswer OsMummyAsk() { OsAnswer a = OsHold(OtherSimsCore.kMummy, "mummy: may leave"); a.Act = OtherSimsCore.kLeave; return a; }

        // join: CbStep. Due until no row is left, a look every 10 sim minutes
        static void MuStep()
        {
            if (!sMuDue) return;
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            if (now < sMuNext) return;
            sMuNext = now + 10;
            List<ulong> keys;
            try { keys = RowKeys(kMuOwner); }
            catch (Exception x) { DiagLine("other-sims: type=mummy act=hold why=rows threw " + x.GetType().Name); return; }
            if (keys == null) return;   // not known: stays due
            if (keys.Count == 0) { sMuDue = false; return; }
            foreach (ulong sarcId in keys)
            {
                ulong lotId = 0;
                string why;
                try
                {
                    ulong descId; int tries;
                    MuRowGet(sarcId, out descId, out lotId, out tries);
                    why = MuGive(sarcId, MuLotWhole(lotId), SgHold(lotId) || SgWait(lotId));
                }
                catch (Exception x) { why = "threw " + x.GetType().Name; }
                float said;
                if (why == null || (sMuSaid.TryGetValue(lotId, out said) && now - said < 60)) continue;
                sMuSaid[lotId] = now;
                DiagLine("other-sims: type=mummy lot=" + lotId.ToString("X") + " sarc=" + sarcId.ToString("X") + " act=hold why=" + why);
            }
        }

        // not clouded, not on its way in or out, and its page-in check has run: only then is "no sarcophagus" true.
        // A lot that no longer exists has nothing to wait for
        static bool MuLotWhole(ulong lotId)
        {
            if (HpClouded(lotId)) return false;
            foreach (CbCheck k in sCbChecks) if (k.Id == lotId) return false;
            return true;
        }

        // the row stays damaged: nothing in it can be used. Without it EA's create runs again
        static string MuDamaged(ulong sarcId)
        {
            float now = SimClock.ElapsedTime(TimeUnit.Minutes), first;
            if (!sMuBad.TryGetValue(sarcId, out first)) sMuBad[sarcId] = first = now;
            if (!OtherSimsMummyCore.MuDamagedOver(now - first) || !RowRemove(kMuOwner, sarcId)) return "row damaged";
            sMuBad.Remove(sarcId);
            DiagLine("other-sims: type=mummy sarc=" + sarcId.ToString("X") + " act=drop why=row damaged");
            return null;
        }

        public abstract class MuHook : Sarcophagus
        {
            public void CreateHook() { if (MuMayCreate(ObjectId.Value)) CreateOrig(); }
            public void CreateOrig() { } // receives Sarcophagus.TombMummyCreate
        }

        // rows not ready or a throw: EA's create runs; a second mummy only costs the row (give-back drops it)
        static bool MuMayCreate(ulong sarcId)
        {
            try
            {
                ulong desc, lot; int tries;
                RowState state = MuRowGet(sarcId, out desc, out lot, out tries);
                if (OtherSimsMummyCore.MuCreateAllowed(state == RowState.Ok || state == RowState.Damaged)) return true;
                DiagLine("other-sims: type=mummy sarc=" + sarcId.ToString("X") + " act=hold why=create, a row waits");
                return false;
            }
            catch (Exception) { return true; }
        }

        // true = body taken. false = why, nothing changed. Sim step only: no yield, no method of ours stays on a Sim's stack.
        // A throw goes to the caller (MuTakeRun has put the mummy back or kept the row)
        static bool MuTake(Sim s, Lot lot, out string why)
        {
            string hh;
            if (CqHousehold(s, out hh)) { why = "household:" + hh; return false; }
            if (sSaveBarrier || SaveInProgress()) { why = "saving"; return false; }
            if (!sMuGuard) { why = "no create guard"; return false; }
            Sarcophagus sarc = null;
            foreach (Sarcophagus x in Sims3.Gameplay.Queries.GetObjects<Sarcophagus>())
                if (object.ReferenceEquals(sMuMummy.GetValue(x), s)) { sarc = x; break; }
            ulong id = sarc == null ? 0 : sarc.ObjectId.Value;
            object target = sarc == null ? null : sMuTarget.GetValue(sarc);
            float now = SimClock.ElapsedTime(TimeUnit.Minutes), since = now;
            if (target == null) sMuChase.Remove(id);
            else if (!sMuChase.TryGetValue(id, out since)) sMuChase[id] = since = now;
            why = OtherSimsMummyCore.MuTakePlan(RowsReady(), sarc != null && sarc.LotCurrent == lot, !TownieUnseen(s, null),
                OsInSlot(s, OsCarriers(Sims3.Gameplay.Queries.GetObjects<Sim>())), MuReturnBusy(s), target == null, now - since,
                Instantiator.kCloudedOtherSimsLeaveMin);
            if (why != null) return false;
            MuBody body = new MuBody();
            body.S = s; body.Sarc = sarc; body.Was = target; body.DescId = s.SimDescription.SimDescriptionId; body.LotId = lot.LotId;
            why = OtherSimsMummyCore.MuTakeRun(body);
            if (why != null) return false;
            sMuChase.Remove(id);
            return true;
        }

        // one row of a sarcophagus (step 6 calls it). lotWhole: the row's lot; saveGuard: the save guard holds it.
        // Sim step only. null = the row is gone or there was none; else why it stays. A throw goes to the caller, a retry is safe
        static string MuGive(ulong sarcId, bool lotWhole, bool saveGuard)
        {
            ulong descId, lotId; int tries;
            RowState state = MuRowGet(sarcId, out descId, out lotId, out tries);
            if (state == RowState.Damaged) return MuDamaged(sarcId);
            sMuBad.Remove(sarcId);
            if (state == RowState.Missing) return null;
            if (state != RowState.Ok) return "row not known";
            if (!sMuGuard || Household.NpcHousehold == null) return "wait";
            Sarcophagus sarc = null;
            foreach (Sarcophagus x in Sims3.Gameplay.Queries.GetObjects<Sarcophagus>())
                if (x.ObjectId.Value == sarcId) { sarc = x; break; }
            Sim named = sarc == null ? null : sMuMummy.GetValue(sarc) as Sim;
            SimDescription d = SimDescription.Find(descId);
            // out of the NPC household = someone's Sim now, perhaps the player's: never made, never ended
            if (d != null && d.Household != Household.NpcHousehold) d = null;
            Sim body = d == null ? null : d.CreatedSim;
            if (body != null && body.HasBeenDestroyed) body = null;
            bool taken = false;
            if (body != null)
                foreach (Sarcophagus x in Sims3.Gameplay.Queries.GetObjects<Sarcophagus>())
                    if (x != sarc && object.ReferenceEquals(sMuMummy.GetValue(x), body)) taken = true;
            int plan = OtherSimsMummyCore.MuGivePlan(true, lotWhole, sSaveBarrier || SaveInProgress(), sarc != null,
                named == null || named.HasBeenDestroyed, d != null, body != null, taken, saveGuard, tries);
            MuBack back = new MuBack();
            back.Sarc = sarc; back.D = d; back.SarcId = sarcId; back.DescId = descId; back.LotId = lotId; back.Body = body;
            string why = OtherSimsMummyCore.MuGiveRun(plan, tries, back);
            string act = plan == OtherSimsMummyCore.kEnd ? "end" : plan == OtherSimsMummyCore.kMake ? "back"
                : plan == OtherSimsMummyCore.kName ? "named" : plan == OtherSimsMummyCore.kDrop && body != null ? "drop" : null;
            if (act != null)
                DiagLine("other-sims: type=mummy sarc=" + sarcId.ToString("X") + " act=" + act + " tries=" + tries + " why=" + (why ?? "ok"));
            return why;
        }

        sealed class MuBack : OtherSimsMummyCore.IMuGive
        {
            public Sarcophagus Sarc;
            public SimDescription D;
            public ulong SarcId, DescId, LotId;
            public Sim Body;
            Sim mS;

            public bool PutTries(int tries) { return MuRowPut(SarcId, DescId, LotId, tries); }
            // the everyday outfit 0 key: the default key would show the mummy unwrapped
            public bool Make()
            {
                SimOutfit o = D.GetOutfit(OutfitCategories.Everyday, 0);
                mS = o == null ? D.Instantiate(Vector3.OutOfWorld) : D.Instantiate(Vector3.OutOfWorld, o.Key);
                return mS != null && !mS.HasBeenDestroyed;
            }
            // EA's create after Instantiate, without occult type, skills and traits: those stay on the description
            public void Name() { sMuMummy.SetValue(Sarc, Body); }
            public void Setup()
            {
                sMuMummy.SetValue(Sarc, mS);
                mS.SetHiddenFlags(unchecked((HiddenFlags)(-1)));
                mS.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                mS.Autonomy.IncrementAutonomyDisabled();
                mS.Motives.FreezeDecayEverythingExcept(new Sims3.Gameplay.Autonomy.CommodityKind[0]);
                mS.CanIndividualSimReact = false;
                mS.DisablePieMenuOnSim = true;
                mS.GreetSimOnLot(mS.LotCurrent);
            }
            public bool Push() { return (bool)sMuExit.Invoke(Sarc, new object[] { mS }); }
            // there was no body before the try, so CreatedSim is ours, also after a throw inside Instantiate.
            // A body that will not go stays named by the sarcophagus: never a second one
            public void Undo()
            {
                Sim s = D.CreatedSim;
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
                sMuMummy.SetValue(Sarc, s == null || s.HasBeenDestroyed ? null : s);
            }
            // EA's own ending (TombMummyDestroy without a body): EA's create can then run
            public void End() { if (D != null) Household.NpcHousehold.Remove(D); }
            public void RemoveRow() { RowRemove(kMuOwner, SarcId); }
        }

        // InteractionList holds the current one too. Their clean-ups end or move the mummy (handoff, answer 4)
        static bool MuReturnBusy(Sim s)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
            {
                string n = q == null ? "" : q.GetType().Name;
                if (n.StartsWith("MummyReturnToSarcophagus") || n.StartsWith("MummyFollow") || n.StartsWith("MummyDisintegrate")) return true;
            }
            return false;
        }

        sealed class MuBody : OtherSimsMummyCore.IMuBody
        {
            public Sim S;
            public Sarcophagus Sarc;
            public object Was;
            public ulong DescId, LotId;

            public bool Put() { MuDue(); return MuRowPut(Sarc.ObjectId.Value, DescId, LotId, 0); }
            public bool ReadBack()
            {
                ulong desc, lot; int tries;
                return MuRowGet(Sarc.ObjectId.Value, out desc, out lot, out tries) == RowState.Ok && desc == DescId && lot == LotId && tries == 0;
            }
            // EA's own remove; a disposed broadcaster is not made again by Restore, the next wander does
            public void Broadcaster() { sMuNoBroadcaster.Invoke(Sarc, null); }
            public void Target() { sMuTarget.SetValue(Sarc, null); }
            public void Field() { sMuMummy.SetValue(Sarc, null); }
            // no fade: unseen. The description stays in the NPC household
            public void Destroy() { S.Destroy(); }
            public bool Destroyed() { return S.HasBeenDestroyed; }
            public void Restore() { sMuMummy.SetValue(Sarc, S); sMuTarget.SetValue(Sarc, Was); }
            public void RemoveRow() { RowRemove(kMuOwner, Sarc.ObjectId.Value); }
        }
    }
}
