using System;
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

        [Guid("657804FA-D6AD-4496-8A60-352752D5004E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolumeCallback
        {
            [PreserveSig]
            int OnNotify(IntPtr pNotify);
        }

        [Guid("5BC64843-8047-4650-AC21-03413213CE57"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback pNotify);
            [PreserveSig] int GetChannelCount(out uint pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
            [PreserveSig] int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
            [PreserveSig] int VolumeStepUp(ref Guid pguidEventContext);
            [PreserveSig] int VolumeStepDown(ref Guid pguidEventContext);
            [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
            [PreserveSig] int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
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

        private IAudioEndpointVolume? _endpointVolume;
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
                if (hr != 0 || device == null) return;

                Guid iid = typeof(IAudioEndpointVolume).GUID;
                hr = device.Activate(ref iid, 1 /* CLSCTX_INPROC_SERVER */, IntPtr.Zero, out var iface);
                if (hr != 0 || iface == null) return;

                _endpointVolume = iface as IAudioEndpointVolume;
                if (_endpointVolume != null)
                {
                    _callback = new AudioVolumeCallback(this);
                    _endpointVolume.RegisterControlChangeNotify(_callback);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioEndpointService] Init error: {ex.Message}");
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
        }
    }
}