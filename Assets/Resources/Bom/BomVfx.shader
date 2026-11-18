Shader "BOM/RuntimeVfx"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            struct Input
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float4 color : COLOR;
            };
            float4 _Tint;
            Output Vert(Input input)
            {
                Output output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.color = input.color * _Tint;
                return output;
            }
            half4 Frag(Output input) : SV_Target
            {
                return input.color;
            }
            ENDHLSL
        }
    }
}
