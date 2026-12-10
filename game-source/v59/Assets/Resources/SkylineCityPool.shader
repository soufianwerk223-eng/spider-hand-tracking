Shader "Skyline/Street Pools"
{
    SubShader
    {
        Tags { "Queue"="Transparent+6" "RenderType"="Transparent" }
        Cull Back ZWrite Off
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct In { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Out
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Out vert(In v)
            {
                Out o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Out,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Out i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half2 centered=i.uv*2-1;
                half falloff=saturate(1-dot(centered,centered));
                half bright=falloff*falloff*falloff;
                half4 color=half4(half3(.24,.124,.053)*bright,0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,half4(0,0,0,0));
                return color;
            }
            ENDCG
        }
    }
}