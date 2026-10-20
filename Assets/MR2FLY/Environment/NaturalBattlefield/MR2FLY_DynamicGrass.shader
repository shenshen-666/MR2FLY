Shader "MR2FLY/URP/Dynamic Grass"
{
    Properties
    {
        _BottomColor("根部顏色", Color) = (0.12, 0.28, 0.055, 1)
        _TopColor("尖端顏色", Color) = (0.38, 0.62, 0.16, 1)
        _DryColor("枯草混色", Color) = (0.48, 0.43, 0.16, 1)
        _BladeHeight("草葉高度", Float) = 0.86
        _BladeWidth("草葉寬度", Float) = 0.052
        _BladeVariation("外觀變化", Range(0, 0.8)) = 0.34
        _WindDirection("風向", Vector) = (0.82, 0.42, 0, 0)
        _WindSpeed("風速", Float) = 0.72
        _WindStrength("風力", Float) = 0.46
        _InteractionPosition("互動位置", Vector) = (0, 10000, 0, 0)
        _InteractionRadius("互動半徑", Float) = 4.2
        _InteractionHeight("互動高度", Float) = 3.2
        _InteractionStrength("互動強度", Float) = 1.65
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry+20"
        }

        Pass
        {
            Name "ForwardGrass"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct GrassInstance
            {
                float3 position;
                float seed;
                float3 normal;
                float grassWeight;
            };

            StructuredBuffer<GrassInstance> _GrassData;

            CBUFFER_START(UnityPerMaterial)
                half4 _BottomColor;
                half4 _TopColor;
                half4 _DryColor;
                float _BladeHeight;
                float _BladeWidth;
                float _BladeVariation;
                float4 _WindDirection;
                float _WindSpeed;
                float _WindStrength;
                float3 _InteractionPosition;
                float _InteractionRadius;
                float _InteractionHeight;
                float _InteractionStrength;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 rootOffset : TEXCOORD1;
                float4 color : COLOR;
                uint instanceID : SV_InstanceID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR0;
                half fogFactor : TEXCOORD0;
            };

            float Hash11(float value)
            {
                return frac(sin(value * 127.1 + 311.7) * 43758.5453);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                GrassInstance grass = _GrassData[input.instanceID];
                float clumpAngle = grass.seed * TWO_PI;
                float2 rotatedRoot = float2(
                    input.rootOffset.x * cos(clumpAngle) - input.rootOffset.y * sin(clumpAngle),
                    input.rootOffset.x * sin(clumpAngle) + input.rootOffset.y * cos(clumpAngle));
                grass.position.xz += rotatedRoot;
                grass.position.y -= dot(rotatedRoot, grass.normal.xz) / max(0.2, grass.normal.y);
                grass.seed = frac(grass.seed + input.color.r);
                float progress = saturate(input.uv.y);
                float progressSquared = progress * progress;

                float heightVariation = lerp(1.0 - _BladeVariation, 1.0 + _BladeVariation,
                                             Hash11(grass.seed + 0.17));
                float widthVariation = lerp(1.0 - _BladeVariation * 0.65,
                                            1.0 + _BladeVariation * 0.65,
                                            Hash11(grass.seed + 0.73));
                float height = _BladeHeight * heightVariation * lerp(0.42, 1.1, grass.grassWeight);
                float width = _BladeWidth * widthVariation * pow(max(0.001, 1.0 - progress), 0.62);

                float angle = grass.seed * TWO_PI;
                float3 surfaceUp = normalize(lerp(float3(0.0, 1.0, 0.0), grass.normal, 0.58));
                float3 randomForward = normalize(float3(cos(angle), 0.0, sin(angle)));
                float3 right = normalize(cross(surfaceUp, randomForward));
                float3 forward = normalize(cross(right, surfaceUp));
                float3 horizontal = right * input.positionOS.x + forward * input.positionOS.z;

                float phase = dot(grass.position.xz, float2(0.041, 0.029)) +
                              grass.seed * TWO_PI + _Time.y * _WindSpeed;
                float broadGust = sin(phase) * 0.62 +
                                  sin(phase * 0.47 + _Time.y * _WindSpeed * 0.38) * 0.38;
                float2 windDirection = normalize(_WindDirection.xy + float2(0.0001, 0.0001));
                float2 windOffset = windDirection * broadGust * _WindStrength * progressSquared;

                float2 away = grass.position.xz - _InteractionPosition.xz;
                float horizontalDistance = length(away);
                float verticalDistance = abs(grass.position.y - _InteractionPosition.y);
                float radialInfluence = 1.0 - smoothstep(0.0, max(0.001, _InteractionRadius), horizontalDistance);
                float verticalInfluence = 1.0 - smoothstep(0.0, max(0.001, _InteractionHeight), verticalDistance);
                float interaction = radialInfluence * verticalInfluence;
                float2 awayDirection = horizontalDistance > 0.001
                    ? away / horizontalDistance
                    : float2(cos(grass.seed * TWO_PI), sin(grass.seed * TWO_PI));
                float2 interactionOffset = awayDirection * interaction * _InteractionStrength * progressSquared;

                float2 naturalCurve = float2(cos(angle + 1.2), sin(angle + 1.2)) *
                                      (Hash11(grass.seed + 2.1) - 0.5) * 0.22 * progressSquared;
                float3 positionWS = grass.position + surfaceUp * (progress * height) + horizontal * width;
                positionWS.xz += windOffset + interactionOffset + naturalCurve;
                positionWS.y -= interaction * _InteractionStrength * 0.18 * progressSquared;

                float3 normalWS = normalize(lerp(surfaceUp,
                    float3(horizontal.x, 0.34, horizontal.z), 0.42));
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half diffuse = saturate(abs(dot(normalWS, mainLight.direction)) * 0.78h + 0.22h);
                half3 ambient = SampleSH(surfaceUp);

                half dryAmount = saturate((1.0h - grass.grassWeight) * 0.75h +
                                          (Hash11(grass.seed + 4.7) - 0.72h) * 0.45h);
                half3 baseColor = lerp(_BottomColor.rgb, _TopColor.rgb, progress);
                baseColor = lerp(baseColor, _DryColor.rgb, dryAmount);
                half colorVariation = lerp(0.82h, 1.12h, Hash11(grass.seed + 8.9));
                half3 lighting = ambient + mainLight.color * diffuse * mainLight.shadowAttenuation;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.color = baseColor * colorVariation * lighting;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(MixFog(input.color, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }
    }
}
