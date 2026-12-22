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
        static readonly string[] Titles = { "Tableau de bord", "Studio de viseurs", "Potato Graphics", "Vibrance et couleurs", "Réseau et Wi-Fi", "Sauvegardes", "Réglages" };
        static readonly int[] Colors = { 0xC1FC4C, 0xFFFFFF, 0x59EBF9, 0xFE6262, 0xFF6EC7, 0xB493FF, 0xFFD54A };
        static readonly string[] TintNames = { "Naturel", "Vif", "Éclat", "Polaire", "Mangue", "Arcade" };
        static readonly int[] Tints = { 0xFFFFFF, 0xFF9B4B, 0xD978FF, 0x64D7FF, 0xFF9D45, 0xFB4CA1 };
        static readonly int[] Powers = { 0, 0, 0, 6, 7, 6 };
        static readonly int[] Intensities = { 50, 70, 84, 68, 75, 88 };
        static readonly int[] Swatches = { 0xC0C8D9, 0xC1FC4C, 0xD978FF, 0x64D7FF, 0xFF9D45, 0xFB4CA1 };
        string TintName => prefs.Filter < 0 ? "Personnalisé" : TintNames[prefs.Filter];
        void Frame() {
            Box(0,0,208,H,0,C(0x111319));
            Box(207,0,1,H,0,C(0x23272F));
            g.DrawIcon(Icon,new Rectangle(23,29,37,37));
            Label("RIFT",71,23,80,48,27,White,true,0,1);
            Label("KIT",129,23,60,48,27,Lime,true,0,1);
            Label("FORTNITE",26,105,144,20,12,Soft,true);
            Label("APPLICATION",26,420,144,20,12,Soft,true);
            for (int i=0;i<Navigation.Length;i++) {
                int j = i, y = i < 5 ? 137+i*50 : 452+(i-5)*50;
                bool over = Hit(new RectangleF(14,y,180,44),() => Go(j));
                var color = page == i ? Lime : over ? White : Dim;
                if (i == page || over) Box(14,y,180,44,10,i == page ? C(0x283423) : Alt);
                IconAt(Icons[i],28,y+12,20,color);
                Label(Navigation[i],60,y,133,44,15,color,true);
            }
            Rule(23,397,160);
            Box(15,615,178,71,13,Panel,Line);
            Dot(36,638,7,Color.FromArgb(28,inGame ? Mint : Soft));
            Dot(36,638,3.5f,inGame ? Mint : Soft);
            Label("Fortnite PC",53,626,131,23,15,White,true);
            Label(inGame ? "Jeu ouvert" : "Jeu fermé",53,648,132,24,13,Dim);
            Label("RIFTKIT   /   3.0",25,698,160,22,12,Soft,true);
            Label(Titles[page],240,17,480,60,30,White,true);
            bool valid = config != null;
            var colorStatus = valid ? Mint : C(0xF3BC68);
            bool overStatus = Hit(new RectangleF(819,31,181,34),() => {
                RefreshData();
                Toast(config != null ? "Configuration Fortnite relue." : "Configuration Fortnite introuvable.");
            });
            Box(819,31,181,34,17,overStatus ? Alt : C(0x141A1D),Line);
            Dot(837,48,3.5f,colorStatus);
            Label(valid ? "Config détectée" : "Config absente",848,31,141,34,14,colorStatus,true,1);
            Mini("min",1028,29,38,Minimize,true);
            Mini("close",1072,29,38,Close,true);
        }
        void Cycle(int direction) {
            prefs.Selected = (prefs.Selected+direction+12)%12;
            Change();
        }
        void DrawSight(int cx,int cy,float zoom) {
            Reticle.Draw(g,prefs.Selected,Current,cx,cy,zoom,Current.Alpha);
        }
        void Home() {
            Clip(240,96,868,264,20,() => {
                Art(240,96,868,264);
                using var shade = new LinearGradientBrush(new Rectangle(239,96,630,265),C(0x121225),Color.Transparent,0f);
                shade.InterpolationColors = new ColorBlend {
                    Colors = new[] { C(0x151528),Color.FromArgb(237,21,20,42),Color.FromArgb(100,22,19,53),Color.Transparent },
                    Positions = new[] { 0f,.28f,.65f,1f }
                };
                g.FillRectangle(shade,240,96,628,264);
                using var veil = new LinearGradientBrush(new Rectangle(240,273,868,90),Color.Transparent,Color.FromArgb(142,8,9,28),90f);
                g.FillRectangle(veil,240,274,868,86);
            });
            Box(240,96,868,264,20,Color.Transparent,Color.FromArgb(50,211,197,255));
            IconAt("target",271,128,19,Lime);
            Label("VISEUR SÉLECTIONNÉ",300,124,233,27,13,Lime,true);
            Label(Sight.Names[prefs.Selected],269,149,334,67,48,White,true);
            Switch(272,225,prefs.Overlay,() => Overlay(true));
            Label(prefs.Overlay ? "Activé pour Fortnite" : "Activer dans Fortnite",329,223,303,27,15,White,true);
            Button("Personnaliser",272,279,183,48,() => Go(1),true,"arrow");
            const int cx=817,cy=225;
            var saved = g.Save();
            g.TranslateTransform(cx,cy);
            using (var marker = new Pen(Color.FromArgb(175,255,255,255),2)) {
                for (int i=0;i<4;i++) {
                    g.DrawLines(marker,new[]{ new Point(-65,-46),new Point(-65,-65),new Point(-46,-65) });
                    g.RotateTransform(90);
                }
            }
            g.Restore(saved);
            DrawSight(cx,cy,Math.Min(3.1f,43f/(Current.Size+Current.Gap+4)));
            Label((prefs.Selected+1).ToString("00")+" / 12",893,303,94,36,15,White,true,1,2);
            Mini("left",996,303,36,() => Cycle(-1));
            Mini("right",1040,303,36,() => Cycle(1));
            Label("Accès rapide",240,380,440,51,21,White,true);
            Quick(240,2,Lime,"Potato Graphics",driver!=null?"Biais LOD NVIDIA":"Textures du jeu",driver?.Bias ?? (config?.Value("sg.TextureQuality")=="0"?"Basses":"À vérifier"));
            Quick(535,3,Lilac,"Vibrance",TintName,prefs.Colors ? prefs.VibranceLevel+" %" : "Désactivé");
            Quick(830,4,Blue,"Réseau",session.Net.Link,AveragePing);
            Box(240,637,868,74,15,Panel,Line);
            IconAt("play",264,662,23,Lime);
            Label("Prêt à jouer ?",305,648,442,27,17,White,true);
            Label("Privilégie le mode fenêtré plein écran pour afficher le viseur.",305,676,550,20,14,Dim);
            Button(inGame ? "Jeu ouvert" : "Lancer Fortnite",903,652,185,44,Launch,false,"up");
        }
        void Quick(int x, int index, Color color,string name,string label,string value) {
            bool over = Hit(new RectangleF(x,440,278,175),() => Go(index));
            Box(x,440,278,175,16,over ? C(0x1F232C) : Panel,over ? color : Line);
            Box(x+20,460,44,44,12,Color.FromArgb(22,color));
            IconAt(Icons[index],x+30,470,24,color);
            IconAt("up",x+236,464,19,over ? color : Soft);
            Label(name,x+21,513,244,37,20,White,true);
            Rule(x+21,560,236);
            Label(label,x+21,570,155,29,14,Dim);
            Label(value,x+157,570,99,29,14,color,true,2);
        }
        void Pick(bool sight) {
            using var dlg = new ColorDialog { Color=C(sight?Current.RGB:prefs.Tint),FullOpen=true,AnyColor=true };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (sight) Current.RGB = dlg.Color.ToArgb() & 0xFFFFFF;
            else {
                prefs.Tint = dlg.Color.ToArgb() & 0xFFFFFF;
                prefs.Filter = -1;
            }
            Change();
        }
        void Studio() {
            Clip(240,97,466,218,16,() => {
                if (background == 0) Art(240,97,466,218);
                else Box(240,97,466,218,0,background == 1 ? C(0xF6F4FA) : C(0x23242D));
            });
            if (actualSize) {
                var pixelState = g.Save();
                g.ResetTransform();
                DrawSight((int)Math.Round(473*scale),(int)Math.Round(205*scale),1);
                g.Restore(pixelState);
            } else {
                DrawSight(473,205,Math.Min(3f,73f/(Current.Size+Current.Gap+8)));
            }
            Button(actualSize ? "Agrandir" : "Taille réelle",254,263,123,38,() => actualSize=!actualSize);
            Box(254,112,103,28,8,Color.FromArgb(190,15,16,32));
            Label(actualSize ? "ÉCHELLE 1:1" : "APERÇU",254,112,103,28,12,White,true,1);
            Button("Fond",604,263,88,38,() => background=(background+1)%3,false,"right");
            Label("Bibliothèque",240,325,344,47,19,White,true);
            Label("12 gratuits",544,325,162,47,14,Dim,false,2);
            for (int i=0;i<12;i++) {
                int index=i, x=240+i%4*119, y=379+i/4*83;
                bool active = prefs.Selected == i;
                bool over = Hit(new RectangleF(x,y,109,74),() => {
                    prefs.Selected = index;
                    Change();
                });
                Box(x,y,109,74,12,active ? C(0x253022) : over?Alt:Panel,active ? Lime : Line);
                var s = prefs.Sights[i];
                Reticle.Draw(g,i,s,x+54,y+26,Math.Min(1.36f,19f/(s.Size+s.Gap+3)));
                Label(Sight.Names[i],x,y+47,109,20,13,active ? Lime : Dim,true,1);
            }
            Box(728,97,380,523,16,Panel,Line);
            Label(Sight.Names[prefs.Selected],751,113,250,38,23,White,true);
            Switch(1040,121,prefs.Overlay,() => Overlay(true),276);
            Rule(752,163,332);
            Label("Couleur",752,174,160,23,14,Dim,true);
            Label("#"+Current.RGB.ToString("X6"),904,174,180,23,14,White,false,2,2);
            for (int i=0;i<Colors.Length;i++) {
                int color = Colors[i], x = 767+43*i;
                bool over = Hit(new RectangleF(x-17,202,34,36),() => {
                    Current.RGB=color;
                    Change();
                });
                if (color == Current.RGB) Dot(x,220,17,C(color));
                Dot(x,220,15,Panel);
                Dot(x,220,over ? 14 : 12,C(color));
            }
            Mini("plus",1051,203,34,() => Pick(true));
            int id = prefs.Selected;
            Slider(id==1 || id==2 ? "Rayon" : "Taille",752,256,332,1,24,Current.Size,v => { Current.Size=v; Change(); },Lime," px");
            Slider("Écart",752,313,332,0,18,Current.Gap,v => { Current.Gap=v; Change(); },Lime," px",id!=1 && id!=2 && id!=5);
            Slider("Épaisseur",752,370,332,1,8,Current.Weight,v => { Current.Weight=v; Change(); },Lime," px",id!=1);
            Slider("Opacité",752,427,332,10,100,Current.Alpha,v => { Current.Alpha=v; Change(); },Lime," %");
            if (id!=1) {
                Label("Point central",752,489,124,29,14,White,true);
                Switch(862,492,Current.Dot,() => { Current.Dot=!Current.Dot; Change(); },100);
            }
            Label("Contour",940,489,94,29,14,White,true);
            Switch(1040,492,Current.Edge,() => { Current.Edge=!Current.Edge; Change(); },90);
            Button("Réinitialiser ce viseur",752,550,332,45,() => {
                prefs.Sights[id]=Sight.Defaults()[id];
                Change();
            });
            Hint(639,prefs.Hotkeys ? "Ctrl + Alt + F8   •   Afficher ou masquer le viseur" : "Raccourcis désactivés",
                "En jeu, le viseur reste centré sur la fenêtre active de Fortnite. Les flèches ← → changent de modèle ici.");
        }
        void Comparison() {
            // Approximate luma-based saturation, for illustration only. No game image is captured.
            float saturation = prefs.VibranceLevel / 50f;
            float red = .2126f * (1-saturation);
            float green = .7152f * (1-saturation);
            float blue = .0722f * (1-saturation);
            var matrix = new ColorMatrix(new float[][] {
                new[] { red+saturation,red,red,0f,0f },
                new[] { green,green+saturation,green,0f,0f },
                new[] { blue,blue,blue+saturation,0f,0f },
                new[] { 0f,0f,0f,1f,0f },
                new[] { 0f,0f,0f,0f,1f }
            });
            const int left=240, top=97, width=500, height=281;
            Hit(new RectangleF(left,top,width,height),null,px=>{
                divider=Math.Min(.98f,Math.Max(.02f,(px-left)/width));
            });
            int split=left+(int)Math.Round(width*divider);
            Clip(left,top,width,height,16,() => {
                var region=new Rectangle(left,top,width,height);
                g.DrawImage(gameplay,region);
                var state=g.Save();
                using var transform=new ImageAttributes();
                transform.SetColorMatrix(matrix);
                g.SetClip(new Rectangle(split,top,left+width-split,height),CombineMode.Intersect);
                g.DrawImage(gameplay,region,0,0,gameplay.Width,gameplay.Height,GraphicsUnit.Pixel,transform);
                if (prefs.Opacity>0) Box(split,top,left+width-split,height,0,Color.FromArgb(prefs.Opacity*255/100,C(prefs.Tint)));
                g.Restore(state);
                Box(split-1,top,2,height,0,White);
                Dot(split,top+height/2,15,Ink);
                IconAt("left",split-14,top+height/2-7,14,White);
                IconAt("right",split,top+height/2-7,14,White);
            });
            if (divider>.22f) {
                Box(251,109,82,27,8,Color.FromArgb(193,7,8,19));
                Label("AVANT",251,109,82,27,12,White,true,1);
            }
            if (divider<.69f) {
                Box(594,109,134,27,8,Color.FromArgb(193,7,8,19));
                Label("APRÈS  •  SIMULÉ",594,109,134,27,12,White,true,1);
            }
            Label("Fais glisser le séparateur pour comparer",240,381,500,21,13,Dim,false,1);
        }
        void SaveColor() {
            prefs.CustomColor=prefs.Tint;
            prefs.CustomLevel=prefs.VibranceLevel;
            prefs.CustomOpacity=prefs.Opacity;
            Change();
            Toast("Ta palette favorite est mémorisée.");
        }
        void LoadColor() {
            prefs.Tint=prefs.CustomColor;
            prefs.VibranceLevel=prefs.CustomLevel;
            prefs.Opacity=prefs.CustomOpacity;
            prefs.Filter=-1;
            Change();
        }
        void ColorPage() {
            Comparison();
            Label("Ambiances",240,403,247,35,20,White,true);
            Label("Saturation "+colorDriver,487,403,250,35,14,Dim,true,2);
            for (int i=0;i<Tints.Length;i++) {
                int id=i, x=240+i%3*170, y=454+i/3*88;
                bool active=prefs.Filter==i;
                bool over=Hit(new RectangleF(x,y,160,78),() => {
                    prefs.Filter=id;
                    prefs.Tint=Tints[id];
                    prefs.VibranceLevel=Intensities[id];
                    prefs.Opacity=Powers[id];
                    Change();
                });
                var color=C(Swatches[i]);
                Box(x,y,160,78,12,over?Alt:Panel,active ? color : Line);
                Dot(x+24,y+39,11,color);
                Label(TintNames[i],x+47,y+12,108,25,15,active?color:White,true);
                Label(Intensities[i]+" %",x+47,y+40,108,24,14,Dim);
            }
            Box(760,97,348,523,16,Panel,Line);
            Label(TintName,782,113,230,35,22,White,true);
            Switch(1040,120,prefs.Colors,() => Overlay(false),237);
            Rule(782,163,302);
            Slider("Saturation "+colorDriver,784,181,300,0,100,prefs.VibranceLevel,v => {
                prefs.VibranceLevel=v;
                prefs.Filter=-1;
                Change();
            },Lilac," %",desktopLevel>=0);
            string level=desktopLevel<0 ? "Sortie non compatible" : "Écran principal : "+desktopLevel+" % sur le bureau";
            Label(level,784,231,305,25,14,desktopLevel<0 ? Red : Dim);
            Rule(782,269,302);
            Label("Teinte facultative",784,282,218,32,15,White,true);
            bool overTint=Hit(new RectangleF(784,324,300,46),() => Pick(false));
            Box(784,324,300,46,10,overTint?Alt:Ink,Line);
            Dot(807,347,11,C(prefs.Tint));
            Label("#" + prefs.Tint.ToString("X6"),830,324,188,46,15,White,true,0,2);
            IconAt("plus",1048,337,19,Dim);
            Slider("Intensité de la teinte",784,386,300,0,35,prefs.Opacity,v => {
                prefs.Opacity=v;
                prefs.Filter=-1;
                Change();
            },Blue," %");
            Rule(782,457,302);
            Label("Ma palette",784,468,294,32,15,White,true);
            Button("Mémoriser",784,509,145,39,SaveColor);
            Button("Charger",940,509,144,39,LoadColor);
            Label(prefs.Colors ? "Active au premier plan dans Fortnite" : "Active le bouton pour jouer en couleurs.",784,566,309,29,14,prefs.Colors?Lime:Dim);
            if (File.Exists(Vibrance.PendingFile)) {
                Hint(639,"Vibrance à restaurer", "Le pilote sera remis à sa valeur initiale si elle n’a pas été modifiée entre-temps.",() => {
                    Vibrance.RestorePending();
                    session.Dvc.Error=null;
                    ReadGpu();
                    Toast("Vérification de la vibrance terminée.");
                },"Restaurer");
            } else if (session.Dvc.Error!=null || dvcError!=null) {
                Hint(639,"Vibrance indisponible • teinte toujours utilisable",session.Dvc.Error ?? dvcError);
            } else {
                Hint(639,prefs.Hotkeys ? "Ctrl + Alt + F9   •   Basculer entre les couleurs du jeu et du bureau" : "Vibrance temporaire",
                    "Le pilote agit sur tout l’écran du jeu. La vibrance du bureau revient quand Fortnite perd le focus.");
            }
        }
    }
}
