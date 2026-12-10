using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Services;

namespace AsanPrinterManager.UI
{
    /// <summary>
    /// Slim 2-Page WinForms Shell (1. 백업 | 2. 복원).
    /// Renders immediately (< 0.5s) before starting async printer scan & server probe on Shown.
    /// Integrates unattended AutoBugReportService notifications into the bottom status bar.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly AppRuntimeConfig _config;
        private readonly IReadOnlyPrinterProbe _probe;
        private readonly IPrinterRestoreGateway _gateway;
        private readonly ISpoolerController _spoolerController;
        private readonly IProcessRunner _processRunner;
        private readonly BackupService _backupService;
        private readonly RestoreService _restoreService;
        private readonly SpecialDeviceService _specialService;
        private readonly AutoBugReportService _bugReporter;
        private readonly IBackupStorageService _storageService;
        private readonly IExecutionLogger _logger;
        private readonly bool _autoStartScanOnShown;
        private readonly DisabledTooltipHelper _tooltipHelper;

        private Label _lblNetBadge;
        private AsanButton _btnRefresh;
        private Label _lblMetaPc;
        private Label _lblMetaOs;
        private Label _lblMetaIp;

        private AsanButton _btnTabBackup;
        private AsanButton _btnTabRestore;
        private Panel _pnlContentHost;
        private BackupPage _backupPage;
        private RestorePage _restorePage;

        private ProgressBar _progressBar;
        private Label _lblStatusText;
        private Panel _pnlBugNotice;
        private Label _lblBugNoticeText;
        private AsanButton _btnOpenBugFolder;
        private string _lastBugReportDir = string.Empty;

        private int _activePageIndex;
        private bool _isRefreshing;

        public int ActivePageIndex
        {
            get { return _activePageIndex; }
        }

        public BackupPage BackupPageControl
        {
            get { return _backupPage; }
        }

        public RestorePage RestorePageControl
        {
            get { return _restorePage; }
        }

        public bool IsBugNoticeVisible
        {
            get { return _pnlBugNotice != null && _pnlBugNotice.Visible; }
        }

        public string BugNoticeText
        {
            get { return _lblBugNoticeText != null ? _lblBugNoticeText.Text : string.Empty; }
        }

        public string NetworkBadgeText
        {
            get { return _lblNetBadge != null ? _lblNetBadge.Text : string.Empty; }
        }

        public MainForm(
            AppRuntimeConfig config,
            IReadOnlyPrinterProbe probe,
            IPrinterRestoreGateway gateway,
            ISpoolerController spoolerController,
            IProcessRunner processRunner,
            BackupService backupService,
            RestoreService restoreService,
            SpecialDeviceService specialService,
            AutoBugReportService bugReporter,
            IBackupStorageService storageService,
            IExecutionLogger logger,
            bool autoStartScanOnShown)
        {
            _config = config ?? new AppRuntimeConfig();
            _probe = probe;
            _gateway = gateway;
            _spoolerController = spoolerController;
            _processRunner = processRunner;
            _backupService = backupService;
            _restoreService = restoreService;
            _specialService = specialService;
            _bugReporter = bugReporter;
            _storageService = storageService;
            _logger = logger;
            _autoStartScanOnShown = autoStartScanOnShown;
            _tooltipHelper = new DisabledTooltipHelper();

            InitializeUi();
            WireEvents();
            SwitchPage(0);
        }

        private void InitializeUi()
        {
            Text = string.Format("Asan Printer Manager v{0}", _config.AppVersion);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1060, 720);
            MinimumSize = new Size(960, 640);
            BackColor = UiTheme.CanvasBg;
            Font = UiTheme.FontBody;
            KeyPreview = true;

            try
            {
                Icon = AsanSymbolHelper.CreateAppIcon();
            }
            catch
            {
            }

            // 1. Top Brand Header (52px)
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 52;
            pnlHeader.BackColor = UiTheme.HeaderBg;
            pnlHeader.Padding = new Padding(16, 6, 16, 6);

            PictureBox picLogo = new PictureBox();
            picLogo.Dock = DockStyle.Left;
            picLogo.Width = 40;
            picLogo.SizeMode = PictureBoxSizeMode.CenterImage;
            picLogo.Image = AsanSymbolHelper.CreateHeaderBitmap(36);

            Panel pnlTitleWrap = new Panel();
            pnlTitleWrap.Dock = DockStyle.Left;
            pnlTitleWrap.Width = 340;
            pnlTitleWrap.Padding = new Padding(10, 0, 0, 0);

            Label lblAppTitle = new Label();
            lblAppTitle.Dock = DockStyle.Top;
            lblAppTitle.Height = 24;
            lblAppTitle.Font = UiTheme.FontTitle;
            lblAppTitle.ForeColor = Color.White;
            lblAppTitle.Text = "Asan Printer Manager";

            Label lblAppSub = new Label();
            lblAppSub.Dock = DockStyle.Fill;
            lblAppSub.Font = UiTheme.FontSmall;
            lblAppSub.ForeColor = UiTheme.HeaderSubFg;
            lblAppSub.Text = string.Format("v{0} · Windows 10 / 11 프린터 이관 도구", _config.AppVersion);

            pnlTitleWrap.Controls.Add(lblAppSub);
            pnlTitleWrap.Controls.Add(lblAppTitle);

            FlowLayoutPanel flpHeaderRight = new FlowLayoutPanel();
            flpHeaderRight.Dock = DockStyle.Right;
            flpHeaderRight.AutoSize = true;
            flpHeaderRight.FlowDirection = FlowDirection.RightToLeft;
            flpHeaderRight.WrapContents = false;
            flpHeaderRight.Padding = new Padding(0, 5, 0, 0);

            _btnRefresh = new AsanButton();
            _btnRefresh.Text = "새로고침 (F5)";
            _btnRefresh.Variant = ButtonVariant.HeaderUtil;
            _btnRefresh.Size = new Size(112, 30);
            _btnRefresh.Margin = new Padding(8, 0, 0, 0);
            _btnRefresh.Click += async delegate(object s, EventArgs e) { await RefreshAllAsync(); };

            _lblNetBadge = new Label();
            _lblNetBadge.AutoSize = true;
            _lblNetBadge.MinimumSize = new Size(192, 30);
            _lblNetBadge.Padding = new Padding(12, 0, 12, 0);
            _lblNetBadge.BackColor = UiTheme.HeaderUtilBg;
            _lblNetBadge.ForeColor = Color.White;
            _lblNetBadge.Font = UiTheme.FontSmallBold;
            _lblNetBadge.TextAlign = ContentAlignment.MiddleCenter;
            _lblNetBadge.Text = "네트워크 확인 중";

            flpHeaderRight.Controls.Add(_btnRefresh);
            flpHeaderRight.Controls.Add(_lblNetBadge);

            pnlHeader.Controls.Add(flpHeaderRight);
            pnlHeader.Controls.Add(pnlTitleWrap);
            pnlHeader.Controls.Add(picLogo);

            // 2. Orange Accent Line (2px)
            Panel pnlOrangeLine = new Panel();
            pnlOrangeLine.Dock = DockStyle.Top;
            pnlOrangeLine.Height = 2;
            pnlOrangeLine.BackColor = UiTheme.AsanOrangeLine;

            // 3. Slim Meta Info Bar (28px)
            Panel pnlMeta = new Panel();
            pnlMeta.Dock = DockStyle.Top;
            pnlMeta.Height = 28;
            pnlMeta.BackColor = UiTheme.MetaBarBg;
            pnlMeta.Padding = new Padding(16, 0, 16, 0);

            FlowLayoutPanel flpMetaLeft = new FlowLayoutPanel();
            flpMetaLeft.Dock = DockStyle.Fill;
            flpMetaLeft.FlowDirection = FlowDirection.LeftToRight;
            flpMetaLeft.WrapContents = false;

            _lblMetaPc = new Label();
            _lblMetaPc.AutoSize = true;
            _lblMetaPc.Font = UiTheme.FontSmallBold;
            _lblMetaPc.ForeColor = UiTheme.InkPrimary;
            _lblMetaPc.Padding = new Padding(0, 6, 16, 0);
            _lblMetaPc.Text = "PC: " + Environment.MachineName;

            _lblMetaIp = new Label();
            _lblMetaIp.AutoSize = true;
            _lblMetaIp.Font = UiTheme.FontSmall;
            _lblMetaIp.ForeColor = UiTheme.InkSecondary;
            _lblMetaIp.Padding = new Padding(0, 6, 16, 0);
            _lblMetaIp.Text = "IP: 확인 중";

            _lblMetaOs = new Label();
            _lblMetaOs.AutoSize = true;
            _lblMetaOs.Font = UiTheme.FontSmall;
            _lblMetaOs.ForeColor = UiTheme.InkSecondary;
            _lblMetaOs.Padding = new Padding(0, 6, 0, 0);
            _lblMetaOs.Text = "OS: Windows 10 / 11";

            flpMetaLeft.Controls.Add(_lblMetaPc);
            flpMetaLeft.Controls.Add(_lblMetaIp);
            flpMetaLeft.Controls.Add(_lblMetaOs);
            pnlMeta.Controls.Add(flpMetaLeft);

            Panel pnlMetaBorder = new Panel();
            pnlMetaBorder.Dock = DockStyle.Top;
            pnlMetaBorder.Height = 1;
            pnlMetaBorder.BackColor = UiTheme.Border;

            // 4. 2-Page Tab Switcher Bar (42px)
            Panel pnlPageBar = new Panel();
            pnlPageBar.Dock = DockStyle.Top;
            pnlPageBar.Height = 42;
            pnlPageBar.BackColor = UiTheme.CanvasBg;
            pnlPageBar.Padding = new Padding(12, 8, 12, 0);

            FlowLayoutPanel flpTabs = new FlowLayoutPanel();
            flpTabs.Dock = DockStyle.Fill;
            flpTabs.FlowDirection = FlowDirection.LeftToRight;
            flpTabs.WrapContents = false;

            _btnTabBackup = new AsanButton();
            _btnTabBackup.Text = "1. 백업";
            _btnTabBackup.Variant = ButtonVariant.PageTab;
            _btnTabBackup.Size = new Size(164, 34);
            _btnTabBackup.Margin = new Padding(0, 0, 6, 0);
            _btnTabBackup.Click += delegate(object s, EventArgs e) { SwitchPage(0); };

            _btnTabRestore = new AsanButton();
            _btnTabRestore.Text = "2. 복원";
            _btnTabRestore.Variant = ButtonVariant.PageTab;
            _btnTabRestore.Size = new Size(164, 34);
            _btnTabRestore.Margin = new Padding(0, 0, 0, 0);
            _btnTabRestore.Click += delegate(object s, EventArgs e) { SwitchPage(1); };

            flpTabs.Controls.Add(_btnTabBackup);
            flpTabs.Controls.Add(_btnTabRestore);
            pnlPageBar.Controls.Add(flpTabs);

            // 5. Bottom Status Bar (36px) with Unattended AutoBugReport Notification
            Panel pnlStatusBorder = new Panel();
            pnlStatusBorder.Dock = DockStyle.Bottom;
            pnlStatusBorder.Height = 1;
            pnlStatusBorder.BackColor = UiTheme.Border;

            Panel pnlStatus = new Panel();
            pnlStatus.Dock = DockStyle.Bottom;
            pnlStatus.Height = 36;
            pnlStatus.BackColor = UiTheme.MetaBarBg;
            pnlStatus.Padding = new Padding(16, 4, 16, 4);

            _pnlBugNotice = new Panel();
            _pnlBugNotice.Dock = DockStyle.Right;
            _pnlBugNotice.Width = 286;
            _pnlBugNotice.BackColor = UiTheme.DangerBg;
            _pnlBugNotice.Padding = new Padding(8, 2, 4, 2);
            _pnlBugNotice.Visible = false;

            FlowLayoutPanel flpBugRight = new FlowLayoutPanel();
            flpBugRight.Dock = DockStyle.Right;
            flpBugRight.AutoSize = true;
            flpBugRight.FlowDirection = FlowDirection.RightToLeft;
            flpBugRight.WrapContents = false;

            _btnOpenBugFolder = new AsanButton();
            _btnOpenBugFolder.Text = "폴더 열기";
            _btnOpenBugFolder.Variant = ButtonVariant.Secondary;
            _btnOpenBugFolder.Size = new Size(80, 24);
            _btnOpenBugFolder.Click += OnOpenBugFolderClick;
            flpBugRight.Controls.Add(_btnOpenBugFolder);

            _lblBugNoticeText = new Label();
            _lblBugNoticeText.Dock = DockStyle.Fill;
            _lblBugNoticeText.Font = UiTheme.FontSmallBold;
            _lblBugNoticeText.ForeColor = UiTheme.DangerText;
            _lblBugNoticeText.TextAlign = ContentAlignment.MiddleLeft;
            _lblBugNoticeText.Text = "오류 로그 자동 백업됨";

            _pnlBugNotice.Controls.Add(_lblBugNoticeText);
            _pnlBugNotice.Controls.Add(flpBugRight);

            Panel pnlStatusLeft = new Panel();
            pnlStatusLeft.Dock = DockStyle.Fill;

            _progressBar = new ProgressBar();
            _progressBar.Dock = DockStyle.Left;
            _progressBar.Width = 110;
            _progressBar.Style = ProgressBarStyle.Marquee;
            _progressBar.MarqueeAnimationSpeed = 28;
            _progressBar.Visible = false;

            _lblStatusText = new Label();
            _lblStatusText.Dock = DockStyle.Fill;
            _lblStatusText.Font = UiTheme.FontSmall;
            _lblStatusText.ForeColor = UiTheme.InkSecondary;
            _lblStatusText.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatusText.Padding = new Padding(4, 0, 8, 0);
            _lblStatusText.AutoEllipsis = true;
            _lblStatusText.Text = "준비 완료";

            pnlStatusLeft.Controls.Add(_lblStatusText);
            pnlStatusLeft.Controls.Add(_progressBar);

            pnlStatus.Controls.Add(pnlStatusLeft);
            pnlStatus.Controls.Add(_pnlBugNotice);

            // 6. Page Content Host (2 Pages)
            _pnlContentHost = new Panel();
            _pnlContentHost.Dock = DockStyle.Fill;
            _pnlContentHost.BackColor = UiTheme.CanvasBg;

            _backupPage = new BackupPage(
                _backupService, _probe, _gateway, _processRunner, _specialService,
                _config, _bugReporter, _storageService, _tooltipHelper);

            _restorePage = new RestorePage(
                _backupService, _restoreService, _probe, _gateway, _processRunner, _specialService,
                _config, _bugReporter, _storageService, _tooltipHelper);

            _pnlContentHost.Controls.Add(_restorePage);
            _pnlContentHost.Controls.Add(_backupPage);

            Controls.Add(_pnlContentHost);
            Controls.Add(pnlPageBar);
            Controls.Add(pnlMetaBorder);
            Controls.Add(pnlMeta);
            Controls.Add(pnlOrangeLine);
            Controls.Add(pnlHeader);
            Controls.Add(pnlStatusBorder);
            Controls.Add(pnlStatus);
        }

        private void WireEvents()
        {
            _backupPage.StatusChanged += SetStatus;
            _restorePage.StatusChanged += SetStatus;
            _backupPage.BackupCompleted += OnBackupCompleted;

            if (_bugReporter != null)
            {
                _bugReporter.ReportSaved += OnAutoBugReportSaved;
            }

            Shown += OnMainFormShown;
            KeyDown += OnMainFormKeyDown;
            FormClosed += OnMainFormClosed;
        }

        public void SwitchPage(int index)
        {
            _activePageIndex = index == 1 ? 1 : 0;
            _btnTabBackup.IsToggled = (_activePageIndex == 0);
            _btnTabRestore.IsToggled = (_activePageIndex == 1);
            _backupPage.Visible = (_activePageIndex == 0);
            _restorePage.Visible = (_activePageIndex == 1);
        }

        private void OnMainFormShown(object sender, EventArgs e)
        {
            if (_autoStartScanOnShown)
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    Task unused = RefreshAllAsync();
                }));
            }
        }

        public async Task RefreshAllAsync()
        {
            if (_isRefreshing)
            {
                return;
            }
            _isRefreshing = true;
            _btnRefresh.Enabled = false;
            SetStatus("설치된 프린터 및 네트워크 상태를 비동기로 확인하는 중...", true);

            try
            {
                Task<BackupManifest> scanTask = Task.Run(delegate
                {
                    return _backupService.BuildReadOnlyManifest(DateTime.Now);
                });

                BackupManifest manifest = await scanTask;
                _backupPage.ApplyScanManifest(manifest);

                _lblMetaPc.Text = "PC: " + (string.IsNullOrWhiteSpace(manifest.SourceComputer) ? Environment.MachineName : manifest.SourceComputer);
                _lblMetaIp.Text = "IP: " + (string.IsNullOrWhiteSpace(manifest.SourceIP) ? "NO_IP" : manifest.SourceIP);
                _lblMetaOs.Text = "OS: " + (string.IsNullOrWhiteSpace(manifest.SourceOsName) ? "Windows" : manifest.SourceOsName);

                ServerProbeResult srvRes = await Task.Run(delegate
                {
                    return _storageService.ProbeServerStatus(manifest.SourceIP);
                });

                ApplyNetworkBadge(srvRes);
                _backupPage.ApplyServerProbeResult(srvRes);
                _restorePage.SetEnvironmentContext(
                    srvRes.ActiveServerBackupRoot,
                    manifest.SourceComputer,
                    manifest.SourceIP);

                await _restorePage.RefreshBackupCandidatesAsync();

                SetStatus(string.Format("스캔 완료: 물리 프린터 {0}대 · 가상/제외 {1}건",
                    manifest.Printers.Count,
                    manifest.ExcludedPrinters.Count), false);
            }
            catch (Exception ex)
            {
                SetStatus("초기화 스캔 중 오류가 발생했습니다. 로그가 자동 백업되었습니다.", false);
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("MainForm.RefreshAllAsync", ex, string.Empty);
                }
            }
            finally
            {
                _isRefreshing = false;
                _btnRefresh.Enabled = true;
            }
        }

        private void ApplyNetworkBadge(ServerProbeResult probe)
        {
            if (probe == null)
            {
                return;
            }
            _lblNetBadge.Text = probe.StatusText;
            switch (probe.State)
            {
                case NetworkConnectionState.ServerConnected:
                    _lblNetBadge.BackColor = UiTheme.OnlineBadgeBg;
                    _lblNetBadge.ForeColor = Color.White;
                    break;
                case NetworkConnectionState.IntranetServerUnreachable:
                    _lblNetBadge.BackColor = UiTheme.AsanOrange;
                    _lblNetBadge.ForeColor = Color.White;
                    break;
                default:
                    _lblNetBadge.BackColor = UiTheme.DangerBadge;
                    _lblNetBadge.ForeColor = Color.White;
                    break;
            }
        }

        private async void OnBackupCompleted(object sender, BackupCompletedEventArgs e)
        {
            await _restorePage.RefreshBackupCandidatesAsync();
        }

        private void OnAutoBugReportSaved(object sender, BugReportSavedEventArgs e)
        {
            if (IsDisposed || e == null)
            {
                return;
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<object, BugReportSavedEventArgs>(OnAutoBugReportSaved), sender, e);
                }
                catch
                {
                }
                return;
            }

            _lastBugReportDir = e.SavedDirectoryPath ?? string.Empty;
            _lblBugNoticeText.Text = e.SavedToServer
                ? "오류 로그 서버·로컬 자동 백업됨"
                : "오류 로그 자동 백업됨";
            _pnlBugNotice.Visible = true;
        }

        private void OnOpenBugFolderClick(object sender, EventArgs e)
        {
            string target = _lastBugReportDir;
            if (string.IsNullOrWhiteSpace(target) || !Directory.Exists(target))
            {
                target = _config.LocalAppDataLogsDirectory;
            }
            if (!string.IsNullOrWhiteSpace(target) && Directory.Exists(target))
            {
                try
                {
                    Process.Start("explorer.exe", target);
                }
                catch
                {
                }
            }
        }

        private void SetStatus(string message, bool isBusy)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string, bool>(SetStatus), message, isBusy);
                }
                catch
                {
                }
                return;
            }

            _lblStatusText.Text = message ?? string.Empty;
            _progressBar.Visible = isBusy;
            _lblStatusText.ForeColor = isBusy ? UiTheme.OkText : UiTheme.InkSecondary;
        }

        private async void OnMainFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                e.Handled = true;
                await RefreshAllAsync();
            }
            else if (e.Alt && e.KeyCode == Keys.D1)
            {
                e.Handled = true;
                SwitchPage(0);
            }
            else if (e.Alt && e.KeyCode == Keys.D2)
            {
                e.Handled = true;
                SwitchPage(1);
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_bugReporter != null)
            {
                _bugReporter.ReportSaved -= OnAutoBugReportSaved;
            }
            _tooltipHelper.Dispose();
        }
    }
}
