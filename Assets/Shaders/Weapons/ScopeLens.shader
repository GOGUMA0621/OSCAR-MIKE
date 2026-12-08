// 배율 조준경 접안 렌즈: 보조 카메라가 그린 확대 영상(_MainTex) + 레티클 + 테두리 비네트.
// 렌즈 모양은 메시가 정한다 (ScopeLensShape: 다각형 또는 모델 형상). UV 는 렌즈를 감싸는 정사각형 기준.
// 정점 색 R = 테두리까지 비율 (중심 0 → 테두리 1, 다각형 모양 그대로 보간), G = 비네트 시작.
// _Visibility 0 = 조준하지 않음(어두운 유리), 1 = 완전 조준. ScopeLensView 가 MaterialPropertyBlock 으로 설정한다.
Shader "OSCAR-MIKE/ScopeLens"
{
    Properties
    {
        _MainTex ("Scope View", 2D) = "black" {}
        _Reticle ("Reticle (alpha)", 2D) = "black" {}
        _ReticleColor ("Reticle Color", Color) = (0.02, 0.02, 0.02, 1)
        _GlassColor ("Glass Color (not aiming)", Color) = (0.08, 0.12, 0.14, 1)
        _Visibility ("Visibility", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Lens"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_Reticle);
            SAMPLER(sampler_Reticle);

            CBUFFER_START(UnityPerMaterial)
                half4 _ReticleColor;
                half4 _GlassColor;
                half _Visibility;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half2 edge : TEXCOORD1; };

            Varyings vert (Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.edge = i.color.rg;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 view = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                // 렌즈 테두리로 갈수록 어둡게 (아이박스 느낌) — 메시 모양을 그대로 따른다
                half edge = 1.0 - smoothstep(min(i.edge.g, 0.999), 1.0, i.edge.r);
                half3 col = lerp(_GlassColor.rgb, view * edge, _Visibility);
                half reticle = SAMPLE_TEXTURE2D(_Reticle, sampler_Reticle, i.uv).a * _Visibility;
                col = lerp(col, _ReticleColor.rgb, reticle * _ReticleColor.a);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
