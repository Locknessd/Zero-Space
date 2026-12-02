Shader "Battle/HUD/Etched Gauge"
{
    Properties
    {
        [PerRendererData] _MainTex ("UI texture", 2D) = "white" {}
        _StencilComp ("Stencil comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil operation", Float) = 0
        _StencilWriteMask ("Stencil write mask", Float) = 255
        _StencilReadMask ("Stencil read mask", Float) = 255
        _ColorMask ("Color mask", Float) = 15
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct V {float4 pos:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; float4 state:TEXCOORD1;};
            struct F {float4 pos:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; float4 state:TEXCOORD1;};
            F vert(V v)
            {
                F o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = v.uv;
                o.state = v.state;
                o.color = v.color;
                return o;
            }
            half4 frag(F i):SV_Target
            {
                float2 uv = i.uv;
                float amount=i.state.x, echo=i.state.y, energy=i.state.z, pulse=i.state.w;
                float slope=lerp(.018,.025,energy);
                float u=(uv.x-slope*uv.y)/(1-slope);
                clip(min(u,1-u));
                float aa=max(fwidth(u),.0003);
                float fill=1-smoothstep(amount-aa,amount+aa,u);
                float edge=1-smoothstep(.001, .006+aa,abs(u-amount));
                float chip=(1-smoothstep(echo-aa,echo+aa,u))*(1-fill);
                float critical=(1-energy)*step(.00001,amount)*step(amount,.23);
                float warn=critical*(.55+.45*sin(_Time.y*6.2));
                float heal=saturate(-pulse);
                half3 ink=lerp(i.color.rgb,half3(.47,1,.66),heal);
                ink=lerp(ink,half3(1,.19,.18),critical*.85);
                float bevel=.64+.30*uv.y+.15*smoothstep(.57,.62,uv.y);
                float sweep=pow(saturate(1-abs(frac(u*.79-_Time.y*.17)*2-1)),19);
                float seg=frac(u*lerp(5,4,energy));
                float cut=(1-smoothstep(.009,.015+aa,seg))*step(.005,u)*step(u,.99);
                half3 track=half3(.064,.086,.11)+(uv.y*.038)+.018*step(.5,frac(u*90+uv.y));
                half3 color=lerp(track,ink*bevel+sweep*ink*(.10+.22*energy),fill);
                color=lerp(color,half3(.99,.71,.49),chip*.88);
                color*=1-cut*lerp(.31,.70,energy);
                float thread=smoothstep(.82,.91,uv.y)+.4*(1-smoothstep(.06,.12,uv.y));
                color+=fill*(thread*(ink+.24)*.32+warn*.12);
                float specks=pow(saturate(cos(u*99+uv.y*12-_Time.y*12)),19);
                color+=energy*fill*specks*pow(saturate(1-abs(uv.y-.57)*2),4)*(.12+.32*max(pulse,0));
                color+=edge*step(.001,amount)*(ink+.35)*.5;
                float restored = fill*smoothstep(echo-aa,echo+aa,u)*heal;
                color=lerp(color,half3(.68,1,.79),restored*.78);
                float primed=energy*step(.9999,amount);
                color+=primed*(.5+.5*sin(_Time.y*6.1))*thread*(ink+.2)*.46;
                color+=max(pulse,0)*(.38*fill+.16*chip);
                return half4(color,i.color.a);
            }
            ENDCG
        }
    }
}
