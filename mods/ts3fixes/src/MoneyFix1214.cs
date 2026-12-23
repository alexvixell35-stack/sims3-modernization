using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // designerfunds (docs/2047, default on): the Interior Designer (Ambitions) renovation counts an overspend twice.
    // kAllowPlayerToUseFamilyFundsToGoOverBudget ships True: Renovation.ChangeBalance takes each overspend from the family
    // funds at once and records it in mDebitToFamilyFunds, and mBalance goes negative. AvailableFunds (the buy-mode money
    // readout, BuildBuyModel.AvailableFunds) and World_FamilyFundsQueryAvailableEventHandler (the World callback the
    // catalog asks before a purchase) return mBalance + FamilyFunds: budget 1000, family 5000, spend 1500 leaves family
    // 4500, mBalance -500, and shows 4000 instead of 4500. CouldChangeBalance (FireModelUpdated: which family-inventory
    // items to lock) tests FamilyFunds + delta - mBalance: too strict under budget, too loose over it. simler90's core and
    // vanilla have the same code [verified, decompiled]. The fixed rules are in MoneyFix1214Core.cs; EA's tunable-off
    // branches stay EA's. One switch, no hh pair: these paths only run in renovation buy mode for the Sim that entered it
    // (EnterRenovationMode sets ActiveRenovation and opens the player's buy mode), a household Sim. Nothing saved.
    // Counters (block 23400-23439): [23400] would (switch off: a funds readout, the World funds query or a lock test differed
    // from the fixed rule; EA's answer kept), [23401] fixed readouts (AvailableFunds differed), [23402] fixed lock tests,
    // [23403] errors. The off-path detection is the same read-only field reads as the on path. MoneyFix1214Check reads them.
    public static partial class Fixes
    {
        static int sMnyAvail;  // of v0.3.6, used only by the kept released bodies
        static int sMnyCould;  // of v0.3.6, used only by the kept released bodies
        static int sMnyErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sMnyOver = typeof(InteriorDesigner).GetField("kAllowPlayerToUseFamilyFundsToGoOverBudget", kStaticAll);
        static readonly FieldInfo sMnyBalance = typeof(InteriorDesigner.Renovation).GetField("mBalance", kInstAll);
        static readonly FieldInfo sMnyDebit = typeof(InteriorDesigner.Renovation).GetField("mDebitToFamilyFunds", kInstAll);
        static int sMnyLogFrom = -1, sMnyLogTo = -1;  // ApplyMoneyFix1214's Patch lines in the applied log
        const int kMnyWould = 23400, kMnyAvail = 23401, kMnyCould = 23402, kMnyErrors = 23403;

        // the fixed rules apply: fields found and EA's over-budget tunable on (its off branches stay EA's)
        static bool MnyReady() { return sMnyBalance != null && sMnyDebit != null && sMnyOver != null && (bool)sMnyOver.GetValue(null); }

        static int MnyAvailable(InteriorDesigner.Renovation r)
        {
            return MoneyFix1214Core.Available((int)sMnyBalance.GetValue(r), (int)sMnyDebit.GetValue(r), r.Worker.FamilyFunds);
        }

        static void ApplyMoneyFix1214()
        {
            sMnyLogFrom = AppliedLog().Count;
            Patch(typeof(InteriorDesigner.Renovation), "get_AvailableFunds", Type.EmptyTypes, typeof(MnyRenoHook), "AvailHook", "AvailOrig");
            Patch(typeof(InteriorDesigner.Renovation), "World_FamilyFundsQueryAvailableEventHandler", new Type[] { typeof(object), typeof(EventArgs) }, typeof(MnyRenoHook), "QueryHook", "QueryOrig");
            Patch(typeof(InteriorDesigner.Renovation), "CouldChangeBalance", new Type[] { typeof(int) }, typeof(MnyRenoHook), "CouldHook", "CouldOrig");
            sMnyLogTo = AppliedLog().Count;
        }

        // Hook/stub pairs only, all on Renovation (swapdelegates maps the class, docs/576 §1). OnEnterBuildBuy subscribes
        // the World callback with ldftn on the swapped method, so the subscription runs QueryHook.
        public class MnyRenoHook
        {
            public int AvailHook()
            {
                int ea = AvailOrig();
                int[] c = PatchCounters();
                try
                {
                    if (sMnyBalance == null || sMnyDebit == null || sMnyOver == null || !(bool)sMnyOver.GetValue(null)) return ea;  // fields found, EA's tunable on
                    int fix = MnyAvailable((InteriorDesigner.Renovation)(object)this);
                    if (fix == ea) return ea;
                    if (!ShortcutOn("designerfunds")) { c[kMnyWould]++; return ea; }  // switch off: EA's double-counted readout kept
                    c[kMnyAvail]++;
                    return fix;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMnyErrors]++; return ea; }
            }

            // AvailHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public int AvailHook_v036()
            {
                int ea = AvailOrig();
                try
                {
                    if (!ShortcutOn("designerfunds") || sMnyBalance == null || sMnyDebit == null || sMnyOver == null || !(bool)sMnyOver.GetValue(null)) return ea;
                    int fix = MoneyFix1214Core.Available((int)sMnyBalance.GetValue(this), (int)sMnyDebit.GetValue(this), ((InteriorDesigner.Renovation)(object)this).Worker.FamilyFunds);
                    if (fix != ea) sMnyAvail++;
                    return fix;
                }
                catch (Exception) { sMnyErrors++; return ea; }
            }
            public int AvailOrig() { return 0; } // receives Renovation.get_AvailableFunds's original header

            // EA's handler body is AvailableFunds' (both decompiles), so the fixed getter answers.
            public int QueryHook(object sender, EventArgs eventArgs)
            {
                if (ShortcutOn("designerfunds")) return ((InteriorDesigner.Renovation)(object)this).AvailableFunds;
                int ea = QueryOrig(sender, eventArgs);
                int[] c = PatchCounters();
                try { if (MnyReady() && MnyAvailable((InteriorDesigner.Renovation)(object)this) != ea) c[kMnyWould]++; }  // switch off: EA's answer kept
                catch (ResetException) { throw; }
                catch (Exception) { c[kMnyErrors]++; }
                return ea;
            }

            // QueryHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public int QueryHook_v036(object sender, EventArgs eventArgs)
            {
                if (!ShortcutOn("designerfunds")) return QueryOrig(sender, eventArgs);
                return ((InteriorDesigner.Renovation)(object)this).AvailableFunds;
            }
            public int QueryOrig(object sender, EventArgs eventArgs) { return 0; } // receives Renovation.World_FamilyFundsQueryAvailableEventHandler's original header

            public bool CouldHook(int delta)
            {
                bool ea = CouldOrig(delta);
                int[] c = PatchCounters();
                try
                {
                    if (sMnyBalance == null || sMnyDebit == null || sMnyOver == null || !(bool)sMnyOver.GetValue(null)) return ea;  // fields found, EA's tunable on
                    bool fix = MoneyFix1214Core.CouldChange((int)sMnyBalance.GetValue(this), (int)sMnyDebit.GetValue(this), ((InteriorDesigner.Renovation)(object)this).Worker.FamilyFunds, delta);
                    if (fix == ea) return ea;
                    if (!ShortcutOn("designerfunds")) { c[kMnyWould]++; return ea; }  // switch off: EA's lock test kept
                    c[kMnyCould]++;
                    return fix;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMnyErrors]++; return ea; }
            }

            // CouldHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool CouldHook_v036(int delta)
            {
                bool ea = CouldOrig(delta);
                try
                {
                    if (!ShortcutOn("designerfunds") || sMnyBalance == null || sMnyDebit == null || sMnyOver == null || !(bool)sMnyOver.GetValue(null)) return ea;
                    bool fix = MoneyFix1214Core.CouldChange((int)sMnyBalance.GetValue(this), (int)sMnyDebit.GetValue(this), ((InteriorDesigner.Renovation)(object)this).Worker.FamilyFunds, delta);
                    if (fix != ea) sMnyCould++;
                    return fix;
                }
                catch (Exception) { sMnyErrors++; return ea; }
            }
            public bool CouldOrig(int delta) { return false; } // receives Renovation.CouldChangeBalance's original header
        }

        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string MnyMissed()
        {
            if (sMnyLogFrom < 0 || sMnyLogTo < sMnyLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sMnyLogFrom; i < sMnyLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), the refused ones (missed=), how often this session a money
        // readout (available=) or a family-inventory lock test (could=) differed from EA's, EA's tunable, handles not found.
        // 'result': one line "designerfunds result (switch on|off): would 23400=, fixed 23401=, fixed lock 23402=, errors 23403="
        // (also to ts3native.log for the queue's logRequire)
        public static string MoneyFix1214Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "designerfunds result (switch " + (ShortcutOn("designerfunds") ? "on" : "off") + "): would " + kMnyWould + "=" + c[kMnyWould]
                    + ", fixed " + kMnyAvail + "=" + c[kMnyAvail] + ", fixed lock " + kMnyCould + "=" + c[kMnyCould] + ", errors " + kMnyErrors + "=" + c[kMnyErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "moneyfix1214 <status|result>";
            string missing = (sMnyOver == null ? " InteriorDesigner.kAllowPlayerToUseFamilyFundsToGoOverBudget" : "") + (sMnyBalance == null ? " Renovation.mBalance" : "")
                + (sMnyDebit == null ? " Renovation.mDebitToFamilyFunds" : "");
            return "moneyfix1214: status hooks=" + EpSwapCount(typeof(MnyRenoHook)) + "/3 missed=" + MnyMissed() + " available=" + c[kMnyAvail] + " could=" + c[kMnyCould]
                + " would=" + c[kMnyWould] + " errors=" + c[kMnyErrors] + " overbudget-tunable=" + (sMnyOver == null ? "?" : ((bool)sMnyOver.GetValue(null) ? "1" : "0"))
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim()) + " switches=" + (ShortcutOn("designerfunds") ? "1" : "0");
        }
    }
}
