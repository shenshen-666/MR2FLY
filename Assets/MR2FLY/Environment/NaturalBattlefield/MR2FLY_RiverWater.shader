Shader "MR2FLY/URP/River Water"
{
    Properties
    {
        _ShallowColor ("Shallow Water", Color) = (0.08, 0.62, 0.58, 0.74)
        _DeepColor ("Deep Water", Color) = (0.015, 0.22, 0.34, 0.88)
        _FoamColor ("Shore Foam", Color) = (0.92, 0.98, 0.93, 0.96)
        _WaveHeight ("Wave Height", Range(0, 0.6)) = 0.16
        _WaveScale ("Wave Scale", Range(0.005, 0.2)) = 0.055
        _FlowSpeed ("Flow Speed", Range(0, 3)) = 0.95
        _FresnelPower ("Fresnel Power", Range(0.5, 8)) = 3.2
        _DepthRange ("Depth Color Range", Range(0.2, 12)) = 3.8
        _FoamDistance ("Shore Foam Distance", Range(0.05, 3)) = 1.2
        _FoamStrength ("Foam Strength", Range(0, 1.5)) = 1.0
        _Smoothness ("Highlight Smoothness", Range(0, 1)) = 0.9
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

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

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _FoamColor;
                float _WaveHeight;
                float _WaveScale;
                float _FlowSpeed;
                float _FresnelPower;
                float _DepthRange;
                float _FoamDistance;
                float _FoamStrength;
                float _Smoothness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 viewDirectionWS : TEXCOORD1;
                float4 screenPosition : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                float2 uv : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float RiverWave(float2 worldXZ, float time)
            {
                float2 scaled = worldXZ * _WaveScale;
                float primary = sin(dot(scaled, float2(0.82, 1.18)) + time * 1.35);
                float crossing = sin(dot(scaled, float2(-1.43, 0.57)) - time * 0.78);
                float ripple = sin(dot(scaled, float2(2.35, 1.74)) + time * 1.92);
                return (primary * 0.52 + crossing * 0.31 + ripple * 0.17) * _WaveHeight;
            }

            float2 RiverSlope(float2 worldXZ, float time)
            {
                float2 scaled = worldXZ * _WaveScale;
                float primary = cos(dot(scaled, float2(0.82, 1.18)) + time * 1.35);
                float crossing = cos(dot(scaled, float2(-1.43, 0.57)) - time * 0.78);
                float ripple = cos(dot(scaled, float2(2.35, 1.74)) + time * 1.92);
                float2 slope = primary * float2(0.82, 1.18) * 0.52;
                slope += crossing * float2(-1.43, 0.57) * 0.31;
                slope += ripple * float2(2.35, 1.74) * 0.17;
                return slope * (_WaveHeight * _WaveScale);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float time = _Time.y * _FlowSpeed;
                positionWS.y += RiverWave(positionWS.xz, time);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.viewDirectionWS = GetWorldSpaceNormalizeViewDir(positionWS);
                output.screenPosition = ComputeScreenPos(output.positionCS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float time = _Time.y * _FlowSpeed;
                float2 slope = RiverSlope(input.positionWS.xz, time);
                half3 normalWS = normalize(half3(-slope.x, 1.0, -slope.y));
                half3 viewDirectionWS = normalize(input.viewDirectionWS);

                float2 screenUV = input.screenPosition.xy / max(input.screenPosition.w, 0.0001);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float waterRawDepth = input.screenPosition.z / max(input.screenPosition.w, 0.0001);
                float waterEyeDepth = LinearEyeDepth(waterRawDepth, _ZBufferParams);
                float waterThickness = max(0.0, sceneEyeDepth - waterEyeDepth);
                float depthBlend = saturate(waterThickness / max(_DepthRange, 0.001));

                float movingRipple = sin(dot(input.positionWS.xz, float2(0.31, 0.47)) * _WaveScale * 9.0 +
                    time * 3.1) * 0.5 + 0.5;
                float primaryFlow = sin(input.uv.y * 82.0 - time * 4.2 + sin(input.uv.x * 16.0) * 0.65) * 0.5 + 0.5;
                float crossingFlow = sin(input.uv.y * 137.0 + input.uv.x * 29.0 - time * 6.4) * 0.5 + 0.5;
                float flowStreak = smoothstep(0.68, 0.96, primaryFlow * 0.68 + crossingFlow * 0.32);
                float depthFoam = saturate(1.0 - waterThickness / max(_FoamDistance, 0.001));
                depthFoam *= smoothstep(0.22, 0.82, movingRipple);
                float channelEdge = smoothstep(0.72, 0.98, abs(input.uv.x * 2.0 - 1.0));
                float edgePulse = sin(input.uv.y * 104.0 - time * 5.1 + input.uv.x * 13.0) * 0.5 + 0.5;
                float edgeFoam = channelEdge * smoothstep(0.52, 0.9, edgePulse) * 0.46;
                float foamMask = saturate(max(depthFoam, edgeFoam) * _FoamStrength);

                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirectionWS)), _FresnelPower);
                Light mainLight = GetMainLight();
                half diffuse = saturate(dot(normalWS, mainLight.direction)) * 0.3h + 0.7h;
                half3 halfDirection = normalize(mainLight.direction + viewDirectionWS);
                half specular = pow(saturate(dot(normalWS, halfDirection)), lerp(20.0h, 110.0h, _Smoothness));

                half3 color = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthBlend);
                color *= lerp(half3(0.84h, 0.88h, 0.9h), mainLight.color, diffuse * 0.55h);
                color += half3(0.08h, 0.2h, 0.18h) * flowStreak * (0.2h + (1.0h - depthBlend) * 0.38h);
                color = lerp(color, half3(0.56h, 0.75h, 0.82h), fresnel * 0.46h);
                color += mainLight.color * specular * (0.12h + _Smoothness * 0.4h);
                color = lerp(color, _FoamColor.rgb, saturate(foamMask));
                color = MixFog(color, input.fogFactor);

                half alpha = lerp(_ShallowColor.a, _DeepColor.a, depthBlend);
                alpha = saturate(alpha + fresnel * 0.08h + foamMask * _FoamColor.a * 0.34h);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
