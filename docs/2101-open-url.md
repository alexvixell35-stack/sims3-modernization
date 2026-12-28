# 2101. Web pages open in the player's browser (`[OpenUrl]`)

2026-12-27. EA-006 of the list in issue #2099. Native fix, default on. Steam 1.67.2; the other builds have no address yet and log SKIP.

## What goes wrong

`0x747060` opens a web page outside the game. The "The Sims 4" button of the main menu uses it, and links of the store pages in the
game that open a new window (`0x9E74A0`). [verified, capstone; the callers in the scripts: `MainMenu` -> `InGameBrowser.ShowBuySims4Page`]

The function has two ways. The first is `ShellExecuteW`, and it is taken only when a flag of the application object
(`[0x11CDD10] + 0x2A8`) is set. Everybody else gets the second:

1. `0x745C80` reads `HKEY_CLASSES_ROOT\htmlfile\shell\open\command`. That is the entry of Internet Explorer, whatever browser the
   player uses. On Windows 11 it is `"C:\Program Files\Internet Explorer\iexplore.exe" %1`.
2. The address is put behind it. The `%1` stays in the command line.
3. `CreateProcessW` starts it and hands down the handles of the game. Then the function waits up to 5000 ms for the new program, on the
   thread that called it.
4. It answers true, also when the program did not start.

When the registry has no such entry, step 1 returns null and `0x40B700` reads through it: the game crashes.

## The fix

A hook on the entry of `0x747060`:

- An address that begins with `http://` or `https://` goes to `ShellExecuteW`, as in EA's own first way. Windows opens it in the default
  browser. The answer is true when Windows accepted it.
- Any other address keeps EA's way. `ShellExecuteW` would run a program or open a file on a share, and the address can come from a web
  page. Without the registry entry the answer is false, and nothing is read through null.

One line per call in ts3native.log, without the address: `open url: web page to the default browser, opened`.

The installer checks the first 5 bytes of `0x747060` and the first 10 of `0x745C80`. No other hook of ours is there, and Apex Radiance has
none. Nothing is saved.

## Test

`TestOpenUrl` in the native selftest: which way each kind of address goes, with and without the registry entry, and what comes back.

In the game (Bridgeport, 2026-12-28, a local build that records the calls to `CreateProcessW` and `ShellExecuteW` instead of making them):

| registry entry | address | EA's code | with the fix |
|---|---|---|---|
| there | `http://www.thesims3.com/` | starts `"C:\Program Files\Internet Explorer\iexplore.exe" %1 http://www.thesims3.com/`, hands down the handles of the game | `ShellExecuteW open http://www.thesims3.com/` |
| there | `C:\nothing.exe` | the same with that address | as EA |
| missing | `http://www.thesims3.com/` | **crash, C0000005** | `ShellExecuteW open http://www.thesims3.com/` |
| missing | `C:\nothing.exe` | crash (same read) | answers false, nothing started |

Not tested: a click in the main menu that really opens a browser.
