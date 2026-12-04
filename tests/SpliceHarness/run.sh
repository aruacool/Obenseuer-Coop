#!/bin/bash
# Out-of-game checks for GuestSplice on .NET Framework (it needs the game's FullSerializer, so it cannot run in PayCore.Tests).
set -e
R="$(cd "$(dirname "$0")/../.." && pwd)"; G="D:/SteamLibrary/steamapps/common/Obenseuer"
W="${TMPDIR:-/tmp}/coop-splice-harness"; mkdir -p "$W"
cp "$G"/Obenseuer_Data/Managed/*.dll "$G"/BepInEx/core/*.dll "$G"/BepInEx/plugins/ObenseuerCore/ObenseuerCore.dll "$W"/
cp "$R/bin/ObenseuerCoop.dll" "$W"/
/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe -nologo -out:"$(cygpath -w "$W/Harness.exe")" "$(cygpath -w "$R/tests/SpliceHarness/Harness.cs")"
"$W/Harness.exe" "$W/ObenseuerCoop.dll"
