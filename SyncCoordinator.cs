using System;
using System.Threading;

namespace MSI_ASUS_RGB_Bridge
{
    public enum SyncDirection
    {
        MsiToAsus = 1,   // board is the source, GPU follows
        AsusToMsi = 2,   // GPU is the source, board follows
        MsiOnly = 3,     // manual colour goes to the board only
        AsusOnly = 4,    // manual colour goes to the GPU only
    }

    public class SyncCoordinator : IDisposable
    {
        private readonly AsusAuraCOMController _asus = new AsusAuraCOMController();
        private readonly MsiMysticLight _msi = new MsiMysticLight();
        private readonly object _gate = new object();
        private EffectPlayer _player;
        private Thread _loop;
        private volatile bool _running;
        private int _lastSourceColor = -1;
        private int _pendingColor = -1;
        private int _color = -1;

        public SyncDirection Direction { get; private set; } = SyncDirection.MsiToAsus;
        public int PollIntervalMs { get; set; } = 500;

        public bool Initialize()
        {
            Log("ASUS Aura SDK: " + (_asus.IsConnected ? "connected" : "NOT available"));
            if (Direction == SyncDirection.MsiToAsus)
            {
                int board = _msi.Read();
                if (_msi.Style!="Steady") Log("MSI board setting: "+_msi.Style);
                else Log(board < 0 ? "MSI: waiting for a saved Mystic Light colour." : "MSI board setting: " + Hex(board));
                Log("Scanning for ASUS GPU on first write. Allow about 30 seconds for Aura startup.");
                return _asus.IsConnected;
            }
            if (_asus.IsConnected && Direction != SyncDirection.MsiOnly)
            {
                Log("ASUS: scanning devices (the first scan can take up to 30 s)...");
                int current = _asus.Read();
                if (current >= 0) Log("ASUS current colour: " + Hex(current));
                else Log("ASUS: the SDK returned no lights.");
            }

            bool msiReady = _msi.Connect();
            Log("MSI RouterAPI: " + (msiReady ? "connected" : "NOT available"));
            if (!MsiMysticLight.SdkEnabled)
                Log("MSI third-party control is OFF - enable the Mystic Light SDK in MSI Center, or MSI writes will be ignored.");

            return _asus.IsConnected || msiReady;
        }

        public void SetDirection(SyncDirection direction)
        {
            lock (_gate)
            {
                if (direction == SyncDirection.MsiOnly || direction == SyncDirection.AsusToMsi)
                    _asus.Dispose();
                _player = new EffectPlayer();
                _asus.ResetAnimation();
                Direction = direction;
                _lastSourceColor = -1;
                _pendingColor = -1;
            }
            Log("Mode: " + Describe(direction));
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _loop = new Thread(Loop) { IsBackground = true, Name = "sync" };
            _loop.Start();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _loop?.Join(2000);
            _loop = null;
            Log("Sync stopped.");
        }

        private void Loop()
        {
            while (_running)
            {
                try { lock (_gate) { if (_running) Tick(); } }
                catch (Exception ex) { Log("sync error: " + ex.Message); }
                Thread.Sleep(_player.Active ? Math.Max(1,_player.Delay) : PollIntervalMs);
            }
        }

        // Only the source side is polled, so the two ends can never chase each other.
        private void Tick()
        {
            if (Direction == SyncDirection.MsiToAsus)
            {
                int board;
                if (_player.Tick(_msi,_asus,false,out board))
                {
                    _lastSourceColor = -1;
                    return;
                }
                if (board >= 0 && board != _lastSourceColor)
                {
                    if (SetAsus(board)) _lastSourceColor = board;
                }
            }
            else if (Direction == SyncDirection.AsusToMsi)
            {
                int gpu = _asus.Read();
                if (gpu < 0) return;

                // A GPU running an animated effect reports a new colour every poll.
                // Only follow a colour that holds for two polls, otherwise the board strobes.
                if (gpu != _pendingColor)
                {
                    _pendingColor = gpu;
                    return;
                }
                if (gpu == _lastSourceColor) return;

                if (SetMsi(gpu)) _lastSourceColor = gpu;
            }
        }

        // Manual colour: both sides in the mirror modes, one side in MSI-only / ASUS-only.
        public bool SetColor(int rgb)
        {
            lock (_gate)
            {
                bool asus = Direction == SyncDirection.MsiOnly || SetAsus(rgb);
                bool msi = Direction == SyncDirection.AsusOnly || SetMsi(rgb);
                return asus && msi;
            }
        }

        private bool SetAsus(int rgb)
        {
            if (!_asus.IsConnected) { Log("ASUS: no Aura SDK, colour not sent."); return false; }
            if (!_asus.Set(rgb)) return false;
            _color = rgb;
            Log("ASUS <- " + Hex(rgb));
            return true;
        }

        private bool SetMsi(int rgb)
        {
            if (!_msi.SetColor(rgb)) return false;
            _color = rgb;
            Log("MSI  <- " + Hex(rgb));
            return true;
        }

        public string Status()
        {
            if (_player.Active) return "Mode: " + Describe(Direction) + "\nEffect: "+_player.Style;
            return "Mode: " + Describe(Direction) + "\nColour: " + (_color < 0 ? "unknown" : Hex(_color));
        }

        public static string Describe(SyncDirection direction)
        {
            switch (direction)
            {
                case SyncDirection.MsiToAsus: return "1  MSI -> ASUS  (board controls, GPU follows)";
                case SyncDirection.AsusToMsi: return "2  ASUS -> MSI  (GPU controls, board follows)";
                case SyncDirection.MsiOnly: return "3  MSI only     (board only, GPU untouched)";
                default: return "4  ASUS only    (GPU only, board untouched)";
            }
        }

        public static string Hex(int rgb)
        {
            return "0x" + rgb.ToString("X6");
        }

        private static void Log(string message)
        {
            Console.WriteLine("[{0:HH:mm:ss}] {1}", DateTime.Now, message);
        }

        public void Dispose()
        {
            Stop();
            lock (_gate) _asus.Dispose();
        }
    }
}
