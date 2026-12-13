using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace KidGuard
{
    public class AdminStoreData
    {
        public string Language = "";
        public List<ManagedDevice> Devices = new List<ManagedDevice>();
    }

    public static class AdminStore
    {
        static readonly XmlSerializer Ser = new XmlSerializer(typeof(AdminStoreData));
        public static string Dir
        {
            get
            {
                string d = Environment.GetEnvironmentVariable("KIDGUARD_ADMIN_DEMO_DIR");
                if (!Util.Empty(d)) return d;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KidGuardAdmin");
            }
        }
        static string FilePath { get { return Path.Combine(Dir, "devices.xml"); } }

        public static AdminStoreData LoadData()
        {
            try
            {
                if (!File.Exists(FilePath)) return new AdminStoreData();
                using (var s = File.OpenRead(FilePath))
                {
                    var d = (AdminStoreData)Ser.Deserialize(s);
                    if (d == null) d = new AdminStoreData();
                    if (d.Devices == null) d.Devices = new List<ManagedDevice>();
                    return d;
                }
            }
            catch { return new AdminStoreData(); }
        }

        public static List<ManagedDevice> Load() { return LoadData().Devices; }

        public static void Save(List<ManagedDevice> list, string lang = null)
        {
            Directory.CreateDirectory(Dir);
            string curLang = lang ?? L.Override ?? LoadData().Language ?? "";
            using (var s = File.Create(FilePath)) Ser.Serialize(s, new AdminStoreData { Language = curLang, Devices = list });
        }
    }

    static class AdminProgram
    {
        [STAThread]
        static int Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length >= 2 && args[0].Equals("/demo", StringComparison.OrdinalIgnoreCase))
            {
                Environment.SetEnvironmentVariable("KIDGUARD_ADMIN_DEMO_DIR", Path.GetFullPath(args[1]));
                string outPng = args.Length > 2 ? args[2] : Path.Combine(args[1], "admin.png");
                return RunDemo(outPng);
            }
            Application.Run(new AdminMainForm());
            return 0;
        }

        static int RunDemo(string outPng)
        {
            var dev = new ManagedDevice
            {
                DeviceId = "demo-pc-1", Name = L.T("Alex's PC", "Компьютер Миши", "Комп’ютер Максима"), LanUrl = "http://192.168.1.42:18455",
                RelayUrl = "https://relay.kidguard.local", ClientId = "adm1", AuthToken = "tok", AesKey = E2ee.NewKeyBase64(),
                Role = "superadmin", LastSync = DateTime.Now, LastTransport = "Wi-Fi / LAN"
            };
            var dev2 = new ManagedDevice
            {
                DeviceId = "demo-pc-2", Name = L.T("Emma's Laptop", "Ноутбук Ани", "Ноутбук Софії"), LanUrl = "http://192.168.1.55:18455",
                RelayUrl = "https://relay.kidguard.local", ClientId = "adm2", AuthToken = "tok", AesKey = E2ee.NewKeyBase64(),
                Role = "superadmin", LastSync = DateTime.Now.AddMinutes(-12), LastTransport = L.T("Internet", "Интернет", "Інтернет")
            };
            AdminStore.Save(new List<ManagedDevice> { dev, dev2 });

            var f = new AdminMainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false };
            var st = new RemoteStateDto
            {
                ok = true, deviceId = dev.DeviceId, deviceName = dev.Name, version = Paths.Version, role = "superadmin",
                paused = false, gameTimeNow = false, sitesAllowedNow = false, gamingSitesPackMode = 1,
                wasdEnabled = true, wasdSensitivity = 1, detectAction = 0, detectedMode = 0, blockDoh = true, warnBeforeEnd = true,
                relayUrl = dev.RelayUrl, lanPort = 18455,
                controlledUsers = new List<string> { L.T("Alex", "Миша", "Максим") },
                apps = Catalog.Games.Take(6).Select(g => DtoMapper.ToDto(g.ToRule(AppMode.Schedule))).ToList(),
                sites = new List<SiteRuleDto> { new SiteRuleDto { domain = "krunker.io", mode = 0, autoDetected = true } },
                schedule = new List<TimeSlotDto>
                {
                    new TimeSlotDto { daysMask = 0x03, fromMin = 9 * 60, toMin = 18 * 60, isBlock = true, target = 0 },
                    new TimeSlotDto { daysMask = 0x1F, fromMin = 17 * 60, toMin = 19 * 60, isBlock = false, target = 0 }
                },
                journal = new List<JournalDto>
                {
                    new JournalDto { time = "13.12 18:10", user = "Миша", text = "Обнаружена игра «Rust» по клавишам WASD. Закрыта и заблокирована" }
                },
                pairedClients = new List<PairedClientDto>
                {
                    new PairedClientDto { clientId = "adm1", name = "Суперадминистратор (Windows)", role = "superadmin", pairedAt = "13.12.2026 10:00", lastSync = "13.12.2026 18:30" },
                    new PairedClientDto { clientId = "p1", name = "Телефон мамы (Android)", role = "parent", pairedAt = "13.12.2026 10:05", lastSync = "13.12.2026 17:45" }
                }
            };
            f.Show();
            f.InjectDemoState(dev.DeviceId, st);
            for (int i = 0; i < 6; i++) { Application.DoEvents(); Thread.Sleep(40); }
            Directory.CreateDirectory(Path.GetDirectoryName(outPng));
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(outPng, ImageFormat.Png);
            }
            f.Close();
            return 0;
        }
    }

    // ================================================================= Главное окно Суперадминистратора
    public class AdminMainForm : Form
    {
        readonly List<ManagedDevice> devices;
        readonly Dictionary<string, RemoteStateDto> states = new Dictionary<string, RemoteStateDto>();
        readonly ListBox devList;
        readonly Panel rightPanel;
        readonly Label statusBar, lblBrand, lblSub, lblConn;
        readonly LinkLabel lblAbout;
        readonly Button bAdd, bSyncAll;
        readonly FlowLayoutPanel langBar;
        ManagedDevice selected;

        public AdminMainForm()
        {
            AdminStoreData storeData = AdminStore.LoadData();
            if (!Util.Empty(storeData.Language)) L.Override = storeData.Language;
            devices = storeData.Devices;

            Text = L.T("KidGuard Super-Admin — Remote Management Console", "KidGuard Суперадминистратор — удалённое управление всеми ПК", "KidGuard Суперадміністратор — віддалене керування всіма ПК");
            Icon = Theme.AppIcon;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1240), Theme.S(800));
            MinimumSize = new Size(Theme.S(1020), Theme.S(660));

            var side = new Panel { Dock = DockStyle.Left, Width = Theme.S(290), BackColor = Theme.Side, Padding = new Padding(Theme.S(14)) };
            rightPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(Theme.S(22), Theme.S(16), Theme.S(22), Theme.S(12)) };
            statusBar = new Label
            {
                Dock = DockStyle.Bottom, Height = Theme.S(32), BackColor = Color.FromArgb(232, 237, 245),
                ForeColor = Theme.Text, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.S(14), 0, 0, 0),
                Text = L.T("Ready. Select a PC on the left or pair a new one via QR code.", "Готово. Выберите компьютер слева или подключите новый по QR-коду.", "Готово. Оберіть комп’ютер ліворуч або підключіть новий за QR-кодом.")
            };
            Controls.Add(rightPanel);
            Controls.Add(side);
            Controls.Add(statusBar);

            var sideTop = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
            lblBrand = new Label { Text = L.T("🛡 Super-Admin", "🛡 Суперадмин", "🛡 Суперадмін"), ForeColor = Color.White, Font = Theme.F(17, FontStyle.Bold), AutoSize = true };
            lblSub = new Label { Text = L.T("Manage all KidGuard PCs", "Управление всеми ПК KidGuard", "Керування всіма ПК KidGuard"), ForeColor = Color.FromArgb(165, 185, 210), Font = Theme.F(9.5f), AutoSize = true, Margin = new Padding(0, 0, 0, Theme.S(14)) };
            sideTop.Controls.Add(lblBrand);
            sideTop.Controls.Add(lblSub);

            bAdd = Theme.Success(L.T("➕  Pair PC (QR)", "➕  Подключить ПК (QR)", "➕  Підключити ПК (QR)"));
            bAdd.Width = Theme.S(260);
            bAdd.AutoSize = false;
            bAdd.Height = Theme.S(42);
            bAdd.Click += delegate { AddDevice(); };
            sideTop.Controls.Add(bAdd);

            bSyncAll = Theme.Primary(L.T("🔄  Sync all PCs", "🔄  Синхронизировать все", "🔄  Синхронізувати всі"));
            bSyncAll.Width = Theme.S(260);
            bSyncAll.AutoSize = false;
            bSyncAll.Height = Theme.S(38);
            bSyncAll.Click += delegate { SyncAll(); };
            sideTop.Controls.Add(bSyncAll);

            lblConn = new Label { Text = L.T("Connected PCs:", "Подключённые компьютеры:", "Підключені комп’ютери:"), ForeColor = Color.FromArgb(190, 205, 225), Font = Theme.F(10), AutoSize = true, Margin = new Padding(0, Theme.S(10), 0, Theme.S(6)) };
            sideTop.Controls.Add(lblConn);

            langBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Height = Theme.S(36), Padding = new Padding(0, Theme.S(6), 0, 0), BackColor = Theme.Side };
            foreach (var lp in new[] { new[] { "en", "EN" }, new[] { "ru", "РУС" }, new[] { "uk", "УКР" } })
            {
                string code = lp[0];
                var lb = new Button
                {
                    Text = lp[1], FlatStyle = FlatStyle.Flat, Size = new Size(Theme.S(80), Theme.S(28)),
                    Font = Theme.F(9.5f, L.Code == code ? FontStyle.Bold : FontStyle.Regular),
                    BackColor = L.Code == code ? Theme.Accent : Theme.SideHover, ForeColor = Color.White,
                    Cursor = Cursors.Hand, Margin = new Padding(0, 0, Theme.S(6), 0), Tag = code
                };
                lb.FlatAppearance.BorderSize = 0;
                lb.Click += delegate { SwitchLanguage(code); };
                langBar.Controls.Add(lb);
            }

            devList = new ListBox
            {
                Dock = DockStyle.Fill, BackColor = Color.FromArgb(38, 56, 84), ForeColor = Color.White,
                BorderStyle = BorderStyle.None, Font = Theme.F(11), ItemHeight = Theme.S(44), DrawMode = DrawMode.OwnerDrawFixed
            };
            devList.DrawItem += DrawDeviceItem;
            devList.SelectedIndexChanged += delegate
            {
                if (devList.SelectedIndex >= 0 && devList.SelectedIndex < devices.Count)
                {
                    selected = devices[devList.SelectedIndex];
                    RenderSelected();
                }
            };
            lblAbout = new LinkLabel
            {
                Text = L.T("ℹ About · v", "ℹ О программе · v", "ℹ Про програму · v") + Paths.Version,
                LinkColor = Color.FromArgb(165, 195, 230),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(165, 195, 230),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = Theme.F(9.5f),
                AutoSize = true,
                Dock = DockStyle.Bottom,
                Padding = new Padding(Theme.S(2), Theme.S(6), 0, Theme.S(4))
            };
            lblAbout.LinkClicked += delegate { using (var ab = new AboutForm(true)) ab.ShowDialog(this); };

            side.Controls.Add(devList);
            side.Controls.Add(langBar);
            side.Controls.Add(lblAbout);
            side.Controls.Add(sideTop);

            ReloadDeviceList();
            if (devices.Count > 0) devList.SelectedIndex = 0;
            else RenderEmpty();
        }

        void SwitchLanguage(string code)
        {
            L.Override = code;
            AdminStore.Save(devices, code);
            Text = L.T("KidGuard Super-Admin — Remote Management Console", "KidGuard Суперадминистратор — удалённое управление всеми ПК", "KidGuard Суперадміністратор — віддалене керування всіма ПК");
            lblBrand.Text = L.T("🛡 Super-Admin", "🛡 Суперадмин", "🛡 Суперадмін");
            lblSub.Text = L.T("Manage all KidGuard PCs", "Управление всеми ПК KidGuard", "Керування всіма ПК KidGuard");
            bAdd.Text = L.T("➕  Pair PC (QR)", "➕  Подключить ПК (QR)", "➕  Підключити ПК (QR)");
            bSyncAll.Text = L.T("🔄  Sync all PCs", "🔄  Синхронизировать все", "🔄  Синхронізувати всі");
            lblConn.Text = L.T("Connected PCs:", "Подключённые компьютеры:", "Підключені комп’ютери:");
            lblAbout.Text = L.T("ℹ About · v", "ℹ О программе · v", "ℹ Про програму · v") + Paths.Version;
            statusBar.Text = L.T("Ready. Select a PC on the left or pair a new one via QR code.", "Готово. Выберите компьютер слева или подключите новый по QR-коду.", "Готово. Оберіть комп’ютер ліворуч або підключіть новий за QR-кодом.");
            foreach (Control b in langBar.Controls)
                if (b is Button && b.Tag is string)
                {
                    bool on = (string)b.Tag == code;
                    b.BackColor = on ? Theme.Accent : Theme.SideHover;
                    b.Font = Theme.F(9.5f, on ? FontStyle.Bold : FontStyle.Regular);
                }
            RenderSelected();
        }

        public void InjectDemoState(string devId, RemoteStateDto st)
        {
            states[devId] = st;
            ReloadDeviceList();
            if (devices.Count > 0) { devList.SelectedIndex = 0; selected = devices[0]; RenderSelected(); }
        }

        void DrawDeviceItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= devices.Count) return;
            ManagedDevice d = devices[e.Index];
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(sel ? Theme.Accent : Color.FromArgb(38, 56, 84)))
                e.Graphics.FillRectangle(bg, e.Bounds);
            string sub = (Util.Empty(d.LastTransport) ? "не синхр." : d.LastTransport) + " · " +
                         (d.LastSync == DateTime.MinValue ? "—" : d.LastSync.ToString("HH:mm"));
            using (var w = new SolidBrush(Color.White))
            using (var m = new SolidBrush(Color.FromArgb(195, 215, 240)))
            {
                e.Graphics.DrawString("💻  " + d.Name, Theme.F(11, FontStyle.Bold), w, e.Bounds.X + 8, e.Bounds.Y + 4);
                e.Graphics.DrawString(sub, Theme.F(9), m, e.Bounds.X + 10, e.Bounds.Y + 24);
            }
        }

        void ReloadDeviceList()
        {
            int idx = devList.SelectedIndex;
            devList.Items.Clear();
            foreach (ManagedDevice d in devices) devList.Items.Add(d.Name);
            if (idx >= 0 && idx < devices.Count) devList.SelectedIndex = idx;
        }

        void RenderEmpty()
        {
            rightPanel.Controls.Clear();
            var col = Theme.Column();
            col.Controls.Add(Theme.Title(L.T("Welcome to Super-Admin Console", "Добро пожаловать в панель Суперадминистратора", "Вітаємо в панелі Суперадміністратора")));
            col.Controls.Add(Theme.Para(L.T(
                "Manage any setting on all installed KidGuard child PCs — over local Wi-Fi or the Internet.\n\nTo add a PC:\n1. On the child's PC open KidGuard → Remote Access → QR Code for Super-Admin.\n2. Click '➕ Pair PC (QR)' on the left and paste the one-time code.",
                "Здесь вы можете управлять любыми настройками на всех детских компьютерах с установленным KidGuard — как по домашнему Wi-Fi, так и через интернет.\n\nЧтобы добавить компьютер:\n1. На детском компьютере откройте KidGuard → «Удалённый доступ» → «QR-код для суперадминистратора».\n2. Нажмите слева «➕ Подключить ПК (QR)» и вставьте скопированный код (подключение одноразовое).",
                "Тут ви можете керувати будь-якими налаштуваннями на всіх дитячих комп’ютерах із KidGuard — через Wi-Fi або Інтернет.\n\nЩоб додати ПК:\n1. На ПК дитини відкрийте KidGuard → «Віддалений доступ» → «QR-код для суперадміністратора».\n2. Натисніть ліворуч «➕ Підключити ПК (QR)» та вставте одноразовий код."), 760));
            rightPanel.Controls.Add(col);
        }

        void AddDevice()
        {
            using (var dlg = new PairDeviceDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ManagedDevice dev = dlg.Device;
                devices.RemoveAll(d => d.DeviceId == dev.DeviceId);
                devices.Add(dev);
                AdminStore.Save(devices);
                ReloadDeviceList();
                devList.SelectedIndex = devices.Count - 1;
                SyncDevice(dev);
            }
        }

        void SyncAll()
        {
            foreach (ManagedDevice d in devices.ToList()) SyncDevice(d);
        }

        void SyncDevice(ManagedDevice dev)
        {
            if (dev == null) return;
            statusBar.Text = "Синхронизация с «" + dev.Name + "» (Wi-Fi / Интернет)…";
            var t = new Thread(delegate()
            {
                string via, err;
                RemoteStateDto st = RemoteSyncClient.Call(dev, new Dictionary<string, object> { { "action", "get_state" } }, out via, out err);
                BeginInvoke((MethodInvoker)delegate
                {
                    if (st == null)
                    {
                        statusBar.Text = "⚠ " + dev.Name + ": " + err;
                        return;
                    }
                    states[dev.DeviceId] = st;
                    AdminStore.Save(devices);
                    ReloadDeviceList();
                    statusBar.Text = "✅ Синхронизировано с «" + dev.Name + "» через " + via + " в " + DateTime.Now.ToString("HH:mm:ss");
                    if (selected != null && selected.DeviceId == dev.DeviceId) RenderSelected();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void SendCommand(ManagedDevice dev, Dictionary<string, object> payload, string doneText)
        {
            statusBar.Text = "Отправка изменений на «" + dev.Name + "»…";
            var t = new Thread(delegate()
            {
                string via, err;
                RemoteStateDto st = RemoteSyncClient.Call(dev, payload, out via, out err);
                BeginInvoke((MethodInvoker)delegate
                {
                    if (st == null)
                    {
                        statusBar.Text = "⚠ Ошибка: " + err;
                        Theme.Error(this, "Не удалось применить изменения на «" + dev.Name + "»:\n" + err);
                        return;
                    }
                    states[dev.DeviceId] = st;
                    AdminStore.Save(devices);
                    ReloadDeviceList();
                    statusBar.Text = "✅ " + doneText + " («" + dev.Name + "», " + via + ")";
                    if (selected != null && selected.DeviceId == dev.DeviceId) RenderSelected();
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        void RenderSelected()
        {
            rightPanel.Controls.Clear();
            if (selected == null) { RenderEmpty(); return; }
            ManagedDevice dev = selected;
            RemoteStateDto st;
            states.TryGetValue(dev.DeviceId, out st);

            var topBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            topBar.Controls.Add(new Label
            {
                Text = "💻  " + dev.Name + (dev.Role == "superadmin" ? L.T("  [Super-Admin]", "  [Суперадмин]", "  [Суперадмін]") : L.T("  [Parent]", "  [Родитель]", "  [Батьки]")),
                Font = Theme.F(18, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, Theme.S(4), Theme.S(18), 0)
            });
            Button bSync = Theme.Primary(L.T("🔄  Sync now", "🔄  Синхронизировать сейчас", "🔄  Синхронізувати зараз"));
            bSync.Click += delegate { SyncDevice(dev); };
            Button bRemove = Theme.Secondary(L.T("Remove from list", "Удалить из списка", "Видалити зі списку"));
            bRemove.Click += delegate
            {
                if (!Theme.Ask(this, "Убрать «" + dev.Name + "» из списка суперадминистратора?")) return;
                devices.Remove(dev);
                AdminStore.Save(devices);
                selected = devices.FirstOrDefault();
                ReloadDeviceList();
                RenderSelected();
            };
            topBar.Controls.Add(bSync);
            topBar.Controls.Add(bRemove);

            if (st == null)
            {
                rightPanel.Controls.Add(Theme.Para("Нажмите «Синхронизировать сейчас», чтобы загрузить актуальные настройки и журнал с этого компьютера.", 700));
                rightPanel.Controls.Add(topBar);
                return;
            }

            var tabs = new TabControl { Dock = DockStyle.Fill, Font = Theme.Base };
            tabs.TabPages.Add(BuildOverviewTab(dev, st));
            tabs.TabPages.Add(BuildAppsTab(dev, st));
            tabs.TabPages.Add(BuildSitesTab(dev, st));
            tabs.TabPages.Add(BuildScheduleTab(dev, st));
            tabs.TabPages.Add(BuildJournalTab(st));
            tabs.TabPages.Add(BuildSettingsTab(dev, st));

            rightPanel.Controls.Add(tabs);
            rightPanel.Controls.Add(topBar);
        }

        // ---------------- Вкладка 1: Обзор и быстрые действия
        TabPage BuildOverviewTab(ManagedDevice dev, RemoteStateDto st)
        {
            var tp = new TabPage(L.T("🏠 Overview", "🏠 Обзор", "🏠 Огляд"));
            tp.BackColor = Theme.Bg;
            var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(Theme.S(14)) };
            tp.Controls.Add(col);
            const int W = 820;

            Color cardBg = st.paused ? Theme.OrangeBg : Theme.GreenBg;
            string head = st.paused ? L.T("⏸ Paused until ", "⏸ Контроль на паузе до ", "⏸ Пауза до ") + st.pauseUntil : L.T("✅ Protection active", "✅ Защита активна", "✅ Захист активний");
            var pRow = Theme.Row(); pRow.Dock = DockStyle.None;
            Button p1 = Theme.Secondary(L.T("⏸ Pause 1h", "⏸ Пауза 1 ч", "⏸ Пауза 1 год")); p1.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "pause" }, { "hours", 1 } }, "Пауза на 1 час"); };
            Button p3 = Theme.Secondary(L.T("⏸ Pause 3h", "⏸ Пауза 3 ч", "⏸ Пауза 3 год")); p3.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "pause" }, { "hours", 3 } }, "Пауза на 3 часа"); };
            Button pr = Theme.Primary(L.T("▶ Resume", "▶ Возобновить", "▶ Відновити")); pr.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "pause" }, { "hours", 0 } }, "Контроль возобновлён"); };
            Button pShot = Theme.Success(L.T("📸 View Screen", "📸 Экран ребёнка", "📸 Екран дитини")); pShot.Click += delegate { ShowRemoteScreenshot(dev); };
            pRow.Controls.AddRange(new Control[] { p1, p3, pr, pShot });
            string ovText = L.En
                ? "Games now: " + (st.gameTimeNow ? "allowed by schedule" : "blocked") + "  |  Gaming sites now: " + (st.sitesAllowedNow ? "allowed" : "blocked") +
                  "\nChild accounts: " + (st.controlledUsers.Count > 0 ? string.Join(", ", st.controlledUsers) : "none") +
                  "\nConnection: " + dev.LastTransport + " (Wi-Fi: " + dev.LanUrl + (Util.Empty(dev.RelayUrl) ? "" : ", Internet: " + dev.RelayUrl) + ")"
                : L.Uk
                    ? "Ігри зараз: " + (st.gameTimeNow ? "дозволені за розкладом" : "заборонені") + "  |  Ігрові сайти зараз: " + (st.sitesAllowedNow ? "дозволені" : "заборонені") +
                      "\nОблікові записи дитини: " + (st.controlledUsers.Count > 0 ? string.Join(", ", st.controlledUsers) : "не вибрані") +
                      "\nЗв’язок: " + dev.LastTransport + " (Wi-Fi: " + dev.LanUrl + (Util.Empty(dev.RelayUrl) ? "" : ", Інтернет: " + dev.RelayUrl) + ")"
                    : "Игры сейчас: " + (st.gameTimeNow ? "разрешены по расписанию" : "запрещены") +
                      "  |  Игровые сайты сейчас: " + (st.sitesAllowedNow ? "разрешены" : "запрещены") +
                      "\nУчётные записи ребёнка: " + (st.controlledUsers.Count > 0 ? string.Join(", ", st.controlledUsers) : "не выбраны") +
                      "\nСвязь: " + dev.LastTransport + " (Wi-Fi: " + dev.LanUrl + (Util.Empty(dev.RelayUrl) ? "" : ", Интернет: " + dev.RelayUrl) + ")";
            col.Controls.Add(Theme.Card(cardBg, W,
                new Label { Text = head, Font = Theme.F(15, FontStyle.Bold), AutoSize = true },
                Theme.Para(ovText, W - 40, Theme.Muted),
                pRow));

            // Одна кнопка для базы игровых сайтов
            AppMode pm = (AppMode)st.gamingSitesPackMode;
            Color pkBg = pm == AppMode.Blocked ? Theme.RedBg : pm == AppMode.Schedule ? Theme.OrangeBg : Theme.GreenBg;
            string pkHead = pm == AppMode.Blocked ? L.T("⛔ Gaming websites pack (" + Catalog.TotalPackDomains() + "): ALWAYS BLOCKED", "⛔ База игровых сайтов (" + Catalog.TotalPackDomains() + "): ЗАПРЕЩЕНА ВСЕГДА", "⛔ База ігрових сайтів (" + Catalog.TotalPackDomains() + "): ЗАБОРОНЕНА ЗАВЖДИ")
                          : pm == AppMode.Schedule ? L.T("🕒 Gaming websites pack (" + Catalog.TotalPackDomains() + "): BY SCHEDULE", "🕒 База игровых сайтов (" + Catalog.TotalPackDomains() + "): ПО РАСПИСАНИЮ", "🕒 База ігрових сайтів (" + Catalog.TotalPackDomains() + "): ЗА РОЗКЛАДОМ")
                          : L.T("✅ Gaming websites pack (" + Catalog.TotalPackDomains() + "): ALLOWED", "✅ База игровых сайтов (" + Catalog.TotalPackDomains() + "): РАЗРЕШЕНА", "✅ База ігрових сайтів (" + Catalog.TotalPackDomains() + "): ДОЗВОЛЕНА");
            var pkRow = Theme.Row(); pkRow.Dock = DockStyle.None;
            Button bBlk = Theme.Danger(L.T("⛔ Block all gaming sites", "⛔ Запретить все игровые сайты", "⛔ Заборонити всі ігрові сайти"));
            Button bSch = Theme.Secondary(L.T("🕒 By schedule", "🕒 По расписанию", "🕒 За розкладом"));
            Button bAlw = Theme.Success(L.T("✅ Allow gaming sites", "✅ Разрешить игровые сайты", "✅ Дозволити ігрові сайти"));
            bBlk.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "set_pack" }, { "mode", 0 } }, "Игровые сайты запрещены"); };
            bSch.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "set_pack" }, { "mode", 1 } }, "Игровые сайты: по расписанию"); };
            bAlw.Click += delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "set_pack" }, { "mode", 2 } }, "Игровые сайты разрешены"); };
            pkRow.Controls.AddRange(new Control[] { bBlk, bSch, bAlw });
            col.Controls.Add(Theme.Card(pkBg, W, new Label { Text = pkHead, Font = Theme.F(13, FontStyle.Bold), AutoSize = true }, pkRow));
            return tp;
        }

        void ShowRemoteScreenshot(ManagedDevice dev)
        {
            statusBar.Text = L.T("Capturing screen from ", "Запрос скриншота с ", "Запит скріншоту з ") + dev.Name + "…";
            var t = new Thread(delegate()
            {
                string via, err;
                var res = RemoteSyncClient.CallRaw(dev, new Dictionary<string, object> { { "action", "screenshot" } }, out via, out err);
                BeginInvoke((MethodInvoker)delegate
                {
                    if (res == null || !res.ContainsKey("ok") || !(bool)res["ok"] || !res.ContainsKey("image"))
                    {
                        string msg = res != null && res.ContainsKey("error") ? Convert.ToString(res["error"]) : err;
                        statusBar.Text = "⚠ " + msg;
                        Theme.Error(this, msg);
                        return;
                    }
                    byte[] bytes = Convert.FromBase64String(Convert.ToString(res["image"]));
                    string tm = res.ContainsKey("time") ? Convert.ToString(res["time"]) : DateTime.Now.ToString("HH:mm:ss");
                    statusBar.Text = "✅ " + dev.Name + " · " + tm + " (" + via + ")";
                    var frm = new Form
                    {
                        Text = "📸 " + dev.Name + " — " + tm,
                        Icon = Theme.AppIcon,
                        Size = new Size(Theme.S(1020), Theme.S(640)),
                        StartPosition = FormStartPosition.CenterParent,
                        BackColor = Color.Black
                    };
                    var pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
                    using (var ms = new MemoryStream(bytes)) pb.Image = new Bitmap(ms);
                    frm.Controls.Add(pb);
                    frm.Show(this);
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        // ---------------- Вкладка 2: Программы и игры
        TabPage BuildAppsTab(ManagedDevice dev, RemoteStateDto st)
        {
            var tp = new TabPage(L.T("🎮 Apps (", "🎮 Программы (", "🎮 Програми (") + st.apps.Count + ")");
            tp.BackColor = Theme.Bg;
            var bar = Theme.Row();
            Button bPop = Theme.Primary(L.T("⭐ Add popular…", "⭐ Добавить популярные…", "⭐ Додати популярні…"));
            Button bBlk = Theme.Danger(L.T("⛔ Block", "⛔ Запретить", "⛔ Заборонити"));
            Button bSch = Theme.Secondary(L.T("🕒 By schedule", "🕒 По расписанию", "🕒 За розкладом"));
            Button bAlw = Theme.Success(L.T("✅ Allow", "✅ Разрешить", "✅ Дозволити"));
            Button bDel = Theme.Secondary(L.T("🗑 Remove", "🗑 Удалить", "🗑 Видалити"));
            bar.Controls.AddRange(new Control[] { bPop, bBlk, bSch, bAlw, bDel });

            var lv = Theme.List(L.En ? new[] { "Program", "Mode", "Files / signature" } : L.Uk ? new[] { "Програма", "Режим", "Файли / підпис" } : new[] { "Программа", "Режим", "Файлы / подпись" }, new[] { 260, 220, 360 });
            Action fill = delegate
            {
                lv.Items.Clear();
                foreach (AppRuleDto a in st.apps)
                {
                    var it = new ListViewItem(new[] { a.name, Texts.Mode((AppMode)a.mode), (a.fileName ?? "") + (Util.Empty(a.publisher) ? "" : " · " + a.publisher) });
                    it.Tag = a;
                    it.BackColor = Texts.ModeBack((AppMode)a.mode);
                    lv.Items.Add(it);
                }
                Theme.StretchLast(lv);
            };
            Action pushApps = delegate { SendCommand(dev, new Dictionary<string, object> { { "action", "set_config" }, { "apps", st.apps } }, "Список программ обновлён"); };

            Action<int> setSel = m =>
            {
                if (lv.SelectedItems.Count == 0) return;
                ((AppRuleDto)lv.SelectedItems[0].Tag).mode = m;
                pushApps();
            };
            bBlk.Click += delegate { setSel(0); };
            bSch.Click += delegate { setSel(1); };
            bAlw.Click += delegate { setSel(2); };
            bDel.Click += delegate
            {
                if (lv.SelectedItems.Count == 0) return;
                st.apps.Remove((AppRuleDto)lv.SelectedItems[0].Tag);
                pushApps();
            };
            bPop.Click += delegate
            {
                var items = Catalog.Games.Select(g => new PickItem { Text = g.Name, Tag = g, Exists = st.apps.Any(a => a.name == g.Name) }).ToList();
                using (var f = new CatalogPickForm("Добавить игры на " + dev.Name, "Отметьте игры для удалённого добавления.", items, new[] { "🕒 По расписанию", "⛔ Запрещено всегда" }))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    AppMode m = f.ModeIndex == 0 ? AppMode.Schedule : AppMode.Blocked;
                    foreach (CatalogGame g in f.Selected.Cast<CatalogGame>())
                        if (!st.apps.Any(a => a.name == g.Name)) st.apps.Add(DtoMapper.ToDto(g.ToRule(m)));
                    pushApps();
                }
            };
            fill();
            tp.Controls.Add(Theme.Page("Программы и игры на «" + dev.Name + "»", "Любое изменение сразу отправляется на компьютер ребёнка.", bar, lv));
            return tp;
        }

        // ---------------- Вкладка 3: Сайты и категории
        TabPage BuildSitesTab(ManagedDevice dev, RemoteStateDto st)
        {
            var tp = new TabPage(L.T("🌐 Websites", "🌐 Сайты", "🌐 Сайти"));
            tp.BackColor = Theme.Bg;
            var top = Theme.Column(); top.Dock = DockStyle.Fill;

            var catRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(Theme.S(860), 0) };
            var checks = new Dictionary<string, CheckBox>();
            foreach (SiteCategory cat in Catalog.SiteCategories)
            {
                var cb = new CheckBox { Text = cat.DisplayName + " (" + cat.Domains.Length + ")", UseMnemonic = false, Checked = !st.disabledSiteCategories.Contains(cat.Id), AutoSize = true, Margin = new Padding(0, 0, Theme.S(12), Theme.S(4)) };
                checks[cat.Id] = cb;
                catRow.Controls.Add(cb);
            }
            Button bSaveCats = Theme.Primary(L.T("💾 Apply database categories", "💾 Применить категории базы", "💾 Застосувати категорії бази"));
            bSaveCats.Click += delegate
            {
                var dis = checks.Where(kv => !kv.Value.Checked).Select(kv => kv.Key).ToList();
                SendCommand(dev, new Dictionary<string, object> { { "action", "set_pack" }, { "mode", st.gamingSitesPackMode }, { "disabledCategories", dis } }, "Категории сайтов обновлены");
            };
            top.Controls.Add(catRow);
            top.Controls.Add(bSaveCats);

            var addRow = Theme.Row();
            var tb = new TextBox { Width = Theme.S(260), Font = Theme.Base, Margin = new Padding(0, Theme.S(4), Theme.S(8), 0) };
            var cm = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(220) };
            cm.Items.AddRange(new object[] { "⛔ Заблокирован всегда", "🕒 По расписанию" }); cm.SelectedIndex = 0;
            Button bAdd = Theme.Primary("➕ Добавить сайт");
            Button bDel = Theme.Secondary("🗑 Удалить сайт");
            addRow.Controls.AddRange(new Control[] { tb, cm, bAdd, bDel });
            top.Controls.Add(addRow);

            var lv = Theme.List(new[] { "Дополнительный сайт", "Режим" }, new[] { 380, 280 });
            foreach (SiteRuleDto s in st.sites)
            {
                var it = new ListViewItem(new[] { s.domain, Texts.Site((SiteMode)s.mode) }) { Tag = s, BackColor = s.mode == 0 ? Theme.RedBg : Theme.OrangeBg };
                lv.Items.Add(it);
            }
            bAdd.Click += delegate
            {
                string d = Util.NormalizeDomain(tb.Text);
                if (d == null) { Theme.Error(this, "Некорректный адрес сайта."); return; }
                st.sites.RemoveAll(x => x.domain == d);
                st.sites.Add(new SiteRuleDto { domain = d, mode = cm.SelectedIndex });
                SendCommand(dev, new Dictionary<string, object> { { "action", "set_config" }, { "sites", st.sites } }, "Сайты обновлены");
            };
            bDel.Click += delegate
            {
                if (lv.SelectedItems.Count == 0) return;
                st.sites.Remove((SiteRuleDto)lv.SelectedItems[0].Tag);
                SendCommand(dev, new Dictionary<string, object> { { "action", "set_config" }, { "sites", st.sites } }, "Сайт удалён");
            };

            tp.Controls.Add(Theme.Page("Игровые сайты на «" + dev.Name + "»", "Отметьте нужные категории встроенной базы или добавьте свои сайты.", top, lv));
            return tp;
        }

        // ---------------- Вкладка 4: Расписание
        TabPage BuildScheduleTab(ManagedDevice dev, RemoteStateDto st)
        {
            var tp = new TabPage(L.T("🕒 Schedule", "🕒 Расписание", "🕒 Розклад"));
            tp.BackColor = Theme.Bg;
            var bar = Theme.Row();
            Button bAlw = Theme.Primary(L.T("➕ Allow time", "➕ Разрешить время", "➕ Дозволити час"));
            Button bBlk = Theme.Danger(L.T("⛔ Block time", "⛔ Запретить время", "⛔ Заборонити час"));
            Button bDel = Theme.Secondary(L.T("🗑 Remove", "🗑 Удалить", "🗑 Видалити"));
            bar.Controls.AddRange(new Control[] { bAlw, bBlk, bDel });

            var lv = Theme.List(L.En ? new[] { "Action", "Days", "Time" } : L.Uk ? new[] { "Дія", "Дні тижня", "Час" } : new[] { "Действие", "Дни недели", "Время" }, new[] { 280, 260, 260 });
            foreach (TimeSlotDto s in st.schedule)
            {
                TimeSlot ts = DtoMapper.FromDto(s);
                var it = new ListViewItem(new[] { ScheduleLogic.ActionText(ts), ScheduleLogic.DaysText(ts.DaysMask), ScheduleLogic.TimeRange(ts) })
                { Tag = s, BackColor = ts.IsBlock ? Theme.RedBg : Theme.GreenBg };
                lv.Items.Add(it);
            }
            Action<bool> addSlot = isBlock =>
            {
                var def = isBlock
                    ? new TimeSlot { DaysMask = 0x03, FromMin = 9 * 60, ToMin = 18 * 60, IsBlock = true, Target = ScheduleTarget.Both }
                    : new TimeSlot { DaysMask = 0x1F, FromMin = 17 * 60, ToMin = 19 * 60, IsBlock = false, Target = ScheduleTarget.Both };
                using (var f = new ScheduleEditForm(def))
                {
                    if (f.ShowDialog(this) != DialogResult.OK) return;
                    st.schedule.Add(DtoMapper.ToDto(f.Slot));
                    SendCommand(dev, new Dictionary<string, object> { { "action", "set_config" }, { "schedule", st.schedule } }, "Расписание обновлено");
                }
            };
            bAlw.Click += delegate { addSlot(false); };
            bBlk.Click += delegate { addSlot(true); };
            bDel.Click += delegate
            {
                if (lv.SelectedItems.Count == 0) return;
                st.schedule.Remove((TimeSlotDto)lv.SelectedItems[0].Tag);
                SendCommand(dev, new Dictionary<string, object> { { "action", "set_config" }, { "schedule", st.schedule } }, "Правило расписания удалено");
            };

            var body = new TableLayoutPanel { ColumnCount = 1, RowCount = 2 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(180)));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.Controls.Add(lv, 0, 0);
            var wv = new WeekView { Dock = DockStyle.Fill, Cfg = new Config { Schedule = st.schedule.Select(DtoMapper.FromDto).ToList() } };
            body.Controls.Add(wv, 0, 1);

            tp.Controls.Add(Theme.Page("Расписание на «" + dev.Name + "»", "Зелёным — разрешённое время, красным — явный запрет (например, Пн–Вт 09:00–18:00).", bar, body));
            return tp;
        }

        // ---------------- Вкладка 5: Журнал
        TabPage BuildJournalTab(RemoteStateDto st)
        {
            var tp = new TabPage(L.T("📋 Event Log", "📋 Журнал", "📋 Журнал"));
            tp.BackColor = Theme.Bg;
            var lv = Theme.List(new[] { "Когда", "Кто", "Событие" }, new[] { 150, 150, 560 });
            foreach (JournalDto j in st.journal) lv.Items.Add(new ListViewItem(new[] { j.time, j.user, j.text }));
            tp.Controls.Add(Theme.Page("Журнал событий", "Последние события с детского компьютера.", null, lv));
            return tp;
        }

        // ---------------- Вкладка 6: Настройки Суперадминистратора
        TabPage BuildSettingsTab(ManagedDevice dev, RemoteStateDto st)
        {
            var tp = new TabPage(L.T("⚙ Settings", "⚙ Настройки", "⚙ Налаштування"));
            tp.BackColor = Theme.Bg;
            var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(Theme.S(14)) };
            tp.Controls.Add(col);

            col.Controls.Add(Theme.H2(L.T("Control settings on ", "Параметры контроля на ", "Параметри контролю на ") + dev.Name));
            var tbName = new TextBox { Text = st.deviceName, Width = Theme.S(360) };
            col.Controls.Add(new Label { Text = L.T("PC name:", "Имя компьютера:", "Назва комп’ютера:"), AutoSize = true }); col.Controls.Add(tbName);
            var cbWasd = new CheckBox { Text = L.T("WASD anti-bypass game detection", "Распознавание игр по клавишам WASD", "Розпізнавання ігор за клавішами WASD"), Checked = st.wasdEnabled, AutoSize = true, Margin = new Padding(0, Theme.S(8), 0, Theme.S(4)) };
            var cbDoh = new CheckBox { Text = L.T("Block browser Secure DNS (DoH)", "Запрещать «защищённый DNS» в браузерах", "Заборонити «захищений DNS» у браузерах"), Checked = st.blockDoh, AutoSize = true };
            var cbWarn = new CheckBox { Text = L.T("Warn 5 minutes before play time ends", "Предупреждать за 5 минут до конца игрового времени", "Попереджати за 5 хв до кінця ігрового часу"), Checked = st.warnBeforeEnd, AutoSize = true };
            col.Controls.AddRange(new Control[] { cbWasd, cbDoh, cbWarn });

            var cbSens = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(360) };
            cbSens.Items.AddRange(L.En ? new object[] { "Low WASD sensitivity", "Medium WASD sensitivity", "High WASD sensitivity" }
                : L.Uk ? new object[] { "Низька чутливість WASD", "Середня чутливість WASD", "Висока чутливість WASD" }
                : new object[] { "Низкая чувствительность WASD", "Средняя чувствительность WASD", "Высокая чувствительность WASD" });
            cbSens.SelectedIndex = Math.Max(0, Math.Min(2, st.wasdSensitivity));
            col.Controls.Add(cbSens);

            col.Controls.Add(new Label { Text = L.T("Relay URL (for Internet sync):", "Relay URL (для синхронизации через интернет):", "Relay URL (для синхронізації через Інтернет):"), AutoSize = true, Margin = new Padding(0, Theme.S(8), 0, 0) });
            var tbRelay = new TextBox { Text = st.relayUrl ?? "", Width = Theme.S(480) };
            col.Controls.Add(tbRelay);

            Button bSave = Theme.Primary(L.T("💾 Save settings to PC", "💾 Сохранить настройки на ПК", "💾 Зберегти налаштування на ПК"));
            bSave.Click += delegate
            {
                SendCommand(dev, new Dictionary<string, object>
                {
                    { "action", "set_config" },
                    { "deviceName", tbName.Text.Trim() },
                    { "wasdEnabled", cbWasd.Checked },
                    { "wasdSensitivity", cbSens.SelectedIndex },
                    { "blockDoh", cbDoh.Checked },
                    { "warnBeforeEnd", cbWarn.Checked },
                    { "relayUrl", tbRelay.Text.Trim() }
                }, "Настройки сохранены");
            };
            col.Controls.Add(bSave);

            if (string.Equals(st.role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                col.Controls.Add(Theme.H2("🛡 Права суперадминистратора"));
                var pwdRow = Theme.Row(); pwdRow.Dock = DockStyle.None;
                var tbPwd = new TextBox { UseSystemPasswordChar = true, Width = Theme.S(260) };
                Button bPwd = Theme.Danger("🔑 Сменить пароль родителя на ПК");
                bPwd.Click += delegate
                {
                    if (tbPwd.Text.Length < 4) { Theme.Error(this, "Пароль не короче 4 символов."); return; }
                    SendCommand(dev, new Dictionary<string, object> { { "action", "set_password" }, { "newPassword", tbPwd.Text } }, "Пароль родителя изменён");
                    tbPwd.Clear();
                };
                pwdRow.Controls.Add(tbPwd); pwdRow.Controls.Add(bPwd);
                col.Controls.Add(pwdRow);

                col.Controls.Add(Theme.H2("Подключённые клиенты на этом ПК"));
                var clv = Theme.List(new[] { "Клиент", "Роль", "Последняя синхронизация" }, new[] { 260, 160, 200 });
                clv.Dock = DockStyle.None; clv.Size = new Size(Theme.S(700), Theme.S(140));
                foreach (PairedClientDto c in st.pairedClients)
                    clv.Items.Add(new ListViewItem(new[] { c.name, c.role == "superadmin" ? "Суперадмин" : "Родитель", c.lastSync }) { Tag = c.clientId });
                col.Controls.Add(clv);
                Button bRev = Theme.Danger("🚫 Отключить выбранный клиент");
                bRev.Click += delegate
                {
                    if (clv.SelectedItems.Count == 0) return;
                    SendCommand(dev, new Dictionary<string, object> { { "action", "revoke_client" }, { "targetClientId", clv.SelectedItems[0].Tag.ToString() } }, "Клиент отключён");
                };
                col.Controls.Add(bRev);
            }
            return tp;
        }
    }

    // ================================================================= Диалог подключения нового ПК по QR-коду
    public class PairDeviceDialog : DialogBase
    {
        public ManagedDevice Device;
        readonly TextBox qrInput, adminName;
        readonly Label status;
        readonly Button ok;

        public PairDeviceDialog() : base(L.T("Pair Child PC (One-Time QR Code)", "Подключение компьютера (одноразовый QR-код)", "Підключення комп’ютера (одноразовий QR-код)"))
        {
            var col = Theme.Column();
            Controls.Add(col);
            col.Controls.Add(Theme.Title(L.T("Pair a Child's PC", "Подключить компьютер ребёнка", "Підключити комп’ютер дитини")));
            col.Controls.Add(Theme.Hint(L.T("On the child's PC open KidGuard → Remote Access → generate a one-time QR code for Super-Admin, click Copy pairing code, and paste it below:",
                "На детском ПК откройте KidGuard → «Удалённый доступ» → создайте одноразовый QR-код для суперадминистратора и нажмите «Скопировать код». Вставьте полученный код ниже:",
                "На дитячому ПК відкрийте KidGuard → «Віддалений доступ» → створіть одноразовий QR-код для суперадміністратора та натисніть «Скопіювати код». Вставте код нижче:"), 560));

            qrInput = new TextBox { Multiline = true, Width = Theme.S(560), Height = Theme.S(110), Font = Theme.F(10), ScrollBars = ScrollBars.Vertical };
            col.Controls.Add(qrInput);

            col.Controls.Add(new Label { Text = L.T("Label for this admin workstation:", "Как подписать это рабочее место (будет видно в журнале):", "Назва цього робочого місця (видна в журналі):"), AutoSize = true, Margin = new Padding(0, Theme.S(8), 0, Theme.S(2)) });
            adminName = new TextBox { Text = L.T("Super-Admin (", "Суперадминистратор (", "Суперадміністратор (") + Environment.MachineName + ")", Width = Theme.S(420) };
            col.Controls.Add(adminName);

            status = Theme.Para("", 560, Theme.Muted);
            col.Controls.Add(status);

            var row = Theme.Row(); row.Dock = DockStyle.None;
            ok = Theme.Success(L.T("🔗  Connect (Wi-Fi / Internet)", "🔗  Подключить (Wi-Fi / Интернет)", "🔗  Підключити (Wi-Fi / Інтернет)"));
            Button cancel = Theme.Secondary(L.T("Cancel", "Отмена", "Скасувати"));
            ok.Click += delegate { DoPair(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
            row.Controls.Add(ok); row.Controls.Add(cancel);
            col.Controls.Add(row);
            CancelButton = cancel;
        }

        void DoPair()
        {
            QrPairingPayload qr = QrPairingPayload.Parse(qrInput.Text);
            if (qr == null) { Theme.Error(this, "Не удалось прочитать код подключения. Убедитесь, что вставлен полный текст QR-кода."); return; }
            ok.Enabled = false;
            status.Text = "Подключение к «" + qr.name + "»…";
            string name = adminName.Text.Trim();
            var t = new Thread(delegate()
            {
                string via, err;
                ManagedDevice d = RemoteSyncClient.Pair(qr, name, out via, out err);
                BeginInvoke((MethodInvoker)delegate
                {
                    ok.Enabled = true;
                    if (d == null)
                    {
                        status.Text = "";
                        Theme.Error(this, "Не удалось подключиться:\n" + err);
                        return;
                    }
                    Device = d;
                    Theme.Info(this, "Успешно подключено к «" + d.Name + "» через " + via + "!\nОдноразовый QR-код использован и больше не действует.");
                    DialogResult = DialogResult.OK;
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
