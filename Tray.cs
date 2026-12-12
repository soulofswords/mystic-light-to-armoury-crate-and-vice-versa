using System;
using System.Diagnostics;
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
        bool quitting, switching;
        int attempts;
        DateTime retry;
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
            menu.Items.Add("Restart sync",null,(s,e)=>Select(selected));
            menu.Items.Add("Exit and release lights",null,(s,e)=>{quitting=true; Stop();});
            icon.Icon=MakeIcon();
            icon.ContextMenuStrip=menu;
            icon.Visible=true;
            timer.Tick+=(s,e)=>Poll();
            timer.Start();
            if(arg!="--signin") Notify("Right-click this tray icon to change direction, enable sign-in startup or exit.");
            Select(selected);
        }

        void Select(int index)
        {
            if(quitting) return;
            if(index>=2 && !File.Exists(Path.Combine(folder,"MysticLight_SDK.dll")))
            {
                Notify("Reverse sync needs MSI's x86 MysticLight_SDK.dll. See START HERE.txt.");
                if(worker==null) State("MSI SDK missing");
                return;
            }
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
            if(worker==null)
            {
                if(DateTime.UtcNow>=retry) { retry=DateTime.MaxValue; Launch(); }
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
            if(switching) { switching=false; Launch(); return; }
            if(code==1 && selected<2 && ++attempts<=6)
            {
                State("Waiting for Aura…");
                retry=DateTime.UtcNow.AddSeconds(10);
                return;
            }
            State("Sync stopped");
            Notify(code==3 ? "Quit the other bridge, then choose Restart sync." :
                code==4 ? "Check the MSI x86 SDK version in START HERE.txt." :
                "Check vendor services and device access, then choose Restart sync.");
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                timer.Dispose();
                icon.Visible=false;
                icon.Icon.Dispose();
                icon.Dispose();
                menu.Dispose();
                Cleanup();
            }
            base.Dispose(disposing);
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            using(var single=new Mutex(false,@"Local\MysticAuraTray",out created))
            {
                string arg=args.Length==1 ? args[0] : "";
                if(!created)
                {
                    if(arg!="--signin") MessageBox.Show("Already running. Right-click the bridge icon near the clock.",Title);
                    return;
                }
                Application.EnableVisualStyles();
                using(var tray=new Tray(arg)) Application.Run(tray);
            }
        }
    }
}
