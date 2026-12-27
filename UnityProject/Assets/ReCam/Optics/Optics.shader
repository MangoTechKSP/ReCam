Shader "Hidden/ReCam/Optics"
{
    Properties
    {
        _MainTex ("Frame", 2D) = "white" {}
        _FlowTex ("Air", 2D) = "gray" {}
        _Lens ("Lens", Vector) = (1,0,100,0)
        _FlareScale ("Flare scale", Float) = 1
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment capture
            #pragma multi_compile __ RECAM_AIR
            #pragma multi_compile __ RECAM_DOF
            #pragma multi_compile __ RECAM_SUN
            #pragma multi_compile __ RECAM_SENSOR
            #include "UnityCG.cginc"

            sampler2D _MainTex, _FlowTex, _Reduced;
            float _Wide;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            UNITY_DECLARE_DEPTH_TEXTURE(_ReplayDepth);
            float4 _Capture, _ReplayClip, _FocusTrim;
            float4 _MainTex_TexelSize, _Lens, _Air, _Jet, _Heat, _Sun, _Iris;
            float _ClipSun, _FlareScale, _LensGamma;
            #if defined(RECAM_SENSOR)
            float4 _SensorVariance, _SensorSeed;

            // Four independent samples, each the centred sum of four uniform bytes.
            // Pixel coordinates are in sensor space, never displaced by the heat field.
            float3 sensorResponse(float3 signal,float2 pixel)
            {
                uint seed = (uint)pixel.x + 65537u*(uint)pixel.y + (uint)_SensorSeed.x*2654435761u;
                uint4 s=seed ^ uint4(0x4512516du,0x97c4ea2bu,0x479ab9d1u,0xce93551fu);
                s=(s^(s>>16))*0x7feb352du;
                s=(s^(s>>15))*0x846ca68bu;
                s^=s>>16;
                float4 z=(float4((s&255u)+((s>>8)&255u)+((s>>16)&255u)+(s>>24))-510.0)*.006765875;
                float3 draw=z.xxx*_SensorVariance.z+z.yzw*_SensorVariance.w;
                signal=max(signal,0);
                return max(0,signal+draw*sqrt(signal*_SensorVariance.x+_SensorVariance.y));
            }
            #endif

            float2 depthUV(float2 uv)
            {
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0) uv.y = 1 - uv.y;
                #endif
                return uv;
            }

            float metres(float2 uv)
            {
                float distanceZ=1e8;
                if (_ReplayClip.x>0)
                {
                    float sampleZ=SAMPLE_DEPTH_TEXTURE_LOD(_ReplayDepth,float4(depthUV(uv),0,0));
                    distanceZ=rcp(max(1e-9,_ReplayClip.x+_ReplayClip.y*sampleZ));
                }
                else distanceZ=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture,float4(depthUV(uv),0,0)));
                return distanceZ;
            }

            // The two advected fields shear past each other. A smaller, faster
            // eddy field breaks up the motion at high magnification.
            float2 shimmer(float2 p, float time)
            {
                float2 coord = p * _Air.z - float2(_Air.w*time*.52,0);
                float4 a = tex2D(_FlowTex, (coord + float2(-1.6, -4.7) * time) / 128) - 0.5;
                float4 b = tex2D(_FlowTex, (coord.yx * 2.73 + a.zw * 0.63 +
                                    float2(-11.8, 3.4) * time) / 128) - 0.5;
                float2 c = tex2D(_FlowTex, (coord * 6.25 + b.xy +
                                    float2(5.8, -21.3) * time) / 128).rg - 0.5;
                return a.xy + b.zw * 0.68 + c * 0.34;
            }

            float exhaust(float2 uv, float2 aspect,float depth,out float2 advection)
            {
                advection=0;
                if(_Heat.x<.01) return 0;
                float2 delta = (uv - _Jet.xy) * aspect;
                float2 axis = _Jet.zw * aspect;
                float invLength=rsqrt(max(1e-8,dot(axis,axis)));
                float t = saturate(dot(delta,axis)*invLength*invLength);
                float2 dist = delta - axis * t;
                float radius = max(0.0001, _Heat.y * (1 + 2.1 * t));
                float d2=dot(dist,dist)/(radius*radius);
                if(d2>4) return 0;
                float z=lerp(_Heat.z,_Heat.w,t);
                float visible=(_Capture.x>0 && z>0)?smoothstep(z-max(1,z*.003),z,depth):1;
                float weight=visible*exp2(-2.8*d2)*(1-t*t);
                advection=axis*invLength;
                return _Heat.x*weight;
            }

            float3 exposedDisc(float2 uv, float2 aspect)
            {
                float flux = _Sun.w;
                if (_ClipSun > 0.5)
                {
                    float depth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, depthUV(_Sun.xy));
                    flux *= step(0.998, Linear01Depth(depth));
                }
                float2 p = (uv - _Sun.xy) * aspect;
                float r = length(p);
                float s = max(_Sun.z, 0.00001);
                float edge = 0.8 * abs(_MainTex_TexelSize.y);
                float core = 1.0 - smoothstep(s - edge, s + edge, r);
                float limb = 0.46 + 0.64 * sqrt(saturate(1 - dot(p,p) / (s * s)));
                float falloff = r / max(0.005, 1.7 * s);
                float veil = 0.51 / (1.0 + falloff * falloff);
                float spikes = 0;
                if (_Iris.x > 0 && r > 0.00001 && r < _Iris.z)
                {
                    float sector = 6.2831853 / _Iris.x;
                    float angle = atan2(p.y,p.x) - _Iris.w;
                    float tangent = (frac(angle / sector + 0.5) - 0.5) * sector;
                    float across = abs(sin(tangent)) * r;
                    float width = max(0.6 * abs(_MainTex_TexelSize.y), s * 0.076);
                    float envelope = saturate(1 - r / max(0.001, _Iris.z));
                    spikes = _Iris.y * exp2(-1.7 * across / width) * envelope * envelope;
                }
                float3 light = float3(1,0.956,0.84) * (1.75 * core * limb + _FlareScale * (veil + spikes));
                if (_Lens.w < 0.5)
                {
                    float2 v = (uv - 0.5) * aspect;
                    float2 axis = (_Sun.xy - 0.5) * aspect;
                    float nearRing = length(v + 0.34 * axis) / (0.041 + s);
                    float farRing = length(v + 0.79 * axis) / (0.075 + s);
                    float3 first = float3(0.012,0.035,0.019) * (1 - smoothstep(0.75, 1.0, nearRing));
                    float3 second = float3(0.035,0.016,0.011) * exp2(-16 * abs(farRing - 1));
                    light += _FlareScale * (first + second);
                }
                return flux * light;
            }

            float3 disc(sampler2D field,float2 uv,float2 span,float mirror)
            {
                float3 sum=0;
                // Equal-area spiral. On a reflector, reserve the centre for the obstruction.
                [unroll] for(int j=0;j<12;++j)
                {
                    float t=(j+.5)/12;
                    float r=sqrt(lerp(.23*mirror,1,t));
                    float a=j*2.39996323;
                    sum+=tex2Dlod(field,float4(uv+span*r*float2(cos(a),sin(a)),0,0)).rgb;
                }
                return sum/12;
            }

            float4 capture(v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float2 texel = abs(_MainTex_TexelSize.xy);
                float2 aspect = float2(_MainTex_TexelSize.z * texel.y, 1);
                float blur = 0;
                float depth=1e8;
                #if defined(RECAM_DOF)
                depth=metres(uv);
                #elif defined(RECAM_AIR)
                if(_Capture.x>0) depth=metres(uv);
                #endif
                #if defined(RECAM_AIR)
                float2 axis;
                float jet=exhaust(uv,aspect,depth,axis);
                float width=_Air.x;
                if(_Capture.x>0) width*=sqrt(saturate(depth/_Capture.x));
                float frozen=_Capture.w>0?_Capture.y:(_Capture.y>0?_Capture.y:1);
                UNITY_BRANCH if(width+jet>.045)
                {
                    float2 displacement=shimmer(uv*aspect,_Air.y)*(width*frozen);
                    // Local plumes advect along the nozzle axis, independently of the ambient wind.
                    UNITY_BRANCH if(jet>.045)
                        displacement+=shimmer(uv*aspect*1.9-axis*_Air.y*.82,_Air.y*2.1)*jet*sqrt(frozen);
                    uv+=displacement*texel;
                }
                uv = clamp(uv, texel * 0.5, 1 - texel * 0.5);
                blur=min((width+jet)*lerp(.58,.25,frozen),4);
                blur=sqrt(blur*blur+_Capture.z*_Capture.z);
                #endif
                float4 scene = tex2D(_MainTex, uv);
                #if defined(RECAM_DOF)
                float invZ=rcp(max(.0001,depth));
                float radius=min(13,abs(_Lens.y*(1-_Lens.z*invZ)+_FocusTrim.x*(1-_FocusTrim.y*invZ)));
                float size=sqrt(radius*radius+blur*blur);
                UNITY_BRANCH if(size>1.45)
                {
                    UNITY_BRANCH if(_Wide>.5 && size>3.5)
                        scene.rgb=disc(_Reduced,uv,texel*sqrt(size*size-10),_Lens.w);
                    else
                        scene.rgb=disc(_MainTex,uv,texel*size,_Lens.w);
                }
                else if(size>.075)
                {
                    // A bilinear four-tap disk gives a continuous subpixel focus pull.
                    float2 d=texel*size*lerp(.49,.56,_Lens.w);
                    float2 e=d*float2(-1,1);
                    scene.rgb=(tex2Dlod(_MainTex,float4(uv+d,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-d,0,0)).rgb+
                        tex2Dlod(_MainTex,float4(uv+e,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-e,0,0)).rgb)*.25;
                }
                #elif defined(RECAM_AIR)
                // Pack a symmetric 5x5 kernel into nine bilinear reads only for stronger seeing.
                // At blur=1.25 the inner four taps already encode a 3x3 binomial kernel.
                UNITY_BRANCH if(blur>1.25)
                {
                    float k=saturate((blur-1.25)/2.75);
                    float2 d=texel*(1+.43*k), e=d*float2(-1,1);
                    float side=.25+.1*k, centre=1-2*side;
                    float3 edges=tex2Dlod(_MainTex,float4(uv+float2(d.x,0),0,0)).rgb+
                                 tex2Dlod(_MainTex,float4(uv-float2(d.x,0),0,0)).rgb+
                                 tex2Dlod(_MainTex,float4(uv+float2(0,d.y),0,0)).rgb+
                                 tex2Dlod(_MainTex,float4(uv-float2(0,d.y),0,0)).rgb;
                    float3 corners=tex2Dlod(_MainTex,float4(uv+d,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-d,0,0)).rgb+
                                   tex2Dlod(_MainTex,float4(uv+e,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-e,0,0)).rgb;
                    scene.rgb=scene.rgb*(centre*centre)+edges*(centre*side)+corners*(side*side);
                }
                else if(blur>.045)
                {
                    float2 d=texel*blur*.4, e=d*float2(-1,1);
                    scene.rgb=(tex2Dlod(_MainTex,float4(uv+d,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-d,0,0)).rgb+
                        tex2Dlod(_MainTex,float4(uv+e,0,0)).rgb+tex2Dlod(_MainTex,float4(uv-e,0,0)).rgb)*.25;
                }
                #endif
                #if defined(RECAM_SUN)
                scene.rgb += exposedDisc(uv, aspect);
                #endif
                // Apply the exposure and noise in linear light, including the sRGB toe.
                bool encoded=_LensGamma>.5;
                #if !defined(RECAM_SENSOR)
                if(_Lens.x==1) return scene;
                #endif
                UNITY_BRANCH if(encoded)
                    scene.rgb=float3(GammaToLinearSpaceExact(scene.r),GammaToLinearSpaceExact(scene.g),GammaToLinearSpaceExact(scene.b));
                scene.rgb *= _Lens.x;
                #if defined(RECAM_SENSOR)
                scene.rgb=sensorResponse(scene.rgb,i.pos.xy);
                #endif
                UNITY_BRANCH if(encoded)
                    scene.rgb=float3(LinearToGammaSpaceExact(scene.r),LinearToGammaSpaceExact(scene.g),LinearToGammaSpaceExact(scene.b));
                scene.rgb=min(scene.rgb,65504);
                return scene;
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment downsample
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 downsample(v2f_img i) : SV_Target
            {
                float2 d=abs(_MainTex_TexelSize.xy),e=d*float2(-1,1);
                return .25*(tex2D(_MainTex,i.uv+d)+tex2D(_MainTex,i.uv-d)+tex2D(_MainTex,i.uv+e)+tex2D(_MainTex,i.uv-e));
            }
            ENDCG
        }
    }
    Fallback Off
}
