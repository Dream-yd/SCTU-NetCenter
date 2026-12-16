#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$machine = Get-CimInstance -ClassName Win32_ComputerSystem -Property Manufacturer,Model
$guest = ($machine.Manufacturer -like 'VMware*' -and $machine.Model -like 'VMware*') -or
         ($machine.Manufacturer -eq 'Microsoft Corporation' -and $machine.Model -eq 'Virtual Machine') -or
         ($machine.Model -eq 'VirtualBox')
if (-not $guest) { throw 'NetCenter checks require an isolated Windows VM. No application was launched.' }
if (-not [Environment]::UserInteractive -or [Diagnostics.Process]::GetCurrentProcess().SessionId -eq 0) {
    throw 'Run the checks from the signed-in guest desktop, outside Session 0.'
}

# Inspect the input desktop without activating a window or switching desktops.
if (-not ('NetCenterInputDesktop' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class NetCenterInputDesktop {
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, int length, out int needed);
    public static bool IsUnlocked() {
        var desktop = OpenInputDesktop(0, false, 1); // DESKTOP_READOBJECTS
        if (desktop == IntPtr.Zero) return false;
        try {
            var name = new StringBuilder(256);
            int needed;
            return GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out needed)
                && String.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
        } finally { CloseDesktop(desktop); }
    }
}
'@
}
if (-not [NetCenterInputDesktop]::IsUnlocked()) {
    throw 'The guest desktop is locked or unavailable. No application was launched.'
}
