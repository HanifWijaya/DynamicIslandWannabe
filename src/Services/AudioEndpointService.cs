using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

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

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr audioSessionGuid, uint streamFlags, out IntPtr sessionControl);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr audioSessionGuid, uint streamFlags, out IntPtr audioVolume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
            [PreserveSig] int RegisterSessionNotification(IntPtr sessionNotification);
            [PreserveSig] int UnregisterSessionNotification(IntPtr sessionNotification);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int sessionCount);
            [PreserveSig] int GetSession(int sessionIndex, out IAudioSessionControl session);
        }

        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, [In] ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, [In] ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam([In] ref Guid @override, [In] ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);
        }

        [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2 : IAudioSessionControl
        {
            [PreserveSig] new int GetState(out int pRetVal);
            [PreserveSig] new int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] new int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, [In] ref Guid eventContext);
            [PreserveSig] new int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] new int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, [In] ref Guid eventContext);
            [PreserveSig] new int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] new int SetGroupingParam([In] ref Guid @override, [In] ref Guid eventContext);
            [PreserveSig] new int RegisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig] new int UnregisterAudioSessionNotification(IntPtr newNotifications);

            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetProcessId(out uint pRetVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float fLevel, [In] ref Guid eventContext);
            [PreserveSig] int GetMasterVolume(out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, [In] ref Guid eventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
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
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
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
                        int percent = (int)Math.Round(data.fMasterVolume * 100f);
                        percent = Math.Clamp(percent, 0, 100);
                        _parent.OnVolumeChanged(percent, data.bMuted);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] Callback error: {ex.Message}");
                }
                return 0;
            }
        }

        private IMMDevice? _device;
        private IAudioEndpointVolume? _endpointVolume;
        private IAudioSessionManager2? _sessionManager;
        private AudioVolumeCallback? _callback;
        private bool _disposed;
        private int _fallbackVolume = 50;
        private bool _fallbackMuted;

        public event EventHandler<VolumeChangedEventArgs>? VolumeChanged;

        public AudioEndpointService()
        {
            InitializeAudio();
        }

        private void InitializeAudio()
        {
            try
            {
                var enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
                if (enumerator == null) return;

                int hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device);
                if ((hr != 0 || device == null))
                {
                    hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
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

                        // Initialize volume state from real device immediately
                        _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
                        _endpointVolume.GetMute(out bool isMuted);
                        _fallbackVolume = Math.Clamp((int)Math.Round(scalar * 100f), 0, 100);
                        _fallbackMuted = isMuted;
                    }
                }

                Guid iidSessionManager2 = typeof(IAudioSessionManager2).GUID;
                hr = device.Activate(ref iidSessionManager2, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var mgrObj);
                if (hr == 0 && mgrObj != null)
                {
                    _sessionManager = mgrObj as IAudioSessionManager2;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] Init error: {ex.Message}");
            }
        }

        private IAudioSessionManager2? GetSessionManager()
        {
            if (_sessionManager != null) return _sessionManager;

            try
            {
                if (_device != null)
                {
                    Guid iidSessionManager2 = typeof(IAudioSessionManager2).GUID;
                    int hr = _device.Activate(ref iidSessionManager2, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var mgrObj);
                    if (hr == 0 && mgrObj != null)
                    {
                        _sessionManager = mgrObj as IAudioSessionManager2;
                        return _sessionManager;
                    }
                }

                var enumerator = new MMDeviceEnumeratorComObject() as IMMDeviceEnumerator;
                if (enumerator == null) return null;

                int hrDev = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device);
                if (hrDev != 0 || device == null)
                {
                    hrDev = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole, out device);
                }
                if (hrDev != 0 || device == null) return null;
                _device = device;

                Guid iid = typeof(IAudioSessionManager2).GUID;
                int hrAct = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var iface);
                if (hrAct == 0 && iface != null)
                {
                    _sessionManager = iface as IAudioSessionManager2;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] GetSessionManager error: {ex.Message}");
            }

            return _sessionManager;
        }

        private static List<string> BuildMatchKeywords(string? sourceApp, string? appDisplayName)
        {
            var list = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(sourceApp))
            {
                list.Add(sourceApp.Trim());
                try
                {
                    string fname = Path.GetFileNameWithoutExtension(sourceApp);
                    if (!string.IsNullOrWhiteSpace(fname)) list.Add(fname.Trim());
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(appDisplayName))
            {
                list.Add(appDisplayName.Trim());
            }

            string combined = ((sourceApp ?? "") + " " + (appDisplayName ?? "")).ToLowerInvariant();
            if (combined.Contains("spotify"))
            {
                list.Add("spotify");
            }
            if (combined.Contains("chrome"))
            {
                list.Add("chrome");
            }
            if (combined.Contains("edge"))
            {
                list.Add("msedge");
                list.Add("edge");
            }
            if (combined.Contains("firefox"))
            {
                list.Add("firefox");
            }
            if (combined.Contains("apple") || combined.Contains("music"))
            {
                list.Add("applemusic");
                list.Add("apple");
            }
            if (combined.Contains("vlc"))
            {
                list.Add("vlc");
            }
            if (combined.Contains("media player") || combined.Contains("groove") || combined.Contains("zune"))
            {
                list.Add("music.ui");
                list.Add("microsoft.media.player");
            }

            return new List<string>(list);
        }

        private static bool IsSessionMatch(string procName, string sessionId, string displayName, List<string> keywords)
        {
            string pLower = procName.ToLowerInvariant();
            string sLower = sessionId.ToLowerInvariant();
            string dLower = displayName.ToLowerInvariant();

            foreach (var kw in keywords)
            {
                if (string.IsNullOrWhiteSpace(kw)) continue;
                string k = kw.ToLowerInvariant();

                // 1. Process name match
                if (!string.IsNullOrEmpty(pLower) && (pLower.Contains(k) || k.Contains(pLower)))
                {
                    return true;
                }

                // 2. Session identifier match
                if (!string.IsNullOrEmpty(sLower) && sLower.Contains(k))
                {
                    return true;
                }

                // 3. Display name match
                if (!string.IsNullOrEmpty(dLower) && (dLower.Contains(k) || k.Contains(dLower)))
                {
                    return true;
                }
            }

            return false;
        }

        private List<ISimpleAudioVolume> FindAppAudioSessions(string? sourceApp, string? appDisplayName)
        {
            var result = new List<ISimpleAudioVolume>();
            if (string.IsNullOrWhiteSpace(sourceApp) && string.IsNullOrWhiteSpace(appDisplayName))
            {
                return result;
            }

            try
            {
                var mgr = GetSessionManager();
                if (mgr == null) return result;

                int hrEnum = mgr.GetSessionEnumerator(out var sessionEnum);
                if (hrEnum != 0 || sessionEnum == null) return result;

                try
                {
                    sessionEnum.GetCount(out int count);
                    var keywords = BuildMatchKeywords(sourceApp, appDisplayName);

                    for (int i = 0; i < count; i++)
                    {
                        sessionEnum.GetSession(i, out var ctrl);
                        if (ctrl == null) continue;

                        var ctrl2 = ctrl as IAudioSessionControl2;
                        var simpleVol = ctrl as ISimpleAudioVolume;
                        if (simpleVol == null) continue;

                        uint pid = 0;
                        string procName = string.Empty;
                        if (ctrl2 != null)
                        {
                            ctrl2.GetProcessId(out pid);
                            if (pid > 0)
                            {
                                try
                                {
                                    using var proc = Process.GetProcessById((int)pid);
                                    procName = proc.ProcessName;
                                }
                                catch { }
                            }
                        }

                        string sessionId = string.Empty;
                        if (ctrl2 != null)
                        {
                            try { ctrl2.GetSessionIdentifier(out sessionId); } catch { }
                        }

                        string displayName = string.Empty;
                        try { ctrl.GetDisplayName(out displayName); } catch { }

                        if (IsSessionMatch(procName, sessionId, displayName, keywords))
                        {
                            result.Add(simpleVol);
                        }
                    }
                }
                finally
                {
                    try { Marshal.ReleaseComObject(sessionEnum); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] FindAppAudioSessions error: {ex.Message}");
            }

            return result;
        }

        public (int volume, bool isMuted) GetAppVolume(string? sourceApp, string? appDisplayName)
        {
            try
            {
                var sessions = FindAppAudioSessions(sourceApp, appDisplayName);
                if (sessions.Count > 0)
                {
                    foreach (var session in sessions)
                    {
                        int hrV = session.GetMasterVolume(out float level);
                        int hrM = session.GetMute(out bool isMuted);
                        if (hrV == 0 && hrM == 0)
                        {
                            int pct = Math.Clamp((int)Math.Round(level * 100f), 0, 100);
                            return (pct, isMuted);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] GetAppVolume error: {ex.Message}");
            }

            return GetCurrentVolume();
        }

        public void SetAppVolume(string? sourceApp, string? appDisplayName, int percent)
        {
            percent = Math.Clamp(percent, 0, 100);
            try
            {
                var sessions = FindAppAudioSessions(sourceApp, appDisplayName);
                if (sessions.Count > 0)
                {
                    float scalar = percent / 100f;
                    Guid empty = Guid.Empty;
                    foreach (var session in sessions)
                    {
                        session.SetMasterVolume(scalar, ref empty);
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] SetAppVolume error: {ex.Message}");
            }

            SetVolume(percent);
        }

        public void ToggleAppMute(string? sourceApp, string? appDisplayName)
        {
            try
            {
                var sessions = FindAppAudioSessions(sourceApp, appDisplayName);
                if (sessions.Count > 0)
                {
                    sessions[0].GetMute(out bool currentMute);
                    bool targetMute = !currentMute;
                    Guid empty = Guid.Empty;
                    foreach (var session in sessions)
                    {
                        session.SetMute(targetMute, ref empty);
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] ToggleAppMute error: {ex.Message}");
            }

            ToggleMute();
        }

        public void SetAppMute(string? sourceApp, string? appDisplayName, bool mute)
        {
            try
            {
                var sessions = FindAppAudioSessions(sourceApp, appDisplayName);
                if (sessions.Count > 0)
                {
                    Guid empty = Guid.Empty;
                    foreach (var session in sessions)
                    {
                        session.SetMute(mute, ref empty);
                    }
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] SetAppMute error: {ex.Message}");
            }

            SetMute(mute);
        }

        private void OnVolumeChanged(int volumePercent, bool isMuted)
        {
            _fallbackVolume = volumePercent;
            _fallbackMuted = isMuted;
            VolumeChanged?.Invoke(this, new VolumeChangedEventArgs(volumePercent, isMuted));
        }

        public (int volume, bool isMuted) GetCurrentVolume()
        {
            try
            {
                if (_endpointVolume != null)
                {
                    _endpointVolume.GetMasterVolumeLevelScalar(out float scalar);
                    _endpointVolume.GetMute(out bool isMuted);
                    int percent = (int)Math.Round(scalar * 100f);
                    _fallbackVolume = Math.Clamp(percent, 0, 100);
                    _fallbackMuted = isMuted;
                    return (_fallbackVolume, _fallbackMuted);
                }
            }
            catch { }
            return (_fallbackVolume, _fallbackMuted);
        }

        public void StepUp()
        {
            try
            {
                if (_endpointVolume != null)
                {
                    Guid empty = Guid.Empty;
                    _endpointVolume.VolumeStepUp(ref empty);
                    return;
                }
            }
            catch { }
            SetVolume(Math.Min(100, _fallbackVolume + 2));
        }

        public void StepDown()
        {
            try
            {
                if (_endpointVolume != null)
                {
                    Guid empty = Guid.Empty;
                    _endpointVolume.VolumeStepDown(ref empty);
                    return;
                }
            }
            catch { }
            SetVolume(Math.Max(0, _fallbackVolume - 2));
        }

        public void SetVolume(int percent)
        {
            percent = Math.Clamp(percent, 0, 100);
            _fallbackVolume = percent;
            try
            {
                if (_endpointVolume != null)
                {
                    float scalar = percent / 100f;
                    Guid empty = Guid.Empty;
                    _endpointVolume.SetMasterVolumeLevelScalar(scalar, ref empty);
                    return;
                }
            }
            catch { }
            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        public void ToggleMute()
        {
            _fallbackMuted = !_fallbackMuted;
            try
            {
                if (_endpointVolume != null)
                {
                    _endpointVolume.GetMute(out bool isMuted);
                    Guid empty = Guid.Empty;
                    _endpointVolume.SetMute(!isMuted, ref empty);
                    _fallbackMuted = !isMuted;
                    return;
                }
            }
            catch { }
            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        public void SetMute(bool mute)
        {
            _fallbackMuted = mute;
            try
            {
                if (_endpointVolume != null)
                {
                    Guid empty = Guid.Empty;
                    _endpointVolume.SetMute(mute, ref empty);
                    return;
                }
            }
            catch { }
            OnVolumeChanged(_fallbackVolume, _fallbackMuted);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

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
            _sessionManager = null;
            _device = null;
        }
    }
}
