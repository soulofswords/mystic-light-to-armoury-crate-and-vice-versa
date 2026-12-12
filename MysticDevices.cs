using System;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace MSI_ASUS_RGB_Bridge
{
    // x86 Mystic Light SDK 1.0.0.08. Keep the SDK session on one thread.
    internal sealed class MysticDevices : IDisposable
    {
        const string Lib = "MysticLight_SDK.dll";
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_Initialize();
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_Release();
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_GetDeviceInfo(
            [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_BSTR)] out string[] types,
            [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_BSTR)] out string[] counts);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_GetLedInfo([MarshalAs(UnmanagedType.BStr)] string type, int index,
            [MarshalAs(UnmanagedType.BStr)] out string name,
            [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType=VarEnum.VT_BSTR)] out string[] styles);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_SetLedStyle([MarshalAs(UnmanagedType.BStr)] string type, int index,
            [MarshalAs(UnmanagedType.BStr)] string style);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_SetLedColor([MarshalAs(UnmanagedType.BStr)] string type, int index, int r, int g, int b);

        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_GetLedColor([MarshalAs(UnmanagedType.BStr)] string type, int index, out int r, out int g, out int b);

        public static bool CheckLibrary()
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Lib);
            if (File.Exists(path))
            {
                using (var sha = SHA256.Create())
                using (var file = File.OpenRead(path))
                    if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-","") ==
                        "E95D541746ED036B1D5BA3E37F401E69ABA498E2E1303002AD250CF19C51158F") return true;
            }
            Console.WriteLine("Install MSI's original x86 MysticLight_SDK.dll 1.0.0.8 in " + Path.GetDirectoryName(path));
            return false;
        }

        internal static string SelectStyle(string requested,string[] available)
        {
            if (available==null) return null;
            string[] choices;
            switch(requested)
            {
                case "NoAnimation": choices=new[]{"NoAnimation","Steady","Static"}; break;
                case "ColorShift": choices=new[]{"ColorShift","Color Cycle","Rainbow"}; break;
                case "Random": choices=new[]{"Random","Meteor"}; break;
                case "Flashing": choices=new[]{"Flashing","Strobing"}; break;
                default: choices=new[]{requested}; break;
            }
            foreach(string choice in choices)
            {
                string match=Array.Find(available,x=>string.Equals(choice,x,StringComparison.OrdinalIgnoreCase));
                if(match!=null)return match;
            }
            return null;
        }

        // LEDKeeper can briefly return -101 while changing the current effect.
        internal static int WriteWithRetry(Func<int> write)
        {
            int code=write();
            if(code!=-101) return code;
            System.Threading.Thread.Sleep(150);
            return write();
        }

        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_GetLedName([MarshalAs(UnmanagedType.BStr)] string type,
            [MarshalAs(UnmanagedType.SafeArray,SafeArraySubType=VarEnum.VT_BSTR)] out string[] names);
        [DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
        static extern int MLAPI_SetLedColorsSync([MarshalAs(UnmanagedType.BStr)] string type,
            [MarshalAs(UnmanagedType.SafeArray,SafeArraySubType=VarEnum.VT_BSTR)] ref string[] names,
            int[] r,int[] g,int[] b);

        const string Board="MSI_MB", Direct="Direct All Sync";
        string[] leds;
        int[] red,green,blue;
        public bool Streaming { get; private set; }

        public static bool CanStream(string type,string style,bool supported)
        {
            return supported && type==Board && (style=="Breathing" || style=="Rainbow" ||
                style=="NoAnimation" || style=="Off" || style=="ColorShift");
        }

        public void Prepare(string target)
        {
            leds=null;
            string[] types,counts,styles,names;
            string name;
            if(!CrossBrand.Matches(target,Board) || MLAPI_GetDeviceInfo(out types,out counts)!=0 ||
                types==null || Array.IndexOf(types,Board)<0 ||
                Array.FindAll(types,t=>CrossBrand.Matches(target,t)).Length!=1) return;
            if(MLAPI_GetLedInfo(Board,0,out name,out styles)!=0 || SelectStyle(Direct,styles)==null ||
                MLAPI_GetLedName(Board,out names)!=0 || names==null || names.Length==0) return;
            leds=names;
            red=new int[names.Length];
            green=new int[names.Length];
            blue=new int[names.Length];
        }

        public bool Frame(string style,int rgb,double phase)
        {
            if(!CanStream(Board,style,leds!=null)) return false;
            if(!Streaming && MLAPI_SetLedStyle(Board,0,Direct)!=0) { leds=null; return false; }
            Streaming=true;
            for(int i=0;i<leds.Length;i++)
            {
                int value=style=="NoAnimation" ? rgb : AsusAuraCOMController.Pixel(style,phase,
                    style=="Rainbow" ? i : 0,leds.Length,rgb,5);
                red[i]=value>>16;
                green[i]=(value>>8)&255;
                blue[i]=value&255;
            }
            if(MLAPI_SetLedColorsSync(Board,ref leds,red,green,blue)==0) return true;
            Console.WriteLine("Batch write failed. Switching to native effects.");
            leds=null;
            return false;
        }

        bool ready;
        public bool Open()
        {
            int code = MLAPI_Initialize();
            ready = code == 0;
            if (!ready) Console.WriteLine("Mystic Light SDK initialization failed ({0}). Check MSI Center and third-party control.",code);
            return ready;
        }

        public bool Visit(string target, int rgb, string requested = "NoAnimation")
        {
            Streaming=false;
            string[] types, counts;
            int code = MLAPI_GetDeviceInfo(out types, out counts);
            if (code != 0 || types == null || counts == null || types.Length != counts.Length)
            {
                Console.WriteLine("MSI discovery failed ({0}).", code);
                return false;
            }
            int applied = 0, failed = 0;
            for (int i=0; i<types.Length; i++)
            {
                string type = types[i];
                int count;
                if (target == "") Console.WriteLine("MSI {0}: {1} zones",type,counts[i]);
                if (!int.TryParse(counts[i],out count) || count <= 0) continue;
                if (target == "" || !CrossBrand.Matches(target,type)) continue;
                for (int zone=0; zone<count; zone++)
                {
                    string name;
                    string[] styles;
                    code = MLAPI_GetLedInfo(type,zone,out name,out styles);
                    if(code==-101) { System.Threading.Thread.Sleep(150); code=MLAPI_GetLedInfo(type,zone,out name,out styles); }
                    string style=SelectStyle(requested,styles);
                    if(code==0 && style==null)
                    {
                        Console.WriteLine("{0} {1} has no {2} equivalent.",type,name,requested);
                        continue;
                    }
                    if (code==0) code=WriteWithRetry(()=>MLAPI_SetLedStyle(type,zone,style));
                    bool useColor=rgb>=0 && (requested=="NoAnimation" || requested=="Breathing" || requested=="Flashing");
                    if(code==0 && useColor)
                        code=WriteWithRetry(()=>MLAPI_SetLedColor(type,zone,rgb>>16,(rgb>>8)&255,rgb&255));
                    if(code==0)
                    {
                        applied++;
                        Console.WriteLine("{0} {1}: {2} accepted",type,name,style);
                        int r,g,b;
                        if(useColor && MLAPI_GetLedColor(type,zone,out r,out g,out b)==0)
                            Console.WriteLine("  SDK readback RGB({0}, {1}, {2})",r,g,b);
                    }
                    else
                    {
                        failed++;
                        Console.WriteLine("{0} {1}: SDK error {2}",type,name,code);
                    }
                }
            }
            if (target=="") return types.Length>0;
            if (applied==0) Console.WriteLine("No matching writable MSI zones. Run list-msi to inspect device types.");
            return applied>0 && failed==0;
        }

        public void Dispose()
        {
            if (ready) MLAPI_Release();
            ready=false;
        }
    }
}
