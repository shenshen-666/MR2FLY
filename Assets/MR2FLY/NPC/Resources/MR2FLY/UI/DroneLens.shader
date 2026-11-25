Shader "MR2FLY/UI/Drone Lens"
{
    // 無人機光學鏡頭覆蓋層：邊緣暗角、橫向掃描線與淡藍色調。
    // 只疊加半透明顏色，不讀取場景畫面，因此不增加額外的畫面複製成本。
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _LensRadius ("Lens Radius (screen heights)", Range(0.5,1.2)) = 0.84
        _Tint ("Tint", Color) = (0.55,0.82,1,1)
        _TintAlpha ("Tint Alpha", Range(0,0.4)) = 0.05
        _ScanStrength ("Scanline Strength", Range(0,0.3)) = 0.06
        _ScanSpacing ("Scanline Spacing (px)", Range(2,8)) = 3
        _Vignette ("Inner Vignette", Range(0,1)) = 0.38
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _LensRadius, _TintAlpha, _ScanStrength, _ScanSpacing, _Vignette;
            half4 _Tint;
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float4 screenPos : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }
            // 預乘透明度的「疊在上方」合成。
            // 第一人稱畫面在螢幕上的範圍（UV：x、y、寬、高），由 MR2FLYBattlefieldUI 設定；未設定時視為全螢幕
            float4 _RotorViewRect;
            float4 ViewRect() { return _RotorViewRect.z > 0 ? _RotorViewRect : float4(0,0,1,1); }
            void Over(inout half4 dst,half3 rgb,half a) { dst.rgb = rgb*a+dst.rgb*(1-a); dst.a = a+dst.a*(1-a); }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.screenPos.xy/input.screenPos.w;
                float4 vr = ViewRect();
                float2 p = ((uv-vr.xy)/vr.zw-.5)*float2(_ScreenParams.x*vr.z/(_ScreenParams.y*vr.w),1);   // 以第一人稱畫面中心為圓心
                float r = length(p);
                float R = _LensRadius;
                half4 c = 0;
                Over(c,_Tint.rgb,_TintAlpha);
                Over(c,half3(.012,.013,.014),_Vignette*smoothstep(R*.55,R,r));   // 中性暗角（原本偏藍）
                float scanRow = .5+.5*cos(uv.y*_ScreenParams.y*6.2831853/_ScanSpacing);
                Over(c,half3(.08,.08,.08),_ScanStrength*scanRow);
                return c;
            }
            ENDHLSL
        }
    }
}
