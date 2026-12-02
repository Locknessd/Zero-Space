Shader "Battle/Ultimate Portrait"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1,1,1,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [HideInInspector] _Cutoff ("Cutoff", Float) = 0
        [HideInInspector] _PortraitLight ("Key and intensity", Vector) = (-.72,.83,.76,1)
        [HideInInspector] _Kicker ("Contact light", Vector) = (0,0,0,0)
        [HideInInspector] _KickerColor ("Contact colour", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Cull [_Cull]
        Pass
        {
            Name "Portrait"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST, _BaseColor, _PortraitLight, _Kicker, _KickerColor;
            CBUFFER_END
            struct Input
            {
                float4 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 shadow : TEXCOORD3;
            };
            Output vert(Input v)
            {
                Output o;
                VertexPositionInputs pos = GetVertexPositionInputs(v.position.xyz);
                o.position = pos.positionCS;
                o.world = pos.positionWS;
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv,_BaseMap);
                o.shadow = GetShadowCoord(pos);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb * sqrt(saturate(_BaseColor.rgb));
                half3 n = normalize(i.normal), v = GetWorldSpaceNormalizeViewDir(i.world);
                half3 key = normalize(_PortraitLight.xyz);
                half nl = dot(n,key);
                half diffuse = smoothstep(-.4,.92,nl);
                half shadow = GetMainLight(i.shadow).shadowAttenuation;
                half3 illumination = half3(.21,.29,.39) + half3(1.45,1.28,1.12) * diffuse * lerp(.60,1,shadow);
                half grazing = pow(1-saturate(dot(n,v)), 2.6);
                half3 back = normalize(half3(-key.x,.65,-1));
                half rim = grazing * smoothstep(-.4,.8,dot(n,back));
                half shine = pow(saturate(dot(n,normalize(key+v))), 28) * .15;
                float3 delta = _Kicker.xyz-i.world;
                float d2 = dot(delta,delta);
                half bounce = _Kicker.w * saturate(.35+.65*dot(n,delta*rsqrt(max(.001,d2)))) / (1+4*d2);
                half3 lit = albedo*illumination + shine + rim*half3(.38,.67,1.02)
                    + (albedo+.18) * _KickerColor.rgb * bounce;
                return half4(lerp(albedo*.84,lit,saturate(_PortraitLight.w)),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
