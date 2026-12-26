Shader "Hidden/ReCam/Grade"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment bake
            #include "UnityCG.cginc"

            // A 32^3 strip in a logarithmic domain keeps highlights above display white.
            float4 _Balance, _MixR, _MixG, _MixB, _Lift, _GammaWheel, _Gain;
            float4 _Adjust, _Tone, _Toe, _Shoulder, _External;
            sampler2D _Curves, _UserLut;
            sampler3D _UserCube;

            float3 lookup(float3 c)
            {
                float n = _External.x;
                float3 pos = saturate(c) * (n-1);
                float3 value=0;
                if (_External.z>1.5) value=tex3Dlod(_UserCube,float4((pos+.5)/n,0)).rgb;
                else
                {
                    float b = min(n-2,floor(pos.z));
                    float2 uv = (float2(pos.x + b*n, pos.y)+0.5)/float2(n*n,n);
                    float2 next = uv + float2(1/n,0);
                    if (_External.z > 0) { uv = uv.yx; next = next.yx; }
                    value=lerp(tex2Dlod(_UserLut,float4(uv,0,0)).rgb,tex2Dlod(_UserLut,float4(next,0,0)).rgb,pos.z-b);
                }
                return value;
            }
            // ARRI Log C3, SUP 3.x, EI 1000. Linear scene exposure coefficients from
            // "ALEXA Log C Curve: Usage in VFX", March 2017, p. 9.
            float3 logC(float3 x)
            {
                float3 dark=5.301883*x+.092814;
                float3 light=.244161*log10(5.555556*x+.047996)+.386036;
                return lerp(dark,light,step(.011361,x));
            }
            float3 fromDisplay(float3 c)
            {
                c=saturate(c);
                return lerp(c/12.92,pow((c+.055)/1.055,2.4),step(.04045,c));
            }
            float3 film(float3 x)
            {
                if (_Tone.x < .5) return x;
                if (_Tone.x < 1.5)
                    return saturate(x*(2.51*x+.03)/(x*(2.43*x+.59)+.14));
                if (_Tone.x < 2.5)
                {
                    float3 shoulder = max(0,x-.68);
                    return min(x,.68)+shoulder/(1+shoulder/.32);
                }
                float3 shadow = saturate(1-x/max(.001,_Toe.y));
                x *= 1-_Toe.x*shadow*shadow;
                float pivot = .95-.65*_Shoulder.x;
                float3 hot = max(0,x-pivot);
                x = min(x,pivot)+hot/(1+hot*(1+_Shoulder.y)/(1-pivot+.5*_Shoulder.z));
                return pow(max(0,x),1/max(.01,_Toe.z));
            }
            float4 curve(float x, float y) { return tex2Dlod(_Curves,float4((saturate(x)*255+.5)/256,y,0,0)); }
            float3 hsvGrade(float3 rgb)
            {
                float hi = max(rgb.r,max(rgb.g,rgb.b)), lo = min(rgb.r,min(rgb.g,rgb.b));
                float diff = max(hi-lo,1e-6);
                float sat = (hi-lo)/max(1e-6,hi);
                float h = (hi==rgb.r ? (rgb.g-rgb.b)/diff :
                          (hi==rgb.g ? 2+(rgb.b-rgb.r)/diff : 4+(rgb.r-rgb.g)/diff))/6;
                float y = dot(rgb,float3(.2126,.7152,.0722));
                float4 modulate = curve(frac(h),.75);
                float k = modulate.g * curve(sat,.75).b * curve(y,.75).a * 8;
                h += _Adjust.y + modulate.r - .5;
                float3 wheel = saturate(abs(frac(h+float3(0,2./3,1./3))*6-3)-1);
                float3 result = hi * lerp(float3(1,1,1),wheel,sat);
                return max(0,lerp(dot(result,float3(.2126,.7152,.0722)).xxx,result,k*_Adjust.z));
            }
            float4 bake(v2f_img i) : SV_Target
            {
                float2 cell = floor(i.uv*float2(1024,32));
                float3 axis = float3(fmod(cell.x,32),cell.y,floor(cell.x/32))/31;
                bool low = _External.w>.5 && _External.w<1.5;
                float3 x = low ? axis : (exp2(axis*8)-1)*(_Adjust.x/15);
                if (_External.w>1.5)
                {
                    if (_External.y>0) x=lookup(logC(x));
                    return float4(clamp(x,0,65000),1);
                }
                if (low && _External.y>0) x=lerp(x,lookup(x),_External.y);
                x *= _Balance.rgb;
                x = float3(dot(x,_MixR.rgb),dot(x,_MixG.rgb),dot(x,_MixB.rgb));
                x = pow(max(0,x*_Gain.rgb+_Lift.rgb), _GammaWheel.rgb);
                x = low ? max(0,(x*_Tone.y-.5)*_Adjust.w+.5) : .18*pow(max(0,x/.18),max(.001,_Adjust.w));
                x = hsvGrade(x);
                x = film(x);
                if (_Tone.z > 0)
                {
                    float3 m = float3(curve(x.r,.25).a,curve(x.g,.25).a,curve(x.b,.25).a);
                    x = float3(curve(m.r,.25).r,curve(m.g,.25).g,curve(m.b,.25).b);
                }
                if (low) x=fromDisplay(x);
                return float4(clamp(x,0,65000),1);
            }
            ENDCG
        }
    }
    Fallback Off
}
