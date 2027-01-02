using System;
using System.Globalization;
using KSP.UI.Screens;
using UnityEngine;

namespace ReCam
{
    public sealed partial class ReCamScene
    {
        const string LockName="MangoTech.ReCam.Controls";
        static readonly string[] Tabs={"滤镜","镜头","运镜","运镜编程","回放"};
        static readonly string[] Labels={"调色","辉光","自动曝光","镜头畸变","色差","暗角","胶片颗粒","景深","运动模糊","环境光遮蔽","屏幕空间反射","散射"};
        static readonly string[] Modes={"关","FXAA","SMAA","TAA"};
        static readonly string[] LensTypes={"自动","折射镜","牛顿反射镜"};
        static readonly string[] Points={"自动","关","4","6","8","10","12"};
        static readonly int[] Rays={-1,0,4,6,8,10,12};
        static readonly int[] Focals={24,35,50,85,100,200,500,1000};
        ApplicationLauncherButton button;
        Texture2D icon;
        Rect window=new Rect(36,88,460,660);
        Vector2 scroll;
        int page=CaptureDesk.Home,effect=-1;
        readonly CaptureDesk desk=new CaptureDesk();
        int homeAction=CaptureDesk.NoAction;
        bool hidden,visible,locked,selecting,showAA,secondAA;
        string editing="",entry="",search="";
        GUIStyle title,dim,caption;
        float lastChange;
        int lastRev;
        float fps;
        bool options,advanced;
        GUISkin localSkin;
        readonly PanelStyles panelStyles=new PanelStyles();
        readonly RoundedSkin roundedSkin=new RoundedSkin();
        Font unicode;
        string fontLocale;

        void InitUI()
        {
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(ButtonGone);
            GameEvents.onHideUI.Add(Hide);
            GameEvents.onShowUI.Add(Show);
            if(ApplicationLauncher.Ready) AddButton();
        }
        void CloseUI()
        {
            desk.Dispose();
            FocalSlider.Release();
            panelStyles.Dispose();
            roundedSkin.Dispose();
            ReleaseGlass();
            top.Dispose();
            Unlock();
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(ButtonGone);
            GameEvents.onHideUI.Remove(Hide);
            GameEvents.onShowUI.Remove(Show);
            if(button && ApplicationLauncher.Instance) ApplicationLauncher.Instance.RemoveModApplication(button);
            if(icon) Destroy(icon);
            if(localSkin) Destroy(localSkin);
            if(unicode) Destroy(unicode);
        }
        void ButtonGone() { button=null; }
        void AddButton()
        {
            // KSP owns the launcher. TUFX visibility preferences only apply to its own icon.
            if(button || !ApplicationLauncher.Instance || state.Scene==Menu) return;
            if(!icon) icon=RoundedSkin.LauncherIcon();
            button=ApplicationLauncher.Instance.AddModApplication(Open,Close,null,null,null,null,
                ApplicationLauncher.AppScenes.ALWAYS,icon);
            if(visible && button) button.SetTrue(false);
        }
        void Open() { visible=true; }
        void Close() { visible=false; FocalSlider.Release(); Unlock(); SaveWhenIdle(); }
        void Hide() { hidden=true; FocalSlider.Release(); ResetTop(); Unlock(); }
        void Show() { hidden=false; }
        void Toggle()
        {
            if(visible) Close(); else Open();
            if(button) { if(visible) button.SetTrue(false); else button.SetFalse(false); }
        }

        void Unlock()
        {
            if(locked) { InputLockManager.RemoveControlLock(LockName); locked=false; }
        }
        void UpdateUI()
        {
            if(state.Language==0 && L.GameLanguage!=KSP.Localization.Localizer.CurrentLanguage)
                state.Localize();
            if (Input.GetKeyDown(KeyCode.F8) && (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt))) Toggle();
            if(homeAction!=CaptureDesk.NoAction)
            {
                int action=homeAction;
                homeAction=CaptureDesk.NoAction;
                if(action==0) { RequestPhotoMode(); return; }
                if(action==4)
                {
                    try
                    {
                        string folder=RecordingPaths.Root(KSPUtil.ApplicationRootPath);
                        System.IO.Directory.CreateDirectory(folder);
                        ReplayDisplay.OpenFolder(folder);
                    }
                    catch(Exception e) { state.Notice=e.Message; }
                }
                else
                {
                    page=action==3 ? 3 : 4;
                    if(page==4) replayMode=action==2 ? TrackTab : VideoTab;
                    options=false; ResetPage();
                }
            }
            if(state.Revision!=lastRev) { lastRev=state.Revision; lastChange=Time.unscaledTime; state.Notice=null; }
            if(state.Dirty && Time.unscaledTime-lastChange>1.5f)
            {
                SaveWhenIdle(); lastChange=Time.unscaledTime;
            }
            if(hidden) { StudioMouse(Vector2.zero,false); Unlock(); return; }
            Vector3 m=Input.mousePosition;
            var pointer=new Vector2(m.x,Screen.height-m.y);
            if(!Application.isFocused || (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))) FocalSlider.Release();
            bool over=UpdateTop(pointer) || FocalSlider.Dragging;
            if(visible)
            {
                fps=Mathf.Lerp(fps,1/Mathf.Max(.001f,Time.unscaledDeltaTime),.12f);
                over|=window.Contains(pointer);
            }
            StudioMouse(pointer,over);
            if (over && !locked)
            {
                var flags=ControlTypes.CAMERACONTROLS|ControlTypes.MAP_UI|ControlTypes.TARGETING
                    | ControlTypes.KSC_FACILITIES|ControlTypes.TWEAKABLES|ControlTypes.KEYBOARDINPUT;
                if (HighLogic.LoadedScene==GameScenes.EDITOR) flags|=ControlTypes.EDITOR_LOCK;
                InputLockManager.SetControlLock(flags,LockName); locked=true;
            }
            else if(!over) Unlock();
        }

        void SaveWhenIdle() { if(state.Dirty && !director.Playing) state.Save(); }
        void ResetPage()
        {
            FocalSlider.Release();
            scroll=Vector2.zero; editing=""; selecting=false; search="";
            effect=-1; showAA=false;
        }
        void InterfaceOptions()
        {
            TopPosition();
            GUILayout.Space(8);
            GUILayout.Label(L.T("选择语言"),title);
            int next=GUILayout.SelectionGrid(state.Language,L.Languages,3);
            if(next!=state.Language)
            {
                state.Language=next;
                state.Localize(); state.Dirty=true;
                editing=""; GUI.FocusControl(null);
            }
            GUILayout.Label(L.T("跟随游戏语言")+"    /    "+KSP.Localization.Localizer.CurrentLanguage,dim);
            if(GUILayout.Button(L.T("重新加载语言包")))
            {
                string tag=L.CodeFor(state.Language);
                L.Discover(System.IO.Path.Combine(Library.ModDir,"PluginData","Languages"));
                state.Language=L.Resolve(0,tag);
                state.Localize(); state.Dirty=true;
                editing=""; GUI.FocusControl(null);
            }
            GUILayout.Space(8);
            bool high=GUILayout.Toggle(state.HighQualityScreenshots,L.T("原生高清截图（默认 F1）"));
            if(high!=state.HighQualityScreenshots)
            {
                state.HighQualityScreenshots=high;
                if(high) screenshots.Tick(); else screenshots.Restore();
                state.Dirty=true; lastChange=Time.unscaledTime;
            }
            if(high)
            {
                int scale=screenshots.Scale;
                GUILayout.Label((scale>0 ? (Screen.width*scale)+" × "+(Screen.height*scale)+"    "+scale+"×" :
                    L.T("待机"))+"    ·    Screenshots/",dim);
                GUILayout.Label(L.T("按帧耗时和显存选择倍率，目标约 0.5 秒。保存 PNG 可能更久。"),dim);
            }
            TopOptions();
            if(GUILayout.Button(L.T("恢复默认界面")))
            {
                state.TopBar=true; state.TopItems=31; state.TopLineY=216; state.TopHintHeight=96;
                state.TopDuration=.36f; state.TopScale=1; ResetTop();
                state.TopBounce=.32f; state.TopGlass=true; state.GlassStrength=.8f;
                state.Language=0; state.Localize(); state.Dirty=true;
                window.x=36; window.y=88;
            }
        }
        void OnGUI()
        {
            if (!running) return;
            if (studio.Viewing) studio.DrawFrame(hidden);
            if (hidden && photo==null) return;
            var prev=GUI.skin;
            try
            {
                if(HighLogic.Skin!=null) GUI.skin=HighLogic.Skin;
                if(replay.Playing && GUI.Button(new Rect(Screen.width/2-178,12,356,30),
                    L.T("正在回放，飞行仍在继续    /    Esc 返回实时画面"),localSkin?localSkin.button:GUI.skin.button)) replay.Stop();
                if(!top.Motion.Visible && (GuidePreview || top.Guide.Alpha>0) && Event.current.type==EventType.Repaint)
                    top.PaintGuide(paintPrompt,GuidePreview);
                if(photo==null && directedRecording) DrawDirectedStatus();
                if (photo==null && !visible && !top.Motion.Visible) return;
                if(!localSkin || fontLocale!=L.Locale)
                {
                    if(localSkin) Destroy(localSkin);
                    if(unicode) Destroy(unicode);
                    fontLocale=L.Locale;
                    localSkin=Instantiate(GUI.skin);
                    string preferred=fontLocale.StartsWith("ko")?"Malgun Gothic":
                        fontLocale.StartsWith("ja")?"Yu Gothic UI":
                        fontLocale.StartsWith("zh")?(fontLocale=="zh-cn" || fontLocale.Contains("hans")?
                        "Microsoft YaHei UI":"Microsoft JhengHei UI"):"Segoe UI";
                    string region=fontLocale.StartsWith("ko")?"KR":fontLocale.StartsWith("ja")?"JP":
                        fontLocale=="zh-tw"?"TC":"SC";
                    string apple=region=="KR"?"Apple SD Gothic Neo":region=="JP"?"Hiragino Sans":"PingFang "+region;
                    unicode=Font.CreateDynamicFontFromOSFont(new[]{preferred,apple,"Noto Sans CJK "+region,
                        "Noto Sans "+region,"Segoe UI","Microsoft YaHei UI","Microsoft JhengHei UI",
                        "Yu Gothic UI","Malgun Gothic","Arial","DejaVu Sans"},14);
                    panelStyles.Apply(localSkin,unicode);
                    roundedSkin.Apply(localSkin);
                    topLabel=null;
                    title=null;
                }
                GUI.skin=localSkin;
                if(photo!=null) { DrawPhoto(); return; }
                if(top.Motion.Visible) DrawTop();
                if(!visible) return;
                if(title==null)
                {
                    title=new GUIStyle(GUI.skin.label) { fontSize=17,fontStyle=FontStyle.Bold };
                    title.normal.textColor=new Color(.51f,.93f,1);
                    dim=new GUIStyle(GUI.skin.label) { fontSize=12,wordWrap=true };
                    dim.normal.textColor=new Color(.78f,.84f,.89f);
                    caption=new GUIStyle(GUI.skin.label) { fontSize=14,wordWrap=true };
                }
                window.height=Mathf.Min(!options && page==CaptureDesk.Home && !studio.Exposing?612:754,Screen.height-18);
                window.width=Mathf.Min(L.Locale.StartsWith("zh")?540:600,Screen.width-12);
                window.x=Mathf.Clamp(window.x,0,Screen.width-window.width);
                window.y=Mathf.Clamp(window.y,0,Screen.height-window.height);
                window=GUILayout.Window(GetInstanceID(),window,DrawWindow,"",GUILayout.Width(window.width),GUILayout.Height(window.height));
            }
            finally { GUI.skin=prev; }
        }

        void DrawWindow(int id)
        {
            int chosen=desk.Header(options?CaptureDesk.Settings:page,unicode,"1.1.1",L.Languages[state.Language],studio.Exposing);
            if(chosen==CaptureDesk.Close) Toggle();
            else if(chosen!=CaptureDesk.NoAction)
            {
                if(chosen==CaptureDesk.Settings) options=!options;
                else { page=chosen; options=false; }
                ResetPage(); GUI.FocusControl(null);
            }
            if(failed) GUILayout.Label(L.T("渲染已停用，详见 KSP.log。"),caption);
            if(studio.Exposing)
            {
                GUILayout.Label(L.T("离线渲染")+"    "+studio.Info,caption);
                if(GUILayout.Button(L.T("取消导出"))) studio.CancelExport();
                GUI.DragWindow(new Rect(0,0,window.width-120,40));
                return;
            }
            if(!options && (page==0 || page==1))
            {
                GUILayout.BeginHorizontal();
                bool filter=GUILayout.Toggle(state.Filter,L.T("滤镜"));
                bool lens=GUILayout.Toggle(state.Camera,L.T("仿真相机"));
                if(filter!=state.Filter || lens!=state.Camera)
                {
                    state.Camera=lens; state.Filter=filter; state.Mark();
                }
                GUILayout.Label(fps.ToString("F0")+" FPS",dim,GUILayout.Width(70));
                GUILayout.EndHorizontal();
                if(tufxType!=null && !studio.Viewing)
                    GUILayout.Label(Replacing && !failed?L.T("ReCam 接管画面时暂停 TUFX 后处理"):L.T("TUFX 保持原样。开启上方开关后接管。"),dim);
            }
            scroll=GUILayout.BeginScrollView(scroll,false,false,GUIStyle.none,GUI.skin.verticalScrollbar);
            GUILayout.Space(5);
            if(options) InterfaceOptions();
            else if(page==CaptureDesk.Home)
            {
                int result=desk.DrawHome(PhotoAvailable,state.Scene==Flight && !vehicleCabin);
                if(result!=CaptureDesk.NoAction) homeAction=result;
            }
            else if(page==0) Filters();
            else if(page==1) LensPanel();
            else if(page==2 || page==3)
            {
                if(state.Scene!=Flight || vehicleCabin) GUILayout.Label(L.T("在飞行外部视角使用"),caption);
                if(ShotDirector.CameraToolsActive) GUILayout.Label(L.T("Camera Tools 正控制机位，ReCam 仅处理镜头与画面。"),caption);
                if(replay.Playing || studio.Viewing) GUILayout.Label(L.T("试拍前请先结束回放"),caption);
                else
                {
                    if(page==2) DrawMotion();
                    else
                    {
                        ShotEditorPanel();
                        editingScript=GUI.GetNameOfFocusedControl()?.StartsWith("ShotText",StringComparison.Ordinal)==true;
                    }
                }
            }
            else ReplayPanel();
            GUILayout.EndScrollView();
            if(!string.IsNullOrEmpty(state.Notice)) GUILayout.Label(L.Message(state.Notice),dim);
            if(options || page==0 || page==1)
            {
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(L.T("保存设置"))) { if(!director.Playing) state.Save(); else state.Notice="运镜停止后再保存"; }
                if(page==0 && !options && GUILayout.Button(L.T("导出 TUFX 预设"))) state.Export();
                GUILayout.EndHorizontal();
            }
            GUI.DragWindow(new Rect(0,0,window.width-222,48));
        }

        void LensPanel()
        {
            if(studio.Viewing) { CameraControls(studio); KeyControls(studio); return; }
            var c=state.Lens;
            if(!LensAllowed) GUILayout.Label(L.T("地图、舱内、编辑器及主菜单暂停镜头，保留滤镜。"),dim);
            bool passive=state.Scene==Flight && ShotDirector.CameraBusy;
            if(passive) GUILayout.Label(L.T(ShotDirector.CameraToolsActive?"Camera Tools 控制视场角，按实时焦距计算镜头效果。":"当前相机由其他控制器接管。"),dim);
            bool reflected=passive?mirror:c.IsReflector;
            int count=passive && c.Spikes<0?(reflected?4:c.Aperture<c.SixAt?0:c.Aperture<c.EightAt?6:8):c.SpikeCount;
            GUILayout.Label((Linked?L.T("ReAtmo 联动"):L.T("独立光学"))+"    "+(reflected?L.T("牛反"):L.T("折射"))+"    "+count+L.T(" 条星芒"),title);
            if(passive) GUILayout.Label(L.T("焦距 mm")+"    "+effectiveFocal.ToString("F1"),dim);
            bool before=GUI.changed; GUI.changed=false;
            bool enabledBefore=GUI.enabled;
            GUI.enabled=enabledBefore && !director.Playing && !passive;
            float mm=FocalControl(c.FocalLength);
            if(mm!=c.FocalLength) ApplyFocal(mm);
            GUI.enabled=enabledBefore;
            FormatControls(c,ref c.FocalLength,primary?primary.aspect:1.7778f,passive,director.Playing);
            c.Lens=GUILayout.Toolbar(c.Lens,L.List(LensTypes));
            GUILayout.Label(L.T("自动模式超过 100 mm 切换牛反，抑制色差和镜片鬼影。").Replace("100",c.ReflectorAt.ToString("0.#")),dim);
            SensorControls(c);
            c.Turbulence=Number(L.T("空气扰动"),c.Turbulence,0,4,reset:DefaultLens.Turbulence);
            FocusControls(ref c.DepthOfField,ref c.FocusDistance,ref c.FocusTrim,c.Aperture,c.SensorWidth,
                primary?primary.pixelWidth:Screen.width,AutoDistance());
            GUILayout.Label(L.T("相机响应时间（秒）"),title);
            c.FocusTime=Number(L.T("自动对焦"),c.FocusTime,0,3,reset:DefaultLens.FocusTime);
            c.BrightTime=Number(L.T("进入强光"),c.BrightTime,0,5,reset:DefaultLens.BrightTime);
            c.DarkTime=Number(L.T("进入暗处"),c.DarkTime,0,5,reset:DefaultLens.DarkTime);
            GUILayout.Label(L.T("0 秒为即时响应。自动对焦需要开启景深并将对焦距离设为 0。"),dim);
            GUILayout.Label(L.T("光圈星芒"),caption);
            c.Spikes=Rays[GUILayout.Toolbar(Math.Max(0,Array.IndexOf(Rays,c.Spikes)),L.List(Points))];
            c.FlareStrength=Number(L.T("耀斑强度"),c.FlareStrength,0,3,reset:DefaultLens.FlareStrength);
            GUILayout.Label(L.T("HDR 镜头耀斑"),caption);
            if(state.ExternalFlares) GUILayout.Label(L.T("已由 Procedural Lens Flares 接管。"),dim);
            else
            {
                c.FlareThreshold=Number(L.T("亮度阈值"),c.FlareThreshold,1,8,reset:DefaultLens.FlareThreshold);
                c.Streaks=Number(L.T("横向光带"),c.Streaks,0,3,reset:1);
                c.StreakLength=Number(L.T("光带长度"),c.StreakLength,.2f,2,reset:1);
                c.Halos=Number(L.T("散射光晕"),c.Halos,0,3,reset:1);
                c.Ghosts=Number(L.T("镜片鬼影"),c.Ghosts,0,3,reset:1);
            }
            GUI.enabled=enabledBefore && Assets.DropsAvailable;
            state.Droplets=GUILayout.Toggle(state.Droplets,L.T("云层凝结水珠"));
            if(state.Droplets && Assets.DropsAvailable)
            {
                GUILayout.Label(weather?L.T("已连接云层数据"):L.T("等待云层数据"),dim);
                state.Water=Number(L.T("水珠数量"),state.Water,.1f,3,reset:1);
                state.Wind=Number(L.T("气流吹散强度"),state.Wind,0,3,reset:1);
                state.Evaporate=Number(L.T("蒸发时间 s"),state.Evaporate,1,60,reset:12);
                GUILayout.BeginHorizontal();
                if(GUILayout.Button(L.T("水珠预览"))) state.MistUntil=Time.unscaledTime+3;
                if(GUILayout.Button(L.T("擦净镜头"))) { state.MistUntil=0; state.Clean=true; }
                GUILayout.EndHorizontal();
            }
            GUI.enabled=enabledBefore;
            if(!Assets.DropsAvailable) GUILayout.Label(L.T("显卡不支持部分镜头效果，已停用对应选项。"),dim);
            if(GUILayout.Button(L.T("高级光学"))) advanced=!advanced;
            if(advanced)
            {
                c.Crosswind=Number(L.T("横风 m/s"),c.Crosswind,-40,40,reset:DefaultLens.Crosswind);
                c.Diffraction=GUILayout.Toggle(c.Diffraction,L.T("光圈衍射柔化"));
                c.ReflectorAt=Number(L.T("牛反切换 mm"),c.ReflectorAt,8,2000,true,reset:DefaultLens.ReflectorAt);
                c.SixAt=Number(L.T("六芒起始 f/"),c.SixAt,1,31,reset:DefaultLens.SixAt);
                c.EightAt=Number(L.T("八芒起始 f/"),c.EightAt,c.SixAt+.1f,32,reset:Mathf.Max(c.SixAt+.1f,DefaultLens.EightAt));
                c.SpikeLength=Number(L.T("星芒长度"),c.SpikeLength,.1f,2,reset:DefaultLens.SpikeLength);
                c.FlowRate=Number(L.T("扰动速度"),c.FlowRate,0,4,reset:DefaultLens.FlowRate);
                c.Exhaust=Number(L.T("尾焰热流"),c.Exhaust,0,4,reset:DefaultLens.Exhaust);
            }
            if(!director.Playing && GUILayout.Button(L.T("重置镜头")))
            {
                state.Lens=new CameraSettings();
                state.Clean=true; state.MistUntil=0;
                state.Droplets=true;
                state.Evaporate=12;
                state.Water=state.Wind=1;
                GUI.changed=true;
            }
            if(GUI.changed) { state.Dirty=true; lastChange=Time.unscaledTime; }
            GUI.changed|=before;
        }

        void SensorControls(CameraSettings c)
        {
            c.Aperture=Number(L.T("光圈  f /"),c.Aperture,1,32,true,reset:DefaultLens.Aperture);
            c.AutoExposure=GUILayout.Toggle(c.AutoExposure,L.T("自动补偿光圈和快门，保留 ISO 增益"));
            c.ShutterSpeed=Number(L.T("快门 1/s"),c.ShutterSpeed,15,8000,true,true,reset:DefaultLens.ShutterSpeed);
            float iso=Number("ISO",c.Iso,25,12800,true,true,reset:DefaultLens.Iso);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("ISO ÷ 2")) iso=Mathf.Max(25,Mathf.Round(iso*.5f));
            if(GUILayout.Button("ISO 100")) iso=100;
            if(GUILayout.Button("ISO × 2")) iso=Mathf.Min(12800,iso*2);
            GUILayout.EndHorizontal();
            if(c.Iso!=iso)
            {
                if(Event.current.type==EventType.Used && Event.current.rawType==EventType.MouseUp) editing="";
                c.Iso=iso;
                GUI.changed=true;
            }
            c.Exposure=Number(L.T("曝光 EV"),c.Exposure,-5,5,reset:DefaultLens.Exposure);
            GUILayout.Label(L.T("进光量")+" ×"+c.RelativeLight.ToString("G3")+"    ·    "+
                L.T("线性亮度")+" ×"+c.LinearGain.ToString("G3")+
                (c.Noisy?"    ·    "+L.T("中灰噪点")+" "+(100*c.GrayNoise).ToString("0.##")+"%":""),dim);
        }

        float AutoDistance()
        {
            if(!primary || state.Scene!=Flight || !FlightGlobals.ready || FlightGlobals.ActiveVessel==null) return 1500;
            var tr=primary.transform;
            float z=Vector3.Dot(FlightGlobals.ActiveVessel.CoM-tr.position,tr.forward);
            return z>.1f?z:1500;
        }
        void FocusControls(ref bool on,ref float distance,ref float trim,float aperture,float gate,int width,float target)
        {
            bool previous=on;
            on=GUILayout.Toggle(on,L.T("物理景深   ·   覆盖滤镜景深"));
            float old=distance,initial=trim;
            GUILayout.BeginHorizontal();
            if(GUILayout.Button(L.T("自动跟焦"))) { distance=0; trim=0; on=true; editing=""; }
            if(GUILayout.Button(L.T("锁定距离"))) { distance=Mathf.Clamp(target,.1f,100000); on=true; editing=""; }
            if(GUILayout.Button("∞",GUILayout.Width(50))) { distance=100000; trim=0; on=true; editing=""; }
            GUILayout.EndHorizontal();
            distance=Number(L.T("对焦距离 m"),distance,0,100000,true);
            trim=Number(L.T("焦点微调 μm"),trim,-300,300);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("−5 μm")) { trim=Mathf.Max(-300,trim-5); editing=""; }
            if(GUILayout.Button("0 μm")) { trim=0; editing=""; }
            if(GUILayout.Button("+5 μm")) { trim=Mathf.Min(300,trim+5); editing=""; }
            if(GUILayout.Button(L.T("轻微失焦")))
            {
                // At the tracked plane target a circle of confusion of ~1.2 pixels in diameter.
                trim=Mathf.Clamp(1.2f*gate*aperture/Mathf.Max(1,width)*1000,1,300);
                on=true; editing="";
            }
            GUILayout.EndHorizontal();
            if(old!=distance || initial!=trim) { on=true; GUI.changed=true; }
            if(previous!=on) GUI.changed=true;
            if(on)
            {
                float diameter=Mathf.Abs(trim)*.001f*width/(gate*aperture);
                GUILayout.Label((distance==0?"AF   "+target.ToString("0.##"):"MF   "+distance.ToString("0.##"))+
                    " m     ·     "+L.T("微调弥散直径")+" ≈ "+diameter.ToString("0.00")+" px",dim);
            }
            else GUILayout.Label(L.T("距离为 0 时自动对焦活动飞船。"),dim);
        }

        void ApplyFocal(float mm)
        {
            state.Lens.FocalLength=mm;
            if(!state.Camera && LensAllowed && !failed) { state.Camera=true; state.Mark(); }
            state.Dirty=true; lastChange=Time.unscaledTime;
        }

        float FocalControl(float value)
        {
            var label=L.T("焦距 mm");
            GUILayout.BeginHorizontal();
            GUILayout.Label(label,title);
            GUILayout.Label(L.T("拖动变焦，按住 Shift 精调。"),dim);
            value=NumericField(label,value,8,2000);
            GUILayout.EndHorizontal();
            var area=GUILayoutUtility.GetRect(0,30,GUILayout.ExpandWidth(true));
            float moved=FocalSlider.Draw(area,value);
            if(moved!=value) editing="";
            GUILayout.BeginHorizontal();
            for(int i=0;i<Focals.Length;i++)
            {
                if(!GUILayout.Button(ZoomLabels[i])) continue;
                moved=Focals[i]; editing=""; GUI.FocusControl(null); GUI.changed=true;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            return moved;
        }

        static readonly CameraSettings DefaultLens=new CameraSettings();
        float Number(string label,float value,float low,float high,bool log=false,bool integer=false,float reset=0,bool capAtMax=false)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label,caption);
            value=NumericField(label,value,low,high,capAtMax);
            GUILayout.EndHorizontal();
            float offset=low<=0?1-low:0;
            float v=Mathf.Clamp(value,low,high);
            float t=log?Mathf.InverseLerp(Mathf.Log(low+offset),Mathf.Log(high+offset),Mathf.Log(v+offset)):Mathf.InverseLerp(low,high,v);
            float moved=FocalSlider.Unit(t,out bool restore);
            if(restore)
            {
                editing=""; GUI.FocusControl(null);
                return reset;
            }
            if(!Mathf.Approximately(t,moved))
            {
                value=moved<=0?low:moved>=1?high:log?
                    Mathf.Clamp(Mathf.Exp(Mathf.Lerp(Mathf.Log(low+offset),Mathf.Log(high+offset),moved))-offset,low,high):
                    Mathf.Lerp(low,high,moved);
                editing=""; GUI.FocusControl(null);
            }
            return integer?Mathf.Round(value):value;
        }

        float NumericField(string label,float value,float low,float high,bool capAtMax=false)
        {
            string display=value.ToString("0.####",CultureInfo.InvariantCulture);
            GUI.SetNextControlName(label);
            string old=editing==label?entry:display;
            string text=GUILayout.TextField(old,12,GUILayout.Width(92),GUILayout.Height(29));
            if(text!=old)
            {
                editing=label; entry=text;
                float number;
                if(ProfileNumbers.TryFloat(text.Replace(',','.'),out number) && number>=low && (number<=high || capAtMax))
                    value=Mathf.Min(number,high);
            }
            if(editing==label && (GUI.GetNameOfFocusedControl()!=label || Event.current.keyCode==KeyCode.Return))
            { editing=""; GUI.FocusControl(null); }
            return value;
        }
    }
}
