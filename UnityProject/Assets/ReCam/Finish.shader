Shader "Hidden/ReCam/Finish"
{
    Properties { _MainTex("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Lut, _Glare, _Dirt, _Spectrum, _Mask, _EV;
        sampler2D _DropsMap, _Reflections;
        float _HasReflections;
        float _WetLens;
        float _UseExposure;
        float _HighlightShoulder;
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
        float3 fringe(float2 uv, float2 offset, float3 center)
        {
            // Sample pairs around the pixel already fetched by the finish pass.
            float2 edge=.5*abs(_MainTex_TexelSize.xy);
            int radius = _Fringe.y > .5 ? 1 : 3;
            float3 weights=float3(0,1,0);
            UNITY_BRANCH if (_Fringe.z>.5) weights=tex2Dlod(_Spectrum,float4(.5,.5,0,0)).rgb;
            float3 result=center*weights;
            [loop] for (int j=1;j<=radius;j++)
            {
                float f=(float)j/radius;
                float2 delta=offset*(.5*f);
                float3 left=float3(f,1-f,0), right=left.bgr;
                UNITY_BRANCH if (_Fringe.z>.5)
                {
                    float x=max(_Fringe.w,.5-.5*f);
                    left=tex2Dlod(_Spectrum,float4(x,.5,0,0)).rgb;
                    right=tex2Dlod(_Spectrum,float4(1-x,.5,0,0)).rgb;
                }
                result+=tex2Dlod(_MainTex,float4(clamp(uv-delta,edge,1-edge),0,0)).rgb*left;
                result+=tex2Dlod(_MainTex,float4(clamp(uv+delta,edge,1-edge),0,0)).rgb*right;
                weights+=left+right;
            }
            // Sparse spectral LUTs may carry no energy in one or more channels.
            return lerp(center,result/max(weights,.0001),step(.0001,weights));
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
            // A blue-slice jump creates a large screen-space derivative in U.
            // Sample level zero so filtering cannot span unrelated red ramps.
            float slice=min(floor(c.b),30);
            float2 p=(float2(c.r+32*slice,c.g)+.5)/float2(1024,32);
            float3 low=tex2Dlod(_Lut,float4(p,0,0)).rgb;
            float3 high=tex2Dlod(_Lut,float4(p+float2(1./32,0),0,0)).rgb;
            return lerp(low,high,c.b-slice);
        }
        float exposure()
        {
            float gain=1;
            UNITY_BRANCH if (_UseExposure>0) gain=tex2Dlod(_EV,float4(.5,.5,0,0)).r;
            return gain;
        }
        float3 rollOffHighlights(float3 color)
        {
            // Keep midtones unchanged and scale RGB together so a bright
            // colored plume retains its hue as it approaches display white.
            const float knee=.65;
            float peak=max(color.r,max(color.g,color.b));
            float above=max(0,peak-knee);
            // Equivalent to (knee + above/(1 + above/(1-knee))) / peak
            // above the knee, with unit slope at the join.
            return color*(1-(above/max(peak,knee))*(above/(1-knee+above)));
        }
        float3 applyLight(float3 color, float2 uv, float2 screenUV, float4 drop)
        {
            color=linearRGB(color)*exposure();
            UNITY_BRANCH if (_Bloom.a>0)
            {
                float3 light = tex2D(_Glare,uv).rgb*_Bloom.rgb*_Bloom.a;
                if (_DirtPower>0) light *= 1+tex2D(_Dirt,(screenUV-.5)*_DirtScale+.5).rgb*_DirtPower;
                color += light;
            }
            UNITY_BRANCH if (_HasReflections>0) color+=tex2D(_Reflections,uv).rgb;
            if (_Airlight.x>0)
            {
                float haze = saturate(.17*_Airlight.x*exp2(-7*abs(uv.y-_Airlight.y)));
                color=lerp(color,_Airlight.z>.5 ? float3(.45,.64,.98):float3(.32,.56,1),haze);
            }
            if (_WetLens>0) color=lerp(color,color*.83+drop.b,drop.a);
            UNITY_BRANCH if (_HighlightShoulder>1.5) color=rollOffHighlights(color);
            UNITY_BRANCH if (_Grade>0) color = grade(color);
            UNITY_BRANCH if (_HighlightShoulder>.5 && _HighlightShoulder<1.5) color=rollOffHighlights(color);
            return screenRGB(color);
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
            UNITY_BRANCH if (_Fringe.x>0) color = fringe(uv, p*dot(p,p)*_Fringe.x, src.rgb);
            UNITY_BRANCH if (_Sharpness>0) color += sharpen(uv,src.rgb)-src.rgb;
            // Display-space effects need no round trip through linear light.
            UNITY_BRANCH if (_UseExposure>0 || _Bloom.a>0 || _HasReflections>0 ||
                _Airlight.x>0 || _WetLens>0 || _Grade>0 || _HighlightShoulder>0) color=applyLight(color,uv,i.uv,drop);
            else color=max(0,color);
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
            x = min(_Prefilter.z,x*exposure());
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
            return float4(tex2D(_MainTex,i.uv).rgb,_Spread);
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
        // The specified time removes 90% of the error at any frame rate.
        float settle(float now, float goal, float seconds)
        {
            if (seconds<=0 || _TimeStep.y>.5) return goal;
            return lerp(goal,now,exp2(-3.321928095*_TimeStep.x/max(.00001,seconds)));
        }
        float4 adapt(v2f_img i) : SV_Target
        {
            UNITY_BRANCH if (_Meter.w>.5)
            {
                // Meter the clean scene, before ISO, grain, bloom and UI. Restrict
                // the influence of sun pixels and black sky on the log average.
                float reading=0, hot=0, hotStops=0;
                bool automatic=_Meter.w>1.5;
                [loop] for(int k=0;k<256;k++)
                {
                    float2 uv=(float2(k&15,k>>4)+.5)/16;
                    float3 sceneColor=linearRGB(tex2Dlod(_MainTex,float4(uv,0,0)).rgb);
                    float y=dot(sceneColor,luminance);
                    reading+=log2(clamp(y,.00390625,automatic?64:2));
                    UNITY_BRANCH if(automatic)
                    {
                        float peak=max(sceneColor.r,max(sceneColor.g,sceneColor.b));
                        float weight=smoothstep(.65,1.3,peak);
                        hot+=weight;
                        hotStops+=weight*log2(max(.65,peak));
                    }
                }
                reading/=256;
                float previous=tex2Dlod(_EV,float4(.5,.5,0,0)).g;
                UNITY_BRANCH if(automatic)
                {
                    // Limit ambient overexposure and broad bright areas, but
                    // ignore isolated sources such as the sun and landing lights.
                    float ambient=min(0,log2(.42)-reading);
                    float glare=min(0,log2(.9)-hotStops/max(1,hot))*smoothstep(8,32,hot);
                    float goal=clamp(min(ambient,glare),-8,0);
                    float gain=settle(previous,goal,goal<previous?_TimeStep.z:_TimeStep.w);
                    return float4(exp2(min(gain,goal+.75)),gain,0,1);
                }
                float adapted=settle(previous,reading,reading>previous?_TimeStep.z:_TimeStep.w);
                return float4(exp2(clamp(.3*(adapted-reading),-1.25,1.25)),adapted,0,1);
            }
            float light=exp2(_Lum.z);
            UNITY_BRANCH if (_Lum.z<_Lum.w)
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
                light=clamp(weighted/max(.00001,mass),light,exp2(_Lum.w));
            }
            float target=clamp(_Meter.x/max(.00001,light),.0001,2048);
            if (_TimeStep.y>.5) return target;
            float last=tex2Dlod(_EV,float4(.5,.5,0,0)).r;
            // A progressive profile already meters the scene. Use its target
            // directly, with opposite gain and illumination directions.
            if (_TimeStep.z>=0)
                return exp2(settle(log2(max(last,.0001)),log2(target),target<last?_TimeStep.z:_TimeStep.w));
            float speed=target>last?_Meter.y:_Meter.z;
            return lerp(target,last,exp2(-speed*min(.25,_TimeStep.x)));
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
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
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
