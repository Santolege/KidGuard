using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace KidGuard
{
    /// <summary>Сведения о файле программы: имя, внутреннее название, цифровая подпись, отпечаток.</summary>
    public class FileFacts
    {
        public string Path;
        public string FileName;
        public string ProductName;
        public string CompanyName;
        public string Description;
        public string OriginalFileName;
        public string Publisher;
        public long Size;
        public DateTime Modified;
        string sha;
        bool shaDone;

        public string Sha256
        {
            get
            {
                if (!shaDone)
                {
                    shaDone = true;
                    try
                    {
                        using (var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var h = SHA256.Create())
                            sha = BitConverter.ToString(h.ComputeHash(fs)).Replace("-", "");
                    }
                    catch { sha = null; }
                }
                return sha;
            }
        }

        public string BestName
        {
            get
            {
                if (!Util.Empty(Description) && Description.Length < 60) return Description.Trim();
                if (!Util.Empty(ProductName) && ProductName.Length < 60) return ProductName.Trim();
                return System.IO.Path.GetFileNameWithoutExtension(FileName);
            }
        }
    }

    public static class FileInspector
    {
        static readonly Dictionary<string, FileFacts> Cache = new Dictionary<string, FileFacts>(StringComparer.OrdinalIgnoreCase);
        static readonly object Sync = new object();

        public static FileFacts Get(string path)
        {
            if (Util.Empty(path)) return null;
            FileInfo fi;
            try { fi = new FileInfo(path); if (!fi.Exists) return null; }
            catch { return null; }

            lock (Sync)
            {
                FileFacts f;
                if (Cache.TryGetValue(path, out f) && f.Size == fi.Length && f.Modified == fi.LastWriteTimeUtc) return f;
            }

            var n = new FileFacts { Path = path, FileName = fi.Name, Size = fi.Length, Modified = fi.LastWriteTimeUtc };
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                n.ProductName = Util.Trim(v.ProductName);
                n.CompanyName = Util.Trim(v.CompanyName);
                n.Description = Util.Trim(v.FileDescription);
                n.OriginalFileName = Util.Trim(v.OriginalFilename);
            }
            catch { }
            n.Publisher = GetPublisher(path);

            lock (Sync)
            {
                if (Cache.Count > 3000) Cache.Clear();
                Cache[path] = n;
            }
            return n;
        }

        /// <summary>Имя издателя из цифровой подписи Authenticode (поле CN сертификата).</summary>
        public static string GetPublisher(string path)
        {
            try
            {
                X509Certificate c = X509Certificate.CreateFromSignedFile(path);
                using (var c2 = new X509Certificate2(c))
                {
                    string n = c2.GetNameInfo(X509NameType.SimpleName, false);
                    return Util.Empty(n) ? null : n.Trim();
                }
            }
            catch { return null; }
        }
    }

    /// <summary>Сравнение запущенных программ с правилами.</summary>
    public static class RuleEngine
    {
        static bool FileNameMatch(AppRule r, FileFacts f)
        {
            if (Util.Empty(r.FileName)) return false;
            foreach (string part in r.FileName.Split(';', ','))
                if (Util.Eq(part, f.FileName)) return true;
            return false;
        }

        static bool ProductMatch(AppRule r, FileFacts f)
        {
            if (!Util.Empty(r.ProductName) && Util.Eq(r.ProductName, f.ProductName) &&
                (Util.Empty(r.CompanyName) || Util.Eq(r.CompanyName, f.CompanyName))) return true;
            if (!Util.Empty(r.OriginalFileName) && Util.Eq(r.OriginalFileName, f.OriginalFileName)) return true;
            return false;
        }

        static bool HasProduct(AppRule r) { return !Util.Empty(r.ProductName) || !Util.Empty(r.OriginalFileName); }

        static bool SignatureMatch(AppRule r, FileFacts f)
        {
            if (Util.Empty(r.Publisher) || !Util.Eq(r.Publisher, f.Publisher)) return false;
            // Блокировать «все программы» Microsoft нельзя — иначе сломается Windows
            bool whole = r.WholePublisher && r.Publisher.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0;
            if (whole || Util.Empty(r.ProductName)) return true;
            return Util.Eq(r.ProductName, f.ProductName);
        }

        static bool HashMatch(AppRule r, FileFacts f)
        {
            return !Util.Empty(r.Sha256) && Util.Eq(r.Sha256, f.Sha256);
        }

        /// <summary>Для запретов достаточно одного совпадения (переименование не поможет).</summary>
        public static bool MatchesAny(AppRule r, FileFacts f)
        {
            if (f == null) return false;
            if (r.UseFileName && FileNameMatch(r, f)) return true;
            if (r.UseProduct && ProductMatch(r, f)) return true;
            if (r.UseSignature && SignatureMatch(r, f)) return true;
            if (r.UseHash && HashMatch(r, f)) return true;
            return false;
        }

        /// <summary>Для разрешений должны совпасть все отмеченные признаки (чтобы игру нельзя было выдать за разрешённую программу).</summary>
        public static bool MatchesAll(AppRule r, FileFacts f)
        {
            if (f == null) return false;
            int used = 0;
            if (r.UseFileName && !Util.Empty(r.FileName)) { used++; if (!FileNameMatch(r, f)) return false; }
            if (r.UseProduct && HasProduct(r)) { used++; if (!ProductMatch(r, f)) return false; }
            if (r.UseSignature && !Util.Empty(r.Publisher)) { used++; if (!SignatureMatch(r, f)) return false; }
            if (r.UseHash && !Util.Empty(r.Sha256)) { used++; if (!HashMatch(r, f)) return false; }
            return used > 0;
        }

        public static bool IsBlockedNow(AppRule r, bool gameTime)
        {
            return r.Mode == AppMode.Blocked || (r.Mode == AppMode.Schedule && !gameTime);
        }

        public static AppRule FindBlocking(Config c, FileFacts f, bool gameTime)
        {
            foreach (AppRule r in c.Apps)
                if (IsBlockedNow(r, gameTime) && MatchesAny(r, f)) return r;
            return null;
        }

        public static AppRule FindAllowing(Config c, FileFacts f, bool gameTime)
        {
            foreach (AppRule r in c.Apps)
                if ((r.Mode == AppMode.Allowed || (r.Mode == AppMode.Schedule && gameTime)) && MatchesAll(r, f)) return r;
            return null;
        }

        public static AppRule FindAny(Config c, FileFacts f)
        {
            foreach (AppRule r in c.Apps) if (MatchesAny(r, f)) return r;
            return null;
        }

        public static AppRule FromFacts(FileFacts f, AppMode mode, bool withHash)
        {
            var r = new AppRule
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = f.BestName,
                Mode = mode,
                UseFileName = true,
                FileName = f.FileName,
                ProductName = f.ProductName,
                CompanyName = f.CompanyName,
                OriginalFileName = f.OriginalFileName,
                Publisher = f.Publisher,
                ExamplePath = f.Path,
                Added = DateTime.Now
            };
            r.UseProduct = !Util.Empty(r.ProductName) || !Util.Empty(r.OriginalFileName);
            r.UseSignature = !Util.Empty(r.Publisher);
            if (withHash) { r.Sha256 = f.Sha256; r.UseHash = !Util.Empty(r.Sha256); }
            return r;
        }

        public static string Describe(AppRule r)
        {
            var parts = new List<string>();
            if (r.UseFileName && !Util.Empty(r.FileName)) parts.Add("файл «" + r.FileName + "»");
            if (r.UseProduct && HasProduct(r)) parts.Add("название «" + (Util.Empty(r.ProductName) ? r.OriginalFileName : r.ProductName) + "»");
            if (r.UseSignature && !Util.Empty(r.Publisher)) parts.Add((r.WholePublisher ? "все программы издателя «" : "подпись «") + r.Publisher + "»");
            if (r.UseHash && !Util.Empty(r.Sha256)) parts.Add("отпечаток файла");
            return parts.Count == 0 ? "—" : string.Join(", ", parts);
        }
    }
}
