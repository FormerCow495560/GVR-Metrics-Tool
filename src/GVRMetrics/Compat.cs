using System;
using System.Collections.Generic;
using System.Reflection;
using GorillaLocomotion;
using GorillaNetworking;
using Photon.Pun;
using UnityEngine;
using UnityEngine.XR;
using Valve.VR;

namespace GVRMetrics
{
    internal static class ReflectionUtil
    {
        private const BindingFlags AllFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static Type FindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return null;
            }

            Type direct = Type.GetType(fullName);
            if (direct != null)
            {
                return direct;
            }

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Type type = assemblies[i].GetType(fullName, false);
                    if (type != null)
                    {
                        return type;
                    }
                }
                catch
                {
                    // ignored
                }
            }
            return null;
        }

        public static object GetStaticProperty(string typeName, string propertyName)
        {
            Type type = FindType(typeName);
            if (type == null)
            {
                return null;
            }

            try
            {
                PropertyInfo prop = type.GetProperty(propertyName, AllFlags);
                return prop != null ? prop.GetValue(null, null) : null;
            }
            catch
            {
                return null;
            }
        }

        public static object GetStaticField(string typeName, string fieldName)
        {
            Type type = FindType(typeName);
            if (type == null)
            {
                return null;
            }

            try
            {
                FieldInfo field = type.GetField(fieldName, AllFlags);
                return field != null ? field.GetValue(null) : null;
            }
            catch
            {
                return null;
            }
        }

        public static object GetInstanceField(object instance, string fieldName)
        {
            if (instance == null)
            {
                return null;
            }

            try
            {
                FieldInfo field = instance.GetType().GetField(fieldName, AllFlags);
                return field != null ? field.GetValue(instance) : null;
            }
            catch
            {
                return null;
            }
        }

        public static object Invoke(object instance, string methodName)
        {
            if (instance == null)
            {
                return null;
            }

            try
            {
                MethodInfo method = instance.GetType().GetMethod(methodName, AllFlags);
                return method != null ? method.Invoke(instance, null) : null;
            }
            catch
            {
                return null;
            }
        }
    }

    internal static class InputCompat
    {
        private static bool _legacyChecked;
        private static bool _legacyAvailable;
        private static bool _prevRightY;
        private static bool _prevLeftY;
        private static bool _prevRightTrigger;
        private static bool _prevLeftTrigger;

        public static bool RightYDown { get; private set; }
        public static bool RightYHeld { get; private set; }
        public static bool LeftYDown { get; private set; }
        public static bool LeftYHeld { get; private set; }
        public static bool RightIndexDown { get; private set; }
        public static bool RightTriggerDown { get; private set; }
        public static bool LeftTriggerDown { get; private set; }
        public static bool RightTriggerHeld { get; private set; }
        public static bool LeftTriggerHeld { get; private set; }
        public static bool LeftGrab { get; private set; }
        public static bool RightGrab { get; private set; }
        public static bool PointerIsRight { get; private set; } = true;
        public static bool PointerTriggerDown { get; private set; }

        public static void ResetPointer()
        {
            PointerIsRight = true;
        }

        private static bool LegacyAvailable
        {
            get
            {
                if (!_legacyChecked)
                {
                    _legacyChecked = true;
                    try
                    {
                        Vector3 unused = Input.mousePosition;
                        _legacyAvailable = true;
                    }
                    catch
                    {
                        _legacyAvailable = false;
                    }
                }
                return _legacyAvailable;
            }
        }

        public static void Poll()
        {
            ControllerInputPoller poller = ControllerInputPoller.instance;
            if (poller == null)
            {
                RightYHeld = false;
                LeftYHeld = false;
                RightYDown = false;
                LeftYDown = false;
                RightIndexDown = false;
                RightTriggerDown = false;
                LeftTriggerDown = false;
                RightTriggerHeld = false;
                LeftTriggerHeld = false;
                LeftGrab = false;
                RightGrab = false;
                PointerTriggerDown = false;
                return;
            }

            bool rightY = false;
            bool leftY = false;
            bool rightTrigger = false;
            bool leftTrigger = false;
            bool rightIndex = false;
            bool leftGrab = false;
            bool rightGrab = false;

            try
            {
                rightY = poller.rightControllerSecondaryButton;
                leftY = poller.leftControllerSecondaryButton;
                rightTrigger = poller.rightControllerTriggerButton;
                leftTrigger = poller.leftControllerTriggerButton;
                rightIndex = poller.rightIndexPressedThisFrame;
                leftGrab = poller.leftGrab;
                rightGrab = poller.rightGrab;
            }
            catch
            {
                // ignored
            }

            RightYHeld = rightY;
            LeftYHeld = leftY;
            RightYDown = rightY && !_prevRightY;
            LeftYDown = leftY && !_prevLeftY;
            RightIndexDown = rightIndex;
            RightTriggerDown = rightTrigger && !_prevRightTrigger;
            LeftTriggerDown = leftTrigger && !_prevLeftTrigger;
            RightTriggerHeld = rightTrigger;
            LeftTriggerHeld = leftTrigger;
            LeftGrab = leftGrab;
            RightGrab = rightGrab;

            PointerTriggerDown = false;
            if (RightTriggerDown)
            {
                PointerIsRight = true;
                PointerTriggerDown = true;
            }
            else if (LeftTriggerDown)
            {
                PointerIsRight = false;
                PointerTriggerDown = true;
            }

            _prevRightY = rightY;
            _prevLeftY = leftY;
            _prevRightTrigger = rightTrigger;
            _prevLeftTrigger = leftTrigger;
        }

        public static bool KeyDown(KeyCode key)
        {
            if (LegacyAvailable)
            {
                try
                {
                    if (Input.GetKeyDown(key))
                    {
                        return true;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            if (key == KeyCode.M)
            {
                return InputSystemKeyDown("mKey");
            }
            if (key == KeyCode.R)
            {
                return InputSystemKeyDown("rKey");
            }
            if (key == KeyCode.Escape)
            {
                return InputSystemKeyDown("escapeKey");
            }
            return false;
        }

        public static bool CtrlHeld()
        {
            if (LegacyAvailable)
            {
                try
                {
                    if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
                    {
                        return true;
                    }
                }
                catch
                {
                    // ignored
                }
            }

            return InputSystemKeyHeld("leftCtrlKey") || InputSystemKeyHeld("rightCtrlKey");
        }

        public static Vector2 MousePosition
        {
            get
            {
                if (LegacyAvailable)
                {
                    try
                    {
                        return Input.mousePosition;
                    }
                    catch
                    {
                        // ignored
                    }
                }

                try
                {
                    Type mouseType = ReflectionUtil.FindType("UnityEngine.InputSystem.Mouse");
                    if (mouseType == null)
                    {
                        return Vector2.zero;
                    }
                    object mouse = mouseType.GetProperty("current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                    if (mouse == null)
                    {
                        return Vector2.zero;
                    }
                    object control = mouseType.GetProperty("position")?.GetValue(mouse, null);
                    object value = control?.GetType().GetMethod("ReadValue", Type.EmptyTypes)?.Invoke(control, null);
                    return value is Vector2 ? (Vector2)value : Vector2.zero;
                }
                catch
                {
                    return Vector2.zero;
                }
            }
        }

        public static bool MouseLeftDown()
        {
            if (LegacyAvailable)
            {
                try
                {
                    return Input.GetMouseButtonDown(0);
                }
                catch
                {
                    // ignored
                }
            }

            try
            {
                Type mouseType = ReflectionUtil.FindType("UnityEngine.InputSystem.Mouse");
                if (mouseType == null)
                {
                    return false;
                }
                object mouse = mouseType.GetProperty("current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                if (mouse == null)
                {
                    return false;
                }
                object button = mouseType.GetProperty("leftButton")?.GetValue(mouse, null);
                object pressed = button?.GetType().GetProperty("wasPressedThisFrame")?.GetValue(button, null);
                return pressed is bool && (bool)pressed;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsVrActive()
        {
            try
            {
                if (XRSettings.isDeviceActive)
                {
                    return true;
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                ControllerInputPoller poller = ControllerInputPoller.instance;
                if (poller != null && poller.rightControllerIsValid && OVRManager.isHmdPresent)
                {
                    return true;
                }
            }
            catch
            {
                // ignored
            }

            return false;
        }

        public static void SetCursorVisible(bool visible)
        {
            try
            {
                Cursor.visible = visible;
                if (visible)
                {
                    Cursor.lockState = CursorLockMode.None;
                }
            }
            catch
            {
                // ignored
            }
        }

        public static bool GetPointerRay(out Vector3 origin, out Vector3 direction)
        {
            return GetHandRay(PointerIsRight, out origin, out direction);
        }

        public static bool GetRightHandRay(out Vector3 origin, out Vector3 direction)
        {
            return GetHandRay(true, out origin, out direction);
        }

        public static bool GetLeftHandRay(out Vector3 origin, out Vector3 direction)
        {
            return GetHandRay(false, out origin, out direction);
        }

        private static bool GetHandRay(bool right, out Vector3 origin, out Vector3 direction)
        {
            origin = Vector3.zero;
            direction = Vector3.forward;

            Transform hand = null;
            try
            {
                GorillaTagger tagger = GorillaTagger.Instance;
                if (tagger != null)
                {
                    hand = right ? tagger.rightHandTransform : tagger.leftHandTransform;
                }
            }
            catch
            {
                // ignored
            }

            if (hand != null)
            {
                origin = hand.position;
                direction = hand.forward;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    return true;
                }
            }

            ControllerInputPoller poller = null;
            try
            {
                poller = ControllerInputPoller.instance;
            }
            catch
            {
                // ignored
            }

            if (poller != null && (right ? poller.rightControllerIsValid : poller.leftControllerIsValid))
            {
                Transform rig = null;
                try
                {
                    GorillaTagger tagger = GorillaTagger.Instance;
                    if (tagger != null)
                    {
                        rig = tagger.transform;
                    }
                }
                catch
                {
                    // ignored
                }
                if (rig == null)
                {
                    try
                    {
                        GTPlayer player = GTPlayer.Instance;
                        if (player != null)
                        {
                            rig = player.transform;
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }

                Vector3 controllerPosition = right ? poller.rightControllerPosition : poller.leftControllerPosition;
                Quaternion controllerRotation = right ? poller.rightControllerRotation : poller.leftControllerRotation;
                Vector3 controllerDirection = controllerRotation * Vector3.forward;
                if (rig != null)
                {
                    controllerPosition = rig.TransformPoint(controllerPosition);
                    controllerDirection = rig.rotation * controllerDirection;
                }

                origin = controllerPosition;
                direction = controllerDirection;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    return true;
                }
            }

            return false;
        }

        public static Vector3 GetHandPosition(bool right)
        {
            try
            {
                GorillaTagger tagger = GorillaTagger.Instance;
                Transform hand = tagger != null ? (right ? tagger.rightHandTransform : tagger.leftHandTransform) : null;
                if (hand != null)
                {
                    return hand.position;
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                ControllerInputPoller poller = ControllerInputPoller.instance;
                if (poller != null)
                {
                    return right ? poller.rightControllerPosition : poller.leftControllerPosition;
                }
            }
            catch
            {
                // ignored
            }

            return Vector3.zero;
        }

        public static Vector3 GetLeftHandPosition()
        {
            return GetHandPosition(false);
        }

        public static Vector3 GetRightHandPosition()
        {
            return GetHandPosition(true);
        }

        private static bool InputSystemKeyDown(string keyName)
        {
            try
            {
                Type keyboardType = ReflectionUtil.FindType("UnityEngine.InputSystem.Keyboard");
                if (keyboardType == null)
                {
                    return false;
                }
                object keyboard = keyboardType.GetProperty("current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                if (keyboard == null)
                {
                    return false;
                }
                object key = keyboardType.GetProperty(keyName)?.GetValue(keyboard, null);
                object pressed = key?.GetType().GetProperty("wasPressedThisFrame")?.GetValue(key, null);
                return pressed is bool && (bool)pressed;
            }
            catch
            {
                return false;
            }
        }

        private static bool InputSystemKeyHeld(string keyName)
        {
            try
            {
                Type keyboardType = ReflectionUtil.FindType("UnityEngine.InputSystem.Keyboard");
                if (keyboardType == null)
                {
                    return false;
                }
                object keyboard = keyboardType.GetProperty("current", BindingFlags.Public | BindingFlags.Static)?.GetValue(null, null);
                if (keyboard == null)
                {
                    return false;
                }
                object key = keyboardType.GetProperty(keyName)?.GetValue(keyboard, null);
                object pressed = key?.GetType().GetProperty("isPressed")?.GetValue(key, null);
                return pressed is bool && (bool)pressed;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class HardwareInfo
    {
        private static float _hz;
        private static float _hzStamp = -999f;
        private static float _battery;
        private static float _batteryStamp = -999f;
        private static int _asw;
        private static float _aswStamp = -999f;
        private static int _eyeWidth;
        private static int _eyeHeight;
        private static float _eyeStamp = -999f;

        public static float GetRefreshRate()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _hzStamp < 5f)
            {
                return _hz;
            }
            _hzStamp = now;
            _hz = 0f;

            try
            {
                float ovrHz = OVRPlugin.systemDisplayFrequency;
                if (ovrHz > 0f)
                {
                    _hz = ovrHz;
                    return _hz;
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                CVRSystem system = OpenVR.System;
                if (system != null)
                {
                    var error = ETrackedPropertyError.TrackedProp_Success;
                    float rate = system.GetFloatTrackedDeviceProperty(
                        OpenVR.k_unTrackedDeviceIndex_Hmd,
                        ETrackedDeviceProperty.Prop_DisplayFrequency_Float,
                        ref error);
                    if (error == ETrackedPropertyError.TrackedProp_Success &&
                        rate >= 30f && rate <= 360f)
                    {
                        _hz = rate;
                        return _hz;
                    }
                }
            }
            catch
            {
                // Not running on SteamVR.
            }

            try
            {
                var displays = new List<XRDisplaySubsystem>();
                SubsystemManager.GetSubsystems(displays);
                for (int i = 0; i < displays.Count; i++)
                {
                    float rate;
                    if (displays[i] != null && displays[i].running && displays[i].TryGetDisplayRefreshRate(out rate) && rate > 0f)
                    {
                        _hz = rate;
                        break;
                    }
                }
            }
            catch
            {
                // ignored
            }

            return _hz;
        }

        public static void GetEyeResolution(out int width, out int height)
        {
            float now = Time.realtimeSinceStartup;
            if (now - _eyeStamp >= 0.5f)
            {
                _eyeStamp = now;
                _eyeWidth = 0;
                _eyeHeight = 0;
                try
                {
                    _eyeWidth = XRSettings.eyeTextureWidth;
                    _eyeHeight = XRSettings.eyeTextureHeight;
                }
                catch
                {
                    // ignored
                }

                if (_eyeWidth <= 0 || _eyeHeight <= 0)
                {
                    try
                    {
                        if (OVRManager.isHmdPresent)
                        {
                            OVRPlugin.Sizei size = OVRPlugin.GetEyeTextureSize(OVRPlugin.Eye.Left);
                            _eyeWidth = size.w;
                            _eyeHeight = size.h;
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }

                if (_eyeWidth <= 0 || _eyeHeight <= 0)
                {
                    try
                    {
                        if (XRSettings.isDeviceActive)
                        {
                            _eyeWidth = Mathf.Max(1, Screen.width / 2);
                            _eyeHeight = Mathf.Max(1, Screen.height);
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }

            width = _eyeWidth;
            height = _eyeHeight;
        }

        public static float GetHeadsetBattery()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _batteryStamp < 3f)
            {
                return _battery;
            }
            _batteryStamp = now;
            _battery = -1f;

            // SteamVR/OpenVR reports HMD battery through the headset device property.
            try
            {
                CVRSystem system = OpenVR.System;
                if (system != null)
                {
                    var error = ETrackedPropertyError.TrackedProp_Success;
                    float level = system.GetFloatTrackedDeviceProperty(
                        OpenVR.k_unTrackedDeviceIndex_Hmd,
                        ETrackedDeviceProperty.Prop_DeviceBatteryPercentage_Float,
                        ref error);
                    if (error == ETrackedPropertyError.TrackedProp_Success)
                    {
                        float percent = NormalizeBatteryPercent(level);
                        if (percent >= 0f)
                        {
                            _battery = percent;
                            return _battery;
                        }
                    }
                }
            }
            catch
            {
                // ignored
            }

            // Meta/Oculus runtime covers standalone Quest and Horizon Link.
            try
            {
                if (OVRManager.isHmdPresent)
                {
                    float level = OVRPlugin.batteryLevel;
                    float percent = NormalizeBatteryPercent(level);
                    if (percent >= 0f)
                    {
                        _battery = percent;
                    }
                }
            }
            catch
            {
                // ignored
            }

            return _battery;
        }

        private static float NormalizeBatteryPercent(float level)
        {
            if (level < 0f)
            {
                return -1f;
            }

            if (level <= 1.01f)
            {
                level *= 100f;
            }

            if (level > 100.5f)
            {
                return -1f;
            }

            return Mathf.Clamp(level, 0f, 100f);
        }

        public static int GetAswState()
        {
            float now = Time.realtimeSinceStartup;
            if (now - _aswStamp < 2f)
            {
                return _asw;
            }
            _aswStamp = now;
            _asw = -1;

            try
            {
                if (OVRManager.isHmdPresent)
                {
                    _asw = OVRManager.GetSpaceWarp() ? 1 : 0;
                    return _asw;
                }
            }
            catch
            {
                // ignored
            }

            try
            {
                CVRCompositor compositor = OpenVR.Compositor;
                if (compositor != null)
                {
                    _asw = compositor.IsMotionSmoothingEnabled() ? 1 : 0;
                    return _asw;
                }
            }
            catch
            {
                // ignored
            }

            return _asw;
        }
    }
}
