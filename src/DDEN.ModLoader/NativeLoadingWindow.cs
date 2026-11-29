using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace DDEN.ModLoader
{
    // All native calls belong to the optional background UI thread. It neither owns
    // nor subclasses the game window, and it never calls Unity or changes process DPI policy.
    internal sealed class NativeLoadingWindow
    {
        private const string ClassName = "DDEN.MPreducer.StartupProgress";
        private const uint WindowStyle = 0x00C00000 | 0x00080000 | 0x00020000;
        private const uint ExtendedStyle = 0x00000080 | 0x00000008; // tool window, topmost while loading
        private readonly Func<LoadingProgressSnapshot> _capture;
        private readonly WindowProcedure _procedure;
        private LoadingProgressSnapshot _latest;
        private IntPtr _window, _font, _background, _track, _fill, _errorFill;
        private uint _dpi = 96;
        private int _animation;

        private NativeLoadingWindow(Func<LoadingProgressSnapshot> capture)
        { _capture = capture; _procedure = HandleMessage; }
        internal static void Run(Func<LoadingProgressSnapshot> capture)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return;
            new NativeLoadingWindow(capture).Show();
        }
        private void Show()
        {
            IntPtr instance = IntPtr.Zero, oldDpi = IntPtr.Zero;
            bool registered = false;
            try
            {
                _latest = _capture(); if (_latest.ShouldClose) return;
                try
                {
                    oldDpi = SetThreadDpiAwarenessContext(new IntPtr(-4));
                    if (oldDpi == IntPtr.Zero) oldDpi = SetThreadDpiAwarenessContext(new IntPtr(-3));
                }
                catch (EntryPointNotFoundException) { } // Older Windows retains its normal scaling.
                instance = GetModuleHandle(null);
                var windowClass = new WindowClass
                {
                    Procedure = Marshal.GetFunctionPointerForDelegate(_procedure), Instance = instance,
                    Cursor = LoadCursor(IntPtr.Zero, new IntPtr(32512)), Background = IntPtr.Zero, Name = ClassName
                };
                if (RegisterClass(ref windowClass) == 0) return;
                registered = true;
                _window = CreateWindowEx(ExtendedStyle, ClassName, "DDEN ModLoader · 加载进度", WindowStyle,
                    unchecked((int)0x80000000), unchecked((int)0x80000000), 600, 360,
                    IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
                if (_window == IntPtr.Zero) return;
                try { uint dpi = GetDpiForWindow(_window); if (dpi > 0) _dpi = dpi; } catch (EntryPointNotFoundException) { }
                _background = CreateSolidBrush(0x00251D18); _track = CreateSolidBrush(0x00443A30);
                _fill = CreateSolidBrush(0x00D7C35A); _errorFill = CreateSolidBrush(0x004343B8);
                MakeFont();
                var bounds = new NativeRect { Right = Scale(600), Bottom = Scale(348) };
                try { AdjustWindowRectExForDpi(ref bounds, WindowStyle, false, ExtendedStyle, _dpi); }
                catch (EntryPointNotFoundException) { AdjustWindowRectEx(ref bounds, WindowStyle, false, ExtendedStyle); }
                SetWindowPos(_window, IntPtr.Zero, 0, 0, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 0x0016);
                if (SetTimer(_window, new UIntPtr(1), 250, IntPtr.Zero) == UIntPtr.Zero) return;
                // Stay visible when the later game window appears, without taking keyboard focus.
                ShowWindow(_window, 4); // SW_SHOWNOACTIVATE
                NativeMessage message;
                int result;
                while ((result = GetMessage(out message, IntPtr.Zero, 0, 0)) > 0)
                { TranslateMessage(ref message); DispatchMessage(ref message); }
            }
            catch { }
            finally
            {
                try { if (_window != IntPtr.Zero) { KillTimer(_window, new UIntPtr(1)); DestroyWindow(_window); } } catch { }
                Delete(_font); Delete(_background); Delete(_track); Delete(_fill); Delete(_errorFill);
                try { if (registered) UnregisterClass(ClassName, instance); } catch { }
                try { if (oldDpi != IntPtr.Zero) SetThreadDpiAwarenessContext(oldDpi); } catch { }
                GC.KeepAlive(_procedure);
            }
        }
        private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                switch (message)
                {
                    case 0x0010: // Closing this hint destroys only this window, never the game or process.
                        DestroyWindow(window); return IntPtr.Zero;
                    case 0x0002:
                        _window = IntPtr.Zero; PostQuitMessage(0); return IntPtr.Zero;
                    case 0x0113:
                        _latest = _capture();
                        if (_latest.ShouldClose) { DestroyWindow(window); return IntPtr.Zero; }
                        _animation = (_animation + 1) % 32;
                        InvalidateRect(window, IntPtr.Zero, false); return IntPtr.Zero;
                    case 0x0014: // The complete buffered frame includes its background.
                        return new IntPtr(1);
                    case 0x000F:
                        Paint(window); return IntPtr.Zero;
                    case 0x02E0:
                        _dpi = (uint)(wParam.ToInt64() & 0xffff); if (_dpi == 0) _dpi = 96;
                        MakeFont();
                        var suggested = Marshal.PtrToStructure<NativeRect>(lParam);
                        SetWindowPos(window, IntPtr.Zero, suggested.Left, suggested.Top,
                            suggested.Right - suggested.Left, suggested.Bottom - suggested.Top, 0x0014);
                        InvalidateRect(window, IntPtr.Zero, false); return IntPtr.Zero;
                }
                return DefWindowProc(window, message, wParam, lParam);
            }
            catch
            {
                // Managed exceptions must not cross the native window-procedure boundary.
                try { DestroyWindow(window); } catch { PostQuitMessage(0); }
                return IntPtr.Zero;
            }
        }
        private void Paint(IntPtr window)
        {
            PaintData paint;
            IntPtr target = BeginPaint(window, out paint);
            IntPtr dc = IntPtr.Zero, bitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
            try
            {
                if (target == IntPtr.Zero || _latest == null) return;
                GetClientRect(window, out NativeRect client);
                if (client.Right <= 0 || client.Bottom <= 0) return;
                dc = CreateCompatibleDC(target);
                bitmap = CreateCompatibleBitmap(target, client.Right, client.Bottom);
                if (dc == IntPtr.Zero || bitmap == IntPtr.Zero) return;
                oldBitmap = SelectObject(dc, bitmap);
                FillRect(dc, ref client, _background);
                IntPtr previous = _font == IntPtr.Zero ? IntPtr.Zero : SelectObject(dc, _font);
                try
                {
                    SetBkMode(dc, 1); SetTextColor(dc, 0x00F5EFE8);
                    string stage = _latest.Stage == LoadingStage.Preload ? "预加载 · 等待引擎初始化 / Waiting for engine initialization"
                        : _latest.Stage == LoadingStage.Engine ? "引擎已就绪 · 准备模组 / Engine ready; preparing mods"
                        : _latest.Stage == LoadingStage.Failed ? "启动报告错误 / Startup error reported"
                        : "正在处理模组 / Processing mods";
                    SetTextColor(dc, 0x00D7C35A); Text(dc, client, 18, 44, stage); SetTextColor(dc, 0x00F5EFE8);
                    Text(dc, client, 72, 48, string.IsNullOrEmpty(_latest.CurrentPlugin)
                        ? "等待下一条加载消息 / Waiting for the next loading message" : _latest.CurrentPlugin);
                    string count = _latest.Total > 0
                        ? "已处理 " + _latest.Completed + " / " + _latest.Total + " 个候选模组 / candidates"
                        : "已处理 " + _latest.Completed + " 个候选模组 · 总数未知 / total unknown";
                    Text(dc, client, 128, 42, count + "  ·  " + _latest.ElapsedSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
                    var track = new NativeRect { Left = Scale(20), Top = Scale(180), Right = client.Right - Scale(20), Bottom = Scale(198) };
                    FillRect(dc, ref track, _track);
                    var fill = track;
                    int width = Math.Max(0, track.Right - track.Left);
                    if (_latest.Total > 0) fill.Right = fill.Left + (int)(width * Math.Min(1, _latest.Completed / (double)_latest.Total));
                    else
                    {
                        int segment = Math.Max(1, width / 6);
                        fill.Left += Math.Max(0, width - segment) * _animation / 31;
                        fill.Right = fill.Left + segment;
                    }
                    if (fill.Right > fill.Left) FillRect(dc, ref fill, _latest.Stage == LoadingStage.Failed ? _errorFill : _fill);
                    string detail = _latest.Stage == LoadingStage.Failed
                        ? "请查看 BepInEx 日志；提示将在30秒后关闭。 / Check the log; this hint closes after 30s.\n" + _latest.Error
                        : _latest.Stalled
                            ? "已 " + _latest.IdleSeconds.ToString("0", CultureInfo.InvariantCulture) + " 秒无新进度；当前初始化可能仍在进行。\nNo new progress; initialization may still be running."
                            : "显示模组加载阶段，不代表游戏整体加载百分比。\nThis tracks mod processing, not total game-loading progress.";
                    Text(dc, client, 210, 70, detail);
                    SetTextColor(dc, 0x00B6A89A);
                    Text(dc, client, 296, 38, "关闭此提示不会停止游戏。 / Closing this hint does not stop the game.");
                }
                finally { if (previous != IntPtr.Zero) SelectObject(dc, previous); }
                BitBlt(target, 0, 0, client.Right, client.Bottom, dc, 0, 0, 0x00CC0020);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && dc != IntPtr.Zero) SelectObject(dc, oldBitmap);
                Delete(bitmap);
                if (dc != IntPtr.Zero) DeleteDC(dc);
                EndPaint(window, ref paint);
            }
        }
        private void Text(IntPtr dc, NativeRect client, int y, int height, string value)
        {
            var rect = new NativeRect { Left = Scale(20), Right = client.Right - Scale(20), Top = Scale(y), Bottom = Scale(y + height) };
            DrawText(dc, value, -1, ref rect, 0x0010 | 0x0800 | 0x8000); // wrap, literal '&', bounded ellipsis
        }
        private int Scale(int value) => (int)Math.Round(value * (_dpi / 96.0));
        private void MakeFont()
        {
            IntPtr font = CreateFont(-Scale(14), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            if (font != IntPtr.Zero) { Delete(_font); _font = font; }
        }
        private static void Delete(IntPtr handle) { try { if (handle != IntPtr.Zero) DeleteObject(handle); } catch { } }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate IntPtr WindowProcedure(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        { public uint Style; public IntPtr Procedure; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Name; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        { public IntPtr Window; public uint Message; public UIntPtr WParam; public IntPtr LParam; public uint Time; public int X, Y; public uint Private; }
        [StructLayout(LayoutKind.Sequential)]
        private struct PaintData
        { public IntPtr Dc; public int Erase; public NativeRect Paint; public int Restore, Incremental;
            public int Reserved0, Reserved1, Reserved2, Reserved3, Reserved4, Reserved5, Reserved6, Reserved7; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW")] private static extern ushort RegisterClass(ref WindowClass value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "UnregisterClassW")] private static extern bool UnregisterClass(string name, IntPtr instance);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")] private static extern IntPtr CreateWindowEx(uint extended, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DefWindowProcW")] private static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadCursorW")] private static extern IntPtr LoadCursor(IntPtr instance, IntPtr name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMessageW")] private static extern int GetMessage(out NativeMessage message, IntPtr window, uint minimum, uint maximum);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref NativeMessage message);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DispatchMessageW")] private static extern IntPtr DispatchMessage(ref NativeMessage message);
        [DllImport("user32.dll")] private static extern void PostQuitMessage(int exitCode);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr window, UIntPtr id, uint milliseconds, IntPtr callback);
        [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr window, UIntPtr id);
        [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);
        [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr window, out PaintData paint);
        [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr window, ref PaintData paint);
        [DllImport("user32.dll")] private static extern int FillRect(IntPtr dc, ref NativeRect rect, IntPtr brush);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DrawTextW")] private static extern int DrawText(IntPtr dc, string text, int length, ref NativeRect rect, uint format);
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool AdjustWindowRectExForDpi(ref NativeRect rect, uint style, bool menu, uint extended, uint dpi);
        [DllImport("user32.dll")] private static extern bool AdjustWindowRectEx(ref NativeRect rect, uint style, bool menu, uint extended);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height, IntPtr source, int sx, int sy, uint operation);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
        [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr dc, uint color);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFontW")] private static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint output, uint clip, uint quality, uint pitch, string face);
    }
}
