// Turns the device's own volume all the way up for a "max volume" jump scare, and puts it back after.
// Android: the media stream volume, through AudioManager (apps may set it without a permission; it
// can't override Do Not Disturb or silent mode). Windows: the default output's master volume and mute,
// through Core Audio (IAudioEndpointVolume). Anywhere else (Mac, iPhone, the web) it does nothing, and
// the scare plays at full game level only.
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CrookedCop.Audio
{
    public static class DeviceVolume
    {
        // What to restore: the level as the platform measures it, and whether it was muted.
        public struct Saved
        {
            public bool Valid;
            public float Level;
            public bool Muted;
        }

        // Turns the volume to full and returns how it was, or an invalid Saved where that isn't possible.
        public static Saved Raise()
        {
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using (var am = AudioManager())
                {
                    const int music = 3; // AudioManager.STREAM_MUSIC
                    var was = am.Call<int>("getStreamVolume", music);
                    am.Call("setStreamVolume", music, am.Call<int>("getStreamMaxVolume", music), 0);
                    return new Saved { Valid = true, Level = was };
                }
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                var ep = WindowsEndpoint();
                if (ep == null) return default;
                ep.GetMasterVolumeLevelScalar(out var level);
                ep.GetMute(out var muted);
                var none = Guid.Empty;
                ep.SetMute(false, ref none);
                ep.SetMasterVolumeLevelScalar(1f, ref none);
                Marshal.ReleaseComObject(ep);
                return new Saved { Valid = true, Level = level, Muted = muted };
#else
                return default;
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("Couldn't raise the device volume: " + e.Message);
                return default;
            }
        }

        public static void Restore(Saved saved)
        {
            if (!saved.Valid) return;
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using (var am = AudioManager()) am.Call("setStreamVolume", 3, (int)saved.Level, 0);
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                var ep = WindowsEndpoint();
                if (ep == null) return;
                var none = Guid.Empty;
                ep.SetMasterVolumeLevelScalar(saved.Level, ref none);
                ep.SetMute(saved.Muted, ref none);
                Marshal.ReleaseComObject(ep);
#endif
            }
            catch (Exception e)
            {
                Debug.LogWarning("Couldn't restore the device volume: " + e.Message);
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject AudioManager()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                return activity.Call<AndroidJavaObject>("getSystemService", "audio");
        }
#endif

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        // ---------- Windows Core Audio ----------

        static IAudioEndpointVolume WindowsEndpoint()
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            try
            {
                if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device) != 0 || device == null) return null;
                try
                {
                    var iid = typeof(IAudioEndpointVolume).GUID;
                    if (device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var o) != 0) return null;
                    return (IAudioEndpointVolume)o;
                }
                finally { Marshal.ReleaseComObject(device); }
            }
            finally { Marshal.ReleaseComObject(enumerator); }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object anInterface);
        }

        // Methods in vtable order, up to the ones used here.
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
            [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
            [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
#endif
    }
}
