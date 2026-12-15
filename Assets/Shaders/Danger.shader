// Red edge around the view when an alien is close. Drawn on the inside of a small
// sphere around the head: the middle of the view stays clear and the edges turn red,
// more and further in as _Amount goes from 0 to 1. Uses the position on screen (each
// eye's own image in VR).
Shader "SpaceExplorer/Danger"
{
    Properties
    {
        _Color ("Color", Color) = (0.55, 0.0, 0.0, 1)
        _Amount ("Amount", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Overlay+5" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Amount;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // r is 0 in the middle of the view (of each eye), 1 at the middle of
                // each side and about 1.4 in the corners.
                float2 uv = i.screen.xy / i.screen.w;
                float r = length(uv - 0.5) * 2.0;
                float edge = smoothstep(lerp(1.15, 0.5, _Amount), lerp(1.5, 1.0, _Amount), r);
                fixed4 col = _Color;
                col.a = edge * saturate(_Amount * 1.6);
                return col;
            }
            ENDCG
        }
    }
}
