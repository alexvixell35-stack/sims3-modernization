using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/370 §166: pure rules of the master re-push (no game types; tools/selftest/cloudedmasterpush runs them offline).
    public static class CloudedMasterPushCore
    {
        public const int kSkipNoMaster = 0, kAdd = 1, kListFx = 2, kAddDrop = 3;

        // How to replay EA's master-change push (Stereo.AddPeripheralStereoSpeaker: onto the master's speaker list, SetupEffects(the
        // master's SpeakerVfxName), then a broadcaster + StartMusic when the speaker has none and the master plays) for one wall speaker.
        //   kAdd: the whole call, where its broadcaster branch cannot fire or fires for a speaker that is on and whole (as at the rank).
        //   kAddDrop: an off speaker under a playing master: the whole call, then TurnOff's own cleanup of the broadcaster it made
        //     (EA: TurnOff disposes it; the speaker stays on the master's list).
        //   kListFx: a broken speaker under a playing master: the call's first two steps (onto the master's list when absent,
        //     SetupEffects(SpeakerVfxName)), not its broadcaster + StartMusic step. That is EA's own state of a broken speaker: breaking
        //     and repairing never touch the list (SpeakerRepairable.OnBroken / OnRepaired, WallMountedSpeaker.cs:416-442: StopMusic,
        //     StartMusic, the broadcaster only), OnBroken disposes the broadcaster, and StartMusic on a broken speaker makes a second
        //     repair effect beside the one it has. EA's repair (OnRepaired: StartMusic + SetPeripheralBroadcaster) then finds it listed.
        public static int SpeakerReplay(bool hasMaster, bool masterGone, bool spOn, bool spBroken, bool spHasBc, bool masterOn, bool masterBroken)
        {
            if (!hasMaster || masterGone) return kSkipNoMaster;
            bool bcWould = !spHasBc && masterOn && !masterBroken;
            if (!bcWould || (spOn && !spBroken)) return kAdd;
            return spBroken ? kListFx : kAddDrop;
        }

        // EA's broadcaster rule for a wall speaker: only while it is on and whole under a master that plays (TurnOff, OnBroken and the
        // stereo's own turn-off dispose it)
        public static bool BcRule(bool on, bool broken, bool master, bool mOn, bool mBroken) { return master && on && !broken && mOn && !mBroken; }

        public const int kScopeOk = 0, kScopeHousehold = 1, kScopeLater = 2;
        // the active household's lot or the selected Sim's household lot: household (never pushed, never checked); a lot with a
        // household while there is no active household (unknown scope counts as household): later; a lot with no household or
        // another household under a known active one: ok
        public static int Scope(bool noActive, bool lotHasHh, bool lotIsActive, bool lotIsSelected)
        {
            if (lotIsActive || lotIsSelected) return kScopeHousehold;
            if (noActive && lotHasHh) return kScopeLater;
            return kScopeOk;
        }

        // one dependent's state as the census compares it; no object id (stable ids may differ across a born page-in).
        // fxm = its music effect has the master's speaker effect key; ml = it is on the master's speaker list (Stereo.mAdditionalSpeakers)
        public static string Row(string cls, bool fxm, bool on, bool broken, bool bc, bool master, bool mOn, bool mBroken, bool ml)
        {
            return cls + " fxm=" + B(fxm) + " on=" + B(on) + " broken=" + B(broken) + " bc=" + B(bc) + " master=" + B(master) + " mon=" + B(mOn) + " mbroken=" + B(mBroken) + " ml=" + B(ml);
        }
        static string B(bool b) { return b ? "1" : "0"; }

        // With the re-push on, a row from the mark / page-out is expected back as EA's push leaves it: the master's effect, the
        // broadcaster rule and on the master's list (every speaker with a master is listed in EA, broken or not). A save-loaded game starts with EA's own reload loss (default effect, no broadcaster: the saved master
        // reference is equal, so its setter never pushes, docs/370 §166.1 R1); the re-push repairs that, which is not a difference.
        public static string Expect(string row)
        {
            string[] f = row.Split(' ');
            if (f.Length != 9 || f[5] != "master=1") return row;
            bool on = f[2] == "on=1", broken = f[3] == "broken=1", mOn = f[6] == "mon=1", mBroken = f[7] == "mbroken=1";
            return f[0] + " fxm=1 " + f[2] + " " + f[3] + " bc=" + B(BcRule(on, broken, true, mOn, mBroken)) + " " + f[5] + " " + f[6] + " " + f[7] + " ml=1";
        }

        public static List<string> Expect(List<string> rows)
        {
            List<string> r = new List<string>();
            foreach (string s in rows) r.Add(Expect(s));
            return r;
        }

        // multiset diff: "-row" in was only, "+row" in now only; empty = equal
        public static List<string> Diff(List<string> was, List<string> now)
        {
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (string s in was) { int c; n.TryGetValue(s, out c); n[s] = c + 1; }
            foreach (string s in now) { int c; n.TryGetValue(s, out c); n[s] = c - 1; }
            List<string> r = new List<string>();
            foreach (KeyValuePair<string, int> e in n)
                for (int i = 0; i < Math.Abs(e.Value); i++) r.Add((e.Value > 0 ? "-" : "+") + e.Key);
            r.Sort(StringComparer.Ordinal);
            return r;
        }
    }
}
