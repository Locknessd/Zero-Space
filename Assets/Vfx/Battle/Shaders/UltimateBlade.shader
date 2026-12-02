Shader "Battle/Ultimate Blade"
{
    Properties
    {
        [HDR] _EdgeColor ("Cinematic stroke", Color) = (1,.45,.12,1)
        [HDR] _Inlay ("Weapon filament", Color) = (1,.74,.4,1)
    }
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
            half4 _EdgeColor, _Inlay;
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
                half wake = 1.0h - i.freshness;
                half fork = abs(x - (.81h - .19h*wake + .027h*sin(i.uv.y*44)));
                half hairline = (1-smoothstep(.009h, .009h+aa, fork)) * smoothstep(.1h,.62h,wake);
                half etch = pow(saturate(.5h+.5h*cos(78*x+24*i.uv.y)),12);
                half film = smoothstep(.14h,.84h,x)*(.11h + .12h*etch);
                half envelope = i.freshness * smoothstep(0,.055h,1-x+aa);
                half3 core = lerp(_EdgeColor.rgb, _Inlay.rgb, .68h) + half3(.74h,.72h,.66h);
                half3 radiance = film*_EdgeColor.rgb + filament*core*1.7h + hairline*_Inlay.rgb*.62h;
                return half4(radiance*envelope, saturate(film + filament + .38h*hairline)*envelope*.82h);
            }
            ENDCG
        }
    }
}
