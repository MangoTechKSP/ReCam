using System;
using System.IO;
using KSP.Localization;
using KSP.UI.Screens;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ReCam.PauseSupport
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class Flight : MonoBehaviour
    {
        // Assigned by the active ReCam scene. A reshoot owns KSP's stock
        // pause and keyboard locks, but still needs its playback shortcut.
        internal static Func<bool> HandlePlaybackKey;
        static Flight active;

        static bool StandaloneLoaded()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (string.Equals(assembly.GetName().Name, "EasyPause", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        const string FlightLock = "MangoTech.ReCam.EasyPause.Flight";
        const string WindowLock = "MangoTech.ReCam.EasyPause.Window";
        const string CaptureLock = "MangoTech.ReCam.EasyPause.Capture";
        const ControlTypes FrozenInputs = (ControlTypes.ALL_SHIP_CONTROLS & ~ControlTypes.APPLAUNCHER_BUTTONS) | ControlTypes.TIMEWARP
            | ControlTypes.VESSEL_SWITCHING | ControlTypes.QUICKLOAD;
        const ControlTypes PointerInputs = ControlTypes.CAMERACONTROLS | ControlTypes.MAP_UI
            | ControlTypes.TARGETING | ControlTypes.TWEAKABLES;
        static readonly KeyCode[] Keys = Array.FindAll((KeyCode[])Enum.GetValues(typeof(KeyCode)), Settings.Bindable);
        readonly Settings settings = new Settings();
        readonly PhysicsPause pause = new PhysicsPause();
        ApplicationLauncherButton launcher;
        Texture2D liveIcon, frozenIcon;
        Action detach;
        SettingsWindow window;
        Words words;
        string path, gameLanguage;
        bool visible, hidden, pointerLocked, capturing, leaving;
        KeyCode release;
        int toggledFrame = -1;

        void OnEnable()
        {
            if(active && active!=this)
            {
                enabled=false;
                Destroy(this);
                return;
            }
            // Check before subscribing to events, migrating preferences, or
            // touching another addon's toolbar registration and control locks.
            if (StandaloneLoaded()) { enabled = false; return; }
            active=this;
            leaving = hidden = visible = false;
            toggledFrame = -1;
            string data = Path.Combine(KSPUtil.ApplicationRootPath, "GameData");
            path = Path.Combine(data, "ReCam", "PluginData", "EasyPause.cfg");
            if (File.Exists(path)) settings.Load(path);
            else if (settings.Load(Path.Combine(data, "EasyPause", "PluginData", "Settings.cfg")))
                settings.Save(path);
            Localize();
            window = new SettingsWindow(settings, Save, Close);
            GameEvents.onGUIApplicationLauncherReady.Add(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Add(ButtonGone);
            GameEvents.onHideUI.Add(Hide);
            GameEvents.onShowUI.Add(Show);
            GameEvents.onGameSceneLoadRequested.Add(Depart);
            if (ApplicationLauncher.Ready) AddButton();
            detach = ToolbarApi.AttachPause(Toggle, () => pause.Active,
                () => (pause.Active ? words.Resume : words.Pause) + "  ·  " + settings.Shortcut);
        }

        void Localize()
        {
            gameLanguage = Localizer.CurrentLanguage;
            words = Words.Resolve(settings.Language, gameLanguage);
        }
        void Save() { Localize(); settings.Save(path); }
        void AddButton()
        {
            if (launcher || !ApplicationLauncher.Instance || leaving) return;
            if (!liveIcon) liveIcon = SettingsWindow.Icon(false);
            if (!frozenIcon) frozenIcon = SettingsWindow.Icon(true);
            launcher = ApplicationLauncher.Instance.AddModApplication(Open, Close, null, null, null, null,
                ApplicationLauncher.AppScenes.FLIGHT | ApplicationLauncher.AppScenes.MAPVIEW,
                pause.Active ? frozenIcon : liveIcon);
            if (visible && launcher) launcher.SetTrue(false);
        }

        void ButtonGone() { launcher = null; Close(); }
        void Open() => visible = true;
        void Close()
        {
            visible = false;
            if (launcher) launcher.SetFalse(false);
            UnlockWindow();
        }
        void Hide() { hidden = true; UnlockWindow(); }
        void Show() => hidden = false;

        void Toggle()
        {
            if (leaving || FlightDriver.Pause || window.Listening || toggledFrame == Time.frameCount) return;
            SetFrozen(!pause.Active);
        }

        // A photo session can end in the same frame that it started, or
        // while the stock pause menu is opening. Always release our own lock.
        internal static bool RestorePhotoPause(Action owner,bool original)
        {
            if (!active || active.leaving || owner != active.Toggle) return false;
            if (active.pause.Active != original) active.SetFrozen(original);
            return true;
        }

        void SetFrozen(bool frozen)
        {
            toggledFrame = Time.frameCount;
            if (!frozen) Resume();
            else
            {
                if (!FlightGlobals.ready || Time.timeScale <= 0) return;
                if (!pause.Freeze())
                {
                    Debug.LogWarning("[ReCam] EasyPause: No compatible Unity fixed update loop found.");
                    return;
                }
                InputLockManager.SetControlLock(FrozenInputs, FlightLock);
            }
            if (launcher) launcher.SetTexture(pause.Active ? frozenIcon : liveIcon);
        }

        void Resume()
        {
            pause.Resume();
            InputLockManager.RemoveControlLock(FlightLock);
        }

        internal static bool Typing()
        {
            var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            return selected && (selected.GetComponent<UnityEngine.UI.InputField>() || selected.GetComponent<TMPro.TMP_InputField>());
        }

        internal static KeyCode MotionKey(string panelLock, string studioLock)
        {
            KeyCode key = Input.GetKeyDown(KeyCode.F6) ? KeyCode.F6 :
                Input.GetKeyDown(KeyCode.F7) ? KeyCode.F7 : KeyCode.None;
            if (key == KeyCode.None || !Application.isFocused || Settings.Held() != 0 || Typing())
                return KeyCode.None;
            // A user binding takes precedence regardless of MonoBehaviour update order.
            if (active != null && (active.leaving || active.capturing || active.window.Listening ||
                active.settings.Pressed())) return KeyCode.None;
            // Preview and panel locks must not mask a second window's keyboard lock.
            if (InputLockManager.IsAllLocked(ControlTypes.KEYBOARDINPUT))
            {
                ulong other = 0;
                foreach (var item in InputLockManager.lockStack)
                    if (item.Key != panelLock && item.Key != studioLock) other |= item.Value;
                const ulong keyboard = (ulong)ControlTypes.KEYBOARDINPUT;
                if ((other & keyboard) == keyboard) return KeyCode.None;
            }
            return key;
        }

        void Update()
        {
            if (leaving) return;
            if (gameLanguage != Localizer.CurrentLanguage) Localize();
            if (!Application.isFocused) { UnlockWindow(); return; }
            bool shortcut = !window.Listening && !capturing && settings.Pressed() && !Typing();
            if (shortcut && HandlePlaybackKey?.Invoke() == true)
            {
                toggledFrame = Time.frameCount;
                shortcut = false;
            }
            if (FlightDriver.Pause) { UnlockWindow(); return; }
            if (visible && !hidden)
            {
                var mouse = Input.mousePosition;
                SetLock(ref pointerLocked, window.Area.Contains(new Vector2(mouse.x, Screen.height - mouse.y)), PointerInputs, WindowLock);
            }
            if (window.Listening)
            {
                if (!Input.anyKeyDown) return;
                if (Input.GetKeyDown(KeyCode.Escape)) { release = KeyCode.Escape; window.Listening = false; }
                else foreach (var key in Keys)
                {
                    if (!Input.GetKeyDown(key)) continue;
                    release = key;
                    window.Bind(key, Settings.Held());
                    break;
                }
                return;
            }
            if (capturing)
            {
                // KSP checks Escape on key-up. Keep the capture lock through that frame.
                if (release != KeyCode.None && (Input.GetKey(release) || Input.GetKeyUp(release))) return;
                EndCapture();
            }
            if (shortcut && !InputLockManager.IsAllLocked(ControlTypes.KEYBOARDINPUT)) Toggle();
        }

        void OnGUI()
        {
            if (!visible || hidden || leaving || FlightDriver.Pause) return;
            window.Show(GetInstanceID(), words, pause.Active);
            if (window.Listening) SetLock(ref capturing, true, ControlTypes.KEYBOARDINPUT | ControlTypes.PAUSE, CaptureLock);
            else if (release == KeyCode.None) EndCapture();
        }

        static void SetLock(ref bool active, bool required, ControlTypes controls, string id)
        {
            if (active == required) return;
            active = required;
            if (required) InputLockManager.SetControlLock(controls, id);
            else InputLockManager.RemoveControlLock(id);
        }

        void EndCapture()
        {
            release = KeyCode.None;
            SetLock(ref capturing, false, ControlTypes.None, CaptureLock);
        }

        void UnlockWindow()
        {
            window.Listening = false;
            EndCapture();
            SetLock(ref pointerLocked, false, ControlTypes.None, WindowLock);
        }

        void Depart(GameScenes scene)
        {
            leaving = true;
            Resume();
            UnlockWindow();
            detach?.Invoke();
            detach = null;
        }

        void OnDisable()
        {
            if(!ReferenceEquals(active,this)) return;
            active=null;
            if (window == null) return;
            Depart(HighLogic.LoadedScene);
            GameEvents.onGameSceneLoadRequested.Remove(Depart);
            GameEvents.onGUIApplicationLauncherReady.Remove(AddButton);
            GameEvents.onGUIApplicationLauncherDestroyed.Remove(ButtonGone);
            GameEvents.onHideUI.Remove(Hide);
            GameEvents.onShowUI.Remove(Show);
            if (launcher && ApplicationLauncher.Instance) ApplicationLauncher.Instance.RemoveModApplication(launcher);
            launcher = null;
            window.Dispose();
            window = null;
            if (liveIcon) Destroy(liveIcon);
            if (frozenIcon) Destroy(frozenIcon);
            liveIcon = frozenIcon = null;
        }
    }
}
