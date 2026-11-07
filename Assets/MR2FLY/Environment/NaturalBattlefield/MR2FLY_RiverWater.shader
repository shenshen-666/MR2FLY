Shader "MR2FLY/URP/River Water"
{
    // 寫實河水：
    //  · 兩層法線沿河道流向捲動（大波＋細紋），以河道 UV 換算成公尺，轉彎處也順著流
    //  · 折射：取 Opaque 貼圖並依法線偏移，看得到水下河床與石頭
    //  · 吸收：依水深以 Beer–Lambert 衰減（淺處清、深處偏綠褐），散射色受光照
    //  · 反射：天空／反射探針，Schlick Fresnel（F0 = 0.02）
    //  · 太陽高光（GGX 近似）、主光陰影
    //  · 岸邊與石頭周圍依深度與雜訊產生泡沫，岸緣以深度做透明淡出
    Properties
    {
        [Header(Flow)]
        _RiverScale ("River UV To Meters (across, along)", Vector) = (17, 63, 0, 0)
        _FlowSpeed ("Flow Speed (m/s)", Range(0, 3)) = 0.8
        [NoScaleOffset][Normal] _NormalA ("Large Ripple Normal", 2D) = "bump" {}
        [NoScaleOffset][Normal] _NormalB ("Fine Ripple Normal", 2D) = "bump" {}
        _NormalTiling ("Normal Tiling (large m, fine m)", Vector) = (7, 2.2, 0, 0)
        _NormalStrength ("Normal Strength", Range(0, 2)) = 0.75
        _WaveHeight ("Vertex Wave Height", Range(0, 0.3)) = 0.03

        [Header(Optics)]
        _ScatterColor ("Scatter (Deep) Color", Color) = (0.06, 0.11, 0.08, 1)
        _ShallowTint ("Shallow Tint", Color) = (0.62, 0.66, 0.52, 1)
        _Absorption ("Absorption RGB (per m)", Vector) = (0.85, 0.38, 0.30, 0)
        _Turbidity ("Turbidity", Range(0, 2)) = 0.55
        _RefractionStrength ("Refraction Strength", Range(0, 0.2)) = 0.045
        _Smoothness ("Smoothness", Range(0, 1)) = 0.93
        _ReflectionStrength ("Reflection Strength", Range(0, 1.5)) = 1.0

        [Header(Foam and Edge)]
        [NoScaleOffset] _FoamTex ("Foam Noise", 2D) = "gray" {}
        _FoamColor ("Foam Color", Color) = (0.86, 0.88, 0.84, 1)
        _FoamDistance ("Shore Foam Distance (m)", Range(0.05, 3)) = 0.6
        _FoamStrength ("Foam Strength", Range(0, 2)) = 0.85
        _EdgeFade ("Shore Edge Fade (m)", Range(0.01, 2)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "RiverWaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NormalA); SAMPLER(sampler_NormalA);
            TEXTURE2D(_NormalB); SAMPLER(sampler_NormalB);
            TEXTURE2D(_FoamTex); SAMPLER(sampler_FoamTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _RiverScale;
                float _FlowSpeed;
                float4 _NormalTiling;
                float _NormalStrength;
                float _WaveHeight;
                half4 _ScatterColor;
                half4 _ShallowTint;
                float4 _Absorption;
                float _Turbidity;
                float _RefractionStrength;
                float _Smoothness;
                float _ReflectionStrength;
                half4 _FoamColor;
                float _FoamDistance;
                float _FoamStrength;
                float _EdgeFade;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPosition : TEXCOORD1;
                float2 riverPos : TEXCOORD2;    // 公尺：x 橫跨河道、y 沿流向
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float2 riverPos = input.uv * _RiverScale.xy;
                float t = _Time.y * _FlowSpeed;
                // 很小的起伏：沿流向的長波＋斜向短波
                positionWS.y += (sin(riverPos.y * 0.45 - t * 1.3 + riverPos.x * 0.2) * 0.6 + sin(riverPos.y * 1.3 + riverPos.x * 0.9 - t * 2.1) * 0.4) * _WaveHeight;
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.screenPosition = ComputeScreenPos(o.positionCS);
                o.riverPos = riverPos;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            // 以螢幕空間導數建立河道座標的切線框架（不需要網格切線）
            half3 PerturbNormal(float3 positionWS, float2 riverPos, half3 normalTS)
            {
                float3 dpdx = ddx(positionWS), dpdy = ddy(positionWS);
                float2 duvdx = ddx(riverPos), duvdy = ddy(riverPos);
                float3 n = float3(0, 1, 0);
                float3 dp2perp = cross(dpdy, n), dp1perp = cross(n, dpdx);
                float3 t = dp2perp * duvdx.x + dp1perp * duvdy.x;
                float3 b = dp2perp * duvdx.y + dp1perp * duvdy.y;
                float invmax = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-12));
                return normalize(t * invmax * normalTS.x + b * invmax * normalTS.y + n * normalTS.z);
            }

            half4 Frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float t = _Time.y * _FlowSpeed;
                float2 rp = input.riverPos;
                // 兩層法線：都順流（-y 方向往下游），速度與方向略有差異避免重複感
                float2 uvA = rp / _NormalTiling.x + float2(0.03 * sin(t * 0.07), t / _NormalTiling.x);
                float2 uvB = rp / _NormalTiling.y + float2(0.11, t * 1.35 / _NormalTiling.y);
                float2 uvC = rp / (_NormalTiling.y * 0.63) + float2(t * 0.08, t * 0.9 / (_NormalTiling.y * 0.63));
                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalA, sampler_NormalA, uvA), _NormalStrength);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, uvB), _NormalStrength * 0.8);
                half3 nC = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalB, sampler_NormalB, uvC.yx), _NormalStrength * 0.45);
                half3 normalTS = normalize(half3(nA.xy + nB.xy + nC.xy, nA.z * nB.z * nC.z));
                half3 normalWS = PerturbNormal(input.positionWS, rp, normalTS);
                if (!isFrontFace) normalWS = -normalWS;
                half3 viewWS = normalize(GetWorldSpaceViewDir(input.positionWS));

                // ── 水深 ──
                float2 screenUV = input.screenPosition.xy / max(input.screenPosition.w, 1e-4);
                float waterEye = LinearEyeDepth(input.screenPosition.z / max(input.screenPosition.w, 1e-4), _ZBufferParams);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float thickness = max(0.0, sceneEye - waterEye);
                float verticalDepth = thickness * saturate(viewWS.y + 0.15);

                // ── 折射：偏移後若取到水面前方的物體，退回原座標 ──
                float2 offset = normalWS.xz * _RefractionStrength * saturate(thickness * 0.6);
                float2 refractUV = screenUV + offset;
                float refractEye = LinearEyeDepth(SampleSceneDepth(refractUV), _ZBufferParams);
                if (refractEye < waterEye) { refractUV = screenUV; refractEye = sceneEye; }
                float refractThickness = max(0.0, refractEye - waterEye);
                half3 sceneColor = SampleSceneColor(refractUV);

                // ── 吸收與散射 ──
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half shadow = mainLight.shadowAttenuation;
                half3 ambient = SampleSH(half3(0, 1, 0));
                half3 transmittance = exp(-_Absorption.rgb * refractThickness * (0.6 + _Turbidity));
                half3 scatter = _ScatterColor.rgb * (ambient + mainLight.color * saturate(mainLight.direction.y) * (0.35 + 0.65 * shadow));
                half3 underwater = sceneColor * _ShallowTint.rgb * transmittance + scatter * (1.0 - transmittance);

                // ── 反射（天空／反射探針）與 Fresnel ──
                half NdotV = saturate(dot(normalWS, viewWS));
                half fresnel = 0.02h + 0.98h * pow(1.0h - NdotV, 5.0h);
                half perceptualRoughness = 1.0h - _Smoothness;
                half3 reflectDir = reflect(-viewWS, normalWS);
                reflectDir.y = abs(reflectDir.y);       // 水面不反射地面下方
                // 場景沒有烘焙反射探針時，以天空環境光（球諧）補上天空反射色，避免水面發黑
                half3 probe = GlossyEnvironmentReflection(reflectDir, perceptualRoughness, 1.0h);
                half3 sky = SampleSH(reflectDir) * 1.15h;
                half3 reflection = max(probe, sky) * _ReflectionStrength;
                half3 color = lerp(underwater, reflection, fresnel);

                // ── 太陽高光（GGX）──
                half3 h = normalize(mainLight.direction + viewWS);
                half NdotH = saturate(dot(normalWS, h));
                half roughness = max(perceptualRoughness * perceptualRoughness, 0.02h);
                half a2 = roughness * roughness;
                half d = NdotH * NdotH * (a2 - 1.0h) + 1.0h;
                half ggx = a2 / (PI * d * d + 1e-4h);
                color += mainLight.color * shadow * ggx * fresnel * saturate(dot(normalWS, mainLight.direction)) * 0.9h;

                // ── 泡沫：岸邊、石頭周圍（水淺處）＋雜訊破碎 ──
                float shore = saturate(1.0 - verticalDepth / _FoamDistance);
                half foamNoise = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, rp / 1.8 + float2(0, t / 1.8)).r;
                half foamNoise2 = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, rp / 4.1 + float2(0.5, t * 0.7 / 4.1)).r;
                half foam = saturate((shore * 1.35 - (1.0 - foamNoise * foamNoise2 * 1.6)) * 3.0) * _FoamStrength;
                half3 foamLit = _FoamColor.rgb * (ambient + mainLight.color * (0.4 + 0.6 * shadow) * saturate(mainLight.direction.y));
                color = lerp(color, foamLit, saturate(foam));

                color = MixFog(color, input.fogFactor);
                half alpha = saturate(verticalDepth / _EdgeFade);   // 岸緣柔和淡出
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
