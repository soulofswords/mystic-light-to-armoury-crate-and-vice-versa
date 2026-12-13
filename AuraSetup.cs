using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace MSI_ASUS_RGB_Bridge
{
    internal static class AuraSetup
    {
        internal const string Clsid="05921124-5057-483E-A037-E9497B523590";
        const string ToolUrl="https://dlcdnets.asus.com/pub/ASUS/mb/14Utilities/ArmouryCrateInstallTool.zip";
        const string ToolHash="00B4CD2146DF250989A63F3BE4A30A2EFE5B068A9E2A930182A9715A323C83D6";
        const string SdkHash="579929AE25F425F0FF3A6786D1AC9F08A3178C31B1EEC8DCDDE53BB56B7C9467";
        internal static readonly string Cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Package Cache\{CF8E6E00-9C03-4440-81C0-21FACB921A6B}v3.08.01\SdkSetup.msi");

        internal static bool Registered()
        {
            using(var classes=RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot,RegistryView.Registry32))
            using(var key=classes.OpenSubKey(@"CLSID\{"+Clsid+@"}\InprocServer32"))
            {
                var file=key?.GetValue("") as string;
                return file!=null && File.Exists(file.Trim('"'));
            }
        }

        internal static bool ServiceInstalled()
        {
            using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\LightingService"))
            {
                var path=key?.GetValue("ImagePath") as string;
                return path!=null && File.Exists(path.Trim('"'));
            }
        }

        static bool Verified(string path,string hash)
        {
            if(!File.Exists(path)) return false;
            using(var sha=SHA256.Create())
            using(var input=File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==hash;
        }

        internal static bool Cached() { return Verified(Cache,SdkHash); }

        internal static byte[] Download()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using(var handler=new HttpClientHandler {AllowAutoRedirect=false})
            using(var client=new HttpClient(handler) {Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=12*1024*1024})
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MysticAuraBridge/1.5");
                return client.GetByteArrayAsync(ToolUrl).GetAwaiter().GetResult();
            }
        }

        internal static string Extract(byte[] zip,string dir)
        {
            string file=Path.Combine(dir,"ArmouryCrateInstaller.exe");
            using(var archive=new ZipArchive(new MemoryStream(zip),ZipArchiveMode.Read))
            {
                var entry=archive.GetEntry("ArmouryCrateInstaller_3.3.6.0/ArmouryCrateInstaller.exe");
                if(entry==null || entry.Length!=4309912)
                    throw new InvalidDataException("ASUS changed its installer. Check for a bridge update.");
                using(var stream=entry.Open())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    byte[] buffer=new byte[65536];
                    int n;
                    while((n=stream.Read(buffer,0,buffer.Length))>0)
                    {
                        if(output.Length+n>entry.Length) throw new InvalidDataException();
                        output.Write(buffer,0,n);
                    }
                }
            }
            if(!Verified(file,ToolHash)) throw new InvalidDataException("ASUS installer checksum mismatch.");
            return file;
        }

        internal enum Setup { Ready, RepairSdk, AsusInstaller }

        internal static Setup Choose(bool service,bool registered,bool cached)
        {
            if(service && registered) return Setup.Ready;
            if(service && cached) return Setup.RepairSdk;
            return Setup.AsusInstaller;
        }

        internal static Setup Needed()
        {
            bool service=ServiceInstalled(), sdk=Registered();
            return Choose(service,sdk,service && !sdk && Cached());
        }

        internal static void Ensure(Setup plan,Func<bool> cancelled)
        {
            if(plan==Setup.Ready || cancelled()) return;
            string temp=null;
            try
            {
                ProcessStartInfo info;
                if(plan==Setup.RepairSdk)
                {
                    if(!Cached()) throw new InvalidDataException("ASUS SDK cache changed.");
                    const string key=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{CF8E6E00-9C03-4440-81C0-21FACB921A6B}";
                    string mode="/i";
                    using(var system=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
                    using(var existing=system.OpenSubKey(key))
                        if(existing!=null) mode="/fomus";
                    info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),
                        mode+" \""+Cache+"\" /passive /norestart");
                }
                else
                {
                    var zip=Download();
                    if(cancelled()) return;
                    temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"MysticAura-"+Guid.NewGuid().ToString("N"))).FullName;
                    var installer=Extract(zip,temp);
                    info=new ProcessStartInfo(installer) { WorkingDirectory=temp };
                }
                if(cancelled()) return;
                info.UseShellExecute=true;
                info.Verb="runas";
                using(var p=Process.Start(info))
                {
                    if(p==null) throw new IOException("ASUS setup did not start.");
                    p.WaitForExit();
                    if(p.ExitCode==3010 || p.ExitCode==1641)
                        throw new IOException("Restart Windows to finish ASUS setup.");
                    if(p.ExitCode!=0 && !(ServiceInstalled() && Registered()))
                        throw new IOException("ASUS setup exited with code "+p.ExitCode+".");
                }
                for(int i=0;i<30 && !cancelled();i++)
                {
                    if(ServiceInstalled() && Registered()) return;
                    Thread.Sleep(1000);
                }
                if(!cancelled()) throw new IOException("Finish installing Armoury Crate with Aura Sync, then retry.");
            }
            finally
            {
                if(temp!=null)
                {
                    try { File.Delete(Path.Combine(temp,"ArmouryCrateInstaller.exe")); Directory.Delete(temp); }
                    catch(IOException) {}
                    catch(UnauthorizedAccessException) {}
                }
            }
        }

        internal static bool Confirm(Setup plan)
        {
            if(plan==Setup.Ready) return true;
            string message=plan==Setup.RepairSdk ?
                "Aura SDK is missing. Restore it using the verified ASUS installer cached on this PC?" :
                "Aura SDK or Lighting Service is missing. Download and start the ASUS Armoury Crate installer? Select Armoury Crate with Aura Sync if prompted. ASUS may install extra components.";
            return System.Windows.Forms.MessageBox.Show(message,"ASUS Aura setup",
                System.Windows.Forms.MessageBoxButtons.YesNo,System.Windows.Forms.MessageBoxIcon.Information)==System.Windows.Forms.DialogResult.Yes;
        }

        internal static bool ConsoleSetup()
        {
            try
            {
                var plan=Needed();
                if(!Confirm(plan)) return false;
                Ensure(plan,()=>false);
                return true;
            }
            catch(Exception e) { Console.WriteLine("ASUS setup failed. "+e.Message); return false; }
        }
    }
}
