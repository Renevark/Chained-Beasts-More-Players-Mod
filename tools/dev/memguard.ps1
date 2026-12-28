# Stops the dev instance when its private memory passes -LimitGB; writes the peak to state\mem.log. Ends with the game.
param([double]$LimitGB = 8, [int]$Minutes = 10)
$log = Join-Path $PSScriptRoot 'state\mem.log'
Set-Content $log 'peak 0 GB'
$end = (Get-Date).AddMinutes($Minutes); $peak = 0; $id = 0
while ((Get-Date) -lt $end) {
  $p = if ($id) { Get-Process -Id $id -ErrorAction SilentlyContinue } else { Get-Process ChainedBeasts -ErrorAction SilentlyContinue | Select-Object -First 1 }
  if ($id -and -not $p) { break }
  if ($p) {
    $id = $p.Id; $m = [math]::Round($p.PrivateMemorySize64 / 1GB, 2)
    if ($m -gt $peak) { $peak = $m; Set-Content $log "peak $peak GB" }
    if ($m -gt $LimitGB) { Stop-Process -Id $id -Force; Set-Content $log "peak $peak GB, KILLED above $LimitGB GB"; break }
  }
  Start-Sleep -Milliseconds 200
}
