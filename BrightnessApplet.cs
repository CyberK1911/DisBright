using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BrightnessApplet
{
    static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        public delegate bool MonitorEnumDelegate(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumDelegate lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, [In] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

        [DllImport("dxva2.dll", SetLastError = true)]
        public static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WCA_ACCENT_POLICY = 19;
        public const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;
    }

    enum DisplayBackend
    {
        None,
        Ddc,
        Wmi
    }

    class DisplayTarget
    {
        public DisplayBackend Backend;
        public string DeviceName;
        public string Name;
        public uint Min;
        public uint Current;
        public uint Max;

        public int Percent
        {
            get
            {
                if (Backend == DisplayBackend.Wmi)
                    return Math.Max(0, Math.Min(100, (int)Current));
                if (Max <= Min) return 0;
                return (int)Math.Round(((double)(Current - Min) / (Max - Min)) * 100.0);
            }
        }
    }

    static class MonitorApi
    {
        private static string GetFriendlyName(bool internalDisplay)
        {
            try
            {
                var internalInstances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var connSearcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams"))
                using (var conns = connSearcher.Get())
                {
                    foreach (ManagementObject obj in conns)
                    {
                        uint tech = Convert.ToUInt32(obj["VideoOutputTechnology"]);
                        if (tech == 0x80000000u)
                        {
                            string inst = Convert.ToString(obj["InstanceName"]);
                            if (!string.IsNullOrEmpty(inst))
                                internalInstances.Add(inst);
                        }
                    }
                }

                using (var idSearcher = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, UserFriendlyName FROM WmiMonitorID"))
                using (var ids = idSearcher.Get())
                {
                    foreach (ManagementObject obj in ids)
                    {
                        string inst = Convert.ToString(obj["InstanceName"]);
                        bool isInternal = !string.IsNullOrEmpty(inst) && internalInstances.Contains(inst);
                        if (isInternal != internalDisplay)
                            continue;

                        ushort[] raw = obj["UserFriendlyName"] as ushort[];
                        if (raw != null)
                        {
                            var sb = new StringBuilder();
                            foreach (ushort c in raw)
                            {
                                if (c == 0) break;
                                sb.Append((char)c);
                            }
                            string name = sb.ToString().Trim();
                            if (name.Length > 0)
                                return internalDisplay ? "Built-in Display" : name;
                        }
                    }
                }
            }
            catch
            {
            }
            return internalDisplay ? "Built-in Display" : "External Display";
        }

        private static int? GetWmiBrightness()
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        object val = obj["CurrentBrightness"];
                        if (val != null)
                            return Math.Max(0, Math.Min(100, Convert.ToInt32(val)));
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static bool SetWmiBrightness(int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool TryGetDdcForDevice(string deviceName, out uint minB, out uint curB, out uint maxB)
        {
            minB = 0;
            curB = 0;
            maxB = 0;

            uint foundMin = 0, foundCur = 0, foundMax = 0;
            bool found = false;

            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdcMonitor, ref NativeMethods.RECT lprcMonitor, IntPtr dwData) =>
            {
                var mi = new NativeMethods.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX));
                if (!NativeMethods.GetMonitorInfo(hMonitor, ref mi))
                    return true;

                if (!string.Equals(mi.szDevice, deviceName, StringComparison.OrdinalIgnoreCase))
                    return true;

                uint count = 0;
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out count) || count == 0)
                    return false;

                var monitors = new NativeMethods.PHYSICAL_MONITOR[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                    return false;

                try
                {
                    if (NativeMethods.GetMonitorBrightness(monitors[0].hPhysicalMonitor, out foundMin, out foundCur, out foundMax))
                    {
                        found = true;
                    }
                }
                finally
                {
                    NativeMethods.DestroyPhysicalMonitors(count, monitors);
                }

                return false;
            }, IntPtr.Zero);

            if (found)
            {
                minB = foundMin;
                curB = foundCur;
                maxB = foundMax;
            }
            return found;
        }

        private static bool SetDdcForDevice(string deviceName, int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            bool ok = false;

            NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMonitor, IntPtr hdcMonitor, ref NativeMethods.RECT lprcMonitor, IntPtr dwData) =>
            {
                var mi = new NativeMethods.MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFOEX));
                if (!NativeMethods.GetMonitorInfo(hMonitor, ref mi))
                    return true;

                if (!string.Equals(mi.szDevice, deviceName, StringComparison.OrdinalIgnoreCase))
                    return true;

                uint count = 0;
                if (!NativeMethods.GetNumberOfPhysicalMonitorsFromHMONITOR(hMonitor, out count) || count == 0)
                    return false;

                var monitors = new NativeMethods.PHYSICAL_MONITOR[count];
                if (!NativeMethods.GetPhysicalMonitorsFromHMONITOR(hMonitor, count, monitors))
                    return false;

                try
                {
                    uint minB, curB, maxB;
                    if (NativeMethods.GetMonitorBrightness(monitors[0].hPhysicalMonitor, out minB, out curB, out maxB))
                    {
                        uint target = minB;
                        if (maxB > minB)
                            target = minB + (uint)Math.Round((maxB - minB) * (percent / 100.0));

                        if (target == curB)
                            ok = true;
                        else
                            ok = NativeMethods.SetMonitorBrightness(monitors[0].hPhysicalMonitor, target);
                    }
                }
                finally
                {
                    NativeMethods.DestroyPhysicalMonitors(count, monitors);
                }

                return false;
            }, IntPtr.Zero);

            return ok;
        }

        public static DisplayTarget GetTargetForScreen(Screen screen)
        {
            string dev = screen != null ? screen.DeviceName : null;
            if (!string.IsNullOrEmpty(dev))
            {
                uint minB, curB, maxB;
                if (TryGetDdcForDevice(dev, out minB, out curB, out maxB))
                {
                    return new DisplayTarget
                    {
                        Backend = DisplayBackend.Ddc,
                        DeviceName = dev,
                        Name = GetFriendlyName(false),
                        Min = minB,
                        Current = curB,
                        Max = maxB
                    };
                }
            }

            int? wmi = GetWmiBrightness();
            if (wmi.HasValue)
            {
                return new DisplayTarget
                {
                    Backend = DisplayBackend.Wmi,
                    DeviceName = dev ?? "",
                    Name = GetFriendlyName(true),
                    Min = 0,
                    Current = (uint)wmi.Value,
                    Max = 100
                };
            }

            return new DisplayTarget
            {
                Backend = DisplayBackend.None,
                DeviceName = dev ?? "",
                Name = "Display",
                Min = 0,
                Current = 0,
                Max = 100
            };
        }

        public static bool SetTargetBrightness(DisplayTarget target, int percent)
        {
            if (target == null) return false;
            if (target.Backend == DisplayBackend.Ddc)
                return SetDdcForDevice(target.DeviceName, percent);
            if (target.Backend == DisplayBackend.Wmi)
                return SetWmiBrightness(percent);
            return false;
        }

        public static List<DisplayTarget> GetAllActiveDisplays()
        {
            var list = new List<DisplayTarget>();
            foreach (Screen screen in Screen.AllScreens)
            {
                list.Add(GetTargetForScreen(screen));
            }
            return list;
        }
    }

    static class ThemeHelper
    {
        public static bool IsLightTheme()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("SystemUsesLightTheme");
                        if (val == null)
                            val = key.GetValue("AppsUseLightTheme");
                        if (val != null)
                            return Convert.ToInt32(val) == 1;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static void ApplyAcrylic(IntPtr hwnd, bool isLightTheme)
        {
            // Extend glass frame into entire client area so pure #000000 background shows acrylic blur.
            var margins = new NativeMethods.MARGINS
            {
                cxLeftWidth = -1,
                cxRightWidth = -1,
                cyTopHeight = -1,
                cyBottomHeight = -1
            };
            NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref margins);

            int darkMode = isLightTheme ? 0 : 1;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));

            int round = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

            // Disable DWM's native border (uneven at rounded corners on borderless acrylic windows);
            // BrightnessPopup paints a crisp anti-aliased 60% alpha rounded border instead.
            int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
            NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));

            // Real Windows Acrylic blur behind at 40% opacity (alpha = 0x66 = 102/255):
            // AABBGGRR: 0x66FFFFFF (40% white) for light theme, 0x66000000 (40% black) for dark theme.
            // Note: Do NOT set Form.Opacity (which enables WS_EX_LAYERED and breaks acrylic blur).
            var accent = new NativeMethods.AccentPolicy
            {
                AccentState = NativeMethods.ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 0,
                GradientColor = isLightTheme ? 0x66FFFFFFu : 0x66000000u,
                AnimationId = 0
            };

            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                var data = new NativeMethods.WindowCompositionAttributeData
                {
                    Attribute = NativeMethods.WCA_ACCENT_POLICY,
                    Data = ptr,
                    SizeOfData = size
                };
                NativeMethods.SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static Color GetAccentColor()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AccentColor");
                        if (val != null)
                        {
                            uint abgr = unchecked((uint)Convert.ToInt32(val));
                            int r = (int)(abgr & 0xFF);
                            int g = (int)((abgr >> 8) & 0xFF);
                            int b = (int)((abgr >> 16) & 0xFF);
                            // Keep accent readable on dark background.
                            if (r + g + b < 180)
                                return Color.FromArgb(210, 156, 232);
                            return Color.FromArgb(r, g, b);
                        }
                    }
                }
            }
            catch
            {
            }
            return Color.FromArgb(210, 156, 232);
        }

        public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2f;
            if (d <= 0f)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    class Win11BrightnessSlider : Control
    {
        private int _value = 85;
        private bool _dragging = false;
        private bool _hoverThumb = false;
        private bool _isLightTheme = false;
        private Color _accent;
        private float _scale = 1f;

        public event EventHandler ValueChanged;

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (clamped != _value)
                {
                    _value = clamped;
                    Invalidate();
                    if (ValueChanged != null)
                        ValueChanged(this, EventArgs.Empty);
                }
            }
        }

        public void SetValueSilent(int value)
        {
            int clamped = Math.Max(0, Math.Min(100, value));
            _value = clamped;
            Invalidate();
        }

        public Color AccentColor
        {
            get { return _accent; }
            set { _accent = value; Invalidate(); }
        }

        public float DpiScale
        {
            get { return _scale; }
            set { _scale = value; Invalidate(); }
        }

        public bool IsLightTheme
        {
            get { return _isLightTheme; }
            set { _isLightTheme = value; Invalidate(); }
        }

        public Win11BrightnessSlider()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            ForeColor = Color.FromArgb(245, 245, 245);
            Cursor = Cursors.Hand;
            _accent = ThemeHelper.GetAccentColor();
        }

        private RectangleF GetTrackBounds()
        {
            float left = 36f * _scale;
            float right = Width - 52f * _scale;
            float trackH = 4f * _scale;
            float y = (Height - trackH) / 2f;
            return new RectangleF(left, y, Math.Max(40f, right - left), trackH);
        }

        private float GetThumbCenterX(RectangleF track)
        {
            return track.Left + (track.Width * (_value / 100f));
        }

        private void UpdateValueFromX(int x)
        {
            RectangleF track = GetTrackBounds();
            float ratio = (x - track.Left) / track.Width;
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            Value = (int)Math.Round(ratio * 100f);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                _dragging = true;
                Capture = true;
                UpdateValueFromX(e.X);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging)
            {
                UpdateValueFromX(e.X);
            }
            else
            {
                RectangleF track = GetTrackBounds();
                float cx = GetThumbCenterX(track);
                float cy = Height / 2f;
                float dist = (float)Math.Sqrt((e.X - cx) * (e.X - cx) + (e.Y - cy) * (e.Y - cy));
                bool hover = dist <= 16f * _scale;
                if (hover != _hoverThumb)
                {
                    _hoverThumb = hover;
                    Invalidate();
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverThumb)
            {
                _hoverThumb = false;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int step = e.Delta > 0 ? 5 : -5;
            Value = _value + step;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = e.Shift ? 5 : 1;
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down)
            {
                Value = _value - step;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up)
            {
                Value = _value + step;
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            float cy = Height / 2f;

            // Sun icon on the left
            float sunX = 12f * _scale;
            Color fg = _isLightTheme ? Color.FromArgb(26, 26, 28) : Color.FromArgb(245, 245, 248);
            Color trackBg = _isLightTheme ? Color.FromArgb(140, 90, 90, 95) : Color.FromArgb(150, 200, 200, 205);
            Color thumbOuter = _isLightTheme ? Color.FromArgb(245, 245, 248) : Color.FromArgb(68, 68, 72);
            Color thumbBorder = _isLightTheme ? Color.FromArgb(180, 180, 185) : Color.FromArgb(95, 95, 100);

            using (var pen = new Pen(fg, 1.4f * _scale))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float rIn = 6.2f * _scale;
                float rOut = 9.0f * _scale;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    g.DrawLine(pen,
                        sunX + (float)(Math.Cos(a) * rIn),
                        cy + (float)(Math.Sin(a) * rIn),
                        sunX + (float)(Math.Cos(a) * rOut),
                        cy + (float)(Math.Sin(a) * rOut));
                }
                float core = 4.0f * _scale;
                g.DrawEllipse(pen, sunX - core, cy - core, core * 2f, core * 2f);
            }

            // Track background
            RectangleF track = GetTrackBounds();
            using (var bgPath = ThemeHelper.RoundedRect(track, track.Height / 2f))
            using (var bgBrush = new SolidBrush(trackBg))
            {
                g.FillPath(bgBrush, bgPath);
            }

            // Track filled portion
            float thumbX = GetThumbCenterX(track);
            if (thumbX > track.Left)
            {
                var fillRect = new RectangleF(track.Left, track.Top, Math.Max(track.Height, thumbX - track.Left), track.Height);
                using (var fillPath = ThemeHelper.RoundedRect(fillRect, track.Height / 2f))
                using (var fillBrush = new SolidBrush(_accent))
                {
                    g.FillPath(fillBrush, fillPath);
                }
            }

            // Thumb outer circle
            float outerR = 10f * _scale;
            using (var outerBrush = new SolidBrush(thumbOuter))
            using (var borderPen = new Pen(thumbBorder, 1f * _scale))
            {
                g.FillEllipse(outerBrush, thumbX - outerR, cy - outerR, outerR * 2f, outerR * 2f);
                g.DrawEllipse(borderPen, thumbX - outerR, cy - outerR, outerR * 2f, outerR * 2f);
            }

            // Thumb inner accent dot (scales up slightly on hover, shrinks slightly on drag)
            float innerR = (_dragging ? 4.2f : (_hoverThumb ? 6.6f : 5.5f)) * _scale;
            using (var innerBrush = new SolidBrush(_accent))
            {
                g.FillEllipse(innerBrush, thumbX - innerR, cy - innerR, innerR * 2f, innerR * 2f);
            }

            // Percentage text on the right — use GraphicsPath so DWM acrylic glass gets clean alpha
            // without GDI ClearType alpha holes or inverted colors.
            string pctText = _value + "%";
            using (var fontFamily = new FontFamily("Segoe UI"))
            using (var path = new GraphicsPath())
            using (var textBrush = new SolidBrush(fg))
            using (var sf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
            {
                float emSize = 9.5f * (g.DpiY / 72f);
                var textRect = new RectangleF(track.Right + 6f * _scale, 0f, Width - (track.Right + 6f * _scale), Height);
                path.AddString(pctText, fontFamily, (int)FontStyle.Regular, emSize, textRect, sf);
                g.FillPath(textBrush, path);
            }
        }
    }

    class GlassLabel : Control
    {
        private StringAlignment _alignment = StringAlignment.Near;
        private float _fontSize = 9.5f;

        public StringAlignment TextAlignment
        {
            get { return _alignment; }
            set { _alignment = value; Invalidate(); }
        }

        public float FontSize
        {
            get { return _fontSize; }
            set { _fontSize = value; Invalidate(); }
        }

        public GlassLabel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (string.IsNullOrEmpty(Text))
                return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            using (var fontFamily = new FontFamily("Segoe UI"))
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(ForeColor))
            using (var sf = new StringFormat { Alignment = _alignment, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                float emSize = _fontSize * (g.DpiY / 72f);
                path.AddString(Text, fontFamily, (int)FontStyle.Regular, emSize, new RectangleF(0, 0, Width, Height), sf);
                g.FillPath(brush, path);
            }
        }
    }

    class BrightnessPopup : Form
    {
        private readonly Panel _contentPanel;
        private readonly GlassLabel _titleLabel;
        private readonly GlassLabel _statusLabel;
        private readonly Win11BrightnessSlider _slider;
        private readonly Action<DisplayTarget, int> _onBrightnessChanged;
        private readonly float _scale;
        private readonly System.Windows.Forms.Timer _animTimer;
        private readonly Stopwatch _animWatch = new Stopwatch();
        private DisplayTarget _activeTarget;
        private DateTime _lastDeactivate = DateTime.MinValue;

        private bool _isOpening = false;
        private bool _isClosing = false;
        private bool _isTopTaskbar = false;
        private int _fullWidth = 332;
        private int _fullHeight = 96;
        private int _anchorX = 0;
        private int _anchorEdgeY = 0;
        private double _animStartProgress = 0.0;
        private double _animProgress = 0.0;
        private double _animDurationMs = 170.0;

        public bool IsShowingOrOpening
        {
            get { return Visible && !_isClosing; }
        }

        public bool RecentlyDismissed
        {
            get { return (DateTime.UtcNow - _lastDeactivate).TotalMilliseconds < 250; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public BrightnessPopup(Action<DisplayTarget, int> onBrightnessChanged)
        {
            _onBrightnessChanged = onBrightnessChanged;

            using (Graphics g = CreateGraphics())
            {
                _scale = g.DpiX / 96f;
            }

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            // Pure black becomes transparent-to-acrylic under DwmExtendFrameIntoClientArea(-1).
            BackColor = Color.Black;
            ForeColor = Color.FromArgb(245, 245, 248);
            DoubleBuffered = true;
            KeyPreview = true;
            _fullWidth = (int)Math.Round(332 * _scale);
            _fullHeight = (int)Math.Round(96 * _scale);
            Width = _fullWidth;
            Height = _fullHeight;

            _contentPanel = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(_fullWidth, _fullHeight),
                Padding = new Padding((int)Math.Round(18 * _scale), (int)Math.Round(14 * _scale), (int)Math.Round(18 * _scale), (int)Math.Round(12 * _scale)),
                BackColor = Color.Transparent
            };

            _titleLabel = new GlassLabel
            {
                Text = "External Display",
                FontSize = 9.5f,
                ForeColor = Color.FromArgb(245, 245, 248),
                Height = (int)Math.Round(22 * _scale),
                Dock = DockStyle.Top,
                TextAlignment = StringAlignment.Near,
                BackColor = Color.Transparent
            };

            _statusLabel = new GlassLabel
            {
                Text = "",
                FontSize = 8.5f,
                ForeColor = Color.FromArgb(200, 200, 205),
                Height = (int)Math.Round(18 * _scale),
                Dock = DockStyle.Bottom,
                TextAlignment = StringAlignment.Near,
                BackColor = Color.Transparent,
                Visible = false
            };

            _slider = new Win11BrightnessSlider
            {
                Dock = DockStyle.Fill,
                DpiScale = _scale,
                AccentColor = ThemeHelper.GetAccentColor()
            };
            _slider.ValueChanged += (s, e) =>
            {
                if (_onBrightnessChanged != null && _activeTarget != null)
                    _onBrightnessChanged(_activeTarget, _slider.Value);
            };

            _animTimer = new System.Windows.Forms.Timer { Interval = 10 };
            _animTimer.Tick += OnAnimTick;

            _contentPanel.Controls.Add(_slider);
            _contentPanel.Controls.Add(_titleLabel);
            _contentPanel.Controls.Add(_statusLabel);
            Controls.Add(_contentPanel);

            Deactivate += (s, e) =>
            {
                if (Visible && !_isClosing)
                {
                    _lastDeactivate = DateTime.UtcNow;
                    AnimateClose();
                }
            };

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    AnimateClose();
                    e.Handled = true;
                }
            };
        }

        private void ApplyAnimBounds(double progress)
        {
            _animProgress = Math.Max(0.0, Math.Min(1.0, progress));

            // Expand/shrink height from 10% -> 100%, width from 92% -> 100%, no fade.
            int curW = Math.Max(1, (int)Math.Round(_fullWidth * (0.92 + 0.08 * _animProgress)));
            int curH = Math.Max(1, (int)Math.Round(_fullHeight * (0.10 + 0.90 * _animProgress)));
            int curX = _anchorX + (_fullWidth - curW) / 2;
            int curY = _isTopTaskbar ? _anchorEdgeY : (_anchorEdgeY - curH);

            _contentPanel.Left = (curW - _fullWidth) / 2;
            _contentPanel.Top = _isTopTaskbar ? (curH - _fullHeight) : 0;
            SetBounds(curX, curY, curW, curH, BoundsSpecified.All);
            Invalidate();
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            double t = _animWatch.Elapsed.TotalMilliseconds / _animDurationMs;
            if (t >= 1.0)
            {
                _animTimer.Stop();
                _animWatch.Stop();

                if (_isOpening)
                {
                    _isOpening = false;
                    ApplyAnimBounds(1.0);
                }
                else if (_isClosing)
                {
                    _isClosing = false;
                    _animProgress = 0.0;
                    Hide();
                }
                return;
            }

            if (_isOpening)
            {
                // Smooth ease-out cubic expansion
                double inv = 1.0 - t;
                double eased = 1.0 - (inv * inv * inv);
                ApplyAnimBounds(_animStartProgress + (1.0 - _animStartProgress) * eased);
            }
            else if (_isClosing)
            {
                // Crisp ease-in cubic shrink
                double eased = t * t * t;
                ApplyAnimBounds(_animStartProgress * (1.0 - eased));
            }
        }

        public void AnimateClose()
        {
            if (!Visible || _isClosing)
                return;

            _isOpening = false;
            _isClosing = true;
            _animStartProgress = _animProgress;
            _animDurationMs = 125.0;
            _animWatch.Restart();
            _animTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeHelper.ApplyAcrylic(Handle, ThemeHelper.IsLightTheme());
        }

        private void ApplyCurrentTheme()
        {
            bool isLight = ThemeHelper.IsLightTheme();
            _slider.IsLightTheme = isLight;
            _slider.AccentColor = ThemeHelper.GetAccentColor();
            _titleLabel.ForeColor = isLight ? Color.FromArgb(26, 26, 28) : Color.FromArgb(245, 245, 248);
            _statusLabel.ForeColor = isLight ? Color.FromArgb(70, 70, 75) : Color.FromArgb(200, 200, 205);
            if (IsHandleCreated)
            {
                ThemeHelper.ApplyAcrylic(Handle, isLight);
            }
        }

        public void ShowAtCursor()
        {
            ApplyCurrentTheme();

            Point cursor = Cursor.Position;
            Screen screen = Screen.FromPoint(cursor);
            _activeTarget = MonitorApi.GetTargetForScreen(screen);

            if (_activeTarget.Backend != DisplayBackend.None)
            {
                _titleLabel.Text = _activeTarget.Name;
                _slider.SetValueSilent(_activeTarget.Percent);
                _slider.Enabled = true;
                _statusLabel.Visible = false;
                _fullHeight = (int)Math.Round(96 * _scale);
            }
            else
            {
                _titleLabel.Text = "Display";
                _statusLabel.Text = "Brightness control unavailable for this display.";
                _statusLabel.Visible = true;
                _slider.Enabled = false;
                _fullHeight = (int)Math.Round(114 * _scale);
            }
            _contentPanel.Size = new Size(_fullWidth, _fullHeight);

            Rectangle wa = screen.WorkingArea;
            int margin = (int)Math.Round(12 * _scale);

            int x = cursor.X - _fullWidth / 2;
            if (x + _fullWidth > wa.Right - margin) x = wa.Right - _fullWidth - margin;
            if (x < wa.Left + margin) x = wa.Left + margin;

            _isTopTaskbar = cursor.Y < wa.Top + 100;
            _anchorX = x;
            _anchorEdgeY = _isTopTaskbar ? (wa.Top + margin) : (wa.Bottom - margin);

            bool wasVisible = Visible;
            _isClosing = false;
            _isOpening = true;
            _animDurationMs = 175.0;

            if (wasVisible)
            {
                _animStartProgress = _animProgress;
            }
            else
            {
                _animStartProgress = 0.0;
                ApplyAnimBounds(0.0);
                Show();
            }

            Activate();
            _slider.Focus();

            _animWatch.Restart();
            _animTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _animTimer.Stop();
                _animTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    class AppletContext : ApplicationContext
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "BrightnessApplet";
        private const int DebounceMs = 35;

        private readonly NotifyIcon _tray;
        private Icon _icon;
        private bool _lastTrayLightTheme;
        private readonly ToolStripMenuItem _startupItem;
        private readonly BrightnessPopup _popup;
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _worker;

        private readonly object _targetLock = new object();
        private volatile bool _running = true;
        private DisplayTarget _pendingTarget;
        private int _pendingBrightness = -1;
        private string _lastAppliedKey = "";
        private int _lastAppliedValue = -1;

        public AppletContext()
        {
            _lastTrayLightTheme = ThemeHelper.IsLightTheme();
            _icon = CreateTraySunIcon(_lastTrayLightTheme);
            _popup = new BrightnessPopup(QueueBrightness);

            var menu = new ContextMenuStrip();
            menu.Items.Add(new ToolStripMenuItem("Adjust Brightness", null, (s, e) => _popup.ShowAtCursor()));
            _startupItem = new ToolStripMenuItem("Run at Sign-in", null, (s, e) => ToggleStartup())
            {
                Checked = IsStartupEnabled()
            };
            menu.Items.Add(_startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Exit", null, (s, e) => ExitThread()));

            _tray = new NotifyIcon
            {
                Icon = _icon,
                ContextMenuStrip = menu,
                Text = "Display Brightness",
                Visible = true
            };

            _tray.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    UpdateTrayIconTheme(false);
                    if (_popup.IsShowingOrOpening)
                    {
                        _popup.AnimateClose();
                    }
                    else if (!_popup.RecentlyDismissed)
                    {
                        _popup.ShowAtCursor();
                    }
                }
            };

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "DdcWorker"
            };
            _worker.Start();

            UpdateTooltipFromMonitor();
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            UpdateTrayIconTheme(false);
        }

        private void UpdateTrayIconTheme(bool force)
        {
            bool isLight = ThemeHelper.IsLightTheme();
            if (!force && isLight == _lastTrayLightTheme)
                return;

            _lastTrayLightTheme = isLight;
            Icon newIcon = CreateTraySunIcon(isLight);
            Icon oldIcon = _icon;
            _icon = newIcon;
            _tray.Icon = newIcon;
            if (oldIcon != null)
                oldIcon.Dispose();
        }

        private void UpdateTooltipFromMonitor()
        {
            try
            {
                var target = MonitorApi.GetTargetForScreen(Screen.PrimaryScreen);
                if (target.Backend != DisplayBackend.None)
                {
                    SetTooltip(target.Name + ": " + target.Percent + "%");
                }
            }
            catch
            {
            }
        }

        private void SetTooltip(string text)
        {
            if (text.Length > 63)
                text = text.Substring(0, 63);
            _tray.Text = text;
        }

        private void QueueBrightness(DisplayTarget target, int percent)
        {
            lock (_targetLock)
            {
                _pendingTarget = target;
                _pendingBrightness = Math.Max(0, Math.Min(100, percent));
            }
            _signal.Set();
        }

        private void WorkerLoop()
        {
            while (_running)
            {
                _signal.WaitOne(1000);
                if (!_running)
                    break;

                bool hasWork;
                lock (_targetLock)
                {
                    hasWork = _pendingTarget != null && _pendingBrightness >= 0;
                }
                if (!hasWork)
                    continue;

                Thread.Sleep(DebounceMs);

                DisplayTarget target;
                int value;
                lock (_targetLock)
                {
                    target = _pendingTarget;
                    value = _pendingBrightness;
                    _pendingTarget = null;
                    _pendingBrightness = -1;
                }

                if (target == null || value < 0)
                    continue;

                string key = target.Backend + ":" + target.DeviceName;
                if (key == _lastAppliedKey && value == _lastAppliedValue)
                    continue;

                try
                {
                    if (MonitorApi.SetTargetBrightness(target, value))
                    {
                        _lastAppliedKey = key;
                        _lastAppliedValue = value;
                        try
                        {
                            _popup.BeginInvoke((Action)(() => SetTooltip(target.Name + ": " + value + "%")));
                        }
                        catch
                        {
                        }
                    }
                }
                catch
                {
                }
            }
        }

        private void ToggleStartup()
        {
            bool enable = !IsStartupEnabled();
            SetStartupEnabled(enable);
            _startupItem.Checked = enable;
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    return key != null && key.GetValue(RunValueName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void SetStartupEnabled(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"");
                    else
                        key.DeleteValue(RunValueName, false);
                }
            }
            catch
            {
            }
        }

        private static Icon CreateTraySunIcon(bool isLightTheme)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Color fg = isLightTheme ? Color.FromArgb(24, 24, 24) : Color.FromArgb(245, 245, 245);
                using (var pen = new Pen(fg, 2.3f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float x1 = 16f + (float)(Math.Cos(a) * 9.5);
                        float y1 = 16f + (float)(Math.Sin(a) * 9.5);
                        float x2 = 16f + (float)(Math.Cos(a) * 13.5);
                        float y2 = 16f + (float)(Math.Sin(a) * 13.5);
                        g.DrawLine(pen, x1, y1, x2, y2);
                    }
                    g.DrawEllipse(pen, 10f, 10f, 12f, 12f);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    return (Icon)Icon.FromHandle(hIcon).Clone();
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        protected override void ExitThreadCore()
        {
            _running = false;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _signal.Set();
            _tray.Visible = false;
            _tray.Dispose();
            _popup.Dispose();
            if (_icon != null)
                _icon.Dispose();
            _signal.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0)
            {
                NativeMethods.AttachConsole(-1);
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--status")
                {
                    var displays = MonitorApi.GetAllActiveDisplays();
                    Console.WriteLine("Active Displays: " + displays.Count);
                    foreach (var d in displays)
                    {
                        Console.WriteLine("  [" + d.Backend + "] " + d.DeviceName + " (" + d.Name + ") => " + d.Percent + "% (" + d.Current + " [" + d.Min + ".." + d.Max + "])");
                    }
                    return 0;
                }
                if (cmd == "--set" && args.Length >= 2)
                {
                    int val;
                    if (!int.TryParse(args[1], out val) || val < 0 || val > 100)
                    {
                        Console.WriteLine("Usage: BrightnessApplet.exe --set <0-100>");
                        return 1;
                    }
                    int updated = 0;
                    foreach (var d in MonitorApi.GetAllActiveDisplays())
                    {
                        if (MonitorApi.SetTargetBrightness(d, val))
                            updated++;
                    }
                    Console.WriteLine("Updated " + updated + " display(s) to " + val + "%.");
                    return updated > 0 ? 0 : 2;
                }
            }

            NativeMethods.SetProcessDPIAware();

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\BrightnessApplet", out createdNew))
            {
                if (!createdNew)
                    return 0;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new AppletContext());
            }
            return 0;
        }
    }
}
