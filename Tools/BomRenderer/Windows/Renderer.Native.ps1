function Test-WindowsRendererNative([string]$PluginPath) {
    if (-not ('BomWindowsNativeProbe' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class BomWindowsNativeProbe {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    public static extern IntPtr LoadLibraryEx(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,SetLastError=true)]
    public static extern IntPtr GetProcAddress(IntPtr module,string name);
    [DllImport("kernel32.dll")] public static extern bool FreeLibrary(IntPtr module);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint Getter();
    public static uint Read(IntPtr module,string name) {
        IntPtr address=GetProcAddress(module,name);
        if(address==IntPtr.Zero) throw new InvalidOperationException("Missing native export: "+name);
        return ((Getter)Marshal.GetDelegateForFunctionPointer(address,typeof(Getter)))();
    }
}
'@
    }
    $module = [BomWindowsNativeProbe]::LoadLibraryEx($PluginPath,[IntPtr]::Zero,0x1100)
    if ($module -eq [IntPtr]::Zero) {
        $code = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
        throw "Cannot load Windows native FFI (Win32 $code). Check x64 VC++ runtime/dependencies; Unity not started."
    }
    try {
        foreach ($name in @('livekit_bom_encoder_policy_v1','livekit_bom_simulcast_480_contract_v1',
            'livekit_bom_software_simulcast_v1','livekit_bom_pipeline_metrics_v1')) {
            if ([BomWindowsNativeProbe]::Read($module,$name) -ne 1) { throw "Unsupported Windows native ABI: $name" }
        }
    } finally { $null = [BomWindowsNativeProbe]::FreeLibrary($module) }
}
