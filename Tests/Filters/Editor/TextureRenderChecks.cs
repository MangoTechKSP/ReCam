using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReCam.EditorTools
{
    public static class TextureRenderChecks
    {
        // Standard .cube order has R changing fastest, then G, then B.
        const string Identity =
            "0 0 0\n1 0 0\n0 1 0\n1 1 0\n0 0 1\n1 0 1\n0 1 1\n1 1 1 # end\n";
        const string FileName = "Look/Example.CuBe";

        static void Require(bool test,string message)
        {
            if (!test) throw new InvalidOperationException("[ReCamTest] Texture source: "+message);
        }

        static void CheckDomain(Texture3D lut)
        {
            // Runtime uploads are deliberately non-readable. Read back the actual GPU half
            // values so axis swaps or an ignored DOMAIN_* cannot pass as a valid texture.
            Require(lut && TextureSource.ValidLut(lut) && lut.width==2 &&
                lut.format==TextureFormat.RGBAHalf && lut.wrapMode==TextureWrapMode.Clamp,"GPU LUT dimensions");
            var request=AsyncGPUReadback.Request(lut,0);
            request.WaitForCompletion();
            Require(!request.hasError && request.done,"3D readback");
            for(int z=0;z<2;z++)
            {
                var bytes=request.GetData<ushort>(request.layerCount>1?z:0);
                for(int y=0;y<2;y++) for(int x=0;x<2;x++)
                {
                    int offset=4*(x+2*y+(request.layerCount>1?0:4*z));
                    // DOMAIN_MIN -1 0 -1, DOMAIN_MAX 1 2 3
                    Require(bytes[offset]==Mathf.FloatToHalf((x+1)*.5f) &&
                        bytes[offset+1]==Mathf.FloatToHalf(y*.5f) &&
                        bytes[offset+2]==Mathf.FloatToHalf((z+1)*.25f) &&
                        bytes[offset+3]==Mathf.FloatToHalf(1),"wrong domain sample "+x+","+y+","+z);
                }
            }
        }

        static void Invalid(string root,string data)
        {
            File.WriteAllText(Path.Combine(root,FileName),data);
            Texture3D result=null;
            try { result=TextureSource.ReadCube(root,FileName); }
            catch(InvalidDataException) { return; }
            finally { if(result) Object.DestroyImmediate(result); }
            throw new InvalidOperationException("[ReCamTest] damaged LUT accepted");
        }

        static void Diagnostics(Texture3D cube,Texture2D strip,Texture2D square)
        {
            var p=new CamProfile {Name="probe",Antialiasing="FastApproximateAntialiasing"};
            p.PrimaryAA.Set("fastMODE","True");
            var grade=p.Ensure("ColorGrading");
            grade.Set("sATUration","3.5E+01");
            grade.Set("GradingMode","external");
            grade.Set("ExternaLLut",FileName);
            grade.Set("LdrLut","strip");
            var bloom=p.Ensure("Bloom");
            bloom.Set("Color","1,0.5,0");
            bloom.Set("DirtTexture","square");
            p.Ensure("DisabledUnknown").Enabled=false;
            Texture Resolve(string key)
            {
                if (key==FileName) return cube;
                if (key=="strip") return strip;
                if (key=="square") return square;
                return null;
            }
            List<string> issues=ProfileCheck.Inspect(p,Resolve);
            Require(issues.Count==0,"valid fixture: "+string.Join(", ",issues));
            grade.Set("ExternaLLut",null);
            grade.Set("LdrLut","square");
            grade.Set("Typo",1);
            grade.Set("sATUration","NaN");
            grade.Curves["UnusedCurve"]=new CamCurve(new[]{"0,0,1,1","1,1,1,1"});
            grade.Extra.Add(new ProfileBlock("Extension"));
            bloom.Set("DirtTexture","Missing/Test.png");
            p.Ensure("ChromaticAberration").Set("SpectralLut",FileName);
            p.Ensure("Unrecognised");
            p.SecondaryAntialiasing="FakeAA";
            p.SecondaryAA.Set("quality","Impossible");
            issues=ProfileCheck.Inspect(p,Resolve);
            foreach(string tag in new[]{"ColorGrading.ExternalLut","ColorGrading.LdrLut","ColorGrading.Typo",
                "sATUration","UnusedCurve","Extension","Missing/Test.png","ChromaticAberration.SpectralLut",
                "Unrecognised","FakeAA","Impossible"})
                Require(issues.Exists(x=>x.IndexOf(tag,StringComparison.OrdinalIgnoreCase)>=0),
                    "missing warning "+tag+" in "+string.Join(", ",issues));
            Require(grade.Text("Typo")=="1" && grade.Text("sATUration")=="NaN" &&
                bloom.Text("DirtTexture")=="Missing/Test.png" && !p.Effects["DisabledUnknown"].Enabled,
                "checking modified the profile");
        }

        public static void Run(string root)
        {
            Require(TextureSource.PathFor(@" bUiLtIn:  gAmEdAtA\Look\Example.CuBe ")==FileName,"prefix parsing");
            Require(TextureSource.PathFor("SpectralLut_BlueRed.TgA")=="TUFX/Textures/SpectralLut_BlueRed","fallback path");
            Require(TextureSource.PathFor("Effects/Dust.DDS")=="Effects/Dust","texture extension");
            foreach(string malformed in new[]{null," ","..","Look/../Table.cube","/volume/abs.cube",
                @"C:\abs.cube","Look//table","Look/./table","Look/.png","Look/file\0.cube"})
                Require(TextureSource.PathFor(malformed)==null,"invalid path accepted: "+malformed);
            string folder=Path.Combine(root,"texture-check-"+Guid.NewGuid().ToString("N"));
            string look=Path.Combine(folder,"Look");
            string file=Path.Combine(folder,FileName);
            Directory.CreateDirectory(look);
            Texture3D cube=null,nonCube=null;
            Texture2D strip=null,tall=null,square=null;
            try
            {
                Require(!TextureSource.ReadCube(folder,FileName) && !TextureSource.ReadCube(folder,"../Example.cube"),
                    "missing file");
                strip=new Texture2D(16,4); tall=new Texture2D(4,16); square=new Texture2D(4,4);
                nonCube=new Texture3D(2,2,4,TextureFormat.RGBA32,false);
                Require(TextureSource.ValidLut(strip) && TextureSource.ValidLut(tall) &&
                    !TextureSource.ValidLut(square) && !TextureSource.ValidLut(nonCube) &&
                    !TextureSource.ValidLut(null),"strip or volume detection");
                File.WriteAllText(file,"# test\ntitle \"RGB\"\nLuT_3d_SiZe 2\n"+
                    "domain_min -1 0 -1\nDOMAIN_MAX 1 2 3\n"+Identity);
                cube=TextureSource.ReadCube(folder,FileName);
                CheckDomain(cube);
                Diagnostics(cube,strip,square);
                const string header="LUT_3D_SIZE 2\n";
                foreach(string bad in new[]{"","LUT_1D_SIZE 2\n"+Identity,"LUT_3D_SIZE 66\n",
                    "LUT_3D_SIZE 1\n",header+"0 0 0\n",header+Identity+"0 1 1\n",
                    header+"DOMAIN_MIN 0 2 0\n"+Identity,header+Identity.Replace("0 0 0","NaN 0 0"),
                    header+Identity.Replace("1 1 1","1 1 1e20")})
                    Invalid(folder,bad);
            }
            finally
            {
                foreach(var t in new Texture[]{strip,tall,square,nonCube,cube}) if(t) Object.DestroyImmediate(t);
                if(File.Exists(file)) File.Delete(file);
                Directory.Delete(look);
                Directory.Delete(folder);
            }
            Debug.Log("[ReCamTest] TextureSource RGB domain readback, paths, invalid LUTs and profile diagnostics passed");
        }
    }
}
