using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using AsanPrinterManager.Abstractions;
using AsanPrinterManager.Configuration;
using AsanPrinterManager.Models;
using AsanPrinterManager.Services;
using AsanPrinterManager.Utilities;

namespace AsanPrinterManager.UI
{
    public sealed class BackupCompletedEventArgs : EventArgs
    {
        public string PrimarySavedPath { get; set; }
        public BackupManifest Manifest { get; set; }
    }

    /// <summary>
    /// Page 1: Read-Only Printer Backup with physical-only table, collapsible 1-line excluded summary,
    /// quick local destination toggle chips (no dropdown), live @프린터백업_ preview, and conditional Zebra export button.
    /// </summary>
    public sealed class BackupPage : UserControl
    {
        private readonly BackupService _backupService;
        private readonly IReadOnlyPrinterProbe _probe;
        private readonly IPrinterRestoreGateway _gateway;
        private readonly IProcessRunner _processRunner;
        private readonly SpecialDeviceService _specialService;
        private readonly AppRuntimeConfig _config;
        private readonly AutoBugReportService _bugReporter;
        private readonly IBackupStorageService _storageService;
        private readonly DisabledTooltipHelper _tooltipHelper;

        private Label _lblTopSummary;
        private Label _lblReadOnlyPill;
        private AsanButton _btnSelectAll;
        private AsanButton _btnSelectNone;
        private DoubleBufferedDataGridView _grid;

        private Panel _pnlExcludedBar;
        private Label _lblExcludedSummary;
        private AsanButton _btnToggleExcluded;
        private ListBox _lstExcludedDetails;
        private Panel _pnlExcludedDrawer;

        private CheckBox _chkSaveServer;
        private CheckBox _chkSaveLocal;
        private AsanButton _btnChipDesktop;
        private AsanButton _btnChipC;
        private AsanButton _btnChipD;
        private AsanButton _btnChipCustom;
        private SingleLineEllipsisLabel _lblFolderPreview;
        private AsanButton _btnOpenDestFolder;

        private AsanButton _btnStartBackup;
        private AsanButton _btnZebraExportHelper;
        private Panel _pnlDestinationRow1;
        private Panel _pnlBottomBar;

        private BackupManifest _currentManifest;
        private ServerProbeResult _serverStatus;
        private string _selectedLocalRoot = string.Empty;
        private string _customLocalRoot = string.Empty;
        private string _activeQuickKey = "DESKTOP";
        private string _lastBackupFolderPath = string.Empty;
        private bool _isBusy;
        private bool _hasZebraDevice;

        public event EventHandler<BackupCompletedEventArgs> BackupCompleted;
        public event Action<string, bool> StatusChanged;

        public DoubleBufferedDataGridView Grid
        {
            get { return _grid; }
        }

        public string ExcludedSummaryText
        {
            get { return _lblExcludedSummary != null ? _lblExcludedSummary.Text : string.Empty; }
        }

        public bool IsZebraHelperVisible
        {
            get { return _btnZebraExportHelper != null && _btnZebraExportHelper.Visible; }
        }

        public string SelectedLocalRoot
        {
            get { return _selectedLocalRoot; }
        }

        public string FolderNamePreview
        {
            get { return _lblFolderPreview != null ? _lblFolderPreview.Text : string.Empty; }
        }

        public Label ReadOnlyBadgeLabel
        {
            get { return _lblReadOnlyPill; }
        }

        public bool IsExcludedDrawerVisible
        {
            get { return _pnlExcludedDrawer != null && _pnlExcludedDrawer.Visible; }
        }

        public IReadOnlyList<string> GetExcludedDetailItems()
        {
            List<string> items = new List<string>();
            if (_lstExcludedDetails != null)
            {
                for (int i = 0; i < _lstExcludedDetails.Items.Count; i++)
                {
                    items.Add(Convert.ToString(_lstExcludedDetails.Items[i]));
                }
            }
            return items;
        }

        public void ToggleExcludedDrawer()
        {
            OnToggleExcludedClick(this, EventArgs.Empty);
        }

        public BackupManifest CurrentScanManifest
        {
            get { return _currentManifest; }
        }

        public BackupPage(
            BackupService backupService,
            IReadOnlyPrinterProbe probe,
            IPrinterRestoreGateway gateway,
            IProcessRunner processRunner,
            SpecialDeviceService specialService,
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            IBackupStorageService storageService,
            DisabledTooltipHelper tooltipHelper)
        {
            _backupService = backupService;
            _probe = probe;
            _gateway = gateway;
            _processRunner = processRunner;
            _specialService = specialService;
            _config = config ?? new AppRuntimeConfig();
            _bugReporter = bugReporter;
            _storageService = storageService;
            _tooltipHelper = tooltipHelper ?? new DisabledTooltipHelper();
            _serverStatus = new ServerProbeResult();

            InitializeUi();
            InitializeQuickLocationDefaults();
            SyncActionButtons();
        }

        private void InitializeUi()
        {
            Dock = DockStyle.Fill;
            BackColor = UiTheme.CanvasBg;
            Padding = new Padding(12, 8, 12, 8);

            // Top Banner (42px white card + 4px left teal bar)
            Panel pnlBannerOuter = new Panel();
            pnlBannerOuter.Dock = DockStyle.Top;
            pnlBannerOuter.Height = 44;
            pnlBannerOuter.BackColor = UiTheme.Border;
            pnlBannerOuter.Padding = new Padding(1);
            pnlBannerOuter.Margin = new Padding(0, 0, 0, 8);

            Panel pnlBanner = new Panel();
            pnlBanner.Dock = DockStyle.Fill;
            pnlBanner.BackColor = UiTheme.CardBg;

            Panel pnlBar = new Panel();
            pnlBar.Dock = DockStyle.Left;
            pnlBar.Width = 4;
            pnlBar.BackColor = UiTheme.AsanGreen;

            Panel pnlBannerInner = new Panel();
            pnlBannerInner.Dock = DockStyle.Fill;
            pnlBannerInner.Padding = new Padding(10, 6, 10, 6);

            FlowLayoutPanel flpBannerRight = new FlowLayoutPanel();
            flpBannerRight.Dock = DockStyle.Right;
            flpBannerRight.AutoSize = true;
            flpBannerRight.FlowDirection = FlowDirection.RightToLeft;
            flpBannerRight.WrapContents = false;

            _btnSelectNone = new AsanButton();
            _btnSelectNone.Text = "선택 해제";
            _btnSelectNone.Variant = ButtonVariant.Secondary;
            _btnSelectNone.Size = new Size(84, 28);
            _btnSelectNone.Margin = new Padding(6, 0, 0, 0);
            _btnSelectNone.Click += delegate(object s, EventArgs e) { SetAllRowsChecked(false); };

            _btnSelectAll = new AsanButton();
            _btnSelectAll.Text = "전체 선택";
            _btnSelectAll.Variant = ButtonVariant.Secondary;
            _btnSelectAll.Size = new Size(84, 28);
            _btnSelectAll.Margin = new Padding(6, 0, 0, 0);
            _btnSelectAll.Click += delegate(object s, EventArgs e) { SetAllRowsChecked(true); };

            _lblReadOnlyPill = new Label();
            _lblReadOnlyPill.AutoSize = true;
            _lblReadOnlyPill.MinimumSize = new Size(0, 28);
            _lblReadOnlyPill.Padding = new Padding(12, 0, 12, 0);
            _lblReadOnlyPill.BackColor = UiTheme.OkBg;
            _lblReadOnlyPill.ForeColor = UiTheme.OkText;
            _lblReadOnlyPill.Font = UiTheme.FontSmallBold;
            _lblReadOnlyPill.TextAlign = ContentAlignment.MiddleCenter;
            _lblReadOnlyPill.Text = "Read-Only · 테스트 인쇄 없음";
            _lblReadOnlyPill.Margin = new Padding(0, 0, 0, 0);

            flpBannerRight.Controls.Add(_btnSelectNone);
            flpBannerRight.Controls.Add(_btnSelectAll);
            flpBannerRight.Controls.Add(_lblReadOnlyPill);

            _lblTopSummary = new SingleLineEllipsisLabel();
            _lblTopSummary.Dock = DockStyle.Fill;
            _lblTopSummary.Font = UiTheme.FontBodyBold;
            _lblTopSummary.ForeColor = UiTheme.InkPrimary;
            _lblTopSummary.BackColor = UiTheme.CardBg;
            _lblTopSummary.Padding = new Padding(0, 0, 8, 0);
            _lblTopSummary.Text = "물리 프린터 목록을 불러오는 중...";

            pnlBannerInner.Controls.Add(_lblTopSummary);
            pnlBannerInner.Controls.Add(flpBannerRight);
            pnlBanner.Controls.Add(pnlBannerInner);
            pnlBanner.Controls.Add(pnlBar);
            pnlBannerOuter.Controls.Add(pnlBanner);

            // Spacer
            Panel pnlSpacer1 = new Panel();
            pnlSpacer1.Dock = DockStyle.Top;
            pnlSpacer1.Height = 6;

            // Bottom Action Bar
            _pnlBottomBar = new Panel();
            _pnlBottomBar.Dock = DockStyle.Bottom;
            _pnlBottomBar.Height = 52;
            _pnlBottomBar.Padding = new Padding(0, 8, 0, 0);
            _tooltipHelper.AttachContainer(_pnlBottomBar);

            FlowLayoutPanel flpBottomRight = new FlowLayoutPanel();
            flpBottomRight.Dock = DockStyle.Right;
            flpBottomRight.AutoSize = true;
            flpBottomRight.FlowDirection = FlowDirection.RightToLeft;
            flpBottomRight.WrapContents = false;

            _btnZebraExportHelper = new AsanButton();
            _btnZebraExportHelper.Text = "Zebra 설정(.drx) 내보내기 도우미";
            _btnZebraExportHelper.Variant = ButtonVariant.SoftOrange;
            _btnZebraExportHelper.Size = new Size(236, 38);
            _btnZebraExportHelper.Margin = new Padding(0, 2, 0, 0);
            _btnZebraExportHelper.Visible = false;
            _btnZebraExportHelper.Click += OnOpenZebraExportHelperClick;

            flpBottomRight.Controls.Add(_btnZebraExportHelper);

            Panel pnlPrimaryWrap = new Panel();
            pnlPrimaryWrap.Dock = DockStyle.Left;
            pnlPrimaryWrap.Width = 260;

            _btnStartBackup = new AsanButton();
            _btnStartBackup.Text = "선택 프린터 백업 시작";
            _btnStartBackup.Variant = ButtonVariant.Primary;
            _btnStartBackup.Size = new Size(240, 40);
            _btnStartBackup.Location = new Point(0, 2);
            _btnStartBackup.Click += async delegate(object s, EventArgs e) { await ExecuteBackupAsync(); };
            pnlPrimaryWrap.Controls.Add(_btnStartBackup);

            _pnlBottomBar.Controls.Add(flpBottomRight);
            _pnlBottomBar.Controls.Add(pnlPrimaryWrap);

            // Quick Save Destination Card
            Panel pnlDestOuter = new Panel();
            pnlDestOuter.Dock = DockStyle.Bottom;
            pnlDestOuter.Height = 90;
            pnlDestOuter.BackColor = UiTheme.Border;
            pnlDestOuter.Padding = new Padding(1);

            Panel pnlDest = new Panel();
            pnlDest.Dock = DockStyle.Fill;
            pnlDest.BackColor = UiTheme.CardBg;
            pnlDest.Padding = new Padding(12, 8, 12, 8);

            _pnlDestinationRow1 = new Panel();
            _pnlDestinationRow1.Dock = DockStyle.Top;
            _pnlDestinationRow1.Height = 34;
            _tooltipHelper.AttachContainer(_pnlDestinationRow1);

            FlowLayoutPanel flpChips = new FlowLayoutPanel();
            flpChips.Dock = DockStyle.Fill;
            flpChips.FlowDirection = FlowDirection.LeftToRight;
            flpChips.WrapContents = false;

            _chkSaveServer = new CheckBox();
            _chkSaveServer.AutoSize = true;
            _chkSaveServer.MinimumSize = new Size(0, 28);
            _chkSaveServer.Margin = new Padding(0, 1, 14, 0);
            _chkSaveServer.Font = UiTheme.FontBodyBold;
            _chkSaveServer.ForeColor = UiTheme.InkPrimary;
            _chkSaveServer.Text = "서버 자동 백업";
            _chkSaveServer.CheckedChanged += delegate(object s, EventArgs e) { SyncActionButtons(); UpdateFolderPreviewLabel(); };

            _chkSaveLocal = new CheckBox();
            _chkSaveLocal.AutoSize = true;
            _chkSaveLocal.MinimumSize = new Size(0, 28);
            _chkSaveLocal.Margin = new Padding(0, 1, 8, 0);
            _chkSaveLocal.Font = UiTheme.FontBodyBold;
            _chkSaveLocal.ForeColor = UiTheme.InkPrimary;
            _chkSaveLocal.Text = "로컬 백업";
            _chkSaveLocal.Checked = true;
            _chkSaveLocal.CheckedChanged += delegate(object s, EventArgs e) { SyncActionButtons(); UpdateFolderPreviewLabel(); };

            _btnChipDesktop = new AsanButton();
            _btnChipDesktop.Text = "바탕화면";
            _btnChipDesktop.Variant = ButtonVariant.ToggleChip;
            _btnChipDesktop.Size = new Size(88, 28);
            _btnChipDesktop.Margin = new Padding(4, 1, 6, 0);
            _btnChipDesktop.Click += delegate(object s, EventArgs e) { SelectQuickLocation("DESKTOP"); };

            _btnChipC = new AsanButton();
            _btnChipC.Text = @"C:\";
            _btnChipC.Variant = ButtonVariant.ToggleChip;
            _btnChipC.Size = new Size(64, 28);
            _btnChipC.Margin = new Padding(0, 1, 6, 0);
            _btnChipC.Click += delegate(object s, EventArgs e) { SelectQuickLocation("C"); };

            _btnChipD = new AsanButton();
            _btnChipD.Text = @"D:\";
            _btnChipD.Variant = ButtonVariant.ToggleChip;
            _btnChipD.Size = new Size(64, 28);
            _btnChipD.Margin = new Padding(0, 1, 6, 0);
            _btnChipD.Click += delegate(object s, EventArgs e) { SelectQuickLocation("D"); };

            _btnChipCustom = new AsanButton();
            _btnChipCustom.Text = "직접 선택...";
            _btnChipCustom.Variant = ButtonVariant.ToggleChip;
            _btnChipCustom.Size = new Size(102, 28);
            _btnChipCustom.Margin = new Padding(0, 1, 0, 0);
            _btnChipCustom.Click += OnBrowseCustomFolderClick;

            flpChips.Controls.Add(_chkSaveServer);
            flpChips.Controls.Add(_chkSaveLocal);
            flpChips.Controls.Add(_btnChipDesktop);
            flpChips.Controls.Add(_btnChipC);
            flpChips.Controls.Add(_btnChipD);
            flpChips.Controls.Add(_btnChipCustom);
            _pnlDestinationRow1.Controls.Add(flpChips);

            Panel pnlDestRow2 = new Panel();
            pnlDestRow2.Dock = DockStyle.Fill;
            pnlDestRow2.Padding = new Padding(0, 4, 0, 0);

            FlowLayoutPanel flpOpenFolder = new FlowLayoutPanel();
            flpOpenFolder.Dock = DockStyle.Right;
            flpOpenFolder.AutoSize = true;
            flpOpenFolder.FlowDirection = FlowDirection.RightToLeft;
            flpOpenFolder.WrapContents = false;

            _btnOpenDestFolder = new AsanButton();
            _btnOpenDestFolder.Text = "폴더 열기";
            _btnOpenDestFolder.Variant = ButtonVariant.Secondary;
            _btnOpenDestFolder.Size = new Size(92, 28);
            _btnOpenDestFolder.Click += OnOpenDestFolderClick;
            flpOpenFolder.Controls.Add(_btnOpenDestFolder);

            _lblFolderPreview = new SingleLineEllipsisLabel();
            _lblFolderPreview.Dock = DockStyle.Fill;
            _lblFolderPreview.Font = UiTheme.FontSmall;
            _lblFolderPreview.ForeColor = UiTheme.InkSecondary;
            _lblFolderPreview.BackColor = UiTheme.CardBg;
            _lblFolderPreview.Padding = new Padding(0, 0, 10, 0);

            pnlDestRow2.Controls.Add(_lblFolderPreview);
            pnlDestRow2.Controls.Add(flpOpenFolder);

            pnlDest.Controls.Add(pnlDestRow2);
            pnlDest.Controls.Add(_pnlDestinationRow1);
            pnlDestOuter.Controls.Add(pnlDest);

            // Excluded/Virtual 1-line summary + collapsible drawer
            _pnlExcludedDrawer = new Panel();
            _pnlExcludedDrawer.Dock = DockStyle.Bottom;
            _pnlExcludedDrawer.Height = 104;
            _pnlExcludedDrawer.Visible = false;
            _pnlExcludedDrawer.Padding = new Padding(0, 4, 0, 6);

            Panel pnlExcludedBorder = new Panel();
            pnlExcludedBorder.Dock = DockStyle.Fill;
            pnlExcludedBorder.BackColor = UiTheme.Border;
            pnlExcludedBorder.Padding = new Padding(1);

            Panel pnlExcludedPad = new Panel();
            pnlExcludedPad.Dock = DockStyle.Fill;
            pnlExcludedPad.BackColor = UiTheme.RowAltBg;
            pnlExcludedPad.Padding = new Padding(8, 4, 8, 4);

            _lstExcludedDetails = new ListBox();
            _lstExcludedDetails.Dock = DockStyle.Fill;
            _lstExcludedDetails.Font = UiTheme.FontSmall;
            _lstExcludedDetails.BackColor = UiTheme.RowAltBg;
            _lstExcludedDetails.ForeColor = UiTheme.InkSecondary;
            _lstExcludedDetails.BorderStyle = BorderStyle.None;
            _lstExcludedDetails.IntegralHeight = false;
            _lstExcludedDetails.HorizontalScrollbar = true;

            pnlExcludedPad.Controls.Add(_lstExcludedDetails);
            pnlExcludedBorder.Controls.Add(pnlExcludedPad);
            _pnlExcludedDrawer.Controls.Add(pnlExcludedBorder);

            _pnlExcludedBar = new Panel();
            _pnlExcludedBar.Dock = DockStyle.Bottom;
            _pnlExcludedBar.Height = 32;
            _pnlExcludedBar.BackColor = UiTheme.RowAltBg;
            _pnlExcludedBar.Padding = new Padding(10, 2, 8, 2);
            _pnlExcludedBar.Click += OnToggleExcludedClick;

            FlowLayoutPanel flpExRight = new FlowLayoutPanel();
            flpExRight.Dock = DockStyle.Right;
            flpExRight.AutoSize = true;
            flpExRight.FlowDirection = FlowDirection.RightToLeft;
            flpExRight.WrapContents = false;

            _btnToggleExcluded = new AsanButton();
            _btnToggleExcluded.Text = "내역 보기";
            _btnToggleExcluded.Variant = ButtonVariant.Secondary;
            _btnToggleExcluded.Size = new Size(88, 24);
            _btnToggleExcluded.Margin = new Padding(0, 2, 0, 0);
            _btnToggleExcluded.Click += OnToggleExcludedClick;
            flpExRight.Controls.Add(_btnToggleExcluded);

            _lblExcludedSummary = new Label();
            _lblExcludedSummary.Dock = DockStyle.Fill;
            _lblExcludedSummary.Font = UiTheme.FontSmall;
            _lblExcludedSummary.ForeColor = UiTheme.InkMuted;
            _lblExcludedSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblExcludedSummary.Text = "가상/제외 0건";
            _lblExcludedSummary.Click += OnToggleExcludedClick;

            _pnlExcludedBar.Controls.Add(_lblExcludedSummary);
            _pnlExcludedBar.Controls.Add(flpExRight);

            Panel pnlSpacer2 = new Panel();
            pnlSpacer2.Dock = DockStyle.Bottom;
            pnlSpacer2.Height = 6;

            // Main Grid (Physical Printers Only)
            _grid = new DoubleBufferedDataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.CellContentClick += OnGridCellContentClick;
            _grid.CurrentCellDirtyStateChanged += OnGridDirtyStateChanged;

            DataGridViewCheckBoxColumn colSel = new DataGridViewCheckBoxColumn();
            colSel.Name = "Select";
            colSel.HeaderText = "선택";
            colSel.Width = 54;
            colSel.MinimumWidth = 54;
            colSel.Resizable = DataGridViewTriState.False;

            DataGridViewTextBoxColumn colTier = new DataGridViewTextBoxColumn();
            colTier.Name = "Tier";
            colTier.HeaderText = "등급";
            colTier.Width = 84;
            colTier.MinimumWidth = 72;
            colTier.ReadOnly = true;

            DataGridViewTextBoxColumn colName = new DataGridViewTextBoxColumn();
            colName.Name = "PrinterName";
            colName.HeaderText = "프린터명";
            colName.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colName.MinimumWidth = 200;
            colName.ReadOnly = true;

            DataGridViewTextBoxColumn colPort = new DataGridViewTextBoxColumn();
            colPort.Name = "Port";
            colPort.HeaderText = "포트 (표준 / WSD변환)";
            colPort.Width = 220;
            colPort.MinimumWidth = 150;
            colPort.ReadOnly = true;

            DataGridViewTextBoxColumn colStatus = new DataGridViewTextBoxColumn();
            colStatus.Name = "Status";
            colStatus.HeaderText = "상태";
            colStatus.Width = 138;
            colStatus.MinimumWidth = 110;
            colStatus.ReadOnly = true;

            _grid.Columns.AddRange(new DataGridViewColumn[] { colSel, colTier, colName, colPort, colStatus });

            Controls.Add(_grid);
            Controls.Add(pnlSpacer1);
            Controls.Add(pnlBannerOuter);
            Controls.Add(_pnlExcludedDrawer);
            Controls.Add(_pnlExcludedBar);
            Controls.Add(pnlSpacer2);
            Controls.Add(pnlDestOuter);
            Controls.Add(_pnlBottomBar);
        }

        private void InitializeQuickLocationDefaults()
        {
            IReadOnlyList<QuickLocalRootOption> roots = _storageService != null
                ? _storageService.GetQuickLocalRoots()
                : new List<QuickLocalRootOption>();

            bool dAvailable = false;
            string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            for (int i = 0; i < roots.Count; i++)
            {
                if (roots[i].Key == "DESKTOP" && !string.IsNullOrWhiteSpace(roots[i].RootPath))
                {
                    desktopPath = roots[i].RootPath;
                }
                if (roots[i].Key == "D")
                {
                    dAvailable = roots[i].IsAvailable;
                }
            }

            _btnChipD.Enabled = dAvailable;
            _tooltipHelper.SetReasonTip(
                _btnChipD,
                @"D:\ 드라이브 루트에 저장",
                @"이 PC에서 사용 가능한 D:\ 드라이브가 감지되지 않았습니다.");

            if (!string.IsNullOrWhiteSpace(desktopPath))
            {
                _selectedLocalRoot = desktopPath;
                _activeQuickKey = "DESKTOP";
            }
            else
            {
                _selectedLocalRoot = @"C:\";
                _activeQuickKey = "C";
            }
            UpdateChipStates();
            UpdateFolderPreviewLabel();
        }

        public bool SelectQuickLocation(string key)
        {
            if (string.Equals(key, "DESKTOP", StringComparison.OrdinalIgnoreCase))
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrWhiteSpace(desktop))
                {
                    _selectedLocalRoot = desktop;
                    _activeQuickKey = "DESKTOP";
                    _chkSaveLocal.Checked = true;
                    UpdateChipStates();
                    UpdateFolderPreviewLabel();
                    return true;
                }
                return false;
            }
            if (string.Equals(key, "C", StringComparison.OrdinalIgnoreCase))
            {
                _selectedLocalRoot = @"C:\";
                _activeQuickKey = "C";
                _chkSaveLocal.Checked = true;
                UpdateChipStates();
                UpdateFolderPreviewLabel();
                return true;
            }
            if (string.Equals(key, "D", StringComparison.OrdinalIgnoreCase))
            {
                if (!_btnChipD.Enabled)
                {
                    return false;
                }
                _selectedLocalRoot = @"D:\";
                _activeQuickKey = "D";
                _chkSaveLocal.Checked = true;
                UpdateChipStates();
                UpdateFolderPreviewLabel();
                return true;
            }
            if (string.Equals(key, "CUSTOM", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(_customLocalRoot))
            {
                _selectedLocalRoot = _customLocalRoot;
                _activeQuickKey = "CUSTOM";
                _chkSaveLocal.Checked = true;
                UpdateChipStates();
                UpdateFolderPreviewLabel();
                return true;
            }
            return false;
        }

        private void UpdateChipStates()
        {
            _btnChipDesktop.IsToggled = (_activeQuickKey == "DESKTOP");
            _btnChipC.IsToggled = (_activeQuickKey == "C");
            _btnChipD.IsToggled = (_activeQuickKey == "D");
            _btnChipCustom.IsToggled = (_activeQuickKey == "CUSTOM");
        }

        public void ApplyServerProbeResult(ServerProbeResult probeResult)
        {
            _serverStatus = probeResult ?? new ServerProbeResult();
            bool connected = _serverStatus.State == NetworkConnectionState.ServerConnected &&
                             !string.IsNullOrWhiteSpace(_serverStatus.ActiveServerBackupRoot);

            _chkSaveServer.Enabled = connected;
            _chkSaveServer.Checked = connected;
            if (!connected)
            {
                _chkSaveServer.ForeColor = UiTheme.DisabledFg;
            }
            else
            {
                _chkSaveServer.ForeColor = UiTheme.InkPrimary;
            }
            SyncActionButtons();
            UpdateFolderPreviewLabel();
        }

        public void ApplyScanManifest(BackupManifest manifest)
        {
            _currentManifest = manifest ?? new BackupManifest();
            _grid.Rows.Clear();
            _lstExcludedDetails.Items.Clear();

            int zebraCount = 0;
            int specialCount = 0;

            for (int i = 0; i < _currentManifest.Printers.Count; i++)
            {
                BackedUpPrinterItem item = _currentManifest.Printers[i];
                DeviceTier tier = item.GetDeviceTier();
                string tierText = "일반";
                if (tier == DeviceTier.SpecialSemiAuto)
                {
                    tierText = "Zebra";
                    zebraCount++;
                }
                else if (tier == DeviceTier.SpecialDisplayOnly)
                {
                    tierText = "특수";
                    specialCount++;
                }

                string portText = item.PortName;
                if (item.StandardPort != null && item.StandardPort.WasConvertedFromWsd)
                {
                    portText = string.Format("{0} (WSD→표준)", item.PortName);
                }

                string statusText = item.Default ? "정상 · 기본" : "정상";
                if (item.BackedUpWhileUsbOffline)
                {
                    statusText = "USB 오프라인";
                }
                else if (item.StandardPort != null && item.StandardPort.WasConvertedFromWsd)
                {
                    statusText = item.Default ? "WSD 변환 · 기본" : "WSD 변환";
                }

                int rowIdx = _grid.Rows.Add(true, tierText, item.Name, portText, statusText);
                DataGridViewRow row = _grid.Rows[rowIdx];
                row.Tag = item;

                if (tier == DeviceTier.SpecialSemiAuto)
                {
                    row.Cells[1].Style.BackColor = UiTheme.WarnBg;
                    row.Cells[1].Style.ForeColor = UiTheme.WarnText;
                    row.Cells[1].Style.Font = UiTheme.FontBodyBold;
                }
                else if (tier == DeviceTier.SpecialDisplayOnly)
                {
                    row.Cells[1].Style.BackColor = UiTheme.SpecialBg;
                    row.Cells[1].Style.ForeColor = UiTheme.SpecialText;
                    row.Cells[1].Style.Font = UiTheme.FontBodyBold;
                }
                else
                {
                    row.Cells[1].Style.BackColor = UiTheme.OkBg;
                    row.Cells[1].Style.ForeColor = UiTheme.OkText;
                    row.Cells[1].Style.Font = UiTheme.FontBodyBold;
                }

                if (item.StandardPort != null && item.StandardPort.WasConvertedFromWsd)
                {
                    row.Cells[3].Style.BackColor = UiTheme.InfoBg;
                    row.Cells[3].Style.ForeColor = UiTheme.InfoText;
                    row.Cells[3].ToolTipText = item.BackupReason;
                }
            }

            _hasZebraDevice = zebraCount > 0;
            _btnZebraExportHelper.Visible = _hasZebraDevice;

            _lblTopSummary.Text = string.Format(
                "물리 프린터 {0}대 감지됨 (Zebra {1} · 특수 {2})",
                _currentManifest.Printers.Count,
                zebraCount,
                specialCount);

            int exCount = _currentManifest.ExcludedPrinters.Count;
            _lblExcludedSummary.Text = exCount > 0
                ? string.Format("가상/제외 {0}건 · 클릭하여 상세 내역 확인", exCount)
                : "가상/제외 0건";
            _lblExcludedSummary.Cursor = exCount > 0 ? Cursors.Hand : Cursors.Default;
            if (_pnlExcludedBar != null)
            {
                _pnlExcludedBar.Cursor = exCount > 0 ? Cursors.Hand : Cursors.Default;
            }
            _tooltipHelper.SetControlTip(
                _lblExcludedSummary,
                exCount > 0 ? "클릭하여 제외된 프린터의 포트·드라이버·정확한 제외 사유를 확인합니다." : null);

            _btnToggleExcluded.Enabled = exCount > 0;
            if (exCount == 0 && _pnlExcludedDrawer.Visible)
            {
                _pnlExcludedDrawer.Visible = false;
                _btnToggleExcluded.Text = "내역 보기";
            }

            for (int i = 0; i < exCount; i++)
            {
                ExcludedPrinterRecord ex = _currentManifest.ExcludedPrinters[i];
                _lstExcludedDetails.Items.Add(FormatExcludedPrinterDetail(ex));
            }

            UpdateFolderPreviewLabel();
            SyncActionButtons();
        }

        public static string FormatExcludedPrinterDetail(ExcludedPrinterRecord ex)
        {
            if (ex == null)
            {
                return string.Empty;
            }
            string name = string.IsNullOrWhiteSpace(ex.PrinterName) ? "(이름 없음)" : ex.PrinterName.Trim();
            string port = string.IsNullOrWhiteSpace(ex.PortName) ? "-" : ex.PortName.Trim();
            string driver = string.IsNullOrWhiteSpace(ex.DriverName) ? "-" : ex.DriverName.Trim();
            string reason = !string.IsNullOrWhiteSpace(ex.ReasonDetail)
                ? ex.ReasonDetail.Trim()
                : (string.IsNullOrWhiteSpace(ex.ReasonCode) ? "제외됨" : ex.ReasonCode.Trim());
            return string.Format("{0} · 포트: {1} · 드라이버: {2} · 사유: {3}", name, port, driver, reason);
        }

        private void UpdateFolderPreviewLabel()
        {
            string pkgName = (_currentManifest != null && !string.IsNullOrWhiteSpace(_currentManifest.PackageFolderName))
                ? _currentManifest.PackageFolderName
                : NetworkAddressHelper.BuildTopSortedBackupFolderName(Environment.MachineName, "NO_IP", DateTime.Now);

            bool localActive = _chkSaveLocal.Checked && !string.IsNullOrWhiteSpace(_selectedLocalRoot);
            bool serverActive = _chkSaveServer.Enabled && _chkSaveServer.Checked &&
                                _serverStatus != null && !string.IsNullOrWhiteSpace(_serverStatus.ActiveServerBackupRoot);

            if (localActive && serverActive)
            {
                string localPreview = Path.Combine(_selectedLocalRoot, pkgName);
                string serverPreview = Path.Combine(_serverStatus.ActiveServerBackupRoot, pkgName);
                _lblFolderPreview.Text = "생성 예정: " + localPreview + " (서버 동시 저장)";
                string tip = "로컬: " + localPreview + Environment.NewLine + "서버: " + serverPreview;
                _lblFolderPreview.ToolTipTextCompat(tip);
                _tooltipHelper.SetControlTip(_lblFolderPreview, tip);
            }
            else if (localActive)
            {
                string preview = Path.Combine(_selectedLocalRoot, pkgName);
                _lblFolderPreview.Text = "생성 예정: " + preview;
                _lblFolderPreview.ToolTipTextCompat(preview);
                _tooltipHelper.SetControlTip(_lblFolderPreview, preview);
            }
            else if (serverActive)
            {
                string preview = Path.Combine(_serverStatus.ActiveServerBackupRoot, pkgName);
                _lblFolderPreview.Text = "서버 저장: " + preview;
                _lblFolderPreview.ToolTipTextCompat(preview);
                _tooltipHelper.SetControlTip(_lblFolderPreview, preview);
            }
            else
            {
                _lblFolderPreview.Text = "생성 예정: 저장 위치를 선택해 주세요";
                _lblFolderPreview.ToolTipTextCompat(string.Empty);
                _tooltipHelper.SetControlTip(_lblFolderPreview, null);
            }
        }

        public List<string> GetCheckedPrinterNames()
        {
            List<string> list = new List<string>();
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                bool isChecked = Convert.ToBoolean(_grid.Rows[i].Cells[0].Value);
                if (isChecked)
                {
                    BackedUpPrinterItem item = _grid.Rows[i].Tag as BackedUpPrinterItem;
                    if (item != null && !string.IsNullOrWhiteSpace(item.Name))
                    {
                        list.Add(item.Name);
                    }
                }
            }
            return list;
        }

        private void SetAllRowsChecked(bool value)
        {
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                _grid.Rows[i].Cells[0].Value = value;
            }
            SyncActionButtons();
        }

        private void OnGridDirtyStateChanged(object sender, EventArgs e)
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void OnGridCellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0)
            {
                BeginInvoke(new MethodInvoker(SyncActionButtons));
            }
        }

        private void OnToggleExcludedClick(object sender, EventArgs e)
        {
            if (_currentManifest == null || _currentManifest.ExcludedPrinters.Count == 0)
            {
                return;
            }
            _pnlExcludedDrawer.Visible = !_pnlExcludedDrawer.Visible;
            _btnToggleExcluded.Text = _pnlExcludedDrawer.Visible ? "내역 접기" : "내역 보기";
        }

        private void OnBrowseCustomFolderClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "백업 폴더(@프린터백업_...)를 저장할 위치를 선택하세요.";
                if (!string.IsNullOrWhiteSpace(_selectedLocalRoot) && Directory.Exists(_selectedLocalRoot))
                {
                    dlg.SelectedPath = _selectedLocalRoot;
                }
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    _customLocalRoot = dlg.SelectedPath;
                    _selectedLocalRoot = dlg.SelectedPath;
                    _activeQuickKey = "CUSTOM";
                    _chkSaveLocal.Checked = true;
                    UpdateChipStates();
                    UpdateFolderPreviewLabel();
                    SyncActionButtons();
                }
            }
        }

        private void OnOpenDestFolderClick(object sender, EventArgs e)
        {
            string target = !string.IsNullOrWhiteSpace(_lastBackupFolderPath) && Directory.Exists(_lastBackupFolderPath)
                ? _lastBackupFolderPath
                : _selectedLocalRoot;
            if (string.IsNullOrWhiteSpace(target) || !Directory.Exists(target))
            {
                target = _serverStatus != null ? _serverStatus.ActiveServerBackupRoot : string.Empty;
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

        private void OnOpenZebraExportHelperClick(object sender, EventArgs e)
        {
            BackedUpPrinterItem firstZebra = null;
            if (_currentManifest != null)
            {
                for (int i = 0; i < _currentManifest.Printers.Count; i++)
                {
                    if (_currentManifest.Printers[i].GetDeviceTier() == DeviceTier.SpecialSemiAuto)
                    {
                        firstZebra = _currentManifest.Printers[i];
                        break;
                    }
                }
            }

            string targetFolder = !string.IsNullOrWhiteSpace(_lastBackupFolderPath)
                ? Path.Combine(_lastBackupFolderPath, "ZebraSettings")
                : Path.Combine(
                    string.IsNullOrWhiteSpace(_selectedLocalRoot) ? _config.LocalBackupRoot : _selectedLocalRoot,
                    "ZebraSettings");

            ZebraWizardForm helper = ZebraWizardForm.CreateBackupExportHelper(
                firstZebra,
                _probe,
                _gateway,
                _processRunner,
                _specialService,
                _config,
                _bugReporter,
                targetFolder);
            SideWindowPositioner.PlaceBesideOwner(helper, FindForm());
            helper.Show(FindForm());
        }

        public async Task<BackupExecutionResult> ExecuteBackupAsync()
        {
            if (_isBusy || _currentManifest == null)
            {
                return null;
            }

            List<string> selectedNames = GetCheckedPrinterNames();
            if (selectedNames.Count == 0)
            {
                RaiseStatus("백업할 프린터를 1대 이상 선택해 주세요.", false);
                return null;
            }

            bool doServer = _chkSaveServer.Enabled && _chkSaveServer.Checked &&
                            _serverStatus != null && !string.IsNullOrWhiteSpace(_serverStatus.ActiveServerBackupRoot);
            bool doLocal = _chkSaveLocal.Checked && !string.IsNullOrWhiteSpace(_selectedLocalRoot);
            if (!doServer && !doLocal)
            {
                RaiseStatus("서버 또는 로컬 백업 위치를 선택해 주세요.", false);
                return null;
            }

            SetBusy(true);
            RaiseStatus("선택한 프린터 백업 패키지를 생성하는 중...", true);
            DateTime stamp = DateTime.Now;
            BackupExecutionResult primaryResult = null;

            try
            {
                if (doServer)
                {
                    string srvRoot = _serverStatus.ActiveServerBackupRoot;
                    primaryResult = await Task.Run(delegate
                    {
                        return _backupService.CreateBackupPackageFromManifest(
                            _currentManifest, selectedNames, srvRoot, stamp, null);
                    });
                    if (primaryResult != null && primaryResult.Success)
                    {
                        _lastBackupFolderPath = primaryResult.PackageDirectoryPath;
                    }
                }

                if (doLocal)
                {
                    string localRoot = _selectedLocalRoot;
                    BackupExecutionResult localRes = await Task.Run(delegate
                    {
                        return _backupService.CreateBackupPackageFromManifest(
                            _currentManifest, selectedNames, localRoot, stamp, null);
                    });
                    if (localRes != null && localRes.Success)
                    {
                        _lastBackupFolderPath = localRes.PackageDirectoryPath;
                        if (primaryResult == null)
                        {
                            primaryResult = localRes;
                        }
                    }
                }

                if (primaryResult != null && primaryResult.Success)
                {
                    RaiseStatus(string.Format("백업 완료: {0} ({1}대)",
                        primaryResult.PackageFolderName,
                        selectedNames.Count), false);

                    EventHandler<BackupCompletedEventArgs> evt = BackupCompleted;
                    if (evt != null)
                    {
                        BackupCompletedEventArgs args = new BackupCompletedEventArgs();
                        args.PrimarySavedPath = _lastBackupFolderPath;
                        args.Manifest = primaryResult.Manifest;
                        evt(this, args);
                    }
                }
            }
            catch (Exception ex)
            {
                RaiseStatus("백업 저장 중 오류가 발생했습니다. 로그가 자동 저장되었습니다.", false);
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("BackupPage.ExecuteBackupAsync", ex, _selectedLocalRoot);
                }
            }
            finally
            {
                SetBusy(false);
            }
            return primaryResult;
        }

        public void SetBusy(bool busy)
        {
            _isBusy = busy;
            SyncActionButtons();
        }

        private void SyncActionButtons()
        {
            int checkedCount = GetCheckedPrinterNames().Count;
            bool hasDest = (_chkSaveServer.Enabled && _chkSaveServer.Checked) ||
                           (_chkSaveLocal.Checked && !string.IsNullOrWhiteSpace(_selectedLocalRoot));

            _btnStartBackup.Enabled = !_isBusy && checkedCount > 0 && hasDest;
            string reason = string.Empty;
            if (_isBusy)
            {
                reason = "현재 작업이 진행 중입니다. 완료 후 다시 시도해 주세요.";
            }
            else if (checkedCount == 0)
            {
                reason = "목록에서 백업할 프린터를 1대 이상 체크해 주세요.";
            }
            else if (!hasDest)
            {
                reason = "서버 백업 또는 로컬 백업 위치를 선택해 주세요.";
            }
            _tooltipHelper.SetReasonTip(_btnStartBackup, "체크한 프린터를 Read-Only로 백업합니다.", reason);

            _btnSelectAll.Enabled = !_isBusy && _grid.Rows.Count > 0;
            _btnSelectNone.Enabled = !_isBusy && _grid.Rows.Count > 0;
            _btnZebraExportHelper.Enabled = !_isBusy && _hasZebraDevice;
        }

        private void RaiseStatus(string message, bool busy)
        {
            Action<string, bool> handler = StatusChanged;
            if (handler != null)
            {
                handler(message, busy);
            }
        }
    }

    internal static class LabelToolTipExtensions
    {
        public static void ToolTipTextCompat(this Label label, string text)
        {
            if (label != null)
            {
                label.AccessibleDescription = text;
            }
        }
    }
}
