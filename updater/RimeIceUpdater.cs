using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RimeIceUpdater
{
    public class ManifestData
    {
        public string weasel_version { get; set; }
        public string commit_sha { get; set; }
        public string commit_date { get; set; }
        public string commit_message { get; set; }
        public string updated_at { get; set; }
        public Dictionary<string, string> files { get; set; }
    }

    public class FusionReleaseManifest
    {
        public string fusion_version { get; set; }
        public string weasel_version { get; set; }
        public string updater_url { get; set; }
        public string updater_sha256 { get; set; }
        public string installer_url { get; set; }
        public string changelog { get; set; }
    }

    public class UpdaterSettings
    {
        public bool auto_push_enabled { get; set; }
        public bool auto_silent_dict_update { get; set; }
    }

    public class DiffEntry
    {
        public string Status { get; set; } // 新增, 修改, 移除, 受保护
        public string Path { get; set; }   // 已规范化的相对路径 (/)
        public string LocalSha { get; set; }
        public string RemoteSha { get; set; }
        public long Size { get; set; }
    }

    public class SkinPreset
    {
        public string Id;
        public string Name;
        public string Desc;
        public string MarkText;
        public string LabelFormat;
        public Color BackColor;
        public Color BorderColor;
        public Color GlowColor;
        public Color PreeditColor;
        public Color MarkColor;
        public Color HiliteBackColor;
        public Color HiliteBorderColor;
        public Color HiliteTextColor;
        public Color HiliteLabelColor;
        public Color CandTextColor;
        public Color CandBorderColor;
        public Color LabelColor;
        public string YamlBlock;
    }

    public class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }
    }

    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [STAThread]
        static void Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            try
            {
                // Per-Monitor V2 DPI Awareness (-4) for pixel-perfect tracking across 100%~200% displays
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    SetProcessDPIAware();
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Contains("--fx-stop"))
            {
                WeaselFxOverlayDaemon.SignalStop();
                return;
            }
            if (args != null && args.Contains("--fx-daemon"))
            {
                var headless = new MainForm(args);
                WeaselFxOverlayDaemon.Run(headless.GetUserDirFull());
                return;
            }
            if (args != null && args.Contains("--export-previews"))
            {
                int idx = Array.IndexOf(args, "--export-previews");
                string outDir = (idx >= 0 && idx + 1 < args.Length) ? args[idx + 1] : Path.Combine(Path.GetTempPath(), "weasel_skin_previews");
                var headless = new MainForm(args);
                headless.ExportAllSkinPreviews(outDir);
                return;
            }
            if (args != null && args.Contains("--notify-check"))
            {
                bool forceTest = args.Contains("--test-notify");
                var form = new MainForm(args);
                form.RunHeadlessPushCheck(forceTest);
                return;
            }
            Application.Run(new MainForm(args));
        }
    }

    public class MainForm : Form
    {
        private const string FALLBACK_WEASEL_VER = "0.18.0";
        private const string LOCAL_FUSION_VER = "1.3.1";
        private const string FUSION_REPO = "zsiri026-del/weasel-rime-ice-fusion";
        private static readonly string[] ProtectedExact = new[]
        {
            "default.custom.yaml",
            "weasel.custom.yaml",
            "rime_ice.custom.yaml",
            "custom_phrase.txt",
            "installation.yaml",
            "user.yaml",
            "rime-ice-manifest.json",
            "updater-settings.json",
            "skin-fx-config.json"
        };

        private static readonly string[] IgnoredRepoPrefixes = new[]
        {
            ".github/",
            ".git/",
            "others/"
        };

        private static readonly string[] IgnoredRepoExact = new[]
        {
            ".gitignore",
            "LICENSE",
            "README.md",
            "custom_phrase.txt"
        };

        private string _weaselDir;
        private string _userDir;
        private string _userDirFull;
        private string _userDirFullWithSep;
        private string _localWeaselVer = FALLBACK_WEASEL_VER;
        private readonly List<string> _startupWarnings = new List<string>();
        private readonly List<string> _phraseHeaderLines = new List<string>();
        private readonly List<string> _phraseExtraLines = new List<string>();
        private bool _phrasesLoadedOk = true;

        private ManifestData _localManifest;
        private UpdaterSettings _settings = new UpdaterSettings { auto_push_enabled = true, auto_silent_dict_update = false };
        private FusionReleaseManifest _remoteFusion;
        private string _remoteCommitSha;
        private string _remoteCommitDate;
        private string _remoteCommitMsg;
        private string _remoteWeaselTag;
        private string _remoteWeaselUrl;
        private bool _remoteTreeTruncated;
        private List<DiffEntry> _diffEntries = new List<DiffEntry>();

        // UI Controls - Tab 1
        private Label _lblWeaselStatus;
        private Label _lblRimeIceStatus;
        private Label _lblFusionStatus;
        private Label _lblUserDir;
        private ComboBox _cmbChannel;
        private Button _btnCompare;
        private Button _btnUpdate;
        private Button _btnDeploy;
        private Button _btnOpenWeaselRelease;
        private Button _btnSelfUpdate;
        private CheckBox _chkAutoPush;
        private CheckBox _chkSilentDict;
        private Button _btnTestPush;
        private ListView _lvDiff;
        private ProgressBar _progress;
        private TextBox _txtLog;

        // UI Controls - Tab 2
        private ListView _lvPhrases;
        private TextBox _txtPhraseWord;
        private TextBox _txtPhraseCode;
        private NumericUpDown _numPhraseWeight;
        private Button _btnAddPhrase;
        private Button _btnDelPhrase;
        private Button _btnSavePhrases;
        private Button _btnBackupMemory;
        private Label _lblMemoryStatus;

        // UI Controls - Tab 3 (Skins)
        private ListBox _lbSkins;
        private Label _lblSkinDesc;
        private DoubleBufferedPanel _pnlSkinPreview;
        private NumericUpDown _numFontPt;
        private NumericUpDown _numCornerRadius;
        private CheckBox _chkHorizontal;
        private CheckBox _chkDynamicBackdrop;
        private CheckBox _chkTopDragon;
        private Button _btnApplySkin;
        private SkinFxConfig _fxConfig = SkinFxConfig.CreateDefault();
        private Timer _skinAnimTimer;
        private readonly Stopwatch _skinAnimWatch = Stopwatch.StartNew();
        private readonly List<SkinPreset> _skins = BuildSkinPresets();

        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };

        public string GetUserDirFull()
        {
            return _userDirFull;
        }

        public MainForm(string[] args)
        {
            DetectPaths();
            DetectLocalWeaselVersion();
            LoadLocalManifest();
            LoadUpdaterSettings();
            LoadSkinFxConfig();
            if (args != null && (args.Contains("--notify-check") || args.Contains("--fx-daemon") || args.Contains("--export-previews")))
            {
                return; // 无窗口模式，不创建 WinForms 控件
            }
            InitUI();
            foreach (var w in _startupWarnings) Log("警告：" + w);
            LoadPhrasesToUI();
            RefreshMemoryStatus();

            if (args != null && args.Contains("--check"))
            {
                this.Shown += async (s, e) => await RunCompareAsync();
            }
        }

        private void LoadSkinFxConfig()
        {
            try
            {
                string p = Path.Combine(_userDirFull, "skin-fx-config.json");
                if (File.Exists(p))
                {
                    var loaded = _json.Deserialize<SkinFxConfig>(File.ReadAllText(p, Encoding.UTF8));
                    if (loaded != null) _fxConfig = loaded;
                }
            }
            catch { }
        }

        private void SaveSkinFxConfig()
        {
            try
            {
                if (!Directory.Exists(_userDirFull)) Directory.CreateDirectory(_userDirFull);
                string p = Path.Combine(_userDirFull, "skin-fx-config.json");
                File.WriteAllText(p, _json.Serialize(_fxConfig), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log("保存动态画境设置失败：" + ex.Message);
            }
        }

        private void SyncSkinFxDaemonAndAutostart(bool enable)
        {
            try
            {
                string exePath = Application.ExecutablePath;
                using (var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        if (enable)
                            runKey.SetValue("WeaselRimeIceSkinFx", "\"" + exePath + "\" --fx-daemon");
                        else
                            runKey.DeleteValue("WeaselRimeIceSkinFx", false);
                    }
                }

                // 总是先优雅停止旧版守护进程，等待释放互斥体后再拉起当前版本，杜绝旧版残留
                WeaselFxOverlayDaemon.SignalStop();
                for (int i = 0; i < 20 && WeaselFxOverlayDaemon.IsDaemonRunning(); i++)
                {
                    System.Threading.Thread.Sleep(50);
                }

                if (enable)
                {
                    Process.Start(new ProcessStartInfo(exePath, "--fx-daemon")
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = Path.GetDirectoryName(exePath)
                    });
                    Log("已重启最新版动态画境与炎龙后台叠层服务（打字时自动跟随，闲置 0% 占用）。");
                }
                else
                {
                    Log("已停止动态画境后台叠层服务。");
                }
            }
            catch (Exception ex)
            {
                Log("同步动态画境后台服务失败：" + ex.Message);
            }
        }

        public void ExportAllSkinPreviews(string outDir)
        {
            Directory.CreateDirectory(outDir);
            for (int i = 0; i < _skins.Count; i++)
            {
                var sk = _skins[i];
                using (var bmp = new Bitmap(620, 290, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    RenderSkinPreviewGraphics(g, new Rectangle(0, 0, bmp.Width, bmp.Height), sk, 13f, 6, true, true, true, 1.35 + i * 0.7);
                    bmp.Save(Path.Combine(outDir, string.Format("{0}_{1}.png", i + 1, sk.Id)), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
        }

        private void LoadUpdaterSettings()
        {
            try
            {
                string p = Path.Combine(_userDirFull, "updater-settings.json");
                if (File.Exists(p))
                {
                    var s = _json.Deserialize<UpdaterSettings>(File.ReadAllText(p, Encoding.UTF8));
                    if (s != null) _settings = s;
                }
            }
            catch { }
        }

        private void SaveUpdaterSettings()
        {
            try
            {
                if (!Directory.Exists(_userDirFull)) Directory.CreateDirectory(_userDirFull);
                string p = Path.Combine(_userDirFull, "updater-settings.json");
                File.WriteAllText(p, _json.Serialize(_settings), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Log("保存推送设置失败：" + ex.Message);
            }
        }

        public void RunHeadlessPushCheck(bool forceTest)
        {
            try
            {
                var notes = new List<string>();
                if (forceTest)
                {
                    notes.Add("推送通道自检正常！检测到新版本时将在此处弹出提醒。");
                }
                else
                {
                    // 1. 检查雾凇拼音上游提交
                    try
                    {
                        string cJson = FetchStringDirectOrProxySync("https://api.github.com/repos/iDvel/rime-ice/commits/main");
                        var cObj = _json.Deserialize<Dictionary<string, object>>(cJson);
                        string remoteSha = Convert.ToString(cObj["sha"]);
                        if (!string.IsNullOrEmpty(remoteSha) &&
                            !string.Equals(ShortSha(remoteSha), ShortSha(_localManifest.commit_sha), StringComparison.OrdinalIgnoreCase))
                        {
                            var ci = (Dictionary<string, object>)cObj["commit"];
                            string msg = Convert.ToString(ci["message"]).Split('\n')[0];
                            notes.Add("• 雾凇拼音词库有更新 (" + ShortSha(remoteSha) + ")：" + msg);
                        }
                    }
                    catch { }

                    // 2. 检查您的融合版仓库 (优先走直连畅通的 api.github.com，失败回退 raw.githubusercontent.com)
                    try
                    {
                        string fJson = FetchFusionManifestSync();
                        var fm = _json.Deserialize<FusionReleaseManifest>(fJson);
                        if (fm != null && IsRemoteNewer(fm.fusion_version, LOCAL_FUSION_VER))
                        {
                            notes.Add("• 融合版工具/皮肤有新版 v" + fm.fusion_version + "：" + (fm.changelog ?? ""));
                        }
                    }
                    catch { }

                    // 3. 检查小狼毫内核新版
                    try
                    {
                        string wJson = FetchStringDirectOrProxySync("https://api.github.com/repos/rime/weasel/releases/latest");
                        var wObj = _json.Deserialize<Dictionary<string, object>>(wJson);
                        string tag = wObj.ContainsKey("tag_name") ? Convert.ToString(wObj["tag_name"]) : "";
                        if (!string.IsNullOrEmpty(tag) && IsRemoteNewer(tag, _localWeaselVer))
                        {
                            notes.Add("• 小狼毫内核发布新版 " + tag);
                        }
                    }
                    catch { }
                }

                if (notes.Count == 0) return;

                ShowBalloonPush("小狼毫 × 雾凇拼音 发现新更新", string.Join("\n", notes) + "\n点击此通知立即打开热更新比对。");
            }
            catch { }
        }

        private string FetchFusionManifestSync()
        {
            var urls = new[]
            {
                Tuple.Create("https://api.github.com/repos/" + FUSION_REPO + "/contents/release-manifest.json", true),
                Tuple.Create("https://raw.githubusercontent.com/" + FUSION_REPO + "/main/release-manifest.json", false)
            };
            foreach (var u in urls)
            {
                foreach (bool useProxy in new[] { false, true })
                {
                    try
                    {
                        using (var client = CreateClient(useProxy))
                        {
                            if (u.Item2) client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github.raw+json");
                            var resp = client.GetAsync(u.Item1).GetAwaiter().GetResult();
                            resp.EnsureSuccessStatusCode();
                            return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        }
                    }
                    catch { }
                }
            }
            throw new Exception("融合版推送源不可用");
        }

        private async Task<string> FetchFusionManifestAsync()
        {
            var urls = new[]
            {
                Tuple.Create("https://api.github.com/repos/" + FUSION_REPO + "/contents/release-manifest.json", true),
                Tuple.Create("https://raw.githubusercontent.com/" + FUSION_REPO + "/main/release-manifest.json", false)
            };
            Exception lastErr = null;
            foreach (var u in urls)
            {
                foreach (bool useProxy in new[] { false, true })
                {
                    try
                    {
                        using (var client = CreateClient(useProxy))
                        {
                            if (u.Item2) client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github.raw+json");
                            var resp = await client.GetAsync(u.Item1);
                            resp.EnsureSuccessStatusCode();
                            return await resp.Content.ReadAsStringAsync();
                        }
                    }
                    catch (Exception ex) { lastErr = ex; }
                }
            }
            throw lastErr ?? new Exception("融合版推送源不可用");
        }

        private string FetchStringDirectOrProxySync(string url)
        {
            foreach (bool useProxy in new[] { false, true })
            {
                try
                {
                    using (var client = CreateClient(useProxy))
                    {
                        var resp = client.GetAsync(url).GetAwaiter().GetResult();
                        resp.EnsureSuccessStatusCode();
                        return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    }
                }
                catch { }
            }
            throw new Exception("后台检测网络不可用");
        }

        private void ShowBalloonPush(string title, string text)
        {
            bool clicked = false;
            using (var ni = new NotifyIcon())
            {
                try { ni.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                catch { ni.Icon = SystemIcons.Information; }
                ni.Text = "小狼毫 × 雾凇拼音热更新";
                ni.Visible = true;
                Action openUpdater = () =>
                {
                    if (clicked) return;
                    clicked = true;
                    try { Process.Start(Application.ExecutablePath, "--check"); } catch { }
                    Application.ExitThread();
                };
                ni.BalloonTipClicked += (s, e) => openUpdater();
                ni.Click += (s, e) => openUpdater();

                var timer = new Timer { Interval = 18000 };
                timer.Tick += (s, e) => { timer.Stop(); Application.ExitThread(); };
                timer.Start();

                ni.ShowBalloonTip(15000, title, text, ToolTipIcon.Info);
                Application.Run();
                ni.Visible = false;
            }
        }

        private void DetectPaths()
        {
            _weaselDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            if (!File.Exists(Path.Combine(_weaselDir, "WeaselDeployer.exe")))
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Rime\Weasel")
                                  ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Rime\Weasel"))
                    {
                        var root = key != null ? key.GetValue("WeaselRoot") as string : null;
                        if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
                            _weaselDir = root.TrimEnd('\\');
                    }
                }
                catch (Exception ex)
                {
                    _startupWarnings.Add("读取 HKLM WeaselRoot 失败：" + ex.Message);
                }
            }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Rime\Weasel"))
                {
                    var ud = key != null ? key.GetValue("RimeUserDir") as string : null;
                    if (!string.IsNullOrWhiteSpace(ud))
                    {
                        ud = ud.Trim().Trim('"').TrimEnd('\\');
                        if (!string.IsNullOrWhiteSpace(ud))
                            _userDir = ud;
                    }
                }
            }
            catch (Exception ex)
            {
                _startupWarnings.Add("读取 HKCU RimeUserDir 失败：" + ex.Message);
            }

            if (string.IsNullOrWhiteSpace(_userDir))
            {
                // 与小狼毫 0.18.0 原生 WeaselUserDataPath() 回退规则保持完全一致，避免与 WeaselDeployer 目录错位
                _userDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rime");
                _startupWarnings.Add("未从 HKCU 读取到 RimeUserDir，已按小狼毫原生规则回退至：" + _userDir);
            }

            _userDirFull = Path.GetFullPath(_userDir).TrimEnd('\\');
            _userDirFullWithSep = _userDirFull + "\\";
        }

        private void DetectLocalWeaselVersion()
        {
            try
            {
                string srv = Path.Combine(_weaselDir, "WeaselServer.exe");
                if (File.Exists(srv))
                {
                    var fvi = FileVersionInfo.GetVersionInfo(srv);
                    if (!string.IsNullOrWhiteSpace(fvi.ProductVersion))
                        _localWeaselVer = fvi.ProductVersion.Trim();
                    else if (!string.IsNullOrWhiteSpace(fvi.FileVersion))
                        _localWeaselVer = fvi.FileVersion.Trim();
                    else if (fvi.ProductMajorPart > 0 || fvi.ProductMinorPart > 0 || fvi.ProductBuildPart > 0)
                        _localWeaselVer = string.Format("{0}.{1}.{2}", fvi.ProductMajorPart, fvi.ProductMinorPart, fvi.ProductBuildPart);
                    else if (fvi.FileMajorPart > 0 || fvi.FileMinorPart > 0 || fvi.FileBuildPart > 0)
                        _localWeaselVer = string.Format("{0}.{1}.{2}", fvi.FileMajorPart, fvi.FileMinorPart, fvi.FileBuildPart);
                }
            }
            catch (Exception ex)
            {
                _startupWarnings.Add("读取本地小狼毫版本号失败：" + ex.Message);
            }
        }

        private void LoadLocalManifest()
        {
            var manifestPath = Path.Combine(_userDirFull, "rime-ice-manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    _localManifest = _json.Deserialize<ManifestData>(File.ReadAllText(manifestPath, Encoding.UTF8));
                }
                catch (Exception ex)
                {
                    _startupWarnings.Add("解析 rime-ice-manifest.json 失败：" + ex.Message);
                }
            }
            if (_localManifest == null)
            {
                _localManifest = new ManifestData
                {
                    weasel_version = _localWeaselVer,
                    commit_sha = "unknown",
                    commit_date = "",
                    commit_message = "",
                    files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                };
            }
            if (_localManifest.files == null)
                _localManifest.files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private bool TryResolveSafeUserPath(string relPath, out string fullPath, out string normalizedRel)
        {
            fullPath = null;
            normalizedRel = null;
            if (string.IsNullOrWhiteSpace(relPath)) return false;

            string raw = relPath.Replace('\\', '/').Trim();
            if (raw.StartsWith("/") || raw.Contains(":") || Path.IsPathRooted(raw)) return false;

            string candidate;
            try
            {
                candidate = Path.GetFullPath(Path.Combine(_userDirFull, raw.Replace('/', '\\')));
            }
            catch
            {
                return false;
            }

            if (!candidate.StartsWith(_userDirFullWithSep, StringComparison.OrdinalIgnoreCase))
                return false;

            // 阻断 NTFS 目录联接 / 符号链接 / 重解析点越界
            if (HasReparsePointInHierarchy(_userDirFull, candidate))
                return false;

            fullPath = candidate;
            normalizedRel = candidate.Substring(_userDirFullWithSep.Length).Replace('\\', '/');
            if (string.IsNullOrWhiteSpace(normalizedRel)) return false;
            return true;
        }

        private static bool HasReparsePointInHierarchy(string rootDir, string targetPath)
        {
            try
            {
                string cur = targetPath;
                while (!string.IsNullOrEmpty(cur))
                {
                    if (File.Exists(cur) || Directory.Exists(cur))
                    {
                        var attr = File.GetAttributes(cur);
                        if ((attr & FileAttributes.ReparsePoint) != 0)
                            return true;
                    }
                    if (string.Equals(cur.TrimEnd('\\'), rootDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        break;
                    cur = Path.GetDirectoryName(cur);
                }
            }
            catch
            {
                return true;
            }
            return false;
        }

        private static bool IsProtectedNormalized(string normalizedRel)
        {
            if (ProtectedExact.Contains(normalizedRel, StringComparer.OrdinalIgnoreCase)) return true;
            if (normalizedRel.EndsWith(".custom.yaml", StringComparison.OrdinalIgnoreCase)) return true;
            if (normalizedRel.StartsWith("_backup/", StringComparison.OrdinalIgnoreCase)) return true;
            if (normalizedRel.StartsWith("_staging/", StringComparison.OrdinalIgnoreCase)) return true;
            if (normalizedRel.StartsWith("build/", StringComparison.OrdinalIgnoreCase)) return true;
            if (normalizedRel.IndexOf(".userdb/", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static bool IsIgnoredRepoFile(string normalizedRel)
        {
            if (IgnoredRepoExact.Contains(normalizedRel, StringComparer.OrdinalIgnoreCase)) return true;
            foreach (var p in IgnoredRepoPrefixes)
                if (normalizedRel.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsRemoteNewer(string remoteTag, string localVer)
        {
            Version rv, lv;
            string rClean = (remoteTag ?? "").Trim().TrimStart('v', 'V').Split('-')[0];
            string lClean = (localVer ?? "").Trim().TrimStart('v', 'V').Split('-')[0];
            if (Version.TryParse(rClean, out rv) && Version.TryParse(lClean, out lv))
            {
                // 统一按前 3 位主次修订号比对（例如 0.17.4 vs 0.17.4.0）
                var rNorm = new Version(rv.Major, Math.Max(0, rv.Minor), Math.Max(0, rv.Build));
                var lNorm = new Version(lv.Major, Math.Max(0, lv.Minor), Math.Max(0, lv.Build));
                return rNorm > lNorm;
            }
            return false;
        }

        private void InitUI()
        {
            this.Text = "小狼毫 × 雾凇拼音 — 热更新、皮肤与首选字管理工具";
            this.Size = new Size(940, 670);
            this.MinimumSize = new Size(840, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Microsoft YaHei UI", 9.5F);
            this.BackColor = Color.FromArgb(245, 249, 250);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = Color.FromArgb(32, 95, 112),
                Padding = new Padding(16, 10, 16, 10)
            };
            var title = new Label
            {
                Text = "小狼毫 × 雾凇拼音  在线热更新 · 皮肤工坊 · 离线首选字",
                UseMnemonic = false,
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 13F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(16, 10)
            };
            _lblUserDir = new Label
            {
                Text = "用户数据目录：" + _userDirFull + "    |    程序目录：" + _weaselDir,
                ForeColor = Color.FromArgb(215, 240, 246),
                Font = new Font("Microsoft YaHei UI", 8.5F),
                AutoSize = true,
                Location = new Point(18, 38)
            };
            header.Controls.Add(title);
            header.Controls.Add(_lblUserDir);
            this.Controls.Add(header);

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 6) };
            var tabUpdate = new TabPage("在线比对与热更新");
            var tabSkin = new TabPage("皮肤外观与切换 (6款)");
            var tabPhrase = new TabPage("离线首选字与记忆库");
            tabs.TabPages.Add(tabUpdate);
            tabs.TabPages.Add(tabSkin);
            tabs.TabPages.Add(tabPhrase);
            this.Controls.Add(tabs);
            tabs.BringToFront();

            // === TAB 1 ===
            var topPanel = new Panel { Dock = DockStyle.Top, Height = 158, Padding = new Padding(12, 8, 12, 6), BackColor = Color.White };

            _lblWeaselStatus = new Label
            {
                Text = "小狼毫内核：v" + _localWeaselVer + "   |   点击「在线比对更新」检测三通道新版",
                AutoSize = true,
                Location = new Point(12, 8)
            };
            _lblRimeIceStatus = new Label
            {
                Text = "雾凇拼音本地版本：" + ShortSha(_localManifest.commit_sha) +
                       (string.IsNullOrEmpty(_localManifest.commit_date) ? "" : " (" + _localManifest.commit_date + ")"),
                AutoSize = true,
                Location = new Point(12, 30),
                ForeColor = Color.FromArgb(24, 92, 108)
            };
            _lblFusionStatus = new Label
            {
                Text = "融合版工具与皮肤：v" + LOCAL_FUSION_VER + "（推送源：" + FUSION_REPO + "）",
                AutoSize = true,
                Location = new Point(12, 52),
                ForeColor = Color.FromArgb(62, 92, 102)
            };

            var lblCh = new Label { Text = "更新通道：", AutoSize = true, Location = new Point(12, 84) };
            _cmbChannel = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(82, 80),
                Width = 225
            };
            _cmbChannel.Items.AddRange(new object[]
            {
                "自动（优先直连，失败切代理/镜像）",
                "GitHub 官方直连",
                "使用系统代理",
                "jsDelivr 加速通道"
            });
            _cmbChannel.SelectedIndex = 0;

            _btnCompare = MakeButton("1. 在线比对更新", new Point(316, 77), new Size(134, 32), Color.FromArgb(32, 95, 112), Color.White);
            _btnCompare.Click += async (s, e) => await RunCompareAsync();

            _btnUpdate = MakeButton("2. 一键热更新", new Point(458, 77), new Size(120, 32), Color.FromArgb(38, 128, 96), Color.White);
            _btnUpdate.Enabled = false;
            _btnUpdate.Click += async (s, e) => await RunHotUpdateAsync();

            _btnDeploy = MakeButton("重新部署", new Point(586, 77), new Size(86, 32), Color.FromArgb(72, 110, 122), Color.White);
            _btnDeploy.Click += async (s, e) => await RunDeployAsync(true);

            _btnSelfUpdate = MakeButton("升级融合版工具", new Point(680, 77), new Size(124, 32), Color.FromArgb(148, 86, 200), Color.White);
            _btnSelfUpdate.Visible = false;
            _btnSelfUpdate.Click += async (s, e) => await RunSelfUpdateAsync();

            _btnOpenWeaselRelease = MakeButton("下载新版小狼毫安装包", new Point(586, 117), new Size(164, 28), Color.FromArgb(196, 122, 32), Color.White);
            _btnOpenWeaselRelease.Visible = false;
            _btnOpenWeaselRelease.Click += (s, e) =>
            {
                // 若融合版已同步该小狼毫内核并提供安装包，优先下载融合版安装包；否则回退上游 Release 页
                string targetUrl = null;
                if (_remoteFusion != null &&
                    !string.IsNullOrEmpty(_remoteFusion.installer_url) &&
                    !string.IsNullOrEmpty(_remoteFusion.weasel_version) &&
                    IsRemoteNewer(_remoteFusion.weasel_version, _localWeaselVer))
                {
                    targetUrl = _remoteFusion.installer_url;
                }
                else if (!string.IsNullOrEmpty(_remoteWeaselUrl))
                {
                    targetUrl = _remoteWeaselUrl;
                }
                if (!string.IsNullOrEmpty(targetUrl))
                    Process.Start(targetUrl);
            };

            _chkAutoPush = new CheckBox
            {
                Text = "启用开机/每12小时静默检测与右下角弹窗推送（0常驻内存）",
                Checked = _settings.auto_push_enabled,
                AutoSize = true,
                Location = new Point(12, 122)
            };
            _chkAutoPush.CheckedChanged += (s, e) => ToggleScheduledPushTask(_chkAutoPush.Checked);

            _chkSilentDict = new CheckBox
            {
                Text = "定时推送配置同步",
                Visible = false
            };

            _btnTestPush = MakeButton("测试推送提醒", new Point(458, 117), new Size(120, 28), Color.FromArgb(90, 124, 134), Color.White);
            _btnTestPush.Click += (s, e) =>
            {
                try { Process.Start(Application.ExecutablePath, "--notify-check --test-notify"); }
                catch (Exception ex) { Log("测试推送失败：" + ex.Message); }
            };

            topPanel.Controls.AddRange(new Control[]
            {
                _lblWeaselStatus, _lblRimeIceStatus, _lblFusionStatus, lblCh, _cmbChannel,
                _btnCompare, _btnUpdate, _btnDeploy, _btnSelfUpdate, _btnOpenWeaselRelease,
                _chkAutoPush, _btnTestPush
            });

            _lvDiff = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true
            };
            _lvDiff.Columns.Add("变更状态", 110);
            _lvDiff.Columns.Add("文件路径", 410);
            _lvDiff.Columns.Add("本地 SHA", 110);
            _lvDiff.Columns.Add("远端 SHA", 110);
            _lvDiff.Columns.Add("大小", 90);

            var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 152, Padding = new Padding(8) };
            _progress = new ProgressBar { Dock = DockStyle.Top, Height = 18, Style = ProgressBarStyle.Continuous };
            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(22, 38, 44),
                ForeColor = Color.FromArgb(220, 242, 246),
                Font = new Font("Consolas", 9F)
            };
            bottomPanel.Controls.Add(_txtLog);
            bottomPanel.Controls.Add(_progress);

            tabUpdate.Controls.Add(_lvDiff);
            tabUpdate.Controls.Add(topPanel);
            tabUpdate.Controls.Add(bottomPanel);

            // === TAB 2 ===
            var phraseTop = new Panel { Dock = DockStyle.Top, Height = 114, Padding = new Padding(12), BackColor = Color.White };
            var lblHint = new Label
            {
                Text = "管理 custom_phrase.txt 自定义短语置顶（自动保留原注释并备份；单字 pin_cand_filter 请在 rime_ice.custom.yaml 中调整）：",
                AutoSize = true,
                Location = new Point(12, 10)
            };
            var lblW = new Label { Text = "首选词/字：", AutoSize = true, Location = new Point(12, 42) };
            _txtPhraseWord = new TextBox { Location = new Point(92, 38), Width = 140 };
            var lblC = new Label { Text = "拼音编码：", AutoSize = true, Location = new Point(246, 42) };
            _txtPhraseCode = new TextBox { Location = new Point(320, 38), Width = 130 };
            var lblP = new Label { Text = "权重：", AutoSize = true, Location = new Point(464, 42) };
            _numPhraseWeight = new NumericUpDown { Location = new Point(510, 38), Width = 72, Minimum = 1, Maximum = 9999, Value = 100 };

            _btnAddPhrase = MakeButton("添加首选字", new Point(596, 35), new Size(100, 30), Color.FromArgb(32, 95, 112), Color.White);
            _btnAddPhrase.Click += BtnAddPhrase_Click;

            _btnDelPhrase = MakeButton("删除选中", new Point(704, 35), new Size(88, 30), Color.FromArgb(180, 72, 72), Color.White);
            _btnDelPhrase.Click += BtnDelPhrase_Click;

            _btnSavePhrases = MakeButton("保存并热部署生效", new Point(12, 74), new Size(150, 30), Color.FromArgb(38, 128, 96), Color.White);
            _btnSavePhrases.Click += async (s, e) => await BtnSavePhrasesAsync();

            _btnBackupMemory = MakeButton("备份离线记忆库", new Point(172, 74), new Size(140, 30), Color.FromArgb(72, 110, 122), Color.White);
            _btnBackupMemory.Click += BtnBackupMemory_Click;

            _lblMemoryStatus = new Label
            {
                AutoSize = true,
                Location = new Point(328, 80),
                ForeColor = Color.FromArgb(24, 92, 108)
            };

            phraseTop.Controls.AddRange(new Control[]
            {
                lblHint, lblW, _txtPhraseWord, lblC, _txtPhraseCode, lblP, _numPhraseWeight,
                _btnAddPhrase, _btnDelPhrase, _btnSavePhrases, _btnBackupMemory, _lblMemoryStatus
            });

            _lvPhrases = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true
            };
            _lvPhrases.Columns.Add("首选词 / 字", 260);
            _lvPhrases.Columns.Add("拼音编码", 220);
            _lvPhrases.Columns.Add("置顶权重", 120);

            tabPhrase.Controls.Add(_lvPhrases);
            tabPhrase.Controls.Add(phraseTop);

            // === TAB 3: 皮肤外观与切换 ===
            InitSkinTab(tabSkin);

            Log("就绪。点击「1. 在线比对更新」即可比对 iDvel/rime-ice 最新词库与配置差异（支持 SHA-1 校验与事务回滚）。");
        }

        private Button MakeButton(string text, Point loc, Size size, Color bg, Color fg)
        {
            var b = new Button
            {
                Text = text,
                Location = loc,
                Size = size,
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private void Log(string msg)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(Log), msg); return; }
            _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine);
        }

        private string ShortSha(string sha)
        {
            if (string.IsNullOrEmpty(sha)) return "-";
            return sha.Length > 8 ? sha.Substring(0, 8) : sha;
        }

        private HttpClient CreateClient(bool useProxy)
        {
            var handler = new HttpClientHandler
            {
                UseProxy = useProxy,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Weasel-RimeIce-Updater/2.0");
            return client;
        }

        private async Task<string> FetchStringSmartAsync(string url)
        {
            int mode = _cmbChannel.SelectedIndex;
            var attempts = new List<Tuple<string, bool>>();
            if (mode == 1) attempts.Add(Tuple.Create(url, false));
            else if (mode == 2) attempts.Add(Tuple.Create(url, true));
            else
            {
                attempts.Add(Tuple.Create(url, false));
                attempts.Add(Tuple.Create(url, true));
            }

            Exception lastErr = null;
            foreach (var a in attempts)
            {
                try
                {
                    using (var client = CreateClient(a.Item2))
                    {
                        var resp = await client.GetAsync(a.Item1);
                        resp.EnsureSuccessStatusCode();
                        return await resp.Content.ReadAsStringAsync();
                    }
                }
                catch (Exception ex)
                {
                    lastErr = ex;
                }
            }
            throw lastErr ?? new Exception("网络请求失败");
        }

        private async Task<byte[]> DownloadAndVerifyRepoFileAsync(string commitSha, string relPath, string expectedSha, long expectedSize)
        {
            int mode = _cmbChannel.SelectedIndex;
            string encodedPath = string.Join("/", relPath.Split('/').Select(Uri.EscapeDataString));
            string rawUrl = "https://raw.githubusercontent.com/iDvel/rime-ice/" + commitSha + "/" + encodedPath;
            string jsdUrl = "https://cdn.jsdelivr.net/gh/iDvel/rime-ice@" + commitSha + "/" + encodedPath;

            var urls = new List<Tuple<string, bool>>();
            if (mode == 3)
            {
                urls.Add(Tuple.Create(jsdUrl, false));
                urls.Add(Tuple.Create(jsdUrl, true));
                urls.Add(Tuple.Create(rawUrl, false));
            }
            else if (mode == 2)
            {
                urls.Add(Tuple.Create(rawUrl, true));
                urls.Add(Tuple.Create(jsdUrl, true));
            }
            else
            {
                urls.Add(Tuple.Create(rawUrl, false));
                urls.Add(Tuple.Create(jsdUrl, false));
                urls.Add(Tuple.Create(rawUrl, true));
                urls.Add(Tuple.Create(jsdUrl, true));
            }

            Exception lastErr = null;
            foreach (var u in urls)
            {
                try
                {
                    using (var client = CreateClient(u.Item2))
                    {
                        var resp = await client.GetAsync(u.Item1);
                        resp.EnsureSuccessStatusCode();
                        byte[] data = await resp.Content.ReadAsByteArrayAsync();
                        if (expectedSize > 0 && data.Length != expectedSize)
                            throw new InvalidDataException("文件长度校验失败（期望 " + expectedSize + "，实际 " + data.Length + "）");

                        if (string.IsNullOrEmpty(expectedSha))
                            throw new InvalidDataException("缺少远端 SHA-1 预期值，拒绝写入：" + relPath);
                        string actualSha = ComputeGitBlobSha1Bytes(data);
                        if (!string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("SHA-1 校验失败（期望 " + ShortSha(expectedSha) + "，实际 " + ShortSha(actualSha) + "）");

                        return data;
                    }
                }
                catch (Exception ex)
                {
                    lastErr = ex;
                }
            }
            throw lastErr ?? new Exception("下载或校验失败: " + relPath);
        }

        private static string ComputeGitBlobSha1Bytes(byte[] data)
        {
            byte[] header = Encoding.ASCII.GetBytes("blob " + data.Length + "\0");
            using (var sha1 = SHA1.Create())
            {
                sha1.TransformBlock(header, 0, header.Length, null, 0);
                sha1.TransformFinalBlock(data, 0, data.Length);
                return BitConverter.ToString(sha1.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string ComputeGitBlobSha1File(string filePath)
        {
            return ComputeGitBlobSha1Bytes(File.ReadAllBytes(filePath));
        }

        private async Task RunCompareAsync()
        {
            _btnCompare.Enabled = false;
            _btnUpdate.Enabled = false;
            _lvDiff.Items.Clear();
            _diffEntries.Clear();
            _remoteTreeTruncated = false;
            _progress.Style = ProgressBarStyle.Marquee;

            try
            {
                Log("正在检查小狼毫最新版本 (rime/weasel)...");
                try
                {
                    var wJson = await FetchStringSmartAsync("https://api.github.com/repos/rime/weasel/releases/latest");
                    var wObj = _json.Deserialize<Dictionary<string, object>>(wJson);
                    _remoteWeaselTag = wObj.ContainsKey("tag_name") ? Convert.ToString(wObj["tag_name"]) : "";
                    _remoteWeaselUrl = wObj.ContainsKey("html_url") ? Convert.ToString(wObj["html_url"]) : "";
                    if (!string.IsNullOrEmpty(_remoteWeaselTag) && IsRemoteNewer(_remoteWeaselTag, _localWeaselVer))
                    {
                        _lblWeaselStatus.Text = "小狼毫内核：本地 v" + _localWeaselVer + "  →  发现新版 " + _remoteWeaselTag + "！";
                        _lblWeaselStatus.ForeColor = Color.FromArgb(196, 98, 16);
                        _btnOpenWeaselRelease.Visible = true;
                        Log("发现小狼毫新版本：" + _remoteWeaselTag);
                    }
                    else
                    {
                        _lblWeaselStatus.Text = "小狼毫内核：v" + _localWeaselVer + "（已是最新正式版）";
                        _lblWeaselStatus.ForeColor = Color.FromArgb(30, 120, 72);
                        _btnOpenWeaselRelease.Visible = false;
                        Log("小狼毫已是最新版本 v" + _localWeaselVer + "。");
                    }
                }
                catch (Exception ex)
                {
                    Log("小狼毫版本检测跳过：" + ex.Message);
                }

                Log("正在检查融合版工具与皮肤更新 (" + FUSION_REPO + ")...");
                try
                {
                    string fJson = await FetchFusionManifestAsync();
                    _remoteFusion = _json.Deserialize<FusionReleaseManifest>(fJson);
                    if (_remoteFusion != null && IsRemoteNewer(_remoteFusion.fusion_version, LOCAL_FUSION_VER))
                    {
                        _lblFusionStatus.Text = "融合版工具与皮肤：本地 v" + LOCAL_FUSION_VER + "  →  发现新版 v" + _remoteFusion.fusion_version + "！";
                        _lblFusionStatus.ForeColor = Color.FromArgb(148, 56, 196);
                        _btnSelfUpdate.Visible = true;
                        Log("发现融合版工具/皮肤新版本 v" + _remoteFusion.fusion_version + "：" + (_remoteFusion.changelog ?? ""));
                    }
                    else
                    {
                        _lblFusionStatus.Text = "融合版工具与皮肤：v" + LOCAL_FUSION_VER + "（已是最新版本）";
                        _lblFusionStatus.ForeColor = Color.FromArgb(30, 120, 72);
                        _btnSelfUpdate.Visible = false;
                    }
                }
                catch (Exception ex)
                {
                    Log("融合版更新通道检测跳过：" + ex.Message);
                }

                Log("正在获取 iDvel/rime-ice 最新提交与文件树...");
                var cJson = await FetchStringSmartAsync("https://api.github.com/repos/iDvel/rime-ice/commits/main");
                var cObj = _json.Deserialize<Dictionary<string, object>>(cJson);
                _remoteCommitSha = Convert.ToString(cObj["sha"]);
                var commitInner = (Dictionary<string, object>)cObj["commit"];
                var committer = (Dictionary<string, object>)commitInner["committer"];
                _remoteCommitDate = Convert.ToString(committer["date"]);
                _remoteCommitMsg = Convert.ToString(commitInner["message"]).Split('\n')[0];

                _lblRimeIceStatus.Text = "雾凇拼音：本地 " + ShortSha(_localManifest.commit_sha) +
                                         "  →  远端 " + ShortSha(_remoteCommitSha) + " (" + _remoteCommitDate + ")";
                Log("远端最新提交：" + ShortSha(_remoteCommitSha) + " — " + _remoteCommitMsg);

                var tJson = await FetchStringSmartAsync("https://api.github.com/repos/iDvel/rime-ice/git/trees/" + _remoteCommitSha + "?recursive=1");
                var tObj = _json.Deserialize<Dictionary<string, object>>(tJson);
                _remoteTreeTruncated = tObj.ContainsKey("truncated") && Convert.ToBoolean(tObj["truncated"]);
                if (_remoteTreeTruncated)
                {
                    Log("错误：GitHub 返回的文件树被截断（truncated=true），无法保证完整差异比对，已中止本次比对与热更新。");
                    MessageBox.Show("GitHub API 返回的文件树不完整（truncated=true），为避免错误删除或写入不完整版本，已中止本次比对。", "比对中止", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                var treeEnum = tObj["tree"] as System.Collections.IEnumerable;
                if (treeEnum == null)
                    throw new InvalidDataException("GitHub 文件树响应缺少有效的 tree 数组。");
                var remoteFiles = new Dictionary<string, Tuple<string, long>>(StringComparer.OrdinalIgnoreCase);
                foreach (object rawItem in treeEnum)
                {
                    var item = rawItem as Dictionary<string, object>;
                    if (item == null || Convert.ToString(item["type"]) != "blob") continue;
                    string rawPath = Convert.ToString(item["path"]);
                    string safeFull, normRel;
                    if (!TryResolveSafeUserPath(rawPath, out safeFull, out normRel))
                    {
                        Log("已拦截不安全远端路径：" + rawPath);
                        continue;
                    }
                    if (IsIgnoredRepoFile(normRel)) continue;
                    string sha = Convert.ToString(item["sha"]);
                    long size = item.ContainsKey("size") && item["size"] != null ? Convert.ToInt64(item["size"]) : 0;
                    remoteFiles[normRel] = Tuple.Create(sha, size);
                }

                int added = 0, modified = 0, removed = 0;

                foreach (var kv in remoteFiles.OrderBy(k => k.Key))
                {
                    string rel = kv.Key;
                    string rSha = kv.Value.Item1;
                    long rSize = kv.Value.Item2;
                    string localPath, normRel;
                    if (!TryResolveSafeUserPath(rel, out localPath, out normRel)) continue;
                    if (IsProtectedNormalized(normRel)) continue;

                    if (!File.Exists(localPath))
                    {
                        added++;
                        _diffEntries.Add(new DiffEntry { Status = "新增", Path = normRel, LocalSha = "-", RemoteSha = rSha, Size = rSize });
                    }
                    else
                    {
                        string lSha = ComputeGitBlobSha1File(localPath);
                        if (!string.Equals(lSha, rSha, StringComparison.OrdinalIgnoreCase))
                        {
                            modified++;
                            _diffEntries.Add(new DiffEntry { Status = "修改", Path = normRel, LocalSha = lSha, RemoteSha = rSha, Size = rSize });
                        }
                    }
                }

                // 仅当远端文件树未截断时才比对移除项，且强制校验路径边界与保护规则
                if (!_remoteTreeTruncated)
                {
                    foreach (var oldRaw in _localManifest.files.Keys)
                    {
                        string localPath, normRel;
                        if (!TryResolveSafeUserPath(oldRaw, out localPath, out normRel))
                        {
                            Log("已跳过清单中的非法路径：" + oldRaw);
                            continue;
                        }
                        if (IsProtectedNormalized(normRel)) continue;
                        if (!remoteFiles.ContainsKey(normRel) && File.Exists(localPath))
                        {
                            removed++;
                            _diffEntries.Add(new DiffEntry { Status = "移除", Path = normRel, LocalSha = _localManifest.files[oldRaw], RemoteSha = "-", Size = 0 });
                        }
                    }
                }

                foreach (var p in ProtectedExact)
                {
                    if (File.Exists(Path.Combine(_userDirFull, p)))
                    {
                        _diffEntries.Add(new DiffEntry { Status = "受保护", Path = p, LocalSha = "保留本地", RemoteSha = "不覆盖", Size = 0 });
                    }
                }

                _lvDiff.BeginUpdate();
                foreach (var d in _diffEntries)
                {
                    var lvi = new ListViewItem(d.Status);
                    lvi.SubItems.Add(d.Path);
                    lvi.SubItems.Add(ShortSha(d.LocalSha));
                    lvi.SubItems.Add(ShortSha(d.RemoteSha));
                    lvi.SubItems.Add(d.Size > 0 ? FormatSize(d.Size) : "-");
                    if (d.Status == "新增") lvi.ForeColor = Color.FromArgb(24, 128, 64);
                    else if (d.Status == "修改") lvi.ForeColor = Color.FromArgb(196, 108, 12);
                    else if (d.Status == "移除") lvi.ForeColor = Color.FromArgb(180, 48, 48);
                    else lvi.ForeColor = Color.FromArgb(90, 110, 120);
                    _lvDiff.Items.Add(lvi);
                }
                _lvDiff.EndUpdate();

                int actionable = added + modified + removed;
                Log(string.Format("比对完成：新增 {0} 个，修改 {1} 个，移除 {2} 个（受保护用户文件绝不覆盖）。", added, modified, removed));
                _btnUpdate.Enabled = actionable > 0;
                if (actionable == 0)
                {
                    MessageBox.Show("当前雾凇拼音词库与配置已是最新版本，无需更新！", "在线比对结果", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Log("比对失败：" + ex.Message);
                MessageBox.Show("在线比对失败：\n" + ex.Message + "\n\n可尝试切换「更新通道」后重试。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = 0;
                _btnCompare.Enabled = true;
            }
        }

        private async Task RunHotUpdateAsync()
        {
            var targets = _diffEntries.Where(d => d.Status == "新增" || d.Status == "修改" || d.Status == "移除").ToList();
            if (targets.Count == 0) return;

            _btnCompare.Enabled = false;
            _btnUpdate.Enabled = false;
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Minimum = 0;
            _progress.Maximum = targets.Count * 2;
            _progress.Value = 0;

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string stagingDir = Path.Combine(_userDirFull, "_staging", stamp);
            string backupDir = Path.Combine(_userDirFull, "_backup", stamp);

            var stagedFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var backedUpTargets = new List<Tuple<string, string>>(); // (localPath, backupPath)
            var newlyCreatedTargets = new List<string>();

            try
            {
                // 阶段 1：全部下载到隔离暂存区并做 SHA-1 与长度校验（任何失败均不触碰正式文件）
                Log("阶段 1/2：正在下载并校验全部变更文件（共 " + targets.Count + " 项）...");
                Directory.CreateDirectory(stagingDir);

                foreach (var item in targets)
                {
                    string localPath, normRel;
                    if (!TryResolveSafeUserPath(item.Path, out localPath, out normRel) || IsProtectedNormalized(normRel))
                        throw new InvalidOperationException("检测到非法或受保护路径，已中止更新：" + item.Path);

                    if (item.Status != "移除")
                    {
                        byte[] content = await DownloadAndVerifyRepoFileAsync(_remoteCommitSha, normRel, item.RemoteSha, item.Size);
                        string stageFile = Path.Combine(stagingDir, normRel.Replace('/', '\\'));
                        Directory.CreateDirectory(Path.GetDirectoryName(stageFile));
                        File.WriteAllBytes(stageFile, content);
                        stagedFiles[normRel] = stageFile;
                        Log("校验通过：" + normRel + " (" + FormatSize(content.Length) + ", SHA1=" + ShortSha(item.RemoteSha) + ")");
                    }
                    _progress.Value = Math.Min(_progress.Maximum, _progress.Value + 1);
                }

                // 阶段 2：备份并事务化写入正式目录，中途任何异常自动全量回滚（含清单本身）
                Log("阶段 2/2：全部校验通过，开始备份并应用更新...");
                var newFilesMap = new Dictionary<string, string>(_localManifest.files, StringComparer.OrdinalIgnoreCase);
                string manifestPath = Path.Combine(_userDirFull, "rime-ice-manifest.json");
                string manifestTmp = manifestPath + ".tmp";
                var nextManifest = new ManifestData
                {
                    weasel_version = _localWeaselVer,
                    commit_sha = _remoteCommitSha,
                    commit_date = _remoteCommitDate,
                    commit_message = _remoteCommitMsg,
                    updated_at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    files = newFilesMap
                };

                try
                {
                    if (File.Exists(manifestPath))
                    {
                        string bakManifest = BackupFile(manifestPath, "rime-ice-manifest.json", backupDir);
                        backedUpTargets.Add(Tuple.Create(manifestPath, bakManifest));
                    }
                    else
                    {
                        newlyCreatedTargets.Add(manifestPath);
                    }

                    foreach (var item in targets)
                    {
                        string localPath, normRel;
                        if (!TryResolveSafeUserPath(item.Path, out localPath, out normRel) || IsProtectedNormalized(normRel))
                            throw new InvalidOperationException("写入阶段检测到非法或受保护路径：" + item.Path);

                        if (File.Exists(localPath))
                        {
                            string bakPath = BackupFile(localPath, normRel, backupDir);
                            backedUpTargets.Add(Tuple.Create(localPath, bakPath));
                        }
                        else if (item.Status != "移除")
                        {
                            newlyCreatedTargets.Add(localPath);
                        }

                        if (item.Status == "移除")
                        {
                            if (File.Exists(localPath)) File.Delete(localPath);
                            newFilesMap.Remove(normRel);
                            Log("已移除（已备份）：" + normRel);
                        }
                        else
                        {
                            string dir = Path.GetDirectoryName(localPath);
                            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            File.Copy(stagedFiles[normRel], localPath, true);
                            // 写入正式文件后二次校验实际落盘 SHA-1
                            string writtenSha = ComputeGitBlobSha1File(localPath);
                            if (!string.Equals(writtenSha, item.RemoteSha, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("正式文件落盘后 SHA-1 二次校验失败：" + normRel);
                            newFilesMap[normRel] = writtenSha;
                            Log("已写入并复验：" + normRel);
                        }
                        _progress.Value = Math.Min(_progress.Maximum, _progress.Value + 1);
                    }

                    File.WriteAllText(manifestTmp, _json.Serialize(nextManifest), new UTF8Encoding(false));
                    File.Copy(manifestTmp, manifestPath, true);
                    _localManifest = nextManifest;
                }
                catch (Exception applyEx)
                {
                    Log("写入阶段发生异常，正在自动回滚全部已修改文件与清单：" + applyEx.Message);
                    var rbErrors = RollbackApplied(backedUpTargets, newlyCreatedTargets);
                    if (rbErrors.Count == 0)
                        throw new Exception("应用更新失败，已完整回滚至更新前状态：" + applyEx.Message, applyEx);
                    throw new Exception("应用更新失败，且部分文件回滚未完成（请从 " + backupDir + " 手动恢复）：" + string.Join("; ", rbErrors), applyEx);
                }
                finally
                {
                    try { if (File.Exists(manifestTmp)) File.Delete(manifestTmp); } catch { }
                }

                Log("文件事务提交成功，正在等待小狼毫重新部署...");
                var deployRes = await RunDeployAsync(false);
                if (deployRes.Item1)
                {
                    _lblRimeIceStatus.Text = "雾凇拼音：本地 " + ShortSha(_localManifest.commit_sha) + "（热更新并部署成功）";
                    MessageBox.Show(
                        string.Format("热更新与部署均已成功完成！\n共更新 {0} 项，SHA-1 校验全部通过。\n旧文件已备份至：{1}", targets.Count, backupDir),
                        "热更新完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(
                        "词库文件已更新，但小狼毫自动部署失败：\n" + deployRes.Item2 + "\n\n请手动点击「重新部署」检查配置。",
                        "部署异常", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                Log("热更新中止：" + ex.Message);
                MessageBox.Show("热更新未完成（正式目录未受破坏或已回滚）：\n" + ex.Message, "更新中止", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
                _progress.Value = 0;
                _btnCompare.Enabled = true;
            }
        }

        private List<string> RollbackApplied(List<Tuple<string, string>> backedUpTargets, List<string> newlyCreatedTargets)
        {
            var errors = new List<string>();
            foreach (var created in newlyCreatedTargets)
            {
                try { if (File.Exists(created)) File.Delete(created); }
                catch (Exception ex) { errors.Add("删除新增文件失败 " + created + ": " + ex.Message); }
            }
            for (int i = backedUpTargets.Count - 1; i >= 0; i--)
            {
                try
                {
                    string dst = backedUpTargets[i].Item1;
                    string bak = backedUpTargets[i].Item2;
                    if (File.Exists(bak))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.Copy(bak, dst, true);
                    }
                }
                catch (Exception ex) { errors.Add("恢复备份失败 " + backedUpTargets[i].Item1 + ": " + ex.Message); }
            }
            return errors;
        }

        private string BackupFile(string localPath, string relPath, string backupDir)
        {
            string dst = Path.Combine(backupDir, relPath.Replace('/', '\\'));
            string dir = Path.GetDirectoryName(dst);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.Copy(localPath, dst, true);
            return dst;
        }

        private async Task<Tuple<bool, string>> RunDeployAsync(bool showPopup, string expectedSkinId = null)
        {
            string deployer = Path.Combine(_weaselDir, "WeaselDeployer.exe");
            if (!File.Exists(deployer))
            {
                string msg = "未找到 WeaselDeployer.exe：" + deployer;
                Log(msg);
                if (showPopup) MessageBox.Show(msg, "部署失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return Tuple.Create(false, msg);
            }

            try
            {
                Log("正在调用 WeaselDeployer.exe /deploy 并等待编译完成...");
                var res = await Task.Run(() =>
                {
                    var psi = new ProcessStartInfo(deployer, "/deploy")
                    {
                        WorkingDirectory = _weaselDir,
                        UseShellExecute = false
                    };
                    using (var proc = Process.Start(psi))
                    {
                        if (proc == null) return Tuple.Create(false, "无法启动 WeaselDeployer.exe 进程");
                        bool exited = proc.WaitForExit(120000);
                        if (!exited) return Tuple.Create(false, "部署等待超时（超过 120 秒）");
                        if (proc.ExitCode != 0) return Tuple.Create(false, "WeaselDeployer.exe 返回非零退出码：" + proc.ExitCode);
                        string buildDefault = Path.Combine(_userDirFull, "build", "default.yaml");
                        string buildWeasel = Path.Combine(_userDirFull, "build", "weasel.yaml");
                        string customWeasel = Path.Combine(_userDirFull, "weasel.custom.yaml");
                        if (!File.Exists(buildDefault) || !File.Exists(buildWeasel))
                            return Tuple.Create(false, "部署进程已退出，但未检测到 build\\default.yaml 或 build\\weasel.yaml 产物");
                        // librime 在 weasel.custom.yaml 内容未变化时会跳过重写 build\weasel.yaml，
                        // 因此仅在 build\weasel.yaml 明显旧于 weasel.custom.yaml 时才判定为未刷新
                        if (File.Exists(customWeasel) &&
                            File.GetLastWriteTimeUtc(buildWeasel) < File.GetLastWriteTimeUtc(customWeasel).AddSeconds(-2))
                            return Tuple.Create(false, "WeaselDeployer 已退出，但 build\\weasel.yaml 旧于 weasel.custom.yaml（可能被占用或配置语法异常）");
                        if (!string.IsNullOrEmpty(expectedSkinId))
                        {
                            string compiled = File.ReadAllText(buildWeasel, Encoding.UTF8);
                            if (compiled.IndexOf("color_scheme: " + expectedSkinId, StringComparison.OrdinalIgnoreCase) < 0)
                                return Tuple.Create(false, "build\\weasel.yaml 中未检测到目标皮肤 " + expectedSkinId + "，请检查是否有其他 custom 文件冲突");
                        }
                        return Tuple.Create(true, "部署退出码 0 且 build\\weasel.yaml 验收通过");
                    }
                });

                Log(res.Item1 ? "热部署成功（" + res.Item2 + "）。" : "热部署失败：" + res.Item2);
                if (showPopup)
                {
                    MessageBox.Show(
                        res.Item1 ? "小狼毫热部署已成功完成！" : "小狼毫热部署失败：\n" + res.Item2,
                        res.Item1 ? "部署成功" : "部署失败",
                        MessageBoxButtons.OK,
                        res.Item1 ? MessageBoxIcon.Information : MessageBoxIcon.Error);
                }
                return res;
            }
            catch (Exception ex)
            {
                Log("热部署异常：" + ex.Message);
                if (showPopup) MessageBox.Show("热部署异常：\n" + ex.Message, "部署失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return Tuple.Create(false, ex.Message);
            }
        }

        private void LoadPhrasesToUI()
        {
            _lvPhrases.Items.Clear();
            _phraseHeaderLines.Clear();
            _phraseExtraLines.Clear();
            string path = Path.Combine(_userDirFull, "custom_phrase.txt");
            if (!File.Exists(path)) return;

            try
            {
                bool seenEntry = false;
                foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    var trimmed = raw.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                    {
                        if (!seenEntry) _phraseHeaderLines.Add(raw);
                        else _phraseExtraLines.Add(raw);
                        continue;
                    }
                    var parts = raw.Split('\t');
                    if (parts.Length >= 2)
                    {
                        seenEntry = true;
                        var item = new ListViewItem(parts[0]);
                        item.SubItems.Add(parts[1]);
                        item.SubItems.Add(parts.Length >= 3 ? parts[2] : "1");
                        // 保留第 4 列及之后的附加字段
                        item.Tag = parts.Length > 3 ? string.Join("\t", parts.Skip(3)) : null;
                        _lvPhrases.Items.Add(item);
                    }
                    else
                    {
                        _phraseExtraLines.Add(raw);
                    }
                }
            }
            catch (Exception ex)
            {
                _phrasesLoadedOk = false;
                _btnSavePhrases.Enabled = false;
                Log("读取 custom_phrase.txt 失败（已禁用保存按钮以防覆盖原文件）：" + ex.Message);
            }
        }

        private void BtnAddPhrase_Click(object sender, EventArgs e)
        {
            string word = _txtPhraseWord.Text.Trim();
            string code = _txtPhraseCode.Text.Trim().ToLowerInvariant();
            string weight = _numPhraseWeight.Value.ToString();
            if (string.IsNullOrEmpty(word) || string.IsNullOrEmpty(code))
            {
                MessageBox.Show("请输入「首选词/字」和「拼音编码」。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var item = new ListViewItem(word);
            item.SubItems.Add(code);
            item.SubItems.Add(weight);
            _lvPhrases.Items.Add(item);
            _txtPhraseWord.Clear();
            _txtPhraseCode.Clear();
        }

        private void BtnDelPhrase_Click(object sender, EventArgs e)
        {
            foreach (ListViewItem item in _lvPhrases.SelectedItems)
                _lvPhrases.Items.Remove(item);
        }

        private async Task BtnSavePhrasesAsync()
        {
            if (!_phrasesLoadedOk)
            {
                MessageBox.Show("启动时读取 custom_phrase.txt 失败，为防止覆盖原文件已禁止保存。", "保护提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string path = Path.Combine(_userDirFull, "custom_phrase.txt");
            try
            {
                if (!Directory.Exists(_userDirFull)) Directory.CreateDirectory(_userDirFull);
                if (File.Exists(path)) File.Copy(path, path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bak", true);

                var sb = new StringBuilder();
                if (_phraseHeaderLines.Count > 0)
                {
                    foreach (var h in _phraseHeaderLines) sb.AppendLine(h);
                }
                else
                {
                    sb.AppendLine("# Rime 雾凇拼音 - 自定义首选词 / 短语置顶表");
                    sb.AppendLine("# 格式：候选词<Tab>拼音编码<Tab>权重（数字越大越靠前）");
                    sb.AppendLine();
                }

                foreach (ListViewItem item in _lvPhrases.Items)
                {
                    string line = item.SubItems[0].Text + "\t" + item.SubItems[1].Text + "\t" + item.SubItems[2].Text;
                    string extra = item.Tag as string;
                    if (!string.IsNullOrEmpty(extra))
                        line += "\t" + extra;
                    sb.AppendLine(line);
                }
                foreach (var exLine in _phraseExtraLines) sb.AppendLine(exLine);

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                File.Copy(tmp, path, true);
                File.Delete(tmp);

                Log("已保存 custom_phrase.txt（原文件已备份为 .bak），正在触发热部署...");
                await RunDeployAsync(true);
            }
            catch (Exception ex)
            {
                Log("保存 custom_phrase.txt 失败：" + ex.Message);
                MessageBox.Show("保存首选字失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BtnBackupMemory_Click(object sender, EventArgs e)
        {
            try
            {
                string rootDrive = Path.GetPathRoot(_userDirFull);
                string dst = Path.Combine(rootDrive, "Rime", "Sync", "memory-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
                Directory.CreateDirectory(dst);

                int userdbCount = 0;
                int copiedFiles = 0;
                foreach (var dir in Directory.GetDirectories(_userDirFull, "*.userdb"))
                {
                    int n = CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
                    if (n > 0) { userdbCount++; copiedFiles += n; }
                }
                foreach (var file in ProtectedExact)
                {
                    string src = Path.Combine(_userDirFull, file);
                    if (File.Exists(src))
                    {
                        File.Copy(src, Path.Combine(dst, file), true);
                        copiedFiles++;
                    }
                }

                if (copiedFiles == 0)
                {
                    try { Directory.Delete(dst, true); } catch { }
                    MessageBox.Show("当前用户目录中未找到任何离线记忆库或个人配置文件，未生成空备份。", "无需备份", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                bool serverRunning = Process.GetProcessesByName("WeaselServer").Length > 0;
                string note = serverRunning
                    ? "\n注意：备份时小狼毫服务正在运行（热拷贝），如需严格一致性快照建议先退出小狼毫或使用 Rime 同步功能。"
                    : "";

                if (userdbCount == 0)
                {
                    MessageBox.Show("已备份个人配置文件（共 " + copiedFiles + " 个文件）至：\n" + dst + "\n\n提示：当前尚未生成 *.userdb 离线学习库（首次中文打字上屏后才会生成）。", "备份完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show("已备份 " + userdbCount + " 个离线记忆库与个人配置（共 " + copiedFiles + " 个文件）至：\n" + dst + note, "备份成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("备份失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RefreshMemoryStatus()
        {
            try
            {
                string userdb = Path.Combine(_userDirFull, "rime_ice.userdb");
                if (Directory.Exists(userdb))
                {
                    var files = Directory.GetFiles(userdb, "*", SearchOption.AllDirectories);
                    bool hasDbData = files.Any(f =>
                        f.EndsWith(".ldb", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".sst", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".log", StringComparison.OrdinalIgnoreCase));
                    long bytes = files.Sum(f => new FileInfo(f).Length);
                    if (hasDbData && bytes > 0)
                        _lblMemoryStatus.Text = "离线记忆库 (rime_ice.userdb)：检测到数据文件 (" + files.Length + " 个，共 " + FormatSize(bytes) + ")";
                    else
                        _lblMemoryStatus.Text = "离线记忆库目录存在但暂无学习数据（中文打字上屏后自动写入）";
                }
                else
                {
                    _lblMemoryStatus.Text = "离线记忆库：尚未建立（首次中文输入上屏后自动生成）";
                }
            }
            catch (Exception ex)
            {
                _lblMemoryStatus.Text = "离线记忆库状态读取失败：" + ex.Message;
            }
        }

        private static int CopyDirectory(string src, string dst)
        {
            int count = 0;
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src))
            {
                File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
                count++;
            }
            foreach (var d in Directory.GetDirectories(src))
                count += CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
            return count;
        }

        private void ToggleScheduledPushTask(bool enable)
        {
            _settings.auto_push_enabled = enable;
            SaveUpdaterSettings();
            try
            {
                string taskName = "WeaselRimeIceAutoCheck";
                string args = enable
                    ? "/Create /F /TN \"" + taskName + "\" /SC HOURLY /MO 12 /TR \"\\\"" + Application.ExecutablePath + "\\\" --notify-check\""
                    : "/Delete /F /TN \"" + taskName + "\"";
                var psi = new ProcessStartInfo("schtasks.exe", args)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(10000);
                }
                Log(enable ? "已启用每 12 小时静默推送计划任务 (" + taskName + ")。" : "已关闭定时静默推送计划任务。");
            }
            catch (Exception ex)
            {
                Log("设置计划任务失败：" + ex.Message);
            }
        }

        private async Task RunSelfUpdateAsync()
        {
            if (_remoteFusion == null || string.IsNullOrEmpty(_remoteFusion.updater_url)) return;
            _btnSelfUpdate.Enabled = false;
            try
            {
                Log("正在下载融合版新版管理工具 v" + _remoteFusion.fusion_version + " ...");
                byte[] data = null;
                Exception lastErr = null;
                foreach (bool useProxy in new[] { false, true })
                {
                    try
                    {
                        using (var client = CreateClient(useProxy))
                        {
                            var resp = await client.GetAsync(_remoteFusion.updater_url);
                            resp.EnsureSuccessStatusCode();
                            data = await resp.Content.ReadAsByteArrayAsync();
                            break;
                        }
                    }
                    catch (Exception ex) { lastErr = ex; }
                }
                if (data == null) throw lastErr ?? new Exception("下载新版工具失败");

                if (string.IsNullOrEmpty(_remoteFusion.updater_sha256))
                    throw new InvalidDataException("远端清单缺少 updater_sha256 校验值，已拒绝升级。");

                string actualSha256;
                using (var sha = SHA256.Create())
                    actualSha256 = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();

                if (!string.Equals(actualSha256, _remoteFusion.updater_sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("新版工具 SHA-256 校验失败，已中止替换！");

                string curExe = Application.ExecutablePath;
                string tmpExe = Path.Combine(Path.GetTempPath(), "RimeIceUpdater_new.exe");
                string swapCmd = Path.Combine(Path.GetTempPath(), "RimeIceUpdater_swap.cmd");
                File.WriteAllBytes(tmpExe, data);

                string script =
                    "@echo off\r\n" +
                    "\"" + curExe + "\" --fx-stop >nul 2>&1\r\n" +
                    "set OK=0\r\n" +
                    "for /L %%i in (1,1,12) do (\r\n" +
                    "  ping 127.0.0.1 -n 2 >nul\r\n" +
                    "  copy /Y \"" + tmpExe + "\" \"" + curExe + "\" >nul 2>&1 && (set OK=1 & goto :copied)\r\n" +
                    ")\r\n" +
                    ":copied\r\n" +
                    "if \"%OK%\"==\"1\" (\r\n" +
                    "  del /F /Q \"" + tmpExe + "\" >nul 2>&1\r\n" +
                    "  start \"\" \"" + curExe + "\" --fx-daemon\r\n" +
                    "  start \"\" \"" + curExe + "\"\r\n" +
                    ") else (\r\n" +
                    "  start \"\" \"" + curExe + "\"\r\n" +
                    ")\r\n" +
                    "del /F /Q \"%~f0\" >nul 2>&1\r\n";
                File.WriteAllText(swapCmd, script, Encoding.Default);

                Log("SHA-256 校验通过！正在重启并切换至新版 v" + _remoteFusion.fusion_version + " ...");
                Process.Start(new ProcessStartInfo("cmd.exe", "/C \"" + swapCmd + "\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                });
                Application.Exit();
            }
            catch (Exception ex)
            {
                Log("自更新失败：" + ex.Message);
                MessageBox.Show("融合版工具自更新失败：\n" + ex.Message, "更新失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _btnSelfUpdate.Enabled = true;
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.00") + " MB";
        }

        // === TAB 3: 皮肤工坊（6 款内置精品皮肤 + 实时 GDI+ 预览 + 一键热部署） ===
        private void InitSkinTab(TabPage tabSkin)
        {
            tabSkin.BackColor = Color.FromArgb(245, 249, 250);
            tabSkin.Padding = new Padding(12);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterDistance = 260,
                FixedPanel = FixedPanel.Panel1
            };

            var lblList = new Label
            {
                Text = "选择输入法皮肤（内置 6 款）：",
                Dock = DockStyle.Top,
                Height = 28,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
                ForeColor = Color.FromArgb(24, 72, 86)
            };

            _lbSkins = new ListBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Microsoft YaHei UI", 10.5F),
                ItemHeight = 32,
                DrawMode = DrawMode.Normal,
                BorderStyle = BorderStyle.FixedSingle
            };
            foreach (var sk in _skins) _lbSkins.Items.Add(sk.Name);

            split.Panel1.Controls.Add(_lbSkins);
            split.Panel1.Controls.Add(lblList);

            var rightTop = new Panel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(8, 6, 8, 4) };
            _lblSkinDesc = new Label
            {
                Dock = DockStyle.Fill,
                Font = new Font("Microsoft YaHei UI", 9.5F),
                ForeColor = Color.FromArgb(40, 66, 74)
            };
            rightTop.Controls.Add(_lblSkinDesc);

            _pnlSkinPreview = new DoubleBufferedPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(26, 34, 42),
                BorderStyle = BorderStyle.FixedSingle
            };
            _pnlSkinPreview.Paint += PnlSkinPreview_Paint;

            var rightBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 128,
                BackColor = Color.White,
                Padding = new Padding(12, 8, 12, 8)
            };

            var lblFont = new Label { Text = "字号：", AutoSize = true, Location = new Point(12, 14) };
            _numFontPt = new NumericUpDown { Location = new Point(62, 10), Width = 64, Minimum = 10, Maximum = 20, Value = 13 };
            _numFontPt.ValueChanged += (s, e) => _pnlSkinPreview.Invalidate();

            var lblRadius = new Label { Text = "圆角：", AutoSize = true, Location = new Point(144, 14) };
            _numCornerRadius = new NumericUpDown { Location = new Point(194, 10), Width = 64, Minimum = 0, Maximum = 14, Value = 6 };
            _numCornerRadius.ValueChanged += (s, e) => _pnlSkinPreview.Invalidate();

            _chkHorizontal = new CheckBox
            {
                Text = "横向候选框布局",
                Checked = true,
                AutoSize = true,
                Location = new Point(280, 13)
            };
            _chkHorizontal.CheckedChanged += (s, e) => _pnlSkinPreview.Invalidate();

            _chkDynamicBackdrop = new CheckBox
            {
                Text = "启用 6 款皮肤动态艺术底板（实时动效跟随候选框）",
                Checked = _fxConfig.fx_enabled,
                AutoSize = true,
                Location = new Point(12, 42),
                ForeColor = Color.FromArgb(24, 72, 86),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold)
            };
            _chkDynamicBackdrop.CheckedChanged += (s, e) => _pnlSkinPreview.Invalidate();

            _chkTopDragon = new CheckBox
            {
                Text = "机甲核心顶部黑金炎龙特效",
                Checked = _fxConfig.dragon_enabled,
                AutoSize = true,
                Location = new Point(368, 42),
                ForeColor = Color.FromArgb(180, 96, 12),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold)
            };
            _chkTopDragon.CheckedChanged += (s, e) => _pnlSkinPreview.Invalidate();

            _btnApplySkin = MakeButton("应用当前皮肤并热部署生效", new Point(12, 76), new Size(220, 34), Color.FromArgb(32, 95, 112), Color.White);
            _btnApplySkin.Click += async (s, e) => await ApplySelectedSkinAsync();

            var lblNote = new Label
            {
                Text = "自动配置半透玻璃底色 + 启动轻量动态叠层服务（闲置 0% 占用）",
                AutoSize = true,
                Location = new Point(246, 84),
                ForeColor = Color.FromArgb(100, 118, 126),
                Font = new Font("Microsoft YaHei UI", 8.5F)
            };

            rightBottom.Controls.AddRange(new Control[]
            {
                lblFont, _numFontPt, lblRadius, _numCornerRadius, _chkHorizontal,
                _chkDynamicBackdrop, _chkTopDragon, _btnApplySkin, lblNote
            });

            split.Panel2.Controls.Add(_pnlSkinPreview);
            split.Panel2.Controls.Add(rightTop);
            split.Panel2.Controls.Add(rightBottom);

            tabSkin.Controls.Add(split);

            _skinAnimTimer = new Timer { Interval = 33 };
            _skinAnimTimer.Tick += (s, e) =>
            {
                if (_pnlSkinPreview != null && _pnlSkinPreview.Visible && this.WindowState != FormWindowState.Minimized)
                    _pnlSkinPreview.Invalidate();
            };
            _skinAnimTimer.Start();
            this.FormClosed += (s, e) =>
            {
                if (_skinAnimTimer != null)
                {
                    _skinAnimTimer.Stop();
                    _skinAnimTimer.Dispose();
                }
            };

            _lbSkins.SelectedIndexChanged += (s, e) =>
            {
                int idx = _lbSkins.SelectedIndex;
                if (idx >= 0 && idx < _skins.Count)
                {
                    _lblSkinDesc.Text = _skins[idx].Name + "\r\n" + _skins[idx].Desc;
                    _pnlSkinPreview.Invalidate();
                }
            };

            // 自动选中当前 weasel.custom.yaml 正在使用的皮肤
            int curIdx = DetectActiveSkinIndex();
            _lbSkins.SelectedIndex = curIdx;
        }

        private int DetectActiveSkinIndex()
        {
            try
            {
                string p = Path.Combine(_userDirFull, "weasel.custom.yaml");
                if (File.Exists(p))
                {
                    string text = File.ReadAllText(p, Encoding.UTF8);
                    for (int i = 0; i < _skins.Count; i++)
                    {
                        if (text.IndexOf("style/color_scheme: " + _skins[i].Id, StringComparison.OrdinalIgnoreCase) >= 0)
                            return i;
                    }
                }
            }
            catch { }
            return 0;
        }

        private void PnlSkinPreview_Paint(object sender, PaintEventArgs e)
        {
            int idx = _lbSkins.SelectedIndex;
            if (idx < 0 || idx >= _skins.Count) return;
            var sk = _skins[idx];
            RenderSkinPreviewGraphics(
                e.Graphics,
                _pnlSkinPreview.ClientRectangle,
                sk,
                (float)_numFontPt.Value,
                (int)_numCornerRadius.Value,
                _chkHorizontal.Checked,
                _chkDynamicBackdrop != null && _chkDynamicBackdrop.Checked,
                _chkTopDragon != null && _chkTopDragon.Checked,
                _skinAnimWatch.Elapsed.TotalSeconds);
        }

        private void RenderSkinPreviewGraphics(Graphics g, Rectangle canvasRect, SkinPreset sk, float pt, int radius, bool horiz, bool enableBackdrop, bool enableDragon, double animTime)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // 背景网格/氛围底板，浅色皮肤用浅灰底板，深色皮肤用暗色底板
            bool isLight = (sk.BackColor.R + sk.BackColor.G + sk.BackColor.B) > 480;
            using (var bgBrush = new LinearGradientBrush(
                canvasRect,
                isLight ? Color.FromArgb(228, 234, 240) : Color.FromArgb(14, 18, 26),
                isLight ? Color.FromArgb(208, 218, 228) : Color.FromArgb(24, 34, 46),
                45F))
            {
                g.FillRectangle(bgBrush, canvasRect);
            }

            string[] cands = new[] { "是", "输", "搜", "树", "龙" };
            bool hasDragon = enableDragon && string.Equals(sk.Id, "mecha_core", StringComparison.OrdinalIgnoreCase);

            using (var font = new Font("Microsoft YaHei", pt, GraphicsUnit.Point))
            {
                int boxW = horiz ? 518 : 210;
                int boxH = horiz ? (int)(pt * 4.9f + 30) : (int)(pt * 10.8f + 48);
                int x = Math.Max(16, (canvasRect.Width - boxW) / 2);
                int y = Math.Max(16, (canvasRect.Height - boxH) / 2 + (hasDragon ? 46 : 0));
                var boxRect = new Rectangle(x, y, boxW, boxH);

                // 多层霓虹外发光光晕特效
                for (int gStep = 4; gStep >= 1; gStep--)
                {
                    var glowRect = new Rectangle(x - gStep * 2, y - gStep * 2, boxW + gStep * 4, boxH + gStep * 4);
                    using (var gPath = CreateRoundedRect(glowRect, Math.Max(2, radius + gStep)))
                    using (var gBrush = new SolidBrush(Color.FromArgb(Math.Max(12, 36 - gStep * 7), sk.GlowColor)))
                    {
                        g.FillPath(gBrush, gPath);
                    }
                }

                // 动态艺术底板层（AI 定制原画 + 实时程序化动态光效）
                if (enableBackdrop)
                {
                    SkinFxRenderer.DrawDynamicBackdrop(g, boxRect, Math.Max(1, radius), sk.Id, animTime, 240);
                }

                // 主体轻透玻璃叠加与流光动态渐变外框
                using (var path = CreateRoundedRect(boxRect, Math.Max(1, radius)))
                using (var backBrush = new SolidBrush(enableBackdrop ? Color.FromArgb(52, sk.BackColor) : sk.BackColor))
                {
                    g.FillPath(backBrush, path);
                }
                SkinFxRenderer.DrawGradientBorder(g, boxRect, Math.Max(1, radius), sk.Id, animTime, 2.2f);

                // 编码行（清爽无框风格）
                int padX = 18, padY = 12;
                using (var preBrush = new SolidBrush(sk.PreeditColor))
                {
                    g.DrawString("s|", font, preBrush, x + padX, y + padY);
                }

                // 候选行（无选字方块，纯净高亮文字悬浮在动态底板上）
                float lineH = font.GetHeight(g);
                float curX = x + padX;
                float curY = y + padY + lineH + 10;

                for (int i = 0; i < cands.Length; i++)
                {
                    string lbl = sk.LabelFormat.Replace("%s", (i + 1).ToString());
                    string txt = cands[i];
                    SizeF szLbl = g.MeasureString(lbl, font);
                    SizeF szTxt = g.MeasureString(txt, font);
                    float itemW = szLbl.Width + szTxt.Width - 2;

                    if (i == 0)
                    {
                        using (var bL = new SolidBrush(sk.HiliteLabelColor))
                        using (var bT = new SolidBrush(sk.HiliteTextColor))
                        {
                            g.DrawString(lbl, font, bL, curX, curY);
                            g.DrawString(txt, font, bT, curX + szLbl.Width - 5, curY);
                        }
                    }
                    else
                    {
                        using (var bL = new SolidBrush(sk.LabelColor))
                        using (var bT = new SolidBrush(sk.CandTextColor))
                        {
                            g.DrawString(lbl, font, bL, curX, curY);
                            g.DrawString(txt, font, bT, curX + szLbl.Width - 5, curY);
                        }
                    }

                    if (horiz)
                        curX += itemW + 14;
                    else
                        curY += lineH + 8;
                }

                // 机甲核心顶部黑金炎龙叠层（精准盘踞于候选框顶边）
                if (hasDragon)
                {
                    var dragonRect = SkinFxRenderer.ComputeDragonBounds(boxRect);
                    SkinFxRenderer.DrawTopDragon(g, dragonRect, animTime);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0) { path.AddRectangle(bounds); return path; }
            int d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private async Task ApplySelectedSkinAsync()
        {
            int idx = _lbSkins.SelectedIndex;
            if (idx < 0 || idx >= _skins.Count) return;
            var sk = _skins[idx];

            _btnApplySkin.Enabled = false;
            try
            {
                if (!Directory.Exists(_userDirFull)) Directory.CreateDirectory(_userDirFull);
                string yamlPath = Path.Combine(_userDirFull, "weasel.custom.yaml");
                if (File.Exists(yamlPath))
                    File.Copy(yamlPath, yamlPath + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".bak", true);

                var sb = new StringBuilder();
                sb.AppendLine("# Weasel 小狼毫自定义外观配置（由「雾凇拼音皮肤工坊」生成，内置 6 款原创皮肤）");
                sb.AppendLine("patch:");
                sb.AppendLine("  show_notifications: true");
                sb.AppendLine("  show_notifications_time: 1200");
                sb.AppendLine("  global_ascii: false");
                sb.AppendLine();
                sb.AppendLine("  style/color_scheme: " + sk.Id);
                sb.AppendLine("  style/color_scheme_dark: " + sk.Id);
                sb.AppendLine("  style/font_face: \"Microsoft YaHei\"");
                sb.AppendLine("  style/label_font_face: \"Microsoft YaHei\"");
                sb.AppendLine("  style/comment_font_face: \"Microsoft YaHei\"");
                sb.AppendLine("  style/font_point: " + (int)_numFontPt.Value);
                sb.AppendLine("  style/label_font_point: " + (int)_numFontPt.Value);
                sb.AppendLine("  style/comment_font_point: " + Math.Max(9, (int)_numFontPt.Value - 2));
                sb.AppendLine("  style/horizontal: " + (_chkHorizontal.Checked ? "true" : "false"));
                sb.AppendLine("  style/inline_preedit: false");
                sb.AppendLine("  style/preedit_type: composition");
                sb.AppendLine("  style/label_format: \"" + sk.LabelFormat + "\"");
                sb.AppendLine("  style/mark_text: \"" + sk.MarkText + "\"");
                sb.AppendLine("  style/display_tray_icon: true");
                sb.AppendLine("  style/hover_type: none");
                sb.AppendLine("  style/paging_on_scroll: true");
                sb.AppendLine();
                bool useFx = _chkDynamicBackdrop != null && _chkDynamicBackdrop.Checked;
                _fxConfig.fx_enabled = useFx;
                _fxConfig.dragon_enabled = _chkTopDragon != null && _chkTopDragon.Checked;
                SaveSkinFxConfig();

                sb.AppendLine("  style/layout/align_type: center");
                sb.AppendLine("  style/layout/min_width: 300");
                sb.AppendLine("  style/layout/max_width: 0");
                sb.AppendLine("  style/layout/min_height: 0");
                sb.AppendLine("  style/layout/max_height: 0");
                sb.AppendLine("  style/layout/border_width: " + (useFx ? 0 : 2));
                sb.AppendLine("  style/layout/margin_x: 14");
                sb.AppendLine("  style/layout/margin_y: 10");
                sb.AppendLine("  style/layout/spacing: 10");
                sb.AppendLine("  style/layout/candidate_spacing: 12");
                sb.AppendLine("  style/layout/hilite_spacing: 5");
                sb.AppendLine("  style/layout/hilite_padding: 5");
                sb.AppendLine("  style/layout/corner_radius: " + (int)_numCornerRadius.Value);
                sb.AppendLine("  style/layout/round_corner: " + Math.Min(4, (int)_numCornerRadius.Value));
                sb.AppendLine("  style/layout/shadow_radius: " + (useFx ? 0 : 8));
                sb.AppendLine("  style/layout/shadow_offset_x: 0");
                sb.AppendLine("  style/layout/shadow_offset_y: 0");
                sb.AppendLine();

                foreach (var item in _skins)
                {
                    string block = item.YamlBlock;
                    if (useFx)
                    {
                        // 启用动态艺术底板时（严格锚定行首，绝不误改 hilited_back_color / candidate_back_color / hilited_candidate_back_color）：
                        // 1. 仅将整窗 back_color 设为轻透玻璃态 (0x38)
                        // 2. 仅将整窗 border_color / shadow_color 设为全透明
                        block = System.Text.RegularExpressions.Regex.Replace(
                            block,
                            @"(?m)^(\s*back_color:\s*0x)[0-9A-Fa-f]{2}([0-9A-Fa-f]{6})",
                            "${1}38${2}");
                        block = System.Text.RegularExpressions.Regex.Replace(
                            block,
                            @"(?m)^(\s*border_color:\s*)0x[0-9A-Fa-f]{8}",
                            "${1}0x00000000");
                        block = System.Text.RegularExpressions.Regex.Replace(
                            block,
                            @"(?m)^(\s*shadow_color:\s*)0x[0-9A-Fa-f]{8}",
                            "${1}0x00000000");
                    }
                    sb.AppendLine(block);
                    sb.AppendLine("    candidate_shadow_color: 0x00000000");
                    sb.AppendLine("    hilited_shadow_color: 0x00000000");
                    sb.AppendLine();
                }

                string tmp = yamlPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                File.Copy(tmp, yamlPath, true);
                File.Delete(tmp);

                SyncSkinFxDaemonAndAutostart(useFx || _fxConfig.dragon_enabled);
                Log("已切换皮肤为「" + sk.Name + "」，正在热部署生效...");
                await RunDeployAsync(true, sk.Id);
            }
            catch (Exception ex)
            {
                Log("应用皮肤失败：" + ex.Message);
                MessageBox.Show("应用皮肤失败：\n" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnApplySkin.Enabled = true;
            }
        }

        private static List<SkinPreset> BuildSkinPresets()
        {
            return new List<SkinPreset>
            {
                new SkinPreset
                {
                    Id = "quantum_holo",
                    Name = "1. 量子全息（星际虫洞动效）",
                    Desc = "深海量子虫洞艺术底板 + 青蓝紫流光渐变框 + 无框纯净亮青首选字。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(235, 8, 19, 30),
                    BorderColor = Color.FromArgb(255, 0, 240, 255),
                    GlowColor = Color.FromArgb(255, 0, 240, 255),
                    PreeditColor = Color.FromArgb(255, 160, 248, 255),
                    MarkColor = Color.FromArgb(255, 0, 240, 255),
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 80, 250, 255),
                    HiliteLabelColor = Color.FromArgb(255, 0, 240, 255),
                    CandTextColor = Color.FromArgb(255, 232, 242, 248),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 150, 212, 230),
                    YamlBlock =
@"  preset_color_schemes/quantum_holo:
    name: ""量子全息／Quantum Holo""
    author: ""Weasel-RimeIce""
    back_color: 0xEB1E1308
    border_color: 0xFFFFF000
    shadow_color: 0x55FFF000
    text_color: 0xFFFFF8A0
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFFFFFA50
    hilited_candidate_label_color: 0xFFFFF000
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFF8F2E8
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFFE6D496
    comment_text_color: 0xFFA8C0CC
    prevpage_color: 0xFFE6D496
    nextpage_color: 0xFFFFF000"
                },
                new SkinPreset
                {
                    Id = "cyber_overdrive",
                    Name = "2. 赛博超频（霓虹雨夜动效）",
                    Desc = "赛博雨夜都市天际线底板 + 品红紫青流光渐变框 + 无框纯净霓虹高亮字。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(238, 13, 10, 26),
                    BorderColor = Color.FromArgb(255, 255, 42, 133),
                    GlowColor = Color.FromArgb(255, 224, 32, 160),
                    PreeditColor = Color.FromArgb(255, 130, 240, 255),
                    MarkColor = Color.FromArgb(255, 255, 230, 0),
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 255, 118, 186),
                    HiliteLabelColor = Color.FromArgb(255, 255, 230, 96),
                    CandTextColor = Color.FromArgb(255, 244, 238, 248),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 212, 166, 232),
                    YamlBlock =
@"  preset_color_schemes/cyber_overdrive:
    name: ""赛博超频／Cyber Overdrive""
    author: ""Weasel-RimeIce""
    back_color: 0xEE1A0A0D
    border_color: 0xFF852AFF
    shadow_color: 0x55A020E0
    text_color: 0xFFFFF082
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFFBA76FF
    hilited_candidate_label_color: 0xFF60E6FF
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFF8EEF4
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFFE8A6D4
    comment_text_color: 0xFFB888B0
    prevpage_color: 0xFFE8A6D4
    nextpage_color: 0xFF852AFF"
                },
                new SkinPreset
                {
                    Id = "matrix_core",
                    Name = "3. 矩阵终端（数字代码雨动效）",
                    Desc = "翡翠数字神殿电路底板 + 荧光绿流光渐变框 + 无框纯净代码雨动效。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(240, 5, 17, 11),
                    BorderColor = Color.FromArgb(255, 0, 255, 136),
                    GlowColor = Color.FromArgb(255, 0, 204, 85),
                    PreeditColor = Color.FromArgb(255, 150, 255, 196),
                    MarkColor = Color.FromArgb(255, 0, 255, 136),
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 80, 255, 160),
                    HiliteLabelColor = Color.FromArgb(255, 160, 255, 110),
                    CandTextColor = Color.FromArgb(255, 226, 248, 232),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 128, 224, 162),
                    YamlBlock =
@"  preset_color_schemes/matrix_core:
    name: ""矩阵终端／Matrix Core""
    author: ""Weasel-RimeIce""
    back_color: 0xF00B1105
    border_color: 0xFF88FF00
    shadow_color: 0x5555CC00
    text_color: 0xFFC4FF96
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFFA0FF50
    hilited_candidate_label_color: 0xFF6EFFA0
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFE8F8E2
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFFA2E080
    comment_text_color: 0xFF84B074
    prevpage_color: 0xFFA2E080
    nextpage_color: 0xFF88FF00"
                },
                new SkinPreset
                {
                    Id = "mecha_core",
                    Name = "4. 机甲核心 · 黑金炎龙（龙魂动效）",
                    Desc = "顶部盘踞黑金熔岩机械神龙 + 炽金熔橙流光渐变框 + 无框纯净熔金高亮字。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(242, 18, 19, 22),
                    BorderColor = Color.FromArgb(255, 255, 158, 27),
                    GlowColor = Color.FromArgb(255, 224, 112, 16),
                    PreeditColor = Color.FromArgb(255, 255, 224, 160),
                    MarkColor = Color.FromArgb(255, 255, 196, 64),
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 255, 196, 68),
                    HiliteLabelColor = Color.FromArgb(255, 255, 166, 36),
                    CandTextColor = Color.FromArgb(255, 245, 242, 236),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 226, 184, 120),
                    YamlBlock =
@"  preset_color_schemes/mecha_core:
    name: ""机甲核心／Mecha Core""
    author: ""Weasel-RimeIce""
    back_color: 0xF2161312
    border_color: 0xFF1B9EFF
    shadow_color: 0x551070E0
    text_color: 0xFFA0E0FF
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFF44C4FF
    hilited_candidate_label_color: 0xFF24A6FF
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFECF2F5
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFF78B8E2
    comment_text_color: 0xFF8C9AA8
    prevpage_color: 0xFF78B8E2
    nextpage_color: 0xFF1B9EFF"
                },
                new SkinPreset
                {
                    Id = "redline_hud",
                    Name = "5. 星舰红警（曲速雷达动效）",
                    Desc = "星舰舰桥猩红超新星底板 + 猩红橙紫流光渐变框 + 无框纯净亮红高亮字。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(240, 19, 9, 12),
                    BorderColor = Color.FromArgb(255, 255, 46, 76),
                    GlowColor = Color.FromArgb(255, 224, 24, 56),
                    PreeditColor = Color.FromArgb(255, 255, 208, 218),
                    MarkColor = Color.FromArgb(255, 255, 240, 96),
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 255, 110, 130),
                    HiliteLabelColor = Color.FromArgb(255, 255, 220, 110),
                    CandTextColor = Color.FromArgb(255, 246, 238, 240),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 232, 148, 162),
                    YamlBlock =
@"  preset_color_schemes/redline_hud:
    name: ""星舰红警／Redline HUD""
    author: ""Weasel-RimeIce""
    back_color: 0xF00C0913
    border_color: 0xFF4C2EFF
    shadow_color: 0x553818E0
    text_color: 0xFFDACFFF
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFF826EFF
    hilited_candidate_label_color: 0xFF6EDCFF
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFF0EEF6
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFFA294E8
    comment_text_color: 0xFF988EA8
    prevpage_color: 0xFFA294E8
    nextpage_color: 0xFF4C2EFF"
                },
                new SkinPreset
                {
                    Id = "qinglv_liuli",
                    Name = "6. 青绿琉璃（千里江山动效）",
                    Desc = "千里江山青绿山水云海底板 + 冰翠鎏金流光渐变框 + 无框纯净冰白文字。",
                    MarkText = "",
                    LabelFormat = "%s.",
                    BackColor = Color.FromArgb(242, 32, 95, 112),
                    BorderColor = Color.FromArgb(255, 77, 150, 168),
                    GlowColor = Color.FromArgb(255, 40, 110, 130),
                    PreeditColor = Color.FromArgb(255, 232, 248, 252),
                    MarkColor = Color.White,
                    HiliteBackColor = Color.Transparent,
                    HiliteBorderColor = Color.Transparent,
                    HiliteTextColor = Color.FromArgb(255, 156, 252, 240),
                    HiliteLabelColor = Color.FromArgb(255, 248, 228, 164),
                    CandTextColor = Color.FromArgb(255, 242, 248, 250),
                    CandBorderColor = Color.Transparent,
                    LabelColor = Color.FromArgb(255, 206, 232, 238),
                    YamlBlock =
@"  preset_color_schemes/qinglv_liuli:
    name: ""青绿琉璃／Jade Mist""
    author: ""Weasel-RimeIce""
    back_color: 0xF2705F20
    border_color: 0xFFA8964D
    shadow_color: 0x44000000
    text_color: 0xFFFCF8E8
    hilited_text_color: 0xFFFFFFFF
    hilited_back_color: 0x00000000
    hilited_mark_color: 0x00000000
    hilited_candidate_text_color: 0xFFF0FC9C
    hilited_candidate_label_color: 0xFFA4E4F8
    hilited_candidate_back_color: 0x00000000
    hilited_candidate_border_color: 0x00000000
    hilited_candidate_shadow_color: 0x00000000
    candidate_text_color: 0xFFFAF8F2
    candidate_back_color: 0x00000000
    candidate_border_color: 0x00000000
    label_color: 0xFFEEE8CE
    comment_text_color: 0xFFD4C8A4
    prevpage_color: 0xFFE2D8B8
    nextpage_color: 0xFFF8F2E0"
                }
            };
        }
    }
}
