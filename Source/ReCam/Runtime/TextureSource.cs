using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ReCam
{
    // Normalize GameDatabase URLs in one place, for preview, diagnostics and rendering.
    internal static class TextureSource
    {
        internal static string PathFor(string url)
        {
            if(string.IsNullOrWhiteSpace(url)) return null;
            string name=url.Trim().Replace('\\','/');
            if(name.StartsWith("BUILTIN:",StringComparison.OrdinalIgnoreCase)) name=name.Substring(8).Trim();
            if(name.StartsWith("GameData/",StringComparison.OrdinalIgnoreCase)) name=name.Substring(9);
            if(name.Length==0 || name.StartsWith("/") || name.IndexOf(':')>=0 || name.IndexOf('\0')>=0) return null;
            foreach(string part in name.Split('/'))
                if(part.Length==0 || part.TrimEnd()!=part || part=="." || part=="..") return null;
            foreach(string suffix in new[]{".png",".dds",".tga",".jpg",".jpeg",".mbm",".bmp"})
                if(name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                { name=name.Substring(0,name.Length-suffix.Length); break; }
            if(name.Length==0 || name.EndsWith("/") || name==".cube" || name.EndsWith("/.cube",StringComparison.OrdinalIgnoreCase)) return null;
            return name.IndexOf('/')<0 ? "TUFX/Textures/"+name : name;
        }
        internal static bool ValidLut(Texture t) => t && (t is Texture3D cube ?
            cube.width>=2 && cube.width==cube.depth && cube.width==cube.height :
            t is Texture2D && Math.Min(t.width,t.height)>=2 &&
            (t.width==t.height*t.height || t.height==t.width*t.width));

        // Standard RGB .cube tables, red varies fastest. No external includes or arbitrary file paths.
        internal static Texture3D ReadCube(string gameData,string relative)
        {
            if(string.IsNullOrEmpty(relative) || !relative.EndsWith(".cube",StringComparison.OrdinalIgnoreCase)
                || PathFor(relative)!=relative) return null;
            string root=Path.GetFullPath(gameData).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string path=Path.GetFullPath(Path.Combine(root,relative));
            if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
            if(new FileInfo(path).Length>32*1024*1024) throw new InvalidDataException("LUT > 32 MiB");
            int n=0,index=0;
            Color[] values=null;
            Vector3 min=Vector3.zero,max=Vector3.one;
            var split=new[]{' ','\t'};
            foreach(string raw in File.ReadLines(path))
            {
                int comment=raw.IndexOf('#');
                string line=(comment<0?raw:raw.Substring(0,comment)).Trim();
                if(line.Length==0) continue;
                string[] v=line.Split(split,StringSplitOptions.RemoveEmptyEntries);
                if(v[0].Equals("TITLE",StringComparison.OrdinalIgnoreCase)) continue;
                if(v[0].Equals("LUT_3D_SIZE",StringComparison.OrdinalIgnoreCase) && v.Length==2 && n==0)
                {
                    if(!int.TryParse(v[1],out n) || n<2 || n>65) throw new InvalidDataException("LUT_3D_SIZE 2–65");
                    values=new Color[n*n*n];
                }
                else if(v[0].Equals("DOMAIN_MIN",StringComparison.OrdinalIgnoreCase) && v.Length==4) min=Triple(v,1);
                else if(v[0].Equals("DOMAIN_MAX",StringComparison.OrdinalIgnoreCase) && v.Length==4) max=Triple(v,1);
                else if(v.Length==3 && values!=null && index<values.Length)
                {
                    var rgb=Triple(v,0);
                    values[index++]=new Color(rgb.x,rgb.y,rgb.z,1);
                }
                else throw new InvalidDataException("Invalid 3D LUT row "+index);
            }
            if(values==null || index!=values.Length || min.x>=max.x || min.y>=max.y || min.z>=max.z)
                throw new InvalidDataException("Invalid LUT size or domain");
            if(min!=Vector3.zero || max!=Vector3.one)
            {
                // Apply input domain once, keeping the shader path identical for ordinary LUTs.
                var mapped=new Color[index];
                for(int i=0;i<index;i++)
                {
                    float At(int axis,int c) => (n-1)*Mathf.InverseLerp(min[axis],max[axis],c/(float)(n-1));
                    float x=At(0,i%n),y=At(1,i/n%n),z=At(2,i/(n*n));
                    int a=Math.Min((int)x,n-2),b=Math.Min((int)y,n-2),c0=Math.Min((int)z,n-2);
                    Color Row(int k) => Color.Lerp(values[k],values[k+1],x-a);
                    Color Plane(int k) => Color.Lerp(Row(k),Row(k+n),y-b);
                    int baseIndex=a+n*(b+c0*n);
                    mapped[i]=Color.Lerp(Plane(baseIndex),Plane(baseIndex+n*n),z-c0);
                }
                values=mapped;
            }
            var lut=new Texture3D(n,n,n,TextureFormat.RGBAHalf,false)
            {
                name=relative,hideFlags=HideFlags.HideAndDontSave,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            try { lut.SetPixels(values); lut.Apply(false,true); return lut; }
            catch { UnityEngine.Object.Destroy(lut); throw; }
        }
        static Vector3 Triple(string[] parts,int start)
        {
            var value=Vector3.zero;
            for(int i=0;i<3;i++)
            {
                if(!float.TryParse(parts[start+i],NumberStyles.Float,CultureInfo.InvariantCulture,out var f)
                    || !(f>=-65504 && f<=65504)) throw new InvalidDataException("Invalid LUT value");
                value[i]=f;
            }
            return value;
        }
    }
}
