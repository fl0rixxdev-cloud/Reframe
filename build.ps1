$ErrorActionPreference = "Stop"
& "$PSScriptRoot\Build.cmd"
if ($LASTEXITCODE -ne 0) { throw 'Build or self-check failed' }
Get-Item -LiteralPath "$PSScriptRoot\out\Reframe.exe" | Select-Object Name, Length
