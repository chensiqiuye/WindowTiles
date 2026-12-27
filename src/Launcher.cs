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
    LaunchList plan = new LaunchList();
    StackPanel queue;
    TextBlock report;
    CheckBox boot, auto;
    string config
    {
        get {
            return Path.Combine(Path.GetDirectoryName(file), "launch.xml");
        }
    }
    string loginFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "WindowTiles-Launch.lnk");
    XmlSerializer launchXml = new XmlSerializer(typeof(LaunchList));
    bool starting, first = true, changed, initializing, autoRun;
    System.Threading.CancellationTokenSource cancel;
    static dynamic Shell()
    {
        return Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
    }
    static Entry Describe(Entry e)
    {
        e.Target = e.FileName;
        e.Name = Path.GetFileNameWithoutExtension(e.FileName);
        e.Args = "";
        e.Vm = -1;
        e.Pid = 0;
        if (e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            e.Name = Path.GetFileNameWithoutExtension(e.Name);
        if (File.Exists(e.FileName) && e.FileName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            try
            {
                dynamic l = Shell().CreateShortcut(e.FileName);
                e.Target = l.TargetPath;
                e.Args = l.Arguments ?? "";
            }
            catch
            {
            }
        e.App = Path.GetFileNameWithoutExtension(e.Target ?? "");
        if (e.App.Equals("MuMuNxMain", StringComparison.OrdinalIgnoreCase))
        {
            var m = Regex.Match(e.Args, @"(?:^|\s)-v\s+([0-9]+)(?:\s|$)");
            int id;
            if (m.Success && int.TryParse(m.Groups[1].Value, out id))
                e.Vm = id;
        }
        return e;
    }
    void Switch(bool launcher)
    {
        if (drag != null || moving != null)
            return;
        Get<TextBlock>("key").Text = launcher ? "顺序启动" : hot ? "Ctrl + Alt + F8" : "快捷键已被占用";
        var tr = (TranslateTransform)Get<StackPanel>("pages").RenderTransform;
        var anim = new System.Windows.Media.Animation.DoubleAnimation(
            launcher ? -1070 : 0, new Duration(TimeSpan.FromMilliseconds(255)));
        anim.EasingFunction = new System.Windows.Media.Animation.CubicEase {
            EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
        };
        tr.BeginAnimation(TranslateTransform.XProperty, anim);
        foreach (string tab in new[] { "arrTab", "runTab" })
        {
            bool selected = launcher == (tab == "runTab");
            var b = Get<Button>(tab);
            b.Foreground = Paint(selected ? "202020" : "EEEEEE");
            b.Background = Paint(selected ? "F1F1F1" : "00FFFFFF");
        }
        Get<StackPanel>("startPage").IsEnabled = launcher;
        Get<StackPanel>("layoutPage").IsEnabled = !launcher && !starting;
        if (!launcher && !starting)
            Run(RefreshList);
    }
    void Dirty()
    {
        if (!initializing)
        {
            changed = true;
            report.Text = "设置已修改，点击「保存设置」或「一键启动」生效。";
        }
    }
    void InitLaunch()
    {
        initializing = true;
        queue = Get<StackPanel>("queue");
        report = Get<TextBlock>("report");
        boot = Get<CheckBox>("boot");
        auto = Get<CheckBox>("auto");
        if (File.Exists(config))
        {
            using (var f = File.OpenRead(config)) plan = (LaunchList)launchXml.Deserialize(f);
        }
        timeoutBox = Get<TextBox>("maxWait");
        timeoutBox.Text = Limit(plan.WaitSeconds, 0, 600).ToString();
        timeoutBox.TextChanged += (o, e) => Dirty();
        Get<Button>("probe").Click += (o, e) =>
        {
            if (starting)
                skipWait = true;
            else
                Run(Probe);
        };
        auto.IsChecked = plan.Auto;
        boot.IsChecked = File.Exists(loginFile);
        auto.Click += (o, e) => Dirty();
        boot.Click += (o, e) => Dirty();
        Get<Button>("arrTab").Click += (o, e) => Switch(false);
        Get<Button>("runTab").Click += (o, e) => Switch(true);
        Get<Button>("go").Click += (o, e) =>
        {
            if (starting)
            {
                cancel.Cancel();
                return;
            }
            Run(() => StartQueue(false));
        };
        Click("insert",
              () =>
              {
                  var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, DereferenceLinks = false,
                                                                 Filter = "程序和快捷方式|*.exe;*.lnk",
                                                                 Title = "添加启动程序" };
                  if (dlg.ShowDialog(this) == true)
                      AddFiles(dlg.FileNames);
              });
        Click("commit", SaveLaunch);
        Get<Border>("dropZone").Drop += (o, e) =>
        {
            if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop))
                AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));
        };
        PreviewMouseMove += (o, e) =>
        {
            if (moving != null)
                DragQueue(e.GetPosition(queue));
        };
        PreviewMouseLeftButtonUp += (o, e) =>
        {
            if (moving != null)
                EndMove(true);
        };
        LostMouseCapture += (o, e) =>
        {
            if (moving != null && !IsMouseCaptured)
                EndMove(false);
        };
        PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape && moving != null)
                EndMove(false);
        };
        Closing += (o, e) =>
        {
            if (changed && !starting)
            {
                var answer =
                    MessageBox.Show(this, "保存启动队列的修改吗？", "启动设置", MessageBoxButton.YesNoCancel);
                if (answer == MessageBoxResult.Cancel)
                    e.Cancel = true;
                if (answer == MessageBoxResult.Yes)
                    try
                    {
                        SaveLaunch();
                    }
                    catch (Exception err)
                    {
                        ShowError(err.Message);
                        e.Cancel = true;
                    }
            }
            if (!e.Cancel && starting)
                cancel.Cancel();
        };
        Activated += (o, e) =>
        {
            if (!hot && hwnd != IntPtr.Zero)
            {
                hot = RegisterHotKey(hwnd, 1, 0x4003, 0x77);
                if (hot && !Get<StackPanel>("startPage").IsEnabled)
                    Get<TextBlock>("key").Text = "Ctrl + Alt + F8";
            }
        };
        RenderQueue();
        initializing = false;
        Get<StackPanel>("startPage").IsEnabled = false;
    }
    void AddFiles(string[] files)
    {
        int n = 0;
        foreach (var f in files)
            if (File.Exists(f) && Regex.IsMatch(f, @"\.(lnk|exe)$", RegexOptions.IgnoreCase) &&
                !plan.Items.Any(i => string.Equals(i.FileName, f, StringComparison.OrdinalIgnoreCase)))
            {
                var item = Describe(new Entry { FileName = f });
                if (string.Equals(item.Target, System.Reflection.Assembly.GetExecutingAssembly().Location,
                                  StringComparison.OrdinalIgnoreCase))
                    continue;
                plan.Items.Add(item);
                n++;
            }
        if (n > 0)
        {
            RenderQueue();
            Dirty();
            Get<ScrollViewer>("queueScroll").ScrollToBottom();
        }
        else
            report.Text = "请选择尚未添加的 EXE 程序或 LNK 快捷方式。";
    }
    void Total()
    {
        Get<TextBlock>("total").Text =
            plan.Items.Count(i => i.Enabled) + " / " + plan.Items.Count + " 项已启用";
    }
    Entry moving;
    int dest;
    void DragQueue(Point pos)
    {
        var scroll = Get<ScrollViewer>("queueScroll");
        if (pos.Y - scroll.VerticalOffset < 20)
            scroll.LineUp();
        else if (pos.Y - scroll.VerticalOffset > scroll.ViewportHeight - 20)
            scroll.LineDown();
        dest = Limit((int)(pos.Y / 62), 0, plan.Items.Count - 1);
        for (int i = 0; i < queue.Children.Count; i++)
        {
            var b = (Border)queue.Children[i];
            b.BorderBrush = Paint(i == dest ? "EEEEEE" : "00FFFFFF");
            b.Opacity = plan.Items[i] == moving ? .55 : 1;
        }
        report.Text = "将 " + moving.Name + " 移到第 " + (dest + 1) + " 位，松开确认，Esc 取消。";
    }
    void EndMove(bool apply)
    {
        var item = moving;
        moving = null;
        ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        if (apply && dest != plan.Items.IndexOf(item))
        {
            plan.Items.Remove(item);
            plan.Items.Insert(dest, item);
            Dirty();
        }
        else
            report.Text = "启动顺序未变。";
        RenderQueue();
    }
    void RenderQueue()
    {
        queue.Children.Clear();
        Total();
        foreach (var item in plan.Items)
        {
            var x = Describe(item);
            int index = queue.Children.Count;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var row = new Border { Height = 56,
                                   Margin = new Thickness(0, 0, 0, 6),
                                   BorderThickness = new Thickness(1),
                                   BorderBrush = Brushes.Transparent,
                                   Child = line,
                                   CornerRadius = new CornerRadius(10),
                                   Background = Paint("12FFFFFF") };
            var grip = LabelFor("  ⠿    " + (index + 1).ToString("00"), 16, "DDDDDD");
            grip.Width = 96;
            grip.Cursor = Cursors.SizeNS;
            grip.ToolTip = "上下拖动排序";
            grip.Background = Brushes.Transparent;
            grip.MouseLeftButtonDown += (o, e) =>
            {
                if (!busy)
                {
                    moving = x;
                    dest = index;
                    CaptureMouse();
                    Mouse.OverrideCursor = Cursors.SizeNS;
                    e.Handled = true;
                }
            };
            line.Children.Add(grip);
            var cb = new CheckBox { IsChecked = x.Enabled, Margin = new Thickness(4, 0, 36, 0) };
            cb.Click += (o, e) =>
            {
                x.Enabled = cb.IsChecked == true;
                Total();
                Dirty();
            };
            line.Children.Add(cb);
            var icon =
                new Image { Width = 28, Height = 28, Margin = new Thickness(0, 0, 12, 0), Source = Icon };
            try
            {
                using (var ic = System.Drawing.Icon.ExtractAssociatedIcon(x.FileName)) if (ic != null)
                    icon.Source = Imaging.CreateBitmapSourceFromHIcon(
                    ic.Handle, Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            }
            catch
            {
            }
            line.Children.Add(icon);
            var title = new StackPanel { Width = 415, VerticalAlignment = VerticalAlignment.Center,
                                         ToolTip = x.FileName };
            title.Background = Brushes.Transparent;
            title.Cursor = Cursors.SizeNS;
            title.MouseLeftButtonDown += (o, e) =>
            {
                if (!busy)
                {
                    moving = x;
                    dest = index;
                    CaptureMouse();
                    Mouse.OverrideCursor = Cursors.SizeNS;
                    e.Handled = true;
                }
            };
            title.Children.Add(LabelFor(x.Name, 15, "FFFFFF"));
            title.Children.Add(
                LabelFor(x.Vm >= 0 ? "MuMu  ·  实例 " + x.Vm : Path.GetFileName(x.Target), 11, "BABABA"));
            line.Children.Add(title);
            var secs = new TextBox { Width = 92, Margin = new Thickness(0, 0, 86, 0),
                                     Text = x.Delay.ToString(), MaxLength = 4, ToolTip = "0 至 3600 秒" };
            secs.TextChanged += (o, e) =>
            {
                int v;
                if (int.TryParse(secs.Text, out v) && v >= 0 && v <= 3600)
                {
                    x.Delay = v;
                    secs.Foreground = Brushes.White;
                    Dirty();
                }
                else
                    secs.Foreground = Brushes.Salmon;
            };
            secs.LostFocus += (o, e) => secs.Text = x.Delay.ToString();
            line.Children.Add(secs);
            x.State = LabelFor(File.Exists(x.FileName) ? "就绪" : "文件缺失", 13, "DDDDDD");
            x.State.Width = 142;
            line.Children.Add(x.State);
            var del = new Button { Content = "移除", Height = 30, Padding = new Thickness(12, 0, 12, 0) };
            del.Click += (o, e) =>
            {
                plan.Items.Remove(x);
                RenderQueue();
                Dirty();
            };
            line.Children.Add(del);
            queue.Children.Add(row);
        }
    }

    void SaveLaunch()
    {
        plan.WaitSeconds = WaitSeconds();
        plan.Auto = auto.IsChecked == true;
        if (boot.IsChecked == true && !plan.Items.Any(x => x.Enabled))
            throw new Exception("开机启动前请先启用至少一个程序。");
        Directory.CreateDirectory(Path.GetDirectoryName(config));
        string temp = config + ".tmp";
        using (var f = File.Create(temp)) launchXml.Serialize(f, plan);
        if (File.Exists(config))
            File.Replace(temp, config, null);
        else
            File.Move(temp, config);
        if (boot.IsChecked == true)
        {
            var path = System.Reflection.Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(Path.GetDirectoryName(loginFile));
            dynamic sc = Shell().CreateShortcut(loginFile);
            sc.TargetPath = path;
            sc.WorkingDirectory = Path.GetDirectoryName(path);
            sc.Arguments = "/startup";
            sc.Save();
        }
        else if (File.Exists(loginFile))
            File.Delete(loginFile);
        changed = false;
        report.Text = "设置已保存。" +
                      (boot.IsChecked == true ? "登录 Windows 后自动执行启动队列。" : "开机自动启动已关闭。");
    }
    Win Locate(Entry x, List<Win> all)
    {
        if (IsManager(x.App) && x.Vm < 0)
            return null;
        if (x.Vm >= 0)
            return Find(new Slot { App = "MuMuNxMain", Title = x.Name, Vm = x.Vm }, all);
        var tool = ToolId(x.App, x.Name);
        if (tool != null)
            return MainTool(tool, all);
        var found = all.Where(w => w.PID == x.Pid && x.Pid > 0).ToList();
        if (found.Count == 0)
            found = all.Where(w => string.Equals(w.App, x.App, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count == 0)
            found = all.Where(w => w.Title.Equals(x.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        return found
            .OrderByDescending(w =>
                               {
                                   Rect r;
                                   return VisibleFrame(w.Handle, out r) ? (long)(r.r - r.x) * (r.b - r.y) : 0;
                               })
            .FirstOrDefault();
    }

    TextBox timeoutBox;
    bool skipWait;
    int WaitSeconds()
    {
        int value;
        if (!int.TryParse(timeoutBox.Text, out value) || value < 0 || value > 600)
            throw new Exception("最长等待时间请填写 0 到 600 之间的整数。");
        return value;
    }
    Dictionary<Entry, Win> CheckOpen(List<Entry> entries, List<Win> all)
    {
        var matches = new Dictionary<Entry, Win>();
        var used = new HashSet<IntPtr>();
        foreach (var x in entries)
        {
            var w = Locate(x, all);
            if (w != null && used.Add(w.Handle))
            {
                matches.Add(x, w);
                x.State.Text = "已找到窗口";
                x.State.ToolTip = w.Title;
            }
            else
            {
                x.State.Text = "未检测到窗口";
                x.State.ToolTip = x.Name;
            }
        }
        return matches;
    }
    void Probe()
    {
        var entries = plan.Items.Where(x => x.Enabled).ToList();
        foreach (var x in plan.Items)
            if (x.Enabled)
                Describe(x);
            else
                x.State.Text = "已跳过";
        var found = CheckOpen(entries, Scan());
        report.Text =
            "已检测到 " + found.Count + " / " + entries.Count + " 个窗口。" +
            (found.Count == entries.Count
                 ? "本次仅检测，没有启动或移动窗口。"
                 : "未检测到：" +
                       string.Join("、", entries.Where(t => !found.ContainsKey(t)).Select(t => t.Name)));
    }
    async System.Threading.Tasks.Task<string> AfterLaunch(List<Entry> entries,
                                                          System.Threading.CancellationToken token)
    {
        var matches = new Dictionary<Entry, Win>();
        int timeout = plan.WaitSeconds;
        var watch = Stopwatch.StartNew();
        skipWait = false;
        var probe = Get<Button>("probe");
        probe.Content = "立即排列";
        probe.IsEnabled = true;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                running = Scan();
                matches = CheckOpen(entries, running);
                double left = timeout - watch.Elapsed.TotalSeconds;
                if (matches.Count == entries.Count || left <= 0 || skipWait)
                    break;
                report.Text =
                    "已检测到 " + matches.Count + " / " + entries.Count + " 个窗口    ·    最多再等 " +
                    Math.Ceiling(left) + " 秒    ·    未检测到：" +
                    string.Join("、", entries.Where(t => !matches.ContainsKey(t)).Select(t => t.Name));
                int delay = Math.Min(800, Math.Max(1, (int)(left * 1000)));
                for (int n = 0; n < delay && !skipWait; n += 100)
                    await System.Threading.Tasks.Task.Delay(Math.Min(100, delay - n), token);
            }
        }
        finally
        {
            probe.IsEnabled = false;
            probe.Content = "检测窗口";
        }
        report.Text = "已检测到 " + matches.Count + " / " + entries.Count + " 个窗口，正在按布局排列。";
        var targets = new Dictionary<Slot, Win>();
        int candidates = 0;
        foreach (var x in entries)
        {
            Win w;
            if (!matches.TryGetValue(x, out w) ||
                (w = running.FirstOrDefault(a => a.Handle == w.Handle && a.PID == w.PID)) == null)
            {
                x.State.Text = "未找到窗口";
                continue;
            }
            matches[x] = w;
            Func<Slot, bool> same = s => (x.Vm >= 0 && s.Vm == x.Vm) || Find(s, running) == w;
            var layout = slots.FirstOrDefault(s => s.On && same(s));
            if (layout == null)
            {
                var candidate = slots.FirstOrDefault(s => (!s.On) && same(s));
                if (candidate == null)
                {
                    candidate = new Slot { App = w.App, Title = w.Title, Vm = x.Vm };
                    slots.Add(candidate);
                }
                candidate.On = false;
                candidate.Handle = w.Handle;
                candidate.PID = w.PID;
                x.State.Text = "已在候选栏";
                candidates++;
                continue;
            }
            targets.Add(layout.Copy(), w);
            if (IsIconic(w.Handle) || IsZoomed(w.Handle))
                ShowWindowAsync(w.Handle, 9);
        }
        Bind(0);
        int missing = entries.Count - targets.Count - candidates;
        string summary = "保留原位 " + candidates + " 项，已在候选栏。" +
                         (missing > 0 ? "未找到窗口 " + missing + " 项。" : "");
        if (targets.Count == 0)
        {
            return summary;
        }
        await System.Threading.Tasks.Task.Delay(250, token);
        await PlaceTargets(targets, token);
        UpdateCloseButton(running);
        int count = 0;
        foreach (var p in targets)
        {
            bool ok = CloseEnough(p.Key, p.Value);
            if (ok)
                count++;
            matches.First(q => q.Value == p.Value).Key.State.Text = ok ? "已排列" : "尺寸受限";
        }
        return "已排列 " + count + " / " + targets.Count + " 个已设置窗口。" + summary;
    }
    async void StartQueue(bool login)
    {
        if (busy || starting)
            return;
        var jobs = plan.Items.Where(x => x.Enabled).ToList();
        if (jobs.Count == 0)
        {
            report.Text = "请先启用程序。";
            return;
        }
        try
        {
            if (!login)
                SaveLaunch();
            starting = busy = true;
            cancel = new System.Threading.CancellationTokenSource();
            var token = cancel.Token;
            Get<Border>("dropZone").IsEnabled = Get<StackPanel>("options").IsEnabled =
                Get<Button>("commit").IsEnabled = false;
            Get<Button>("probe").IsEnabled = false;
            Get<Button>("go").Content = "停止队列";
            Get<Button>("arrTab").IsEnabled = false;
            foreach (var x in plan.Items)
                x.State.Text = x.Enabled ? "等待中" : "已跳过";
            var done = new List<Entry>();
            int failed = 0;
            for (int i = 0; i < jobs.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var x = Describe(jobs[i]);
                report.Text = "正在启动 " + (i + 1) + " / " + jobs.Count + "    " + x.Name;
                try
                {
                    if (!File.Exists(x.FileName))
                        throw new FileNotFoundException("找不到文件");
                    using (var proc = Process.Start(new ProcessStartInfo(x.FileName) {
                        UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(x.FileName)
                    }))
                    {
                        if (proc != null)
                            try
                            {
                                x.Pid = proc.Id;
                            }
                            catch
                            {
                            }
                    }
                    done.Add(x);
                    x.State.Text = "已发起启动";
                }
                catch (Exception ex)
                {
                    x.State.Text = "启动失败";
                    x.State.ToolTip = ex.Message;
                    failed++;
                    continue;
                }
                if (i + 1 < jobs.Count)
                    for (int j = x.Delay; j > 0; j--)
                    {
                        report.Text = x.Name + " 已发起启动    ·    " + j + " 秒后启动 " + jobs[i + 1].Name;
                        await System.Threading.Tasks.Task.Delay(1000, token);
                    }
            }
            if (done.Any(x => IsManager(x.App)))
                MinimizeManager();
            string tail = "";
            if (plan.Auto && done.Count > 0)
                tail = await AfterLaunch(done, token);
            report.Text = "已发起 " + done.Count + " 项启动，失败 " + failed + " 项。" + tail;
        }
        catch (OperationCanceledException)
        {
            report.Text = "已停止队列，已打开的程序会继续运行。";
        }
        catch (Exception ex)
        {
            report.Text = ex.Message;
        }
        finally
        {
            starting = busy = false;
            if (cancel != null)
            {
                cancel.Dispose();
                cancel = null;
            }
            Get<Border>("dropZone").IsEnabled = Get<StackPanel>("options").IsEnabled =
                Get<Button>("commit").IsEnabled = true;
            Get<Button>("probe").IsEnabled = true;
            Get<Button>("arrTab").IsEnabled = true;
            Get<Button>("go").Content = "一键启动";
            Get<Button>("runTab").Focus();
            Switch(true);
        }
    }
}
