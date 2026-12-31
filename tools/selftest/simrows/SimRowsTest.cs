// Offline check of SimRowsCore against a fake of the native row lines (simrows.cpp has its own test).
using System;
using System.Collections.Generic;
using Ts3Fixes;

static class SimRowsTest
{
    static readonly Dictionary<string, ulong[]> sStore = new Dictionary<string, ulong[]>();  // "owner key" -> key, n, values
    static readonly List<string> sLines = new List<string>();
    static ulong[] sSel;
    static bool sAnswer, sNoSend;  // a line that does not go out leaves the last answer
    static int sBitsLeft = -1;  // the channel stops after this many asks

    static bool Send(string s)
    {
        if (sNoSend) return false;
        sLines.Add(s);
        sAnswer = false; sSel = null;
        string[] p = s.Split(' ');
        if (p[0] == "rowload" || p[0] == "rowsave") sAnswer = true;
        else if (p[0] == "rowat")
        {
            int i = int.Parse(p[2]);
            foreach (KeyValuePair<string, ulong[]> kv in sStore)
                if (kv.Key.StartsWith(p[1] + " ") && i-- == 0) { sSel = kv.Value; sAnswer = true; break; }
        }
        else
        {
            string id = p[1] + " " + p[2];
            if (p[0] == "rowput")
            {
                ulong[] r = new ulong[p.Length - 1];
                r[0] = ulong.Parse(p[2]); r[1] = (ulong)(p.Length - 3);
                for (int i = 3; i < p.Length; i++) r[i - 1] = ulong.Parse(p[i]);
                sStore[id] = r; sAnswer = true;
            }
            else if (p[0] == "rowdel") { sStore.Remove(id); sAnswer = true; }
            else sAnswer = sStore.TryGetValue(id, out sSel);
        }
        return true;
    }

    static bool Ask(uint v)
    {
        if (sBitsLeft == 0) return false;
        if (sBitsLeft > 0) sBitsLeft--;
        if (v == 0) return sAnswer;
        int field = (int)(v - 1) / 64, bit = (int)(v - 1) % 64;
        return sSel != null && field < sSel.Length && (sSel[field] >> bit & 1) != 0;
    }

    static int sBad;
    static void Is(bool ok, string what) { if (!ok) { sBad++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        SimRowsCore c = new SimRowsCore(Send, Ask);
        ulong[] v;
        Is(!c.Ready && !c.Put("butler", 1, null) && !c.Remove("butler", 1) && !c.Save() && c.Keys("butler") == null, "nothing works before the load");
        Is(c.Get("butler", 1, out v) == RowState.NotReady && v == null && sLines.Count == 0, "not ready is not missing");
        c.Opened(true, "a b.world");
        Is(!c.Ready && sLines.Count == 0, "no rowload before the load kind is known");
        c.Noted(false, false);
        Is(c.Ready && sLines[0] == "rowload 0 a b.world", "rowload of a load");
        c.Opened(true, "a b.world");
        Is(sLines.Count == 1, "one rowload per world");
        c.Quit();
        Is(!c.Ready, "quit");
        sLines.Clear(); c.Noted(true, false); c.Opened(true, "w");
        Is(sLines.Count == 1 && sLines[0] == "rowload 1 w", "travel, the flags first");
        c.Quit(); sLines.Clear(); c.Noted(true, true); c.Opened(true, "w");
        Is(sLines[0] == "rowload 0 w", "a town move is a load");
        c.Quit(); sLines.Clear(); c.Opened(false, "w"); c.Noted(false, false);
        Is(!c.Ready && sLines.Count == 0, "no store, not ready");
        c.Quit(); sNoSend = true; c.Opened(true, "w"); c.Noted(false, false); sNoSend = false;
        Is(!c.Ready, "a rowload that did not go out");
        c.Quit(); c.Opened(true, "w"); c.Noted(false, false);

        ulong big = ulong.MaxValue - 1;
        Is(c.Put("butler", big, new ulong[] { 0, ulong.MaxValue, 5 }), "put");
        Is(c.Get("butler", big, out v) == RowState.Ok && v.Length == 3 && v[0] == 0 && v[1] == ulong.MaxValue && v[2] == 5, "read back");
        Is(c.Put("mummy", 7, null) && c.Get("mummy", 7, out v) == RowState.Ok && v.Length == 0, "a row without values");
        Is(c.Get("butler", 7, out v) == RowState.Missing && v == null, "missing");
        Is(c.Keys("butler").Count == 1 && c.Keys("butler")[0] == big && c.Keys("none").Count == 0, "keys");
        Is(c.Put("butler", 2, new ulong[8]) && !c.Put("butler", 3, new ulong[9]), "value limit");
        Is(SimRowsCore.OwnerOk("a-9") && SimRowsCore.OwnerOk("abcdefghijklmno") && !SimRowsCore.OwnerOk("abcdefghijklmnop")
            && !SimRowsCore.OwnerOk("") && !SimRowsCore.OwnerOk(null) && !SimRowsCore.OwnerOk("a b") && !SimRowsCore.OwnerOk("A"), "owner names");
        int sent = sLines.Count;
        Is(!c.Put("a b", 1, null) && !c.Remove("a b", 1) && c.Get("a b", 1, out v) != RowState.Ok && c.Keys("a b") == null && sLines.Count == sent, "a bad owner sends nothing");

        sStore["butler 9"] = new ulong[] { 8, 0 };
        Is(c.Get("butler", 9, out v) == RowState.Damaged && v == null, "another key's row");
        sStore["butler 9"] = new ulong[] { 9, 9 };
        Is(c.Get("butler", 9, out v) == RowState.Damaged && v == null, "too many values");
        sBitsLeft = 1 + 128;
        Is(c.Get("butler", big, out v) == RowState.Damaged && v == null, "the channel stops in the middle");
        sBitsLeft = -1;
        Is(c.Remove("butler", big) && c.Get("butler", big, out v) == RowState.Missing, "delete");
        Is(c.Save() && sLines[sLines.Count - 1] == "rowsave", "save");
        sNoSend = true;
        Is(c.Get("mummy", 7, out v) == RowState.NotReady && c.Keys("mummy") == null && !c.Put("mummy", 7, null) && !c.Remove("mummy", 7) && !c.Save(), "a line that does not go out");

        Console.WriteLine("simrows: " + sBad + " FAIL");
        return sBad == 0 ? 0 : 1;
    }
}
