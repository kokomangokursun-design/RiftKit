using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RiftKit {
    partial class Dashboard {
        string RateText(int value) => value < 0 ? "Inchangé" : value == 0 ? "Illimité" : value + " FPS";
        string CurrentRate {
            get {
                string rate = config?.Value("FrameRateLimit");
                if (rate == null) return "—";
                return double.TryParse(rate, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n > 0 ? n.ToString("0.#") + " FPS" : "Illimité";
            }
        }
        string RenderMode {
            get {
                string level = config?.Value("PreferredFeatureLevel");
                return level == null ? "—" : level.Equals("es31", StringComparison.OrdinalIgnoreCase) ? "Performance" : "DirectX 12";
            }
        }
        bool PerformanceRenderer => string.Equals(config?.Value("PreferredFeatureLevel"), "es31", StringComparison.OrdinalIgnoreCase);
        bool NaniteOn => string.Equals(config?.Value("bUseNanite"), "True", StringComparison.OrdinalIgnoreCase);
        bool StableActive => !PerformanceRenderer && config?.Value("PreferredFeatureLevel") != null && NaniteOn;
        bool DriverLodActive => driver != null && driver.Custom[0] && driver.Value[0] != 0;
        bool GroundRisk => DriverLodActive && PerformanceRenderer;
        string RendererLabel => config?.Value("PreferredFeatureLevel") == null ? "—" : PerformanceRenderer ? "Performance" : NaniteOn ? "DX12 + Nanite" : "DirectX 12";
        // Correctif sol invisible : DirectX 12 + Nanite garde la géométrie du terrain avec le biais LOD du pilote.
        void ApplyStableGround() {
            if (GameWindow.Running()) {
                Inform("Ferme complètement Fortnite et réessaie. Rien n’a été modifié.");
                return;
            }
            RefreshData();
            if (config == null || backupError != null) {
                Inform(videoError ?? backupError);
                return;
            }
            var stable = new Potato { Level = 2, StableGround = true, Counter = potato.Counter, Rate = potato.Rate };
            var changes = config.Plan(stable.Values());
            if (changes.Length > 0) {
                if (!Ask("Activer « Sol stable » ?\n\nFortnite passe en DirectX 12 avec Nanite activé : le terrain reste affiché avec les textures potato du pilote. Les autres options restent au minimum.\n\n" + Detail(changes) +
                    "\n\nDirectX 12 + Nanite peut coûter des FPS par rapport au mode Performance. Les anciennes valeurs sont sauvegardées dans l’onglet Sauvegardes.")) return;
                config.Commit(changes, "Sol stable  •  DX12 + Nanite");
                RefreshData();
            }
            bool replay = driver != null && driver.Custom[5] && driver.Value[5] == 8;
            if (driver != null && prefs.LOD > 0 && (!replay || !DriverLodActive)) {
                prefs.Compat = true;
                Change();
                DriverApply(false, false, true);
            }
            Toast("Sol stable enregistré. Relance Fortnite pour tester.");
        }
        static string Detail(IEnumerable<Change> plan) {
            return string.Join("\n", plan.Select(c => c.Key + " :   " + c.Before + "   →   " + c.After));
        }
        void ApplyVideo(bool undo) {
            if (GameWindow.Running()) {
                Inform("Ferme complètement Fortnite et réessaie. Rien n’a été modifié.");
                return;
            }
            RefreshData();
            if (config == null || backupError != null) {
                Inform(videoError ?? backupError);
                return;
            }
            if (undo && history.Count == 0) return;
            var backup = undo ? history[0] : null;
            var plan = undo ? config.Undo(backup) : config.Plan(potato.Values());
            if (plan.Length == 0 && !undo) {
                Toast("Les options disponibles ont déjà ces valeurs.");
                return;
            }
            var name = undo ? backup.Label : "Vidéo  •  " + Potato.Modes[potato.Level];
            string message = undo ? "Annuler « " + name + " » ?\nLa dernière sauvegarde sera retirée. Vérifie les valeurs actuelles."
                : "Appliquer « " + name + " » à Fortnite ?\nLes valeurs actuelles seront sauvegardées avant l’écriture.";
            if (!undo && potato.Windowed)
                message += "\n\nFenêtré plein écran : la résolution du bureau peut remplacer ta résolution étirée.";
            if (!Ask(message + "\n\n" + (plan.Length == 0 ? "Les anciennes valeurs sont déjà en place." : Detail(plan)))) return;
            config.Commit(plan, name, backup);
            undoIndex = 0;
            RefreshData();
            Toast(undo ? "Dernière modification annulée." : "Profil enregistré. Lance Fortnite pour le tester.");
        }
        void DriverApply(bool restore = false, bool ground = false, bool fromStable = false) {
            if (GameWindow.Running()) {
                Inform("Ferme Fortnite pour régler le profil NVIDIA.");
                return;
            }
            if (restore && !File.Exists(TextureProfile.BackupFile)) {
                Inform("Pas de sauvegarde NVIDIA : aucun profil de textures n’a encore été appliqué.");
                return;
            }
            ReadGpu();
            if (driver == null) {
                Inform(nvidiaError);
                return;
            }
            if (!restore && !ground && !fromStable && prefs.LOD > 0 && PerformanceRenderer) {
                if (Ask("Fortnite est en mode Performance : avec un biais LOD du pilote, le sol peut disparaître en Battle Royale.\n\nActiver plutôt « Sol stable » (DirectX 12 + Nanite) ?")) {
                    ApplyStableGround();
                    return;
                }
            }
            var before = driver;
            var initial = File.Exists(TextureProfile.BackupFile) ? TextureProfile.LoadBackup(before) : before;
            var target = restore ? initial : TextureProfile.Plan(ground ? 0 : prefs.LOD, ground || prefs.Smooth, prefs.Compat, initial);
            if (before.Matches(target) && !restore) {
                Toast("Ce profil est déjà appliqué sur le pilote.");
                return;
            }
            string heading = restore ? "Restaurer les réglages NVIDIA d’origine de Fortnite ?" :
                ground ? "Réduire les risques de défauts de terrain en revenant au LOD neutre ?" : "Appliquer ces réglages au profil NVIDIA de Fortnite ?";
            string details = restore ? "Valeurs enregistrées avant la première modification par RiftKit. La sauvegarde sera retirée après vérification." :
                "RiftKit conserve les valeurs d’origine jusqu’à la restauration.\nLe rendu peut ignorer le LOD ou présenter des défauts. Ce réglage n’est pas validé par Epic pour la compétition.";
            if (!restore && !ground && prefs.Compat && prefs.LOD > 0)
                details += "\n\nEssai Replay All : peut être ignoré par DirectX 12 ou réduire les FPS. Si l’image se dégrade, restaure le profil.";
            if (!Ask(heading + "\n\n" + TextureProfile.Details(before, target) + "\n\n" + details + "\n\nLe profil global n’est pas modifié.")) return;
            try {
                TextureProfile.Apply(before, target, restore);
                if (ground) {
                    prefs.LOD = 0;
                    prefs.Smooth = true;
                    Change();
                }
                Toast(restore ? "Profil NVIDIA d’origine restauré et vérifié." : "Réglages relus dans le profil NVIDIA de Fortnite.");
            } finally {
                ReadGpu();
                Invalidate();
            }
        }
        void ProfileCard(float x, float y, float w, float h, string title, string note, string extra, bool active, Action choose) {
            var rect = new RectangleF(x, y, w, h);
            string key = "pc" + x + "," + y;
            bool over = Hit(rect, choose);
            float lift = Hover(rect, over && !active);
            Card(x, y, w, h, 20, null, lift);
            y -= lift * 3;
            float sel = motion.Value(key, active ? 1 : 0, 18);
            if (sel > 0.01f) {
                Stroke(x, y, w, h, 20, Ui.Alpha(Blue, (int)(255 * sel)), 2);
                Dot(x + w - 28, y + 28, 12 * sel, Blue);
                IconAt("check", x + w - 37, y + 19, 18, Ui.Alpha(Color.White, (int)(255 * sel)), 2.4f);
            }
            Txt(title, x + 20, y + 16, w - 70, 28, 18, 700, Ui.Mix(Ink, Blue, sel));
            Txt(note, x + 20, y + 44, w - 40, 22, 13, 500, Grey);
            if (extra != null) Txt(extra, x + 20, y + 70, w - 40, 22, 13.5f, 700, Blue);
        }
        void Row(string label, string value, float x, float y, float w, Color? color = null) {
            Txt(label, x, y, w * .6f, 24, 13.5f, 500, Grey);
            Txt(value, x + w * .4f, y, w * .6f, 24, 13.5f, 700, color ?? Ink, 2);
        }
        void GraphicsPage() {
            int tab = diagnosticTab ? 2 : videoTab ? 1 : 0;
            Segmented("potato", 256, 92, 456, 40, new[] { NvidiaTab ? "Textures NVIDIA" : "Textures du jeu", "Vidéo et FPS", "Diagnostic" }, tab, i => {
                if (i == 0) {
                    videoTab = false;
                    diagnosticTab = false;
                    Scan();
                } else if (i == 1) {
                    videoTab = true;
                    diagnosticTab = false;
                } else {
                    Scan();
                    videoTab = false;
                    diagnosticTab = true;
                }
            });
            float sw = Math.Min(300, Measure(lastGame.Summary, 12.5f, 600) + 52);
            Fill(1116 - sw, 95, sw, 34, 17, Color.White);
            Stroke(1116 - sw, 95, sw, 34, 17, Ui.Line);
            IconAt("bolt", 1116 - sw + 14, 103, 17, Blue, 2f);
            Txt(lastGame.Summary, 1116 - sw + 36, 95, sw - 48, 34, 12.5f, 600, Ink);
            if (diagnosticTab) {
                DiagnosticPanel();
                return;
            }
            if (videoTab) {
                VideoPanel();
                return;
            }
            if (!NvidiaTab) {
                SharedPanel();
                return;
            }
            string[] notes = { "Lissage léger demandé", "Détails réduits demandés", "Lissage fort demandé" };
            for (int i = 0; i < 3; i++) {
                int amount = new[] { 16, 32, 48 }[i];
                ProfileCard(256 + i * 292, 148, 276, 104, TextureProfile.Modes[i], notes[i], "LOD  " + TextureProfile.Format(amount) + ",0", prefs.LOD == amount, () => {
                    prefs.LOD = amount;
                    Change();
                });
            }
            Card(256, 268, 520, 350, 22);
            Txt("Filtrage des textures", 280, 284, 440, 28, 18, 700, Ink);
            Txt("Valeur NVIDIA Profile Inspector  ·  LOD Bias (DX)", 280, 312, 472, 20, 12.5f, 500, Grey);
            SliderRow("Biais de détail", 280, 344, 472, 0, 64, prefs.LOD, v => {
                prefs.LOD = v;
                Change();
            }, "", true, TextureProfile.Format(prefs.LOD));
            Rule(280, 410, 472);
            Txt("Compatibilité LOD  ·  essai", 280, 422, 380, 24, 14.5f, 600, Ink);
            Txt("Active Replay All sur Fortnite. Peut être ignoré en DX12.", 280, 446, 400, 20, 12.5f, 500, Grey);
            Toggle(706, 430, prefs.Compat, () => {
                prefs.Compat = !prefs.Compat;
                Change();
            }, 420, false, "compat");
            Rule(280, 484, 472);
            Txt("Filtrage prudent", 280, 496, 380, 24, 14.5f, 600, Ink);
            Txt(prefs.LOD > 24 ? "Biais élevé : risque de flou et de défauts au sol." : "Réduit les optimisations de filtrage quand il est activé.", 280, 520, 410, 20, 12.5f, 500, prefs.LOD > 24 ? Red : Grey);
            Toggle(706, 504, prefs.Smooth, () => {
                prefs.Smooth = !prefs.Smooth;
                Change();
            }, 420, false, "smooth");
            Txt("Le LOD affecte aussi les textures du terrain.", 280, 572, 472, 22, 12.5f, 500, Soft);
            Card(792, 268, 324, 350, 22);
            Txt("Profil Fortnite", 816, 284, 276, 28, 18, 700, Ink);
            Row("LOD actuel", driver?.Bias ?? "—", 816, 316, 276, Blue);
            Row("Filtrage actuel", driver == null ? "—" : driver.Value[1] == 20 ? "Perf. max" : driver.Value[1] == 10 ? "Performance" : driver.Value[1] == 0 ? "Qualité" : "Qualité +", 816, 342, 276);
            Row("Rendu du jeu", RendererLabel, 816, 368, 276, GroundRisk ? Red : StableActive ? Green : Ink);
            Rule(816, 402, 276);
            Txt(inGame ? "Ferme Fortnite avant d’appliquer." : driver == null ? "Clique pour voir le diagnostic." : "Sauvegarde automatique avant modification.", 816, 410, 276, 22, 12.5f, 500, inGame ? Red : Grey);
            Primary(driver == null ? "Diagnostic NVIDIA" : "Vérifier et appliquer", 816, 440, 276, 46, () => DriverApply(), "arrow");
            Secondary("Sols nets  ·  LOD 0", 816, 494, 276, 42, () => DriverApply(false, true));
            Secondary("Restaurer l’origine", 816, 544, 276, 42, () => DriverApply(true));
            GroundBanner();
        }
        void GroundBanner() {
            const float y = 634;
            bool risk = GroundRisk, stable = StableActive;
            Card(256, y, 860, 76, 20, risk ? Ui.Rgb(0xFFF2F4) : Color.FromArgb(235, 255, 255, 255));
            Dot(296, y + 38, 18, risk ? Ui.Rgb(0xFFDDE3) : stable ? Ui.Rgb(0xDDF6E4) : Ui.BlueSoft);
            IconAt(risk ? "info" : stable ? "check" : "shield", 285, y + 27, 22, risk ? Red : stable ? Green : Blue, 2.1f);
            Txt(risk ? "Sol invisible : mode Performance + biais LOD du pilote" : stable ? "Sol stable actif  ·  DirectX 12 + Nanite" : "Sol stable  ·  DirectX 12 + Nanite",
                328, y + 15, 570, 24, 14.5f, 600, risk ? Red : Ink);
            Txt(risk ? "Le terrain peut disparaître en Battle Royale. Active Sol stable ou reviens à LOD 0." :
                stable ? "Le sol reste affiché avec les textures potato du pilote." : "Garde le sol visible avec les textures potato. Peut coûter des FPS.",
                328, y + 39, 570, 22, 13, 500, Grey);
            if (stable) Secondary("Sauvegardes", 920, y + 18, 176, 40, () => Go(5), "arrow");
            else Primary("Activer Sol stable", 908, y + 16, 188, 44, ApplyStableGround, "arrow");
        }
        void VideoPanel() {
            string[] notes = { "Textures basses et ombres", "Effets et végétation réduits", "Distance d’affichage réduite" };
            for (int i = 0; i < 3; i++) {
                int index = i;
                ProfileCard(256 + i * 292, 148, 276, 84, Potato.Modes[i], notes[i], null, potato.Level == i, () => potato.Level = index);
            }
            Card(256, 248, 520, 370, 22);
            Txt("Performances en jeu", 280, 264, 440, 28, 18, 700, Ink);
            Txt("Limite de FPS", 280, 298, 300, 20, 13, 500, Grey);
            int[] choices = new[] { -1 }.Concat(Potato.Rates).ToArray();
            float cx = 280;
            for (int i = 0; i < choices.Length; i++) {
                int rate = choices[i];
                float width = i == 0 ? 84 : i == 1 ? 70 : 38;
                Chip(rate > 0 ? rate.ToString() : RateText(rate), cx, 326, width, 34, potato.Rate == rate, () => potato.Rate = rate);
                cx += width + 6;
            }
            Rule(280, 380, 472);
            Txt("Mode Performance", 280, 392, 380, 24, 14.5f, 600, Ink);
            bool perfRisk = potato.Performance && DriverLodActive;
            Txt(perfRisk ? "Avec le biais LOD du pilote, le sol peut disparaître." : "Rendu Performance de Fortnite, plus léger que DirectX 12.", 280, 416, 410, 20, 12.5f, 500, perfRisk ? Red : Grey);
            Toggle(706, 398, potato.Performance, () => potato.Performance = !potato.Performance, 420, false, "perf");
            Rule(280, 452, 472);
            Txt("Compteur de FPS en jeu", 280, 464, 380, 24, 14.5f, 600, Ink);
            Txt("Affiche les images par seconde dans Fortnite.", 280, 488, 410, 20, 12.5f, 500, Grey);
            Toggle(706, 470, potato.Counter, () => potato.Counter = !potato.Counter, 420, false, "counter");
            Rule(280, 524, 472);
            Txt("Passer en fenêtré plein écran", 280, 536, 380, 24, 14.5f, 600, Ink);
            Txt("Optionnel pour les superpositions. Peut changer le format.", 280, 560, 410, 20, 12.5f, 500, Grey);
            Toggle(706, 542, potato.Windowed, () => potato.Windowed = !potato.Windowed, 420, false, "windowed");
            Card(792, 248, 324, 370, 22);
            Txt("Réglages lus", 816, 264, 276, 28, 18, 700, Ink);
            Row("Textures", config?.Value("sg.TextureQuality") == "0" ? "Basses" : config?.Value("sg.TextureQuality") ?? "—", 816, 302, 276);
            Row("Limite de FPS", CurrentRate, 816, 330, 276);
            Row("Mode de rendu", RendererLabel, 816, 358, 276, GroundRisk ? Red : Ink);
            Rule(816, 394, 276);
            Txt("V-Sync et flou désactivés.", 816, 406, 276, 20, 12.5f, 500, Grey);
            Txt("Seuls les champs existants changent.", 816, 428, 276, 20, 12.5f, 500, Grey);
            int? count = config?.Plan(potato.Values()).Length;
            Txt(inGame ? "Ferme Fortnite avant d’appliquer." : count.HasValue ? count + (count == 1 ? " réglage à vérifier" : " réglages à vérifier") : "Configuration indisponible", 816, 470, 276, 24, 13.5f, 700, inGame || !count.HasValue ? Red : Blue);
            Primary("Vérifier et appliquer", 816, 552, 276, 46, () => ApplyVideo(false), "arrow");
            HintCard(634, "Dans Fortnite : Vidéo → Mode de rendu → Performance.", "Les options vidéo du jeu sont indépendantes du profil de textures NVIDIA.", () => Go(5), "Restaurer");
        }
        void HistoryPage() {
            Card(256, 92, 860, 140, 22);
            Dot(304, 162, 26, Ui.BlueSoft);
            IconAt("history", 291, 149, 26, Blue, 2f);
            string plural = history.Count > 1 ? "s" : "";
            Txt(history.Count + " sauvegarde" + plural + " disponible" + plural, 346, 110, 520, 34, 22, 700, Ink);
            Txt("Réglages vidéo de Fortnite  ·  annulation du plus récent au plus ancien.", 346, 146, 540, 22, 13, 500, Grey);
            Txt(driver != null ? "Le profil NVIDIA se restaure depuis Potato Graphics." : "La saturation revient seule quand Fortnite perd le focus.", 346, 170, 540, 22, 13, 500, Grey);
            Secondary(driver != null ? "Profil NVIDIA" : "Profil du jeu", 920, 140, 176, 42, () => Go(2), "arrow");
            Card(256, 248, 860, 370, 22);
            if (history.Count == 0) {
                Dot(686, 336, 34, Ui.Fill);
                IconAt("history", 670, 320, 32, Soft, 2f);
                Txt(backupError ?? "Aucune modification à annuler", 280, 388, 812, 32, 20, 700, Ink, 1);
                Txt("Les réglages de ton viseur et de tes couleurs sont enregistrés séparément.", 280, 422, 812, 24, 13.5f, 500, Grey, 1);
                Primary("Potato Graphics", 576, 482, 220, 46, () => Go(2), "arrow");
            } else {
                var b = history[undoIndex];
                Txt(b.Label, 280, 266, 560, 30, 20, 700, Ink);
                Txt(b.Created.ToString("dd/MM/yyyy   HH:mm:ss"), 280, 298, 400, 22, 13, 500, Grey);
                IconButton("left", 990, 272, 34, () => undoIndex = Math.Max(0, undoIndex - 1));
                Txt((undoIndex + 1) + " / " + history.Count, 1024, 272, 34, 34, 13, 600, Ink, 1);
                IconButton("right", 1058, 272, 34, () => undoIndex = Math.Min(history.Count - 1, undoIndex + 1));
                Rule(280, 336, 812);
                Txt("CHANGEMENTS SAUVEGARDÉS", 280, 350, 400, 20, 11, 700, Soft);
                int rows = Math.Min(b.Changes.Length, 4);
                for (int i = 0; i < rows; i++) {
                    var c = b.Changes[i];
                    Txt(c.Key, 280, 378 + 32 * i, 480, 26, 13.5f, 600, Ink);
                    Txt(c.Before + "   →   " + c.After, 760, 378 + 32 * i, 332, 26, 13.5f, 600, Grey, 2);
                }
                Secondary("Voir les " + b.Changes.Length + " valeurs", 280, 552, 230, 44, () => Inform(Detail(b.Changes)));
                if (undoIndex == 0) Primary("Annuler le dernier profil", 816, 552, 276, 44, () => ApplyVideo(true), "history");
                else Secondary("Retour au plus récent", 816, 552, 276, 44, () => undoIndex = 0, "left");
            }
            HintCard(634, "Sauvegardes locales", "Seuls les champs vidéo modifiés sont conservés, sans copier les autres données de ton compte.");
        }
        void Settings() {
            Card(256, 92, 860, 200, 22);
            Txt("Fonctionnement", 280, 108, 600, 28, 18, 700, Ink);
            Txt("Réduire dans la zone de notification", 280, 148, 700, 24, 14.5f, 600, Ink);
            Txt("Le bouton – masque la fenêtre. La croix quitte totalement l’application.", 280, 172, 700, 20, 13, 500, Grey);
            Toggle(1046, 154, prefs.Tray, () => { prefs.Tray = !prefs.Tray; Change(); }, 760, false, "tray");
            Rule(280, 208, 812);
            Txt("Raccourcis uniquement dans Fortnite", 280, 222, 700, 24, 14.5f, 600, Ink);
            Txt(session.Warning ?? "Ctrl + Alt + F8 : viseur  ·  Ctrl + Alt + F9 : couleurs  ·  après autorisation.", 280, 246, 740, 20, 13, 500, Grey);
            Toggle(1046, 228, prefs.Hotkeys, () => { prefs.Hotkeys = !prefs.Hotkeys; Change(); }, 760, false, "hotkeys");
            Card(256, 308, 860, 310, 22);
            g.DrawImage(logo, 280, 330, 44, 44);
            Txt("RiftKit  4.1", 338, 330, 400, 26, 20, 700, Ink);
            Txt("Viseurs, Potato Graphics, couleurs et réseau pour Fortnite.", 338, 356, 600, 20, 13, 500, Grey);
            Rule(280, 394, 812);
            Txt("Application indépendante, non affiliée à Epic Games. Aucun démarrage automatique.", 280, 410, 812, 22, 13, 500, Grey);
            Txt("Les superpositions Windows ne fonctionnent pas toujours en plein écran exclusif.", 280, 434, 812, 22, 13, 500, Grey);
            Txt("Respecte les règles des tournois. En cas de doute, désactive les superpositions.", 280, 458, 812, 22, 13, 500, Grey);
            Txt("Police Inter  ·  licence SIL Open Font License 1.1", 280, 492, 812, 20, 12, 500, Soft);
            Secondary("Arrêter les fonctions en jeu", 280, 548, 290, 46, () => {
                prefs.Overlay = false;
                prefs.Colors = false;
                prefs.Wifi = false;
                prefs.Consent = false;
                prefs.DisplayConsent = false;
                Change();
                Tick();
                Toast("Superpositions, raccourcis et mode Wi-Fi coupés.");
            });
            Secondary("Relire la configuration", 802, 548, 290, 46, () => {
                RefreshData();
                if (videoError != null) Inform(videoError);
                else Toast("Configuration vidéo reconnue.");
            });
            HintCard(634, "Mode léger permanent", "Aucune capture vidéo. Les animations ne tournent que pendant tes interactions.");
        }
        readonly List<long> samples = new List<long>();
        bool runningTest;
        int testVersion;
        string pingStatus;
        long[] ValidSamples => samples.Where(x => x >= 0).ToArray();
        string AveragePing => ValidSamples.Length > 0 ? Math.Round(ValidSamples.Average()) + " ms" : "— ms";
        string Jitter {
            get {
                var values = ValidSamples;
                if (values.Length < 2) return "— ms";
                return Math.Round(values.Zip(values.Skip(1), (a, b) => Math.Abs(a - b)).Average(), 1) + " ms";
            }
        }
        string Loss => samples.Count > 0 ? Math.Round(100.0 * samples.Count(n => n < 0) / samples.Count, 1) + " %" : "— %";
        void ChangeRegion(int delta) {
            if (runningTest) return;
            prefs.Region = (prefs.Region + Network.Servers.Length + delta) % Network.Servers.Length;
            samples.Clear();
            pingStatus = null;
            Change();
        }
        async void TestNetwork() {
            int id = ++testVersion;
            if (runningTest) {
                runningTest = false;
                pingStatus = "Test interrompu.";
                Invalidate();
                return;
            }
            runningTest = true;
            samples.Clear();
            pingStatus = "Connexion à la cible Epic…";
            Invalidate();
            try {
                string target = Network.Host(prefs.Region);
                var addresses = await Dns.GetHostAddressesAsync(target);
                var ip = addresses.FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) ?? addresses.First();
                using var ping = new Ping();
                for (int i = 0; i < 12; i++) {
                    if (closed || id != testVersion) return;
                    long value = -1;
                    try {
                        var reply = await ping.SendPingAsync(ip, 1000);
                        if (reply.Status == IPStatus.Success) value = reply.RoundtripTime;
                    } catch (PingException) { }
                    if (closed || id != testVersion) return;
                    samples.Add(value);
                    pingStatus = (i + 1) + " / 12 mesures";
                    Invalidate();
                    if (i < 11) await Task.Delay(400);
                }
                if (id == testVersion) pingStatus = ValidSamples.Length == 0 ? "Pas de réponse ICMP. Essaie une autre région." : "Test terminé  ·  12 mesures";
            } catch (Exception) {
                if (id == testVersion) pingStatus = "Cible indisponible. Vérifie la région et la connexion.";
            } finally {
                if (id == testVersion && !closed) {
                    runningTest = false;
                    Invalidate();
                }
            }
        }
        void NetworkPage() {
            var net = session.Net;
            Card(256, 92, 860, 362, 22);
            Txt("Test de latence", 280, 108, 320, 30, 20, 700, Ink);
            Txt(Network.Host(prefs.Region), 280, 138, 320, 20, 13, 500, Grey);
            IconButton("left", 616, 112, 34, () => ChangeRegion(-1));
            Txt(Network.Servers[prefs.Region], 652, 112, 158, 34, 15, 600, Ink, 1);
            IconButton("right", 812, 112, 34, () => ChangeRegion(1));
            Primary(runningTest ? "Arrêter" : "Tester le ping", 900, 107, 196, 46, TestNetwork, runningTest ? "close" : "arrow");
            Rule(280, 174, 812);
            string[] metrics = { "Ping moyen", "Gigue", "Perte ICMP" };
            string[] values = { AveragePing, Jitter, Loss };
            for (int i = 0; i < 3; i++) {
                Txt(metrics[i], 280 + i * 272, 188, 250, 20, 13, 500, Grey);
                Txt(values[i], 280 + i * 272, 210, 250, 40, 30, 700, i == 0 ? Blue : Ink);
            }
            Fill(280, 264, 812, 122, 16, Ui.Rgb(0xF4F6FA));
            for (int j = 1; j < 4; j++) Rule(298, 264 + j * 30, 776, Ui.Rgb(0xE6EAF1));
            if (samples.Count == 0) Txt("Le graphique apparaîtra ici pendant le test.", 280, 264, 812, 122, 13, 500, Soft, 1);
            long highest = Math.Max(40, ValidSamples.DefaultIfEmpty(0).Max());
            using (var stroke = new Pen(Blue, 2.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                PointF? previous = null;
                for (int i = 0; i < samples.Count; i++) {
                    float x = 308 + 68.5f * i;
                    if (samples[i] < 0) {
                        Dot(x, 366, 4.5f, Red);
                        previous = null;
                    } else {
                        var p = new PointF(x, 372 - samples[i] * 92f / highest);
                        if (previous.HasValue) g.DrawLine(stroke, previous.Value, p);
                        Dot(x, p.Y, 4.5f, Color.White);
                        Ring(x, p.Y, 4.5f, Blue, 2);
                        previous = p;
                    }
                }
            }
            Txt(pingStatus ?? "12 mesures à la demande  ·  le ping d’une partie peut être différent.", 280, 398, 812, 22, 12.5f, 500, Grey);
            Card(256, 470, 860, 148, 22);
            Dot(302, 514, 22, Ui.BlueSoft);
            IconAt("wifi", 291, 503, 22, Blue, 2f);
            Txt("Boost Wi-Fi", 338, 496, 300, 34, 18, 700, Ink);
            Txt(net.Link, 760, 496, 260, 34, 13, 700, Blue, 2);
            Toggle(1046, 499, prefs.Wifi, () => {
                net.Refresh();
                if (!prefs.Wifi && !net.Available) {
                    Inform("Aucun Wi-Fi connecté. Le mode Wi-Fi ne concerne pas l’Ethernet.");
                    return;
                }
                prefs.Wifi = !prefs.Wifi;
                Change();
            }, 0, false, "wifi");
            Txt("Demande le mode multimédia du pilote Wi-Fi tant que Fortnite est au premier plan.", 280, 542, 812, 20, 13, 500, Grey);
            Txt("Ce mode concerne toute la carte et peut réduire certaines variations de latence, sans garantie.", 280, 564, 812, 20, 13, 500, Grey);
            Txt(prefs.Wifi ? net.LastStatus : "Inactif  ·  aucune modification du DNS ou du routeur", 280, 588, 812, 20, 12.5f, 700, prefs.Wifi ? Blue : Soft);
            HintCard(634, "Pour une mesure utile", "Compare avec le ping affiché en jeu. En Ethernet, laisse le mode Wi-Fi désactivé.");
        }
    }
}
