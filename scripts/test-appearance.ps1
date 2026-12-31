# Compile a separate, invisible WPF appearance smoke-test entry point on the Windows runner.
# This does not run the FancyOSD application or contact Voicemeeter.
$ErrorActionPreference = 'Stop'
if (!$env:RUNNER_TEMP) { throw 'Expected the Windows GitHub Actions runner environment' }
$project = Join-Path $PWD 'VoicemeeterOsdProgram/VoicemeeterOsdProgram.csproj'
$source = (Resolve-Path 'scripts/AppearanceSmoke.cs').Path
$scratch = Join-Path $env:RUNNER_TEMP 'fancyosd-appearance-smoke'
New-Item -ItemType Directory -Force $scratch | Out-Null
$targets = Join-Path $scratch 'AppearanceSmoke.targets'
$escaped = [Security.SecurityElement]::Escape($source)
[IO.File]::WriteAllText($targets, "<Project><ItemGroup><Compile Include=`"$escaped`" /></ItemGroup></Project>")
$out = Join-Path $scratch 'app'
dotnet build $project -c Release --nologo "-p:CustomAfterMicrosoftCommonTargets=$targets" '-p:StartupObject=AppearanceSmoke' "-p:OutputPath=$out"
if ($LASTEXITCODE -ne 0) { throw 'Appearance smoke build failed' }
dotnet (Join-Path $out 'VoicemeeterFancyOsd.dll')
if ($LASTEXITCODE -ne 0) { throw 'Appearance smoke failed' }
