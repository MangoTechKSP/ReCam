param([string]$UnityIncludes = 'E:\MangoTech\unity\2019.4.18f1\Editor\Data\CGIncludes')
$ErrorActionPreference = 'Stop'
if (-not ('ReCamShaderTest' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ReCamShaderTest
{
    [DllImport("d3dcompiler_47.dll", CharSet=CharSet.Unicode)]
    static extern int D3DCompileFromFile(string path, IntPtr macros, IntPtr includes,
        [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string model,
        uint flags, uint effectFlags, out IntPtr result, out IntPtr messages);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate IntPtr GetPointer(IntPtr self);

    public static void Check(string file, string entry)
    {
        IntPtr code, log;
        int hr = D3DCompileFromFile(file, IntPtr.Zero, new IntPtr(1), entry, "ps_5_0",
            1u << 12, 0, out code, out log);
        string text = "";
        if (log != IntPtr.Zero)
        {
            var get = (GetPointer)Marshal.GetDelegateForFunctionPointer(
                Marshal.ReadIntPtr(Marshal.ReadIntPtr(log), 3*IntPtr.Size), typeof(GetPointer));
            text = Marshal.PtrToStringAnsi(get(log));
            Marshal.Release(log);
        }
        if (code != IntPtr.Zero) Marshal.Release(code);
        if (hr < 0) throw new InvalidOperationException(entry + ": " + text);
        Console.WriteLine(entry + " OK " + text);
    }
}
'@
}
$spatial = (Resolve-Path "$PSScriptRoot/../../UnityProject/Assets/ReCam/Spatial").Path
$shader = Get-Content "$spatial/Spatial.shader" -Raw
$path = Join-Path $PSScriptRoot 'obj/Spatial.hlsl'
New-Item -ItemType Directory -Path "$PSScriptRoot/obj" -Force | Out-Null
@"
#define SHADER_API_D3D11 1
#define SHADER_TARGET 35
#define UNITY_VERSION 2019418
#define SHADER_STAGE_FRAGMENT 1
#include "$UnityIncludes/HLSLSupport.cginc"
#include "$UnityIncludes/UnityCG.cginc"
#include "$spatial/ReCamSpatial.cginc"
#include "$spatial/ReCamAA.cginc"
"@ | Set-Content $path -Encoding ascii
$before = [Environment]::CurrentDirectory
try {
    [Environment]::CurrentDirectory = $UnityIncludes
    foreach ($entry in [regex]::Matches($shader, '#pragma fragment (\w+)')) {
        [ReCamShaderTest]::Check($path, $entry.Groups[1].Value)
    }
} finally { [Environment]::CurrentDirectory = $before }
