using System;
using System.Collections;
using System.IO;
using System.Reflection;
using KSP.UI.Screens;
using ReCam;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.LowLevel;
using App = UnityEngine.Application;

namespace ReCam.PauseSupport
{
    public sealed class UnityCheck : MonoBehaviour
    {
        int steps, lateFrames, waits;
        PhysicsPause pause = new PhysicsPause();

        ToolbarLayout bar;
        PhotoSettings photo;
        readonly PhotoOverlay overlay=new PhotoOverlay();
        Texture2D chart;
        Font photoFont;
        int deskIndex;
        readonly CaptureDesk desk=new CaptureDesk();
        GUISkin deskSkin;
        void DrawDesk(int id)
        {
            desk.Header(CaptureDesk.Home,photoFont,"__RECAM_VERSION__",L.Languages[deskIndex],false);
            GUILayout.Space(5);
            desk.DrawHome(true);
        }
        ApplicationLauncher launcher;
        static string Output => KSPUtil.ApplicationRootPath;

#if UNITY_EDITOR
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, "Assets/Test.unity");
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            var build = BuildPipeline.BuildPlayer(new[] { "Assets/Test.unity" }, "../Check/UnityCheck.exe",
                BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (build.summary.totalErrors != 0) throw new Exception("Player build failed");
        }
#endif

        [RuntimeInitializeOnLoadMethod]
        static void Begin() => new GameObject("EasyPause checks").AddComponent<UnityCheck>();

        void FixedUpdate() => steps++;
        void LateUpdate() => lateFrames++;

        IEnumerator Waits()
        {
            while (true)
            {
                yield return new WaitForFixedUpdate();
                waits++;
            }
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        // Hidden players can skip all backbuffer rendering. Exercise the camera
        // and image effect explicitly, without claiming to test ScreenCapture.
        static void RenderOffscreen(Camera camera,int width,int height,string path=null)
        {
            var previous=RenderTexture.active;
            var target=camera.targetTexture;
            var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);
            Texture2D pixels=null;
            try
            {
                camera.targetTexture=rt;
                camera.Render();
                if(path==null) return;
                RenderTexture.active=rt;
                pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0,false);
                var center=pixels.GetPixel(width/2,height/2);
                Check(Mathf.Abs(center.r-.21f)<.01f && Mathf.Abs(center.g-.33f)<.01f &&
                    Mathf.Abs(center.b-.44f)<.01f,"offscreen camera color");
                File.WriteAllBytes(path,pixels.EncodeToPNG());
                Debug.Log($"[PauseTest] Offscreen camera {width}x{height}, center {center}");
            }
            finally
            {
                camera.targetTexture=target;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                if(pixels) Destroy(pixels);
            }
        }

        IEnumerator Start()
        {
            var test = Exercise();
            while (true)
            {
                try { if (!test.MoveNext()) break; }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    pause.Resume();
                    App.Quit(1);
                    yield break;
                }
                yield return test.Current;
            }
            Debug.Log("[PauseTest] PASS");
            App.Quit(0);
        }

        IEnumerator Exercise()
        {
            bool offscreen=Array.IndexOf(Environment.GetCommandLineArgs(),"-recam-offscreen")>=0;
            QualitySettings.vSyncCount = 0;
            App.targetFrameRate = 60;
            StartCoroutine(Waits());
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.21f, .33f, .44f);
            var body = new GameObject("Falling body").AddComponent<Rigidbody>();
            while (steps < 5) yield return null;
            Check(body.position.y < 0 && waits > 0, "physics did not start");
            foreach (float scale in new[] { 1f, .5f, 2f })
            {
                Time.timeScale = scale;
                yield return null;
                var before = PlayerLoop.GetCurrentPlayerLoop();
                Check(pause.Freeze() && pause.Active, "failed to install fixed update marker");
                int count = steps, delayed = waits, late = lateFrames;
                float clock = Time.time, fixedTime = Time.fixedTime;
                Vector3 position = body.position, velocity = body.velocity;
                for (int i = 0; i < 30 || Time.time < clock + .32f; i++)
                {
                    camera.transform.Rotate(0, Time.deltaTime * 45f, 0);
                    yield return null;
                }
                Debug.Log($"[PauseTest] scale={scale} visual={Time.time - clock} fixedClock={Time.fixedTime - fixedTime} " +
                          $"lateFrames={lateFrames - late} steps={steps - count} waits={waits - delayed} dy={body.position.y - position.y}");
                Check(steps == count && waits == delayed && position == body.position && velocity == body.velocity, "simulation moved");
                Check(lateFrames >= late + 30 && Time.timeScale == scale && camera.transform.forward != Vector3.forward, "visual updates stopped");
                pause.Resume();
                yield return null;
                Check(!pause.Active && steps - count <= Mathf.CeilToInt(Time.deltaTime / Time.fixedDeltaTime) + 1, "catch-up on resume");
                var after = PlayerLoop.GetCurrentPlayerLoop();
                int slot = Array.FindIndex(before.subSystemList, item => item.type == typeof(UnityEngine.PlayerLoop.FixedUpdate));
                var original = before.subSystemList[slot].subSystemList;
                var restored = after.subSystemList[slot].subSystemList;
                Check(original.Length == restored.Length, "fixed loop count");
                for (int i = 0; i < original.Length; i++)
                    Check(original[i].type == restored[i].type && original[i].updateFunction == restored[i].updateFunction
                        && original[i].updateDelegate == restored[i].updateDelegate, "fixed loop order");
                yield return new WaitForSeconds(.12f);
                Check(steps > count && waits > delayed && body.position.y < position.y, "simulation did not resume");
            }
            Time.timeScale = 1;
            int start = steps;
            Check(pause.Freeze(), "same-frame freeze");
            pause.Resume();
            yield return new WaitForSeconds(.15f);
            Check(steps > start, "same-frame teardown left the player frozen");
            body.interpolation = RigidbodyInterpolation.Interpolate;
            for (int i=0;i<12;i++)
            {
                Check(pause.Freeze() && pause.Freeze(), "repeat freeze");
                start = steps;
                var position = body.position;
                yield return new WaitForSeconds(.045f);
                Check(steps == start && body.position == position, "repeat freeze moved");
                pause.Resume();
                pause.Resume();
                yield return new WaitForSeconds(.045f);
                Check(steps > start, "repeat resume");
            }
            Debug.Log("[PauseTest] Same-frame teardown and 12 rapid pause and resume cycles passed");
            CheckLanguages();
            App.runInBackground = true;
            ReCamScene.SimulatedScene = "EditorSceneProfile";
            var editor = new GameObject("Editor");
            for (int i=0; i<3; ++i)
            {
                var addon = new GameObject("EveryScene");
                addon.transform.SetParent(editor.transform);
                addon.AddComponent<ReCamScene>();
            }
            yield return null;
            yield return null;
            var live = editor.GetComponentsInChildren<ReCamScene>(true);
            Check(live.Length==1 && ReCamScene.Initializations==1 && ReCamScene.Cleanups==0,
                "one owner after three editor callbacks");
            var first = live[0];
            Check(first.Bar.Guide.Y==216, "default editor guide");
            first.Bar.Arrange(1920,1080,31,1,96,137);
            first.enabled = false;
            editor.AddComponent<ReCamScene>();
            yield return null;
            yield return null;
            first.enabled = true;
            Check(editor.GetComponentsInChildren<ReCamScene>(true).Length==1 && first.Bar.Guide.Y==137 &&
                ReCamScene.Initializations==1 && ReCamScene.Cleanups==0, "late duplicate preserves moved guide");
            Destroy(editor);
            yield return null;
            Check(ReCamScene.Cleanups==1, "editor releases owner once");
            foreach (string profile in new[] { "SpaceCenterSceneProfile", "EditorSceneProfile" })
            {
                ReCamScene.SimulatedScene = profile;
                var next = new GameObject(profile).AddComponent<ReCamScene>();
                yield return null;
                yield return null;
                Check(next && next.enabled && ReCamScene.Initializations==ReCamScene.Cleanups+1, "re-enter "+profile);
                Destroy(next.gameObject);
                yield return null;
            }
            Check(ReCamScene.Cleanups==3, "one shutdown per scene");
            ApplicationLauncher.Instance = launcher = gameObject.AddComponent<ApplicationLauncher>();
            bar = new ToolbarLayout();
            CheckLayouts(false);
            var legacy = Path.Combine(Output,"GameData","EasyPause","PluginData","Settings.cfg");
            var migrated = Path.Combine(Output,"GameData","ReCam","PluginData","EasyPause.cfg");
            new Settings { Key=KeyCode.J, Modifiers=EventModifiers.Alt }.Save(legacy);
            string legacyText = File.ReadAllText(legacy);
            if (File.Exists(migrated)) File.Delete(migrated);
            var flight = gameObject.AddComponent<Flight>();
            yield return null;
            Check(ToolbarProbe.Attached && launcher.Button, "registration");
            var originalButton = launcher.Button;
            gameObject.AddComponent<Flight>();
            gameObject.AddComponent<Flight>();
            yield return null;
            yield return null;
            Check(gameObject.GetComponents<Flight>().Length==1 && flight && launcher.Button==originalButton &&
                originalButton && ToolbarProbe.Attached, "duplicate flight registration");
            Debug.Log("[PauseTest] Single toolbar after repeated editor and flight callbacks, move and re-entry");
            var freeze=new PhotoPause();
            Check(freeze.Enter() && ToolbarProbe.Frozen,"open photo view");
            int photoStart=steps;
            var liveLens=new CameraSettings { FocalLength=50, AutoExposure=true };
            var controls=new PhotoSettings(liveLens,10,50);
            controls.Wheel(1,false);
            Check(controls.Lens.FocalLength>50 && controls.Lens.VerticalFov(1.7f)<liveLens.VerticalFov(1.7f),"optical zoom");
            controls.SetScale(1);
            Check(controls.Lens.FocalLength==2000,"long end");
            controls.SetScale(0);
            Check(controls.Lens.FocalLength==8,"wide end");
            controls.FocusMetres=60;
            controls.ToggleFocus();
            Check(!controls.Autofocus && controls.Lens.FocusDistance==60,"AF hold");
            controls.Adjust(PhotoSettings.Dial.Exposure,.7f);
            Check(Math.Abs(controls.Lens.Exposure-2)<.001f && liveLens.Exposure==0 && liveLens.FocalLength==50,"isolated exposure");
            controls.Reset();
            Check(controls.Autofocus && controls.Lens.FocalLength==50,"reset lens");
            var motion=new DroneMotion();
            motion.Begin(Vector3.zero,Quaternion.identity,Vector3.forward*100,false);
            Vector3 eye=Vector3.zero;
            for(int i=0;i<10;i++)
            {
                yield return null;
                eye=motion.Step(eye,Vector3.forward*100,Vector3.up,false,Vector3.forward,Vector2.zero,10,Time.unscaledDeltaTime);
            }
            Check(steps==photoStart && eye.z>0,"move camera with physics frozen");
            freeze.Exit();
            yield return new WaitForSeconds(.1f);
            Check(!ToolbarProbe.Frozen && steps>photoStart,"photo releases flight");
            ToolbarProbe.Click();
            yield return null;
            Check(freeze.Enter(),"pre-paused photo");
            freeze.Toggle();
            Check(!ToolbarProbe.Frozen,"live photo");
            freeze.Exit();
            Check(ToolbarProbe.Frozen,"restore pre-existing pause on same-frame exit");
            yield return null;
            ToolbarProbe.Click();
            yield return null;
            Check(!ToolbarProbe.Frozen && freeze.Enter(),"second entry");
            freeze.Exit();
            Check(!ToolbarProbe.Frozen,"instant exit");
            yield return null;
            Debug.Log("[PauseTest] Photo pause, movement, focal length, EV, AF, re-entry and prior pause restored");
            if(!offscreen)
            {
                Screen.SetResolution(1440,810,false);
                yield return new WaitForSeconds(.25f);
                chart=new Texture2D(2,2);
                chart.LoadImage(File.ReadAllBytes(Path.Combine(Output,"..","PhotoChart.jpg")));
                photoFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Segoe UI","Arial"},14);
                var rows=(System.Collections.Generic.Dictionary<string,string[]>)typeof(L)
                    .GetField("rows",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                foreach(string line in File.ReadAllLines(Path.Combine(Output,"..","Desk.tsv")))
                {
                    var cells=line.Split('\t');
                    if(cells.Length==12) rows[cells[0]]=cells;
                }
                for(int lang=1;lang<=12;lang++)
                {
                    L.Set(lang,"en");
                    deskIndex=lang;
                    yield return null;
                    yield return null;
                    if(lang==1 || lang==6)
                        ScreenCapture.CaptureScreenshot(Path.Combine(Output,"Desk-"+lang+".png"));
                    yield return null;
                }
                deskIndex=0;
                L.Set(1,"zh-cn");
                Debug.Log("[PauseTest] Home screen in 12 locales");
                photo=controls;
                photo.Lens.FocalLength=85;
                photo.PreviewUntil=Time.unscaledTime+5;
                photo.Notice="照片已保存";
                photo.NoticeUntil=photo.PreviewUntil;
                yield return null;
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(Output,"PhotoView.png"));
                yield return new WaitForSeconds(.25f);
                photo.Expanded=true;
                photo.Selected=PhotoSettings.Dial.Aperture;
                photo.PreviewUntil=photo.NoticeUntil=0;
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(Output,"PhotoControls.png"));
                yield return new WaitForSeconds(.15f);
                desk.Dispose();
                Destroy(deskSkin);
                photo=null;
                Destroy(chart); Destroy(photoFont);
                Screen.SetResolution(690,510,false);
                yield return new WaitForSeconds(.25f);
            }
            Check(File.Exists(migrated) && ToolbarProbe.Hint.Contains("Alt+J"), "read old config");
            CheckLayouts(true);
            bar.Arrange(Screen.width,Screen.height,31,1.25f);
            bar.Motion.Tick(0,true,false,0);
            bar.Focus(bar.Bounds(0).center, .016f);
            Check(bar.Hovered == 6 && bar.Pointed(bar.Bounds(0).center,false), "hover and hit test");
            bar.Focus(Vector2.zero, .5f);
            var window = (SettingsWindow)typeof(Flight).GetField("window", BindingFlags.Instance|BindingFlags.NonPublic).GetValue(flight);
            KeyCode Motion() => Flight.MotionKey("Panel", "Studio");
            Input.key=KeyCode.F6;
            Check(Motion()==KeyCode.F6, "start and finish camera move");
            Input.modifier=KeyCode.LeftAlt;
            Check(Motion()==KeyCode.None, "ignore modified motion shortcut");
            Input.modifier=KeyCode.None;
            window.Listening=true;
            Check(Motion()==KeyCode.None, "motion shortcut during capture");
            window.Listening=false;
            window.Bind(KeyCode.F6,0);
            Check(Motion()==KeyCode.None, "pause binding takes priority");
            Input.key=KeyCode.F7;
            InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT,"Studio");
            InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT,"Panel");
            Check(Motion()==KeyCode.F7, "pause a move under reshoot and panel locks");
            InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT,"Text input");
            Check(Motion()==KeyCode.None, "ignore motion shortcut under another lock");
            InputLockManager.RemoveControlLock("Text input");
            InputLockManager.RemoveControlLock("Panel");
            InputLockManager.RemoveControlLock("Studio");
            Application.isFocused=false;
            Check(Motion()==KeyCode.None, "ignore unfocused motion shortcut");
            Application.isFocused=true;
            Input.key=KeyCode.None;
            Debug.Log("[PauseTest] Camera move keys, capture, focus, conflicts and locks passed");
            window.Bind(KeyCode.Pause,0);
            window.Area.y=304; // Keep both controls visible in the compact preview.
            launcher.Button.Open();
            var liveIcon = launcher.Button.Icon;
            Check(!ToolbarProbe.Frozen, "launcher should only open settings");
            Check(ToolbarProbe.Hint.Contains("Pause"), "pause hint");
            int playback=0;
            Flight.HandlePlaybackKey=()=>{ playback++; return true; };
            FlightDriver.Pause=true;
            InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT,"Mock reshoot");
            Input.key=KeyCode.Break;
            yield return null;
            Input.key=KeyCode.None;
            Check(playback==1 && !ToolbarProbe.Frozen && FlightDriver.Pause, "reshoot key under stock pause");
            InputLockManager.RemoveControlLock("Mock reshoot");
            FlightDriver.Pause=false;
            Input.key=KeyCode.Pause;
            yield return null;
            Check(playback==2 && !ToolbarProbe.Frozen, "consumed playback key must not freeze flight");
            Application.isFocused=false;
            yield return null;
            Check(playback==2 && !ToolbarProbe.Frozen,"unfocused game");
            Application.isFocused=true;
            Input.key=KeyCode.None;
            Flight.HandlePlaybackKey=()=>false;
            yield return null;
            if(!offscreen) ScreenCapture.CaptureScreenshot(Path.Combine(Output,"Running.png"));
            yield return null;
            Input.key = KeyCode.Pause;
            yield return null;
            Input.key = KeyCode.None;
            Check(ToolbarProbe.Frozen && launcher.Button.Icon != liveIcon && ToolbarProbe.Hint.Contains("Resume"),"hotkey pause");
            Check(!InputLockManager.IsAllLocked(ControlTypes.CAMERACONTROLS) && !InputLockManager.IsAllLocked(ControlTypes.APPLAUNCHER_BUTTONS), "camera and launcher available");
            if(!offscreen) ScreenCapture.CaptureScreenshot(Path.Combine(Output,"Paused.png"));
            int still = steps;
            yield return new WaitForSeconds(.2f);
            Check(steps == still,"physics after shortcut");
            ToolbarProbe.Click();
            yield return new WaitForSeconds(.15f);
            Check(!ToolbarProbe.Frozen && launcher.Button.Icon == liveIcon && steps > still,"toolbar resume");
            ToolbarProbe.Click();
            yield return null;
            Check(ToolbarProbe.Frozen,"toolbar pause");
            FlightDriver.Pause = true;
            Input.key = KeyCode.Pause;
            yield return null;
            Check(ToolbarProbe.Frozen,"ignore shortcut under stock pause");
            FlightDriver.Pause = false;
            GameEvents.onHideUI.Fire();
            Input.key=KeyCode.F6;
            Check(Motion()==KeyCode.F6, "camera move with hidden interface");
            Input.key=KeyCode.Pause;
            yield return null;
            Input.key = KeyCode.None;
            Check(!ToolbarProbe.Frozen,"hotkey resume with hidden UI");
            GameEvents.onShowUI.Fire();
            window.Listening = true;
            yield return null;
            Input.key = KeyCode.K;
            Input.modifier = KeyCode.LeftControl;
            yield return null;
            Check(!window.Listening && !ToolbarProbe.Frozen && ToolbarProbe.Hint.Contains("Ctrl+K"),"capture");
            Input.key = Input.modifier = KeyCode.None;
            yield return null;
            Input.key = KeyCode.K;
            yield return null;
            Check(!ToolbarProbe.Frozen,"modifier required");
            Input.modifier = KeyCode.RightControl;
            yield return null;
            Input.key = Input.modifier = KeyCode.None;
            Check(ToolbarProbe.Frozen,"rebound shortcut");
            GameEvents.onGameSceneLoadRequested.Fire();
            still = steps;
            yield return new WaitForSeconds(.15f);
            Check(!ToolbarProbe.Attached && InputLockManager.lockStack.Count == 0 && steps > still,"departure cleanup");
            flight.enabled = false;
            flight.enabled = true;
            Check(!ToolbarProbe.Frozen && ToolbarProbe.Hint.Contains("Ctrl+K"),"saved key and fresh state");
            Check(File.ReadAllText(legacy)==legacyText,"standalone preferences unchanged");
            ToolbarProbe.Click();
            yield return null;
            flight.enabled = false;
            Check(!launcher.Button && !ToolbarProbe.Attached && InputLockManager.lockStack.Count == 0,"disable cleanup");
            CheckLayouts(false);
            bar.Dispose();
            bar = null;
#if RECAM_PANEL_TEST
            if(!offscreen)
            {
                Screen.SetResolution(710,710,false);
                yield return new WaitForSeconds(.25f);
                panelActive=true;
                yield return null;
                yield return null;
                ScreenCapture.CaptureScreenshot(Path.Combine(Output,"Panel.png"));
                yield return new WaitForSeconds(.2f);
                panelActive=false;
                Debug.Log("[PauseTest] Main panel styles and launcher rendered");
            }
#endif
            Flight.HandlePlaybackKey=null;
            int external=0;
            var detach=ToolbarApi.AttachPause(()=>external++,()=>false,()=>"Standalone");
            // Load a test-only empty assembly after the integrated fixture has
            // run. This verifies actual assembly detection with no game plugin.
            Assembly.Load(File.ReadAllBytes(Path.Combine(Output,"..","Standalone","EasyPause.dll")));
            var duplicate=gameObject.AddComponent<Flight>();
            Input.key=KeyCode.K; Input.modifier=KeyCode.LeftControl;
            yield return null;
            ToolbarProbe.Click();
            Check(!duplicate.enabled && !launcher.Button && ToolbarProbe.Hint=="Standalone" &&
                external==1 && InputLockManager.lockStack.Count==0,"standalone addon wins");
            detach();
            Debug.Log("[PauseTest] Playback priority under pause/keyboard lock, migration and standalone exclusion passed");
            Debug.Log("[PauseTest] Flight fixture passed, both toggle directions, capture, locks, hidden UI and scene teardown");
            Check(StockScreenshots.ChooseScale(2560,1440,16384,8192,.04f)==3 &&
                StockScreenshots.ChooseScale(1920,1080,8192,8192,1f/30)==4 &&
                StockScreenshots.ChooseScale(3840,2160,8192,8192,.03f)==2 &&
                StockScreenshots.ChooseScale(2560,1440,4096,8192,.02f)==1 &&
                StockScreenshots.ChooseScale(1920,1080,16384,4096,.02f)==2 &&
                StockScreenshots.ChooseScale(2560,1440,16384,8192,.09f)==2 &&
                StockScreenshots.ChooseScale(3840,2160,8192,0,.02f)==1 &&
                StockScreenshots.ChooseScale(0,1440,16384,8192,.04f)==1,"screenshot budget");
            if(!offscreen) Screen.SetResolution(1920,1080,false);
            yield return new WaitForSeconds(.25f);
            var stock=camera.gameObject.AddComponent<ScreenShot>();
            var stills=new StockScreenshots();
            stock.superSize=9;
            stills.Tick();
            Check(stock.superSize==9,"preserve larger stock multiplier");
            stock.superSize=2;
            stills.Restore();
            Check(stock.superSize==2,"do not overwrite other mod on exit");
            stock.superSize=0;
            stills.Tick();
            stock.enabled=false;
            var replacement=new GameObject("Replacement").AddComponent<ScreenShot>();
            replacement.superSize=9;
            yield return new WaitForSeconds(.6f);
            stills.Tick();
            Check(stock.superSize==0 && stills.Scale==9,"replace disabled screenshot handler");
            stock.enabled=true;
            yield return new WaitForSeconds(.6f);
            stills.Tick();
            Check(stills.Scale==9,"keep largest active multiplier");
            stills.Restore();
            Check(stock.superSize==0 && replacement.superSize==9,"restore multiple handlers");
            Destroy(replacement.gameObject);
            Debug.Log("[PauseTest] Screenshot handler replacement and restoration passed");
            Time.timeScale=0;
            for(int i=0;i<6;i++) yield return null;
            stills.Tick();
            int factor=stock.superSize, w=Screen.width, h=Screen.height;
            Check(factor>1 && stills.Scale==factor,"paused high resolution capture");
            yield return null;
            if(offscreen) RenderOffscreen(camera,w,h);
            Debug.Log($"[PauseTest] Idle screen {w}x{h}, renders {stock.Renders}, largest source {stock.MaxWidth}x{stock.MaxHeight}");
            Check(stock.MaxWidth==w && stock.MaxHeight==h,"native resolution rendering while idle");
            string png=Path.Combine(Output,offscreen?"HighQualityOffscreen.png":"HighQuality.png");
            if(File.Exists(png)) File.Delete(png);
            float begin=Time.realtimeSinceStartup;
            if(offscreen) RenderOffscreen(camera,w*factor,h*factor,png);
            else ScreenCapture.CaptureScreenshot(png,stock.superSize);
            for(int i=0;i<180 && !File.Exists(png);i++) yield return null;
            yield return null;
            yield return null;
            if(offscreen) RenderOffscreen(camera,w,h);
            byte[] header=new byte[24];
            using(var file=File.OpenRead(png)) Check(file.Read(header,0,24)==24 && header[0]==137,"PNG header");
            int sizeX=(header[18]<<8)+header[19], sizeY=(header[22]<<8)+header[23];
            Debug.Log($"[PauseTest] Screenshot {w}x{h} x{factor} rendered {stock.MaxWidth}x{stock.MaxHeight} PNG {sizeX}x{sizeY} elapsed {Time.realtimeSinceStartup-begin:F3}s");
            Debug.Log($"[PauseTest] Capture passes {stock.Renders}, max per frame {stock.MaxPerFrame}, distinct sample offsets {stock.MaxOffsets}");
            Check(sizeX==w*factor && sizeY==h*factor,"PNG dimensions");
            Check((sizeX==stock.MaxWidth && sizeY==stock.MaxHeight) ||
                (stock.MaxPerFrame>=factor*factor && stock.MaxOffsets>=factor*factor),"distinct subpixel renders");
            Check(stock.LastWidth==w && Screen.width==w && Screen.height==h,"native rendering restored");
            stills.Restore();
            Check(stock.superSize==0 && stills.Scale==0,"restore stock screenshot scale");
            Time.timeScale=1;
        }

        void CheckLayouts(bool attached)
        {
            bar.Motion.Tick(0,true,false,0);
            foreach (int width in new[] {640,1280,1920,3840})
            foreach (float scale in new[] {.75f,1f,1.5f})
            for (int mask=0; mask<32; mask++)
            {
                bar.Arrange(width,width*9/16,mask,scale);
                int slot = 0;
                if (attached) Check(bar.Item(slot++)==6,"leftmost pause");
                for (int i=0; i<5; i++) if ((mask & (1<<i))!=0) Check(bar.Item(slot++)==i,"tab order");
                Check(bar.Item(slot)==5 && bar.Count==slot+1 && bar.Strip.Contains(bar.Row.min)
                    && bar.Row.xMax<=bar.Strip.xMax && bar.Row.yMax<=bar.Strip.yMax,"expanded layout bounds");
            }
        }

        void CheckLanguages()
        {
            string path = Path.Combine(Output,"Settings-test.cfg");
            for (int i=1; i<Words.Codes.Length; i++)
            {
                var words = Words.Resolve(i,null);
                Check(words == Words.Resolve(0,Words.Codes[i]) && words.Pause != words.Resume,"language "+i);
                new Settings { Key = KeyCode.J, Modifiers = EventModifiers.Control|EventModifiers.Shift, Language = i }.Save(path);
                var settings = new Settings();
                settings.Load(path);
                Check(settings.Shortcut == "Ctrl+Shift+J" && settings.Language == i,"settings round trip");
            }
            Check(Words.Resolve(0,"zh_Hant_TW").Name=="繁體中文" && Words.Resolve(0,"es-MX").Name=="Español"
                && Words.Resolve(0,"unknown").Name=="English","language fallback");
            File.WriteAllText(path,"key = Mouse0\nmodifiers = nonsense\nlanguage = unknown");
            var fallback = new Settings();
            fallback.Load(path);
            Check(fallback.Key==Settings.Default && fallback.Modifiers==0 && fallback.Language==0,"bad settings");
            Debug.Log("[PauseTest] 12 languages, persistence and invalid settings passed");
        }

#if RECAM_PANEL_TEST
        bool panelActive;
        GUISkin skin;
        GUIStyle heading,dim;
        Font panelFont;
        Texture2D launcherImage;
        readonly PanelStyles styles=new PanelStyles();
        readonly RoundedSkin rounded=new RoundedSkin();
        Vector2 scroll;

        // A standalone skin fixture, with no flight scene or KSP textures.
        void DrawPanel()
        {
            var original=GUI.skin;
            try
            {
                if(!skin)
                {
                    skin=Instantiate(original);
                    panelFont=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Segoe UI","Arial"},14);
                    styles.Apply(skin,panelFont);
                    rounded.Apply(skin);
                    launcherImage=RoundedSkin.LauncherIcon();
                    heading=new GUIStyle(skin.label) { fontSize=17,fontStyle=FontStyle.Bold };
                    heading.normal.textColor=new Color(.51f,.93f,1);
                    dim=new GUIStyle(skin.label) { fontSize=12,wordWrap=true };
                    dim.normal.textColor=new Color(.78f,.84f,.89f);
                }
                GUI.skin=skin;
                float h=Mathf.Min(650,Screen.height-20);
                var rect=new Rect(Mathf.Round((Screen.width-510)/2f),Mathf.Round((Screen.height-h)/2f),510,h);
                GUILayout.Window(GetInstanceID(),rect,Controls,"",GUILayout.Width(rect.width),GUILayout.Height(rect.height));
                GUI.DrawTexture(new Rect(Screen.width-56,rect.y+8,38,38),launcherImage);
            }
            finally { GUI.skin=original; }
        }

        static void Number(string name,string value,float normalized)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name);
            GUILayout.TextField(value,GUILayout.Width(80));
            GUILayout.EndHorizontal();
            FocalSlider.Unit(normalized,out _);
        }

        void Controls(int id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("  ReCam    /    __RECAM_VERSION__",heading);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Preview",dim);
            GUILayout.Button("Settings",GUILayout.Width(80));
            GUILayout.Button("×",GUILayout.Width(32));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Toggle(false,"Filters");
            GUILayout.Toggle(true,"Camera simulation");
            GUILayout.EndHorizontal();
            GUILayout.Toolbar(1,new[]{"Home","Filters","Lens","Motion","Shot editor","Replay"});
            scroll=GUILayout.BeginScrollView(scroll,false,true,GUIStyle.none,GUI.skin.verticalScrollbar);
            GUILayout.Label("Standalone optics    Refractor    6 rays",heading);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Focal length (mm)",heading);
            GUILayout.Label("Drag to zoom. Hold Shift for precision.",dim);
            GUILayout.TextField("85",GUILayout.Width(80));
            GUILayout.EndHorizontal();
            FocalSlider.Draw(GUILayoutUtility.GetRect(0,30,GUILayout.ExpandWidth(true)),85);
            GUILayout.SelectionGrid(3,new[]{"24","35","50","85","135","200"},6);
            GUILayout.Label("Sensor",heading);
            GUILayout.SelectionGrid(0,new[]{"Full frame","APS-C","MFT","One inch","Phone 1/1.3","Phone 1/2.55","Medium format","Astro APS-C"},2);
            GUILayout.Toggle(true,"Keep field of view when switching");
            GUILayout.Toolbar(0,new[]{"Auto","Refractor","Newtonian"});
            GUILayout.Label("Auto uses a reflector above 100 mm to reduce color fringing and ghosts.",dim);
            Number("Aperture f/","5.6",.33f);
            Number("ISO","400",.37f);
            GUILayout.Toggle(false,"Sensor noise");
            GUILayout.Toggle(true,"Physical depth of field");
            GUILayout.BeginHorizontal();
            GUILayout.Button("Autofocus");
            GUILayout.Button("Lock distance");
            GUILayout.Button("Soft focus");
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
        }

        void OnDestroy()
        {
            rounded.Dispose(); styles.Dispose();
            if(skin) Destroy(skin);
            if(panelFont) Destroy(panelFont);
            if(launcherImage) Destroy(launcherImage);
        }
#endif

        void OnGUI()
        {
            if(deskIndex!=0)
            {
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),chart,ScaleMode.ScaleAndCrop);
                float width=deskIndex==1?540:600;
                Rect home=new Rect((Screen.width-width)/2,(Screen.height-612)/2,width,612);
                var original=GUI.skin;
                if(!deskSkin)
                {
                    deskSkin=Instantiate(original);
                    styles.Apply(deskSkin,photoFont);
                    rounded.Apply(deskSkin);
                }
                GUI.skin=deskSkin;
                GUILayout.Window(GetInstanceID(),home,DrawDesk,"",GUILayout.Width(width),GUILayout.Height(612));
                GUI.skin=original;
                return;
            }
            if(photo!=null)
            {
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),chart,ScaleMode.ScaleAndCrop);
                overlay.Draw(photo,photoFont,true,false,chart);
                return;
            }
#if RECAM_PANEL_TEST
            if(panelActive) { DrawPanel(); return; }
#endif
            if (bar==null || !ToolbarProbe.Attached || Event.current.type!=EventType.Repaint) return;
            var color=GUI.color;
            bar.Paint((rect,texture,tint)=> { GUI.color=tint; GUI.DrawTexture(rect,texture); },-1,0);
            GUI.color=color;
            if (launcher.Button) GUI.DrawTexture(new Rect(Screen.width-45,304,38,38), launcher.Button.Icon);
        }
    }
}
