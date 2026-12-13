using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace KidGuard
{
    /// <summary>
    /// Сервер удалённого управления внутри службы KidGuard:
    /// 1) Локальный HTTP-сервер по домашнему Wi-Fi (LAN) — работает без интернета.
    /// 2) Фоновый опрос Интернет-релея (long-polling) — работает из любой точки мира.
    /// Все пакеты защищены сквозным шифрованием AES-256-CBC + HMAC-SHA256.
    /// </summary>
    public class RemoteServerHost
    {
        readonly Action onConfigChanged;
        readonly Func<string> captureScreen;
        volatile bool running;
        TcpListener listener;
        int boundPort;
        Thread lanThread;
        Thread relayThread;

        public RemoteServerHost(Action onConfigChanged, Func<string> captureScreen = null)
        {
            this.onConfigChanged = onConfigChanged;
            this.captureScreen = captureScreen;
        }

        public void Start()
        {
            if (running) return;
            running = true;
            lanThread = new Thread(LanLoop) { IsBackground = true, Name = "remote-lan" };
            relayThread = new Thread(RelayLoop) { IsBackground = true, Name = "remote-relay" };
            lanThread.Start();
            relayThread.Start();
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
        }

        public static bool IsLocalServerResponding(int port)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + port + "/api/ping");
                req.Timeout = 1000;
                using (var resp = (HttpWebResponse)req.GetResponse()) return resp.StatusCode == HttpStatusCode.OK;
            }
            catch { return false; }
        }

        // ============================================================ LAN HTTP (Wi-Fi)
        void LanLoop()
        {
            try
            {
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls;
            }
            catch { }
            while (running)
            {
                try
                {
                    Config cfg = ConfigStore.Read();
                    if (!cfg.RemoteEnabled)
                    {
                        if (listener != null) { try { listener.Stop(); } catch { } listener = null; }
                        Thread.Sleep(1500);
                        continue;
                    }
                    if (listener == null || boundPort != cfg.LanPort)
                    {
                        if (listener != null) { try { listener.Stop(); } catch { } }
                        boundPort = cfg.LanPort;
                        listener = new TcpListener(IPAddress.Any, boundPort);
                        listener.Start();
                    }
                    if (!listener.Pending()) { Thread.Sleep(60); continue; }
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { HandleHttp(client); });
                }
                catch
                {
                    if (!running) break;
                    Thread.Sleep(1500);
                }
            }
        }

        void HandleHttp(TcpClient client)
        {
            try
            {
                using (client)
                {
                    client.ReceiveTimeout = 8000;
                    client.SendTimeout = 8000;
                    NetworkStream ns = client.GetStream();
                    string method, path, body;
                    if (!ReadHttpRequest(ns, out method, out path, out body)) return;

                    if (method == "OPTIONS")
                    {
                        WriteHttpResponse(ns, 204, "text/plain", "");
                        return;
                    }

                    if (method == "GET" && (path == "/api/ping" || path == "/health"))
                    {
                        Config cfg = ConfigStore.Read();
                        WriteHttpResponse(ns, 200, "application/json; charset=utf-8",
                            Json.Encode(new Dictionary<string, object>
                            {
                                { "ok", true }, { "deviceId", cfg.DeviceId }, { "deviceName", cfg.DeviceName }, { "version", Paths.Version }
                            }));
                        return;
                    }

                    if (method == "GET" && (path == "/" || path.StartsWith("/?")))
                    {
                        string html = MobileWebApp.LoadHtml();
                        WriteHttpResponse(ns, 200, "text/html; charset=utf-8", html);
                        return;
                    }

                    if (method == "POST" && path == "/api/rpc")
                    {
                        string resp = ProcessEncryptedWire(body, "Wi-Fi / LAN");
                        WriteHttpResponse(ns, 200, "application/json; charset=utf-8", resp);
                        return;
                    }

                    WriteHttpResponse(ns, 404, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"Not found\"}");
                }
            }
            catch { }
        }

        static bool ReadHttpRequest(NetworkStream ns, out string method, out string path, out string body)
        {
            method = path = body = "";
            var buf = new byte[8192];
            var ms = new MemoryStream();
            int headerEnd = -1;
            int contentLen = 0;
            while (headerEnd < 0)
            {
                int n = ns.Read(buf, 0, buf.Length);
                if (n <= 0) return false;
                ms.Write(buf, 0, n);
                if (ms.Length > 64 * 1024) return false;
                byte[] arr = ms.ToArray();
                headerEnd = FindBytes(arr, new byte[] { 13, 10, 13, 10 });
                if (headerEnd >= 0)
                {
                    string hdrs = Encoding.ASCII.GetString(arr, 0, headerEnd);
                    string[] lines = hdrs.Split(new[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return false;
                    string[] parts = lines[0].Split(' ');
                    if (parts.Length < 2) return false;
                    method = parts[0].ToUpperInvariant();
                    path = parts[1];
                    bool expect100 = false;
                    foreach (string l in lines)
                    {
                        if (l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            int.TryParse(l.Substring(15).Trim(), out contentLen);
                        if (l.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase) && l.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
                            expect100 = true;
                    }
                    if (contentLen < 0 || contentLen > 4 * 1024 * 1024) return false;
                    int bodyStart = headerEnd + 4;
                    int have = arr.Length - bodyStart;
                    if (expect100 && have < contentLen)
                    {
                        byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        ns.Write(cont, 0, cont.Length);
                        ns.Flush();
                    }
                    var bodyMs = new MemoryStream();
                    if (have > 0) bodyMs.Write(arr, bodyStart, Math.Min(have, contentLen));
                    while (bodyMs.Length < contentLen)
                    {
                        int r = ns.Read(buf, 0, (int)Math.Min(buf.Length, contentLen - bodyMs.Length));
                        if (r <= 0) break;
                        bodyMs.Write(buf, 0, r);
                    }
                    body = Encoding.UTF8.GetString(bodyMs.ToArray());
                    return true;
                }
            }
            return false;
        }

        static int FindBytes(byte[] hay, byte[] needle)
        {
            for (int i = 0; i <= hay.Length - needle.Length; i++)
            {
                bool ok = true;
                for (int j = 0; j < needle.Length; j++) if (hay[i + j] != needle[j]) { ok = false; break; }
                if (ok) return i;
            }
            return -1;
        }

        static void WriteHttpResponse(NetworkStream ns, int code, string contentType, string body)
        {
            byte[] b = Encoding.UTF8.GetBytes(body ?? "");
            string reason = code == 200 ? "OK" : code == 204 ? "No Content" : "Not Found";
            string hdr = "HTTP/1.1 " + code + " " + reason + "\r\n" +
                         "Content-Type: " + contentType + "\r\n" +
                         "Content-Length: " + b.Length + "\r\n" +
                         "Access-Control-Allow-Origin: *\r\n" +
                         "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                         "Access-Control-Allow-Headers: Content-Type\r\n" +
                         "Connection: close\r\n\r\n";
            byte[] h = Encoding.ASCII.GetBytes(hdr);
            ns.Write(h, 0, h.Length);
            if (b.Length > 0) ns.Write(b, 0, b.Length);
            ns.Flush();
        }

        // ============================================================ Интернет-релей (long-poll)
        void RelayLoop()
        {
            while (running)
            {
                try
                {
                    Config cfg = ConfigStore.Read();
                    if (!cfg.RemoteEnabled || Util.Empty(cfg.RelayUrl))
                    {
                        Thread.Sleep(3000);
                        continue;
                    }
                    string baseUrl = cfg.RelayUrl.TrimEnd('/');
                    string pollUrl = baseUrl + "/api/device/" + Uri.EscapeDataString(cfg.DeviceId) + "/poll";
                    var req = (HttpWebRequest)WebRequest.Create(pollUrl);
                    req.Method = "GET";
                    req.Timeout = 28000;
                    req.ReadWriteTimeout = 28000;
                    string raw;
                    using (var resp = (HttpWebResponse)req.GetResponse())
                    using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        raw = sr.ReadToEnd();

                    var obj = Json.DecodeObj(raw);
                    if (obj.ContainsKey("hasRequest") && obj["hasRequest"] is bool && (bool)obj["hasRequest"])
                    {
                        string reqId = Convert.ToString(obj["reqId"]);
                        string wireBody = Json.Encode(obj["payload"]);
                        string replyWire = ProcessEncryptedWire(wireBody, "Интернет");
                        PostRelayReply(baseUrl + "/api/device/" + Uri.EscapeDataString(cfg.DeviceId) + "/reply/" + Uri.EscapeDataString(reqId), replyWire);
                    }
                }
                catch
                {
                    if (!running) break;
                    Thread.Sleep(3000);
                }
            }
        }

        static void PostRelayReply(string url, string jsonBody)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = 10000;
            byte[] data = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var resp = (HttpWebResponse)req.GetResponse()) { }
        }

        // ============================================================ Обработка зашифрованных RPC команд
        public string ProcessEncryptedWire(string wireJson, string via)
        {
            try
            {
                var wire = Json.DecodeObj(wireJson);
                string enc = wire.ContainsKey("enc") ? Convert.ToString(wire["enc"]) : null;
                string pairCode = wire.ContainsKey("pairCode") ? Convert.ToString(wire["pairCode"]) : null;
                string clientId = wire.ContainsKey("clientId") ? Convert.ToString(wire["clientId"]) : null;
                if (Util.Empty(enc)) return "{\"ok\":false,\"error\":\"Пустой запрос\"}";

                Config cfg = ConfigStore.Read();

                // --- 1. Одноразовое подключение по QR-коду
                if (!Util.Empty(pairCode))
                {
                    PendingPairing pp = cfg.PendingPairings.FirstOrDefault(p => p.PairCode == pairCode && p.ExpiresAt > DateTime.Now);
                    if (pp == null) return "{\"ok\":false,\"error\":\"QR-код недействителен, истёк или уже был использован.\"}";
                    string plain = E2ee.Decrypt(enc, pp.AesKey);
                    var req = Json.DecodeObj(plain);
                    string clientName = req.ContainsKey("clientName") ? Util.Clean(Convert.ToString(req["clientName"])) : "Клиент";
                    if (Util.Empty(clientName)) clientName = pp.Role == "superadmin" ? "Суперадминистратор" : "Телефон родителя";

                    string newClientId = Guid.NewGuid().ToString("N");
                    string newToken = E2ee.NewHexToken(32);
                    string aesKey = pp.AesKey;
                    string role = pp.Role;

                    Config updated = ConfigStore.Update(c =>
                    {
                        // Одноразовость: немедленно удаляем использованный и все просроченные коды
                        c.PendingPairings.RemoveAll(p => p.PairCode == pairCode || p.ExpiresAt <= DateTime.Now);
                        c.PairedClients.Add(new PairedClient
                        {
                            ClientId = newClientId,
                            Name = clientName,
                            Role = role,
                            AuthToken = newToken,
                            AesKey = aesKey,
                            PairedAt = DateTime.Now,
                            LastSync = DateTime.Now
                        });
                    });
                    Journal.Write("Удалённо", "Подключён клиент «" + clientName + "» (" + (role == "superadmin" ? "суперадминистратор" : "родитель") + ") через " + via);
                    if (onConfigChanged != null) onConfigChanged();

                    string respPlain = Json.Encode(new Dictionary<string, object>
                    {
                        { "ok", true },
                        { "deviceId", updated.DeviceId },
                        { "deviceName", updated.DeviceName },
                        { "clientId", newClientId },
                        { "authToken", newToken },
                        { "role", role }
                    });
                    return Json.Encode(new Dictionary<string, object> { { "ok", true }, { "enc", E2ee.Encrypt(respPlain, aesKey) } });
                }

                // --- 2. Авторизованные запросы от подключённого клиента
                if (Util.Empty(clientId)) return "{\"ok\":false,\"error\":\"Не указан клиент\"}";
                PairedClient pc = cfg.PairedClients.FirstOrDefault(x => x.ClientId == clientId);
                if (pc == null) return "{\"ok\":false,\"error\":\"Доступ отозван. Подключитесь заново по новому QR-коду.\"}";

                string decrypted = E2ee.Decrypt(enc, pc.AesKey);
                var cmd = Json.DecodeObj(decrypted);
                string token = cmd.ContainsKey("authToken") ? Convert.ToString(cmd["authToken"]) : "";
                if (!ConstantEquals(token, pc.AuthToken))
                    return "{\"ok\":false,\"error\":\"Неверный ключ доступа.\"}";

                string action = cmd.ContainsKey("action") ? Convert.ToString(cmd["action"]) : "get_state";
                bool isSuper = string.Equals(pc.Role, "superadmin", StringComparison.OrdinalIgnoreCase);

                if (action == "screenshot")
                {
                    string b64 = null;
                    if (captureScreen != null) { try { b64 = captureScreen(); } catch { } }
                    if (Util.Empty(b64) && Environment.UserInteractive) b64 = ScreenCapture.CaptureJpegBase64(1280, 65L);
                    string outShot = Util.Empty(b64)
                        ? Json.Encode(new Dictionary<string, object> { { "ok", false }, { "error", L.T("Could not capture screen (child session may be locked or inactive).", "Не удалось сделать скриншот (возможно, экран заблокирован или ребёнок не вошёл в систему).", "Не вдалося зробити скріншот (можливо, екран заблоковано).") } })
                        : Json.Encode(new Dictionary<string, object> { { "ok", true }, { "image", b64 }, { "time", DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") } });
                    return Json.Encode(new Dictionary<string, object> { { "ok", true }, { "enc", E2ee.Encrypt(outShot, pc.AesKey) } });
                }

                RemoteStateDto state = HandleAction(action, cmd, pc, isSuper, via);
                string outJson = Json.Encode(state);
                return Json.Encode(new Dictionary<string, object> { { "ok", true }, { "enc", E2ee.Encrypt(outJson, pc.AesKey) } });
            }
            catch (Exception ex)
            {
                return Json.Encode(new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } });
            }
        }

        static bool ConstantEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int d = 0;
            for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i];
            return d == 0;
        }

        RemoteStateDto HandleAction(string action, Dictionary<string, object> cmd, PairedClient pc, bool isSuper, string via)
        {
            bool changed = false;
            Config updated = ConfigStore.Update(c =>
            {
                PairedClient me = c.PairedClients.FirstOrDefault(x => x.ClientId == pc.ClientId);
                if (me != null) me.LastSync = DateTime.Now;

                if (action == "pause")
                {
                    int hours = cmd.ContainsKey("hours") ? Convert.ToInt32(cmd["hours"]) : 0;
                    c.PauseUntil = hours <= 0 ? DateTime.MinValue : DateTime.Now.AddHours(hours);
                    Journal.Write(pc.Name, (hours <= 0 ? "Контроль возобновлён удалённо" : "Пауза на " + hours + " ч установлена удалённо") + " (" + via + ")");
                    changed = true;
                }
                else if (action == "set_pack")
                {
                    if (cmd.ContainsKey("mode"))
                        c.GamingSitesPackMode = (AppMode)Math.Max(0, Math.Min(2, Convert.ToInt32(cmd["mode"])));
                    if (cmd.ContainsKey("disabledCategories") && cmd["disabledCategories"] is System.Collections.ArrayList)
                    {
                        var list = new List<string>();
                        foreach (object o in (System.Collections.ArrayList)cmd["disabledCategories"])
                            if (o != null) list.Add(o.ToString());
                        c.DisabledSiteCategories = list;
                    }
                    string mtxt = c.GamingSitesPackMode == AppMode.Blocked ? "запрещены всегда" :
                                  c.GamingSitesPackMode == AppMode.Schedule ? "по расписанию" : "разрешены";
                    Journal.Write(pc.Name, "База игровых сайтов переключена удалённо: " + mtxt + " (" + via + ")");
                    changed = true;
                }
                else if (action == "set_config")
                {
                    ApplyConfigPatch(c, cmd, isSuper);
                    Journal.Write(pc.Name, "Настройки обновлены удалённо (" + via + ")");
                    changed = true;
                }
                else if (action == "revoke_client" && isSuper)
                {
                    string targetId = cmd.ContainsKey("targetClientId") ? Convert.ToString(cmd["targetClientId"]) : "";
                    if (!Util.Empty(targetId) && targetId != pc.ClientId)
                    {
                        c.PairedClients.RemoveAll(x => x.ClientId == targetId);
                        Journal.Write(pc.Name, "Суперадминистратор отключил удалённый клиент (" + via + ")");
                        changed = true;
                    }
                }
                else if (action == "set_password" && isSuper)
                {
                    string np = cmd.ContainsKey("newPassword") ? Convert.ToString(cmd["newPassword"]) : "";
                    if (np.Length >= 4)
                    {
                        Password.Set(c, np);
                        Journal.Write(pc.Name, "Суперадминистратор сменил пароль родителя (" + via + ")");
                        changed = true;
                    }
                }
            });

            if (changed && onConfigChanged != null) onConfigChanged();
            return BuildState(updated, pc.Role);
        }

        static void ApplyConfigPatch(Config c, Dictionary<string, object> cmd, bool isSuper)
        {
            if (cmd.ContainsKey("deviceName") && !Util.Empty(Convert.ToString(cmd["deviceName"])))
                c.DeviceName = Util.Clean(Convert.ToString(cmd["deviceName"]));
            if (cmd.ContainsKey("gamingSitesPackMode"))
                c.GamingSitesPackMode = (AppMode)Math.Max(0, Math.Min(2, Convert.ToInt32(cmd["gamingSitesPackMode"])));
            if (cmd.ContainsKey("disabledSiteCategories") && cmd["disabledSiteCategories"] is System.Collections.ArrayList)
            {
                c.DisabledSiteCategories = new List<string>();
                foreach (object o in (System.Collections.ArrayList)cmd["disabledSiteCategories"])
                    if (o != null) c.DisabledSiteCategories.Add(o.ToString());
            }
            if (cmd.ContainsKey("wasdEnabled")) c.WasdEnabled = Convert.ToBoolean(cmd["wasdEnabled"]);
            if (cmd.ContainsKey("wasdSensitivity")) c.WasdSensitivity = Math.Max(0, Math.Min(2, Convert.ToInt32(cmd["wasdSensitivity"])));
            if (cmd.ContainsKey("detectAction")) c.DetectAction = Math.Max(0, Math.Min(2, Convert.ToInt32(cmd["detectAction"])));
            if (cmd.ContainsKey("detectedMode")) c.DetectedMode = Convert.ToInt32(cmd["detectedMode"]) == 1 ? AppMode.Schedule : AppMode.Blocked;
            if (cmd.ContainsKey("blockDoh")) c.BlockDoh = Convert.ToBoolean(cmd["blockDoh"]);
            if (cmd.ContainsKey("warnBeforeEnd")) c.WarnBeforeEnd = Convert.ToBoolean(cmd["warnBeforeEnd"]);
            if (isSuper && cmd.ContainsKey("relayUrl")) c.RelayUrl = Util.Clean(Convert.ToString(cmd["relayUrl"]));

            if (cmd.ContainsKey("apps"))
            {
                var list = Json.Decode<List<AppRuleDto>>(Json.Encode(cmd["apps"]));
                if (list != null) c.Apps = list.Select(DtoMapper.FromDto).ToList();
            }
            if (cmd.ContainsKey("sites"))
            {
                var list = Json.Decode<List<SiteRuleDto>>(Json.Encode(cmd["sites"]));
                if (list != null) c.Sites = list.Select(DtoMapper.FromDto).Where(s => !Util.Empty(s.Domain)).ToList();
            }
            if (cmd.ContainsKey("schedule"))
            {
                var list = Json.Decode<List<TimeSlotDto>>(Json.Encode(cmd["schedule"]));
                if (list != null) c.Schedule = list.Select(DtoMapper.FromDto).ToList();
            }
        }

        public static RemoteStateDto BuildState(Config c, string role)
        {
            DateTime now = DateTime.Now;
            var dto = new RemoteStateDto
            {
                ok = true,
                deviceId = c.DeviceId,
                deviceName = c.DeviceName,
                version = Paths.Version,
                role = role,
                paused = now < c.PauseUntil,
                pauseUntil = now < c.PauseUntil ? c.PauseUntil.ToString("yyyy-MM-dd HH:mm") : "",
                gameTimeNow = ScheduleLogic.IsGameTime(c, now),
                sitesAllowedNow = ScheduleLogic.IsSitesAllowed(c, now),
                gamingSitesPackMode = (int)c.GamingSitesPackMode,
                disabledSiteCategories = new List<string>(c.DisabledSiteCategories),
                wasdEnabled = c.WasdEnabled,
                wasdSensitivity = c.WasdSensitivity,
                detectAction = c.DetectAction,
                detectedMode = c.DetectedMode == AppMode.Schedule ? 1 : 0,
                blockDoh = c.BlockDoh,
                warnBeforeEnd = c.WarnBeforeEnd,
                relayUrl = c.RelayUrl,
                lanPort = c.LanPort,
                apps = c.Apps.Select(DtoMapper.ToDto).ToList(),
                sites = c.Sites.Select(DtoMapper.ToDto).ToList(),
                schedule = c.Schedule.Select(DtoMapper.ToDto).ToList(),
                journal = Journal.ReadLast(60).Select(j => new JournalDto { time = j.Time.ToString("dd.MM HH:mm"), user = j.User, text = j.Text }).ToList(),
                controlledUsers = c.ControlledSids.Select(Util.UserName).ToList()
            };
            if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                dto.pairedClients = c.PairedClients.Select(p => new PairedClientDto
                {
                    clientId = p.ClientId, name = p.Name, role = p.Role,
                    pairedAt = p.PairedAt.ToString("dd.MM.yyyy HH:mm"),
                    lastSync = p.LastSync.ToString("dd.MM.yyyy HH:mm")
                }).ToList();
            }
            return dto;
        }
    }

    public static class MobileWebApp
    {
        public static string LoadHtml()
        {
            string[] candidates =
            {
                Path.Combine(Paths.InstallDir, @"web\index.html"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"web\index.html"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\web\index.html")
            };
            foreach (string f in candidates)
                try { if (File.Exists(f)) return File.ReadAllText(f, Encoding.UTF8); } catch { }
            return "<!doctype html><meta charset=utf-8><title>KidGuard</title><body style='font-family:sans-serif;padding:24px'><h2>KidGuard Remote</h2><p>Сервер работает. Поместите папку web/index.html рядом с программой для веб-клиента или используйте приложение Android.</p></body>";
        }
    }
}
