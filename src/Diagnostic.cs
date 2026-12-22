using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace RiftKit {
    // Only the graphics indicators below are kept in memory. Logs are never copied or transmitted.
    sealed class LastSession {
        public string Api, Quality, Bias, Anisotropy, DeviceMode, When;
        public string Mode => DeviceMode=="ES31" ? "Performance" : DeviceMode ?? "Non identifié";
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
            RefreshData();
            ReadGpu();
            lastGame=LastSession.Read();
            Invalidate();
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
            if (!Ask("Activer le profil Performance + textures basses dans Fortnite ?\n\n"+Detail(changes)+
                "\n\nLes anciennes valeurs seront sauvegardées. Aucun changement de résolution 3D. Relance ensuite Fortnite et contrôle le diagnostic.")) return;
            config.Commit(changes,"Textures • AMD et NVIDIA");
            RefreshData();
            Toast("Profil vidéo enregistré. Contrôle-le après relance du jeu.");
        }
        void DiagnosticPanel() {
            Box(240,158,868,154,16,Panel,Line);
            Label("Dernier rendu détecté",263,175,465,30,21,White,true);
            Label(lastGame.When==null ? "Journal non disponible" : "Journal du "+lastGame.When,263,215,435,24,14,Dim);
            Label(lastGame.Summary,263,250,554,38,23,Lime,true);
            Button("Relire le journal",869,210,216,46,Scan,false,"history");
            string[] labels={ "Textures en jeu", "Biais de streaming", "Anisotropie" };
            string[] values={ lastGame.Quality=="0" ? "Basses  /  0" : lastGame.Quality ?? "—",lastGame.Bias ?? "—",lastGame.Anisotropy ?? "—" };
            for (int i=0;i<3;i++) {
                int x=240+i*295;
                Box(x,329,278,98,14,Panel,Line);
                Label(labels[i],x+20,341,232,27,15,Dim,true);
                Label(values[i],x+20,376,237,34,22,i==0?Mint:White,true);
            }
            Box(240,445,868,177,16,Panel,Line);
            Label("Ce que le journal confirme",263,459,709,34,19,White,true);
            Label(lastGame.Quality=="0" ? "Fortnite a chargé les textures basses. Le biais de streaming ne s’applique pas à tous les sols." :
                "Textures basses non confirmées : choisis Performance dans Fortnite, puis relance le jeu.",263,504,819,25,15,Dim);
            Label("Le journal ne prouve pas qu’un biais LOD du pilote est visible. Compare la même scène après relance.",263,534,816,24,15,Dim);
            Label(driver==null ? "Profil indépendant du constructeur disponible dans Vidéo et FPS." :
                "Profil NVIDIA lu : LOD "+driver.Bias+"    /    Replay All : "+(driver.Value[5]==8 ? "activé" : "désactivé"),263,577,813,26,15,Blue,true);
            Hint(639,"Données locales uniquement", "Seuls les indicateurs graphiques sont lus. Aucun envoi du journal ni capture d’écran.");
        }
        void SharedPanel() {
            Box(240,158,868,208,16,Panel,Line);
            Label("Rendu Performance",263,177,624,38,23,White,true);
            Label("Profil commun aux cartes AMD et NVIDIA",263,220,712,28,16,Mint,true);
            Label("Textures, effets, ombres et végétation au minimum. La résolution 3D reste inchangée.",263,257,823,27,15,Dim);
            Button("Vérifier et appliquer",263,304,232,43,NativeTextures,true,"arrow");
            Box(240,383,868,240,16,Panel,Line);
            Label("État de la configuration",263,398,668,35,19,White,true);
            Label("Qualité des textures",263,449,482,27,15,Dim);
            Label(config?.Value("sg.TextureQuality")=="0" ? "Basse" : "À vérifier",805,449,278,27,15,White,true,2);
            Label("Mode Performance demandé",263,485,486,26,15,Dim);
            Label(config?.Value("PreferredFeatureLevel")=="es31" ? "Oui" : "À vérifier en jeu",805,485,278,26,15,White,true,2);
            Rule(263,532,817);
            Label("Dernier lancement : "+lastGame.Summary,263,554,580,37,16,Blue,true);
            Button("Diagnostic",891,552,192,42,() => { Scan(); diagnosticTab=true; },false,"right");
            Hint(639,"Ce profil ne force pas de biais LOD AMD.","Le réglage Texture Filtering • LOD Bias (DX) de NVIDIA n’est pas transposable à Radeon.");
        }
    }
}
