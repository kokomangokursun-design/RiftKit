using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Drawing;
using System.Globalization;
using System.Text;

namespace RiftKit {
    // The driver DLL is loaded from Windows System32 only. No game DLL or game handle is used.
    static class Nvidia {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("nvapi64.dll", EntryPoint="nvapi_QueryInterface", CallingConvention=CallingConvention.Cdecl)]
        static extern IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
        static bool initialized;
        public static T Function<T>(uint id) where T : Delegate {
            var address = Query(id);
            if (address == IntPtr.Zero) throw new NotSupportedException("Fonction NVIDIA indisponible.");
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }
        public static void Ready() {
            if (initialized) return;
            Check(Function<Init>(0x0150E828)(), "Initialisation du pilote");
            initialized = true;
        }
        public static void Check(int code, string op) {
            if (code == 0) return;
            string suffix = code == -175 ? " — accès refusé par le pilote" : "";
            throw new InvalidOperationException(op + " : NVIDIA " + code + suffix);
        }
    }
    public class DriverState {
        public uint[] Value;
        public bool[] Custom;
        internal bool Valid => Value != null && Custom != null && Value.Length==TextureProfile.Keys.Length && Custom.Length==Value.Length;
        internal bool Matches(DriverState other) {
            if (other == null || !other.Valid || !Valid) return false;
            for (int i=0;i<Value.Length;i++) {
                if (Custom[i]!=other.Custom[i] || (Custom[i] && Value[i]!=other.Value[i])) return false;
            }
            return true;
        }
        internal DriverState Copy() => new DriverState { Value=Value.ToArray(), Custom=Custom.ToArray() };
        internal string Bias => TextureProfile.Format(unchecked((int)Value[0]));
    }

    // The set of settings is fixed; a restore document can never supply its own profile or setting ID.
    sealed class TextureProfile : IDisposable {
        public static readonly uint[] Keys = { 0x00738E8F,0x00CE2691,0x00E73211,0x0084CD70,0x002ECAF2,0x10D48A85,0x0019BB68,0x00638E8F };
        public static readonly string[] Labels = { "Biais LOD DirectX", "Qualité de filtrage", "Optimisation des échantillons", "Optimisation anisotrope", "Optimisation trilinéaire", "Anticrénelage de transparence", "LOD négatif", "LOD automatique (SGSSAA)" };
        public static readonly string[] Modes = { "Minimal", "Modéré", "FPS Max" };
        public static string BackupFile => Path.Combine(Options.Folder,"Fortnite-NVIDIA.xml");
        public static string Format(int eighths) => (eighths / 8.0).ToString("+0.###;-0.###;0",CultureInfo.GetCultureInfo("fr-FR"));
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Begin(out IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SessionFn(IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)]
        delegate int FindProfile(IntPtr handle, [MarshalAs(UnmanagedType.LPWStr)] string name, out IntPtr profile);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)]
        delegate int FindApp(IntPtr handle, [MarshalAs(UnmanagedType.LPWStr)] string exe, out IntPtr profile, [In,Out] byte[] app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr handle, IntPtr profile, uint key, [In,Out] byte[] data, ref uint extra);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Set(IntPtr handle, IntPtr profile, [In,Out] byte[] data, uint reserved1, uint reserved2);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Remove(IntPtr handle, IntPtr profile, uint key);
        IntPtr handle, profile;
        public TextureProfile() {
            Nvidia.Ready();
            Nvidia.Check(Nvidia.Function<Begin>(0x0694D52E)(out handle),"Session NVIDIA");
            try {
                Nvidia.Check(Nvidia.Function<SessionFn>(0x375DBD6B)(handle),"Lecture des profils");
                Nvidia.Check(Nvidia.Function<FindProfile>(0x7E4A9A0B)(handle,"Fortnite",out profile),"Profil Fortnite");
                var application=BufferV1(12296);
                Nvidia.Check(Nvidia.Function<FindApp>(0xEEE566B2)(handle,"fortniteclient-win64-shipping.exe",out var game,application),"Exécutable Fortnite");
                if (game!=profile || game==IntPtr.Zero) throw new InvalidDataException("Association de profil ambiguë. Aucune écriture.");
            } catch {
                Dispose();
                throw;
            }
        }
        // NVDRS_SETTING_V1: pack 4, 2048 UTF-16 code units, two unions of 4,100 bytes each.
        static byte[] BufferV1(int size) {
            var raw=new byte[size];
            BitConverter.GetBytes(size | (1<<16)).CopyTo(raw,0);
            return raw;
        }
        public DriverState Read() {
            var data = new DriverState { Value = new uint[Keys.Length], Custom = new bool[Keys.Length] };
            var get = Nvidia.Function<Get>(0x73BF8338);
            for (int i=0;i<Keys.Length;i++) {
                byte[] buffer=BufferV1(12320);
                uint reserved=0;
                int status=get(handle,profile,Keys[i],buffer,ref reserved);
                if (status == -160) continue; // setting not present: inherited driver defaults
                Nvidia.Check(status,Labels[i]);
                if (BitConverter.ToUInt32(buffer,4100)!=Keys[i] || BitConverter.ToUInt32(buffer,4104)!=0)
                    throw new InvalidDataException("Entrée inattendue : "+Labels[i]);
                data.Value[i]=BitConverter.ToUInt32(buffer,8220);
                data.Custom[i]=BitConverter.ToUInt32(buffer,4108)==0 && BitConverter.ToUInt32(buffer,4112)==0;
            }
            return data;
        }
        public static DriverState Plan(int amount,bool smooth,bool compat,DriverState baseline) {
            if (amount<0 || amount>64 || !baseline.Valid) throw new ArgumentOutOfRangeException();
            var plan=baseline.Copy();
            plan.Custom[0]=true;
            plan.Value[0]=(uint)amount;
            for (int i=1;i<=4;i++) {
                plan.Custom[i]=true;
                plan.Value[i]=smooth ? 0u : i==1 ? 20u : 1u;
            }
            if (compat && amount>0) {
                // AA_MODE_REPLAY_MODE_ALL and unclamped texture LOD, for this profile only.
                plan.Value[5]=8;
                plan.Value[6]=0;
                plan.Custom[5]=true;
                plan.Custom[6]=true;
            }
            if (amount>0) {
                // Driver Controlled LOD Bias désactivé : sinon le pilote remplace le biais manuel quand Replay All est actif.
                plan.Value[7]=0;
                plan.Custom[7]=true;
            }
            return plan;
        }
        public static string Details(DriverState current,DriverState next) {
            string Show(DriverState a,int i) {
                if (!a.Custom[i]) return "hérité";
                uint v=a.Value[i];
                if (i==0) return a.Bias;
                if (i==5) return v==8 ? "Replay All" : v==0 ? "désactivé" : "0x"+v.ToString("X8");
                if (i==6) return v==0 ? "autorisé" : "limité";
                if (i==7) return v==0 ? "désactivé" : "activé";
                if (i==1) return v==20 ? "hautes performances" : v==10 ? "performances" : v==0 ? "qualité" : "haute qualité";
                return v==0 ? "non" : "oui";
            }
            return string.Join("\n",Enumerable.Range(0,Keys.Length).Select(i=> Labels[i] + " : " + Show(current,i) + " → " + Show(next,i)));
        }
        static bool Allowed(DriverState state) {
            if (state==null || !state.Valid) return false;
            int lod=unchecked((int)state.Value[0]);
            return (!state.Custom[0] || (lod>=-128 && lod<=128)) &&
                (!state.Custom[1] || new uint[] { 0xfffffff6,0,10,20 }.Contains(state.Value[1])) &&
                Enumerable.Range(2,3).All(i => !state.Custom[i] || state.Value[i]<=1) &&
                (!state.Custom[5] || state.Value[5]<=0x7f) && (!state.Custom[6] || state.Value[6]<=1) && (!state.Custom[7] || state.Value[7]<=1);
        }
        // Les sauvegardes plus anciennes ont moins de réglages : ceux que RiftKit n’avait jamais touchés reprennent l’état actuel.
        public static DriverState LoadBackup(DriverState current=null,bool persist=false) {
            var data=Storage.Parse<DriverState>(BackupFile);
            bool upgraded=false;
            if (data?.Value!=null && data.Custom!=null && data.Value.Length==data.Custom.Length && data.Value.Length<Keys.Length && current!=null && current.Valid) {
                var full=current.Copy();
                for (int i=0;i<data.Value.Length;i++) {
                    full.Value[i]=data.Value[i];
                    full.Custom[i]=data.Custom[i];
                }
                data=full;
                upgraded=true;
            }
            if (!Allowed(data)) throw new InvalidDataException("Sauvegarde NVIDIA non reconnue.");
            if (upgraded && persist) Storage.Commit(BackupFile,Storage.Encode(data));
            return data;
        }
        // La V3 a sauvegardé le pilote après les changements de la V2 : on reprend les valeurs d’origine de la V2.
        public static void MigrateOrigin() {
            var older=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Donnees-V2","Fortnite-NVIDIA.xml");
            var marker=Path.Combine(Options.Folder,"Origine-V2.ok");
            if (!File.Exists(older) || !File.Exists(BackupFile) || File.Exists(marker)) return;
            var first=Storage.Parse<DriverState>(older);
            var saved=Storage.Parse<DriverState>(BackupFile);
            if (first?.Value==null || first.Custom==null || first.Value.Length!=5 || first.Custom.Length!=5) return;
            if (saved?.Value==null || saved.Custom==null || saved.Value.Length<5 || saved.Custom.Length!=saved.Value.Length) return;
            for (int i=0;i<5;i++) {
                saved.Value[i]=first.Value[i];
                saved.Custom[i]=first.Custom[i];
            }
            Storage.Commit(BackupFile,Storage.Encode(saved));
            File.WriteAllText(marker,DateTime.Now.ToString("s"));
        }
        public static void Apply(DriverState seen,DriverState target,bool restore) {
            if (GameWindow.Running()) throw new IOException("Ferme Fortnite et réessaie.");
            if (!Allowed(target) || !Allowed(seen)) throw new InvalidOperationException("Paramètre personnalisé hors plage. Aucune modification.");
            using (var drv = new TextureProfile()) {
                var latest=drv.Read();
                if (!latest.Matches(seen) || !latest.Value.SequenceEqual(seen.Value)) throw new IOException("Le profil a changé. Vérifie de nouveau les valeurs.");
                if (!restore && !File.Exists(BackupFile)) {
                    Directory.CreateDirectory(Options.Folder);
                    Storage.Commit(BackupFile,Storage.Encode(latest));
                    MigrateOrigin();
                }
                var original=LoadBackup(latest,!restore);
                if (restore && !original.Matches(target)) throw new IOException("La sauvegarde a changé.");
                for (int i=0;i<Keys.Length;i++) {
                    if (!target.Custom[i]) {
                        if (latest.Custom[i]) Nvidia.Check(Nvidia.Function<Remove>(0xE4A26362)(drv.handle,drv.profile,Keys[i]),Labels[i]);
                        continue;
                    }
                    if (latest.Custom[i] && target.Value[i]==latest.Value[i]) continue;
                    var data=BufferV1(12320);
                    BitConverter.GetBytes(Keys[i]).CopyTo(data,4100);
                    BitConverter.GetBytes(target.Value[i]).CopyTo(data,8220);
                    Nvidia.Check(Nvidia.Function<Set>(0x577DD202)(drv.handle,drv.profile,data,0,0),Labels[i]);
                }
                if (GameWindow.Running()) throw new IOException("Fortnite vient de démarrer. Écriture annulée.");
                Nvidia.Check(Nvidia.Function<SessionFn>(0xFCBC7E14)(drv.handle),"Enregistrement du profil Fortnite");
            }
            using var verify=new TextureProfile();
            var saved=verify.Read();
            if (!saved.Matches(target)) throw new IOException("Le pilote n’a pas confirmé toutes les valeurs. La sauvegarde reste disponible.");
            if (restore) File.Delete(BackupFile);
        }
        public void Dispose() {
            if (handle==IntPtr.Zero) return;
            Nvidia.Function<SessionFn>(0xDAD9CFF8)(handle);
            handle=IntPtr.Zero;
        }
    }

    public class DisplayRecord {
        public string Device;
        public int Original, Applied;
        public bool AMD;
    }
    // DVC Ex is optional and driver-dependent. Only the monitor containing Fortnite is targeted.
    sealed class Vibrance : IDisposable {
        [StructLayout(LayoutKind.Sequential)]
        struct DvcData {
            public int Version,Current,Min,Max,Default;
        }
        public struct Levels {
            public int Current,Min,Max,Default,Step;
            public bool Amd;
            public int Percent {
                get {
                    if (Current==Default) return 50;
                    int span=Current>Default ? Max-Default : Default-Min;
                    return 50+(int)Math.Round((Current-Default)*50.0/span);
                }
            }
            public int Native(int percent) {
                if (percent==50) return Default;
                int span=percent>50 ? Max-Default : Default-Min;
                double units=(percent-50)*span/(50.0*Math.Max(Step,1));
                int result=Default+(int)Math.Round(units)*Math.Max(Step,1);
                return Math.Max(Min,Math.Min(Max,result));
            }
            public bool Valid(int number) => number>=Min && number<=Max;
        }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Ansi)]
        delegate int GetDisplay([MarshalAs(UnmanagedType.LPStr)] string device, out IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Dvc(IntPtr handle,uint output,ref DvcData info);
        public static string PendingFile => Path.Combine(Options.Folder,"Retour-vibrance.xml");
        public string Error;
        DisplayRecord active;
        static IntPtr Handle(string name) {
            Nvidia.Ready();
            if (!Screen.AllScreens.Any(s=>s.DeviceName==name)) throw new IOException("Écran déconnecté.");
            Nvidia.Check(Nvidia.Function<GetDisplay>(0x35C29134)(name,out var handle),"Écran NVIDIA");
            if (handle==IntPtr.Zero) throw new IOException("Sortie NVIDIA absente.");
            return handle;
        }
        public static Levels Read(string name) {
            try {
                IntPtr screen=Handle(name);
                var nv=new DvcData { Version=0x10014 };
                Nvidia.Check(Nvidia.Function<Dvc>(0x0E45002D)(screen,0,ref nv),"Lecture de la vibrance");
                var range=new Levels { Current=nv.Current, Min=nv.Min, Max=nv.Max, Default=nv.Default, Step=1 };
                if (range.Max<=range.Min || !range.Valid(range.Current) || !range.Valid(range.Default) || range.Min < -10000 || range.Max>10000)
                    throw new IOException("Plage de vibrance indisponible.");
                Nvidia.Function<Dvc>(0x4A82C2B1);
                return range;
            } catch (Exception ex) {
                try {
                    using var amd=new Radeon(name);
                    return amd.Read();
                } catch (DllNotFoundException) {
                    throw new IOException(ex is DllNotFoundException ? "Pilote AMD ou NVIDIA requis pour ajuster la saturation." : ex.Message);
                }
            }
        }
        static void Set(string device,int level,bool amd) {
            var values=Read(device);
            if (values.Amd!=amd || !values.Valid(level)) throw new IOException("Écran différent ou saturation hors plage.");
            if (amd) {
                using var driver=new Radeon(device);
                driver.Set(level);
            } else {
                var wanted=new DvcData { Version=0x10014,Current=level };
                Nvidia.Check(Nvidia.Function<Dvc>(0x4A82C2B1)(Handle(device),0,ref wanted),"Vibrance numérique");
            }
            if (Read(device).Current!=level) throw new IOException("Vibrance non confirmée par le pilote.");
        }
        public static void RestorePending() {
            if (!File.Exists(PendingFile)) return;
            var last=Storage.Parse<DisplayRecord>(PendingFile);
            var range=Read(last.Device);
            if (range.Current==last.Applied && range.Valid(last.Original)) Set(last.Device,last.Original,last.AMD);
            File.Delete(PendingFile);
        }
        void Release() {
            if (active==null) return;
            if (Read(active.Device).Current==active.Applied) Set(active.Device,active.Original,active.AMD);
            active=null;
            if (File.Exists(PendingFile)) File.Delete(PendingFile);
        }
        public void Sync(Rectangle bounds,bool enabled,int percent) {
            try {
                string name=enabled && !bounds.IsEmpty ? Screen.FromRectangle(bounds).DeviceName : null;
                if (active!=null && name!=active.Device) Release();
                if (name==null) return;
                var range=Read(name);
                int value=range.Native(percent);
                if (active!=null && active.Applied==value) return;
                if (active!=null) Release();
                if (File.Exists(PendingFile)) throw new IOException("Restaure d’abord la vibrance du bureau.");
                range=Read(name);
                Error=null;
                if (range.Current==value) return;
                var record=new DisplayRecord { Device=name,Original=range.Current,Applied=value,AMD=range.Amd };
                Directory.CreateDirectory(Options.Folder);
                Storage.Commit(PendingFile,Storage.Encode(record));
                active=record;
                Set(name,value,range.Amd);
            } catch (Exception ex) {
                Error=ex.Message;
                try { Release(); } catch { }
            }
        }
        public void Dispose() {
            try { Release(); } catch (Exception ex) { Error=ex.Message; }
        }
    }
}
