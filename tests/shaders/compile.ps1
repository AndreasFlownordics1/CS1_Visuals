# Compiles every pass of our shaders with the DirectX compiler in Windows. Finds errors before Unity is needed.
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class Fx {
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr size, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr errors);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DDisassemble(IntPtr p, IntPtr size, uint f, string c, out IntPtr text);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Get(IntPtr self);
    static IntPtr Call(IntPtr blob, int slot) { IntPtr v = Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), slot * IntPtr.Size); return ((Get)Marshal.GetDelegateForFunctionPointer(v, typeof(Get)))(blob); }
    static string Text(IntPtr blob) { return blob == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(Call(blob, 3)); }
    public static string Compile(string src, string entry, string target, out bool ok) {
        byte[] b = Encoding.ASCII.GetBytes(src); IntPtr code, errors, text;
        int hr = D3DCompile(b, (IntPtr)b.Length, "pass", IntPtr.Zero, IntPtr.Zero, entry, target, 0x1000 | 0x8000, 0, out code, out errors);
        ok = hr >= 0; string s = Text(errors);
        if (ok) { D3DDisassemble(Call(code, 3), Call(code, 4), 0, null, out text); foreach (string l in Text(text).Split('\n')) if (l.Contains("Approximately")) s += l.Trim(); }
        return s; } }
'@
$unity = @'
#define sampler2D Texture2D
#define sampler2D_float Texture2D
#define sampler2D_half Texture2D
SamplerState s0;
float4 tex2Dlod(Texture2D t, float4 p) { return t.SampleLevel(s0, p.xy, p.w); }
float4 tex2D(Texture2D t, float2 p) { return t.Sample(s0, p); }
#define samplerCUBE TextureCube
float4 texCUBElod(TextureCube t, float4 p) { return t.SampleLevel(s0, p.xyz, p.w); }
float4 texCUBE(TextureCube t, float3 p) { return t.Sample(s0, p); }
float4 tex2Dproj(Texture2D t, float4 p) { return t.Sample(s0, p.xy / p.w); }
#define UNITY_PROJ_COORD(a) a
#define TRANSFORM_TEX(uv, name) ((uv) * name##_ST.xy + name##_ST.zw)
float4x4 unity_ObjectToWorld, unity_MatrixVP, unity_MatrixV, glstate_matrix_projection; float4 _ProjectionParams, _WorldSpaceLightPos0; float3 _WorldSpaceCameraPos;
#define UNITY_MATRIX_V unity_MatrixV
#define UNITY_MATRIX_P glstate_matrix_projection
float4 UnityObjectToClipPos(float4 p) { return mul(unity_MatrixVP, mul(unity_ObjectToWorld, float4(p.xyz, 1))); }
float4 ComputeScreenPos(float4 p) { return float4(p.x * 0.5 + p.w * 0.5, p.y * _ProjectionParams.x * 0.5 + p.w * 0.5, p.zw); }
float4 _ZBufferParams; float LinearEyeDepth(float z) { return 1.0 / (_ZBufferParams.z * z + _ZBufferParams.w); }
float Linear01Depth(float z) { return 1.0 / (_ZBufferParams.x * z + _ZBufferParams.y); }
struct v2f_img { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
#define UNITY_REVERSED_Z 1
#define UNITY_DECLARE_SHADOWMAP(name) Texture2D name; SamplerComparisonState sampler##name
#define UNITY_SAMPLE_SHADOW(name, at) name.SampleCmpLevelZero(sampler##name, (at).xy, (at).z)
float4x4 unity_CameraInvProjection, unity_CameraToWorld, unity_WorldToShadow[4];
float4 unity_ShadowSplitSpheres[4], unity_ShadowSplitSqRadii, _LightSplitsFar, _LightShadowData;
'@
$root = Resolve-Path "$PSScriptRoot\..\.."
$core = Get-Content "$root\shaders\Core.cginc" -Raw
$air = Get-Content "$root\shaders\Air.cginc" -Raw
$failed = 0
foreach ($file in Get-ChildItem "$root\shaders\*.shader") {
    $text = Get-Content $file.FullName -Raw
    $shared = [regex]::Match($text, '(?s)CGINCLUDE(.*?)ENDCG').Groups[1].Value
    $n = 0
    foreach ($m in [regex]::Matches($text, '(?s)CGPROGRAM(.*?)ENDCG')) {
        $code = $m.Groups[1].Value
        $src = ($shared + $code) -replace '#pragma.*', '' -replace '#include "UnityCG.cginc"', $unity
        $src = $src.Replace('#include "Core.cginc"', $core).Replace('#include "Air.cginc"', $air)
        $model = if (($shared + $code) -match '#pragma target 5.0') { '5_0' } else { '4_0' }
        $kinds = @(, @('frag', "ps_$model", '', ''))
        if ($code -match '#pragma vertex vert\s') { $kinds += , @('vert', "vs_$model", '', '') }
        if ($code -match 'multi_compile_particles') { $kinds += , @('frag', "ps_$model", "#define SOFTPARTICLES_ON`n", ' soft') }
        if ($code -match 'multi_compile_shadowcollector') {
            $kinds += , @('frag', "ps_$model", "#define SHADOWS_SPLIT_SPHERES`n", ' stable')
            $kinds += , @('frag', "ps_$model", "#define SHADOWS_SINGLE_CASCADE`n", ' single')
        }
        foreach ($kind in $kinds) {
            $ok = $false
            $out = [Fx]::Compile($kind[2] + $src, $kind[0], $kind[1], [ref]$ok)
            if (-not $ok -or $out -match 'warning') { $failed++ }
            Write-Output "$($file.BaseName) pass $n $($kind[0])$($kind[3]) : $(if ($ok) { 'OK' } else { 'FAILED' }) $out"
        }
        $n++
    }
}
exit $failed
