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

namespace AsanPrinterManager.UI
{
    /// <summary>
    /// Non-modal, closable Zebra Step-by-Step semi-automatic restore & backup-export helper form.
    /// Supports STEP 1 (Driver check/folder), STEP 2 (PnP USB promotion polling + replug prompt),
    /// STEP 3 (.drx/.drs copy & exact Printer Properties / Preferences click path), and STEP 4 ([적용] emphasis).
    /// </summary>
    public sealed class ZebraWizardForm : Form
    {
        private readonly ZebraRestorePlan _plan;
        private readonly BackedUpPrinterItem _item;
        private readonly IReadOnlyPrinterProbe _probe;
        private readonly IPrinterRestoreGateway _gateway;
        private readonly IProcessRunner _processRunner;
        private readonly SpecialDeviceService _specialService;
        private readonly AppRuntimeConfig _config;
        private readonly AutoBugReportService _bugReporter;
        private readonly string _backupPackageDir;
        private readonly Action<SpecialDisplayCardModel> _openDisplayCardCallback;
        private readonly bool _isBackupExportMode;

        private CheckBox _chkStep1;
        private Label _lblStep1Status;
        private AsanButton _btnOpenDriverFolder;
        private AsanButton _btnRecheckDriver;

        private CheckBox _chkStep2;
        private Label _lblStep2Status;
        private AsanButton _btnUsbRescan;
        private System.Windows.Forms.Timer _usbWatchTimer;
        private bool _usbWatchBusy;

        private CheckBox _chkStep3;
        private TextBox _txtSettingPath;
        private Label _lblStep3MenuPath;
        private Label _lblStep3Desc;
        private AsanButton _btnCopyPath;
        private AsanButton _btnBrowseSetting;
        private AsanButton _btnOpenPrinterProps;

        private CheckBox _chkStep4;
        private Label _lblStatusFooter;
        private AsanButton _btnDisplayCard;
        private AsanButton _btnClose;

        private string _activePrinterQueueName;

        public int StepCount
        {
            get { return 4; }
        }

        public bool IsBackupExportMode
        {
            get { return _isBackupExportMode; }
        }

        public ZebraRestorePlan CurrentPlan
        {
            get { return _plan; }
        }

        public string Step2StatusText
        {
            get { return _lblStep2Status != null ? _lblStep2Status.Text : string.Empty; }
        }

        public bool IsStep2Checked
        {
            get { return _chkStep2 != null && _chkStep2.Checked; }
        }

        private ZebraWizardForm(
            ZebraRestorePlan plan,
            BackedUpPrinterItem item,
            IReadOnlyPrinterProbe probe,
            IPrinterRestoreGateway gateway,
            IProcessRunner processRunner,
            SpecialDeviceService specialService,
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            string backupPackageDir,
            Action<SpecialDisplayCardModel> openDisplayCardCallback,
            bool isBackupExportMode)
        {
            _plan = plan ?? new ZebraRestorePlan();
            _item = item ?? new BackedUpPrinterItem();
            _probe = probe;
            _gateway = gateway;
            _processRunner = processRunner;
            _specialService = specialService ?? new SpecialDeviceService(null);
            _config = config ?? new AppRuntimeConfig();
            _bugReporter = bugReporter;
            _backupPackageDir = backupPackageDir ?? string.Empty;
            _openDisplayCardCallback = openDisplayCardCallback;
            _isBackupExportMode = isBackupExportMode;
            _activePrinterQueueName = !string.IsNullOrWhiteSpace(_plan.PrinterName) ? _plan.PrinterName : _item.Name;

            InitializeUi();
            ApplyInitialState();
        }

        public static ZebraWizardForm CreateRestoreWizard(
            ZebraRestorePlan plan,
            BackedUpPrinterItem item,
            IReadOnlyPrinterProbe probe,
            IPrinterRestoreGateway gateway,
            IProcessRunner processRunner,
            SpecialDeviceService specialService,
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            string backupPackageDir,
            Action<SpecialDisplayCardModel> openDisplayCardCallback)
        {
            return new ZebraWizardForm(
                plan, item, probe, gateway, processRunner, specialService,
                config, bugReporter, backupPackageDir, openDisplayCardCallback, false);
        }

        public static ZebraWizardForm CreateBackupExportHelper(
            BackedUpPrinterItem zebraItem,
            IReadOnlyPrinterProbe probe,
            IPrinterRestoreGateway gateway,
            IProcessRunner processRunner,
            SpecialDeviceService specialService,
            AppRuntimeConfig config,
            AutoBugReportService bugReporter,
            string targetExportFolder)
        {
            SpecialDeviceService svc = specialService ?? new SpecialDeviceService(null);
            ZebraDriverGeneration gen = SpecialDeviceService.DetectZebraGeneration(
                zebraItem != null ? zebraItem.DriverName : string.Empty,
                zebraItem != null ? zebraItem.DriverVersion : string.Empty,
                zebraItem != null ? zebraItem.DriverInfPath : string.Empty);
            if (gen == ZebraDriverGeneration.Unknown)
            {
                gen = ZebraDriverGeneration.V8;
            }

            ZebraRestorePlan exportPlan = new ZebraRestorePlan();
            exportPlan.PrinterName = zebraItem != null ? zebraItem.Name : "Zebra";
            exportPlan.DriverName = zebraItem != null ? zebraItem.DriverName : "ZDesigner";
            exportPlan.DriverGeneration = gen;
            exportPlan.IsDriverPreInstalled = true;
            exportPlan.SettingFilePath = targetExportFolder ?? string.Empty;
            exportPlan.SettingFileExtension = gen == ZebraDriverGeneration.V5 ? ".drs" : ".drx";
            exportPlan.EffectiveTier = DeviceTier.SpecialSemiAuto;

            return new ZebraWizardForm(
                exportPlan, zebraItem, probe, gateway, processRunner, svc,
                config, bugReporter, targetExportFolder, null, true);
        }

        private void InitializeUi()
        {
            Text = _isBackupExportMode
                ? string.Format("Zebra 설정 내보내기 도우미 - {0}", _activePrinterQueueName)
                : string.Format("Zebra 반자동 복원 위저드 - {0}", _activePrinterQueueName);
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 700);
            MinimumSize = new Size(490, 600);
            BackColor = UiTheme.CanvasBg;
            Font = UiTheme.FontBody;
            ShowInTaskbar = false;

            try
            {
                Icon = AsanSymbolHelper.CreateAppIcon();
            }
            catch
            {
            }

            // Header bar
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 82;
            pnlHeader.BackColor = UiTheme.HeaderBg;
            pnlHeader.Padding = new Padding(14, 10, 14, 10);

            Label lblBadge = new Label();
            lblBadge.Dock = DockStyle.Top;
            lblBadge.Height = 20;
            lblBadge.Font = UiTheme.FontSmallBold;
            lblBadge.ForeColor = UiTheme.AsanOrangeLine;
            lblBadge.Text = BuildGenerationHeaderBadge();

            Label lblTitle = new Label();
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Height = 26;
            lblTitle.Font = UiTheme.FontSection;
            lblTitle.ForeColor = Color.White;
            lblTitle.AutoEllipsis = true;
            lblTitle.Text = _activePrinterQueueName;

            Label lblSub = new Label();
            lblSub.Dock = DockStyle.Fill;
            lblSub.Font = UiTheme.FontSmall;
            lblSub.ForeColor = UiTheme.HeaderSubFg;
            lblSub.AutoEllipsis = true;
            lblSub.Text = string.Format("드라이버: {0}",
                string.IsNullOrWhiteSpace(_plan.DriverName) ? "ZDesigner" : _plan.DriverName);

            pnlHeader.Controls.Add(lblSub);
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblBadge);

            Panel pnlAccentLine = new Panel();
            pnlAccentLine.Dock = DockStyle.Top;
            pnlAccentLine.Height = 2;
            pnlAccentLine.BackColor = UiTheme.AsanOrangeLine;

            // Scrollable steps container (fixed-height docked cards avoid AutoSize+AutoScroll loop)
            Panel pnlScrollHost = new Panel();
            pnlScrollHost.Dock = DockStyle.Fill;
            pnlScrollHost.AutoScroll = true;
            pnlScrollHost.Padding = new Padding(12, 10, 12, 10);

            pnlScrollHost.Controls.Add(BuildStep4Card());
            pnlScrollHost.Controls.Add(CreateStepSpacer());
            pnlScrollHost.Controls.Add(BuildStep3Card());
            pnlScrollHost.Controls.Add(CreateStepSpacer());
            pnlScrollHost.Controls.Add(BuildStep2Card());
            pnlScrollHost.Controls.Add(CreateStepSpacer());
            pnlScrollHost.Controls.Add(BuildStep1Card());

            // Footer bar
            Panel pnlFooterBorder = new Panel();
            pnlFooterBorder.Dock = DockStyle.Bottom;
            pnlFooterBorder.Height = 1;
            pnlFooterBorder.BackColor = UiTheme.Border;

            Panel pnlFooter = new Panel();
            pnlFooter.Dock = DockStyle.Bottom;
            pnlFooter.Height = 52;
            pnlFooter.BackColor = UiTheme.MetaBarBg;
            pnlFooter.Padding = new Padding(12, 8, 12, 8);

            FlowLayoutPanel flpFooterRight = new FlowLayoutPanel();
            flpFooterRight.Dock = DockStyle.Right;
            flpFooterRight.AutoSize = true;
            flpFooterRight.FlowDirection = FlowDirection.RightToLeft;
            flpFooterRight.WrapContents = false;

            _btnClose = new AsanButton();
            _btnClose.Text = "닫기";
            _btnClose.Variant = ButtonVariant.Secondary;
            _btnClose.Size = new Size(84, 34);
            _btnClose.Margin = new Padding(6, 0, 0, 0);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };

            _btnDisplayCard = new AsanButton();
            _btnDisplayCard.Text = "기본 설정 보기";
            _btnDisplayCard.Variant = ButtonVariant.SoftTeal;
            _btnDisplayCard.Size = new Size(120, 34);
            _btnDisplayCard.Visible = !_isBackupExportMode && _openDisplayCardCallback != null;
            _btnDisplayCard.Click += OnOpenDisplayCardClick;

            flpFooterRight.Controls.Add(_btnClose);
            flpFooterRight.Controls.Add(_btnDisplayCard);

            _lblStatusFooter = new Label();
            _lblStatusFooter.Dock = DockStyle.Fill;
            _lblStatusFooter.Font = UiTheme.FontSmall;
            _lblStatusFooter.ForeColor = UiTheme.InkSecondary;
            _lblStatusFooter.TextAlign = ContentAlignment.MiddleLeft;
            _lblStatusFooter.Text = "위 1~4단계를 순서대로 진행한 뒤 창을 닫아 주세요.";

            pnlFooter.Controls.Add(_lblStatusFooter);
            pnlFooter.Controls.Add(flpFooterRight);

            Controls.Add(pnlScrollHost);
            Controls.Add(pnlAccentLine);
            Controls.Add(pnlHeader);
            Controls.Add(pnlFooterBorder);
            Controls.Add(pnlFooter);

            FormClosed += OnWizardFormClosed;
        }

        private Panel BuildStep1Card()
        {
            Panel card = CreateStepCard(114, UiTheme.CardBg, UiTheme.Border, UiTheme.AsanGreen);

            _chkStep1 = new CheckBox();
            _chkStep1.Dock = DockStyle.Top;
            _chkStep1.Height = 24;
            _chkStep1.Font = UiTheme.FontBodyBold;
            _chkStep1.ForeColor = UiTheme.InkPrimary;
            _chkStep1.Text = _isBackupExportMode
                ? "STEP 1. 현재 PC의 Zebra 드라이버 및 프린터 큐 확인"
                : "STEP 1. Zebra 드라이버 설치 확인";

            _lblStep1Status = new Label();
            _lblStep1Status.Dock = DockStyle.Top;
            _lblStep1Status.Height = 36;
            _lblStep1Status.Font = UiTheme.FontSmall;
            _lblStep1Status.ForeColor = UiTheme.InkSecondary;

            FlowLayoutPanel flp = new FlowLayoutPanel();
            flp.Dock = DockStyle.Top;
            flp.Height = 36;
            flp.FlowDirection = FlowDirection.LeftToRight;
            flp.WrapContents = false;

            _btnOpenDriverFolder = new AsanButton();
            _btnOpenDriverFolder.Text = "드라이버 폴더 열기";
            _btnOpenDriverFolder.Variant = ButtonVariant.Secondary;
            _btnOpenDriverFolder.Size = new Size(138, 30);
            _btnOpenDriverFolder.Margin = new Padding(0, 2, 8, 0);
            _btnOpenDriverFolder.Click += OnOpenDriverFolderClick;

            _btnRecheckDriver = new AsanButton();
            _btnRecheckDriver.Text = "설치 다시 확인";
            _btnRecheckDriver.Variant = ButtonVariant.SoftTeal;
            _btnRecheckDriver.Size = new Size(118, 30);
            _btnRecheckDriver.Margin = new Padding(0, 2, 0, 0);
            _btnRecheckDriver.Click += OnRecheckDriverClick;

            flp.Controls.Add(_btnOpenDriverFolder);
            flp.Controls.Add(_btnRecheckDriver);

            Panel body = (Panel)card.Tag;
            body.Controls.Add(flp);
            body.Controls.Add(_lblStep1Status);
            body.Controls.Add(_chkStep1);
            return card;
        }

        private Panel BuildStep2Card()
        {
            Panel card = CreateStepCard(118, UiTheme.CardBg, UiTheme.Border, UiTheme.InfoText);

            _chkStep2 = new CheckBox();
            _chkStep2.Dock = DockStyle.Top;
            _chkStep2.Height = 24;
            _chkStep2.Font = UiTheme.FontBodyBold;
            _chkStep2.ForeColor = UiTheme.InkPrimary;
            _chkStep2.Text = _isBackupExportMode
                ? "STEP 2. USB 연결 및 프린터 큐 인식 확인"
                : "STEP 2. 장치 및 프린터 상단 프린터 큐 승격";

            _lblStep2Status = new Label();
            _lblStep2Status.Dock = DockStyle.Top;
            _lblStep2Status.Height = 40;
            _lblStep2Status.Font = UiTheme.FontSmall;
            _lblStep2Status.ForeColor = UiTheme.InkSecondary;
            _lblStep2Status.Text = "USB 연결 장치가 '지정되지 않음'에 머물면 아래 버튼으로 프린터 큐 승격을 시도합니다.";

            FlowLayoutPanel flp = new FlowLayoutPanel();
            flp.Dock = DockStyle.Top;
            flp.Height = 36;
            flp.FlowDirection = FlowDirection.LeftToRight;
            flp.WrapContents = false;

            _btnUsbRescan = new AsanButton();
            _btnUsbRescan.Text = "USB 자동 재인식 시도";
            _btnUsbRescan.Variant = ButtonVariant.SoftOrange;
            _btnUsbRescan.Size = new Size(162, 30);
            _btnUsbRescan.Margin = new Padding(0, 2, 8, 0);
            _btnUsbRescan.Click += async delegate(object s, EventArgs e) { await TriggerUsbRescanAsync(); };

            flp.Controls.Add(_btnUsbRescan);

            Panel body = (Panel)card.Tag;
            body.Controls.Add(flp);
            body.Controls.Add(_lblStep2Status);
            body.Controls.Add(_chkStep2);
            return card;
        }

        private Panel BuildStep3Card()
        {
            Panel card = CreateStepCard(176, UiTheme.CardBg, UiTheme.Border, UiTheme.AsanGreen);

            _chkStep3 = new CheckBox();
            _chkStep3.Dock = DockStyle.Top;
            _chkStep3.Height = 24;
            _chkStep3.Font = UiTheme.FontBodyBold;
            _chkStep3.ForeColor = UiTheme.InkPrimary;
            _chkStep3.Text = _isBackupExportMode
                ? "STEP 3. Zebra 설정 파일(.drx / .drs) 내보내기"
                : "STEP 3. .drx / .drs 설정 파일 불러오기";

            _lblStep3MenuPath = new Label();
            _lblStep3MenuPath.Dock = DockStyle.Top;
            _lblStep3MenuPath.Height = 36;
            _lblStep3MenuPath.Font = UiTheme.FontSmallBold;
            _lblStep3MenuPath.ForeColor = UiTheme.OkText;

            _lblStep3Desc = new Label();
            _lblStep3Desc.Dock = DockStyle.Top;
            _lblStep3Desc.Height = 36;
            _lblStep3Desc.Font = UiTheme.FontSmall;
            _lblStep3Desc.ForeColor = UiTheme.InkSecondary;

            Panel pnlPathRow = new Panel();
            pnlPathRow.Dock = DockStyle.Top;
            pnlPathRow.Height = 30;
            pnlPathRow.Padding = new Padding(0, 2, 0, 2);

            _txtSettingPath = new TextBox();
            _txtSettingPath.Dock = DockStyle.Fill;
            _txtSettingPath.ReadOnly = true;
            _txtSettingPath.BackColor = UiTheme.RowAltBg;
            _txtSettingPath.Font = UiTheme.FontMono;
            pnlPathRow.Controls.Add(_txtSettingPath);

            FlowLayoutPanel flp = new FlowLayoutPanel();
            flp.Dock = DockStyle.Top;
            flp.Height = 36;
            flp.FlowDirection = FlowDirection.LeftToRight;
            flp.WrapContents = false;

            _btnCopyPath = new AsanButton();
            _btnCopyPath.Text = "경로 복사";
            _btnCopyPath.Variant = ButtonVariant.Secondary;
            _btnCopyPath.Size = new Size(92, 30);
            _btnCopyPath.Margin = new Padding(0, 2, 8, 0);
            _btnCopyPath.Click += OnCopyPathClick;

            _btnOpenPrinterProps = new AsanButton();
            _btnOpenPrinterProps.Text = _plan.DriverGeneration == ZebraDriverGeneration.V5
                ? "인쇄 기본 설정 열기"
                : "프린터 속성 열기";
            _btnOpenPrinterProps.Variant = ButtonVariant.Primary;
            _btnOpenPrinterProps.Size = new Size(152, 30);
            _btnOpenPrinterProps.Margin = new Padding(0, 2, 8, 0);
            _btnOpenPrinterProps.Click += OnOpenPrinterPropsClick;

            _btnBrowseSetting = new AsanButton();
            _btnBrowseSetting.Text = _isBackupExportMode ? "저장 폴더 열기" : "파일 선택...";
            _btnBrowseSetting.Variant = ButtonVariant.SoftTeal;
            _btnBrowseSetting.Size = new Size(106, 30);
            _btnBrowseSetting.Margin = new Padding(0, 2, 0, 0);
            _btnBrowseSetting.Click += OnBrowseOrOpenExportFolderClick;

            flp.Controls.Add(_btnCopyPath);
            flp.Controls.Add(_btnOpenPrinterProps);
            flp.Controls.Add(_btnBrowseSetting);

            Panel body = (Panel)card.Tag;
            body.Controls.Add(flp);
            body.Controls.Add(pnlPathRow);
            body.Controls.Add(_lblStep3Desc);
            body.Controls.Add(_lblStep3MenuPath);
            body.Controls.Add(_chkStep3);
            return card;
        }

        private Panel BuildStep4Card()
        {
            Panel card = CreateStepCard(96, UiTheme.WarnBg, UiTheme.WarnBorder, UiTheme.AsanOrange);

            _chkStep4 = new CheckBox();
            _chkStep4.Dock = DockStyle.Top;
            _chkStep4.Height = 24;
            _chkStep4.Font = UiTheme.FontBodyBold;
            _chkStep4.ForeColor = UiTheme.WarnText;
            _chkStep4.Text = _isBackupExportMode
                ? "STEP 4. 내보내기 저장 후 백업 목록 포함 확인"
                : "STEP 4. [적용] 버튼 반드시 클릭 후 완료 체크";

            Label lblApplyWarning = new Label();
            lblApplyWarning.Dock = DockStyle.Top;
            lblApplyWarning.Height = 44;
            lblApplyWarning.Font = UiTheme.FontBodyBold;
            lblApplyWarning.ForeColor = UiTheme.WarnText;
            lblApplyWarning.Text = _isBackupExportMode
                ? "내보낸 .drx/.drs 파일을 복사한 경로(ZebraSettings 폴더)에 저장한 뒤 백업을 진행하면 새 PC에서 바로 불러올 수 있습니다."
                : "중요: 설정 파일을 불러온 직후 창을 바로 닫지 말고, 반드시 우측 하단의 [적용(Apply)] 버튼을 먼저 클릭한 뒤 [확인(OK)]을 눌러 주세요.";

            Panel body = (Panel)card.Tag;
            body.Controls.Add(lblApplyWarning);
            body.Controls.Add(_chkStep4);
            return card;
        }

        private static Panel CreateStepSpacer()
        {
            Panel sp = new Panel();
            sp.Dock = DockStyle.Top;
            sp.Height = 8;
            sp.BackColor = UiTheme.CanvasBg;
            return sp;
        }

        private static Panel CreateStepCard(int cardHeight, Color bgColor, Color borderColor, Color leftBarColor)
        {
            Panel outer = new Panel();
            outer.Dock = DockStyle.Top;
            outer.Height = cardHeight;
            outer.BackColor = borderColor;
            outer.Padding = new Padding(1);

            Panel inner = new Panel();
            inner.Dock = DockStyle.Fill;
            inner.BackColor = bgColor;

            Panel bar = new Panel();
            bar.Dock = DockStyle.Left;
            bar.Width = 5;
            bar.BackColor = leftBarColor;

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(12, 8, 12, 8);

            inner.Controls.Add(body);
            inner.Controls.Add(bar);
            outer.Controls.Add(inner);
            outer.Tag = body;
            return outer;
        }

        private void ApplyInitialState()
        {
            if (_isBackupExportMode)
            {
                _chkStep1.Checked = true;
                _lblStep1Status.Text = "현재 PC에 설치된 Zebra 프린터 큐에서 설정 파일을 추출할 준비가 되었습니다.";
                _chkStep2.Checked = true;
                _lblStep2Status.Text = "USB 또는 네트워크 연결 상태가 정상입니다. 설정 창이 열리지 않을 때만 재인식을 시도하세요.";
                _lblStep3MenuPath.Text = _plan.DriverGeneration == ZebraDriverGeneration.V5
                    ? "경로: 인쇄 기본 설정 > 도구(Tools) > 동작(Action) > 프린터 설정 저장(Save printer settings)"
                    : "경로: 프린터 속성 > 드라이버 설정(Driver Settings) > 설정(Settings) > 내보내기(Export)";
                _lblStep3Desc.Text = "아래 [프린터 속성 열기]를 눌러 .drx/.drs 파일을 저장한 뒤, 이 경로를 복사해 저장 창에 붙여넣으세요.";
                _txtSettingPath.Text = string.IsNullOrWhiteSpace(_plan.SettingFilePath)
                    ? "(백업 저장 시 ZebraSettings 폴더가 자동 생성됩니다)"
                    : _plan.SettingFilePath;
                return;
            }

            _chkStep1.Checked = _plan.IsDriverPreInstalled;
            _lblStep1Status.Text = _plan.IsDriverPreInstalled
                ? string.Format("드라이버 감지됨: {0}",
                    string.IsNullOrWhiteSpace(_plan.MatchedInstalledDriverName) ? _plan.DriverName : _plan.MatchedInstalledDriverName)
                : "Zebra 드라이버가 아직 설치되지 않았습니다. [드라이버 폴더 열기]로 설치 후 [설치 다시 확인]을 누르세요.";
            _lblStep1Status.ForeColor = _plan.IsDriverPreInstalled ? UiTheme.OkText : UiTheme.WarnText;

            _txtSettingPath.Text = string.IsNullOrWhiteSpace(_plan.SettingFilePath)
                ? "(백업 내 .drx/.drs 파일 미포함 - [파일 선택...]으로 직접 지정 가능)"
                : _plan.SettingFilePath;

            if (_plan.DriverGeneration == ZebraDriverGeneration.V5)
            {
                _lblStep3MenuPath.Text = "v5 경로: 인쇄 기본 설정 > 도구(Tools) > 동작(Action) > 프린터 설정 불러오기 > 실행";
                _lblStep3Desc.Text = "[인쇄 기본 설정 열기] 후 위 메뉴로 이동해 아래 경로의 .drs 파일을 선택하고 [실행]을 누르세요.";
            }
            else
            {
                _lblStep3MenuPath.Text = "v8/v10 경로: 프린터 속성 > 드라이버 설정(Driver Settings) > 설정(Settings) > 가져오기(Import)";
                _lblStep3Desc.Text = "[프린터 속성 열기] 후 위 메뉴로 이동해 아래 경로의 .drx 파일을 불러오세요.";
            }
        }

        private string BuildGenerationHeaderBadge()
        {
            if (_isBackupExportMode)
            {
                return _plan.DriverGeneration == ZebraDriverGeneration.V5
                    ? "Zebra 설정 내보내기 · ZDesigner v5 (.drs)"
                    : "Zebra 설정 내보내기 · ZDesigner v8/v10 (.drx)";
            }

            switch (_plan.DriverGeneration)
            {
                case ZebraDriverGeneration.V5:
                    return "STEP-BY-STEP 위저드 · ZDesigner v5 (.drs)";
                case ZebraDriverGeneration.V10:
                    return "STEP-BY-STEP 위저드 · ZDesigner v10 (.drx)";
                default:
                    return "STEP-BY-STEP 위저드 · ZDesigner v8/v10 (.drx)";
            }
        }

        public async Task TriggerUsbRescanAsync()
        {
            if (_probe == null)
            {
                _lblStep2Status.ForeColor = UiTheme.WarnText;
                _lblStep2Status.Text = "USB 프린터 프로브가 연결되지 않았습니다.";
                return;
            }

            _btnUsbRescan.Enabled = false;
            _lblStep2Status.ForeColor = UiTheme.OkText;
            _lblStep2Status.Text = "소프트웨어 PnP 재스캔 및 USB 프린터 큐 승격 확인 중...";

            try
            {
                string hint = string.Format("{0} {1}", _item.Name, _item.DriverName);
                UsbPromotionResult res = await Task.Run(delegate
                {
                    return _specialService.RescanAndPollUsbPromotion(hint, _probe, _processRunner, 1200, 150);
                });

                if (res.Promoted)
                {
                    StopUsbWatchTimer();
                    _chkStep2.Checked = true;
                    if (!string.IsNullOrWhiteSpace(res.PromotedPrinterName))
                    {
                        _activePrinterQueueName = res.PromotedPrinterName;
                    }
                    _lblStep2Status.ForeColor = UiTheme.OkText;
                    _lblStep2Status.Text = string.Format("상단 프린터 큐 승격 확인됨: {0} ({1})",
                        res.PromotedPrinterName,
                        res.PromotedUsbPortName);
                    _lblStatusFooter.Text = "USB 프린터 큐 인식이 완료되었습니다. STEP 3으로 진행하세요.";
                }
                else
                {
                    _chkStep2.Checked = false;
                    _lblStep2Status.ForeColor = UiTheme.WarnText;
                    _lblStep2Status.Text = "미승격 상태입니다. USB 케이블을 한 번 뺐다가 다시 꽂아 주세요. (실시간 자동 감지 중)";
                    _lblStatusFooter.Text = "USB 재연결 시 자동으로 상단 큐 승격을 감지합니다.";
                    StartUsbWatchTimer();
                }
            }
            catch (Exception ex)
            {
                _lblStep2Status.ForeColor = UiTheme.DangerText;
                _lblStep2Status.Text = "USB 재인식 확인 중 오류가 발생했습니다.";
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("ZebraWizard.TriggerUsbRescanAsync", ex, _activePrinterQueueName);
                }
            }
            finally
            {
                _btnUsbRescan.Enabled = true;
            }
        }

        private void StartUsbWatchTimer()
        {
            if (_usbWatchTimer == null)
            {
                _usbWatchTimer = new System.Windows.Forms.Timer();
                _usbWatchTimer.Interval = 1500;
                _usbWatchTimer.Tick += OnUsbWatchTick;
            }
            _usbWatchTimer.Start();
        }

        private void StopUsbWatchTimer()
        {
            if (_usbWatchTimer != null)
            {
                _usbWatchTimer.Stop();
            }
        }

        private async void OnUsbWatchTick(object sender, EventArgs e)
        {
            if (_usbWatchBusy || IsDisposed || _probe == null)
            {
                return;
            }
            _usbWatchBusy = true;
            try
            {
                PrinterInventorySnapshot snap = await Task.Run(delegate { return _probe.CaptureSnapshot(); });
                for (int i = 0; i < snap.Printers.Count; i++)
                {
                    RawPrinterRecord rec = snap.Printers[i];
                    if (rec == null || string.IsNullOrWhiteSpace(rec.PortName))
                    {
                        continue;
                    }
                    if (!rec.PortName.StartsWith("USB", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    SpecialClassificationResult cls = _specialService.Classify(
                        rec.Name, rec.DriverName, rec.PortName, rec.DriverVersion, rec.DriverInfPath);
                    if (cls.Tier == DeviceTier.SpecialSemiAuto)
                    {
                        StopUsbWatchTimer();
                        _chkStep2.Checked = true;
                        _activePrinterQueueName = rec.Name;
                        _lblStep2Status.ForeColor = UiTheme.OkText;
                        _lblStep2Status.Text = string.Format("실시간 승격 감지됨: {0} ({1})", rec.Name, rec.PortName);
                        _lblStatusFooter.Text = "USB Zebra 프린터 큐 승격이 실시간 확인되었습니다.";
                        return;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                _usbWatchBusy = false;
            }
        }

        private async void OnRecheckDriverClick(object sender, EventArgs e)
        {
            if (_gateway == null)
            {
                return;
            }
            _btnRecheckDriver.Enabled = false;
            try
            {
                IReadOnlyList<string> installed = await Task.Run(delegate { return _gateway.GetInstalledDriverNames(); });
                string matched;
                bool ok = _specialService.IsZebraDriverPreInstalled(_plan.DriverName, _plan.PrinterName, installed, out matched);
                _chkStep1.Checked = ok;
                if (ok)
                {
                    _lblStep1Status.ForeColor = UiTheme.OkText;
                    _lblStep1Status.Text = "드라이버 설치 확인됨: " + matched;
                }
                else
                {
                    _lblStep1Status.ForeColor = UiTheme.WarnText;
                    _lblStep1Status.Text = "아직 Zebra 드라이버가 감지되지 않았습니다.";
                }
            }
            catch (Exception ex)
            {
                if (_bugReporter != null)
                {
                    _bugReporter.ReportException("ZebraWizard.RecheckDriver", ex, _activePrinterQueueName);
                }
            }
            finally
            {
                _btnRecheckDriver.Enabled = true;
            }
        }

        private void OnOpenDriverFolderClick(object sender, EventArgs e)
        {
            string targetDir = string.Empty;
            if (!string.IsNullOrWhiteSpace(_backupPackageDir) && Directory.Exists(_backupPackageDir))
            {
                targetDir = _backupPackageDir;
            }
            if (string.IsNullOrEmpty(targetDir))
            {
                for (int i = 0; i < _config.DriverSearchRoots.Count; i++)
                {
                    if (Directory.Exists(_config.DriverSearchRoots[i]))
                    {
                        targetDir = _config.DriverSearchRoots[i];
                        break;
                    }
                }
            }
            if (string.IsNullOrEmpty(targetDir))
            {
                targetDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            OpenExplorerFolderSafe(targetDir);
        }

        private void OnCopyPathClick(object sender, EventArgs e)
        {
            string pathText = _txtSettingPath.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(pathText) || pathText.StartsWith("(", StringComparison.Ordinal))
            {
                return;
            }
            try
            {
                Clipboard.SetText(pathText);
                _lblStatusFooter.ForeColor = UiTheme.OkText;
                _lblStatusFooter.Text = "경로가 클립보드에 복사되었습니다.";
                _btnCopyPath.Text = "복사됨";
            }
            catch
            {
            }
        }

        private void OnOpenPrinterPropsClick(object sender, EventArgs e)
        {
            if (_processRunner == null || string.IsNullOrWhiteSpace(_activePrinterQueueName))
            {
                return;
            }
            bool opened = _plan.DriverGeneration == ZebraDriverGeneration.V5
                ? _specialService.OpenPrintingPreferencesDialog(_activePrinterQueueName, _processRunner)
                : _specialService.OpenPrinterPropertiesDialog(_activePrinterQueueName, _processRunner);
            if (opened)
            {
                _lblStatusFooter.ForeColor = UiTheme.OkText;
                _lblStatusFooter.Text = "설정 창을 열었습니다. 불러오기 직후 반드시 [적용] 버튼을 클릭하세요.";
            }
        }

        private void OnBrowseOrOpenExportFolderClick(object sender, EventArgs e)
        {
            if (_isBackupExportMode)
            {
                string folder = _txtSettingPath.Text;
                if (!string.IsNullOrWhiteSpace(folder) && !folder.StartsWith("(", StringComparison.Ordinal))
                {
                    try
                    {
                        Directory.CreateDirectory(folder);
                        OpenExplorerFolderSafe(folder);
                    }
                    catch
                    {
                    }
                }
                return;
            }

            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Zebra 설정 파일(.drx / .drs) 선택";
                dlg.Filter = "ZDesigner 설정 파일 (*.drx;*.drs)|*.drx;*.drs|모든 파일 (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtSettingPath.Text = dlg.FileName;
                    _plan.SettingFilePath = dlg.FileName;
                    _lblStatusFooter.ForeColor = UiTheme.OkText;
                    _lblStatusFooter.Text = "설정 파일이 지정되었습니다. [경로 복사] 후 가져오기 하세요.";
                }
            }
        }

        private void OnOpenDisplayCardClick(object sender, EventArgs e)
        {
            if (_openDisplayCardCallback != null)
            {
                SpecialDisplayCardModel card = _plan.DisplayCard ?? _specialService.BuildDisplayCard(_item, null);
                _openDisplayCardCallback(card);
            }
        }

        private static void OpenExplorerFolderSafe(string dirPath)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(dirPath) && Directory.Exists(dirPath))
                {
                    Process.Start("explorer.exe", dirPath);
                }
            }
            catch
            {
            }
        }

        private void OnWizardFormClosed(object sender, FormClosedEventArgs e)
        {
            StopUsbWatchTimer();
            if (_usbWatchTimer != null)
            {
                _usbWatchTimer.Dispose();
                _usbWatchTimer = null;
            }
        }
    }
}
