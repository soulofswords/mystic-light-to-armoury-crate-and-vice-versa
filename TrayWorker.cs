using System;
using System.Threading;

namespace MSI_ASUS_RGB_Bridge
{
    // A separate Windows executable keeps the tray responsive during SDK discovery.
    // Only the MSI writer requires elevation.
    internal static class TrayWorker
    {
        static int Main(string[] args)
        {
            Guid id;
            if(args.Length!=2 || !Guid.TryParseExact(args[1],"N",out id)) return 2;
            string name=@"Local\MysticAura_"+id.ToString("N");
            try
            {
                using(var lease=Mutex.OpenExisting(name))
                using(var ready=EventWaitHandle.OpenExisting(name+"_ready"))
                {
                    bool created;
                    using(var session=new Mutex(false,@"Local\MSI_ASUS_RGB_CrossBrand",out created))
                    {
                        if(!created) return 3;
                        string mode=args[0];
                        if(mode!="msi-to-aura" && mode!="msi-to-gpu")
                        {
                            if(mode!="all" && mode!="gpu" && mode!="type:MSI_MB") return 2;
                            if(!MysticDevices.CheckLibrary()) return 4;
                        }
                        Func<bool> done=()=>{
                            try { return lease.WaitOne(0); }
                            catch(AbandonedMutexException) { return true; }
                        };
                        if(done()) return 0;
                        return CrossBrand.Run(new[]{mode},done,ok=>{
                            if(ok) ready.Set(); else ready.Reset();
                        });
                    }
                }
            }
            catch(Exception) { return 5; }
        }
    }
}
