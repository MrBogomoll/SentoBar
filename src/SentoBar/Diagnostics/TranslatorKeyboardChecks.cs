using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Wpf;

namespace SentoBar;

internal static class TranslatorKeyboardChecks
{
    internal static readonly bool Enabled = new[]
    {
        "--isolated-diagnostics", "--translator-ui-only", "--translator-web-live", "--translator-keyboard-live"
    }.All(Environment.GetCommandLineArgs().Contains);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public Payload Data; }

    [StructLayout(LayoutKind.Explicit)]
    private struct Payload
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] events, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

    private const uint MouseMoveAbsoluteVirtual = 0xC001, LeftDown = 2, LeftUp = 4;
    private const uint KeyUp = 2, Unicode = 4;
    private const string Field = "document.querySelector(location.hostname==='translate.google.com'?'main textarea, [role=main] textarea':'#textarea')";

    // Locate the site's visible editor. All pointer, focus and keyboard interaction goes through Windows.
    internal static async Task TypeAsync(OverlayWindow overlay, WebView2CompositionControl browser, string sample)
    {
        var core = browser.CoreWebView2;
        const string findEditorPoint = $$"""
            (() => {
                const editor = {{Field}};
                if (!editor) return null;
                const bounds = editor.getBoundingClientRect();
                const left = Math.max(0, bounds.left), right = Math.min(innerWidth, bounds.right);
                const top = Math.max(0, bounds.top), bottom = Math.min(innerHeight, bounds.bottom);
                if (right <= left || bottom <= top) return null;
                for (const [fx,fy] of [[0.35,0.5], [0.15,0.25], [0.65,0.7], [0.85,0.3], [0.5,0.85]]) {
                    const x = left + fx * (right - left);
                    const y = top + fy * (bottom - top);
                    if (editor.contains(document.elementFromPoint(x,y))) return [x/innerWidth, y/innerHeight];
                }
                return null;
            })()
            """;
        // Providers may show the form before their loading overlay releases hit testing.
        double[]? coordinates = null;
        for (int attempt = 0; attempt < 60 && coordinates == null; attempt++)
        {
            coordinates = JsonSerializer.Deserialize<double[]>(await core.ExecuteScriptAsync(findEditorPoint));
            if (coordinates == null) await Task.Delay(150);
        }
        if (coordinates == null) throw new InvalidOperationException("The editable field is not visible.");
        var screen = browser.PointToScreen(new Point(coordinates[0] * browser.ActualWidth, coordinates[1] * browser.ActualHeight));
        var target = new Native.Point { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) };
        var hwnd = new WindowInteropHelper(overlay).Handle;
        var originalForeground = Native.GetForegroundWindow();
        bool hadCursor = Native.GetCursorPos(out var originalCursor);
        bool AtTarget(Native.Point point) => Native.RootWindow(Native.WindowFromPoint(point)) == hwnd;
        bool NearTarget(Native.Point point) => Math.Abs(point.X - target.X) <= 2 && Math.Abs(point.Y - target.Y) <= 2;

        async Task<string> FocusStatus() => $"WPF={Keyboard.FocusedElement?.GetType().Name ?? "none"}, " +
            $"WebView={browser.HasFocusWithin()}, DOM={await core.ExecuteScriptAsync($"document.activeElement===({Field})")}";

        async Task ExpectText(Func<string, bool> matches, string action)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                string text = JsonSerializer.Deserialize<string>(await core.ExecuteScriptAsync($"({Field})?.value ?? ''")) ?? "";
                if (matches(text)) return;
                await Task.Delay(50);
            }
            throw new InvalidOperationException($"Unexpected field value after {action}. {await FocusStatus()}.");
        }

        void SendKeys(params Input[] keys)
        {
            if (Native.GetForegroundWindow() != hwnd || !AtTarget(target) || Keyboard.Modifiers != ModifierKeys.None)
                throw new InvalidOperationException("The isolated island no longer owns keyboard input.");
            Send(keys);
        }

        try
        {
            if (!AtTarget(target)) throw new InvalidOperationException("Another window covers the editor.");
            var move = MoveTo(target);
            Send(move);
            // The composition control updates its mouse position when WPF dispatches MouseMove.
            await Task.Delay(75);
            if (!AtTarget(target)) throw new InvalidOperationException("The editor was covered before the click.");
            // Reposition and click in one Windows input batch, including on mixed-DPI desktops.
            Send(move, Mouse(LeftDown), Mouse(LeftUp));
            await Task.Delay(170);
            if (await core.ExecuteScriptAsync($"document.activeElement===({Field})") != "true")
                throw new InvalidOperationException($"The click did not focus the web editor. {await FocusStatus()}.");

            await ExpectText(v => v.Length == 0, "opening a fresh field");
            SendKeys(Key(0x41), Key(0x41, flags: KeyUp));
            await ExpectText(v => v.Length == 1 && char.IsLetter(v[0]), "a letter key in the current layout");
            SendKeys(Key(0x08), Key(0x08, flags: KeyUp));
            await ExpectText(v => v.Length == 0, "Backspace");
            SendKeys(Key(0, 'я', Unicode), Key(0, 'я', Unicode | KeyUp));
            await ExpectText(v => v == "я", "typing a Cyrillic character");
            SendKeys(Key(0x08), Key(0x08, flags: KeyUp));
            await ExpectText(v => v.Length == 0, "removing the Cyrillic character");
            SendKeys(sample.SelectMany(ch => new[] { Key(0, ch, Unicode), Key(0, ch, Unicode | KeyUp) }).ToArray());
            await ExpectText(v => v == sample, "typing the translation sample");
        }
        finally
        {
            if (hadCursor && Native.GetCursorPos(out var end) && NearTarget(end))
                SetCursorPos(originalCursor.X, originalCursor.Y);
            if (originalForeground != IntPtr.Zero && originalForeground != hwnd && Native.GetForegroundWindow() == hwnd)
                SetForegroundWindow(originalForeground);
        }
    }

    private static Input MoveTo(Native.Point target)
    {
        // SendInput normalizes physical pixels across the entire virtual desktop, including negative origins.
        int Absolute(int pixel, int origin, int extent) => (int)Math.Round((pixel - origin) * 65535d / (extent - 1));
        return Mouse(MouseMoveAbsoluteVirtual,
            Absolute(target.X, GetSystemMetrics(76), GetSystemMetrics(78)),
            Absolute(target.Y, GetSystemMetrics(77), GetSystemMetrics(79)));
    }

    private static Input Mouse(uint flags, int x = 0, int y = 0) =>
        new() { Data = new() { Mouse = new() { Flags = flags, X = x, Y = y } } };

    private static Input Key(ushort virtualKey, ushort scan = 0, uint flags = 0) =>
        new() { Type = 1, Data = new() { Keyboard = new() { VirtualKey = virtualKey, Scan = scan, Flags = flags } } };

    private static void Send(params Input[] events)
    {
        if (SendInput((uint)events.Length, events, Marshal.SizeOf<Input>()) != events.Length)
            throw new InvalidOperationException("Windows did not accept the input events.");
    }
}
