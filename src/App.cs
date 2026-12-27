using System;
using System.Windows.Input;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.IO;
using System.Xml.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Management;

partial class Desk : Window
{
    static string file =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WindowTiles",
                     "layout.xml");
    static XmlSerializer xml = new XmlSerializer(typeof(List<Slot>));
    List<Slot> slots = new List<Slot>();
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Rect margins);
    Grid root;
    StackPanel rows;
    ComboBox screens;
    TextBlock status;
    bool quick, busy, hot, IsDisposed;
    IntPtr hwnd;
    T Get<T>(string id)
        where T : class
    {
        return root.FindName(id) as T;
    }
    void Click(string id, Action act)
    {
        Get<Button>(id).Click += (o, e) => Run(act);
    }
    void Run(Action act)
    {
        if (busy || drag != null)
            return;
        try
        {
            act();
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }
    void ShowError(string msg)
    {
        MessageBox.Show(msg, "窗口排列助手");
        if (quick)
            Close();
    }
    struct Accent
    {
        public int mode, flags, tint, animation;
    }
    struct Attr
    {
        public int key;
        public IntPtr ptr;
        public int size;
    }
    [DllImport("user32.dll")]
    static extern bool SetWindowCompositionAttribute(IntPtr h, ref Attr data);
    bool Acrylic()
    {
        var a = new Accent { mode = 4, flags = 0, animation = 0, tint = unchecked((int)0xAB191919) };
        var data = new Attr { key = 19, size = Marshal.SizeOf(a) };
        data.ptr = Marshal.AllocHGlobal(data.size);
        try
        {
            Marshal.StructureToPtr(a, data.ptr, false);
            return SetWindowCompositionAttribute(hwnd, ref data);
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(data.ptr);
        }
    }
    void Glass()
    {
        hwnd = new WindowInteropHelper(this).Handle;
        var src = HwndSource.FromHwnd(hwnd);
        src.AddHook(delegate(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) {
            if (msg == 0x312)
            {
                Dispatcher.BeginInvoke(new Action(() => Run(() => Apply())));
                handled = true;
            }
            return IntPtr.Zero;
        });
        if (quick)
            return;
        hot = RegisterHotKey(hwnd, 1, 0x4003, 0x77);
        if (!hot)
            Get<TextBlock>("key").Text = "快捷键已被占用";
        int dark = 1, round = 2, blur = 3, none = -2;
        DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
        DwmSetWindowAttribute(hwnd, 33, ref round, 4);
        DwmSetWindowAttribute(hwnd, 34, ref none, 4);
        var m = new Rect { x = -1, y = -1, r = -1, b = -1 };
        if (Acrylic() || (DwmExtendFrameIntoClientArea(hwnd, ref m) == 0 &&
                          DwmSetWindowAttribute(hwnd, 38, ref blur, 4) == 0))
        {
            Background = Brushes.Transparent;
            src.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
    }

    public Desk(bool fast)
    {
        using (var stream = typeof(Desk).Assembly.GetManifestResourceStream("Tiles.png")) Icon =
            System.Windows.Media.Imaging.BitmapFrame.Create(
                stream, System.Windows.Media.Imaging.BitmapCreateOptions.None,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        quick = fast;
        Title = "窗口排列助手";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(32, 32, 32));
        FontFamily = new FontFamily("Microsoft YaHei UI");
        Width = 1120;
        Height = 730;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        using (var view = typeof(Desk).Assembly.GetManifestResourceStream("Main.xaml")) root =
            (Grid)System.Windows.Markup.XamlReader.Load(view);
        Content = new Viewbox { Child = root };
        Get<Image>("brand").Source = Icon;
        root.Width = 1120;
        root.Height = 730;
        double scale = Math.Min(
            1, Math.Min(SystemParameters.WorkArea.Width / 1120, SystemParameters.WorkArea.Height / 730));
        Width *= scale;
        Height *= scale;
        rows = Get<StackPanel>("rows");
        screens = Get<ComboBox>("screens");
        status = Get<TextBlock>("status");
        Get<Grid>("bar").MouseLeftButtonDown += (o, e) =>
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
                DragMove();
        };
        Get<Button>("mini").Click += (o, e) => WindowState = WindowState.Minimized;
        Get<Button>("quit").Click += (o, e) => Close();
        InitCloseButton();
        Click("save", Save);
        Click("apply", () => Apply());
        Click("read", () =>
                      {
                          Remember();
                          mode = 0;
                          zones.Clear();
                          Apply(true);
                      });
        foreach (var sc in Screen.AllScreens)
        {
            var r = sc.WorkingArea;
            screens.Items.Add((sc.Primary ? "主屏 " : "屏幕 ") + (screens.Items.Count + 1) + "   " + r.Width +
                              " × " + r.Height);
            if (sc.Primary)
                screens.SelectedIndex = screens.Items.Count - 1;
        }
        Init();
        if (!fast)
            InitLaunch();
        if (File.Exists(file))
            LoadLayout();
        else
            Bind(0);
        status.Text = "从左侧拖入窗口，松开吸附。拖到其他窗口上可交换位置，右键可移除。";
        SourceInitialized += (o, e) => Glass();
        Closed += (o, e) =>
        {
            IsDisposed = true;
            if (hot)
                UnregisterHotKey(hwnd, 1);
        };
        ContentRendered += (o, e) =>
        {
            if (!first)
                return;
            first = false;
            if (fast)
                Run(() => Apply());
            else if (autoRun)
            {
                Switch(true);
                if (File.Exists(config) && File.Exists(loginFile))
                    StartQueue(true);
            }
            else
                Run(RefreshList);
        };
    }
}
