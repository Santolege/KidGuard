using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Xml.Serialization;

namespace KidGuard
{
    // ------------------------------------------------------------------ Язык интерфейса (EN / RU / UK)
    public static class L
    {
        public static string Override;

        public static string Code
        {
            get
            {
                string v = !string.IsNullOrEmpty(Override) ? Override : Environment.GetEnvironmentVariable("KIDGUARD_LANG");
                if (string.IsNullOrEmpty(v)) v = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                if (v.StartsWith("uk", StringComparison.OrdinalIgnoreCase) || v.StartsWith("ua", StringComparison.OrdinalIgnoreCase)) return "uk";
                if (v.StartsWith("ru", StringComparison.OrdinalIgnoreCase)) return "ru";
                return "en";
            }
        }

        public static bool En { get { return Code == "en"; } }
        public static bool Uk { get { return Code == "uk"; } }
        public static string T(string en, string ru) { return Code == "en" ? en : ru; }
        public static string T(string en, string ru, string uk) { string c = Code; return c == "en" ? en : c == "uk" ? uk : ru; }
    }

    // ------------------------------------------------------------------ Пути
    public static class Paths
    {
        public const string ServiceName = "KidGuard";
        public const string PipeName = "KidGuardPipe";
        public const string Version = "1.3.2";
        public const string Year = "2026";
        public const string Author = "Santolege";
        public const string RepoUrl = "https://github.com/Santolege/KidGuard";
        public const string LicenseName = "MIT License";

        public static readonly string InstallDir;
        public static readonly string DataDir;
        public static readonly string ConfigFile;
        public static readonly string JournalFile;
        public static readonly string PanelExe;
        public static readonly string ServiceExe;
        public static readonly string AgentExe;
        public static readonly bool Demo;

        static Paths()
        {
            InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "KidGuard");
            string demo = Environment.GetEnvironmentVariable("KIDGUARD_DEMO_DIR");
            if (!string.IsNullOrEmpty(demo)) { Demo = true; DataDir = demo; }
            else DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "KidGuard");
            ConfigFile = Path.Combine(DataDir, "config.xml");
            JournalFile = Path.Combine(DataDir, "journal.log");
            PanelExe = Path.Combine(InstallDir, "KidGuard.exe");
            ServiceExe = Path.Combine(InstallDir, "KidGuardService.exe");
            AgentExe = Path.Combine(InstallDir, "KidGuardAgent.exe");
        }
    }

    // ------------------------------------------------------------------ Модель настроек
    public enum AppMode { Blocked = 0, Schedule = 1, Allowed = 2 }
    public enum SiteMode { Blocked = 0, Schedule = 1 }
    public enum ScheduleTarget { Both = 0, AppsOnly = 1, SitesOnly = 2 }

    public class AppRule
    {
        public string Id;
        public string Name;
        public AppMode Mode;

        public bool UseFileName;
        public string FileName;          // можно несколько через ";"

        public bool UseProduct;
        public string ProductName;
        public string CompanyName;
        public string OriginalFileName;

        public bool UseSignature;
        public string Publisher;
        public bool WholePublisher;

        public bool UseHash;
        public string Sha256;

        public string ExamplePath;
        public bool AutoDetected;
        public DateTime Added;

        public AppRule Clone() { return (AppRule)MemberwiseClone(); }
    }

    public class SiteRule
    {
        public string Domain;
        public SiteMode Mode;
        public bool AutoDetected;
        public DateTime Added;
    }

    public class TimeSlot
    {
        public int DaysMask;   // бит 0 = Пн ... бит 6 = Вс
        public int FromMin;    // минуты от полуночи
        public int ToMin;
        public bool IsBlock;   // false = разрешить (игровое время), true = запретить (учёба/сон)
        public ScheduleTarget Target; // 0 = игры и сайты, 1 = только игры, 2 = только сайты
    }

    public class PairedClient
    {
        public string ClientId;
        public string Name;
        public string Role;    // "parent" или "superadmin"
        public string AuthToken;
        public string AesKey;
        public DateTime PairedAt;
        public DateTime LastSync;
    }

    public class PendingPairing
    {
        public string PairCode;
        public string Role;
        public string AesKey;
        public DateTime CreatedAt;
        public DateTime ExpiresAt;
    }

    public class Config
    {
        public string PasswordHash;
        public string PasswordSalt;
        public List<AppRule> Apps = new List<AppRule>();
        public List<SiteRule> Sites = new List<SiteRule>();
        public List<TimeSlot> Schedule = new List<TimeSlot>();
        public List<string> ControlledSids = new List<string>();

        public AppMode GamingSitesPackMode = AppMode.Schedule; // встроенная база игровых сайтов
        public List<string> DisabledSiteCategories = new List<string>();

        public string DeviceId;
        public string DeviceName;
        public string Language = ""; // "", "en", "ru", "uk"
        public bool RemoteEnabled = true;
        public int LanPort = 18455;
        public string RelayUrl = "";
        public List<PairedClient> PairedClients = new List<PairedClient>();
        public List<PendingPairing> PendingPairings = new List<PendingPairing>();

        public bool WasdEnabled = true;
        public int WasdSensitivity = 1;            // 0 низкая, 1 средняя, 2 высокая
        public int DetectAction = 0;               // 0 закрыть и заблокировать, 1 только закрыть, 2 только в журнал
        public AppMode DetectedMode = AppMode.Blocked;
        public bool BlockDoh = true;
        public bool WarnBeforeEnd = true;
        public DateTime PauseUntil;

        public void Normalize()
        {
            if (Apps == null) Apps = new List<AppRule>();
            if (Sites == null) Sites = new List<SiteRule>();
            if (Schedule == null) Schedule = new List<TimeSlot>();
            if (ControlledSids == null) ControlledSids = new List<string>();
            if (DisabledSiteCategories == null) DisabledSiteCategories = new List<string>();
            if (PairedClients == null) PairedClients = new List<PairedClient>();
            if (PendingPairings == null) PendingPairings = new List<PendingPairing>();
            if (string.IsNullOrEmpty(DeviceId)) DeviceId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(DeviceName)) DeviceName = Environment.MachineName;
            if (LanPort < 1024 || LanPort > 65535) LanPort = 18455;
            if (RelayUrl == null) RelayUrl = "";
            foreach (AppRule r in Apps) if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
        }
    }

    // ------------------------------------------------------------------ Хранилище настроек
    public static class ConfigStore
    {
        static readonly XmlSerializer Ser = new XmlSerializer(typeof(Config));

        static Mutex OpenMutex()
        {
            if (Paths.Demo) return new Mutex(false, "KidGuardDemoConfigMutex");
            var sec = new MutexSecurity();
            sec.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), MutexRights.FullControl, AccessControlType.Allow));
            sec.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), MutexRights.FullControl, AccessControlType.Allow));
            bool created;
            return new Mutex(false, @"Global\KidGuardConfigMutex", out created, sec);
        }

        static Config LoadUnlocked()
        {
            foreach (string f in new[] { Paths.ConfigFile, Paths.ConfigFile + ".bak" })
            {
                try
                {
                    if (!File.Exists(f)) continue;
                    using (var s = File.Open(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        var c = (Config)Ser.Deserialize(s);
                        c.Normalize();
                        return c;
                    }
                }
                catch { }
            }
            var n = new Config();
            n.Normalize();
            return n;
        }

        static void SaveUnlocked(Config c)
        {
            c.Normalize();
            Directory.CreateDirectory(Paths.DataDir);
            string tmp = Paths.ConfigFile + ".tmp";
            using (var s = File.Create(tmp)) Ser.Serialize(s, c);
            if (File.Exists(Paths.ConfigFile))
                File.Replace(tmp, Paths.ConfigFile, Paths.ConfigFile + ".bak", true);
            else
                File.Move(tmp, Paths.ConfigFile);
        }

        static T Locked<T>(Func<T> f)
        {
            using (Mutex m = OpenMutex())
            {
                bool got = false;
                try { got = m.WaitOne(10000); }
                catch (AbandonedMutexException) { got = true; }
                try { return f(); }
                finally { if (got) m.ReleaseMutex(); }
            }
        }

        public static Config Read() { return Locked(new Func<Config>(LoadUnlocked)); }

        public static Config Update(Action<Config> change)
        {
            return Locked(delegate
            {
                Config c = LoadUnlocked();
                change(c);
                SaveUnlocked(c);
                return c;
            });
        }

        public static void Write(Config c)
        {
            Locked(delegate { SaveUnlocked(c); return 0; });
        }

        public static DateTime Stamp()
        {
            try { return File.Exists(Paths.ConfigFile) ? File.GetLastWriteTimeUtc(Paths.ConfigFile) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }
    }

    // ------------------------------------------------------------------ Пароль
    public static class Password
    {
        public static void Set(Config c, string pwd)
        {
            byte[] salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
            c.PasswordSalt = Convert.ToBase64String(salt);
            c.PasswordHash = Hash(pwd, salt);
        }

        static string Hash(string pwd, byte[] salt)
        {
            using (var k = new Rfc2898DeriveBytes(pwd ?? "", salt, 20000))
                return Convert.ToBase64String(k.GetBytes(32));
        }

        public static bool Check(Config c, string pwd)
        {
            if (c == null || string.IsNullOrEmpty(c.PasswordHash) || string.IsNullOrEmpty(c.PasswordSalt)) return false;
            string h;
            try { h = Hash(pwd, Convert.FromBase64String(c.PasswordSalt)); } catch { return false; }
            if (h.Length != c.PasswordHash.Length) return false;
            int diff = 0;
            for (int i = 0; i < h.Length; i++) diff |= h[i] ^ c.PasswordHash[i];
            return diff == 0;
        }
    }

    // ------------------------------------------------------------------ Расписание
    public static class ScheduleLogic
    {
        public static string[] DayShort
        {
            get
            {
                if (L.En) return new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
                if (L.Uk) return new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Нд" };
                return new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" };
            }
        }
        public static string[] DayLong
        {
            get
            {
                if (L.En) return new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
                if (L.Uk) return new[] { "Понеділок", "Вівторок", "Середа", "Четвер", "П’ятниця", "Субота", "Неділя" };
                return new[] { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье" };
            }
        }

        public static int DayIndex(DayOfWeek d) { return ((int)d + 6) % 7; }

        public static bool InSlot(TimeSlot s, int day, int minute)
        {
            bool today = (s.DaysMask & (1 << day)) != 0;
            if (s.FromMin == s.ToMin) return today;                       // весь день
            if (s.FromMin < s.ToMin) return today && minute >= s.FromMin && minute < s.ToMin;
            // через полночь
            if (today && minute >= s.FromMin) return true;
            int prev = (day + 6) % 7;
            return (s.DaysMask & (1 << prev)) != 0 && minute < s.ToMin;
        }

        public static bool AppliesTo(TimeSlot s, bool isSite)
        {
            if (s.Target == ScheduleTarget.Both) return true;
            return isSite ? s.Target == ScheduleTarget.SitesOnly : s.Target == ScheduleTarget.AppsOnly;
        }

        public static bool IsAllowed(Config c, DateTime t, bool isSite)
        {
            int d = DayIndex(t.DayOfWeek), m = t.Hour * 60 + t.Minute;
            bool hasAllow = false, inAllow = false;
            foreach (TimeSlot s in c.Schedule)
            {
                if (!AppliesTo(s, isSite)) continue;
                bool active = InSlot(s, d, m);
                if (s.IsBlock)
                {
                    if (active) return false; // явный запрет всегда побеждает
                }
                else
                {
                    hasAllow = true;
                    if (active) inAllow = true;
                }
            }
            if (hasAllow) return inAllow;
            // Если заданы только правила «запретить» (например, Пн–Вт 09:00–18:00), то вне их можно.
            // Если расписание вообще пустое — возвращаем false (как раньше: «игровое время не задано»).
            bool hasBlock = c.Schedule.Any(s => s.IsBlock && AppliesTo(s, isSite));
            return hasBlock;
        }

        public static bool IsGameTime(Config c, DateTime t) { return IsAllowed(c, t, false); }
        public static bool IsSitesAllowed(Config c, DateTime t) { return IsAllowed(c, t, true); }

        public static string TargetText(ScheduleTarget t)
        {
            switch (t)
            {
                case ScheduleTarget.AppsOnly: return L.T("games only", "только игры", "лише ігри");
                case ScheduleTarget.SitesOnly: return L.T("sites only", "только сайты", "лише сайти");
                default: return L.T("games & sites", "игры и сайты", "ігри та сайти");
            }
        }

        public static string ActionText(TimeSlot s)
        {
            return (s.IsBlock ? L.T("⛔ Block (", "⛔ Запретить (", "⛔ Заборонити (") : L.T("✅ Allow (", "✅ Разрешить (", "✅ Дозволити (")) + TargetText(s.Target) + ")";
        }

        public static string TimeText(int min) { return string.Format("{0:00}:{1:00}", (min / 60) % 24, min % 60); }

        public static string DaysText(int mask)
        {
            if (mask == 0x7F) return L.T("Every day", "Каждый день", "Щодня");
            if (mask == 0x1F) return L.T("Weekdays (Mon–Fri)", "Будни (Пн–Пт)", "Будні (Пн–Пт)");
            if (mask == 0x60) return L.T("Weekends (Sat, Sun)", "Выходные (Сб, Вс)", "Вихідні (Сб, Нд)");
            var parts = new List<string>();
            for (int i = 0; i < 7; i++) if ((mask & (1 << i)) != 0) parts.Add(DayShort[i]);
            return parts.Count == 0 ? L.T("no days", "дни не выбраны", "дні не вибрано") : string.Join(", ", parts);
        }

        public static string TimeRange(TimeSlot s)
        {
            if (s.FromMin == s.ToMin) return L.T("all day", "весь день", "весь день");
            string to = s.ToMin == 0 ? "24:00" : TimeText(s.ToMin);
            return (L.En ? "" : L.Uk ? "з " : "с ") + TimeText(s.FromMin) + (L.En ? " – " : " до ") + to +
                   (s.ToMin < s.FromMin && s.ToMin != 0 ? L.T(" (next day)", " (следующего дня)", " (наступного дня)") : "");
        }

        public static string SlotText(TimeSlot s)
        {
            return (s.IsBlock ? L.T("Block: ", "Запрет: ", "Заборона: ") : "") + DaysText(s.DaysMask) + ", " + TimeRange(s) +
                   (s.Target == ScheduleTarget.Both ? "" : " (" + TargetText(s.Target) + ")");
        }

        public static string Summary(Config c)
        {
            if (c.Schedule.Count == 0) return L.T("no schedule set", "игровое время не задано", "розклад не задано");
            return string.Join("; ", c.Schedule.Select(SlotText).ToArray());
        }

        public static int Duration(TimeSlot s)
        {
            if (s.FromMin == s.ToMin) return 24 * 60;
            int d = s.ToMin - s.FromMin;
            return d > 0 ? d : d + 24 * 60;
        }

        /// <summary>Ближайший момент смены состояния (начало или конец игрового времени).</summary>
        public static DateTime? NextChange(Config c, DateTime now)
        {
            if (c.Schedule.Count == 0) return null;
            DateTime t = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
            bool cur = IsGameTime(c, t);
            for (int i = 1; i <= 8 * 24 * 60; i++)
            {
                DateTime x = t.AddMinutes(i);
                if (IsGameTime(c, x) != cur) return x;
            }
            return null;
        }

        public static string WhenText(DateTime t, DateTime now)
        {
            string time = t.ToString("HH:mm");
            if (t.Date == now.Date) return L.T("today at ", "сегодня в ", "сьогодні о ") + time;
            if (t.Date == now.Date.AddDays(1)) return L.T("tomorrow at ", "завтра в ", "завтра о ") + time;
            return (L.En ? DayLong[DayIndex(t.DayOfWeek)] + " at " : DayLong[DayIndex(t.DayOfWeek)].ToLower() + (L.Uk ? " о " : " в ")) + time;
        }
    }

    // ------------------------------------------------------------------ Журнал событий
    public class JournalEntry
    {
        public DateTime Time;
        public string User;
        public string Text;
    }

    public static class Journal
    {
        static readonly object Sync = new object();

        public static void Write(string user, string text)
        {
            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "\t" +
                                  Util.Clean(user) + "\t" + Util.Clean(text) + "\r\n";
                    for (int i = 0; i < 5; i++)
                    {
                        try
                        {
                            using (var fs = new FileStream(Paths.JournalFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                            {
                                byte[] b = Encoding.UTF8.GetBytes(line);
                                fs.Write(b, 0, b.Length);
                            }
                            break;
                        }
                        catch (IOException) { Thread.Sleep(50); }
                    }
                    var fi = new FileInfo(Paths.JournalFile);
                    if (fi.Exists && fi.Length > 1500000)
                    {
                        string[] all = File.ReadAllLines(Paths.JournalFile, Encoding.UTF8);
                        File.WriteAllLines(Paths.JournalFile, all.Skip(all.Length / 2).ToArray(), Encoding.UTF8);
                    }
                }
                catch { }
            }
        }

        public static List<JournalEntry> ReadLast(int count)
        {
            var res = new List<JournalEntry>();
            try
            {
                if (!File.Exists(Paths.JournalFile)) return res;
                string text;
                using (var fs = new FileStream(Paths.JournalFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                    text = sr.ReadToEnd();
                string[] lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = lines.Length - 1; i >= 0 && res.Count < count; i--)
                {
                    string[] p = lines[i].Split('\t');
                    if (p.Length < 3) continue;
                    DateTime t;
                    if (!DateTime.TryParseExact(p[0], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    res.Add(new JournalEntry { Time = t, User = p[1], Text = p[2] });
                }
            }
            catch { }
            return res;
        }

        public static void Clear()
        {
            lock (Sync) { try { File.WriteAllText(Paths.JournalFile, ""); } catch { } }
        }
    }

    // ------------------------------------------------------------------ Вспомогательное
    public static class Util
    {
        public static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        public static readonly HashSet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome.exe", "msedge.exe", "firefox.exe", "opera.exe", "browser.exe", "brave.exe",
            "vivaldi.exe", "iexplore.exe", "yandex.exe", "chromium.exe", "waterfox.exe", "librewolf.exe", "atom.exe"
        };

        // Сайты, которые никогда не блокируются автоматически (поисковики, почта, учёба)
        static readonly string[] NeverBlockLabels = { "google", "yandex", "bing", "duckduckgo" };
        static readonly string[] NeverBlockDomains =
        {
            "ya.ru", "mail.ru", "vk.com", "ok.ru", "microsoft.com", "live.com", "office.com", "github.com",
            "wikipedia.org", "gosuslugi.ru", "youtube.com", "dnevnik.ru", "uchi.ru", "mos.ru", "sferum.ru",
            "rambler.ru", "outlook.com", "apple.com", "icloud.com", "whatsapp.com", "telegram.org"
        };

        public static bool Empty(string s) { return string.IsNullOrWhiteSpace(s); }

        public static bool Eq(string a, string b)
        {
            return !Empty(a) && !Empty(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        public static string Trim(string s) { return s == null ? null : s.Trim(); }

        public static bool SamePath(string a, string b)
        {
            if (Empty(a) || Empty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static bool IsUnder(string path, string dir)
        {
            if (Empty(path) || Empty(dir)) return false;
            string d = dir.TrimEnd('\\') + "\\";
            return path.StartsWith(d, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Системные файлы Windows и сама программа никогда не закрываются.</summary>
        public static bool IsProtectedPath(string path)
        {
            return IsUnder(path, WinDir) || IsUnder(path, Paths.InstallDir);
        }

        public static string UserName(string sid)
        {
            if (Empty(sid)) return "—";
            try
            {
                string n = new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value;
                int i = n.IndexOf('\\');
                return i >= 0 ? n.Substring(i + 1) : n;
            }
            catch { return sid; }
        }

        public static string NormalizeDomain(string input)
        {
            if (Empty(input)) return null;
            string s = input.Trim().ToLowerInvariant();
            int i = s.IndexOf("://", StringComparison.Ordinal);
            if (i >= 0) s = s.Substring(i + 3);
            int cut = s.IndexOfAny(new[] { '/', '?', '#', ' ' });
            if (cut >= 0) s = s.Substring(0, cut);
            i = s.LastIndexOf('@');
            if (i >= 0) s = s.Substring(i + 1);
            i = s.IndexOf(':');
            if (i >= 0) s = s.Substring(0, i);
            s = s.Trim('.');
            if (s.StartsWith("www.")) s = s.Substring(4);
            try { s = new IdnMapping().GetAscii(s); } catch { return null; }
            if (s.Length < 4 || !s.Contains('.')) return null;
            foreach (char ch in s) if (!(char.IsLetterOrDigit(ch) || ch == '.' || ch == '-')) return null;
            // IP-адреса не блокируем через hosts
            System.Net.IPAddress ip;
            if (System.Net.IPAddress.TryParse(s, out ip)) return null;
            if (s == "localhost") return null;
            return s;
        }

        public static bool IsNeverBlock(string domain)
        {
            if (Empty(domain)) return true;
            foreach (string d in NeverBlockDomains)
                if (domain == d || domain.EndsWith("." + d)) return true;
            foreach (string label in domain.Split('.'))
                if (NeverBlockLabels.Contains(label)) return true;
            return false;
        }

        public static string Plural(int n, string one, string few, string many)
        {
            int a = Math.Abs(n) % 100, b = a % 10;
            if (a > 10 && a < 20) return many;
            if (b == 1) return one;
            if (b >= 2 && b <= 4) return few;
            return many;
        }
    }
}
