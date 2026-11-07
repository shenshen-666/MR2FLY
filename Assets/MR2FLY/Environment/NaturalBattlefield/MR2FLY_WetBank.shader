Shader "MR2FLY/URP/Wet Bank"
{
    // 河岸濕泥帶：貼在地形上方的半透明帶，水邊深色濕泥（較亮的反光），往岸上漸淡回草地。
    // 頂點色 alpha 控制淡出，雜訊打散邊緣避免整齊的直線。
    Properties
    {
        _MudColor ("Wet Mud", Color) = (0.17, 0.14, 0.09, 1)
        _DryColor ("Damp Edge", Color) = (0.27, 0.23, 0.15, 1)
        [NoScaleOffset] _NoiseTex ("Noise", 2D) = "gray" {}
        _NoiseScale ("Noise Scale (m)", Float) = 2.5
        _WetSmoothness ("Wet Smoothness", Range(0, 1)) = 0.55
        _Opacity ("Opacity", Range(0, 1)) = 0.92
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "WetBankForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_NoiseTex); SAMPLER(sampler_NoiseTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _MudColor; half4 _DryColor; float _NoiseScale; float _WetSmoothness; float _Opacity;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; half4 color : COLOR; half fog : TEXCOORD3; };
            V Vert(A i)
            {
                V o; o.positionWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS); o.uv = i.uv; o.color = i.color; o.fog = ComputeFogFactor(o.positionCS.z); return o;
            }
            half4 Frag(V i) : SV_Target
            {
                half n = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.positionWS.xz / _NoiseScale).r;
                half n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, i.positionWS.xz / (_NoiseScale * 3.7)).r;
                half fade = saturate(i.color.a * 1.25 - (1.0 - n * n2 * 2.0) * 0.45);
                half wet = saturate(1.0 - i.uv.x / 1.2);                       // 越靠水越濕
                half3 albedo = lerp(_DryColor.rgb, _MudColor.rgb, wet) * (0.85 + 0.3 * n);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 normal = normalize(i.normalWS);
                half3 view = normalize(GetWorldSpaceViewDir(i.positionWS));
                half ndl = saturate(dot(normal, light.direction));
                half3 h = normalize(light.direction + view);
                half spec = pow(saturate(dot(normal, h)), lerp(8.0h, 90.0h, _WetSmoothness * wet)) * _WetSmoothness * wet * 0.35h;
                half3 color = albedo * (SampleSH(normal) + light.color * ndl * light.shadowAttenuation) + light.color * spec * light.shadowAttenuation;
                color = MixFog(color, i.fog);
                return half4(color, fade * _Opacity);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
