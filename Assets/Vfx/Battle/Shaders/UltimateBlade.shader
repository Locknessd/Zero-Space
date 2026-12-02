Shader "Battle/Ultimate Blade"
{
    Properties { [HDR] _EdgeColor ("Stroke colour", Color) = (1,.45,.12,1) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+30" }
        Blend One OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _EdgeColor;
            struct Input
            {
                float4 position : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half freshness : TEXCOORD1;
            };
            Output vert(Input v)
            {
                Output o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.freshness = saturate(v.color.a * 1.65);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half x = i.uv.x;
                half aa = max(.012, fwidth(x));
                half filament = 1 - smoothstep(.016, .016 + aa, abs(x - .94));
                half caustic = pow(saturate(1 - abs(x - .73 - .045*sin(i.uv.y*32)) * 13), 3);
                half body = smoothstep(.06,.85,x) * (.11 + .13*sin(18*x - i.uv.y*38));
                half edge = saturate(filament + .53 * caustic);
                half opacity = saturate(body + edge) * i.freshness * smoothstep(0,.08,1-x+aa);
                half3 light = _EdgeColor.rgb * (1.3 + edge * 1.8) + filament * .85;
                return half4(light * opacity, opacity * .80);
            }
            ENDCG
        }
    }
}
