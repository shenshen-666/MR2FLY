Shader "MR2FLY/UI/Peripheral Speed Blur"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI Texture", 2D) = "white" {}
        _Strength ("Blur Strength", Range(0,0.08)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            float _Strength;
            float4 _RotorViewRect;   // 第一人稱畫面範圍（UV），未設定時視為全螢幕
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
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 vr = _RotorViewRect.z > 0 ? _RotorViewRect : float4(0,0,1,1);
                float2 uv = (input.screenPos.xy/input.screenPos.w-vr.xy)/vr.zw;   // 換成第一人稱畫面內的 UV（場景色彩貼圖也只涵蓋這個範圍）
                clip(1-uv.x);
                float2 radial = uv-.5;
                // 內側保持透明，僅外圍約四分之一畫面逐漸出現模糊。
                float edge = smoothstep(.26,.49,max(abs(radial.x),abs(radial.y)));
                clip(edge-.001);
                half3 blurred = 0;
                [unroll] for (int i=0;i<8;i++)
                    blurred += SampleSceneColor(uv-radial*_Strength*edge*(i/7.0));
                return half4(blurred/8,edge*.65*saturate(_Strength*400));
            }
            ENDHLSL
        }
    }
}
