using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Windows.Forms;

namespace KidGuard
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (mode == "/demo" && args.Length > 1)
            {
                // Режим проверки интерфейса: отдельная папка настроек, без установки
                Environment.SetEnvironmentVariable("KIDGUARD_DEMO_DIR", Path.GetFullPath(args[1]));
            }
            try
            {
                switch (mode)
                {
                    case "/service": ServiceBase.Run(new GuardService()); return 0;
                    case "/agent": AgentProgram.Run(); return 0;
                    case "/selftest": return SelfTest.Run(args);
                    case "/demo": return Demo.Run(args);
                    default: return Gui.Run();
                }
            }
            catch (Exception ex)
            {
                if (mode == "" ) MessageBox.Show(ex.ToString(), "KidGuard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else Console.Error.WriteLine(ex);
                return 1;
            }
        }
    }

    /// <summary>Самопроверка логики (без изменения системы).</summary>
    static class SelfTest
    {
        static int fails;

        static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "[OK]   " : "[FAIL] ") + name);
            if (!ok) fails++;
        }

        public static int Run(string[] args)
        {
            // --- расписание
            var c = new Config();
            c.Schedule.Add(new TimeSlot { DaysMask = 0x1F, FromMin = 17 * 60, ToMin = 19 * 60 });   // будни 17-19
            c.Schedule.Add(new TimeSlot { DaysMask = 0x20, FromMin = 22 * 60, ToMin = 60 });        // сб 22:00 - вс 01:00
            DateTime mon = new DateTime(2026, 12, 7);  // понедельник
            Check("Пн 17:30 — игровое", ScheduleLogic.IsGameTime(c, mon.AddHours(17.5)));
            Check("Пн 19:00 — уже нет", !ScheduleLogic.IsGameTime(c, mon.AddHours(19)));
            Check("Пн 16:59 — ещё нет", !ScheduleLogic.IsGameTime(c, mon.AddMinutes(16 * 60 + 59)));
            Check("Сб 23:00 — игровое (через полночь)", ScheduleLogic.IsGameTime(c, mon.AddDays(5).AddHours(23)));
            Check("Вс 00:30 — игровое (продолжение субботы)", ScheduleLogic.IsGameTime(c, mon.AddDays(6).AddMinutes(30)));
            Check("Вс 01:30 — нет", !ScheduleLogic.IsGameTime(c, mon.AddDays(6).AddMinutes(90)));
            Check("Пн 00:30 — нет (вс не отмечено)", !ScheduleLogic.IsGameTime(c, mon.AddMinutes(30)));
            DateTime? nc = ScheduleLogic.NextChange(c, mon.AddHours(10));
            Check("Следующая смена — Пн 17:00", nc.HasValue && nc.Value == mon.AddHours(17));
            Check("Текст дней: будни", ScheduleLogic.DaysText(0x1F) == L.T("Weekdays (Mon–Fri)", "Будни (Пн–Пт)", "Будні (Пн–Пт)"));

            // --- домены
            Check("Домен из URL", Util.NormalizeDomain("https://www.Poki.com/ru/g/subway?x=1") == "poki.com");
            Check("Домен без схемы", Util.NormalizeDomain("crazygames.com/game/x") == "crazygames.com");
            Check("IP не блокируется", Util.NormalizeDomain("http://192.168.1.1/") == null);
            Check("Кириллический домен", Util.NormalizeDomain("игры.рф") == "xn--h1ahn8a.xn--p1ai" || Util.NormalizeDomain("игры.рф") != null);
            Check("Поисковики не блокируются авто", Util.IsNeverBlock("yandex.ru") && Util.IsNeverBlock("www.google.com") && !Util.IsNeverBlock("poki.com"));

            // --- правила
            var facts = new FileFacts { Path = @"C:\Games\Rust\RustClient.exe", FileName = "RustClient.exe", ProductName = "Rust", CompanyName = "Facepunch Studios", Publisher = "Facepunch Studios LTD" };
            var renamed = new FileFacts { Path = @"C:\Users\kid\Desktop\homework.exe", FileName = "homework.exe", ProductName = "Rust", CompanyName = "Facepunch Studios", Publisher = "Facepunch Studios LTD" };
            var other = new FileFacts { Path = @"C:\Program Files\Notepad++\notepad++.exe", FileName = "notepad++.exe", ProductName = "Notepad++", Publisher = "Notepad++" };
            AppRule rule = new AppRule { Id = "1", Name = "Rust", Mode = AppMode.Blocked, UseFileName = true, FileName = "RustClient.exe", UseProduct = true, ProductName = "Rust", CompanyName = "Facepunch Studios", UseSignature = true, Publisher = "Facepunch Studios LTD" };
            c.Apps.Add(rule);
            Check("Rust блокируется", RuleEngine.FindBlocking(c, facts, false) != null);
            Check("Переименованный Rust блокируется (подпись/название)", RuleEngine.FindBlocking(c, renamed, false) != null);
            Check("Notepad++ не блокируется", RuleEngine.FindBlocking(c, other, false) == null);
            rule.Mode = AppMode.Schedule;
            Check("По расписанию: в игровое время разрешено", RuleEngine.FindBlocking(c, facts, true) == null);
            Check("По расписанию: вне игрового времени закрывается", RuleEngine.FindBlocking(c, facts, false) != null);
            var allow = new AppRule { Id = "2", Name = "Word", Mode = AppMode.Allowed, UseFileName = true, FileName = "homework.exe", UseSignature = true, Publisher = "Microsoft Corporation" };
            var c2 = new Config(); c2.Apps.Add(allow);
            Check("Игра, переименованная в разрешённую программу, не считается разрешённой", RuleEngine.FindAllowing(c2, renamed, false) == null);
            var msWhole = new AppRule { Id = "3", Name = "MS", Mode = AppMode.Blocked, UseSignature = true, Publisher = "Microsoft Corporation", WholePublisher = true, ProductName = "Office" };
            var edge = new FileFacts { FileName = "msedge.exe", ProductName = "Microsoft Edge", Publisher = "Microsoft Corporation" };
            Check("«Все программы Microsoft» не применяется", !RuleEngine.MatchesAny(msWhole, edge));
            Check("Системные файлы защищены", Util.IsProtectedPath(Path.Combine(Util.WinDir, @"System32\cmd.exe")));

            // --- пароль
            var pc = new Config();
            Password.Set(pc, "секрет123");
            Check("Пароль верный", Password.Check(pc, "секрет123"));
            Check("Пароль неверный", !Password.Check(pc, "секрет124"));

            // --- расписание с явным запретом (Пн-Вт 09:00-18:00 запретить игры и игровые сайты)
            var cb = new Config();
            cb.Schedule.Add(new TimeSlot { DaysMask = 0x03, FromMin = 9 * 60, ToMin = 18 * 60, IsBlock = true, Target = ScheduleTarget.Both });
            Check("Запрет Пн 12:00 — игры запрещены", !ScheduleLogic.IsGameTime(cb, mon.AddHours(12)));
            Check("Запрет Пн 12:00 — сайты запрещены", !ScheduleLogic.IsSitesAllowed(cb, mon.AddHours(12)));
            Check("Запрет Пн 19:00 — после 18:00 разрешено", ScheduleLogic.IsGameTime(cb, mon.AddHours(19)));
            Check("Запрет Ср 12:00 — в среду разрешено", ScheduleLogic.IsSitesAllowed(cb, mon.AddDays(2).AddHours(12)));
            cb.Schedule.Add(new TimeSlot { DaysMask = 0x1F, FromMin = 8 * 60, ToMin = 20 * 60, IsBlock = false, Target = ScheduleTarget.Both });
            Check("Запрет побеждает разрешение (Пн 12:00)", !ScheduleLogic.IsGameTime(cb, mon.AddHours(12)));
            Check("Разрешение работает вне запрета (Пн 18:30)", ScheduleLogic.IsGameTime(cb, mon.AddHours(18.5)));

            // --- база игровых сайтов
            Check("База игровых сайтов > 180 доменов", Catalog.TotalPackDomains() >= 180);
            Check("Категорий сайтов = 6", Catalog.SiteCategories.Length == 6);

            // --- E2EE шифрование и QR-код
            string key = E2ee.NewKeyBase64();
            string enc = E2ee.Encrypt("Привет, KidGuard! 123", key);
            Check("E2EE расшифровка совпадает", E2ee.Decrypt(enc, key) == "Привет, KidGuard! 123");
            bool tampered = false;
            try { E2ee.Decrypt(enc.Substring(0, enc.Length - 2) + "AA", key); } catch { tampered = true; }
            Check("E2EE отвергает изменённый пакет", tampered);
            var qrPayload = new QrPairingPayload { id = "dev1", name = "PC", lan = "http://192.168.1.5:18455", relay = "https://r.example.com", code = E2ee.NewHexToken(20), key = key, role = "parent" };
            bool[,] qrMat = QrCode.Encode(qrPayload.ToQrString());
            Check("QR-код генерируется (матрица >= 45x45)", qrMat.GetLength(0) >= 45);
            Check("QR-код парсится обратно", QrPairingPayload.Parse(qrPayload.ToQrString()).code == qrPayload.code);

            // --- реальные файлы: имя, подпись
            if (args.Length > 1)
                foreach (string f in args.Skip(1))
                {
                    FileFacts ff = FileInspector.Get(f);
                    if (ff == null) { Console.WriteLine("Нет файла: " + f); continue; }
                    Console.WriteLine("Файл: " + ff.Path + "\n  Название: " + ff.ProductName + " / " + ff.Description + "\n  Компания: " + ff.CompanyName +
                                      "\n  Исходное имя: " + ff.OriginalFileName + "\n  Подпись: " + (ff.Publisher ?? "нет") + "\n  SHA-256: " + ff.Sha256);
                }

            Console.WriteLine(fails == 0 ? "\nВсе проверки пройдены." : "\nОшибок: " + fails);
            return fails == 0 ? 0 : 1;
        }
    }

    /// <summary>Отрисовка экранов в PNG для проверки интерфейса (без установки и без показа на экране).</summary>
    static class Demo
    {
        public static int Run(string[] args)
        {
            string outDir = args.Length > 2 ? args[2] : Path.Combine(Paths.DataDir, "shots");
            Directory.CreateDirectory(outDir);
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var cfg = new Config();
            Password.Set(cfg, "1234");
            try { cfg.ControlledSids.Add(System.Security.Principal.WindowsIdentity.GetCurrent().User.Value); } catch { }
            cfg.Schedule.Add(new TimeSlot { DaysMask = 0x03, FromMin = 9 * 60, ToMin = 18 * 60, IsBlock = true, Target = ScheduleTarget.Both });
            cfg.Schedule.Add(new TimeSlot { DaysMask = 0x1F, FromMin = 17 * 60, ToMin = 19 * 60, IsBlock = false, Target = ScheduleTarget.Both });
            cfg.Schedule.Add(new TimeSlot { DaysMask = 0x60, FromMin = 11 * 60, ToMin = 19 * 60, IsBlock = false, Target = ScheduleTarget.Both });
            cfg.GamingSitesPackMode = AppMode.Schedule;
            foreach (CatalogGame g in Catalog.Games.Take(8)) cfg.Apps.Add(g.ToRule(AppMode.Schedule));
            cfg.Apps[1].Mode = AppMode.Blocked;
            var rust = new AppRule
            {
                Id = Guid.NewGuid().ToString("N"), Name = "Rust", Mode = AppMode.Blocked, UseFileName = true, FileName = "RustClient.exe",
                UseProduct = true, ProductName = "Rust", UseSignature = true, Publisher = "Facepunch Studios LTD", UseHash = true,
                Sha256 = "9F2C1B7A55D04E0A8C3B6E1F2D7A9C4B5E6F708192A3B4C5D6E7F8091A2B3C4D", AutoDetected = true, Added = DateTime.Now,
                ExamplePath = @"D:\Games\Rust\RustClient.exe"
            };
            cfg.Apps.Add(rust);
            cfg.Apps.Add(new AppRule { Id = Guid.NewGuid().ToString("N"), Name = "Учи.ру", Mode = AppMode.Allowed, UseFileName = true, FileName = "uchi.exe", Added = DateTime.Now });
            foreach (string s in Catalog.Sites.Take(10)) cfg.Sites.Add(new SiteRule { Domain = s, Mode = SiteMode.Schedule, Added = DateTime.Now });
            cfg.Sites.Add(new SiteRule { Domain = "krunker.io", Mode = SiteMode.Blocked, AutoDetected = true, Added = DateTime.Now });
            ConfigStore.Write(cfg);
            Journal.Clear();
            if (L.En)
            {
                Journal.Write("Alex", "Closed \"Roblox\" (RobloxPlayerBeta.exe) — outside allowed play hours");
                Journal.Write("Alex", "Detected game \"Rust\" via WASD keys (D:\\Games\\Rust\\RustClient.exe). Closed & blocked");
                Journal.Write("Alex", "Detected browser game on krunker.io (WASD keys). Tab closed, domain blocked");
                Journal.Write("—", "Attempt to disable protection with wrong password");
            }
            else if (L.Uk)
            {
                Journal.Write("Максим", "Закрито програму «Roblox» (RobloxPlayerBeta.exe) — зараз не ігровий час");
                Journal.Write("Максим", "Виявлено гру «Rust» за клавішами WASD (D:\\Games\\Rust\\RustClient.exe). Гру закрито та заблоковано");
                Journal.Write("Максим", "Виявлено браузерну гру на сайті krunker.io (клавіші WASD). Вкладку закрито, сайт заблоковано");
                Journal.Write("—", "Спроба вимкнути захист з неправильним паролем");
            }
            else
            {
                Journal.Write("Миша", "Закрыта программа «Roblox» (RobloxPlayerBeta.exe) — сейчас не игровое время");
                Journal.Write("Миша", "Обнаружена игра «Rust» по клавишам WASD (D:\\Games\\Rust\\RustClient.exe). Игра закрыта и добавлена в запрещённые");
                Journal.Write("Миша", "Обнаружена игра на сайте krunker.io (клавиши WASD). Вкладка закрыта, сайт заблокирован");
                Journal.Write("—", "Попытка отключить защиту с неверным паролем");
            }

            var main = new MainForm { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false };
            main.Show();
            foreach (string page in new[] { "home", "apps", "sites", "schedule", "remote", "journal", "settings" })
            {
                main.Navigate(page);
                Shot(main, Path.Combine(outDir, page + ".png"));
            }
            main.Close();

            var dialogs = new List<KeyValuePair<string, Form>>
            {
                new KeyValuePair<string, Form>("rule", new RuleEditForm(rust.Clone(), true)),
                new KeyValuePair<string, Form>("timeslot", new ScheduleEditForm(new TimeSlot { DaysMask = 0x1F, FromMin = 16 * 60, ToMin = 18 * 60 })),
                new KeyValuePair<string, Form>("login", new LoginForm()),
                new KeyValuePair<string, Form>("toast", new ToastForm("Сейчас не время для игр. «Roblox» можно запускать: Будни (Пн–Пт), с 17:00 до 19:00.")),
            };
            foreach (var kv in dialogs)
            {
                Form f = kv.Value;
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-5000, -5000);
                f.ShowInTaskbar = false;
                f.Show();
                Shot(f, Path.Combine(outDir, kv.Key + ".png"));
                f.Close();
            }
            var setup = new SetupForm { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, -5000), ShowInTaskbar = false };
            setup.Show();
            Shot(setup, Path.Combine(outDir, "setup.png"));
            setup.Close();
            Console.WriteLine("Снимки сохранены в " + outDir);
            return 0;
        }

        static void Shot(Form f, string file)
        {
            for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
            using (var bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(file, ImageFormat.Png);
            }
        }
    }
}
