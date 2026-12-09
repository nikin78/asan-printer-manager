using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using AsanPrinterManager.Models;

namespace AsanPrinterManager.UI
{
    /// <summary>
    /// Non-modal, closable Read-Only Display card for SpecialDisplayOnly equipment
    /// (SIP-30, Sewoo SLK-TE201, BIXOLON TX220, EPSON TM-T88, or Zebra fallback).
    /// </summary>
    public sealed class SpecialSettingsForm : Form
    {
        private readonly SpecialDisplayCardModel _card;
        private readonly DoubleBufferedDataGridView _grid;
        private readonly Label _lblFooterStatus;
        private readonly AsanButton _btnCopyAll;
        private readonly AsanButton _btnClose;

        public SpecialDisplayCardModel CardModel
        {
            get { return _card; }
        }

        public int RowCount
        {
            get { return _grid.Rows.Count; }
        }

        public SpecialSettingsForm(SpecialDisplayCardModel card)
        {
            _card = card ?? new SpecialDisplayCardModel();

            Text = string.Format("특수 장비 기본 설정 보기 - {0}",
                string.IsNullOrWhiteSpace(_card.PrinterName) ? "특수 프린터" : _card.PrinterName);
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(540, 560);
            MinimumSize = new Size(460, 480);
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

            // Header bar (purple accent for SpecialDisplayOnly)
            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 98;
            pnlTop.BackColor = UiTheme.SpecialBg;
            pnlTop.Padding = new Padding(14, 10, 14, 10);

            Panel pnlAccent = new Panel();
            pnlAccent.Dock = DockStyle.Left;
            pnlAccent.Width = 5;
            pnlAccent.BackColor = UiTheme.SpecialText;

            Panel pnlHeaderText = new Panel();
            pnlHeaderText.Dock = DockStyle.Fill;
            pnlHeaderText.Padding = new Padding(10, 0, 0, 0);

            Label lblCategory = new Label();
            lblCategory.Dock = DockStyle.Top;
            lblCategory.Height = 22;
            lblCategory.Font = UiTheme.FontSmallBold;
            lblCategory.ForeColor = UiTheme.SpecialText;
            lblCategory.Text = string.IsNullOrWhiteSpace(_card.CategoryLabel) ? "특수 장비 (Read-Only)" : _card.CategoryLabel;

            Label lblPrinter = new Label();
            lblPrinter.Dock = DockStyle.Top;
            lblPrinter.Height = 24;
            lblPrinter.Font = UiTheme.FontSection;
            lblPrinter.ForeColor = UiTheme.InkPrimary;
            lblPrinter.AutoEllipsis = true;
            lblPrinter.Text = _card.PrinterName;

            Label lblNotice = new Label();
            lblNotice.Dock = DockStyle.Fill;
            lblNotice.Font = UiTheme.FontSmall;
            lblNotice.ForeColor = UiTheme.InkSecondary;
            lblNotice.Text = string.IsNullOrWhiteSpace(_card.NoticeMessage)
                ? "자동 이관 시 드라이버 손상 우려가 있는 장비입니다. 아래 백업 기본 설정을 참고해 수동 설정하세요."
                : _card.NoticeMessage;

            pnlHeaderText.Controls.Add(lblNotice);
            pnlHeaderText.Controls.Add(lblPrinter);
            pnlHeaderText.Controls.Add(lblCategory);
            pnlTop.Controls.Add(pnlHeaderText);
            pnlTop.Controls.Add(pnlAccent);

            Panel pnlTopDivider = new Panel();
            pnlTopDivider.Dock = DockStyle.Top;
            pnlTopDivider.Height = 1;
            pnlTopDivider.BackColor = UiTheme.SpecialBorder;

            // Grid host
            Panel pnlBody = new Panel();
            pnlBody.Dock = DockStyle.Fill;
            pnlBody.Padding = new Padding(12, 10, 12, 8);

            _grid = new DoubleBufferedDataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.ReadOnly = true;

            DataGridViewTextBoxColumn colKey = new DataGridViewTextBoxColumn();
            colKey.Name = "Key";
            colKey.HeaderText = "설정 항목";
            colKey.Width = 190;
            colKey.MinimumWidth = 130;
            colKey.ReadOnly = true;

            DataGridViewTextBoxColumn colVal = new DataGridViewTextBoxColumn();
            colVal.Name = "Value";
            colVal.HeaderText = "백업된 기본 설정값 (Read-Only)";
            colVal.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colVal.MinimumWidth = 170;
            colVal.ReadOnly = true;

            DataGridViewButtonColumn colCopy = new DataGridViewButtonColumn();
            colCopy.Name = "CopyAction";
            colCopy.HeaderText = "복사";
            colCopy.Text = "복사";
            colCopy.UseColumnTextForButtonValue = true;
            colCopy.Width = 72;
            colCopy.MinimumWidth = 64;
            colCopy.FlatStyle = FlatStyle.Flat;

            _grid.Columns.AddRange(new DataGridViewColumn[] { colKey, colVal, colCopy });
            _grid.CellContentClick += OnGridCellContentClick;
            pnlBody.Controls.Add(_grid);

            // Footer bar
            Panel pnlFooter = new Panel();
            pnlFooter.Dock = DockStyle.Bottom;
            pnlFooter.Height = 52;
            pnlFooter.BackColor = UiTheme.MetaBarBg;
            pnlFooter.Padding = new Padding(12, 8, 12, 8);

            Panel pnlFooterBorder = new Panel();
            pnlFooterBorder.Dock = DockStyle.Top;
            pnlFooterBorder.Height = 1;
            pnlFooterBorder.BackColor = UiTheme.Border;

            FlowLayoutPanel flpRight = new FlowLayoutPanel();
            flpRight.Dock = DockStyle.Right;
            flpRight.AutoSize = true;
            flpRight.FlowDirection = FlowDirection.RightToLeft;
            flpRight.WrapContents = false;

            _btnClose = new AsanButton();
            _btnClose.Text = "닫기";
            _btnClose.Variant = ButtonVariant.Secondary;
            _btnClose.Size = new Size(88, 34);
            _btnClose.Margin = new Padding(6, 0, 0, 0);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };

            _btnCopyAll = new AsanButton();
            _btnCopyAll.Text = "전체 설정 복사";
            _btnCopyAll.Variant = ButtonVariant.SoftTeal;
            _btnCopyAll.Size = new Size(124, 34);
            _btnCopyAll.Margin = new Padding(0, 0, 0, 0);
            _btnCopyAll.Click += OnCopyAllClick;

            flpRight.Controls.Add(_btnClose);
            flpRight.Controls.Add(_btnCopyAll);

            _lblFooterStatus = new Label();
            _lblFooterStatus.Dock = DockStyle.Fill;
            _lblFooterStatus.Font = UiTheme.FontSmall;
            _lblFooterStatus.ForeColor = UiTheme.InkSecondary;
            _lblFooterStatus.TextAlign = ContentAlignment.MiddleLeft;
            _lblFooterStatus.Text = "각 행의 [복사] 버튼으로 값을 1클릭 복사할 수 있습니다.";

            pnlFooter.Controls.Add(_lblFooterStatus);
            pnlFooter.Controls.Add(flpRight);

            Controls.Add(pnlBody);
            Controls.Add(pnlTopDivider);
            Controls.Add(pnlTop);
            Controls.Add(pnlFooterBorder);
            Controls.Add(pnlFooter);

            PopulateRows();
        }

        private void PopulateRows()
        {
            _grid.Rows.Clear();
            AddSettingRow("프린터명", _card.PrinterName);
            AddSettingRow("드라이버", _card.DriverName);
            AddSettingRow("포트", _card.PortDescription);
            AddSettingRow("용지 크기", _card.PaperSizeSummary);
            AddSettingRow("용지 방향", _card.OrientationSummary);
            AddSettingRow("해상도 (DPI)", _card.DpiSummary);
            AddSettingRow("컬러 모드", _card.ColorSummary);

            if (_card.DriverDataItems != null)
            {
                List<string> keys = new List<string>(_card.DriverDataItems.Keys);
                keys.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < keys.Count; i++)
                {
                    string k = keys[i];
                    string v = _card.DriverDataItems[k];
                    AddSettingRow("DriverData: " + k, v);
                }
            }
        }

        private void AddSettingRow(string key, string value)
        {
            string displayVal = string.IsNullOrWhiteSpace(value) ? "-" : value;
            int idx = _grid.Rows.Add(key, displayVal, "복사");
            _grid.Rows[idx].Cells[0].Style.Font = UiTheme.FontBodyBold;
            _grid.Rows[idx].Cells[1].ToolTipText = displayVal;
        }

        private void OnGridCellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 2)
            {
                return;
            }
            string key = Convert.ToString(_grid.Rows[e.RowIndex].Cells[0].Value);
            string val = Convert.ToString(_grid.Rows[e.RowIndex].Cells[1].Value);
            if (CopyTextSafe(val))
            {
                _lblFooterStatus.ForeColor = UiTheme.OkText;
                _lblFooterStatus.Text = string.Format("복사됨: {0}", key);
            }
        }

        private void OnCopyAllClick(object sender, EventArgs e)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                string k = Convert.ToString(_grid.Rows[i].Cells[0].Value);
                string v = Convert.ToString(_grid.Rows[i].Cells[1].Value);
                sb.AppendLine(string.Format("{0}: {1}", k, v));
            }
            if (CopyTextSafe(sb.ToString()))
            {
                _lblFooterStatus.ForeColor = UiTheme.OkText;
                _lblFooterStatus.Text = "전체 기본 설정 요약이 클립보드에 복사되었습니다.";
            }
        }

        private static bool CopyTextSafe(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
