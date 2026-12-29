// Smoke from chimneys, steam, dust and spray. The game lights them with the sun alone and never lays haze over them.
// This looks the same until _PlumeLight adds light from a grey sky or _PlumeHaze puts haze in front.
Shader "Hidden/CS1_Visuals/Plumes"
{
    Properties
    {
        _TintColor ("", Color) = (0.5, 0.5, 0.5, 0.5)
        _MainTex ("", 2D) = "white" {}
        _InvFade ("", Range(0.01, 3)) = 1
        _Lighting ("", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+1" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask RGB
        Cull Off ZWrite Off
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_particles
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D_float _CameraDepthTexture;
            float4 _MainTex_ST, _TintColor, _LightColor0;
            float _InvFade, _Lighting;
            // What the game tells its shaders about light, air and haze in every frame.
            float4 _AmbientColor, _BetaR, _BetaM, _MieConst, _MiePhase_g, _SunDir, _SkyMultiplier, _NightZenithColor, _NightHorizonColor;
            float4 _ColorCorrection, _FogParams0, _FogParams1;
            // Ours.
            float4 _PlumeLight;
            float _PlumeHaze;

            struct Corner { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Passed
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 haze : TEXCOORD1;
                float4 screen : TEXCOORD2;
            };

            // The same color as Mist.HazeColor, for any direction.
            float3 HazeColor(float3 view)
            {
                float air = 8 / _FogParams1.y, dust = 1.2 / _FogParams1.y, sun = dot(view, _SunDir.xyz);
                float3 night = _NightZenithColor.rgb * air;
                night *= 2 - night;
                float3 through = exp(-(_BetaR.rgb * air + _BetaM.rgb * dust));
                float3 light = _SkyMultiplier.x * (1 - through - through * night) + through * night;
                float shine = dust * _FogParams1.z * _MiePhase_g.x * pow(max(1e-4, _MiePhase_g.y - _MiePhase_g.z * sun), -1.5);
                float3 sum = light * (0.75 + shine * _MieConst.rgb / max(light.r, 1e-6)) * (1 + sun * sun) * _SkyMultiplier.y + night * _NightHorizonColor.rgb;
                return pow(max(0, (1 - exp(-sum)) * _ColorCorrection.x), _ColorCorrection.y);
            }

            // How much of it the haze hides, with the same start and the same height as the game's haze over the ground.
            float HazeShare(float3 at)
            {
                float way = distance(at, _WorldSpaceCameraPos);
                float start = 1 - exp(-_FogParams0.y * _FogParams0.w * saturate(way * _FogParams0.z - 1));
                return start * (1 - saturate(at.y * _FogParams1.x)) * (1 - exp(-_PlumeHaze * min(way, 1800) / 1800));
            }

            Passed vert(Corner v)
            {
                Passed o;
                float3 at = mul(unity_ObjectToWorld, float4(v.vertex.xyz, 1)).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                // The game's own light: the sky twice, and a fifth of the sun by its height.
                float3 light = 2 * _AmbientColor.rgb + _LightColor0.rgb * abs(_WorldSpaceLightPos0.y) * 0.2 + _PlumeLight.rgb;
                o.color = float4(v.color.rgb * lerp(1, light, _Lighting), v.color.a * 2);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.haze = float4(HazeColor(normalize(at - _WorldSpaceCameraPos)), HazeShare(at));
                o.screen = ComputeScreenPos(o.pos);
                o.screen.z = -mul(UNITY_MATRIX_V, float4(at, 1)).z;
                return o;
            }

            float4 frag(Passed i) : SV_Target
            {
                float4 c = i.color * _TintColor * tex2D(_MainTex, i.uv);
                #ifdef SOFTPARTICLES_ON
                float behind = LinearEyeDepth(tex2Dproj(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)).r);
                c.a *= saturate(_InvFade * (behind - i.screen.z));
                #endif
                c.rgb = lerp(c.rgb, i.haze.rgb, i.haze.a);
                return c;
            }
            ENDCG
        }
    }
}
