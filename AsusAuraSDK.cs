using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MSI_ASUS_RGB_Bridge
{
    public enum AuraDeviceType { GRAPHICS_CARD = 0x20000 }

    internal sealed class RainbowPlayer
    {
        private readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        private int settings;
        private long nextRead;
        private int frames;
        public bool Active { get { return settings != 0; } }
        public int Delay { get; private set; }

        public bool Tick(MsiMysticLight msi, AsusAuraCOMController aura, bool all, out int color)
        {
            color = -1;
            if (!Active || clock.ElapsedMilliseconds >= nextRead)
            {
                color = msi.Read();
                if (settings != msi.RainbowMode)
                {
                    settings = msi.RainbowMode;
                    frames = 0;
                    if (!Active)
                    {
                        aura.ResetAnimation();
                        Console.WriteLine("Rainbow stopped. Following the saved color.");
                        return false;
                    }
                    clock.Restart();
                    Console.WriteLine("MSI Rainbow | speed {0}/3 | brightness {1}/5",settings/10,settings%10);
                }
                nextRead = clock.ElapsedMilliseconds + 400;
            }
            if (!Active) return false;
            long start = clock.ElapsedMilliseconds;
            if (!aura.Rainbow(all,clock.Elapsed.TotalSeconds,settings/10,settings%10))
            {
                Delay = 1500;
                return true;
            }
            if (++frames == 1) { clock.Restart(); nextRead=400; }
            if (frames == 90) Console.WriteLine("Rainbow running. 90 frames applied.");
            Delay = Math.Max(1,33-(int)(clock.ElapsedMilliseconds-start));
            return true;
        }
    }

    public class AsusAuraCOMController : IDisposable
    {
        private const string AuraClsid = "05921124-5057-483E-A037-E9497B523590";

        private const uint GraphicsCard = (uint)AuraDeviceType.GRAPHICS_CARD;
        // Verified using the installed SDK's Red, Green and Blue properties.
        private static int SwapRedBlue(int rgb)
        {
            return ((rgb & 255) << 16) | (rgb & 0xff00) | ((rgb >> 16) & 255);
        }

        private readonly dynamic _sdk;
        private bool _controlTaken;

        public AsusAuraCOMController()
        {
            try
            {
                _sdk = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(AuraClsid)));
            }
            catch (Exception ex)
            {
                Log("ASUS: Aura SDK not available (" + ex.Message + ")");
            }
        }

        public bool IsConnected { get { return _sdk != null; } }

        private List<object> Devices(bool all = false)
        {
            var devices = new List<object>();
            try
            {
                foreach (object device in (System.Collections.IEnumerable)_sdk.Enumerate(all ? 0u : GraphicsCard))
                    if (all || (uint)((dynamic)device).Type == GraphicsCard) devices.Add(device);
            }
            catch (Exception ex)
            {
                Log("ASUS: device enumeration failed (" + ex.Message + ")");
            }
            return devices;
        }

        // Brightest GPU zone, or -1.
        public int Read()
        {
            if (_sdk == null) return -1;
            try
            {
                // Lights on one device can hold different colours (per-zone effects), so report
                // the brightest one - the board should not go dark because one zone is off.
                foreach (object device in Devices())
                {
                    int brightest = -1, brightness = -1;
                    foreach (object light in (System.Collections.IEnumerable)((dynamic)device).Lights)
                    {
                        int colour = SwapRedBlue((int)(uint)((dynamic)light).Color);
                        int sum = ((colour >> 16) & 0xFF) + ((colour >> 8) & 0xFF) + (colour & 0xFF);
                        if (sum > brightness)
                        {
                            brightness = sum;
                            brightest = colour;
                        }
                    }
                    if (brightest >= 0) return brightest;
                }
            }
            catch (Exception ex)
            {
                Log("ASUS: read failed (" + ex.Message + ")");
            }
            return -1;
        }

        private sealed class Strip
        {
            public object Device;
            public readonly List<object> Lights = new List<object>();
        }

        private List<Strip> strips;
        private bool allTargets;

        public void ResetAnimation() { strips = null; }

        private void TakeControl()
        {
            if (_controlTaken) return;
            _sdk.SwitchMode();
            _controlTaken = true;
        }

        // Keep COM device and light references for the animation. Discovery can take 30+ seconds.
        public bool Rainbow(bool all, double seconds, int speed, int brightness)
        {
            if (_sdk == null) return false;
            try
            {
                TakeControl();
                if (strips == null || allTargets != all)
                {
                    allTargets = all;
                    strips = new List<Strip>();
                    foreach (object device in Devices(all))
                    {
                        try
                        {
                            var strip = new Strip { Device = device };
                            foreach (object light in (System.Collections.IEnumerable)((dynamic)device).Lights)
                                strip.Lights.Add(light);
                            if (strip.Lights.Count == 0) continue;
                            strips.Add(strip);
                            Log("Rainbow -> " + (string)((dynamic)device).Name + " (" + strip.Lights.Count + " zones)");
                        }
                        catch (Exception ex) { Log("Skipping Aura device: " + ex.Message); }
                    }
                }
                double phase = seconds / (speed == 3 ? 3.0 : speed == 2 ? 6.0 : 12.0);
                for (int j = strips.Count-1; j >= 0; j--)
                {
                    var strip = strips[j];
                    try
                    {
                        for (int i=0; i<strip.Lights.Count; i++)
                        {
                            double hue = (phase + (double)i / strip.Lights.Count) % 1.0;
                            int rgb = (Wheel(hue,brightness)<<16) | (Wheel(hue+2.0/3,brightness)<<8) | Wheel(hue+1.0/3,brightness);
                            ((dynamic)strip.Lights[i]).Color = (uint)SwapRedBlue(rgb);
                        }
                        ((dynamic)strip.Device).Apply();
                    }
                    catch (Exception ex)
                    {
                        Log("Dropping failed Aura device: " + ex.Message);
                        strips.RemoveAt(j);
                    }
                }
                if (strips.Count > 0) return true;
                Log("No writable Aura zones for Rainbow.");
            }
            catch (Exception ex) { Log("Rainbow failed: " + ex.Message); }
            ResetAnimation();
            return false;
        }

        private static int Wheel(double position, int brightness)
        {
            double triangle = Math.Abs((position % 1.0)*6 - 3) - 1;
            return (int)Math.Round(51 * brightness * Math.Max(0,Math.Min(1,triangle)));
        }

        public bool Set(int rgb) { return Write(rgb, false); }
        public bool SetAll(int rgb) { return Write(rgb, true); }

        private bool Write(int rgb, bool all)
        {
            if (_sdk == null) return false;
            try
            {
                // SwitchMode hands lighting control to us and away from Armoury Crate;
                // setting Light.Color alone does nothing until the device is applied.
                ResetAnimation();
                TakeControl();
                int applied = 0;
                bool failed = false;
                foreach (object device in Devices(all))
                {
                    try
                    {
                        dynamic dev = device;
                        int zones = 0;
                        foreach (object light in (System.Collections.IEnumerable)dev.Lights)
                        {
                            ((dynamic)light).Color = (uint)SwapRedBlue(rgb);
                            zones++;
                        }
                        if (zones == 0) { Log("Skipping " + dev.Name + ": no RGB lights."); continue; }
                        dev.Apply();
                        Log("Applied to " + (string)dev.Name + " (" + zones + " zones).");
                        applied++;
                    }
                    catch (Exception ex)
                    {
                        failed = true;
                        Log("Aura device failed: " + ex.Message);
                    }
                }
                if (applied == 0) Log("ASUS: no writable zones found.");
                return applied > 0 && !failed;
            }
            catch (Exception ex)
            {
                Log("ASUS: write failed (" + ex.Message + ")");
                return false;
            }
        }

        public void Dispose()
        {
            ResetAnimation();
            if (!_controlTaken) return;
            try { _sdk.ReleaseControl(0u); _controlTaken = false; }
            catch (Exception ex) { Log("ASUS: release failed: " + ex.Message); }
        }

        private static void Log(string message)
        {
            Console.WriteLine("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
        }
    }
}
