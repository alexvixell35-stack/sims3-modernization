# Thin wrapper: the installer lives in tools/ci/pr3-watch.ts (node tools/ci/pr3-watch.ts --install --host <name>).
param([switch]$Uninstall, [string]$HostName)
if ($Uninstall) { node (Join-Path $PSScriptRoot 'pr3-watch.ts') --uninstall } else { node (Join-Path $PSScriptRoot 'pr3-watch.ts') --install --host $HostName }
