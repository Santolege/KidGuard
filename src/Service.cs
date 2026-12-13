using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;

namespace KidGuard
{
    /// <summary>Служба Windows. Работает от имени SYSTEM, обычный пользователь не может её остановить.</summary>
    public class GuardService : ServiceBase
    {
        GuardEngine engine;

        public GuardService()
        {
            ServiceName = Paths.ServiceName;
            CanStop = false;               // остановить через «Службы» / sc stop нельзя даже администратору
            CanPauseAndContinue = false;
            CanShutdown = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args)
        {
            engine = new GuardEngine(RequestStop);
            engine.Start();
        }

        void RequestStop()
        {
            var t = new Thread(delegate() { Thread.Sleep(700); try { Stop(); } catch { Environment.Exit(0); } });
            t.IsBackground = true;
            t.Start();
        }

        protected override void OnStop() { if (engine != null) engine.Shutdown(); }
        protected override void OnShutdown() { if (engine != null) engine.Shutdown(); }
    }

    /// <summary>Вся логика защиты: контроль процессов, сайтов, расписания, помощников в сеансах.</summary>
    public class GuardEngine
    {
        class ProcInfo
        {
            public string Name, Path, Sid;
            public int Session;
            public bool Protected;
            public int Version = -1;
            public bool GameTime;
            public AppRule BlockRule;
        }

        readonly object sync = new object();
        readonly Action stopCallback;
        volatile bool running;
        Config cfg;
        DateTime cfgStamp;
        int cfgVersion;
        bool dohApplied;

        readonly Dictionary<int, ProcInfo> procs = new Dictionary<int, ProcInfo>();
        readonly Dictionary<int, IntPtr> agents = new Dictionary<int, IntPtr>();
        readonly Dictionary<int, Queue<string>> messages = new Dictionary<int, Queue<string>>();
        readonly Dictionary<string, DateTime> lastLog = new Dictionary<string, DateTime>();
        string hostsSig;
        DateTime hostsChecked = DateTime.MinValue;
        bool warned;
        RemoteServerHost remote;
        volatile bool shotPending;
        string lastShotB64;
        readonly ManualResetEventSlim shotReady = new ManualResetEventSlim(false);

        public GuardEngine(Action stopCallback) { this.stopCallback = stopCallback; }

        public string RequestScreenshot(int timeoutMs = 8000)
        {
            lastShotB64 = null;
            shotReady.Reset();
            shotPending = true;
            bool got = shotReady.Wait(timeoutMs);
            shotPending = false;
            return got ? lastShotB64 : null;
        }

        public void Start()
        {
            running = true;
            cfg = ConfigStore.Read();
            cfgStamp = ConfigStore.Stamp();
            if (!Paths.Demo) { Protection.EnsureSafeBoot(); Protection.EnsureAutoStart(); }
            Journal.Write("—", "Защита запущена");
            remote = new RemoteServerHost(delegate { lock (sync) { cfgStamp = DateTime.MinValue; hostsSig = null; } }, () => RequestScreenshot(8000));
            remote.Start();
            var t1 = new Thread(MainLoop) { IsBackground = true, Name = "guard" };
            var t2 = new Thread(PipeLoop) { IsBackground = true, Name = "pipe" };
            t1.Start();
            t2.Start();
        }

        public void Shutdown()
        {
            running = false;
            if (remote != null) remote.Stop();
        }

        // ============================================================ основной цикл
        void MainLoop()
        {
            int tick = 0;
            while (running)
            {
                try
                {
                    lock (sync)
                    {
                        ReloadIfChanged();
                        EnforceProcesses();
                        if (tick % 2 == 0) EnsureAgents();
                        EnforceSites();
                        CheckEndWarning();
                        if (tick % 15 == 0 && !Paths.Demo) Protection.EnsureAutoStart();
                    }
                }
                catch (Exception ex) { Debug("loop: " + ex); }
                tick++;
                Thread.Sleep(1000);
            }
        }

        static void Debug(string s)
        {
            try { File.AppendAllText(Path.Combine(Paths.DataDir, "service-errors.log"), DateTime.Now + " " + s + "\r\n"); } catch { }
        }

        void ReloadIfChanged()
        {
            DateTime st = ConfigStore.Stamp();
            if (st != cfgStamp)
            {
                cfg = ConfigStore.Read();
                cfgStamp = st;
                cfgVersion++;
            }
            if (!Paths.Demo && cfg.BlockDoh != dohApplied) { BrowserPolicies.Apply(cfg.BlockDoh); dohApplied = cfg.BlockDoh; }
        }

        bool Paused { get { return DateTime.Now < cfg.PauseUntil; } }

        HashSet<string> Controlled() { return new HashSet<string>(cfg.ControlledSids, StringComparer.OrdinalIgnoreCase); }

        // ============================================================ процессы
        static string QueryPath(IntPtr h)
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }

        public static string GetProcessPath(int pid)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return null;
            try { return QueryPath(h); } finally { Native.CloseHandle(h); }
        }

        static ProcInfo Inspect(int pid, int session, string name)
        {
            var pi = new ProcInfo { Session = session, Name = name };
            IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    pi.Path = QueryPath(h);
                    IntPtr tok;
                    if (Native.OpenProcessToken(h, Native.TOKEN_QUERY, out tok))
                    {
                        try { using (var wi = new WindowsIdentity(tok)) pi.Sid = wi.User.Value; }
                        catch { }
                        finally { Native.CloseHandle(tok); }
                    }
                }
                finally { Native.CloseHandle(h); }
            }
            pi.Protected = pi.Path == null || Util.IsProtectedPath(pi.Path);
            return pi;
        }

        static bool Kill(int pid)
        {
            IntPtr h = Native.OpenProcess(Native.PROCESS_TERMINATE, false, pid);
            if (h == IntPtr.Zero) return false;
            try { return Native.TerminateProcess(h, 1); } finally { Native.CloseHandle(h); }
        }

        void EnforceProcesses()
        {
            bool paused = Paused;
            bool gameTime = ScheduleLogic.IsGameTime(cfg, DateTime.Now);
            HashSet<string> controlled = Controlled();
            var alive = new HashSet<int>();

            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    int pid = p.Id, session = p.SessionId;
                    if (pid <= 4 || session == 0) continue;
                    alive.Add(pid);
                    string name = p.ProcessName;
                    ProcInfo pi;
                    if (!procs.TryGetValue(pid, out pi) || pi.Name != name)
                    {
                        pi = Inspect(pid, session, name);
                        procs[pid] = pi;
                    }
                    if (pi.Protected || paused || pi.Sid == null || !controlled.Contains(pi.Sid)) continue;
                    if (pi.Version != cfgVersion || pi.GameTime != gameTime)
                    {
                        pi.Version = cfgVersion;
                        pi.GameTime = gameTime;
                        pi.BlockRule = RuleEngine.FindBlocking(cfg, FileInspector.Get(pi.Path), gameTime);
                    }
                    if (pi.BlockRule != null) OnBlocked(pid, pi);
                }
                catch { }
                finally { p.Dispose(); }
            }
            foreach (int dead in procs.Keys.Where(k => !alive.Contains(k)).ToList()) procs.Remove(dead);
        }

        void OnBlocked(int pid, ProcInfo pi)
        {
            AppRule r = pi.BlockRule;
            bool ok = Kill(pid);
            string key = r.Id + "|" + pi.Session;
            DateTime last;
            if (lastLog.TryGetValue(key, out last) && (DateTime.Now - last).TotalSeconds < 20) return;
            lastLog[key] = DateTime.Now;

            bool always = r.Mode == AppMode.Blocked;
            Journal.Write(Util.UserName(pi.Sid), "Закрыта программа «" + r.Name + "» (" + Path.GetFileName(pi.Path) + ") — " +
                (always ? "запрещена родителями" : "сейчас не игровое время") + (ok ? "" : " [не удалось закрыть]"));
            Notify(pi.Session, always
                ? "«" + r.Name + "» — эту программу запретили родители."
                : "Сейчас не время для игр. «" + r.Name + "» можно запускать: " + ScheduleLogic.Summary(cfg) + ".");
        }

        void Notify(int session, string text)
        {
            Queue<string> q;
            if (!messages.TryGetValue(session, out q)) { q = new Queue<string>(); messages[session] = q; }
            if (q.Count < 5 && !q.Contains(text)) q.Enqueue(text);
        }

        // ============================================================ сайты
        void EnforceSites()
        {
            if (Paths.Demo) return;
            bool sitesAllowed = ScheduleLogic.IsSitesAllowed(cfg, DateTime.Now);
            var list = new List<string>();
            if (!Paused && cfg.ControlledSids.Count > 0)
            {
                foreach (SiteRule s in cfg.Sites)
                    if (s.Mode == SiteMode.Blocked || !sitesAllowed) list.Add(s.Domain);
                if (cfg.GamingSitesPackMode == AppMode.Blocked ||
                    (cfg.GamingSitesPackMode == AppMode.Schedule && !sitesAllowed))
                {
                    list.AddRange(Catalog.ActivePackDomains(cfg));
                }
            }
            list = list.Where(d => !Util.Empty(d)).Select(d => d.ToLowerInvariant()).Distinct().ToList();
            string sig = string.Join(",", list.OrderBy(x => x));
            if (sig == hostsSig && (DateTime.Now - hostsChecked).TotalSeconds < 30) return;
            try
            {
                HostsFile.Apply(list);
                hostsSig = sig;
                hostsChecked = DateTime.Now;
            }
            catch (Exception ex) { Debug("hosts: " + ex.Message); hostsChecked = DateTime.Now; }
        }

        // ============================================================ предупреждение о конце игрового времени
        void CheckEndWarning()
        {
            DateTime now = DateTime.Now;
            if (!ScheduleLogic.IsGameTime(cfg, now)) { warned = false; return; }
            if (warned || !cfg.WarnBeforeEnd || Paused) return;
            if (!ScheduleLogic.IsGameTime(cfg, now.AddMinutes(5)))
            {
                warned = true;
                foreach (int s in agents.Keys) Notify(s, "Через 5 минут игровое время закончится. Сохрани игру!");
            }
        }

        // ============================================================ помощник в сеансе ребёнка
        static List<int> ActiveSessions()
        {
            var res = new List<int>();
            IntPtr info; int count;
            if (!Native.WTSEnumerateSessions(IntPtr.Zero, 0, 1, out info, out count)) return res;
            try
            {
                int size = Marshal.SizeOf(typeof(Native.WTS_SESSION_INFO));
                for (int i = 0; i < count; i++)
                {
                    var s = (Native.WTS_SESSION_INFO)Marshal.PtrToStructure(new IntPtr(info.ToInt64() + i * size), typeof(Native.WTS_SESSION_INFO));
                    if (s.State == Native.WTSActive && s.SessionId != 0) res.Add(s.SessionId);
                }
            }
            finally { Native.WTSFreeMemory(info); }
            return res;
        }

        void EnsureAgents()
        {
            if (Paths.Demo || !File.Exists(Paths.AgentExe)) return;
            HashSet<string> controlled = Controlled();
            foreach (int session in ActiveSessions())
            {
                IntPtr tok;
                if (!Native.WTSQueryUserToken(session, out tok)) continue;
                try
                {
                    string sid = null;
                    try { using (var wi = new WindowsIdentity(tok)) sid = wi.User.Value; } catch { }
                    if (sid == null || !controlled.Contains(sid)) continue;

                    IntPtr h;
                    if (agents.TryGetValue(session, out h))
                    {
                        if (Native.WaitForSingleObject(h, 0) != 0) continue;  // работает
                        Native.CloseHandle(h);
                        agents.Remove(session);
                    }
                    IntPtr existing = FindAgent(session);
                    if (existing != IntPtr.Zero) { agents[session] = existing; continue; }
                    IntPtr nh = LaunchAgent(tok);
                    if (nh != IntPtr.Zero) agents[session] = nh;
                }
                finally { Native.CloseHandle(tok); }
            }
        }

        static IntPtr FindAgent(int session)
        {
            foreach (Process p in Process.GetProcessesByName("KidGuardAgent"))
            {
                try
                {
                    if (p.SessionId == session)
                    {
                        IntPtr h = Native.OpenProcess(Native.SYNCHRONIZE | Native.PROCESS_TERMINATE | Native.PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                        if (h != IntPtr.Zero) return h;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            return IntPtr.Zero;
        }

        static IntPtr LaunchAgent(IntPtr token)
        {
            IntPtr env = IntPtr.Zero;
            try
            {
                Native.CreateEnvironmentBlock(out env, token, false);
                var si = new Native.STARTUPINFO();
                si.cb = Marshal.SizeOf(typeof(Native.STARTUPINFO));
                si.lpDesktop = @"winsta0\default";
                Native.PROCESS_INFORMATION pi;
                var cmd = new StringBuilder("\"" + Paths.AgentExe + "\" /agent");
                if (!Native.CreateProcessAsUser(token, Paths.AgentExe, cmd, IntPtr.Zero, IntPtr.Zero, false,
                        Native.CREATE_UNICODE_ENVIRONMENT, env, Paths.InstallDir, ref si, out pi))
                {
                    Debug("CreateProcessAsUser error " + Marshal.GetLastWin32Error());
                    return IntPtr.Zero;
                }
                ProtectProcess(pi.hProcess);
                Native.CloseHandle(pi.hThread);
                return pi.hProcess;
            }
            finally { if (env != IntPtr.Zero) Native.DestroyEnvironmentBlock(env); }
        }

        /// <summary>Запрещаем обычному пользователю завершать помощника (например, через Диспетчер задач).</summary>
        static void ProtectProcess(IntPtr h)
        {
            try
            {
                var sd = new RawSecurityDescriptor("D:P(A;;0x1fffff;;;SY)(A;;0x1fffff;;;BA)(A;;0x101000;;;WD)(A;;0x101000;;;OW)");
                byte[] b = new byte[sd.BinaryLength];
                sd.GetBinaryForm(b, 0);
                Native.SetKernelObjectSecurity(h, Native.DACL_SECURITY_INFORMATION, b);
            }
            catch { }
        }

        void KillAgents()
        {
            foreach (IntPtr h in agents.Values) { Native.TerminateProcess(h, 0); Native.CloseHandle(h); }
            agents.Clear();
        }

        // ============================================================ канал связи
        static PipeSecurity MakePipeSecurity()
        {
            var ps = new PipeSecurity();
            ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return ps;
        }

        void PipeLoop()
        {
            while (running)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(Paths.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, MakePipeSecurity());
                    server.WaitForConnection();
                    NamedPipeServerStream s = server;
                    server = null;
                    ThreadPool.QueueUserWorkItem(delegate { HandleClient(s); });
                }
                catch (Exception ex)
                {
                    Debug("pipe: " + ex.Message);
                    if (server != null) server.Dispose();
                    Thread.Sleep(500);
                }
            }
        }

        void HandleClient(NamedPipeServerStream s)
        {
            try
            {
                using (s)
                {
                    var reader = new StreamReader(s, new UTF8Encoding(false), false, 4096, true);
                    var writer = new StreamWriter(s, new UTF8Encoding(false), 4096, true);
                    writer.AutoFlush = true;
                    string line = reader.ReadLine();
                    if (line == null) return;
                    int clientPid;
                    Native.GetNamedPipeClientProcessId(s.SafePipeHandle.DangerousGetHandle(), out clientPid);
                    writer.WriteLine(Handle(line, clientPid));
                    try { s.WaitForPipeDrain(); } catch { }
                }
            }
            catch { }
        }

        string Handle(string line, int clientPid)
        {
            string[] p = line.Split('\t');
            string cmd = p[0];
            if (cmd == "PING") return "PONG\t" + Paths.Version;

            if (cmd == "STOP")
            {
                Config c;
                lock (sync) c = cfg;
                if (p.Length > 1 && Password.Check(c, p[1]))
                {
                    Journal.Write("—", "Защита отключена родителем (удаление программы)");
                    lock (sync)
                    {
                        running = false;
                        KillAgents();
                        try { HostsFile.Apply(new string[0]); } catch { }
                        BrowserPolicies.Apply(false);
                    }
                    stopCallback();
                    return "OK";
                }
                Journal.Write("—", "Попытка отключить защиту с неверным паролем");
                Thread.Sleep(1500);
                return "DENIED";
            }

            // Остальные команды принимаются только от компонентов самой программы
            string clientPath = GetProcessPath(clientPid);
            if (!Util.SamePath(clientPath, Paths.AgentExe) && !Util.SamePath(clientPath, Paths.PanelExe)) return "DENIED";
            int clientSession;
            Native.ProcessIdToSessionId(clientPid, out clientSession);

            if (cmd == "POLL")
            {
                lock (sync)
                {
                    string msg = "";
                    Queue<string> q;
                    if (messages.TryGetValue(clientSession, out q) && q.Count > 0) msg = q.Dequeue();
                    bool wasd = cfg.WasdEnabled && !Paused;
                    string wantShot = shotPending ? "1" : "0";
                    if (shotPending) shotPending = false;
                    return "OK\t" + (wasd ? "1" : "0") + "\t" + cfg.WasdSensitivity + "\t" + Util.Clean(msg) + "\t" + wantShot;
                }
            }

            if (cmd == "SHOTDATA" && p.Length >= 2)
            {
                lastShotB64 = p[1];
                shotReady.Set();
                return "OK";
            }

            if (cmd == "DETECT" && p.Length >= 4)
            {
                int pid;
                if (!int.TryParse(p[1], out pid)) return "IGNORE";
                lock (sync) return HandleDetect(clientSession, pid, p[2], p[3]);
            }
            return "UNKNOWN";
        }

        // ============================================================ обнаружение игры по WASD
        string HandleDetect(int clientSession, int pid, string url, string title)
        {
            if (!cfg.WasdEnabled || Paused) return "IGNORE";
            int session;
            if (!Native.ProcessIdToSessionId(pid, out session) || session != clientSession) return "IGNORE";

            ProcInfo pi = Inspect(pid, session, "");
            if (pi.Protected || pi.Sid == null || !Controlled().Contains(pi.Sid)) return "IGNORE";
            FileFacts f = FileInspector.Get(pi.Path);
            if (f == null) return "IGNORE";

            bool gameTime = ScheduleLogic.IsGameTime(cfg, DateTime.Now);
            if (RuleEngine.FindAllowing(cfg, f, gameTime) != null) return "IGNORE";
            string user = Util.UserName(pi.Sid);
            bool scheduleMode = cfg.DetectedMode == AppMode.Schedule;

            // ---- игра в браузере
            if (Util.Browsers.Contains(f.FileName))
            {
                string domain = Util.NormalizeDomain(url);
                string where = domain != null ? "на сайте " + domain : "в браузере (окно «" + title + "»)";
                if (cfg.DetectAction == 2)
                {
                    Journal.Write(user, "Похоже на игру " + where + " (только запись в журнал)");
                    return "IGNORE";
                }
                if (domain != null && Util.IsNeverBlock(domain)) domain = null;
                if (domain != null && cfg.DetectAction == 0)
                {
                    if (!cfg.Sites.Any(s => s.Domain == domain))
                    {
                        string d = domain;
                        cfg = ConfigStore.Update(c =>
                        {
                            if (!c.Sites.Any(s => s.Domain == d))
                                c.Sites.Add(new SiteRule { Domain = d, Mode = scheduleMode ? SiteMode.Schedule : SiteMode.Blocked, AutoDetected = true, Added = DateTime.Now });
                        });
                        cfgStamp = ConfigStore.Stamp();
                        cfgVersion++;
                    }
                    if (scheduleMode && gameTime)
                    {
                        Journal.Write(user, "Обнаружена игра " + where + ". Сайт добавлен в список «только в игровое время» (сейчас игровое время)");
                        return "IGNORE";
                    }
                    hostsSig = null;
                    EnforceSites();
                    Journal.Write(user, "Обнаружена игра " + where + " (клавиши WASD). Вкладка закрыта, сайт заблокирован");
                    return "CLOSETAB\tИгры на сайте " + domain + " запрещены родителями. Вкладка закрыта.";
                }
                if (scheduleMode && gameTime) return "IGNORE";
                Journal.Write(user, "Обнаружена игра " + where + " (клавиши WASD). Вкладка закрыта");
                return "CLOSETAB\tСейчас нельзя играть. Вкладка с игрой закрыта.";
            }

            // ---- обычная программа
            if (cfg.DetectAction == 2)
            {
                Journal.Write(user, "Похоже на игру: «" + f.BestName + "» (" + f.Path + ") — только запись в журнал");
                return "IGNORE";
            }

            AppRule existing = RuleEngine.FindAny(cfg, f);
            string name = existing != null ? existing.Name : f.BestName;
            if (existing != null && (existing.Mode == AppMode.Allowed || (existing.Mode == AppMode.Schedule && gameTime))) return "IGNORE";

            bool added = false;
            if (existing == null && cfg.DetectAction == 0)
            {
                AppRule rule = RuleEngine.FromFacts(f, scheduleMode ? AppMode.Schedule : AppMode.Blocked, true);
                rule.AutoDetected = true;
                cfg = ConfigStore.Update(c => c.Apps.Add(rule));
                cfgStamp = ConfigStore.Stamp();
                cfgVersion++;
                added = true;
                if (scheduleMode && gameTime)
                {
                    Journal.Write(user, "Обнаружена игра «" + name + "» (" + f.Path + "). Добавлена в список «только в игровое время»");
                    return "IGNORE";
                }
            }
            else if (existing == null && scheduleMode && gameTime) return "IGNORE";

            // закрываем игру и все её копии в сеансе
            Kill(pid);
            foreach (KeyValuePair<int, ProcInfo> kv in procs.ToList())
                if (kv.Value.Session == session && Util.SamePath(kv.Value.Path, pi.Path)) Kill(kv.Key);

            Journal.Write(user, "Обнаружена игра «" + name + "» по клавишам WASD (" + f.Path + "). Игра закрыта" +
                (added ? " и добавлена в запрещённые" : ""));
            return "DONE\t«" + name + "» закрыта: родители не разрешили эту игру" + (gameTime ? "." : " в это время.");
        }
    }
}
