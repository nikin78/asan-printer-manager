using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.Configuration
{
    /// <summary>
    /// Backward-compatible external configuration and secrets loader.
    /// Supports legacy secrets.local.json (DefaultUser, DefaultPasswords) and v2 extensions
    /// (ServerIP/ServerHost, InternalDnsIP, CandidateShares, DriverRoots, LocalBackupRoot)
    /// plus ASAN_* environment variable overrides.
    /// </summary>
    public static class RuntimeSecretsLoader
    {
        private const string LegacyPlaceholder = "__ASAN_DEFAULT_PASSWORDS_PLACEHOLDER__";

        public static AppRuntimeConfig Load(string explicitSecretsFilePath, string baseDirectory)
        {
            AppRuntimeConfig config = new AppRuntimeConfig();
            PopulateDefaultLocalDriverRoots(config);

            string foundPath = ResolveSecretsFilePath(explicitSecretsFilePath, baseDirectory);
            if (!string.IsNullOrEmpty(foundPath) && File.Exists(foundPath))
            {
                ApplyJsonFile(config, foundPath);
            }

            ApplyEnvironmentVariables(config);
            return config;
        }

        private static readonly string[] SecretFileNames = new string[]
        {
            "secrets.local.json",
            "secrets.local.json.txt",
            "secrets.local.json.json",
            "appsettings.local.json"
        };

        public static string ResolveSecretsFilePath(string explicitPath, string baseDirectory)
        {
            List<string> candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitPath))
            {
                candidates.Add(explicitPath.Trim());
            }
            else
            {
                string envPath = Environment.GetEnvironmentVariable("ASAN_SECRETS_FILE");
                if (!string.IsNullOrWhiteSpace(envPath))
                {
                    candidates.Add(envPath.Trim());
                }

                string effectiveDir = baseDirectory;
                if (string.IsNullOrWhiteSpace(effectiveDir))
                {
                    effectiveDir = AppDomain.CurrentDomain.BaseDirectory;
                }

                AddDirectoryAndAncestorCandidates(candidates, effectiveDir, 3);

                try
                {
                    AddDirectoryAndAncestorCandidates(candidates, Environment.CurrentDirectory, 1);
                }
                catch
                {
                }

                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(localAppData))
                {
                    AddDirectoryCandidates(candidates, Path.Combine(localAppData, "AsanPrinterManager"));
                }

                string commonAppData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                if (!string.IsNullOrWhiteSpace(commonAppData))
                {
                    AddDirectoryCandidates(candidates, Path.Combine(commonAppData, "AsanPrinterManager"));
                }
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                if (!string.IsNullOrWhiteSpace(cand) && File.Exists(cand))
                {
                    return cand;
                }
            }
            return null;
        }

        private static void AddDirectoryAndAncestorCandidates(List<string> candidates, string startDir, int maxParentHops)
        {
            if (string.IsNullOrWhiteSpace(startDir))
            {
                return;
            }
            try
            {
                DirectoryInfo current = new DirectoryInfo(startDir.Trim());
                int hop = 0;
                while (current != null && hop <= maxParentHops)
                {
                    // Never probe bare drive roots (e.g. C:\ or D:\) for secrets files.
                    if (current.Parent == null)
                    {
                        break;
                    }
                    AddDirectoryCandidates(candidates, current.FullName);
                    current = current.Parent;
                    hop++;
                }
            }
            catch
            {
            }
        }

        private static void AddDirectoryCandidates(List<string> candidates, string dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath))
            {
                return;
            }
            for (int i = 0; i < SecretFileNames.Length; i++)
            {
                string full = Path.Combine(dirPath, SecretFileNames[i]);
                if (!ContainsPathIgnoreCase(candidates, full))
                {
                    candidates.Add(full);
                }
            }
        }

        private static bool ContainsPathIgnoreCase(List<string> list, string candidate)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsUsableSecretValue(string secret)
        {
            if (string.IsNullOrWhiteSpace(secret))
            {
                return false;
            }
            string trimmed = secret.Trim();
            if (string.Equals(trimmed, LegacyPlaceholder, StringComparison.Ordinal))
            {
                return false;
            }
            if (trimmed.StartsWith("CHANGE_ME_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }

        private static void ApplyJsonFile(AppRuntimeConfig config, string filePath)
        {
            try
            {
                string raw = ReadTextWithFallback(filePath);
                IDictionary<string, object> map = JsonSerializerHelper.DeserializeObjectGraph(raw);
                if (map == null || map.Count == 0)
                {
                    return;
                }

                string user = JsonSerializerHelper.GetString(map, "DefaultUser", null);
                if (string.IsNullOrWhiteSpace(user))
                {
                    user = JsonSerializerHelper.GetString(map, "UserName", null);
                }
                if (!string.IsNullOrWhiteSpace(user))
                {
                    config.DefaultUser = user.Trim();
                }

                List<string> passwords = JsonSerializerHelper.GetStringList(map, "DefaultPasswords");
                if (passwords.Count == 0)
                {
                    passwords = JsonSerializerHelper.GetStringList(map, "Passwords");
                }
                for (int i = 0; i < passwords.Count; i++)
                {
                    string pw = passwords[i];
                    if (IsUsableSecretValue(pw) && !config.DefaultPasswords.Contains(pw))
                    {
                        config.DefaultPasswords.Add(pw);
                    }
                }

                string serverIp = JsonSerializerHelper.GetString(map, "ServerIP", null);
                if (string.IsNullOrWhiteSpace(serverIp))
                {
                    serverIp = JsonSerializerHelper.GetString(map, "ServerHost", null);
                }
                if (string.IsNullOrWhiteSpace(serverIp))
                {
                    serverIp = JsonSerializerHelper.GetString(map, "BackupServer", null);
                }
                if (!string.IsNullOrWhiteSpace(serverIp))
                {
                    config.ServerHost = serverIp.Trim();
                }

                string dnsIp = JsonSerializerHelper.GetString(map, "InternalDnsIP", null);
                if (string.IsNullOrWhiteSpace(dnsIp))
                {
                    dnsIp = JsonSerializerHelper.GetString(map, "InternalDnsHost", null);
                }
                if (!string.IsNullOrWhiteSpace(dnsIp))
                {
                    config.InternalDnsHost = dnsIp.Trim();
                }

                string localRoot = JsonSerializerHelper.GetString(map, "LocalBackupRoot", null);
                if (string.IsNullOrWhiteSpace(localRoot))
                {
                    localRoot = JsonSerializerHelper.GetString(map, "OfflineLocalRoot", null);
                }
                if (!string.IsNullOrWhiteSpace(localRoot))
                {
                    config.LocalBackupRoot = localRoot.Trim();
                }

                List<string> shares = JsonSerializerHelper.GetStringList(map, "CandidateShares");
                if (shares.Count == 0)
                {
                    shares = JsonSerializerHelper.GetStringList(map, "Shares");
                }
                for (int i = 0; i < shares.Count; i++)
                {
                    if (!config.CandidateShares.Contains(shares[i]))
                    {
                        config.CandidateShares.Add(shares[i]);
                    }
                }

                List<string> drvRoots = JsonSerializerHelper.GetStringList(map, "DriverRoots");
                for (int i = 0; i < drvRoots.Count; i++)
                {
                    if (!config.DriverSearchRoots.Contains(drvRoots[i]))
                    {
                        config.DriverSearchRoots.Insert(i, drvRoots[i]);
                    }
                }

                config.SecretsLoadedFrom = filePath;
            }
            catch
            {
                // Fail-safe: malformed local JSON must not crash startup.
            }
        }

        private static void ApplyEnvironmentVariables(AppRuntimeConfig config)
        {
            string envServer = Environment.GetEnvironmentVariable("ASAN_SERVER_IP");
            if (string.IsNullOrWhiteSpace(envServer))
            {
                envServer = Environment.GetEnvironmentVariable("ASAN_BACKUP_SERVER");
            }
            if (!string.IsNullOrWhiteSpace(envServer))
            {
                config.ServerHost = envServer.Trim();
            }

            string envDns = Environment.GetEnvironmentVariable("ASAN_INTERNAL_DNS");
            if (!string.IsNullOrWhiteSpace(envDns))
            {
                config.InternalDnsHost = envDns.Trim();
            }

            string envUser = Environment.GetEnvironmentVariable("ASAN_DEFAULT_USER");
            if (!string.IsNullOrWhiteSpace(envUser))
            {
                config.DefaultUser = envUser.Trim();
            }

            string envPws = Environment.GetEnvironmentVariable("ASAN_DEFAULT_PASSWORDS");
            if (!string.IsNullOrWhiteSpace(envPws))
            {
                string[] parts = envPws.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string pw = parts[i];
                    if (IsUsableSecretValue(pw) && !config.DefaultPasswords.Contains(pw))
                    {
                        config.DefaultPasswords.Insert(0, pw);
                    }
                }
            }

            string envShares = Environment.GetEnvironmentVariable("ASAN_CANDIDATE_SHARES");
            if (!string.IsNullOrWhiteSpace(envShares))
            {
                string[] parts = envShares.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string sh = parts[i].Trim();
                    if (!string.IsNullOrEmpty(sh) && !config.CandidateShares.Contains(sh))
                    {
                        config.CandidateShares.Insert(0, sh);
                    }
                }
            }

            string envDriverRoots = Environment.GetEnvironmentVariable("ASAN_DRIVER_ROOTS");
            if (!string.IsNullOrWhiteSpace(envDriverRoots))
            {
                string[] parts = envDriverRoots.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    string dr = parts[i].Trim();
                    if (!string.IsNullOrEmpty(dr) && !config.DriverSearchRoots.Contains(dr))
                    {
                        config.DriverSearchRoots.Insert(0, dr);
                    }
                }
            }

            string envLocalRoot = Environment.GetEnvironmentVariable("ASAN_LOCAL_BACKUP_ROOT");
            if (!string.IsNullOrWhiteSpace(envLocalRoot))
            {
                config.LocalBackupRoot = envLocalRoot.Trim();
            }
        }

        private static void PopulateDefaultLocalDriverRoots(AppRuntimeConfig config)
        {
            string sysDrive = Environment.GetEnvironmentVariable("SystemDrive");
            if (string.IsNullOrWhiteSpace(sysDrive))
            {
                sysDrive = "C:";
            }
            string usersRoot = Path.Combine(sysDrive + "\\", "Users", "admin");
            string[] relFolders = new string[]
            {
                @"드라이버(win10_x64)\PRT",
                @"드라이버(win10x64)\PRT",
                @"드라이버(win10_x64)\AMIS3.0장비\PRT",
                @"드라이버(win10x64)\AMIS3.0장비\PRT",
                @"드라이버(win10_x64)\AMIS 3.0 장비\ZT411 (약국용 신형라벨프린터)",
                @"드라이버(win10x64)\AMIS 3.0 장비\ZT411 (약국용 신형라벨프린터)"
            };
            for (int i = 0; i < relFolders.Length; i++)
            {
                config.DriverSearchRoots.Add(Path.Combine(usersRoot, relFolders[i]));
            }
            config.DriverSearchRoots.Add(Path.Combine(sysDrive + "\\", "Drivers", "PRT"));
        }

        private static string ReadTextWithFallback(string path)
        {
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                return File.ReadAllText(path, strictUtf8);
            }
            catch
            {
                return File.ReadAllText(path, Encoding.Default);
            }
        }
    }
}
