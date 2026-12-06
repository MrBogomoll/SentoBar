using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Interop;

namespace SentoBar;

internal static class MonitorSelectionDiagnostics
{
    internal static async Task Run(App app,OverlayWindow overlay,Action<string,bool> check)
    {
        Native.RefreshDisplays();
        var displays=Native.Displays;
        check("Display snapshot resolves a primary screen",displays.Any(display=>display.Screen.Primary));
        var selected=displays.FirstOrDefault(display=>!display.Screen.Primary && display.Identity.Length>0);
        if(selected==null)return;

        Settings settings=app.Settings;
        settings.HideFullscreen=settings.HideMaximized=settings.AlwaysTucked=false;
        settings.DockEdge="Top";
        settings.DisplayMode="Selected";
        Native.SelectMonitor(settings,selected.Screen);
        string identity=settings.MonitorIdentity;
        check("Choosing the secondary monitor captures its interface identity",identity.Length>0 && identity==selected.Identity);

        settings.Monitor=displays.First(display=>display.Screen.Primary).Screen.DeviceName;
        app.ChangeSettings();
        var saved=app.Store.Load<Settings>("settings");
        check("The saved identity resolves the secondary monitor even when its old name now names the primary",
            saved.MonitorIdentity==identity && Native.ChooseScreen(saved).DeviceName==selected.Screen.DeviceName);
        await Task.Delay(350);
        var handle=new WindowInteropHelper(overlay).Handle;
        Native.GetWindowRect(handle,out var actual);
        check("The actual SentoBar window moves onto the saved monitor",
            selected.Screen.Bounds.Contains(new Point((actual.Left+actual.Right)/2,(actual.Top+actual.Bottom)/2)));

        settings.MonitorIdentity="missing-monitor";
        app.ChangeSettings();
        await Task.Delay(100);
        check("An unavailable monitor temporarily falls back without rewriting the saved preference",
            Native.ChooseScreen(settings).Primary && app.Store.Load<Settings>("settings").MonitorIdentity=="missing-monitor");
    }
}
