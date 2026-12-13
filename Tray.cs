using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MSI_ASUS_RGB_Bridge
{
    internal sealed class Tray : ApplicationContext
    {
        const string Title="Mystic Light ↔ Aura";
        const string Settings=@"Software\MysticAuraBridge";
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Entry="MysticAuraBridge";
        internal static readonly string[] Modes={"msi-to-gpu","msi-to-aura","type:MSI_MB","gpu","all"};
        static readonly string[] Labels={"MSI → ASUS GPU","MSI → All Aura devices","Aura → MSI motherboard","Aura → MSI GPU","Aura → All MSI devices"};
        readonly NotifyIcon icon=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly ToolStripMenuItem status=new ToolStripMenuItem { Enabled=false };
        readonly ToolStripMenuItem startup=new ToolStripMenuItem("Start at sign-in");
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer { Interval=500 };
        readonly string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"bin\x86\CrossBrand");
        Mutex lease;
        EventWaitHandle ready;
        Process worker;
        int selected;
        volatile bool quitting;
        bool switching, disposed;
        int attempts;
        DateTime retry=DateTime.MaxValue;
        static string Command { get { return "\""+Application.ExecutablePath+"\" --signin"; } }

        internal static int ModeIndex(string mode) { return Math.Max(0,Array.IndexOf(Modes,mode)); }
        internal static void SetStartup(RegistryKey key,string name,string command,bool enable)
        {
            if(enable) key.SetValue(name,command,RegistryValueKind.String);
            else key.DeleteValue(name,false);
        }

        void ToggleStartup(object sender,EventArgs e)
        {
            try
            {
                using(var key=Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    SetStartup(key,Entry,Command,!startup.Checked);
                    startup.Checked=Command.Equals(key.GetValue(Entry));
                }
                Notify(startup.Checked ? "Will start at your next Windows sign-in." : "Sign-in startup disabled.");
            }
            catch(Exception ex) { MessageBox.Show(ex.Message,Title); }
        }

        void Notify(string message)
        {
            icon.ShowBalloonTip(4000,Title,message,ToolTipIcon.Info);
        }

        void State(string text)
        {
            if(status.Text==text) return;
            status.Text=text;
            icon.Text=Title+" • "+text;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr handle);

        static Icon MakeIcon()
        {
            using(var bitmap=new Bitmap(32,32))
            using(var g=Graphics.FromImage(bitmap))
            {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(Brushes.MidnightBlue,0,0,32,32);
                var colors=new[]{Color.DeepSkyBlue,Color.MediumSpringGreen,Color.Gold,Color.Tomato,Color.HotPink,Color.MediumPurple};
                for(int i=0;i<colors.Length;i++)
                    using(var pen=new Pen(colors[i],7)) g.DrawArc(pen,5,5,22,22,i*60,57);
                IntPtr handle=bitmap.GetHicon();
                try { using(var borrowed=Icon.FromHandle(handle)) return (Icon)borrowed.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        readonly ToolStripMenuItem check=new ToolStripMenuItem("Check for updates");
        readonly ToolStripMenuItem update=new ToolStripMenuItem("Update") {Visible=false};
        DateTime nextCheck=DateTime.UtcNow.AddSeconds(30);
        Updates available;
        Dictionary<string,byte[]> package;
        bool busy, settingUp;
        bool firstTick=true;

        async void CheckUpdates(bool manual)
        {
            if(busy || quitting) return;
            busy=true;
            check.Enabled=false;
            update.Enabled=false;
            check.Text="Checking GitHub…";
            try
            {
                var found=await Task.Run(()=>Updates.Check());
                if(quitting) return;
                nextCheck=DateTime.UtcNow.AddDays(1);
                bool changed=found!=null && (available==null || found.Version!=available.Version);
                available=found;
                update.Visible=found!=null;
                if(found!=null)
                {
                    update.Text="Update to v"+found.Version;
                    if(changed || manual) Notify("Version "+found.Version+" is available. Right-click the rainbow ring and select Update.");
                }
                else if(manual) Notify("You have the latest version (v"+Updates.Current+").");
            }
            catch(Exception ex)
            {
                nextCheck=DateTime.UtcNow.AddHours(1);
                if(manual && !quitting) MessageBox.Show("Could not check GitHub. "+ex.Message,Title);
            }
            finally
            {
                busy=false;
                check.Enabled=true;
                update.Enabled=!settingUp;
                check.Text="Check for updates  (v"+Updates.Current+")";
            }
        }

        async void DownloadUpdate()
        {
            if(busy || settingUp || quitting || available==null) return;
            busy=true;
            update.Enabled=check.Enabled=false;
            update.Text="Downloading v"+available.Version+"…";
            try
            {
                var files=await Task.Run(()=>available.Download());
                if(quitting) return;
                package=files;
                menu.Enabled=false;
                Notify("Download verified. Restarting lighting sync to install v"+available.Version+".");
                if(worker==null) InstallUpdate(); else Stop();
            }
            catch(Exception ex)
            {
                if(!quitting) MessageBox.Show("Update download failed. "+ex.Message,Title);
                ResetUpdate();
            }
        }

        void ResetUpdate()
        {
            package=null;
            busy=false;
            menu.Enabled=check.Enabled=update.Enabled=true;
            update.Text="Update to v"+available.Version;
        }

        void InstallUpdate()
        {
            try
            {
                string root=AppDomain.CurrentDomain.BaseDirectory;
                available.Install(root,package,token=>{
                    var info=new ProcessStartInfo(Path.Combine(root,Updates.App),
                        "--updated "+Process.GetCurrentProcess().Id+" "+token)
                        {WorkingDirectory=root,UseShellExecute=false};
                    using(var child=Process.Start(info))
                        if(child==null) throw new IOException("Restart failed.");
                });
                quitting=true;
                ExitThread();
            }
            catch(Exception ex)
            {
                ResetUpdate();
                Launch();
                MessageBox.Show("Update failed. "+ex.Message,Title);
            }
        }

        Tray(string arg)
        {
            selected=ModeIndex(Registry.GetValue(@"HKEY_CURRENT_USER\"+Settings,"Mode",null) as string);
            if(Array.IndexOf(Modes,arg)>=0) selected=ModeIndex(arg);
            menu.Items.Add(status);
            menu.Items.Add(new ToolStripSeparator());
            for(int i=0;i<Modes.Length;i++)
            {
                int index=i;
                menu.Items.Add(Labels[i],null,(s,e)=>Select(index));
            }
            menu.Items.Add(new ToolStripSeparator());
            startup.Checked=Command.Equals(Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Entry,null));
            startup.Click+=ToggleStartup;
            menu.Items.Add(startup);
            check.Text="Check for updates  (v"+Updates.Current+")";
            check.Click+=(s,e)=>CheckUpdates(true);
            update.Click+=(s,e)=>DownloadUpdate();
            menu.Items.Add(update);
            menu.Items.Add(check);
            menu.Items.Add("Restart sync",null,(s,e)=>Select(selected));
            menu.Items.Add("Exit and release lights",null,(s,e)=>{quitting=true; Stop();});
            icon.Icon=MakeIcon();
            icon.ContextMenuStrip=menu;
            icon.Visible=true;
            timer.Tick+=(s,e)=>Poll();
            timer.Start();
            if(arg=="--updated") Notify("Updated to v"+Updates.Current+". Reconnecting lights.");
            else if(arg!="--signin") Notify("Right-click this tray icon to change direction, enable sign-in startup or exit.");
        }

        async void Select(int index)
        {
            if(quitting || settingUp || package!=null) return;
            firstTick=false;
            if(worker==null) selected=index;
            string component="ASUS Aura";
            settingUp=true;
            for(int i=0;i<Modes.Length;i++) menu.Items[i+2].Enabled=false;
            update.Enabled=false;
            try
            {
                var plan=AuraSetup.Needed();
                if(plan!=AuraSetup.Setup.Ready)
                {
                    if(!AuraSetup.Confirm(plan))
                    {
                        if(worker==null) State("ASUS setup cancelled");
                        return;
                    }
                    State("Setting up ASUS Aura…");
                    await Task.Run(()=>AuraSetup.Ensure(plan,()=>quitting));
                    if(quitting) return;
                }
                component="MSI SDK";
                if(index>=2 && !File.Exists(Path.Combine(folder,MsiSdk.Library)))
                {
                    State("Downloading MSI SDK…");
                    Notify("Downloading the Mystic Light SDK directly from MSI.");
                }
                if(index>=2) await Task.Run(()=>MsiSdk.Ensure(folder));
            }
            catch(Exception ex)
            {
                if(!quitting)
                {
                    State(component+" setup failed");
                    MessageBox.Show(component+" setup failed. "+ex.Message+
                        "\nSelect the target again to retry.",Title);
                }
                return;
            }
            finally
            {
                settingUp=false;
                if(!quitting)
                {
                    for(int i=0;i<Modes.Length;i++) menu.Items[i+2].Enabled=true;
                    update.Enabled=!busy;
                }
            }
            if(quitting) return;
            selected=index;
            for(int i=0;i<Modes.Length;i++) ((ToolStripMenuItem)menu.Items[i+2]).Checked=i==index;
            attempts=0;
            retry=DateTime.MaxValue;
            if(worker!=null) Stop(); else Launch();
        }

        void Stop()
        {
            retry=DateTime.MaxValue;
            if(worker==null) { if(quitting) ExitThread(); return; }
            if(switching) return;
            switching=true;
            State("Releasing lights…");
            lease.ReleaseMutex();
        }

        void Launch()
        {
            string id=Guid.NewGuid().ToString("N");
            string name=@"Local\MysticAura_"+id;
            State("Connecting…");
            try
            {
                lease=new Mutex(true,name);
                ready=new EventWaitHandle(false,EventResetMode.ManualReset,name+"_ready");
                var info=new ProcessStartInfo(Path.Combine(folder,"LightingWorker.exe"),Modes[selected]+" "+id)
                    { WorkingDirectory=folder,UseShellExecute=true };
                if(selected>=2) info.Verb="runas";
                worker=Process.Start(info);
                if(worker==null) throw new IOException("Could not start lighting worker.");
                Registry.SetValue(@"HKEY_CURRENT_USER\"+Settings,"Mode",Modes[selected]);
            }
            catch(Exception ex)
            {
                if(worker==null) Cleanup();
                State("Start failed");
                Notify(ex.Message);
            }
        }

        void Cleanup()
        {
            worker?.Dispose();
            worker=null;
            if(!switching) lease?.ReleaseMutex();
            lease?.Dispose();
            lease=null;
            ready?.Dispose();
            ready=null;
        }

        void Poll()
        {
            if(firstTick && !quitting) { Select(selected); return; }
            if(DateTime.UtcNow>=nextCheck && !busy && !quitting) CheckUpdates(false);
            if(worker==null)
            {
                if(!settingUp && DateTime.UtcNow>=retry) { retry=DateTime.MaxValue; Launch(); }
                return;
            }
            if(!worker.HasExited)
            {
                if(!switching && ready.WaitOne(0)) State("Syncing • "+Labels[selected]);
                else if(!switching && status.Text.StartsWith("Syncing")) State("Waiting for lighting data");
                return;
            }
            int code=worker.ExitCode;
            Cleanup();
            if(quitting) { ExitThread(); return; }
            if(package!=null) { switching=false; InstallUpdate(); return; }
            if(switching) { switching=false; Launch(); return; }
            if(code==1 && selected<2 && ++attempts<=6)
            {
                State("Waiting for Aura…");
                retry=DateTime.UtcNow.AddSeconds(10);
                return;
            }
            State("Sync stopped");
            Notify(code==3 ? "Quit the other bridge, then choose Restart sync." :
                code==4 ? "Restart sync to verify the MSI SDK." :
                "Check vendor services and device access, then choose Restart sync.");
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !disposed)
            {
                disposed=true;
                timer.Dispose();
                icon.Visible=false;
                var image=icon.Icon;
                icon.Dispose();
                image?.Dispose();
                menu.Dispose();
                Cleanup();
            }
            base.Dispose(disposing);
        }

        [STAThread]
        static void Main(string[] args)
        {
            int previous;
            bool updated=args.Length==3 && args[0]=="--updated";
            if(updated)
            {
                if(!int.TryParse(args[1],out previous)) return;
                try { using(var parent=Process.GetProcessById(previous)) parent.WaitForExit(15000); }
                catch(ArgumentException) {}
            }
            bool created;
            using(var single=new Mutex(false,@"Local\MysticAuraTray",out created))
            {
                string arg=updated ? "--updated" : args.Length==1 ? args[0] : "";
                if(!created)
                {
                    if(arg!="--signin") MessageBox.Show("Already running. Right-click the bridge icon near the clock.",Title);
                    return;
                }
                if(updated) Updates.CleanBackups(AppDomain.CurrentDomain.BaseDirectory,args[2]);
                Application.EnableVisualStyles();
                using(var tray=new Tray(arg)) Application.Run(tray);
            }
        }
    }
}
