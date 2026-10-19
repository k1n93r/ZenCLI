using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("ZEN CLI")]
[assembly: AssemblyDescription("AI coding agent in your terminal, powered by zendigikey.shop")]
[assembly: AssemblyCompany("ZendiKey")]
[assembly: AssemblyProduct("ZEN CLI")]
[assembly: AssemblyCopyright("Copyright 2026")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ZenCli
{
    /// <summary>
    /// `zenapi` = a thin launcher around the open-source OpenCode agent (MIT, github.com/anomalyco/opencode).
    /// It signs the customer in with a ZEN code or sk- key, writes an isolated OpenCode config that only
    /// talks to zendigikey.shop with the models of that key, then hands the terminal to OpenCode.
    /// </summary>
    internal static class Program
    {
        internal const string Version = "1.0.0";
        internal const string EngineVersion = "1.19.3";
        internal const string Site = "https://zendigikey.shop";
        internal const string BaseUrl = Site + "/v1";
        internal const string ReleaseRepo = "k1n93r/ZenCLI";

        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
                Console.InputEncoding = new UTF8Encoding(false);
            }
            catch
            {
            }

            try
            {
                string command = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
                switch (command)
                {
                    case "login":
                        return Login(args.Length > 1 ? args[1] : null) ? 0 : 1;
                    case "logout":
                        Store.Clear();
                        Ui.Ok("Đã đăng xuất. Gõ `zenapi` để đăng nhập lại.");
                        return 0;
                    case "status":
                        return Status();
                    case "models":
                        return ListModels();
                    case "update":
                        return Updater.Update() ? 0 : 1;
                    case "install":
                        Installer.Install(true);
                        return 0;
                    case "uninstall":
                        return Installer.Uninstall();
                    case "version":
                    case "--version":
                    case "-v":
                        Console.WriteLine("zenapi " + Version + " (engine OpenCode " + Engine.InstalledVersion() + ")");
                        return 0;
                    case "help":
                    case "--help":
                    case "-h":
                        Help();
                        return 0;
                }

                // Started by double-click from Downloads (or anywhere outside the install dir):
                // install first so `zenapi` works from any terminal afterwards.
                if (!Installer.IsRunningInstalled())
                {
                    Installer.Install(false);
                }

                return Launch();
            }
            catch (Exception ex)
            {
                Ui.Error(ex.Message);
                if (!Installer.IsRunningInstalled() && Environment.UserInteractive)
                {
                    Ui.Pause();
                }
                return 1;
            }
        }

        private static int Launch()
        {
            Account account = Store.Load();
            if (account == null)
            {
                Ui.Banner();
                if (!Login(null))
                {
                    return 1;
                }
                account = Store.Load();
            }

            Engine.Ensure();

            List<string> models;
            try
            {
                models = Gateway.ListModels(account.Key);
                Store.SaveModels(models);
            }
            catch (GatewayAuthException ex)
            {
                Ui.Error("Key không còn dùng được: " + ex.Message);
                Ui.Info("Gõ `zenapi login` để nhập mã/key mới.");
                return 1;
            }
            catch (Exception ex)
            {
                models = Store.LoadModels();
                if (models.Count == 0)
                {
                    throw new InvalidOperationException("Không lấy được danh sách model: " + ex.Message);
                }
                Ui.Warn("Không kết nối được zendigikey.shop (" + ex.Message + "), dùng danh sách model đã lưu.");
            }

            if (models.Count == 0)
            {
                throw new InvalidOperationException("Key này chưa có model nào. Liên hệ admin.");
            }

            ConfigWriter.Write(models, Store.LoadPreferredModel());
            Updater.NotifyIfNewer();
            return Engine.Run(account.Key, RawArguments());
        }

        internal static bool Login(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                Console.WriteLine();
                Console.Write("Nhập mã ZEN (ZEN-XXX-XXX-XXX) hoặc API key (sk-...): ");
                input = Console.ReadLine();
            }
            input = (input ?? string.Empty).Trim();
            if (input.Length == 0)
            {
                Ui.Error("Chưa nhập mã hoặc key.");
                return false;
            }

            string key = input;
            if (Gateway.IsZenCode(input))
            {
                Ui.Info("Đang đổi mã " + input.ToUpperInvariant() + " lấy key...");
                ClaimResult claim = Gateway.Claim(input);
                key = claim.Key;
                Ui.Ok((claim.Recovered ? "Lấy lại key thành công: " : "Nhận key thành công: ") + claim.Summary);
            }
            else if (!key.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                Ui.Error("Không nhận ra. Mã có dạng ZEN-XXX-XXX-XXX, key có dạng sk-...");
                return false;
            }

            List<string> models;
            try
            {
                models = Gateway.ListModels(key);
            }
            catch (Exception ex)
            {
                Ui.Error("Key không hợp lệ: " + ex.Message);
                return false;
            }

            Store.Save(key);
            Store.SaveModels(models);
            Ui.Ok("Đăng nhập xong. Model của gói: " + string.Join(", ", models.ToArray()));
            try
            {
                Ui.Info("Gói: " + Gateway.Check(key).Summary);
            }
            catch
            {
            }
            return true;
        }

        private static int Status()
        {
            Account account = Store.Load();
            if (account == null)
            {
                Ui.Warn("Chưa đăng nhập. Gõ `zenapi` hoặc `zenapi login`.");
                return 1;
            }
            KeyStatus status = Gateway.Check(account.Key);
            Console.WriteLine("Key:      " + Mask(account.Key));
            Console.WriteLine("Gói:      " + status.Summary);
            Console.WriteLine("Trạng thái: " + (status.Active ? "đang hoạt động" : status.Status));
            Console.WriteLine("Engine:   OpenCode " + Engine.InstalledVersion());
            Console.WriteLine("zenapi:   " + Version);
            return status.Active ? 0 : 1;
        }

        private static int ListModels()
        {
            Account account = Store.Load();
            if (account == null)
            {
                Ui.Warn("Chưa đăng nhập. Gõ `zenapi login`.");
                return 1;
            }
            List<string> models;
            try
            {
                models = Gateway.ListModels(account.Key);
                Store.SaveModels(models);
            }
            catch (GatewayAuthException)
            {
                throw;
            }
            catch (Exception ex)
            {
                models = Store.LoadModels();
                if (models.Count == 0)
                {
                    throw;
                }
                Ui.Warn("Không kết nối được zendigikey.shop (" + ex.Message + "), hiện danh sách đã lưu.");
            }
            foreach (string model in ModelCatalog.Order(models))
            {
                ModelInfo info = ModelCatalog.Describe(model);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-24} {1,-22} context {2}", model, info.Name, ModelCatalog.FormatTokens(info.Context)));
            }
            Console.WriteLine();
            Console.WriteLine("Trong ZEN CLI gõ /models để đổi model, hoặc chạy: zenapi -m zen/<model>");
            return 0;
        }

        private static void Help()
        {
            Console.WriteLine("ZEN CLI " + Version + " - AI coding agent trong terminal, chạy bằng key zendigikey.shop");
            Console.WriteLine();
            Console.WriteLine("  zenapi                 mở ZEN CLI trong thư mục hiện tại (lần đầu sẽ hỏi mã/key)");
            Console.WriteLine("  zenapi login [mã|key]  đăng nhập bằng mã ZEN-XXX-XXX-XXX hoặc key sk-...");
            Console.WriteLine("  zenapi status          xem gói, số dư, hạn dùng");
            Console.WriteLine("  zenapi models          xem model của gói");
            Console.WriteLine("  zenapi update          cập nhật ZEN CLI");
            Console.WriteLine("  zenapi logout          xoá key đã lưu");
            Console.WriteLine("  zenapi uninstall       gỡ ZEN CLI");
            Console.WriteLine();
            Console.WriteLine("Mọi lệnh khác được chuyển cho engine, ví dụ:");
            Console.WriteLine("  zenapi -c              tiếp tục phiên gần nhất");
            Console.WriteLine("  zenapi run \"...\"       chạy một yêu cầu không cần giao diện");
            Console.WriteLine("  zenapi -m zen/gemini-4-argon");
            Console.WriteLine();
            Console.WriteLine("Trong giao diện: /models đổi model, /new phiên mới, /sessions phiên cũ, Tab đổi Build/Plan, /help.");
        }

        /// <summary>Everything after the executable name, quoting preserved, for pass-through.</summary>
        private static string RawArguments()
        {
            string line = Environment.CommandLine;
            int i = 0;
            if (line.Length > 0 && line[0] == '"')
            {
                i = line.IndexOf('"', 1);
                i = i < 0 ? line.Length : i + 1;
            }
            else
            {
                while (i < line.Length && !char.IsWhiteSpace(line[i]))
                {
                    i++;
                }
            }
            return line.Substring(i).Trim();
        }

        internal static string Mask(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length < 12)
            {
                return "***";
            }
            return key.Substring(0, 6) + "..." + key.Substring(key.Length - 4);
        }
    }

    internal static class Paths
    {
        internal static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        internal static readonly string InstallDir = Path.Combine(LocalAppData, "Programs", "ZenCLI");
        internal static readonly string InstalledExe = Path.Combine(InstallDir, "zenapi.exe");
        internal static readonly string EngineDir = Path.Combine(InstallDir, "engine");
        internal static readonly string EngineExe = Path.Combine(EngineDir, "opencode.exe");
        internal static readonly string EngineVersionFile = Path.Combine(EngineDir, "version.txt");
        internal static readonly string DataDir = Path.Combine(LocalAppData, "ZenCLI");
        internal static readonly string CredentialFile = Path.Combine(DataDir, "credential.dat");
        internal static readonly string ModelsFile = Path.Combine(DataDir, "models.txt");
        internal static readonly string StateFile = Path.Combine(DataDir, "state.txt");
        internal static readonly string ConfigHome = Path.Combine(DataDir, "config");
        internal static readonly string OpenCodeConfigDir = Path.Combine(ConfigHome, "opencode");
        internal static readonly string OpenCodeConfig = Path.Combine(OpenCodeConfigDir, "opencode.json");
        internal static readonly string DataHome = Path.Combine(DataDir, "data");
        internal static readonly string CacheHome = Path.Combine(DataDir, "cache");
        internal static readonly string StateHome = Path.Combine(DataDir, "state");
    }

    internal sealed class Account
    {
        internal string Key { get; set; }
    }

    internal static class Store
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ZEN CLI credential v1");

        internal static Account Load()
        {
            try
            {
                if (!File.Exists(Paths.CredentialFile))
                {
                    return null;
                }
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(Paths.CredentialFile), Entropy, DataProtectionScope.CurrentUser);
                string key = Encoding.UTF8.GetString(plain).Trim();
                return key.Length == 0 ? null : new Account { Key = key };
            }
            catch
            {
                return null;
            }
        }

        internal static void Save(string key)
        {
            Directory.CreateDirectory(Paths.DataDir);
            byte[] data = ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), Entropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(Paths.CredentialFile, data);
        }

        internal static void Clear()
        {
            TryDelete(Paths.CredentialFile);
            TryDelete(Paths.ModelsFile);
        }

        internal static void SaveModels(List<string> models)
        {
            Directory.CreateDirectory(Paths.DataDir);
            File.WriteAllLines(Paths.ModelsFile, models.ToArray());
        }

        internal static List<string> LoadModels()
        {
            return File.Exists(Paths.ModelsFile)
                ? File.ReadAllLines(Paths.ModelsFile).Where(delegate(string l) { return l.Trim().Length > 0; }).ToList()
                : new List<string>();
        }

        /// <summary>The model the customer last picked in /models (OpenCode remembers it in its state file).</summary>
        internal static string LoadPreferredModel()
        {
            try
            {
                string file = Path.Combine(Paths.StateHome, "opencode", "model.json");
                if (!File.Exists(file))
                {
                    return null;
                }
                Match m = Regex.Match(File.ReadAllText(file), "\"providerID\"\\s*:\\s*\"zen\"\\s*,\\s*\"modelID\"\\s*:\\s*\"([^\"]+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch
            {
                return null;
            }
        }

        internal static string ReadState(string name)
        {
            try
            {
                foreach (string line in File.ReadAllLines(Paths.StateFile))
                {
                    if (line.StartsWith(name + "=", StringComparison.Ordinal))
                    {
                        return line.Substring(name.Length + 1);
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        internal static void WriteState(string name, string value)
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                List<string> lines = File.Exists(Paths.StateFile)
                    ? File.ReadAllLines(Paths.StateFile).Where(delegate(string l) { return !l.StartsWith(name + "=", StringComparison.Ordinal); }).ToList()
                    : new List<string>();
                lines.Add(name + "=" + value);
                File.WriteAllLines(Paths.StateFile, lines.ToArray());
            }
            catch
            {
            }
        }

        internal static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class GatewayAuthException : Exception
    {
        internal GatewayAuthException(string message) : base(message)
        {
        }
    }

    internal sealed class ClaimResult
    {
        internal string Key { get; set; }
        internal bool Recovered { get; set; }
        internal string Summary { get; set; }
    }

    internal sealed class KeyStatus
    {
        internal bool Active { get; set; }
        internal string Status { get; set; }
        internal string Summary { get; set; }
    }

    internal static class Gateway
    {
        private static readonly Regex CodePattern = new Regex(@"^\s*ZEN-[A-Z0-9]{3}-[A-Z0-9]{3}-[A-Z0-9]{3}\s*$", RegexOptions.IgnoreCase);

        internal static bool IsZenCode(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && CodePattern.IsMatch(value);
        }

        internal static List<string> ListModels(string key)
        {
            // The gateway sits behind Cloudflare; a single 5xx is common, so retry a couple of times.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return ListModelsOnce(key);
                }
                catch (GatewayAuthException)
                {
                    throw;
                }
                catch (Exception)
                {
                    if (attempt >= 3)
                    {
                        throw;
                    }
                    System.Threading.Thread.Sleep(1500 * attempt);
                }
            }
        }

        private static List<string> ListModelsOnce(string key)
        {
            using (HttpClient client = Client(TimeSpan.FromSeconds(20)))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using (HttpResponseMessage response = client.GetAsync(Program.BaseUrl + "/models").GetAwaiter().GetResult())
                {
                    string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    if ((int)response.StatusCode == 401 || (int)response.StatusCode == 403)
                    {
                        throw new GatewayAuthException(ErrorMessage(body, response.StatusCode));
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException(ErrorMessage(body, response.StatusCode));
                    }
                    Dictionary<string, object> root = Json.Parse(body);
                    List<string> models = new List<string>();
                    object data;
                    if (root.TryGetValue("data", out data) && data is System.Collections.IEnumerable)
                    {
                        foreach (object item in (System.Collections.IEnumerable)data)
                        {
                            Dictionary<string, object> model = item as Dictionary<string, object>;
                            object id;
                            if (model != null && model.TryGetValue("id", out id) && id != null)
                            {
                                string name = Convert.ToString(id, CultureInfo.InvariantCulture);
                                if (!models.Contains(name))
                                {
                                    models.Add(name);
                                }
                            }
                        }
                    }
                    return models;
                }
            }
        }

        internal static ClaimResult Claim(string code)
        {
            code = code.Trim().ToUpperInvariant();
            Dictionary<string, object> first = PostPublic("/api/public/claim-key-code", "code", code);
            bool recovered = false;
            if (!Success(first))
            {
                string message = Str(first, "message");
                if (message.IndexOf("already used", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    throw new InvalidOperationException(message.Length > 0 ? message : "Không đổi được mã.");
                }
                first = PostPublic("/api/public/recover-key-code", "code", code);
                if (!Success(first))
                {
                    throw new InvalidOperationException(Str(first, "message"));
                }
                recovered = true;
            }
            Dictionary<string, object> data = first["data"] as Dictionary<string, object> ?? new Dictionary<string, object>();
            string key = Str(data, "key");
            if (key.Length == 0)
            {
                throw new InvalidOperationException("Gateway không trả key cho mã này.");
            }
            return new ClaimResult
            {
                Key = key,
                Recovered = recovered,
                Summary = Package(Str(data, "product"), Long(data, "quota"), Bool(data, "unlimited_quota")) + Expiry(Long(data, "expired_time"), ", hết hạn ")
            };
        }

        internal static KeyStatus Check(string key)
        {
            Dictionary<string, object> root = PostPublic("/api/public/check-key", "key", key);
            if (!Success(root))
            {
                throw new InvalidOperationException(Str(root, "message"));
            }
            Dictionary<string, object> data = root["data"] as Dictionary<string, object> ?? new Dictionary<string, object>();
            bool unlimited = Bool(data, "unlimited_quota");
            string summary = Package(Str(data, "product"), Long(data, "total_quota"), unlimited);
            if (!unlimited)
            {
                summary += " | còn " + Quota(Long(data, "remain_quota"));
            }
            summary += Expiry(Long(data, "expired_time"), " | đến ");
            return new KeyStatus { Active = Bool(data, "active"), Status = Str(data, "status"), Summary = summary };
        }

        private static Dictionary<string, object> PostPublic(string path, string field, string value)
        {
            using (HttpClient client = Client(TimeSpan.FromSeconds(30)))
            {
                string payload = new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { field, value } });
                using (StringContent content = new StringContent(payload, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage response = client.PostAsync(Program.Site + path, content).GetAwaiter().GetResult())
                {
                    string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    try
                    {
                        return Json.Parse(body);
                    }
                    catch
                    {
                        throw new InvalidOperationException("Gateway trả HTTP " + (int)response.StatusCode);
                    }
                }
            }
        }

        private static HttpClient Client(TimeSpan timeout)
        {
            HttpClient client = new HttpClient();
            client.Timeout = timeout;
            client.DefaultRequestHeaders.Add("User-Agent", "zenapi/" + Program.Version);
            return client;
        }

        private static string ErrorMessage(string body, HttpStatusCode status)
        {
            try
            {
                Dictionary<string, object> root = Json.Parse(body);
                Dictionary<string, object> error = root.ContainsKey("error") ? root["error"] as Dictionary<string, object> : null;
                string message = error != null ? Str(error, "message") : Str(root, "message");
                if (message.Length > 0)
                {
                    return message;
                }
            }
            catch
            {
            }
            return "HTTP " + (int)status;
        }

        private static bool Success(Dictionary<string, object> root)
        {
            return Bool(root, "success");
        }

        internal static string Str(Dictionary<string, object> values, string name)
        {
            object value;
            return values != null && values.TryGetValue(name, out value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : string.Empty;
        }

        private static bool Bool(Dictionary<string, object> values, string name)
        {
            object value;
            if (values == null || !values.TryGetValue(name, out value) || value == null)
            {
                return false;
            }
            if (value is bool)
            {
                return (bool)value;
            }
            bool parsed;
            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out parsed) && parsed;
        }

        private static long Long(Dictionary<string, object> values, string name)
        {
            double parsed;
            return double.TryParse(Str(values, name), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed) ? (long)parsed : 0;
        }

        private static string Package(string product, long quota, bool unlimited)
        {
            return (product.Length == 0 ? "KEY" : product.ToUpperInvariant()) + " " + (unlimited ? "UNLIMITED" : Quota(quota));
        }

        internal static string Quota(long quota)
        {
            if (quota >= 1000000000L)
            {
                return (quota / 1000000000d).ToString("0.#", CultureInfo.InvariantCulture) + "B";
            }
            if (quota >= 1000000L)
            {
                return (quota / 1000000d).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            }
            if (quota >= 1000L)
            {
                return (quota / 1000d).ToString("0.#", CultureInfo.InvariantCulture) + "K";
            }
            return quota.ToString(CultureInfo.InvariantCulture);
        }

        private static string Expiry(long unix, string prefix)
        {
            if (unix <= 0)
            {
                return string.Empty;
            }
            DateTime local = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToLocalTime();
            return prefix + local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
        }
    }

    internal sealed class ModelInfo
    {
        internal string Name { get; set; }
        internal long Context { get; set; }
        internal long Output { get; set; }
        internal string Npm { get; set; }
        internal bool Reasoning { get; set; }
        internal bool Attachments { get; set; }
    }

    internal static class ModelCatalog
    {
        private static readonly string[] Preference =
        {
            "gpt-6.1-sol", "gpt-6-sol", "gpt-6-astra", "gpt-5.6-sol", "gpt-6-luna", "gpt-5.6-terra", "gpt-5.6-luna",
            "gemini-4-argon", "gemini-3.8-flash", "gemini-3-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite",
            "claude-opus-5", "claude-sonnet-5", "claude-opus-4-6", "claude-sonnet-4-6", "claude-haiku-4-5"
        };

        private static readonly string[] SmallPreference =
        {
            "gpt-5.6-luna", "gpt-6-luna", "gemini-3-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite", "claude-haiku-4-5"
        };

        /// <summary>Image-only models cannot drive an agent; keep them out of the picker.</summary>
        internal static bool IsChatModel(string model)
        {
            string m = model.ToLowerInvariant();
            return !(m.Contains("-image") || m.Contains("dall-e") || m.Contains("embedding") || m.Contains("tts") || m.Contains("whisper") || m.StartsWith("tab_"));
        }

        internal static List<string> Order(IEnumerable<string> models)
        {
            List<string> list = models.Where(IsChatModel).ToList();
            List<string> ordered = Preference.Where(delegate(string p) { return list.Contains(p); }).ToList();
            ordered.AddRange(list.Where(delegate(string m) { return !ordered.Contains(m); }).OrderBy(delegate(string m) { return m; }, StringComparer.OrdinalIgnoreCase));
            return ordered;
        }

        internal static string PickDefault(List<string> ordered, string preferred)
        {
            if (!string.IsNullOrEmpty(preferred) && ordered.Contains(preferred))
            {
                return preferred;
            }
            return ordered.FirstOrDefault();
        }

        internal static string PickSmall(List<string> ordered, string main)
        {
            string small = SmallPreference.FirstOrDefault(delegate(string s) { return ordered.Contains(s); });
            return small ?? main;
        }

        internal static ModelInfo Describe(string model)
        {
            string m = model.ToLowerInvariant();
            if (m.StartsWith("gpt-"))
            {
                // GPT goes through the Responses API, like Codex.
                return new ModelInfo { Name = Pretty(model), Context = 272000, Output = 128000, Npm = "@ai-sdk/openai", Reasoning = true, Attachments = true };
            }
            if (m.StartsWith("gemini-"))
            {
                return new ModelInfo { Name = Pretty(model), Context = 1048576, Output = 65536, Npm = null, Reasoning = true, Attachments = true };
            }
            if (m.StartsWith("claude-"))
            {
                return new ModelInfo { Name = Pretty(model), Context = 200000, Output = 64000, Npm = null, Reasoning = true, Attachments = true };
            }
            if (m.StartsWith("deepseek"))
            {
                return new ModelInfo { Name = Pretty(model), Context = 128000, Output = 32000, Npm = null, Reasoning = m.Contains("reason") || m.Contains("v4"), Attachments = false };
            }
            if (m.StartsWith("glm") || m.StartsWith("grok") || m.StartsWith("kimi") || m.StartsWith("qwen"))
            {
                return new ModelInfo { Name = Pretty(model), Context = 128000, Output = 32000, Npm = null, Reasoning = true, Attachments = false };
            }
            return new ModelInfo { Name = Pretty(model), Context = 128000, Output = 16000, Npm = null, Reasoning = false, Attachments = false };
        }

        internal static string Pretty(string slug)
        {
            List<string> parts = new List<string>();
            foreach (string part in slug.Split('-'))
            {
                if (part.Length == 0)
                {
                    continue;
                }
                string p = part.ToLowerInvariant();
                if (p == "gpt" || p == "glm")
                {
                    parts.Add(part.ToUpperInvariant() + "-");
                }
                else if (char.IsDigit(part[0]))
                {
                    parts.Add(part + " ");
                }
                else
                {
                    parts.Add(char.ToUpperInvariant(part[0]) + part.Substring(1) + " ");
                }
            }
            return string.Concat(parts.ToArray()).Replace("- ", "-").Trim();
        }

        internal static string FormatTokens(long tokens)
        {
            return tokens >= 1000000 ? (tokens / 1048576d).ToString("0.#", CultureInfo.InvariantCulture) + "M" : (tokens / 1000).ToString(CultureInfo.InvariantCulture) + "K";
        }
    }

    internal static class ConfigWriter
    {
        internal static void Write(List<string> available, string preferred)
        {
            List<string> ordered = ModelCatalog.Order(available);
            if (ordered.Count == 0)
            {
                throw new InvalidOperationException("Gói này không có model chat nào dùng được trong ZEN CLI.");
            }
            string main = ModelCatalog.PickDefault(ordered, preferred);
            string small = ModelCatalog.PickSmall(ordered, main);

            Dictionary<string, object> models = new Dictionary<string, object>();
            foreach (string model in ordered)
            {
                ModelInfo info = ModelCatalog.Describe(model);
                Dictionary<string, object> entry = new Dictionary<string, object>();
                entry["name"] = info.Name;
                entry["limit"] = new Dictionary<string, object> { { "context", info.Context }, { "output", info.Output } };
                entry["tool_call"] = true;
                entry["reasoning"] = info.Reasoning;
                entry["attachment"] = info.Attachments;
                if (info.Npm != null)
                {
                    entry["provider"] = new Dictionary<string, object> { { "npm", info.Npm } };
                }
                models[model] = entry;
            }

            Dictionary<string, object> provider = new Dictionary<string, object>();
            provider["npm"] = "@ai-sdk/openai-compatible";
            provider["name"] = "ZenAPI";
            provider["options"] = new Dictionary<string, object>
            {
                { "baseURL", Program.BaseUrl },
                { "apiKey", "{env:ZEN_API_KEY}" },
                { "timeout", 600000 },
                // Fail a stalled stream (no chunk for 3 minutes) instead of hanging up to 10 minutes,
                // so the agent can retry. Thinking pauses on the gateway stay well under this.
                { "chunkTimeout", 180000 }
            };
            provider["models"] = models;

            Dictionary<string, object> config = new Dictionary<string, object>();
            config["$schema"] = "https://opencode.ai/config.json";
            config["autoupdate"] = false;
            config["share"] = "disabled";
            config["enabled_providers"] = new[] { "zen" };
            config["model"] = "zen/" + main;
            config["small_model"] = "zen/" + small;
            config["provider"] = new Dictionary<string, object> { { "zen", provider } };

            Directory.CreateDirectory(Paths.OpenCodeConfigDir);
            File.WriteAllText(Paths.OpenCodeConfig, Json.Pretty(config) + Environment.NewLine, new UTF8Encoding(false));
            Resources.WriteBundled();
        }
    }

    /// <summary>Global instructions and skills shipped inside zenapi.exe, written next to the config.</summary>
    internal static class Resources
    {
        internal static void WriteBundled()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            foreach (string name in assembly.GetManifestResourceNames())
            {
                // Resource names are "zen/<relative/path>" (see build.ps1).
                if (!name.StartsWith("zen/", StringComparison.Ordinal))
                {
                    continue;
                }
                string relative = name.Substring(4).Replace('/', Path.DirectorySeparatorChar);
                string target = Path.Combine(Paths.OpenCodeConfigDir, relative);
                using (Stream stream = assembly.GetManifestResourceStream(name))
                using (MemoryStream copy = new MemoryStream())
                {
                    stream.CopyTo(copy);
                    byte[] bytes = copy.ToArray();
                    if (File.Exists(target) && File.ReadAllBytes(target).SequenceEqual(bytes))
                    {
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.WriteAllBytes(target, bytes);
                }
            }
        }
    }

    internal static class Engine
    {
        internal static string InstalledVersion()
        {
            try
            {
                return File.Exists(Paths.EngineVersionFile) ? File.ReadAllText(Paths.EngineVersionFile).Trim() : "chưa cài";
            }
            catch
            {
                return "?";
            }
        }

        internal static void Ensure()
        {
            if (File.Exists(Paths.EngineExe) && InstalledVersion() == Program.EngineVersion)
            {
                return;
            }
            Download(Program.EngineVersion);
        }

        internal static void Download(string version)
        {
            string asset = IsArm64() ? "opencode-windows-arm64.zip" : (SupportsAvx2() ? "opencode-windows-x64.zip" : "opencode-windows-x64-baseline.zip");
            string url = "https://github.com/anomalyco/opencode/releases/download/v" + version + "/" + asset;
            string archive = Path.Combine(Path.GetTempPath(), "zencli-" + version + "-" + asset);
            Ui.Info("Đang tải engine ZEN CLI (" + asset + ", khoảng 60 MB, chỉ lần đầu)...");
            Http.DownloadFile(url, archive);

            Directory.CreateDirectory(Paths.EngineDir);
            string pending = Paths.EngineExe + ".new";
            using (ZipArchive zip = ZipFile.OpenRead(archive))
            {
                ZipArchiveEntry entry = zip.Entries.FirstOrDefault(delegate(ZipArchiveEntry e) { return e.Name.Equals("opencode.exe", StringComparison.OrdinalIgnoreCase); });
                if (entry == null)
                {
                    throw new InvalidOperationException("File tải về không có opencode.exe.");
                }
                entry.ExtractToFile(pending, true);
            }
            Store.TryDelete(archive);
            try
            {
                File.Copy(pending, Paths.EngineExe, true);
            }
            catch (IOException)
            {
                throw new InvalidOperationException("Engine đang chạy ở cửa sổ khác. Đóng hết ZEN CLI rồi thử lại.");
            }
            finally
            {
                Store.TryDelete(pending);
            }
            File.WriteAllText(Paths.EngineVersionFile, version);
            Ui.Ok("Engine sẵn sàng (OpenCode " + version + ").");
        }

        internal static int Run(string key, string arguments)
        {
            ProcessStartInfo start = new ProcessStartInfo(Paths.EngineExe, arguments);
            start.UseShellExecute = false;
            start.WorkingDirectory = Environment.CurrentDirectory;
            start.EnvironmentVariables["ZEN_API_KEY"] = key;
            start.EnvironmentVariables["XDG_CONFIG_HOME"] = Paths.ConfigHome;
            start.EnvironmentVariables["XDG_DATA_HOME"] = Paths.DataHome;
            start.EnvironmentVariables["XDG_CACHE_HOME"] = Paths.CacheHome;
            start.EnvironmentVariables["XDG_STATE_HOME"] = Paths.StateHome;
            start.EnvironmentVariables["OPENCODE_DISABLE_AUTOUPDATE"] = "true";
            // Never let a customer's own opencode/env config leak another provider or key in.
            start.EnvironmentVariables.Remove("OPENCODE_CONFIG");
            start.EnvironmentVariables.Remove("OPENCODE_CONFIG_DIR");
            start.EnvironmentVariables.Remove("OPENCODE_CONFIG_CONTENT");

            ConsoleCancelEventHandler ignore = delegate(object sender, ConsoleCancelEventArgs e) { e.Cancel = true; };
            Console.CancelKeyPress += ignore;
            try
            {
                using (Process process = Process.Start(start))
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }
            finally
            {
                Console.CancelKeyPress -= ignore;
            }
        }

        private static bool IsArm64()
        {
            string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? string.Empty;
            return arch.IndexOf("ARM64", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        [DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(uint feature);

        private static bool SupportsAvx2()
        {
            try
            {
                // PF_AVX2_INSTRUCTIONS_AVAILABLE = 40 (Windows 10 2004+). Unknown -> assume modern CPU.
                return IsProcessorFeaturePresent(40) || Environment.OSVersion.Version.Build < 19041;
            }
            catch
            {
                return true;
            }
        }
    }

    internal static class Installer
    {
        internal static bool IsRunningInstalled()
        {
            return string.Equals(Path.GetFullPath(CurrentExe()), Path.GetFullPath(Paths.InstalledExe), StringComparison.OrdinalIgnoreCase);
        }

        internal static string CurrentExe()
        {
            return Process.GetCurrentProcess().MainModule.FileName;
        }

        internal static void Install(bool verbose)
        {
            Directory.CreateDirectory(Paths.InstallDir);
            string source = CurrentExe();
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(Paths.InstalledExe), StringComparison.OrdinalIgnoreCase))
            {
                ReplaceFile(source, Paths.InstalledExe);
            }
            bool pathAdded = AddUserPath(Paths.InstallDir);
            Engine.Ensure();
            Ui.Ok("Đã cài ZEN CLI vào " + Paths.InstallDir + ".");
            if (pathAdded || verbose)
            {
                Ui.Info("Mở cửa sổ terminal MỚI rồi gõ `zenapi` ở thư mục dự án bất kỳ.");
            }
        }

        internal static int Uninstall()
        {
            RemoveUserPath(Paths.InstallDir);
            Store.Clear();
            try
            {
                if (Directory.Exists(Paths.DataDir))
                {
                    Directory.Delete(Paths.DataDir, true);
                }
                if (Directory.Exists(Paths.EngineDir))
                {
                    Directory.Delete(Paths.EngineDir, true);
                }
            }
            catch (Exception ex)
            {
                Ui.Warn("Không xoá hết được: " + ex.Message);
            }
            // The running exe cannot delete itself; schedule it.
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 >nul & del /f /q \"" + Paths.InstalledExe + "\" & rmdir \"" + Paths.InstallDir + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
            }
            catch
            {
            }
            Ui.Ok("Đã gỡ ZEN CLI.");
            return 0;
        }

        /// <summary>Copies over a possibly running exe by moving the old one aside first.</summary>
        internal static void ReplaceFile(string source, string target)
        {
            string old = target + ".old";
            Store.TryDelete(old);
            if (File.Exists(target))
            {
                try
                {
                    File.Delete(target);
                }
                catch (Exception)
                {
                    File.Move(target, old);
                }
            }
            File.Copy(source, target, true);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);

        internal static bool AddUserPath(string directory)
        {
            using (RegistryKey env = Registry.CurrentUser.OpenSubKey("Environment", true))
            {
                if (env == null)
                {
                    return false;
                }
                string current = Convert.ToString(env.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames));
                if (current.Split(';').Any(delegate(string p) { return string.Equals(p.Trim().TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }))
                {
                    return false;
                }
                env.SetValue("Path", string.IsNullOrWhiteSpace(current) ? directory : current.TrimEnd(';') + ";" + directory, RegistryValueKind.ExpandString);
            }
            Broadcast();
            return true;
        }

        private static void RemoveUserPath(string directory)
        {
            using (RegistryKey env = Registry.CurrentUser.OpenSubKey("Environment", true))
            {
                if (env == null)
                {
                    return;
                }
                string current = Convert.ToString(env.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames));
                string updated = string.Join(";", current.Split(';').Where(delegate(string p) { return p.Trim().Length > 0 && !string.Equals(p.Trim().TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }).ToArray());
                env.SetValue("Path", updated, RegistryValueKind.ExpandString);
            }
            Broadcast();
        }

        private static void Broadcast()
        {
            try
            {
                UIntPtr ignored;
                SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, UIntPtr.Zero, "Environment", 0x0002, 3000, out ignored);
            }
            catch
            {
            }
        }
    }

    internal static class Updater
    {
        internal static void NotifyIfNewer()
        {
            try
            {
                string today = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                if (Store.ReadState("last_update_check") == today)
                {
                    return;
                }
                Store.WriteState("last_update_check", today);
                string latest = LatestTag(TimeSpan.FromSeconds(4));
                if (latest != null && IsNewer(latest, Program.Version))
                {
                    Ui.Warn("Có bản ZEN CLI mới " + latest + ". Gõ `zenapi update` để cập nhật.");
                }
            }
            catch
            {
            }
        }

        internal static bool Update()
        {
            string latest = LatestTag(TimeSpan.FromSeconds(20));
            if (latest == null)
            {
                Ui.Error("Không kiểm tra được bản mới.");
                return false;
            }
            if (!IsNewer(latest, Program.Version))
            {
                Ui.Ok("ZEN CLI " + Program.Version + " đã là bản mới nhất.");
                Engine.Ensure();
                return true;
            }
            string temp = Path.Combine(Path.GetTempPath(), "zenapi-" + latest + ".exe");
            Ui.Info("Đang tải ZEN CLI " + latest + "...");
            Http.DownloadFile("https://github.com/" + Program.ReleaseRepo + "/releases/download/" + latest + "/zenapi.exe", temp);
            Installer.ReplaceFile(temp, Paths.InstalledExe);
            Store.TryDelete(temp);
            // Let the new build fetch the engine version it pins.
            Process.Start(new ProcessStartInfo(Paths.InstalledExe, "version") { UseShellExecute = false }).WaitForExit();
            Ui.Ok("Đã cập nhật lên " + latest + ".");
            return true;
        }

        private static string LatestTag(TimeSpan timeout)
        {
            try
            {
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = timeout;
                    client.DefaultRequestHeaders.Add("User-Agent", "zenapi/" + Program.Version);
                    string body = client.GetStringAsync("https://api.github.com/repos/" + Program.ReleaseRepo + "/releases/latest").GetAwaiter().GetResult();
                    string tag = Gateway.Str(Json.Parse(body), "tag_name");
                    return tag.Length == 0 ? null : tag;
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool IsNewer(string tag, string current)
        {
            Version a;
            Version b;
            return System.Version.TryParse(tag.TrimStart('v', 'V'), out a) && System.Version.TryParse(current, out b) && a > b;
        }
    }

    internal static class Http
    {
        internal static void DownloadFile(string url, string target)
        {
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromMinutes(30);
                client.DefaultRequestHeaders.Add("User-Agent", "zenapi/" + Program.Version);
                using (HttpResponseMessage response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException("Tải thất bại (HTTP " + (int)response.StatusCode + "): " + url);
                    }
                    long total = response.Content.Headers.ContentLength ?? -1;
                    using (Stream input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buffer = new byte[1 << 20];
                        long done = 0;
                        int lastPercent = -1;
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                            done += read;
                            if (total > 0)
                            {
                                int percent = (int)(done * 100 / total);
                                if (percent != lastPercent && percent % 5 == 0)
                                {
                                    lastPercent = percent;
                                    Console.Write("\r  " + percent + "% (" + done / 1048576 + "/" + total / 1048576 + " MB)   ");
                                }
                            }
                        }
                        if (total > 0)
                        {
                            Console.WriteLine();
                        }
                    }
                }
            }
        }
    }

    internal static class Json
    {
        internal static Dictionary<string, object> Parse(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            return serializer.Deserialize<Dictionary<string, object>>(json) ?? new Dictionary<string, object>();
        }

        internal static string Pretty(object value)
        {
            StringBuilder builder = new StringBuilder();
            Write(builder, value, 0);
            return builder.ToString();
        }

        private static void Write(StringBuilder b, object value, int indent)
        {
            string pad = new string(' ', indent * 2);
            string padIn = new string(' ', (indent + 1) * 2);
            if (value == null)
            {
                b.Append("null");
            }
            else if (value is string)
            {
                b.Append(new JavaScriptSerializer().Serialize(value));
            }
            else if (value is bool)
            {
                b.Append((bool)value ? "true" : "false");
            }
            else if (value is int || value is long || value is double)
            {
                b.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
            else if (value is IDictionary<string, object>)
            {
                IDictionary<string, object> dict = (IDictionary<string, object>)value;
                if (dict.Count == 0)
                {
                    b.Append("{}");
                    return;
                }
                b.Append("{\n");
                int i = 0;
                foreach (KeyValuePair<string, object> pair in dict)
                {
                    b.Append(padIn).Append(new JavaScriptSerializer().Serialize(pair.Key)).Append(": ");
                    Write(b, pair.Value, indent + 1);
                    b.Append(++i < dict.Count ? ",\n" : "\n");
                }
                b.Append(pad).Append("}");
            }
            else if (value is System.Collections.IEnumerable)
            {
                List<object> items = ((System.Collections.IEnumerable)value).Cast<object>().ToList();
                b.Append("[");
                for (int i = 0; i < items.Count; i++)
                {
                    Write(b, items[i], indent + 1);
                    if (i < items.Count - 1)
                    {
                        b.Append(", ");
                    }
                }
                b.Append("]");
            }
            else
            {
                b.Append(new JavaScriptSerializer().Serialize(value));
            }
        }
    }

    internal static class Ui
    {
        internal static void Banner()
        {
            Write(ConsoleColor.Red, "\n  ZEN CLI " + Program.Version);
            Write(ConsoleColor.DarkGray, "  AI coding agent, chạy bằng key zendigikey.shop\n");
        }

        internal static void Info(string message)
        {
            Write(ConsoleColor.Gray, "  " + message);
        }

        internal static void Ok(string message)
        {
            Write(ConsoleColor.Green, "  ✓ " + message);
        }

        internal static void Warn(string message)
        {
            Write(ConsoleColor.Yellow, "  ! " + message);
        }

        internal static void Error(string message)
        {
            Write(ConsoleColor.Red, "  ✗ " + message);
        }

        internal static void Pause()
        {
            Console.WriteLine();
            Console.Write("Nhấn Enter để đóng...");
            Console.ReadLine();
        }

        private static void Write(ConsoleColor color, string message)
        {
            ConsoleColor old = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine(message);
            Console.ForegroundColor = old;
        }
    }
}
