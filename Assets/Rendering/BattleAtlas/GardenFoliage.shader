Shader "Battle/Atlas/Garden Foliage"
{
    Properties { _BaseMap ("Sprig and opacity",2D)="white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap);SAMPLER(sampler_BaseMap);
            struct A{float3 position:POSITION;float2 uv:TEXCOORD0;};
            struct V{float4 clip:SV_POSITION;float2 uv:TEXCOORD0;float fog:TEXCOORD1;float tint:TEXCOORD2;};
            V vert(A v){V o;float3 p=TransformObjectToWorld(v.position);p.x+=sin(p.z*1.4+p.x*.4+_Time.y*.9)*.028*v.uv.y;
                o.clip=TransformWorldToHClip(p);o.uv=v.uv;o.fog=ComputeFogFactor(o.clip.z);o.tint=.64+.24*sin(p.y*1.3+p.x*.8);return o;}
            half4 frag(V i):SV_Target {half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);clip(c.a-.32);
                return half4(MixFog(c.rgb*i.tint*(.78+.48*GetMainLight().color),i.fog),1);}
            ENDHLSL
        }
    }
}
