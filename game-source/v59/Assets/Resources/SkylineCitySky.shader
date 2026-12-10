Shader "Skyline/Blue Hour"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct Incoming { float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Outgoing { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Outgoing vert(Incoming v)
            {
                Outgoing o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Outgoing,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.ray=v.vertex.xyz;
                return o;
            }

            half4 frag(Outgoing i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 d=normalize(i.ray);
                half horizon = saturate(d.y*3.4);
                half3 color=lerp(half3(.32,.37,.50),half3(.073,.135,.29),sqrt(horizon));
                half dusk=saturate(dot(d,half3(-.60,.045,.797)));
                dusk*=dusk*dusk;
                half low=1-saturate(abs(d.y-.04)*5.7);
                color+=half3(.36,.143,.082)*dusk*low;
                half cloud=saturate((sin(d.y*80+d.x*8+sin(d.z*10)*1.3)+sin(d.y*29+d.z*7)-.9)*.58);
                half haze=saturate((d.y-.018)*18)*saturate((.27-d.y)*7);
                color+=cloud*haze*half3(.20,.109,.138)*(.52+.48*dusk);
                half thin=pow(saturate((sin(d.y*56+d.x*4+sin(d.z*14)*.79)+sin(d.y*109-d.z*11)*.45)*.5+.32),3);
                color+=thin*haze*half3(.21,.105,.07)*(.22+.78*dusk);
                float moonDot=dot(normalize(i.ray),normalize(float3(.64,.30,.71)));
                float4 moonShade=float4(.56,.62,.68,1);
                float core=smoothstep(.99989,.99997,moonDot);
                half halo=smoothstep(.994,.99994,moonDot)*(1-core)*.15;
                color=lerp(color,moonShade.rgb,core*.86)+halo*half3(.13,.21,.37);
                return half4(color,1);
            }
            ENDCG
        }
    }
}
