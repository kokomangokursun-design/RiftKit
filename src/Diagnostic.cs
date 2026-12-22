using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace RiftKit {
    // Only the graphics indicators below are kept in memory. Logs are never copied or transmitted.
    sealed class LastSession {
        public string Api, Quality, Bias, Anisotropy, DeviceMode, When, Nanite;
        public string Mode => DeviceMode == "ES31" ? "Performance" : DeviceMode == null ? "Non identifié" : "DirectX 12" + (Nanite == "1" ? " + Nanite" : "");
        static readonly Regex SubMode = new Regex(@"Applied SubMode settings - Nanite (\d)", RegexOptions.IgnoreCase);
        public string Summary => (Api ?? "API inconnue")+"   /   "+Mode;
        static readonly Regex Renderer=new Regex(@"Using Default RHI:\s*(D3D1[12]|Vulkan)",RegexOptions.IgnoreCase);
        static readonly Regex Profile=new Regex(@"WindowsClient_(ES31|SM[56])_D3D1[12]RHI",RegexOptions.IgnoreCase);
        static readonly Regex Textures=new Regex(@"Applying CVar settings from Section \[TextureQuality@(\d+)\]",RegexOptions.IgnoreCase);
        static readonly Regex Settings=new Regex(@"Set CVar \[\[r\.(Streaming\.MipBias|MaxAnisotropy):([0-9.]+)\]\]",RegexOptions.IgnoreCase);
        public void Parse(string line) {
            if (line.Length>1000) return;
            if (line.Contains("Using Default RHI:")) {
                var m=Renderer.Match(line);
                if (m.Success) Api=m.Groups[1].Value.ToUpperInvariant().Replace("D3D","DX");
            }
            if (line.Contains("Applied SubMode settings")) {
                var sub = SubMode.Match(line);
                if (sub.Success) Nanite = sub.Groups[1].Value;
            }
            if (line.Contains("WindowsClient_")) {
                var m=Profile.Match(line);
                if (m.Success) DeviceMode=m.Groups[1].Value.ToUpperInvariant();
            }
            if (line.Contains("TextureQuality@")) {
                var m=Textures.Match(line);
                if (m.Success) Quality=m.Groups[1].Value;
            }
            if (line.Contains("MipBias") || line.Contains("MaxAnisotropy")) {
                var m=Settings.Match(line);
                if (!m.Success) return;
                if (m.Groups[1].Value.EndsWith("MipBias",StringComparison.OrdinalIgnoreCase)) Bias=m.Groups[2].Value;
                else Anisotropy=m.Groups[2].Value;
            }
        }
        public static LastSession Read() {
            var data=new LastSession();
            try {
                string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"FortniteGame\Saved\Logs\FortniteGame.log");
                using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
                data.When=File.GetLastWriteTime(path).ToString("dd/MM   HH:mm");
                using var reader=new StreamReader(file);
                long length=file.Length;
                int seen=0;
                while (reader.ReadLine() is string line) {
                    data.Parse(line);
                    if (length>12000000 && seen==0 && file.Position>5000000) {
                        reader.DiscardBufferedData();
                        file.Position=length-6000000;
                        reader.ReadLine();
                        seen++;
                    }
                    if (file.Position>length+65536) break;
                }
            } catch (IOException) { }
              catch (UnauthorizedAccessException) { }
            return data;
        }
    }
    partial class Dashboard {
        bool diagnosticTab;
        LastSession lastGame=new LastSession();
        bool NvidiaTab => driver!=null;
        void Scan() {
            if (previewMode) {
                RefreshData();
                ReadGpu();
                lastGame = LastSession.Read();
                return;
            }
            LoadData(true, true, true);
        }
        void NativeTextures() {
            if (GameWindow.Running()) {
                Inform("Ferme Fortnite pour appliquer le profil commun.");
                return;
            }
            RefreshData();
            if (config==null || backupError!=null) {
                Inform(videoError ?? backupError);
                return;
            }
            var options=new System.Collections.Generic.Dictionary<string,string> {
                { "PreferredFeatureLevel","es31" }, { "sg.TextureQuality","0" },
                { "sg.FoliageQuality","0" }, { "sg.ShadowQuality","0" },
                { "sg.EffectsQuality","0" }, { "sg.PostProcessQuality","0" },
                { "bShowGrass","False" }, { "bUseNanite","False" }, { "bRayTracing","False" }
            };
            var changes=config.Plan(options);
            if (changes.Length==0) {
                Inform("Tous les réglages disponibles sont déjà au minimum.\n\n"+
                    (config.Value("PreferredFeatureLevel")==null ? "Choisis le mode Performance dans les réglages Vidéo de Fortnite.\n" : "")+
                    "Vérifie les valeurs chargées dans Diagnostic après une partie. Le biais de streaming ne force pas le rendu de toutes les surfaces.");
                return;
            }
            string warning = DriverLodActive ? "\n\nAttention : le biais LOD du pilote NVIDIA est actif. En mode Performance, le sol peut disparaître en Battle Royale. Utilise plutôt « Sol stable » ou « Sols nets »." : "";
            if (!Ask("Activer le profil Performance + textures basses dans Fortnite ?\n\n"+Detail(changes)+
                "\n\nLes anciennes valeurs seront sauvegardées. Aucun changement de résolution 3D. Relance ensuite Fortnite et contrôle le diagnostic."+warning)) return;
            config.Commit(changes,"Textures • AMD et NVIDIA");
            RefreshData();
            Toast("Profil vidéo enregistré. Contrôle-le après relance du jeu.");
        }
        void DiagnosticPanel() {
            Card(256, 148, 860, 140, 22);
            Txt("Dernier rendu détecté", 280, 164, 560, 28, 18, 700, Ink);
            Txt(lastGame.When == null ? "Journal non disponible" : "Journal du " + lastGame.When, 280, 192, 560, 20, 13, 500, Grey);
            Txt(lastGame.Summary, 280, 222, 600, 40, 26, 700, Blue);
            Secondary("Relire le journal", 900, 196, 196, 44, Scan, "history");
            string[] labels = { "Textures en jeu", "Biais de streaming", "Anisotropie" };
            string[] values = { lastGame.Quality == "0" ? "Basses  /  0" : lastGame.Quality ?? "—", lastGame.Bias ?? "—", lastGame.Anisotropy ?? "—" };
            for (int i = 0; i < 3; i++) {
                float x = 256 + i * 292;
                Card(x, 304, 276, 104, 20);
                Txt(labels[i], x + 20, 322, 236, 20, 13, 500, Grey);
                Txt(values[i], x + 20, 348, 236, 38, 24, 700, i == 0 && lastGame.Quality == "0" ? Green : Ink);
            }
            Card(256, 424, 860, 194, 22);
            Txt("Ce que le journal confirme", 280, 440, 700, 28, 18, 700, Ink);
            Txt(lastGame.Quality == "0" ? "Fortnite a chargé les textures basses. Le biais de streaming ne s’applique pas à tous les sols." :
                "Textures basses non confirmées : choisis Performance dans Fortnite, puis relance le jeu.", 280, 478, 812, 22, 13.5f, 500, Grey);
            Txt("Le journal ne prouve pas qu’un biais LOD du pilote est visible. Compare la même scène après relance.", 280, 504, 812, 22, 13.5f, 500, Grey);
            Txt(driver == null ? "Profil indépendant du constructeur disponible dans Vidéo et FPS." :
                "Profil NVIDIA lu : LOD " + driver.Bias + "   ·   Replay All : " + (driver.Value[5] == 8 ? "activé" : "désactivé"), 280, 552, 812, 24, 13.5f, 700, Blue);
            HintCard(634, "Données locales uniquement", "Seuls les indicateurs graphiques sont lus. Aucun envoi du journal ni capture d’écran.");
        }
        void SharedPanel() {
            // AMD : aucun biais LOD n'est forcé par le pilote. Deux profils du jeu au choix.
            Card(256, 148, 422, 226, 22);
            Dot(300, 194, 22, Ui.BlueSoft);
            IconAt("bolt", 289, 183, 22, Blue, 2f);
            Txt("Rendu Performance", 334, 170, 330, 28, 19, 700, Ink);
            Txt("Le plus de FPS", 334, 198, 330, 20, 13, 700, Blue);
            Txt("Textures, effets et ombres au minimum, sans biais du pilote : le sol reste visible.", 280, 236, 374, 44, 13, 500, Grey, 0, true);
            Primary("Appliquer", 280, 306, 160, 44, NativeTextures, "arrow");
            Card(694, 148, 422, 226, 22);
            Dot(738, 194, 22, Ui.Rgb(0xDDF6E4));
            IconAt("shield", 727, 183, 22, Green, 2f);
            Txt("Sol stable", 772, 170, 330, 28, 19, 700, Ink);
            Txt("DirectX 12 + Nanite", 772, 198, 330, 20, 13, 700, Green);
            Txt("Si le terrain disparaît quand même, ce mode garde le sol affiché. Peut coûter des FPS.", 718, 236, 374, 44, 13, 500, Grey, 0, true);
            if (StableActive) Secondary("Actif", 718, 306, 160, 44, () => Go(5), "check");
            else Primary("Activer", 718, 306, 160, 44, ApplyStableGround, "arrow");
            Card(256, 390, 860, 228, 22);
            Txt("État de la configuration", 280, 406, 600, 28, 18, 700, Ink);
            Row("Qualité des textures", config?.Value("sg.TextureQuality") == "0" ? "Basse" : "À vérifier", 280, 444, 812);
            Row("Rendu du jeu", RendererLabel, 280, 472, 812, StableActive ? Green : Ink);
            Row("Biais LOD du pilote", "Aucun  ·  AMD", 280, 500, 812);
            Rule(280, 536, 812);
            Txt("Dernier lancement : " + lastGame.Summary, 280, 552, 600, 28, 13.5f, 700, Blue);
            Secondary("Diagnostic", 900, 544, 196, 44, () => { Scan(); diagnosticTab = true; }, "right");
            HintCard(634, "Sur AMD, RiftKit ne force aucun biais LOD.", "Les cartes Radeon n’ont pas d’équivalent DX12 au LOD Bias NVIDIA : seules les options du jeu changent.");
        }
    }
}
