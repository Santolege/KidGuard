using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace KidGuard
{
    /// <summary>Блокировка сайтов через файл hosts (работает во всех браузерах).</summary>
    public static class HostsFile
    {
        const string Begin = "# >>> KidGuard blocked sites (managed automatically) >>>";
        const string End = "# <<< KidGuard blocked sites <<<";

        public static string FilePath { get { return Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"); } }

        public static bool Apply(ICollection<string> domains)
        {
            string path = FilePath;
            string old = File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : "";
            var keep = new List<string>();
            bool inside = false;
            foreach (string l in old.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
            {
                string t = l.Trim();
                if (t == Begin) { inside = true; continue; }
                if (inside) { if (t == End) inside = false; continue; }
                keep.Add(l);
            }
            while (keep.Count > 0 && keep[keep.Count - 1].Trim().Length == 0) keep.RemoveAt(keep.Count - 1);
            if (domains.Count > 0)
            {
                keep.Add("");
                keep.Add(Begin);
                foreach (string d in domains.OrderBy(x => x))
                {
                    var names = new List<string> { d };
                    if (!d.StartsWith("www.")) { names.Add("www." + d); names.Add("m." + d); }
                    foreach (string n in names) { keep.Add("0.0.0.0 " + n); keep.Add("::1 " + n); }
                }
                keep.Add(End);
            }
            string text = string.Join("\r\n", keep) + "\r\n";
            if (text == old) return false;
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists && fi.IsReadOnly) fi.IsReadOnly = false;
            }
            catch { }
            File.WriteAllText(path, text, new UTF8Encoding(false));
            try { Native.DnsFlushResolverCache(); } catch { }
            return true;
        }
    }

    /// <summary>Запрет «защищённого DNS» в браузерах, чтобы блокировку сайтов нельзя было обойти.</summary>
    public static class BrowserPolicies
    {
        static readonly string[] ChromiumKeys =
        {
            @"SOFTWARE\Policies\Google\Chrome",
            @"SOFTWARE\Policies\Microsoft\Edge",
            @"SOFTWARE\Policies\YandexBrowser",
            @"SOFTWARE\Policies\BraveSoftware\Brave"
        };

        public static void Apply(bool on)
        {
            foreach (string k in ChromiumKeys)
            {
                try
                {
                    if (on) using (var key = Registry.LocalMachine.CreateSubKey(k)) key.SetValue("DnsOverHttpsMode", "off", RegistryValueKind.String);
                    else using (var key = Registry.LocalMachine.OpenSubKey(k, true)) if (key != null) key.DeleteValue("DnsOverHttpsMode", false);
                }
                catch { }
            }
            try
            {
                const string ff = @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS";
                if (on)
                    using (var key = Registry.LocalMachine.CreateSubKey(ff))
                    {
                        key.SetValue("Enabled", 0, RegistryValueKind.DWord);
                        key.SetValue("Locked", 1, RegistryValueKind.DWord);
                    }
                else Registry.LocalMachine.DeleteSubKeyTree(ff, false);
            }
            catch { }
        }
    }

    /// <summary>Самозащита: безопасный режим, тип запуска службы.</summary>
    public static class Protection
    {
        public static void EnsureSafeBoot()
        {
            foreach (string m in new[] { "Minimal", "Network" })
            {
                try
                {
                    using (var k = Registry.LocalMachine.CreateSubKey(@"SYSTEM\CurrentControlSet\Control\SafeBoot\" + m + @"\" + Paths.ServiceName))
                        k.SetValue("", "Service");
                }
                catch { }
            }
        }

        public static void RemoveSafeBoot()
        {
            foreach (string m in new[] { "Minimal", "Network" })
            {
                try { Registry.LocalMachine.DeleteSubKeyTree(@"SYSTEM\CurrentControlSet\Control\SafeBoot\" + m + @"\" + Paths.ServiceName, false); }
                catch { }
            }
        }

        /// <summary>Если кто-то переключил службу на «Вручную»/«Отключена» — возвращаем «Автоматически».</summary>
        public static void EnsureAutoStart()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + Paths.ServiceName, true))
                {
                    if (k == null) return;
                    object v = k.GetValue("Start");
                    if (!(v is int) || (int)v != 2) k.SetValue("Start", 2, RegistryValueKind.DWord);
                }
            }
            catch { }
        }
    }

    public class UserAccount
    {
        public string Sid;
        public string Name;
        public bool IsAdmin;
        public bool IsCurrent;
        public override string ToString()
        {
            return Name + (IsCurrent ? "  (это вы)" : "") + (IsAdmin ? "  — администратор" : "");
        }
    }

    public static class Accounts
    {
        public static List<UserAccount> List()
        {
            var dict = new Dictionary<string, UserAccount>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList"))
                    if (k != null)
                        foreach (string sid in k.GetSubKeyNames())
                            if (sid.StartsWith("S-1-5-21-") || sid.StartsWith("S-1-12-1-")) Add(dict, sid);
            }
            catch { }
            try
            {
                using (var s = new System.Management.ManagementObjectSearcher("SELECT SID, Disabled FROM Win32_UserAccount WHERE LocalAccount=True"))
                    foreach (System.Management.ManagementObject o in s.Get())
                    {
                        if (o["Disabled"] is bool && (bool)o["Disabled"]) continue;
                        Add(dict, (string)o["SID"]);
                    }
            }
            catch { }

            foreach (string rid in new[] { "-500", "-501", "-503", "-504" })
                foreach (string key in dict.Keys.Where(x => x.EndsWith(rid)).ToList()) dict.Remove(key);

            HashSet<string> admins = Admins();
            string me = null;
            try { me = WindowsIdentity.GetCurrent().User.Value; } catch { }
            foreach (UserAccount a in dict.Values)
            {
                a.IsAdmin = admins.Contains(a.Sid);
                a.IsCurrent = a.Sid == me;
            }
            return dict.Values.OrderBy(a => a.Name).ToList();
        }

        static void Add(Dictionary<string, UserAccount> d, string sid)
        {
            if (Util.Empty(sid) || d.ContainsKey(sid)) return;
            string name = Util.UserName(sid);
            if (name == sid) return;
            d[sid] = new UserAccount { Sid = sid, Name = name };
        }

        static HashSet<string> Admins()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var ctx = new System.DirectoryServices.AccountManagement.PrincipalContext(System.DirectoryServices.AccountManagement.ContextType.Machine))
                using (var g = System.DirectoryServices.AccountManagement.GroupPrincipal.FindByIdentity(ctx,
                           System.DirectoryServices.AccountManagement.IdentityType.Sid, "S-1-5-32-544"))
                {
                    if (g != null)
                    {
                        var e = g.GetMembers(false).GetEnumerator();
                        while (true)
                        {
                            try
                            {
                                if (!e.MoveNext()) break;
                                if (e.Current != null && e.Current.Sid != null) set.Add(e.Current.Sid.Value);
                            }
                            catch { break; }
                        }
                    }
                }
            }
            catch { }
            return set;
        }
    }

    /// <summary>Установка и удаление программы.</summary>
    public static class Installer
    {
        public static bool IsInstalled()
        {
            try
            {
                foreach (ServiceController s in ServiceController.GetServices())
                    using (s) if (string.Equals(s.ServiceName, Paths.ServiceName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch { }
            return false;
        }

        public static bool IsRunning()
        {
            try { using (var sc = new ServiceController(Paths.ServiceName)) return sc.Status == ServiceControllerStatus.Running; }
            catch { return false; }
        }

        public static void StartService()
        {
            using (var sc = new ServiceController(Paths.ServiceName))
            {
                if (sc.Status != ServiceControllerStatus.Running)
                {
                    sc.Start();
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                }
            }
        }

        static int Run(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                p.WaitForExit(30000);
                return p.ExitCode;
            }
        }

        static void SecureDataDir()
        {
            Directory.CreateDirectory(Paths.DataDir);
            var ds = new DirectorySecurity();
            ds.SetAccessRuleProtection(true, false);
            foreach (WellKnownSidType t in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(t, null), FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(Paths.DataDir, ds);
        }

        public static void EnsureFirewallRule(int port)
        {
            try
            {
                string netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
                Run(netsh, "advfirewall firewall delete rule name=\"KidGuard Remote\"");
                Run(netsh, "advfirewall firewall add rule name=\"KidGuard Remote\" dir=in action=allow protocol=TCP profile=any localport=" + port);
            }
            catch { }
        }

        public static void Install(Config cfg, Action<string> progress)
        {
            progress("Копирование файлов программы…");
            string self = Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(Paths.InstallDir);
            foreach (string target in new[] { Paths.PanelExe, Paths.ServiceExe, Paths.AgentExe })
                if (!Util.SamePath(self, target)) File.Copy(self, target, true);
            try
            {
                string srcWeb = Path.Combine(Path.GetDirectoryName(self), @"..\web\index.html");
                if (!File.Exists(srcWeb)) srcWeb = Path.Combine(Path.GetDirectoryName(self), @"web\index.html");
                if (File.Exists(srcWeb))
                {
                    Directory.CreateDirectory(Path.Combine(Paths.InstallDir, "web"));
                    File.Copy(srcWeb, Path.Combine(Paths.InstallDir, @"web\index.html"), true);
                }
            }
            catch { }

            progress("Защита папки с настройками…");
            SecureDataDir();
            ConfigStore.Write(cfg);

            progress("Настройка сетевого доступа по Wi-Fi…");
            EnsureFirewallRule(cfg.LanPort);

            progress("Регистрация службы защиты…");
            string sc = Path.Combine(Environment.SystemDirectory, "sc.exe");
            int code = Run(sc, "create " + Paths.ServiceName + " binPath= \"\\\"" + Paths.ServiceExe + "\\\" /service\" start= auto DisplayName= \"KidGuard Parental Control\"");
            if (code != 0 && code != 1073) throw new Exception("Не удалось зарегистрировать службу (код " + code + ").");
            Run(sc, "description " + Paths.ServiceName + " \"Родительский контроль KidGuard: контроль запуска игр и игровых сайтов.\"");
            Run(sc, "failure " + Paths.ServiceName + " reset= 86400 actions= restart/2000/restart/2000/restart/5000");
            Run(sc, "failureflag " + Paths.ServiceName + " 1");
            Protection.EnsureSafeBoot();

            progress("Запуск защиты…");
            StartService();

            progress("Создание ярлыков…");
            Shortcuts.Create();
            Journal.Write(Environment.UserName, "Программа установлена, защита включена");
        }

        /// <summary>Удаление. Возвращает текст ошибки или null.</summary>
        public static string Uninstall(string password, Action<string> progress)
        {
            progress("Отключение защиты…");
            string r = PipeClient.Send("STOP\t" + password, 8000);
            if (r == "DENIED") return "Неверный пароль.";
            try
            {
                using (var s = new ServiceController(Paths.ServiceName))
                    s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
            }
            catch { }

            progress("Удаление службы…");
            Run(Path.Combine(Environment.SystemDirectory, "sc.exe"), "delete " + Paths.ServiceName);
            try
            {
                Process.EnterDebugMode();
                foreach (Process p in Process.GetProcessesByName("KidGuardAgent")) { try { p.Kill(); } catch { } p.Dispose(); }
                foreach (Process p in Process.GetProcessesByName("KidGuardService")) { try { p.Kill(); } catch { } p.Dispose(); }
            }
            catch { }

            progress("Снятие блокировок сайтов…");
            try { HostsFile.Apply(new string[0]); } catch { }
            BrowserPolicies.Apply(false);
            Protection.RemoveSafeBoot();
            Run(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "advfirewall firewall delete rule name=\"KidGuard Remote\"");
            Shortcuts.Remove();

            progress("Удаление файлов…");
            try { Directory.Delete(Paths.DataDir, true); } catch { }
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 4 > nul & rmdir /s /q \"" + Paths.InstallDir + "\"")
                { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
            }
            catch { }
            return null;
        }
    }

    public static class Shortcuts
    {
        const string LinkName = "Родительский контроль KidGuard.lnk";

        static IEnumerable<string> Locations()
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), LinkName);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), LinkName);
        }

        public static void Create()
        {
            foreach (string path in Locations())
            {
                try
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object shell = Activator.CreateInstance(t);
                    object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                    Type lt = lnk.GetType();
                    lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Paths.PanelExe });
                    lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Paths.InstallDir });
                    lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { Paths.PanelExe + ",0" });
                    lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "KidGuard Parental Control" });
                    lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                }
                catch { }
            }
        }

        public static void Remove()
        {
            foreach (string path in Locations()) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
        }
    }

    /// <summary>Связь со службой защиты через именованный канал.</summary>
    public static class PipeClient
    {
        public static string Send(string request, int timeoutMs)
        {
            try
            {
                using (var c = new System.IO.Pipes.NamedPipeClientStream(".", Paths.PipeName, System.IO.Pipes.PipeDirection.InOut))
                {
                    c.Connect(Math.Min(timeoutMs, 3000));
                    var w = new StreamWriter(c, new UTF8Encoding(false), 4096, true);
                    w.AutoFlush = true;
                    w.WriteLine(request);
                    var r = new StreamReader(c, new UTF8Encoding(false), false, 4096, true);
                    return r.ReadLine();
                }
            }
            catch { return null; }
        }
    }
}
