using System;
using System.Diagnostics;
using System.Security.Principal;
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
            return Regex.IsMatch(type ?? "", @"^(?:MSI[_ -]?)?(GPU|VGA|Graphics Card)([ _-]?\d+)?$", RegexOptions.IgnoreCase);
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
            return ReadColor(effect);
        }

        static int ReadColor(XmlNode effect)
        {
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

        public static string SourceStyle(string xml)
        {
            var doc=new XmlDocument { XmlResolver=null };
            doc.LoadXml(xml);
            var effects=doc.SelectNodes("/root/effectList/effect");
            string style=null;
            foreach(XmlNode effect in effects)
            {
                string key=(effect.Attributes["key"]?.Value ?? "").ToLowerInvariant();
                if(key.StartsWith("staticbackground")) continue;
                string next=null;
                if(key.StartsWith("staticsingle")) next="NoAnimation";
                else if(key.StartsWith("breath")) next="Breathing";
                else if(key.StartsWith("strob") || key.StartsWith("flash")) next="Flashing";
                else if(key.StartsWith("rainbow")) next="Rainbow";
                else if(key.StartsWith("colorcycle")) next="ColorShift";
                else if(key.StartsWith("star")) next="Random";
                else if(key.StartsWith("dark") || key.StartsWith("off")) next="Off";
                if(next==null || (style!=null && style!=next)) return null;
                style=next;
            }
            return style;
        }

        public static double ReadFrequency(string xml)
        {
            var doc=new XmlDocument { XmlResolver=null };
            doc.LoadXml(xml);
            double hz;
            return double.TryParse(doc.SelectSingleNode("/root/effectList/effect/waveList/wave/freq")?.InnerText,
                NumberStyles.Float,CultureInfo.InvariantCulture,out hz) && hz>0 && hz<=5 ? hz : 1.0/3;
        }

        static readonly string Profile=Path.Combine(AuraFolder,"LastProfile.xml");
        static readonly string Script=Path.Combine(AuraFolder,"script","LastScript.xml");

        static string ReadAura(out int rgb,out double hz)
        {
            hz=0;
            rgb=-1;
            try
            {
                var doc=new XmlDocument { XmlResolver=null };
                doc.Load(Profile);
                var group=doc.SelectSingleNode("/root/device[@key='Group']");
                if(group?.SelectSingleNode("isenabled")?.InnerText=="0" &&
                    group.SelectSingleNode("scene[@key='S0']/mode/@key")?.Value=="1")return "Off";
                string xml=File.ReadAllText(Script);
                hz=ReadFrequency(xml);
                string style=SourceStyle(xml);
                if(style=="NoAnimation" || style=="Breathing" || style=="Flashing")
                {
                    doc.LoadXml(xml);
                    var node=doc.SelectSingleNode("/root/effectList/effect[not(starts-with(@key,'StaticBackGround'))]");
                    if(node==null || (rgb=ReadColor(node))<0)return null;
                }
                return style;
            }
            catch(IOException){return null;}
            catch(XmlException){return null;}
        }

        static string Rgb(int n)
        {
            return string.Format("RGB({0}, {1}, {2})",n>>16,(n>>8)&255,n&255);
        }

        static int Mirror(AsusAuraCOMController aura, MysticDevices msi, string target, Func<bool> done, Action<bool> report)
        {
            var player = new EffectPlayer();
            var board = new MsiMysticLight();
            Console.WriteLine("Keep this window open. Press Q to quit or R to rescan.");
            string last=null, pending=null, source=null, streamed=null;
            int saved=-1, streamedColor=-1;
            double hz=0;
            DateTime profileTime=DateTime.MinValue, scriptTime=DateTime.MinValue;
            var phase=new Stopwatch();
            var started=DateTime.UtcNow;
            msi?.Prepare(target);
            bool failed=false;
            DateTime retry=DateTime.MinValue;
            if (done==null && Console.IsInputRedirected)
                new Thread(()=>{ Console.ReadLine(); stop=true; }) { IsBackground=true }.Start();
            while (!stop && (done==null || !done()))
            {
                if (done==null && !Console.IsInputRedirected && Console.KeyAvailable)
                {
                    var key=Console.ReadKey(true).Key;
                    if (key==ConsoleKey.Q) break;
                    if (key==ConsoleKey.R) { aura?.ResetAnimation(); msi?.Prepare(target); last=null; retry=DateTime.MinValue; }
                }
                var tick=Stopwatch.StartNew();
                int color;
                string style="NoAnimation";
                if (aura==null)
                {
                    var p=File.GetLastWriteTimeUtc(Profile);
                    var t=File.GetLastWriteTimeUtc(Script);
                    if(source==null || p!=profileTime || t!=scriptTime)
                    {
                        double rate;
                        source=ReadAura(out saved,out rate);
                        if(rate!=hz) last=null;
                        hz=rate;
                        profileTime=p;
                        scriptTime=t;
                    }
                    style=source;
                    color=saved;
                }
                else if (player.Tick(board,aura,target!="msi-to-gpu",out color))
                {
                    report?.Invoke(player.HasOutput);
                    last=pending=null;
                    Thread.Sleep(player.Delay);
                    continue;
                }
                string label=style==null || (aura!=null && color<0) ? "Unsupported or unavailable source" :
                    style+(color<0 ? "" : " "+Rgb(color));
                if (pending!=label)
                {
                    pending=label;
                    last=null;
                    retry=DateTime.MinValue;
                    if(label=="Unsupported or unavailable source") report?.Invoke(false);
                    Console.WriteLine("Source "+label);
                }
                bool changed=label!=last;
                bool animate=msi!=null && msi.Streaming && style!="NoAnimation" && style!="Off";
                if (style!=null && (aura==null || color>=0) && (changed || animate) && DateTime.UtcNow>=retry)
                {
                    if(changed) phase.Restart();
                    if(aura!=null) failed=!(target=="msi-to-gpu" ? aura.Set(color) : aura.SetAll(color));
                    else if(msi.Frame(style,color,phase.Elapsed.TotalSeconds*hz))
                    {
                        streamed=style;
                        streamedColor=color;
                        failed=false;
                    }
                    else failed=!msi.Visit(target,color,style);
                    if(changed || failed) report?.Invoke(!failed);
                    if (!failed)
                    {
                        last=label;
                        if(changed)
                        {
                            Console.WriteLine("Sent {0} in {1} ms",label,tick.ElapsedMilliseconds);
                            if(msi!=null && msi.Streaming && (profileTime>=started || scriptTime>=started))
                                Console.WriteLine("Batch accepted {0:F0} ms after settings write",
                                    (DateTime.UtcNow-(profileTime>scriptTime ? profileTime : scriptTime)).TotalMilliseconds);
                        }
                    }
                    else retry=DateTime.UtcNow.AddSeconds(10);
                }
                Thread.Sleep(Math.Max(1,33-(int)tick.ElapsedMilliseconds));
            }
            // Leave a native effect running instead of freezing on the final frame.
            if(msi!=null && msi.Streaming && streamed!=null)
                failed=!msi.Visit(target,streamedColor,streamed) || failed;
            return failed ? 1 : 0;
        }

        static int Main(string[] args)
        {
            string mode=args.Length>0 ? args[0] : "";
            bool reverse=mode=="gpu" || mode=="all" || mode=="list-msi" ||
                Regex.IsMatch(mode,@"^type:[A-Za-z0-9_ -]+$");
            if(mode.StartsWith("type:") && !reverse) return 2;
            if(mode=="read-aura")return Run(new[]{mode});
            if(mode=="type:MSI_MB")
                foreach(var previous in Process.GetProcessesByName("MSI_ASUS_RGB_Bridge"))
                    previous.WaitForExit(2000);
            if(Process.GetProcessesByName("MSI_ASUS_RGB_Bridge").Length>0)
            {
                Console.WriteLine("Quit the running MSI bridge with Q before switching controllers.");
                return 1;
            }
            if(mode=="msi-to-aura" && !AuraSetup.ConsoleSetup()) return 1;
            if(reverse)
            {
                try
                {
                    string folder=AppDomain.CurrentDomain.BaseDirectory;
                    if(!File.Exists(Path.Combine(folder,MsiSdk.Library)))
                        Console.WriteLine("Downloading the Mystic Light SDK from MSI…");
                    MsiSdk.Ensure(folder);
                }
                catch(Exception ex)
                {
                    Console.WriteLine("MSI SDK setup failed. "+ex.Message);
                    if(!Console.IsInputRedirected && mode=="type:MSI_MB") Console.ReadLine();
                    return 1;
                }
                if(!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                {
                    Console.WriteLine("MSI device access requires administrator approval. Quit in the new window.");
                    try
                    {
                        var start=new ProcessStartInfo(typeof(CrossBrand).Assembly.Location,"\""+mode+"\" --approved")
                            {UseShellExecute=true,Verb="runas",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory};
                        using(var child=Process.Start(start)){child.WaitForExit();return child.ExitCode;}
                    }
                    catch(System.ComponentModel.Win32Exception ex){Console.WriteLine(ex.Message);return 1;}
                }
            }
            bool created;
            using (var instance = new Mutex(false, @"Local\MSI_ASUS_RGB_CrossBrand",out created))
            {
                if (!created)
                {
                    Console.WriteLine("Quit the running bridge with Q before switching controllers.");
                    return 1;
                }
                int result=Run(new[]{mode});
                if(args.Length>1 && args[1]=="--approved" && (mode=="list-msi" || result!=0))
                {
                    Console.WriteLine("Press Enter to close.");
                    Console.ReadLine();
                }
                return result;
            }
        }

        internal static int Run(string[] args,Func<bool> done=null,Action<bool> report=null)
        {
            if(done==null) Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;stop=true;};
            string mode=args.Length==1 ? args[0] : "";
            try
            {
                if (mode=="msi-to-aura" || mode=="msi-to-gpu")
                {
                    Console.WriteLine("MSI Center effects -> all Aura RGB devices. Discovery can take one minute.");
                    using (var aura=new AsusAuraCOMController())
                    {
                        if (!aura.IsConnected) return 1;
                        return Mirror(aura,null,mode,done,report);
                    }
                }
                if (mode=="read-aura")
                {
                    int color;
                    double hz;
                    var source=ReadAura(out color,out hz);
                    Console.WriteLine(source==null ? "No supported Aura effect." : source+(color<0 ? "" : " "+Rgb(color)));
                    return source==null ? 1 : 0;
                }
                if (mode=="list-msi" || mode=="gpu" || mode=="all" || mode.StartsWith("type:"))
                {
                    Console.WriteLine("Armoury Crate -> Mystic Light target "+mode);
                    using (var msi=new MysticDevices())
                    {
                        if (!msi.Open()) return 1;
                        if (mode=="list-msi") return msi.Visit("",-1) ? 0 : 1;
                        return Mirror(null,msi,mode,done,report);
                    }
                }
                Console.WriteLine("Use msi-to-aura, gpu, all, type:ID, list-msi or read-aura.");
                return 2;
            }
            catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
        }
    }
}
