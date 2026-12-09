using System;
using System.Collections.Generic;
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
    /// Page 2: 1-2 Click Bulk Printer Restore with auto-selected backups, all restorable printers checked by default,
    /// inline Zebra Step-by-Step Guide & Special Settings Display Card buttons, and SNMP/Bidi policy cleanup.
    /// </summary>
    public sealed class RestorePage : UserControl
    {
        private readonly BackupService _backupService;
        private readonly RestoreService _restoreService;
        private readonly IReadOnlyPrinterProbe _probe;
        private readonly IPrinterRestoreGateway _gateway;
        private readonly IProcessRunner _processRunner;
        private readonly SpecialDeviceService _specialService;
        private readonly AppRuntimeConfig _config;
        private readonly AutoBugReportService _bugReporter;
        private readonly IBackupStorageService _storageService;
        private readonly DisabledTooltipHelper _tooltipHelper;

        private Label _lblSourceBadge;
        private ComboBox _cboBackups;
        private AsanButton _btnBrowseOther;
        private AsanButton _btnRescanBackups;
        private Label _lblManifestMeta;

        private DoubleBufferedDataGridView _grid;
        private AsanButton _btnBulkRestore;
        private AsanButton _btnStandardPolicyCleanup;
        private Panel _pnlBottomBar;

        private BackupManifest _loadedManifest;
        private string _loadedPackagePath = string.Empty;
        private string _lastServerBackupRoot = string.Empty;
        private string _currentPcName = Environment.MachineName;
        private string _currentIp = string.Empty;
        private bool _isBusy;
        private bool _suppressComboEvent;

        public event Action<string, bool> StatusChanged;

        public DoubleBufferedDataGridView Grid
        {
            get { return _grid; }
        }

        public BackupManifest LoadedManifest
        {
            get { return _loadedManifest; }
        }

        public string LoadedPackagePath
        {
            get { return _loadedPackagePath; }
        }

        public RestorePage(
            BackupService backupService,
            RestoreService restoreService,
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
            _restoreService = restoreService;
            _probe = probe;
            _gateway = gateway;
            _processRunner = processRunner;
            _specialService = specialService;
            _config = config ?? new AppRuntimeConfig();
            _bugReporter = bugReporter;
            _storageService = storageService;
            _tooltipHelper = tooltipHelper ?? new DisabledTooltipHelper();

            InitializeUi();
            SyncActionButtons();
        }

        private void InitializeUi()
        {
            Dock = DockStyle.Fill;
            BackColor = UiTheme.CanvasBg;
            Padding = new Padding(12, 8, 12, 8);

            // Top Backup Selector Card
            Panel pnlSelectorOuter = new Panel();
            pnlSelectorOuter.Dock = DockStyle.Top;
            pnlSelectorOuter.Height = 76;
            pnlSelectorOuter.BackColor = UiTheme.Border;
            pnlSelectorOuter.Padding = new Padding(1);

            Panel pnlSelector = new Panel();
            pnlSelector.Dock = DockStyle.Fill;
            pnlSelector.BackColor = UiTheme.CardBg;
            pnlSelector.Padding = new Padding(12, 8, 12, 8);

            Panel pnlRow1 = new Panel();
            pnlRow1.Dock = DockStyle.Top;
            pnlRow1.Height = 32;

            Label lblTitle = new Label();
            lblTitle.Dock = DockStyle.Left;
            lblTitle.Width = 72;
            lblTitle.Font = UiTheme.FontBodyBold;
            lblTitle.ForeColor = UiTheme.InkPrimary;
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;
            lblTitle.Text = "백업 선택";

            _lblSourceBadge = new Label();
            _lblSourceBadge.Dock = DockStyle.Left;
            _lblSourceBadge.Width = 104;
            _lblSourceBadge.Font = UiTheme.FontSmallBold;
            _lblSourceBadge.BackColor = UiTheme.OkBg;
            _lblSourceBadge.ForeColor = UiTheme.OkText;
            _lblSourceBadge.TextAlign = ContentAlignment.MiddleCenter;
            _lblSourceBadge.Text = "자동 탐색";

            FlowLayoutPanel flpSelRight = new FlowLayoutPanel();
            flpSelRight.Dock = DockStyle.Right;
            flpSelRight.AutoSize = true;
            flpSelRight.FlowDirection = FlowDirection.RightToLeft;
            flpSelRight.WrapContents = false;

            _btnRescanBackups = new AsanButton();
            _btnRescanBackups.Text = "다시 탐색";
            _btnRescanBackups.Variant = ButtonVariant.Secondary;
            _btnRescanBackups.Size = new Size(88, 28);
            _btnRescanBackups.Margin = new Padding(6, 0, 0, 0);
            _btnRescanBackups.Click += async delegate(object s, EventArgs e) { await RefreshBackupCandidatesAsync(); };

            _btnBrowseOther = new AsanButton();
            _btnBrowseOther.Text = "다른 폴더 열기";
            _btnBrowseOther.Variant = ButtonVariant.SoftTeal;
            _btnBrowseOther.Size = new Size(116, 28);
            _btnBrowseOther.Margin = new Padding(8, 0, 0, 0);
            _btnBrowseOther.Click += OnBrowseOtherBackupClick;

            flpSelRight.Controls.Add(_btnRescanBackups);
            flpSelRight.Controls.Add(_btnBrowseOther);

            Panel pnlComboWrap = new Panel();
            pnlComboWrap.Dock = DockStyle.Fill;
            pnlComboWrap.Padding = new Padding(8, 2, 0, 0);

            _cboBackups = new ComboBox();
            _cboBackups.Dock = DockStyle.Fill;
            _cboBackups.DropDownStyle = ComboBoxStyle.DropDownList;
            _cboBackups.DropDownWidth = 540;
            _cboBackups.Font = UiTheme.FontBody;
            _cboBackups.SelectionChangeCommitted += async delegate(object s, EventArgs e) { await OnBackupComboCommittedAsync(); };
            pnlComboWrap.Controls.Add(_cboBackups);

            pnlRow1.Controls.Add(pnlComboWrap);
            pnlRow1.Controls.Add(_lblSourceBadge);
            pnlRow1.Controls.Add(lblTitle);
            pnlRow1.Controls.Add(flpSelRight);

            _lblManifestMeta = new Label();
            _lblManifestMeta.Dock = DockStyle.Fill;
            _lblManifestMeta.Font = UiTheme.FontSmall;
            _lblManifestMeta.ForeColor = UiTheme.InkSecondary;
            _lblManifestMeta.TextAlign = ContentAlignment.BottomLeft;
            _lblManifestMeta.AutoEllipsis = true;
            _lblManifestMeta.Text = "서버 및 로컬 백업(@프린터백업_*)을 자동 탐색하는 중...";

            pnlSelector.Controls.Add(_lblManifestMeta);
            pnlSelector.Controls.Add(pnlRow1);
            pnlSelectorOuter.Controls.Add(pnlSelector);

            Panel pnlSpacerTop = new Panel();
            pnlSpacerTop.Dock = DockStyle.Top;
            pnlSpacerTop.Height = 8;

            // Bottom Action Bar (1-2 Click Bulk Restore)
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

            _btnStandardPolicyCleanup = new AsanButton();
            _btnStandardPolicyCleanup.Text = "표준 설정(SNMP/양방향) 일괄 정리";
            _btnStandardPolicyCleanup.Variant = ButtonVariant.SoftOrange;
            _btnStandardPolicyCleanup.Size = new Size(242, 38);
            _btnStandardPolicyCleanup.Margin = new Padding(0, 2, 0, 0);
            _btnStandardPolicyCleanup.Click += async delegate(object s, EventArgs e) { await ExecuteStandardPolicyCleanupAsync(); };

            flpBottomRight.Controls.Add(_btnStandardPolicyCleanup);

            Panel pnlPrimaryWrap = new Panel();
            pnlPrimaryWrap.Dock = DockStyle.Left;
            pnlPrimaryWrap.Width = 260;

            _btnBulkRestore = new AsanButton();
            _btnBulkRestore.Text = "선택 프린터 일괄 복원";
            _btnBulkRestore.Variant = ButtonVariant.Primary;
            _btnBulkRestore.Size = new Size(240, 40);
            _btnBulkRestore.Location = new Point(0, 2);
            _btnBulkRestore.Click += async delegate(object s, EventArgs e) { await ExecuteSelectedRestoreAsync(); };
            pnlPrimaryWrap.Controls.Add(_btnBulkRestore);

            _pnlBottomBar.Controls.Add(flpBottomRight);
            _pnlBottomBar.Controls.Add(pnlPrimaryWrap);

            // Restore Grid
            _grid = new DoubleBufferedDataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.CurrentCellDirtyStateChanged += OnGridDirtyStateChanged;
            _grid.CellContentClick += OnGridCellContentClick;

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
            colName.MinimumWidth = 180;
            colName.ReadOnly = true;

            DataGridViewTextBoxColumn colPort = new DataGridViewTextBoxColumn();
            colPort.Name = "Port";
            colPort.HeaderText = "포트";
            colPort.Width = 175;
            colPort.MinimumWidth = 130;
            colPort.ReadOnly = true;

            DataGridViewTextBoxColumn colState = new DataGridViewTextBoxColumn();
            colState.Name = "RestoreState";
            colState.HeaderText = "복원 상태";
            colState.Width = 140;
            colState.MinimumWidth = 110;
            colState.ReadOnly = true;

            DataGridViewButtonColumn colGuide = new DataGridViewButtonColumn();
            colGuide.Name = "GuideAction";
            colGuide.HeaderText = "가이드 / 설정";
            colGuide.Width = 122;
            colGuide.MinimumWidth = 110;
            colGuide.UseColumnTextForButtonValue = false;
            colGuide.FlatStyle = FlatStyle.Flat;

            _grid.Columns.AddRange(new DataGridViewColumn[] { colSel, colTier, colName, colPort, colState, colGuide });

            Controls.Add(_grid);
            Controls.Add(pnlSpacerTop);
            Controls.Add(pnlSelectorOuter);
            Controls.Add(_pnlBottomBar);
        }

        public void SetEnvironmentContext(string serverBackupRoot, string pcName, string primaryIp)
        {
            _lastServerBackupRoot = serverBackupRoot ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(pcName))
            {
                _currentPcName = pcName;
            }
            _currentIp = primaryIp ?? string.Empty;
        }

        public async Task RefreshBackupCandidatesAsync()
        {
            if (_storageService == null)
            {
                return;
            }

            string srvRoot = _lastServerBackupRoot;
            string pc = _currentPcName;
            string ip = _currentIp;

            IReadOnlyList<BackupPackageCandidate> candidates = await Task.Run(delegate
            {
                return _storageService.DiscoverBackupPackages(srvRoot, pc, ip, null);
            });

            PopulateCandidateCombo(candidates);
            if (_cboBackups.Items.Count > 0)
            {
                BackupPackageCandidate top = _cboBackups.SelectedItem as BackupPackageCandidate;
                if (top != null)
                {
                    await LoadBackupPathAsync(top.FullPath, top.IsServer && top.IsExactPcMatch ? "서버 최신 일치" : (top.IsServer ? "서버 백업" : "로컬 자동 탐색"));
                }
            }
            else
            {
                _lblSourceBadge.Text = "백업 없음";
                _lblSourceBadge.BackColor = UiTheme.WarnBg;
                _lblSourceBadge.ForeColor = UiTheme.WarnText;
                _lblManifestMeta.Text = "자동 탐색된 백업이 없습니다. [다른 폴더 열기]로 백업 폴더나 .zip을 선택하세요.";
                _grid.Rows.Clear();
                _loadedManifest = null;
                SyncActionButtons();
            }
        }

        private void PopulateCandidateCombo(IReadOnlyList<BackupPackageCandidate> candidates)
        {
            _suppressComboEvent = true;
            try
            {
                _cboBackups.Items.Clear();
                if (candidates != null)
                {
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        _cboBackups.Items.Add(candidates[i]);
                    }
                }
                if (_cboBackups.Items.Count > 0)
                {
                    _cboBackups.SelectedIndex = 0;
                }
            }
            finally
            {
                _suppressComboEvent = false;
            }
        }

        public async Task LoadBackupPathAsync(string packageOrZipPath, string badgeLabel)
        {
            if (string.IsNullOrWhiteSpace(packageOrZipPath))
            {
                return;
            }
            try
            {
                BackupManifest manifest = await Task.Run(delegate
                {
                    return _backupService.LoadBackupManifest(packageOrZipPath);
                });
                LoadBackupManifestForDisplay(manifest, packageOrZipPath, badgeLabel);
            }
            catch (Exception ex)
            {
                RaiseStatus("백업 파일 읽기 실패: " + ex.Message, false);
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("RestorePage.LoadBackupPathAsync", ex, packageOrZipPath);
                }
            }
        }

        public void LoadBackupManifestForDisplay(BackupManifest manifest, string packagePath, string badgeLabel)
        {
            _loadedManifest = manifest ?? new BackupManifest();
            _loadedPackagePath = packagePath ?? string.Empty;

            _lblSourceBadge.Text = string.IsNullOrWhiteSpace(badgeLabel) ? "백업 로드됨" : badgeLabel;
            _lblSourceBadge.BackColor = UiTheme.OkBg;
            _lblSourceBadge.ForeColor = UiTheme.OkText;

            _lblManifestMeta.Text = string.Format(
                "원본 PC: {0}  |  IP: {1}  |  OS: {2}  |  시각: {3}  |  복원 가능 {4}대",
                string.IsNullOrWhiteSpace(_loadedManifest.SourceComputer) ? "-" : _loadedManifest.SourceComputer,
                string.IsNullOrWhiteSpace(_loadedManifest.SourceIP) ? "-" : _loadedManifest.SourceIP,
                string.IsNullOrWhiteSpace(_loadedManifest.SourceOsName) ? "Windows" : _loadedManifest.SourceOsName,
                string.IsNullOrWhiteSpace(_loadedManifest.ExportedAt) ? "-" : _loadedManifest.ExportedAt,
                _loadedManifest.Printers.Count);

            _grid.Rows.Clear();
            for (int i = 0; i < _loadedManifest.Printers.Count; i++)
            {
                BackedUpPrinterItem item = _loadedManifest.Printers[i];
                DeviceTier tier = item.GetDeviceTier();
                string tierText = "일반";
                string stateText = "자동 복원 대기";
                string actionText = "자동 복원";

                if (tier == DeviceTier.SpecialSemiAuto)
                {
                    tierText = "Zebra";
                    stateText = "반자동 안내";
                    actionText = "단계별 가이드";
                }
                else if (tier == DeviceTier.SpecialDisplayOnly)
                {
                    tierText = "특수";
                    stateText = "Display 전용";
                    actionText = "기본 설정 보기";
                }

                // Required by spec: ALL restorable printers default checkbox = True
                int rowIdx = _grid.Rows.Add(true, tierText, item.Name, item.PortName, stateText, actionText);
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
            }

            SyncActionButtons();
        }

        private async Task OnBackupComboCommittedAsync()
        {
            if (_suppressComboEvent)
            {
                return;
            }
            BackupPackageCandidate cand = _cboBackups.SelectedItem as BackupPackageCandidate;
            if (cand != null)
            {
                string label = cand.IsServer && cand.IsExactPcMatch
                    ? "서버 최신 일치"
                    : (cand.IsServer ? "서버 백업" : "로컬 백업");
                await LoadBackupPathAsync(cand.FullPath, label);
            }
        }

        private async void OnBrowseOtherBackupClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "@프린터백업_... 폴더 또는 PrinterBackup.json이 들어 있는 폴더를 선택하세요.";
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    await LoadBackupPathAsync(dlg.SelectedPath, "사용자 선택");
                }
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

        public async Task<RestoreBatchResult> ExecuteSelectedRestoreAsync()
        {
            if (_isBusy || _loadedManifest == null)
            {
                return null;
            }

            List<string> selected = GetCheckedPrinterNames();
            if (selected.Count == 0)
            {
                RaiseStatus("복원할 프린터를 1대 이상 선택해 주세요.", false);
                return null;
            }

            SetBusy(true);
            RaiseStatus("선택한 프린터 일괄 복원 및 표준 정책(SNMP/양방향) 적용 중...", true);

            RestoreOptions opts = new RestoreOptions();
            opts.BackupPackagePath = _loadedPackagePath;
            opts.RestoreDefaultPrinter = true;
            for (int i = 0; i < selected.Count; i++)
            {
                opts.SelectedPrinterNames.Add(selected[i]);
            }

            RestoreBatchResult result = null;
            try
            {
                result = await Task.Run(delegate
                {
                    return _restoreService.ExecuteRestore(_loadedManifest, opts);
                });

                ApplyRestoreBatchResultsToGrid(result);
                OpenSpecialFormsForBatch(result);

                RaiseStatus(string.Format(
                    "복원 완료: 일반 {0}대 성공 · 실패 {1}대 · Zebra {2} · 특수카드 {3}",
                    result.RestoredStandardCount,
                    result.FailedStandardCount,
                    result.SemiAutoPlans.Count,
                    result.DisplayOnlyCards.Count), false);
            }
            catch (Exception ex)
            {
                RaiseStatus("일괄 복원 중 오류가 발생했습니다. 로그가 자동 저장되었습니다.", false);
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("RestorePage.ExecuteSelectedRestoreAsync", ex, _loadedPackagePath);
                }
            }
            finally
            {
                SetBusy(false);
            }
            return result;
        }

        private async Task ExecuteStandardPolicyCleanupAsync()
        {
            if (_isBusy || _probe == null)
            {
                return;
            }

            SetBusy(true);
            RaiseStatus("설치된 일반 프린터의 SNMP/양방향 설정을 일괄 정리하는 중...", true);
            try
            {
                RestoreBatchResult res = await Task.Run(delegate
                {
                    return _restoreService.ApplyStandardPoliciesToInstalledPrinters(_probe, 10000);
                });

                if (res.Success)
                {
                    RaiseStatus(string.Format("표준 설정 일괄 정리 완료: 일반 프린터 {0}대 반영", res.RestoredStandardCount), false);
                }
                else
                {
                    RaiseStatus("표준 설정 일괄 정리 중 일부 오류가 발생했습니다.", false);
                }
            }
            catch (Exception ex)
            {
                RaiseStatus("표준 설정 일괄 정리 중 예외가 발생했습니다.", false);
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("RestorePage.ExecuteStandardPolicyCleanupAsync", ex, string.Empty);
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ApplyRestoreBatchResultsToGrid(RestoreBatchResult batch)
        {
            if (batch == null)
            {
                return;
            }

            Dictionary<string, RestoreItemResult> byName =
                new Dictionary<string, RestoreItemResult>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < batch.ItemResults.Count; i++)
            {
                RestoreItemResult r = batch.ItemResults[i];
                if (r != null && !string.IsNullOrWhiteSpace(r.PrinterName))
                {
                    byName[r.PrinterName] = r;
                }
            }

            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                BackedUpPrinterItem item = _grid.Rows[i].Tag as BackedUpPrinterItem;
                if (item == null)
                {
                    continue;
                }
                RestoreItemResult r;
                if (!byName.TryGetValue(item.Name, out r))
                {
                    continue;
                }

                DataGridViewCell stateCell = _grid.Rows[i].Cells[4];
                if (r.EffectiveTier == DeviceTier.SpecialSemiAuto)
                {
                    stateCell.Value = "위저드 안내";
                    stateCell.Style.BackColor = UiTheme.WarnBg;
                    stateCell.Style.ForeColor = UiTheme.WarnText;
                }
                else if (r.EffectiveTier == DeviceTier.SpecialDisplayOnly)
                {
                    stateCell.Value = "설정 카드 확인";
                    stateCell.Style.BackColor = UiTheme.SpecialBg;
                    stateCell.Style.ForeColor = UiTheme.SpecialText;
                }
                else if (r.Success)
                {
                    stateCell.Value = "복원 완료";
                    stateCell.Style.BackColor = UiTheme.OkBg;
                    stateCell.Style.ForeColor = UiTheme.OkText;
                }
                else
                {
                    stateCell.Value = "복원 실패";
                    stateCell.Style.BackColor = UiTheme.DangerBg;
                    stateCell.Style.ForeColor = UiTheme.DangerText;
                }
                stateCell.ToolTipText = r.Message;
            }
        }

        private void OpenSpecialFormsForBatch(RestoreBatchResult batch)
        {
            if (batch == null)
            {
                return;
            }

            if (batch.SemiAutoPlans.Count > 0)
            {
                BackedUpPrinterItem matchedItem = FindBackedUpItem(batch.SemiAutoPlans[0].PrinterName);
                ShowZebraWizard(batch.SemiAutoPlans[0], matchedItem);
            }
            else if (batch.DisplayOnlyCards.Count > 0)
            {
                ShowDisplayCard(batch.DisplayOnlyCards[0]);
            }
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
            if (e.RowIndex < 0)
            {
                return;
            }
            if (e.ColumnIndex == 0)
            {
                BeginInvoke(new MethodInvoker(SyncActionButtons));
                return;
            }
            if (e.ColumnIndex != 5)
            {
                return;
            }

            BackedUpPrinterItem item = _grid.Rows[e.RowIndex].Tag as BackedUpPrinterItem;
            if (item == null)
            {
                return;
            }

            DeviceTier tier = item.GetDeviceTier();
            if (tier == DeviceTier.SpecialSemiAuto)
            {
                IReadOnlyList<string> installed = _gateway != null ? _gateway.GetInstalledDriverNames() : new List<string>();
                ZebraRestorePlan plan = _specialService.BuildZebraRestorePlan(
                    item, _loadedPackagePath, installed, _config.DriverSearchRoots);
                if (plan.FellBackToDisplayOnly && plan.DisplayCard != null)
                {
                    ShowDisplayCard(plan.DisplayCard);
                }
                else
                {
                    ShowZebraWizard(plan, item);
                }
            }
            else if (tier == DeviceTier.SpecialDisplayOnly)
            {
                SpecialDisplayCardModel card = _specialService.BuildDisplayCard(item, null);
                ShowDisplayCard(card);
            }
            else
            {
                RaiseStatus(string.Format("'{0}'은(는) [선택 프린터 일괄 복원]으로 자동 복원됩니다.", item.Name), false);
            }
        }

        private void ShowZebraWizard(ZebraRestorePlan plan, BackedUpPrinterItem item)
        {
            ZebraWizardForm form = ZebraWizardForm.CreateRestoreWizard(
                plan,
                item,
                _probe,
                _gateway,
                _processRunner,
                _specialService,
                _config,
                _bugReporter,
                _loadedPackagePath,
                ShowDisplayCard);
            SideWindowPositioner.PlaceBesideOwner(form, FindForm());
            form.Show(FindForm());
        }

        private void ShowDisplayCard(SpecialDisplayCardModel card)
        {
            SpecialSettingsForm form = new SpecialSettingsForm(card);
            SideWindowPositioner.PlaceBesideOwner(form, FindForm());
            form.Show(FindForm());
        }

        private BackedUpPrinterItem FindBackedUpItem(string printerName)
        {
            if (_loadedManifest == null || string.IsNullOrWhiteSpace(printerName))
            {
                return null;
            }
            for (int i = 0; i < _loadedManifest.Printers.Count; i++)
            {
                if (string.Equals(_loadedManifest.Printers[i].Name, printerName, StringComparison.OrdinalIgnoreCase))
                {
                    return _loadedManifest.Printers[i];
                }
            }
            return null;
        }

        public void SetBusy(bool busy)
        {
            _isBusy = busy;
            SyncActionButtons();
        }

        private void SyncActionButtons()
        {
            int checkedCount = GetCheckedPrinterNames().Count;
            _btnBulkRestore.Enabled = !_isBusy && _loadedManifest != null && checkedCount > 0;
            string reason = string.Empty;
            if (_isBusy)
            {
                reason = "현재 작업이 진행 중입니다. 완료 후 다시 시도해 주세요.";
            }
            else if (_loadedManifest == null)
            {
                reason = "먼저 상단에서 복원할 백업을 선택해 주세요.";
            }
            else if (checkedCount == 0)
            {
                reason = "목록에서 복원할 프린터를 1대 이상 체크해 주세요.";
            }
            _tooltipHelper.SetReasonTip(_btnBulkRestore, "선택된 프린터 복원 및 표준 설정을 일괄 적용합니다.", reason);

            _btnStandardPolicyCleanup.Enabled = !_isBusy;
            _tooltipHelper.SetReasonTip(
                _btnStandardPolicyCleanup,
                "설치된 일반 프린터의 SNMP와 양방향 지원(OFF)을 일괄 정리합니다.",
                _isBusy ? "현재 작업이 진행 중입니다." : string.Empty);

            _btnBrowseOther.Enabled = !_isBusy;
            _btnRescanBackups.Enabled = !_isBusy;
            _cboBackups.Enabled = !_isBusy;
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
}
