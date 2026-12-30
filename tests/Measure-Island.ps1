param(
  [Parameter(Mandatory=$true)][int]$ProcessId,
  [ValidateRange(5,300)][int]$DurationSeconds=30,
  [ValidateRange(250,5000)][int]$SampleIntervalMs=1000,
  [ValidateRange(0,120)][int]$WarmupSeconds=5,
  [string]$OutFile,
  [switch]$MeasureGpu
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$p=Get-Process -Id $ProcessId -ErrorAction Stop
if($p.ProcessName -ne 'WECH.Island'){throw "Refusing to measure other process: $($p.ProcessName)"}
$startTime=$p.StartTime
$logical=[Environment]::ProcessorCount
if($WarmupSeconds -gt 0){Start-Sleep -Seconds $WarmupSeconds}
$timer=[Diagnostics.Stopwatch]::StartNew()
$p.Refresh()
$baseCPU=$p.TotalProcessorTime.TotalSeconds
$previousCPU=$baseCPU
$previousT=0.0
$rows=[Collections.Generic.List[object]]::new()
$gpuPattern='^pid_'+$ProcessId+'_'
$gpuCounts=[Collections.Generic.List[object]]::new()
function Get-IslandGpu {
  try {
    $sample=Get-Counter -Counter '\GPU Engine(*)\Utilization Percentage','\GPU Process Memory(*)\Dedicated Usage','\GPU Process Memory(*)\Shared Usage' -MaxSamples 1 -ErrorAction Stop
    $mine=@($sample.CounterSamples|Where-Object {$_.InstanceName -match $gpuPattern -and $_.Status -eq 0})
    $eng=@($mine|Where-Object {$_.Path -match '\\utilization percentage$'})
    $ded=@($mine|Where-Object {$_.Path -match '\\dedicated usage$'})
    $sha=@($mine|Where-Object {$_.Path -match '\\shared usage$'})
    return [pscustomobject]@{
      engines=$eng.Count; maxEnginePercent=if($eng.Count){[Math]::Round(($eng|Measure-Object CookedValue -Maximum).Maximum,4)}else{$null};
      dedicatedMiB=if($ded.Count){[Math]::Round(($ded|Measure-Object CookedValue -Sum).Sum/1MB,2)}else{$null};
      sharedMiB=if($sha.Count){[Math]::Round(($sha|Measure-Object CookedValue -Sum).Sum/1MB,2)}else{$null};
      note=if($mine.Count){'per-process PDH counters'}else{'No counters for this PID; not inferred as zero'}
    }
  }catch{return [pscustomobject]@{engines=0;maxEnginePercent=$null;dedicatedMiB=$null;sharedMiB=$null;note='Per-process GPU counters unavailable'}}
}
while($timer.Elapsed.TotalSeconds -lt $DurationSeconds){
  Start-Sleep -Milliseconds $SampleIntervalMs
  if($MeasureGpu){$gpuCounts.Add((Get-IslandGpu))}
  $p.Refresh()
  if($p.HasExited -or $p.StartTime -ne $startTime){throw 'App exited or process identity changed.'}
  $t=$timer.Elapsed.TotalSeconds
  $cpu=$p.TotalProcessorTime.TotalSeconds
  $fraction=100*($cpu-$previousCPU)/(($t-$previousT)*$logical)
  $rows.Add([pscustomobject]@{
    elapsedSeconds=[Math]::Round($t,3); cpuPctTotal=[Math]::Round([Math]::Max(0.0,$fraction),4)
    workingSetMiB=[Math]::Round($p.WorkingSet64/1MB,2)
    privateMiB=[Math]::Round($p.PrivateMemorySize64/1MB,2)
    handles=$p.HandleCount; threads=$p.Threads.Count
  })
  $previousCPU=$cpu; $previousT=$t
}
function Metrics([Object[]]$Values){
  $sorted=@($Values | Sort-Object);if($sorted.Count -eq 0){return $null}
  return [ordered]@{min=$sorted[0]; mean=[Math]::Round(($sorted|Measure-Object -Average).Average,4); p50=$sorted[[int][Math]::Floor(($sorted.Count-1)*0.5)]; p95=$sorted[[int][Math]::Ceiling(($sorted.Count-1)*0.95)]; max=$sorted[-1]}
}
$result=[ordered]@{
  checkedAt=(Get-Date).ToString('o'); processName=$p.ProcessName; processId=$ProcessId;
  logicalProcessorCount=$logical; durationSeconds=[Math]::Round($previousT,3); samples=$rows.Count;
  cpuPctTotalAverageWeighted=[Math]::Round(100*($previousCPU-$baseCPU)/($previousT*$logical),4);
  cpuPctTotal=Metrics $rows.cpuPctTotal; workingSetMiB=Metrics $rows.workingSetMiB; privateMiB=Metrics $rows.privateMiB;
    gpu=if(!$MeasureGpu){'NOT_MEASURED'}else{[ordered]@{
    samples=$gpuCounts.Count; validEngineSamples=@($gpuCounts|Where-Object {$null -ne $_.maxEnginePercent}).Count;
    maxPerProcessEnginePct=Metrics @($gpuCounts|ForEach-Object {$_.maxEnginePercent}|Where-Object {$null -ne $_});
    dedicatedMiB=Metrics @($gpuCounts|ForEach-Object {$_.dedicatedMiB}|Where-Object {$null -ne $_});
    sharedMiB=Metrics @($gpuCounts|ForEach-Object {$_.sharedMiB}|Where-Object {$null -ne $_});
    note='Windows GPU Engine and GPU Process Memory PDH counters filtered by exact pid prefix. Max engine utilization per sample; not total adapter GPU usage. Missing counters not assumed zero.';
    measurements=$gpuCounts
  }};
  gameFpsImpact='NOT_MEASURED';
  note='CPU percent normalized to total logical processors; sample working set and private bytes include only WECH.Island; GPU is optional and limited to per-process engine counters; no game FPS conclusion.';
  measurements=$rows
}
$json=$result|ConvertTo-Json -Depth 7
if($OutFile){
  $parent=(Resolve-Path -LiteralPath (Split-Path -Parent ([IO.Path]::GetFullPath($OutFile)))).Path
  if($parent -ne (Resolve-Path -LiteralPath $PSScriptRoot).Path){throw 'OutFile must be directly inside tests.'}
  $json | Set-Content -LiteralPath $OutFile -Encoding utf8
}
$json
