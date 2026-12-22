using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace RiftKit {
    // Système visuel V4 : clair, minimal, accents bleus, police Inter (licence OFL incluse).
    static class Ui {
        public static Color Rgb(int v) => Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
        public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        public static Color Mix(Color a, Color b, float t) {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        public static readonly Color Canvas = Rgb(0xF4F6FA), Surface = Color.White, Ink = Rgb(0x121722), Grey = Rgb(0x687183),
            Soft = Rgb(0x9AA3B4), Line = Rgb(0xE3E8EF), Fill = Rgb(0xEEF1F6), Blue = Rgb(0x0A84FF), BlueDeep = Rgb(0x0062E6),
            BlueSoft = Rgb(0xE7F0FF), Cyan = Rgb(0x6ED6FF), Green = Rgb(0x30C55A), Red = Rgb(0xFF3B5C), Night = Rgb(0x10151F);

        static readonly PrivateFontCollection collection = new PrivateFontCollection();
        static readonly List<IntPtr> memory = new List<IntPtr>();
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static bool loaded;
        static void LoadFonts() {
            if (loaded) return;
            loaded = true;
            var assembly = Assembly.GetExecutingAssembly();
            foreach (var name in new[] { "InterRegular", "InterMedium", "InterSemiBold", "InterBold", "InterExtraBold" }) {
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream == null) continue;
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var data = buffer.ToArray();
                var pointer = Marshal.AllocCoTaskMem(data.Length);
                Marshal.Copy(data, 0, pointer, data.Length);
                collection.AddMemoryFont(pointer, data.Length);
                memory.Add(pointer);
            }
        }
        public static Font Font(float px, int weight) {
            LoadFonts();
            string key = px.ToString("0.#") + ":" + weight;
            if (fonts.TryGetValue(key, out var cached)) return cached;
            string family = weight >= 800 ? "Inter ExtraBold" : weight >= 700 ? "Inter" : weight >= 600 ? "Inter SemiBold" : weight >= 500 ? "Inter Medium" : "Inter";
            var style = weight >= 700 && weight < 800 ? FontStyle.Bold : FontStyle.Regular;
            var match = collection.Families.FirstOrDefault(f => f.Name == family);
            Font font;
            if (match != null && match.IsStyleAvailable(style)) font = new Font(match, px, style, GraphicsUnit.Pixel);
            else font = new Font("Segoe UI", px, weight >= 600 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            fonts[key] = font;
            return font;
        }

        public static GraphicsPath Round(RectangleF r, float radius) {
            var p = new GraphicsPath();
            float d = Math.Min(Math.Min(r.Width, r.Height), radius * 2);
            if (d < 1) {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Ombres douces pré-calculées (flou par boîtes) et mises en cache par taille.
        static readonly Dictionary<string, Bitmap> shadows = new Dictionary<string, Bitmap>();
        public static Bitmap Shadow(int w, int h, int r, int strength, int blur, int dy, Color tint, out int margin) {
            margin = blur * 3 + Math.Abs(dy) + 2;
            string key = w + "x" + h + "x" + r + "x" + strength + "x" + blur + "x" + dy + "x" + tint.ToArgb();
            if (shadows.TryGetValue(key, out var cached)) return cached;
            int bw = w + 2 * margin, bh = h + 2 * margin;
            var mask = new float[bw * bh];
            using (var source = new Bitmap(bw, bh, PixelFormat.Format32bppArgb)) {
                using (var g = Graphics.FromImage(source)) {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using var path = Round(new RectangleF(margin, margin + dy, w, h), r);
                    g.FillPath(Brushes.Black, path);
                }
                var data = source.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var raw = new byte[data.Stride * bh];
                Marshal.Copy(data.Scan0, raw, 0, raw.Length);
                source.UnlockBits(data);
                for (int y = 0; y < bh; y++)
                    for (int x = 0; x < bw; x++) mask[y * bw + x] = raw[y * data.Stride + x * 4 + 3] / 255f;
            }
            for (int pass = 0; pass < 3; pass++) BoxBlur(mask, bw, bh, blur);
            var result = new Bitmap(bw, bh, PixelFormat.Format32bppArgb);
            var output = result.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            var pixels = new byte[output.Stride * bh];
            for (int y = 0; y < bh; y++) {
                for (int x = 0; x < bw; x++) {
                    int i = y * output.Stride + x * 4;
                    pixels[i] = tint.B;
                    pixels[i + 1] = tint.G;
                    pixels[i + 2] = tint.R;
                    pixels[i + 3] = (byte)Math.Min(255, mask[y * bw + x] * strength);
                }
            }
            Marshal.Copy(pixels, 0, output.Scan0, pixels.Length);
            result.UnlockBits(output);
            shadows[key] = result;
            return result;
        }
        static void BoxBlur(float[] a, int w, int h, int radius) {
            if (radius < 1) return;
            var temp = new float[a.Length];
            float norm = 1f / (2 * radius + 1);
            for (int y = 0; y < h; y++) {
                float sum = 0;
                int row = y * w;
                for (int x = -radius; x <= radius; x++) sum += a[row + Math.Max(0, Math.Min(w - 1, x))];
                for (int x = 0; x < w; x++) {
                    temp[row + x] = sum * norm;
                    sum += a[row + Math.Min(w - 1, x + radius + 1)] - a[row + Math.Max(0, x - radius)];
                }
            }
            for (int x = 0; x < w; x++) {
                float sum = 0;
                for (int y = -radius; y <= radius; y++) sum += temp[Math.Max(0, Math.Min(h - 1, y)) * w + x];
                for (int y = 0; y < h; y++) {
                    a[y * w + x] = sum * norm;
                    sum += temp[Math.Min(h - 1, y + radius + 1) * w + x] - temp[Math.Max(0, y - radius) * w + x];
                }
            }
        }
    }

    // Animations douces : valeurs qui convergent vers leur cible, actives seulement pendant le mouvement.
    sealed class Motion {
        readonly Dictionary<string, float> current = new Dictionary<string, float>();
        readonly Dictionary<string, float> goal = new Dictionary<string, float>();
        readonly Dictionary<string, float> speed = new Dictionary<string, float>();
        public bool Busy, Instant;
        public float Value(string key, float target, float rate = 16f) {
            if (Instant || !current.TryGetValue(key, out var value)) {
                current[key] = target;
                goal[key] = target;
                speed[key] = rate;
                return target;
            }
            goal[key] = target;
            speed[key] = rate;
            if (Math.Abs(value - target) > 0.0008f) Busy = true;
            return value;
        }
        public void Set(string key, float value) => current[key] = value;
        public void Step(float dt) {
            foreach (var key in goal.Keys.ToList()) {
                float k = 1f - (float)Math.Exp(-speed[key] * dt);
                float v = current[key] + (goal[key] - current[key]) * k;
                if (Math.Abs(goal[key] - v) < 0.0008f) v = goal[key];
                current[key] = v;
            }
        }
        public void Forget(string prefix) {
            foreach (var key in goal.Keys.Where(k => k.StartsWith(prefix)).ToList()) {
                goal.Remove(key);
                current.Remove(key);
                speed.Remove(key);
            }
        }
    }
}
