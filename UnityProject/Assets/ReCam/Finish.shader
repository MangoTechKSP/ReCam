Shader "Hidden/ReCam/Finish"
{
    Properties { _MainTex("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Lut, _Glare, _Dirt, _Spectrum, _Mask, _EV, _Small;
        sampler2D _Glints;
        sampler2D _DropsMap;
        float _WetLens;
        float _GlintOn;
        float4 _MainTex_TexelSize;
        float4 _Warp, _Offset, _Fringe, _Grain, _Vignette, _VCenter, _VColor, _Bloom;
        float4 _Prefilter, _Stretch, _Lum, _Meter, _TimeStep, _Airlight;
        float2 _DirtScale;
        float _Sharpness, _Seed, _Grade, _DirtPower, _Spread;
        static const float3 luminance = float3(.2126,.7152,.0722);
        float3 linearRGB(float3 x)
        {
            x=clamp(x,0,65000);
            #if defined(UNITY_COLORSPACE_GAMMA)
                float3 baseValue = lerp((x+.055)/1.055,x,step(1,x));
                return min(65000,lerp(x/12.92,pow(max(0,baseValue),2.4-.2*step(1,x)),step(.04045,x)));
            #else
                return x;
            #endif
        }
        float3 displayRGB(float3 x)
        {
            float3 bright=step(1,x);
            float3 power=pow(max(0,x),lerp(1./2.4,1./2.2,bright));
            return lerp(12.92*x,lerp(1.055*power-.055,power,bright),step(.0031308,x));
        }
        float3 screenRGB(float3 x)
        {
            #if defined(UNITY_COLORSPACE_GAMMA)
                return displayRGB(max(0,x));
            #else
                return x;
            #endif
        }
        float3 sharpen(float2 uv, float3 center)
        {
            float2 t = _MainTex_TexelSize.xy;
            float3 a = tex2D(_MainTex,uv+float2(t.x,0)).rgb;
            float3 b = tex2D(_MainTex,uv-float2(t.x,0)).rgb;
            float3 c = tex2D(_MainTex,uv+float2(0,t.y)).rgb;
            float3 d = tex2D(_MainTex,uv-float2(0,t.y)).rgb;
            float3 lo = min(center,min(min(a,b),min(c,d)));
            float3 hi = max(center,max(max(a,b),max(c,d)));
            float3 range = hi-lo;
            float3 gain = _Sharpness * saturate(range*32) / (1+range*4);
            return clamp(center+gain*(center-(a+b+c+d)*.25),lo-range*.07,hi+range*.07);
        }
        float3 fringe(float2 uv, float2 offset)
        {
            float3 result=0, weights=0;
            int n = _Fringe.y > .5 ? 3 : 7;
            [loop] for (int j=0;j<n;j++)
            {
                float f = (float)j/(n-1);
                float3 w = _Fringe.z>.5 ? tex2Dlod(_Spectrum,float4(f,.5,0,0)).rgb :
                    saturate(1-abs(float3(0,.5,1)-f)*2);
                result += tex2Dlod(_MainTex,float4(saturate(uv+offset*(f-.5)),0,0)).rgb*w;
                weights += w;
            }
            return result/max(weights,.0001);
        }
        float3 noiseRGB(float2 pixel)
        {
            float3 u = frac(float3(pixel.xyx+_Seed)*float3(.1031,.0973,.1099));
            u += dot(u,u.yzx+31.32);
            return frac((u.xxy+u.yzz)*u.zyx)-.5;
        }
        float3 grade(float3 color)
        {
            float3 c;
            UNITY_BRANCH if(_Grade>1.5) c=displayRGB(saturate(color))*31;
            else c=saturate(log2(1+max(0,color)*15)/8)*31;
            float2 p = (float2(c.r+32*floor(c.b),c.g)+.5)/float2(1024,32);
            return lerp(tex2D(_Lut,p).rgb,tex2D(_Lut,p+float2(1./32,0)).rgb,frac(c.b));
        }
        float4 finish(v2f_img i) : SV_Target
        {
            float2 p = (i.uv-.5)*_Warp.w;
            float2 d = p-_Offset.xy;
            float r2 = dot(d,d);
            float2 uv = .5+p+(_Warp.x*r2)*d*_Warp.yz;
            float4 drop=0;
            UNITY_BRANCH if (_WetLens>0)
            {
                drop=tex2D(_DropsMap,i.uv);
                uv-= (drop.xy-.5)*.052*drop.a*float2(_MainTex_TexelSize.w/_MainTex_TexelSize.z,1);
            }
            if (any(uv<0) || any(uv>1)) return float4(0,0,0,1);
            float4 src = tex2D(_MainTex,uv);
            float3 color = src.rgb;
            UNITY_BRANCH if (_Fringe.x>0) color = fringe(uv, p*dot(p,p)*_Fringe.x);
            UNITY_BRANCH if (_Sharpness>0) color += sharpen(uv,src.rgb)-src.rgb;
            color = linearRGB(color)*tex2D(_EV,float2(.5,.5)).r;
            UNITY_BRANCH if (_GlintOn>0) color+=tex2D(_Glints,uv).rgb;
            UNITY_BRANCH if (_Bloom.a>0)
            {
                float3 light = tex2D(_Glare,uv).rgb*_Bloom.rgb*_Bloom.a;
                if (_DirtPower>0) light *= 1+tex2D(_Dirt,(i.uv-.5)*_DirtScale+.5).rgb*_DirtPower;
                color += light;
            }
            if (_Airlight.x>0)
            {
                float haze = saturate(.17*_Airlight.x*exp2(-7*abs(uv.y-_Airlight.y)));
                color=lerp(color,_Airlight.z>.5 ? float3(.45,.64,.98):float3(.32,.56,1),haze);
            }
            if (_WetLens>0) color=lerp(color,color*.83+drop.b,drop.a);
            UNITY_BRANCH if (_Grade>0) color = grade(color);
            color = screenRGB(color);
            UNITY_BRANCH if (_Vignette.w>0)
                color=lerp(color,_VColor.rgb,_Vignette.w*(1-tex2D(_Mask,i.uv).a));
            else if (_Vignette.x>0)
            {
                float2 q=abs(i.uv-_VCenter.xy)*_Vignette.x;
                if (_VCenter.z>0) q.x*=_MainTex_TexelSize.z/_MainTex_TexelSize.w;
                q=pow(max(0,q),_Vignette.z);
                color=lerp(_VColor.rgb,color,pow(saturate(1-dot(q,q)),_Vignette.y));
            }
            UNITY_BRANCH if (_Grain.x>0)
            {
                float3 n=noiseRGB(floor(i.uv*_MainTex_TexelSize.zw/_Grain.y));
                if (_Grain.w<.5) n=n.rrr;
                float y=saturate(dot(color,luminance));
                color += n*_Grain.x*lerp(1,4*y*(1-y),_Grain.z);
            }
            return float4(max(0,color),src.a);
        }
        float3 gather4(float2 uv, float2 d, bool first)
        {
            float3 a=tex2D(_MainTex,uv+d).rgb;
            float3 b=tex2D(_MainTex,uv-d).rgb;
            float3 c=tex2D(_MainTex,uv+float2(d.x,-d.y)).rgb;
            float3 e=tex2D(_MainTex,uv-float2(d.x,-d.y)).rgb;
            if(first) return .25*(linearRGB(a)+linearRGB(b)+linearRGB(c)+linearRGB(e));
            return .25*(a+b+c+e);
        }
        float4 bright(v2f_img i) : SV_Target
        {
            float3 x = gather4(i.uv, _MainTex_TexelSize.xy*.65*_Stretch.xy,true);
            x = min(_Prefilter.z,x*tex2D(_EV,float2(.5,.5)).r);
            float y=max(x.r,max(x.g,x.b));
            float k=_Prefilter.y;
            float soft=clamp(y-_Prefilter.x+k,0,2*k);
            float factor=max(y-_Prefilter.x,soft*soft/(4*k+.00001));
            return float4(x*(factor/max(y,.0001)),1);
        }
        float4 down(v2f_img i) : SV_Target
        {
            return float4(gather4(i.uv,_MainTex_TexelSize.xy*.65*_Stretch.xy,false),1);
        }
        float4 up(v2f_img i) : SV_Target
        {
            return float4(lerp(tex2D(_MainTex,i.uv).rgb,tex2D(_Small,i.uv).rgb,_Spread),1);
        }
        // 48 bins. Only 12,288 fixed-cost point samples per frame regardless of screen size.
        float4 histogram(v2f_img i) : SV_Target
        {
            float bin=floor(i.uv.x*48);
            float count=0;
            [loop] for(int j=0;j<256;j++)
            {
                float2 p=(float2(j&15,j>>4)+.5)/16;
                float y=dot(linearRGB(tex2Dlod(_MainTex,float4(p,0,0)).rgb),luminance);
                float slot=clamp((log2(max(y,.00001))+12)*2-.5,0,47);
                count+=saturate(1-abs(slot-bin));
            }
            return count/256;
        }
        float4 adapt(v2f_img i) : SV_Target
        {
            float cumulative=0, weighted=0, mass=0;
            [loop] for(int j=0;j<48;j++)
            {
                float freq=tex2Dlod(_MainTex,float4((j+.5)/48,.5,0,0)).r;
                float included=max(0,min(cumulative+freq,_Lum.y)-max(cumulative,_Lum.x));
                weighted+=included*exp2((j+.5)*.5-12);
                mass+=included;
                cumulative+=freq;
            }
            float light=clamp(weighted/max(.00001,mass),exp2(_Lum.z),exp2(_Lum.w));
            float target=clamp(_Meter.x/max(.00001,light),.0001,2048);
            if (_TimeStep.y>.5) return target;
            float last=tex2D(_EV,float2(.5,.5)).r;
            float speed=target>last?_Meter.y:_Meter.z;
            return lerp(target,last,exp2(-speed*_TimeStep.x));
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment finish
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment bright
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment down
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment up
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment histogram
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment adapt
            ENDCG
        }
    }
    Fallback Off
}
