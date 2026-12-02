Shader "Battle/Atlas/Forged Metal"
{
    Properties
    {
        _BaseMap ("Artisan finish", 2D) = "white" {}
        _SurfaceMap ("Metal / polish / luminous engraving", 2D) = "white" {}
        [NoScaleOffset] _RestUV ("Rest pose projection", 2D) = "black" {}
        [HDR] _Inlay ("Inlay radiance", Color) = (1,.7,.4,1)
        [HideInInspector] _BaseColor ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Cutoff ("Cutoff", Float) = .5
        [HideInInspector] _Cull ("Cull", Float) = 2
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Surface ("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForgedVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            TEXTURE2D(_RestUV);
            TEXTURE2D(_SurfaceMap);
            SAMPLER(sampler_SurfaceMap);
            half4 _Inlay;
            void ForgeSurface(float2 uv, out SurfaceData surface)
            {
                InitializeStandardLitSurfaceData(uv, surface);
                half3 channels = SAMPLE_TEXTURE2D(_SurfaceMap, sampler_SurfaceMap, uv).rgb;
                surface.metallic = channels.r;
                surface.smoothness = channels.g;
                half sweep = pow(saturate(1-abs(frac(uv.x*.72 - _Time.y*.30)*2-1)), 8);
                surface.emission = _Inlay.rgb * channels.b * (1 + .95*sweep);
            }
            #define InitializeStandardLitSurfaceData ForgeSurface
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            Varyings ForgedVertex(Attributes input, uint index : SV_VertexID)
            {
                input.texcoord = LOAD_TEXTURE2D_LOD(_RestUV, uint2(index % 256u, index / 256u), 0).rg;
                return LitPassVertex(input);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
