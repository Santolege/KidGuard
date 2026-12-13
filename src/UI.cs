using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

namespace KidGuard
{
    // ================================================================= оформление
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(244, 246, 250);
        public static readonly Color Side = Color.FromArgb(28, 43, 66);
        public static readonly Color SideHover = Color.FromArgb(44, 64, 94);
        public static readonly Color Accent = Color.FromArgb(0, 103, 192);
        public static readonly Color Text = Color.FromArgb(28, 28, 30);
        public static readonly Color Muted = Color.FromArgb(96, 104, 116);
        public static readonly Color Green = Color.FromArgb(16, 124, 16);
        public static readonly Color GreenBg = Color.FromArgb(222, 244, 220);
        public static readonly Color Red = Color.FromArgb(196, 43, 28);
        public static readonly Color RedBg = Color.FromArgb(253, 231, 233);
        public static readonly Color Orange = Color.FromArgb(157, 93, 0);
        public static readonly Color OrangeBg = Color.FromArgb(255, 244, 206);
        public static readonly Color Light = Color.FromArgb(228, 233, 241);

        static float scale = -1;
        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        static Icon icon;

        public static float Scale
        {
            get
            {
                if (scale < 0)
                {
                    try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f; }
                    catch { scale = 1; }
                }
                return scale;
            }
        }

        public static int S(int px) { return (int)Math.Round(px * Scale); }

        public static Font F(float size, FontStyle style = FontStyle.Regular)
        {
            string key = size + "|" + style;
            Font f;
            if (!Fonts.TryGetValue(key, out f)) { f = new Font("Segoe UI", size, style); Fonts[key] = f; }
            return f;
        }

        public static Font Base { get { return F(11); } }

        public static Label Title(string t)
        {
            return new Label { Text = t, UseMnemonic = false, Font = F(20, FontStyle.Bold), ForeColor = Text, AutoSize = true, Margin = new Padding(0, 0, 0, S(6)) };
        }

        public static Label H2(string t)
        {
            return new Label { Text = t, UseMnemonic = false, Font = F(13, FontStyle.Bold), ForeColor = Text, AutoSize = true, Margin = new Padding(0, S(14), 0, S(6)) };
        }

        public static Label Para(string t, int maxWidth, Color? color = null, float size = 11)
        {
            return new Label
            {
                Text = t,
                UseMnemonic = false,
                Font = F(size),
                ForeColor = color ?? Text,
                AutoSize = true,
                MaximumSize = new Size(S(maxWidth), 0),
                Margin = new Padding(0, 0, 0, S(8))
            };
        }

        public static Label Hint(string t, int maxWidth = 900) { return Para(t, maxWidth, Muted, 10.5f); }

        public static Button Btn(string text, Color back, Color fore)
        {
            var b = new Button
            {
                Text = text,
                BackColor = back,
                ForeColor = fore,
                FlatStyle = FlatStyle.Flat,
                Font = Base,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(S(10), S(5), S(10), S(5)),
                Margin = new Padding(0, 0, S(10), S(10)),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.15f);
            if (back.GetBrightness() > 0.8f) b.FlatAppearance.MouseOverBackColor = ControlPaint.Dark(back, 0.05f);
            return b;
        }

        public static Button Primary(string t) { return Btn(t, Accent, Color.White); }
        public static Button Secondary(string t) { return Btn(t, Light, Text); }
        public static Button Danger(string t) { return Btn(t, Red, Color.White); }
        public static Button Success(string t) { return Btn(t, Green, Color.White); }

        public static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                Margin = new Padding(0, S(4), 0, S(4)),
                Dock = DockStyle.Fill
            };
        }

        public static FlowLayoutPanel Column()
        {
            return new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
        }

        public static ListView List(string[] cols, int[] widths)
        {
            var lv = new ListView
            {
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false,
                Font = Base,
                BorderStyle = BorderStyle.FixedSingle,
                Dock = DockStyle.Fill,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                SmallImageList = new ImageList { ImageSize = new Size(1, S(34)) }
            };
            for (int i = 0; i < cols.Length; i++) lv.Columns.Add(cols[i], S(widths[i]));
            lv.Resize += delegate { StretchLast(lv); };
            return lv;
        }

        public static void StretchLast(ListView lv)
        {
            if (lv.Columns.Count == 0) return;
            int sum = 0;
            for (int i = 0; i < lv.Columns.Count - 1; i++) sum += lv.Columns[i].Width;
            int w = lv.ClientSize.Width - sum - 2;
            if (w > S(120)) lv.Columns[lv.Columns.Count - 1].Width = w;
        }

        /// <summary>Стандартная раскладка страницы: заголовок, пояснение, кнопки, основная часть.</summary>
        public static TableLayoutPanel Page(string title, string hint, Control toolbar, Control main)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Bg };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Controls.Add(Title(title), 0, 0);
            t.Controls.Add(Hint(hint, 980), 0, 1);
            if (toolbar != null) t.Controls.Add(toolbar, 0, 2);
            if (main != null) { main.Dock = DockStyle.Fill; t.Controls.Add(main, 0, 3); }
            return t;
        }

        public static Panel Card(Color back, int width, params Control[] content)
        {
            var col = Column();
            col.BackColor = back;
            col.Padding = new Padding(S(20), S(16), S(20), S(10));
            col.MinimumSize = new Size(S(width), 0);
            col.Margin = new Padding(0, 0, 0, S(14));
            foreach (Control c in content) col.Controls.Add(c);
            return col;
        }

        public static void Info(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, L.T("KidGuard Parental Control", "Родительский контроль", "Батьківський контроль"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public static void Error(IWin32Window owner, string text)
        {
            MessageBox.Show(owner, text, L.T("KidGuard Parental Control", "Родительский контроль", "Батьківський контроль"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static bool Ask(IWin32Window owner, string text)
        {
            return MessageBox.Show(owner, text, L.T("KidGuard Parental Control", "Родительский контроль", "Батьківський контроль"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        /// <summary>Значок-щит, рисуется программно.</summary>
        public static Icon AppIcon
        {
            get
            {
                if (icon != null) return icon;
                try
                {
                    Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    if (exeIcon != null) { icon = exeIcon; return icon; }
                }
                catch { }
                using (var bmp = new Bitmap(64, 64))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);
                        var path = new GraphicsPath();
                        path.AddLines(new[] { new Point(32, 3), new Point(58, 12), new Point(56, 34) });
                        path.AddBezier(new Point(56, 34), new Point(53, 48), new Point(44, 56), new Point(32, 62));
                        path.AddBezier(new Point(32, 62), new Point(20, 56), new Point(11, 48), new Point(8, 34));
                        path.AddLines(new[] { new Point(8, 34), new Point(6, 12) });
                        path.CloseFigure();
                        using (var br = new LinearGradientBrush(new Rectangle(0, 0, 64, 64), Color.FromArgb(0, 140, 230), Color.FromArgb(0, 80, 160), 90f))
                            g.FillPath(br, path);
                        using (var pen = new Pen(Color.White, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(pen, new[] { new Point(20, 33), new Point(29, 42), new Point(45, 23) });
                    }
                    icon = Icon.FromHandle(bmp.GetHicon());
                }
                return icon;
            }
        }
    }

    public static class Texts
    {
        public static string Mode(AppMode m)
        {
            switch (m)
            {
                case AppMode.Blocked: return L.T("⛔ Always blocked", "⛔ Запрещено всегда", "⛔ Заборонено завжди");
                case AppMode.Schedule: return L.T("🕒 Scheduled only", "🕒 Только в игровое время", "🕒 Лише в ігровий час");
                default: return L.T("✅ Always allowed", "✅ Разрешено всегда", "✅ Дозволено завжди");
            }
        }

        public static string Site(SiteMode m)
        {
            return m == SiteMode.Blocked ? L.T("⛔ Always blocked", "⛔ Заблокирован всегда", "⛔ Заблоковано завжди") : L.T("🕒 Scheduled only", "🕒 Только в игровое время", "🕒 Лише в ігровий час");
        }

        public static Color ModeBack(AppMode m)
        {
            return m == AppMode.Blocked ? Theme.RedBg : m == AppMode.Schedule ? Theme.OrangeBg : Theme.GreenBg;
        }
    }

    /// <summary>Базовое окно-диалог.</summary>
    public class DialogBase : Form
    {
        public DialogBase(string title)
        {
            Text = title;
            Font = Theme.Base;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(Theme.S(22));
            Icon = Theme.AppIcon;
        }
    }

    // ================================================================= запуск интерфейса
    public static class Gui
    {
        public static bool IsAdmin()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        public static int Run()
        {
            if (!Paths.Demo && !IsAdmin())
            {
                // Панель управления требует прав администратора (Windows спросит пароль администратора)
                try { Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" }); }
                catch { }
                return 0;
            }
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("Произошла ошибка:\n" + e.Exception.Message, "Родительский контроль", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            bool created;
            using (var single = new Mutex(true, "KidGuardPanelSingleInstance", out created))
            {
                if (!created) return 0;

                if (!Paths.Demo && !Installer.IsInstalled())
                {
                    var setup = new SetupForm();
                    Application.Run(setup);
                    if (!setup.Done) return 0;
                }
                else
                {
                    Config cfg = ConfigStore.Read();
                    if (string.IsNullOrEmpty(cfg.PasswordHash))
                    {
                        using (var f = new ChangePasswordForm(true)) if (f.ShowDialog() != DialogResult.OK) return 0;
                    }
                    else
                    {
                        using (var login = new LoginForm()) if (login.ShowDialog() != DialogResult.OK) return 0;
                    }
                    if (!Paths.Demo && !Installer.IsRunning()) { try { Installer.StartService(); } catch { } }
                }
                Application.Run(new MainForm());
            }
            return 0;
        }
    }

    // ================================================================= вход по паролю
    public class LoginForm : DialogBase
    {
        readonly TextBox pwd;
        readonly Label error;
        int attempts;
        DateTime lockedUntil;

        public LoginForm() : base(L.T("KidGuard — Parent Sign In", "Родительский контроль — вход", "Батьківський контроль — вхід"))
        {
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            var col = Theme.Column();
            col.Controls.Add(new PictureBox { Image = Theme.AppIcon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(Theme.S(56), Theme.S(56)), Margin = new Padding(0, 0, 0, Theme.S(8)) });
            col.Controls.Add(Theme.Title(L.T("Parent Sign In", "Вход для родителей", "Вхід для батьків")));
            col.Controls.Add(Theme.Hint(L.T("Enter the parent password created during installation.", "Введите пароль, который вы придумали при установке программы.", "Введіть пароль, який ви створили під час встановлення програми."), 420));
            pwd = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(420), Font = Theme.F(14), Margin = new Padding(0, Theme.S(6), 0, Theme.S(6)) };
            col.Controls.Add(pwd);
            error = new Label { ForeColor = Theme.Red, AutoSize = true, MaximumSize = new Size(Theme.S(420), 0), Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(error);
            var row = Theme.Row();
            Button ok = Theme.Primary(L.T("Sign In", "Войти", "Увійти"));
            Button cancel = Theme.Secondary(L.T("Cancel", "Отмена", "Скасувати"));
            ok.Click += delegate { TryLogin(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok);
            row.Controls.Add(cancel);
            col.Controls.Add(row);
            Controls.Add(col);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        void TryLogin()
        {
            if (DateTime.Now < lockedUntil)
            {
                error.Text = L.T("Too many attempts. Wait ", "Слишком много попыток. Подождите ", "Забагато спроб. Зачекайте ") + (int)(lockedUntil - DateTime.Now).TotalSeconds + L.T(" sec.", " сек.", " сек.");
                return;
            }
            if (Password.Check(ConfigStore.Read(), pwd.Text)) { DialogResult = DialogResult.OK; return; }
            attempts++;
            pwd.SelectAll();
            pwd.Focus();
            if (attempts >= 5)
            {
                lockedUntil = DateTime.Now.AddSeconds(60);
                attempts = 0;
                Journal.Write(Environment.UserName, "Несколько неудачных попыток войти в панель родителя");
                error.Text = L.T("Wrong password. Locked for 1 minute.", "Неверный пароль. Вход заблокирован на 1 минуту.", "Неправильний пароль. Вхід заблоковано на 1 хвилину.");
            }
            else error.Text = L.T("Wrong password. Try again.", "Неверный пароль. Попробуйте ещё раз.", "Неправильний пароль. Спробуйте ще раз.");
        }
    }

    // ================================================================= первоначальная установка
    public class SetupForm : Form
    {
        public bool Done;
        readonly TextBox pwd1, pwd2;
        readonly CheckedListBox users;
        readonly CheckBox popular;
        readonly Label status, adminWarn;
        readonly Button install;
        readonly List<UserAccount> accounts;

        public SetupForm()
        {
            Text = L.T("KidGuard Parental Control — Setup", "Родительский контроль KidGuard — установка", "Батьківський контроль KidGuard — встановлення");
            Icon = Theme.AppIcon;
            Font = Theme.Base;
            BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.S(780), Theme.S(840));
            MinimumSize = new Size(Theme.S(700), Theme.S(600));

            var col = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                Padding = new Padding(Theme.S(30), Theme.S(24), Theme.S(30), Theme.S(20))
            };
            Controls.Add(col);
            const int W = 690;

            var langRow = Theme.Row(); langRow.Dock = DockStyle.None;
            foreach (var pair in new[] { new[] { "en", "English" }, new[] { "ru", "Русский" }, new[] { "uk", "Українська" } })
            {
                string code = pair[0];
                Button lb = L.Code == code ? Theme.Primary(pair[1]) : Theme.Secondary(pair[1]);
                lb.Font = Theme.F(9.5f);
                lb.Click += delegate { L.Override = code; Controls.Clear(); var nf = new SetupForm(); Done = false; Hide(); nf.ShowDialog(); Done = nf.Done; Close(); };
                langRow.Controls.Add(lb);
            }
            col.Controls.Add(langRow);

            col.Controls.Add(Theme.Title(L.T("Welcome! 👋", "Добро пожаловать! 👋", "Вітаємо! 👋")));
            col.Controls.Add(Theme.Para(L.T(
                "KidGuard helps you control which games and gaming websites your child can use and when. Setup takes 1 minute and everything can be changed later.",
                "Эта программа поможет контролировать, в какие игры и на каких игровых сайтах играет ребёнок, и когда. Настройка займёт 1 минуту. Всё можно будет изменить позже.",
                "Ця програма допоможе контролювати, в які ігри та на яких ігрових сайтах грає дитина і коли. Налаштування займе 1 хвилину. Усе можна змінити пізніше."), W));

            col.Controls.Add(Theme.H2(L.T("Step 1. Create a parent password", "Шаг 1. Придумайте пароль родителя", "Крок 1. Створіть пароль батьків")));
            col.Controls.Add(Theme.Hint(L.T("Required to open settings or uninstall KidGuard. Do not share it with your child.", "Пароль нужен, чтобы открыть настройки или удалить программу. Не сообщайте его ребёнку.", "Потрібен для входу в налаштування або видалення програми. Не повідомляйте його дитині."), W));
            col.Controls.Add(new Label { Text = L.T("Password:", "Пароль:", "Пароль:"), AutoSize = true });
            pwd1 = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(360), Font = Theme.F(13), Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(pwd1);
            col.Controls.Add(new Label { Text = L.T("Confirm password:", "Повторите пароль:", "Повторіть пароль:"), AutoSize = true });
            pwd2 = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(360), Font = Theme.F(13), Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(pwd2);

            col.Controls.Add(Theme.H2(L.T("Step 2. Select your child's Windows account(s)", "Шаг 2. Отметьте учётные записи ребёнка", "Крок 2. Позначте облікові записи дитини")));
            col.Controls.Add(Theme.Hint(L.T("Restrictions apply only to checked Windows accounts. Do not check your own account.", "Контроль будет действовать только для отмеченных пользователей Windows. Вашу учётную запись отмечать не нужно.", "Контроль діятиме лише для позначених користувачів Windows. Свій обліковий запис позначати не потрібно."), W));
            users = new CheckedListBox { Width = Theme.S(W), Height = Theme.S(130), CheckOnClick = true, Font = Theme.F(12), BorderStyle = BorderStyle.FixedSingle };
            accounts = Accounts.List();
            var candidates = accounts.Where(a => !a.IsCurrent && !a.IsAdmin).ToList();
            foreach (UserAccount a in accounts) users.Items.Add(a, candidates.Count == 1 && candidates[0] == a);
            users.ItemCheck += delegate { BeginInvoke((MethodInvoker)UpdateAdminWarning); };
            col.Controls.Add(users);
            adminWarn = Theme.Para("", W, Theme.Orange, 10.5f);
            col.Controls.Add(adminWarn);

            col.Controls.Add(Theme.H2(L.T("Step 3. Ready-made gaming lists", "Шаг 3. Готовые списки", "Крок 3. Готові списки")));
            popular = new CheckBox
            {
                Text = L.T("Add popular games & 246 gaming websites (Steam, Roblox, Minecraft, Fortnite, etc.)",
                           "Добавить популярные игры и игровые сайты (Steam, Roblox, Minecraft, Fortnite и др.)",
                           "Додати популярні ігри та 246 ігрових сайтів (Steam, Roblox, Minecraft, Fortnite та ін.)"),
                Checked = true,
                AutoSize = true,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 0, Theme.S(2))
            };
            col.Controls.Add(popular);
            Label popHint = Theme.Hint(L.T("Allowed during play hours by default: Weekdays 17:00–19:00, Weekends 11:00–19:00. Editable anytime.",
                                           "Они будут разрешены только в игровое время: по будням 17:00–19:00, в выходные 11:00–19:00. Расписание и списки можно изменить позже.",
                                           "Дозволені в ігровий час: будні 17:00–19:00, вихідні 11:00–19:00. Розклад і списки можна змінити пізніше."), W - 24);
            popHint.Margin = new Padding(Theme.S(22), 0, 0, Theme.S(14));
            col.Controls.Add(popHint);

            install = Theme.Success(L.T("✅  Install & Enable Protection", "✅  Установить и включить защиту", "✅  Встановити та увімкнути захист"));
            install.Font = Theme.F(13, FontStyle.Bold);
            install.Click += delegate { DoInstall(); };
            col.Controls.Add(install);
            status = Theme.Para("", W, Theme.Muted);
            col.Controls.Add(status);
            UpdateAdminWarning();
        }

        void UpdateAdminWarning()
        {
            var admins = users.CheckedItems.Cast<UserAccount>().Where(a => a.IsAdmin).Select(a => a.Name).ToList();
            adminWarn.Text = admins.Count == 0 ? "" :
                "⚠ Учётная запись «" + string.Join("», «", admins) + "» имеет права администратора. Ребёнок с такими правами сможет обойти защиту. " +
                "Рекомендуем сделать её «Стандартной»: Параметры Windows → Учётные записи → Семья и другие пользователи.";
        }

        void DoInstall()
        {
            if (pwd1.Text.Length < 4) { Theme.Error(this, "Пароль должен быть не короче 4 символов."); pwd1.Focus(); return; }
            if (pwd1.Text != pwd2.Text) { Theme.Error(this, "Пароли не совпадают. Введите пароль ещё раз."); pwd2.Focus(); return; }
            if (users.CheckedItems.Count == 0) { Theme.Error(this, "Отметьте хотя бы одну учётную запись ребёнка."); return; }
            if (users.CheckedItems.Cast<UserAccount>().Any(a => a.IsCurrent) &&
                !Theme.Ask(this, "Вы отметили свою учётную запись — ограничения будут действовать и для вас. Продолжить?")) return;

            var cfg = new Config();
            cfg.Language = L.Code;
            Password.Set(cfg, pwd1.Text);
            foreach (UserAccount a in users.CheckedItems) cfg.ControlledSids.Add(a.Sid);
            cfg.Schedule.Add(new TimeSlot { DaysMask = 0x1F, FromMin = 17 * 60, ToMin = 19 * 60 });
            cfg.Schedule.Add(new TimeSlot { DaysMask = 0x60, FromMin = 11 * 60, ToMin = 19 * 60 });
            if (popular.Checked)
            {
                foreach (CatalogGame g in Catalog.Games) cfg.Apps.Add(g.ToRule(AppMode.Schedule));
                cfg.GamingSitesPackMode = AppMode.Schedule;
            }
            else cfg.GamingSitesPackMode = AppMode.Allowed;

            install.Enabled = false;
            UseWaitCursor = true;
            var t = new Thread(delegate()
            {
                string err = null;
                try { Installer.Install(cfg, msg => BeginInvoke((MethodInvoker)delegate { status.Text = msg; })); }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate
                {
                    UseWaitCursor = false;
                    if (err != null)
                    {
                        install.Enabled = true;
                        status.Text = "";
                        Theme.Error(this, "Не удалось установить программу:\n" + err);
                        return;
                    }
                    Done = true;
                    Theme.Info(this, "Готово! Защита включена и будет работать постоянно, даже после перезагрузки.\n\n" +
                                     "Открыть настройки можно ярлыком «Родительский контроль KidGuard» на рабочем столе или в меню «Пуск».");
                    Close();
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
