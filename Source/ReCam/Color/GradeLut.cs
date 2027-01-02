using System;
using UnityEngine;

namespace ReCam
{
    // Only runs on profile or setting changes. Curve interpolation is done once per texel.
    internal sealed class GradeLut : IDisposable
    {
        readonly Material bake;
        readonly Texture2D curves;
        readonly Color[] ramp = new Color[512];
        readonly RenderTexture strip;
        CamEffect source, snapshot;
        internal int BakeCount { get; private set; }
        internal bool DisplayDomain { get; private set; }
        internal bool MapsHighlights { get; private set; }
        internal bool Ready => strip.IsCreated();
        static readonly Vector4 Wheel = new Vector4(1,1,1,0);
        static readonly string[] Keys = { "RedCurve", "GreenCurve", "BlueCurve", "MasterCurve",
            "HueVsHueCurve", "HueVsSatCurve", "SatVsSatCurve", "LumVsSatCurve" };

        internal GradeLut(Shader shader)
        {
            bake = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            // These are lookup tables. Opt out of forced anisotropy without
            // changing the game's texture settings or the user's LUT assets.
            strip = new RenderTexture(1024,32,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 0,
                  hideFlags = HideFlags.HideAndDontSave };
            curves = new Texture2D(256,2,TextureFormat.RGBAFloat,false,true)
                { wrapMode = TextureWrapMode.Clamp, anisoLevel = 0, hideFlags = HideFlags.HideAndDontSave };
        }

        static Vector4 Mixer(CamEffect e, string to) => .01f * new Vector4(
            e.Float("Mixer"+to+"OutRedIn",to=="Red"?100:0),
            e.Float("Mixer"+to+"OutGreenIn",to=="Green"?100:0),
            e.Float("Mixer"+to+"OutBlueIn",to=="Blue"?100:0),0);

        static Vector4 WheelOffset(Vector4 v)
        {
            float gray = .2126f*v.x+.7152f*v.y+.0722f*v.z;
            return v+Vector4.one*(v.w-gray);
        }
        static bool Is(string s,string value) => string.Equals(s,value,StringComparison.OrdinalIgnoreCase);

        // Lens changes and unrelated filter edits also increment the scene revision. Keep
        // a value snapshot so these edits need no grade upload or render pass.
        bool Reusable(CamEffect effect)
        {
            if (source!=effect || snapshot==null || !strip.IsCreated() ||
                effect.Values.Count!=snapshot.Values.Count || effect.Curves.Count!=snapshot.Curves.Count) return false;
            foreach(var value in effect.Values)
                if (!snapshot.Values.TryGetValue(value.Key,out var old) || old!=value.Value) return false;
            foreach(var curve in effect.Curves)
                if (!snapshot.Curves.TryGetValue(curve.Key,out var oldCurve) || oldCurve!=curve.Value) return false;
            return true;
        }

        internal static bool IsStripOrCube(Texture lut)
        {
            if (!lut) return false;
            int n = Math.Min(lut.width,lut.height);
            if (n<2) return false;
            if (lut is Texture3D cube) return cube.width==cube.height && cube.depth==n;
            return lut is Texture2D && Math.Max(lut.width,lut.height)==n*n;
        }

        public Texture Bake(CamEffect e, Func<string, Texture> texture)
        {
            if (Reusable(e)) return strip;
            string grading=e.Text("GradingMode");
            bool low=Is(grading,"LowDefinitionRange") || Is(grading,"LDR");
            DisplayDomain=low;
            bool external=Is(grading,"External");
            string path=external?e.Text("ExternalLut"):low?e.Text("LdrLut"):null;
            var lut=string.IsNullOrWhiteSpace(path)?null:texture(path);
            bool valid=IsStripOrCube(lut);
            bool cube=valid && lut is Texture3D;
            float strength=valid ? (external?1:Mathf.Clamp01(e.Float("LdrLutContribution",1))) : 0;
            bake.SetTexture("_UserLut",valid && !cube?lut:Texture2D.whiteTexture);
            bake.SetTexture("_UserCube",cube?lut:null);
            bake.SetVector("_External",new Vector4(valid?Math.Min(lut.width,lut.height):2,strength,
                cube?2:valid && lut.height>lut.width?1:0,external?2:low?1:0));
            bool useRGB = false;
            for(int c=0;c<8;c++)
            {
                CamCurve curve;
                bool custom = e.Curves.TryGetValue(Keys[c],out curve);
                if (custom && c<4) useRGB=true;
                for(int i=0;i<256;i++)
                {
                    float t=i/255f;
                    ramp[i+(c/4)*256][c%4]=custom ? curve.Evaluate(t) : c<4?t:.5f;
                }
            }
            curves.SetPixelData(ramp,0);
            curves.Apply(false,false);
            bake.SetTexture("_Curves",curves);
            var white=e.Vector("ColorFilter",Vector4.one);
            float t0=e.Float("Temperature")*.003f, tint=e.Float("Tint")*.0025f;
            bake.SetVector("_Balance",Vector4.Scale(white,new Vector4(1+t0+tint*.5f,1-tint,1-t0+tint*.5f,1)));
            bake.SetVector("_MixR",Mixer(e,"Red"));
            bake.SetVector("_MixG",Mixer(e,"Green"));
            bake.SetVector("_MixB",Mixer(e,"Blue"));
            bake.SetVector("_Lift",WheelOffset(e.Vector("Lift",Wheel)));
            bake.SetVector("_Gain",Vector4.one+WheelOffset(e.Vector("Gain",Wheel)));
            Vector4 g=Vector4.one+WheelOffset(e.Vector("Gamma",Wheel));
            for(int i=0;i<3;i++) g[i]=1/Mathf.Max(.01f,g[i]);
            bake.SetVector("_GammaWheel",g);
            bake.SetVector("_Adjust", new Vector4(low?1:Mathf.Pow(2,Mathf.Clamp(e.Float("PostExposure"),-16,16)),
                e.Float("HueShift")/360f,1+e.Float("Saturation")*.01f,1+e.Float("Contrast")*.01f));
            string mode=e.Text("Tonemapper");
            int tone=low?0:Is(mode,"ACES")?1:Is(mode,"Neutral")?2:Is(mode,"Custom")?3:0;
            MapsHighlights=tone!=0 || (external && valid);
            bake.SetVector("_Tone",new Vector4(tone,
                low?Mathf.Max(0,1+e.Float("Brightness")*.01f):1,useRGB?1:0,0));
            bake.SetVector("_Toe",new Vector4(e.Float("ToneCurveToeStrength"),e.Float("ToneCurveToeLength",.5f),
                e.Float("ToneCurveGamma",1),0));
            bake.SetVector("_Shoulder",new Vector4(e.Float("ToneCurveShoulderStrength"),
                e.Float("ToneCurveShoulderLength",.5f),e.Float("ToneCurveShoulderAngle"),0));
            var previous=RenderTexture.active;
            try { Graphics.Blit(null,strip,bake,0); }
            finally { RenderTexture.active=previous; }
            source=e; snapshot=e.Clone(); BakeCount++;
            return strip;
        }

        public void Dispose()
        {
            strip.Release();
            Release(strip); Release(curves); Release(bake);
        }
        internal static void Release(UnityEngine.Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
