Shader "Battle/URP/Original Street Road"
{
    Properties
    {
        _MainTex ("Original road texture", 2D) = "white" {}
        _LightMap ("Original road lightmap", 2D) = "black" {}
        _Cube ("Original street reflections", Cube) = "" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Emission ("Original surface brightness", Range(0,2)) = .786
        _LightStrength ("Lightmap brightness", Range(0,2)) = .536
        _CubeStrength ("Reflection strength", Range(0,1)) = .19
        _Exposure ("Road exposure", Range(0,2)) = .9
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "OriginalStreetForward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_LightMap);
            SAMPLER(sampler_LightMap);
            TEXTURECUBE(_Cube);
            SAMPLER(sampler_Cube);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _LightMap_ST;
                half4 _Color;
                half _Emission;
                half _LightStrength;
                half _CubeStrength;
                half _Exposure;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 lightmapUV : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                // The original surface shader sampled its authored lightmap on UV0.
                output.lightmapUV = TRANSFORM_TEX(input.uv, _LightMap);
                output.fog = ComputeFogFactor(position.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                half4 surface = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half3 lightmap = SAMPLE_TEXTURE2D(_LightMap, sampler_LightMap, input.lightmapUV).rgb;
                half3 normal = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 reflection = SAMPLE_TEXTURECUBE(_Cube, sampler_Cube, reflect(-view, normal)).rgb;
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 diffuse = surface.rgb * (SampleSH(normal) + light.color *
                    saturate(dot(normal, light.direction)) * light.distanceAttenuation * light.shadowAttenuation);
                half3 emission = surface.rgb * _Emission + (reflection - surface.a) * _CubeStrength +
                    lightmap * _LightStrength / (max(surface.a, .05h) * 2);
                half3 color = max(0, diffuse + emission) * _Color.rgb * _Exposure;
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
