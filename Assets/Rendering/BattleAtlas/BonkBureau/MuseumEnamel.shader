Shader "Battle/Bonk Bureau/Museum enamel"
{
    Properties
    {
        _BaseColor ("Pigment", Color) = (1,1,1,1)
        _Metallic ("Metal leaf", Range(0,1)) = 0.1
        _Smoothness ("Polish", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Metallic;
                half _Smoothness;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fog : TEXCOORD2;
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                Light main = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 key = normalize(float3(-0.62, 0.83, 0.63));
                float incidence = dot(n, key);
                float wrap = saturate((incidence + 0.24) / 1.24) * lerp(.72, 1, main.shadowAttenuation);
                float edge = pow(1.0 - saturate(dot(n, v)), 3.0);
                float gloss = pow(saturate(dot(n, normalize(v + key))), lerp(16.0, 96.0, _Smoothness));
                float sky = saturate(n.y * .5 + .5);
                float3 ambient = lerp(float3(.21,.24,.27),float3(.46,.49,.50),sky);
                float3 color = _BaseColor.rgb * (ambient + wrap * float3(.65,.57,.43));
                color += gloss * lerp(float3(.30,.29,.26), _BaseColor.rgb, _Metallic) * (.32 + _Smoothness);
                color += edge * float3(.23,.28,.28) * (.28 + _Metallic);
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
