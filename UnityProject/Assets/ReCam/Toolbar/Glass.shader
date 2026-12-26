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
                float2 halfSize=.5*_Surface.zw+s*float2(.105,.075);
                // The edge stretches on descent and relaxes at rest.
                halfSize.y+=s*.037*abs(velocity);
                float radius=halfSize.y*.91;
                float2 q=abs(p)-halfSize+radius;
                float d=length(max(q,0))+min(max(q.x,q.y),0)-radius;
                float fill=saturate(.5-d);
                float shadow=.35*exp2(-max(d,0)*16/s)*saturate(.64+p.y/s);
                float2 outward=sign(p)*max(q,0);
                float2 normal=outward*rsqrt(max(.01,dot(outward,outward)));
                float bevel=smoothstep(-s*.29,.1,d);
                float rim=exp2(-abs(d+.75)*1.66);
                float2 offset=p-_Contact.xy;
                float glow=exp2(-dot(offset,offset)/(s*s*1.6));
                float2 cell=p-float2(_Contact.z,0);
                float h=_Contact.w;
                float dist=length(cell);
                float lens=(1-smoothstep(.39,.49,dist/s))*h;
                float fresnel=saturate(.52+dot(normal,float2(-.42,-.59)));
                float2 delta=-normal*bevel*s*.235-cell*lens*.21;
                delta.y+=velocity*bevel*s*.075;
                float3 scene=backdrop(xy+delta*strength*show,s*(.018+.068*strength));
                float luma=dot(scene,float3(.2126,.7152,.0722));
                // A dark adaptive body keeps white icons legible over sunlit terrain.
                float3 baseColor=float3(.033,.055,.089);
                float3 body=lerp(baseColor,scene,float3(.68,.72,.78)*(1-.48*luma)*_Response.w);
                body=lerp(baseColor,body,strength)+float3(.027,.040,.052)*strength;
                float light=glow*.075+bevel*(.03+.13*fresnel)+rim*(.19+.43*fresnel+.18*glow);
                body+=strength*light*float3(.90,.96,1);
                body+=.085*strength*exp2(-abs(d+s*.133)*.76)*(1-fresnel)*float3(.6,.86,1);
                // One moving inner lens follows the selection across button boundaries.
                float lensRim=exp2(-abs(dist-.439*s)*1.25)*h;
                float3 focus=lerp(float3(.94,.966,.995),scene,.16*strength*_Response.w);
                focus+=.08*strength*(glow-cell.y/s);
                body=lerp(body,focus,lens);
                body+=strength*lensRim*.18;
                float alpha=lerp(.92,.80+.11*_Response.w+.05*bevel,strength);
                alpha=lerp(alpha,.97,lens);
                return float4(saturate(body)*fill,lerp(shadow,alpha,fill));
            }
            ENDCG
        }
    }
}
