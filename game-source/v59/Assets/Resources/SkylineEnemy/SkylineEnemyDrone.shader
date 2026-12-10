Shader "Skyline/Enemy Drone"
{
    Properties
    {
        _MainTex ("Baked paint", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 _Color;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 n : TEXCOORD1; half3 view : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.view = _WorldSpaceCameraPos - mul(unity_ObjectToWorld,v.vertex).xyz;
                return o;
            }
            // one cheap key light and a cool sky, so the white armour reads against the night city
            fixed4 frag(v2f i) : SV_Target
            {
                half3 n = normalize(i.n), v = normalize(i.view);
                half3 light = normalize(half3(-.4,.75,-.5));
                fixed3 paint = tex2D(_MainTex,i.uv).rgb * _Color.rgb;
                half3 col = paint * (lerp(half3(.24,.25,.30),half3(.55,.62,.78),n.y*.5+.5)
                                     + saturate(dot(n,light))*half3(.78,.72,.64));
                col += pow(saturate(dot(reflect(-v,n),light)),22)*.22*saturate(paint.g*3);
                col += pow(1-saturate(dot(n,v)),3)*half3(.07,.10,.17);
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
