using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GVRMetrics
{
    internal static class HardwareStats
    {
        private const int HkeyLocalMachine = unchecked((int)0x80000002);
        private const uint RrfRtAny = 0x0000FFFF;
        private const uint RegSz = 1;
        private const uint RegExpandSz = 2;
        private const uint RegDword = 4;

        private const uint PdhFmtDouble = 0x00000200;
        private const uint PdhMoreData = 0x800007D2;
        private const uint PdhCstatusValidData = 0x00000000;
        private const uint PdhCstatusNewData = 0x00000001;
        private const uint DxgiAdapterFlagSoftware = 0x00000002;
        private const ulong DedicatedVramThreshold = 1073741824UL;
        private const int NvmlTemperatureGpu = 0;
        private const int NvmlClockSm = 0;

        private static readonly object Sync = new object();
        private static bool _staticLoaded;
        private static string _cpuName;
        private static string _gpuName;
        private static ulong _totalRam;
        private static ulong _totalVram;
        private static bool _integratedGpu;
        private static uint _gpuLuidHigh;
        private static uint _gpuLuidLow;
        private static bool _gpuLuidKnown;

        private static bool _cpuClockPdhTried;
        private static bool _cpuClockPdhAvailable;
        private static IntPtr _cpuClockQuery;
        private static IntPtr _cpuClockCounter;
        private static double _cpuClockStamp = -999.0;
        private static float _cpuClockMhz = -1f;
        private static bool _cpuBaseClockLoaded;
        private static float _cpuBaseClockMhz = -1f;

        private static bool _gpuClockTried;
        private static bool _gpuClockAvailable;
        private static bool _gpuClockUseNvml;
        private static IntPtr _gpuClockFreq;
        private static double _gpuClockStamp = -999.0;
        private static double _gpuClockRetryAt = -999.0;
        private static float _gpuClockMhz = -1f;

        private static bool _memoryLoaded;
        private static double _memoryStamp = -999.0;
        private static ulong _availableRam;

        private static bool _cpuSampleReady;
        private static ulong _lastIdle;
        private static ulong _lastKernel;
        private static ulong _lastUser;
        private static double _cpuStamp = -999.0;
        private static float _cpuUsage = -1f;

        private static bool _gpuPdhTried;
        private static bool _gpuPdhAvailable;
        private static IntPtr _gpuQuery;
        private static IntPtr _gpuCounter;
        private static double _gpuStamp = -999.0;
        private static float _gpuUsage = -1f;

        private static bool _vramPdhTried;
        private static bool _vramPdhAvailable;
        private static IntPtr _vramQuery;
        private static IntPtr _vramDedicatedCounter;
        private static IntPtr _vramSharedCounter;
        private static double _vramStamp = -999.0;
        private static ulong _usedVram;
        private static bool _vramUsageValid;

        private static bool _cpuTempPdhTried;
        private static bool _cpuTempPdhAvailable;
        private static IntPtr _cpuTempQuery;
        private static IntPtr _cpuTempCounter;
        private static bool _cpuTempHighPrecision;
        private static double _cpuTempStamp = -999.0;
        private static float _cpuTempC = -1f;

        private static int _gpuTempSource; // 0 = untried, 1 = Level Zero, 2 = NVML, 3 = ADL, 4 = shared die, -1 = unavailable
        private static IntPtr _gpuTempSensor;
        private static IntPtr _nvmlDevice;
        private static bool _nvmlInitialized;
        private static IntPtr _adlLibrary;
        private static IntPtr _adlContext;
        private static AdlOverdrive6TemperatureGet _adlTemperatureGet;
        private static AdlMallocCallback _adlMalloc;
        private static double _gpuTempStamp = -999.0;
        private static double _gpuTempRetryAt = -999.0;
        private static float _gpuTempC = -1f;

        private static double Now
        {
            get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; }
        }

        public static string GetCpuName()
        {
            EnsureStatic();
            return _cpuName;
        }

        public static string GetGpuName()
        {
            EnsureStatic();
            return _gpuName;
        }

        public static ulong GetTotalRam()
        {
            EnsureStatic();
            return _totalRam;
        }

        public static ulong GetTotalVram()
        {
            EnsureStatic();
            return _totalVram;
        }

        public static ulong GetAvailableRam()
        {
            lock (Sync)
            {
                double now = Now;
                if (_memoryLoaded && now - _memoryStamp < 1.0)
                {
                    return _availableRam;
                }

                _memoryStamp = now;
                MEMORYSTATUSEX status = new MEMORYSTATUSEX();
                status.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref status))
                {
                    _memoryLoaded = true;
                    _availableRam = status.ullAvailPhys;
                    _totalRam = status.ullTotalPhys;
                }
                return _availableRam;
            }
        }

        public static float GetCpuUsage()
        {
            lock (Sync)
            {
                double now = Now;
                if (now - _cpuStamp < 1.0)
                {
                    return _cpuUsage;
                }
                _cpuStamp = now;

                FILETIME idleTime;
                FILETIME kernelTime;
                FILETIME userTime;
                if (!GetSystemTimes(out idleTime, out kernelTime, out userTime))
                {
                    return _cpuUsage;
                }

                ulong idle = ToUInt64(idleTime);
                ulong kernel = ToUInt64(kernelTime);
                ulong user = ToUInt64(userTime);

                if (!_cpuSampleReady)
                {
                    _cpuSampleReady = true;
                    _lastIdle = idle;
                    _lastKernel = kernel;
                    _lastUser = user;
                    return _cpuUsage;
                }

                ulong idleDelta = idle - _lastIdle;
                ulong kernelDelta = kernel - _lastKernel;
                ulong userDelta = user - _lastUser;
                ulong total = kernelDelta + userDelta;
                if (total > 0)
                {
                    double busy = (double)(total - idleDelta) / total * 100.0;
                    _cpuUsage = (float)Math.Max(0.0, Math.Min(100.0, busy));
                }

                _lastIdle = idle;
                _lastKernel = kernel;
                _lastUser = user;
                return _cpuUsage;
            }
        }

        public static float GetGpuUsage()
        {
            lock (Sync)
            {
                double now = Now;
                if (now - _gpuStamp < 1.0)
                {
                    return _gpuUsage;
                }
                _gpuStamp = now;

                if (!_gpuPdhTried)
                {
                    _gpuPdhTried = true;
                    try
                    {
                        _gpuPdhAvailable = OpenGpuQuery();
                    }
                    catch
                    {
                        _gpuPdhAvailable = false;
                    }
                }

                if (!_gpuPdhAvailable)
                {
                    return _gpuUsage;
                }

                try
                {
                    if (PdhCollectQueryData(_gpuQuery) != 0)
                    {
                        return _gpuUsage;
                    }

                    IntPtr buffer;
                    int count;
                    if (!ReadCounterArray(_gpuCounter, out buffer, out count))
                    {
                        return _gpuUsage;
                    }

                    try
                    {
                        var engineSums = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                        double bestAny = -1.0;
                        for (int i = 0; i < count; i++)
                        {
                            string name;
                            double value;
                            if (!ReadCounterItem(buffer, i, out name, out value))
                            {
                                continue;
                            }

                            if (value < 0.0 || value > 100.0)
                            {
                                continue;
                            }

                            if (value > bestAny)
                            {
                                bestAny = value;
                            }

                            if (string.IsNullOrEmpty(name) ||
                                name.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                continue;
                            }

                            string key = EngineKey(name);
                            double sum;
                            engineSums.TryGetValue(key, out sum);
                            engineSums[key] = sum + value;
                        }

                        double best3D = -1.0;
                        foreach (double sum in engineSums.Values)
                        {
                            if (sum > best3D)
                            {
                                best3D = sum;
                            }
                        }

                        double chosen = best3D >= 0.0 ? Math.Min(100.0, best3D) : bestAny;
                        if (chosen >= 0.0)
                        {
                            _gpuUsage = (float)chosen;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
                catch
                {
                    // ignored
                }

                return _gpuUsage;
            }
        }

        public static float GetCpuTemperature()
        {
            lock (Sync)
            {
                double now = Now;
                if (now - _cpuTempStamp < 2.0)
                {
                    return _cpuTempC;
                }
                _cpuTempStamp = now;

                if (!_cpuTempPdhTried)
                {
                    _cpuTempPdhTried = true;
                    try
                    {
                        _cpuTempPdhAvailable = OpenCpuTempQuery();
                    }
                    catch
                    {
                        _cpuTempPdhAvailable = false;
                    }
                }

                if (!_cpuTempPdhAvailable)
                {
                    return _cpuTempC;
                }

                try
                {
                    if (PdhCollectQueryData(_cpuTempQuery) != 0)
                    {
                        return _cpuTempC;
                    }

                    IntPtr buffer;
                    int count;
                    if (!ReadCounterArray(_cpuTempCounter, out buffer, out count))
                    {
                        return _cpuTempC;
                    }

                    try
                    {
                        double best = -1.0;
                        for (int i = 0; i < count; i++)
                        {
                            string name;
                            double value;
                            if (!ReadCounterItem(buffer, i, out name, out value))
                            {
                                continue;
                            }

                            // Windows thermal zones report whole kelvin or
                            // tenths of kelvin depending on the counter.
                            double celsius = _cpuTempHighPrecision
                                ? value / 10.0 - 273.15
                                : value - 273.15;
                            if (celsius < -20.0 || celsius > 130.0)
                            {
                                continue;
                            }

                            if (celsius > best)
                            {
                                best = celsius;
                            }
                        }

                        if (best >= 0.0)
                        {
                            _cpuTempC = (float)best;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buffer);
                    }
                }
                catch
                {
                    // ignored
                }

                return _cpuTempC;
            }
        }

        public static float GetGpuTemperature()
        {
            EnsureStatic();
            lock (Sync)
            {
                double now = Now;
                if (now - _gpuTempStamp < 2.0)
                {
                    return _gpuTempC;
                }
                _gpuTempStamp = now;

                if (_gpuTempSource == 0 ||
                    (_gpuTempSource < 0 && now >= _gpuTempRetryAt))
                {
                    try
                    {
                        _gpuTempSource = InitGpuTemperature();
                    }
                    catch
                    {
                        _gpuTempSource = -1;
                    }

                    if (_gpuTempSource < 0)
                    {
                        _gpuTempRetryAt = now + 30.0;
                    }
                }

                if (_gpuTempSource == 4)
                {
                    // Integrated GPUs share the CPU die, so the package thermal
                    // zone is the only temperature sensor available.
                    float shared = GetCpuTemperature();
                    if (shared > -1f)
                    {
                        _gpuTempC = shared;
                        return shared;
                    }
                    return _gpuTempC;
                }

                try
                {
                    double celsius = -1.0;
                    if (_gpuTempSource == 1)
                    {
                        if (zesTemperatureGetState(_gpuTempSensor, out celsius) != 0)
                        {
                            celsius = -1.0;
                        }
                    }
                    else if (_gpuTempSource == 2)
                    {
                        uint value;
                        if (nvmlDeviceGetTemperature(_nvmlDevice, NvmlTemperatureGpu, out value) == 0)
                        {
                            celsius = value;
                        }
                    }
                    else if (_gpuTempSource == 3 && _adlTemperatureGet != null)
                    {
                        int millidegrees;
                        if (_adlTemperatureGet(_adlContext, 0, out millidegrees) == 0 && millidegrees > 0)
                        {
                            celsius = millidegrees / 1000.0;
                        }
                    }

                    if (celsius > -20.0 && celsius < 150.0)
                    {
                        _gpuTempC = (float)celsius;
                    }
                }
                catch
                {
                    // ignored
                }

                return _gpuTempC;
            }
        }

        private static bool OpenCpuTempQuery()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _cpuTempQuery) != 0)
                {
                    return false;
                }

                if (TryAddCounter(
                        _cpuTempQuery,
                        @"\Thermal Zone Information(*)\High Precision Temperature",
                        out _cpuTempCounter))
                {
                    _cpuTempHighPrecision = true;
                }
                else if (TryAddCounter(
                             _cpuTempQuery,
                             @"\Thermal Zone Information(*)\Temperature",
                             out _cpuTempCounter))
                {
                    _cpuTempHighPrecision = false;
                }
                else
                {
                    PdhCloseQuery(_cpuTempQuery);
                    _cpuTempQuery = IntPtr.Zero;
                    return false;
                }

                PdhCollectQueryData(_cpuTempQuery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int InitGpuTemperature()
        {
            if (TryInitZesTemperature())
            {
                return 1;
            }
            if (TryInitNvmlTemperature())
            {
                return 2;
            }
            if (TryInitAdlTemperature())
            {
                return 3;
            }
            if (_integratedGpu)
            {
                return 4;
            }
            return -1;
        }

        private static bool TryInitZesTemperature()
        {
            try
            {
                if (zesInit(0) != 0)
                {
                    return false;
                }

                uint driverCount = 0;
                if (zesDriverGet(ref driverCount, IntPtr.Zero) != 0 || driverCount == 0)
                {
                    return false;
                }

                IntPtr driverBuffer = Marshal.AllocHGlobal((int)driverCount * IntPtr.Size);
                try
                {
                    if (zesDriverGet(ref driverCount, driverBuffer) != 0)
                    {
                        return false;
                    }

                    for (uint d = 0; d < driverCount; d++)
                    {
                        IntPtr driver = Marshal.ReadIntPtr(driverBuffer, (int)d * IntPtr.Size);
                        if (driver == IntPtr.Zero)
                        {
                            continue;
                        }

                        uint deviceCount = 0;
                        if (zesDeviceGet(driver, ref deviceCount, IntPtr.Zero) != 0 || deviceCount == 0)
                        {
                            continue;
                        }

                        IntPtr deviceBuffer = Marshal.AllocHGlobal((int)deviceCount * IntPtr.Size);
                        try
                        {
                            if (zesDeviceGet(driver, ref deviceCount, deviceBuffer) != 0)
                            {
                                continue;
                            }

                            for (uint dev = 0; dev < deviceCount; dev++)
                            {
                                IntPtr device = Marshal.ReadIntPtr(deviceBuffer, (int)dev * IntPtr.Size);
                                if (device == IntPtr.Zero)
                                {
                                    continue;
                                }

                                IntPtr sensor = FindZesTemperatureSensor(device, 1);
                                if (sensor == IntPtr.Zero)
                                {
                                    sensor = FindZesTemperatureSensor(device, 0);
                                }
                                if (sensor != IntPtr.Zero)
                                {
                                    _gpuTempSensor = sensor;
                                    return true;
                                }
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(deviceBuffer);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(driverBuffer);
                }
            }
            catch
            {
                // Level Zero is optional; unsupported drivers leave GPU
                // temperature unavailable.
            }

            return false;
        }

        private static IntPtr FindZesTemperatureSensor(IntPtr device, int wantedType)
        {
            uint sensorCount = 0;
            if (zesDeviceEnumTemperatureSensors(device, ref sensorCount, IntPtr.Zero) != 0 ||
                sensorCount == 0)
            {
                return IntPtr.Zero;
            }

            IntPtr sensorBuffer = Marshal.AllocHGlobal((int)sensorCount * IntPtr.Size);
            try
            {
                if (zesDeviceEnumTemperatureSensors(device, ref sensorCount, sensorBuffer) != 0)
                {
                    return IntPtr.Zero;
                }

                for (uint s = 0; s < sensorCount; s++)
                {
                    IntPtr sensor = Marshal.ReadIntPtr(sensorBuffer, (int)s * IntPtr.Size);
                    if (sensor == IntPtr.Zero)
                    {
                        continue;
                    }

                    var props = new ZesTempProps();
                    props.SType = 0x14; // ZES_STRUCTURE_TYPE_TEMP_PROPERTIES
                    if (zesTemperatureGetProperties(sensor, ref props) == 0 &&
                        props.Type == wantedType)
                    {
                        return sensor;
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(sensorBuffer);
            }

            return IntPtr.Zero;
        }

        private static bool EnsureNvmlDevice()
        {
            if (_nvmlDevice != IntPtr.Zero)
            {
                return true;
            }
            return TryInitNvmlTemperature();
        }

        private static bool TryInitNvmlClock()
        {
            try
            {
                if (!EnsureNvmlDevice())
                {
                    return false;
                }

                uint mhz;
                if (nvmlDeviceGetClock(_nvmlDevice, NvmlClockSm, 0, out mhz) != 0 || mhz == 0)
                {
                    return false;
                }

                _gpuClockUseNvml = true;
                return true;
            }
            catch
            {
                // NVML is optional; without it GCS stays unavailable.
                return false;
            }
        }

        private static bool TryInitNvmlTemperature()
        {
            if (_nvmlInitialized)
            {
                return _nvmlDevice != IntPtr.Zero;
            }

            _nvmlInitialized = true;
            try
            {
                if (nvmlInit_v2() != 0)
                {
                    return false;
                }

                uint count;
                if (nvmlDeviceGetCount_v2(out count) != 0 || count == 0)
                {
                    return false;
                }

                IntPtr device;
                if (nvmlDeviceGetHandleByIndex_v2(0, out device) != 0 || device == IntPtr.Zero)
                {
                    return false;
                }

                _nvmlDevice = device;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryInitAdlTemperature()
        {
            if (_adlTemperatureGet != null)
            {
                return true;
            }

            try
            {
                IntPtr library = LoadLibrary("atiadlxx.dll");
                if (library == IntPtr.Zero)
                {
                    return false;
                }

                IntPtr createPointer = GetProcAddress(library, "ADL2_Main_Control_Create");
                IntPtr temperaturePointer = GetProcAddress(library, "ADL2_Overdrive6_Temperature_Get");
                if (createPointer == IntPtr.Zero || temperaturePointer == IntPtr.Zero)
                {
                    return false;
                }

                var create = (AdlMainControlCreate)Marshal.GetDelegateForFunctionPointer(
                    createPointer, typeof(AdlMainControlCreate));
                _adlMalloc = AllocateAdlMemory;
                IntPtr context;
                if (create(_adlMalloc, 1, out context) != 0 || context == IntPtr.Zero)
                {
                    return false;
                }

                _adlTemperatureGet = (AdlOverdrive6TemperatureGet)Marshal.GetDelegateForFunctionPointer(
                    temperaturePointer, typeof(AdlOverdrive6TemperatureGet));
                _adlContext = context;
                _adlLibrary = library;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static IntPtr AllocateAdlMemory(int size)
        {
            try
            {
                return Marshal.AllocHGlobal(size);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        public static float GetCpuClockMhz()
        {
            lock (Sync)
            {
                double now = Now;
                if (now - _cpuClockStamp < 1.0)
                {
                    return _cpuClockMhz;
                }
                _cpuClockStamp = now;

                if (!_cpuClockPdhTried)
                {
                    _cpuClockPdhTried = true;
                    try
                    {
                        _cpuClockPdhAvailable = OpenCpuClockQuery();
                    }
                    catch
                    {
                        _cpuClockPdhAvailable = false;
                    }
                }

                if (_cpuClockPdhAvailable)
                {
                    try
                    {
                        if (PdhCollectQueryData(_cpuClockQuery) == 0)
                        {
                            uint type;
                            PdhFmtCounterValue value;
                            uint result = PdhGetFormattedCounterValue(
                                _cpuClockCounter, PdhFmtDouble, out type, out value);
                            if (result == 0 &&
                                (value.CStatus == PdhCstatusValidData || value.CStatus == PdhCstatusNewData) &&
                                value.doubleValue > 0.0)
                            {
                                _cpuClockMhz = (float)value.doubleValue;
                                return _cpuClockMhz;
                            }
                        }
                    }
                    catch
                    {
                        // ignored
                    }
                }

                // Keep the last live reading if PDH fails after a successful
                // sample; otherwise fall back to the nominal registry clock.
                if (_cpuClockMhz <= 0f)
                {
                    _cpuClockMhz = GetCpuBaseClockMhz();
                }
                return _cpuClockMhz;
            }
        }

        public static float GetGpuClockMhz()
        {
            lock (Sync)
            {
                double now = Now;
                if (now - _gpuClockStamp < 1.0)
                {
                    return _gpuClockMhz;
                }
                _gpuClockStamp = now;

                if (!_gpuClockAvailable)
                {
                    if (_gpuClockTried && now < _gpuClockRetryAt)
                    {
                        return _gpuClockMhz;
                    }

                    _gpuClockTried = true;
                    try
                    {
                        _gpuClockAvailable = TryInitGpuClock() || TryInitNvmlClock();
                    }
                    catch
                    {
                        _gpuClockAvailable = false;
                    }

                    if (!_gpuClockAvailable)
                    {
                        _gpuClockRetryAt = now + 30.0;
                        return _gpuClockMhz;
                    }
                }

                try
                {
                    if (_gpuClockUseNvml)
                    {
                        uint mhz;
                        if (nvmlDeviceGetClock(_nvmlDevice, NvmlClockSm, 0, out mhz) == 0 && mhz > 0)
                        {
                            _gpuClockMhz = mhz;
                        }
                    }
                    else
                    {
                        var state = new ZesFreqState();
                        state.SType = 0x1b; // ZES_STRUCTURE_TYPE_FREQ_STATE
                        if (zesFrequencyGetState(_gpuClockFreq, ref state) == 0)
                        {
                            double mhz = state.Actual;
                            if (mhz <= 0.0)
                            {
                                mhz = state.Request;
                            }
                            if (mhz > 0.0)
                            {
                                _gpuClockMhz = (float)mhz;
                            }
                        }
                    }
                }
                catch
                {
                    // ignored
                }

                return _gpuClockMhz;
            }
        }

        private static bool OpenCpuClockQuery()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _cpuClockQuery) != 0)
                {
                    return false;
                }

                if (!TryAddCounter(
                        _cpuClockQuery, @"\Processor Information(_Total)\Actual Frequency", out _cpuClockCounter))
                {
                    PdhCloseQuery(_cpuClockQuery);
                    _cpuClockQuery = IntPtr.Zero;
                    return false;
                }

                PdhCollectQueryData(_cpuClockQuery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static float GetCpuBaseClockMhz()
        {
            if (_cpuBaseClockLoaded)
            {
                return _cpuBaseClockMhz;
            }

            _cpuBaseClockLoaded = true;
            uint mhz;
            if (TryReadRegistryDword(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz", out mhz) && mhz > 0)
            {
                _cpuBaseClockMhz = mhz;
            }
            return _cpuBaseClockMhz;
        }

        private static bool TryReadRegistryDword(string subKey, string valueName, out uint value)
        {
            value = 0;
            try
            {
                uint type;
                uint size = 4;
                byte[] data = new byte[4];
                int result = RegGetValue(
                    new IntPtr(HkeyLocalMachine), subKey, valueName, RrfRtAny, out type, data, ref size);
                if (result != 0 || type != RegDword || size < 4)
                {
                    return false;
                }

                value = BitConverter.ToUInt32(data, 0);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryInitGpuClock()
        {
            try
            {
                if (zesInit(0) != 0)
                {
                    return false;
                }

                uint driverCount = 0;
                if (zesDriverGet(ref driverCount, IntPtr.Zero) != 0 || driverCount == 0)
                {
                    return false;
                }

                IntPtr driverBuffer = Marshal.AllocHGlobal((int)driverCount * IntPtr.Size);
                try
                {
                    if (zesDriverGet(ref driverCount, driverBuffer) != 0)
                    {
                        return false;
                    }

                    for (uint d = 0; d < driverCount; d++)
                    {
                        IntPtr driver = Marshal.ReadIntPtr(driverBuffer, (int)d * IntPtr.Size);
                        if (driver == IntPtr.Zero)
                        {
                            continue;
                        }

                        uint deviceCount = 0;
                        if (zesDeviceGet(driver, ref deviceCount, IntPtr.Zero) != 0 || deviceCount == 0)
                        {
                            continue;
                        }

                        IntPtr deviceBuffer = Marshal.AllocHGlobal((int)deviceCount * IntPtr.Size);
                        try
                        {
                            if (zesDeviceGet(driver, ref deviceCount, deviceBuffer) != 0)
                            {
                                continue;
                            }

                            for (uint dev = 0; dev < deviceCount; dev++)
                            {
                                IntPtr device = Marshal.ReadIntPtr(deviceBuffer, (int)dev * IntPtr.Size);
                                if (device == IntPtr.Zero)
                                {
                                    continue;
                                }

                                uint freqCount = 0;
                                if (zesDeviceEnumFrequencyDomains(device, ref freqCount, IntPtr.Zero) != 0 ||
                                    freqCount == 0)
                                {
                                    continue;
                                }

                                IntPtr freqBuffer = Marshal.AllocHGlobal((int)freqCount * IntPtr.Size);
                                try
                                {
                                    if (zesDeviceEnumFrequencyDomains(device, ref freqCount, freqBuffer) != 0)
                                    {
                                        continue;
                                    }

                                    for (uint f = 0; f < freqCount; f++)
                                    {
                                        IntPtr freq = Marshal.ReadIntPtr(freqBuffer, (int)f * IntPtr.Size);
                                        if (freq == IntPtr.Zero)
                                        {
                                            continue;
                                        }

                                        var props = new ZesFreqProps();
                                        props.SType = 0x09; // ZES_STRUCTURE_TYPE_FREQ_PROPERTIES
                                        if (zesFrequencyGetProperties(freq, ref props) == 0 && props.Type == 0)
                                        {
                                            _gpuClockFreq = freq;
                                            return true;
                                        }
                                    }
                                }
                                finally
                                {
                                    Marshal.FreeHGlobal(freqBuffer);
                                }
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(deviceBuffer);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(driverBuffer);
                }
            }
            catch
            {
                // Level Zero is optional. Missing drivers or unsupported
                // adapters simply leave GCS unavailable.
            }

            return false;
        }

        public static bool TryGetUsedVram(out ulong used)
        {
            EnsureStatic();
            lock (Sync)
            {
                used = _usedVram;
                if (_totalVram == 0)
                {
                    return false;
                }

                double now = Now;
                if (now - _vramStamp >= 1.0)
                {
                    _vramStamp = now;
                    _vramUsageValid = ReadUsedVram(out _usedVram);
                    used = _usedVram;
                }

                return _vramUsageValid;
            }
        }

        private static bool ReadUsedVram(out ulong used)
        {
            used = 0;
            if (!_vramPdhTried)
            {
                _vramPdhTried = true;
                try
                {
                    _vramPdhAvailable = OpenVramQuery();
                }
                catch
                {
                    _vramPdhAvailable = false;
                }
            }

            if (!_vramPdhAvailable)
            {
                return false;
            }

            try
            {
                if (PdhCollectQueryData(_vramQuery) != 0)
                {
                    return false;
                }

                ulong dedicated;
                ulong shared;
                bool hasDedicated = ReadAdapterMemory(_vramDedicatedCounter, out dedicated);
                bool hasShared = ReadAdapterMemory(_vramSharedCounter, out shared);
                if (!hasDedicated && !hasShared)
                {
                    return false;
                }

                if (_integratedGpu)
                {
                    used = hasShared ? shared : dedicated;
                }
                else
                {
                    used = hasDedicated ? dedicated : shared;
                }

                if (_totalVram > 0 && used > _totalVram)
                {
                    used = _totalVram;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void EnsureStatic()
        {
            lock (Sync)
            {
                if (_staticLoaded)
                {
                    return;
                }
                _staticLoaded = true;

                _cpuName = ReadRegistryString(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                    "ProcessorNameString");
                if (string.IsNullOrEmpty(_cpuName))
                {
                    _cpuName = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
                }
                if (!string.IsNullOrEmpty(_cpuName))
                {
                    _cpuName = _cpuName.Trim();
                }

                MEMORYSTATUSEX status = new MEMORYSTATUSEX();
                status.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref status))
                {
                    _totalRam = status.ullTotalPhys;
                }

                LoadGpuInfo();
            }
        }

        private static void LoadGpuInfo()
        {
            IntPtr factory = IntPtr.Zero;
            try
            {
                Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                if (CreateDXGIFactory1(ref iid, out factory) != 0 || factory == IntPtr.Zero)
                {
                    return;
                }

                EnumAdapters1Fn enumAdapters = GetComDelegate<EnumAdapters1Fn>(factory, 12);
                GetDesc1Fn getDesc = null;
                if (enumAdapters == null)
                {
                    return;
                }

                bool found = false;
                ulong bestDedicated = 0;
                ulong bestShared = 0;
                string bestName = null;
                uint bestLuidHigh = 0;
                uint bestLuidLow = 0;

                IntPtr adapter;
                for (uint i = 0; enumAdapters(factory, i, out adapter) == 0 && adapter != IntPtr.Zero; i++)
                {
                    try
                    {
                        if (getDesc == null)
                        {
                            getDesc = GetComDelegate<GetDesc1Fn>(adapter, 10);
                        }
                        if (getDesc == null)
                        {
                            break;
                        }

                        DxgiAdapterDesc1 desc;
                        if (getDesc(adapter, out desc) != 0)
                        {
                            continue;
                        }

                        if ((desc.Flags & DxgiAdapterFlagSoftware) != 0)
                        {
                            continue;
                        }

                        ulong dedicated = desc.DedicatedVideoMemory.ToUInt64();
                        ulong shared = desc.SharedSystemMemory.ToUInt64();
                        if (!found || dedicated > bestDedicated ||
                            (dedicated == bestDedicated && shared > bestShared))
                        {
                            found = true;
                            bestDedicated = dedicated;
                            bestShared = shared;
                            bestName = CleanName(desc.Description);
                            ulong luid = unchecked((ulong)desc.AdapterLuid);
                            bestLuidHigh = (uint)(luid >> 32);
                            bestLuidLow = (uint)luid;
                        }
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }

                if (found)
                {
                    _gpuName = bestName;
                    _gpuLuidHigh = bestLuidHigh;
                    _gpuLuidLow = bestLuidLow;
                    _gpuLuidKnown = true;
                    _integratedGpu = bestDedicated < DedicatedVramThreshold;
                    _totalVram = _integratedGpu
                        ? (bestShared > 0 ? bestShared : bestDedicated)
                        : bestDedicated;
                }
            }
            catch
            {
                // ignored
            }
            finally
            {
                if (factory != IntPtr.Zero)
                {
                    Marshal.Release(factory);
                }
            }

            if (string.IsNullOrEmpty(_gpuName))
            {
                _gpuName = ReadGpuNameFromRegistry();
            }
        }

        private static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }
            return name.Trim().TrimEnd('\0');
        }

        private static string ReadGpuNameFromRegistry()
        {
            for (int i = 0; i < 4; i++)
            {
                string key = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\" +
                             i.ToString("0000");
                string name = ReadRegistryString(key, "DriverDesc");
                if (!string.IsNullOrEmpty(name) &&
                    name.IndexOf("Microsoft Basic", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return name.Trim();
                }
            }
            return null;
        }

        private static bool OpenGpuQuery()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _gpuQuery) != 0)
                {
                    return false;
                }

                if (!TryAddCounter(_gpuQuery, @"\GPU Engine(*)\Utilization Percentage", out _gpuCounter))
                {
                    PdhCloseQuery(_gpuQuery);
                    _gpuQuery = IntPtr.Zero;
                    return false;
                }

                PdhCollectQueryData(_gpuQuery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool OpenVramQuery()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _vramQuery) != 0)
                {
                    return false;
                }

                if (!TryAddCounter(_vramQuery, @"\GPU Adapter Memory(*)\Dedicated Usage", out _vramDedicatedCounter) ||
                    !TryAddCounter(_vramQuery, @"\GPU Adapter Memory(*)\Shared Usage", out _vramSharedCounter))
                {
                    PdhCloseQuery(_vramQuery);
                    _vramQuery = IntPtr.Zero;
                    return false;
                }

                PdhCollectQueryData(_vramQuery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryAddCounter(IntPtr query, string path, out IntPtr counter)
        {
            uint result = PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter);
            if (result != 0)
            {
                result = PdhAddCounter(query, path, IntPtr.Zero, out counter);
            }
            return result == 0;
        }

        private static bool ReadCounterArray(IntPtr counter, out IntPtr buffer, out int count)
        {
            buffer = IntPtr.Zero;
            count = 0;

            uint size = 0;
            uint itemCount = 0;
            uint result = PdhGetFormattedCounterArray(counter, PdhFmtDouble, ref size, out itemCount, IntPtr.Zero);
            if (result != PdhMoreData || size == 0 || itemCount == 0)
            {
                return false;
            }

            buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                result = PdhGetFormattedCounterArray(counter, PdhFmtDouble, ref size, out itemCount, buffer);
                if (result != 0)
                {
                    Marshal.FreeHGlobal(buffer);
                    buffer = IntPtr.Zero;
                    return false;
                }

                count = (int)itemCount;
                return true;
            }
            catch
            {
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                return false;
            }
        }

        private static bool ReadCounterItem(IntPtr buffer, int index, out string name, out double value)
        {
            int stride = Marshal.SizeOf(typeof(PdhFmtCounterValueItem));
            IntPtr itemPtr = new IntPtr(buffer.ToInt64() + (long)index * stride);
            PdhFmtCounterValueItem item = (PdhFmtCounterValueItem)Marshal.PtrToStructure(
                itemPtr, typeof(PdhFmtCounterValueItem));

            name = item.name == IntPtr.Zero ? null : Marshal.PtrToStringUni(item.name);
            value = item.value.doubleValue;
            uint status = item.value.CStatus;
            return status == PdhCstatusValidData || status == PdhCstatusNewData;
        }

        private static bool ReadAdapterMemory(IntPtr counter, out ulong bytes)
        {
            bytes = 0;
            IntPtr buffer;
            int count;
            if (!ReadCounterArray(counter, out buffer, out count))
            {
                return false;
            }

            try
            {
                string luidToken = _gpuLuidKnown ? LuidToken() : null;
                double matched = 0.0;
                double all = 0.0;
                bool hasMatched = false;
                bool hasAny = false;

                for (int i = 0; i < count; i++)
                {
                    string name;
                    double value;
                    if (!ReadCounterItem(buffer, i, out name, out value) || value < 0.0)
                    {
                        continue;
                    }

                    all += value;
                    hasAny = true;
                    if (!string.IsNullOrEmpty(luidToken) && !string.IsNullOrEmpty(name) &&
                        name.IndexOf(luidToken, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matched += value;
                        hasMatched = true;
                    }
                }

                if (!hasAny)
                {
                    return false;
                }

                double chosen = hasMatched ? matched : all;
                bytes = chosen > 0.0 ? (ulong)chosen : 0UL;
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static string LuidToken()
        {
            return "luid_0x" + _gpuLuidHigh.ToString("x8") + "_0x" + _gpuLuidLow.ToString("x8");
        }

        private static string EngineKey(string name)
        {
            int index = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            return index >= 0 ? name.Substring(index) : name;
        }

        private static T GetComDelegate<T>(IntPtr instance, int index) where T : class
        {
            if (instance == IntPtr.Zero)
            {
                return null;
            }
            IntPtr vtable = Marshal.ReadIntPtr(instance, 0);
            IntPtr method = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
            if (method == IntPtr.Zero)
            {
                return null;
            }
            return Marshal.GetDelegateForFunctionPointer(method, typeof(T)) as T;
        }

        private static string ReadRegistryString(string subKey, string valueName)
        {
            try
            {
                uint type;
                uint size = 0;
                int result = RegGetValue(
                    new IntPtr(HkeyLocalMachine), subKey, valueName, RrfRtAny, out type, null, ref size);
                if (result != 0 || size == 0)
                {
                    return null;
                }

                byte[] data = new byte[size];
                result = RegGetValue(
                    new IntPtr(HkeyLocalMachine), subKey, valueName, RrfRtAny, out type, data, ref size);
                if (result != 0)
                {
                    return null;
                }

                if (type != RegSz && type != RegExpandSz)
                {
                    return null;
                }

                string value = Encoding.Unicode.GetString(data);
                int nul = value.IndexOf('\0');
                if (nul >= 0)
                {
                    value = value.Substring(0, nul);
                }
                return value;
            }
            catch
            {
                return null;
            }
        }

        private static ulong ToUInt64(FILETIME time)
        {
            return ((ulong)time.dwHighDateTime << 32) | time.dwLowDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PdhFmtCounterValue
        {
            public uint CStatus;
            public double doubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PdhFmtCounterValueItem
        {
            public IntPtr name;
            public PdhFmtCounterValue value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZesFreqProps
        {
            public int SType;
            public IntPtr PNext;
            public int Type;
            public byte OnSubdevice;
            public uint SubdeviceId;
            public byte CanControl;
            public byte IsThrottleEventSupported;
            public double Min;
            public double Max;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZesFreqState
        {
            public int SType;
            public IntPtr PNext;
            public double CurrentVoltage;
            public double Request;
            public double Tdp;
            public double Efficient;
            public double Actual;
            public uint ThrottleReasons;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ZesTempProps
        {
            public int SType;
            public IntPtr PNext;
            public int Type;
            public byte OnSubdevice;
            public uint SubdeviceId;
            public double MaxTemperature;
            public byte IsCriticalTempSupported;
            public byte IsThreshold1Supported;
            public byte IsThreshold2Supported;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DxgiAdapterDesc1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int EnumAdapters1Fn(IntPtr self, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int GetDesc1Fn(IntPtr self, out DxgiAdapterDesc1 desc);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr AdlMallocCallback(int size);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AdlMainControlCreate(
            AdlMallocCallback callback, int enumConnectedAdapters, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int AdlOverdrive6TemperatureGet(IntPtr context, int adapterIndex, out int millidegrees);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegGetValue(
            IntPtr hkey, string subKey, string value, uint flags, out uint type, byte[] data, ref uint dataSize);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
        private static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
        private static extern uint PdhAddEnglishCounter(
            IntPtr query, string path, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddCounterW")]
        private static extern uint PdhAddCounter(
            IntPtr query, string path, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
        private static extern uint PdhGetFormattedCounterArray(
            IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr itemBuffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhGetFormattedCounterValue(
            IntPtr counter, uint format, out uint type, out PdhFmtCounterValue value);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("ze_loader.dll")]
        private static extern int zesInit(uint flags);

        [DllImport("ze_loader.dll")]
        private static extern int zesDriverGet(ref uint count, IntPtr drivers);

        [DllImport("ze_loader.dll")]
        private static extern int zesDeviceGet(IntPtr driver, ref uint count, IntPtr devices);

        [DllImport("ze_loader.dll")]
        private static extern int zesDeviceEnumFrequencyDomains(IntPtr device, ref uint count, IntPtr frequencies);

        [DllImport("ze_loader.dll")]
        private static extern int zesFrequencyGetProperties(IntPtr frequency, ref ZesFreqProps properties);

        [DllImport("ze_loader.dll")]
        private static extern int zesFrequencyGetState(IntPtr frequency, ref ZesFreqState state);

        [DllImport("ze_loader.dll")]
        private static extern int zesDeviceEnumTemperatureSensors(IntPtr device, ref uint count, IntPtr temperatures);

        [DllImport("ze_loader.dll")]
        private static extern int zesTemperatureGetProperties(IntPtr temperature, ref ZesTempProps properties);

        [DllImport("ze_loader.dll")]
        private static extern int zesTemperatureGetState(IntPtr temperature, out double celsius);

        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCount_v2")]
        private static extern int nvmlDeviceGetCount_v2(out uint count);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint celsius);

        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClock")]
        private static extern int nvmlDeviceGetClock(IntPtr device, int clockType, int clockId, out uint clockMHz);

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid iid, out IntPtr factory);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string procName);
    }
}
