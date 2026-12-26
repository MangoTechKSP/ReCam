Shader "Hidden/ReCam/Glass"
{
    Properties { _MainTex ("View", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Surface, _Region, _Contact, _Response;

            // Inputs are in top-left screen pixels, independent of render scale.
            float3 backdrop(float2 xy,float bend)
            {
                float2 uv=(_Region.xy+xy)*_Region.zw;
                float2 r=_Region.zw*bend;
                uv.y=1-uv.y;
                #if UNITY_UV_STARTS_AT_TOP
                if(_MainTex_TexelSize.y<0) uv.y=1-uv.y;
                #endif
                float3 col=tex2D(_MainTex,saturate(uv)).rgb*.36;
                col+=tex2D(_MainTex,saturate(uv+r*float2( .45, 1))).rgb*.16;
                col+=tex2D(_MainTex,saturate(uv+r*float2(-.45,-1))).rgb*.16;
                col+=tex2D(_MainTex,saturate(uv+r*float2(-1, .45))).rgb*.16;
                col+=tex2D(_MainTex,saturate(uv+r*float2( 1,-.45))).rgb*.16;
                return saturate(col);
            }

            float4 frag(v2f_img i):SV_Target
            {
                float2 xy=float2(i.uv.x,1-i.uv.y)*_Surface.xy;
                float2 p=xy-.5*_Surface.xy;
                float s=_Surface.w;
                float strength=_Response.x, show=_Response.y, velocity=_Response.z;
                // One rounded lens on the hovered glyph. Outside that cell even
                // the shader fallback is fully transparent.
                p.x-=_Contact.z;
                float2 halfSize=s*float2(.475,.475+.025*abs(velocity));
                float radius=s*.265;
                float2 q=abs(p)-halfSize+radius;
                float d=length(max(q,0))+min(max(q.x,q.y),0)-radius;
                float fill=saturate(.5-d);
                float2 outward=sign(p)*max(q,0);
                float2 normal=outward*rsqrt(max(.01,dot(outward,outward)));
                float bevel=smoothstep(-s*.25,.1,d);
                float rim=exp2(-abs(d+.8)*1.9);
                float2 offset=(xy-.5*_Surface.xy-_Contact.xy)/s;
                float glow=exp2(-dot(offset,offset)*2);
                float fresnel=saturate(.48+dot(normal,float2(-.38,-.56)));
                float2 delta=-normal*bevel*s*.185-p*.15;
                delta.y+=velocity*bevel*s*.075;
                float3 scene=backdrop(xy+delta*strength*show,s*(.018+.068*strength));
                float3 lens=lerp(float3(.94,.976,1),scene,.245*strength*_Response.w);
                lens+=strength*(.03*glow+.16*rim+.095*fresnel*bevel-.05*p.y/s);
                return float4(saturate(lens),fill*_Contact.w*(.92+.06*bevel));
            }
            ENDCG
        }
    }
}
