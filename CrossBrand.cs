using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace MSI_ASUS_RGB_Bridge
{
    internal static class CrossBrand
    {
        static volatile bool stop;
        static readonly string AuraFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"LightingService");

        public static bool IsGpu(string type)
        {
            return Regex.IsMatch(type ?? "", @"^(GPU|VGA|Graphics Card)([ _-]?\d+)?$", RegexOptions.IgnoreCase);
        }

        public static bool Matches(string target,string type)
        {
            if (target=="all") return true;
            if (target=="gpu") return IsGpu(type);
            return target.StartsWith("type:") && string.Equals(target.Substring(5),type,StringComparison.OrdinalIgnoreCase);
        }

        static int Channel(double h,double s,double l,int offset)
        {
            double k=(offset+h*12)%12;
            double value=l-s*Math.Min(l,1-l)*Math.Max(-1,Math.Min(Math.Min(k-3,9-k),1));
            return (int)Math.Round(255*value);
        }

        public static int StaticColor(string xml)
        {
            var doc = new XmlDocument { XmlResolver=null };
            doc.LoadXml(xml);
            var effects = doc.SelectNodes("/root/effectList/effect");
            if (effects.Count!=1) return -1;
            var effect=effects[0];
            if (!(effect.Attributes["key"]?.Value ?? "").StartsWith("Static",StringComparison.OrdinalIgnoreCase)
                || effect.SelectSingleNode("waveList/wave[type!='ConstantWave']")!=null) return -1;
            double[] values=new double[3];
            int i=0;
            foreach (string field in new[]{"hue","saturation","lightness"})
            {
                double value;
                if (!double.TryParse(effect.SelectSingleNode("initColor/"+field)?.InnerText,NumberStyles.Float,
                    CultureInfo.InvariantCulture,out value) || !(value>=0 && value<=1)) return -1;
                values[i++]=value;
            }
            double h=values[0],s=values[1],l=values[2];
            return (Channel(h,s,l,0)<<16)|(Channel(h,s,l,8)<<8)|Channel(h,s,l,4);
        }

        static int ReadAura()
        {
            try
            {
                string script=Path.Combine(AuraFolder,"script","LastScript.xml");
                return StaticColor(File.ReadAllText(script));
            }
            catch (IOException) { return -1; }
            catch (XmlException) { return -1; }
        }

        static string Rgb(int n)
        {
            return string.Format("RGB({0}, {1}, {2})",n>>16,(n>>8)&255,n&255);
        }

        static int Mirror(Func<int> read,Func<int,bool> write,AsusAuraCOMController aura=null)
        {
            var player = new RainbowPlayer();
            var board = new MsiMysticLight();
            Console.WriteLine("Keep this window open. Press Q to quit or R to rescan.");
            int last=-1, pending=-2;
            DateTime retry=DateTime.MinValue;
            if (Console.IsInputRedirected)
                new Thread(()=>{ Console.ReadLine(); stop=true; }) { IsBackground=true }.Start();
            while (!stop)
            {
                if (!Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var key=Console.ReadKey(true).Key;
                    if (key==ConsoleKey.Q) break;
                    if (key==ConsoleKey.R) { aura?.ResetAnimation(); last=-1; retry=DateTime.MinValue; }
                }
                int color;
                if (aura==null) color=read();
                else if (player.Tick(board,aura,true,out color))
                {
                    last=-1;
                    pending=-2;
                    Thread.Sleep(player.Delay);
                    continue;
                }
                if (pending!=color)
                {
                    pending=color;
                    last=-1;
                    retry=DateTime.MinValue;
                    Console.WriteLine(color<0 ? "Waiting for a readable static color." : "Source "+Rgb(color));
                }
                else if (color>=0 && color!=last && DateTime.UtcNow>=retry)
                {
                    if (write(color)) { last=color; Console.WriteLine("Sent "+Rgb(color)); }
                    else retry=DateTime.UtcNow.AddSeconds(10);
                }
                Thread.Sleep(500);
            }
            return 0;
        }

        static int Main(string[] args)
        {
            bool created;
            using (var instance = new Mutex(false, @"Local\MSI_ASUS_RGB_CrossBrand",out created))
            {
                if (args.Length==1 && args[0]=="read-aura") return Run(args);
                if (!created || System.Diagnostics.Process.GetProcessesByName("MSI_ASUS_RGB_Bridge").Length>0)
                {
                    Console.WriteLine("Quit the running bridge with Q before switching controllers.");
                    return 1;
                }
                return Run(args);
            }
        }

        static int Run(string[] args)
        {
            Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;stop=true;};
            string mode=args.Length==1 ? args[0] : "";
            try
            {
                if (mode=="msi-to-aura")
                {
                    Console.WriteLine("MSI Center Rainbow / Steady -> all Aura RGB devices. Discovery can take one minute.");
                    using (var aura=new AsusAuraCOMController())
                    {
                        if (!aura.IsConnected) return 1;
                        return Mirror(null,aura.SetAll,aura);
                    }
                }
                if (mode=="read-aura")
                {
                    int color=ReadAura();
                    Console.WriteLine(color<0 ? "No supported static Aura color." : Rgb(color));
                    return color<0 ? 1 : 0;
                }
                if (mode=="list-msi" || mode=="gpu" || mode=="all" || mode.StartsWith("type:"))
                {
                    Console.WriteLine("Armoury Crate Static -> Mystic Light target "+mode);
                    if (mode!="list-msi" && !MsiMysticLight.SdkEnabled)
                    {
                        Console.WriteLine("Enable third-party control in MSI Center Mystic Light for MSI writes.");
                        return 1;
                    }
                    using (var msi=new MysticDevices())
                    {
                        if (!msi.Open()) return 1;
                        if (mode=="list-msi") return msi.Visit("",-1) ? 0 : 1;
                        return Mirror(ReadAura,rgb=>msi.Visit(mode,rgb));
                    }
                }
                Console.WriteLine("Use msi-to-aura, gpu, all, type:ID, list-msi or read-aura.");
                return 2;
            }
            catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
        }
    }
}
