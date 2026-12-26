using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace ReCam
{
    internal sealed class ShotAssistant : IDisposable
    {
        readonly List<ShotChat.Message> conversation=new List<ShotChat.Message>();
        readonly RenderTexture[] previews=new RenderTexture[3];
        readonly string endpoint=Environment.GetEnvironmentVariable("RECAM_AI_URL")??ShotChat.DefaultUrl;
        readonly string model=Environment.GetEnvironmentVariable("RECAM_AI_MODEL")??"gpt-4.1-mini";
        UnityWebRequest request;
        const string Example="12 秒，发射塔侧面低角度开始，逐渐拉远，最后从侧后方俯拍。";
        const string HttpFailure="请求失败（HTTP {0}），请检查网络、模型和密钥。";
        const string PathFailure="未应用路径。{0}";
        string prompt;
        string answer,previous,sent,status,pathError;
        long responseCode;
        bool attach,collect;
        int frames,zoom;
        public bool NeedsFrame { get; private set; }

        public void Tick(ShotDirector director)
        {
            if(!director.Playing) collect=false;
            NeedsFrame=collect && frames<3 && director.Progress>=(frames==0?0:frames==1?.5f:.985f);
            if(request==null) return;
            if(request.downloadedBytes>131072) { Cancel(); status="回复过长，已停止请求。"; return; }
            if(!request.isDone) return;
            try
            {
                if(request.isNetworkError || request.isHttpError)
                {
                    responseCode=request.responseCode;
                    status=HttpFailure;
                    return;
                }
                string csv,note;
                var error=ShotChat.Read(request.downloadHandler.text,out note,out csv);
                if(error!=null) { pathError=error; status=PathFailure; return; }
                answer=csv;
                conversation.Add(new ShotChat.Message("user",sent));
                conversation.Add(new ShotChat.Message("assistant",note+"\n"+csv));
                if(conversation.Count>12) conversation.RemoveRange(0,2);
                prompt="";
                status="已生成新方案。试拍会暂时移动游戏中的相机。";
            }
            catch(Exception) { status="无法解析回复，已保留原路径。"; }
            finally { Cancel(); }
        }

        public void Capture(RenderTexture source)
        {
            if(!NeedsFrame || frames>=3) return;
            NeedsFrame=false;
            int h=Mathf.Clamp(Mathf.RoundToInt(448f*source.height/source.width),100,448);
            var target=previews[frames];
            if(!target || target.height!=h)
            {
                if(target) { target.Release(); UnityEngine.Object.Destroy(target); }
                target=previews[frames]=new RenderTexture(448,h,0,RenderTextureFormat.ARGB32)
                    { hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear };
            }
            Graphics.Blit(source,target);
            zoom=frames++;
            attach=false;
        }

        List<byte[]> Images()
        {
            var output=new List<byte[]>();
            var old=RenderTexture.active;
            try
            {
                for(int i=0;i<frames;i++)
                {
                    var rt=previews[i];
                    var cpu=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                    try
                    {
                        RenderTexture.active=rt;
                        cpu.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);
                        output.Add(cpu.EncodeToJPG(82));
                    }
                    finally { UnityEngine.Object.Destroy(cpu); }
                }
            }
            finally { RenderTexture.active=old; }
            return output;
        }

        void Send(ShotDirector director)
        {
            Uri site;
            if(!ShotChat.Allowed(endpoint,out site)) { status="仅支持 HTTPS 或本机地址。"; return; }
            string description=prompt??L.T(Example);
            if(string.IsNullOrWhiteSpace(description)) { status="请填写镜头描述。"; return; }
            string key=Environment.GetEnvironmentVariable("RECAM_AI_KEY");
            if(string.IsNullOrWhiteSpace(key) && endpoint==ShotChat.DefaultUrl) key=Environment.GetEnvironmentVariable("OPENAI_API_KEY");
            if(string.IsNullOrWhiteSpace(key) && !site.IsLoopback) { status="请设置 RECAM_AI_KEY 环境变量，再启动游戏。"; return; }
            try
            {
                sent=description.Trim();
                var json=ShotChat.Request(model,conversation,sent,answer??director.Export(),attach?Images():null);
                attach=false;
                request=new UnityWebRequest(site.AbsoluteUri,"POST")
                {
                    uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)),
                    downloadHandler=new DownloadHandlerBuffer(),
                    timeout=60,redirectLimit=0
                };
                request.SetRequestHeader("Content-Type","application/json");
                if(!string.IsNullOrWhiteSpace(key)) request.SetRequestHeader("Authorization","Bearer "+key.Trim());
                request.SendWebRequest();
                status="正在生成…";
            }
            catch(Exception) { Cancel(); status="请求未完成，请核对接口设置。"; }
        }

        void Cancel()
        {
            if(request!=null) { if(!request.isDone) request.Abort(); request.Dispose(); request=null; }
        }

        public void Draw(ShotDirector director,CameraSettings lens,bool allow)
        {
            Uri site;
            GUILayout.Label(ShotChat.Allowed(endpoint,out site)?site.Authority+"    /    "+model:L.T("接口地址无效"));
            GUILayout.Label(L.T("只按发送按钮时联网。发送文字与参考关键帧，可能产生 API 费用。"));
            if(frames>0)
            {
                var img=previews[zoom];
                var rect=GUILayoutUtility.GetRect(300,Mathf.Min(210,372f*img.height/img.width),GUILayout.ExpandWidth(true));
                GUI.DrawTexture(rect,img,ScaleMode.ScaleToFit);
                GUILayout.BeginHorizontal();
                for(int i=0;i<frames;i++) if(GUILayout.Button(i==0?L.T("开场"):i==1?L.T("中段"):L.T("收尾"))) zoom=i;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if(director.Playing)
            {
                if(GUILayout.Button(L.T("停止试拍"))) director.Stop();
            }
            else
            {
                bool old=GUI.enabled;
                GUI.enabled=allow;
                if(GUILayout.Button(answer==null?L.T("试拍当前路径"):L.T("试拍 AI 方案")))
                {
                    string error=null;
                    if(answer!=null)
                    {
                        var before=director.Export();
                        error=director.Import(answer);
                        if(error==null) previous=before;
                    }
                    if(error==null && director.Play(lens))
                    {
                        frames=zoom=0; collect=true; attach=false;
                    }
                    status=error??director.Status;
                }
                GUI.enabled=old;
                if(previous!=null && GUILayout.Button(L.T("还原路径")))
                {
                    status=director.Import(previous);
                    if(status==null) { previous=null; status="已还原"; }
                }
            }
            GUILayout.EndHorizontal();
            for(int i=0;i<conversation.Count;i++)
            {
                var msg=conversation[i];
                bool user=msg.role=="user";
                string row=user?msg.content:msg.content.Split('\n')[0];
                GUILayout.Label((user?L.T("你  /  "):"AI  /  ")+row);
            }
            if(answer!=null)
            {
                GUILayout.Label(L.T("秒    /    水平角    /    仰角    /    距离    /    焦距"));
                GUILayout.Label(answer);
                if(GUILayout.Button(L.T("载入运镜编辑器")))
                {
                    var before=director.Export();
                    status=director.Import(answer);
                    if(status==null) { previous=before; status="已载入，可在运镜页修改"; }
                }
            }
            if(request==null)
            {
                string current=prompt??L.T(Example);
                string edited=GUILayout.TextArea(current,1200,GUILayout.MinHeight(56));
                if(edited!=current) prompt=edited;
                if(frames>0) attach=GUILayout.Toggle(attach,L.Format("仅下一次附上预览图（{0} 张）",frames));
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(conversation.Count==0?L.T("发送并生成"):L.T("发送修改意见"))) Send(director);
                if(GUILayout.Button(L.T("清空会话")))
                {
                    conversation.Clear(); answer=previous=status=pathError=null; prompt=""; attach=collect=false; frames=zoom=0;
                }
                GUILayout.EndHorizontal();
            }
            else if(GUILayout.Button(L.T("取消请求"))) { Cancel(); status="已取消"; }
            // Translate status at draw time. Never translate the user's prompt, replies or CSV.
            if(!string.IsNullOrEmpty(status))
                GUILayout.Label(status==HttpFailure ? L.Format(HttpFailure,responseCode) :
                    status==PathFailure ? L.Format(PathFailure,L.Message(pathError)) : L.Message(status));
        }

        public void Dispose()
        {
            Cancel();
            foreach(var rt in previews) if(rt) { rt.Release(); UnityEngine.Object.Destroy(rt); }
        }
    }
}
