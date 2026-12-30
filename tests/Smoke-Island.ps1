param(
  [Parameter(Mandatory=$true)][string]$Executable,
  [ValidateRange(3,90)][int]$WaitSeconds=8,
  [switch]$KeepRunning
)
$ErrorActionPreference='Stop'
$Root=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$exe=(Resolve-Path -LiteralPath $Executable).Path
if(!(Split-Path -Leaf $exe).Equals('WECH.Island.exe',[StringComparison]::OrdinalIgnoreCase)){throw 'Expected exact WECH.Island.exe'}
if(!$exe.StartsWith($Root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Executable must be inside WECH Island project.'}
if(Get-Process -Name 'WECH.Island' -ErrorAction SilentlyContinue){throw 'Existing WECH.Island process running; do not disrupt it.'}
$p=Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -PassThru
try {
  Start-Sleep -Seconds $WaitSeconds; $p.Refresh()
  if($p.HasExited){throw "Startup failed: process exited ($($p.ExitCode))"}
  $r=[ordered]@{
    path=$exe; processId=$p.Id; passedProcessAlive=$true;
    nativeWindowHandle=$p.MainWindowHandle.ToInt64();
    responding=$p.Responding; checkedSeconds=$WaitSeconds;
    workingSetMiB=[Math]::Round($p.WorkingSet64/1MB,2);
    note='Startup smoke only. No feature/UI behavior, FPS or sensor claims.';
  }
  $r|ConvertTo-Json
} finally {
  if(!$KeepRunning -and !$p.HasExited){
    # This instance was just launched solely for this test.
    if($p.CloseMainWindow()){[void]$p.WaitForExit(2500)}
    if(!$p.HasExited){$p.Kill();$p.WaitForExit()}
  }
}
