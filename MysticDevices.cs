using System;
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

        bool ready;
        public bool Open()
        {
            int code = MLAPI_Initialize();
            ready = code == 0;
            if (!ready) Console.WriteLine("Mystic Light SDK initialization failed ({0}). Check MSI Center and third-party control.",code);
            return ready;
        }

        public bool Visit(string target, int rgb)
        {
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
                if (rgb < 0) Console.WriteLine("MSI {0}: {1} zones",type,counts[i]);
                if (!int.TryParse(counts[i],out count) || count <= 0) continue;
                if (rgb < 0 || !CrossBrand.Matches(target,type)) continue;
                for (int zone=0; zone<count; zone++)
                {
                    string name;
                    string[] styles;
                    code = MLAPI_GetLedInfo(type,zone,out name,out styles);
                    if (code==0 && styles!=null)
                    {
                        string steady = Array.Find(styles,s => string.Equals(s,"Steady",StringComparison.OrdinalIgnoreCase)
                            || string.Equals(s,"Static",StringComparison.OrdinalIgnoreCase));
                        if (steady != null) code = MLAPI_SetLedStyle(type,zone,steady);
                    }
                    if (code==0) code=MLAPI_SetLedColor(type,zone,rgb>>16,(rgb>>8)&255,rgb&255);
                    if (code==0) applied++; else failed++;
                    Console.WriteLine("MSI {0} zone {1}: {2}",type,zone,code==0 ? "accepted" : "SDK error "+code);
                }
            }
            if (rgb<0) return types.Length>0;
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
