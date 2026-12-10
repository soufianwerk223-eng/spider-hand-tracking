Shader "Skyline/Hit Flash"
{
    Properties { _Strength ("Strength", Range(0,1)) = 0 }
    SubShader
    {
        Tags { "Queue"="Overlay+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            half _Strength;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            // red only round the edge of your view; the middle stays clear
            fixed4 frag(v2f i) : SV_Target
            {
                float away = acos(clamp(normalize(i.dir).z,-1,1));
                return fixed4(.75,.03,.02,smoothstep(.50,1.0,away)*_Strength);
            }
            ENDCG
        }
    }
}
