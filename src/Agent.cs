using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace KidGuard
{
    /// <summary>
    /// Помощник, работающий в сеансе ребёнка: анализирует нажатия W, A, S, D
    /// (не записывает, что именно печатается — считает только частоту и длительность нажатий)
    /// и показывает уведомления. Запускается и перезапускается службой.
    /// </summary>
    public static class AgentProgram
    {
        public static void Run()
        {
            bool created;
            using (var m = new Mutex(true, @"Local\KidGuardAgentMutex", out created))
            {
                if (!created) return;
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.Run(new AgentContext());
            }
        }
    }

    public class AgentContext : ApplicationContext
    {
        class KeyEv { public long T; public int Vk; public bool Wasd; public int Hold = -1; }

        // пороги: [низкая, средняя, высокая] чувствительность
        static readonly int[] MinWasd = { 22, 14, 9 };
        static readonly int[] MinHoldMs = { 10000, 6000, 3500 };
        static readonly int[] MinLongHolds = { 8, 5, 3 };
        static readonly double[] MinShare = { 0.75, 0.65, 0.55 };
        const int WindowMs = 20000;

        readonly Form invoker;
        readonly Native.LowLevelKeyboardProc proc;
        readonly IntPtr hook;
        readonly System.Threading.Timer poll;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly bool[] down = new bool[256];
        readonly long[] downAt = new long[256];
        readonly List<KeyEv> evs = new List<KeyEv>();
        readonly Dictionary<int, long> cooldown = new Dictionary<int, long>();
        readonly int myPid;
        int curPid;
        IntPtr curHwnd;
        int polling;
        volatile bool wasdOn = true;
        volatile int sens = 1;
        volatile bool detecting;

        public AgentContext()
        {
            myPid = Native.GetCurrentProcessId();
            invoker = new Form();
            IntPtr force = invoker.Handle;
            proc = HookProc;
            hook = Native.SetWindowsHookEx(13 /*WH_KEYBOARD_LL*/, proc, Marshal.GetHINSTANCE(typeof(AgentContext).Module), 0);
            poll = new System.Threading.Timer(Poll, null, 1000, 1000);
        }

        protected override void Dispose(bool disposing)
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            poll.Dispose();
            base.Dispose(disposing);
        }

        // ------------------------------------------------ опрос службы
        void Poll(object state)
        {
            if (Interlocked.Exchange(ref polling, 1) == 1) return;
            try
            {
                string r = PipeClient.Send("POLL", 2000);
                if (r == null || !r.StartsWith("OK")) return;
                string[] p = r.Split('\t');
                wasdOn = p.Length > 1 && p[1] == "1";
                int s;
                if (p.Length > 2 && int.TryParse(p[2], out s)) sens = Math.Max(0, Math.Min(2, s));
                if (p.Length > 3 && p[3].Length > 0) ShowToast(p[3]);
                if (p.Length > 4 && p[4] == "1")
                {
                    string b64 = ScreenCapture.CaptureJpegBase64(1280, 65L);
                    if (!string.IsNullOrEmpty(b64)) PipeClient.Send("SHOTDATA\t" + b64, 5000);
                }
            }
            catch { }
            finally { Interlocked.Exchange(ref polling, 0); }
        }

        void ShowToast(string text)
        {
            try { invoker.BeginInvoke((MethodInvoker)delegate { new ToastForm(text).Show(); }); } catch { }
        }

        // ------------------------------------------------ перехват клавиатуры
        IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0)
                {
                    var k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    bool isDown = msg == 0x100 || msg == 0x104;
                    bool isUp = msg == 0x101 || msg == 0x105;
                    if ((k.flags & 0x10) == 0) OnKey(k.vkCode & 0xFF, isDown, isUp);  // игнорируем программные нажатия
                }
            }
            catch { }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }

        static bool IsWasd(int vk) { return vk == 0x57 || vk == 0x41 || vk == 0x53 || vk == 0x44; }
        static bool IsLetter(int vk) { return vk >= 0x41 && vk <= 0x5A; }

        void OnKey(int vk, bool isDown, bool isUp)
        {
            long now = clock.ElapsedMilliseconds;
            if (isDown)
            {
                if (down[vk]) return;          // автоповтор при удержании
                down[vk] = true;
                downAt[vk] = now;
                if (!wasdOn || !IsLetter(vk)) return;
                IntPtr hwnd = Native.GetForegroundWindow();
                int pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != curPid || hwnd != curHwnd) { evs.Clear(); curPid = pid; curHwnd = hwnd; }
                evs.Add(new KeyEv { T = now, Vk = vk, Wasd = IsWasd(vk) });
            }
            else if (isUp)
            {
                if (!down[vk]) return;
                down[vk] = false;
                if (!wasdOn || !IsWasd(vk)) return;
                int hold = (int)(now - downAt[vk]);
                for (int i = evs.Count - 1; i >= 0; i--)
                    if (evs[i].Vk == vk && evs[i].Hold < 0) { evs[i].Hold = hold; break; }
                Evaluate(now);
            }
        }

        void Evaluate(long now)
        {
            evs.RemoveAll(e => now - e.T > WindowMs);
            if (curPid == 0 || curPid == myPid) return;
            int w = 0, other = 0, longHolds = 0;
            long holdSum = 0;
            foreach (KeyEv e in evs)
            {
                if (e.Wasd)
                {
                    w++;
                    if (e.Hold > 0) { holdSum += e.Hold; if (e.Hold >= 250) longHolds++; }
                }
                else other++;
            }
            int s = sens;
            if (w >= MinWasd[s] && holdSum >= MinHoldMs[s] && longHolds >= MinLongHolds[s] && w / (double)(w + other) >= MinShare[s])
                Trigger(curPid, curHwnd, now);
        }

        void Trigger(int pid, IntPtr hwnd, long now)
        {
            evs.Clear();
            long until;
            if (cooldown.TryGetValue(pid, out until) && now < until) return;
            if (detecting) return;
            cooldown[pid] = now + 30000;
            detecting = true;

            var sb = new StringBuilder(512);
            Native.GetWindowText(hwnd, sb, 512);
            string title = sb.ToString();

            var t = new Thread(delegate()
            {
                try
                {
                    string exe = "";
                    try { using (Process p = Process.GetProcessById(pid)) exe = p.ProcessName + ".exe"; } catch { }
                    string url = Util.Browsers.Contains(exe) ? (BrowserUrl.TryGet(hwnd) ?? "") : "";
                    string r = PipeClient.Send("DETECT\t" + pid + "\t" + Util.Clean(url) + "\t" + Util.Clean(title), 3000);
                    if (r == null) return;
                    string[] parts = r.Split('\t');
                    string msg = parts.Length > 1 ? parts[1] : "";
                    if (parts[0] == "CLOSETAB") invoker.BeginInvoke((MethodInvoker)delegate { CloseTab(hwnd); });
                    if (parts[0] == "IGNORE")
                        invoker.BeginInvoke((MethodInvoker)delegate { cooldown[pid] = clock.ElapsedMilliseconds + 10 * 60000; });
                    if (msg.Length > 0) ShowToast(msg);
                }
                catch { }
                finally { detecting = false; }
            });
            t.IsBackground = true;
            t.Start();
        }

        static void CloseTab(IntPtr hwnd)
        {
            if (Native.GetForegroundWindow() != hwnd) return;
            Native.keybd_event(0x11, 0, 0, IntPtr.Zero);       // Ctrl
            Native.keybd_event(0x57, 0, 0, IntPtr.Zero);       // W
            Native.keybd_event(0x57, 0, 2, IntPtr.Zero);
            Native.keybd_event(0x11, 0, 2, IntPtr.Zero);
        }
    }

    public static class ScreenCapture
    {
        public static string CaptureJpegBase64(int maxWidth = 1280, long quality = 65L)
        {
            try
            {
                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                if (bounds.Width <= 0 || bounds.Height <= 0) return null;
                using (var full = new Bitmap(bounds.Width, bounds.Height))
                {
                    using (Graphics g = Graphics.FromImage(full))
                        g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);

                    Bitmap toSave = full;
                    Bitmap resized = null;
                    if (full.Width > maxWidth)
                    {
                        int h = (int)Math.Round(full.Height * (maxWidth / (double)full.Width));
                        resized = new Bitmap(maxWidth, h);
                        using (Graphics g = Graphics.FromImage(resized))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(full, 0, 0, maxWidth, h);
                        }
                        toSave = resized;
                    }
                    try
                    {
                        ImageCodecInfo jpg = null;
                        foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                            if (c.MimeType == "image/jpeg") { jpg = c; break; }
                        using (var ms = new MemoryStream())
                        {
                            if (jpg != null)
                            {
                                using (var ep = new EncoderParameters(1))
                                {
                                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                                    toSave.Save(ms, jpg, ep);
                                }
                            }
                            else toSave.Save(ms, ImageFormat.Jpeg);
                            return Convert.ToBase64String(ms.ToArray());
                        }
                    }
                    finally { if (resized != null) resized.Dispose(); }
                }
            }
            catch { return null; }
        }
    }

    /// <summary>Чтение адреса открытой страницы из адресной строки браузера (UI Automation).</summary>
    public static class BrowserUrl
    {
        public static string TryGet(IntPtr hwnd)
        {
            string result = null;
            var t = new Thread(delegate()
            {
                try
                {
                    AutomationElement root = AutomationElement.FromHandle(hwnd);
                    AutomationElement el = root.FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                    object pat;
                    if (el != null && el.TryGetCurrentPattern(ValuePattern.Pattern, out pat))
                        result = ((ValuePattern)pat).Current.Value;
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
            t.Join(4000);
            return result;
        }
    }

    /// <summary>Всплывающее уведомление для ребёнка в правом нижнем углу.</summary>
    public class ToastForm : Form
    {
        public ToastForm(string text)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(28, 43, 66);
            Padding = new Padding(Theme.S(18));
            Width = Theme.S(440);

            var title = new Label
            {
                Text = "🛡  Родительский контроль",
                ForeColor = Color.FromArgb(140, 200, 255),
                Font = Theme.F(11, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(Theme.S(18), Theme.S(14))
            };
            var body = new Label
            {
                Text = text,
                ForeColor = Color.White,
                Font = Theme.F(12),
                AutoSize = true,
                MaximumSize = new Size(Theme.S(400), 0),
                Location = new Point(Theme.S(18), Theme.S(44))
            };
            Controls.Add(title);
            Controls.Add(body);
            Height = body.PreferredSize.Height + Theme.S(64);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Theme.S(16), wa.Bottom - Height - Theme.S(16));

            EventHandler close = delegate { Close(); };
            Click += close; title.Click += close; body.Click += close;
            var timer = new System.Windows.Forms.Timer { Interval = 8000 };
            timer.Tick += delegate { timer.Stop(); Close(); };
            timer.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000008 | 0x00000080;  // NOACTIVATE | TOPMOST | TOOLWINDOW
                return cp;
            }
        }
    }
}
