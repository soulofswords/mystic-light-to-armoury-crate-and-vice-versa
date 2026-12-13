using System;

namespace MSI_ASUS_RGB_Bridge
{
    class Program
    {
        static SyncCoordinator _coordinator;

        static void Main(string[] args)
        {
            Console.Title = "MSI-ASUS RGB Bridge";
            Console.WriteLine("MSI Mystic Light  <->  ASUS Aura   RGB bridge");
            Console.WriteLine();

            if (HasFlag(args, "--help") || HasFlag(args, "-h")) { PrintHelp(); return; }
            if (HasFlag(args, "--test-msi")) { TestMsi(); return; }

            string oneShot = OptionValue(args, "--setrgb");
            int rgb = 0;
            if (oneShot != null && !ParseHexColor(oneShot, out rgb))
            {
                Console.WriteLine("Bad colour: " + oneShot + "   (expected RRGGBB, e.g. FF0000)");
                return;
            }

            SyncDirection direction;
            string requested = OptionValue(args, "-d");
            if (requested == null) requested = OptionValue(args, "--direction");

            if (requested != null)
            {
                if (!TryParseDirection(requested, out direction))
                {
                    Console.WriteLine("Unknown direction: " + requested);
                    PrintHelp();
                    return;
                }
            }
            else if (oneShot != null)
            {
                direction = SyncDirection.MsiToAsus;      // no mode given: send to both sides
            }
            else
            {
                direction = AskDirection();
            }

            if (direction==SyncDirection.AsusToMsi && oneShot==null)
            {
                StartReverse();
                return;
            }
            if(direction!=SyncDirection.MsiOnly && !AuraSetup.ConsoleSetup()) { Environment.ExitCode=1; return; }
            bool created;
            using (var session=new System.Threading.Mutex(false,@"Local\MSI_ASUS_RGB_CrossBrand",out created))
            {
                if(!created || System.Diagnostics.Process.GetProcessesByName("CrossBrand").Length>0)
                {
                    Console.WriteLine("Quit the running bridge before switching controllers.");
                    Environment.ExitCode=1;
                    return;
                }
                Run(args,direction,oneShot,rgb);
            }
        }

        static void Run(string[] args, SyncDirection direction,string oneShot,int rgb)
        {
            _coordinator = new SyncCoordinator();
            _coordinator.SetDirection(direction);
            string interval = OptionValue(args, "-i");
            int pollMs;
            if (interval != null && int.TryParse(interval, out pollMs))
                _coordinator.PollIntervalMs = Math.Max(16, pollMs);

            if (oneShot != null)
            {
                if (!_coordinator.Initialize() || !_coordinator.SetColor(rgb)) Environment.ExitCode = 1;
                _coordinator.Dispose();
                return;
            }

            if (!_coordinator.Initialize())
            {
                Console.WriteLine();
                Console.WriteLine("Required lighting controller unavailable.");
                _coordinator.Dispose();
                return;
            }

            _coordinator.Start();

            Console.WriteLine();
            PrintInteractiveHelp();
            RunCommandLoop();

            _coordinator.Dispose();
            Console.WriteLine("Bridge stopped.");
        }

        static void StartReverse()
        {
            string path=System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,@"..\CrossBrand\CrossBrand.exe"));
            if (!System.IO.File.Exists(path))
            {
                Console.WriteLine("Build CrossBrand with build_cross.bat or extract the entire release ZIP.");
                Environment.ExitCode=1;
                return;
            }
            Console.WriteLine("Opening Armoury Crate -> MSI motherboard in a separate window.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path,"type:MSI_MB")
                { UseShellExecute=true, WorkingDirectory=System.IO.Path.GetDirectoryName(path) });
        }

        static SyncDirection AskDirection()
        {
            Console.WriteLine("Choose a mode:");
            Console.WriteLine();
            Console.WriteLine("  1  MSI -> ASUS   board is the source, GPU follows it");
            Console.WriteLine("  2  ASUS -> MSI   Aura Sync effects control the MSI board");
            Console.WriteLine("  3  MSI only      board only, GPU left alone");
            Console.WriteLine("  4  ASUS only     GPU only, board left alone");
            Console.WriteLine();

            while (true)
            {
                Console.Write("Press 1, 2, 3 or 4: ");
                string input = Console.ReadLine();
                if (input == null) { Console.WriteLine(); Environment.Exit(0); }   // no stdin: do not spin

                SyncDirection picked;
                if (TryParseDirection(input, out picked)) return picked;
                Console.WriteLine("Please type 1, 2, 3 or 4.");
            }
        }

        static void RunCommandLoop()
        {
            while (true)
            {
                Console.Write("> ");
                string input = Console.ReadLine();
                if (input == null) break;                 // stdin closed: quit instead of burning CPU
                if (string.IsNullOrWhiteSpace(input)) continue;

                string[] parts = input.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                string cmd = parts[0].ToLower();

                try
                {
                    SyncDirection direction;
                    int rgb;
                    switch (cmd)
                    {
                        case "1":
                        case "2":
                        case "3":
                        case "4":
                            TryParseDirection(cmd, out direction);
                            if(direction==SyncDirection.AsusToMsi)
                            {
                                _coordinator.Dispose();
                                StartReverse();
                                return;
                            }
                            _coordinator.SetDirection(direction);
                            break;

                        case "c":
                            if (parts.Length < 2 || !ParseHexColor(parts[1], out rgb))
                                Console.WriteLine("Usage: c RRGGBB   (e.g. c FF0000)");
                            else
                                _coordinator.SetColor(rgb);
                            break;

                        case "s":
                            Console.WriteLine(_coordinator.Status());
                            break;

                        case "h":
                        case "help":
                        case "?":
                            PrintInteractiveHelp();
                            break;

                        case "q":
                        case "quit":
                        case "exit":
                            return;

                        default:
                            Console.WriteLine("Unknown command: " + cmd + ". Type h for help.");
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Error: " + ex.Message);
                }
            }
        }

        static void TestMsi()
        {
            Console.WriteLine("=== MSI diagnostic ===");
            Console.WriteLine();

            var msi = new MsiMysticLight();
            Console.WriteLine("RouterAPI     : " + (msi.Connect() ? "connected" : "NOT available"));
            Console.WriteLine("SDK enabled   : " + (MsiMysticLight.SdkEnabled ? "yes" : "NO  <-- enable the Mystic Light SDK in MSI Center"));

            int current = msi.Read();
            Console.WriteLine("Board colour  : " + (current < 0 ? "unknown (no Mystic Light profile)" : SyncCoordinator.Hex(current)));

            if (!MsiMysticLight.SdkEnabled)
            {
                Console.WriteLine();
                Console.WriteLine("Skipping the write test: with third-party control off MSI Center ignores every command.");
                return;
            }

            Console.WriteLine();
            Console.WriteLine("Write test    : setting white");
            Console.WriteLine("Result        : " + (msi.SetColor(0xFFFFFF) ? "OK" : "FAILED (see log above)"));
        }

        static bool TryParseDirection(string text, out SyncDirection direction)
        {
            switch (text.Trim().ToLower())
            {
                case "1": case "msi2asus": case "msi-asus": direction = SyncDirection.MsiToAsus; return true;
                case "2": case "asus2msi": case "asus-msi": direction = SyncDirection.AsusToMsi; return true;
                case "3": case "msi": direction = SyncDirection.MsiOnly; return true;
                case "4": case "asus": direction = SyncDirection.AsusOnly; return true;
                default: direction = SyncDirection.MsiToAsus; return false;
            }
        }

        static bool ParseHexColor(string text, out int rgb)
        {
            string value = text.Trim();
            if (value.StartsWith("#")) value = value.Substring(1);
            else if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) value = value.Substring(2);
            rgb = 0;
            return value.Length > 0 && value.Length <= 6
                && int.TryParse(value, System.Globalization.NumberStyles.HexNumber, null, out rgb);
        }

        static bool HasFlag(string[] args, string flag)
        {
            foreach (string arg in args)
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string OptionValue(string[] args, string option)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        static void PrintInteractiveHelp()
        {
            Console.WriteLine("Commands:");
            Console.WriteLine("  1 2 3 4      switch mode (1 MSI->ASUS, 2 ASUS->MSI, 3 MSI only, 4 ASUS only)");
            Console.WriteLine("  c <RRGGBB>   send a colour, e.g. c FF0000");
            Console.WriteLine("  s            show mode and last colour");
            Console.WriteLine("  q            quit");
            Console.WriteLine();
        }

        static void PrintHelp()
        {
            Console.WriteLine("Usage: MSI_ASUS_RGB_Bridge.exe [options]");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  -d <1|2|3|4>     1 MSI->ASUS, 2 ASUS->MSI, 3 MSI only, 4 ASUS only (default: ask)");
            Console.WriteLine("  -i <ms>          poll interval in ms (default 40)");
            Console.WriteLine("  --setrgb <hex>   send one colour and exit, e.g. --setrgb FF0000");
            Console.WriteLine("  --test-msi       report MSI RouterAPI / SDK state and exit");
            Console.WriteLine("  -h, --help       this help");
        }
    }
}
