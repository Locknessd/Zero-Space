Shader "Battle/Atlas/Water and Slag"
{
    Properties { [Toggle] _Molten ("Molten",Float)=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct In {float4 position:POSITION;};
            struct V {float4 clip:SV_POSITION;float3 world:TEXCOORD0;float fog:TEXCOORD1;};
            float _Molten;
            V vert(In v){V o;o.world=TransformObjectToWorld(v.position.xyz);o.clip=TransformWorldToHClip(o.world);o.fog=ComputeFogFactor(o.clip.z);return o;}
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*4375.5453);}
            float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
            half4 frag(V i):SV_Target
            {
                float2 p=i.world.xz;float t=_Time.y;
                half3 c;
                if (_Molten>.5) {
                    float2 f=p*float2(.65,1.3)+float2(-t*.065,0);
                    float n=noise(f+noise(f*1.9))+ .34*noise(f*4.8)+.15*noise(f*12);
                    float vein=pow(saturate(1-abs(n-.72)*4.4),2);
                    c=lerp(half3(.028,.012,.016),half3(.22,.039,.012),saturate(n*.73))+
                        vein*lerp(half3(.9,.12,.012),half3(3.3,1.0,.055),pow(vein,3));
                } else {
                    float drift=noise(float2(p.x*.74,p.y*3.1-t*.29));
                    float wave=sin(p.y*12+drift*7+t*.9)*.5+.5;
                    float lantern=pow(saturate(1-abs(frac(p.x/3+.5+drift*.13)-.5)*4.5),4);
                    c=lerp(half3(.012,.027,.048),half3(.032,.073,.11),drift)+half3(.56,.27,.086)*lantern*pow(wave,5);
                }
                return half4(MixFog(c,i.fog),1);
            }
            ENDHLSL
        }
    }
}
