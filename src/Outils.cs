using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RiftKit {
    partial class Dashboard {
        string RateText(int value) => value < 0 ? "Inchangé" : value == 0 ? "Illimité" : value+" FPS";
        string CurrentRate {
            get {
                string rate = config?.Value("FrameRateLimit");
                if (rate == null) return "—";
                return double.TryParse(rate,NumberStyles.Float,CultureInfo.InvariantCulture,out var n) && n > 0 ? n.ToString("0.#")+" FPS" : "Illimité";
            }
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
            var name = undo ? backup.Label : "Vidéo  •  "+Potato.Modes[potato.Level];
            string message = undo ? "Annuler « "+name+" » ?\nLa dernière sauvegarde sera retirée. Vérifie les valeurs actuelles."
                : "Appliquer « "+name+" » à Fortnite ?\nLes valeurs actuelles seront sauvegardées avant l’écriture.";
            if (!undo && potato.Windowed)
                message += "\n\nFenêtré plein écran : la résolution du bureau peut remplacer ta résolution étirée.";
            if (!Ask(message+"\n\n"+(plan.Length == 0 ? "Les anciennes valeurs sont déjà en place." : Detail(plan)))) return;
            config.Commit(plan,name,backup);
            undoIndex=0;
            RefreshData();
            Toast(undo ? "Dernière modification annulée." : "Profil enregistré. Lance Fortnite pour le tester.");
        }
        void DriverApply(bool restore=false,bool ground=false) {
            if (GameWindow.Running()) {
                Inform("Ferme Fortnite pour régler le profil NVIDIA.");
                return;
            }
            if (restore && !File.Exists(TextureProfile.BackupFile)) {
                Inform("Pas de sauvegarde NVIDIA : aucun profil n’a encore été appliqué depuis la V3.");
                return;
            }
            ReadGpu();
            if (driver==null) {
                Inform(nvidiaError);
                return;
            }
            var before=driver;
            var initial=File.Exists(TextureProfile.BackupFile) ? TextureProfile.LoadBackup() : before;
            var target=restore ? initial : TextureProfile.Plan(ground ? 0 : prefs.LOD,ground || prefs.Smooth,prefs.Compat,initial);
            if (before.Matches(target) && !restore) {
                Toast("Ce profil est déjà appliqué sur le pilote.");
                return;
            }
            string heading=restore ? "Restaurer les réglages présents avant le premier profil V3 ?" :
                ground ? "Réduire les risques de défauts de terrain en revenant au LOD neutre ?" : "Appliquer ces réglages au profil NVIDIA de Fortnite ?";
            string notice=restore ? "La sauvegarde initiale sera retirée après vérification." :
                "La V3 conserve les valeurs initiales jusqu’à la restauration.\nLe rendu peut ignorer le LOD ou présenter des défauts. Ce réglage n’est pas validé par Epic pour la compétition.";
            if (!restore && !ground && prefs.Compat && prefs.LOD>0)
                notice+="\n\nEssai Replay All : peut être ignoré par DirectX 12 ou réduire les FPS. Si l’image se dégrade, restaure le profil.";
            if (!Ask(heading+"\n\n"+TextureProfile.Details(before,target)+"\n\n"+notice+"\n\nLe profil global n’est pas modifié.")) return;
            try {
                TextureProfile.Apply(before,target,restore);
                if (ground) {
                    prefs.LOD=0;
                    prefs.Smooth=true;
                    Change();
                }
                Toast(restore ? "Profil NVIDIA initial restauré et vérifié." : "Réglages relus dans le profil NVIDIA de Fortnite.");
            } finally {
                ReadGpu();
                Invalidate();
            }
        }
        void GraphicsPage() {
            Button(NvidiaTab ? "Textures NVIDIA" : "Textures du jeu",240,93,188,42,() => {
                videoTab=false;
                diagnosticTab=false;
                Scan();
            },!videoTab && !diagnosticTab);
            Button("Vidéo et FPS",440,93,163,42,() => { videoTab=true; diagnosticTab=false; },videoTab);
            Button("Diagnostic",615,93,156,42,() => { Scan(); videoTab=false; diagnosticTab=true; },diagnosticTab);
            Label(lastGame.Summary,782,93,324,42,15,Dim,true,2);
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
            for (int i=0;i<3;i++) {
                int id=i, x=240+i*295, amount=new[]{16,32,48}[i];
                bool chosen=prefs.LOD==amount;
                bool over=Hit(new RectangleF(x,158,278,112),() => {
                    prefs.LOD=amount;
                    Change();
                });
                Box(x,158,278,112,16,chosen?C(0x21301F):over?Alt:Panel,chosen?Lime:Line);
                Label(TextureProfile.Modes[i],x+20,172,208,34,21,chosen?Lime:White,true);
                if (chosen) IconAt("check",x+231,178,20,Lime);
                Label(new[]{ "Lissage léger demandé", "Détails réduits demandés", "Lissage fort demandé" }[i],x+20,207,245,23,14,Dim);
                Label("LOD  "+TextureProfile.Format(amount)+",0",x+20,233,241,27,15,Lime,true);
            }
            Box(240,288,530,335,16,Panel,Line);
            Label("Filtrage des textures",263,304,460,32,20,White,true);
            Label("Valeur NVIDIA Profile Inspector : LOD Bias (DX)",263,342,487,25,14,Dim);
            Slider("Biais de détail",263,379,480,0,64,prefs.LOD,v => {
                prefs.LOD=v;
                Change();
            },Lime,"",true,TextureProfile.Format(prefs.LOD));
            Rule(263,438,481);
            Label("Compatibilité LOD • essai",263,450,386,28,16,White,true);
            Switch(697,452,prefs.Compat,() => {
                prefs.Compat=!prefs.Compat;
                Change();
            },413);
            Label("Active Replay All sur Fortnite. Peut être ignoré en DX12.",263,481,480,25,14,Dim);
            Label("Filtrage prudent",263,521,367,29,16,White,true);
            Switch(697,523,prefs.Smooth,() => {
                prefs.Smooth=!prefs.Smooth;
                Change();
            },413);
            Label(prefs.LOD>24 ? "Biais élevé : risque de flou et de défauts au sol." : "Réduit les optimisations de filtrage quand il est activé.",263,553,483,29,14,prefs.LOD>24?Red:Dim);
            Label("Le LOD affecte aussi les textures du terrain.",263,584,480,23,14,Dim);
            Box(787,288,321,335,16,Panel,Line);
            Label("Profil Fortnite",810,304,258,35,20,White,true);
            Label("LOD actuel",810,350,148,27,14,Dim);
            Label(driver?.Bias ?? "—",940,350,143,27,17,Lime,true,2);
            Label("Filtrage actuel",810,384,156,27,14,Dim);
            Label(driver==null?"—":driver.Value[1]==20?"Perf. max":driver.Value[1]==10?"Performance":driver.Value[1]==0?"Qualité":"Qualité +",954,384,129,27,14,White,true,2);
            Rule(810,425,273);
            Label(inGame ? "Ferme Fortnite avant d’appliquer." : driver==null ? "Clique pour voir le diagnostic." : "Sauvegarde avant modification",810,435,275,27,14,inGame?Red:Dim);
            Button(driver==null ? "Diagnostic NVIDIA" : "Vérifier et appliquer",810,473,275,43,() => DriverApply(),true,"arrow");
            Button("Sols nets   /   LOD 0",810,524,275,36,() => DriverApply(false,true));
            Button("Restaurer avant V3",810,568,275,36,() => DriverApply(true));
            Hint(639,"Textures du jeu   /   AMD et NVIDIA",
                "Applique le mode Performance et les textures basses sans toucher à la résolution 3D.",NativeTextures,"Vérifier");
        }
        void VideoPanel() {
            for (int i=0;i<3;i++) {
                int index=i, x=240+i*295;
                bool active=potato.Level==i;
                bool over=Hit(new RectangleF(x,158,278,77),() => potato.Level=index);
                Box(x,158,278,77,13,active?C(0x202A1E):over?Alt:Panel,active?Lime:Line);
                Label(Potato.Modes[i],x+20,167,198,29,18,active?Lime:White,true);
                Label(new[]{ "Textures basses et ombres", "Effets et végétation réduits", "Distance d’affichage réduite" }[i],x+20,197,251,24,14,Dim);
                if (active) IconAt("check",x+231,175,20,Lime);
            }
            Box(240,253,535,366,15,Panel,Line);
            Label("Performances en jeu",262,270,460,35,20,White,true);
            Label("Limite de FPS",263,319,358,25,14,Dim,true);
            int[] choices=new[]{-1}.Concat(Potato.Rates).ToArray();
            for (int i=0;i<choices.Length;i++) {
                int rate=choices[i], x=i==0 ? 262 : i==1 ? 357 : 435+46*(i-2);
                int width=i==0 ? 89 : i==1 ? 72 : 40;
                bool selected=potato.Rate==rate;
                bool over=Hit(new RectangleF(x,354,width,36),() => potato.Rate=rate);
                Box(x,354,width,36,8,selected?Lime:over?C(0x363C48):Alt);
                Label(rate>0 ? rate.ToString() : RateText(rate),x,354,width,36,13,selected?Ink:White,true,1);
            }
            Rule(263,417,488);
            Label("Compteur de FPS en jeu",263,439,368,30,15,White,true);
            Switch(706,442,potato.Counter,() => potato.Counter=!potato.Counter,427);
            Label("Passer en fenêtré plein écran",263,497,401,28,15,White,true);
            Label("Optionnel pour les superpositions. Peut changer le format.",263,540,481,40,14,Dim);
            Switch(706,500,potato.Windowed,() => potato.Windowed=!potato.Windowed,427);
            Box(792,253,316,366,16,Panel,Line);
            Label("Réglages lus",814,272,254,32,19,White,true);
            Label("Textures",814,318,157,24,14,Dim);
            Label(config?.Value("sg.TextureQuality")=="0" ? "Basses" : config?.Value("sg.TextureQuality") ?? "—",970,318,114,24,15,White,true,2);
            Label("Limite de FPS",814,353,157,24,14,Dim);
            Label(CurrentRate,971,353,113,24,15,White,true,2);
            Rule(814,395,270);
            Label("V-Sync et flou désactivés.",814,419,271,24,14,Dim);
            Label("Seuls les champs existants changent.",814,450,276,24,14,Dim);
            int? count=config?.Plan(potato.Values()).Length;
            Label(inGame ? "Ferme Fortnite avant d’appliquer." : count.HasValue ? count+" réglage(s) à vérifier" : "Configuration indisponible",814,496,271,28,14,inGame ? Red : Lime,true);
            Button("Vérifier et appliquer",814,548,271,46,() => ApplyVideo(false),true,"arrow");
            Hint(639,"Dans Fortnite : Vidéo → Mode de rendu → Performance.",
                "Les options vidéo du jeu sont indépendantes du profil de textures NVIDIA.",() => Go(5),"Restaurer");
        }
        void HistoryPage() {
            Box(240,97,868,135,17,Panel,Line);
            Box(262,120,51,51,13,C(0x253224));
            IconAt("history",274,131,28,Lime);
            Label(history.Count+" sauvegarde"+(history.Count==1?"":"s")+" disponible"+(history.Count==1?"":"s"),335,114,540,36,22,White,true);
            Label("Réglages vidéo de Fortnite • annulation du plus récent au plus ancien.",335,154,742,27,15,Dim);
            Button(driver!=null ? "Profil NVIDIA" : "Profil du jeu",900,117,184,42,() => Go(2),false,"arrow");
            Label(driver!=null ? "Retour V3 : profil NVIDIA qui précédait la V3. Les sauvegardes V2 restent dans la V2." : "Les réglages AMD de saturation suivent le focus du jeu.",335,181,746,27,15,Dim);
            if (history.Count==0) {
                Box(240,250,868,366,16,Panel,Line);
                IconAt("history",652,321,44,Soft);
                Label(backupError ?? "Aucune modification à annuler",260,392,828,42,21,White,true,1);
                Label("Les réglages de ton viseur et de tes couleurs sont enregistrés séparément.",260,438,828,30,15,Dim,false,1);
                Button("Potato Graphics",562,503,224,45,() => Go(2),true,"arrow");
            } else {
                var b=history[undoIndex];
                Box(240,250,868,366,16,Panel,Line);
                Label(b.Label,262,267,340,36,20,White,true);
                Label(b.Created.ToString("dd/MM/yyyy   HH:mm:ss"),262,304,400,23,15,Dim);
                Mini("left",935,279,34,() => undoIndex=Math.Max(0,undoIndex-1));
                Label((undoIndex+1)+" / "+history.Count,968,279,86,34,14,Dim,true,1);
                Mini("right",1053,279,34,() => undoIndex=Math.Min(history.Count-1,undoIndex+1));
                Rule(263,347,821);
                Label("CHANGEMENTS SAUVEGARDÉS",263,364,602,24,13,Soft,true);
                int rows = Math.Min(b.Changes.Length,4);
                for (int i=0;i<rows;i++) {
                    var c = b.Changes[i];
                    Label(c.Key,263,393+31*i,508,28,15,White);
                    Label(c.Before+"    →    "+c.After,763,393+31*i,321,28,14,Dim,true,2);
                }
                Button("Voir les "+b.Changes.Length+" valeurs",263,542,234,46,() => Inform(Detail(b.Changes)));
                if (undoIndex==0) Button("Annuler le dernier profil",821,542,265,46,() => ApplyVideo(true),true,"history");
                else Button("Retour au plus récent",821,542,265,46,() => undoIndex=0,false,"left");
            }
            Hint(639,"Sauvegardes locales", "Seuls les champs vidéo modifiés sont conservés, sans copier les autres données de ton compte.");
        }
        void Settings() {
            Box(240,97,868,241,16,Panel,Line);
            Label("Fonctionnement",265,113,752,36,20,White,true);
            Label("Réduire dans la zone de notification",265,170,665,27,16,White,true);
            Label("Le bouton – masque la fenêtre. La croix quitte totalement l’application.",265,197,742,24,14,Dim);
            Switch(1035,183,prefs.Tray,() => { prefs.Tray=!prefs.Tray; Change(); },754);
            Rule(265,237,817);
            Label("Raccourcis uniquement dans Fortnite",265,250,745,28,16,White,true);
            Label(session.Warning ?? "Ctrl + Alt + F8 : viseur.   Ctrl + Alt + F9 : teinte.   Active d’abord une superposition.",265,280,752,26,14,Dim);
            Switch(1035,264,prefs.Hotkeys,() => { prefs.Hotkeys=!prefs.Hotkeys; Change(); },754);
            Box(240,359,868,260,16,Panel,Line);
            Label("RiftKit   /   3.0",265,376,745,36,20,White,true);
            Label("Application indépendante, non affiliée à Epic Games. Aucun démarrage automatique.",265,427,804,27,15,Dim);
            Label("Les superpositions Windows ne fonctionnent pas toujours en plein écran exclusif.",265,461,800,27,15,Dim);
            Label("Respecte les règles des tournois. En cas de doute, désactive les superpositions.",265,494,807,27,15,Dim);
            Button("Arrêter les fonctions en jeu",265,548,272,45,() => {
                prefs.Overlay=false;
                prefs.Colors=false;
                prefs.Wifi=false;
                prefs.Consent=false;
                prefs.DisplayConsent=false;
                Change();
                Tick();
                Toast("Superpositions, raccourcis et mode Wi-Fi coupés.");
            });
            Button("Relire la configuration",808,548,273,45,() => {
                RefreshData();
                if (videoError != null) Inform(videoError);
                else Toast("Configuration vidéo reconnue.");
            });
            Hint(639,"Mode léger permanent", "Aucune capture vidéo. Les superpositions sont redessinées seulement quand le réglage ou la fenêtre change.");
        }
        readonly List<long> samples = new List<long>();
        bool runningTest;
        int testVersion;
        string pingStatus;
        long[] ValidSamples => samples.Where(x => x>=0).ToArray();
        string AveragePing => ValidSamples.Length>0 ? Math.Round(ValidSamples.Average())+" ms" : "— ms";
        string Jitter {
            get {
                var values = ValidSamples;
                if (values.Length < 2) return "— ms";
                return Math.Round(values.Zip(values.Skip(1),(a,b) => Math.Abs(a-b)).Average(),1)+" ms";
            }
        }
        string Loss => samples.Count>0 ? Math.Round(100.0*samples.Count(n=>n<0)/samples.Count,1)+" %" : "— %";
        void ChangeRegion(int delta) {
            if (runningTest) return;
            prefs.Region = (prefs.Region + Network.Servers.Length + delta) % Network.Servers.Length;
            samples.Clear();
            pingStatus=null;
            Change();
        }
        async void TestNetwork() {
            int id=++testVersion;
            if (runningTest) {
                runningTest=false;
                pingStatus="Test interrompu.";
                Invalidate();
                return;
            }
            runningTest=true;
            samples.Clear();
            pingStatus="Connexion à la cible Epic…";
            Invalidate();
            try {
                string target=Network.Host(prefs.Region);
                var addresses=await Dns.GetHostAddressesAsync(target);
                var ip=addresses.FirstOrDefault(a=>a.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork) ?? addresses.First();
                using var ping=new Ping();
                for (int i=0;i<12;i++) {
                    if (closed || id!=testVersion) return;
                    long value=-1;
                    try {
                        var reply=await ping.SendPingAsync(ip,1000);
                        if (reply.Status==IPStatus.Success) value=reply.RoundtripTime;
                    } catch (PingException) { }
                    if (closed || id!=testVersion) return;
                    samples.Add(value);
                    pingStatus=(i+1)+" / 12 mesures";
                    Invalidate();
                    if (i < 11) await Task.Delay(400);
                }
                if (id==testVersion) pingStatus=ValidSamples.Length==0 ? "Pas de réponse ICMP. Essaie une autre région." : "Test terminé • 12 mesures";
            } catch (Exception) {
                if (id==testVersion) pingStatus="Cible indisponible. Vérifie la région et la connexion.";
            } finally {
                if (id==testVersion && !closed) {
                    runningTest=false;
                    Invalidate();
                }
            }
        }
        void NetworkPage() {
            var net=session.Net;
            Box(240,97,868,337,16,Panel,Line);
            Label("Test de latence",263,111,330,39,21,White,true);
            Label(Network.Host(prefs.Region),263,149,352,26,14,Dim);
            Mini("left",610,126,35,() => ChangeRegion(-1));
            Label(Network.Servers[prefs.Region],646,126,166,35,15,White,true,1);
            Mini("right",811,126,35,() => ChangeRegion(1));
            Button(runningTest ? "Arrêter" : "Tester le ping",889,120,195,45,TestNetwork,true,runningTest ? "close" : "arrow");
            Rule(263,191,823);
            string[] metrics={ "Ping moyen", "Gigue", "Perte ICMP" };
            string[] values={ AveragePing,Jitter,Loss };
            for (int i=0;i<3;i++) {
                Label(metrics[i],264+i*271,203,254,28,14,Dim,true);
                Label(values[i],264+i*271,229,255,43,28,i==0 ? Blue : White,true);
            }
            Box(264,286,820,98,10,Ink);
            for (int j=0;j<3;j++) Rule(281,307+j*28,785,C(0x212733));
            if (samples.Count==0) Label("Le graphique apparaîtra ici pendant le test.",264,286,820,98,14,Soft,false,1);
            long highest = Math.Max(40,ValidSamples.DefaultIfEmpty(0).Max());
            using var stroke=new Pen(Blue,2.3f);
            PointF? previous=null;
            for (int i=0;i<samples.Count;i++) {
                float x=286+70*i;
                if (samples[i]<0) {
                    Dot(x,364,4,Red);
                    previous=null;
                } else {
                    var p=new PointF(x,369-samples[i]*67f/highest);
                    if (previous.HasValue) g.DrawLine(stroke,previous.Value,p);
                    Dot(x,p.Y,4,Blue);
                    previous=p;
                }
            }
            Label(pingStatus ?? "12 mesures à la demande • le ping d’une partie peut être différent.",264,392,823,28,14,Dim);
            Box(240,451,868,168,16,Panel,Line);
            IconAt("wifi",264,473,23,Blue);
            Label("Boost Wi-Fi",301,464,332,40,20,White,true);
            Label(net.Link,698,464,295,40,15,Blue,true,2);
            Switch(1040,473,prefs.Wifi,() => {
                net.Refresh();
                if (!prefs.Wifi && !net.Available) {
                    Inform("Aucun Wi-Fi connecté. Le mode Wi-Fi ne concerne pas l’Ethernet.");
                    return;
                }
                prefs.Wifi=!prefs.Wifi;
                Change();
            });
            Label("Demande le mode multimédia du pilote Wi-Fi tant que Fortnite est au premier plan.",264,512,812,26,15,Dim);
            Label("Ce mode concerne toute la carte et peut réduire certaines variations de latence, sans garantie.",264,542,818,26,15,Dim);
            Label(prefs.Wifi ? net.LastStatus : "Inactif • aucune modification du DNS ou du routeur",264,579,812,22,14,prefs.Wifi?Lime:Soft,true);
            Hint(639,"Pour une mesure utile", "Compare avec le ping affiché en jeu. Si ton PC est en Ethernet, laisse le mode Wi-Fi désactivé.");
        }
    }
}
