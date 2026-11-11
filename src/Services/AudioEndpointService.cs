using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DynamicIsland.Services
{
    public class VolumeChangedEventArgs : EventArgs
    {
        public int VolumePercent { get; }
        public bool IsMuted { get; }

        public VolumeChangedEventArgs(int volumePercent, bool isMuted)
        {
            VolumePercent = volumePercent;
            IsMuted = isMuted;
        }
    }

    public class AudioEndpointService : IDisposable
    {
        // Unique GUID identifying volume/mute changes made by this application
        // to prevent echo feedback and slider jitter in CoreAudio callbacks.
        public static readonly Guid AppVolumeContextGuid = new Guid("4A7326B8-284C-4DF0-97F1-6DF3C5FDE199");

        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        [Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolumeCallback
        {
            [PreserveSig]
            int OnNotify(IntPtr pNotify);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int GetChannelCount(out uint pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, [In] ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, [In] ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, [In] ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, [In] ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, [In] ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
            [PreserveSig] int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
            [PreserveSig] int VolumeStepUp([In] ref Guid pguidEventContext);
            [PreserveSig] int VolumeStepDown([In] ref Guid pguidEventContext);
            [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
            [PreserveSig] int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
        }

        [Guid("7991EEC9-7E89-4D85-8390-6C7026860287"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, uint dwNewState);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
            [PreserveSig] int OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string pwstrDefaultDeviceId);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PROPERTYKEY key);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig] int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig] int GetState(out uint pdwState);
        }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient pClient);
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [StructLayout(LayoutKind.Sequential)]
        private struct AUDIO_VOLUME_NOTIFICATION_DATA
        {
            public Guid guidEventContext;
            [MarshalAs(UnmanagedType.Bool)]
            public bool bMuted;
            public float fMasterVolume;
            public uint nChannels;
            public float afChannelVolumes;
        }

        private class AudioVolumeCallback : IAudioEndpointVolumeCallback
        {
            private readonly AudioEndpointService _parent;

            public AudioVolumeCallback(AudioEndpointService parent)
            {
                _parent = parent;
            }

            public int OnNotify(IntPtr pNotify)
            {
                try
                {
                    if (pNotify != IntPtr.Zero)
                    {
                        var data = Marshal.PtrToStructure<AUDIO_VOLUME_NOTIFICATION_DATA>(pNotify);
                        // Filter out self-generated notifications: completely prevents echo and slider feedback jitter
                        if (data.guidEventContext == AppVolumeContextGuid)
                        {
                            return 0;
                        }

                        int percent = (int)Math.Round(data.fMasterVolume * 100f);
                        percent = Math.Clamp(percent, 0, 100);
                        _parent.OnVolumeChanged(percent, data.bMuted);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AudioEndpointService] Callback error: {ex.Message}");
                }
                return 0;
            }
        }

        private class AudioEndpointNotificationClient : IMMNotificationClient
        {
            private readonly AudioEndpointService _parent;

            public AudioEndpointNotificationClient(AudioEndpointService parent)
            {
                _parent = parent;
            }

            public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string pwstrDefaultDeviceId)
            {
                if (flow == EDataFlow.eRender && (role == ERole.eMultimedia || role == ERole.eConsole))
                {
                    _parent.OnDeviceChanged();
                }
                return 0;
            }

            public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState)
            {
                _parent.OnDeviceChanged();
                return 0;
            }

            public int OnDeviceAdded(string pwstrDeviceId) => 0;

            public int OnDeviceRemoved(string pwstrDeviceId)
            {
                _parent.OnDeviceChanged();
                return 0;
            }

            public int OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key) => 0;
        }

        private readonly object _lock = new();
        private IMMDeviceEnumerator? _enumerator;
        private IMMNotificationClient? _notificationClient;
        private IMMDevice? _device;
        private IAudioEndpointVolume? _endpointVolume;
        private AudioVolumeCallback? _callback;
        private bool _disposed;
        private int _fallbackVolume = 50;
        private bool _fallbackMuted;

        public event EventHandler<VolumeChangedEventArgs>? VolumeChanged;

        public AudioEndpointService()
        {
            lock (_lock)
            {
                try
                {
                    _enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
                    if (_enumerator != null)
                    {
                        _notificationClient = new AudioEndpointNotificationClient(this);
                        _enumerator.RegisterEndpointNotificationCallback(_notificationClient);
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[AudioEndpointService] Enumerator init error: {ex.Message}");
                }

                ReinitializeAudio_NoLock();
            }
        }

        private void OnDeviceChanged()
        {
            lock (_lock)
            {
                ReinitializeAudio_NoLock();
            }
        }

        private void ReinitializeAudio_NoLock()
        {
            try
            {
                if (_endpointVolume != null && _callback != null)
                {
                    try { _endpointVolume.UnregisterControlChangeNotify(_callback); } catch { }
                }
            }
            catch { }

            _endpointVolume = null;
            _callback = null;
            _device = null;

            try
            {
                if (_enumerator == null)
                {
                    _enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
                    if (_enumerator != null && _notificationClient != null)
                    {
                        try { _enumerator.RegisterEndpointNotificationCallback(_notificationClient); } catch { }
                    }
                }

                if (_enumerator == null) return;

                int hr = _enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device);
                if (hr != 0 || device == null)
                {
                    hr = _enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
                }
                if (hr != 0 || device == null) return;
                _device = device;

                Guid iidEndpoint = typeof(IAudioEndpointVolume).GUID;
                hr = device.Activate(ref iidEndpoint, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var iface);
                if (hr == 0 && iface != null)
                {
                    _endpointVolume = iface as IAudioEndpointVolume;
                    if (_endpointVolume != null)
                    {
                        _callback = new AudioVolumeCallback(this);
                        _endpointVolume.RegisterControlChangeNotify(_callback);

                        _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
                        _endpointVolume.GetMute(out bool isMuted);
                        int percent = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);
                        _fallbackVolume = percent;
                        _fallbackMuted = isMuted;

                        OnVolumeChanged(percent, isMuted);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[AudioEndpointService] ReinitializeAudio error: {ex.Message}");
            }
        }

        private void OnVolumeChanged(int volumePercent, bool isMuted)
        {
            _fallbackVolume = volumePercent;
            _fallbackMuted = isMuted;
            VolumeChanged?.Invoke(this, new VolumeChangedEventArgs(volumePercent, isMuted));
        }

        public (int volume, bool isMuted) GetCurrentVolume()
        {
            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        int hrV = _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
                        int hrM = _endpointVolume.GetMute(out bool isMuted);
                        if (hrV == 0 && hrM == 0)
                        {
                            int percent = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);
                            _fallbackVolume = percent;
                            _fallbackMuted = isMuted;
                            return (_fallbackVolume, _fallbackMuted);
                        }

                        // Stale/invalidated endpoint, retry once
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            hrV = _endpointVolume.GetMasterVolumeLevelScalar(out scalar);
                            hrM = _endpointVolume.GetMute(out isMuted);
                            if (hrV == 0 && hrM == 0)
                            {
                                int percent = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);
                                _fallbackVolume = percent;
                                _fallbackMuted = isMuted;
                                return (_fallbackVolume, _fallbackMuted);
                            }
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
                            _endpointVolume.GetMute(out bool isMuted);
                            int percent = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);
                            _fallbackVolume = percent;
                            _fallbackMuted = isMuted;
                            return (_fallbackVolume, _fallbackMuted);
                        }
                    }
                    catch { }
                }
            }

            return (_fallbackVolume, _fallbackMuted);
        }

        private int _pendingHardwareVolume = -1;
        private bool _isVolumeDispatching;
        private readonly object _volumeDispatchLock = new();

        public void SetVolume(int percent)
        {
            percent = Math.Clamp(percent, 0, 100);
            _fallbackVolume = percent;

            lock (_volumeDispatchLock)
            {
                _pendingHardwareVolume = percent;
                if (!_isVolumeDispatching)
                {
                    _isVolumeDispatching = true;
                    Task.Run(CommitHardwareVolumeLoop);
                }
            }

            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        private void CommitHardwareVolumeLoop()
        {
            while (true)
            {
                int target;
                lock (_volumeDispatchLock)
                {
                    target = _pendingHardwareVolume;
                    _pendingHardwareVolume = -1;
                    if (target < 0)
                    {
                        _isVolumeDispatching = false;
                        return;
                    }
                }

                ApplyMasterVolumeScalar(target);
            }
        }

        private void ApplyMasterVolumeScalar(int percent)
        {
            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        float scalar = percent / 100f;
                        Guid ctx = AppVolumeContextGuid;
                        int hr = _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref ctx);
                        if (hr == 0) return;

                        // Endpoint was likely invalidated (device changed/sleep), reconnect once
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            hr = _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref ctx);
                            if (hr == 0) return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            float scalar = percent / 100f;
                            Guid ctx = AppVolumeContextGuid;
                            _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref ctx);
                            return;
                        }
                    }
                    catch { }
                }
            }
        }

        public void ToggleMute()
        {
            _fallbackMuted = !_fallbackMuted;

            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        int hrM = _endpointVolume.GetMute(out bool isMuted);
                        if (hrM == 0)
                        {
                            Guid ctx = AppVolumeContextGuid;
                            int hrS = _endpointVolume.SetMute(!isMuted, ref ctx);
                            if (hrS == 0)
                            {
                                _fallbackMuted = !isMuted;
                                return;
                            }
                        }

                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.GetMute(out isMuted);
                            Guid ctx = AppVolumeContextGuid;
                            _endpointVolume.SetMute(!isMuted, ref ctx);
                            _fallbackMuted = !isMuted;
                            return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.GetMute(out bool isMuted);
                            Guid ctx = AppVolumeContextGuid;
                            _endpointVolume.SetMute(!isMuted, ref ctx);
                            _fallbackMuted = !isMuted;
                            return;
                        }
                    }
                    catch { }
                }
            }

            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        public void SetMute(bool mute)
        {
            _fallbackMuted = mute;

            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        Guid empty = Guid.Empty;
                        int hrS = _endpointVolume.SetMute(mute, ref empty);
                        if (hrS == 0) return;

                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.SetMute(mute, ref empty);
                            return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            Guid empty = Guid.Empty;
                            _endpointVolume.SetMute(mute, ref empty);
                            return;
                        }
                    }
                    catch { }
                }
            }

            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        public void StepUp()
        {
            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        Guid empty = Guid.Empty;
                        int hr = _endpointVolume.VolumeStepUp(ref empty);
                        if (hr == 0) return;

                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.VolumeStepUp(ref empty);
                            return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            Guid empty = Guid.Empty;
                            _endpointVolume.VolumeStepUp(ref empty);
                            return;
                        }
                    }
                    catch { }
                }
            }

            SetVolume(Math.Min(100, _fallbackVolume + 2));
        }

        public void StepDown()
        {
            lock (_lock)
            {
                try
                {
                    if (_endpointVolume == null)
                    {
                        ReinitializeAudio_NoLock();
                    }

                    if (_endpointVolume != null)
                    {
                        Guid empty = Guid.Empty;
                        int hr = _endpointVolume.VolumeStepDown(ref empty);
                        if (hr == 0) return;

                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            _endpointVolume.VolumeStepDown(ref empty);
                            return;
                        }
                    }
                }
                catch
                {
                    try
                    {
                        ReinitializeAudio_NoLock();
                        if (_endpointVolume != null)
                        {
                            Guid empty = Guid.Empty;
                            _endpointVolume.VolumeStepDown(ref empty);
                            return;
                        }
                    }
                    catch { }
                }
            }

            SetVolume(Math.Max(0, _fallbackVolume - 2));
        }

        // Backward compatibility wrappers delegating cleanly to system master volume
        public (int volume, bool isMuted) GetAppVolume(string? sourceApp, string? appDisplayName) => GetCurrentVolume();
        public void SetAppVolume(string? sourceApp, string? appDisplayName, int percent) => SetVolume(percent);
        public void ToggleAppMute(string? sourceApp, string? appDisplayName) => ToggleMute();
        public void SetAppMute(string? sourceApp, string? appDisplayName, bool mute) => SetMute(mute);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            lock (_lock)
            {
                try
                {
                    if (_enumerator != null && _notificationClient != null)
                    {
                        _enumerator.UnregisterEndpointNotificationCallback(_notificationClient);
                    }
                }
                catch { }

                try
                {
                    if (_endpointVolume != null && _callback != null)
                    {
                        _endpointVolume.UnregisterControlChangeNotify(_callback);
                    }
                }
                catch { }

                _endpointVolume = null;
                _callback = null;
                _notificationClient = null;
                _device = null;
                _enumerator = null;
            }
        }
    }
}
