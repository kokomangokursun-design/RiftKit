using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace RiftKit {
    partial class Dashboard {
        static readonly string[] Navigation = { "Accueil", "Viseurs", "Potato Graphics", "Couleurs", "Réseau", "Sauvegardes", "Réglages" };
        static readonly string[] Icons = { "home", "target", "bolt", "tint", "wifi", "history", "settings" };
        static readonly string[] Subtitles = {
            "Ton kit Fortnite en un coup d’œil.", "12 viseurs gratuits, entièrement modifiables.", "Textures, rendu Performance et diagnostic.",
            "Saturation AMD ou NVIDIA et teintes en jeu.", "Ping vers les serveurs Epic et mode Wi-Fi.", "Retour arrière des réglages vidéo.", "Fonctionnement, raccourcis et informations."
        };
        static readonly int[] Colors = { 0xFFFFFF, 0x6ED6FF, 0x0A84FF, 0x30D158, 0xFF375F, 0xBF5AF2 };
        static readonly string[] TintNames = { "Naturel", "Vif", "Éclat", "Polaire", "Néon", "Arcade" };
        static readonly int[] Tints = { 0xFFFFFF, 0x0A84FF, 0x6ED6FF, 0x64D7FF, 0xBF5AF2, 0xFF2D92 };
        static readonly int[] Powers = { 0, 0, 0, 6, 6, 6 };
        static readonly int[] Intensities = { 50, 70, 84, 68, 78, 88 };
        static readonly int[] Swatches = { 0xC7CDD9, 0x0A84FF, 0x6ED6FF, 0x64D7FF, 0xBF5AF2, 0xFF2D92 };
        string TintName => prefs.Filter < 0 ? "Personnalisé" : TintNames[prefs.Filter];
        static float NavY(int index) => index < 5 ? 116 + index * 44 : 372 + (index - 5) * 44;

        void Backdrop() {
            using (var wash = new LinearGradientBrush(new Rectangle(0, 0, W, H), Ui.Rgb(0xF8FAFD), Ui.Rgb(0xEDF1F8), 90f)) g.FillRectangle(wash, 0, 0, W, H);
            foreach (var (x, y, w, h, a) in new[] { (760f, -300f, 700f, 620f, 150), (160f, 470f, 620f, 520f, 70) }) {
                using var path = new GraphicsPath();
                path.AddEllipse(x, y, w, h);
                using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(a, 198, 220, 255), SurroundColors = new[] { Color.FromArgb(0, 198, 220, 255) } };
                g.FillPath(glow, path);
            }
        }
        void Frame() {
            using (var side = new SolidBrush(Color.FromArgb(178, 255, 255, 255))) g.FillRectangle(side, 0, 0, 232, H);
            using (var edge = new Pen(Ui.Line)) g.DrawLine(edge, 232, 0, 232, H);
            g.DrawImage(logo, 22, 26, 36, 36);
            Txt("RiftKit", 68, 26, 110, 36, 21, 800, Ink);
            Fill(155, 35, 30, 19, 9.5f, Ui.BlueSoft);
            Txt("V4", 155, 35, 30, 19, 11, 700, Blue, 1);
            Txt("FORTNITE", 26, 90, 160, 18, 11, 600, Soft);
            Txt("APPLICATION", 26, 346, 160, 18, 11, 600, Soft);
            float ny = motion.Value("nav", NavY(page), 16);
            Shadowed(12, ny, 208, 40, 12, 70, 6, 4, Ui.Rgb(0x0A5BD6));
            Fill(12, ny, 208, 40, 12, Blue);
            for (int i = 0; i < Navigation.Length; i++) {
                int j = i;
                float y = NavY(i);
                var rect = new RectangleF(12, y, 208, 40);
                bool over = Hit(rect, () => Go(j));
                float hv = Hover(rect, over && i != page);
                if (hv > 0.01f) Fill(12, y, 208, 40, 12, Color.FromArgb((int)(150 * hv), 226, 231, 240));
                float on = Math.Max(0, 1 - Math.Abs(ny - y) / 40);
                IconAt(Icons[i], 26, y + 10, 20, Ui.Mix(Grey, Color.White, on));
                Txt(Navigation[i], 58, y, 156, 40, 14, 600, Ui.Mix(Ink, Color.White, on));
            }
            Card(12, 646, 208, 70, 16);
            Dot(36, 672, 9, Ui.Alpha(inGame ? Green : Soft, 40));
            Dot(36, 672, 4.5f, inGame ? Green : Soft);
            Txt("Fortnite PC", 54, 660, 150, 22, 14, 600, Ink);
            Txt(inGame ? "Jeu ouvert" : "Jeu fermé", 54, 682, 150, 20, 12.5f, 500, Grey);
            Txt(Navigation[page], 256, 20, 560, 40, 28, 700, Ink);
            Txt(Subtitles[page], 257, 58, 600, 20, 13, 500, Grey);
            bool valid = config != null;
            var chip = new RectangleF(868, 28, 152, 34);
            bool overChip = Hit(chip, () => {
                RefreshData();
                Toast(config != null ? "Configuration Fortnite relue." : "Configuration Fortnite introuvable.");
            });
            float hc = Hover(chip, overChip);
            Fill(chip.X, chip.Y, chip.Width, chip.Height, 17, Ui.Mix(Color.White, Ui.Rgb(0xF2F5FA), hc));
            Stroke(chip.X, chip.Y, chip.Width, chip.Height, 17, Ui.Line);
            Dot(chip.X + 18, chip.Y + 17, 4, valid ? Green : Red);
            Txt(valid ? "Config détectée" : "Config absente", chip.X + 30, chip.Y, chip.Width - 38, chip.Height, 12.5f, 600, Ink);
            IconButton("min", 1034, 29, 32, Minimize);
            IconButton("close", 1074, 29, 32, Close, false, true);
        }
        void Cycle(int direction) {
            prefs.Selected = (prefs.Selected + direction + 12) % 12;
            Change();
        }
        void DrawSight(float cx, float cy, float zoom) {
            Reticle.Draw(g, prefs.Selected, Current, cx, cy, zoom, Current.Alpha);
        }
        void Home() {
            Card(256, 92, 860, 272, 24);
            Clip(256, 92, 860, 272, 24, () => {
                Photo(256, 92, 860, 272, null, 0.3f);
                using var shade = new LinearGradientBrush(new RectangleF(256, 92, 860, 272), Color.FromArgb(240, 12, 17, 28), Color.FromArgb(0, 12, 17, 28), 0f);
                shade.InterpolationColors = new ColorBlend {
                    Colors = new[] { Color.FromArgb(236, 12, 17, 28), Color.FromArgb(200, 12, 17, 28), Color.FromArgb(40, 12, 17, 28), Color.FromArgb(70, 12, 17, 28) },
                    Positions = new[] { 0f, .32f, .7f, 1f }
                };
                g.FillRectangle(shade, 256, 92, 860, 272);
            });
            IconAt("target", 288, 122, 16, Ui.Cyan, 2.1f);
            Txt("VISEUR SÉLECTIONNÉ", 312, 119, 240, 22, 11.5f, 700, Ui.Cyan);
            Txt(Sight.Names[prefs.Selected], 286, 144, 360, 56, 46, 800, Color.White);
            Toggle(290, 220, prefs.Overlay, () => Overlay(true), 0, true, "hero");
            var label = new RectangleF(346, 216, 220, 36);
            Hit(label, () => Overlay(true));
            Txt(prefs.Overlay ? "Activé dans Fortnite" : "Activer dans Fortnite", 348, 216, 220, 36, 14, 600, Color.White);
            Primary("Personnaliser", 288, 286, 176, 46, () => Go(1), "arrow");
            Dot(982, 196, 86, Color.FromArgb(40, 255, 255, 255));
            Ring(982, 196, 86, Color.FromArgb(90, 255, 255, 255), 1.5f);
            DrawSight(982, 196, Math.Min(3.2f, 48f / (Current.Size + Current.Gap + 4)));
            Txt((prefs.Selected + 1).ToString("00") + "  /  12", 900, 306, 100, 34, 13, 600, Color.White, 1);
            IconButton("left", 1010, 306, 34, () => Cycle(-1), true);
            IconButton("right", 1052, 306, 34, () => Cycle(1), true);
            Txt("Accès rapide", 256, 382, 400, 26, 17, 700, Ink);
            string textures = driver?.Bias ?? (config?.Value("sg.TextureQuality") == "0" ? "Basses" : "À vérifier");
            Quick(256, 2, "Potato Graphics", driver != null ? "Biais LOD NVIDIA" : "Textures du jeu", textures);
            Quick(549, 3, "Couleurs", TintName, prefs.Colors ? prefs.VibranceLevel + " %" : "Désactivé");
            Quick(842, 4, "Réseau", session.Net.Link, AveragePing);
            Card(256, 616, 860, 96, 22);
            Dot(304, 664, 24, Ui.BlueSoft);
            IconAt("play", 293, 653, 22, Blue);
            Txt("Prêt à jouer ?", 344, 638, 420, 24, 16.5f, 700, Ink);
            Txt("Privilégie le mode fenêtré plein écran pour afficher le viseur.", 344, 664, 520, 22, 13, 500, Grey);
            if (inGame) Secondary("Jeu ouvert", 920, 640, 172, 48, Launch, "check");
            else Primary("Lancer Fortnite", 920, 640, 172, 48, Launch, "up");
        }
        void Quick(float x, int index, string name, string label, string value) {
            var rect = new RectangleF(x, 418, 274, 176);
            bool over = Hit(rect, () => Go(index));
            float lift = Hover(rect, over);
            Card(x, 418, 274, 176, 22, null, lift);
            float y = 418 - lift * 3;
            Dot(x + 42, y + 42, 22, Ui.BlueSoft);
            IconAt(Icons[index], x + 31, y + 31, 22, Blue, 2f);
            IconAt("up", x + 234, y + 22, 18, Ui.Mix(Soft, Blue, lift), 2f);
            Txt(name, x + 22, y + 82, 240, 28, 17.5f, 700, Ink);
            Rule(x + 22, y + 124, 230);
            Txt(label, x + 22, y + 134, 150, 26, 13, 500, Grey);
            Txt(value, x + 150, y + 134, 102, 26, 13, 700, Blue, 2);
        }
        void Pick(bool sight) {
            using var dlg = new ColorDialog { Color = C(sight ? Current.RGB : prefs.Tint), FullOpen = true, AnyColor = true };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (sight) Current.RGB = dlg.Color.ToArgb() & 0xFFFFFF;
            else {
                prefs.Tint = dlg.Color.ToArgb() & 0xFFFFFF;
                prefs.Filter = -1;
            }
            Change();
        }
        void Studio() {
            Card(256, 92, 480, 244, 22);
            Clip(256, 92, 480, 244, 22, () => {
                if (background == 0) Photo(256, 92, 480, 244, null, 0.36f);
                else Fill(256, 92, 480, 244, 0, background == 1 ? Ui.Rgb(0xF3F5F9) : Ui.Night);
            });
            if (actualSize) {
                var pixelState = g.Save();
                g.ResetTransform();
                DrawSight((float)Math.Round(496 * scale), (float)Math.Round(206 * scale), 1);
                g.Restore(pixelState);
            } else {
                DrawSight(496, 206, Math.Min(3f, 70f / (Current.Size + Current.Gap + 8)));
            }
            Fill(272, 108, 104, 26, 13, Color.FromArgb(150, 16, 21, 31));
            Txt(actualSize ? "ÉCHELLE 1:1" : "APERÇU", 272, 108, 104, 26, 11, 700, Color.White, 1);
            Secondary(actualSize ? "Agrandir" : "Taille réelle", 272, 288, 130, 34, () => actualSize = !actualSize, null, background != 1);
            Segmented("bg", 528, 288, 192, 34, new[] { "Jeu", "Clair", "Sombre" }, background, i => background = i);
            Txt("Bibliothèque", 256, 352, 300, 26, 17, 700, Ink);
            Txt("12 gratuits", 536, 352, 200, 26, 13, 500, Grey, 2);
            for (int i = 0; i < 12; i++) {
                int index = i;
                float x = 256 + (i % 4) * 123, y = 388 + (i / 4) * 94;
                bool active = prefs.Selected == i;
                var rect = new RectangleF(x, y, 111, 84);
                bool over = Hit(rect, () => {
                    prefs.Selected = index;
                    Change();
                });
                float lift = Hover(rect, over && !active);
                Card(x, y, 111, 84, 16, null, lift);
                float yy = y - lift * 3;
                float sel = motion.Value("lib" + i, active ? 1 : 0, 18);
                if (sel > 0.01f) Stroke(x, yy, 111, 84, 16, Ui.Alpha(Blue, (int)(255 * sel)), 2);
                Thumb(x + 8, yy + 8, 95, 46, i, prefs.Sights[i], 1.35f);
                Txt(Sight.Names[i], x, yy + 58, 111, 20, 12, 600, Ui.Mix(Grey, Blue, sel), 1);
            }
            IconAt("keyboard", 258, 682, 18, Soft, 1.8f);
            Txt(prefs.Hotkeys ? "Ctrl + Alt + F8  ·  afficher ou masquer le viseur en jeu" : "Raccourcis désactivés dans les réglages",
                284, 676, 452, 30, 12.5f, 500, Grey);
            Card(756, 92, 360, 620, 22);
            Txt(Sight.Names[prefs.Selected], 780, 110, 240, 32, 22, 700, Ink);
            Txt(prefs.Overlay ? "Activé dans Fortnite" : "Désactivé", 781, 142, 240, 20, 12.5f, 500, prefs.Overlay ? Blue : Grey);
            Toggle(1046, 118, prefs.Overlay, () => Overlay(true), 0, false, "studio");
            Rule(780, 178, 312);
            Txt("Couleur", 780, 190, 120, 22, 13, 500, Grey);
            Txt("#" + Current.RGB.ToString("X6"), 960, 190, 132, 22, 13, 600, Ink, 2);
            for (int i = 0; i < Colors.Length; i++) {
                int color = Colors[i];
                float x = 798 + 44 * i, y = 236;
                var rect = new RectangleF(x - 18, y - 18, 36, 36);
                bool over = Hit(rect, () => {
                    Current.RGB = color;
                    Change();
                });
                float sel = motion.Value("sw" + i, color == Current.RGB ? 1 : 0, 18);
                if (sel > 0.01f) Ring(x, y, 17.5f, Ui.Alpha(Blue, (int)(255 * sel)), 2.2f);
                Dot(x, y, over ? 13 : 12, C(color));
                Ring(x, y, over ? 13 : 12, Color.FromArgb(40, 16, 24, 40), 1);
            }
            IconButton("plus", 1048, 218, 36, () => Pick(true));
            int id = prefs.Selected;
            SliderRow(id == 1 || id == 2 ? "Rayon" : "Taille", 780, 272, 312, 1, 24, Current.Size, v => { Current.Size = v; Change(); }, " px");
            SliderRow("Écart", 780, 336, 312, 0, 18, Current.Gap, v => { Current.Gap = v; Change(); }, " px", id != 1 && id != 2 && id != 5);
            SliderRow("Épaisseur", 780, 400, 312, 1, 8, Current.Weight, v => { Current.Weight = v; Change(); }, " px", id != 1);
            SliderRow("Opacité", 780, 464, 312, 10, 100, Current.Alpha, v => { Current.Alpha = v; Change(); }, " %");
            Rule(780, 530, 312);
            if (id != 1) {
                Txt("Point central", 780, 542, 120, 36, 13.5f, 600, Ink);
                Toggle(880, 546, Current.Dot, () => { Current.Dot = !Current.Dot; Change(); }, 100, false, "dot");
            }
            Txt("Contour", 960, 542, 80, 36, 13.5f, 600, Ink);
            Toggle(1046, 546, Current.Edge, () => { Current.Edge = !Current.Edge; Change(); }, 86, false, "edge");
            Secondary("Réinitialiser ce viseur", 780, 640, 312, 46, () => {
                prefs.Sights[id] = Sight.Defaults()[id];
                Change();
            });
        }
        void Comparison() {
            // Saturation simulée sur une capture d’exemple, aucune image du jeu n’est capturée.
            int level = prefs.VibranceLevel / 2 * 2;
            float saturation = level / 50f;
            float red = .2126f * (1 - saturation);
            float green = .7152f * (1 - saturation);
            float blue = .0722f * (1 - saturation);
            var matrix = new ColorMatrix(new float[][] {
                new[] { red + saturation, red, red, 0f, 0f },
                new[] { green, green + saturation, green, 0f, 0f },
                new[] { blue, blue, blue + saturation, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            const float left = 256, top = 92, width = 520, height = 296;
            Hit(new RectangleF(left, top, width, height), null, px => {
                divider = Math.Min(.97f, Math.Max(.03f, (px - left) / width));
            });
            float split = left + (float)Math.Round(width * divider);
            Card(left, top, width, height, 22);
            Clip(left, top, width, height, 22, () => {
                Photo(left, top, width, height);
                var state = g.Save();
                using var transform = new ImageAttributes();
                transform.SetColorMatrix(matrix);
                g.SetClip(new RectangleF(split, top, left + width - split, height), CombineMode.Intersect);
                Photo(left, top, width, height, transform, 0.5f, "sat" + level);
                if (prefs.Opacity > 0) Fill(split, top, left + width - split, height, 0, Color.FromArgb(prefs.Opacity * 255 / 100, C(prefs.Tint)));
                g.Restore(state);
                using var line = new SolidBrush(Color.White);
                g.FillRectangle(line, split - 1.5f, top, 3, height);
            });
            Shadowed(split - 18, top + height / 2 - 18, 36, 36, 18, 70, 4, 2);
            Dot(split, top + height / 2, 18, Color.White);
            IconAt("left", split - 15, top + height / 2 - 7, 14, Ink, 2.2f);
            IconAt("right", split + 1, top + height / 2 - 7, 14, Ink, 2.2f);
            if (divider > .2f) {
                Fill(left + 14, top + 14, 74, 26, 13, Color.FromArgb(160, 16, 21, 31));
                Txt("Avant", left + 14, top + 14, 74, 26, 12, 600, Color.White, 1);
            }
            if (divider < .72f) {
                Fill(left + width - 128, top + 14, 114, 26, 13, Color.FromArgb(235, 255, 255, 255));
                Txt("Après · simulé", left + width - 128, top + 14, 114, 26, 12, 600, Ink, 1);
            }
            Txt("Fais glisser le séparateur pour comparer", left, top + height + 6, width, 22, 12.5f, 500, Grey, 1);
        }
        void SaveColor() {
            prefs.CustomColor = prefs.Tint;
            prefs.CustomLevel = prefs.VibranceLevel;
            prefs.CustomOpacity = prefs.Opacity;
            Change();
            Toast("Ta palette favorite est mémorisée.");
        }
        void LoadColor() {
            prefs.Tint = prefs.CustomColor;
            prefs.VibranceLevel = prefs.CustomLevel;
            prefs.Opacity = prefs.CustomOpacity;
            prefs.Filter = -1;
            Change();
        }
        void ColorPage() {
            Comparison();
            Txt("Ambiances", 256, 424, 260, 26, 17, 700, Ink);
            Txt("Saturation " + colorDriver, 516, 424, 260, 26, 13, 500, Grey, 2);
            for (int i = 0; i < Tints.Length; i++) {
                int id = i;
                float x = 256 + (i % 3) * 177, y = 458 + (i / 3) * 86;
                bool active = prefs.Filter == i;
                var rect = new RectangleF(x, y, 166, 74);
                bool over = Hit(rect, () => {
                    prefs.Filter = id;
                    prefs.Tint = Tints[id];
                    prefs.VibranceLevel = Intensities[id];
                    prefs.Opacity = Powers[id];
                    Change();
                });
                float lift = Hover(rect, over && !active);
                Card(x, y, 166, 74, 18, null, lift);
                float yy = y - lift * 3;
                float sel = motion.Value("amb" + i, active ? 1 : 0, 18);
                if (sel > 0.01f) Stroke(x, yy, 166, 74, 18, Ui.Alpha(Blue, (int)(255 * sel)), 2);
                Dot(x + 30, yy + 37, 12, C(Swatches[i]));
                Ring(x + 30, yy + 37, 12, Color.FromArgb(40, 16, 24, 40), 1);
                Txt(TintNames[i], x + 52, yy + 14, 108, 24, 15, 700, Ui.Mix(Ink, Blue, sel));
                Txt(Intensities[i] + " %", x + 52, yy + 38, 108, 22, 12.5f, 500, Grey);
            }
            if (File.Exists(Vibrance.PendingFile)) {
                HintCard(636, "Vibrance à restaurer", "Remise à la valeur initiale si elle n’a pas changé.", () => {
                    Vibrance.RestorePending();
                    session.Dvc.Error = null;
                    ReadGpu();
                    Toast("Vérification de la vibrance terminée.");
                }, "Restaurer", 256, 520);
            } else if (session.Dvc.Error != null || dvcError != null) {
                HintCard(636, "Saturation indisponible", session.Dvc.Error ?? dvcError, null, null, 256, 520);
            } else {
                HintCard(636, prefs.Hotkeys ? "Ctrl + Alt + F9" : "Saturation temporaire", "La couleur du bureau revient quand Fortnite perd le focus.", null, null, 256, 520);
            }
            Card(796, 92, 320, 620, 22);
            Txt(TintName, 820, 112, 200, 32, 22, 700, Ink);
            Txt(prefs.Colors ? "Actif dans Fortnite" : "Désactivé", 821, 144, 200, 20, 12.5f, 500, prefs.Colors ? Blue : Grey);
            Toggle(1046, 118, prefs.Colors, () => Overlay(false), 0, false, "colors");
            Rule(820, 180, 272);
            SliderRow("Saturation " + colorDriver, 820, 196, 272, 0, 100, prefs.VibranceLevel, v => {
                prefs.VibranceLevel = v;
                prefs.Filter = -1;
                Change();
            }, " %", desktopLevel >= 0);
            Txt(desktopLevel < 0 ? "Sortie non compatible" : "Écran principal : " + desktopLevel + " % sur le bureau", 820, 252, 272, 20, 12, 500, desktopLevel < 0 ? Red : Grey);
            Rule(820, 286, 272);
            Txt("Teinte facultative", 820, 298, 272, 24, 14, 700, Ink);
            var field = new RectangleF(820, 330, 272, 46);
            bool overField = Hit(field, () => Pick(false));
            float hf = Hover(field, overField);
            Fill(field.X, field.Y, field.Width, field.Height, 14, Ui.Mix(Ui.Fill, Ui.Rgb(0xE3E8F0), hf));
            Dot(field.X + 24, field.Y + 23, 11, C(prefs.Tint));
            Ring(field.X + 24, field.Y + 23, 11, Color.FromArgb(40, 16, 24, 40), 1);
            Txt("#" + prefs.Tint.ToString("X6"), field.X + 46, field.Y, 160, 46, 13.5f, 600, Ink);
            IconAt("plus", field.Right - 34, field.Y + 14, 18, Grey, 2f);
            SliderRow("Intensité de la teinte", 820, 392, 272, 0, 35, prefs.Opacity, v => {
                prefs.Opacity = v;
                prefs.Filter = -1;
                Change();
            }, " %");
            Rule(820, 458, 272);
            Txt("Ma palette", 820, 470, 272, 24, 14, 700, Ink);
            Secondary("Mémoriser", 820, 504, 130, 42, SaveColor);
            Secondary("Charger", 962, 504, 130, 42, LoadColor);
            Txt(prefs.Colors ? "Active au premier plan dans Fortnite." : "Active l’interrupteur pour jouer en couleurs.", 820, 566, 272, 40, 12.5f, 500, prefs.Colors ? Blue : Grey, 0, true);
            Txt("Aperçu simulé sur une capture d’exemple.", 820, 664, 272, 30, 11.5f, 500, Soft, 0, true);
        }
    }
}
