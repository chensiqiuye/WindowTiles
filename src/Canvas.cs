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
    Canvas board, overlay;
    int mode = 3;
    List<Win> running = new List<Win>();
    int[] modes = { 0, 2, 3, 4, 5 };

    List<Zone> zones = new List<Zone>();
    string DisplayId
    {
        get {
            return Screen.AllScreens[screens.SelectedIndex].DeviceName;
        }
    }
    Rectangle WorkArea
    {
        get {
            return Screen.AllScreens[screens.SelectedIndex].WorkingArea;
        }
    }
    Rectangle Area
    {
        get {
            var z = zones.Find(x => x.Device == DisplayId);
            return z != null && WorkArea.Contains(z.Bounds) && z.Bounds.Width >= 120 && z.Bounds.Height >= 90
                       ? z.Bounds
                       : WorkArea;
        }
    }
    Layout Snapshot()
    {
        return new Layout { Items = slots.Select(t => t.Copy()).ToList(), Zones = zones.ToList(),
                            Display = DisplayId, Grid = mode };
    }
    void Restore(Layout h)
    {
        slots = h.Items;
        UpgradeSlots(slots);
        zones = h.Zones;
        mode = h.Grid;
        int i = Array.FindIndex(Screen.AllScreens, x => x.DeviceName == h.Display);
        if (i >= 0)
            screens.SelectedIndex = i;
        Bind(0);
    }
    void LoadLayout()
    {
        using (var f = File.OpenRead(file)) using (var reader = System.Xml.XmlReader.Create(f))
        {
            reader.MoveToContent();
            if (reader.LocalName == "Layout")
            {
                Restore((Layout) new XmlSerializer(typeof(Layout)).Deserialize(reader));
                return;
            }
            slots = (List<Slot>)xml.Deserialize(reader);
            UpgradeSlots(slots);
        }
        mode = slots.Count > 0 && modes.Contains(slots[0].GridMode) ? slots[0].GridMode : 0;
        Bind(0);
    }
    void SetArea(Rectangle next)
    {
        var prev = Area;
        if (prev == next)
            return;
        Remember();
        var items = slots.Where(Here).ToList();
        zones.RemoveAll(x => x.Device == DisplayId);
        if (next != WorkArea)
            zones.Add(new Zone { Device = DisplayId, Bounds = next });
        Func<int, int> xMap = x =>
            Limit(next.Left + (int)Math.Round((x - prev.Left) * (double)next.Width / prev.Width), next.Left,
                  next.Right);
        Func<int, int> yMap = y =>
            Limit(next.Top + (int)Math.Round((y - prev.Top) * (double)next.Height / prev.Height), next.Top,
                  next.Bottom);
        foreach (var s in items)
        {
            var r = Box(s);
            int l = xMap(r.Left), t = yMap(r.Top), right = xMap(r.Right), bottom = yMap(r.Bottom);
            if (mode > 0)
            {
                int leftCell =
                    Limit((int)Math.Round((r.Left - prev.Left) * (double)mode / prev.Width), 0, mode - 1);
                int topCell =
                    Limit((int)Math.Round((r.Top - prev.Top) * (double)mode / prev.Height), 0, mode - 1);
                Put(s,
                    Cell(leftCell, topCell,
                         Limit((int)Math.Round(r.Width * (double)mode / prev.Width), 1, mode - leftCell),
                         Limit((int)Math.Round(r.Height * (double)mode / prev.Height), 1, mode - topCell)));
            }
            else
                Put(s, right > l && bottom > t ? Rectangle.FromLTRB(l, t, right, bottom) : next);
        }
        Bind(0);
        status.Text = "已调整排列范围。点「紧密铺满」可消除空格，点「一键排列」应用。";
    }
    void Pack()
    {
        var a = slots.Where(Here).OrderBy(t => t.Y).ThenBy(t => t.X).ToArray();
        if (a.Length == 0)
        {
            status.Text = "请先拖入窗口。";
            return;
        }
        Remember();
        mode = 0;
        Fill(a);
        Bind(0);
        status.Text = "已铺满排列区域。可以继续拖动调整，或直接应用。";
    }
    void Fill(Slot[] a)
    {
        var r = Area;
        int n = a.Length;
        int bands = Enumerable.Range(1, n)
                        .OrderBy(k => Math.Abs(Math.Log((double)r.Width * k * k / n / r.Height / (16.0 / 9))))
                        .First();
        int index = 0;
        for (int y = 0; y < bands; y++)
        {
            int count = n / bands + (y < n % bands ? 1 : 0);
            for (int x = 0; x < count; x++)
                Put(a[index++], Rectangle.FromLTRB(r.Left + x * r.Width / count, r.Top + y * r.Height / bands,
                                                   r.Left + (x + 1) * r.Width / count,
                                                   r.Top + (y + 1) * r.Height / bands));
        }
    }
    void Choose()
    {
        var r = WorkArea;
        var surface = new Canvas { Background = Paint("75000000"), Cursor = Cursors.Cross };
        var pick = new Window { WindowStyle = WindowStyle.None,
                                AllowsTransparency = true,
                                Background = Brushes.Transparent,
                                ResizeMode = ResizeMode.NoResize,
                                ShowInTaskbar = false,
                                Topmost = true,
                                Content = surface,
                                Width = 400,
                                Height = 300,
                                WindowStartupLocation = WindowStartupLocation.Manual };
        var box = new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
                               Background = Paint("32ffffff"), Visibility = Visibility.Hidden };
        var caption = LabelFor("按住鼠标左键框选排列区域    ·    Esc 或右键取消", 16, "ffffff");
        var note = new Border { Background = Paint("ED222222"), Padding = new Thickness(16, 10, 16, 10),
                                CornerRadius = new CornerRadius(9), Child = caption };
        surface.Children.Add(box);
        surface.Children.Add(note);
        Point origin = new Point();
        bool drawing = false;
        Rectangle result = Rectangle.Empty;
        Action<Point> update = p =>
        {
            double w = surface.ActualWidth, h = surface.ActualHeight;
            double x = Math.Min(w, Math.Max(0, p.X)), y = Math.Min(h, Math.Max(0, p.Y));
            double left = Math.Min(origin.X, x), top = Math.Min(origin.Y, y), right = Math.Max(origin.X, x),
                   bottom = Math.Max(origin.Y, y);
            if (left < 7)
                left = 0;
            if (top < 7)
                top = 0;
            if (right > w - 7)
                right = w;
            if (bottom > h - 7)
                bottom = h;
            Canvas.SetLeft(box, left);
            Canvas.SetTop(box, top);
            box.Width = right - left;
            box.Height = bottom - top;
            box.Visibility = Visibility.Visible;
            result = Rectangle.FromLTRB(
                r.X + (int)Math.Round(left * r.Width / w), r.Y + (int)Math.Round(top * r.Height / h),
                r.X + (int)Math.Round(right * r.Width / w), r.Y + (int)Math.Round(bottom * r.Height / h));
            caption.Text = result.Width + " × " + result.Height + "     松开确认，Esc 取消";
            Canvas.SetLeft(note, Math.Max(0, Math.Min(w - 300, x + 16)));
            Canvas.SetTop(note, y > 65 ? y - 58 : y + 14);
        };
        pick.Loaded += (o, e) =>
        {
            SetWindowPos(new WindowInteropHelper(pick).Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height,
                         0x40);
            pick.Activate();
        };
        surface.SizeChanged += (o, e) =>
        {
            Canvas.SetLeft(note, Math.Max(0, (surface.ActualWidth - 380) / 2));
            Canvas.SetTop(note, 30);
        };
        pick.PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape)
                pick.Close();
        };
        pick.MouseRightButtonDown += (o, e) => pick.Close();
        surface.MouseLeftButtonDown += (o, e) =>
        {
            origin = e.GetPosition(surface);
            drawing = true;
            surface.CaptureMouse();
            update(origin);
        };
        surface.MouseMove += (o, e) =>
        {
            if (drawing)
                update(e.GetPosition(surface));
        };
        surface.MouseLeftButtonUp += (o, e) =>
        {
            if (!drawing)
                return;
            update(e.GetPosition(surface));
            drawing = false;
            surface.ReleaseMouseCapture();
            if (result.Width < 120 || result.Height < 90)
            {
                caption.Text = "区域太小，请重新框选（至少 120 × 90）";
                return;
            }
            pick.DialogResult = true;
        };
        busy = true;
        Hide();
        bool ok = false;
        try
        {
            ok = pick.ShowDialog() == true;
        }
        finally
        {
            busy = false;
            Show();
            Activate();
        }
        if (ok)
            SetArea(result);
    }
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    static extern int GetFrame(IntPtr h, int key, out Rect rect, int size);
    static bool VisibleFrame(IntPtr h, out Rect r)
    {
        if (GetFrame(h, 9, out r, 16) == 0 && r.r > r.x && r.b > r.y)
            return true;
        return GetWindowRect(h, out r);
    }
    static void Arrange(Slot s, Win w)
    {
        if (IsManager(w.App))
            return;
        Rect raw, frame;
        int l = 0, t = 0, r = 0, b = 0;
        if (GetWindowRect(w.Handle, out raw) && VisibleFrame(w.Handle, out frame))
        {
            l = Limit(frame.x - raw.x, 0, 64);
            t = Limit(frame.y - raw.y, 0, 64);
            r = Limit(raw.r - frame.r, 0, 64);
            b = Limit(raw.b - frame.b, 0, 64);
        }
        // SWP_NOSENDCHANGING skips target-side WM_WINDOWPOSCHANGING sizing constraints.
        uint flags = 0x4014u;
        if (ForceSize(w))
            flags |= 0x0400u;
        SetWindowPos(w.Handle, IntPtr.Zero, s.X - l, s.Y - t, s.W + l + r, s.H + t + b, flags);
    }

    double unit
    {
        get {
            return Math.Min(740.0 / Area.Width, 394.0 / Area.Height);
        }
    }
    static Rectangle Box(Slot s)
    {
        return new Rectangle(s.X, s.Y, s.W, s.H);
    }
    static void Put(Slot s, Rectangle r)
    {
        s.On = true;
        s.X = r.X;
        s.Y = r.Y;
        s.W = r.Width;
        s.H = r.Height;
    }
    bool Here(Slot s)
    {
        return s.On &&
               Screen.FromRectangle(Box(s)).DeviceName == Screen.AllScreens[screens.SelectedIndex].DeviceName;
    }
    List<Layout> history = new List<Layout>();
    void Remember()
    {
        history.Add(Snapshot());
        if (history.Count > 40)
            history.RemoveAt(0);
    }
    void Undo()
    {
        if (history.Count == 0)
        {
            status.Text = "没有可撤销的修改。";
            return;
        }
        var h = history.Last();
        history.RemoveAt(history.Count - 1);
        Restore(h);
        status.Text = "已撤销上一步画布修改。";
    }
    void Init()
    {
        board = Get<Canvas>("board");
        overlay = Get<Canvas>("overlay");
        foreach (int n in modes)
            Click("mode" + n, () => Change(n));
        Click("choose", Choose);
        Click("full", () => SetArea(WorkArea));
        Click("pack", Pack);
        Click("undo", Undo);
        Click("refresh", RefreshList);
        Click("clear", () =>
                       {
                           Remember();
                           foreach (var s in slots.Where(Here))
                               s.On = false;
                           Bind(0);
                           status.Text = "本屏已清空。拖入候选窗口即可重新布局。";
                       });
        screens.SelectionChanged += (o, e) =>
        {
            if (screens.SelectedIndex >= 0)
                Bind(0);
        };
        MouseMove += (o, e) =>
        {
            if (drag != null)
                Preview(e.GetPosition(board), e.GetPosition(root));
        };
        MouseLeftButtonUp += (o, e) =>
        {
            if (drag != null)
                Finish(e.GetPosition(board), e.GetPosition(Get<ScrollViewer>("sidebar")));
        };
        LostMouseCapture += (o, e) =>
        {
            if (drag != null && !IsMouseCaptured)
                Cancel();
        };
        PreviewKeyDown += (o, e) =>
        {
            if (moving != null || (!quick && Get<StackPanel>("startPage").IsEnabled))
                return;
            if (e.Key == Key.Escape)
                Cancel();
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
                Run(Undo);
        };
    }
    int LineAt(int i, bool x)
    {
        return (int)Math.Round((x ? Area.Width : Area.Height) * (double)i / mode);
    }
    Rectangle Cell(int x, int y, int w, int h)
    {
        return Rectangle.FromLTRB(Area.X + LineAt(x, true), Area.Y + LineAt(y, false),
                                  Area.X + LineAt(x + w, true), Area.Y + LineAt(y + h, false));
    }
    void Change(int n)
    {
        if (mode == n)
            return;
        var a = slots.Where(Here).OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
        if (n > 0 && a.Count > n * n)
        {
            status.Text = "格子数量不足，请先把多余的窗口拖回左栏。";
            return;
        }
        Remember();
        mode = n;
        if (n > 0)
            for (int i = 0; i < a.Count; i++)
                Put(a[i], Cell(i % n, i / n, 1, 1));
        Bind(0);
        status.Text = n == 0
                          ? "自由布局保留当前位置。拖动靠近屏幕边缘或其他窗口时会吸附，按住 Alt 可暂停吸附。"
                          : "已按新网格排布本屏窗口。拖动边缘或角点可跨格放大，拖到另一窗口上可交换位置。";
    }
    void RefreshList()
    {
        running = Scan();
        Bind(0);
    }
    static SolidColorBrush Paint(string hex)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + hex));
    }
    string Hue(Slot s)
    {
        return "dddddd";
    }
    TextBlock LabelFor(string t, double size, string color)
    {
        return new TextBlock { Text = t, FontSize = size, Foreground = Paint(color),
                               VerticalAlignment = VerticalAlignment.Center,
                               TextTrimming = TextTrimming.CharacterEllipsis };
    }
    void Candidate(Slot s, bool live)
    {
        var p = new DockPanel();
        var hue = slots.Contains(s) ? Hue(s) : "d1d1d1";
        var badge = new Border { Width = 31, Height = 32, CornerRadius = new CornerRadius(9),
                                 Margin = new Thickness(0, 0, 10, 0), Background = Paint("30" + hue) };
        var txt = LabelFor(s.Vm >= 0 ? s.Vm.ToString("00") : "▤", 14, hue);
        txt.HorizontalAlignment = HorizontalAlignment.Center;
        badge.Child = txt;
        p.Children.Add(badge);
        var tag = LabelFor(s.On ? "✓" : "⠿", 18, s.On ? hue : "c3c3c3");
        DockPanel.SetDock(tag, Dock.Right);
        p.Children.Add(tag);
        var st = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        st.Children.Add(LabelFor(s.Title, 14, "f9f9f9"));
        st.Children.Add(LabelFor((s.Vm >= 0 ? "MuMu" : s.App) + (s.On   ? "  ·  已放置"
                                                                 : live ? "  ·  运行中"
                                                                        : "  ·  未启动"),
                                 11, "d1d1d1"));
        p.Children.Add(st);
        var card = new Border { CornerRadius = new CornerRadius(11),
                                Padding = new Thickness(9, 6, 9, 6),
                                Margin = new Thickness(0, 0, 3, 7),
                                Height = 58,
                                BorderThickness = new Thickness(1),
                                Background = Paint(s.On ? "20" + hue : "10ffffff"),
                                BorderBrush = Paint(s.On ? "63" + hue : "1Fffffff"),
                                Child = p,
                                Cursor = Cursors.Hand,
                                ToolTip = s.Title + "  ·  拖到右侧放置" };
        card.MouseLeftButtonDown += (o, e) => Start(s, true, 0, e);
        if (slots.Contains(s))
        {
            var menu = new ContextMenu { Foreground = Brushes.Black };
            var item = new MenuItem { Header = s.On ? "从画布移除" : "移出候选列表" };
            item.Click += (o, e) =>
            {
                Remember();
                if (s.On)
                    s.On = false;
                else
                    slots.Remove(s);
                Bind(0);
            };
            menu.Items.Add(item);
            var rename = new MenuItem { Header = "编辑匹配关键词" };
            rename.Click += (o, e) =>
            {
                var entry =
                    new TextBox { Text = s.Title, Margin = new Thickness(12), Padding = new Thickness(6),
                                  FontSize = 15, VerticalContentAlignment = VerticalAlignment.Center };
                var ok = new Button { Content = "确定",
                                      IsDefault = true,
                                      Width = 85,
                                      Height = 30,
                                      Margin = new Thickness(12),
                                      HorizontalAlignment = HorizontalAlignment.Right };
                var box = new DockPanel();
                DockPanel.SetDock(ok, Dock.Bottom);
                box.Children.Add(ok);
                box.Children.Add(entry);
                var dialog = new Window { Owner = this,
                                          Title = "输入窗口标题中稳定且唯一的关键词",
                                          WindowStartupLocation = WindowStartupLocation.CenterOwner,
                                          Width = 380,
                                          Height = 158,
                                          ResizeMode = ResizeMode.NoResize,
                                          Content = box };
                ok.Click += (sender, args) =>
                {
                    if (!string.IsNullOrWhiteSpace(entry.Text))
                        dialog.DialogResult = true;
                };
                dialog.Loaded += (sender, args) =>
                {
                    entry.Focus();
                    entry.SelectAll();
                };
                if (dialog.ShowDialog() == true)
                {
                    Remember();
                    s.Title = entry.Text.Trim();
                    s.Handle = IntPtr.Zero;
                    Bind(0);
                }
            };
            menu.Items.Add(rename);
            card.ContextMenu = menu;
        }
        rows.Children.Add(card);
    }
    void Bind(int unused)
    {
        UpdateCloseButton(running);
        rows.Children.Clear();
        var matched = new HashSet<IntPtr>();
        foreach (var s in slots)
        {
            var w = Find(s, running);
            if (w != null)
                matched.Add(w.Handle);
            Candidate(s, w != null);
        }
        var other = running.Where(w => !matched.Contains(w.Handle)).ToList();
        if (other.Count > 0)
        {
            var t = LabelFor("其他打开的窗口", 12, "d4d4d4");
            t.Margin = new Thickness(3, 9, 0, 10);
            rows.Children.Add(t);
        }
        foreach (var w in other)
            Candidate(new Slot { App = w.App, Title = w.Title, Vm = w.Vm, PID = w.PID, Handle = w.Handle },
                      true);
        foreach (int n in modes)
        {
            var b = Get<Button>("mode" + n);
            b.Background = Paint(n == mode ? "eeeeee" : "19ffffff");
            b.Foreground = Paint(n == mode ? "282828" : "f8f8f8");
        }
        Get<TextBlock>("count").Text = "本屏 " + slots.Count(Here) + " 个窗口    /    " +
                                       (mode == 0 ? "自由布局" : mode * mode + " 格") + "   ·   " +
                                       (Area == WorkArea ? "全屏 " : "选区 ") + Area.Width + " × " +
                                       Area.Height;
        Draw();
    }
    void Position(FrameworkElement b, Rectangle r, double pad)
    {
        b.Width = Math.Max(1, r.Width * unit - 2 * pad);
        b.Height = Math.Max(1, r.Height * unit - 2 * pad);
        Canvas.SetLeft(b, (r.X - Area.X) * unit + pad);
        Canvas.SetTop(b, (r.Y - Area.Y) * unit + pad);
        board.Children.Add(b);
    }
    void Draw()
    {
        board.Children.Clear();
        board.Width = Area.Width * unit;
        board.Height = Area.Height * unit;
        for (int j = 0; j < mode; j++)
            for (int i = 0; i < mode; i++)
            {
                var t = LabelFor("+", 21, "60dfdfdf");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                Position(new Border { CornerRadius = new CornerRadius(0), Background = Paint("0Bffffff"),
                                      BorderBrush = Paint("32e2e2e2"), BorderThickness = new Thickness(.5),
                                      Child = t },
                         Cell(i, j, 1, 1), 0);
            }
        foreach (var s in slots.Where(Here))
        {
            var h = Hue(s);
            var g = new Grid { ClipToBounds = true };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center,
                                         Margin = new Thickness(9, 0, 9, 0) };
            var title = LabelFor(s.Title, 15, "ffffff");
            title.TextAlignment = TextAlignment.Center;
            title.FontWeight = FontWeights.SemiBold;
            stack.Children.Add(title);
            if (s.H * unit > 60)
            {
                var size = LabelFor(s.W + " × " + s.H, 12, h);
                size.TextAlignment = TextAlignment.Center;
                size.Margin = new Thickness(0, 5, 0, 0);
                stack.Children.Add(size);
            }
            g.Children.Add(stack);
            var grip = LabelFor("◢", 13, h);
            grip.VerticalAlignment = VerticalAlignment.Bottom;
            grip.HorizontalAlignment = HorizontalAlignment.Right;
            grip.Margin = new Thickness(0, 0, 6, 3);
            g.Children.Add(grip);
            var b = new Border { Child = g,
                                 CornerRadius = new CornerRadius(0),
                                 BorderThickness = new Thickness(.5),
                                 BorderBrush = Paint("88ffffff"),
                                 Background = new LinearGradientBrush(Paint("FF353535").Color,
                                                                      Paint("FF484848").Color, 35),
                                 ToolTip = "拖动换位，拉边缘缩放，右键移除" };
            g.Background = Paint("22" + h);
            b.MouseMove += (o, e) =>
            {
                int k = Edge(b, e.GetPosition(b));
                b.Cursor = k == 0              ? Cursors.SizeAll
                           : k < 4             ? Cursors.SizeWE
                           : k % 4 == 0        ? Cursors.SizeNS
                           : k == 5 || k == 10 ? Cursors.SizeNWSE
                                               : Cursors.SizeNESW;
            };
            b.MouseLeftButtonDown += (o, e) => Start(s, false, Edge(b, e.GetPosition(b)), e);
            b.MouseRightButtonUp += (o, e) =>
            {
                if (!busy && drag == null)
                {
                    Remember();
                    s.On = false;
                    Bind(0);
                }
            };
            Position(b, Box(s), 0);
        }
    }

    Slot drag, swap;
    bool fromList, valid;
    int edge;
    Point start;
    Rectangle proposed;
    Border ghost;
    int Edge(Border b, Point p)
    {
        return (p.X < 10 ? 1 : p.X > b.Width - 10 ? 2 : 0) | (p.Y < 10 ? 4 : p.Y > b.Height - 10 ? 8 : 0);
    }
    void Start(Slot s, bool list, int k, MouseButtonEventArgs e)
    {
        if (busy || drag != null)
            return;
        drag = s;
        edge = k;
        fromList = list;
        start = e.GetPosition(board);
        valid = false;
        e.Handled = true;
        CaptureMouse();
        Mouse.OverrideCursor = list                ? Cursors.Hand
                               : k == 0            ? Cursors.SizeAll
                               : k < 4             ? Cursors.SizeWE
                               : k % 4 == 0        ? Cursors.SizeNS
                               : k == 5 || k == 10 ? Cursors.SizeNWSE
                                                   : Cursors.SizeNESW;
    }
    void Cancel()
    {
        drag = null;
        swap = null;
        Mouse.OverrideCursor = null;
        overlay.Children.Clear();
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        if (ghost != null)
            board.Children.Remove(ghost);
        ghost = null;
    }
    static int Limit(int x, int a, int b)
    {
        return Math.Max(a, Math.Min(b, x));
    }
    int Magnet(int v, bool horizontal, int length)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            return v;
        var a = Area;
        var lines = new List<int> { horizontal ? a.Left : a.Top, horizontal ? a.Right : a.Bottom };
        foreach (var s in slots.Where(t => t != drag && Here(t)))
        {
            lines.Add(horizontal ? s.X : s.Y);
            lines.Add(horizontal ? s.X + s.W : s.Y + s.H);
        }
        var target = lines.Concat(lines.Select(l => l - length)).OrderBy(l => Math.Abs(v - l)).First();
        return Math.Abs(target - v) * unit <= 10 ? target : v;
    }
    Rectangle Target(Point p)
    {
        var a = Area;
        var r = Box(drag);
        double u = unit;
        int dx = (int)Math.Round((p.X - start.X) / u), dy = (int)Math.Round((p.Y - start.Y) / u);
        if (mode > 0)
        {
            double cw = (double)a.Width / mode, ch = (double)a.Height / mode;
            int w = fromList ? 1 : Limit((int)Math.Round(r.Width / cw), 1, mode),
                h = fromList ? 1 : Limit((int)Math.Round(r.Height / ch), 1, mode);
            int i = Limit((int)Math.Round((r.Left - a.Left + (edge == 0 ? dx : 0)) / cw), 0, mode - w),
                j = Limit((int)Math.Round((r.Top - a.Top + (edge == 0 ? dy : 0)) / ch), 0, mode - h);
            if (fromList)
                return Cell(Limit((int)(p.X / u / cw), 0, mode - 1), Limit((int)(p.Y / u / ch), 0, mode - 1),
                            1, 1);
            int x2 = i + w, y2 = j + h;
            int gx = (int)Math.Round(p.X / u / cw), gy = (int)Math.Round(p.Y / u / ch);
            if ((edge & 1) != 0)
                i = Limit(gx, 0, x2 - 1);
            if ((edge & 2) != 0)
                x2 = Limit(gx, i + 1, mode);
            if ((edge & 4) != 0)
                j = Limit(gy, 0, y2 - 1);
            if ((edge & 8) != 0)
                y2 = Limit(gy, j + 1, mode);
            return Cell(i, j, x2 - i, y2 - j);
        }
        if (edge == 0)
        {
            int w = Limit(r.Width > 0 ? r.Width : a.Width / 3, 1, a.Width),
                h = Limit(r.Height > 0 ? r.Height : a.Height / 3, 1, a.Height);
            int x = fromList ? a.X + (int)(p.X / u) - w / 2 : r.X + dx,
                y = fromList ? a.Y + (int)(p.Y / u) - h / 2 : r.Y + dy;
            return new Rectangle(Limit(Magnet(x, true, w), a.Left, a.Right - w),
                                 Limit(Magnet(y, false, h), a.Top, a.Bottom - h), w, h);
        }
        int l = r.Left, t = r.Top, right = r.Right, bottom = r.Bottom, mw = (int)(52 / u), mh = (int)(32 / u);
        if ((edge & 1) != 0)
            l = Limit(Magnet(l + dx, true, 0), a.Left, right - mw);
        if ((edge & 2) != 0)
            right = Limit(Magnet(right + dx, true, 0), l + mw, a.Right);
        if ((edge & 4) != 0)
            t = Limit(Magnet(t + dy, false, 0), a.Top, bottom - mh);
        if ((edge & 8) != 0)
            bottom = Limit(Magnet(bottom + dy, false, 0), t + mh, a.Bottom);
        return Rectangle.FromLTRB(l, t, right, bottom);
    }
    bool Inside(Point p)
    {
        return edge != 0 || p.X >= 0 && p.Y >= 0 && p.X < board.Width && p.Y < board.Height;
    }
    void Preview(Point p, Point mouse)
    {
        var prev = proposed;
        var old = ghost;
        bool had = old != null && board.Children.Contains(old);
        if (ghost != null)
            board.Children.Remove(ghost);
        overlay.Children.Clear();
        valid = false;
        swap = null;
        if (!Inside(p))
        {
            var tag = new Border { Background = Paint("EB515151"), CornerRadius = new CornerRadius(9),
                                   Padding = new Thickness(11, 7, 11, 7),
                                   Child = LabelFor(drag.Title, 14, "ffffff"), MaxWidth = 215 };
            Canvas.SetLeft(tag, mouse.X + 10);
            Canvas.SetTop(tag, mouse.Y + 8);
            overlay.Children.Add(tag);
            return;
        }
        proposed = Target(p);
        valid = true;
        if (mode > 0)
        {
            var hits = slots.Where(s => s != drag && Here(s) && Box(s).IntersectsWith(proposed)).ToList();
            if (hits.Count == 1 && Here(drag) && edge == 0 && Box(hits[0]) == proposed)
                swap = hits[0];
            else if (hits.Count > 0)
                valid = false;
        }
        var h = valid ? "c4c4c4" : "b4b4b4";
        var text = LabelFor(!valid         ? "已占用"
                            : swap != null ? "交换位置"
                                           : proposed.Width + " × " + proposed.Height,
                            14, "ffffff");
        text.TextAlignment = TextAlignment.Center;
        text.FontWeight = FontWeights.Bold;
        ghost = new Border { CornerRadius = new CornerRadius(0),
                             BorderBrush = Paint(h),
                             BorderThickness = new Thickness(2.5),
                             Background = Paint(valid ? "ED636363" : "ED222222"),
                             Child = text,
                             IsHitTestVisible = false };
        Position(ghost, proposed, 0);
        if (mode > 0 && (!had || prev != proposed))
        {
            var scale = new ScaleTransform(0.94, 0.94);
            ghost.RenderTransformOrigin = new Point(.5, .5);
            ghost.RenderTransform = scale;
            var pop = new System.Windows.Media.Animation.DoubleAnimation(
                .94, 1,
                new Duration(TimeSpan.FromMilliseconds(
                    125))) { EasingFunction = new System.Windows.Media.Animation.BackEase {
                Amplitude = .55, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
        else if (mode > 0 && had)
            ghost.RenderTransform = old.RenderTransform;
        ghost.RenderTransformOrigin = new Point(.5, .5);
        status.Text = !valid         ? "目标区域已被占用，请换到空白区域。"
                      : swap != null ? "松开鼠标交换两个窗口。"
                      : mode > 0     ? "松开鼠标吸附到高亮区域。"
                                     : "松开鼠标放置。按住 Alt 可暂停磁吸。";
    }
    void Finish(Point p, Point side)
    {
        var s = drag;
        if ((p - start).Length < 2)
        {
            Cancel();
            status.Text = "按住鼠标左键拖动，右键点击画布中的窗口可移除。";
            return;
        }
        Preview(p, new Point());
        if (Inside(p) && valid)
        {
            Remember();
            if (swap != null)
                Put(swap, Box(s));
            if (!slots.Contains(s))
                slots.Add(s);
            Put(s, proposed);
            status.Text = "已放置 " + s.Title + "。点击「一键排列」应用到真实窗口。";
        }
        else if (!fromList && side.X >= -12 && side.X < 260 && side.Y >= -50 && side.Y < 490)
        {
            Remember();
            s.On = false;
            status.Text = "已移回候选栏。";
        }
        else
            status.Text = "已取消本次拖动。";
        Cancel();
        Bind(0);
    }
}
