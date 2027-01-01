# Prints the lock flag of this Windows session: 0 = locked, 1 = unlocked, anything else = not known.
# A .ps1, because only the Windows API knows it: WTSQuerySessionInformation, class 25 (WTSSessionInfoEx), SessionFlags.
Add-Type -Namespace AutoClear -Name Wts -MemberDefinition @'
[DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
public static extern bool Query(IntPtr server, int session, int infoClass, out IntPtr buffer, out int size);
[DllImport("wtsapi32.dll")] public static extern void WTSFreeMemory(IntPtr buffer);
'@
$buffer = [IntPtr]::Zero; $size = 0
if (-not [AutoClear.Wts]::Query([IntPtr]::Zero, -1, 25, [ref]$buffer, [ref]$size) -or $size -lt 20) { 'unknown'; exit 1 }
$level = [Runtime.InteropServices.Marshal]::ReadInt32($buffer, 0)
$flags = [Runtime.InteropServices.Marshal]::ReadInt32($buffer, 16) # Level, padding, SessionId, SessionState, SessionFlags
[AutoClear.Wts]::WTSFreeMemory($buffer)
if ($level -eq 1) { $flags } else { 'unknown' }
