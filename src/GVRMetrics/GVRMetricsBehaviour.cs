using System;
using GorillaLocomotion;
using UnityEngine;

namespace GVRMetrics
{
    public sealed class GVRMetricsBehaviour : MonoBehaviour
    {
        private Settings _settings;
        private MetricsCollector _collector;
        private OverlayView _overlay;
        private GraphPanel _graphs;
        private MenuView _menu;
        private Camera _camera;
        private float _lastYDown = -10f;
        private float _resetHold;
        private bool _resetLatched;

        private void Awake()
        {
            _settings = new Settings();
            _collector = new MetricsCollector(_settings);
            _overlay = new OverlayView(_settings, _collector);
            _graphs = new GraphPanel(_settings, _collector, _overlay);
            _menu = CreateMenu();
        }

        private MenuView CreateMenu()
        {
            return new MenuView(_settings, _collector, _overlay, _graphs, ResetSession, GVRMetricsPlugin.PluginVersion);
        }

        private void Start()
        {
            ResolveCamera(true);
            Log("Overlay ready. Font: " + (GVRMetricsPlugin.UsingBundledFont ? "UtopiumOldRemake" : "fallback") +
                ". Shader: " + (GVRMetricsPlugin.OverlayShader != null ? GVRMetricsPlugin.OverlayShader.name : "fallback"));
        }

        private void Update()
        {
            InputCompat.Poll();

            if (ResolveCamera(false))
            {
                _overlay.Build(_camera);
                _graphs.Build(_camera);
            }

            HandleMenuToggle();
            HandleResetGesture();

            if (_menu != null && _menu.IsOpen && _camera != null)
            {
                bool mouseDown = InputCompat.MouseLeftDown();
                bool triggerDown = InputCompat.PointerTriggerDown;
                _menu.Update(_camera, mouseDown, triggerDown);
            }

            _collector.UpdateFrame(_camera);
        }

        private void LateUpdate()
        {
            _overlay.Tick(_camera, false);
            _graphs.Tick(_camera, false);
        }

        private bool ResolveCamera(bool force)
        {
            Camera found = FindCamera();
            if (found == null)
            {
                return false;
            }

            if (!force && _camera == found)
            {
                return true;
            }

            if (_camera != found)
            {
                Log("Camera changed; rebuilding HUD.");
                if (_menu != null)
                {
                    _menu.Close();
                    _menu.Dispose();
                    _menu = CreateMenu();
                }
                _overlay.Dispose();
                _graphs.Dispose();
                _camera = found;
                _overlay.Build(_camera);
                _graphs.Build(_camera);
            }

            return true;
        }

        private static Camera FindCamera()
        {
            try
            {
                GTPlayer player = GTPlayer.Instance;
                if (player != null && player.mainCamera != null)
                {
                    return player.mainCamera;
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                GorillaTagger tagger = GorillaTagger.Instance;
                if (tagger != null && tagger.mainCamera != null)
                {
                    Camera camera = tagger.mainCamera.GetComponent<Camera>();
                    if (camera != null)
                    {
                        return camera;
                    }
                }
            }
            catch
            {
                // ignored
            }

            return Camera.main;
        }

        private void HandleMenuToggle()
        {
            bool pcToggle = InputCompat.KeyDown(KeyCode.M);
            bool vrToggle = false;

            bool menuClosed = _menu == null || !_menu.IsOpen;
            bool yDown = InputCompat.LeftYDown || InputCompat.RightYDown;
            bool yHeld = InputCompat.LeftYHeld || InputCompat.RightYHeld;
            bool triggerDown = InputCompat.LeftTriggerDown || InputCompat.RightTriggerDown;
            bool triggerHeld = InputCompat.LeftTriggerHeld || InputCompat.RightTriggerHeld;

            bool overlayGesture = false;
            if (menuClosed && ((yDown && triggerHeld) || (yHeld && triggerDown)))
            {
                _settings.Data.OverlayEnabled = !_settings.Data.OverlayEnabled;
                _settings.Save();
                _lastYDown = -10f;
                overlayGesture = true;
                Log("HUD " + (_settings.Data.OverlayEnabled ? "shown" : "hidden") + " by Y + trigger.");
                if (_settings.Data.OverlayEnabled)
                {
                    _overlay.ShowToast("HUD ON");
                }
            }

            if (!overlayGesture && InputCompat.LeftYDown)
            {
                float now = Time.unscaledTime;
                if (now - _lastYDown <= 0.35f)
                {
                    vrToggle = true;
                    _lastYDown = -10f;
                }
                else
                {
                    _lastYDown = now;
                }
            }

            if ((pcToggle || vrToggle) && _camera != null)
            {
                if (_menu == null)
                {
                    _menu = CreateMenu();
                }
                _menu.Toggle(_camera, vrToggle && !pcToggle);
            }

            if (_menu != null && _menu.IsOpen && InputCompat.KeyDown(KeyCode.Escape))
            {
                _menu.Close();
            }
        }

        private void HandleResetGesture()
        {
            bool held = false;
            try
            {
                ControllerInputPoller poller = ControllerInputPoller.instance;
                if (poller != null)
                {
                    held = poller.leftGrab && poller.rightGrab &&
                           poller.leftControllerPrimaryButton && poller.rightControllerPrimaryButton;
                }
            }
            catch
            {
                held = false;
            }

            if (held)
            {
                _resetHold += Time.unscaledDeltaTime;
                if (!_resetLatched && _resetHold >= 1.5f)
                {
                    _resetLatched = true;
                    ResetSession();
                }
            }
            else
            {
                _resetHold = 0f;
                _resetLatched = false;
            }

            if (InputCompat.CtrlHeld() && InputCompat.KeyDown(KeyCode.R))
            {
                ResetSession();
            }
        }

        public void ResetSession()
        {
            _collector.ResetCounters();
            _graphs.Clear();
            _overlay.ShowToast("STATS RESET");
            Log("Session stats reset.");
        }

        private static void Log(string message)
        {
            if (GVRMetricsPlugin.LogSource != null)
            {
                GVRMetricsPlugin.LogSource.LogInfo(message);
            }
        }

        private void OnDestroy()
        {
            if (_menu != null)
            {
                _menu.Dispose();
                _menu = null;
            }
            if (_overlay != null)
            {
                _overlay.Dispose();
                _overlay = null;
            }
            if (_graphs != null)
            {
                _graphs.Dispose();
                _graphs = null;
            }
            if (_collector != null)
            {
                _collector.Dispose();
                _collector = null;
            }
            if (_settings != null)
            {
                _settings.Save();
            }
        }

        private void OnApplicationQuit()
        {
            if (_settings != null)
            {
                _settings.Save();
            }
        }
    }
}
