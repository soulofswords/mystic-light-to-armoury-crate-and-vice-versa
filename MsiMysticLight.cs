using System;
using System.IO;
using System.Management;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MSI_ASUS_RGB_Bridge
{
    // ============================================================================
    // MSI Mystic Light. Colour is set through MSI Center's RouterAPI
    // (API_Mystic Light.dll); the current colour can only be read back from
    // MSI Center's own profile file, because RouterAPI has no "get colour" call.
    // ============================================================================
    public class MsiMysticLight
    {
        private const string RouterPath = @"C:\Program Files (x86)\MSI\MSI Center\Mystic Light\API_Mystic Light.dll";
        private const string SdkKey = @"SOFTWARE\WOW6432Node\MSI\MSI Center\Component\Mystic Light\SDKv2";
        private const string ProfilePath = @"C:\MSI\MSI Center\Mystic Light\Profile\Profile_v2.txt";

        private object _router;
        private MethodInfo _login, _setMl, _setAction, _getResult;
        private bool _loaded;
        private string _lastError;

        // MSI Center only accepts third-party lighting commands when this is 1.
        public static bool SdkEnabled
        {
            get
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(SdkKey))
                    {
                        if (key == null) return false;
                        var value = key.GetValue("IsEnableSDK");
                        return value != null && Convert.ToInt32(value) != 0;
                    }
                }
                catch { return false; }
            }
        }

        public bool Connect()
        {
            if (_loaded) return _router != null;
            _loaded = true;
            try
            {
                Assembly asm = Assembly.LoadFrom(RouterPath);
                Type routerType = asm.GetType("RouterAPI.MSIRouterAPI");
                Type resultType = asm.GetType("RouterAPI.default_result_obj");
                if (routerType == null || resultType == null)
                {
                    Log("MSI: RouterAPI type not found in API_Mystic Light.dll");
                    return false;
                }
                _getResult = resultType.GetMethod("get_result");
                _login = routerType.GetMethod("cmd_login_auto");
                _setMl = routerType.GetMethod("cmd_set_ml");
                _setAction = routerType.GetMethod("cmd_set_ml_action");
                _router = Activator.CreateInstance(routerType, BoardSerial());
                return _router != null;
            }
            catch (Exception ex)
            {
                Log("MSI: RouterAPI unavailable (" + ex.Message + ")");
                return false;
            }
        }

        public bool IsConnected { get { return Connect(); } }

        // cmd_set_ml_action(i_mode, r, g, b, t); mode 0 = steady colour.
        public bool SetColor(int rgb)
        {
            int r = (rgb >> 16) & 0xFF, g = (rgb >> 8) & 0xFF, b = rgb & 0xFF;

            if (!Connect()) return false;
            if (!SdkEnabled)
            {
                ReportOnce("MSI third-party control is OFF (IsEnableSDK=0). Turn on the Mystic Light SDK in MSI Center and restart this bridge.");
                return false;
            }
            try
            {
                string login = Result(_login.Invoke(_router, null));
                if (login != "SUCCESS") { ReportOnce("MSI: not logged in to Mystic Light (" + login + ")"); return false; }

                Result(_setMl.Invoke(_router, new object[] { true, false }));
                string code = Result(_setAction.Invoke(_router, new object[] { 0, r, g, b, 0 }));
                if (code != "SUCCESS") { ReportOnce("MSI: colour command failed (" + code + ")"); return false; }

                _lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                ReportOnce("MSI: colour command threw (" + ex.Message + ")");
                return false;
            }
        }

        // MSI Center stores one pipe-separated record per zone. Follow the board itself.
        internal static int ParseBoard(string data)
        {
            foreach (string record in data.Split('|'))
            {
                var fields = record.Split(',');
                if (fields.Length < 8 || fields[2] != "PCH" || !fields[1].StartsWith("MS-")) continue;
                if (fields[3] == "F" || fields[4] == "0") return 0;
                byte r, g, b;
                if (fields[3] == "T" && byte.TryParse(fields[5], out r) &&
                    byte.TryParse(fields[6], out g) && byte.TryParse(fields[7], out b))
                    return (r << 16) | (g << 8) | b;
            }
            return -1;
        }

        // MS-7C91 SettingData follows the SDK's advertised style order.
        private static readonly string[] BoardStyles = {
            "Off","Rainbow","Meteor","Stack","Breathing","Flashing","Double flashing",
            "Steady","Lightning","CPU temperature","Random","Music","Music","Music",
            "Music","Music","Color ring","Planetary","Double meteor","Energy"
        };

        public static string AnimationStyle(string data)
        {
            int speed, brightness;
            return ParseEffect(data,out speed,out brightness);
        }

        internal static string ParseEffect(string data,out int speed,out int brightness)
        {
            speed=3;
            brightness=5;
            foreach(string record in (data ?? "").Split('|'))
            {
                string[] f=record.Split(',');
                if(f.Length<11 || f[2]!="PCH" || !f[1].StartsWith("MS-7C91_")) continue;
                if(f[3]=="F") return "Off";
                int index,rate,level;
                if(f[3]!="T" || !int.TryParse(f[4],out index) || index<0 ||
                   !int.TryParse(f[9],out rate) || !int.TryParse(f[10],out level)) return "Steady";
                speed=Math.Max(1,Math.Min(3,rate));
                brightness=Math.Max(0,Math.Min(5,level));
                if(index==27) return "Rainbow flashing";
                if(index==28) return "Rainbow double flashing";
                if(index==29) return "Steady";
                return index<BoardStyles.Length ? BoardStyles[index] : "Unsupported";
            }
            return "Steady";
        }

        public static int RainbowSettings(string data)
        {
            int speed, brightness;
            return ParseEffect(data,out speed,out brightness)=="Rainbow" ? speed*10+brightness : 0;
        }

        internal string Style = "Steady";
        internal int Speed=3, Brightness=5;
        public virtual int Read()
        {
            Style="Steady";
            Speed=3;
            Brightness=5;
            try
            {
                using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                using (var key = root.OpenSubKey(@"SOFTWARE\MSI\MSI Center\Component\Mystic Light\LED"))
                {
                    string data = key?.GetValue("SettingData") as string;
                    if (data != null)
                    {
                        Style=ParseEffect(data,out Speed,out Brightness);
                        int current = ParseBoard(data);
                        if (current >= 0) return current;
                    }
                }
            }
            catch (Exception ex) { ReportOnce("MSI: using profile fallback: " + ex.Message); }

            try
            {
                if (!File.Exists(ProfilePath)) return -1;

                string text;
                using (var stream = new FileStream(ProfilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                    text = reader.ReadToEnd();

                int start = text.IndexOf("\"DeviceName\":\"", StringComparison.Ordinal);
                if (start < 0) return -1;
                int end = text.IndexOf("\"DeviceName\":\"", start + 1, StringComparison.Ordinal);
                string device = end < 0 ? text.Substring(start) : text.Substring(start, end - start);

                Match selected = Regex.Match(device, "\"StyleSelectIndex\":(\\d+)");
                if (selected.Success)
                {
                    Match style = Regex.Match(device,
                        "\"StyleIndex\":" + selected.Groups[1].Value + ",[^{]*?\"Color\":\\[\\{\"ColorR\":(\\d+),\"ColorG\":(\\d+),\"ColorB\":(\\d+)");
                    if (style.Success) return Pack(style);
                }

                Match any = Regex.Match(device, "\"Color\":\\[\\{\"ColorR\":(\\d+),\"ColorG\":(\\d+),\"ColorB\":(\\d+)");
                return any.Success ? Pack(any) : -1;
            }
            catch (Exception ex)
            {
                ReportOnce("MSI: could not read profile (" + ex.Message + ")");
                return -1;
            }
        }

        private static int Pack(Match m)
        {
            return (Int32.Parse(m.Groups[1].Value) << 16) | (Int32.Parse(m.Groups[2].Value) << 8) | Int32.Parse(m.Groups[3].Value);
        }

        private string Result(object response)
        {
            return _getResult.Invoke(response, null).ToString();
        }

        private static string BoardSerial()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BaseBoard"))
                    foreach (ManagementObject board in searcher.Get())
                        return (board["SerialNumber"] as string) ?? "";
            }
            catch { }
            return "";
        }

        private void ReportOnce(string message)
        {
            if (message == _lastError) return;
            _lastError = message;
            Log(message);
        }

        private static void Log(string message)
        {
            Console.WriteLine("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
        }
    }
}
