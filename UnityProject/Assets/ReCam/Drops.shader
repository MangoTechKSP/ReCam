Shader "Hidden/ReCam/Drops"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex place
            #pragma fragment lens
            #include "UnityCG.cginc"
            float _Aspect;
            float4 _Drops[64];
            struct Drop { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float2 size:TEXCOORD1; };
            Drop place(uint id:SV_VertexID)
            {
                float4 d=_Drops[id/6];
                uint v=id%6;
                float2 p=float2(v==1||v==2||v==4?1:-1,v==2||v==4||v==5?1:-1);
                float2 pt=(d.xy+p*d.z*float2(1,1.14))/float2(_Aspect,1);
                float2 xy=pt*2-1;
                #if UNITY_UV_STARTS_AT_TOP
                    xy.y=-xy.y;
                #endif
                Drop output;
                output.pos=float4(xy,0,1);
                output.uv=p;
                output.size=d.zw;
                return output;
            }
            float4 lens(Drop i):SV_Target
            {
                float2 p=i.uv*float2(1+.13*i.uv.y,1);
                float r=dot(p,p);
                clip(1-r);
                float3 normal=float3(p,sqrt(saturate(1-r)));
                float spec=pow(saturate(dot(normal,float3(-.43,.62,.654))),24);
                float wet=saturate((1-r)*4)*saturate(i.size.y*8);
                return float4(.5+.5*p, spec*.82+pow(r,3)*.12,wet*saturate(i.size.x*75));
            }
            ENDCG
        }
    }
    Fallback Off
}
