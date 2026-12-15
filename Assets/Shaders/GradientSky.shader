// Simple sky for the planet: a colour gradient from the horizon up, plus a sun disc.
// Used as the skybox material instead of Unity's procedural sky, whose colours are
// hard to steer towards a dusty orange Mars sky.
Shader "SpaceExplorer/GradientSky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.55, 0.42, 0.38, 1)
        _HorizonColor ("Horizon", Color) = (0.86, 0.62, 0.45, 1)
        _BottomColor ("Below horizon", Color) = (0.5, 0.3, 0.2, 1)
        _SunColor ("Sun", Color) = (1, 0.95, 0.85, 1)
        _SunDisc ("Sun size", Range(0.9, 1)) = 0.9985
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _TopColor;
            fixed4 _HorizonColor;
            fixed4 _BottomColor;
            fixed4 _SunColor;
            float _SunDisc;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                fixed4 c;
                if (d.y >= 0)
                {
                    c = lerp(_HorizonColor, _TopColor, pow(saturate(d.y), 0.5));
                }
                else
                {
                    c = lerp(_HorizonColor, _BottomColor, saturate(-d.y * 4));
                }
                float sun = dot(d, normalize(_WorldSpaceLightPos0.xyz));
                c.rgb += _SunColor.rgb * smoothstep(_SunDisc, _SunDisc + 0.0005, sun);
                c.rgb += _SunColor.rgb * 0.25 * pow(saturate(sun), 40);
                return c;
            }
            ENDCG
        }
    }
}
