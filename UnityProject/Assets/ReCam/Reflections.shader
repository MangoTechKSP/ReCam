Shader "Hidden/ReCam/Reflections"
{
    Properties { _MainTex("Source", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Emitters, _Exposure;
        float4 _MainTex_TexelSize, _Grid, _Response, _Iris;
        float _Threshold;

        // Use the energy above white, not an edge detector. Four bilinear
        // footprints cover a 4x4 area. Cap isolated hot pixels before averaging.
        float3 sampleLight(float2 uv)
        {
            float2 edge=.5*abs(_MainTex_TexelSize.xy);
            float3 c=clamp(tex2D(_MainTex,clamp(uv,edge,1-edge)).rgb,0,12);
            #if defined(UNITY_COLORSPACE_GAMMA)
                c *= c;
            #endif
            float peak = max(c.r, max(c.g,c.b));
            return c * (saturate((peak - 1.02) * 3) / (1 + peak * .065));
        }
        float4 extract(v2f_img i) : SV_Target
        {
            float2 d = .0625*_Iris.xy;
            float3 a = sampleLight(i.uv - d);
            float3 b = sampleLight(i.uv + d);
            float3 c = sampleLight(i.uv + float2(d.x,-d.y));
            float3 e = sampleLight(i.uv - float2(d.x,-d.y));
            float3 total = a+b+c+e;
            float3 support = total - max(max(a,b),max(c,e));
            float3 mean = total * .25;
            float power = max(mean.r,max(mean.g,mean.b));
            float knee = _Threshold;
            float weight = smoothstep(.04,.72,max(support.r,max(support.g,support.b)))
                         * smoothstep(.46*knee,1.35*knee,power);
            return float4(mean * weight,power * weight);
        }

        // A float holds two exact 12-bit subcell coordinates alongside RGB.
        float4 moments(v2f_img i) : SV_Target
        {
            float4 total=0;
            float2 moment=0;
            [unroll] for (int y=0;y<4;y++)
            [unroll] for (int x=0;x<4;x++)
            {
                float2 p=float2(x,y)-1.5;
                float4 v=tex2Dlod(_MainTex,float4(i.uv+p*_MainTex_TexelSize.xy,0,0));
                total+=v;
                moment+=v.a*p;
            }
            float2 local=.5+.25*moment/max(1e-6,total.a);
            float2 packed=floor(saturate(local)*4095+.5);
            return float4(total.rgb,dot(packed,float2(1,4096)));
        }

        // Adjacent windows share the light continuously. A point crossing a
        // boundary changes the weights of two coincident images, not its position.
        float4 gatherLights(v2f_img i) : SV_Target
        {
            float2 center=floor(i.uv*_Grid.xy)*4;
            float3 rgb=0;
            float2 offset=0;
            float energy=0, second=0, weighted=0;
            [loop] for(int y=-4;y<4;y++)
            [loop] for(int x=-4;x<4;x++)
            {
                float2 cell=center+float2(x,y);
                if(any(cell<0) || any(cell>=_MainTex_TexelSize.zw)) continue;
                float4 v=tex2Dlod(_MainTex,float4((cell+.5)*_MainTex_TexelSize.xy,0,0));
                float peak=max(v.r,max(v.g,v.b));
                if(peak<1e-5) continue;
                float high=floor(v.a/4096);
                float2 p=float2(x,y)+float2(v.a-4096*high,high)/4095;
                float2 window=1-smoothstep(0,4,abs(p));
                float weight=window.x*window.y;
                float mass=peak*weight;
                energy+=mass;
                weighted+=mass*weight;
                second+=mass*dot(p,p);
                offset+=mass*p;
                rgb+=v.rgb*weight;
            }
            if(energy<1e-5) return 0;
            float2 barycenter=offset/energy;
            float variance=max(0,second/energy-dot(barycenter,barycenter));
            float2 uv=(center+barycenter)*_MainTex_TexelSize.xy;
            float2 border=min(uv,1-uv)*_MainTex_TexelSize.zw;
            // Truncated windows have artificially low variance at a frame edge.
            float2 edge=min(center,_MainTex_TexelSize.zw-center);
            float extent=saturate(min(edge.x,edge.y)*.5);
            float compact=(1-smoothstep(.48,lerp(.82,2.05,extent),variance))
                         *smoothstep(.1,1.6,min(border.x,border.y));
            float ev=clamp(tex2Dlod(_Exposure,float4(.5,.5,0,0)).r,.04,12);
            float flux=energy*ev*_Grid.z;
            float strength=compact * flux/(1+flux/max(1e-5,weighted/energy));
            float2 pos=floor(saturate(.5+barycenter*.125)*4095+.5);
            return float4(rgb*(strength/energy),pos.x+pos.y*4096);
        }

        struct Image
        {
            float4 vertex : SV_POSITION;
            float2 p : TEXCOORD0;
            nointerpolation float3 color : TEXCOORD1;
            nointerpolation float3 pupil : TEXCOORD2;
            nointerpolation uint kind : TEXCOORD3;
        };

        Image scatter(uint id : SV_VertexID)
        {
            Image o;
            uint n=id/6, k=n%5, v=id%6, index=n/5;
            uint width=(uint)_Grid.x;
            float2 cell=float2(index%width,index/width);
            float4 emitter=tex2Dlod(_Emitters,float4((cell+.5)/_Grid.xy,0,0));
            float2 corner=float2(v==0 || v==3 || v==5 ? -1:1, v==2 || v>=4 ? 1:-1);
            o.p=corner;
            o.kind=k;
            o.vertex=float4(0,0,0,1);
            o.color=0;
            o.pupil=0;
            float gain=k==0 ? _Response.x : k==1 ? _Response.y : _Response.z;
            if(max(emitter.r,max(emitter.g,emitter.b))*gain<.0001) return o;
            float high=floor(emitter.a/4096);
            float2 offset=(float2(emitter.a-high*4096,high)/4095-.5)*8;
            float2 source=(cell*4+offset)*_Iris.xy;
            float2 axis=source-.5;
            float2 ray=axis*float2(_Grid.w,1);
            float field=saturate(length(ray)*1.28);
            float2 radial=ray*rsqrt(max(.00001,dot(ray,ray)));
            float2 extent;
            float2 center=source;
            float3 tint=1;
            if(k==0)
            {
                extent=float2(.34*_Response.w,_Iris.w);
                tint=float3(.23,.34,.54);
            }
            else if(k==1)
            {
                extent=.09;
                tint=float3(.28,.26,.215);
            }
            else
            {
                // Three internal returns: opposite signs of magnification,
                // different coating losses and defocus at each reflection pair.
                float scale=k==2 ? -.46 : k==3 ? -1.08 : .29;
                center=.5+axis*(scale*(1-.06*field*field));
                float radius=k==2 ? .056 : k==3 ? .021 : .087;
                extent=radius*_Iris.z;
                tint=k==2 ? float3(.026,.066,.048) : k==3 ? float3(.105,.044,.022) : float3(.022,.028,.064);
                tint*=smoothstep(.012,.22,field)*(1-.54*field*field);
                o.pupil=float3(radial,field);
            }
            o.color=emitter.rgb*tint*gain;
            float2 uv=center+corner*extent/float2(_Grid.w,1);
            o.vertex.xy=uv*2-1;
            #if UNITY_UV_STARTS_AT_TOP
                o.vertex.y=-o.vertex.y;
            #endif
            return o;
        }

        float4 reflectLight(Image i) : SV_Target
        {
            float2 p=i.p;
            float r2=dot(p,p);
            float3 shape;
            if(i.kind==0)
            {
                // Narrow line and a wider veil. Long wavelengths scatter less.
                float3 fall=exp2(-abs(p.x)*float3(9,6,4));
                float crossSection=exp2(-48*p.y*p.y)+.16*exp2(-5*p.y*p.y);
                shape=fall*crossSection*(1-smoothstep(.64,1,abs(p.x)));
            }
            else if(i.kind==1)
            {
                float3 d=sqrt(r2)-float3(.553,.535,.516);
                shape=(rcp(1+78*r2)+.029*exp2(-135*d*d))*(1-smoothstep(.48,1,r2));
            }
            else
            {
                // Off-axis pupil clipping (cat's eye) and radial color separation.
                float q=dot(p,i.pupil.xy)*i.pupil.z;
                float3 r=sqrt(max(0,r2+.8*q*q+q*float3(-.084,0,.084)));
                float pupil=1-smoothstep(.72,1,r2+.59*q);
                // The small return is nearly focused. The large one is
                // diffused by the pupil, leaving only a faint crescent.
                float3 rim=r-.76;
                if(i.kind==2)
                    shape=pupil*(1-smoothstep(.68,.94,r))*(.38+.49*exp2(-91*rim*rim));
                else if(i.kind==3)
                    shape=pupil*exp2(-3.8*r*r)*(1-smoothstep(.47,.92,r));
                else
                    shape=pupil*(1-smoothstep(.64,.98,r))*(.10+.95*saturate(-q)*exp2(-48*rim*rim));
            }
            return float4(i.color*shape,0);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment extract
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment moments
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment gatherLights
            ENDCG
        }
        Pass
        {
            Blend One One
            ColorMask RGB
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex scatter
            #pragma fragment reflectLight
            ENDCG
        }
    }
}
