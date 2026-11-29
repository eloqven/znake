[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
if (!(Test-Path -LiteralPath $vswhere)) { throw 'Visual Studio Build Tools with the x64 C++ workload are required.' }
$installation = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$installation) { throw 'The Visual Studio x64 C++ toolchain was not found.' }

$out = Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:ZNAKE_GPU_COMPILER_ENV = Join-Path $installation 'VC/Auxiliary/Build/vcvars64.bat'
$env:ZNAKE_GPU_PROBE_SOURCE = Join-Path $PSScriptRoot 'SimulationProbe.cpp'
$env:ZNAKE_GPU_RUNTIME_SOURCE = Join-Path $PSScriptRoot 'SimulationRuntime.cpp'
$env:ZNAKE_GPU_OUT = $out
$command = 'call "%ZNAKE_GPU_COMPILER_ENV%" >nul && cd /d "%ZNAKE_GPU_OUT%" && ' +
    'cl /nologo /std:c++17 /W4 /WX /O2 /EHsc /MT /LD "%ZNAKE_GPU_PROBE_SOURCE%" /link /OUT:ZnakeGpuProbe.dll d3d11.lib dxgi.lib d3dcompiler.lib && ' +
    'cl /nologo /std:c++17 /W4 /WX /O2 /EHsc /MT /LD "%ZNAKE_GPU_RUNTIME_SOURCE%" /link /OUT:ZnakeGpuRuntime.dll d3d11.lib dxgi.lib d3dcompiler.lib'
& cmd.exe /d /c $command
if ($LASTEXITCODE -ne 0) { throw "GPU bridge compilation failed with exit code $LASTEXITCODE." }
Join-Path $out 'ZnakeGpuProbe.dll'
Join-Path $out 'ZnakeGpuRuntime.dll'
