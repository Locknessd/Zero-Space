Shader "Battle/Ultimate Energy"
{
    SubShader
    {
        Tags { "Queue"="Transparent+32" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Output { float4 vertex : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Output vert(Input i)
            {
                Output o;
                o.vertex = UnityObjectToClipPos(i.vertex);
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                if (i.uv.y < -1) return half4(i.color.rgb * i.color.a, i.color.a);
                if (i.uv.y > 2)
                {
                    float2 p = float2(i.uv.x, i.uv.y - 4);
                    half falloff = saturate(1 - length(p));
                    half core = pow(falloff, 12);
                    half3 glare = lerp(i.color.rgb * 1.7, half3(2.5, 2.45, 2.3), core);
                    half alpha = falloff * falloff * i.color.a;
                    return half4(glare * alpha, alpha * .45);
                }
                half x = abs(i.uv.x);
                half core = 1 - smoothstep(.02, .18, x);
                half halo = 1 - smoothstep(.24, 1, x);
                half3 hue = i.color.rgb * lerp(.32, 1.65, halo);
                half alpha = halo * i.color.a;
                return half4((hue + half3(2.1, 1.75, 1.45) * core) * alpha, alpha * .65);
            }
            ENDCG
        }
    }
}
