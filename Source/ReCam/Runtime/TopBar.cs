using System;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        readonly ToolbarLayout top=new ToolbarLayout();
        static readonly string[] ZoomLabels={"24","35","50","85","100","200","500","1000"};
        GUIStyle topLabel;
        Rect topWindow;
        bool quickLens,topPointed,moreLens;
        bool GuidePreview => visible && options && state.TopBar && !replay.Playing &&
            !studio.Exposing && Application.isFocused && top.Guide.Width>0;
        int requestedTab=-1;
        Action<Rect,Texture,Color> paintTop;
        static readonly Action<Rect,Texture,Color> paintPrompt=PaintPrompt;
        ToolbarGlass glass;
        Action<RenderTexture> sampleGlass;
        bool glassFromEffect;
        int glassFrame=-1;
        Camera glassCamera;
        bool glassFailed;
        float nextGlassScan;

        static void PaintPrompt(Rect rect,Texture image,Color tint)
        {
            Color previous=GUI.color;
            try { GUI.color=tint; GUI.DrawTexture(rect,image); }
            finally { GUI.color=previous; }
        }

        void ResetTop()
        {
            ReleaseGlass();
            top.Reset();
            quickView=quickLens=topPointed=moreLens=false;
            requestedView=-1;
            requestedTab=-1;
        }

        void ReleaseGlass()
        {
            if(glass==null) return;
            Camera.onPostRender-=GlassAfterCamera;
            glass.Dispose(); glass=null;
            glassCamera=null; glassFrame=-1; nextGlassScan=0;
        }

        void GlassFault(Exception ex)
        {
            glassFailed=true;
            ReleaseGlass();
            Debug.LogWarning("[ReCam] Using flat toolbar. "+ex.Message);
        }

        void ConfigureGlass()
        {
            glassFromEffect=false;
            if(!top.Motion.Visible || !state.TopGlass || state.GlassStrength<=0 ||
                !Assets.GlassAvailable || glassFailed)
            {
                ReleaseGlass();
                return;
            }
            if(top.Highlight<=0) return;
            try
            {
                if(glass==null)
                {
                    if(sampleGlass==null) sampleGlass=RenderGlass;
                    glass=new ToolbarGlass(Assets.Find("Hidden/ReCam/Glass"));
                    Camera.onPostRender+=GlassAfterCamera;
                }
                // Without our own post-processing, locate a world camera without
                // installing a frame hook or touching the active TUFX layer.
                if(primary) { glassCamera=primary; return; }
                if(Time.unscaledTime<nextGlassScan && (!glassCamera || glassCamera.isActiveAndEnabled)) return;
                nextGlassScan=Time.unscaledTime+.5f;
                bool cockpit=state.Scene==Internal;
                if(cockpit) ResolveCabin();
                Camera world=cockpit && FlightCamera.fetch ? FlightCamera.fetch.mainCamera : null;
                int count=CollectCameras(),best=cockpit ? CockpitView.PrimaryRank-1 : 1;
                glassCamera=null;
                for(int i=0;i<count;i++)
                {
                    var camera=buffer[i]; buffer[i]=null;
                    int rank=cockpit ? CockpitView.Rank(camera,cabin,world) : Rank(camera);
                    if(rank>best) { glassCamera=camera; best=rank; }
                }
            }
            catch(Exception ex) { GlassFault(ex); }
        }

        void GlassAfterCamera(Camera camera)
        {
            if(glass==null || glassFromEffect || camera!=glassCamera || glassFrame==Time.frameCount) return;
            RenderGlass(camera.activeTexture);
        }

        void RenderGlass(RenderTexture source)
        {
            if(glass==null || top.Highlight<=0 || glassFrame==Time.frameCount) return;
            try
            {
                // Consume the temporary surface within the camera callback. Never
                // hold onto it, force an MSAA resolve or request a screen capture.
                if(source && (!source.IsCreated() || source.antiAliasing>1)) source=null;
                glass.Render(source,top,state.GlassStrength);
                glassFrame=Time.frameCount;
            }
            catch(Exception ex) { GlassFault(ex); }
        }

        bool UpdateTop(Vector2 pointer)
        {
            // Defer page changes until Update so the layout and repaint passes agree.
            bool views=(state.Scene==Flight || state.Scene==Internal) && !studio.Viewing && !replay.Playing;
            bool photo=views && PhotoAvailable;
            if(top.ShowViews!=views || top.ShowPhoto!=photo)
            {
                ResetTop();
                top.ShowViews=views;
                top.ShowPhoto=photo;
            }
            if(requestedTab==ToolbarApi.PhotoId)
            {
                ResetTop();
                if(photo && state.TopBar && Application.isFocused) RequestPhotoMode();
                return false;
            }
            if(requestedView>=0)
            {
                int mode=requestedView;
                requestedView=-1;
                if(views && state.TopBar && Application.isFocused) SwitchView(mode);
            }
            if(requestedTab==ToolbarApi.ViewId)
            {
                requestedTab=-1;
                quickLens=moreLens=false;
                quickView=views && !quickView;
            }
            else if(requestedTab>=0) quickView=false;
            if(requestedTab==ToolbarApi.AircraftId || requestedTab==ToolbarApi.TutorialId)
            {
                int item=requestedTab;
                requestedTab=-1;
                quickLens=moreLens=false;
                if(top.ShowVehicles && state.TopBar && Application.isFocused && !replay.Playing && !studio.Viewing)
                    vehicles?.Invoke(item,vehicleError);
            }
            if(requestedTab>=0)
            {
                int item=requestedTab;
                requestedTab=-1;
                var action=ToolbarNavigation.Click(item,visible,options,page,LensAllowed && !failed,moreLens);
                moreLens=false;
                if(action==ToolbarAction.ToggleQuickLens) quickLens=!quickLens;
                else
                {
                    quickLens=false;
                    if(action==ToolbarAction.Close) Toggle();
                    else
                    {
                        options=item==ToolbarNavigation.Options;
                        if(!options) page=item;
                        ResetPage();
                        if(!visible) Toggle();
                    }
                }
            }
            if(!state.TopBar || replay.Playing || studio.Exposing || !Application.isFocused)
            {
                if(top.Motion.Visible || quickLens || quickView) ResetTop();
                else top.Guide.Reset();
                return false;
            }
            top.Arrange(Screen.width,Screen.height,state.TopItems,state.TopScale,state.TopHintHeight,state.TopLineY);
            bool held=Input.GetMouseButton(0);
            bool handle=GuidePreview && !window.Contains(pointer) && !FocalSlider.Dragging &&
                top.Guide.OnHandle(pointer.x,pointer.y);
            if(handle && Input.GetMouseButtonDown(0))
            {
                top.Reset();
                top.Guide.StartDrag(pointer.y);
                quickView=quickLens=false;
                ReleaseGlass();
            }
            if(top.Guide.Dragging)
            {
                if(GuidePreview && (held || Input.GetMouseButtonUp(0)))
                {
                    int next=top.Guide.DragTo(pointer.y,top.MaxLineY);
                    if(next!=top.Guide.Y)
                    {
                        state.TopLineY=next;
                        state.Dirty=true; lastChange=Time.unscaledTime;
                        top.Arrange(Screen.width,Screen.height,state.TopItems,state.TopScale,state.TopHintHeight,next);
                    }
                }
                if(!held || !GuidePreview) top.Guide.EndDrag();
                return topPointed=true;
            }
            bool inBar=top.Strip.Contains(pointer) || ((quickLens || quickView) && top.Quick.Contains(pointer));
            if(!held && !Input.GetMouseButtonUp(0)) top.ReleasePress();
            bool free=!held && !Input.GetMouseButton(1) && !Input.GetMouseButton(2) &&
                !(visible && window.Contains(pointer));
            bool trigger=top.Guide.Sample(pointer.x,pointer.y,free,Time.unscaledDeltaTime);
            top.Motion.Tick(Time.unscaledTime,trigger,inBar || top.Pressed || (quickLens && FocalSlider.Dragging),state.TopDuration,state.TopBounce);
            if(Input.GetMouseButtonDown(0)) top.Press(pointer);
            if(!top.Motion.Open || (!inBar && Input.GetMouseButtonDown(0))) quickView=quickLens=false;
            topPointed=handle || top.Pointed(pointer,quickLens || quickView);
            if(top.Motion.Visible) top.Focus(pointer,Time.unscaledDeltaTime);
            ConfigureGlass();
            return topPointed;
        }

        void TopPosition()
        {
            bool wasChanged=GUI.changed; GUI.changed=false;
            state.TopBar=GUILayout.Toggle(state.TopBar,L.T("顶部快捷栏"));
            if(state.TopBar)
            {
                float max=Mathf.Max(33,top.MaxLineY);
                float shown=Mathf.Min(state.TopLineY,max);
                float next=Number(L.T("横线距顶部 px"),shown,32,max,false,true,reset:216);
                if(next!=shown) state.TopLineY=next;
                GUILayout.Label(L.T("向左调高，向右调低。也可上下拖动横条中央的三角形。"),dim);
            }
            if(GUI.changed)
            {
                state.Dirty=true; lastChange=Time.unscaledTime;
                if(!state.TopBar) ResetTop();
            }
            GUI.changed|=wasChanged;
        }

        void TopOptions()
        {
            GUILayout.Space(10);
            bool wasChanged=GUI.changed; GUI.changed=false;
            if(state.TopBar)
            {
                GUILayout.Label(L.T("靠近屏幕上方显示提示线，碰到横线或倒三角时整排按钮向下展开。"),dim);
                GUILayout.BeginHorizontal();
                for(int i=0;i<Tabs.Length;i++)
                {
                    int bit=1<<i;
                    bool on=GUILayout.Toggle((state.TopItems & bit)!=0,L.T(Tabs[i]),GUI.skin.button);
                    state.TopItems=on?state.TopItems|bit:state.TopItems&~bit;
                }
                GUILayout.EndHorizontal();
                state.TopHintHeight=Number(L.T("提示区高度 px"),state.TopHintHeight,48,200,false,true,reset:96);
                state.TopDuration=Number(L.T("展开用时 s"),state.TopDuration,.12f,.85f,reset:.36f);
                state.TopBounce=Number(L.T("回弹强度"),state.TopBounce,0,1,reset:.32f);
                state.TopScale=Number(L.T("图标大小"),state.TopScale,.75f,1.5f,reset:1);
                bool old=GUI.enabled;
                GUI.enabled=old && Assets.GlassAvailable && !glassFailed;
                state.TopGlass=GUILayout.Toggle(state.TopGlass,L.T("液态玻璃"));
                if(state.TopGlass) state.GlassStrength=Number(L.T("玻璃强度"),state.GlassStrength,0,1,reset:.8f);
                GUI.enabled=old;
            }
            if(GUI.changed)
            {
                state.Dirty=true; lastChange=Time.unscaledTime;
            }
            GUI.changed|=wasChanged;
        }

        void DrawTop()
        {
            if(paintTop==null) paintTop=PaintTile;
            if(topLabel==null)
            {
                topLabel=new GUIStyle(GUI.skin.label) { alignment=TextAnchor.MiddleCenter,
                    fontSize=14, fontStyle=FontStyle.Bold, wordWrap=false };
                topLabel.normal.textColor=Color.white;
            }
            topWindow=top.Strip;
            if(quickLens || quickView)
            {
                topWindow.xMin=Mathf.Min(topWindow.xMin,top.Quick.xMin);
                topWindow.xMax=Mathf.Max(topWindow.xMax,top.Quick.xMax);
                topWindow.yMax=top.Quick.yMax+3;
            }
            else if(top.Hovered>=0 && top.HoverTime>.55f)
            {
                float width=Mathf.Min(Screen.width,Mathf.Max(230,topWindow.width));
                topWindow=new Rect((Screen.width-width)*.5f,topWindow.y,width,topWindow.height+28);
            }
            int id=GetInstanceID() ^ 0x3ccb77;
            GUI.Window(id,topWindow,DrawTopWindow,GUIContent.none,GUIStyle.none);
            if(topPointed && Event.current.type==EventType.Repaint) GUI.BringWindowToFront(id);
        }

        Rect Local(Rect bounds)
        {
            bounds.position-=topWindow.position;
            return bounds;
        }

        void PaintTile(Rect rect,Texture texture,Color tint)
        {
            float upper;
            if(!top.Clip(ref rect,texture,out upper)) return;
            GUI.color=tint;
            GUI.DrawTextureWithTexCoords(Local(rect),texture,new Rect(0,0,1,upper));
        }

        void DrawTopWindow(int id)
        {
            if(Event.current.type==EventType.Repaint)
            {
                int current=quickView?ToolbarApi.ViewId:quickLens?1:visible?(options?5:page):-1;
                int flags=(state.Filter?1:0) | (LensActive?2:0) | (director.Playing?4:0) | (replay.NeedsFrame || studio.Busy?16:0);
                if(ViewMode!=0) flags|=1<<ToolbarApi.ViewId;
                Color old=GUI.color;
                try { top.Paint(paintTop,current,flags,glassFrame==Time.frameCount?glass:null,studio.Viewing?(bool?)!studio.Play:null); }
                finally { GUI.color=old; }
            }
            for(int i=0;i<top.Count;i++)
            {
                if(!top.Motion.Interactive) continue;
                int item=top.Item(i);
                if(GUI.Button(Local(top.HitArea(i)),GUIContent.none,GUIStyle.none))
                {
                    if(item==ToolbarApi.PauseId)
                    {
                        if(!HandlePlaybackKey()) ToolbarApi.TogglePause?.Invoke();
                    }
                    else requestedTab=item;
                }
            }
            if(Event.current.rawType==EventType.MouseUp) top.ReleasePress();
            if(quickView) DrawViewModes(Local(top.Quick));
            else if(quickLens) QuickCamera(Local(top.Quick));
            else if(top.Hovered>=0 && top.HoverTime>.55f)
            {
                string label=top.Hovered==ToolbarApi.PhotoId ? L.T("拍照模式")+"  ·  Alt + P" :
                    top.Hovered==ToolbarApi.ViewId ? L.T("飞行视角")+" · "+L.T(ViewModes[ViewMode]) :
                    top.Hovered==ToolbarApi.AircraftId ? L.T("飞机控制面板") :
                    top.Hovered==ToolbarApi.TutorialId ? L.T("飞机教程") :
                    top.Hovered==ToolbarApi.PauseId ?
                    (studio.Viewing?L.T(studio.Play?"暂停轨迹":"继续轨迹"):ToolbarApi.PauseHint?.Invoke()) :
                    top.Hovered==5?L.T("界面"):L.T(Tabs[top.Hovered]);
                if(string.IsNullOrEmpty(label)) return;
                float width=Mathf.Min(topWindow.width,Mathf.Max(94,topLabel.CalcSize(new GUIContent(label)).x+26));
                float center=topWindow.width*.5f;
                for(int slot=0;slot<top.Count;slot++)
                    if(top.Item(slot)==top.Hovered) center=Local(top.Bounds(slot)).center.x;
                var rect=new Rect(Mathf.Clamp(center-width*.5f,0,topWindow.width-width),Local(top.Quick).y,width,26);
                Backing(rect);
                GUI.Label(rect,label,topLabel);
            }
        }

        static void Backing(Rect area)
        {
            if(Event.current.type==EventType.Repaint)
                GUI.DrawTexture(area,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,
                    new Color(.075f,.128f,.175f,.94f),0,Mathf.Min(14,area.height*.39f));
        }

        void QuickCamera(Rect box)
        {
            Backing(box);
            float x=box.x+8,y=box.y+7,w=box.width-16;
            bool next=GUI.Toggle(new Rect(x,y,w*.45f,32),state.Camera,L.T("仿真相机"));
            if(next!=state.Camera) { state.Camera=next; state.Mark(); }
            GUI.Label(new Rect(x+w*.45f,y,w*.25f,32),
                (studio.Viewing?studio.Edit.Sample(studio.Timecode).Mm:(state.Scene==Flight && ShotDirector.CameraBusy)?effectiveFocal:state.Lens.FocalLength).ToString("0.#")+" mm",topLabel);
            if(GUI.Button(new Rect(x+w*.70f,y,w*.3f,32),L.T("更多设置"))) { requestedTab=1; moreLens=true; }
            int lens=GUI.Toolbar(new Rect(x,y+37,w,34),state.Lens.Lens,L.List(LensTypes));
            if(lens!=state.Lens.Lens) { state.Lens.Lens=lens; state.Mark(); }
            bool old=GUI.enabled;
            GUI.enabled=old && !director.Playing && !studio.Exposing && !studio.Encoding &&
                (studio.Viewing || !(state.Scene==Flight && ShotDirector.CameraBusy));
            float cell=w/ZoomLabels.Length;
            float lensMm=studio.Viewing?studio.Edit.Sample(studio.Timecode).Mm:state.Lens.FocalLength;
            float dragged=FocalSlider.Draw(new Rect(x,y+110,w,30),lensMm);
            if(dragged!=lensMm)
            {
                if(studio.Viewing)
                {
                    var key=studio.Edit.Sample(studio.Timecode);
                    key.Mm=dragged; SetManual(studio.Edit,key);
                }
                else ApplyFocal(dragged);
                editing="";
            }
            for(int i=0;i<ZoomLabels.Length;i++)
            {
                var bounds=new Rect(x+i*cell,y+76,cell-1,32);
                if(GUI.Button(bounds,ZoomLabels[i]))
                {
                    if(studio.Viewing)
                    {
                        var key=studio.Edit.Sample(studio.Timecode);
                        key.Mm=Focals[i]; SetManual(studio.Edit,key);
                    }
                    else ApplyFocal(Focals[i]);
                    editing="";
                }
            }
            GUI.enabled=old;
        }
    }
}
