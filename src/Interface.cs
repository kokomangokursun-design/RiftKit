using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace RiftKit {
    partial class Dashboard : Form {
        const int W = 1140, H = 740, LeftSide = 240, Wide = 868;
        static Color C(int rgb) => Reticle.ColorOf(rgb);
        static readonly Color Ink = C(0x0C0E12), Panel = C(0x171A21), Alt = C(0x21252E), Line = C(0x2B3039),
            White = C(0xF5F7FC), Dim = C(0xA3ABBA), Soft = C(0x858FA1), Lime = C(0xC1FC4C),
            Blue = C(0x5FCBFF), Lilac = C(0xB59CFF), Red = C(0xFF797D), Mint = C(0x56E4AF);
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        readonly Image valley, gameplay;
        readonly Stream photoStream;
        float divider = 0.5f;
        readonly Stream art;
        Graphics g;
        readonly float scale;
        readonly Session session = new Session();
        DriverState driver;
        string nvidiaError, dvcError;
        int desktopLevel=-1;
        string colorDriver="GPU";
        bool videoTab;
        void ReadGpu() {
            try {
                using var gpu=new TextureProfile();
                driver=gpu.Read();
                nvidiaError=null;
            } catch (Exception ex) {
                driver=null;
                nvidiaError=ex.Message;
            }
            try {
                var levels=Vibrance.Read(Screen.PrimaryScreen.DeviceName);
                desktopLevel=levels.Percent;
                colorDriver=levels.Amd ? "AMD" : "NVIDIA";
                dvcError=null;
            } catch (Exception ex) {
                desktopLevel=-1;
                dvcError=ex.Message;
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
        string videoError, backupError, notice;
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
        PointF pointer = new PointF(-1,-1);
        Spot sliding;
        RectangleF pressed, hover;
        bool moving;
        Point start;
        public Dashboard(bool preview = false) {
            Text = "RiftKit V3  •  Fortnite";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            var area = Screen.PrimaryScreen.WorkingArea;
            using (var screen = Graphics.FromHwnd(IntPtr.Zero)) {
                scale = preview ? 1f : Math.Min(Math.Max(1,screen.DpiX/96), Math.Min((area.Width-20f)/W,(area.Height-18f)/H));
            }
            ClientSize = new Size((int)Math.Ceiling(W*scale),(int)Math.Ceiling(H*scale));
            BackColor = Ink;
            DoubleBuffered = true;
            KeyPreview = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            art = Assembly.GetExecutingAssembly().GetManifestResourceStream("Vallee");
            valley = Image.FromStream(art);
            photoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Jeu");
            gameplay = Image.FromStream(photoStream);
            prefs = preview ? new Options() : Options.Load();
            ReadGpu();
            RefreshData();
            if (preview) return;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Ouvrir RiftKit",null,(s,e) => RestoreWindow());
            menu.Items.Add("Quitter",null,(s,e) => Close());
            tray = new NotifyIcon { Icon = Icon, Text = Text, ContextMenuStrip = menu };
            tray.MouseClick += (s,e) => {
                if (e.Button == MouseButtons.Left) RestoreWindow();
            };
            monitor.Tick += (s,e) => Tick();
            save.Tick += (s,e) => FlushSettings();
            fade.Tick += (s,e) => {
                fade.Stop();
                notice = null;
                Invalidate();
            };
            Activated += (s,e) => {
                if (DateTime.UtcNow > nextUpdate) RefreshData();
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
                undoIndex = Math.Min(Math.Max(0,history.Count-1),undoIndex);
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
                try { session.Sync(Handle,prefs); }
                catch (Exception ex) {
                    monitor.Stop();
                    session.Dispose();
                    Inform("Session suspendue. Relance RiftKit.\n"+ex.Message);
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
                prefs.DisplayConsent=true;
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
                monitor.Dispose();
                save.Dispose();
                fade.Dispose();
                tray?.Dispose();
                session.Dispose();
                gameplay?.Dispose();
                photoStream?.Dispose();
                valley?.Dispose();
                art?.Dispose();
                foreach (var font in fonts.Values) font.Dispose();
            }
            base.Dispose(disposing);
        }
        void Go(int target) {
            page = target;
            if (target==2 || target==3 || target==5) ReadGpu();
            if (target==2) {
                videoTab=false;
                diagnosticTab=false;
                lastGame=LastSession.Read();
            }
            notice = null;
            pointer = new PointF(-1,-1);
            hover = RectangleF.Empty;
            if (target == 4 || target == 5 || target == 2) RefreshData();
            Invalidate();
        }
        void Toast(string text) {
            notice = text;
            fade.Stop();
            fade.Start();
            Invalidate();
        }
        bool Ask(string text) => MessageBox.Show(this,text,"RiftKit   •   Confirmation",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        void Inform(string text) => MessageBox.Show(this,text,"RiftKit   •   Fortnite",MessageBoxButtons.OK,MessageBoxIcon.Information);
        void Launch() {
            try {
                if (GameWindow.Running()) {
                    Toast("Fortnite est déjà ouvert.");
                    return;
                }
                Process.Start(new ProcessStartInfo("com.epicgames.launcher://apps/Fortnite?action=launch&silent=true") { UseShellExecute=true });
                Toast("Demande envoyée à Epic Games.");
            } catch (Exception) { Inform("Ouvre Fortnite depuis ta bibliothèque Epic Games."); }
        }
        bool Hit(RectangleF rect, Action click, Action<float> drag=null) {
            spots.Add(new Spot { Rect=rect, Click=click, Drag=drag });
            return rect.Contains(pointer);
        }
        Spot Find() => spots.LastOrDefault(s => s.Rect.Contains(pointer));
        protected override void OnMouseMove(MouseEventArgs e) {
            pointer = new PointF(e.X/scale,e.Y/scale);
            if (moving) {
                Location = new Point(Cursor.Position.X-start.X,Cursor.Position.Y-start.Y);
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
            pointer = new PointF(-1,-1);
            hover = RectangleF.Empty;
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e) {
            if (e.Button != MouseButtons.Left) return;
            pointer = new PointF(e.X/scale,e.Y/scale);
            var item = Find();
            if (item == null) {
                if (pointer.Y < 90) {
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
                Invalidate();
            } else pressed = item.Rect;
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
                Invalidate();
            }
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            if (e.KeyCode == Keys.Escape) Go(0);
            if (e.Control && e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D7) Go(e.KeyCode-Keys.D1);
            if (page < 2 && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)) Cycle(e.KeyCode == Keys.Left ? -1 : 1);
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e) => PaintView(e.Graphics);
        void PaintView(Graphics graphics) {
            g = graphics;
            g.Clear(Ink);
            var state = g.Save();
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            spots.Clear();
            Frame();
            switch (page) {
                case 0: Home(); break;
                case 1: Studio(); break;
                case 2: GraphicsPage(); break;
                case 3: ColorPage(); break;
                case 4: NetworkPage(); break;
                case 5: HistoryPage(); break;
                case 6: Settings(); break;
            }
            if (notice != null) {
                Box(421,644,502,54,14,C(0x293524),C(0x719C46));
                Label(notice,431,644,482,54,15,Lime,true,1);
            }
            g.Restore(state);
        }

        Font Typeface(int px, bool bold=false, int face=0) {
            string key = px.ToString()+"-"+bold+"-"+face;
            if (!fonts.TryGetValue(key,out var font)) {
                string name = face == 2 ? "Consolas" : face == 1 ? "Segoe UI Black" : (bold && px<19 ? "Segoe UI Semibold" : "Segoe UI");
                var style = face == 1 ? FontStyle.Italic : (bold && px >= 19 && face == 0 ? FontStyle.Bold : FontStyle.Regular);
                font = new Font(name,px,style,GraphicsUnit.Pixel);
                fonts.Add(key,font);
            }
            return font;
        }
        void Label(string text, float x,float y,float w,float h,int size,Color color,bool bold=false,int align=0,int face=0) {
            using var brush = new SolidBrush(color);
            using var fmt = new StringFormat(StringFormat.GenericTypographic) {
                Alignment=(StringAlignment)align,
                LineAlignment=StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter,
                FormatFlags=StringFormatFlags.NoWrap | StringFormatFlags.NoClip
            };
            g.DrawString(text ?? "", Typeface(size,bold,face), brush, new RectangleF(x,y,w,h),fmt);
        }
        static GraphicsPath Rounded(RectangleF r,float radius) {
            var p = new GraphicsPath();
            float d = Math.Min(Math.Min(r.Width,r.Height),radius*2);
            if (d < 1) p.AddRectangle(r);
            else {
                p.AddArc(r.Left,r.Top,d,d,180,90);
                p.AddArc(r.Right-d,r.Top,d,d,270,90);
                p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
                p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                p.CloseFigure();
            }
            return p;
        }
        void Box(float x,float y,float w,float h,float r,Color fill,Color? border=null,float thickness=1) {
            using var path = Rounded(new RectangleF(x,y,w,h),r);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush,path);
            if (border.HasValue) {
                using var pen = new Pen(border.Value,thickness);
                g.DrawPath(pen,path);
            }
        }
        void Dot(float x,float y,float r,Color c) {
            using var b = new SolidBrush(c);
            g.FillEllipse(b,x-r,y-r,2*r,2*r);
        }
        void Rule(float x,float y,float width,Color? color=null) {
            using var p = new Pen(color ?? Line);
            g.DrawLine(p,x,y,x+width,y);
        }
        void Clip(int x,int y,int w,int h,int r,Action draw) {
            using var path = Rounded(new RectangleF(x,y,w,h),r);
            var state = g.Save();
            g.SetClip(path,CombineMode.Intersect);
            draw();
            g.Restore(state);
        }
        void Art(int x,int y,int w,int h) {
            float factor = Math.Max((float)w/valley.Width,(float)h/valley.Height);
            float sw = w/factor, sh = h/factor;
            g.DrawImage(valley,new Rectangle(x,y,w,h),(valley.Width-sw)/2,(valley.Height-sh)/2,sw,sh,GraphicsUnit.Pixel);
        }
        void IconAt(string name, float x,float y,float size, Color color) {
            var state = g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(size/24,size/24);
            using var pen = new Pen(color,1.85f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
            void PathOf(params float[] xy) {
                var pts = new PointF[xy.Length/2];
                for (int i=0; i<pts.Length; i++) pts[i] = new PointF(xy[2*i],xy[2*i+1]);
                g.DrawLines(pen,pts);
            }
            void Circle(float cx,float cy,float r) => g.DrawEllipse(pen,cx-r,cy-r,2*r,2*r);
            switch (name) {
                case "home":
                    foreach (int a in new[]{3,14}) foreach (int b in new[]{3,14}) {
                        using var path = Rounded(new RectangleF(a,b,7,7),1.5f);
                        g.DrawPath(pen,path);
                    }
                    break;
                case "target":
                    Circle(12,12,8);
                    PathOf(12,1,12,7);
                    PathOf(12,17,12,23);
                    PathOf(1,12,7,12);
                    PathOf(17,12,23,12);
                    Dot(12,12,1.6f,color);
                    break;
                case "bolt": PathOf(14,1,3,14,11,14,10,23,21,9,13,9,14,1); break;
                case "tint": Circle(12,8,6); Circle(7,16,6); Circle(17,16,6); break;
                case "wifi":
                    foreach (int r in new[]{6,11,16}) g.DrawArc(pen,12-r,20-r,2*r,2*r,230,80);
                    Dot(12,20,1.6f,color);
                    break;
                case "history":
                    g.DrawArc(pen,3,3,18,18,216,318);
                    PathOf(3,3,3,9,9,9);
                    PathOf(12,7,12,12,15,14);
                    break;
                case "settings":
                    PathOf(3,7,6,7); Circle(9,7,2.7f); PathOf(12,7,21,7);
                    PathOf(3,17,12,17); Circle(15,17,2.7f); PathOf(18,17,21,17);
                    break;
                case "check": PathOf(4,12,10,18,20,6); break;
                case "right": PathOf(9,5,16,12,9,19); break;
                case "left": PathOf(15,5,8,12,15,19); break;
                case "arrow": PathOf(4,12,20,12,14,6); PathOf(20,12,14,18); break;
                case "up": PathOf(5,19,19,5,6,5); PathOf(19,5,19,18); break;
                case "close": PathOf(5,5,19,19); PathOf(5,19,19,5); break;
                case "min": PathOf(4,12,20,12); break;
                case "play": PathOf(5,3,20,12,5,21,5,3); break;
                case "info": Circle(12,12,9); PathOf(12,11,12,16); Dot(12,7,1,color); break;
                case "plus": PathOf(5,12,19,12); PathOf(12,5,12,19); break;
                case "monitor":
                    g.DrawRectangle(pen,2,4,20,13);
                    PathOf(8,21,16,21);
                    PathOf(12,17,12,21);
                    break;
            }
            g.Restore(state);
        }
        void Button(string title, int x,int y,int w,int h, Action click, bool primary=false,string icon=null) {
            bool over = Hit(new RectangleF(x,y,w,h),click);
            var color = primary ? Ink : White;
            Box(x,y,w,h,10,primary ? (over ? C(0xD4FF7B) : Lime) : (over ? C(0x333A45) : Alt),primary ? null : Line);
            Label(title,x+6,y,w-(icon==null?12:34),h,15,color,true,1);
            if (icon!=null) IconAt(icon,x+w-34,y+h/2-9,18,color);
        }
        void Mini(string icon, int x,int y,int size, Action click,bool subtle=false) {
            var over = Hit(new RectangleF(x,y,size,size),click);
            Box(x,y,size,size,9,over ? (icon=="close" ? C(0xBE404D) : C(0x363B48)) : subtle ? Color.Transparent : Color.FromArgb(204,19,21,33));
            IconAt(icon,x+(size-17)/2f,y+(size-17)/2f,17,subtle && !over ? Dim : White);
        }
        void Switch(int x,int y,bool on,Action click,int labelWidth=0) {
            bool over = Hit(new RectangleF(x-labelWidth,y-6,labelWidth+44,36),click);
            Box(x,y,44,24,12,on ? Lime : (over ? C(0x5A6272) : C(0x414855)));
            Dot(x+(on?32:12),y+12,8,on ? Ink : White);
        }
        void Slider(string name,int x,int y,int w,int min,int max,int value,Action<int> apply,Color accent,string unit="",bool enabled=true,string shown=null) {
            Label(name,x,y,w-82,21,14,enabled?Dim:Soft,true);
            Label(enabled ? (shown ?? value+unit) : "—",x+w-81,y,81,21,15,enabled?White:Soft,true,2);
            if (enabled) Hit(new RectangleF(x-7,y+22,w+14,26),null,v => {
                int selected = (int)Math.Round(min+Math.Min(1,Math.Max(0,(v-x)/w))*(max-min));
                apply(selected);
            });
            Box(x,y+33,w,4,2,Line);
            if (!enabled) return;
            float length = (float)(value-min)/(max-min)*w;
            if (length>0) Box(x,y+33,length,4,2,accent);
            Dot(x+length,y+35,7,accent);
        }
        void Hint(int y,string title,string note,Action action=null,string go=null) {
            Box(240,y,868,72,14,Panel,Line);
            IconAt("info",261,y+24,23,Blue);
            Label(title,301,y+12,620,23,15,White,true);
            Label(note,301,y+35,go==null ? 786 : 608,23,14,Dim);
            if (action != null) Button(go,925,y+17,161,38,action,false,"arrow");
        }
    }
}
