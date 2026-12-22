using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RiftKit {
    static class Reticle {
        public static Color ColorOf(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | (rgb & 0xFFFFFF));
        public static void Draw(Graphics g, int id, Sight s, float x, float y, float scale, int alpha = 100) {
            var saved = g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int size = s.Size, gap = s.Gap, t = s.Weight;
            int reach = size + gap;
            float shift = t % 2 == 0 ? -0.5f : 0;
            g.TranslateTransform(shift,shift);
            for (int outline = s.Edge ? 1 : 0; outline >= 0; outline--) {
                var c = Color.FromArgb(alpha * 255 / 100, outline == 1 ? Color.FromArgb(9,11,16) : ColorOf(s.RGB));
                using var brush = new SolidBrush(c);
                using var pen = new Pen(c,t+2*outline) { LineJoin = LineJoin.Round, StartCap=LineCap.Square, EndCap=LineCap.Square };
                void Disc(float r) => g.FillEllipse(brush, -r-outline,-r-outline,2*r+2*outline,2*r+2*outline);
                void Ring(int r) => g.DrawEllipse(pen,-r,-r,2*r,2*r);
                void Line(float x1,float y1,float x2,float y2) => g.DrawLine(pen,x1,y1,x2,y2);
                if (id == 1) Disc(size);
                if (id == 2 || id == 8 || id == 10) Ring(id == 10 ? reach : size);
                if (id == 5) g.DrawPolygon(pen,new[]{ new Point(-size,0),new Point(0,-size),new Point(size,0),new Point(0,size) });
                if (id == 4) {
                    Line(-size,gap,-0.1f,-size+gap);
                    Line(0,-size+gap,size,gap);
                }
                if (s.Dot && id != 1) Disc(Math.Max(1f, t*0.52f));
                var state = g.Save();
                if (id == 3 || id == 11) g.RotateTransform(45);
                for (int i=0; i<4; i++) {
                    if (id == 0 || id == 3 || id == 7 || (id == 9 && i!=3)) Line(gap+0.5f,0,reach,0);
                    if (id == 6 || id == 11) {
                        Line(-reach,-reach,-gap,-reach);
                        Line(-reach,-reach,-reach,-gap);
                    }
                    if (id == 8) Line(reach,0,reach+size,0);
                    if (id == 7) Line(reach+4,0,reach+6,0);
                    if (id == 10) Line(gap,0,reach+4,0);
                    g.RotateTransform(90);
                }
                g.Restore(state);
            }
            g.Restore(saved);
        }
    }

    static class GameWindow {
        const string Client = "FortniteClient-Win64-Shipping";
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr window, out Rectangle rect);
        [DllImport("user32")] static extern bool ClientToScreen(IntPtr window, ref Point point);
        [DllImport("user32")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, Keys key);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        static IntPtr lastWindow;
        static int lastPid;
        static bool lastMatched;
        public static bool Running() {
            var matches = Process.GetProcessesByName(Client);
            foreach (var process in matches) process.Dispose();
            return matches.Length > 0;
        }
        public static Rectangle Bounds() {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || IsIconic(hwnd)) return Rectangle.Empty;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (hwnd != lastWindow || pid != lastPid) {
                lastWindow = hwnd;
                lastPid = pid;
                lastMatched = false;
                try {
                    using var process = Process.GetProcessById(pid);
                    lastMatched = string.Equals(process.ProcessName, Client, StringComparison.OrdinalIgnoreCase);
                } catch (Exception) { return Rectangle.Empty; }
            }
            if (!lastMatched || !GetClientRect(hwnd,out var r) || r.Width < 400 || r.Height < 240) return Rectangle.Empty;
            var p = Point.Empty;
            return ClientToScreen(hwnd,ref p) ? new Rectangle(p,r.Size) : Rectangle.Empty;
        }
    }

    sealed class Layer : Form {
        public Layer() {
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams {
            get {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00080000 | 0x00000080 | 0x00000020; // no activation, layered, tool, mouse-transparent
                return cp;
            }
        }
        [StructLayout(LayoutKind.Sequential, Pack=1)]
        struct Blend { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32",SetLastError=true)]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size, IntPtr src, ref Point origin, uint key, ref Blend blend, uint flags);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr bitmap);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr bitmap);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        public void PlaceSight(Rectangle game, int index, Sight sight, bool show = true) {
            var pos = new Point(game.Left + game.Width/2 - 80,game.Top + game.Height/2 - 80);
            var size = new Size(160,160);
            var origin = Point.Empty;
            Bounds = new Rectangle(pos,size);
            using var bmp = new Bitmap(160,160,PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp)) Reticle.Draw(g,index,sight,80,80,1);
            var hdc = CreateCompatibleDC(IntPtr.Zero);
            var hbm = bmp.GetHbitmap(Color.FromArgb(0));
            var old = SelectObject(hdc,hbm);
            try {
                var blend = new Blend { Alpha = (byte)(sight.Alpha*255/100), Format = 1 };
                if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, hdc, ref origin, 0, ref blend, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            } finally {
                SelectObject(hdc,old);
                DeleteObject(hbm);
                DeleteDC(hdc);
            }
            if (show) Show();
        }
    }

    sealed class Network : IDisposable {
        public static readonly string[] Servers = { "France", "Allemagne", "Royaume-Uni", "Virginie", "Texas", "Oregon", "São Paulo", "Tokyo", "Sydney", "Bahreïn", "Inde" };
        static readonly string[] Sites = { "fr", "de", "gb", "va", "tx", "or", "sao", "tok", "syd", "bah", "mum" };
        public static string Host(int region) => "ping-" + Sites[region] + ".ds.on.epicgames.com";
        [DllImport("wlanapi")] static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi")] static extern uint WlanSetInterface(IntPtr handle, ref Guid device, int op, uint size, ref int value, IntPtr reserved);
        [DllImport("wlanapi")] static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
        IntPtr client;
        Guid wifi;
        public bool Available { get; private set; }
        public string Link { get; private set; } = "Non détecté";
        public bool Active => client != IntPtr.Zero;
        public string LastStatus = "En attente du jeu";
        public void Refresh() {
            Available = false;
            Link = "Hors ligne";
            try {
                var cards = NetworkInterface.GetAllNetworkInterfaces().Where(n =>
                    n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    n.GetIPProperties().GatewayAddresses.Count > 0).ToArray();
                var wireless = cards.FirstOrDefault(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
                if (!Active && wireless != null) Available = Guid.TryParse(wireless.Id, out wifi);
                if (Active) Available = true;
                bool lan = cards.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet);
                Link = Available ? (lan ? "Wi-Fi + Ethernet" : "Wi-Fi") : lan ? "Ethernet" : cards.Length > 0 ? "Autre réseau" : "Hors ligne";
            } catch (Exception) { Link = "Non détecté"; }
        }
        public void Start() {
            if (Active) return;
            Refresh();
            if (!Available) {
                LastStatus = "Aucun Wi-Fi connecté";
                return;
            }
            try {
                uint error = WlanOpenHandle(2,IntPtr.Zero,out _,out client);
                int on = 1;
                if (error == 0) error = WlanSetInterface(client,ref wifi,3,4,ref on,IntPtr.Zero);
                LastStatus = error == 0 ? "Dernière demande acceptée" : "Pilote indisponible • code " + error;
                if (error != 0) Close(false);
            } catch (Exception) {
                LastStatus = "Service Wi-Fi indisponible";
                Close(false);
            }
        }
        void Close(bool release) {
            if (!Active) return;
            int off = 0;
            try {
                if (release) WlanSetInterface(client,ref wifi,3,4,ref off,IntPtr.Zero);
            } finally {
                WlanCloseHandle(client,IntPtr.Zero);
                client = IntPtr.Zero;
            }
        }
        public void Dispose() => Close(true);
    }

    sealed class Session : IDisposable {
        readonly Layer sight = new Layer(), tint = new Layer();
        public readonly Network Net = new Network();
        public readonly Vibrance Dvc = new Vibrance();
        Rectangle last;
        IntPtr registered;
        public bool Dirty = true;
        public bool Focused => !last.IsEmpty;
        public string Warning;
        DateTime nextWifi = DateTime.MinValue;
        public void Sync(IntPtr handle, Options prefs) {
            var bounds = GameWindow.Bounds();
            bool active = !bounds.IsEmpty;
            if (prefs.Wifi && active) {
                if (!Net.Active && DateTime.UtcNow > nextWifi) {
                    Net.Start();
                    nextWifi = DateTime.UtcNow.AddSeconds(20);
                }
            } else if (Net.Active) {
                Net.Dispose();
                nextWifi = DateTime.MinValue;
            }
            if (last == bounds && !Dirty) return;
            bool shortcuts = active && (prefs.Consent || prefs.DisplayConsent) && prefs.Hotkeys;
            if (shortcuts && registered == IntPtr.Zero) {
                registered = handle;
                bool first = !prefs.Consent || GameWindow.RegisterHotKey(handle,901,0x4003,Keys.F8);
                bool second = !prefs.DisplayConsent || GameWindow.RegisterHotKey(handle,902,0x4003,Keys.F9);
                if (!first || !second) Warning = "Raccourci déjà utilisé par Windows ou une autre application.";
            } else if (!shortcuts) Release();
            bool colorChanged = false;
            bool colors = active && prefs.DisplayConsent && prefs.Colors;
            Dvc.Sync(bounds,colors,prefs.VibranceLevel);
            if (colors && prefs.Opacity>0) {
                tint.Bounds = bounds;
                tint.BackColor = Reticle.ColorOf(prefs.Tint);
                tint.Opacity = prefs.Opacity/100.0;
                if (!tint.Visible) {
                    tint.Show();
                    colorChanged = true;
                }
            } else if (tint.Visible) tint.Hide();
            if (active && prefs.Consent && prefs.Overlay) {
                if (colorChanged && sight.Visible) sight.Hide();
                sight.PlaceSight(bounds,prefs.Selected,prefs.Sights[prefs.Selected]);
            } else if (sight.Visible) sight.Hide();
            last = bounds;
            Dirty = false;
        }
        void Release() {
            if (registered == IntPtr.Zero) return;
            GameWindow.UnregisterHotKey(registered,901);
            GameWindow.UnregisterHotKey(registered,902);
            registered = IntPtr.Zero;
        }
        public void Dispose() {
            Dvc.Dispose();
            Release();
            sight.Dispose();
            tint.Dispose();
            Net.Dispose();
        }
    }
}
