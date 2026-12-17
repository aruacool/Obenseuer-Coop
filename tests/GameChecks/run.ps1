param([Parameter(Mandatory)] [string]$GameDir, [string]$Mod)
$ErrorActionPreference = 'Stop'
if (!$Mod) { $Mod = "$PSScriptRoot\..\..\bin\ObenseuerCoop.dll" }
$dir = "$PSScriptRoot\..\..\obj\game-checks"
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item "$GameDir\Obenseuer_Data\Managed\*.dll","$GameDir\BepInEx\core\*.dll","$GameDir\BepInEx\plugins\ObenseuerCore\ObenseuerCore.dll" $dir -Force
$dir = (Resolve-Path $dir).Path
$compiler = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler -nologo -out:"$dir\GameChecks.exe" "$PSScriptRoot\GameChecks.cs"
if ($LASTEXITCODE) { throw 'Harness compilation failed' }
# Supply an offline lobby in a disposable copy. Leave game files and the build untouched.
Add-Type -Path "$dir\Mono.Cecil.dll"
# No native Unity runtime exists here. Substitute reference equality only in the scratch copy.
$engine = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$dir\UnityEngine.CoreModule.dll")
$unity = $engine.MainModule.GetType('UnityEngine.Object')
foreach ($method in ($unity.Methods | Where-Object Name -in '.cctor','op_Equality','op_Inequality')) {
    $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
    $il = $method.Body.GetILProcessor()
    if ($method.Name -ne '.cctor') {
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ceq)
        if ($method.Name -eq 'op_Inequality') {
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0)
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ceq)
        }
    }
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
}
# Lua asks whether this is a debug build before it runs a script; that is native too.
$debug = $engine.MainModule.GetType('UnityEngine.Debug').Methods | Where-Object Name -eq 'get_isDebugBuild'
$debug.ImplAttributes = [Mono.Cecil.MethodImplAttributes]::IL
$debug.Body = [Mono.Cecil.Cil.MethodBody]::new($debug)
$il = $debug.Body.GetILProcessor()
$il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0)
$il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
$engine.Write("$dir\Offline.dll")
$engine.Dispose()
Copy-Item "$dir\Offline.dll" "$dir\UnityEngine.CoreModule.dll" -Force
$asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $Mod).Path)
function FixtureValue($type,$name,$value) {
    $method = $asm.MainModule.GetType($type).Methods | Where-Object Name -eq $name
    if (!$method) { throw "$type.$name missing" }
    $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
    $il = $method.Body.GetILProcessor()
    if ($value -is [string]) { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldstr, [string]$value) }
    elseif ($method.ReturnType.Name -eq 'UInt64') { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I8, [long]$value) }
    else { $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldc_I4, [int]$value) }
    $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
}
FixtureValue Session get_IsHost 0
FixtureValue Session get_Me 3
FixtureValue Session get_HostId 1
FixtureValue Session AreaOf 'Market'
FixtureValue GuestSession get_HostId 1
FixtureValue GuestSession get_InHostWorld 1
FixtureValue GameRefs get_AreaId 'Market'
FixtureValue FreeRoam get_Authority 2
FixtureValue FreeRoam get_IAmAuthority 0
$asm.Write("$dir\Fixture.dll")
$asm.Dispose()
& "$dir\GameChecks.exe" "$dir\Fixture.dll"
exit $LASTEXITCODE
