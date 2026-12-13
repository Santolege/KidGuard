using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace KidGuard
{
    // ================================================================= главное окно
    public class MainForm : Form
    {
        readonly Panel content;
        readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
        RemoteServerHost fallbackRemote;
        public string Current;

        public MainForm()
        {
            Config initCfg = ConfigStore.Read();
            if (!Util.Empty(initCfg.Language)) L.Override = initCfg.Language;
            if (!Paths.Demo && initCfg.RemoteEnabled)
            {
                if (Gui.IsAdmin()) Installer.EnsureFirewallRule(initCfg.LanPort);
                if (!RemoteServerHost.IsLocalServerResponding(initCfg.LanPort))
                {
                    fallbackRemote = new RemoteServerHost(null);
                    fallbackRemote.Start();
                }
            }
            FormClosed += delegate { if (fallbackRemote != null) fallbackRemote.Stop(); };
            Text = L.T("KidGuard Parental Control", "Родительский контроль KidGuard", "Батьківський контроль KidGuard");
            Icon = Theme.AppIcon;
            Font = Theme.Base;
            BackColor = Theme.Bg;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.S(1180), Theme.S(760));
            MinimumSize = new Size(Theme.S(1000), Theme.S(640));

            content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Theme.S(28), Theme.S(20), Theme.S(28), Theme.S(16)), BackColor = Theme.Bg };
            var side = new Panel { Dock = DockStyle.Left, Width = Theme.S(250), BackColor = Theme.Side };
            Controls.Add(content);
            Controls.Add(side);

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, Theme.S(18), 0, 0) };
            side.Controls.Add(flow);
            var logo = new Label
            {
                Text = "🛡 KidGuard",
                ForeColor = Color.White,
                Font = Theme.F(18, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(Theme.S(18), 0, 0, 0)
            };
            var sub = new Label
            {
                Text = L.T("Parental Control", "Родительский контроль", "Батьківський контроль"),
                ForeColor = Color.FromArgb(160, 180, 205),
                Font = Theme.F(10),
                AutoSize = true,
                Margin = new Padding(Theme.S(21), 0, 0, Theme.S(22))
            };
            flow.Controls.Add(logo);
            flow.Controls.Add(sub);

            AddNav(flow, "home", L.T("🏠   Home", "🏠   Главная", "🏠   Головна"));
            AddNav(flow, "apps", L.T("🎮   Games & Apps", "🎮   Программы и игры", "🎮   Ігри та програми"));
            AddNav(flow, "sites", L.T("🌐   Websites", "🌐   Сайты", "🌐   Сайти"));
            AddNav(flow, "schedule", L.T("🕒   Schedule", "🕒   Расписание", "🕒   Розклад"));
            AddNav(flow, "remote", L.T("📱   Remote Access", "📱   Удалённый доступ", "📱   Віддалений доступ"));
            AddNav(flow, "journal", L.T("📋   Event Log", "📋   Журнал", "📋   Журнал"));
            AddNav(flow, "settings", L.T("⚙   Settings", "⚙   Настройки", "⚙   Налаштування"));

            var langRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Height = Theme.S(36),
                Padding = new Padding(Theme.S(16), Theme.S(2), 0, Theme.S(4)),
                BackColor = Theme.Side
            };
            foreach (var lp in new[] { new[] { "en", "EN" }, new[] { "ru", "РУС" }, new[] { "uk", "УКР" } })
            {
                string code = lp[0];
                var lb = new Button
                {
                    Text = lp[1],
                    FlatStyle = FlatStyle.Flat,
                    Size = new Size(Theme.S(64), Theme.S(28)),
                    Font = Theme.F(9.5f, L.Code == code ? FontStyle.Bold : FontStyle.Regular),
                    BackColor = L.Code == code ? Theme.Accent : Theme.SideHover,
                    ForeColor = Color.White,
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 0, Theme.S(6), 0),
                    Tag = code
                };
                lb.FlatAppearance.BorderSize = 0;
                lb.Click += delegate { SwitchLanguage(code); };
                langRow.Controls.Add(lb);
            }
            var ver = new LinkLabel
            {
                Text = L.T("ℹ About · v", "ℹ О программе · v", "ℹ Про програму · v") + Paths.Version,
                LinkColor = Color.FromArgb(165, 195, 230),
                ActiveLinkColor = Color.White,
                VisitedLinkColor = Color.FromArgb(165, 195, 230),
                LinkBehavior = LinkBehavior.HoverUnderline,
                Font = Theme.F(9.5f),
                AutoSize = true,
                Dock = DockStyle.Bottom,
                Padding = new Padding(Theme.S(18), Theme.S(4), 0, Theme.S(12))
            };
            ver.LinkClicked += delegate { using (var ab = new AboutForm(false)) ab.ShowDialog(this); };
            side.Controls.Add(langRow);
            side.Controls.Add(ver);

            Navigate("home");
        }

        public void SwitchLanguage(string code)
        {
            L.Override = code;
            ConfigStore.Update(c => c.Language = code);
            Text = L.T("KidGuard Parental Control", "Родительский контроль KidGuard", "Батьківський контроль KidGuard");
            nav["home"].Text = L.T("🏠   Home", "🏠   Главная", "🏠   Головна");
            nav["apps"].Text = L.T("🎮   Games & Apps", "🎮   Программы и игры", "🎮   Ігри та програми");
            nav["sites"].Text = L.T("🌐   Websites", "🌐   Сайты", "🌐   Сайти");
            nav["schedule"].Text = L.T("🕒   Schedule", "🕒   Расписание", "🕒   Розклад");
            nav["remote"].Text = L.T("📱   Remote Access", "📱   Удалённый доступ", "📱   Віддалений доступ");
            nav["journal"].Text = L.T("📋   Event Log", "📋   Журнал", "📋   Журнал");
            nav["settings"].Text = L.T("⚙   Settings", "⚙   Настройки", "⚙   Налаштування");
            foreach (Control c in Controls)
                if (c.Dock == DockStyle.Left)
                    foreach (Control sc in c.Controls)
                    {
                        if (sc is LinkLabel && sc.Dock == DockStyle.Bottom)
                            sc.Text = L.T("ℹ About · v", "ℹ О программе · v", "ℹ Про програму · v") + Paths.Version;
                        if (sc is FlowLayoutPanel && sc.Dock == DockStyle.Bottom)
                            foreach (Control b in sc.Controls)
                                if (b is Button && b.Tag is string)
                                {
                                    bool on = (string)b.Tag == code;
                                    b.BackColor = on ? Theme.Accent : Theme.SideHover;
                                    b.Font = Theme.F(9.5f, on ? FontStyle.Bold : FontStyle.Regular);
                                }
                    }
            Navigate(Current ?? "home");
        }

        void AddNav(FlowLayoutPanel flow, string key, string text)
        {
            var b = new Button
            {
                Text = text,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                BackColor = Theme.Side,
                Font = Theme.F(12),
                Size = new Size(Theme.S(250), Theme.S(52)),
                Margin = new Padding(0),
                Padding = new Padding(Theme.S(16), 0, 0, 0),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.SideHover;
            b.Click += delegate { Navigate(key); };
            nav[key] = b;
            flow.Controls.Add(b);
        }

        public void Navigate(string key)
        {
            Current = key;
            foreach (KeyValuePair<string, Button> kv in nav)
            {
                kv.Value.BackColor = kv.Key == key ? Theme.Accent : Theme.Side;
                kv.Value.FlatAppearance.MouseOverBackColor = kv.Key == key ? Theme.Accent : Theme.SideHover;
            }
            Control page;
            switch (key)
            {
                case "apps": page = new ProgramsPage(); break;
                case "sites": page = new SitesPage(); break;
                case "schedule": page = new SchedulePage(); break;
                case "remote": page = new RemotePage(); break;
                case "journal": page = new JournalPage(); break;
                case "settings": page = new SettingsPage(this); break;
                default: page = new HomePage(this); break;
            }
            page.Dock = DockStyle.Fill;
            content.SuspendLayout();
            foreach (Control c in content.Controls.Cast<Control>().ToList()) c.Dispose();
            content.Controls.Clear();
            content.Controls.Add(page);
            content.ResumeLayout();
        }
    }

    // ================================================================= Главная
    public class HomePage : UserControl
    {
        public HomePage(MainForm main)
        {
            BackColor = Theme.Bg;
            Config cfg = ConfigStore.Read();
            DateTime now = DateTime.Now;
            const int W = 860;

            var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            Controls.Add(col);
            col.Controls.Add(Theme.Title(L.T("Home", "Главная", "Головна")));

            bool running = Paths.Demo || PipeClient.Send("PING", 1500) != null;
            bool paused = now < cfg.PauseUntil;

            // ---- состояние защиты
            if (!running)
            {
                Button start = Theme.Danger("▶  Запустить защиту");
                start.Click += delegate
                {
                    try { Installer.StartService(); }
                    catch (Exception ex) { Theme.Error(this, "Не удалось запустить защиту: " + ex.Message); }
                    main.Navigate("home");
                };
                col.Controls.Add(Theme.Card(Theme.RedBg, W,
                    new Label { Text = "⚠  Защита не работает", Font = Theme.F(16, FontStyle.Bold), ForeColor = Theme.Red, AutoSize = true },
                    Theme.Para("Служба защиты остановлена. Нажмите кнопку, чтобы включить её снова.", W - 40), start));
            }
            else if (paused)
            {
                Button resume = Theme.Primary("▶  Возобновить контроль сейчас");
                resume.Click += delegate
                {
                    ConfigStore.Update(c => c.PauseUntil = DateTime.MinValue);
                    Journal.Write(Environment.UserName, "Контроль возобновлён родителем");
                    main.Navigate("home");
                };
                col.Controls.Add(Theme.Card(Theme.OrangeBg, W,
                    new Label { Text = "⏸  Контроль на паузе", Font = Theme.F(16, FontStyle.Bold), ForeColor = Theme.Orange, AutoSize = true },
                    Theme.Para("Ограничения не действуют до " + ScheduleLogic.WhenText(cfg.PauseUntil, now) + ". После этого контроль включится сам.", W - 40), resume));
            }
            else
            {
                col.Controls.Add(Theme.Card(Theme.GreenBg, W,
                    new Label { Text = L.T("✅  Protection is active", "✅  Защита включена", "✅  Захист увімкнено"), Font = Theme.F(16, FontStyle.Bold), ForeColor = Theme.Green, AutoSize = true },
                    Theme.Para(L.T("KidGuard runs continuously and monitors games and gaming websites.", "Программа работает постоянно и следит за запуском игр и игровых сайтов.", "Програма працює постійно та контролює запуск ігор і ігрових сайтів."), W - 40)));
            }

            // ---- сейчас
            bool gameTime = ScheduleLogic.IsGameTime(cfg, now);
            DateTime? change = ScheduleLogic.NextChange(cfg, now);
            string nowText;
            if (cfg.Schedule.Count == 0) nowText = L.T("⛔  No play schedule set — scheduled games are blocked.", "⛔  Игровое время не задано — игры «по расписанию» сейчас запрещены всегда.", "⛔  Ігровий час не задано — ігри «за розкладом» зараз заборонені.");
            else if (gameTime) nowText = L.T("🎮  Play time is active", "🎮  Сейчас игровое время", "🎮  Зараз ігровий час") + (change.HasValue ? L.T(" — until ", " — до ", " — до ") + ScheduleLogic.WhenText(change.Value, now) : "") + ".";
            else nowText = L.T("⛔  Outside play hours.", "⛔  Сейчас не игровое время.", "⛔  Зараз не ігровий час.") + (change.HasValue ? L.T(" Next play time: ", " Играть можно будет ", " Грати можна буде ") + ScheduleLogic.WhenText(change.Value, now) + "." : "");

            var users = cfg.ControlledSids.Select(Util.UserName).ToList();
            int blocked = cfg.Apps.Count(a => a.Mode == AppMode.Blocked), sched = cfg.Apps.Count(a => a.Mode == AppMode.Schedule);
            string statsText = L.En
                ? "Monitored: " + cfg.Apps.Count + " apps (always blocked: " + blocked + ", scheduled: " + sched + "), " + cfg.Sites.Count + " custom sites."
                : L.Uk
                    ? "Під контролем: " + cfg.Apps.Count + " програм (заборонено завжди: " + blocked + ", за розкладом: " + sched + "), " + cfg.Sites.Count + " додаткових сайтів."
                    : "Под контролем: " + cfg.Apps.Count + " " + Util.Plural(cfg.Apps.Count, "программа", "программы", "программ") +
                      " (запрещено всегда: " + blocked + ", по расписанию: " + sched + "), " +
                      cfg.Sites.Count + " " + Util.Plural(cfg.Sites.Count, "сайт", "сайта", "сайтов") + ".";
            var nowCard = Theme.Card(Color.White, W,
                new Label { Text = nowText, Font = Theme.F(14, FontStyle.Bold), AutoSize = true, MaximumSize = new Size(Theme.S(W - 40), 0), Margin = new Padding(0, 0, 0, Theme.S(8)) },
                Theme.Para(L.T("Schedule: ", "Расписание: ", "Розклад: ") + ScheduleLogic.Summary(cfg), W - 40, Theme.Muted),
                Theme.Para(statsText, W - 40, Theme.Muted));
            if (users.Count > 0) nowCard.Controls.Add(Theme.Para(L.T("Monitored child accounts: ", "Учётные записи ребёнка: ", "Облікові записи дитини: ") + string.Join(", ", users), W - 40, Theme.Muted));
            else nowCard.Controls.Add(Theme.Para(L.T("⚠ No child account selected — open Settings.", "⚠ Не выбрана ни одна учётная запись ребёнка — контроль не действует. Откройте «Настройки».", "⚠ Не вибрано жодного облікового запису дитини — відкрийте «Налаштування»."), W - 40, Theme.Red));
            col.Controls.Add(nowCard);

            // ---- быстрое управление базой игровых сайтов (одной кнопкой)
            int packCount = Catalog.ActivePackDomains(cfg).Distinct().Count();
            string packStatus = cfg.GamingSitesPackMode == AppMode.Blocked ? L.T("⛔ Gaming websites (" + packCount + ") are ALWAYS BLOCKED", "⛔ Игровые сайты (" + packCount + ") ЗАПРЕЩЕНЫ ВСЕГДА", "⛔ Ігрові сайти (" + packCount + ") ЗАБОРОНЕНІ ЗАВЖДИ")
                              : cfg.GamingSitesPackMode == AppMode.Schedule ? L.T("🕒 Gaming websites (" + packCount + ") follow SCHEDULE", "🕒 Игровые сайты (" + packCount + ") работают ПО РАСПИСАНИЮ", "🕒 Ігрові сайти (" + packCount + ") працюють ЗА РОЗКЛАДОМ")
                              : L.T("✅ Gaming websites pack (" + packCount + ") is ALLOWED", "✅ База игровых сайтов (" + packCount + ") РАЗРЕШЕНА", "✅ База ігрових сайтів (" + packCount + ") ДОЗВОЛЕНА");
            Color packBg = cfg.GamingSitesPackMode == AppMode.Blocked ? Theme.RedBg
                         : cfg.GamingSitesPackMode == AppMode.Schedule ? Theme.OrangeBg : Theme.GreenBg;
            var packRow = Theme.Row();
            packRow.Dock = DockStyle.None;
            Button bpBlock = Theme.Danger(L.T("⛔  Block all gaming sites", "⛔  Запретить все игровые сайты", "⛔  Заборонити всі ігрові сайти"));
            Button bpSched = Theme.Secondary(L.T("🕒  By schedule", "🕒  По расписанию", "🕒  За розкладом"));
            Button bpAllow = Theme.Success(L.T("✅  Allow gaming sites", "✅  Разрешить игровые сайты", "✅  Дозволити ігрові сайти"));
            bpBlock.Click += delegate { SetPack(main, AppMode.Blocked); };
            bpSched.Click += delegate { SetPack(main, AppMode.Schedule); };
            bpAllow.Click += delegate { SetPack(main, AppMode.Allowed); };
            packRow.Controls.AddRange(new Control[] { bpBlock, bpSched, bpAllow });
            col.Controls.Add(Theme.Card(packBg, W,
                new Label { Text = packStatus, Font = Theme.F(13, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, Theme.S(6)) },
                Theme.Para(L.T("Built-in database: browser & Flash games, .io games, online games, stores, publishers & cloud gaming.", "Встроенная база: браузерные и флеш-игры, .io-игры, онлайн-игры, магазины, издатели и облачный гейминг.", "Вбудована база: браузерні та флеш-ігри, .io-ігри, онлайн-ігри, магазини, видавці та хмарний геймінг."), W - 40, Theme.Muted, 10f),
                packRow));

            // ---- быстрые действия
            col.Controls.Add(Theme.H2(L.T("Quick actions", "Быстрые действия", "Швидкі дії")));
            var row = Theme.Row();
            row.Dock = DockStyle.None;
            row.MaximumSize = new Size(Theme.S(W + 20), 0);
            Button add = Theme.Primary(L.T("➕  Block a game", "➕  Запретить игру", "➕  Заборонити гру"));
            add.Click += delegate { if (ProgramsPage.AddFromFile(this)) main.Navigate("apps"); };
            Button sch = Theme.Secondary(L.T("🕒  Edit schedule", "🕒  Изменить расписание", "🕒  Змінити розклад"));
            sch.Click += delegate { main.Navigate("schedule"); };
            Button p1 = Theme.Secondary(L.T("⏸  Pause 1 hour", "⏸  Пауза на 1 час", "⏸  Пауза на 1 год"));
            p1.Click += delegate { Pause(main, 1); };
            Button p3 = Theme.Secondary(L.T("⏸  Pause 3 hours", "⏸  Пауза на 3 часа", "⏸  Пауза на 3 год"));
            p3.Click += delegate { Pause(main, 3); };
            row.Controls.AddRange(new Control[] { add, sch, p1, p3 });
            col.Controls.Add(row);

            // ---- последние события
            col.Controls.Add(Theme.H2(L.T("Recent events", "Последние события", "Останні події")));
            var lv = Theme.List(L.En ? new[] { "When", "User", "Event" } : L.Uk ? new[] { "Коли", "Хто", "Що сталося" } : new[] { "Когда", "Кто", "Что произошло" }, new[] { 150, 130, 560 });
            lv.Dock = DockStyle.None;
            lv.Size = new Size(Theme.S(W), Theme.S(260));
            List<JournalEntry> entries = Journal.ReadLast(7);
            foreach (JournalEntry e in entries)
                lv.Items.Add(new ListViewItem(new[] { JournalPage.TimeText(e.Time), e.User, e.Text }));
            if (entries.Count == 0) lv.Items.Add(new ListViewItem(new[] { "", "", "Событий пока нет" }) { ForeColor = Theme.Muted });
            Theme.StretchLast(lv);
            col.Controls.Add(lv);
            var more = new LinkLabel { Text = "Открыть весь журнал →", AutoSize = true, Margin = new Padding(0, Theme.S(6), 0, 0) };
            more.LinkClicked += delegate { main.Navigate("journal"); };
            col.Controls.Add(more);
        }

        static void SetPack(MainForm main, AppMode m)
        {
            ConfigStore.Update(c => c.GamingSitesPackMode = m);
            Journal.Write(Environment.UserName, "База игровых сайтов: " + Texts.Mode(m));
            main.Navigate("home");
        }

        static void Pause(MainForm main, int hours)
        {
            DateTime until = DateTime.Now.AddHours(hours);
            ConfigStore.Update(c => c.PauseUntil = until);
            Journal.Write(Environment.UserName, "Контроль приостановлен родителем до " + until.ToString("HH:mm"));
            main.Navigate("home");
        }
    }

    // ================================================================= Программы и игры
    public class ProgramsPage : UserControl
    {
        readonly ListView lv;

        public ProgramsPage()
        {
            BackColor = Theme.Bg;
            // ---- Программы и игры
            var bar = Theme.Row();
            Button bFile = Theme.Primary(L.T("➕  Choose game on PC…", "➕  Выбрать игру на компьютере…", "➕  Обрати гру на комп’ютері…"));
            Button bRun = Theme.Secondary(L.T("🖥  Pick from running…", "🖥  Выбрать из запущенных…", "🖥  Обрати із запущених…"));
            Button bPop = Theme.Secondary(L.T("⭐  Popular games…", "⭐  Популярные игры…", "⭐  Популярні ігри…"));
            Button bEdit = Theme.Secondary(L.T("✏  Edit", "✏  Изменить", "✏  Змінити"));
            Button bDel = Theme.Secondary(L.T("🗑  Remove", "🗑  Удалить", "🗑  Видалити"));
            bFile.Click += delegate { if (AddFromFile(this)) Reload(); };
            bRun.Click += delegate { AddFromRunning(); };
            bPop.Click += delegate { AddPopular(); };
            bEdit.Click += delegate { EditSelected(); };
            bDel.Click += delegate { DeleteSelected(); };
            bar.Controls.AddRange(new Control[] { bFile, bRun, bPop, bEdit, bDel });

            lv = Theme.List(L.En ? new[] { "Program", "Rule", "Detection method", "Added" }
                : L.Uk ? new[] { "Програма", "Що дозволено", "Як розпізнаємо програму", "Додано" }
                : new[] { "Программа", "Что разрешено", "Как узнаём программу", "Добавлено" }, new[] { 250, 230, 420, 170 });
            lv.DoubleClick += delegate { EditSelected(); };
            var menu = new ContextMenuStrip { Font = Theme.Base };
            foreach (AppMode m in new[] { AppMode.Blocked, AppMode.Schedule, AppMode.Allowed })
            {
                AppMode mode = m;
                menu.Items.Add(Texts.Mode(m), null, delegate { SetMode(mode); });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("✏ Edit…", "✏ Изменить…", "✏ Змінити…"), null, delegate { EditSelected(); });
            menu.Items.Add(L.T("🗑 Remove", "🗑 Удалить", "🗑 Видалити"), null, delegate { DeleteSelected(); });
            lv.ContextMenuStrip = menu;

            Controls.Add(Theme.Page(L.T("Games & Apps", "Программы и игры", "Ігри та програми"),
                L.T("Choose which games and apps your child can run. Blocked apps close immediately — even if renamed or copied. Right-click a row to quickly change its mode.",
                    "Здесь вы решаете, какие игры и программы ребёнку можно запускать. Запрещённые программы закрываются сразу после запуска — даже если файл переименовали или скопировали. Чтобы быстро изменить режим, нажмите на строку правой кнопкой мыши.",
                    "Тут ви вирішуєте, які ігри та програми дитині можна запускати. Заборонені програми закриваються одразу після запуску — навіть якщо файл перейменували або скопіювали. Натисніть правою кнопкою на рядок для швидкої зміни режиму."), bar, lv));
            Reload();
        }

        void Reload()
        {
            Config cfg = ConfigStore.Read();
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (AppRule r in cfg.Apps.OrderBy(a => a.Mode).ThenBy(a => a.Name))
            {
                var it = new ListViewItem(new[]
                {
                    r.Name, Texts.Mode(r.Mode), RuleEngine.Describe(r),
                    (r.Added == DateTime.MinValue ? "" : r.Added.ToString("dd.MM.yyyy")) + (r.AutoDetected ? " · найдена сама" : "")
                });
                it.Tag = r.Id;
                it.BackColor = Texts.ModeBack(r.Mode);
                it.ToolTipText = r.ExamplePath;
                lv.Items.Add(it);
            }
            if (cfg.Apps.Count == 0)
                lv.Items.Add(new ListViewItem(new[] { "Список пуст", "", "Нажмите «Выбрать игру на компьютере» или «Популярные игры»", "" }) { ForeColor = Theme.Muted });
            lv.EndUpdate();
            Theme.StretchLast(lv);
        }

        string SelectedId()
        {
            if (lv.SelectedItems.Count == 0) return null;
            return lv.SelectedItems[0].Tag as string;
        }

        void SetMode(AppMode mode)
        {
            string id = SelectedId();
            if (id == null) return;
            ConfigStore.Update(c => { foreach (AppRule r in c.Apps) if (r.Id == id) r.Mode = mode; });
            Reload();
        }

        void EditSelected()
        {
            string id = SelectedId();
            if (id == null) { Theme.Info(this, "Сначала выберите программу в списке."); return; }
            AppRule rule = ConfigStore.Read().Apps.FirstOrDefault(r => r.Id == id);
            if (rule == null) return;
            using (var f = new RuleEditForm(rule.Clone(), false))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                AppRule edited = f.Rule;
                ConfigStore.Update(c =>
                {
                    int i = c.Apps.FindIndex(r => r.Id == id);
                    if (i >= 0) c.Apps[i] = edited;
                });
            }
            Reload();
        }

        void DeleteSelected()
        {
            string id = SelectedId();
            if (id == null) { Theme.Info(this, "Сначала выберите программу в списке."); return; }
            if (!Theme.Ask(this, "Удалить «" + lv.SelectedItems[0].Text + "» из списка?\nПосле удаления программа больше не будет контролироваться " +
                                 "(но может снова попасть в список, если её распознают как игру).")) return;
            ConfigStore.Update(c => c.Apps.RemoveAll(r => r.Id == id));
            Reload();
        }

        public static bool AddFromFile(IWin32Window owner)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "Выберите игру: её ярлык на рабочем столе или файл .exe в папке игры";
                dlg.Filter = "Программы и ярлыки (*.exe; *.lnk)|*.exe;*.lnk|Все файлы|*.*";
                dlg.DereferenceLinks = true;
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                if (dlg.ShowDialog(owner) != DialogResult.OK) return false;
                string path = dlg.FileName;
                if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    Theme.Error(owner, "Выбранный файл не является программой (.exe).\n\nЕсли это ярлык Steam или другого магазина, запустите игру " +
                                       "и воспользуйтесь кнопкой «Выбрать из запущенных».");
                    return false;
                }
                return AddFromPath(owner, path);
            }
        }

        public static bool AddFromPath(IWin32Window owner, string path)
        {
            if (Util.IsProtectedPath(path))
            {
                Theme.Error(owner, "Это системная программа Windows — её нельзя запрещать, иначе компьютер может перестать работать.");
                return false;
            }
            Cursor.Current = Cursors.WaitCursor;
            FileFacts f = FileInspector.Get(path);
            if (f == null) { Theme.Error(owner, "Не удалось прочитать файл."); return false; }
            AppRule rule = RuleEngine.FromFacts(f, AppMode.Blocked, true);
            Cursor.Current = Cursors.Default;
            using (var form = new RuleEditForm(rule, true))
            {
                if (form.ShowDialog(owner) != DialogResult.OK) return false;
                AppRule r = form.Rule;
                ConfigStore.Update(c => c.Apps.Add(r));
                Journal.Write(Environment.UserName, "Родитель добавил программу «" + r.Name + "»: " + Texts.Mode(r.Mode));
                return true;
            }
        }

        void AddFromRunning()
        {
            using (var f = new ProcessPickForm())
            {
                if (f.ShowDialog(this) != DialogResult.OK || f.SelectedPath == null) return;
                if (AddFromPath(this, f.SelectedPath)) Reload();
            }
        }

        void AddPopular()
        {
            Config cfg = ConfigStore.Read();
            var items = Catalog.Games.Select(g => new PickItem { Text = g.Name, Tag = g, Exists = cfg.Apps.Any(a => a.Name == g.Name) }).ToList();
            using (var f = new CatalogPickForm("Популярные игры и магазины игр",
                "Отметьте игры, которые нужно контролировать. Программа узнаёт их по имени файла и цифровой подписи издателя.",
                items, new[] { "🕒 Только в игровое время", "⛔ Запрещено всегда" }))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                AppMode mode = f.ModeIndex == 0 ? AppMode.Schedule : AppMode.Blocked;
                var rules = f.Selected.Cast<CatalogGame>().Select(g => g.ToRule(mode)).ToList();
                ConfigStore.Update(c => { foreach (AppRule r in rules) if (!c.Apps.Any(a => a.Name == r.Name)) c.Apps.Add(r); });
            }
            Reload();
        }
    }

    // ================================================================= Сайты
    public class SitesPage : UserControl
    {
        readonly ListView lv;
        readonly TextBox input;
        readonly ComboBox mode;
        readonly Label packTitle;
        readonly Panel packCard;
        readonly Dictionary<string, CheckBox> catChecks = new Dictionary<string, CheckBox>();
        bool loadingCats;

        public SitesPage()
        {
            BackColor = Theme.Bg;
            var top = Theme.Column();
            top.Dock = DockStyle.Fill;

            // ---- Встроенная база игровых сайтов (одной кнопкой)
            var packRow = Theme.Row();
            packRow.Dock = DockStyle.None;
            Button bpBlock = Theme.Danger(L.T("⛔  Block all gaming sites", "⛔  Запретить все игровые сайты", "⛔  Заборонити всі ігрові сайти"));
            Button bpSched = Theme.Secondary(L.T("🕒  By schedule", "🕒  По расписанию", "🕒  За розкладом"));
            Button bpAllow = Theme.Success(L.T("✅  Allow all gaming sites", "✅  Разрешить все игровые сайты", "✅  Дозволити всі ігрові сайти"));
            bpBlock.Click += delegate { SetPackMode(AppMode.Blocked); };
            bpSched.Click += delegate { SetPackMode(AppMode.Schedule); };
            bpAllow.Click += delegate { SetPackMode(AppMode.Allowed); };
            packRow.Controls.AddRange(new Control[] { bpBlock, bpSched, bpAllow });

            packTitle = new Label { Font = Theme.F(13, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, Theme.S(4)) };
            var catsRow = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = true,
                MaximumSize = new Size(Theme.S(880), 0),
                Margin = new Padding(0, Theme.S(4), 0, Theme.S(4))
            };
            foreach (SiteCategory cat in Catalog.SiteCategories)
            {
                string cid = cat.Id;
                var cb = new CheckBox
                {
                    Text = cat.DisplayName + " (" + cat.Domains.Length + ")",
                    UseMnemonic = false,
                    AutoSize = true,
                    Font = Theme.F(9.5f),
                    Margin = new Padding(0, 0, Theme.S(14), Theme.S(4))
                };
                cb.CheckedChanged += delegate { if (!loadingCats) SaveCategories(); };
                catChecks[cid] = cb;
                catsRow.Controls.Add(cb);
            }
            packCard = Theme.Card(Theme.OrangeBg, 860, packTitle, packRow, catsRow);
            top.Controls.Add(packCard);

            var addRow = Theme.Row();
            addRow.Controls.Add(new Label { Text = L.T("Custom site:", "Свой сайт:", "Свій сайт:"), AutoSize = true, Margin = new Padding(0, Theme.S(8), Theme.S(6), 0) });
            input = new TextBox { Width = Theme.S(280), Font = Theme.F(12), Margin = new Padding(0, Theme.S(3), Theme.S(10), 0) };
            mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(240), Font = Theme.F(11), Margin = new Padding(0, Theme.S(4), Theme.S(10), 0) };
            mode.Items.Add(Texts.Site(SiteMode.Blocked));
            mode.Items.Add(Texts.Site(SiteMode.Schedule));
            mode.SelectedIndex = 0;
            Button add = Theme.Primary(L.T("➕  Add website", "➕  Добавить сайт", "➕  Додати сайт"));
            add.Click += delegate { AddSite(); };
            input.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddSite(); } };
            addRow.Controls.AddRange(new Control[] { input, mode, add });

            var bar = Theme.Row();
            Button pop = Theme.Secondary(L.T("⭐  Pick individual sites…", "⭐  Выбрать отдельные сайты…", "⭐  Обрати окремі сайти…"));
            Button toggle = Theme.Secondary(L.T("🔁  Toggle mode", "🔁  Сменить режим", "🔁  Змінити режим"));
            Button del = Theme.Secondary(L.T("🗑  Remove", "🗑  Удалить", "🗑  Видалити"));
            pop.Click += delegate { AddPopular(); };
            toggle.Click += delegate { Toggle(); };
            del.Click += delegate { Delete(); };
            bar.Controls.AddRange(new Control[] { pop, toggle, del });
            top.Controls.Add(addRow);
            top.Controls.Add(bar);

            lv = Theme.List(L.En ? new[] { "Custom website", "Rule", "Added" } : L.Uk ? new[] { "Додатковий сайт", "Що дозволено", "Додано" } : new[] { "Дополнительный сайт", "Что разрешено", "Добавлен" }, new[] { 340, 280, 300 });
            lv.DoubleClick += delegate { Toggle(); };
            Controls.Add(Theme.Page(L.T("Gaming Websites", "Игровые сайты", "Ігрові сайти"),
                L.T("Built-in database of " + Catalog.TotalPackDomains() + " gaming domains (browser, Flash, .io, online games, stores, publishers & cloud gaming) controlled with one click and by schedule. Add custom domains below.",
                    "Встроенная база из " + Catalog.TotalPackDomains() + " игровых сайтов (браузерные, флеш, .io, онлайн-игры, магазины, издатели и облачный гейминг) управляется одной кнопкой и через расписание. Ниже можно добавить любые свои сайты.",
                    "Вбудована база з " + Catalog.TotalPackDomains() + " ігрових сайтів (браузерні, флеш, .io, онлайн-ігри, магазини, видавці та хмарний геймінг) керується однією кнопкою та через розклад. Нижче можна додати власні сайти."), top, lv));
            Reload();
        }

        void SetPackMode(AppMode m)
        {
            ConfigStore.Update(c => c.GamingSitesPackMode = m);
            Journal.Write(Environment.UserName, "База игровых сайтов: " + Texts.Mode(m));
            Reload();
        }

        void SaveCategories()
        {
            var disabled = catChecks.Where(kv => !kv.Value.Checked).Select(kv => kv.Key).ToList();
            ConfigStore.Update(c => c.DisabledSiteCategories = disabled);
            ReloadPackHeader(ConfigStore.Read());
        }

        void ReloadPackHeader(Config cfg)
        {
            loadingCats = true;
            var dis = new HashSet<string>(cfg.DisabledSiteCategories, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in catChecks) kv.Value.Checked = !dis.Contains(kv.Key);
            int cnt = Catalog.ActivePackDomains(cfg).Distinct().Count();
            packTitle.Text = cfg.GamingSitesPackMode == AppMode.Blocked
                ? L.T("⛔ Built-in gaming websites database (" + cnt + " domains): ALWAYS BLOCKED", "⛔ Встроенная база игровых сайтов (" + cnt + " доменов): ЗАПРЕЩЕНА ВСЕГДА", "⛔ Вбудована база ігрових сайтів (" + cnt + " доменів): ЗАБОРОНЕНА ЗАВЖДИ")
                : cfg.GamingSitesPackMode == AppMode.Schedule
                    ? L.T("🕒 Built-in gaming websites database (" + cnt + " domains): BY SCHEDULE", "🕒 Встроенная база игровых сайтов (" + cnt + " доменов): ПО РАСПИСАНИЮ", "🕒 Вбудована база ігрових сайтів (" + cnt + " доменів): ЗА РОЗКЛАДОМ")
                    : L.T("✅ Built-in gaming websites database (" + cnt + " domains): ALLOWED (OFF)", "✅ Встроенная база игровых сайтов (" + cnt + " доменов): РАЗРЕШЕНА (отключена)", "✅ Вбудована база ігрових сайтів (" + cnt + " доменів): ДОЗВОЛЕНА (вимкнена)");
            packCard.BackColor = cfg.GamingSitesPackMode == AppMode.Blocked ? Theme.RedBg
                               : cfg.GamingSitesPackMode == AppMode.Schedule ? Theme.OrangeBg : Theme.GreenBg;
            loadingCats = false;
        }

        void Reload()
        {
            Config cfg = ConfigStore.Read();
            ReloadPackHeader(cfg);
            lv.BeginUpdate();
            lv.Items.Clear();
            foreach (SiteRule s in cfg.Sites.OrderBy(x => x.Mode).ThenBy(x => x.Domain))
            {
                var it = new ListViewItem(new[]
                {
                    s.Domain, Texts.Site(s.Mode),
                    (s.Added == DateTime.MinValue ? "" : s.Added.ToString("dd.MM.yyyy")) + (s.AutoDetected ? L.T(" · auto-detected (WASD)", " · найден сам (по клавишам WASD)", " · знайдено автоматично (WASD)") : "")
                });
                it.Tag = s.Domain;
                it.BackColor = s.Mode == SiteMode.Blocked ? Theme.RedBg : Theme.OrangeBg;
                lv.Items.Add(it);
            }
            if (cfg.Sites.Count == 0) lv.Items.Add(new ListViewItem(new[] { "Дополнительных сайтов нет", "", "Действует встроенная база выше" }) { ForeColor = Theme.Muted });
            lv.EndUpdate();
            Theme.StretchLast(lv);
        }

        void AddSite()
        {
            string d = Util.NormalizeDomain(input.Text);
            if (d == null) { Theme.Error(this, "Не похоже на адрес сайта. Пример правильного адреса: roblox.com"); return; }
            SiteMode m = mode.SelectedIndex == 0 ? SiteMode.Blocked : SiteMode.Schedule;
            ConfigStore.Update(c =>
            {
                c.Sites.RemoveAll(s => s.Domain == d);
                c.Sites.Add(new SiteRule { Domain = d, Mode = m, Added = DateTime.Now });
            });
            input.Clear();
            Reload();
        }

        string Selected() { return lv.SelectedItems.Count == 0 ? null : lv.SelectedItems[0].Tag as string; }

        void Toggle()
        {
            string d = Selected();
            if (d == null) { Theme.Info(this, "Сначала выберите сайт в списке."); return; }
            ConfigStore.Update(c =>
            {
                foreach (SiteRule s in c.Sites) if (s.Domain == d) s.Mode = s.Mode == SiteMode.Blocked ? SiteMode.Schedule : SiteMode.Blocked;
            });
            Reload();
        }

        void Delete()
        {
            string d = Selected();
            if (d == null) { Theme.Info(this, "Сначала выберите сайт в списке."); return; }
            if (!Theme.Ask(this, "Разблокировать и удалить из списка сайт " + d + "?")) return;
            ConfigStore.Update(c => c.Sites.RemoveAll(s => s.Domain == d));
            Reload();
        }

        void AddPopular()
        {
            Config cfg = ConfigStore.Read();
            var items = Catalog.Sites.Select(s => new PickItem { Text = s, Tag = s, Exists = cfg.Sites.Any(x => x.Domain == s) }).ToList();
            using (var f = new CatalogPickForm("Популярные игровые сайты", "Отметьте сайты, которые нужно контролировать.", items,
                new[] { "🕒 Только в игровое время", "⛔ Заблокирован всегда" }))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                SiteMode m = f.ModeIndex == 0 ? SiteMode.Schedule : SiteMode.Blocked;
                var list = f.Selected.Cast<string>().ToList();
                ConfigStore.Update(c =>
                {
                    foreach (string s in list)
                        if (!c.Sites.Any(x => x.Domain == s)) c.Sites.Add(new SiteRule { Domain = s, Mode = m, Added = DateTime.Now });
                });
            }
            Reload();
        }
    }

    // ================================================================= Расписание
    public class SchedulePage : UserControl
    {
        readonly ListView lv;
        readonly WeekView week;
        readonly CheckBox warn;
        bool loading;

        public SchedulePage()
        {
            BackColor = Theme.Bg;
            var bar = Theme.Row();
            Button addAllow = Theme.Primary(L.T("➕  Allow play time", "➕  Разрешить игровое время", "➕  Дозволити ігровий час"));
            Button addBlock = Theme.Danger(L.T("⛔  Block by schedule", "⛔  Запретить по расписанию", "⛔  Заборонити за розкладом"));
            Button edit = Theme.Secondary(L.T("✏  Edit", "✏  Изменить", "✏  Змінити"));
            Button del = Theme.Secondary(L.T("🗑  Remove", "🗑  Удалить", "🗑  Видалити"));
            addAllow.Click += delegate { Add(false); };
            addBlock.Click += delegate { Add(true); };
            edit.Click += delegate { Edit(); };
            del.Click += delegate { Delete(); };
            bar.Controls.AddRange(new Control[] { addAllow, addBlock, edit, del });

            var body = new TableLayoutPanel { ColumnCount = 1, RowCount = 4 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(190)));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            lv = Theme.List(L.En ? new[] { "Action", "Days of week", "Time", "Duration" } : L.Uk ? new[] { "Дія", "Дні тижня", "Час", "Тривалість" } : new[] { "Действие", "Дни недели", "Время", "Длительность" }, new[] { 250, 240, 250, 140 });
            lv.DoubleClick += delegate { Edit(); };
            body.Controls.Add(lv, 0, 0);
            body.Controls.Add(Theme.H2(L.T("Weekly overview (green = allowed, red = blocked):", "Сетка недели (зелёным — можно играть, красным — запрещено):", "Сітка тижня (зеленим — можна грати, червоним — заборонено):")), 0, 1);
            week = new WeekView { Dock = DockStyle.Fill, MinimumSize = new Size(0, Theme.S(240)) };
            body.Controls.Add(week, 0, 2);
            warn = new CheckBox { Text = L.T("Warn child 5 minutes before play time ends", "Предупреждать ребёнка за 5 минут до конца игрового времени", "Попереджати дитину за 5 хвилин до кінця ігрового часу"), AutoSize = true, Margin = new Padding(0, Theme.S(8), 0, 0) };
            warn.CheckedChanged += delegate
            {
                if (loading) return;
                bool v = warn.Checked;
                ConfigStore.Update(c => c.WarnBeforeEnd = v);
            };
            body.Controls.Add(warn, 0, 3);

            Controls.Add(Theme.Page(L.T("Schedule for Games & Gaming Sites", "Расписание для игр и игровых сайтов", "Розклад для ігор та ігрових сайтів"),
                L.T("Set both allowed play hours and explicit blocked windows (e.g. Mon–Tue 09:00–18:00 during school/homework). Explicit blocks always take priority.",
                    "Вы можете задать часы, когда играть МОЖНО, и часы, когда игры и игровые сайты ЗАПРЕЩЕНЫ (например, Пн–Вт 09:00–18:00 во время учёбы). Явный запрет всегда главнее разрешения.",
                    "Ви можете задати години, коли грати МОЖНА, та години, коли ігри й ігрові сайти ЗАБОРОНЕНІ (наприклад, Пн–Вт 09:00–18:00 під час навчання). Явна заборона завжди має пріоритет."), bar, body));
            Reload();
        }

        void Reload()
        {
            loading = true;
            Config cfg = ConfigStore.Read();
            lv.BeginUpdate();
            lv.Items.Clear();
            for (int i = 0; i < cfg.Schedule.Count; i++)
            {
                TimeSlot s = cfg.Schedule[i];
                int d = ScheduleLogic.Duration(s);
                var it = new ListViewItem(new[]
                {
                    ScheduleLogic.ActionText(s),
                    ScheduleLogic.DaysText(s.DaysMask), ScheduleLogic.TimeRange(s),
                    ((d / 60 > 0 ? d / 60 + L.T(" h ", " ч ", " год ") : "") + (d % 60 > 0 ? d % 60 + L.T(" min", " мин", " хв") : "")).Trim()
                });
                it.Tag = i;
                it.BackColor = s.IsBlock ? Theme.RedBg : Theme.GreenBg;
                lv.Items.Add(it);
            }
            if (cfg.Schedule.Count == 0)
                lv.Items.Add(new ListViewItem(new[] { "Расписание не задано", "", "Игры «по расписанию» запрещены всегда", "" }) { ForeColor = Theme.Muted });
            lv.EndUpdate();
            Theme.StretchLast(lv);
            week.Cfg = cfg;
            week.Invalidate();
            warn.Checked = cfg.WarnBeforeEnd;
            loading = false;
        }

        int SelectedIndex() { return lv.SelectedItems.Count == 0 || !(lv.SelectedItems[0].Tag is int) ? -1 : (int)lv.SelectedItems[0].Tag; }

        void Add(bool isBlock)
        {
            var slot = isBlock
                ? new TimeSlot { DaysMask = 0x03, FromMin = 9 * 60, ToMin = 18 * 60, IsBlock = true, Target = ScheduleTarget.Both }
                : new TimeSlot { DaysMask = 0x1F, FromMin = 16 * 60, ToMin = 18 * 60, IsBlock = false, Target = ScheduleTarget.Both };
            using (var f = new ScheduleEditForm(slot))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                TimeSlot s = f.Slot;
                ConfigStore.Update(c => c.Schedule.Add(s));
            }
            Reload();
        }

        void Edit()
        {
            int i = SelectedIndex();
            if (i < 0) { Theme.Info(this, "Сначала выберите строку в списке."); return; }
            Config cfg = ConfigStore.Read();
            if (i >= cfg.Schedule.Count) return;
            TimeSlot old = cfg.Schedule[i];
            using (var f = new ScheduleEditForm(new TimeSlot { DaysMask = old.DaysMask, FromMin = old.FromMin, ToMin = old.ToMin, IsBlock = old.IsBlock, Target = old.Target }))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                TimeSlot s = f.Slot;
                ConfigStore.Update(c => { if (i < c.Schedule.Count) c.Schedule[i] = s; });
            }
            Reload();
        }

        void Delete()
        {
            int i = SelectedIndex();
            if (i < 0) { Theme.Info(this, "Сначала выберите строку в списке."); return; }
            if (!Theme.Ask(this, "Удалить это игровое время?")) return;
            ConfigStore.Update(c => { if (i < c.Schedule.Count) c.Schedule.RemoveAt(i); });
            Reload();
        }
    }

    /// <summary>Наглядная сетка недели: зелёным отмечено игровое время.</summary>
    public class WeekView : Control
    {
        public Config Cfg;

        public WeekView()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.White;
            Font = Theme.F(10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            if (Cfg == null) return;
            int left = Theme.S(48), top = Theme.S(28), right = Theme.S(14);
            int rowH = Math.Max(Theme.S(22), Math.Min(Theme.S(40), (Height - top - Theme.S(8)) / 7));
            float gridW = Width - left - right;
            float hourW = gridW / 24f;
            DateTime now = DateTime.Now;
            int today = ScheduleLogic.DayIndex(now.DayOfWeek);

            using (var muted = new SolidBrush(Theme.Muted))
            using (var textB = new SolidBrush(Theme.Text))
            using (var bgB = new SolidBrush(Color.FromArgb(238, 241, 246)))
            using (var greenB = new SolidBrush(Color.FromArgb(76, 175, 80)))
            using (var redBlockB = new SolidBrush(Color.FromArgb(229, 115, 115)))
            using (var linePen = new Pen(Color.FromArgb(255, 255, 255), 1))
            {
                for (int h = 0; h <= 24; h += 2)
                {
                    string t = h.ToString("00");
                    SizeF sz = g.MeasureString(t, Font);
                    g.DrawString(t, Font, muted, left + h * hourW - sz.Width / 2, Theme.S(4));
                }
                for (int d = 0; d < 7; d++)
                {
                    float y = top + d * rowH;
                    var rowRect = new RectangleF(left, y + 3, gridW, rowH - 6);
                    g.FillRectangle(bgB, rowRect);
                    g.DrawString(ScheduleLogic.DayShort[d], d == today ? Theme.F(10, FontStyle.Bold) : Font, d >= 5 ? muted : textB, Theme.S(8), y + rowH / 2f - Theme.S(9));

                    int start = -1;
                    int prevState = 0; // 0=neutral, 1=allow(green), 2=block(red)
                    for (int m = 0; m <= 24 * 60; m += 5)
                    {
                        int st = 0;
                        if (m < 24 * 60)
                        {
                            bool blk = Cfg.Schedule.Any(s => s.IsBlock && ScheduleLogic.InSlot(s, d, m));
                            bool alw = Cfg.Schedule.Any(s => !s.IsBlock && ScheduleLogic.InSlot(s, d, m));
                            st = blk ? 2 : (alw ? 1 : 0);
                        }
                        if (st != prevState)
                        {
                            if (prevState != 0 && start >= 0)
                                g.FillRectangle(prevState == 2 ? redBlockB : greenB, left + start / 60f * hourW, y + 3, (m - start) / 60f * hourW, rowH - 6);
                            start = st != 0 ? m : -1;
                            prevState = st;
                        }
                    }
                    for (int h = 1; h < 24; h++) g.DrawLine(linePen, left + h * hourW, y + 3, left + h * hourW, y + rowH - 3);
                }
                float nx = left + (now.Hour * 60 + now.Minute) / 60f * hourW;
                float ny = top + today * rowH;
                using (var red = new Pen(Theme.Red, Theme.S(3)))
                    g.DrawLine(red, nx, ny, nx, ny + rowH);
                using (var redB = new SolidBrush(Theme.Red))
                    g.DrawString(L.T("now", "сейчас", "зараз"), Theme.F(8.5f), redB, nx + 3, ny + rowH - Theme.S(4));
            }
        }
    }

    // ================================================================= Журнал
    public class JournalPage : UserControl
    {
        readonly ListView lv;

        public static string TimeText(DateTime t)
        {
            if (t.Date == DateTime.Today) return L.T("today ", "сегодня ", "сьогодні ") + t.ToString("HH:mm");
            if (t.Date == DateTime.Today.AddDays(-1)) return L.T("yesterday ", "вчера ", "вчора ") + t.ToString("HH:mm");
            return t.ToString("dd.MM.yyyy HH:mm");
        }

        public JournalPage()
        {
            BackColor = Theme.Bg;
            var bar = Theme.Row();
            Button refresh = Theme.Secondary(L.T("🔄  Refresh", "🔄  Обновить", "🔄  Оновити"));
            Button clear = Theme.Secondary(L.T("🗑  Clear log", "🗑  Очистить журнал", "🗑  Очистити журнал"));
            refresh.Click += delegate { Reload(); };
            clear.Click += delegate
            {
                if (!Theme.Ask(this, L.T("Clear event log?", "Очистить журнал событий?", "Очистити журнал подій?"))) return;
                Journal.Clear();
                Journal.Write(Environment.UserName, "Журнал очищен родителем");
                Reload();
            };
            bar.Controls.AddRange(new Control[] { refresh, clear });
            lv = Theme.List(L.En ? new[] { "When", "Account", "Event" } : L.Uk ? new[] { "Коли", "Обліковий запис", "Що сталося" } : new[] { "Когда", "Учётная запись", "Что произошло" }, new[] { 170, 160, 700 });
            Controls.Add(Theme.Page(L.T("Event Log", "Журнал событий", "Журнал подій"),
                L.T("Shows which games your child tried to launch and actions taken by KidGuard. If an app was closed by mistake, set it to Always Allowed in Games & Apps.",
                    "Здесь видно, какие игры пытался запустить ребёнок и что сделала программа. Если игра была закрыта по ошибке, откройте «Программы и игры» и выберите для неё «✅ Разрешено всегда».",
                    "Тут видно, які ігри намагалася запустити дитина і що зробила програма. Якщо програму закрито помилково, відкрийте «Ігри та програми» і виберіть «✅ Дозволено завжди»."), bar, lv));
            Reload();
        }

        void Reload()
        {
            lv.BeginUpdate();
            lv.Items.Clear();
            List<JournalEntry> list = Journal.ReadLast(500);
            foreach (JournalEntry e in list)
            {
                var it = new ListViewItem(new[] { TimeText(e.Time), e.User, e.Text });
                if (e.Text.StartsWith("Обнаружена") || e.Text.StartsWith("Закрыта")) it.BackColor = Theme.RedBg;
                else if (e.Text.Contains("неверн") || e.Text.Contains("неудачн") || e.Text.Contains("отключена")) it.BackColor = Theme.OrangeBg;
                lv.Items.Add(it);
            }
            if (list.Count == 0) lv.Items.Add(new ListViewItem(new[] { "", "", "Событий пока нет" }) { ForeColor = Theme.Muted });
            lv.EndUpdate();
            Theme.StretchLast(lv);
        }
    }

    // ================================================================= Настройки
    public class SettingsPage : UserControl
    {
        readonly CheckedListBox users;
        readonly CheckBox wasd, doh;
        readonly ComboBox sens, action, detMode;
        readonly Label adminWarn;
        readonly List<UserAccount> accounts;
        bool loading = true;

        public SettingsPage(MainForm main)
        {
            BackColor = Theme.Bg;
            const int W = 860;
            Config cfg = ConfigStore.Read();
            var col = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            Controls.Add(col);
            col.Controls.Add(Theme.Title(L.T("Settings", "Настройки", "Налаштування")));

            // ---- язык интерфейса (EN / RU / UK)
            col.Controls.Add(Theme.H2(L.T("🌐  Interface Language", "🌐  Язык интерфейса", "🌐  Мова інтерфейсу")));
            var langBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(320), Font = Theme.Base, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            langBox.Items.AddRange(new object[] { "English (EN)", "Русский (RU)", "Українська (UK)" });
            langBox.SelectedIndex = L.Code == "en" ? 0 : L.Code == "uk" ? 2 : 1;
            langBox.SelectedIndexChanged += delegate
            {
                if (loading) return;
                string code = langBox.SelectedIndex == 0 ? "en" : langBox.SelectedIndex == 2 ? "uk" : "ru";
                main.SwitchLanguage(code);
            };
            col.Controls.Add(langBox);

            // ---- пользователи
            col.Controls.Add(Theme.H2(L.T("👤  Child Windows Accounts", "👤  Учётные записи ребёнка", "👤  Облікові записи дитини")));
            col.Controls.Add(Theme.Hint(L.T("Restrictions apply only to checked Windows users.", "Ограничения действуют только для отмеченных пользователей Windows.", "Обмеження діють лише для позначених користувачів Windows."), W));
            users = new CheckedListBox { Width = Theme.S(W), Height = Theme.S(120), CheckOnClick = true, Font = Theme.F(12), BorderStyle = BorderStyle.FixedSingle };
            accounts = Accounts.List();
            foreach (string sid in cfg.ControlledSids)
                if (!accounts.Any(a => a.Sid == sid)) accounts.Add(new UserAccount { Sid = sid, Name = Util.UserName(sid) });
            foreach (UserAccount a in accounts) users.Items.Add(a, cfg.ControlledSids.Contains(a.Sid));
            users.ItemCheck += delegate { BeginInvoke((MethodInvoker)SaveUsers); };
            col.Controls.Add(users);
            adminWarn = Theme.Para("", W, Theme.Orange, 10.5f);
            col.Controls.Add(adminWarn);

            // ---- WASD
            col.Controls.Add(Theme.H2(L.T("⌨  WASD Anti-Bypass Game Detection", "⌨  Распознавание игр по клавишам W, A, S, D", "⌨  Розпізнавання ігор за клавішами W, A, S, D")));
            col.Controls.Add(Theme.Hint(L.T("Most PC games use W, A, S, D keys. If your child launches an unlisted or renamed game, KidGuard detects gameplay patterns and closes it. Typed text is never logged.",
                "В большинстве компьютерных игр персонаж управляется клавишами W, A, S, D. Если ребёнок запустил игру, которой нет в списке (например, переименовал её или скачал новую), программа заметит характерные нажатия и закроет игру. Набираемый текст не записывается и никуда не передаётся.",
                "У більшості комп’ютерних ігор керування відбувається клавішами W, A, S, D. Якщо дитина запустила невідому або перейменовану гру, програма розпізнає характерні натискання і закриє її. Набраний текст не записується."), W));
            wasd = new CheckBox { Text = L.T("Enable WASD game detection", "Включить распознавание игр", "Увімкнути розпізнавання ігор"), AutoSize = true, Checked = cfg.WasdEnabled, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            col.Controls.Add(wasd);
            sens = Combo(col, L.T("Sensitivity:", "Чувствительность:", "Чутливість:"),
                L.En ? new[] { "Low — obvious cases only", "Medium (recommended)", "High — triggers faster" }
                : L.Uk ? new[] { "Низька — лише явні випадки", "Середня (рекомендовано)", "Висока — спрацьовує швидше" }
                : new[] { "Низкая — только явные случаи", "Средняя (рекомендуется)", "Высокая — срабатывает быстрее" }, cfg.WasdSensitivity);
            action = Combo(col, L.T("Action when game detected:", "Что делать с найденной игрой:", "Що робити зі знайденою грою:"),
                L.En ? new[] { "Close & add to blocklist (recommended)", "Close only", "Log only (do not close)" }
                : L.Uk ? new[] { "Закрити та додати до заборонених (рекомендовано)", "Лише закрити", "Лише записати в журнал" }
                : new[] { "Закрыть и добавить в список запрещённых (рекомендуется)", "Только закрыть", "Ничего не делать, только записать в журнал" }, cfg.DetectAction);
            detMode = Combo(col, L.T("Add detected games as:", "Найденные игры добавлять как:", "Додавати знайдені ігри як:"),
                new[] { Texts.Mode(AppMode.Blocked), Texts.Mode(AppMode.Schedule) }, cfg.DetectedMode == AppMode.Schedule ? 1 : 0);
            wasd.CheckedChanged += delegate { Save(); };
            sens.SelectedIndexChanged += delegate { Save(); };
            action.SelectedIndexChanged += delegate { Save(); };
            detMode.SelectedIndexChanged += delegate { Save(); };

            // ---- защита
            col.Controls.Add(Theme.H2(L.T("🔒  Protection", "🔒  Защита", "🔒  Захист")));
            doh = new CheckBox
            {
                Text = L.T("Block browser Secure DNS (DoH) bypass", "Не давать браузерам обходить блокировку сайтов («защищённый DNS»)", "Заборонити браузерам обходити блокування сайтів («захищений DNS»)"),
                AutoSize = true,
                Checked = cfg.BlockDoh,
                Margin = new Padding(0, 0, 0, Theme.S(8))
            };
            doh.CheckedChanged += delegate { Save(); };
            col.Controls.Add(doh);
            Button pwd = Theme.Secondary(L.T("🔑  Change parent password", "🔑  Сменить пароль родителя", "🔑  Змінити пароль батьків"));
            pwd.Click += delegate { using (var f = new ChangePasswordForm(false)) f.ShowDialog(this); };
            col.Controls.Add(pwd);

            // ---- удаление
            col.Controls.Add(Theme.H2(L.T("🗑  Uninstall", "🗑  Удаление программы", "🗑  Видалення програми")));
            Button un = Theme.Danger(L.T("Uninstall KidGuard from this PC", "Удалить родительский контроль с компьютера", "Видалити батьківський контроль з комп’ютера"));
            un.Click += delegate { Uninstall(); };
            col.Controls.Add(un);

            UpdateAdminWarning();
            loading = false;
        }

        ComboBox Combo(FlowLayoutPanel col, string label, string[] items, int index)
        {
            col.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, Theme.S(4), 0, Theme.S(2)) });
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Theme.S(520), Font = Theme.Base, Margin = new Padding(0, 0, 0, Theme.S(8)) };
            cb.Items.AddRange(items);
            cb.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, index));
            col.Controls.Add(cb);
            return cb;
        }

        void Save()
        {
            if (loading) return;
            bool w = wasd.Checked, d = doh.Checked;
            int s = sens.SelectedIndex, a = action.SelectedIndex;
            AppMode m = detMode.SelectedIndex == 1 ? AppMode.Schedule : AppMode.Blocked;
            ConfigStore.Update(c =>
            {
                c.WasdEnabled = w; c.WasdSensitivity = s; c.DetectAction = a; c.DetectedMode = m; c.BlockDoh = d;
            });
        }

        void SaveUsers()
        {
            UpdateAdminWarning();
            if (loading) return;
            var sids = users.CheckedItems.Cast<UserAccount>().Select(u => u.Sid).ToList();
            ConfigStore.Update(c => c.ControlledSids = sids);
        }

        void UpdateAdminWarning()
        {
            var admins = users.CheckedItems.Cast<UserAccount>().Where(a => a.IsAdmin).Select(a => a.Name).ToList();
            if (users.CheckedItems.Count == 0) adminWarn.Text = "⚠ Не отмечено ни одной учётной записи — контроль сейчас не действует.";
            else if (admins.Count > 0)
                adminWarn.Text = "⚠ «" + string.Join("», «", admins) + "» — администратор. Сделайте эту учётную запись «Стандартной» " +
                                 "(Параметры → Учётные записи → Семья и другие пользователи), иначе ребёнок сможет обойти защиту.";
            else adminWarn.Text = "";
        }

        void Uninstall()
        {
            using (var p = new PasswordPromptForm("Удаление программы", "Для удаления введите пароль родителя. После удаления все ограничения будут сняты."))
            {
                if (p.ShowDialog(this) != DialogResult.OK) return;
                if (!Password.Check(ConfigStore.Read(), p.Value)) { Theme.Error(this, "Неверный пароль."); return; }
                if (!Theme.Ask(this, "Точно удалить родительский контроль? Все ограничения будут сняты.")) return;
                Cursor.Current = Cursors.WaitCursor;
                string err = Installer.Uninstall(p.Value, delegate { });
                Cursor.Current = Cursors.Default;
                if (err != null) { Theme.Error(this, err); return; }
                Theme.Info(this, "Программа удалена. Все ограничения сняты.");
                Application.Exit();
            }
        }
    }
}
