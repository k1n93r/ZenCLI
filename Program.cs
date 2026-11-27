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
using System.Threading;
using System.Web.Script.Serialization;

[assembly: AssemblyTitle("ZEN CLI")]
[assembly: AssemblyDescription("AI coding agent in your terminal, powered by ZendiKey")]
[assembly: AssemblyCompany("ZendiKey")]
[assembly: AssemblyProduct("ZEN CLI")]
[assembly: AssemblyCopyright("Copyright 2026 ZendiKey")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]
[assembly: AssemblyInformationalVersion("2.0.0")]

namespace ZenCli
{
    /// <summary>
    /// `zenapi` = ZEN CLI terminal coding agent powered by ZendiKey Gateway.
    /// Signs the user in with a ZEN code, API key, or synced ZendiKey Setup credential,
    /// writes an isolated engine configuration, and hands the terminal to ZEN Engine.
    /// </summary>
    internal static class Program
    {
        internal const string Version = "2.0.0";
        internal const string EngineVersion = "2.0.0";
        internal const string Site = "https://api.zendigikey.shop";
        internal const string FallbackSite = "https://zendigikey.shop";
        internal const string BaseUrl = Site + "/v1";
        internal const string ReleaseRepo = "k1n93r/ZenCLI";

        private static int Main(string[] args)
        {
            ConfigureTls();
            try
            {
                Console.OutputEncoding = new UTF8Encoding(false);
                Console.InputEncoding = new UTF8Encoding(false);
                Console.Title = "ZEN CLI";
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
                    case "model":
                        return SelectModel(args.Length > 1 ? args[1] : null);
                    case "doctor":
                        return Doctor();
                    case "update":
                        return Updater.Update() ? 0 : 1;
                    case "install":
                        Installer.Install(true);
                        return 0;
                    case "uninstall":
                        return Installer.Uninstall();
                    case "--self-test":
                        return SelfTests.Run();
                    case "version":
                    case "--version":
                    case "-v":
                        Console.WriteLine("ZEN CLI " + Version + " (engine " + Engine.InstalledVersion() + ")");
                        return 0;
                    case "help":
                    case "--help":
                    case "-h":
                        Help();
                        return 0;
                }

                // Started by double-click outside the install folder: install cleanly first.
                if (!Installer.IsRunningInstalled())
                {
                    Installer.Install(false);
                }

                return Launch();
            }
            catch (Exception ex)
            {
                Ui.Error(Gateway.SanitizeMessage(ex.Message));
                if (!Installer.IsRunningInstalled() && Environment.UserInteractive)
                {
                    Ui.Pause();
                }
                return 1;
            }
        }

        private static void ConfigureTls()
        {
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
        }

        private static int Launch()
        {
            bool imported;
            Account account = Store.LoadOrImport(out imported);
            if (imported)
            {
                Ui.Ok("Đã tự động đồng bộ key từ ZendiKey Setup.");
            }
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
                Ui.Error("Key không còn dùng được: " + Gateway.SanitizeMessage(ex.Message));
                Ui.Info("Gõ `zenapi login` để nhập mã/key mới.");
                return 1;
            }
            catch (Exception ex)
            {
                models = Store.LoadModels();
                if (models.Count == 0)
                {
                    throw new InvalidOperationException("Không lấy được danh sách model từ ZendiKey Gateway (" + Gateway.SanitizeMessage(ex.Message) + ").");
                }
                Ui.Warn("Không kết nối được ZendiKey Gateway (" + Gateway.SanitizeMessage(ex.Message) + "), dùng danh sách model đã lưu.");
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
                Console.Write("Nhập mã ZEN (ZEN-XXX-XXX-XXX), API key (sk-...) hoặc link zendikey:// : ");
                input = Console.ReadLine();
            }

            string extracted = Gateway.ExtractKeyOrCode(input);
            if (extracted.Length == 0)
            {
                string trimmed = (input ?? string.Empty).Trim();
                if (trimmed.Length == 0)
                {
                    Ui.Error("Chưa nhập mã hoặc key.");
                }
                else
                {
                    Ui.Error("Không nhận ra định dạng. Mã có dạng ZEN-XXX-XXX-XXX, key có dạng sk-...");
                }
                return false;
            }

            string key = extracted;
            if (Gateway.IsZenCode(extracted))
            {
                string code = Gateway.NormalizeCode(extracted);
                Ui.Info("Đang đổi mã " + code + " lấy key...");
                ClaimResult claim = Gateway.Claim(code);
                key = claim.Key;
                Ui.Ok((claim.Recovered ? "Lấy lại key thành công: " : "Nhận key thành công: ") + claim.Summary);
            }

            List<string> models;
            try
            {
                models = Gateway.ListModels(key);
            }
            catch (Exception ex)
            {
                Ui.Error("Key không hợp lệ: " + Gateway.SanitizeMessage(ex.Message));
                return false;
            }

            Store.Save(key);
            Store.SaveModels(models);

            List<string> ordered = ModelCatalog.Order(models);
            string preferred = ModelCatalog.PickDefault(ordered, Store.LoadPreferredModel());
            Ui.Ok("Đăng nhập xong (" + ordered.Count + " model khả dụng).");
            if (!string.IsNullOrEmpty(preferred))
            {
                Ui.Info("Model mặc định: " + preferred);
            }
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
            bool imported;
            Account account = Store.LoadOrImport(out imported);
            if (account == null)
            {
                Ui.Warn("Chưa đăng nhập. Gõ `zenapi` hoặc `zenapi login`.");
                return 1;
            }

            KeyStatus status = Gateway.Check(account.Key);
            string preferred = Store.LoadPreferredModel();
            if (string.IsNullOrEmpty(preferred))
            {
                List<string> saved = ModelCatalog.Order(Store.LoadModels());
                preferred = saved.FirstOrDefault() ?? "(tự chọn khi chạy)";
            }

            Ui.Banner();
            if (imported)
            {
                Ui.Info("Nguồn key : Đồng bộ tự động từ ZendiKey Setup");
            }
            Ui.Info("Key       : " + Mask(account.Key));
            Ui.Info("Gói       : " + status.Summary);
            if (!status.UnlimitedQuota && status.TotalQuota > 0)
            {
                Ui.Info("Quota     : " + Ui.QuotaBar(status.RemainQuota, status.TotalQuota));
            }
            Ui.Info("Trạng thái: " + (status.Active ? "Đang hoạt động" : (string.IsNullOrEmpty(status.Status) ? "Không hoạt động" : status.Status)));
            Ui.Info("Model     : " + preferred);
            Ui.Info("ZEN Engine: " + Engine.InstalledVersion());
            Ui.Info("ZEN CLI   : " + Version);
            Console.WriteLine();
            return status.Active ? 0 : 1;
        }

        private static int ListModels()
        {
            bool imported;
            Account account = Store.LoadOrImport(out imported);
            if (account == null)
            {
                Ui.Warn("Chưa đăng nhập. Gõ `zenapi login`.");
                return 1;
            }

            List<string> models = FetchModelsWithCache(account.Key);
            List<string> ordered = ModelCatalog.Order(models);
            string current = ModelCatalog.PickDefault(ordered, Store.LoadPreferredModel());
            string small = ModelCatalog.PickSmall(ordered, current);

            Ui.Banner();
            string[] groups = { "GPT / Codex", "Claude", "Gemini", "Khác" };
            foreach (string group in groups)
            {
                List<string> items = ordered.Where(delegate(string m) { return ModelCatalog.GroupOf(m) == group; }).ToList();
                if (items.Count == 0)
                {
                    continue;
                }
                Ui.Section(group + " (" + items.Count + ")");
                foreach (string model in items)
                {
                    ModelInfo info = ModelCatalog.Describe(model);
                    string marker = string.Equals(model, current, StringComparison.OrdinalIgnoreCase)
                        ? "★ "
                        : (string.Equals(model, small, StringComparison.OrdinalIgnoreCase) ? "· " : "  ");
                    string tag = string.Equals(model, current, StringComparison.OrdinalIgnoreCase)
                        ? " [mặc định]"
                        : (string.Equals(model, small, StringComparison.OrdinalIgnoreCase) ? " [nhanh]" : string.Empty);
                    Console.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "  {0}{1,-24} {2,-22} context {3}{4}",
                        marker,
                        model,
                        info.Name,
                        ModelCatalog.FormatTokens(info.Context),
                        tag));
                }
            }

            Console.WriteLine();
            Ui.Info("Đổi model nhanh: `zenapi model <tên>` hoặc `/models` trong ZEN CLI.");
            return 0;
        }

        private static int SelectModel(string requested)
        {
            bool imported;
            Account account = Store.LoadOrImport(out imported);
            if (account == null)
            {
                Ui.Warn("Chưa đăng nhập. Gõ `zenapi login`.");
                return 1;
            }

            List<string> models = FetchModelsWithCache(account.Key);
            List<string> ordered = ModelCatalog.Order(models);
            if (ordered.Count == 0)
            {
                Ui.Error("Gói hiện tại không có model nào khả dụng.");
                return 1;
            }

            string current = ModelCatalog.PickDefault(ordered, Store.LoadPreferredModel());
            string picked = null;

            if (!string.IsNullOrWhiteSpace(requested))
            {
                string query = requested.Trim();
                if (query.StartsWith("zen/", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Substring(4);
                }
                picked = ordered.FirstOrDefault(delegate(string m) { return string.Equals(m, query, StringComparison.OrdinalIgnoreCase); });
                if (picked == null)
                {
                    List<string> partial = ordered.Where(delegate(string m) { return m.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0; }).ToList();
                    if (partial.Count == 1)
                    {
                        picked = partial[0];
                    }
                }
                if (picked == null)
                {
                    Ui.Error("Không tìm thấy model \"" + query + "\". Chạy `zenapi models` để xem danh sách.");
                    return 1;
                }
            }
            else
            {
                Ui.Banner();
                Ui.Info("Chọn model mặc định cho ZEN CLI (đang dùng: " + current + "):");
                Console.WriteLine();
                for (int i = 0; i < ordered.Count; i++)
                {
                    string m = ordered[i];
                    string mark = string.Equals(m, current, StringComparison.OrdinalIgnoreCase) ? " *" : "";
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,2}. {1,-26} ({2}){3}", i + 1, m, ModelCatalog.Describe(m).Name, mark));
                }
                Console.WriteLine();
                Console.Write("Nhập số thứ tự hoặc tên model (Enter để giữ nguyên): ");
                string answer = (Console.ReadLine() ?? string.Empty).Trim();
                if (answer.Length == 0)
                {
                    Ui.Info("Giữ nguyên model: " + current);
                    return 0;
                }
                int idx;
                if (int.TryParse(answer, out idx) && idx >= 1 && idx <= ordered.Count)
                {
                    picked = ordered[idx - 1];
                }
                else
                {
                    picked = ordered.FirstOrDefault(delegate(string m) { return string.Equals(m, answer, StringComparison.OrdinalIgnoreCase); });
                }
                if (picked == null)
                {
                    Ui.Error("Lựa chọn không hợp lệ.");
                    return 1;
                }
            }

            Store.SavePreferredModel(picked);
            ConfigWriter.Write(models, picked);
            Ui.Ok("Đã đặt model mặc định: " + picked + " (" + ModelCatalog.Describe(picked).Name + ")");
            return 0;
        }

        private static int Doctor()
        {
            Ui.Banner();
            bool okAll = true;

            bool imported;
            Account account = Store.LoadOrImport(out imported);
            if (account == null)
            {
                Ui.Error("Key: chưa đăng nhập (chạy `zenapi login` hoặc thiết lập bằng ZendiKey Setup).");
                okAll = false;
            }
            else
            {
                Ui.Ok("Key: " + Mask(account.Key) + (imported ? " (đồng bộ từ ZendiKey Setup)" : string.Empty));
            }

            if (account != null)
            {
                try
                {
                    KeyStatus status = Gateway.Check(account.Key);
                    if (status.Active)
                    {
                        Ui.Ok("ZendiKey Gateway: kết nối tốt | " + status.Summary);
                    }
                    else
                    {
                        Ui.Warn("ZendiKey Gateway: key không hoạt động (" + status.Status + ")");
                        okAll = false;
                    }
                }
                catch (Exception ex)
                {
                    Ui.Error("ZendiKey Gateway: lỗi kiểm tra (" + Gateway.SanitizeMessage(ex.Message) + ")");
                    okAll = false;
                }

                try
                {
                    List<string> models = Gateway.ListModels(account.Key);
                    Store.SaveModels(models);
                    List<string> chatModels = ModelCatalog.Order(models);
                    Ui.Ok("Models: " + chatModels.Count + " model chat sẵn sàng (mặc định: " + ModelCatalog.PickDefault(chatModels, Store.LoadPreferredModel()) + ")");
                }
                catch (Exception ex)
                {
                    Ui.Error("Models: không tải được danh sách (" + Gateway.SanitizeMessage(ex.Message) + ")");
                    okAll = false;
                }
            }

            string engineVer = Engine.InstalledVersion();
            if (File.Exists(Paths.EngineExe) && engineVer == EngineVersion)
            {
                Ui.Ok("ZEN Engine: " + engineVer + " (sẵn sàng)");
            }
            else if (File.Exists(Paths.EngineExe))
            {
                Ui.Warn("ZEN Engine: đang ở bản " + engineVer + " (bản khuyến nghị " + EngineVersion + ", chạy `zenapi` để tự cập nhật)");
            }
            else
            {
                Ui.Warn("ZEN Engine: chưa tải (chạy `zenapi` sẽ tự tải lần đầu)");
            }

            if (Installer.IsInUserPath(Paths.InstallDir))
            {
                Ui.Ok("PATH hệ thống: đã cấu hình `zenapi`");
            }
            else
            {
                Ui.Warn("PATH hệ thống: chưa có `" + Paths.InstallDir + "` (chạy `zenapi install` để thêm)");
            }

            if (File.Exists(Paths.EngineConfig))
            {
                Ui.Ok("Cấu hình: " + Paths.EngineConfig);
            }
            else
            {
                Ui.Info("Cấu hình: sẽ được tạo tự động khi chạy `zenapi`.");
            }

            Console.WriteLine();
            return okAll ? 0 : 1;
        }

        private static List<string> FetchModelsWithCache(string key)
        {
            try
            {
                List<string> models = Gateway.ListModels(key);
                Store.SaveModels(models);
                return models;
            }
            catch (GatewayAuthException)
            {
                throw;
            }
            catch (Exception ex)
            {
                List<string> cached = Store.LoadModels();
                if (cached.Count == 0)
                {
                    throw new InvalidOperationException(Gateway.SanitizeMessage(ex.Message));
                }
                Ui.Warn("Không kết nối được ZendiKey Gateway (" + Gateway.SanitizeMessage(ex.Message) + "), dùng danh sách đã lưu.");
                return cached;
            }
        }

        private static void Help()
        {
            Console.WriteLine("ZEN CLI " + Version + " - AI coding agent trong terminal, powered by ZendiKey");
            Console.WriteLine();
            Console.WriteLine("  zenapi                 mở ZEN CLI trong thư mục hiện tại (tự đồng bộ key hoặc hỏi mã/key)");
            Console.WriteLine("  zenapi login [mã|key]  đăng nhập bằng mã ZEN-XXX-XXX-XXX, key sk-... hoặc link");
            Console.WriteLine("  zenapi status          xem gói, thanh quota, hạn dùng, model mặc định");
            Console.WriteLine("  zenapi models          xem danh sách model theo nhóm của gói");
            Console.WriteLine("  zenapi model [tên]     chọn / đổi model mặc định");
            Console.WriteLine("  zenapi doctor          kiểm tra nhanh key, gateway, engine, PATH");
            Console.WriteLine("  zenapi update          cập nhật ZEN CLI");
            Console.WriteLine("  zenapi logout          xoá key đã lưu trên ZEN CLI");
            Console.WriteLine("  zenapi uninstall       gỡ ZEN CLI");
            Console.WriteLine();
            Console.WriteLine("Chạy nhanh không cần TUI:");
            Console.WriteLine("  zenapi -c              tiếp tục phiên gần nhất");
            Console.WriteLine("  zenapi run \"...\"       chạy 1 yêu cầu trực tiếp trong terminal");
            Console.WriteLine("  zenapi -m zen/gpt-6.2-sol");
            Console.WriteLine();
            Console.WriteLine("Trong giao diện TUI: /models đổi model, /new phiên mới, /sessions phiên cũ, Tab đổi Build/Plan, /help.");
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
        internal static readonly string EngineExe = Path.Combine(EngineDir, "zen-engine.exe");
        internal static readonly string LegacyEngineExe = Path.Combine(EngineDir, "opencode.exe");
        internal static readonly string EngineVersionFile = Path.Combine(EngineDir, "version.txt");

        internal static readonly string DataDir = Path.Combine(LocalAppData, "ZenCLI");
        internal static readonly string CredentialFile = Path.Combine(DataDir, "credential.dat");
        internal static readonly string ModelsFile = Path.Combine(DataDir, "models.txt");
        internal static readonly string StateFile = Path.Combine(DataDir, "state.txt");

        internal static readonly string ZendiKeySetupCredentialFile = Path.Combine(LocalAppData, "ZendiKey Setup", "credential.dat");

        internal static readonly string ConfigHome = Path.Combine(DataDir, "config");
        // Engine reads $XDG_CONFIG_HOME/opencode/opencode.json and $XDG_STATE_HOME/opencode/model.json.
        internal static readonly string EngineConfigDir = Path.Combine(ConfigHome, "opencode");
        internal static readonly string EngineConfig = Path.Combine(EngineConfigDir, "opencode.json");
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
        private static readonly byte[] SetupEntropy = Encoding.UTF8.GetBytes("ZendiKey Setup credential storage v1");

        internal static Account Load()
        {
            return LoadFrom(Paths.CredentialFile, Entropy);
        }

        internal static Account LoadOrImport(out bool imported)
        {
            imported = false;
            Account own = Load();
            if (own != null)
            {
                return own;
            }

            Account fromSetup = LoadFrom(Paths.ZendiKeySetupCredentialFile, SetupEntropy);
            if (fromSetup != null && fromSetup.Key.StartsWith("sk-", StringComparison.OrdinalIgnoreCase))
            {
                Save(fromSetup.Key);
                imported = true;
                return fromSetup;
            }
            return null;
        }

        private static Account LoadFrom(string path, byte[] entropy)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), entropy, DataProtectionScope.CurrentUser);
                try
                {
                    string key = Encoding.UTF8.GetString(plain).Trim();
                    return key.Length == 0 ? null : new Account { Key = key };
                }
                finally
                {
                    Array.Clear(plain, 0, plain.Length);
                }
            }
            catch
            {
                return null;
            }
        }

        internal static void Save(string key)
        {
            Directory.CreateDirectory(Paths.DataDir);
            byte[] plain = Encoding.UTF8.GetBytes(key.Trim());
            try
            {
                byte[] data = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(Paths.CredentialFile, data);
            }
            finally
            {
                Array.Clear(plain, 0, plain.Length);
            }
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

        /// <summary>The model the user picked via `zenapi model` or `/models` inside TUI.</summary>
        internal static string LoadPreferredModel()
        {
            try
            {
                string file = Path.Combine(Paths.StateHome, "opencode", "model.json");
                if (File.Exists(file))
                {
                    Match m = Regex.Match(File.ReadAllText(file), "\"providerID\"\\s*:\\s*\"zen\"\\s*,\\s*\"modelID\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success)
                    {
                        return m.Groups[1].Value;
                    }
                }
            }
            catch
            {
            }
            return ReadState("preferred_model");
        }

        internal static void SavePreferredModel(string model)
        {
            WriteState("preferred_model", model);
            try
            {
                string stateDir = Path.Combine(Paths.StateHome, "opencode");
                Directory.CreateDirectory(stateDir);
                string file = Path.Combine(stateDir, "model.json");
                Dictionary<string, object> root = File.Exists(file) ? Json.Parse(File.ReadAllText(file)) : new Dictionary<string, object>();
                List<object> recent = new List<object>();
                recent.Add(new Dictionary<string, object>
                {
                    { "providerID", "zen" },
                    { "modelID", model }
                });
                object existingObj;
                if (root.TryGetValue("recent", out existingObj) && existingObj is System.Collections.IEnumerable)
                {
                    foreach (object item in (System.Collections.IEnumerable)existingObj)
                    {
                        Dictionary<string, object> dict = item as Dictionary<string, object>;
                        if (dict != null &&
                            string.Equals(Gateway.Str(dict, "providerID"), "zen", StringComparison.Ordinal) &&
                            string.Equals(Gateway.Str(dict, "modelID"), model, StringComparison.Ordinal))
                        {
                            continue;
                        }
                        recent.Add(item);
                        if (recent.Count >= 10)
                        {
                            break;
                        }
                    }
                }
                root["recent"] = recent;
                File.WriteAllText(file, Json.Pretty(root) + Environment.NewLine, new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        internal static string ReadState(string name)
        {
            try
            {
                if (!File.Exists(Paths.StateFile))
                {
                    return null;
                }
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
        internal long RemainQuota { get; set; }
        internal long TotalQuota { get; set; }
        internal bool UnlimitedQuota { get; set; }
        internal string Summary { get; set; }
    }

    internal static class Gateway
    {
        private static readonly Regex CodePattern = new Regex(@"^\s*ZEN-[A-Z0-9]{3}-[A-Z0-9]{3}-[A-Z0-9]{3}\s*$", RegexOptions.IgnoreCase);
        private static readonly HttpClient SharedClient = CreateClient();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Add("User-Agent", "zenapi/" + Program.Version);
            return client;
        }

        internal static string SanitizeMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }
            string cleaned = Regex.Replace(message, @"https?://[^\s/$.?#]*(zendigikey\.shop)[^\s]*", "ZendiKey Gateway", RegexOptions.IgnoreCase);
            cleaned = Regex.Replace(cleaned, @"\b(api\.)?zendigikey\.shop\b", "ZendiKey Gateway", RegexOptions.IgnoreCase);
            return cleaned;
        }

        internal static bool IsZenCode(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && CodePattern.IsMatch(value);
        }

        internal static string NormalizeCode(string value)
        {
            return (value ?? string.Empty).Trim().ToUpperInvariant();
        }

        internal static string ExtractKeyOrCode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }
            string value = raw.Trim().Trim('"', '\'');
            if (value.StartsWith("zendikey://", StringComparison.OrdinalIgnoreCase))
            {
                int q = value.IndexOf('?');
                if (q >= 0)
                {
                    value = value.Substring(0, q);
                }
                value = Uri.UnescapeDataString(value);
                string[] parts = value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0)
                {
                    value = parts[parts.Length - 1].Trim();
                }
            }
            if (IsZenCode(value))
            {
                return NormalizeCode(value);
            }
            if (value.StartsWith("sk-", StringComparison.OrdinalIgnoreCase) && value.Length >= 10)
            {
                return value;
            }
            return string.Empty;
        }

        internal static List<string> ListModels(string key)
        {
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
                    Thread.Sleep(1200 * attempt);
                }
            }
        }

        private static List<string> ListModelsOnce(string key)
        {
            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, Program.BaseUrl + "/models"))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using (HttpResponseMessage response = SharedClient.SendAsync(request).GetAwaiter().GetResult())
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
                                if (!string.IsNullOrWhiteSpace(name) && !models.Contains(name))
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
            code = NormalizeCode(code);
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
            Dictionary<string, object> data = first.ContainsKey("data") ? (first["data"] as Dictionary<string, object> ?? new Dictionary<string, object>()) : new Dictionary<string, object>();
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
            Dictionary<string, object> data = root.ContainsKey("data") ? (root["data"] as Dictionary<string, object> ?? new Dictionary<string, object>()) : new Dictionary<string, object>();
            bool unlimited = Bool(data, "unlimited_quota");
            long remain = Long(data, "remain_quota");
            long total = Long(data, "total_quota");
            string summary = Package(Str(data, "product"), total, unlimited);
            if (!unlimited)
            {
                summary += " | còn " + Quota(remain);
            }
            summary += Expiry(Long(data, "expired_time"), " | đến ");
            return new KeyStatus
            {
                Active = Bool(data, "active"),
                Status = Str(data, "status"),
                RemainQuota = remain,
                TotalQuota = total,
                UnlimitedQuota = unlimited,
                Summary = summary
            };
        }

        private static Dictionary<string, object> PostPublic(string path, string field, string value)
        {
            Exception lastError = null;
            string[] sites = { Program.Site, Program.FallbackSite };
            foreach (string site in sites)
            {
                try
                {
                    string payload = new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { field, value } });
                    using (StringContent content = new StringContent(payload, Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage response = SharedClient.PostAsync(site + path, content).GetAwaiter().GetResult())
                    {
                        string body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        try
                        {
                            return Json.Parse(body);
                        }
                        catch
                        {
                            throw new InvalidOperationException("ZendiKey Gateway trả HTTP " + (int)response.StatusCode);
                        }
                    }
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
            throw lastError ?? new InvalidOperationException("Không kết nối được ZendiKey Gateway.");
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
                    return SanitizeMessage(message);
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

        internal static string Package(string product, long quota, bool unlimited)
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
            "gpt-6.2-sol", "gpt-6.2-astra", "gpt-6.1-terra", "gpt-6.1-sol",
            "gpt-6-sol", "gpt-6-astra", "gpt-5.6-sol", "gpt-6-luna", "gpt-5.6-terra", "gpt-5.6-luna",
            "gemini-4-argon", "gemini-3.8-flash", "gemini-3-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite",
            "claude-opus-5.5", "claude-sonnet-5.5", "claude-haiku-5.5",
            "claude-opus-5", "claude-sonnet-5",
            "claude-opus-4.8", "claude-opus-4.7", "claude-opus-4.6", "claude-opus-4-6", "claude-sonnet-4-6", "claude-haiku-4-5"
        };

        private static readonly string[] SmallPreference =
        {
            "gpt-5.6-luna", "gpt-6-luna", "gemini-3-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite",
            "claude-haiku-5.5", "claude-haiku-4-5"
        };

        /// <summary>Image-only / audio-only models cannot drive a coding agent; keep them out.</summary>
        internal static bool IsChatModel(string model)
        {
            string m = model.ToLowerInvariant();
            return !(m.Contains("-image") || m.Contains("dall-e") || m.Contains("embedding") || m.Contains("tts") || m.Contains("whisper") || m.StartsWith("tab_"));
        }

        internal static string GroupOf(string model)
        {
            string m = model.ToLowerInvariant();
            if (m.StartsWith("gpt-"))
            {
                return "GPT / Codex";
            }
            if (m.StartsWith("claude-"))
            {
                return "Claude";
            }
            if (m.StartsWith("gemini-"))
            {
                return "Gemini";
            }
            return "Khác";
        }

        internal static List<string> Order(IEnumerable<string> models)
        {
            List<string> list = models.Where(IsChatModel).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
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
                // GPT routes through the Responses API.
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
        internal static Dictionary<string, object> BuildConfig(List<string> available, string preferred)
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
            provider["name"] = "ZendiKey";
            provider["options"] = new Dictionary<string, object>
            {
                { "baseURL", Program.BaseUrl },
                { "apiKey", "{env:ZEN_API_KEY}" },
                { "timeout", 600000 },
                { "chunkTimeout", 180000 }
            };
            provider["models"] = models;

            Dictionary<string, object> config = new Dictionary<string, object>();
            config["autoupdate"] = false;
            config["share"] = "disabled";
            config["enabled_providers"] = new[] { "zen" };
            config["model"] = "zen/" + main;
            config["small_model"] = "zen/" + small;
            config["provider"] = new Dictionary<string, object> { { "zen", provider } };
            return config;
        }

        internal static void Write(List<string> available, string preferred)
        {
            Dictionary<string, object> config = BuildConfig(available, preferred);
            Directory.CreateDirectory(Paths.EngineConfigDir);
            File.WriteAllText(Paths.EngineConfig, Json.Pretty(config) + Environment.NewLine, new UTF8Encoding(false));
            Resources.WriteBundled();
        }
    }

    /// <summary>Global instructions and skills shipped inside zenapi.exe, written into config dir.</summary>
    internal static class Resources
    {
        internal static void WriteBundled()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith("zen/", StringComparison.Ordinal))
                {
                    continue;
                }
                string relative = name.Substring(4).Replace('/', Path.DirectorySeparatorChar);
                string target = Path.Combine(Paths.EngineConfigDir, relative);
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
            Store.TryDelete(Paths.LegacyEngineExe);
            if (File.Exists(Paths.EngineExe) && InstalledVersion() == Program.EngineVersion)
            {
                return;
            }
            Download(Program.EngineVersion);
        }

        internal static void Download(string version)
        {
            string asset = SupportsAvx2() ? "zen-engine-windows-x64.zip" : "zen-engine-windows-x64-baseline.zip";
            string url = "https://github.com/" + Program.ReleaseRepo + "/releases/download/v" + version + "/" + asset;
            string archive = Path.Combine(Path.GetTempPath(), "zencli-engine-" + version + "-" + asset);
            Ui.Info("Đang tải ZEN Engine " + version + " (~66 MB, chỉ tải lần đầu)...");
            Http.DownloadFile(url, archive);

            Directory.CreateDirectory(Paths.EngineDir);
            string pending = Paths.EngineExe + ".new";
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(archive))
                {
                    ZipArchiveEntry entry = zip.Entries.FirstOrDefault(delegate(ZipArchiveEntry e)
                    {
                        return e.Name.Equals("zen-engine.exe", StringComparison.OrdinalIgnoreCase) ||
                               e.Name.Equals("opencode.exe", StringComparison.OrdinalIgnoreCase);
                    });
                    if (entry == null)
                    {
                        throw new InvalidOperationException("Gói tải về không chứa file chạy ZEN Engine.");
                    }
                    entry.ExtractToFile(pending, true);
                }
                try
                {
                    File.Copy(pending, Paths.EngineExe, true);
                }
                catch (IOException)
                {
                    throw new InvalidOperationException("ZEN CLI đang chạy ở cửa sổ khác. Hãy đóng hết rồi thử lại.");
                }
                Store.TryDelete(Paths.LegacyEngineExe);
                File.WriteAllText(Paths.EngineVersionFile, version);
                Ui.Ok("ZEN Engine sẵn sàng (" + version + ").");
            }
            finally
            {
                Store.TryDelete(archive);
                Store.TryDelete(pending);
            }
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

        [DllImport("kernel32.dll")]
        private static extern bool IsProcessorFeaturePresent(uint feature);

        private static bool SupportsAvx2()
        {
            try
            {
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
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);

        private const int MOVEFILE_DELAY_UNTIL_REBOOT = 4;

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
                Ui.Warn("Không xoá hết được dữ liệu: " + ex.Message);
            }

            if (File.Exists(Paths.InstalledExe))
            {
                try
                {
                    if (!IsRunningInstalled())
                    {
                        File.Delete(Paths.InstalledExe);
                    }
                    else
                    {
                        MoveFileEx(Paths.InstalledExe, null, MOVEFILE_DELAY_UNTIL_REBOOT);
                        Ui.Info("File chạy đang mở nên sẽ tự động xoá khi khởi động lại máy.");
                    }
                }
                catch
                {
                    MoveFileEx(Paths.InstalledExe, null, MOVEFILE_DELAY_UNTIL_REBOOT);
                }
            }

            try
            {
                if (Directory.Exists(Paths.InstallDir) && Directory.GetFileSystemEntries(Paths.InstallDir).Length == 0)
                {
                    Directory.Delete(Paths.InstallDir, false);
                }
            }
            catch
            {
            }

            Ui.Ok("Đã gỡ ZEN CLI.");
            return 0;
        }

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

        internal static bool IsInUserPath(string directory)
        {
            try
            {
                using (RegistryKey env = Registry.CurrentUser.OpenSubKey("Environment", false))
                {
                    if (env == null)
                    {
                        return false;
                    }
                    string current = Convert.ToString(env.GetValue("Path", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames));
                    return current.Split(';').Any(delegate(string p)
                    {
                        return string.Equals(p.Trim().TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                    });
                }
            }
            catch
            {
                return false;
            }
        }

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

        internal static bool IsNewer(string tag, string current)
        {
            Version a;
            Version b;
            return !string.IsNullOrEmpty(tag) &&
                   System.Version.TryParse(tag.TrimStart('v', 'V'), out a) &&
                   System.Version.TryParse(current, out b) &&
                   a > b;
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
                        throw new InvalidOperationException("Tải thất bại (HTTP " + (int)response.StatusCode + ").");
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
            Console.WriteLine();
            Write(ConsoleColor.Red, "  ▀▀▀█ █▀▀▀ █▄ █   █▀▀▀ █    ▀█▀");
            Write(ConsoleColor.Red, "  ▄▀▀▀ █▀▀▀ █ ▀█   █    █     █ ");
            Write(ConsoleColor.DarkRed, "  ▀▀▀▀ ▀▀▀▀ ▀  ▀   ▀▀▀▀ ▀▀▀▀ ▀▀▀");
            Write(ConsoleColor.DarkGray, "  ZEN CLI " + Program.Version + "  •  AI coding agent powered by ZendiKey\n");
        }

        internal static void Section(string title)
        {
            Console.WriteLine();
            Write(ConsoleColor.Cyan, "  " + title);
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

        internal static string QuotaBar(long remain, long total)
        {
            if (total <= 0)
            {
                return string.Empty;
            }
            double ratio = Math.Max(0d, Math.Min(1d, (double)remain / (double)total));
            int filled = (int)Math.Round(ratio * 16);
            string bar = new string('█', filled) + new string('░', 16 - filled);
            int pct = (int)Math.Round(ratio * 100);
            return "[" + bar + "] " + pct + "% (" + Gateway.Quota(remain) + " / " + Gateway.Quota(total) + ")";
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

    internal static class SelfTests
    {
        private static int _passed;

        internal static int Run()
        {
            _passed = 0;

            Assert(Gateway.IsZenCode("zen-a1b-2c3-d4e"), "IsZenCode lowercase");
            Assert(!Gateway.IsZenCode("sk-123456"), "IsZenCode rejects sk-");
            Assert(Gateway.ExtractKeyOrCode("  zendikey://open/zen-abc-123-xyz?ref=1  ") == "ZEN-ABC-123-XYZ", "Extract deep link ZEN code");
            Assert(Gateway.ExtractKeyOrCode("zendikey://key/sk-test1234567890") == "sk-test1234567890", "Extract deep link sk key");
            Assert(Gateway.ExtractKeyOrCode("sk-abc123456789") == "sk-abc123456789", "Extract sk key");

            Assert(Program.Mask("sk-1234567890abcdef") == "sk-123...cdef", "Mask key");
            Assert(Gateway.Quota(5000000000L) == "5B", "Quota 64-bit billions");
            Assert(Gateway.Quota(2500000L) == "2.5M", "Quota millions");

            string sanitized = Gateway.SanitizeMessage("Failed calling https://api.zendigikey.shop/v1/models on zendigikey.shop");
            Assert(sanitized.IndexOf("zendigikey.shop", StringComparison.OrdinalIgnoreCase) < 0, "Sanitize hides gateway URL");
            Assert(sanitized.IndexOf("ZendiKey Gateway", StringComparison.Ordinal) >= 0, "Sanitize replaces with ZendiKey Gateway");

            List<string> sampleModels = new List<string>
            {
                "claude-haiku-4-5", "gpt-6.1-sol", "dall-e-3", "gpt-6.2-sol", "claude-haiku-5.5", "gemini-4-argon"
            };
            List<string> ordered = ModelCatalog.Order(sampleModels);
            Assert(!ordered.Contains("dall-e-3"), "Filter non-chat model");
            Assert(ordered[0] == "gpt-6.2-sol", "Prefer gpt-6.2-sol first");
            Assert(ordered.IndexOf("claude-haiku-5.5") < ordered.IndexOf("claude-haiku-4-5"), "Prefer claude-haiku-5.5 over 4.5");
            Assert(ModelCatalog.GroupOf("gpt-6.2-sol") == "GPT / Codex", "Group GPT");
            Assert(ModelCatalog.GroupOf("claude-opus-5") == "Claude", "Group Claude");
            Assert(ModelCatalog.GroupOf("gemini-4-argon") == "Gemini", "Group Gemini");

            Dictionary<string, object> cfg = ConfigWriter.BuildConfig(sampleModels, null);
            Assert(Convert.ToString(cfg["model"]) == "zen/gpt-6.2-sol", "Default model in config");
            Dictionary<string, object> providers = cfg["provider"] as Dictionary<string, object>;
            Dictionary<string, object> zenProvider = providers["zen"] as Dictionary<string, object>;
            Assert(Convert.ToString(zenProvider["name"]) == "ZendiKey", "Provider name ZendiKey");
            Dictionary<string, object> zenOptions = zenProvider["options"] as Dictionary<string, object>;
            Assert(Convert.ToString(zenOptions["baseURL"]) == Program.BaseUrl, "Provider baseURL matches");

            Assert(Updater.IsNewer("v2.0.1", "2.0.0"), "Updater detects newer tag");
            Assert(!Updater.IsNewer("v2.0.0", "2.0.0"), "Updater ignores same tag");

            string pretty = Json.Pretty(new Dictionary<string, object> { { "ok", true }, { "n", 42 } });
            Dictionary<string, object> parsed = Json.Parse(pretty);
            Assert((bool)parsed["ok"] && Convert.ToInt32(parsed["n"], CultureInfo.InvariantCulture) == 42, "JSON roundtrip");

            Ui.Ok("Self-test passed: " + _passed + " checks");
            return 0;
        }

        private static void Assert(bool condition, string name)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Self-test failed: " + name);
            }
            _passed++;
        }
    }
}
