Shader "Battle/Tideworks/Estuary"
{
    Properties
    {
        _BasinColor ("Deep water", Color) = (.026,.071,.089,1)
        _Cube ("Quayside reflection", Cube) = "grey" {}
        _Sky ("Open water reflection", Cube) = "grey" {}
        _SkyRotation ("Sky rotation", Float) = 0
        _SkyExposure ("Sky exposure", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURECUBE(_Cube); SAMPLER(sampler_Cube);
            TEXTURECUBE(_Sky); SAMPLER(sampler_Sky);
            CBUFFER_START(UnityPerMaterial)
                half4 _BasinColor;
                float _SkyRotation, _SkyExposure;
            CBUFFER_END
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
            };
            Varyings Vertex(float4 position : POSITION)
            {
                Varyings o;
                o.world=TransformObjectToWorld(position.xyz);
                o.position=TransformWorldToHClip(o.world);
                return o;
            }
            half4 Fragment(Varyings i) : SV_Target
            {
                float2 p=i.world.xz;
                float t=_Time.y;
                float waveFade=1-smoothstep(.10,1.3,length(fwidth(p)));
                float swell=sin(dot(p,float2(.32,1.75))+t*.72);
                float crosswind=sin(dot(p,float2(1.85,-2.48))-t*1.07);
                float ripples=cos(dot(p,float2(.52,6.1))+swell*.9+t*1.65);
                half3 n=normalize(half3(.036*crosswind+.016*swell,1,.064*swell+.032*ripples*waveFade));
                half3 eye=GetWorldSpaceNormalizeViewDir(i.world);
                float3 ray=reflect(-eye,n);
                float distanceFromQuay=distance(i.world.xz,float2(0,-3.8));
                half openSea=smoothstep(15,48,distanceFromQuay);
                float sn,cs;
                sincos(radians(_SkyRotation),sn,cs);
                float3 skyRay=float3(cs*ray.x+sn*ray.z,ray.y,-sn*ray.x+cs*ray.z);
                half3 sky=SAMPLE_TEXTURECUBE_LOD(_Sky,sampler_Sky,skyRay,1.6).rgb*_SkyExposure;
                half3 local=SAMPLE_TEXTURECUBE_LOD(_Cube,sampler_Cube,ray,1.3).rgb;
                half fresnel=.035+.965*pow(1-saturate(dot(eye,n)),4.5);
                half3 surface=lerp(_BasinColor.rgb,lerp(local,sky,openSea),fresnel);
                Light sun=GetMainLight();
                half glint=pow(saturate(dot(n,normalize(eye+sun.direction))),200);
                surface+=sun.color*glint*.45;
                half fog=ComputeFogFactorZ0ToFar(max(0,-TransformWorldToView(i.world).z-_ProjectionParams.y));
                return half4(lerp(MixFog(surface,fog),surface,openSea),1);
            }
            ENDHLSL
        }
    }
}
