using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace KidGuard
{
    /// <summary>Сквозное шифрование (AES-256-CBC + HMAC-SHA256) для безопасной передачи настроек через интернет-релей.</summary>
    public static class E2ee
    {
        public static string NewKeyBase64()
        {
            byte[] b = new byte[32];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return Convert.ToBase64String(b);
        }

        public static string NewHexToken(int bytes = 24)
        {
            byte[] b = new byte[bytes];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        public static string Encrypt(string plaintext, string keyBase64)
        {
            byte[] key = Convert.FromBase64String(keyBase64);
            byte[] iv = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(iv);
            byte[] plain = Encoding.UTF8.GetBytes(plaintext ?? "");
            byte[] ct;
            using (var aes = new AesManaged { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7, Key = key, IV = iv })
            using (var ms = new MemoryStream())
            {
                using (var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write))
                {
                    cs.Write(plain, 0, plain.Length);
                    cs.FlushFinalBlock();
                }
                ct = ms.ToArray();
            }
            byte[] ivCt = new byte[iv.Length + ct.Length];
            Buffer.BlockCopy(iv, 0, ivCt, 0, iv.Length);
            Buffer.BlockCopy(ct, 0, ivCt, iv.Length, ct.Length);
            byte[] mac;
            using (var hm = new HMACSHA256(key)) mac = hm.ComputeHash(ivCt);

            byte[] all = new byte[16 + 32 + ct.Length];
            Buffer.BlockCopy(iv, 0, all, 0, 16);
            Buffer.BlockCopy(mac, 0, all, 16, 32);
            Buffer.BlockCopy(ct, 0, all, 48, ct.Length);
            return Convert.ToBase64String(all);
        }

        public static string Decrypt(string envelopeBase64, string keyBase64)
        {
            byte[] key = Convert.FromBase64String(keyBase64);
            byte[] all = Convert.FromBase64String(envelopeBase64);
            if (all.Length < 64) throw new CryptographicException("Слишком короткий пакет");
            byte[] iv = new byte[16];
            byte[] mac = new byte[32];
            byte[] ct = new byte[all.Length - 48];
            Buffer.BlockCopy(all, 0, iv, 0, 16);
            Buffer.BlockCopy(all, 16, mac, 0, 32);
            Buffer.BlockCopy(all, 48, ct, 0, ct.Length);

            byte[] ivCt = new byte[16 + ct.Length];
            Buffer.BlockCopy(iv, 0, ivCt, 0, 16);
            Buffer.BlockCopy(ct, 0, ivCt, 16, ct.Length);
            byte[] calc;
            using (var hm = new HMACSHA256(key)) calc = hm.ComputeHash(ivCt);
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= mac[i] ^ calc[i];
            if (diff != 0) throw new CryptographicException("Ошибка проверки подлинности пакета");

            using (var aes = new AesManaged { KeySize = 256, Mode = CipherMode.CBC, Padding = PaddingMode.PKCS7, Key = key, IV = iv })
            using (var ms = new MemoryStream())
            {
                using (var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write))
                {
                    cs.Write(ct, 0, ct.Length);
                    cs.FlushFinalBlock();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }

    public static class Json
    {
        static JavaScriptSerializer Make() { return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }; }
        public static string Encode(object o) { return Make().Serialize(o); }
        public static T Decode<T>(string s) { return Make().Deserialize<T>(s); }
        public static Dictionary<string, object> DecodeObj(string s)
        {
            return Make().Deserialize<Dictionary<string, object>>(s) ?? new Dictionary<string, object>();
        }
    }

    /// <summary>Данные, зашитые в одноразовый QR-код для подключения клиента.</summary>
    public class QrPairingPayload
    {
        public int v = 1;
        public string id;     // DeviceId
        public string name;   // DeviceName
        public string lan;    // http://192.168.x.x:18455
        public string relay;  // https://relay.example.com (может быть пустым)
        public string code;   // одноразовый PairCode
        public string key;    // AES-256 ключ (base64)
        public string role;   // "parent" или "superadmin"

        public string ToQrString() { return Json.Encode(this); }

        public static QrPairingPayload Parse(string text)
        {
            if (Util.Empty(text)) return null;
            string s = text.Trim();
            // Поддержка формата kgpair://v1?d=<base64> или чистого JSON
            if (s.StartsWith("kgpair://", StringComparison.OrdinalIgnoreCase))
            {
                int i = s.IndexOf("d=", StringComparison.OrdinalIgnoreCase);
                if (i < 0) return null;
                string b64 = s.Substring(i + 2).Replace('-', '+').Replace('_', '/');
                while (b64.Length % 4 != 0) b64 += "=";
                s = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
            }
            var p = Json.Decode<QrPairingPayload>(s);
            if (p == null || Util.Empty(p.id) || Util.Empty(p.code) || Util.Empty(p.key)) return null;
            return p;
        }
    }

    /// <summary>Поиск локального IPv4 адреса компьютера в домашней Wi-Fi/LAN сети.</summary>
    public static class LanHelper
    {
        public static List<string> GetAllLanIps()
        {
            var result = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string desc = (ni.Description ?? "").ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") || desc.Contains("hyper-v") || desc.Contains("bluetooth")) continue;
                    var ipProps = ni.GetIPProperties();
                    bool hasGw = ipProps.GatewayAddresses.Count > 0;
                    foreach (UnicastIPAddressInformation ua in ipProps.UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ua.Address)) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue;
                        if (hasGw) result.Insert(0, ip); else result.Add(ip);
                    }
                }
            }
            catch { }
            result = result.Distinct().ToList();
            if (result.Count == 0) result.Add("127.0.0.1");
            return result;
        }

        public static string GetPrimaryLanIp() { return GetAllLanIps()[0]; }
    }

    /// <summary>Подключённый детский компьютер (хранится в клиенте суперадминистратора).</summary>
    public class ManagedDevice
    {
        public string DeviceId;
        public string Name;
        public string LanUrl;
        public string RelayUrl;
        public string ClientId;
        public string AuthToken;
        public string AesKey;
        public string Role;
        public DateTime LastSync;
        public string LastTransport; // "Wi-Fi / LAN" или "Интернет"
    }

    /// <summary>Снимок состояния удалённого ПК, возвращаемый по API.</summary>
    public class RemoteStateDto
    {
        public bool ok;
        public string error;
        public string deviceId;
        public string deviceName;
        public string version;
        public string role;
        public bool paused;
        public string pauseUntil;
        public bool gameTimeNow;
        public bool sitesAllowedNow;
        public int gamingSitesPackMode;
        public List<string> disabledSiteCategories = new List<string>();
        public bool wasdEnabled;
        public int wasdSensitivity;
        public int detectAction;
        public int detectedMode;
        public bool blockDoh;
        public bool warnBeforeEnd;
        public string relayUrl;
        public int lanPort;
        public List<AppRuleDto> apps = new List<AppRuleDto>();
        public List<SiteRuleDto> sites = new List<SiteRuleDto>();
        public List<TimeSlotDto> schedule = new List<TimeSlotDto>();
        public List<JournalDto> journal = new List<JournalDto>();
        public List<PairedClientDto> pairedClients = new List<PairedClientDto>();
        public List<string> controlledUsers = new List<string>();
    }

    public class AppRuleDto
    {
        public string id, name, fileName, productName, companyName, originalFileName, publisher, sha256, examplePath;
        public int mode;
        public bool useFileName, useProduct, useSignature, wholePublisher, useHash, autoDetected;
    }

    public class SiteRuleDto
    {
        public string domain;
        public int mode;
        public bool autoDetected;
    }

    public class TimeSlotDto
    {
        public int daysMask, fromMin, toMin, target;
        public bool isBlock;
    }

    public class JournalDto { public string time, user, text; }
    public class PairedClientDto { public string clientId, name, role, pairedAt, lastSync; }

    public static class DtoMapper
    {
        public static AppRuleDto ToDto(AppRule r)
        {
            return new AppRuleDto
            {
                id = r.Id, name = r.Name, mode = (int)r.Mode,
                useFileName = r.UseFileName, fileName = r.FileName,
                useProduct = r.UseProduct, productName = r.ProductName, companyName = r.CompanyName, originalFileName = r.OriginalFileName,
                useSignature = r.UseSignature, publisher = r.Publisher, wholePublisher = r.WholePublisher,
                useHash = r.UseHash, sha256 = r.Sha256, examplePath = r.ExamplePath, autoDetected = r.AutoDetected
            };
        }

        public static AppRule FromDto(AppRuleDto d)
        {
            return new AppRule
            {
                Id = Util.Empty(d.id) ? Guid.NewGuid().ToString("N") : d.id,
                Name = d.name ?? "Программа",
                Mode = (AppMode)Math.Max(0, Math.Min(2, d.mode)),
                UseFileName = d.useFileName, FileName = d.fileName,
                UseProduct = d.useProduct, ProductName = d.productName, CompanyName = d.companyName, OriginalFileName = d.originalFileName,
                UseSignature = d.useSignature, Publisher = d.publisher, WholePublisher = d.wholePublisher,
                UseHash = d.useHash, Sha256 = d.sha256, ExamplePath = d.examplePath, AutoDetected = d.autoDetected,
                Added = DateTime.Now
            };
        }

        public static SiteRuleDto ToDto(SiteRule s) { return new SiteRuleDto { domain = s.Domain, mode = (int)s.Mode, autoDetected = s.AutoDetected }; }
        public static SiteRule FromDto(SiteRuleDto d)
        {
            return new SiteRule { Domain = Util.NormalizeDomain(d.domain) ?? d.domain, Mode = (SiteMode)Math.Max(0, Math.Min(1, d.mode)), AutoDetected = d.autoDetected, Added = DateTime.Now };
        }

        public static TimeSlotDto ToDto(TimeSlot s)
        {
            return new TimeSlotDto { daysMask = s.DaysMask, fromMin = s.FromMin, toMin = s.ToMin, isBlock = s.IsBlock, target = (int)s.Target };
        }

        public static TimeSlot FromDto(TimeSlotDto d)
        {
            return new TimeSlot { DaysMask = d.daysMask & 0x7F, FromMin = d.fromMin, ToMin = d.toMin, IsBlock = d.isBlock, Target = (ScheduleTarget)Math.Max(0, Math.Min(2, d.target)) };
        }
    }

    /// <summary>Клиент синхронизации по запросу: сначала пробует местный Wi-Fi (LAN), при недоступности — Интернет-релей с E2EE.</summary>
    public static class RemoteSyncClient
    {
        static RemoteSyncClient()
        {
            try
            {
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls; // TLS 1.2
            }
            catch { }
        }

        static string HttpPost(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.ServicePoint.Expect100Continue = false;
            req.KeepAlive = false;
            if (headers != null) foreach (var kv in headers) req.Headers[kv.Key] = kv.Value;
            byte[] data = Encoding.UTF8.GetBytes(jsonBody ?? "{}");
            req.ContentLength = data.Length;
            using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        /// <summary>Выполняет одноразовое подключение по QR-коду (LAN, затем Интернет-релей).</summary>
        public static ManagedDevice Pair(QrPairingPayload qr, string clientName, out string transport, out string error)
        {
            transport = null;
            error = null;
            var body = Json.Encode(new Dictionary<string, object>
            {
                { "action", "pair" },
                { "code", qr.code },
                { "clientName", Util.Empty(clientName) ? Environment.MachineName : clientName }
            });

            string respJson = null;
            var errs = new List<string>();
            // 1. Пробуем местный Wi-Fi / LAN
            if (!Util.Empty(qr.lan))
            {
                try
                {
                    string enc = E2ee.Encrypt(body, qr.key);
                    string raw = HttpPost(qr.lan.TrimEnd('/') + "/api/rpc",
                        Json.Encode(new Dictionary<string, object> { { "pairCode", qr.code }, { "enc", enc } }),
                        null, 5000);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), qr.key);
                        transport = "Wi-Fi / LAN";
                    }
                    else if (env.ContainsKey("error")) errs.Add("Wi-Fi (" + qr.lan + "): " + env["error"]);
                }
                catch (Exception ex) { errs.Add("Wi-Fi (" + qr.lan + "): " + ex.Message); }
            }

            // 2. Если LAN недоступен — пробуем Интернет-релей
            if (respJson == null && !Util.Empty(qr.relay))
            {
                try
                {
                    string enc = E2ee.Encrypt(body, qr.key);
                    string raw = HttpPost(qr.relay.TrimEnd('/') + "/api/relay/" + Uri.EscapeDataString(qr.id) + "/request",
                        Json.Encode(new Dictionary<string, object> { { "pairCode", qr.code }, { "enc", enc } }),
                        null, 22000);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), qr.key);
                        transport = L.T("Internet", "Интернет", "Інтернет");
                    }
                    else if (env.ContainsKey("error")) errs.Add("Internet (" + qr.relay + "): " + env["error"]);
                }
                catch (Exception ex) { errs.Add("Internet (" + qr.relay + "): " + ex.Message); }
            }

            if (respJson == null)
            {
                error = errs.Count > 0 ? string.Join("\n", errs) : L.T("Could not reach the child PC via Wi-Fi or Internet.", "Не удалось связаться с компьютером ни по Wi-Fi, ни через интернет.", "Не вдалося зв’язатися з комп’ютером ані по Wi-Fi, ані через Інтернет.");
                return null;
            }

            var res = Json.DecodeObj(respJson);
            if (!res.ContainsKey("ok") || !(bool)res["ok"])
            {
                error = res.ContainsKey("error") ? Convert.ToString(res["error"]) : "Код подключения отклонён (возможно, уже использован или истёк).";
                return null;
            }

            return new ManagedDevice
            {
                DeviceId = Convert.ToString(res["deviceId"]),
                Name = Convert.ToString(res["deviceName"]),
                LanUrl = qr.lan,
                RelayUrl = qr.relay,
                ClientId = Convert.ToString(res["clientId"]),
                AuthToken = Convert.ToString(res["authToken"]),
                AesKey = qr.key,
                Role = Convert.ToString(res["role"]),
                LastSync = DateTime.Now,
                LastTransport = transport
            };
        }

        public static Dictionary<string, object> CallRaw(ManagedDevice dev, Dictionary<string, object> payload, out string transport, out string error)
        {
            transport = null;
            error = null;
            payload["clientId"] = dev.ClientId;
            payload["authToken"] = dev.AuthToken;
            string enc = E2ee.Encrypt(Json.Encode(payload), dev.AesKey);
            string wire = Json.Encode(new Dictionary<string, object> { { "clientId", dev.ClientId }, { "enc", enc } });

            string respJson = null;
            if (!Util.Empty(dev.LanUrl))
            {
                try
                {
                    string raw = HttpPost(dev.LanUrl.TrimEnd('/') + "/api/rpc", wire, null, 12000);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), dev.AesKey);
                        transport = "Wi-Fi / LAN";
                    }
                    else if (env.ContainsKey("error")) error = env["error"].ToString();
                }
                catch { }
            }
            if (respJson == null && !Util.Empty(dev.RelayUrl))
            {
                try
                {
                    string raw = HttpPost(dev.RelayUrl.TrimEnd('/') + "/api/relay/" + Uri.EscapeDataString(dev.DeviceId) + "/request", wire, null, 24000);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), dev.AesKey);
                        transport = L.T("Internet", "Интернет", "Інтернет");
                    }
                    else if (env.ContainsKey("error")) error = env["error"].ToString();
                }
                catch (Exception ex) { error = "Internet: " + ex.Message; }
            }
            if (respJson == null)
            {
                if (Util.Empty(error)) error = L.T("PC unreachable.", "Компьютер недоступен.", "Комп’ютер недоступний.");
                return null;
            }
            return Json.DecodeObj(respJson);
        }

        /// <summary>Отправляет зашифрованную команду на детский ПК (LAN -> Интернет).</summary>
        public static RemoteStateDto Call(ManagedDevice dev, Dictionary<string, object> payload, out string transport, out string error)
        {
            transport = null;
            error = null;
            payload["clientId"] = dev.ClientId;
            payload["authToken"] = dev.AuthToken;
            string enc = E2ee.Encrypt(Json.Encode(payload), dev.AesKey);
            string wire = Json.Encode(new Dictionary<string, object> { { "clientId", dev.ClientId }, { "enc", enc } });

            string respJson = null;
            if (!Util.Empty(dev.LanUrl))
            {
                try
                {
                    string raw = HttpPost(dev.LanUrl.TrimEnd('/') + "/api/rpc", wire, null, 2500);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), dev.AesKey);
                        transport = "Wi-Fi / LAN";
                    }
                    else if (env.ContainsKey("error")) error = env["error"].ToString();
                }
                catch { }
            }

            if (respJson == null && !Util.Empty(dev.RelayUrl))
            {
                try
                {
                    string raw = HttpPost(dev.RelayUrl.TrimEnd('/') + "/api/relay/" + Uri.EscapeDataString(dev.DeviceId) + "/request", wire, null, 22000);
                    var env = Json.DecodeObj(raw);
                    if (env.ContainsKey("enc") && env["enc"] != null)
                    {
                        respJson = E2ee.Decrypt(env["enc"].ToString(), dev.AesKey);
                        transport = "Интернет";
                    }
                    else if (env.ContainsKey("error")) error = env["error"].ToString();
                }
                catch (Exception ex) { error = "Интернет: " + ex.Message; }
            }

            if (respJson == null)
            {
                if (Util.Empty(error)) error = "Компьютер недоступен (выключен или нет связи по Wi-Fi / интернету).";
                return null;
            }
            var dto = Json.Decode<RemoteStateDto>(respJson);
            if (dto == null || !dto.ok)
            {
                error = dto != null && !Util.Empty(dto.error) ? dto.error : "Ошибка ответа от компьютера.";
                return null;
            }
            dev.LastSync = DateTime.Now;
            dev.LastTransport = transport;
            if (!Util.Empty(dto.deviceName)) dev.Name = dto.deviceName;
            if (!Util.Empty(dto.relayUrl)) dev.RelayUrl = dto.relayUrl;
            return dto;
        }
    }
}
