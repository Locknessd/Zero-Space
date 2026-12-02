Shader "Battle/Tideworks/Rainwashed Quay"
{
    Properties
    {
        _BaseMap ("Concrete albedo", 2D) = "white" {}
        _BaseColor ("Concrete tint", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Aggregate normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 1
        _MetallicGlossMap ("Metallic, occlusion, smoothness", 2D) = "white" {}
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = 1
        _Smoothness ("Dry smoothness", Range(0,1)) = 0.6
        [NoScaleOffset] _WaterFilm ("Surface water coverage", 2D) = "black" {}
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Surface ("Surface", Float) = 0
        [HideInInspector] _Cutoff ("Cutoff", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #define _NORMALMAP 1
            #define _METALLICSPECGLOSSMAP 1
            #define _OCCLUSIONMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_WaterFilm);
            SAMPLER(sampler_WaterFilm);

            void InitializeQuaySurface(float2 uv, out SurfaceData surface)
            {
                InitializeStandardLitSurfaceData(uv, surface);
                // The continuous slab UVs run west and north at 0.54 tiles per metre.
                float2 filmUV = uv / (0.54 * float2(-36.0, 8.79)) + float2(0.5, 3.805 / 8.79);
                half depth = SAMPLE_TEXTURE2D(_WaterFilm, sampler_WaterFilm, filmUV).r;
                half film = smoothstep(0.49h, 0.76h, depth);
                surface.albedo *= lerp(1.0h, 0.42h, depth);
                surface.smoothness = lerp(surface.smoothness, 0.91h, film);
                surface.normalTS = normalize(lerp(surface.normalTS, half3(0,0,1), film * 0.96h));
            }
            #define InitializeStandardLitSurfaceData InitializeQuaySurface
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/Meta"
    }
}
