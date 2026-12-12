using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MSI_ASUS_RGB_Bridge
{
    public enum AuraDeviceType { GRAPHICS_CARD = 0x20000 }

    internal sealed class EffectPlayer
    {
        private readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        public string Style { get; private set; } = "Steady";
        private int speed, brightness, rgb;
        private long nextRead;
        private int frames;
        public bool Active { get { return Style != "Steady" && Style != "Off"; } }
        public bool HasOutput { get { return frames>0 && Delay!=1500; } }
        public int Delay { get; private set; }

        public bool Tick(MsiMysticLight msi, AsusAuraCOMController aura, bool all, out int color)
        {
            color = -1;
            if (!Active || clock.ElapsedMilliseconds >= nextRead)
            {
                color = msi.Read();
                if(color<0 && !Active) return false;
                if(color>=0 && (Style!=msi.Style || speed!=msi.Speed || brightness!=msi.Brightness || rgb!=color))
                {
                    Style=msi.Style;
                    rgb=color;
                    speed=msi.Speed;
                    brightness=msi.Brightness;
                    frames=0;
                    clock.Restart();
                    Console.WriteLine("MSI {0} | speed {1}/3 | brightness {2}/5",Style,speed,brightness);
                    if(Style=="Unsupported" || Style=="Music" || Style=="CPU temperature")
                        Console.WriteLine("No live signal for this effect. Holding the saved color.");
                }
                if(!Active) color=AsusAuraCOMController.Dim(color,brightness/5.0);
                nextRead = clock.ElapsedMilliseconds + 25;
            }
            if (!Active) return false;
            if(Style=="Unsupported" || Style=="Music" || Style=="CPU temperature")
            {
                if(frames==0 && aura.RenderEffect(all,0,speed,brightness,"Steady",rgb)) frames++;
                Delay=40;
                return true;
            }
            long start = clock.ElapsedMilliseconds;
            if (!aura.RenderEffect(all,clock.Elapsed.TotalSeconds,speed,brightness,Style,rgb))
            {
                Delay = 1500;
                return true;
            }
            if (++frames == 1) { clock.Restart(); nextRead=25; }
            if (frames == 90) Console.WriteLine(Style+" running. 90 frames applied.");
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

        private List<object> cached;
        private bool cachedAll;
        private List<object> Devices(bool all = false)
        {
            if(_controlTaken && cached!=null && cachedAll==all) return cached;
            var devices = new List<object>();
            try
            {
                foreach (object device in (System.Collections.IEnumerable)_sdk.Enumerate(all ? 0u : GraphicsCard))
                    if (all || (uint)((dynamic)device).Type == GraphicsCard) devices.Add(device);
                if(_controlTaken && devices.Count>0) { cached=devices; cachedAll=all; }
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

        public void ResetAnimation() { strips = null; cached = null; }

        private void TakeControl()
        {
            if (_controlTaken) return;
            _sdk.SwitchMode();
            _controlTaken = true;
        }

        // Keep COM device and light references for the animation. Discovery can take 30+ seconds.
        public bool Rainbow(bool all, double seconds, int speed, int brightness)
        {
            return RenderEffect(all,seconds,speed,brightness,"Rainbow",0);
        }

        internal static int Dim(int rgb,double amount)
        {
            amount=Math.Max(0,Math.Min(1,amount));
            return ((int)Math.Round((rgb>>16)*amount)<<16) |
                   ((int)Math.Round(((rgb>>8)&255)*amount)<<8) |
                   (int)Math.Round((rgb&255)*amount);
        }

        internal static int Pixel(string style,double phase,int index,int count,int color,int level)
        {
            double p=phase%1, x=(double)index/count, intensity=1;
            double distance=(p-x+1)%1;
            switch(style)
            {
                case "Off": return 0;
                case "Breathing": intensity=0.5+0.5*Math.Cos(p*2*Math.PI); break;
                case "Flashing": intensity=p<0.5 ? 1:0; break;
                case "Double flashing": intensity=p<0.16 || (p>=0.32 && p<0.48) ? 1:0; break;
                case "Lightning": intensity=p<0.08 || (p>0.19 && p<0.29) ? 1:0; break;
                case "Double meteor": distance=(distance*2)%1; goto case "Meteor";
                case "Meteor": intensity=Math.Exp(-6*distance); break;
                case "Stack": intensity=x<p ? 1:0; if(count==1) intensity=p; break;
                case "Energy": intensity=0.5+0.5*Math.Cos(distance*2*Math.PI); break;
                case "Steady": break;
                default:
                    double hue=(phase+x)%1;
                    if(style=="Random") hue=(Math.Floor(phase*3)*0.618034+x)%1;
                    if(style=="Planetary") hue=(phase+0.25*Math.Cos(2*Math.PI*distance))%1;
                    if(style=="Rainbow flashing" && p>=0.5) return 0;
                    if(style=="Rainbow double flashing" && !(p<0.16 || (p>=0.32 && p<0.48))) return 0;
                    hue=(hue+1)%1;
                    return (Wheel(hue,level)<<16) | (Wheel(hue+2.0/3,level)<<8) | Wheel(hue+1.0/3,level);
            }
            return Dim(color,intensity*level/5.0);
        }

        public bool RenderEffect(bool all,double seconds,int speed,int brightness,string style,int color)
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
                            Log(style+" -> " + (string)((dynamic)device).Name + " (" + strip.Lights.Count + " zones)");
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
                            int rgb = Pixel(style,phase,i,strip.Lights.Count,color,brightness);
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
                Log("No writable Aura zones for effect.");
            }
            catch (Exception ex) { Log("Animation failed: " + ex.Message); }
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
                strips=null;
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
                if (failed || applied==0) ResetAnimation();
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
