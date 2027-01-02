using System;
using System.IO;
using System.Text;
using System.Globalization;

namespace ReCam
{
    // Only data files in the game's ReCam/Shots library may be opened here.
    internal static class ShotEditorFiles
    {
        internal const int Limit=8192;
        const string Extension=".recam";
        static readonly Encoding Utf8=new UTF8Encoding(false,true);

        static void CheckLink(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Linked shot paths are not supported.");
        }

        static string Folder(string root)
        {
            Directory.CreateDirectory(root);
            CheckLink(root);
            var dir=Directory.CreateDirectory(Path.Combine(root,"Shots"));
            CheckLink(dir.FullName);
            return dir.FullName;
        }

        internal static string[] List(string root)
        {
            var names=Directory.GetFiles(Folder(root),"*"+Extension,SearchOption.TopDirectoryOnly);
            for(int i=0;i<names.Length;i++) names[i]=Path.GetFileName(names[i]);
            Array.Sort(names,StringComparer.OrdinalIgnoreCase);
            Array.Reverse(names);
            return names;
        }

        internal static string Save(string root,string source,string title)
        {
            if(source.Length>Limit) throw new InvalidDataException("Shot too long.");
            var label=new StringBuilder();
            foreach(char c in title)
            {
                if(label.Length>=36) break;
                if(char.IsLetterOrDigit(c) || c=='-' || c=='_' || c==' ') label.Append(c);
            }
            string name=label.ToString().Trim();
            string prefix=DateTime.Now.ToString("yyyyMMdd-HHmmss-fff",CultureInfo.InvariantCulture);
            string file=prefix+(name.Length==0?"":" "+name)+Extension;
            string folder=Folder(root);
            string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
            bool created=false;
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    created=true;
                    byte[] bytes=Utf8.GetBytes(source);
                    stream.Write(bytes,0,bytes.Length);
                }
                File.Move(temp,Path.Combine(folder,file));
                created=false;
                return file;
            }
            finally { if(created) File.Delete(temp); }
        }

        internal static string Read(string root,string file)
        {
            if(string.IsNullOrEmpty(file) || file!=Path.GetFileName(file) || file.IndexOfAny(new[]{'/','\\',':'})>=0 ||
               !file.EndsWith(Extension,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid shot name.");
            string path=Path.Combine(Folder(root),file);
            CheckLink(path);
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new StreamReader(stream,Utf8,true))
            {
                if(stream.Length>4*Limit+4) throw new InvalidDataException("Shot too long.");
                var text=new char[Limit+1];
                int n=reader.ReadBlock(text,0,text.Length);
                if(n>Limit) throw new InvalidDataException("Shot too long.");
                return new string(text,0,n);
            }
        }
    }
}
