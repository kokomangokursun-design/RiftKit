using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace RiftKit {
    partial class Dashboard : Form {
        const int W = 1140, H = 740;
        static Color C(int rgb) => Reticle.ColorOf(rgb);
        static readonly Color Ink = Ui.Ink, Grey = Ui.Grey, Soft = Ui.Soft, Blue = Ui.Blue, Red = Ui.Red, Green = Ui.Green;
        readonly Image gameplay, logo;
        readonly Stream photoStream, logoStream;
        float divider = 0.5f;
        Graphics g;
        readonly float scale;
        readonly bool previewMode;
        readonly Session session = new Session();
        Motion motion = new Motion();
        readonly Timer animator = new Timer { Interval = 15 };
        readonly Stopwatch clock = new Stopwatch();
        DriverState driver;
        string nvidiaError, dvcError;
        int desktopLevel = -1;
        string colorDriver = "GPU";
        bool videoTab;
        void ReadGpu() {
            try {
                using var gpu = new TextureProfile();
                driver = gpu.Read();
                nvidiaError = null;
            } catch (Exception ex) {
                driver = null;
                nvidiaError = ex.Message;
            }
            try {
                var levels = Vibrance.Read(Screen.PrimaryScreen.DeviceName);
                desktopLevel = levels.Percent;
                colorDriver = levels.Amd ? "AMD" : "NVIDIA";
                dvcError = null;
            } catch (Exception ex) {
                desktopLevel = -1;
                dvcError = ex.Message;
            }
        }
        readonly Potato potato = new Potato();
        readonly Timer monitor = new Timer { Interval = 300 };
        readonly Timer save = new Timer { Interval = 360 };
        readonly Timer fade = new Timer { Interval = 2800 };
        readonly NotifyIcon tray;
        Options prefs;
        Video config;
        List<Backup> history = new List<Backup>();
        string videoError, backupError, notice, lastNotice;
        DateTime nextUpdate;
        int page, background, undoIndex;
        bool inGame, pending, closed, actualSize;
        Sight Current => prefs.Sights[prefs.Selected];
        class Spot {
            public RectangleF Rect;
            public Action Click;
            public Action<float> Drag;
        }
        readonly List<Spot> spots = new List<Spot>();
        PointF pointer = new PointF(-1, -1);
        Spot sliding;
        RectangleF pressed, hover;
        bool moving;
        Point start;
        public Dashboard(bool preview = false) {
            previewMode = preview;
            motion.Instant = preview;
            Text = "RiftKit V4  •  Fortnite";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            var area = Screen.PrimaryScreen.WorkingArea;
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) {
                scale = preview ? 1f : Math.Min(Math.Max(1, screen.DpiX / 96), Math.Min((area.Width - 20f) / W, (area.Height - 18f) / H));
            }
            ClientSize = new Size((int)Math.Ceiling(W * scale), (int)Math.Ceiling(H * scale));
            BackColor = Ui.Canvas;
            DoubleBuffered = true;
            KeyPreview = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var assembly = Assembly.GetExecutingAssembly();
            photoStream = assembly.GetManifestResourceStream("Jeu");
            gameplay = Image.FromStream(photoStream);
            logoStream = assembly.GetManifestResourceStream("Logo");
            logo = Image.FromStream(logoStream);
            prefs = preview ? new Options() : Options.Load();
            ReadGpu();
            RefreshData();
            animator.Tick += (s, e) => {
                float dt = (float)Math.Min(0.05, clock.Elapsed.TotalSeconds);
                clock.Restart();
                motion.Step(dt);
                Invalidate();
            };
            if (preview) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Ouvrir RiftKit", null, (s, e) => RestoreWindow());
            menu.Items.Add("Quitter", null, (s, e) => Close());
            tray = new NotifyIcon { Icon = Icon, Text = Text, ContextMenuStrip = menu };
            tray.MouseClick += (s, e) => {
                if (e.Button == MouseButtons.Left) RestoreWindow();
            };
            monitor.Tick += (s, e) => Tick();
            save.Tick += (s, e) => FlushSettings();
            fade.Tick += (s, e) => {
                fade.Stop();
                notice = null;
                Invalidate();
            };
            Activated += (s, e) => {
                if (DateTime.UtcNow > nextUpdate) RefreshData();
            };
            Shown += (s, e) => {
                var warm = new Timer { Interval = 250 };
                warm.Tick += (o, a) => {
                    warm.Stop();
                    warm.Dispose();
                    WarmUp();
                };
                warm.Start();
            };
            monitor.Start();
        }
        void RefreshData() {
            try {
                config = Video.Read();
                videoError = null;
            } catch (Exception ex) {
                config = null;
                videoError = ex.Message;
            }
            try {
                history = Backup.List();
                backupError = null;
                undoIndex = Math.Min(Math.Max(0, history.Count - 1), undoIndex);
            } catch (Exception ex) {
                history.Clear();
                backupError = ex.Message;
            }
            session.Net.Refresh();
            inGame = GameWindow.Running();
            nextUpdate = DateTime.UtcNow.AddSeconds(8);
            Invalidate();
        }
        void Tick() {
            if (closed) return;
            bool visible = Visible && WindowState != FormWindowState.Minimized;
            bool needsGame = prefs.Wifi || prefs.Colors || prefs.Overlay || (prefs.Hotkeys && (prefs.Consent || prefs.DisplayConsent));
            int interval = needsGame ? (session.Focused ? 180 : 700) : (visible ? 2000 : 10000);
            if (monitor.Interval != interval) monitor.Interval = interval;
            if (needsGame || session.Dirty) {
                try { session.Sync(Handle, prefs); }
                catch (Exception ex) {
                    monitor.Stop();
                    session.Dispose();
                    Inform("Session suspendue. Relance RiftKit.\n" + ex.Message);
                    return;
                }
            }
            if (visible && DateTime.UtcNow >= nextUpdate) {
                nextUpdate = DateTime.UtcNow.AddSeconds(8);
                bool now = GameWindow.Running();
                if (now != inGame) RefreshData();
                else if (page == 4) {
                    session.Net.Refresh();
                    Invalidate();
                }
            }
        }
        void Change() {
            pending = true;
            session.Dirty = true;
            save.Stop();
            save.Start();
            monitor.Interval = 230;
            Invalidate();
        }
        void FlushSettings() {
            save.Stop();
            if (!pending) return;
            try {
                prefs.Save();
                pending = false;
            } catch (Exception ex) { Inform("Préférences non enregistrées :\n" + ex.Message); }
        }
        void Overlay(bool crosshair) {
            if (!crosshair && !prefs.DisplayConsent) {
                if (!Ask(@"La saturation du pilote AMD ou NVIDIA change les couleurs de tout l’écran où se trouve Fortnite, seulement quand le jeu est actif. La valeur précédente est mémorisée et restaurée à la perte du focus.

En cas d’arrêt forcé : reviens dans Couleurs et choisis Restaurer. Une teinte facultative utilise une superposition Windows. Vérifie les règles des tournois.

Autoriser les couleurs et le raccourci Ctrl + Alt + F9 ?")) return;
                prefs.DisplayConsent = true;
            }
            if (crosshair && !prefs.Consent) {
                if (!Ask("Ces superpositions Windows restent externes au jeu. Utilise le mode fenêtré sans bordure.\n\nEpic ne garantit pas la compatibilité des outils tiers. Vérifie les règles de ton mode de jeu ou tournoi avant utilisation.\n\nAutoriser les superpositions ?")) return;
                prefs.Consent = true;
            }
            if (crosshair) prefs.Overlay = !prefs.Overlay;
            else prefs.Colors = !prefs.Colors;
            Change();
        }
        void Minimize() {
            if (prefs.Tray) {
                tray.Visible = true;
                Hide();
            } else WindowState = FormWindowState.Minimized;
        }
        void RestoreWindow() {
            Show();
            WindowState = FormWindowState.Normal;
            tray.Visible = false;
            Activate();
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x0312 && prefs != null && prefs.Hotkeys && !GameWindow.Bounds().IsEmpty) {
                if (m.WParam.ToInt32() == 901 && prefs.Consent) Overlay(true);
                if (m.WParam.ToInt32() == 902 && prefs.DisplayConsent) Overlay(false);
                Tick();
            }
            base.WndProc(ref m);
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            FlushSettings();
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !closed) {
                closed = true;
                runningTest = false;
                animator.Dispose();
                monitor.Dispose();
                save.Dispose();
                fade.Dispose();
                tray?.Dispose();
                session.Dispose();
                gameplay?.Dispose();
                photoStream?.Dispose();
                logo?.Dispose();
                logoStream?.Dispose();
            }
            base.Dispose(disposing);
        }
        void Go(int target) {
            if (target != page) {
                motion.Set("page", 0);
                motion.Forget("hv");
            }
            page = target;
            if (target == 2) {
                videoTab = false;
                diagnosticTab = false;
            }
            notice = null;
            hover = RectangleF.Empty;
            Invalidate();
            LoadData(target == 2 || target == 3 || target == 5, target == 2, target == 4 || target == 5 || target == 2);
        }
        int loadVersion;
        static readonly object gpuLock = new object();
        void LoadData(bool gpu, bool log, bool refresh) {
            if (previewMode) return;
            int version = ++loadVersion;
            System.Threading.Tasks.Task.Run(() => {
                DriverState d = null;
                string nError = null, dError = null, driverName = null;
                int level = -1;
                LastSession last = null;
                if (gpu) {
                    lock (gpuLock) {
                        try {
                            using var profile = new TextureProfile();
                            d = profile.Read();
                        } catch (Exception ex) { nError = ex.Message; }
                        try {
                            var levels = Vibrance.Read(Screen.PrimaryScreen.DeviceName);
                            level = levels.Percent;
                            driverName = levels.Amd ? "AMD" : "NVIDIA";
                        } catch (Exception ex) { dError = ex.Message; }
                    }
                }
                if (log) last = LastSession.Read();
                return new Action(() => {
                    if (closed || version != loadVersion) return;
                    if (gpu) {
                        driver = d;
                        nvidiaError = nError;
                        desktopLevel = level;
                        dvcError = dError;
                        if (driverName != null) colorDriver = driverName;
                    }
                    if (log) lastGame = last;
                    if (refresh) RefreshData();
                    Invalidate();
                });
            }).ContinueWith(task => {
                if (task.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || closed || !IsHandleCreated) return;
                try { BeginInvoke(task.Result); } catch (InvalidOperationException) { }
            });
        }
        // Prépare les ombres et images de toutes les pages pour un premier affichage instantané.
        void WarmUp() {
            if (closed || previewMode) return;
            var keepMotion = motion;
            int keepPage = page;
            bool keepVideo = videoTab, keepDiagnostic = diagnosticTab;
            var keepPointer = pointer;
            motion = new Motion { Instant = true };
            pointer = new PointF(-1, -1);
            try {
                using var bmp = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var surface = Graphics.FromImage(bmp);
                foreach (var (p, v, d) in new[] { (1, false, false), (2, false, false), (2, true, false), (2, false, true), (3, false, false), (4, false, false), (5, false, false), (6, false, false), (0, false, false) }) {
                    page = p;
                    videoTab = v;
                    diagnosticTab = d;
                    PaintView(surface);
                }
            } finally {
                motion = keepMotion;
                page = keepPage;
                videoTab = keepVideo;
                diagnosticTab = keepDiagnostic;
                pointer = keepPointer;
                Invalidate();
            }
        }
        void Toast(string text) {
            notice = text;
            lastNotice = text;
            fade.Stop();
            fade.Start();
            Invalidate();
        }
        bool Ask(string text) => MessageBox.Show(this, text, "RiftKit   •   Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        void Inform(string text) => MessageBox.Show(this, text, "RiftKit   •   Fortnite", MessageBoxButtons.OK, MessageBoxIcon.Information);
        void Launch() {
            try {
                if (GameWindow.Running()) {
                    Toast("Fortnite est déjà ouvert.");
                    return;
                }
                Process.Start(new ProcessStartInfo("com.epicgames.launcher://apps/Fortnite?action=launch&silent=true") { UseShellExecute = true });
                Toast("Demande envoyée à Epic Games.");
            } catch (Exception) { Inform("Ouvre Fortnite depuis ta bibliothèque Epic Games."); }
        }

        // ---------- interactions ----------
        bool Hit(RectangleF rect, Action click, Action<float> drag = null) {
            spots.Add(new Spot { Rect = rect, Click = click, Drag = drag });
            return rect.Contains(pointer);
        }
        Spot Find() => spots.LastOrDefault(s => s.Rect.Contains(pointer));
        float Hover(RectangleF rect, bool over) => motion.Value("hv" + rect.X + "," + rect.Y + "," + rect.Width, over ? 1 : 0, 20);
        bool IsPressed(RectangleF rect) => pressed == rect && rect.Contains(pointer);
        protected override void OnMouseMove(MouseEventArgs e) {
            pointer = new PointF(e.X / scale, e.Y / scale);
            if (moving) {
                Location = new Point(Cursor.Position.X - start.X, Cursor.Position.Y - start.Y);
                return;
            }
            if (sliding != null) {
                sliding.Drag(pointer.X);
                Invalidate();
                return;
            }
            var hit = Find();
            var rect = hit?.Rect ?? RectangleF.Empty;
            if (rect != hover) {
                Cursor = hit == null ? Cursors.Default : Cursors.Hand;
                hover = rect;
                Invalidate();
            }
        }
        protected override void OnMouseLeave(EventArgs e) {
            pointer = new PointF(-1, -1);
            hover = RectangleF.Empty;
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            pointer = new PointF(e.X / scale, e.Y / scale);
            var item = Find();
            if (item == null) {
                if (pointer.Y < 84) {
                    moving = true;
                    start = e.Location;
                    Capture = true;
                }
                return;
            }
            if (item.Drag != null) {
                sliding = item;
                Capture = true;
                item.Drag(pointer.X);
            } else pressed = item.Rect;
            Invalidate();
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            var hit = Find();
            var call = pressed;
            pressed = RectangleF.Empty;
            moving = false;
            sliding = null;
            Capture = false;
            if (e.Button == MouseButtons.Left && hit != null && call == hit.Rect) {
                try { hit.Click?.Invoke(); }
                catch (Exception ex) { Inform(ex.Message); }
            }
            Invalidate();
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) Go(0);
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7) Go(e.KeyCode - Keys.D1);
            if (page < 2 && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) Cycle(e.KeyCode == Keys.Left ? -1 : 1);
            base.OnKeyDown(e);
        }

        // ---------- rendu ----------
        protected override void OnPaint(PaintEventArgs e) => PaintView(e.Graphics);
        Bitmap backdrop;
        void PaintView(Graphics graphics) {
            int pw = (int)Math.Ceiling(W * scale), ph = (int)Math.Ceiling(H * scale);
            if (backdrop == null || backdrop.Width != pw || backdrop.Height != ph) {
                backdrop?.Dispose();
                backdrop = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var bg = Graphics.FromImage(backdrop);
                bg.ScaleTransform(scale, scale);
                bg.SmoothingMode = SmoothingMode.AntiAlias;
                g = bg;
                Backdrop();
            }
            g = graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(backdrop, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            motion.Busy = false;
            var state = g.Save();
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            spots.Clear();
            Frame();
            float enter = motion.Value("page", 1f, 11f);
            var content = g.Save();
            pageOffset = (1 - enter) * 16;
            g.TranslateTransform(0, pageOffset);
            switch (page) {
                case 0: Home(); break;
                case 1: Studio(); break;
                case 2: GraphicsPage(); break;
                case 3: ColorPage(); break;
                case 4: NetworkPage(); break;
                case 5: HistoryPage(); break;
                case 6: Settings(); break;
            }
            g.Restore(content);
            pageOffset = 0;
            if (enter < 0.995f) {
                using var veil = new SolidBrush(Ui.Alpha(Ui.Canvas, (int)((1 - enter) * 255)));
                g.FillRectangle(veil, 244, 86, W - 244, H - 86);
            }
            ToastLayer();
            g.Restore(state);
            if (previewMode || motion.Instant) return;
            if (motion.Busy) {
                if (!animator.Enabled) {
                    clock.Restart();
                    animator.Start();
                }
            } else if (animator.Enabled) animator.Stop();
        }
        void ToastLayer() {
            float shown = motion.Value("toast", notice != null ? 1 : 0, 14);
            if (shown < 0.02f || lastNotice == null) return;
            var font = Ui.Font(14, 600);
            float width = Math.Min(620, g.MeasureString(lastNotice, font, 2000, StringFormat.GenericTypographic).Width + 56);
            float x = 686 - width / 2, y = 662 + (1 - shown) * 16;
            Shadowed(x, y, width, 46, 23, 60, 14, 6);
            Fill(x, y, width, 46, 23, Ui.Alpha(Ink, (int)(238 * shown)));
            Txt(lastNotice, x + 22, y, width - 44, 46, 14, 600, Ui.Alpha(Color.White, (int)(255 * shown)), 1);
        }

        // ---------- primitives ----------
        void Txt(string text, float x, float y, float w, float h, float size, int weight, Color color, int align = 0, bool wrap = false) {
            using var brush = new SolidBrush(color);
            using var format = new StringFormat(StringFormat.GenericTypographic) {
                Alignment = (StringAlignment)align,
                LineAlignment = wrap ? StringAlignment.Near : StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = wrap ? 0 : StringFormatFlags.NoWrap
            };
            g.DrawString(text ?? "", Ui.Font(size, weight), brush, new RectangleF(x, y, w, h), format);
        }
        float Measure(string text, float size, int weight) => g.MeasureString(text, Ui.Font(size, weight), 4000, StringFormat.GenericTypographic).Width;
        void Fill(float x, float y, float w, float h, float r, Color color) {
            using var path = Ui.Round(new RectangleF(x, y, w, h), r);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }
        void Stroke(float x, float y, float w, float h, float r, Color color, float width = 1) {
            using var path = Ui.Round(new RectangleF(x + width / 2, y + width / 2, w - width, h - width), r);
            using var pen = new Pen(color, width);
            g.DrawPath(pen, path);
        }
        void Shadowed(float x, float y, float w, float h, int r, int strength, int blur, int dy, Color? tint = null) {
            var bmp = Ui.Shadow((int)Math.Round(w), (int)Math.Round(h), r, strength, blur, dy, tint ?? Ui.Rgb(0x10204A), out int m);
            var mode = g.InterpolationMode;
            var offset = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(bmp, new Rectangle((int)Math.Round(x - m), (int)Math.Round(y - m), bmp.Width, bmp.Height));
            g.InterpolationMode = mode;
            g.PixelOffsetMode = offset;
        }
        void Card(float x, float y, float w, float h, int r = 20, Color? fill = null, float lift = 0) {
            Shadowed(x, y, w, h, r, 40, 12, 8);
            y -= lift * 3;
            Shadowed(x, y, w, h, r, 18, 2, 1);
            Fill(x, y, w, h, r, fill ?? Color.White);
            Stroke(x, y, w, h, r, Color.FromArgb(14, 16, 32, 72));
        }
        void Dot(float x, float y, float r, Color c) {
            using var b = new SolidBrush(c);
            g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r);
        }
        void Ring(float x, float y, float r, Color c, float width) {
            using var p = new Pen(c, width);
            g.DrawEllipse(p, x - r, y - r, 2 * r, 2 * r);
        }
        void Rule(float x, float y, float width, Color? color = null) {
            using var p = new Pen(color ?? Ui.Line);
            g.DrawLine(p, x, y, x + width, y);
        }
        void Clip(float x, float y, float w, float h, float r, Action draw) {
            using var path = Ui.Round(new RectangleF(x, y, w, h), r);
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            draw();
            g.Restore(state);
        }
        readonly Dictionary<string, Bitmap> photos = new Dictionary<string, Bitmap>();
        void Photo(float x, float y, float w, float h, ImageAttributes attributes = null, float focusY = 0.5f, string variant = "") {
            int pw = (int)Math.Ceiling(w * scale), ph = (int)Math.Ceiling(h * scale);
            string key = pw + "x" + ph + "@" + focusY + variant;
            if (!photos.TryGetValue(key, out var cached)) {
                if (photos.Count > 24) {
                    foreach (var old in photos.Values) old.Dispose();
                    photos.Clear();
                }
                float factor = Math.Max((float)pw / gameplay.Width, (float)ph / gameplay.Height);
                float sw = pw / factor, sh = ph / factor;
                float sx = (gameplay.Width - sw) / 2, sy = (gameplay.Height - sh) * focusY;
                cached = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var pg = Graphics.FromImage(cached)) {
                    pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    var dest = new Rectangle(0, 0, pw, ph);
                    if (attributes == null) pg.DrawImage(gameplay, dest, sx, sy, sw, sh, GraphicsUnit.Pixel);
                    else pg.DrawImage(gameplay, dest, sx, sy, sw, sh, GraphicsUnit.Pixel, attributes);
                }
                photos[key] = cached;
            }
            var state = g.Save();
            g.ResetTransform();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImageUnscaled(cached, (int)Math.Round(x * scale), (int)Math.Round((y + pageOffset) * scale));
            g.Restore(state);
        }
        float pageOffset;
        void IconAt(string name, float x, float y, float size, Color color, float stroke = 1.9f) {
            var state = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(size / 24, size / 24);
            using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            void PathOf(params float[] xy) {
                var pts = new PointF[xy.Length / 2];
                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[2 * i], xy[2 * i + 1]);
                g.DrawLines(pen, pts);
            }
            void Circle(float cx, float cy, float r) => g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
            switch (name) {
                case "home":
                    PathOf(3, 11, 12, 3.5f, 21, 11);
                    PathOf(5.5f, 9.5f, 5.5f, 20, 18.5f, 20, 18.5f, 9.5f);
                    PathOf(10, 20, 10, 14.5f, 14, 14.5f, 14, 20);
                    break;
                case "target":
                    Circle(12, 12, 8);
                    PathOf(12, 1.5f, 12, 7);
                    PathOf(12, 17, 12, 22.5f);
                    PathOf(1.5f, 12, 7, 12);
                    PathOf(17, 12, 22.5f, 12);
                    Dot(12, 12, 1.6f, color);
                    break;
                case "bolt": PathOf(13.5f, 2, 4, 13.5f, 11, 13.5f, 10, 22, 20, 10, 13, 10, 13.5f, 2); break;
                case "tint":
                    Circle(12, 8.5f, 5.5f);
                    Circle(7.5f, 15.5f, 5.5f);
                    Circle(16.5f, 15.5f, 5.5f);
                    break;
                case "wifi":
                    foreach (int r in new[] { 5, 10, 15 }) g.DrawArc(pen, 12 - r, 20 - r, 2 * r, 2 * r, 228, 84);
                    Dot(12, 20, 1.7f, color);
                    break;
                case "history":
                    g.DrawArc(pen, 3, 3, 18, 18, 216, 318);
                    PathOf(3, 3.5f, 3, 9, 8.5f, 9);
                    PathOf(12, 7.5f, 12, 12, 15, 14);
                    break;
                case "settings":
                    PathOf(3, 7, 6, 7);
                    Circle(9, 7, 2.7f);
                    PathOf(12, 7, 21, 7);
                    PathOf(3, 17, 12, 17);
                    Circle(15, 17, 2.7f);
                    PathOf(18, 17, 21, 17);
                    break;
                case "check": PathOf(5, 12.5f, 10, 17.5f, 19.5f, 7); break;
                case "right": PathOf(9, 5, 16, 12, 9, 19); break;
                case "left": PathOf(15, 5, 8, 12, 15, 19); break;
                case "arrow":
                    PathOf(4, 12, 20, 12);
                    PathOf(14, 6, 20, 12, 14, 18);
                    break;
                case "up":
                    PathOf(6, 18, 18, 6);
                    PathOf(8, 6, 18, 6, 18, 16);
                    break;
                case "close":
                    PathOf(6, 6, 18, 18);
                    PathOf(6, 18, 18, 6);
                    break;
                case "min": PathOf(6, 12, 18, 12); break;
                case "play":
                    using (var fillBrush = new SolidBrush(color)) g.FillPolygon(fillBrush, new[] { new PointF(8, 5), new PointF(19, 12), new PointF(8, 19) });
                    break;
                case "info":
                    Circle(12, 12, 9);
                    PathOf(12, 11, 12, 16.5f);
                    Dot(12, 7.6f, 1.2f, color);
                    break;
                case "plus":
                    PathOf(5, 12, 19, 12);
                    PathOf(12, 5, 12, 19);
                    break;
                case "keyboard":
                    using (var path = Ui.Round(new RectangleF(2.5f, 6, 19, 12), 2.5f)) g.DrawPath(pen, path);
                    PathOf(7, 14.5f, 17, 14.5f);
                    break;
                case "shield":
                    PathOf(12, 3, 19.5f, 6, 19.5f, 12, 12, 21, 4.5f, 12, 4.5f, 6, 12, 3);
                    break;
                case "code":
                    PathOf(8, 7, 3, 12, 8, 17);
                    PathOf(16, 7, 21, 12, 16, 17);
                    break;
            }
            g.Restore(state);
        }

        // ---------- composants ----------
        void Primary(string title, float x, float y, float w, float h, Action click, string icon = null) {
            var rect = new RectangleF(x, y, w, h);
            bool over = Hit(rect, click);
            float hv = Hover(rect, over);
            bool down = IsPressed(rect);
            float inset = down ? 1.5f : 0;
            Shadowed(x, y, w, h, (int)(h / 3.2f), 70, 8, 5, Ui.Rgb(0x0A5BD6));
            Fill(x + inset, y + inset, w - 2 * inset, h - 2 * inset, h / 3.2f, Ui.Mix(Blue, Ui.BlueDeep, down ? .6f : .25f * hv));
            float textW = Measure(title, 15, 600);
            float total = textW + (icon != null ? 26 : 0);
            float tx = x + (w - total) / 2;
            Txt(title, tx, y, textW + 4, h, 15, 600, Color.White);
            if (icon != null) IconAt(icon, tx + textW + 8 + 3 * hv, y + h / 2 - 9, 18, Color.White, 2.1f);
        }
        void Secondary(string title, float x, float y, float w, float h, Action click, string icon = null, bool onDark = false) {
            var rect = new RectangleF(x, y, w, h);
            bool over = Hit(rect, click);
            float hv = Hover(rect, over);
            bool down = IsPressed(rect);
            var baseColor = onDark ? Color.FromArgb(150, 16, 21, 31) : Ui.Fill;
            var hoverColor = onDark ? Color.FromArgb(200, 16, 21, 31) : Ui.Rgb(0xE3E8F0);
            Fill(x, y, w, h, h / 3.2f, Ui.Mix(baseColor, hoverColor, down ? 1 : hv));
            var color = onDark ? Color.White : Ink;
            float textW = Measure(title, 14.5f, 600);
            float total = textW + (icon != null ? 24 : 0);
            float tx = x + (w - total) / 2;
            Txt(title, tx, y, textW + 4, h, 14.5f, 600, color);
            if (icon != null) IconAt(icon, tx + textW + 7, y + h / 2 - 8.5f, 17, onDark ? Color.White : Grey, 2f);
        }
        void IconButton(string icon, float x, float y, float size, Action click, bool onDark = false, bool danger = false) {
            var rect = new RectangleF(x, y, size, size);
            bool over = Hit(rect, click);
            float hv = Hover(rect, over);
            Color idle = onDark ? Color.FromArgb(56, 255, 255, 255) : Color.FromArgb(0, 255, 255, 255);
            Color hot = danger ? Ui.Rgb(0xFF453A) : onDark ? Color.FromArgb(96, 255, 255, 255) : Ui.Rgb(0xE6EAF1);
            Dot(x + size / 2, y + size / 2, size / 2, Ui.Mix(idle, hot, hv));
            Color glyph = danger ? Ui.Mix(Grey, Color.White, hv) : onDark ? Color.White : Ui.Mix(Grey, Ink, hv);
            IconAt(icon, x + (size - 16) / 2, y + (size - 16) / 2, 16, glyph, 2f);
        }
        void Toggle(float x, float y, bool on, Action click, float labelWidth = 0, bool onDark = false, string key = null) {
            bool over = Hit(new RectangleF(x - labelWidth, y - 8, labelWidth + 50, 42), click);
            float t = motion.Value("tg" + (key ?? (x + "," + y)), on ? 1 : 0, 18);
            Color off = onDark ? Color.FromArgb(90, 255, 255, 255) : Ui.Rgb(over ? 0xCDD4DF : 0xDADFE8);
            Fill(x, y, 46, 28, 14, Ui.Mix(off, Blue, t));
            float kx = x + 14 + 18 * t;
            Shadowed(kx - 11, y + 3, 22, 22, 11, 70, 2, 2);
            Dot(kx, y + 14, 11, Color.White);
        }
        void Segmented(string id, float x, float y, float w, float h, string[] labels, int selected, Action<int> choose) {
            Fill(x, y, w, h, h / 3, Ui.Rgb(0xE9EDF3));
            float cell = (w - 6) / labels.Length;
            float pos = motion.Value("seg" + id, selected, 17);
            float px = x + 3 + pos * cell;
            Shadowed(px, y + 3, cell, h - 6, (int)(h / 3.6f), 40, 4, 2);
            Fill(px, y + 3, cell, h - 6, h / 3.6f, Color.White);
            for (int i = 0; i < labels.Length; i++) {
                int index = i;
                var rect = new RectangleF(x + 3 + i * cell, y, cell, h);
                bool over = Hit(rect, () => choose(index));
                float near = Math.Max(0, 1 - Math.Abs(pos - i));
                Txt(labels[i], rect.X, y, cell, h, 13.5f, 600, Ui.Mix(over ? Ink : Grey, Ink, near), 1);
            }
        }
        void Chip(string label, float x, float y, float w, float h, bool selected, Action click) {
            var rect = new RectangleF(x, y, w, h);
            bool over = Hit(rect, click);
            float hv = Hover(rect, over);
            float s = motion.Value("chip" + x + "," + y, selected ? 1 : 0, 18);
            Fill(x, y, w, h, h / 2.6f, Ui.Mix(Ui.Mix(Ui.Fill, Ui.Rgb(0xE2E7EF), hv), Blue, s));
            Txt(label, x, y, w, h, 12.5f, 600, Ui.Mix(Ink, Color.White, s), 1);
        }
        void SliderRow(string name, float x, float y, float w, int min, int max, int value, Action<int> apply, string unit = "", bool enabled = true, string shown = null, Color? accent = null) {
            Txt(name, x, y, w - 90, 20, 13, 500, enabled ? Grey : Soft);
            Txt(enabled ? (shown ?? value + unit) : "—", x + w - 90, y, 90, 20, 13.5f, 600, enabled ? Ink : Soft, 2);
            float ty = y + 34;
            var rect = new RectangleF(x - 10, ty - 14, w + 20, 28);
            bool active = false;
            if (enabled) {
                bool over = Hit(rect, null, v => {
                    int selected = (int)Math.Round(min + Math.Min(1, Math.Max(0, (v - x) / w)) * (max - min));
                    apply(selected);
                });
                active = sliding != null && sliding.Rect == rect;
                Hover(rect, over || active);
            }
            Fill(x, ty - 3, w, 6, 3, Ui.Rgb(0xE2E7EF));
            if (!enabled) return;
            float p = (float)(value - min) / Math.Max(1, max - min);
            float kx = x + p * w;
            if (kx - x > 1) Fill(x, ty - 3, kx - x, 6, 3, accent ?? Blue);
            float grow = motion.Value("kn" + x + "," + y, active ? 1 : 0, 20);
            float r = grow > 0.5f ? 12.5f : 10f;
            if (grow > 0.01f) Dot(kx, ty, r + 8 * grow, Ui.Alpha(accent ?? Blue, (int)(40 * grow)));
            Shadowed(kx - r, ty - r, 2 * r, 2 * r, (int)r, 70, 3, 2);
            Dot(kx, ty, r, Color.White);
            Ring(kx, ty, r - .5f, Ui.Rgb(0xDCE2EA), 1);
        }
        void HintCard(float y, string title, string note, Action action = null, string go = null, float x = 256, float w = 860) {
            Card(x, y, w, 76, 20, Color.FromArgb(235, 255, 255, 255));
            Dot(x + 40, y + 38, 18, Ui.BlueSoft);
            IconAt("info", x + 29, y + 27, 22, Blue, 2f);
            Txt(title, x + 72, y + 15, w - (action == null ? 100 : 290), 24, 14.5f, 600, Ink);
            Txt(note, x + 72, y + 39, w - (action == null ? 100 : 290), 22, 13, 500, Grey);
            if (action != null) Secondary(go, x + w - 196, y + 18, 176, 40, action, "arrow");
        }
        void Thumb(float x, float y, float w, float h, int index, Sight sight, float zoomCap) {
            Fill(x, y, w, h, 12, Ui.Night);
            float zoom = Math.Min(zoomCap, (Math.Min(w, h) * 0.36f) / (sight.Size + sight.Gap + 3));
            Reticle.Draw(g, index, sight, x + w / 2, y + h / 2, zoom);
        }
    }
}
