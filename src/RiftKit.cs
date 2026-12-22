using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("RiftKit")]
[assembly: AssemblyDescription("Studio de viseurs et profils vidéo pour Fortnite sur Windows")]
[assembly: AssemblyProduct("RiftKit")]
[assembly: AssemblyVersion("4.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace RiftKit {
    partial class Dashboard {
        public void DrawPreview(int tab, Stream output) {
            videoTab = tab==7;
            diagnosticTab = tab==8;
            page = tab>=7 ? 2 : tab;
            if (tab==9) driver = null;
            motion.Instant = true;
            if (page==2) lastGame=LastSession.Read();
            using var view = new Bitmap(W,H);
            using (var graphics = Graphics.FromImage(view)) PaintView(graphics);
            view.Save(output,ImageFormat.Png);
        }
        internal void Verify() {
            var before = File.Exists(Video.Location) ? File.ReadAllBytes(Video.Location) : null;
            for (int i=0; i<9; i++) {
                using var stream = new MemoryStream();
                DrawPreview(i,stream);
                if (spots.Count < 11 || stream.Length<10000) throw new InvalidDataException("Écran " + i);
            }
            string stub="[/Script/FortniteGame.FortGameUserSettings]\r\nbUseVSync=True\r\nFrameRateLimit=144.000000\r\n[ScalabilityGroups]\r\nsg.ViewDistanceQuality=3\r\nsg.ResolutionQuality = 93   ; note\r\nsg.TextureQuality=3\r\n[D3DRHIPreference]\r\nPreferredFeatureLevel=sm6\r\n[Autres]\r\nbUseVSync=True\r\nTitre=été\r\n";
            foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode }) {
                var source=encoding.GetPreamble().Concat(encoding.GetBytes(stub)).ToArray();
                VerifyPlan(source);
            }
            if (before!=null) {
                VerifyPlan(before);
                if (!before.SequenceEqual(File.ReadAllBytes(Video.Location))) throw new Exception("Configuration modifiée extérieurement");
            }
            if (!prefs.Valid() || Storage.Encode(prefs).Length<1000) throw new Exception("Options");
            var defaults=new DriverState { Value=new uint[TextureProfile.Keys.Length],Custom=new bool[TextureProfile.Keys.Length] };
            for (int lod=0;lod<=64;lod++) {
                foreach (bool smooth in new[] { false,true }) {
                    foreach (bool compat in new[] { false,true }) {
                        var planned=TextureProfile.Plan(lod,smooth,compat,defaults);
                        if (planned.Value[0]!=(uint)lod || !planned.Valid || !planned.Matches(planned.Copy()))
                            throw new Exception("LOD");
                        if (smooth && planned.Value.Skip(1).Take(4).Any(x=>x!=0)) throw new Exception("Filtrage prudent");
                        if ((planned.Value[5]==8)!=(lod>0 && compat)) throw new Exception("Compatibilité");
                        if (lod>0 && (planned.Value[7]!=0 || !planned.Custom[7])) throw new Exception("LOD automatique");
                        if (Storage.Encode(planned).Length<100) throw new Exception("Sauvegarde NVIDIA");
                    }
                }
            }
            var levels=new Vibrance.Levels { Min=0,Max=200,Default=100,Step=1,Amd=true };
            for (int percent=0;percent<=100;percent++) {
                levels.Current=levels.Native(percent);
                if (levels.Percent!=percent) throw new Exception("Conversion de la saturation AMD");
            }
            var record=new LastSession();
            record.Parse("LogConfig: Applying CVar settings from Section [TextureQuality@3]");
            record.Parse("LogConfig: Applying CVar settings from Section [TextureQuality@0]");
            record.Parse("LogRHI: Using Default RHI: D3D12");
            if (record.Quality!="0" || record.Api!="DX12") throw new Exception("Diagnostic");
            var testVideo=new Video(Encoding.UTF8.GetBytes(stub));
            var testPlan=testVideo.Plan(new Potato { Performance=true }.Values());
            var testResult=new Video(testVideo.Render(testPlan));
            if (testResult.Value("PreferredFeatureLevel")!="es31" || testResult.Value("sg.TextureQuality")!="0")
                throw new Exception("Profil natif");
            var groundStub="[/Script/FortniteGame.FortGameUserSettings]\r\nbUseNanite=False\r\n[ScalabilityGroups]\r\nsg.TextureQuality=3\r\n[D3DRHIPreference]\r\nPreferredFeatureLevel=es31\r\n";
            var groundVideo=new Video(Encoding.UTF8.GetBytes(groundStub));
            var groundResult=new Video(groundVideo.Render(groundVideo.Plan(new Potato { Level=2, StableGround=true }.Values())));
            if (groundResult.Value("PreferredFeatureLevel")!="sm6" || groundResult.Value("bUseNanite")!="True" || groundResult.Value("sg.TextureQuality")!="0")
                throw new Exception("Sol stable");
            var previous=driver;
            driver=null;
            using (var memory=new MemoryStream()) DrawPreview(2,memory);
            driver=previous;
            using var layer = new Layer();
            for (int i=0; i<12; i++) {
                prefs.Selected=i;
                layer.PlaceSight(new Rectangle(0,0,1440,1080),i,Current,false);
                if (layer.Bounds != new Rectangle(640,460,160,160) || layer.Visible)
                    throw new Exception("Centrage incorrect");
                using var bitmap=new Bitmap(160,160,PixelFormat.Format32bppPArgb);
                using (var surface=Graphics.FromImage(bitmap)) Reticle.Draw(surface,i,Current,80,80,1);
                if (Enumerable.Range(0,160).Sum(y=>Enumerable.Range(0,160).Count(x=>bitmap.GetPixel(x,y).A>0))<5) throw new Exception("Viseur vide");
            }
        }
        void VerifyPlan(byte[] raw) {
            var original=new Video(raw);
            for (int i=0; i<3; i++) {
                var p=new Potato { Level=i, Windowed=true, Rate=240, Performance=true };
                if (p.Values().Keys.Any(k => k.IndexOf("Resolution",StringComparison.OrdinalIgnoreCase)>=0))
                    throw new Exception("La définition doit rester intacte");
                var changed=original.Plan(p.Values());
                var next=new Video(original.Render(changed));
                if (next.Plan(p.Values()).Length!=0) throw new Exception("Profil non appliqué");
                var undo=new Backup { Changes=changed };
                if (!next.Render(next.Undo(undo)).SequenceEqual(raw)) throw new Exception("Restauration non exacte");
            }
        }
    }
    static class Start {
        [DllImport("user32")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
        [DllImport("user32")] static extern bool SetProcessDPIAware();
        [STAThread]
        static int Main(string[] args) {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool check = args.Length>0 && (args[0]=="--preview" || args[0]=="--verify" || args[0]=="--nvidia" || args[0]=="--sol-stable");
            try {
                if (check) {
                    if (args[0]=="--sol-stable") {
                        using var console=new StreamWriter(Console.OpenStandardOutput());
                        if (GameWindow.Running()) {
                            console.WriteLine("Fortnite est ouvert : rien n'a été modifié.");
                            return 2;
                        }
                        var settings=Video.Read();
                        var plan=settings.Plan(new Potato { Level=2, StableGround=true }.Values());
                        foreach (var change in plan) console.WriteLine(change.Key+" : "+change.Before+" -> "+change.After);
                        if (plan.Length>0) settings.Commit(plan,"Sol stable  •  DX12 + Nanite");
                        console.WriteLine(plan.Length+" réglage(s) du jeu appliqué(s).");
                        try {
                            var prefs=Options.Load();
                            DriverState current;
                            using (var gpu=new TextureProfile()) current=gpu.Read();
                            int amount=current.Custom[0] && current.Value[0]>0 && current.Value[0]<=64 ? (int)current.Value[0] : prefs.LOD;
                            var initial=File.Exists(TextureProfile.BackupFile) ? TextureProfile.LoadBackup(current) : current;
                            var target=TextureProfile.Plan(amount,prefs.Smooth,true,initial);
                            if (current.Matches(target)) console.WriteLine("Profil NVIDIA déjà correct.");
                            else {
                                console.WriteLine(TextureProfile.Details(current,target));
                                TextureProfile.Apply(current,target,false);
                                console.WriteLine("Profil NVIDIA corrigé et relu.");
                            }
                        } catch (Exception ex) { console.WriteLine("Pilote NVIDIA non modifié : "+ex.Message); }
                        return 0;
                    }
                    if (args[0]=="--nvidia") {
                        using var output=new StreamWriter(Console.OpenStandardOutput());
                        foreach (var screen in Screen.AllScreens) {
                            try {
                                var d=Vibrance.Read(screen.DeviceName);
                                output.WriteLine($"{(d.Amd?"AMD ADL":"DVC Ex")} : {d.Current} / plage {d.Min}..{d.Max}, défaut {d.Default}, {d.Percent} %");
                            } catch (Exception ex) { output.WriteLine(ex.Message); }
                        }
                        using var profile=new TextureProfile();
                        var state=profile.Read();
                        for (int i=0;i<state.Value.Length;i++) output.WriteLine($"{TextureProfile.Labels[i]} : {state.Value[i]} / local = {state.Custom[i]}");
                        return 0;
                    }
                    using var app=new Dashboard(true);
                    if (args[0]=="--verify") app.Verify();
                    else {
                        using var output=Console.OpenStandardOutput();
                        using var encoded=new MemoryStream();
                        app.DrawPreview(int.Parse(args[1]),encoded);
                        encoded.WriteTo(output);
                    }
                    return 0;
                }
                using var single=new Mutex(true,@"Local\RiftKit-Fortnite-4",out var first);
                if (!first) {
                    MessageBox.Show("RiftKit est déjà ouvert. Regarde dans la zone de notification près de l’horloge.","RiftKit");
                    return 0;
                }
                using var dashboard=new Dashboard();
                Application.Run(dashboard);
                return 0;
            } catch (Exception ex) {
                if (check) {
                    using var diagnostic=new StreamWriter(Console.OpenStandardError());
                    diagnostic.WriteLine(ex);
                } else MessageBox.Show(ex.Message,"RiftKit • Erreur",MessageBoxButtons.OK,MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
