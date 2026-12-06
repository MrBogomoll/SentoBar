using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace SentoBar;

internal static partial class Native
{
    internal sealed record DisplayChoice(Forms.Screen Screen,string Identity);

    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct MonitorDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string InterfaceName;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string RegistryKey;
    }

    private delegate bool DisplayEnumerator(IntPtr monitor,IntPtr dc,ref Rect bounds,IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,DisplayEnumerator callback,IntPtr state);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern bool EnumDisplayDevices(string adapter,uint index,ref MonitorDevice device,uint flags);
    private static DisplayChoice[]? activeDisplays;

    internal static DisplayChoice[] Displays=>activeDisplays??=ReadDisplays();

    internal static void RefreshDisplays()=>activeDisplays=ReadDisplays();

    internal static DisplayChoice? SelectedDisplay(Settings settings)
        =>Displays.FirstOrDefault(display=>MonitorFollowPolicy.MatchesSelection(settings.Monitor,settings.MonitorIdentity,display.Screen.DeviceName,display.Identity));

    internal static void SelectMonitor(Settings settings,Forms.Screen? screen)
    {
        settings.Monitor=screen?.DeviceName??"";
        settings.MonitorIdentity=screen==null?"":Displays.FirstOrDefault(display=>
            string.Equals(display.Screen.DeviceName,screen.DeviceName,StringComparison.OrdinalIgnoreCase))?.Identity??ReadMonitorIdentity(screen.DeviceName);
    }

    private static DisplayChoice[] ReadDisplays()
    {
        // Screen.AllScreens is cached by WinForms until it sees a display-change event.
        // Query Windows directly so recovery also works when that event was missed at logon.
        var screens=new Dictionary<string,Forms.Screen>(StringComparer.OrdinalIgnoreCase);
        bool read=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,
            (IntPtr monitor,IntPtr dc,ref Rect bounds,IntPtr state)=>
            {
                if(bounds.Right>bounds.Left && bounds.Bottom>bounds.Top)
                {
                    var screen=Forms.Screen.FromPoint(new System.Drawing.Point(bounds.Left+(bounds.Right-bounds.Left)/2,bounds.Top+(bounds.Bottom-bounds.Top)/2));
                    screens.TryAdd(screen.DeviceName,screen);
                }
                return true;
            },IntPtr.Zero);
        IEnumerable<Forms.Screen> current=read && screens.Count>0?screens.Values:Forms.Screen.AllScreens;
        return current.Select(screen=>new DisplayChoice(screen,ReadMonitorIdentity(screen.DeviceName))).ToArray();
    }

    private static string ReadMonitorIdentity(string deviceName)
    {
        const uint GetInterfaceName=1;
        const uint MonitorActive=1;
        uint index=0;
        var device=new MonitorDevice{Size=Marshal.SizeOf<MonitorDevice>()};
        while(EnumDisplayDevices(deviceName,index++,ref device,GetInterfaceName))
            if((device.Flags&MonitorActive)!=0 && !string.IsNullOrWhiteSpace(device.InterfaceName))
                return device.InterfaceName;
        return "";
    }
}
