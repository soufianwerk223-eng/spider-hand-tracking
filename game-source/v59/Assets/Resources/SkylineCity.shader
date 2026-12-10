Shader "Skyline/City"
{
    Properties
    {
        _Color ("Wall color", Color) = (1,1,1,1)
        _MainTex ("Window tiles", 2D) = "white" {}
        _EmissionMap ("Lit windows", 2D) = "white" {}
        _EmissionColor ("Light color", Color) = (0,0,0,1)
        _Metallic ("Metal", Range(0,1)) = 0
        _Glossiness ("Gloss", Range(0,1)) = 0
        _Facade ("Facade shading", Range(0,1)) = 0
        _WetRoad ("Wet street", Float) = 0
        _Water ("River glints", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct incoming
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct outgoing
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 tint : TEXCOORD1;
                half reflection : TEXCOORD2;
                float3 world : TEXCOORD3;
                UNITY_FOG_COORDS(4)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex, _EmissionMap;
            float4 _MainTex_ST;
            fixed4 _Color, _EmissionColor;
            half _Facade, _Metallic, _Glossiness, _WetRoad, _Water;

            outgoing vert(incoming v)
            {
                outgoing o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(outgoing, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                half3 n = UnityObjectToWorldNormal(v.normal);
                float3 worldPos = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.world = worldPos;
                half rim = saturate(dot(n,half3(-.70,.47,.54)));
                half sky = saturate(n.y*.58+.42);
                half bottom = lerp(1,lerp(.70,1,saturate((worldPos.y+3)/54)),_Facade);
                o.tint=bottom*(half3(.52,.61,.77)+sky*half3(.16,.18,.16)+rim*half3(.29,.22,.11));
                half3 view = normalize(_WorldSpaceCameraPos-worldPos);
                half glancing=1-saturate(dot(view,n));
                o.reflection=glancing*glancing*(.44+_Glossiness*.22)+rim*.12;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            fixed4 frag(outgoing i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                fixed4 tile=tex2D(_MainTex,i.uv);
                half3 baseColor=tile.rgb*_Color.rgb;
                half3 room=tex2D(_EmissionMap,i.uv).rgb*_EmissionColor.rgb;
                half glint=i.reflection*tile.a*_Facade*_Metallic*(1-saturate(room.r));
                half3 finish=baseColor*i.tint+room+glint*half3(.26,.39,.66);
                if (_WetRoad>.5 || _Water>.5)
                {
                    float3 v=normalize(_WorldSpaceCameraPos-i.world);
                    half grazing=(1-saturate(v.y));
                    grazing*=grazing;
                    if (_WetRoad>.5)
                    {
                        float2 p=i.world.xz;
                        half broad=sin(p.x*.307+p.y*.239+sin(p.y*.111)*2.8);
                        half breakUp=sin(p.x*.625-p.y*.496+sin(p.x*.171)*1.4);
                        half puddle=smoothstep(.35,.91,broad*.58+breakUp*.42);
                        finish+=half3(.045,.054,.083)*grazing*puddle*(.50+tile.r*.50);
                    }
                    else
                    {
                        float2 p=i.world.xz;
                        float t=_Time.y*.56;
                        half a=sin(p.y*2.3+p.x*.61+sin(p.x*.74+p.y*.42+t)*1.4+t);
                        half b=sin(p.y*3.2-p.x*.9+sin(p.x*.29-p.y*.55-t)*1.9-t*.7);
                        half c=sin(p.y*.86+p.x*.29+t*.33);
                        half rippleMask=smoothstep(.05,.81,a*.44+b*.36+c*.20);
                        half blueStreak=(.35+.65*grazing)*(.32+.68*rippleMask);
                        half shimmer=saturate(1-abs(p.y-76+p.x*.082)*.23);
                        finish+=half3(.054,.096,.151)*blueStreak + half3(.13,.077,.033)*shimmer*rippleMask;
                    }
                }
                fixed4 c=fixed4(finish,1);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}
