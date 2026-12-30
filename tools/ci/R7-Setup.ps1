<#
CI build machine setup (sims-3-modernization, docs/1022 section 11; one run per laptop that builds branches and serves game test requests).
Windows-only on purpose (.ps1, not node): local users, NTFS ACLs, scheduled tasks, Windows Sandbox feature and DPAPI.

  R7-Setup.cmd                  phase 1 (elevated): Sandbox feature, user ts3ci, folders and rights; phase 2 after reboot
  R7-Setup.ps1 -DryRun          prints what it would do, changes nothing (works non-elevated)
  R7-Setup.cmd -Phase2          re-run the checks and Q1-Q3 probes (runs by itself once after the reboot)
  R7-Setup.cmd -Probe          Q1/Q1b/Q2 Sandbox probes again WITHOUT UAC (after one elevated -Phase2 run)
  R7-Setup.cmd -InstallPoller   token (you type it) + tasks ts3-ci-poller (ts3ci) and ts3-ci-launcher (you, at logon)

Every step checks state first and skips if done. Log: C:\ProgramData\ts3ci\setup.log (never secrets).
The ts3ci password is random, in memory only; kept DPAPI-protected (this admin user) in
C:\ProgramData\ts3ci\ts3ci.pw, readable by Administrators and SYSTEM only. Never printed.
#>
[CmdletBinding()]
param([switch]$DryRun, [switch]$Phase2, [switch]$InstallPoller, [switch]$SelfCheck, [switch]$Probe,
  [string]$HostName = $env:TS3_CI_HOST,                         # this laptop's CI name: a-z, 0-9, - (config.json "host"), e.g. laptop2
  [string[]]$Prefixes = @(($env:TS3_CI_PREFIXES -split ',') | Where-Object { $_ }),   # branch prefixes it serves, e.g. 'duet/**' (config.json "prefixes")
  [string]$Repo = $env:TS3_REPO,                                 # main checkout; default <profile>\IdeaProjects\sims-3-modernization
  [string]$Branch = $(if ($env:TS3_CI_BRANCH) { $env:TS3_CI_BRANCH } else { 'ci/r7-poller-fixes-1216' }),   # branch whose tools\ is checked by preflight
  [string]$EaRefDir = $env:TS3_EA_REF_DIR)                       # EA 1.69 reference assemblies, optional
$ErrorActionPreference = 'Stop'
$ProbeOnly = [bool]$Probe   # never test $Probe later: PowerShell names are case-insensitive and Phase 2 has a local $probe path

$User    = 'ts3ci'
if (-not $Repo) { $Repo = Join-Path $env:USERPROFILE 'IdeaProjects\sims-3-modernization' }
$CiRoot   = 'C:\ts3ci'
$Data     = 'C:\ProgramData\ts3ci'
$PwFile   = Join-Path $Data 'ts3ci.pw'
$Result   = Join-Path $Data 'phase2-result.txt'
$DiagFile = Join-Path $Data 'phase2-diag.txt'
$Feature  = 'Containers-DisposableClientVM'
$P2Task   = 'ts3ci-setup-phase2'
$Me       = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$Admins   = '*S-1-5-32-544'; $System = '*S-1-5-18'
$Shell    = if (Get-Command pwsh -ErrorAction SilentlyContinue) { (Get-Command pwsh).Source } else { (Get-Command powershell).Source }
$Elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $Elevated -and -not $DryRun -and -not $SelfCheck -and -not $ProbeOnly) { Write-Host 'Run this through R7-Setup.cmd (it asks for admin), or add -DryRun.' -ForegroundColor Red; Read-Host 'Enter to close'; exit 1 }

$ProbeDir = Join-Path $Data 'probe'
if ($ProbeOnly) { $Phase2 = $true; $Result = Join-Path $ProbeDir 'probe-result.txt'; $DiagFile = Join-Path $ProbeDir 'probe-diag.txt' }   # unelevated: $Data is read-only for you, probe\ is yours
$log = if ($ProbeOnly) { Join-Path $ProbeDir 'probe.log' } elseif ($SelfCheck) { Join-Path $env:TEMP 'r7-selfcheck.log' } elseif ($DryRun) { Join-Path $env:TEMP 'r7-setup-dryrun.log' } else { if (-not (Test-Path $Data)) { New-Item -ItemType Directory $Data | Out-Null }; Join-Path $Data 'setup.log' }
Start-Transcript -Path $log -Append | Out-Null
Write-Host "=== R7 setup $(Get-Date -Format s) dryRun=$DryRun phase2=$Phase2 probe=$ProbeOnly installPoller=$InstallPoller elevated=$Elevated"

function Invoke-R7Step([string]$Name, [scriptblock]$Done, [scriptblock]$Do) {
  $ok = try { [bool](& $Done) } catch { $false }
  if ($ok) { Write-Host "SKIP (done) $Name" -ForegroundColor DarkGray; return }
  if ($DryRun) { Write-Host "WOULD      $Name" -ForegroundColor Cyan; return }
  & $Do; Write-Host "DONE       $Name" -ForegroundColor Green
}
function Test-R7Ace([string]$Path, [string]$Who, [string]$Right) {
  if (-not (Test-Path $Path)) { return $false }
  @((Get-Acl $Path).Access | Where-Object { $_.IdentityReference -like "*\$Who" -and $_.FileSystemRights -match $Right -and $_.AccessControlType -eq 'Allow' }).Count -gt 0
}
function Set-R7Acl { & icacls.exe @args | Out-Null; if ($LASTEXITCODE) { throw "icacls $($args -join ' ') failed ($LASTEXITCODE)" } }
function Test-R7User { try { [ADSI]::Exists("WinNT://$env:COMPUTERNAME/$User,user") } catch { $false } }
function Get-R7Password { ConvertTo-SecureString (Get-Content $PwFile -Raw).Trim() }        # DPAPI, this admin user only
function ConvertTo-R7Plain([securestring]$s) { [Net.NetworkCredential]::new('', $s).Password }
function New-R7Password {
  # 28 random chars plus one of each class (complexity policy); built straight into a SecureString
  $sets = 'ABCDEFGHJKLMNPQRSTUVWXYZ', 'abcdefghijkmnopqrstuvwxyz', '23456789', '!#%+-=?@^_~'
  $all = -join $sets; $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $b = [byte[]]::new(32); $rng.GetBytes($b)
  $s = [securestring]::new()
  for ($i = 0; $i -lt 28; $i++) { $s.AppendChar($all[$b[$i] % $all.Length]) }
  for ($i = 0; $i -lt 4; $i++) { $s.AppendChar($sets[$i][$b[28 + $i] % $sets[$i].Length]) }
  $s.MakeReadOnly(); $s
}
function Get-R7Busy {
  $r = @()
  if (Get-Process TS3W -ErrorAction SilentlyContinue) { $r += 'TS3W.exe running' }
  $r += @(Get-CimInstance Win32_Process -Filter "Name='node.exe'" | Where-Object { $_.CommandLine -match '(queue|chain|apex-run)\.ts' } |
          ForEach-Object { "node $([regex]::Match($_.CommandLine, '[\w-]+\.ts').Value) (pid $($_.ProcessId))" })
  $r
}
function Invoke-R7Timed([string]$Exe, [string]$ArgLine, [int]$Sec, [string]$Out, [string]$Dir = $Data) {
  $p = Start-Process $Exe -ArgumentList $ArgLine -WorkingDirectory $Dir -PassThru -NoNewWindow -RedirectStandardOutput $Out -RedirectStandardError "$Out.err"
  $null = $p.Handle
  $sw = [Diagnostics.Stopwatch]::StartNew(); $nm = Split-Path $Exe -Leaf
  while (-not $p.WaitForExit([Math]::Max(1, [Math]::Min(15000, ($Sec - [int]$sw.Elapsed.TotalSeconds) * 1000)))) {
    Write-Host ("[{0}] {1} running: {2}/{3} s, output bytes: {4}" -f (Get-Date -f T), $nm, [int]$sw.Elapsed.TotalSeconds, $Sec, $(if (Test-Path $Out) { (Get-Item $Out).Length } else { 0 }))
    if ($sw.Elapsed.TotalSeconds -ge $Sec) { break }
  }
  if (-not $p.HasExited) { & taskkill /T /F /PID $p.Id 2>&1 | Out-Null; return "TIMEOUT after $Sec s" }
  "exit $($p.ExitCode)"
}
function Get-R7Tail([string]$f, [int]$n = 4) { if (Test-Path $f) { (Get-Content $f -Tail $n | ForEach-Object { $_.Substring(0, [Math]::Min(200, $_.Length)) }) -join ' | ' } }

function Test-R7RebootPending {
  # R7_SIM_PENDING=0/1 forces the branch, -DryRun only (self-check walks both)
  if ($DryRun -and $env:R7_SIM_PENDING -in '0', '1') { return $env:R7_SIM_PENDING -eq '1' }
  if ($script:Restart) { return $true }
  $st = try { (Get-WindowsOptionalFeature -Online -FeatureName $Feature).State } catch { $null }
  if ($st -eq 'EnablePending') { return $true }
  if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') { return $true }
  # the feature reads 'Enabled' before the reboot while WindowsSandbox.exe is not there yet (2026-12-16 rerun ran phase 2 too early)
  -not (Test-Path "$env:windir\System32\WindowsSandbox.exe")
}

# ---------------------------------------------------------------- phase 1
function Invoke-R7Phase1 {
  Invoke-R7Step "Windows feature $Feature" { (Get-WindowsOptionalFeature -Online -FeatureName $Feature).State -in 'Enabled', 'EnablePending' } {
    $script:Restart = (Enable-WindowsOptionalFeature -Online -FeatureName $Feature -All -NoRestart -WarningAction SilentlyContinue).RestartNeeded
  }
  Invoke-R7Step "folder $Data (Administrators/SYSTEM full, you read)" { (Test-R7Ace $Data $env:USERNAME 'Read') -and -not (Test-R7Ace $Data 'Users' 'Read') } {
    New-Item -ItemType Directory -Force $Data | Out-Null
    Set-R7Acl $Data /inheritance:r /grant:r "${Admins}:(OI)(CI)F" "${System}:(OI)(CI)F" "${Me}:(OI)(CI)RX"
  }
  Invoke-R7Step "local standard user $User (random password, never shown)" { (Test-R7User) -and (Test-Path $PwFile) } {
    $pw = New-R7Password; $plain = ConvertTo-R7Plain $pw
    if (Test-R7User) { ([ADSI]"WinNT://$env:COMPUTERNAME/$User,user").SetPassword($plain) }   # password file lost: reset
    else {
      $u = ([ADSI]"WinNT://$env:COMPUTERNAME").Create('User', $User)
      $u.SetPassword($plain); $u.Put('Description', 'R7 build poller (sims-3-modernization)'); $u.SetInfo()
      $u.Put('UserFlags', [int]$u.UserFlags.Value -bor 0x10000 -bor 0x40); $u.SetInfo()        # password never expires, cannot change
      $users = (New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-545').Translate([Security.Principal.NTAccount]).Value.Split('\')[1]
      $g = [ADSI]"WinNT://$env:COMPUTERNAME/$users,group"; if (-not $g.IsMember("WinNT://$env:COMPUTERNAME/$User")) { $g.Add("WinNT://$env:COMPUTERNAME/$User") }
    }
    $plain = $null
    Set-Content -Path $PwFile -Value (ConvertFrom-SecureString $pw) -NoNewline
    Set-R7Acl $PwFile /inheritance:r /grant:r "${Admins}:F" "${System}:F"
  }
  Invoke-R7Step "$User is not an Administrator" {
    $adm = (New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544').Translate([Security.Principal.NTAccount]).Value.Split('\')[1]
    -not ([ADSI]"WinNT://$env:COMPUTERNAME/$adm,group").IsMember("WinNT://$env:COMPUTERNAME/$User")
  } { throw "$User is in Administrators: remove it by hand (net localgroup), then re-run" }
  Invoke-R7Step "$User has SeBatchLogonRight (Log on as a batch job, for the poller task)" { (Test-R7BatchRight) -like 'yes*' } { Grant-R7BatchRight }

  # C:\ts3ci: C:\ gives Authenticated Users Modify by inheritance, so cut inheritance first; ts3ci gets read+execute
  Invoke-R7Step "folder $CiRoot (ts3ci read-only; home, tools inherit)" { (Test-R7Ace $CiRoot $User 'ReadAndExecute') -and -not (Test-R7Ace $CiRoot 'Authenticated Users' 'Modify') } {
    New-Item -ItemType Directory -Force $CiRoot | Out-Null
    Set-R7Acl $CiRoot /inheritance:r /grant:r "${Admins}:(OI)(CI)F" "${System}:(OI)(CI)F" "${Me}:(OI)(CI)F" "${User}:(OI)(CI)RX"
  }
  foreach ($d in 'home', 'tools') { $p = Join-Path $CiRoot $d; Invoke-R7Step "folder $p" { Test-Path $p } { New-Item -ItemType Directory $p | Out-Null } }
  $rea = Join-Path $CiRoot 'rea'
  Invoke-R7Step "folder $rea (ts3ci modify: Ghidra project lock)" { Test-R7Ace $rea $User 'Modify' } { New-Item -ItemType Directory -Force $rea | Out-Null; Set-R7Acl $rea /grant "${User}:(OI)(CI)M" }
  $sec = Join-Path $CiRoot 'secret'
  Invoke-R7Step "folder $sec (only ts3ci read and you)" { (Test-R7Ace $sec $User 'Read') -and -not (Test-R7Ace $sec 'Administrators' 'Read') } {
    New-Item -ItemType Directory -Force $sec | Out-Null
    Set-R7Acl $sec /inheritance:r /grant:r "${User}:(OI)(CI)R" "${Me}:(OI)(CI)F"
  }
  $out = Join-Path $Repo 'probe-out\ci'
  Invoke-R7Step "folder $out (the only place the poller writes)" { Test-R7Ace $out $User 'Modify' } { New-Item -ItemType Directory -Force $out | Out-Null; Set-R7Acl $out /grant "${User}:(OI)(CI)M" }
  $ro = @('probe-out\queue', 'probe-out\apex', 'probe-out\selftest', 'game-copy\assemblies' | ForEach-Object { Join-Path $Repo $_ }) + @($EaRefDir | Where-Object { $_ })
  foreach ($p in $ro) {
    if (-not (Test-Path $p)) { Write-Host "WARN       $p missing: no rights set (re-run when it exists)" -ForegroundColor Yellow; continue }
    $i = Get-Item $p; if ($i.LinkType -eq 'Junction') { $p = [string]$i.Target }              # rights belong on the target
    Invoke-R7Step "read-only for $User on $p" { Test-R7Ace $p $User 'ReadAndExecute' } { Set-R7Acl $p /grant "${User}:(OI)(CI)RX" }
  }

  if (-not (Test-R7RebootPending)) { Write-Host 'No reboot needed: phase 2 now.'; Invoke-R7Phase2; return }
  Invoke-R7Step "one-shot logon task $P2Task (phase 2 after the reboot, deletes itself)" { Get-ScheduledTask $P2Task -ErrorAction SilentlyContinue } {
    $a = New-ScheduledTaskAction -Execute $Shell -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Phase2"
    $t = New-ScheduledTaskTrigger -AtLogOn -User $Me
    $pr = New-ScheduledTaskPrincipal -UserId $Me -LogonType Interactive -RunLevel Highest
    Register-ScheduledTask -TaskName $P2Task -Action $a -Trigger $t -Principal $pr -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries) | Out-Null
  }
  Write-Host "`nA reboot is needed to finish the Windows Sandbox feature. Phase 2 then runs by itself at your next logon." -ForegroundColor Yellow
  $b = Get-R7Busy
  if ($b) { Write-Host "WARNING: game test work is running now: $($b -join '; '). A reboot kills it." -ForegroundColor Red }
  if ($DryRun) { Write-Host 'WOULD      ask "Reboot now? (Y/N)" (default N)' -ForegroundColor Cyan; return }
  if ((Read-Host 'Reboot now? (Y/N) [N]') -match '^[Yy]$') { & shutdown /r /t 30 /c 'R7 setup: reboot for Windows Sandbox (shutdown /a cancels)'; Write-Host 'Rebooting in 30 s (shutdown /a cancels).' }
  else { Write-Host 'Not rebooting. Reboot when no game job runs; phase 2 runs at the next logon.' }
}

# ---------------------------------------------------------------- phase 2
# Pure fast-fail decision for a Sandbox wait: returns a reason + next fix, or $null to keep waiting.
function Get-R7SbDecision([double]$Elapsed, [bool]$IsTask, [string]$TaskState, [int]$TaskResult, [datetime]$LastRun, [string]$Fail4625, [bool]$HasResult, [bool]$SbRunning) {
  if ($HasResult) { return $null }
  if ($Fail4625) { return "logon of $User refused ($Fail4625). Fix: grant SeBatchLogonRight to $User (task) or log on interactively" }
  if ($IsTask) {
    if ($Elapsed -gt 20 -and $LastRun.Year -lt 2000 -and $TaskResult -eq 0x41303) { return "task never started (0x41303, no run time). Fix: grant SeBatchLogonRight to $User, check task principal and logon type" }
    if ($TaskState -ne 'Running' -and $TaskResult -ne 0x41301 -and $LastRun.Year -ge 2000) { return "task ended (result 0x$('{0:X}' -f $TaskResult)) without a Sandbox result. Fix: read probe\wsb-$User.log; WindowsSandboxServer needs an interactive logon (batch logon crashes it, Application event 1026)" }
  } elseif ($Elapsed -gt 20 -and -not $SbRunning) { return 'Sandbox process gone or never started, no result file. Fix: check the .wsb config and Hyper-V Compute events in phase2-diag.txt' }
  $null
}
function Get-R7Fail4625([datetime]$Since) {
  try {
    $e = Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 4625; StartTime = $Since } -MaxEvents 50 -ErrorAction Stop | Where-Object { $_.Properties[5].Value -eq $User } | Select-Object -First 1
    if ($e) { return ('status=0x{0:X} sub=0x{1:X} logonType={2}' -f [int]$e.Properties[7].Value, [int]$e.Properties[9].Value, $e.Properties[10].Value) }
  } catch { }
  $null
}
# 'yes (via X)', 'no' or 'unknown'
function Test-R7BatchRight {
  try { $sid = Get-R7Lsa; if ([R7Lsa]::List($sid) -contains 'SeBatchLogonRight') { return 'yes (direct, LSA)' } } catch { }
  $tmp = Join-Path $env:TEMP "r7-ur-$PID.inf"
  try {
    & secedit.exe /export /cfg $tmp /areas USER_RIGHTS 2>&1 | Out-Null
    $line = (Get-Content $tmp -ErrorAction Stop | Where-Object { $_ -match '^SeBatchLogonRight' } | Select-Object -First 1)
    if (-not $line) { return 'unknown' }
    $have = ($line -split '=', 2)[1] -split ',' | ForEach-Object { $_.Trim().TrimStart('*') }
    $mine = @{}
    $mine[([Security.Principal.NTAccount]"$env:COMPUTERNAME\$User").Translate([Security.Principal.SecurityIdentifier]).Value] = $User
    foreach ($g in @(([ADSI]"WinNT://$env:COMPUTERNAME/$User,user").Groups())) {
      $gn = $g.GetType().InvokeMember('Name', 'GetProperty', $null, $g, $null)
      try { $mine[([Security.Principal.NTAccount]"$env:COMPUTERNAME\$gn").Translate([Security.Principal.SecurityIdentifier]).Value] = $gn } catch { }
    }
    $mine['S-1-1-0'] = 'Everyone'; $mine['S-1-5-11'] = 'Authenticated Users'
    foreach ($h in $have) { if ($mine.ContainsKey($h)) { return "yes (via $($mine[$h]))" } }
    'no'
  } catch { 'unknown' }
  finally { Remove-Item $tmp -ErrorAction SilentlyContinue }
}
# LSA API: add / list rights of one account (admin only). secedit /configure reported success on 12-16 but the export still showed no ts3ci.
function Get-R7Lsa {
  if (-not ('R7Lsa' -as [type])) {
    Add-Type @'
using System; using System.ComponentModel; using System.Runtime.InteropServices;
public static class R7Lsa {
  [StructLayout(LayoutKind.Sequential)] struct US { public ushort Length, MaximumLength; public IntPtr Buffer; }
  [StructLayout(LayoutKind.Sequential)] struct OA { public int Length; public IntPtr a, b; public int c; public IntPtr d, e; }
  [DllImport("advapi32")] static extern uint LsaOpenPolicy(IntPtr s, ref OA oa, int access, out IntPtr h);
  [DllImport("advapi32")] static extern uint LsaAddAccountRights(IntPtr h, byte[] sid, US[] r, int n);
  [DllImport("advapi32")] static extern uint LsaEnumerateAccountRights(IntPtr h, byte[] sid, out IntPtr r, out int n);
  [DllImport("advapi32")] static extern uint LsaClose(IntPtr h);
  [DllImport("advapi32")] static extern uint LsaFreeMemory(IntPtr p);
  [DllImport("advapi32")] static extern int LsaNtStatusToWinError(uint s);
  static IntPtr Open() { var oa = new OA(); oa.Length = Marshal.SizeOf(oa); IntPtr h; uint st = LsaOpenPolicy(IntPtr.Zero, ref oa, 0x810, out h); if (st != 0) throw new Win32Exception(LsaNtStatusToWinError(st)); return h; }
  public static void Add(byte[] sid, string right) {
    IntPtr h = Open();
    try { var u = new US(); u.Buffer = Marshal.StringToHGlobalUni(right); u.Length = (ushort)(right.Length * 2); u.MaximumLength = (ushort)(u.Length + 2);
      uint st = LsaAddAccountRights(h, sid, new[] { u }, 1); Marshal.FreeHGlobal(u.Buffer); if (st != 0) throw new Win32Exception(LsaNtStatusToWinError(st)); }
    finally { LsaClose(h); }
  }
  public static string[] List(byte[] sid) {
    IntPtr h = Open();
    try { IntPtr r; int n; uint st = LsaEnumerateAccountRights(h, sid, out r, out n);
      if (st == 0xC0000034) return new string[0]; if (st != 0) throw new Win32Exception(LsaNtStatusToWinError(st));
      var a = new string[n]; int sz = Marshal.SizeOf(typeof(US));
      for (int i = 0; i < n; i++) { var u = (US)Marshal.PtrToStructure(new IntPtr(r.ToInt64() + i * sz), typeof(US)); a[i] = Marshal.PtrToStringUni(u.Buffer, u.Length / 2); }
      LsaFreeMemory(r); return a; }
    finally { LsaClose(h); }
  }
}
'@
  }
  $s = ([Security.Principal.NTAccount]"$env:COMPUTERNAME\$User").Translate([Security.Principal.SecurityIdentifier]); $b = [byte[]]::new($s.BinaryLength); $s.GetBinaryForm($b, 0); $b
}
# grants "Log on as a batch job" to ts3ci (a scheduled task with a stored password needs it; 4625 0xC000015B without)
function Grant-R7BatchRight {
  $sid = Get-R7Lsa; [R7Lsa]::Add($sid, 'SeBatchLogonRight')
  Write-Host "batch right: $User rights now: $([R7Lsa]::List($sid) -join ', ')"
}
function Get-R7DiagEvents([string]$Log, [datetime]$Since, [string]$Match, [int[]]$Ids, [int]$Max = 40) {
  try {
    $h = @{ LogName = $Log; StartTime = $Since }; if ($Ids) { $h.Id = $Ids }
    $ev = @(Get-WinEvent -FilterHashtable $h -MaxEvents 400 -ErrorAction Stop | Where-Object { $_.Message -match $Match } | Select-Object -First $Max)
    if (-not $ev) { return "  (${Log}: no matching events$(try { if (-not (Get-WinEvent -ListLog $Log -ErrorAction Stop).IsEnabled) { '; LOG IS DISABLED' } } catch { }))" }
    $ev | ForEach-Object { "  $($_.TimeCreated.ToString('s')) id=$($_.Id) lvl=$($_.LevelDisplayName) $(($_.Message -split "`r?`n")[0].Substring(0, [Math]::Min(300, ($_.Message -split "`r?`n")[0].Length)))" }
  } catch { "  (${Log}: $(if ($_.Exception.Message -match 'No events') { 'no matching events' } else { 'query failed: ' + $_.Exception.Message }))" }
}
function Save-R7Diag([string]$Title, [datetime]$Since, [string]$Probe) {
  $L = [Collections.Generic.List[string]]::new()
  $L.Add("=== $Title  $(Get-Date -f s)  (events since $($Since.ToString('s')))")
  $L.Add('-- TaskScheduler/Operational, ts3ci tasks')
  $L.AddRange([string[]]@(Get-R7DiagEvents 'Microsoft-Windows-TaskScheduler/Operational' $Since 'ts3ci' $null 60))
  $L.Add('-- probe tasks')
  foreach ($t in @(try { Get-ScheduledTask -TaskName 'ts3ci-*' -ErrorAction Stop } catch { })) {
    $i = try { Get-ScheduledTaskInfo $t -ErrorAction Stop } catch { $null }
    $L.Add("  $($t.TaskName) state=$($t.State) user=$($t.Principal.UserId) logonType=$($t.Principal.LogonType) runLevel=$($t.Principal.RunLevel) lastRun=$($i.LastRunTime) lastResult=0x$('{0:X}' -f [uint32]$i.LastTaskResult)")
  }
  $L.Add('-- Security 4624/4625/4634 for ts3ci (logon type only)')
  try {
    $sec = @(Get-WinEvent -FilterHashtable @{ LogName = 'Security'; Id = 4624, 4625, 4634; StartTime = $Since } -MaxEvents 3000 -ErrorAction Stop | Where-Object {
      $p = $_.Properties; $n = switch ($_.Id) { 4624 { $p[5].Value } 4625 { $p[5].Value } 4634 { $p[1].Value } }; $n -eq $User })
    if (-not $sec) { $L.Add('  (none)') }
    foreach ($e in ($sec | Select-Object -First 30)) {
      $p = $e.Properties; $lt = switch ($e.Id) { 4624 { $p[8].Value } 4625 { $p[10].Value } 4634 { $p[4].Value } }
      $L.Add("  $($e.TimeCreated.ToString('s')) id=$($e.Id) logonType=$lt$(if ($e.Id -eq 4625) { ' status=0x{0:X} sub=0x{1:X}' -f [int]$p[7].Value, [int]$p[9].Value })")
    }
  } catch { $L.Add("  (Security query: $(if ($_.Exception.Message -match 'No events') { 'none' } else { $_.Exception.Message }))") }
  $L.Add('-- Sandbox / Hyper-V Compute / Application')
  foreach ($lg in 'Microsoft-Windows-Hyper-V-Compute-Admin', 'Microsoft-Windows-Hyper-V-Compute-Operational', 'Microsoft-Windows-Hyper-V-VMMS-Admin', 'Application') {
    $L.AddRange([string[]]@(Get-R7DiagEvents $lg $Since 'Sandbox|WindowsSandbox|vmcompute|ts3ci' $null 25))
  }
  $L.Add('-- sandbox processes seen during waits (name owner session)')
  $L.Add("  $(if ($script:SbSeen.Count) { @($script:SbSeen) -join '; ' } else { 'none' })")
  $L.Add('-- probe folder')
  foreach ($fi in @(Get-ChildItem $Probe -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 40)) {
    $L.Add("  $($fi.FullName.Substring($Probe.Length)) $($fi.Length) B $($fi.LastWriteTime.ToString('s'))")
    if ($fi.Length -lt 8192 -and $fi.Extension -in '.txt', '.log', '.cs', '.cmd') { Get-Content $fi.FullName -TotalCount 40 -ErrorAction SilentlyContinue | ForEach-Object { $L.Add("      | $($_.Substring(0, [Math]::Min(200, $_.Length)))") } }
  }
  $L.Add('')
  try { Add-Content -Path $DiagFile -Value $L } catch { Write-Host "diag write failed: $($_.Exception.Message)" }
  Write-Host "diag section '$Title' saved to $DiagFile"
}
function Invoke-R7Phase2 {
  if (-not $DryRun -and $Elevated) { Unregister-ScheduledTask $P2Task -Confirm:$false -ErrorAction SilentlyContinue }
  $res = [Collections.Generic.List[string]]::new(); $p2Start = Get-Date; $script:SbSeen = [Collections.Generic.List[string]]::new()
  if (-not $DryRun) { Remove-Item $DiagFile -ErrorAction SilentlyContinue }
  function Add-R7Result([string]$s) { $res.Add($s); Write-Host $s }
  Add-R7Result "R7 phase 2 $(Get-Date -Format s)"
  Add-R7Result "sandbox exe: $(Test-Path "$env:windir\System32\WindowsSandbox.exe")"
  Add-R7Result "wsb CLI: $(if ($c = Get-Command wsb -ErrorAction SilentlyContinue) { $c.Source } else { 'not found' })"
  Add-R7Result "feature: $(try { (Get-WindowsOptionalFeature -Online -FeatureName $Feature).State } catch { 'unknown (needs elevation)' })"
  Add-R7Result "user ${User}: $(Test-R7User); password file: $(Test-Path $PwFile)"

  $probe = Join-Path $Data 'probe'; $snap = Join-Path $Data 'ci-snap'
  # preflight from the branch (not checked out here): export tools/ into a scratch copy
  $node = (Get-Command node -ErrorAction SilentlyContinue).Source
  if (-not $node) { Add-R7Result 'preflight: node not on PATH, skipped' }
  elseif ($ProbeOnly) { Add-R7Result 'preflight: skipped (-Probe)' }
  elseif ($DryRun) { Add-R7Result "WOULD      preflight --self-check (and --config if written) from $Branch" }
  else {
    Remove-Item $snap -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $snap | Out-Null
    & git -C $Repo archive --format=zip -o "$snap\t.zip" $Branch tools 2>&1 | Out-Null
    if ($LASTEXITCODE) { Add-R7Result "preflight: git archive of $Branch failed (fetch the dev remote first)" }
    else {
      Expand-Archive "$snap\t.zip" $snap -Force
      Add-R7Result "preflight --self-check: $(Invoke-R7Timed $node 'tools\ci\preflight.ts --self-check' 120 "$snap\self.txt" $snap) :: $(Get-R7Tail "$snap\self.txt" 2)"
      $cfg = Join-Path $Repo 'probe-out\ci\config.json'
      if (Test-Path $cfg) { Add-R7Result "preflight --config: $(Invoke-R7Timed $node "tools\ci\preflight.ts --config `"$cfg`"" 180 "$snap\pre.txt" $snap) (elevated run: its 'elevated' line is expected)"; Get-Content "$snap\pre.txt" | Where-Object { $_ -match '^(FAIL|WARN)' } | Select-Object -First 30 | ForEach-Object { Add-R7Result "  $_" } }
      else { Add-R7Result "preflight --config: skipped, $cfg not written yet (agent writes it with CI_HOME)" }
    }
  }

  $b = Get-R7Busy
  if ($b) { Add-R7Result "probes Q1-Q3 skipped: game work running ($($b -join '; ')). Re-run: R7-Setup.cmd -Phase2" }
  elseif (-not (Test-Path "$env:windir\System32\WindowsSandbox.exe")) { Add-R7Result 'probes Q1/Q2 skipped: Windows Sandbox not installed (reboot pending?)' }
  elseif ($DryRun) { Add-R7Result 'WOULD      Q1 (Sandbox as ts3ci task), Q1b (as you if Q1 fails), Q2 (csc in Sandbox)' }
  else {
    if ($ProbeOnly) { Remove-Item "$probe\out", "$probe\wsb-*.log", "$probe\q1b.txt*" -Recurse -Force -ErrorAction SilentlyContinue }   # keep probe\ (its ACL), new log/result inside
    else { Remove-Item $probe -Recurse -Force -ErrorAction SilentlyContinue }
    New-Item -ItemType Directory -Force "$probe\out" | Out-Null
    # the Sandbox host side writes mapped folders with the launching user's token: both ts3ci and you need Modify
    if ($Elevated) { Set-R7Acl $probe /grant "${User}:(OI)(CI)M" "${Me}:(OI)(CI)M" }
    Set-Content "$probe\out\p.cs" 'class P { static void Main() { System.Console.WriteLine("csc ok " + (6 * 7)); } }'
    Set-Content "$probe\out\run.cmd" @(
      '@echo off', 'echo up %USERNAME% > C:\out\q.txt', 'tasklist > C:\out\procs.txt',
      'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /out:C:\out\p.exe C:\out\p.cs >> C:\out\q.txt 2>&1',
      'C:\out\p.exe >> C:\out\q.txt 2>&1', 'echo done >> C:\out\q.txt')
    # headless: wsb start (no window, no logon, so no LogonCommand) + wsb exec -r System runs run.cmd, then wsb stop
    Set-Content "$probe\q.wsb" @"
<Configuration><Networking>Disable</Networking><vGPU>Disable</vGPU><ClipboardRedirection>Disable</ClipboardRedirection>
<MappedFolders><MappedFolder><HostFolder>$probe\out</HostFolder><SandboxFolder>C:\out</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder></MappedFolders></Configuration>
"@
    $pkg = @(Get-AppxPackage -AllUsers:$Elevated -Name 'MicrosoftWindows.WindowsSandbox' -ErrorAction SilentlyContinue | Sort-Object Version)[-1]
    $pkgWsb = if ($pkg) { Join-Path $pkg.InstallLocation 'wsb.exe' } else { '' }
    Set-Content "$probe\wsb-probe.ps1" @'
param([string]$Probe, [string]$Tag, [string]$PkgWsb)
$log = Join-Path $Probe "wsb-$Tag.log"
function Add-R7Line([string]$s) { Add-Content $log "$(Get-Date -f T) $s" }
try {
  $alias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\wsb.exe'
  Add-R7Line "user=$env:USERNAME package registered for me: $(@(Get-AppxPackage MicrosoftWindows.WindowsSandbox).Count) alias: $(Test-Path $alias)"
  if (-not (Test-Path $alias)) {
    try { Add-AppxPackage -RegisterByFamilyName -MainPackage 'MicrosoftWindows.WindowsSandbox_cw5n1h2txyewy' -ErrorAction Stop; Add-R7Line 'registered the Sandbox package for me' }
    catch { Add-R7Line "register failed: $($_.Exception.Message)" }
    Add-R7Line "alias now: $(Test-Path $alias)"
  }
  $wsb = if (Test-Path $alias) { $alias } else { $PkgWsb }
  Add-R7Line "wsb: $wsb"
  $o = (& $wsb start --config (Get-Content (Join-Path $Probe 'q.wsb') -Raw) 2>&1 | Out-String).Trim(); Add-R7Line "start: $o"
  $id = [regex]::Match($o, '[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}').Value
  if ($id) {
    $o = (& $wsb exec --id $id -c 'cmd.exe /d /c C:\out\run.cmd' -r System 2>&1 | Out-String).Trim(); Add-R7Line "exec: $o"
    $o = (& $wsb stop --id $id 2>&1 | Out-String).Trim(); Add-R7Line "stop: $o"
  }
} catch { Add-R7Line "ERROR $($_.Exception.Message)" }
Add-R7Line 'end'
'@
    function Wait-R7Sandbox([string]$who, [datetime]$t0, [string]$task = '') {
      $script:SbFail = $null
      $end = (Get-Date).AddSeconds(300)
      $n = 0
      while ((Get-Date) -lt $end -and -not ((Test-Path "$probe\out\q.txt") -and (Select-String -Path "$probe\out\q.txt" -Pattern '^done' -Quiet))) {
        Start-Sleep 5
        foreach ($sp in @(try { Get-CimInstance Win32_Process -Filter "Name like 'WindowsSandbox%'" -ErrorAction Stop } catch { })) {
          $o = try { (Invoke-CimMethod -InputObject $sp -MethodName GetOwner -ErrorAction Stop).User } catch { '?' }
          $k = "$($sp.Name) owner=$o session=$($sp.SessionId)"; if (-not $script:SbSeen.Contains($k)) { $script:SbSeen.Add($k) }
        }
        $hasRes = (Test-Path "$probe\out\q.txt") -and (Select-String -Path "$probe\out\q.txt" -Pattern '^done' -Quiet)
        $ti = if ($task) { try { Get-ScheduledTaskInfo $task -ErrorAction Stop } catch { $null } } else { $null }
        $ts = if ($task) { try { (Get-ScheduledTask $task -ErrorAction Stop).State } catch { 'gone' } } else { '' }
        $tr = if ($ti) { [int]$ti.LastTaskResult } else { 0 }; $tl = if ($ti) { $ti.LastRunTime } else { [datetime]::MinValue }
        $run = [bool](Get-Process WindowsSandbox* -ErrorAction SilentlyContinue)
        $f4 = Get-R7Fail4625 $t0
        if ($task -and (($n % 3) -eq 2)) { Write-Host ("[{0}] {1} task state={2} result=0x{3:X} lastRun={4}{5}" -f (Get-Date -f T), $task, $ts, $tr, $tl.ToString('s'), $(if ($f4) { ", 4625: $f4" } else { '' })) }
        $why = Get-R7SbDecision ((Get-Date) - $t0).TotalSeconds ([bool]$task) $ts $tr $tl $f4 $hasRes $run
        if ($why) { $script:SbFail = $why; Write-Host "[$(Get-Date -f T)] $who FAIL FAST: $why"; break }
        if ((++$n % 3) -eq 0) { Write-Host ("[{0}] {1} waiting for Sandbox result: {2}/300 s, WindowsSandbox running: {3}, probe files: {4}" -f (Get-Date -f T), $who, [int](300 - ($end - (Get-Date)).TotalSeconds), $(if (Get-Process WindowsSandbox* -ErrorAction SilentlyContinue) { 'yes' } else { 'no' }), @(Get-ChildItem "$probe\out" -ErrorAction SilentlyContinue).Count) }
      }
      $ok = (Test-Path "$probe\out\q.txt") -and (Select-String -Path "$probe\out\q.txt" -Pattern '^done' -Quiet)
      $t = 0; while ((Get-Process WindowsSandbox* -ErrorAction SilentlyContinue | Where-Object { try { $_.StartTime -gt $t0 } catch { $false } }) -and $t++ -lt 12) { Start-Sleep 5 }
      Get-Process WindowsSandbox* -ErrorAction SilentlyContinue | Where-Object { try { $_.StartTime -gt $t0 } catch { $false } } | Stop-Process -Force -ErrorAction SilentlyContinue
      $ok
    }
    # Q1: Sandbox started by ts3ci from a scheduled task with no logged-on session (how the poller would run)
    Write-Host "Q1: starting Sandbox as $User from a scheduled task (up to 300 s)"
    $t0 = Get-Date; $q1 = 'not run'
    $batch = if ($Elevated) { Test-R7BatchRight } else { 'needs admin (not checked)' }; Write-Host "pre-check: $User SeBatchLogonRight: $batch"
    try { $ap = @(Get-AppxPackage -Name '*WindowsSandbox*' -ErrorAction Stop); $pv = @(Get-AppxProvisionedPackage -Online -ErrorAction Stop | Where-Object DisplayName -match 'Sandbox')
      Write-Host "pre-check: Sandbox app package for you: $($ap.Count); provisioned for all users: $($pv.Count); wsb alias for you: $([bool](Get-Command wsb -ErrorAction SilentlyContinue)); $User profile exists: $(Test-Path "$env:SystemDrive\Users\$User") (log only)"
    } catch { Write-Host "pre-check: Sandbox package query failed: $($_.Exception.Message) (log only)" }
    try {
      if ($Elevated) {
        if ($batch -notlike 'yes*') { Grant-R7BatchRight; $batch = Test-R7BatchRight; Write-Host "after grant: $User SeBatchLogonRight: $batch" }
        $pw = ConvertTo-R7Plain (Get-R7Password)
        $psArgs = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$probe\wsb-probe.ps1`" -Probe `"$probe`" -Tag $User -PkgWsb `"$pkgWsb`""
        Register-ScheduledTask -TaskName 'ts3ci-probe-q1' -Action (New-ScheduledTaskAction -Execute "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument $psArgs) -User $User -Password $pw -RunLevel Limited -Force | Out-Null
        $pw = $null
        # kept registered: you (not admin) may read and run it, so R7-Setup.cmd -Probe needs no UAC
        $sid = ([Security.Principal.NTAccount]$Me).Translate([Security.Principal.SecurityIdentifier]).Value
        $tk = (New-Object -ComObject Schedule.Service); $tk.Connect(); $tk = $tk.GetFolder('\').GetTask('ts3ci-probe-q1')
        $sd = $tk.GetSecurityDescriptor(4); if ($sd -notmatch [regex]::Escape(";$sid)")) { $tk.SetSecurityDescriptor("$sd(A;;GRGX;;;$sid)", 0) }
      } elseif (-not (Get-ScheduledTask 'ts3ci-probe-q1' -ErrorAction SilentlyContinue)) { throw "FAIL: task ts3ci-probe-q1 not registered or not readable by you. Fix: one elevated R7-Setup.cmd -Phase2" }
      Start-ScheduledTask 'ts3ci-probe-q1'
      $ok = Wait-R7Sandbox $User $t0 'ts3ci-probe-q1'
      $q1 = if ($ok) { 'PASS (wsb start + exec from a ts3ci task, no logon session)' } else { "FAIL (no result in 300 s; task result 0x$('{0:X}' -f [uint32](Get-ScheduledTaskInfo 'ts3ci-probe-q1').LastTaskResult))" }
      if (-not $ok -and $script:SbFail) { $q1 = "FAIL fast: $script:SbFail" }
    } catch { $q1 = if ($_.Exception.Message -like 'FAIL*') { $_.Exception.Message } else { "ERROR $($_.Exception.Message)" } }
    $q1seen = @($script:SbSeen | Where-Object { $_ -match "owner=$User" })
    if (-not $q1.StartsWith('PASS')) { $q1 += "; WindowsSandbox.exe under $($User): $(if ($q1seen) { 'seen (' + ($q1seen -join ', ') + ')' } else { 'never seen' })" }
    Save-R7Diag 'after Q1 (ts3ci task)' $t0.AddMinutes(-1) $probe
    Stop-ScheduledTask 'ts3ci-probe-q1' -ErrorAction SilentlyContinue
    Add-R7Result "Q1 Sandbox as ${User}: $q1"
    if (Test-Path "$probe\out\q.txt") { Add-R7Result "Q2 csc inside Sandbox (ts3ci): $((Get-Content "$probe\out\q.txt" | Select-Object -First 6) -join ' | ')" }
    if ($true) {
      # Q1b always: same wsb path as you
      Remove-Item "$probe\out\q.txt", "$probe\out\procs.txt" -ErrorAction SilentlyContinue
      Write-Host "Q1b: starting Sandbox as you (up to 300 s)"
      $t0 = Get-Date
      $r = Invoke-R7Timed "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$probe\wsb-probe.ps1`" -Probe `"$probe`" -Tag $env:USERNAME -PkgWsb `"$pkgWsb`"" 300 "$probe\q1b.txt" $probe
      $ok1b = (Test-Path "$probe\out\q.txt") -and (Select-String -Path "$probe\out\q.txt" -Pattern '^done' -Quiet)
      Add-R7Result "Q1b Sandbox as you (wsb, headless, elevated=$Elevated): $(if ($ok1b) { 'PASS' } else { "FAIL ($r) :: $(Get-R7Tail "$probe\wsb-$env:USERNAME.log" 3)" })"
      Save-R7Diag 'after Q1b (interactive)' $t0.AddMinutes(-1) $probe
    }
    Add-R7Result "Q2 csc inside Sandbox (you): $(if (Test-Path "$probe\out\q.txt") { (Get-Content "$probe\out\q.txt" | Select-Object -First 6) -join ' | ' } else { 'no output' })"
    if (Test-Path "$probe\out\procs.txt") { Add-R7Result "Q2 Sandbox process names: $(((Get-Content "$probe\out\procs.txt" | Select-Object -Skip 3 | ForEach-Object { ($_ -split '\s+')[0] }) | Sort-Object -Unique) -join ', ')" }
    Add-R7Result "Q2 host Sandbox processes seen: Windows Sandbox host names are WindowsSandbox*.exe (see poller SANDBOX_PROC)"
  }

  # Q3: Ghidra headless -readOnly on the analysis project (GUI closed after a reboot; nothing saved)
  $gh = Get-ChildItem "$env:USERPROFILE\tools\ghidra_*\support\analyzeHeadless.bat" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1
  $proj = Join-Path $Repo 'game-copy\ghidra'
  if ($b -or $ProbeOnly) { }
  elseif (-not $gh -or -not (Test-Path "$proj\TS3.gpr")) { Add-R7Result "Q3 Ghidra -readOnly: skipped (analyzeHeadless or $proj\TS3.gpr missing)" }
  elseif ($DryRun) { Add-R7Result "WOULD      Q3 Ghidra -readOnly on $proj" }
  else {
    New-Item -ItemType Directory -Force $probe | Out-Null
    Write-Host "Q3: starting Ghidra -readOnly (up to 300 s)"
    $r = Invoke-R7Timed "$env:windir\System32\cmd.exe" "/d /c `"`"$($gh.FullName)`" `"$proj`" TS3 -process TS3W.exe -noanalysis -readOnly`"" 300 "$probe\ghidra.txt" $probe
    if ($r -ne 'exit 0') { Write-Host "Q3 FAIL: $r. Fix: read $probe\ghidra.txt (project locked by the GUI? close Ghidra) and rerun -Phase2" }
    Add-R7Result "Q3 Ghidra -readOnly (as you, original project): $r :: $(Get-R7Tail "$probe\ghidra.txt" 3)"
  }

  if (-not $DryRun) {
    Save-R7Diag 'end of phase 2' $p2Start $probe
    Add-R7Result "diag: $DiagFile"
  }
  $out = if ($DryRun) { Join-Path $env:TEMP 'r7-phase2-result-dryrun.txt' } else { $Result }
  $res | Set-Content $out
  Write-Host "`nResult file: $out"
  if (-not $DryRun -and -not $ProbeOnly) { try { $null = (New-Object -ComObject WScript.Shell).Popup(($res -join "`n"), 60, 'R7 setup phase 2', 64) } catch { } }   # closes itself after 60 s
}

# ---------------------------------------------------------------- poller (later)
function Install-R7Poller {
  if (-not ((Test-R7User) -and (Test-Path $PwFile))) { throw 'Run phase 1 first (user ts3ci or its password file missing).' }
  $home_ = Join-Path $CiRoot 'home'; $poller = Join-Path $home_ 'tools\ci\mod-poller.ts'; $tools = Join-Path $CiRoot 'tools'
  $nodeExe = Join-Path $tools 'node\node.exe'; $gitExe = Join-Path $tools 'git\cmd\git.exe'; $launchCfg = Join-Path $CiRoot 'launcher.json'
  $tokFile = Join-Path $CiRoot 'secret\token.dpapi'; $ciDir = Join-Path $Repo 'probe-out\ci'
  # Node and Git for the Sandbox's read-only tools map (and the poller): private copies, so an update of the desktop ones never changes a run
  Invoke-R7Step "node.exe -> $nodeExe" { Test-Path $nodeExe } { New-Item -ItemType Directory -Force (Split-Path $nodeExe) | Out-Null; Copy-Item (Get-Command node).Source $nodeExe }
  Invoke-R7Step "Git for Windows -> $tools\git" { Test-Path $gitExe } { & robocopy.exe "$env:ProgramFiles\Git" "$tools\git" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null; if ($LASTEXITCODE -ge 8) { throw "robocopy exit $LASTEXITCODE" } }
  foreach ($f in $poller, (Join-Path $home_ 'tools\ci\sandbox-launcher.ts'), (Join-Path $ciDir 'config.json'), (Join-Path $ciDir 'state.json'), $launchCfg) {
    if (Test-Path $f) { continue }
    if ($DryRun) { Write-Host "WOULD stop: missing $f" -ForegroundColor Yellow } else { throw "missing $f (the agent sets up CI_HOME, config.json, the seeded state.json and launcher.json first)" }
  }
  # multi-host identity (docs/1022 section 11): host name and branch prefixes into config.json
  if ($HostName -or $Prefixes) {
    if ($HostName -and $HostName -notmatch '^[a-z0-9][a-z0-9-]{0,31}$') { throw "-HostName '$HostName' must be a-z, 0-9, - (max 32)" }
    foreach ($px in $Prefixes) { if ($px -notmatch '^[a-z0-9][a-z0-9._-]*/\*\*$') { throw "-Prefixes entry '$px' must look like duet/**" } }
    $cf = Join-Path $ciDir 'config.json'
    Invoke-R7Step "config.json host=$HostName prefixes=$($Prefixes -join ',')" { $c = Get-Content $cf -Raw | ConvertFrom-Json; (-not $HostName -or $c.host -eq $HostName) -and (-not $Prefixes -or (@($c.prefixes) -join ',') -eq ($Prefixes -join ',')) } {
      $c = Get-Content $cf -Raw | ConvertFrom-Json
      if ($HostName) { $c | Add-Member -NotePropertyName host -NotePropertyValue $HostName -Force }
      if ($Prefixes) { $c | Add-Member -NotePropertyName prefixes -NotePropertyValue @($Prefixes) -Force }
      Set-Content $cf ($c | ConvertTo-Json -Depth 8)
    }
  } else { Write-Host 'WARN       no -HostName / -Prefixes: config.json keeps its host and prefixes (preflight warns when they are missing)' -ForegroundColor Yellow }
  if ($DryRun) { Write-Host 'WOULD      ask for the token, store it DPAPI-protected for ts3ci, write tick.ps1, register ts3-ci-poller (every 10 min + at startup) and ts3-ci-launcher (you, at logon + on demand by ts3ci)' -ForegroundColor Cyan; return }

  if (Test-Path $tokFile) { Write-Host "SKIP (done) token file exists (delete $tokFile to replace the token)" } else {
    $plain = [Environment]::GetEnvironmentVariable('TS3_CI_TOKEN_SETUP', 'User')   # set by the maintainer beforehand (no prompt); removed below
    if ($plain) { [Environment]::SetEnvironmentVariable('TS3_CI_TOKEN_SETUP', $null, 'User'); Write-Host 'token taken from TS3_CI_TOKEN_SETUP, variable removed' }
    elseif ($plain = [Environment]::GetEnvironmentVariable('PERSONAL_GITHUB_TOKEN', 'User')) { Write-Host 'token taken from PERSONAL_GITHUB_TOKEN (accepted by the maintainer, broader than dev-repo only)' } else {
      Stop-Transcript | Out-Null                                                 # keep the prompt out of the log
      $tok = Read-Host -AsSecureString 'Fine-grained dev-repo token: dev repo only, Contents read, Issues + Pull requests write (input hidden)'
      Start-Transcript -Path $log -Append | Out-Null
      $plain = ConvertTo-R7Plain $tok; $tok.Dispose()
    }
    if ($plain -notmatch '^(?:github_pat_|ghp_)[A-Za-z0-9_]{20,250}$') { $plain = $null; throw 'token has an unexpected form (not github_pat_/ghp_); not stored' }
    $code = try { (Invoke-WebRequest "https://api.github.com/repos/$((Get-Content (Join-Path $ciDir 'config.json') -Raw | ConvertFrom-Json).repo)" -Headers @{ Authorization = "Bearer $plain"; 'User-Agent' = 'ts3-ci-setup' } -UseBasicParsing -TimeoutSec 30).StatusCode } catch { [int]$_.Exception.Response.StatusCode }
    if ($code -ne 200) { $plain = $null; throw "token cannot read the dev repo (HTTP $code); not stored" }
    # DPAPI for ts3ci: encrypt inside a ts3ci process; the token goes over stdin, only the DPAPI blob comes back
    $si = [Diagnostics.ProcessStartInfo]::new("$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe",
      '-NoProfile -NonInteractive -Command "$t=[Console]::In.ReadLine(); ConvertTo-SecureString $t -AsPlainText -Force | ConvertFrom-SecureString"')
    $si.UserName = $User; $si.Domain = $env:COMPUTERNAME; $si.Password = Get-R7Password; $si.LoadUserProfile = $true; $si.UseShellExecute = $false
    $si.RedirectStandardInput = $true; $si.RedirectStandardOutput = $true; $si.RedirectStandardError = $true; $si.WorkingDirectory = $CiRoot
    $p = [Diagnostics.Process]::Start($si); $p.StandardInput.WriteLine($plain); $p.StandardInput.Close(); $plain = $null
    $blob = $p.StandardOutput.ReadToEnd().Trim()
    if (-not $p.WaitForExit(60000) -or $p.ExitCode -or $blob -notmatch '^[0-9a-f]+$') { throw "DPAPI step as $User failed (exit $($p.ExitCode))" }
    Set-Content $tokFile $blob -NoNewline
    Set-R7Acl $tokFile /inheritance:r /grant:r "${User}:R" "${Admins}:F" "${System}:F"   # only ts3ci (DPAPI) can decrypt it anyway
    Write-Host "DONE       token stored DPAPI-protected for ts3ci ($tokFile, HTTP 200 on the dev repo)"
  }

  # runs as ts3ci: decrypts the token into this process's environment only (mod-poller / rea-runner read TS3_CI_TOKEN)
  Set-Content (Join-Path $CiRoot 'tick.ps1') @"
`$ErrorActionPreference = 'Stop'
`$L = '$ciDir\tick.log'                                 # never the token: it lives in this process's env only
try {
`$env:TS3_CI_TOKEN = [Net.NetworkCredential]::new('', (ConvertTo-SecureString (Get-Content '$tokFile' -Raw).Trim())).Password
`$env:TS3_CI_DIR = '$ciDir'
`$env:TS3_QUEUE_DIR = '$Repo\probe-out\queue'
`$env:GIT_CONFIG_GLOBAL = 'C:\ts3ci\gitconfig'   # safe.directory for mirror.git (made by the maintainer; git refuses it for ts3ci otherwise)
  `$ErrorActionPreference = 'Continue'   # a node stderr line must not end the tick (5.1 wraps it as an error record)
  "`$(Get-Date -f s) tick as `$env:USERNAME" | Add-Content `$L
  & '$nodeExe' '$poller' tick *>&1 | Add-Content `$L; "poller exit `$LASTEXITCODE" | Add-Content `$L
  & '$nodeExe' '$(Join-Path $home_ 'tools\ci\rea-runner.ts')' tick *>&1 | Add-Content `$L; "rea-runner exit `$LASTEXITCODE" | Add-Content `$L
} catch { "ERROR `$(`$_.Exception.Message)" | Add-Content `$L }
"@
  Invoke-R7Step 'task ts3-ci-launcher (you, only when logged on; at logon + started on demand by ts3ci)' { [bool](Get-ScheduledTask 'ts3-ci-launcher' -ErrorAction SilentlyContinue) } {
    $a = New-ScheduledTaskAction -Execute "$env:windir\System32\conhost.exe" -Argument "--headless $nodeExe $home_\tools\ci\sandbox-launcher.ts run --config $launchCfg" -WorkingDirectory $CiRoot
    $s = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 60) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    $pr = New-ScheduledTaskPrincipal -UserId $Me -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName 'ts3-ci-launcher' -Action $a -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $Me) -Settings $s -Principal $pr | Out-Null
    $sid = ([Security.Principal.NTAccount]"$env:COMPUTERNAME\$User").Translate([Security.Principal.SecurityIdentifier]).Value
    $tk = New-Object -ComObject Schedule.Service; $tk.Connect(); $tk = $tk.GetFolder('\').GetTask('ts3-ci-launcher')
    $sd = $tk.GetSecurityDescriptor(4); if ($sd -notmatch [regex]::Escape(";$sid)")) { $tk.SetSecurityDescriptor("$sd(A;;GRGX;;;$sid)", 0) }   # ts3ci may read + run it, not change it
  }
  Invoke-R7Step 'task ts3-ci-poller (ts3ci, every 10 min + at startup)' { [bool](Get-ScheduledTask 'ts3-ci-poller' -ErrorAction SilentlyContinue) } {
    $a = New-ScheduledTaskAction -Execute "$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File $CiRoot\tick.ps1"
    $t = @((New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 10)), (New-ScheduledTaskTrigger -AtStartup))   # runsPerHour in config.json caps the runs; the busy guard skips while game work runs
    $s = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes 45) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    $pw = ConvertTo-R7Plain (Get-R7Password)
    Register-ScheduledTask -TaskName 'ts3-ci-poller' -Action $a -Trigger $t -Settings $s -User $User -Password $pw -RunLevel Limited | Out-Null
    $pw = $null
  }
  Write-Host "DONE       Off switch: New-Item $ciDir\off  or  Disable-ScheduledTask ts3-ci-poller"
}

# ---------------------------------------------------------------- self-check (changes nothing outside a temp folder)
function Invoke-R7SelfCheck {
  $fail = 0; function Assert-R7([string]$what, [bool]$ok) { Write-Host ("{0,-5} {1}" -f ($(if ($ok) { 'OK' } else { 'FAIL' })), $what); if (-not $ok) { $script:scFail++ } }
  $script:scFail = 0
  # no helper may call a command with its own name (the Icacls -> icacls recursion of 2026-12-16)
  $ast = [Management.Automation.Language.Parser]::ParseFile($PSCommandPath, [ref]$null, [ref]$null)
  foreach ($fn in $ast.FindAll({ $args[0] -is [Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
    $self = @($fn.Body.FindAll({ $args[0] -is [Management.Automation.Language.CommandAst] -and $args[0].GetCommandName() -eq $fn.Name }, $true))
    Assert-R7 "function $($fn.Name) does not call itself" ($self.Count -eq 0)
    $sys = Get-Command $fn.Name -CommandType Cmdlet, Application, Alias -ErrorAction SilentlyContinue
    Assert-R7 "function $($fn.Name) shadows no command/alias" (-not $sys)
  }
  # every command the script calls is one of its functions or a real command, never an alias (the R -> Invoke-History bug of 2026-12-16)
  $defs = @($ast.FindAll({ $args[0] -is [Management.Automation.Language.FunctionDefinitionAst] }, $true) | ForEach-Object Name)
  $bad = @($ast.FindAll({ $args[0] -is [Management.Automation.Language.CommandAst] }, $true) | ForEach-Object {
    $n = $_.GetCommandName()
    if ($n -and $defs -notcontains $n) { $c = Get-Command $n -ErrorAction SilentlyContinue | Select-Object -First 1; if (-not $c -or $c.CommandType -eq 'Alias') { "$n (line $($_.Extent.StartLineNumber))" } }
  })
  Assert-R7 "every called command resolves to a script function or a real command$(if ($bad) { ': ' + ($bad -join ', ') })" ($bad.Count -eq 0)
  # every path end to end in -DryRun (child process, changes nothing)
  $np = $env:R7_NOPAUSE; $host_ = (Get-Process -Id $PID).Path                 # same shell (pwsh or 5.1) as this run
  foreach ($case in @(@('-DryRun', '1', 'Reboot now?'), @('-DryRun', '0', 'Result file:'), @('-DryRun -Phase2', '', 'Result file:'), @('-DryRun -InstallPoller', '', 'WOULD'))) {
    $env:R7_NOPAUSE = '1'; $env:R7_SIM_PENDING = $case[1]
    $o = (& $host_ -NoProfile -ExecutionPolicy Bypass -Command "& '$PSCommandPath' $($case[0])" 2>&1 | Out-String)
    $env:R7_SIM_PENDING = $null
    Assert-R7 "dry run $($case[0]) pending=$($case[1]) ends with '$($case[2])', no ERROR" ($o -match [regex]::Escape($case[2]) -and $o -notmatch 'ERROR:')
  }
  $env:R7_NOPAUSE = $np
  $tmp = Join-Path $env:TEMP "r7-selfcheck-$PID"; New-Item -ItemType Directory -Force $tmp | Out-Null
  try {
    Set-R7Acl $tmp /grant "${Me}:(OI)(CI)RX"; Assert-R7 'Set-R7Acl runs icacls.exe' (Test-R7Ace $tmp $env:USERNAME 'Read')
    $threw = $false; try { Set-R7Acl "$tmp\missing" /grant "${Me}:R" } catch { $threw = $true }; Assert-R7 'Set-R7Acl throws on icacls failure' $threw
    $pw = New-R7Password; Assert-R7 'New-R7Password is 32 chars' ($pw.Length -eq 32); $pw.Dispose()
    Assert-R7 'Test-R7User returns a bool' ((Test-R7User) -is [bool])
    $null = Get-R7Busy; Assert-R7 'Get-R7Busy runs' $true
    Assert-R7 'Invoke-R7Timed reports exit codes' ((Invoke-R7Timed "$env:windir\System32\cmd.exe" '/d /c exit 3' 20 "$tmp\rt.txt" $tmp) -eq 'exit 3')
    Assert-R7 'Invoke-R7Timed times out' ((Invoke-R7Timed "$env:windir\System32\cmd.exe" '/d /c ping -n 6 127.0.0.1' 1 "$tmp\rt2.txt" $tmp) -like 'TIMEOUT*')
    $null = Get-R7Tail "$tmp\rt.txt"; Assert-R7 'Get-R7Tail runs' $true
    $now = Get-Date
    Assert-R7 'fast-fail: 4625 fails at once' ([bool](Get-R7SbDecision 3 $true 'Ready' 0x41303 ([datetime]::MinValue) 'status=0xC000015B' $false $false))
    Assert-R7 'fast-fail: never-started task fails after 20 s only' ((-not (Get-R7SbDecision 10 $true 'Ready' 0x41303 ([datetime]::MinValue) $null $false $false)) -and [bool](Get-R7SbDecision 25 $true 'Ready' 0x41303 ([datetime]::MinValue) $null $false $false))
    Assert-R7 'fast-fail: running task keeps waiting' (-not (Get-R7SbDecision 100 $true 'Running' 0x41301 $now $null $false $true))
    Assert-R7 'fast-fail: finished task without result fails' ([bool](Get-R7SbDecision 40 $true 'Ready' 1 $now $null $false $false))
    Assert-R7 'fast-fail: result present never fails' (-not (Get-R7SbDecision 100 $true 'Ready' 1 $now 'x' $true $false))
    Assert-R7 'fast-fail: Q1b gone Sandbox fails after 20 s' ([bool](Get-R7SbDecision 25 $false '' 0 ([datetime]::MinValue) $null $false $false))
    Assert-R7 'elevation check' ($Elevated -is [bool])
  } finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
  Write-Host "self-check: $(if ($script:scFail) { "FAIL ($($script:scFail))" } else { 'PASS' }) (elevated=$Elevated)"
}

try {
  if ($SelfCheck) { Invoke-R7SelfCheck } elseif ($InstallPoller) { Install-R7Poller } elseif ($Phase2) { Invoke-R7Phase2 } else { Invoke-R7Phase1 }
} catch { Write-Host "ERROR: $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))" -ForegroundColor Red }
finally { Stop-Transcript -ErrorAction SilentlyContinue | Out-Null }
if (-not $env:R7_NOPAUSE -and -not $SelfCheck) { try { Read-Host "`nLog: $log. Enter to close" | Out-Null } catch { } }
