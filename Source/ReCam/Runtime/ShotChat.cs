using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReCam
{
    // Data-only protocol. Responses are validated again by ShotPath before playback.
    internal static class ShotChat
    {
        internal const string DefaultUrl="https://api.openai.com/v1/chat/completions";
        const string Instructions="Design cinematic camera paths around a moving KSP vessel. Reply with one short line of explanation in the user's language followed by a newline and only plain numeric CSV, no header, no markdown. Each of 2-32 keys is seconds,yaw,pitch,distance,focal. Start t=0, strictly increasing seconds. Total 0.5-300 s. Yaw is relative degrees -3600..3600; pitch is camera elevation -89..89 deg (positive looks down). Distance is metres 2..60000. Use physical focal length 8..2000 mm. The sensor format is selectable. Subject stays centered. Preserve the user's creative intent on revisions. Avoid ground intersections and collisions. The optional frames are start, middle and end, in that order. No commands, no code.";
        [Serializable] internal class Message
        {
            public string role,content;
            internal Message(string r,string text) { role=r; content=text; }
        }
        [Serializable] sealed class TextPart { public string type="text"; public string text; }
        [Serializable] sealed class ImageRef { public string url; public string detail="low"; }
        [Serializable] sealed class ImagePart { public string type="image_url"; public ImageRef image_url=new ImageRef(); }
        [Serializable] sealed class Start { public string model; public int max_completion_tokens=1500; }
        [Serializable] sealed class Choice { public Message message=null; }
        [Serializable] sealed class Answer { public Choice[] choices=null; }

        internal static bool Allowed(string endpoint,out Uri site)
        {
            return Uri.TryCreate(endpoint,UriKind.Absolute,out site) && string.IsNullOrEmpty(site.UserInfo)
                && string.IsNullOrEmpty(site.Query) && string.IsNullOrEmpty(site.Fragment)
                && (site.Scheme=="https" || (site.IsLoopback && site.Scheme=="http"));
        }

        internal static string Request(string model,IList<Message> transcript,string text,string prior,List<byte[]> images)
        {
            var b=new StringBuilder(JsonUtility.ToJson(new Start { model=model }));
            b.Length--;
            b.Append(",\"messages\":[").Append(JsonUtility.ToJson(new Message("system",Instructions)));
            foreach(var turn in transcript) b.Append(',').Append(JsonUtility.ToJson(turn));
            if(!string.IsNullOrEmpty(prior)) text+="\nReference path:\n"+prior;
            if(images==null || images.Count==0) b.Append(',').Append(JsonUtility.ToJson(new Message("user",text)));
            else
            {
                b.Append(",{\"role\":\"user\",\"content\":[").Append(JsonUtility.ToJson(new TextPart { text=text }));
                foreach(byte[] image in images)
                {
                    var part=new ImagePart();
                    part.image_url.url="data:image/jpeg;base64,"+Convert.ToBase64String(image);
                    b.Append(',').Append(JsonUtility.ToJson(part));
                }
                b.Append("]}");
            }
            return b.Append("]}").ToString();
        }

        internal static string Read(string json,out string note,out string csv)
        {
            note=csv="";
            var answer=JsonUtility.FromJson<Answer>(json);
            if(answer?.choices==null || answer.choices.Length==0) return "未收到有效回复";
            string content=answer.choices[0]?.message?.content?.Trim();
            if(string.IsNullOrEmpty(content) || content.Length>10000) return "回复为空或过长";
            int first=content.IndexOf('\n');
            if(first>0 && !content.StartsWith("0") && !content.StartsWith("\u0060\u0060\u0060") &&
                !content.StartsWith("time,",StringComparison.OrdinalIgnoreCase))
            {
                note=content.Substring(0,first).Trim().Replace("<","").Replace(">","");
                if(note.Length>300) note=note.Substring(0,300);
                content=content.Substring(first+1);
            }
            ShotPath path;
            string issue=ShotPath.Parse(content,out path);
            if(issue!=null) return issue;
            csv=path.ToString();
            return null;
        }
    }
}
