using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RiftKit {
    // ADL2, x64 ABI from the AMD Display Library, using the logical display mapped to the requested screen.
    sealed class Radeon : IDisposable {
        const string Dll="atiadlxx.dll";
        const int Saturation=4;
        const int AdapterSize=1572;
        const int DisplaySize=552;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Allocate(int count);
        static readonly Allocate allocator=AllocateBlock;
        static IntPtr AllocateBlock(int count) {
            if (count<=0 || count>64*1024*1024) return IntPtr.Zero;
            try { return Marshal.AllocHGlobal(count); }
            catch (OutOfMemoryException) { return IntPtr.Zero; }
        }
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Main_Control_Create(Allocate allocate,int connected,out IntPtr context);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Main_Control_Destroy(IntPtr context);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context,out int count);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context,IntPtr info,int bytes);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Display_DisplayInfo_Get(IntPtr context,int adapter,out int count,out IntPtr data,int detect);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Display_Color_Get(IntPtr context,int adapter,int output,int type,
            out int current,out int normal,out int min,out int max,out int step);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
        static extern int ADL2_Display_Color_Set(IntPtr context,int adapter,int output,int type,int value);
        IntPtr context;
        int adapter=-1, output=-1;
        static void Check(int result) {
            if (result<0) throw new IOException("AMD ADL : saturation indisponible ("+result+").");
        }
        public Radeon(string device) {
            Check(ADL2_Main_Control_Create(allocator,1,out context));
            if (context==IntPtr.Zero) throw new IOException("Contexte AMD indisponible.");
            try {
                Check(ADL2_Adapter_NumberOfAdapters_Get(context,out int count));
                if (count<1 || count>128) throw new IOException("Pas de carte Radeon active.");
                IntPtr list=Marshal.AllocHGlobal(AdapterSize*count);
                try {
                    for (int i=0;i<count;i++) Marshal.WriteInt32(list,i*AdapterSize,AdapterSize);
                    Check(ADL2_Adapter_AdapterInfo_Get(context,list,AdapterSize*count));
                    for (int i=0;i<count;i++) {
                        IntPtr a=IntPtr.Add(list,i*AdapterSize);
                        string name=Marshal.PtrToStringAnsi(IntPtr.Add(a,536),256).Split('\0')[0];
                        if (!device.Equals(name,StringComparison.OrdinalIgnoreCase) || Marshal.ReadInt32(a,792)==0) continue;
                        FindDisplay(Marshal.ReadInt32(a,4));
                    }
                } finally { Marshal.FreeHGlobal(list); }
                if (adapter<0 || output<0) throw new IOException("Aucun écran AMD actif pour cette sortie.");
            } catch {
                Dispose();
                throw;
            }
        }
        void FindDisplay(int index) {
            IntPtr list=IntPtr.Zero;
            try {
                Check(ADL2_Display_DisplayInfo_Get(context,index,out int count,out list,0));
                if (list==IntPtr.Zero || count<1 || count>256) return;
                for (int i=0;i<count;i++) {
                    IntPtr d=IntPtr.Add(list,i*DisplaySize);
                    if ((Marshal.ReadInt32(d,548)&3)!=3 || Marshal.ReadInt32(d,8)!=index) continue;
                    if (adapter>=0) throw new IOException("Écran AMD ambigu : désactive la duplication.");
                    adapter=index;
                    output=Marshal.ReadInt32(d,0);
                }
            } finally {
                if (list!=IntPtr.Zero) Marshal.FreeHGlobal(list);
            }
        }
        public Vibrance.Levels Read() {
            Check(ADL2_Display_Color_Get(context,adapter,output,Saturation,out int current,
                out int normal,out int min,out int max,out int step));
            if (min>=normal || normal>=max || current<min || current>max || min< -1000000 || max>1000000)
                throw new IOException("Saturation AMD non réglable.");
            return new Vibrance.Levels { Current=current,Min=min,Max=max,Default=normal,Step=Math.Max(1,step),Amd=true };
        }
        public void Set(int value) {
            if (!Read().Valid(value)) throw new IOException("Niveau AMD impossible.");
            Check(ADL2_Display_Color_Set(context,adapter,output,Saturation,value));
        }
        public void Dispose() {
            if (context!=IntPtr.Zero) ADL2_Main_Control_Destroy(context);
            context=IntPtr.Zero;
        }
    }
}
