# SPDX-License-Identifier: MPL-2.0
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$delivery = [IO.Path]::GetFullPath((Join-Path $sourceRoot '..\AA-Program'))
$recipes = @(Get-ChildItem -LiteralPath $delivery -Filter '*.py' -File)
if ($recipes.Count -ne 1) { throw 'AA-Program must contain exactly one Python tutorial recipe.' }

function Test-Python3([string]$Executable, [string[]]$Prefix) {
    $ErrorActionPreference = 'Continue'
    $probe = 'import sys; sys.exit(0 if sys.version_info >= (3, 8) else 1)'
    try {
        & $Executable @Prefix -B -c $probe *> $null
        return $LASTEXITCODE -eq 0
    }
    catch { return $false }
}

$python = $env:RSM_PYTHON_EXE
$prefix = @()
if ($python) {
    if (!(Test-Path -LiteralPath $python -PathType Leaf) -or !(Test-Python3 $python @())) {
        throw 'The configured RSM_PYTHON_EXE must point to a working Python 3.8+ executable.'
    }
}
else {
    $launcher = Get-Command py.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($launcher -and (Test-Python3 $launcher.Source @('-3'))) {
        $python = $launcher.Source
        $prefix = @('-3')
    }
    else {
        $candidate = Get-Command python.exe -CommandType Application -All -ErrorAction SilentlyContinue |
            Where-Object { $_.Source -notlike '*\Microsoft\WindowsApps\python.exe' } |
            Where-Object { Test-Python3 $_.Source @() } | Select-Object -First 1
        if ($candidate) { $python = $candidate.Source }
    }
    if (!$python) {
        $versionsRoot = Join-Path $env:USERPROFILE '.workbuddy\binaries\python\versions'
        if (Test-Path -LiteralPath $versionsRoot -PathType Container) {
            $candidate = Get-ChildItem -LiteralPath $versionsRoot -Directory | Sort-Object Name -Descending |
                ForEach-Object { Join-Path $_.FullName 'python.exe' } |
                Where-Object { (Test-Path -LiteralPath $_ -PathType Leaf) -and (Test-Python3 $_ @()) } |
                Select-Object -First 1
            if ($candidate) { $python = $candidate }
        }
    }
    if (!$python) { throw 'Python 3.8+ is required. Install it or set RSM_PYTHON_EXE to an existing python.exe.' }
}

& $python @prefix -B $recipes[0].FullName --rebuild
exit $LASTEXITCODE
